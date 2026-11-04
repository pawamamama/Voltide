using System;
using System.Collections.Generic;
using Voltide.Core;
using Voltide.Interop;

namespace Voltide.Providers
{
    /// <summary>
    /// AULA (狼蛛) F87 Pro 2.4G keyboards.
    ///
    /// The F87 Pro ships with a dongle that shares MCHOSE's USB id
    /// (3554:FA09, product string "2.4G Wireless Receiver"). The frame
    /// format is the MCHOSE one as well:
    ///
    ///   20-byte frame, first byte 0x13 (report id), sent with SET_REPORT,
    ///   answered on the interrupt-IN endpoint.
    ///
    ///   frame[0]      = 0x13
    ///   frame[1]      = command (0x4A = battery)
    ///   frame[2..3]   = 0x01 0x00
    ///   frame[19]     = checksum = sum(frame[0..18]) &amp; 0xFF
    ///
    ///   Reply: 13 4A 01 00 02 64 01 ... C5
    ///                        ^^ ^^ ^^
    ///                        |  |  +-- frame[6] high nibble = charge status
    ///                        |  +----- percent (0x64 = 100)
    ///                        +-------- payload length (2)
    ///
    /// Verified on real hardware 2026-11-04: the dongle answers 0x4A with
    /// 64 (100%). Commands 0x15/0x54/0x1A used by the official AULA driver
    /// are rejected by this dongle; only the 0x13 family works.
    ///
    /// 0x4A stays pinned at 100 even after an hour of RGB use. The 0x44
    /// status block answers with 10 packets (`13 44 0A seq len payload ...`);
    /// the last packet (sequence 9) carries two payload bytes and the first
    /// one read 0x5A (90%) under the same conditions. The provider therefore
    /// prefers 0x44 packet 9 byte 5 when 0x4A says 100. That offset is
    /// inferred from live frames, not confirmed by the vendor tool, so the
    /// card labels it "状态块". See docs/bugs/known-issues.md KI-13.
    ///
    /// Isolation: the official AULA driver cannot tell AULA and MCHOSE
    /// dongles apart either (both are 3554:FA09 "2.4G Wireless Receiver").
    /// This provider therefore requires the extra vendor feature collection
    /// (usage FF04/0002, 8-byte feature report) that the F87 Pro dongle
    /// exposes, and is registered before MchoseProvider. A MCHOSE receiver
    /// with the same fingerprint would be labelled AULA — see
    /// docs/bugs/known-issues.md.
    /// </summary>
    public class AulaProvider : IDeviceProvider
    {
        private const ushort AulaVid = 0x3554;
        private const ushort AulaPid = 0xFA09;
        private const ushort WiredVid = 0x258A;
        private const ushort WiredPid = 0x010C;
        private const byte ReportId = 0x13;
        private const byte CmdBattery = 0x4A;
        private const byte CmdStatus = 0x44;
        private const int StatusBatterySeq = 9;
        private const int StatusPayloadIndex = 5;

        public string Name { get { return "AULA HID"; } }

        /// <summary>Devices seen in wired mode during the last Discover call.</summary>
        private readonly HashSet<string> _wired = new HashSet<string>();

        public List<DeviceInfo> Discover(List<HidDeviceInfo> catalog)
        {
            List<DeviceInfo> found = new List<DeviceInfo>();
            _wired.Clear();

            HidDeviceInfo channel = null;
            bool hasVendorFeature = false;
            bool wiredKeyboardPresent = false;

            foreach (HidDeviceInfo h in catalog)
            {
                if (h.VendorId == WiredVid && h.ProductId == WiredPid)
                {
                    wiredKeyboardPresent = true;
                    continue;
                }

                if (h.VendorId != AulaVid || h.ProductId != AulaPid) continue;

                if (h.UsagePage == 0xFF02 && h.InputReportLength == 20 && h.OutputReportLength == 20)
                    channel = h;

                // F87 Pro dongle also exposes a small feature-only vendor
                // collection; MCHOSE receivers do not (assumption, documented).
                if (h.UsagePage == 0xFF04 && h.FeatureReportLength > 0)
                    hasVendorFeature = true;
            }

            if (channel == null || !hasVendorFeature) return found;

            DeviceInfo d = new DeviceInfo();
            d.Id = string.Format("aula-{0:X4}:{1:X4}", channel.VendorId, channel.ProductId);
            d.Brand = "AULA";
            d.Model = "F87 Pro";
            d.Name = "AULA F87 Pro";
            d.Kind = DeviceKind.Keyboard;
            d.VendorId = channel.VendorId;
            d.ProductId = channel.ProductId;
            d.HidPath = channel.Path;
            d.ProviderName = Name;

            // In wired mode the keyboard re-enumerates as 258A:010C while the
            // dongle stays plugged in, so the RF link is down and 0x4A times
            // out. The card is still claimed here on purpose: that hides it
            // behind the same-path dedup in DeviceManager instead of letting
            // MchoseProvider adopt the receiver and show a grey "asleep" card.
            // Read() then reports the wired transport with no percentage.
            if (wiredKeyboardPresent) _wired.Add(d.Id);

            found.Add(d);
            return found;
        }

