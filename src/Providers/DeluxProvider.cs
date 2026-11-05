using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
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
    /// Liveness, verified 2026-11-05 on the 2.4G receiver:
    ///   this firmware does NOT push the ~340 ms heartbeat reliably; a
    ///   long-idle dongle sends none (probe: 0 in 8 s, mouse connected). What
    ///   it does do is repeat the 0x1A frame every ~2.4 s after a query, but
    ///   ONLY while the mouse's RF link is up:
    ///
    ///     mouse on:  reply at ~1 ms, then another at ~2.4 s, ~4.8 s, ...
    ///     mouse off: a single cached reply at ~1 ms, nothing after it
    ///
    ///   The provider waits ~0.9 s for a 00 heartbeat and otherwise trusts the
    ///   0x1A reply: rejecting it would mark a connected mouse as 设备休眠中,
    ///   which is worse. There is no reliable off signal on this firmware
    ///   (probe: no heartbeat in 8 s, feature reports err 87), so a powered-off
    ///   mouse can replay its last value. As a best effort the provider also
    ///   marks the card asleep after 3 minutes with an unchanged frame AND no
    ///   system input; actively using the PC keeps it online.
    ///   Right after the link comes up the first 0x1A reply can be all zero
    ///   (04 00 00 1A 00 ...); that is "not ready yet", not 0%.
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

        // A heartbeat, when this firmware sends one at all, arrives every
        // ~340 ms. One short window is enough to catch a 00 link-down frame;
        // the immediate 0x1A reply is used regardless.
        private const int BatteryWindowMs = 900;

        // This firmware has no reliable on/off signal: a powered-off mouse
        // replays its last 0x1A frame and sends no heartbeat. After this long
        // with an unchanged frame AND no user input, treat it as asleep.
        private const int StaleAfterMs = 180000;
        private const int SystemIdleLimitMs = 180000;

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        private static readonly object _stateLock = new object();
        private static readonly Dictionary<string, string> _lastRaw =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> _lastChange =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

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

                    byte[] resp;
                    int replies;

                    // WriteFile is the path the vendor software uses; keep
                    // SET_REPORT as a fallback for firmware that only takes it.
                    if (!s.Write(cmd, 400) && !s.SetOutputReport(cmd))
                    {
                        r.Error = "发送失败（设备被占用？）";
                        return r;
                    }

                    if (device.ProductId == WirelessPid)
                    {
                        // A 00 heartbeat is a definitive "link down". When the
                        // dongle sends no heartbeat at all (this firmware stops
                        // the cadence after a long idle), trust the battery
                        // reply: a powered-off mouse replays the cached value,
                        // but refusing the reading turns a connected mouse into
                        // 设备休眠中, which is worse.
                        bool linkDown;
                        resp = CollectBattery(s, BatteryWindowMs, out replies, out linkDown);
                        if (resp == null || linkDown)
                        {
                            r.Sleeping = true;
                            r.Detail = "2.4G";
                            r.Raw = resp == null ? "" : Hex(resp);
                            r.Error = "设备休眠";
                            return r;
                        }
                    }
                    else
                    {
                        // Wired: a single reply is the whole protocol.
                        resp = WaitFor(s, 700);
                        if (resp == null)
                        {
                            r.Sleeping = true;
                            r.Error = "设备休眠";
                            return r;
                        }
                    }

                    r.Raw = Hex(resp);

                    // First reply after the link comes up is all zeroes.
                    if (IsEmptyPayload(resp))
                    {
                        r.Detail = device.ProductId == WiredPid ? "USB 有线" : "2.4G";
                        r.Error = "设备未就绪";
                        if (device.ProductId == WiredPid)
                        {
                            // A cabled mouse is powered and connected; an
                            // all-zero answer means "not ready yet", not asleep.
                            r.Online = true;
                            r.Charging = true;
                            r.ChargingKnown = false;
                            r.Detail = "USB 有线 · 充电中";
                        }
                        else
                        {
                            r.Sleeping = true;
                        }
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
                    bool charging = chargeByte == 0x01 || chargeByte == 0x02;
                    bool wired = device.ProductId == WiredPid;

                    r.Online = true;
                    r.Charging = charging;

                    if (wired)
                    {
                        // The wired transport has no real gauge: the firmware
                        // reports 99-100% whenever the cable is in, so show
                        // "charging, unreadable" instead of a made-up number.
                        r.Percent = null;
                        r.Level = BatteryLevel.Unknown;
                        r.Charging = true;
                        r.ChargingKnown = false;
                        r.Detail = "USB 有线 · 充电中";
                        r.Error = "有线模式读不到电量";
                    }
                    else
                    {
                        if (IsStale(device.Id, level, chargeByte))
                        {
                            r.Online = false;
                            r.Sleeping = true;
                            r.Detail = "2.4G";
                            r.Error = "无新数据（可能已关闭）";
                            return r;
                        }

                        // 2.4G reports the real cell level, charging or not.
                        // The charge byte is a valid reading; the stale check
                        // above only covers the "no on/off signal" case.
                        r.Percent = level;
                        r.Level = BatteryMath.FromPercent(level);
                        r.Detail = "2.4G";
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

        private static bool IsStale(string id, int level, int chargeByte)
        {
            string raw = level + ":" + chargeByte;
            DateTime now = DateTime.Now;
            DateTime changed;

            lock (_stateLock)
            {
                string previous;
                if (!_lastRaw.TryGetValue(id, out previous) || previous != raw)
                {
                    _lastRaw[id] = raw;
                    _lastChange[id] = now;
                    return false;
                }

                if (!_lastChange.TryGetValue(id, out changed)) changed = now;
            }

            if ((now - changed).TotalMilliseconds < StaleAfterMs) return false;
            return SystemIdleMs() >= SystemIdleLimitMs;
        }

        private static int SystemIdleMs()
        {
            LASTINPUTINFO info = new LASTINPUTINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref info)) return 0;
            return unchecked(Environment.TickCount - (int)info.dwTime);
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
        /// Reads 0x1A replies for the window and returns the last one. count is
        /// how many arrived. linkDown is set when a 04 AA ... 00 heartbeat is
        /// seen; that remains the only definitive "mouse is off" signal.
        /// </summary>
        private static byte[] CollectBattery(
            HidSession s, int windowMs, out int count, out bool linkDown)
        {
            count = 0;
            linkDown = false;
            byte[] last = null;

            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < windowMs)
            {
                int remaining = windowMs - (int)clock.ElapsedMilliseconds;
                byte[] p = s.Read(Math.Max(1, remaining));
                if (p == null) break;

                if (p.Length > 8 &&
                    p[0] == ReportId &&
                    p[1] == 0xAA &&
                    p[3] == 0xAA)
                {
                    if (p[8] == 0) linkDown = true;
                    continue;
                }

                if (p.Length > ChargingIndex &&
                    p[0] == ReportId &&
                    p[3] == CmdBattery)
                {
                    count++;
                    last = p;
                }
            }

            return last;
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
