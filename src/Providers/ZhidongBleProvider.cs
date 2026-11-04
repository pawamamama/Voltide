using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Voltide.Core;
using Voltide.Interop;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Foundation;
using Windows.Storage.Streams;

namespace Voltide.Providers
{
    /// <summary>
    /// Battery for the ZhiDong (致动) ZD-S32 "Super Legend" controller over its
    /// BLE identity ("ZD-S-C3"), while the same pad is connected to Windows as a
    /// classic Xbox HID gamepad.
    ///
    /// Protocol (recovered from the official Flutter app, verified on hardware
    /// 2026-11-04, see docs/logs/2026-11-04-zd-s32-battery.md):
    ///   service FF00, write FF01 (WriteWithoutResponse), notify FF02
    ///   request  [03 87 sn]
    ///   response [04 87 percent sn]
    ///
    /// Design: the BLE link is used on demand only. Discovery never connects;
    /// Read() opens the BLE device, subscribes, writes one query, waits at most
    /// NotifyTimeoutMs, then disposes the device immediately. Successful values
    /// are cached for SuccessCacheSeconds so a normal refresh loop does not keep
    /// a BLE link (or a second connection attempt) alive during gameplay.
    ///
    /// Known limitation: the same physical controller is already reported by
    /// XInputProvider. Registering this provider as-is produces a second card
    /// until the percentage is merged into the XInput card.
    /// </summary>
    public class ZhidongBleProvider : IDeviceProvider
    {
        private const int ScanTimeoutMs = 2500;
        private const int OpenTimeoutMs = 4000;
        private const int GattTimeoutMs = 4000;
        private const int NotifyTimeoutMs = 1500;
        private const int SuccessCacheSeconds = 60;
        private const int FailureRetrySeconds = 15;
        private const byte BatteryCommand = 0x87;
        private const int MaxPercent = 100;

        private static readonly Guid ServiceUuid =
            new Guid("0000ff00-0000-1000-8000-00805f9b34fb");
        private static readonly Guid WriteUuid =
            new Guid("0000ff01-0000-1000-8000-00805f9b34fb");
        private static readonly Guid NotifyUuid =
            new Guid("0000ff02-0000-1000-8000-00805f9b34fb");

        private sealed class ControllerAddress
        {
            public bool Found;
            public ulong Address;
            public string Name;
        }

        private readonly object _cacheLock = new object();
        private readonly object _scanLock = new object();
        private ControllerAddress _known;
        private DateTime _knownAt = DateTime.MinValue;
        private DeviceReading _cached;
        private DateTime _cachedAt = DateTime.MinValue;
        private byte _sequence;

        public string Name { get { return "ZhiDong BLE"; } }

        public List<DeviceInfo> Discover(List<HidDeviceInfo> catalog)
        {
            // catalog is a HID list; this provider talks to the BLE identity.
            // The BLE side is not paired, so DeviceInformation never lists it;
            // a short passive advertisement scan is the only way to learn its
            // address. The address is then cached, so normal refreshes do not
            // scan again.
            List<DeviceInfo> found = new List<DeviceInfo>();
            ControllerAddress address = KnownOrScan();
            if (address == null) return found;

            DeviceInfo d = new DeviceInfo();
            d.Id = "zd-ble-" + address.Address.ToString("X12");
            d.Name = "致动超级传奇S";
            d.Brand = "致动";
            d.Model = "ZD-S32";
            d.ShortModel = "超级传奇S";
            d.Kind = DeviceKind.Other;
            d.HidPath = "ble:" + address.Address.ToString("X12");
            d.ProviderName = Name;
            found.Add(d);
            return found;
        }

        private ControllerAddress KnownOrScan()
        {
            lock (_scanLock)
            {
                if (_known != null && (DateTime.Now - _knownAt).TotalMinutes < 30)
                {
                    return _known;
                }
            }

            ControllerAddress found = ScanForController(ScanTimeoutMs);
            if (found != null)
            {
                lock (_scanLock)
                {
                    _known = found;
                    _knownAt = DateTime.Now;
                }
            }
            return found;
        }

