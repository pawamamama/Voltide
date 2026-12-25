#if !NO_BLE
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Microsoft.Win32;
using Voltide.Interop;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Foundation;

namespace Voltide.Providers
{
    public partial class ZhidongBleProvider
    {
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
    }
}
#endif
