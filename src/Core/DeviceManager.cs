using System;
using System.Collections.Generic;
using System.Threading;
using Voltide.Interop;
using Voltide.Providers;

namespace Voltide.Core
{
    public class DeviceSnapshot
    {
        public DeviceInfo Info;
        public DeviceReading Reading;
    }

    /// <summary>
    /// Owns all protocol providers and produces a stable snapshot for the UI.
    /// Refreshing happens on a background thread; the UI only ever reads snapshots.
    /// </summary>
    public class DeviceManager
    {
        private readonly List<IDeviceProvider> _providers = new List<IDeviceProvider>();
        private readonly object _lock = new object();
        private readonly object _refreshLock = new object();
        private List<DeviceSnapshot> _snapshots = new List<DeviceSnapshot>();

        public DeviceManager()
        {
            _providers.Add(new LogitechProvider());
            _providers.Add(new MchoseProvider());
            _providers.Add(new MchoseA7UltraProvider());
            _providers.Add(new VxeProvider());
            _providers.Add(new EweadnProvider());
            _providers.Add(new EweadnA5ProProvider());
            _providers.Add(new DareuA950MouseProvider());
            _providers.Add(new MchoseV9HeadsetProvider());
            _providers.Add(new MchoseK7MouseProvider());
            _providers.Add(new MchoseA5MouseProvider());
            _providers.Add(new AsusRogProvider());
            _providers.Add(new AsusHeadsetProvider());
            _providers.Add(new TaiduProvider());
            _providers.Add(new ImecooProvider());
            _providers.Add(new AtkMouseProvider());
            _providers.Add(new AtkHeadsetProvider());
            _providers.Add(new NuphyProvider());
            _providers.Add(new XInputProvider());
            _providers.Add(new X7MouseProvider());
            _providers.Add(new XiberiaT7Provider());
            _providers.Add(new DualSenseProvider());
            _providers.Add(new RapooProvider());
            _providers.Add(new MchoseV7ProMouseProvider());
            _providers.Add(new MchoseG87V3Provider());
            _providers.Add(new KeychronM6Provider());
            _providers.Add(new SteelSeriesNovaProvider());
            _providers.Add(new AusdomProvider());
            _providers.Add(new AtkKeyboardProvider());
            _providers.Add(new XinmengProvider());
            _providers.Add(new VkM3Provider());
            _providers.Add(new InzoneH5Provider());
            _providers.Add(new ZowieProvider());
            _providers.Add(new AulaSc580SeProvider());
            _providers.Add(new EweadnX87Provider());
            _providers.Add(new FlydigiProvider());
            _providers.Add(new VgnProvider());
            _providers.Add(new LeadjoyProvider());
            _providers.Add(new VgnProvider());
            _providers.Add(new LeadjoyProvider());
            _providers.Add(new LeadjoyProvider());
            _providers.Add(new RazerProvider());
            _providers.Add(new HeadsetProvider());
#if !NO_BLE
            _providers.Add(new BluetoothBatteryProvider());
#endif
        }

        public List<DeviceSnapshot> Snapshot()
        {
            lock (_lock)
            {
                return new List<DeviceSnapshot>(_snapshots);
            }
        }

        /// <summary>Blocking. Safe to call from several threads: calls are serialized.</summary>
        public void Refresh()
        {
            lock (_refreshLock)
            {
                RefreshCore();
            }
        }

