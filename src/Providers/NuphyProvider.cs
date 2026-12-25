using System;
using System.Collections.Generic;
using Voltide.Core;
using Voltide.Interop;

namespace Voltide.Providers
{
    /// <summary>
    /// NuPhy keyboards over their 65-byte configuration channel.
    ///
    /// Protocol ported from FerrisPulse (src/Hardware/NuphyDeviceHelper.cs):
    ///
    ///   Frame — 65 bytes, report id 0:
    ///     [0]     = 0x00
    ///     [1]     = 0x55        start mark
    ///     [2]     = command
    ///     [3]     = 0x00
    ///     [4]     = checksum: 8-bit sum of bytes [5..64]
    ///     [5]     = payload length
    ///     [6..7]  = offset, little endian
    ///     [8]     = 0x00
    ///     [9..64] = payload
    ///
    ///   Reply — device data at offset N lands in reply[9 + N].
    ///     reply[1] is 0xAA or 0x55, reply[2] echoes the command.
    ///
    ///   Step 1 — 0x04, offset 0, len 16: reply[9] is the active profile
    ///     (0 = wired, 1 = 2.4G, 2 = BT1, 3 = BT2).
    ///   Step 2 — 0x05, offset profile*64 + 32, len 1: on a verified model
    ///     reply[9] &amp; 0x7F is the battery percentage.
    ///
    /// The profile block layout (64 bytes per profile, battery at +32) is a
    /// reverse-engineering of the Air/Halo generation. It has NOT been verified
    /// on a Node 75, nor on any model outside the verified list (Air/Halo,
    /// Field75, WH80), so those channels report "unreadable" instead of a
    /// number: a wrong percentage is worse than none. Only the BLE
    /// 0x180F/0x2A19 channel supplies a real value for the Node 75.
    /// </summary>
    public class NuphyProvider : IDeviceProvider
    {
        private const ushort NuphyVid = 0x19F5;
        private const ushort WiredPid = 0xA011;      // shared by every NuPhy keyboard
        private const ushort Node75WiredPid = 0x1030;
        private const ushort DonglePid = 0x2620;     // "Node 75 LP Dongle"
        private const int FrameSize = 65;

        private const byte CmdMode = 0x04;
        private const byte CmdBattery = 0x05;
        private const byte ModeLen = 16;
        private const byte BatteryLen = 1;

        private const int PayloadIndex = 9;
        private const int ModeBlockSize = 64;
        private const int BatteryInBlock = 32;
        private const int MaxPercent = 100;

        private const int WriteTimeoutMs = 500;
        private const int ReplyTimeoutMs = 300;
        private const int RetryDelayMs = 120;

        public string Name { get { return "NuPhy HID"; } }

        public List<DeviceInfo> Discover(List<HidDeviceInfo> catalog)
        {
            List<DeviceInfo> found = new List<DeviceInfo>();
            if (catalog == null) return found;

            Dictionary<string, HidDeviceInfo> best = new Dictionary<string, HidDeviceInfo>();
            Dictionary<string, bool> wiredByKey = new Dictionary<string, bool>();

            foreach (HidDeviceInfo h in catalog)
            {
                if (h == null || string.IsNullOrEmpty(h.Path)) continue;
                if (h.InputReportLength != FrameSize) continue;
                if (h.OutputReportLength != FrameSize) continue;
                if (!IsNuphy(h)) continue;

                string key = h.VendorId.ToString("X4") + ":" + h.ProductId.ToString("X4");
                bool wired = IsWired(h.ProductId, h.Path);

                if (!best.ContainsKey(key))
                {
                    best.Add(key, h);
                    wiredByKey.Add(key, wired);
                    continue;
                }

                // Prefer the wired interface, then the mi_01 collection; keep
                // the first one otherwise. This mirrors FerrisPulse's endpoint
                // selection so a keyboard exposing several command collections
                // still produces one card.
                HidDeviceInfo cur = best[key];
                if ((wired && !wiredByKey[key]) ||
                    (wired == wiredByKey[key] && IsMi01(h.Path) && !IsMi01(cur.Path)))
                {
                    best[key] = h;
                    wiredByKey[key] = wired;
                }
            }

            foreach (KeyValuePair<string, HidDeviceInfo> kv in best)
            {
                HidDeviceInfo h = kv.Value;

                DeviceInfo d = new DeviceInfo();
                d.Id = "nuphy-" + kv.Key;
                d.Brand = "NuPhy";
                d.Model = ResolveModel(h.ProductId, h.ProductName);
                d.Name = "NuPhy " + d.Model;
                d.ShortModel = d.Model;
                d.Kind = DeviceKind.Keyboard;
                d.VendorId = h.VendorId;
                d.ProductId = h.ProductId;
                d.HidPath = h.Path;
                d.ProviderName = Name;
                found.Add(d);
            }

            return found;
        }

