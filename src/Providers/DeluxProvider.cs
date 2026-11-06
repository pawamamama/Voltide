using System;
using System.Collections.Generic;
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
    ///   the receiver can replay a cached 0x1A reply after the mouse sleeps.
    ///   A 04 AA 00 AA ... 00 link frame is direct sleep evidence. For normal
    ///   daily use, a 0x1A reply without a 00 link frame is treated as online;
    ///   if the mouse is off and no 00 frame arrives, the known cost is that a
    ///   cached value may be shown. Right after the link comes up the first
    ///   0x1A reply can be all zero; that is "not ready yet", not 0%.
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

        // One bounded HID read window. It is not an online/sleep threshold.
        private const int BatteryWindowMs = 900;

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
                    bool linkDown;
                    byte[] linkFrame;

                    // WriteFile is the path the vendor software uses; keep
                    // SET_REPORT as a fallback for firmware that only takes it.
                    if (!s.Write(cmd, 400) && !s.SetOutputReport(cmd))
                    {
                        r.Online = true;
                        r.Detail = device.ProductId == WiredPid ? "USB 有线" : "2.4G";
                        r.Error = "本轮不可读：发送失败（设备被占用？）";
                        return r;
                    }

                    if (device.ProductId == WirelessPid)
                    {
                        // A 00 link frame is the only direct sleep signal used
                        // here. A 0x1A reply without 00 is treated as online so
                        // normal active use keeps showing the battery level.
                        resp = CollectBattery(s, BatteryWindowMs, out replies,
                                              out linkDown, out linkFrame);
                        if (linkDown)
                        {
                            r.Sleeping = true;
                            r.Detail = "2.4G";
                            r.Raw = Hex(linkFrame);
                            r.Error = "设备休眠";
                            return r;
                        }
                        if (resp == null)
                        {
                            r.Online = true;
                            r.Detail = "2.4G";
                            r.Raw = linkFrame == null ? "" : Hex(linkFrame);
                            r.Error = "本轮不可读：没有电量回复";
                            return r;
                        }
                    }
                    else
                    {
                        // Wired: a single reply is the whole protocol.
                        resp = WaitFor(s, 700);
                        if (resp == null)
                        {
                            r.Online = true;
                            r.Detail = "USB 有线";
                            r.Charging = true;
                            r.ChargingKnown = false;
                            r.Error = "本轮不可读：有线没有电量回复";
                            return r;
                        }
                    }

                    r.Raw = Hex(resp);

                    // First reply after the link comes up is all zeroes.
                    if (IsEmptyPayload(resp))
                    {
                        r.Online = true;
                        r.Error = "设备未就绪";
                        if (device.ProductId == WiredPid)
                        {
                            r.Charging = true;
                            r.ChargingKnown = false;
                            r.Detail = "USB 有线 · 充电中";
                        }
                        else
                        {
                            r.Detail = "2.4G";
                        }
                        return r;
                    }

                    int level = resp[PercentIndex];
                    int chargeByte = resp[ChargingIndex];
                    if (level > 100 || chargeByte > 2)
                    {
                        r.Online = true;
                        r.Percent = null;
                        r.Detail = device.ProductId == WiredPid ? "USB 有线" : "2.4G";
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
                        // A 0x1A reply without a 00 link frame is the daily-use
                        // online reading. Cached values while OFF and no 00 are
                        // the accepted known cost of this product decision.
                        r.Percent = level;
                        r.Level = BatteryMath.FromPercent(level);
                        r.Detail = "2.4G";
                    }
                }
            }
            catch (Exception ex)
            {
                r.Online = true;
                r.Detail = device.ProductId == WiredPid ? "USB 有线" : "2.4G";
                r.Error = "本轮不可读：" + ex.Message;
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
        /// Reads frames for one bounded HID window. A 04 AA 00 AA frame with
        /// byte 8 = 00 is direct link-down evidence. The last 0x1A frame is
        /// this refresh's battery reply.
        /// </summary>
        private static byte[] CollectBattery(
            HidSession s, int windowMs, out int count, out bool linkDown,
            out byte[] linkFrame)
        {
            count = 0;
            linkDown = false;
            linkFrame = null;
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
                    p[3] == 0xAA &&
                    p[8] == 0x00)
                {
                    linkDown = true;
                    linkFrame = p;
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
