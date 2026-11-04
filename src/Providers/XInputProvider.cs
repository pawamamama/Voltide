using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Voltide.Core;
using Voltide.Interop;

namespace Voltide.Providers
{
    /// <summary>
    /// Xbox-compatible gamepads, read through XInput instead of a HID frame.
    ///
    /// A pad in Xbox mode does not expose a vendor HID collection at all: Windows
    /// binds it to the Xbox Gaming Device driver and the only public way in is
    /// XInput. There is no report to build and no dongle to wake, so this adapter
    /// looks nothing like the mouse ones — Discover() ignores the HID catalog and
    /// walks the four XInput slots instead.
    ///
    /// The catch is resolution. XInputGetBatteryInformation returns a step, not a
    /// percentage:
    ///
    ///     BatteryType  0 disconnected, 1 wired, 2 alkaline, 3 NiMH
    ///     BatteryLevel 0 empty, 1 low, 2 medium, 3 full
    ///
    /// The rest of this app is built around a percentage (card, liquid, tray row),
    /// so each step is shown as the middle of its band and Detail() says so:
    ///
    ///     full -> 100, medium -> 50, low -> 20, empty -> 5
    ///
    /// Treat the number as a four-notch gauge, not a measurement. A wired pad
    /// reports type 1 and is shown as 100% charging, which is what it is.
    ///
    /// Verified on 8BitDo Ultimate 3E Xbox (VID 2DC8 / PID 202F, 2.4G): type 3,
    /// level 2 while the cell was half charged.
    ///
    /// Ghost slots. XInput exposes no serial number and addresses pads by slot,
    /// so switching one pad from cable to wireless can leave the old slot still
    /// answering XInputGetState while the pad answers on a new slot. Both slots
    /// then look like the same "XBOX CONTROLLER": two cards, neither identifiable.
    /// Such a stale slot reports BATTERY_TYPE_DISCONNECTED and its packet counter
    /// stops moving, so Discover() drops a slot once it has been silent for
    /// QuietSeconds and has no battery reading, while another slot is still
    /// live. A silent slot WITH a battery reading is an idle pad and is kept.
    /// See docs/logs/2026-11-04-xinput-ghost.md.
    /// </summary>
    public class XInputProvider : IDeviceProvider
    {
        private const int MaxSlots = 4;

        /// <summary>
        /// How long a slot's packet counter may stay frozen before the slot can
        /// be dropped as a ghost. Only slots without a battery reading are at
        /// risk, and 20 s is comfortably above one refresh tick (15 s minimum),
        /// so a pad that is merely idle between reports is not dropped.
        /// </summary>
        private const double QuietSeconds = 20.0;

        // Packet-counter history, one entry per slot. Only Discover() touches it,
        // and DeviceManager serialises refreshes, but the lock keeps the provider
        // safe if that ever changes.
        private readonly object _historyLock = new object();
        private readonly bool[] _seen = new bool[MaxSlots];
        private readonly uint[] _lastPacket = new uint[MaxSlots];
        private readonly DateTime[] _lastActivity = new DateTime[MaxSlots];
        private readonly int[] _misses = new int[MaxSlots];

        public string Name { get { return "XInput"; } }

        public List<DeviceInfo> Discover(List<HidDeviceInfo> catalog)
        {
            List<XInputSlotProbe> probes = ProbeSlots();
            ObserveActivity(probes);
            MarkStaleTwins(probes, DateTime.Now, QuietSeconds);

            List<DeviceInfo> found = new List<DeviceInfo>();

            foreach (XInputSlotProbe p in probes)
            {
                if (p.Stale) continue;

                DeviceInfo d = new DeviceInfo();
                d.Id = "xinput-" + p.Slot;
                d.Brand = "XBOX";
                d.Model = "CONTROLLER";
                d.ShortModel = "XBOX " + (p.Slot + 1);
                d.Name = "Xbox 手柄";
                d.Kind = DeviceKind.Other;

                // No HID handle exists for this device; the slot number is the
                // address. Encoded here so Read() stays stateless.
                d.HidPath = "@xinput:" + p.Slot;
                d.ProviderName = Name;
                found.Add(d);
            }

            return found;
        }

        /// <summary>
        /// Read every slot that answers, together with the battery reply the
        /// ghost filter needs. Battery() is cheap and Read() asks again anyway.
        /// </summary>
        private static List<XInputSlotProbe> ProbeSlots()
        {
            List<XInputSlotProbe> probes = new List<XInputSlotProbe>();

            for (int slot = 0; slot < MaxSlots; slot++)
            {
                uint packet;
                if (!XInputNative.TryGetState(slot, out packet)) continue;

                XInputSlotProbe p = new XInputSlotProbe();
                p.Slot = slot;
                p.Packet = packet;

                XInputNative.BatteryInfo info;
                if (XInputNative.Battery(slot, out info))
                {
                    p.HasBattery = true;
                    p.BatteryType = info.BatteryType;
                    p.BatteryLevel = info.BatteryLevel;
                }

                probes.Add(p);
            }

            return probes;
        }

