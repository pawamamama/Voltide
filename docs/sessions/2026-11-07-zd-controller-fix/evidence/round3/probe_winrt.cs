// probe_winrt.cs — ZD-S32 round3 read-only WinRT identity probe.
// Reads Windows device/property caches ONLY: it never opens a
// BluetoothLEDevice or GATT connection, never writes anything.
// Sections: 1) paired BLE devices + IsConnected property,
//           2) FF00 service-selector hits + raw Id format,
//           3) UsbDevice selector for VID_11C0/PID_5505 (charging candidate).
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Usb;
using Windows.Foundation;

internal static class Probe
{
    private const string ConnectedKey = "System.Devices.Aep.IsConnected";

    private static T Await<T>(IAsyncOperation<T> op, int timeoutMs, out bool completed)
    {
        completed = false;
        if (op == null) return default(T);
        Task<T> task = op.AsTask();
        if (!task.Wait(timeoutMs)) return default(T);
        completed = true;
        return task.Result;
    }

    private static void Dump(DeviceInformationCollection items, string label)
    {
        Console.WriteLine(label + " count=" + (items == null ? -1 : items.Count));
        if (items == null) return;
        foreach (DeviceInformation info in items)
        {
            if (info == null) continue;
            object connected;
            bool has = info.Properties.TryGetValue(ConnectedKey, out connected);
            Console.WriteLine(label + " name=[" + info.Name + "]");
            Console.WriteLine(label + " id=[" + info.Id + "]");
            Console.WriteLine(label + " isConnected=" +
                              (has ? Convert.ToString(connected) : "(missing)"));
        }
    }

    private static void Main()
    {
        List<string> props = new List<string>();
        props.Add(ConnectedKey);

        bool completed;
        DeviceInformationCollection paired = Await(
            DeviceInformation.FindAllAsync(
                BluetoothLEDevice.GetDeviceSelectorFromPairingState(true), props),
            5000, out completed);
        Console.WriteLine("paired completed=" + completed);
        Dump(paired, "PAIRED");

        Guid vendor = new Guid("0000ff00-0000-1000-8000-00805f9b34fb");
        string selector = GattDeviceService.GetDeviceSelectorFromUuid(vendor);
        Console.WriteLine("FF00 selector=[" + selector + "]");
        DeviceInformationCollection services = Await(
            DeviceInformation.FindAllAsync(selector, props), 5000, out completed);
        Console.WriteLine("ff00 completed=" + completed);
        Dump(services, "FF00");

        try
        {
            string usbSelector = UsbDevice.GetDeviceSelector(0x11C0u, 0x5505u);
            Console.WriteLine("USB selector=[" + usbSelector + "]");
            DeviceInformationCollection usb = Await(
                DeviceInformation.FindAllAsync(usbSelector), 5000, out completed);
            Console.WriteLine("usb completed=" + completed +
                              " count=" + (usb == null ? -1 : usb.Count));
            if (usb != null)
            {
                foreach (DeviceInformation info in usb)
                    Console.WriteLine("USB id=[" + info.Id + "] name=[" + info.Name + "]");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("USB selector failed: " + ex.GetType().Name + " " + ex.Message);
        }
    }
}