        private static ControllerAddress ScanForController(int timeoutMs)
        {
            ControllerAddress result = new ControllerAddress();
            BluetoothLEAdvertisementWatcher watcher = new BluetoothLEAdvertisementWatcher();
            watcher.ScanningMode = BluetoothLEScanningMode.Passive;

            TypedEventHandler<BluetoothLEAdvertisementWatcher,
                              BluetoothLEAdvertisementReceivedEventArgs> handler =
                delegate(BluetoothLEAdvertisementWatcher sender,
                         BluetoothLEAdvertisementReceivedEventArgs e)
                {
                    if (result.Found) return;
                    string name = e.Advertisement.LocalName;
                    if (string.IsNullOrEmpty(name)) return;
                    if (name.IndexOf("ZD-S", StringComparison.OrdinalIgnoreCase) != 0) return;
                    lock (result)
                    {
                        result.Address = e.BluetoothAddress;
                        result.Name = name;
                        result.Found = true;
                    }
                };

            watcher.Received += handler;
            try
            {
                watcher.Start();
                for (int waited = 0; waited < timeoutMs && !result.Found; waited += 50)
                {
                    Thread.Sleep(50);
                }
            }
            finally
            {
                try { watcher.Stop(); } catch { }
                try { watcher.Received -= handler; } catch { }
            }

            return result.Found ? result : null;
        }

