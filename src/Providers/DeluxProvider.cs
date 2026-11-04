using System;
using System.Collections.Generic;
using Microsoft.Win32;
using Voltide.Core;
using Voltide.Interop;

namespace Voltide.Providers
{
    /// <summary>
    /// Delux M700 Pro+ 8K mouse. It enumerates as one of two products:
    ///
    ///   320F:228A  "M700 8K 2.4G"   wireless receiver
    ///   320F:2289  "M700 8K wired"  USB cable
    ///
    /// Both expose the same 0xFF1C/0x0092 64-byte battery channel and answer the
    /// same query, so one provider covers both transports. The 0x320F VID is
    /// shared by ATK, Glorious and Lamzu dongles, so this provider matches those
    /// two PIDs (and the "M700" product string when the firmware exposes one)
    /// and nothing else. The two Delux M800 entries (0x258A) are untouched.
    ///
    /// Battery interface: usage page 0xFF1C / usage 0x0092, 64-byte interrupt
    /// in/out (MI_01 collection 4, the last collection on that interface).
    /// The feature collections (0xFF0B 61-byte and 0xFF02 21-byte) reject
    /// HidD_SetFeature on this unit and never answer, so they are not used.
    ///
    /// Protocol, verified on the real dongle on 2026-11-04:
    ///
    ///   query: 64 bytes written with WriteFile on the 0xFF1C handle.
    ///
    ///     query[0] = 0x04  vendor report id
    ///     query[1] = seq   request sequence (the firmware does not echo it)
    ///     query[2] = 0x00
    ///     query[3] = 0x1A  battery opcode
    ///
    ///   reply: 64 bytes read back from the same handle:
    ///
    ///     04 00 00 1A 00 00 00 00 18 00 00 ...
    ///     ^^       ^^             ^^ ^^
    ///     |        |              |  +-- charging flag: 0x00 discharging,
    ///     |        |              |                    0x01 charging,
    ///     |        |              |                    0x02 full (observed at
    ///     |        |              |                    100% while wired)
    ///     |        |              +----- percent (0x18 = 24)
    ///     |        +-------------------- opcode echo
    ///     +----------------------------- report id echo
    ///
    ///   Sending the same frame with marker 0x00 only echoes it back with a
    ///   zero payload (04 01 00 00 00 ...), so 0x1A really is the battery opcode.
    ///   The percent and charging bytes sit at the same offsets as the ATK V75X
    ///   protocol on this VID/usage. Both charging states were verified on this
    ///   unit: 24% discharging (18 00) and 27% with the cable in (1B 01).
    ///
    ///   Wired query, verified 2026-11-04 on 320F:2289:
    ///     TX 04 01 00 1A ...
    ///     RX 04 01 00 1A 00 00 00 00 57 01 ...   (0x57 = 87%, charging)
    ///
    /// Link heartbeat, verified 2026-11-04 on the 2.4G receiver:
    ///   the dongle pushes a 64-byte vendor report every ~340 ms on the same
    ///   interrupt-IN channel, whether the mouse is on or off:
    ///
    ///     04 AA 00 AA 00 00 00 00 FF ...   mouse powered, link up
    ///     04 AA 00 AA 00 00 00 00 00 ...   mouse switched off, link down
    ///
    ///   byte 8 is the link flag. This matters because the dongle CACHES the
    ///   last battery reply: after the mouse is switched off the 0x1A query
    ///   still returns the old 90% byte-for-byte, forever. The heartbeat is
    ///   the only liveness signal on this channel. It is told apart from a
    ///   battery reply by bytes 1 and 3 (0xAA/0xAA vs 0x00/0x1A).
    ///
    ///   Right after the link comes up the first 0x1A reply is an all-zero
    ///   payload (04 00 00 1A 00 ...). That is "not ready yet", not 0%.
    /// </summary>
    public class DeluxProvider : IDeviceProvider
    {
        private const ushort DeluxVid = 0x320F;
        private const ushort WirelessPid = 0x228A;   // "M700 8K 2.4G"
        private const ushort WiredPid = 0x2289;      // "M700 8K wired"
        private const ushort VendorPage = 0xFF1C;
        private const ushort VendorUsage = 0x0092;

        private const int FrameSize = 64;
        private const byte ReportId = 0x04;
        private const byte CmdBattery = 0x1A;

        private const int PercentIndex = 8;
        private const int ChargingIndex = 9;

