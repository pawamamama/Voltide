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
    public partial class ZhidongBleProvider : IDeviceProvider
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
    }
}
#endif