        private static ulong ParseAddress(string path)
        {
            if (string.IsNullOrEmpty(path) ||
                !path.StartsWith("ble:", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            ulong value;
            bool parsed = ulong.TryParse(
                path.Substring(4),
                System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture,
                out value);
            return parsed ? value : 0;
        }

        public DeviceReading Read(DeviceInfo device)
        {
            DeviceReading cached = GetCached();
            if (cached != null) return cached;

            DeviceReading reading = device == null || string.IsNullOrEmpty(device.HidPath)
                ? Failure("设备路径为空")
                : ReadOnce(device);

            StoreCache(reading);
            return reading;
        }

        // ------------------------------------------------------------- gatt

        private sealed class NotifySink
        {
            public byte[] Frame;
        }

        private DeviceReading ReadOnce(DeviceInfo device)
        {
            BluetoothLEDevice bt = null;
            GattCharacteristic notify = null;
            TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs> handler = null;
            bool abandoned = false;

            try
            {
                ulong address = ParseAddress(device.HidPath);
                if (address == 0)
                {
                    return Failure("BLE 地址无效");
                }

                bool opened;
                bt = Await(BluetoothLEDevice.FromBluetoothAddressAsync(address),
                           OpenTimeoutMs, out opened);
                if (bt == null)
                {
                    DeviceReading timeout = Failure("BLE 打开超时");
                    timeout.Sleeping = true;
                    return timeout;
                }

                // Enumerating all services is more reliable than the UUID filter
                // on a freshly opened BLE link; the filtered call has been seen
                // to return Success with an empty list.
                GattDeviceService service = null;
                string serviceError = null;
                for (int attempt = 0; attempt < 2 && service == null; attempt++)
                {
                    bool servicesDone;
                    GattDeviceServicesResult services = Await(
                        bt.GetGattServicesAsync(BluetoothCacheMode.Uncached),
                        GattTimeoutMs, out servicesDone);
                    if (!servicesDone) abandoned = true;
                    if (services == null ||
                        services.Status != GattCommunicationStatus.Success ||
                        services.Services == null)
                    {
                        serviceError = "服务枚举失败（" + StatusText(services) + "）";
                    }
                    else
                    {
                        foreach (GattDeviceService candidate in services.Services)
                        {
                            if (candidate.Uuid == ServiceUuid)
                            {
                                service = candidate;
                                break;
                            }
                        }
                        if (service == null) serviceError = "未找到 FF00 服务";
                    }
                    if (service == null) Thread.Sleep(300);
                }

                if (service == null)
                {
                    DeviceReading wrong = Failure(serviceError == null ? "未找到 FF00 服务" : serviceError);
                    wrong.Sleeping = true;
                    return wrong;
                }

                bool writeDone;
                GattCharacteristic write = AwaitCharacteristic(
                    service, WriteUuid, out writeDone);
                if (!writeDone) abandoned = true;

                bool notifyDone;
                notify = AwaitCharacteristic(service, NotifyUuid, out notifyDone);
                if (!notifyDone) abandoned = true;

                if (write == null || notify == null)
                {
                    return Failure("未找到 FF01/FF02 特征");
                }

                NotifySink sink = new NotifySink();
                handler = delegate(GattCharacteristic sender, GattValueChangedEventArgs e)
                {
                    byte[] data = new byte[e.CharacteristicValue.Length];
                    using (DataReader reader = DataReader.FromBuffer(e.CharacteristicValue))
                    {
                        reader.ReadBytes(data);
                    }
                    sink.Frame = data;
                };
                notify.ValueChanged += handler;

                bool subscribed;
                GattCommunicationStatus sub = Await(
                    notify.WriteClientCharacteristicConfigurationDescriptorAsync(
                        GattClientCharacteristicConfigurationDescriptorValue.Notify),
                    GattTimeoutMs, out subscribed);
                if (!subscribed) abandoned = true;
                if (sub != GattCommunicationStatus.Success)
                {
                    return Failure("订阅 FF02 失败（" + sub + "）");
                }

                byte sn = NextSequence();
                byte[] frame = new byte[] { 0x03, BatteryCommand, sn };
                bool written;
                GattCommunicationStatus writeStatus = AwaitWrite(
                    write.WriteValueWithResultAsync(ToBuffer(frame),
                        GattWriteOption.WriteWithoutResponse),
                    GattTimeoutMs, out written);
                if (!written) abandoned = true;
                if (writeStatus != GattCommunicationStatus.Success)
                {
                    return Failure("写入电量查询失败（" + writeStatus + "）");
                }

                for (int waited = 0; waited < NotifyTimeoutMs && sink.Frame == null; waited += 50)
                {
                    Thread.Sleep(50);
                }

                return Parse(sink.Frame);
            }
            catch (Exception ex)
            {
                return Failure("BLE 读取失败：" + Describe(ex));
            }
            finally
            {
                if (notify != null && handler != null)
                {
                    try { notify.ValueChanged -= handler; } catch { }
                }
                // Skipping Dispose after a timed-out WinRT call is deliberate:
                // disposing with an operation in flight blocked for 40 s+.
                if (bt != null && !abandoned)
                {
                    try { bt.Dispose(); } catch { }
                }
            }
        }

        private static DeviceReading Parse(byte[] frame)
        {
            if (frame == null) return Failure("未收到电量回复（手柄可能已休眠）");

            DeviceReading r = new DeviceReading();
            r.UpdatedAt = DateTime.Now;
            r.Online = true;
            r.Raw = Hex(frame);

            if (frame.Length < 3 || frame[1] != BatteryCommand)
            {
                r.Error = "回复帧格式不符";
                return r;
            }

            int percent = frame[2];
            if (percent > MaxPercent)
            {
                r.Error = "电量超出 0-100 范围";
                return r;
            }

            r.Percent = percent;
            r.Level = BatteryMath.FromPercent(percent);
            r.Detail = "BLE（按需）";
            // The four-byte reply has no charge flag; do not invent one.
            r.Charging = false;
            r.ChargingKnown = false;
            return r;
        }

        // ------------------------------------------------------------ cache

        private DeviceReading GetCached()
        {
            lock (_cacheLock)
            {
                if (_cached == null) return null;
                int window = _cached.Percent.HasValue
                    ? SuccessCacheSeconds
                    : FailureRetrySeconds;
                if ((DateTime.Now - _cachedAt).TotalSeconds >= window) return null;

                DeviceReading copy = new DeviceReading();
                copy.Percent = _cached.Percent;
                copy.Level = _cached.Level;
                copy.Charging = _cached.Charging;
                copy.ChargingKnown = _cached.ChargingKnown;
                copy.Online = _cached.Online;
                copy.Sleeping = _cached.Sleeping;
                copy.UpdatedAt = _cached.UpdatedAt;
                copy.Error = _cached.Error;
                copy.Raw = _cached.Raw;
                copy.Detail = _cached.Percent.HasValue ? "BLE（60 秒内缓存）" : _cached.Detail;
                return copy;
            }
        }

        private void StoreCache(DeviceReading reading)
        {
            lock (_cacheLock)
            {
                _cached = reading;
                _cachedAt = DateTime.Now;
            }
        }

        private byte NextSequence()
        {
            lock (_cacheLock)
            {
                _sequence++;
                return _sequence;
            }
        }

        // ---------------------------------------------------------- helpers

        private static DeviceReading Failure(string error)
        {
            DeviceReading r = new DeviceReading();
            r.UpdatedAt = DateTime.Now;
            r.Level = BatteryLevel.Unknown;
            r.Error = error;
            return r;
        }

        private static GattCharacteristic AwaitCharacteristic(
            GattDeviceService service, Guid uuid, out bool completed)
        {
            completed = false;
            Task<GattCharacteristicsResult> task =
                service.GetCharacteristicsForUuidAsync(uuid, BluetoothCacheMode.Uncached).AsTask();
            if (!task.Wait(GattTimeoutMs)) return null;
            completed = true;
            GattCharacteristicsResult result = task.Result;
            if (result.Status != GattCommunicationStatus.Success ||
                result.Characteristics == null || result.Characteristics.Count == 0)
            {
                return null;
            }
            return result.Characteristics[0];
        }

        private static GattCommunicationStatus Await(
            IAsyncOperation<GattCommunicationStatus> op, int timeoutMs, out bool completed)
        {
            completed = false;
            if (op == null) return GattCommunicationStatus.Unreachable;
            Task<GattCommunicationStatus> task = op.AsTask();
            if (!task.Wait(timeoutMs)) return GattCommunicationStatus.Unreachable;
            completed = true;
            return task.Result;
        }

        private static GattCommunicationStatus AwaitWrite(
            IAsyncOperation<GattWriteResult> op, int timeoutMs, out bool completed)
        {
            completed = false;
            if (op == null) return GattCommunicationStatus.Unreachable;
            Task<GattWriteResult> task = op.AsTask();
            if (!task.Wait(timeoutMs)) return GattCommunicationStatus.Unreachable;
            completed = true;
            return task.Result.Status;
        }

        private static T Await<T>(IAsyncOperation<T> op, int timeoutMs, out bool completed)
        {
            completed = false;
            if (op == null) return default(T);
            Task<T> task = op.AsTask();
            if (!task.Wait(timeoutMs)) return default(T);
            completed = true;
            return task.Result;
        }

        private static IBuffer ToBuffer(byte[] data)
        {
            using (DataWriter writer = new DataWriter())
            {
                writer.WriteBytes(data);
                return writer.DetachBuffer();
            }
        }

        private static string StatusText(GattDeviceServicesResult result)
        {
            if (result == null) return "无结果";
            return result.Status.ToString();
        }

        private static string Hex(byte[] data)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < data.Length; i++) sb.Append(data[i].ToString("X2")).Append(' ');
            return sb.ToString().Trim();
        }

        private static string Describe(Exception ex)
        {
            try { return ex.GetType().Name + " " + ex.Message; }
            catch { return ex.GetType().Name; }
        }
    }
}