        /// <summary>
        /// Remember when each slot last produced a new packet. A slot seen for
        /// the first time starts with a full grace window: a pad that has just
        /// connected must not lose its card to an older slot.
        /// </summary>
        private void ObserveActivity(List<XInputSlotProbe> probes)
        {
            DateTime now = DateTime.Now;

            lock (_historyLock)
            {
                bool[] present = new bool[MaxSlots];
                foreach (XInputSlotProbe p in probes) present[p.Slot] = true;

                // A single failed poll must not wipe the history: a ghost slot
                // that blinks off for one refresh would otherwise come back
                // with a fresh grace window and dodge the filter. Forget a slot
                // only after two consecutive misses.
                for (int slot = 0; slot < MaxSlots; slot++)
                {
                    if (present[slot])
                    {
                        _misses[slot] = 0;
                        continue;
                    }

                    _misses[slot]++;
                    if (_misses[slot] < 2) continue;

                    _seen[slot] = false;
                    _lastActivity[slot] = DateTime.MinValue;
                }

                foreach (XInputSlotProbe p in probes)
                {
                    if (!_seen[p.Slot])
                    {
                        _seen[p.Slot] = true;
                        _lastPacket[p.Slot] = p.Packet;
                        _lastActivity[p.Slot] = now;
                    }
                    else if (_lastPacket[p.Slot] != p.Packet)
                    {
                        _lastPacket[p.Slot] = p.Packet;
                        _lastActivity[p.Slot] = now;
                    }

                    p.LastActivity = _lastActivity[p.Slot];
                }
            }
        }

        /// <summary>
        /// Drop a slot that XInput still answers but that has stopped producing
        /// packets and reports no battery reading: that is the leftover of a
        /// transport switch, not a pad. A silent slot that DOES have a battery
        /// reading is just an idle pad and is never dropped, so a second
        /// controller is not lost when the user is not touching it.
        /// </summary>
        internal static void MarkStaleTwins(List<XInputSlotProbe> probes, DateTime now, double quietSeconds)
        {
            bool anyLive = false;
            for (int i = 0; i < probes.Count; i++)
            {
                if (IsLive(probes[i], now, quietSeconds))
                {
                    anyLive = true;
                    break;
                }
            }

            if (!anyLive) return;   // nothing proves the pad moved elsewhere

            for (int i = 0; i < probes.Count; i++)
            {
                XInputSlotProbe p = probes[i];
                if (IsLive(p, now, quietSeconds)) continue;
                if (HasUsableReading(p)) continue;
                p.Stale = true;
            }
        }

        private static bool IsLive(XInputSlotProbe p, DateTime now, double quietSeconds)
        {
            return (now - p.LastActivity).TotalSeconds <= quietSeconds;
        }

        private static bool HasUsableReading(XInputSlotProbe p)
        {
            // A failed query and BATTERY_TYPE_DISCONNECTED both mean "no reading".
            return p.HasBattery && p.BatteryType != 0;
        }

        public DeviceReading Read(DeviceInfo device)
        {
            DeviceReading r = new DeviceReading();
            r.UpdatedAt = DateTime.Now;
            r.Online = false;
            r.Level = BatteryLevel.Unknown;

            int slot = SlotOf(device);
            if (slot < 0)
            {
                r.Error = "手柄编号无效";
                return r;
            }

            uint packet;
            if (!XInputNative.TryGetState(slot, out packet))
            {
                r.Sleeping = true;
                r.Error = "设备休眠";
                return r;
            }

            XInputNative.BatteryInfo info;
            if (!XInputNative.Battery(slot, out info))
            {
                r.Online = true;
                r.Error = "读数失败";
                return r;
            }

            r.Online = true;

            if (info.BatteryType == 0)
            {
                // BATTERY_TYPE_DISCONNECTED. A Bluetooth-connected Xbox pad
                // reports exactly this on Windows, and so does a slot left
                // behind by a cable -> wireless switch. Level 0 here means
                // "no reading", not "empty": turning it into 5% is how the
                // panel grew two identical bogus cards.
                //
                // The pad itself is alive (XInputGetState answered), so this is
                // NOT a sleeping device. Keep the card online and let the UI say
                // "电量不可读": the pad is connected, Windows simply has no
                // battery value for it on this transport.
                r.Online = true;
                r.Sleeping = false;
                r.Percent = null;
                r.Level = BatteryLevel.Unknown;
                r.Detail = "蓝牙手柄";
                r.Error = "蓝牙手柄电量不可读";
                r.Raw = "type=0 level=" + info.BatteryLevel;
                return r;
            }

            if (info.BatteryType == 1)
            {
                // Wired: the pad runs off the cable. XInput reports no charge
                // level at all, so 100% would be an invented number. Keep the
                // percentage unknown and let the card say "充电中 · 读不到";
                // a cable is evidence of external power, not of a full cell.
                r.Percent = null;
                r.Level = BatteryLevel.Unknown;
                r.Charging = true;
                r.ChargingKnown = false;
                r.Detail = "XInput 有线 · 充电中";
                r.Raw = "type=1 level=" + info.BatteryLevel;
                return r;
            }

            int? percent = PercentFor(info.BatteryLevel);
            if (!percent.HasValue)
            {
                r.Error = "读数异常";
                r.Raw = "type=" + info.BatteryType + " level=" + info.BatteryLevel;
                return r;
            }

            r.Percent = percent;
            r.Level = BatteryMath.FromPercent(percent.Value);
            r.Detail = "XInput 四档";
            r.Raw = "type=" + info.BatteryType + " level=" + info.BatteryLevel;
            // XInput exposes no charge flag. Type 2/3 means "runs on a
            // battery", not "is discharging": a third-party pad can charge
            // over USB while still reporting type 2/3, so the card must say
            // the state is unknown instead of claiming a discharge.
            r.ChargingKnown = false;
            return r;
        }