        private void RefreshCore()
        {
            List<DeviceSnapshot> next = new List<DeviceSnapshot>();

            // Enumerate once per refresh and share the result. Every provider used to
            // walk the whole HID tree itself, which cost ~400 ms per provider on a
            // machine with a busy USB stack — five providers meant two seconds of
            // identical work.
            List<HidDeviceInfo> catalog;
            try
            {
                catalog = HidNative.Enumerate();
            }
            catch
            {
                catalog = new List<HidDeviceInfo>();
            }

            foreach (IDeviceProvider p in _providers)
            {
                List<DeviceInfo> devices;
                try
                {
                    devices = p.Discover(catalog);
                }
                catch
                {
                    continue;
                }

                foreach (DeviceInfo d in devices)
                {
                    DeviceReading r;
                    try
                    {
                        r = p.Read(d);
                    }
                    catch (Exception ex)
                    {
                        r = new DeviceReading();
                        r.UpdatedAt = DateTime.Now;
                        r.Error = ex.Message;
                        r.Level = BatteryLevel.Unknown;
                    }

                    DeviceSnapshot s = new DeviceSnapshot();
                    s.Info = d;
                    s.Reading = r;
                    next.Add(s);
                }
            }

            // A single physical Node 75 is discovered twice when both its BLE
            // link and its HID channel are present. Collapse it here, before
            // the snapshot leaves the manager, so --test, the tray menu and the
            // panel all see the same card count.
            next = CollapseNode75(next);

            lock (_lock)
            {
                _snapshots = next;
            }
        }

        private const ushort NuphyVendorId = 0x19F5;
        private const ushort Node75DonglePid = 0x2620;
        private const ushort Node75WiredPid = 0x1030;
        private const ushort NuphySharedWiredPid = 0xA011;

        /// <summary>
        /// Node 75 appears on two transports in the same refresh:
        /// BluetoothBatteryProvider (paired BLE name "Node 75 LP-1", real
        /// percentage over 0x180F/0x2A19) and NuphyProvider (VID 0x19F5 HID
        /// channel over the dongle or the cable, which reports no percentage
        /// on this model). Keep one card.
        ///
        /// The match is deliberately narrow: the BLE name must carry the
        /// Node 75 identity and the HID card must be NuPhy vendor 0x19F5, either
        /// on a dedicated Node 75 PID or carrying a Node 75 product string.
        /// Any other BLE device (a headset, a mouse) never has that HID card, so
        /// it cannot be claimed here. With no Node 75 candidate at all the list
        /// is returned untouched. With a single transport the card is still
        /// normalised (stable id, fixed title, cable-inferred charging), so it
        /// looks the same before and after a transport switch.
        /// </summary>
        private static List<DeviceSnapshot> CollapseNode75(List<DeviceSnapshot> input)
        {
            DeviceSnapshot ble;
            DeviceSnapshot dongle;
            DeviceSnapshot wired;
            if (!FindNode75(input, out ble, out dongle, out wired)) return input;

            DeviceSnapshot kept = PickNode75(ble, dongle, wired);
            if (kept == null) return input;

            ApplyNode75Transport(kept, wired != null);
            return KeepSingleNode75(input, kept);
        }

        private static bool FindNode75(
            List<DeviceSnapshot> input,
            out DeviceSnapshot ble,
            out DeviceSnapshot dongle,
            out DeviceSnapshot wired)
        {
            ble = null;
            dongle = null;
            wired = null;

            for (int i = 0; i < input.Count; i++)
            {
                DeviceSnapshot s = input[i];
                if (IsNode75Ble(s))
                {
                    // Multi-Bluetooth keyboards can leave more than one Windows
                    // bond for the same name. Prefer the live one; enumeration
                    // order is not guaranteed to put it first.
                    if (ble == null || (!ble.Reading.Online && s.Reading.Online)) ble = s;
                }
                else if (IsNode75Hid(s))
                {
                    if (IsNode75Dongle(s))
                    {
                        if (dongle == null) dongle = s;
                    }
                    else if (wired == null)
                    {
                        wired = s;
                    }
                }
            }

            return ble != null || dongle != null || wired != null;
        }

        private static DeviceSnapshot PickNode75(
            DeviceSnapshot ble, DeviceSnapshot dongle, DeviceSnapshot wired)
        {
            // A live Bluetooth link is the only channel that carries a real
            // percentage on this model. Without it, keep 2.4G, then the cable.
            if (ble != null && ble.Reading != null && ble.Reading.Online) return ble;
            if (dongle != null) return dongle;
            if (wired != null) return wired;

            // Only a paired-but-sleeping BLE keyboard is left. It must keep its
            // card: BluetoothBatteryProvider reports Online = false / Sleeping =
            // true on purpose, so the card goes grey ("设备休眠中") instead of
            // vanishing when the keyboard powers down on the Bluetooth transport.
            return ble;
        }