        // While charging the firmware reports a flattering value (99-100%),
        // not the cell voltage. Above this line the last discharging reading
        // is more trustworthy than the live one.
        private const int ChargingSentinel = 95;

        private static readonly object _historyLock = new object();
        private static readonly Dictionary<string, int> _lastDischarge =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // The wired transport has no real gauge, so the last discharging value
        // must survive a Voltide restart to be useful when the mouse is plugged
        // in before the app starts. HKCU only; no admin rights, no files.
        private const string RegistryPath = @"Software\Voltide\Delux";
        private const string LastDischargeValue = "LastDischarge";

        // Link heartbeat: 04 AA 00 AA ... FF (up) / 00 (down) every ~340 ms.
        private const byte HeartbeatMarker = 0xAA;
        private const int LinkIndex = 8;
        private const int HeartbeatTimeoutMs = 600;

        public string Name { get { return "Delux HID"; } }

        public List<DeviceInfo> Discover(List<HidDeviceInfo> catalog)
        {
            List<DeviceInfo> found = new List<DeviceInfo>();
            Dictionary<string, HidDeviceInfo> candidates = new Dictionary<string, HidDeviceInfo>();

            foreach (HidDeviceInfo h in catalog)
            {
                if (h.VendorId != DeluxVid) continue;
                if (h.ProductId != WirelessPid && h.ProductId != WiredPid) continue;
                if (h.UsagePage != VendorPage) continue;
                if (h.Usage != VendorUsage) continue;
                if (h.InputReportLength != FrameSize) continue;
                if (h.OutputReportLength != FrameSize) continue;
                // Some 0x320F:PID pairs are rebranded; trust the product string
                // when it is present instead of hijacking a different model.
                if (!string.IsNullOrEmpty(h.ProductName) &&
                    h.ProductName.IndexOf("M700", StringComparison.OrdinalIgnoreCase) < 0) continue;

                string key = h.VendorId.ToString("X4") + ":" + h.ProductId.ToString("X4");
                if (!candidates.ContainsKey(key)) candidates.Add(key, h);
            }

            foreach (KeyValuePair<string, HidDeviceInfo> kv in candidates)
            {
                HidDeviceInfo h = kv.Value;

                DeviceInfo d = new DeviceInfo();
                d.Id = "delux-" + kv.Key;
                d.Brand = "Delux";
                d.Model = "M700 Pro+";
                d.Name = "Delux M700 Pro+";
                d.ShortModel = "M700 Pro+";
                d.Kind = DeviceKind.Mouse;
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
            r.Online = false;
            r.Level = BatteryLevel.Unknown;

            try
            {
                byte[] cmd = NewQuery();

                using (HidSession s = new HidSession(device.HidPath, FrameSize, FrameSize))
                {
                    s.Flush(30);

                    // The 0x1A answer is cached by the receiver and keeps coming
                    // after the mouse is switched off. The heartbeat is the only
                    // trustworthy liveness signal on the wireless transport.
                    if (device.ProductId == WirelessPid)
                    {
                        bool linked;
                        byte[] heartbeat;
                        if (TryHeartbeat(s, HeartbeatTimeoutMs, out linked, out heartbeat) && !linked)
                        {
                            r.Sleeping = true;
                            r.Detail = "2.4G";
                            r.Raw = Hex(heartbeat);
                            r.Error = "设备休眠";
                            return r;
                        }
                    }

                    byte[] resp = null;

                    for (int attempt = 0; attempt < 3 && resp == null; attempt++)
                    {
                        if (attempt > 0) System.Threading.Thread.Sleep(120);

                        // WriteFile is the path the vendor software uses; keep
                        // SET_REPORT as a fallback for firmware that only takes it.
                        bool sent = s.Write(cmd, 400) || s.SetOutputReport(cmd);
                        if (!sent)
                        {
                            r.Error = "发送失败（设备被占用？）";
                            return r;
                        }

                        resp = WaitFor(s, 700);
                    }

                    if (resp == null)
                    {
                        r.Sleeping = true;
                        r.Error = "设备休眠";
                        return r;
                    }

                    r.Raw = Hex(resp);

                    // First reply after the link comes up is all zeroes.
                    if (IsEmptyPayload(resp))
                    {
                        r.Sleeping = true;
                        r.Detail = device.ProductId == WiredPid ? "USB 有线" : "2.4G";
                        r.Error = "设备未就绪";
                        return r;
                    }

                    int level = resp[PercentIndex];
                    int chargeByte = resp[ChargingIndex];
                    if (level > 100 || chargeByte > 2)
                    {
                        r.Online = true;
                        r.Percent = null;
                        r.Error = "读数异常";
                        return r;
                    }

                    // 0x01 = charging, 0x02 = full (seen at 100% on the cable).
                    // The 0x01 state reports a flattering 99-100%; the 0x02
                    // state is the device saying it is actually topped up.
                    bool charging = chargeByte == 0x01 || chargeByte == 0x02;
                    bool full = chargeByte == 0x02;
                    string transport = device.ProductId == WiredPid ? "USB 有线" : "2.4G";

                    r.Charging = charging;
                    r.Online = true;
                    r.Detail = transport;
                    r.Percent = level;
                    r.Level = BatteryMath.FromPercent(level);

                    if (!charging && level < ChargingSentinel)
                    {
                        RememberDischarge(device.Id, level);
                    }
                    else if (!full && charging && level >= ChargingSentinel)
                    {
                        // The charging reading is not a measurement. Prefer the
                        // last discharging value; with no history, show nothing
                        // rather than a flattering 99%.
                        int last;
                        if (TryLastDischarge(device.Id, out last) && last < level)
                        {
                            r.Percent = last;
                            r.Level = BatteryMath.FromPercent(last);
                            r.Detail = transport + " · 上次值";
                        }
                        else
                        {
                            r.Percent = null;
                            r.Level = BatteryLevel.Unknown;
                            r.Detail = transport + " · 电量不可读";
                            r.Error = "充电时无可靠电量";
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                r.Error = ex.Message;
            }

            return r;
        }

        private static byte[] NewQuery()
        {
            byte[] cmd = new byte[FrameSize];
            cmd[0] = ReportId;
            cmd[3] = CmdBattery;
            return cmd;
        }

        private static void RememberDischarge(string id, int percent)
        {
            if (percent < 0 || percent > 100) return;

            lock (_historyLock)
            {
                _lastDischarge[id] = percent;
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistryPath))
                {
                    if (key != null) key.SetValue(LastDischargeValue, percent, RegistryValueKind.DWord);
                }
            }
            catch
            {
                // The in-memory value still works for this process.
            }
        }

        private static bool TryLastDischarge(string id, out int percent)
        {
            lock (_historyLock)
            {
                if (_lastDischarge.TryGetValue(id, out percent)) return true;
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegistryPath, false))
                {
                    if (key != null)
                    {
                        object raw = key.GetValue(LastDischargeValue);
                        if (raw != null)
                        {
                            percent = Convert.ToInt32(raw);
                            if (percent >= 0 && percent <= 100)
                            {
                                lock (_historyLock)
                                {
                                    _lastDischarge[id] = percent;
                                }
                                return true;
                            }
                        }
                    }
                }
            }
            catch
            {
                // Unreadable history is the same as no history.
            }

            percent = 0;
            return false;
        }

