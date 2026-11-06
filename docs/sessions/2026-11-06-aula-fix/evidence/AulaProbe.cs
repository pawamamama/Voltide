using System;
using System.Collections.Generic;
using System.Threading;
using Voltide.Interop;

internal static class AulaProbe
{
    private const byte ReportId = 0x13;
    private const byte CmdBattery = 0x4A;

    private static int Main()
    {
        List<HidDeviceInfo> catalog = HidNative.Enumerate();
        HidDeviceInfo channel = null;

        foreach (HidDeviceInfo h in catalog)
        {
            if (h.VendorId != 0x3554 || h.ProductId != 0xFA09) continue;
            if (h.UsagePage != 0xFF02 || h.InputReportLength != 20 || h.OutputReportLength != 20) continue;
            channel = h;
            break;
        }

        if (channel == null)
        {
            Console.WriteLine("channel: none");
            return 1;
        }

        Console.WriteLine("vid/pid: " + channel.VendorId.ToString("X4") + ":" + channel.ProductId.ToString("X4"));
        Console.WriteLine("usage  : " + channel.UsagePage.ToString("X4") + "/" + channel.Usage.ToString("X4"));
        Console.WriteLine("in/out : " + channel.InputReportLength + "/" + channel.OutputReportLength);
        Console.WriteLine("path   : " + channel.Path);

        byte[] cmd = new byte[20];
        cmd[0] = ReportId;
        cmd[1] = CmdBattery;
        cmd[2] = 0x01;
        cmd[3] = 0x00;
        cmd[19] = Checksum(cmd);

        using (HidSession s = new HidSession(channel.Path, 20, 20))
        {
            s.Flush(30);
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (attempt > 0) Thread.Sleep(120);
                Console.WriteLine("query  : " + Hex(cmd));
                if (!s.SetOutputReport(cmd))
                {
                    Console.WriteLine("send   : failed");
                    return 2;
                }

                DateTime deadline = DateTime.Now.AddMilliseconds(450);
                bool answered = false;
                while (DateTime.Now < deadline)
                {
                    int remaining = (int)(deadline - DateTime.Now).TotalMilliseconds;
                    byte[] p = s.Read(Math.Max(1, remaining));
                    if (p == null) break;
                    if (p.Length < 2 || p[0] != ReportId || p[1] != CmdBattery) continue;
                    if (p.Length == 20 && p[4] == 0 && p[19] == Checksum(p)) continue;
                    Console.WriteLine("reply  : " + Hex(p));
                    answered = true;
                    break;
                }
                if (!answered) Console.WriteLine("reply  : timeout");
            }
        }

        return 0;
    }

    private static byte Checksum(byte[] buf)
    {
        int sum = 0;
        for (int i = 0; i < buf.Length - 1; i++) sum += buf[i];
        return (byte)(sum & 0xFF);
    }

    private static string Hex(byte[] b)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        for (int i = 0; i < b.Length; i++)
        {
            sb.Append(b[i].ToString("X2"));
            sb.Append(' ');
        }
        return sb.ToString().Trim();
    }
}