        private static void ApplyNode75Transport(DeviceSnapshot kept, bool cable)
        {
            // The cable is power, not a data source: charging becomes true
            // while the percentage still comes from the live channel.
            if (cable && kept.Reading != null)
            {
                kept.Reading.Charging = true;
                kept.Reading.ChargingKnown = false;
            }

            DeviceInfo info = kept.Info;
            if (info == null) return;

            // One stable id keeps the card from jumping between transports when
            // the keyboard switches Bluetooth / 2.4G / cable.
            info.Id = "nuphy-node75";

            // The BLE card carries the advertised name as its Brand and leaves
            // Model empty, while the HID card says "NuPhy" / the product string.
            // Pin all display fields so the title does not change on a switch.
            info.Name = "NuPhy Node 75";
            info.Brand = "NuPhy";
            info.Model = "Node 75";
            info.ShortModel = "Node 75";
            info.Kind = DeviceKind.Keyboard;
        }

        private static List<DeviceSnapshot> KeepSingleNode75(
            List<DeviceSnapshot> input, DeviceSnapshot kept)
        {
            List<DeviceSnapshot> result = new List<DeviceSnapshot>(input.Count);
            bool placed = false;

            for (int i = 0; i < input.Count; i++)
            {
                DeviceSnapshot s = input[i];
                if (!IsNode75Card(s))
                {
                    result.Add(s);
                    continue;
                }
                if (placed) continue;
                result.Add(kept);
                placed = true;
            }

            return result;
        }

        private static bool IsNode75BleName(DeviceSnapshot s)
        {
            if (s == null || s.Info == null || s.Reading == null) return false;
            if (s.Info.ProviderName != "Bluetooth GATT") return false;
            return LooksLikeNode75(s.Info.Name);
        }

        private static bool IsNode75Ble(DeviceSnapshot s)
        {
            if (!IsNode75BleName(s)) return false;

            // A device that explicitly has no 0x180F cannot supply a battery
            // reading, so it is never the kept card. It is still swept when
            // the HID side proves the same keyboard is present (IsNode75Card).
            return !Contains(s.Reading.Error, "未提供电池服务");
        }

        private static bool IsNode75Card(DeviceSnapshot s)
        {
            return IsNode75BleName(s) || IsNode75Hid(s);
        }

        private static bool IsNode75Hid(DeviceSnapshot s)
        {
            if (s == null || s.Info == null) return false;
            if (s.Info.ProviderName != "NuPhy HID") return false;
            if (s.Info.VendorId != NuphyVendorId) return false;

            // The dedicated Node 75 PIDs identify the model even when the USB
            // product string is generic (which CleanProduct turns into null).
            // 0xA011 is shared by every NuPhy keyboard, so it can only be
            // claimed by name.
            if (s.Info.ProductId == Node75DonglePid ||
                s.Info.ProductId == Node75WiredPid) return true;
            if (Contains(s.Info.HidPath, "pid_2620") ||
                Contains(s.Info.HidPath, "pid_1030")) return true;

            return LooksLikeNode75(s.Info.Name) || LooksLikeNode75(s.Info.Model);
        }

        private static bool IsNode75Dongle(DeviceSnapshot s)
        {
            if (s == null || s.Info == null) return false;

            // Known PIDs win over the transport label: on a wired interface
            // the mode probe can still answer "2.4G" on some firmware.
            if (s.Info.ProductId == Node75DonglePid || Contains(s.Info.HidPath, "pid_2620"))
                return true;
            if (s.Info.ProductId == Node75WiredPid ||
                s.Info.ProductId == NuphySharedWiredPid ||
                Contains(s.Info.HidPath, "pid_1030") ||
                Contains(s.Info.HidPath, "pid_a011"))
                return false;

            return s.Reading != null && Contains(s.Reading.Detail, "2.4G");
        }

        private static bool LooksLikeNode75(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            // "Node 75 LP" and "Node75" are the same model.
            return value.Replace(" ", "").IndexOf("Node75", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool Contains(string value, string needle)
        {
            return !string.IsNullOrEmpty(value) &&
                   value.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