        public DeviceReading Read(DeviceInfo device)
        {
            DeviceReading r = new DeviceReading();
            r.UpdatedAt = DateTime.Now;
            r.Level = BatteryLevel.Unknown;
            r.Online = false;

            if (device == null || string.IsNullOrEmpty(device.HidPath))
            {
                r.Error = "设备路径为空";
                return r;
            }

            bool wired = IsWired(device.ProductId, device.HidPath);

            try
            {
                using (HidSession s = new HidSession(device.HidPath, FrameSize, FrameSize))
                {
                    s.Flush(30);

                    bool sentAny = false;
                    byte[] modeResp = Query(s, CmdMode, 0, ModeLen, 3, out sentAny);
                    if (modeResp == null)
                    {
                        if (!sentAny)
                        {
                            r.Error = "发送失败（设备被占用？）";
                        }
                        else
                        {
                            r.Sleeping = true;
                            r.Error = "设备休眠";
                        }
                        return r;
                    }

                    int mode = modeResp[PayloadIndex];
                    if (mode < 0 || mode > 3) mode = 1;

                    // Detail names the transport, nothing else. The Node 75
                    // dongle answers the mode probe with 0 even in wireless
                    // mode, so the PID decides before the reply does - and a 0
                    // from a dongle must not be read as "the cable is in" and
                    // turned into an inferred charging state.
                    bool dongle = IsDongle(device);
                    if (!dongle && mode == 0) wired = true;

                    r.Detail = dongle ? "2.4G" : ModeText(mode);

                    bool sent2 = false;
                    ushort battOffset = (ushort)(mode * ModeBlockSize + BatteryInBlock);
                    byte[] batt = Query(s, CmdBattery, battOffset, BatteryLen, 2, out sent2);

                    if (batt == null)
                    {
                        // The keyboard answered the mode probe, so it is awake;
                        // only the battery read failed. On the cable the card
                        // can still say "充电中 · 读不到".
                        r.Online = true;
                        if (wired)
                        {
                            r.Charging = true;
                            r.ChargingKnown = false;
                        }
                        r.Error = sent2 ? "电量读取失败" : "发送失败（设备被占用？）";
                        return r;
                    }

                    r.Raw = Hex(batt);

                    // The profile-block layout (battery at mode*64+32) was only
                    // verified on the Air/Halo generation. On a Node 75 - and on
                    // any model this provider cannot vouch for - the byte there
                    // must never become a percentage: a layout difference would
                    // turn an unrelated field into a plausible-looking value.
                    // Keep the raw reply for diagnostics and report the channel
                    // as unreadable; the BLE 0x180F channel is the only source
                    // of a real number on those models.
                    if (!HasVerifiedBatteryLayout(device))
                    {
                        r.Online = true;
                        r.Percent = null;
                        r.Level = BatteryLevel.Unknown;
                        if (wired)
                        {
                            r.Charging = true;
                            r.ChargingKnown = false;
                        }
                        r.Error = "电量不可读（该通道未验证）";
                        return r;
                    }

                    int pct = batt[PayloadIndex] & 0x7F;

                    // Even on a verified model an all-zero payload is not a real
                    // 0%: the keyboard is powered and typing. Report "unreadable"
                    // instead of a number, so the card never shows a fabricated
                    // value. A truly empty battery cannot be distinguished here;
                    // the keyboard shuts off at that point rather than reporting 0.
                    if (pct <= 0 || pct > MaxPercent)
                    {
                        r.Online = true;
                        r.Percent = null;
                        if (wired)
                        {
                            r.Charging = true;
                            r.ChargingKnown = false;
                        }
                        r.Error = pct <= 0 ? "电量不可读（该通道返回空值）" : "读数异常";
                        return r;
                    }

                    r.Percent = pct;
                    r.Level = BatteryMath.FromPercent(pct);
                    r.Online = true;
                    // NuPhy exposes no charge bit on this channel. Only the
                    // cable being present is evidence of charging; a full
                    // reading just means the battery is full.
                    r.Charging = wired;
                    r.ChargingKnown = false;
                }
            }
            catch (Exception ex)
            {
                r.Error = ex.Message;
            }

            return r;
        }

