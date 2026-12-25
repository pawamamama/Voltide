#if !NO_BLE
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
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
        // Pause before the single service-discovery retry (2026-11-29).
        private const int RetryPauseMs = 300;
        // A retry only fits the --json read budget when the first attempt
        // failed fast (feature lookup ~150 ms, not an 8 s enumeration timeout).
        private const int RetryFirstAttemptBudgetMs = 2500;
        private const int SuccessCacheSeconds = 60;
        private const int ChargingCacheSeconds = 30;
        private const int FailureRetrySeconds = 15;
        private const byte BatteryCommand = 0x87;
        private const byte BatteryReplyPrefix = 0x04;
        private const int MaxPercent = 100;
        private const string SettingsKey = @"Software\Voltide";
        private const string AddressValue = "ZhidongBleAddress";
        // Exact BLE identity this provider owns (README: only ZD-S-C3). A
        // broader "ZD-S" prefix would let any nearby device with a similar
        // name take over the saved address and the battery query.
        private const string KnownName = "ZD-S-C3";
        // Read-only link flag on the paired-device property bag.
        private const string ConnectedProperty = "System.Devices.Aep.IsConnected";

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
        private DateTime _scanMissAt = DateTime.MinValue;
        // Last advertisement hit, kept as live evidence so the next refresh
        // can skip the scan (2026-11-16, M1). No time window: it is dropped
        // when Read() fails, or when a refresh that relied on it could only
        // serve the cache and so proved nothing about the pad this round.
        private ulong _scanHit;
        private bool _scanHitUsed;
        // Address proven live by a real GATT reply (2026-11-29). While it
        // holds, Discover reuses it and skips the AEP lookups that used to
        // race the GATT read on every refresh. Any failed real read drops it,
        // so a powered-off pad still loses its card on the next Discover.
        // Refresh-thread only: Discover and Read are serialized by
        // DeviceManager, so no lock is needed.
        private ulong _liveEvidence;
        private DeviceReading _cached;
        private string _cachedId;
        private DateTime _cachedAt = DateTime.MinValue;
        // Last reading that actually carried a percentage. A failed BLE read
        // serves this value labelled with its time instead of leaving the card
        // blank (2026-11-29, user decision B).
        private DeviceReading _lastGood;
        // Device the _lastGood value was measured on. _cachedId tracks the last
        // StoreCache call (including failures), so it cannot answer "whose
        // reading is this"; a second controller must never inherit the first
        // one's percentage (2026-12-25 review, MEDIUM).
        private string _lastGoodId;
        private DateTime _lastGoodAt = DateTime.MinValue;
        private const int LastGoodMaxSeconds = 600;
        private byte _sequence;

        public string Name { get { return "ZhiDong BLE"; } }

        public List<DeviceInfo> Discover(List<HidDeviceInfo> catalog)
        {
            int slot = SingleActiveXInputSlot();
            bool zdUsb = HasZhidongUsb(catalog);
            // XInput wired is charge evidence only, never identity evidence:
            // another wired Xbox pad in the single slot reports the same thing.
            bool wired = zdUsb || IsXInputWired(slot);

            List<DeviceInfo> found = new List<DeviceInfo>();

            // A card exists only while an identity signal is live: ZD's own USB
            // collection, a paired/connected ZD-S-C3 BLE entry, or a fresh
            // ZD-S-C3 advertisement. An unrelated XInput cable must not
            // resurrect a card for a pad that is powered off (2026-11-25
            // review, HIGH-1).
            ulong address;
            if (!TryResolveLiveAddress(zdUsb, out address)) return found;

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

        /// <summary>
        /// Picks the address for this refresh's card from the cheapest live
        /// signal available. Each online enumeration runs at most once per
        /// refresh: a powered-off pad used to pay for IsBleDeviceOnline twice
        /// (2026-11-16 review, M2). Only zdUsb (the 11C0:5505 collection) may
        /// short-circuit the BLE lookups: XInput wired is not ZD identity.
        /// </summary>
        private bool TryResolveLiveAddress(bool zdUsb, out ulong address)
        {
            ulong saved = SavedAddressValue();
            address = saved;

            // Wired exception: the BLE side stops advertising and the ZD USB
            // collection proves the cable is this pad's. No BLE lookup can
            // change the outcome, so none is made.
            if (zdUsb && saved != 0)
            {
                _identityNote = null;
                RememberLiveEvidence(saved);
                return true;
            }

            // A real battery reply is the strongest live signal there is.
            // While it holds, skip every AEP lookup: the 2026-11-16 online
            // checks ran up to three enumerations per refresh and competed
            // with the GATT read that follows them (2026-11-29 regression).
            if (_liveEvidence != 0)
            {
                _identityNote = null;
                address = _liveEvidence;
                return true;
            }

            // Preferred identity: the paired ZD-S-C3 entry whose FF00 service
            // Windows already cached, but only while that device is actually
            // online (2026-11-15: a remembered entry is not a live card).
            bool offlineChecked;
            IdentityInfo paired = FindPairedIdentity(out offlineChecked);
            if (paired != null)
            {
                address = paired.Address;
                RememberLiveEvidence(address);
                return true;
            }

            // Unpaired but currently connected: a live identity even though
            // Windows has no FF00 service entry for it. Skipped when the
            // paired lookup has already asked the same question this refresh.
            if (saved != 0 && !offlineChecked && IsBleDeviceOnline(saved))
            {
                RememberLiveEvidence(saved);
                return true;
            }

            // Last resort: a fresh advertisement scan. A miss is cached for
            // ScanMissSeconds so a powered-off pad does not make every refresh
            // wait for the full scan timeout.
            ControllerAddress scanned = KnownOrScan(zdUsb);
            if (scanned == null) return false;
            address = scanned.Address;
            RememberLiveEvidence(address);
            return true;
        }

        /// <summary>
        /// Records an address that a live signal just proved. The evidence has
        /// no time window: it lasts until a real read fails, then the next
        /// Discover runs the full online check again.
        /// </summary>
        private void RememberLiveEvidence(ulong address)
        {
            if (address != 0) _liveEvidence = address;
        }

        private void ForgetLiveEvidence()
        {
            _liveEvidence = 0;
        }

        private ControllerAddress KnownOrScan(bool zdUsb)
        {
            lock (_scanLock)
            {
                // While wired the BLE side stops advertising (measured: no
                // packets for 12 s), so a scan cannot find it. Fall back to the
                // address learned during an earlier wireless session, but only
                // when the ZD USB collection proves the cable is this pad's:
                // another wired Xbox pad also makes XInput report "wired".
                if (zdUsb)
                {
                    ControllerAddress saved = LoadSavedAddress();
                    if (saved != null) return saved;
                }

                if (_scanHit != 0)
                {
                    _scanHitUsed = true;
                    return RememberedHit(_scanHit);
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
                    // Remembered, not persisted: an advertisement only proves
                    // the device is nearby. Read() saves the address after a
                    // real battery reply (2026-12-25 review).
                    _scanHit = found.Address;
                    _scanHitUsed = false;
                }
                else
                {
                    _scanMissAt = DateTime.Now;
                }
            }
            return found;
        }

        private static ControllerAddress RememberedHit(ulong address)
        {
            ControllerAddress hit = new ControllerAddress();
            hit.Address = address;
            hit.Name = "ZD-S-C3";
            hit.Found = true;
            return hit;
        }

        /// <summary>
        /// Drops the remembered scan hit. With onlyIfUsed, only when this
        /// refresh's card came from that hit (a cached Read proves nothing).
        /// </summary>
        private void ForgetScanHit(bool onlyIfUsed)
        {
            lock (_scanLock)
            {
                if (onlyIfUsed && !_scanHitUsed) return;
                _scanHit = 0;
                _scanHitUsed = false;
            }
        }

        /// <summary>A real battery reply is fresh evidence for the hit.</summary>
        private void ConfirmScanHit()
        {
            lock (_scanLock)
            {
                _scanHitUsed = false;
            }
        }

        /// <summary>Keeps the remembered hit only when this read got a real reply.</summary>
        private void UpdateScanHitAfterRead(DeviceReading reading)
        {
            if (reading.Percent.HasValue) ConfirmScanHit();
            else ForgetScanHit(false);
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
        /// opens a BluetoothLEDevice. offlineChecked is true when the online
        /// check already ran and said no, so the caller need not repeat it.
        /// </summary>
        private static IdentityInfo FindPairedIdentity(out bool offlineChecked)
        {
            offlineChecked = false;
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

                // The FF00 entry can outlive the device: Windows keeps the
                // service cache after the pad powers off. A card needs a live
                // signal, not just a remembered identity.
                if (!IsBleDeviceOnline(saved))
                {
                    offlineChecked = true;
                    // Keep a query failure recorded by the online check.
                    _identityNote = string.IsNullOrEmpty(_identityNote)
                        ? "BLE 未在线"
                        : "BLE 未在线（" + _identityNote + "）";
                    return null;
                }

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
        /// True only while the saved ZD address has a live BLE signal. The
        /// two checks are read-only enumerations and never open a connection:
        /// a connected paired entry, or an unpaired entry that is advertising
        /// right now. A remembered FF00 service entry is NOT enough.
        /// </summary>
        private static bool IsBleDeviceOnline(ulong saved)
        {
            if (saved == 0) return false;
            if (HasConnectedPairedEntry(saved)) return true;
            return HasConnectedBleEntry(saved);
        }

        private static bool HasConnectedPairedEntry(ulong saved)
        {
            try
            {
                List<string> props = new List<string>();
                props.Add(ConnectedProperty);

                bool completed;
                DeviceInformationCollection paired = Await(
                    DeviceInformation.FindAllAsync(
                        BluetoothLEDevice.GetDeviceSelectorFromPairingState(true), props),
                    GattTimeoutMs, out completed);
                if (!completed || paired == null) return false;

                foreach (DeviceInformation info in paired)
                {
                    if (info == null || !IdCarriesAddress(info.Id, saved)) continue;
                    object value;
                    if (!info.Properties.TryGetValue(ConnectedProperty, out value)) continue;
                    if (Convert.ToBoolean(value, CultureInfo.InvariantCulture)) return true;
                }
            }
            catch (Exception ex)
            {
                // Conservative: an unreadable flag never keeps a card alive,
                // but the reason stays visible in IdentityNote.
                AppendIdentityNote("已配对条目查询失败：" + Describe(ex));
            }
            return false;
        }

        /// <summary>
        /// Exact name match for the one BLE identity this provider owns.
        /// An unauthenticated prefix match ("ZD-S") would accept any nearby
        /// device with a similar name as the controller (2026-12-25 review).
        /// </summary>
        private static bool IsKnownName(string name)
        {
            return !string.IsNullOrEmpty(name) &&
                   string.Equals(name, KnownName, StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasConnectedBleEntry(ulong saved)
        {
            try
            {
                // Connected-status selector: unlike "pairing state false",
                // this does not return remembered devices that are absent.
                bool completed;
                DeviceInformationCollection connected = Await(
                    DeviceInformation.FindAllAsync(
                        BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(
                            BluetoothConnectionStatus.Connected)),
                    GattTimeoutMs, out completed);
                if (!completed || connected == null) return false;

                foreach (DeviceInformation info in connected)
                {
                    if (info == null || string.IsNullOrEmpty(info.Name)) continue;
                    if (!IsKnownName(info.Name)) continue;
                    if (IdCarriesAddress(info.Id, saved)) return true;
                }
            }
            catch (Exception ex)
            {
                // A failed enumeration must not create a card by itself, but
                // --test diagnostics need to see why the card is missing.
                AppendIdentityNote("已连接条目查询失败：" + Describe(ex));
            }
            return false;
        }

        /// <summary>
        /// Adds a reason to IdentityNote without hiding one recorded earlier
        /// in the same lookup (for example "FF00 服务无命中").
        /// </summary>
        private static void AppendIdentityNote(string reason)
        {
            _identityNote = string.IsNullOrEmpty(_identityNote)
                ? reason
                : _identityNote + "；" + reason;
        }

        /// <summary>
        /// Shared identity test for the standard BLE provider: the entry name is
        /// exactly ZD-S-C3, its id carries the saved controller address and
        /// Windows' FF00 service cache lists it. Read-only. A failed check
        /// returns false with IdentityNote filled in so callers can report
        /// the reason instead of hiding the card silently.
        /// </summary>
        public static bool IsZhidongVendorDevice(string name, string deviceId)
        {
            _identityNote = null;
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(deviceId)) return false;
            if (!IsKnownName(name)) return false;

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
                if (!IsKnownName(info.Name)) continue;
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
                // Connected() is XInputGetState == ERROR_SUCCESS for this slot,
                // exposed by the existing XInputProvider helper (the local
                // branch's TryGetState(packet) does not exist on this tree).
                if (!XInputNative.Connected(slot)) continue;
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
                    if (!IsKnownName(name)) return;
                    // The pad advertises the FF00 vendor service. A device that
                    // reuses the name but advertises a different service set is
                    // not this controller (2026-12-25 review). An empty list is
                    // tolerated: passive scans do not always carry it.
                    bool anyUuid = false;
                    bool hasVendorUuid = false;
                    foreach (Guid uuid in e.Advertisement.ServiceUuids)
                    {
                        anyUuid = true;
                        if (uuid == ServiceUuid)
                        {
                            hasVendorUuid = true;
                            break;
                        }
                    }
                    if (anyUuid && !hasVendorUuid) return;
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
            if (cached != null)
            {
                // A cached value did not reach the pad, so a remembered scan
                // hit used for this card is not confirmed: rescan next time.
                ForgetScanHit(true);
                return cached;
            }

            bool reachable = device != null && !string.IsNullOrEmpty(device.HidPath);
            DeviceReading reading = reachable
                ? ReadOnce(device, wired)
                : Failure("设备路径为空");

            // Only a real reply keeps the remembered scan hit; any failed read
            // drops it so the next refresh needs fresh evidence again.
            UpdateScanHitAfterRead(reading);

            // Live evidence follows the same rule: a real reply refreshes it,
            // a failed real read drops it so the next Discover checks the pad
            // again instead of trusting a stale address.
            if (reachable)
            {
                if (reading.Percent.HasValue)
                {
                    ulong proven = ParseAddress(device.Id);
                    RememberLiveEvidence(proven);
                    // Only an address that really answered the battery query
                    // may become the saved controller identity; an
                    // advertisement alone must not overwrite it.
                    if (proven != 0) SaveAddress(proven);
                }
                else
                {
                    ForgetLiveEvidence();
                }
            }

            // 2026-11-29: a failed BLE read is a transport problem, not proof
            // that the pad is asleep. The card exists only because Discover
            // found a live identity this refresh, so keep it online and let
            // Error carry the reason instead of greying it as "sleeping".
            // A powered-off pad loses its identity signal on a later Discover
            // and drops the card there.
            if (!reading.Online && !reading.Sleeping)
            {
                reading.Online = true;
            }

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

            // B (2026-11-29): a failed BLE read still serves the last value that
            // was actually measured, labelled with its time. Without this the
            // card reads "—" on most refreshes even though the pad answered a
            // minute ago.
            if (!reading.Percent.HasValue)
            {
                DeviceReading last = LastGood(device == null ? null : device.Id);
                if (last != null)
                {
                    reading.Percent = last.Percent;
                    reading.Level = last.Level;
                    reading.Stale = true;
                    // Keep the real measurement time: the card's HH:mm and the
                    // "缓存 HH:mm" label must point at the last measured value,
                    // not at this failure (README:228).
                    reading.UpdatedAt = last.UpdatedAt;
                    reading.Detail = (wired ? "BLE 有线" : "BLE 无线")
                        + " · 缓存 " + last.UpdatedAt.ToString("HH:mm");
                }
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

        /// <summary>
        /// One full read, plus a single retry when the link was not ready:
        /// service discovery timed out, or the vendor service was found but
        /// its characteristics were not readable yet (2026-11-29, seen on the
        /// DeskBox --json cadence). A no-reply timeout is NOT retried,
        /// because connecting again immediately makes the pad's throttle
        /// worse. The retry reopens the device instead of reusing a service
        /// object that may belong to a link that has already dropped.
        /// </summary>
        private DeviceReading ReadOnce(DeviceInfo device, bool wired)
        {
            int started = Environment.TickCount;
            DeviceReading first = ReadOnceAttempt(device, wired);
            if (!IsTransientReadFailure(first)) return first;

            // Only retry when the first attempt failed fast. A service
            // enumeration timeout already spent ~8 s; a second full open
            // would be cut off by the --json read budget and turn a clear
            // error into "读取超时" (2026-11-29 measurement).
            if (Environment.TickCount - started > RetryFirstAttemptBudgetMs)
                return first;

            Thread.Sleep(RetryPauseMs);
            return ReadOnceAttempt(device, wired);
        }

        private static bool IsTransientReadFailure(DeviceReading reading)
        {
            if (reading == null || reading.Percent.HasValue) return false;
            if (string.IsNullOrEmpty(reading.Error)) return false;
            return reading.Error.IndexOf("服务枚举失败", StringComparison.Ordinal) >= 0
                || reading.Error.IndexOf("未找到 FF01/FF02 特征", StringComparison.Ordinal) >= 0;
        }

        private DeviceReading ReadOnceAttempt(DeviceInfo device, bool wired)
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
                    return Failure(error);
                }

                service = FindVendorService(bt, ref abandoned, out error);
                if (service == null)
                {
                    return Failure(error);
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
                return Failure("未找到 FF01/FF02 特征");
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
                // A timed-out reply is a transport failure, not proof of
                // sleep: Read() keeps the card online with this reason.
                return Failure("未收到电量回复");
            }

            DeviceReading r = new DeviceReading();
            r.UpdatedAt = DateTime.Now;
            r.Online = true;
            r.Raw = Hex(frame);
            // Set on every path (format, sequence and range rejects too): the
            // four-byte reply has no charge flag, so charging is inferred from
            // the cable and must never be reported as known (README:227).
            r.Charging = wired;
            r.ChargingKnown = false;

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
                // A stale fallback is not a successful read: retry it after
                // FailureRetrySeconds, not the 60 s success window.
                if (_cached.Percent.HasValue && !_cached.Stale)
                    window = wired ? ChargingCacheSeconds : SuccessCacheSeconds;
                else
                    window = FailureRetrySeconds;
                if ((DateTime.Now - _cachedAt).TotalSeconds >= window) return null;

                DeviceReading copy = new DeviceReading();
                // User decision 2026-11-25: keep the cached number visible and
                // label the source and the time it was actually measured
                // (README: "缓存 + 时刻"). Clearing it made the UI fall back to
                // a grey "last reading" plus "电量不可读", which read worse
                // than showing the value with its caveat.
                copy.Percent = _cached.Percent;
                copy.Level = _cached.Level;
                copy.Stale = true;
                copy.Charging = _cached.Charging;
                copy.ChargingKnown = _cached.ChargingKnown;
                copy.Online = _cached.Online;
                copy.Sleeping = _cached.Sleeping;
                copy.UpdatedAt = _cached.UpdatedAt;
                copy.Error = _cached.Error;
                copy.Raw = _cached.Raw;
                copy.Detail = _cached.Percent.HasValue
                    ? (wired ? "BLE 有线" : "BLE 无线")
                        + " · 缓存 " + _cached.UpdatedAt.ToString("HH:mm")
                    : _cached.Detail;
                return copy;
            }
        }

        private void StoreCache(DeviceReading reading, string id)
        {
            lock (_cacheLock)
            {
                // A different controller must not inherit the previous value:
                // drop the last-good copy as soon as the identity changes.
                if (_cachedId != id)
                {
                    _lastGood = null;
                    _lastGoodId = null;
                    _lastGoodAt = DateTime.MinValue;
                }

                _cached = reading;
                _cachedId = id;
                _cachedAt = DateTime.Now;

                // Only a real measurement becomes the new last-good. A stale
                // fallback carries the failure time (or the preserved
                // measurement time) and must not reset the 600 s expiry, or a
                // failing link would keep an old percentage forever and drift
                // the "缓存 HH:mm" stamp forward on every failure.
                if (reading != null && reading.Percent.HasValue && !reading.Stale)
                {
                    _lastGood = reading;
                    _lastGoodId = id;
                    _lastGoodAt = DateTime.Now;
                }
            }
        }

        /// <summary>
        /// The last measured percentage for this same device, or null when the
        /// device changed or the value is older than LastGoodMaxSeconds.
        /// </summary>
        private DeviceReading LastGood(string id)
        {
            lock (_cacheLock)
            {
                if (_lastGood == null) return null;
                if (_lastGoodId != id) return null;
                if ((DateTime.Now - _lastGoodAt).TotalSeconds >= LastGoodMaxSeconds)
                    return null;
                return _lastGood;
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
            // DeviceReading defaults ChargingKnown to true, which would make a
            // failed wireless read look like "电池放电中". The BLE reply has no
            // charge bit, so a failure never proves the charge state.
            r.ChargingKnown = false;
            r.Error = error;
            return r;
        }

        private static GattCharacteristic AwaitCharacteristic(
            GattDeviceService service, Guid uuid, ref bool abandoned)
        {
            bool completed;
            GattCharacteristicsResult result = Await(
                service.GetCharacteristicsForUuidAsync(uuid, BluetoothCacheMode.Uncached),
                GattTimeoutMs, out completed);
            if (!completed)
            {
                // The operation is still in flight: the caller must not Dispose
                // the service or the device under it (see Await).
                abandoned = true;
                return null;
            }
            if (result == null ||
                result.Status != GattCommunicationStatus.Success ||
                result.Characteristics == null || result.Characteristics.Count == 0)
            {
                return null;
            }
            return result.Characteristics[0];
        }

        /// <summary>
        /// Blocks on a WinRT async operation with a deadline by polling
        /// IAsyncOperation.Status and calling GetResults() once it settles.
        /// AsTask()/await are deliberately not used: they live in
        /// System.Runtime.WindowsRuntime and require the unified Windows.winmd
        /// metadata, so a machine without the Windows SDK fails to compile
        /// (CS0012). Status polling only needs Windows.Foundation.winmd.
        ///
        /// A faulted operation rethrows its own exception (unwrapped, unlike
        /// Task.Wait). completed is false when the deadline passed; the caller
        /// MUST then leave abandoned set, because disposing a device while one
        /// of its async operations is still in flight blocks until that
        /// operation finishes (measured: 40 s+ with the controller asleep).
        /// </summary>
        private static GattCommunicationStatus Await(
            IAsyncOperation<GattCommunicationStatus> op, int timeoutMs, out bool completed)
        {
            completed = false;
            if (op == null) return GattCommunicationStatus.Unreachable;

            if (!WaitForSettle(op, timeoutMs, out completed))
            {
                return GattCommunicationStatus.Unreachable;
            }
            return op.GetResults();
        }

        private static GattCommunicationStatus AwaitWrite(
            IAsyncOperation<GattWriteResult> op, int timeoutMs, out bool completed)
        {
            completed = false;
            if (op == null) return GattCommunicationStatus.Unreachable;

            if (!WaitForSettle(op, timeoutMs, out completed))
            {
                return GattCommunicationStatus.Unreachable;
            }
            return op.GetResults().Status;
        }

        private static T Await<T>(IAsyncOperation<T> op, int timeoutMs, out bool completed)
        {
            completed = false;
            if (op == null) return default(T);

            if (!WaitForSettle(op, timeoutMs, out completed))
            {
                return default(T);
            }
            return op.GetResults();
        }

        /// <summary>
        /// The one poll loop behind the Await overloads: true on Completed,
        /// false when timeoutMs passed first. A faulted operation throws its
        /// own ErrorCode; a canceled one throws OperationCanceledException.
        /// </summary>
        private static bool WaitForSettle<T>(
            IAsyncOperation<T> op, int timeoutMs, out bool completed)
        {
            completed = false;

            int started = Environment.TickCount;
            while (op.Status == AsyncStatus.Started)
            {
                // TickCount wraps every ~49 days; the unchecked difference stays
                // correct across a wrap for any timeout shorter than that.
                if (unchecked(Environment.TickCount - started) > timeoutMs)
                {
                    return false;
                }
                Thread.Sleep(10);
            }

            AsyncStatus status = op.Status;
            if (status == AsyncStatus.Completed)
            {
                completed = true;
                return true;
            }
            if (status == AsyncStatus.Error)
            {
                Exception error = op.ErrorCode;
                if (error != null) throw error;
                throw new Exception("WinRT async operation failed");
            }

            // AsyncStatus.Canceled: the operation will never produce a result.
            throw new OperationCanceledException();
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
#endif