        private static int SlotOf(DeviceInfo device)
        {
            string path = device.HidPath;
            if (path == null) return -1;
            const string prefix = "@xinput:";
            if (path.Length <= prefix.Length) return -1;
            if (!path.StartsWith(prefix, StringComparison.Ordinal)) return -1;

            int slot;
            if (!int.TryParse(path.Substring(prefix.Length), out slot)) return -1;
            if (slot < 0 || slot >= MaxSlots) return -1;
            return slot;
        }

        /// <summary>
        /// Middle of each band. XInput refuses to be more precise than this, and
        /// rounding up would make a half-full pad read as nearly full.
        /// </summary>
        private static int? PercentFor(byte level)
        {
            if (level == 3) return 100;
            if (level == 2) return 50;
            if (level == 1) return 20;
            if (level == 0) return 5;
            return null;
        }
    }

    /// <summary>
    /// One slot as seen by a single Discover() pass, plus the activity stamp the
    /// ghost filter keeps across passes. Split out so the filter can be tested
    /// without native XInput calls.
    /// </summary>
    internal class XInputSlotProbe
    {
        public int Slot;
        public uint Packet;
        public bool HasBattery;
        public byte BatteryType;
        public byte BatteryLevel;
        public DateTime LastActivity;
        public bool Stale;
    }

    /// <summary>
    /// XInput1_4 ships with Windows 10+; 1_3 covers 8 and 8.1. Both are probed at
    /// call time rather than at load, so a machine without either simply reports
    /// no gamepads instead of failing to start the app.
    /// </summary>
    internal static class XInputNative
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct BatteryInfo
        {
            public byte BatteryType;
            public byte BatteryLevel;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct State
        {
            public uint PacketNumber;
            public ushort Buttons;
            public byte LeftTrigger;
            public byte RightTrigger;
            public short ThumbLX;
            public short ThumbLY;
            public short ThumbRX;
            public short ThumbRY;
        }

        [DllImport("XInput1_4.dll", EntryPoint = "XInputGetState")]
        private static extern uint GetState14(uint index, out State state);

        [DllImport("XInput1_3.dll", EntryPoint = "XInputGetState")]
        private static extern uint GetState13(uint index, out State state);

        [DllImport("XInput1_4.dll", EntryPoint = "XInputGetBatteryInformation")]
        private static extern uint GetBattery14(uint index, byte devType, out BatteryInfo info);

        [DllImport("XInput1_3.dll", EntryPoint = "XInputGetBatteryInformation")]
        private static extern uint GetBattery13(uint index, byte devType, out BatteryInfo info);

        /// <summary>
        /// ERROR_SUCCESS means the slot is answering; packetNumber is what the
        /// ghost filter watches, because XInput has no serial number and a stale
        /// slot keeps its last counter while a live pad keeps advancing it.
        /// </summary>
        internal static bool TryGetState(int slot, out uint packetNumber)
        {
            packetNumber = 0;
            State state;

            try
            {
                if (GetState14((uint)slot, out state) == 0)
                {
                    packetNumber = state.PacketNumber;
                    return true;
                }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }

            try
            {
                if (GetState13((uint)slot, out state) == 0)
                {
                    packetNumber = state.PacketNumber;
                    return true;
                }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }

            return false;
        }

        internal static bool Battery(int slot, out BatteryInfo info)
        {
            info = new BatteryInfo();
            BatteryInfo scratch;

            try
            {
                if (GetBattery14((uint)slot, 0, out scratch) == 0)
                {
                    info = scratch;
                    return true;
                }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }

            try
            {
                if (GetBattery13((uint)slot, 0, out scratch) == 0)
                {
                    info = scratch;
                    return true;
                }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }

            return false;
        }
    }
}