        /// <summary>
        /// Sends one command and returns the first reply that echoes it.
        /// sentAny tells the caller whether the write itself ever succeeded,
        /// which separates "device busy" from "device asleep".
        /// </summary>
        private static byte[] Query(HidSession s, byte cmd, ushort offset, byte len, int attempts, out bool sentAny)
        {
            sentAny = false;
            byte[] frame = BuildFrame(cmd, offset, len, null);

            for (int attempt = 0; attempt < attempts; attempt++)
            {
                if (attempt > 0) System.Threading.Thread.Sleep(RetryDelayMs);

                bool sent = s.Write(frame, WriteTimeoutMs);
                if (!sent) sent = s.SetOutputReport(frame);
                if (!sent) continue;

                sentAny = true;
                byte[] resp = WaitFor(s, cmd, ReplyTimeoutMs);
                if (resp != null) return resp;
            }

            return null;
        }

        private static byte[] WaitFor(HidSession s, byte cmd, int timeoutMs)
        {
            int slices = 6;
            int sliceMs = timeoutMs / slices;
            if (sliceMs < 50) sliceMs = 50;

            for (int i = 0; i < slices; i++)
            {
                byte[] p = s.Read(sliceMs);
                if (p == null) continue;
                if (p.Length > PayloadIndex &&
                    (p[1] == 0xAA || p[1] == 0x55) &&
                    p[2] == cmd)
                {
                    return p;
                }
            }

            return null;
        }

        private static byte[] BuildFrame(byte cmd, ushort offset, byte len, byte[] payload)
        {
            byte[] pkt = new byte[FrameSize];
            pkt[0] = 0x00;
            pkt[1] = 0x55;
            pkt[2] = cmd;
            pkt[3] = 0x00;
            pkt[5] = len;
            pkt[6] = (byte)(offset & 0xFF);
            pkt[7] = (byte)((offset >> 8) & 0xFF);
            pkt[8] = 0x00;

            if (payload != null)
            {
                for (int i = 0; i < payload.Length && (PayloadIndex + i) < FrameSize; i++)
                {
                    pkt[PayloadIndex + i] = payload[i];
                }
            }

            byte sum = 0;
            for (int i = 5; i < FrameSize; i++) sum = (byte)(sum + pkt[i]);
            pkt[4] = sum;

            return pkt;
        }

        private static bool IsNuphy(HidDeviceInfo h)
        {
            if (h.VendorId == NuphyVid) return true;
            return Contains(h.Path, "vid_19f5") ||
                   Contains(h.Path, "nuphy") ||
                   Contains(h.ProductName, "nuphy") ||
                   Contains(h.Manufacturer, "nuphy") ||
                   Contains(h.ProductName, "wh80");
        }

        private static bool IsWired(ushort pid, string path)
        {
            return pid == WiredPid || pid == Node75WiredPid ||
                   Contains(path, "pid_a011") || Contains(path, "pid_1030");
        }

        private static bool IsDongle(DeviceInfo d)
        {
            return d.ProductId == DonglePid || Contains(d.HidPath, "pid_2620");
        }

