using System;
using System.Collections.Generic;
using System.Text;
using Voltide.Core;
using Voltide.Interop;

namespace Voltide.Providers
{
    /// <summary>
    /// Inphic (英菲克) IN9 2.4G wireless mouse. The receiver enumerates as a
    /// composite USB device (USB\VID_248A&amp;PID_5B2F, "Wireless-Receiver")
    /// and exposes the vendor channel as usage page 0xFF00 / usage 0x0001
    /// with a 33-byte feature report.
    ///
    /// Protocol recovered on 2026-11-04 by disassembling the vendor app
    /// (Inphic IN9 GM.exe): CBattery builds the frame at RVA 0x432BCC and
    /// parses the reply at RVA 0x432E80. USBPcap could not be used on this
    /// machine (its filter driver loaded but created no \\.\USBPcapN device),
    /// so the frames were read out of the binary instead of a capture.
    ///
    ///   33-byte FEATURE report, report ID 0x0C.
    ///   Query : SET_FEATURE  0C 01 20 00 &lt;seq&gt; 00 00 00 ... (33 bytes)
    ///   wait  : ~10 ms (the vendor app calls Sleep(10) here)
    ///   Reply : GET_FEATURE into a buffer prefilled with 0xFF, byte[0] = 0x0C
    ///           valid   when reply[2] == 0x20 and reply[3] == 0x00
    ///                   and reply[6] != 0
    ///           an invalid reply is retried by the vendor app after sending
    ///           the query again; we do the same.
    ///
    ///   reply[8..11]  model string, "M909" on this unit
    ///   reply[0x12]   battery percent (0..100)
    ///   reply[0x13]   charge state: 1 = charging, 2 = charging + full, else 0
    ///
    ///   Verified live 2026-11-04 (discharging, vendor app running):
    ///   0C 01 20 00 01 01 10 00 4D 39 30 39 30 01 00 25 26 FF 41 00 FF ...
    ///   -> percent 0x41 = 65, charge 0.
    ///
    ///   The counter byte at index 4 is incremented by the vendor app on every
    ///   query; the mouse echoes it back but does not require a value.
    /// </summary>
    public class InphicProvider : IDeviceProvider
    {
        private const ushort InphicVid = 0x248A;
        private const ushort InphicPid = 0x5B2F;
        private const ushort PageVendor = 0xFF00;
        private const ushort UsageVendor = 0x0001;
        private const int FrameLength = 33;
        private const byte RidQuery = 0x0C;
        private const byte QueryMarker = 0x20;
        private const int OffBattery = 0x12;
        private const int OffCharge = 0x13;
        private const byte ChargeOn = 1;
        private const byte ChargeFull = 2;

        public string Name { get { return "INPHIC Mouse"; } }

        public List<DeviceInfo> Discover(List<HidDeviceInfo> catalog)
        {
            List<DeviceInfo> found = new List<DeviceInfo>();
            HashSet<string> seen = new HashSet<string>();

            foreach (HidDeviceInfo h in catalog)
            {
                if (h.VendorId != InphicVid) continue;
                if (h.ProductId != InphicPid) continue;
                if (h.UsagePage != PageVendor) continue;
                if (h.Usage != UsageVendor) continue;
                if (h.FeatureReportLength != FrameLength) continue;
                if (!seen.Add(h.Path)) continue;

                DeviceInfo d = new DeviceInfo();
                d.Id = "inphic-" + h.VendorId.ToString("X4") + ":" + h.ProductId.ToString("X4");
                d.Brand = "INPHIC";
                d.Model = "IN9";
                d.ShortModel = "IN9";
                d.Name = "英菲克 IN9";
                d.Kind = DeviceKind.Mouse;
                d.VendorId = h.VendorId;
                d.ProductId = h.ProductId;
                d.HidPath = h.Path;
                d.ProviderName = Name;
                found.Add(d);
            }
            return found;
        }

        public DeviceReading Read(DeviceInfo d)
        {
            DeviceReading r = new DeviceReading();
            r.UpdatedAt = DateTime.Now;
            r.Online = false;
            r.Level = BatteryLevel.Unknown;

            try
            {
                using (HidSession s = new HidSession(d.HidPath, FrameLength, FrameLength))
                {
                    s.Flush(30);

                    byte[] reply = null;
                    byte seq = 1;
                    for (int attempt = 0; attempt < 3 && reply == null; attempt++)
                    {
                        if (attempt > 0) System.Threading.Thread.Sleep(60);

                        if (!SendQuery(s, seq++))
                        {
                            r.Error = "查询发送失败";
                            continue;
                        }

                        reply = FetchReply(s);
                    }

                    if (reply == null)
                    {
                        r.Sleeping = true;
                        r.Error = "设备无响应";
                        return r;
                    }

                    int percent = reply[OffBattery];
                    byte charge = reply[OffCharge];

                    r.Raw = Hex(reply, OffBattery + 2);
                    r.Detail = "2.4G";

                    if (percent > 100)
                    {
                        r.Error = "电量字段越界: " + percent;
                        return r;
                    }

                    r.Percent = percent;
                    r.Level = BatteryMath.FromPercent(percent);
                    r.Charging = charge == ChargeOn || charge == ChargeFull;
                    if (r.Charging) r.Detail = "2.4G 充电中";
                    r.Online = true;
                }
            }
            catch (Exception ex)
            {
                r.Error = ex.Message;
            }

            return r;
        }

        /// <summary>SET_FEATURE with the 33-byte query frame the vendor app builds.</summary>
        private static bool SendQuery(HidSession s, byte seq)
        {
            byte[] tx = new byte[FrameLength];
            tx[0] = RidQuery;
            tx[1] = 0x01;
            tx[2] = QueryMarker;
            tx[3] = 0x00;
            tx[4] = seq;
            tx[5] = 0x00;
            tx[6] = 0x00;
            if (!HidNative.HidD_SetFeature(s.Handle, tx, tx.Length)) return false;

            // The mouse needs a moment to fill the reply bank; the vendor app
            // waits 10 ms, then reads.
            System.Threading.Thread.Sleep(10);
            return true;
        }

        /// <summary>
        /// GET_FEATURE into a 0xFF-prefilled buffer. Returns null when the reply
        /// is the untouched filler or does not carry the query marker.
        /// </summary>
        private static byte[] FetchReply(HidSession s)
        {
            byte[] rx = new byte[FrameLength];
            for (int i = 0; i < rx.Length; i++) rx[i] = 0xFF;
            rx[0] = RidQuery;

            if (!HidNative.HidD_GetFeature(s.Handle, rx, rx.Length)) return null;
            if (rx[0] != RidQuery) return null;
            if (rx[2] != QueryMarker || rx[3] != 0x00) return null;
            if (rx[6] == 0x00) return null;
            return rx;
        }

        private static string Hex(byte[] b, int count)
        {
            if (b == null) return "";
            StringBuilder sb = new StringBuilder();
            int n = count < b.Length ? count : b.Length;
            for (int i = 0; i < n; i++)
            {
                sb.Append(b[i].ToString("X2"));
                sb.Append(' ');
            }
            return sb.ToString().Trim();
        }
    }
}
