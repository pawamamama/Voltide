using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Voltide.Core;
using Voltide.Interop;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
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
    /// Card identity: this provider owns a standalone BLE card
    /// ("ble:address") and never claims an XInput slot. XInput exposes no
    /// device id, so the Xbox card stays with XInputProvider; the 2026-11-08
    /// decision is to monitor only this BLE identity.
    /// </summary>
    public class ZhidongBleProvider : IDeviceProvider
    {
        private const int ScanTimeoutMs = 4000;
        private const int ScanMissSeconds = 20;
        private const int OpenTimeoutMs = 4000;
        private const int GattTimeoutMs = 4000;
        private const int NotifyTimeoutMs = 3000;
        private const int SuccessCacheSeconds = 60;
        private const int ChargingCacheSeconds = 30;
        private const int FailureRetrySeconds = 15;
        private const byte BatteryCommand = 0x87;
        private const byte BatteryReplyPrefix = 0x04;
        private const int MaxPercent = 100;
        private const string SettingsKey = @"Software\Voltide";
        private const string AddressValue = "ZhidongBleAddress";

        private static readonly Guid ServiceUuid =
            new Guid("0000ff00-0000-1000-8000-00805f9b34fb");
        private static readonly Guid WriteUuid =
            new Guid("0000ff01-0000-1000-8000-00805f9b34fb");
        private static readonly Guid NotifyUuid =
            new Guid("0000ff02-0000-1000-8000-00805f9b34fb");

        private sealed class ControllerAddress
        {
            // Written on the advertisement-watcher thread, polled on the
            // refresh thread. volatile keeps the address visible once Found
            // flips, and stops the poll from waiting out the whole scan.
            public volatile bool Found;
            public ulong Address;
            public string Name;
        }

        private readonly object _cacheLock = new object();
        private readonly object _scanLock = new object();
        private ControllerAddress _known;
        private DateTime _knownAt = DateTime.MinValue;
        private DateTime _scanMissAt = DateTime.MinValue;
        private DeviceReading _cached;
        private string _cachedId;
        private DateTime _cachedAt = DateTime.MinValue;
        private byte _sequence;

        public string Name { get { return "ZhiDong BLE"; } }

        public List<DeviceInfo> Discover(List<HidDeviceInfo> catalog)
        {
            int slot = SingleActiveXInputSlot();
            bool zdUsb = HasZhidongUsb(catalog);
            bool wired = zdUsb || IsXInputWired(slot);

            List<DeviceInfo> found = new List<DeviceInfo>();

            ulong address;

            // Preferred identity: the paired ZD-S-C3 entry whose FF00 service
            // Windows already cached. Both lookups below are read-only and
            // never open a BLE connection (probe:
            // evidence/round3/probe-ble-identity.txt).
            IdentityInfo paired = FindPairedIdentity();
            if (paired != null)
            {
                address = paired.Address;
            }
            else
            {
                // Baseline path: a fresh advertisement scan, or the saved
                // address while the ZD USB collection proves wired mode.
                ControllerAddress scanned = KnownOrScan(zdUsb);
                if (scanned == null) return found;
                address = scanned.Address;
            }

            // 2026-11-08 user decision: in Bluetooth mode only the ZD-S-C3 BLE
            // identity is monitored. This provider never claims the XInput
            // slot, so the Xbox card is left entirely to XInputProvider and
            // the 63ea646 mis-claim class of bug cannot come back.
            DeviceInfo d = new DeviceInfo();
            d.Id = "zd-ble-" + address.ToString("X12");
            d.Name = "致动超级传奇S";
            d.Brand = "致动";
            d.Model = "ZD-S32";
            d.ShortModel = "超级传奇S";
            d.Kind = DeviceKind.Other;
            d.HidPath = "ble:" + address.ToString("X12");
            d.IsCharging = wired;
            d.ProviderName = Name;
            found.Add(d);
            return found;
        }

        private ControllerAddress KnownOrScan(bool zdUsb)
        {
            lock (_scanLock)
            {
                if (_known != null && (DateTime.Now - _knownAt).TotalMinutes < 30)
                {
                    return _known;
                }

                // While wired the BLE side stops advertising (measured: no
                // packets for 12 s), so a scan cannot find it. Fall back to the
                // address learned during an earlier wireless session, but only
                // when the ZD USB collection proves the cable is this pad's:
                // another wired Xbox pad also makes XInput report "wired".
                if (zdUsb)
                {
                    ControllerAddress saved = LoadSavedAddress();
                    if (saved != null)
                    {
                        _known = saved;
                        _knownAt = DateTime.Now;
                        return saved;
                    }
                }

                // A miss is cached too: otherwise every refresh blocks for the
                // full scan timeout while the controller is off.
                if ((DateTime.Now - _scanMissAt).TotalSeconds < ScanMissSeconds)
                {
                    return null;
                }
            }

            ControllerAddress found = ScanForController(ScanTimeoutMs);
            lock (_scanLock)
            {
                if (found != null)
                {
                    _known = found;
                    _knownAt = DateTime.Now;
                    SaveAddress(found.Address);
                }
                else
                {
                    // A full scan found no ZD advertisement. Do not fall back
                    // to the saved address just because some XInput slot is
                    // active: that slot may belong to another pad, and claiming
                    // it would hide that pad's own reading under this card.
                    _scanMissAt = DateTime.Now;
                }
            }
            return found;
        }

        // ------------------------------------------------------------ identity

        /// <summary>Paired ZD-S-C3 identity resolved without opening a BLE link.</summary>
        private sealed class IdentityInfo
        {
            public ulong Address;
        }

        private static string _identityNote;

        /// <summary>Why the last identity lookup failed, or null on success.</summary>
        public static string IdentityNote { get { return _identityNote; } }

        /// <summary>
        /// Resolves the paired ZD-S-C3 identity from Windows caches only: the
        /// FF00 service selector proves the vendor service and the entry name
        /// plus the saved address prove the device. Requires the saved address,
        /// so a first-ever session still needs the advertisement scan. Never
        /// opens a BluetoothLEDevice.
        /// </summary>
        private static IdentityInfo FindPairedIdentity()
        {
            _identityNote = null;
            ulong saved = SavedAddressValue();
            if (saved == 0)
            {
                _identityNote = "无已保存地址";
                return null;
            }

            try
            {
                DeviceInformation vendorEntry = FindVendorServiceEntry(saved);
                if (vendorEntry == null) return null;   // note already set

                IdentityInfo identity = new IdentityInfo();
                identity.Address = saved;
                return identity;
            }
            catch (Exception ex)
            {
                _identityNote = "身份枚举失败：" + Describe(ex);
                return null;
            }
        }

        /// <summary>
        /// Shared identity test for the standard BLE provider: the entry name
        /// starts with ZD-S, its id carries the saved controller address and
        /// Windows' FF00 service cache lists it. Read-only. A failed check
        /// returns false with IdentityNote filled in so callers can report
        /// the reason instead of hiding the card silently.
        /// </summary>
        public static bool IsZhidongVendorDevice(string name, string deviceId)
        {
            _identityNote = null;
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(deviceId)) return false;
            if (name.IndexOf("ZD-S", StringComparison.OrdinalIgnoreCase) != 0) return false;

            ulong saved = SavedAddressValue();
            if (saved == 0)
            {
                _identityNote = "无已保存地址";
                return false;
            }
            if (!IdCarriesAddress(deviceId, saved))
            {
                _identityNote = "地址不匹配";
                return false;
            }

            try
            {
                bool completed;
                DeviceInformationCollection hits = Await(
                    DeviceInformation.FindAllAsync(
                        GattDeviceService.GetDeviceSelectorFromUuid(ServiceUuid)),
                    GattTimeoutMs, out completed);
                if (!completed || hits == null)
                {
                    _identityNote = "FF00 服务枚举超时";
                    return false;
                }
                if (HitsCarryAddress(hits, saved)) return true;
                _identityNote = "FF00 服务无该地址命中";
                return false;
            }
            catch (Exception ex)
            {
                _identityNote = "FF00 服务枚举失败：" + Describe(ex);
                return false;
            }
        }

        private static DeviceInformation FindVendorServiceEntry(ulong saved)
        {
            bool completed;
            DeviceInformationCollection hits = Await(
                DeviceInformation.FindAllAsync(
                    GattDeviceService.GetDeviceSelectorFromUuid(ServiceUuid)),
                GattTimeoutMs, out completed);
            if (!completed)
            {
                _identityNote = "FF00 服务枚举超时";
                return null;
            }
            if (hits == null || hits.Count == 0)
            {
                _identityNote = "FF00 服务无命中";
                return null;
            }
            foreach (DeviceInformation info in hits)
            {
                if (info == null || string.IsNullOrEmpty(info.Name)) continue;
                if (info.Name.IndexOf("ZD-S", StringComparison.OrdinalIgnoreCase) != 0) continue;
                if (!IdCarriesAddress(info.Id, saved)) continue;
                return info;
            }
            _identityNote = "FF00 命中但名称/地址不匹配";
            return null;
        }

        private static bool HitsCarryAddress(DeviceInformationCollection hits, ulong saved)
        {
            foreach (DeviceInformation info in hits)
            {
                if (info == null) continue;
                if (IdCarriesAddress(info.Id, saved)) return true;
            }
            return false;
        }

        /// <summary>
        /// Windows writes the controller address in colon form on paired
        /// entries and in compact form inside FF00 service ids (which also end
        /// with a container GUID, so taking the last 12 hex chars is wrong);
        /// stripping the separators makes one containment test cover both
        /// shapes (probe: evidence/round3/probe-ble-identity.txt).
        /// </summary>
        private static bool IdCarriesAddress(string id, ulong saved)
        {
            if (string.IsNullOrEmpty(id)) return false;
            string normalized = id.Replace(":", "").Replace("-", "");
            return normalized.IndexOf(saved.ToString("X12"),
                                      StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static ulong SavedAddressValue()
        {
            ControllerAddress saved = LoadSavedAddress();
            return saved == null ? 0 : saved.Address;
        }

        private static ControllerAddress LoadSavedAddress()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey, false))
                {
                    if (key == null) return null;
                    string text = key.GetValue(AddressValue) as string;
                    ulong value;
                    if (text == null ||
                        !ulong.TryParse(text, NumberStyles.HexNumber,
                                        CultureInfo.InvariantCulture, out value) ||
                        value == 0)
                    {
                        return null;
                    }

                    ControllerAddress address = new ControllerAddress();
                    address.Address = value;
                    address.Name = "ZD-S-C3";
                    address.Found = true;
                    return address;
                }
            }
            catch
            {
                return null;
            }
        }

        private static void SaveAddress(ulong address)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    if (key != null) key.SetValue(AddressValue, address.ToString("X12"));
                }
            }
            catch
            {
            }
        }

        /// <summary>
        /// External power, inferred from the cable rather than from the battery
        /// reply (the BLE frame has no charge bit). Two independent signals:
        /// the ZD wired HID collection (USB\VID_11C0&amp;PID_5505) and XInput
        /// reporting BATTERY_TYPE_WIRED for the claimed slot.
        /// </summary>
        private static bool HasZhidongUsb(List<HidDeviceInfo> catalog)
        {
            const ushort ZhiDongUsbVid = 0x11C0;
            const ushort ZhiDongUsbPid = 0x5505;

            if (catalog == null) return false;

            foreach (HidDeviceInfo info in catalog)
            {
                if (info != null &&
                    info.VendorId == ZhiDongUsbVid &&
                    info.ProductId == ZhiDongUsbPid)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// XInput reports "wired" for the claimed slot. This is good enough for
        /// the charge state, but not as identity evidence: another wired pad in
        /// that slot reports exactly the same thing.
        /// </summary>
        private static bool IsXInputWired(int slot)
        {
            const byte BatteryTypeWired = 1;

            if (slot < 0) return false;

            XInputNative.BatteryInfo battery;
            return XInputNative.Battery(slot, out battery) &&
                   battery.BatteryType == BatteryTypeWired;
        }

        /// <summary>
        /// The XInput slot this pad occupies, but only when exactly one slot is
        /// active. XInput exposes no serial number, so with two pads there is no
        /// honest mapping; the caller then keeps a separate BLE card.
        /// </summary>
        private static int SingleActiveXInputSlot()
        {
            int found = -1;
            for (int slot = 0; slot < 4; slot++)
            {
                uint packet;
                if (!XInputNative.TryGetState(slot, out packet)) continue;
                if (found >= 0) return -1;
                found = slot;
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

            lock (result)
            {
                return result.Found ? result : null;
            }
        }

        private static ulong ParseAddress(string id)
        {
            if (string.IsNullOrEmpty(id)) return 0;

            string text = id;
            if (text.StartsWith("zd-ble-", StringComparison.OrdinalIgnoreCase))
            {
                text = text.Substring(7);
            }
            else if (text.StartsWith("ble:", StringComparison.OrdinalIgnoreCase))
            {
                text = text.Substring(4);
            }
            else
            {
                return 0;
            }

            ulong value;
            bool parsed = ulong.TryParse(
                text,
                System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture,
                out value);
            return parsed ? value : 0;
        }

        public DeviceReading Read(DeviceInfo device)
        {
            bool wired = device != null && device.IsCharging;

            DeviceReading cached = GetCached(device, wired);
            if (cached != null) return cached;

            DeviceReading reading = device == null || string.IsNullOrEmpty(device.HidPath)
                ? Failure("设备路径为空")
                : ReadOnce(device, wired);

            // This provider claims the XInput card when a single pad is live,
            // so a bare failure (neither online nor sleeping) would remove the
            // pad's only card while it is still connected over USB/XInput. Mark
            // the failed read as asleep so the card keeps its last value; the
            // wired override below turns it online again when the cable is in.
            if (!reading.Online && !reading.Sleeping) reading.Sleeping = true;

            // The cable is ground truth for external power even when the BLE
            // query fails; never let a failed read fall back to "discharging".
            if (wired)
            {
                reading.Charging = true;
                reading.ChargingKnown = false;
                // The cable proves the pad is powered and connected. A silent
                // BLE link is a transport failure, not a sleeping controller.
                reading.Online = true;
                reading.Sleeping = false;
                if (string.IsNullOrEmpty(reading.Detail)) reading.Detail = "BLE 有线";
            }

            StoreCache(reading, device == null ? null : device.Id);
            return reading;
        }

        // ------------------------------------------------------------- gatt

        private sealed class NotifySink
        {
            // Written on the GATT notification thread, read on the refresh
            // thread; volatile keeps the reader from spinning out the whole
            // timeout after the frame has already arrived.
            public volatile byte[] Frame;
        }

        private DeviceReading ReadOnce(DeviceInfo device, bool wired)
        {
            BluetoothLEDevice bt = null;
            GattDeviceService service = null;
            bool abandoned = false;

            try
            {
                string error;
                bt = OpenDevice(device, ref abandoned, out error);
                if (bt == null)
                {
                    DeviceReading off = Failure(error);
                    off.Sleeping = true;
                    return off;
                }

                service = FindVendorService(bt, ref abandoned, out error);
                if (service == null)
                {
                    DeviceReading wrong = Failure(error);
                    wrong.Sleeping = true;
                    return wrong;
                }

                return QueryBattery(service, wired, ref abandoned);
            }
            catch (Exception ex)
            {
                return Failure("BLE 读取失败：" + Describe(ex));
            }
            finally
            {
                // GATT services are IClosable; release this read's handle
                // before the device. Skip it when a WinRT call is still in
                // flight: Dispose would block the refresh like the device does.
                if (service != null && !abandoned)
                {
                    try { service.Dispose(); } catch { }
                }
                DisposeDevice(bt, abandoned);
            }
        }

        private static BluetoothLEDevice OpenDevice(
            DeviceInfo device, ref bool abandoned, out string error)
        {
            error = "BLE 地址无效";
            ulong address = ParseAddress(device.Id);
            if (address == 0) return null;

            bool opened;
            BluetoothLEDevice bt = Await(
                BluetoothLEDevice.FromBluetoothAddressAsync(address),
                OpenTimeoutMs, out opened);
            if (!opened) abandoned = true;
            if (bt == null) error = "BLE 打开超时";
            return bt;
        }

        /// <summary>
        /// Enumerating all services is more reliable than the UUID filter on a
        /// freshly opened BLE link; the filtered call has been seen to return
        /// Success with an empty list.
        /// </summary>
        private static GattDeviceService FindVendorService(
            BluetoothLEDevice bt, ref bool abandoned, out string error)
        {
            error = "未找到 FF00 服务";
            for (int attempt = 0; attempt < 2; attempt++)
            {
                bool servicesDone;
                GattDeviceServicesResult services = Await(
                    bt.GetGattServicesAsync(BluetoothCacheMode.Uncached),
                    GattTimeoutMs, out servicesDone);
                if (!servicesDone) abandoned = true;

                if (services != null &&
                    services.Status == GattCommunicationStatus.Success &&
                    services.Services != null)
                {
                    foreach (GattDeviceService candidate in services.Services)
                    {
                        if (candidate.Uuid == ServiceUuid) return candidate;
                    }
                }
                else
                {
                    error = "服务枚举失败（" + StatusText(services) + "）";
                }
                Thread.Sleep(300);
            }
            return null;
        }

        private DeviceReading QueryBattery(
            GattDeviceService service, bool wired, ref bool abandoned)
        {
            GattCharacteristic write = AwaitCharacteristic(service, WriteUuid, ref abandoned);
            GattCharacteristic notify = AwaitCharacteristic(service, NotifyUuid, ref abandoned);
            if (write == null || notify == null)
            {
                DeviceReading off = Failure("未找到 FF01/FF02 特征");
                off.Sleeping = true;
                return off;
            }

            NotifySink sink = new NotifySink();
            byte sn = NextSequence();
            TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs> handler =
                delegate(GattCharacteristic sender, GattValueChangedEventArgs e)
                {
                    byte[] data = new byte[e.CharacteristicValue.Length];
                    using (DataReader reader = DataReader.FromBuffer(e.CharacteristicValue))
                    {
                        reader.ReadBytes(data);
                    }

                    // Ignore unrelated frames and late replies to an older
                    // request; only this query's echoed sequence is accepted.
                    // The reply is always [04 87 percent sn]. A shorter frame
                    // (for example the 3-byte query echo) has no sequence byte,
                    // and reading its byte 2 as a percentage would invent a
                    // value from the sequence counter.
                    if (data.Length < 4 ||
                        data[0] != BatteryReplyPrefix ||
                        data[1] != BatteryCommand) return;
                    if (data[3] != sn) return;
                    sink.Frame = data;
                };

            notify.ValueChanged += handler;
            try
            {
                return SubscribeAndQuery(notify, write, sink, sn, wired, ref abandoned);
            }
            finally
            {
                try { notify.ValueChanged -= handler; } catch { }
            }
        }

        private DeviceReading SubscribeAndQuery(
            GattCharacteristic notify, GattCharacteristic write, NotifySink sink,
            byte sn, bool wired, ref bool abandoned)
        {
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
            return Parse(sink.Frame, sn, wired);
        }

        /// <summary>
        /// A timed-out WinRT call must not block the refresh thread: disposing
        /// with an operation in flight blocked for 40 s+ in testing. Hand that
        /// dispose to the pool so the BLE link is still released.
        /// </summary>
        private static void DisposeDevice(BluetoothLEDevice bt, bool abandoned)
        {
            if (bt == null) return;
            if (!abandoned)
            {
                try { bt.Dispose(); } catch { }
                return;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { bt.Dispose(); } catch { }
            });
        }

        private static DeviceReading Parse(byte[] frame, byte expectedSequence, bool wired)
        {
            if (frame == null)
            {
                DeviceReading off = Failure("未收到电量回复（手柄可能已休眠）");
                off.Sleeping = true;
                return off;
            }

            DeviceReading r = new DeviceReading();
            r.UpdatedAt = DateTime.Now;
            r.Online = true;
            r.Raw = Hex(frame);

            // A complete reply is [04 87 percent sn]. Anything shorter cannot
            // carry this query's sequence number, so its byte 2 is not a
            // percentage.
            if (frame.Length < 4 ||
                frame[0] != BatteryReplyPrefix ||
                frame[1] != BatteryCommand)
            {
                r.Error = "回复帧格式不符";
                return r;
            }

            // The device echoes the sequence byte. Rejecting a stale reply keeps
            // a late answer from an earlier query from being read as this one.
            if (frame[3] != expectedSequence)
            {
                r.Error = "回复序号不匹配";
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
            r.Detail = wired ? "BLE 有线充电" : "BLE 无线";
            // The four-byte reply has no charge flag. Wired is inferred from the
            // USB HID collection / XInput battery type, so it is not "known".
            r.Charging = wired;
            r.ChargingKnown = false;
            return r;
        }

        // ------------------------------------------------------------ cache

        private DeviceReading GetCached(DeviceInfo device, bool wired)
        {
            string id = device == null ? null : device.Id;
            lock (_cacheLock)
            {
                if (_cached == null) return null;
                // A replaced controller (new BLE address, or a different XInput
                // slot after a two-pad session) must never inherit this value.
                if (_cachedId != id) return null;
                // Plugging or unplugging changes the charge state; never let the
                // old state (or its percentage) survive that transition.
                if (_cached.Charging != wired) return null;

                int window;
                if (!_cached.Percent.HasValue) window = FailureRetrySeconds;
                else window = wired ? ChargingCacheSeconds : SuccessCacheSeconds;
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
                copy.Detail = _cached.Percent.HasValue
                    ? (wired ? "BLE 有线·缓存" : "BLE 无线·缓存")
                    : _cached.Detail;
                return copy;
            }
        }

        private void StoreCache(DeviceReading reading, string id)
        {
            lock (_cacheLock)
            {
                _cached = reading;
                _cachedId = id;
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
            GattDeviceService service, Guid uuid, ref bool abandoned)
        {
            Task<GattCharacteristicsResult> task =
                service.GetCharacteristicsForUuidAsync(uuid, BluetoothCacheMode.Uncached).AsTask();
            if (!task.Wait(GattTimeoutMs))
            {
                abandoned = true;
                return null;
            }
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