        /// <summary>
        /// True only for a model whose profile block was actually verified:
        /// the Air/Halo generation and the WH80 (FerrisPulse's table). The
        /// Node 75 is deliberately excluded, and so is every unknown model, so
        /// a byte from an unverified offset can never be shown as a percentage.
        /// </summary>
        private static bool HasVerifiedBatteryLayout(DeviceInfo device)
        {
            if (device == null) return false;
            if (device.ProductId == Node75WiredPid ||
                device.ProductId == DonglePid) return false;
            if (LooksLikeNode75(device.Model) ||
                LooksLikeNode75(device.Name)) return false;

            if (IsVerifiedPid(device.ProductId)) return true;
            return IsVerifiedModelName(device.Model);
        }

        private static bool IsVerifiedPid(ushort pid)
        {
            switch (pid)
            {
                case 0x8F01:   // WH80
                case 0x8F02:   // Air75 V2
                case 0x8F03:   // Air96 V2
                case 0x8F04:   // Air60 V2
                case 0x8F05:   // Halo75 V2
                case 0x8F06:   // Halo96 V2
                case 0x8F07:   // Field75
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsVerifiedModelName(string model)
        {
            if (string.IsNullOrEmpty(model)) return false;
            if (model.StartsWith("Air", StringComparison.OrdinalIgnoreCase)) return true;
            if (model.StartsWith("Halo", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(model, "WH80", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(model, "Field75", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool LooksLikeNode75(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return value.Replace(" ", "").IndexOf("Node75", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsMi01(string path)
        {
            return Contains(path, "mi_01");
        }

        private static bool Contains(string s, string needle)
        {
            return !string.IsNullOrEmpty(s) &&
                   s.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Transport label only (one slot on the card). Mode 2 and 3 are the two
        /// Bluetooth slots and both simply mean "蓝牙"; the slot number is not a
        /// transport.
        /// </summary>
        private static string ModeText(int mode)
        {
            if (mode == 0) return "USB 有线";
            if (mode == 1) return "2.4G";
            if (mode == 2 || mode == 3) return "蓝牙";
            return "无线";
        }

        /// <summary>
        /// The product string is more accurate than the PID table (the wired
        /// PID 0xA011 is shared by every NuPhy keyboard), so it wins when it
        /// carries something specific. Generic USB strings fall back to the
        /// PID table. 0xA011 is shared, so it deliberately has no model of its
        /// own: claiming "WH80" there would mislabel a Node 75 on the cable.
        /// </summary>
        private static string ResolveModel(ushort pid, string productName)
        {
            string cleaned = CleanProduct(productName);
            if (!string.IsNullOrEmpty(cleaned)) return cleaned;

            switch (pid)
            {
                case 0x1030: return "Node 75";
                case 0x2620: return "Node 75";
                case 0x8F01: return "WH80";
                case 0x8F02: return "Air75 V2";
                case 0x8F03: return "Air96 V2";
                case 0x8F04: return "Air60 V2";
                case 0x8F05: return "Halo75 V2";
                case 0x8F06: return "Halo96 V2";
                case 0x8F07: return "Field75";
                default: return "无线键盘";
            }
        }

        private static string CleanProduct(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;

            s = s.Replace("\0", "").Trim();

            int dongle = s.IndexOf("Dongle", StringComparison.OrdinalIgnoreCase);
            if (dongle >= 0) s = s.Substring(0, dongle).Trim();

            if (s.StartsWith("NuPhy", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(5).Trim();

            if (s.Length == 0) return null;
            if (IsGenericName(s)) return null;

            return s;
        }

        private static bool IsGenericName(string s)
        {
            string[] generic = new string[]
            {
                "USB Receiver", "Receiver", "Keyboard", "HID Keyboard Device",
                "USB Composite Device", "USB Input Device", "USB 输入设备"
            };

            for (int i = 0; i < generic.Length; i++)
            {
                if (string.Equals(s, generic[i], StringComparison.OrdinalIgnoreCase)) return true;
            }

            return false;
        }

        private static string Hex(byte[] b)
        {
            if (b == null) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < b.Length; i++)
            {
                sb.Append(b[i].ToString("X2"));
                sb.Append(' ');
            }
            return sb.ToString().Trim();
        }
    }
}