        /// <summary>All payload bytes zero: the receiver has no reading yet.</summary>
        private static bool IsEmptyPayload(byte[] frame)
        {
            for (int i = PercentIndex; i < frame.Length; i++)
            {
                if (frame[i] != 0) return false;
            }
            return true;
        }

        /// <summary>
        /// Reads the unsolicited link heartbeat. Returns true when one arrived;
        /// connected is byte 8 (0xFF = link up, 0x00 = mouse switched off).
        /// Battery replies and query echoes are ignored while waiting.
        /// </summary>
        private static bool TryHeartbeat(HidSession s, int timeoutMs, out bool connected, out byte[] frame)
        {
            connected = false;
            frame = null;

            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < timeoutMs)
            {
                int remaining = timeoutMs - (int)clock.ElapsedMilliseconds;
                byte[] p = s.Read(Math.Max(1, remaining));
                if (p == null) break;

                if (p.Length > LinkIndex &&
                    p[0] == ReportId &&
                    p[1] == HeartbeatMarker &&
                    p[3] == HeartbeatMarker)
                {
                    frame = p;
                    connected = p[LinkIndex] != 0;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// One frame at a time: zero-payload echoes share the report id but have
        /// marker 0x00, so the marker byte keeps them out of the result.
        /// </summary>
        private static byte[] WaitFor(HidSession s, int timeoutMs)
        {
            for (int i = 0; i < 12; i++)
            {
                byte[] p = s.Read(Math.Max(60, timeoutMs / 4));
                if (p == null) return null;
                if (p.Length > ChargingIndex &&
                    p[0] == ReportId &&
                    p[3] == CmdBattery) return p;
            }
            return null;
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
