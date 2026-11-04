using System;
using System.Collections.Generic;
using System.Threading;
using Voltide.Interop;
using Voltide.Providers;

namespace Voltide.Core
{
    public class DeviceSnapshot
    {
        public DeviceInfo Info;
        public DeviceReading Reading;
    }

    /// <summary>
    /// Owns all protocol providers and produces a stable snapshot for the UI.
    /// Refreshing happens on a background thread; the UI only ever reads snapshots.
    /// </summary>
    public class DeviceManager
    {
        private readonly List<IDeviceProvider> _providers = new List<IDeviceProvider>();
        private readonly object _lock = new object();
        private readonly object _refreshLock = new object();
        private List<DeviceSnapshot> _snapshots = new List<DeviceSnapshot>();

        public DeviceManager()
        {
            _providers.Add(new LogitechProvider());
            // AULA dongles share 3554:FA09 with MCHOSE; register first so the
            // more specific fingerprint wins (see AulaProvider header).
            _providers.Add(new AulaProvider());
            _providers.Add(new MchoseProvider());
            _providers.Add(new MchoseK7MouseProvider());
            _providers.Add(new MchoseA5MouseProvider());
            _providers.Add(new AsusRogProvider());
            _providers.Add(new AsusHeadsetProvider());
            _providers.Add(new TaiduProvider());
            _providers.Add(new NuphyProvider());
            _providers.Add(new BluetoothBatteryProvider());
            _providers.Add(new ZhidongBleProvider());
            _providers.Add(new ImecooProvider());
            _providers.Add(new InphicProvider());
            _providers.Add(new DeluxProvider());
            _providers.Add(new AtkMouseProvider());
            _providers.Add(new AtkHeadsetProvider());
            _providers.Add(new XInputProvider());
            _providers.Add(new RazerProvider());
            _providers.Add(new HeadsetProvider());
        }

        public List<DeviceSnapshot> Snapshot()
        {
            lock (_lock)
            {
                return new List<DeviceSnapshot>(_snapshots);
            }
        }

        /// <summary>Blocking. Safe to call from several threads: calls are serialized.</summary>
        public void Refresh()
        {
            lock (_refreshLock)
            {
                RefreshCore();
            }
        }

        private void RefreshCore()
        {
            List<DeviceSnapshot> next = new List<DeviceSnapshot>();

            // Enumerate once per refresh and share the result. Every provider used to
            // walk the whole HID tree itself, which cost ~400 ms per provider on a
            // machine with a busy USB stack — five providers meant two seconds of
            // identical work.
            List<HidDeviceInfo> catalog;
            try
            {
                catalog = HidNative.Enumerate();
            }
            catch
            {
                catalog = new List<HidDeviceInfo>();
            }

            // Several brands share one USB id (AULA and MCHOSE both ship
            // 3554:FA09 receivers). Providers are ordered most-specific-first,
            // so the first one to claim an interface path wins and later
            // providers cannot add a second card for the same device.
            HashSet<string> claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (IDeviceProvider p in _providers)
            {
                List<DeviceInfo> devices;
                try
                {
                    devices = p.Discover(catalog);
                }
                catch
                {
                    continue;
                }

                foreach (DeviceInfo d in devices)
                {
                    if (!string.IsNullOrEmpty(d.HidPath) && !claimed.Add(d.HidPath)) continue;

                    DeviceReading r;
                    try
                    {
                        r = p.Read(d);
                    }
                    catch (Exception ex)
                    {
                        // A provider that throws must not make its device
                        // vanish: keep the card and surface the message in
                        // --test. Online stays false because nothing proved
                        // the device is answering on this refresh.
                        r = new DeviceReading();
                        r.UpdatedAt = DateTime.Now;
                        r.Sleeping = true;
                        r.Error = ex.Message;
                        r.Level = BatteryLevel.Unknown;
                    }

                    DeviceSnapshot s = new DeviceSnapshot();
                    s.Info = d;
                    s.Reading = r;
                    next.Add(s);
                }
            }

            lock (_lock)
            {
                _snapshots = next;
            }
        }
    }
}