        public DeviceReading Read(DeviceInfo d)
        {
            DeviceReading r = new DeviceReading();
            r.UpdatedAt = DateTime.Now;
            r.Online = false;
            r.Level = BatteryLevel.Unknown;

            // Wired mode: the wired channel has no battery command at all. Keep
            // the card online with no percentage so the panel says "USB 有线 ·
            // 仅充电状态" instead of a fabricated level. Charging is inferred
            // from the cable, not measured by the protocol.
            if (_wired.Contains(d.Id))
            {
                r.Online = true;
                r.Percent = null;
                r.Charging = true;
                r.ChargingKnown = false;
                r.Detail = "USB 有线 · 仅充电状态";
                r.Error = "有线模式不提供电量";
                return r;
            }

            try
            {
                byte[] cmd = new byte[20];
                cmd[0] = ReportId;
                cmd[1] = CmdBattery;
                cmd[2] = 0x01;
                cmd[3] = 0x00;
                cmd[19] = Checksum(cmd);

                using (HidSession s = new HidSession(d.HidPath, 20, 20))
                {
                    s.Flush(30);

                    byte[] resp = null;

                    for (int attempt = 0; attempt < 3 && resp == null; attempt++)
                    {
                        if (attempt > 0) System.Threading.Thread.Sleep(120);

                        if (!s.SetOutputReport(cmd))
                        {
                            r.Error = "发送失败（设备被占用？）";
                            return r;
                        }

                        resp = WaitFor(s, 450);
                    }

                    if (resp == null)
                    {
                        r.Sleeping = true;
                        r.Error = "设备休眠";
                        return r;
                    }

                    r.Raw = Hex(resp);

                    int level;
                    bool charging;
                    if (!TryParseBattery(resp, out level, out charging))
                    {
                        r.Error = "电量回复无效";
                        return r;
                    }

                    r.Percent = level;
                    r.Level = BatteryMath.FromPercent(level);
                    r.Online = true;
                    r.Charging = charging;
                    r.Detail = "2.4G";

                    // 0x4A stays pinned at 100 on this dongle even after hours
                    // of RGB use. The 0x44 status block carries a second level
                    // (packet 9, first payload byte); use it when it is a
                    // plausible percentage. This offset is inferred rather
                    // than confirmed by the vendor tool, hence the label.
                    if (level >= 100)
                    {
                        // Release the 0x4A handle before opening the status one.
                        s.Dispose();

                        int statusLevel;
                        if (TryReadStatusBattery(d.HidPath, out statusLevel) &&
                            statusLevel > 0 && statusLevel < 100)
                        {
                            r.Percent = statusLevel;
                            r.Level = BatteryMath.FromPercent(statusLevel);
                            r.Detail = "2.4G · 状态块";
                            r.Raw = r.Raw + " | 44=" + statusLevel;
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

        /// <summary>
        /// Sends 0x44 (read the status block) and returns the level carried by
        /// sequence 9, the last packet. Returns false when that packet does not
        /// arrive or its checksum is wrong.
        /// </summary>
        private static bool TryReadStatusBattery(string path, out int percent)
        {
            percent = 0;

            byte[] cmd = new byte[20];
            cmd[0] = ReportId;
            cmd[1] = CmdStatus;
            cmd[2] = 0x01;
            cmd[3] = 0x00;
            cmd[19] = Checksum(cmd);

            // A fresh handle is what worked in the probe; the dongle ignores
            // 0x44 when it is sent on the handle that just answered 0x4A.
            using (HidSession s = new HidSession(path, 20, 20))
            {
                s.Flush(50);
                if (!s.SetOutputReport(cmd)) return false;

                System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
                while (clock.ElapsedMilliseconds < 1500)
                {
                    int remaining = 1500 - (int)clock.ElapsedMilliseconds;
                    byte[] p = s.Read(Math.Max(1, remaining));
                    if (p == null) break;

                    if (p.Length != 20 || p[0] != ReportId || p[1] != CmdStatus) continue;
                    if (p[2] != 0x0A || p[3] != StatusBatterySeq) continue;
                    // The last packet carries only two bytes, so its length
                    // byte is 0x02 while the earlier packets carry 0x0E.
                    if (p[4] < 1 || p.Length <= StatusPayloadIndex) continue;
                    if (p[19] != Checksum(p)) continue;

                    percent = p[StatusPayloadIndex];
                    return true;
                }
            }

            return false;
        }

        private static byte Checksum(byte[] buf)
        {
            int sum = 0;
            for (int i = 0; i < buf.Length - 1; i++) sum += buf[i];
            return (byte)(sum & 0xFF);
        }

        private static bool TryParseBattery(byte[] frame, out int percent, out bool charging)
        {
            percent = 0;
            charging = false;

            if (frame == null || frame.Length != 20) return false;
            if (frame[0] != ReportId || frame[1] != CmdBattery) return false;
            if (frame[2] != 0x01 || frame[3] != 0 || frame[4] != 0x02) return false;
            if (frame[19] != Checksum(frame)) return false;
            if (frame[5] > 100) return false;

            percent = frame[5];

            // Same bit field as MCHOSE: low nibble = full status,
            // high nibble = charge status. Only 0/1 are confirmed.
            charging = (frame[6] >> 4) == 1;
            return true;
        }

        private static byte[] WaitFor(HidSession s, int timeoutMs)
        {
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            byte[] invalid = null;

            while (clock.ElapsedMilliseconds < timeoutMs)
            {
                int remaining = timeoutMs - (int)clock.ElapsedMilliseconds;
                byte[] p = s.Read(Math.Max(1, remaining));
                if (p == null) break;

                if (p.Length < 2 || p[0] != ReportId || p[1] != CmdBattery) continue;

                // The receiver echoes the query first; it carries no level.
                if (p.Length == 20 && p[4] == 0 && p[19] == Checksum(p)) continue;

                int percent;
                bool charging;
                if (TryParseBattery(p, out percent, out charging)) return p;

                invalid = p;
            }

            return invalid;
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
