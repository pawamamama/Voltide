# Provider architecture

## Data flow

```
HidNative.Enumerate()            one HID catalog per refresh
        |
        v
DeviceManager.RefreshCore()      iterates registered providers
        |
        v
IDeviceProvider.Discover()       filter catalog -> DeviceInfo[]
        |
        v
IDeviceProvider.Read()           open HidSession, query, parse -> DeviceReading
        |
        v
DeviceSnapshot                   copied under lock; the UI only reads snapshots
```

The UI has no knowledge of brands or protocols. A provider may only fill
`DeviceInfo` and `DeviceReading`; it must not reference `src/UI/`.

## The interface

`src/Providers/IDeviceProvider.cs`:

```csharp
public interface IDeviceProvider
{
    string Name { get; }
    List<DeviceInfo> Discover(List<HidDeviceInfo> catalog);
    DeviceReading Read(DeviceInfo device);
}
```

### `Discover(catalog)`

- Receives the full HID catalog; do **not** call `HidNative.Enumerate()` again.
- Do **not** open a device here. Discovery must stay cheap and non-blocking.
- Filter by VID/PID, report length, usage page, product/manufacturer string.
- Deduplicate when one physical device exposes several collections.
- Return an empty list when nothing matches; never return `null`.

### `Read(device)`

- Open a `HidSession` for `device.HidPath`, query, parse, dispose.
- Always set `UpdatedAt`, `Online`, and either `Percent` or `Error`.
- Return a reading even on failure. Throwing is a last resort; `DeviceManager`
  catches it but the stack trace is lost behind `ex.Message`.
- Distinguish "device busy" (`Write` failed) from "device asleep"
  (write succeeded, reply timed out) in `Error`/`Sleeping`.
- Never invent a percentage when the reply is unknown. Use `Percent = null`.

### Registration

`src/Core/DeviceManager.cs`, constructor:

```csharp
_providers.Add(new LogitechProvider());
_providers.Add(new MchoseProvider());
// ...
_providers.Add(new YourBrandProvider());
```

Order is not significant, but keep related providers together. One class per
brand/variant; do not add brand logic to `DeviceManager`.

## `HidSession`

`src/Interop/HidNative.cs` wraps an overlapped HID handle.

| Member | Use |
|---|---|
| `new HidSession(path, inputLen, outputLen)` | Opens with read + write access |
| `new HidSession(path, inputLen, outputLen, true)` | Read-only; for passive listeners that must not inject bytes |
| `Write(byte[] report, int timeoutMs)` | `WriteFile` with timeout; returns `false` on timeout/error |
| `SetOutputReport(byte[] report)` | Control-pipe SET_REPORT; some firmware only answers this way |
| `Read(int timeoutMs)` | Returns one input report, or `null` on timeout |
| `Flush(int idleMs)` | Drains up to 32 stale reports before querying |
| `Handle` | Raw handle for `HidD_SetFeature` / `HidD_GetFeature` |
| `Dispose()` | Closes the event and device handle |

Rules of thumb:

- Always `using (HidSession s = ...)` or `try/finally { s.Dispose(); }`.
- Call `Flush(30)` first; stale replies otherwise desynchronize the parser.
- `Write()` first, then `SetOutputReport()` as a fallback (NuPhy, MCHOSE).
- Poll in short slices; do not block the refresh for seconds.
- Feature-report protocols (`HidD_GetFeature`) use `Handle` directly.

## Bluetooth battery (`BluetoothBatteryProvider`)

Not every device speaks HID. A NuPhy Node 75 in Bluetooth mode implements the
standard BLE GATT **Battery Service** (`0x180F`) with the **Battery Level**
characteristic (`0x2A19`) — the same value Windows Settings shows. Its wired /
2.4G HID channel does not return a usable percentage (see KI-07), so Bluetooth
is the only path that works there.

This provider is the one exception to "everything goes through `HidNative`":

```
Windows.Devices.Enumeration   paired BLE devices (WinRT, no HID catalog)
        |
        v
BluetoothBatteryProvider.Discover()   one DeviceInfo per paired BLE device
        |
        v
Read()  -> BluetoothLEDevice.FromIdAsync
        -> GetGattServicesForUuidAsync(0x180F)
        -> GetCharacteristicsForUuidAsync(0x2A19)
        -> ReadValueAsync
```

### Discovery

- `catalog` is ignored: the provider enumerates
  `BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)` directly. There is
  no HID path to filter on.
- `DeviceInformation` does **not** expose a service list, so discovery cannot
  know whether a device has a battery service. Every paired BLE device with a
  name becomes one `DeviceInfo`; `Read()` decides whether it is readable.
- `DeviceInfo.HidPath` carries the WinRT association-endpoint id, not a HID
  path — that is what `BluetoothLEDevice.FromIdAsync` expects.
- `Brand` and `Name` are the device name, `Kind` is `Keyboard`, `Detail` is
  `蓝牙`. The card's model line stays empty because there is no model string.

### Read and cache policy

- A **live** read (`BluetoothCacheMode.Uncached`) is attempted only when
  `BluetoothLEDevice.ConnectionStatus` is `Connected`. On a sleeping keyboard
  the query blocks for seconds and then reports `Unreachable` (measured ~8 s),
  which would delay every refresh.
- Without a live link the cached value is **not reported**: `Read()` sets
  `Online = false`, `Sleeping = true` and no percentage, so the card stays as
  "设备休眠中" with its last value. `Detail` is always the transport ("蓝牙"),
  never a connection or freshness state.
- If the link is still `Connected` but the live read fails, the cached value is
  still not reported, but the card stays online with no percentage (`Error`
  names the failed live read) instead of disappearing.
- Each WinRT operation is wrapped in a deadline (`Await`). When a deadline
  passes, the device is **not** disposed: disposing while an operation is in
  flight blocks until that operation finishes (measured 40 s+). The object is
  left to the GC.
- `0x2A19` has no charging flag, so `Charging = false` and
  `ChargingKnown = false`. A percentage outside `0..100` is an error, never a
  clamped value. Because `ChargingKnown` is false, the card shows
  "充电状态未知" instead of claiming charging or discharging.

### Build and diagnostics

- The provider uses WinRT, so `build.ps1` and `run.ps1` reference
  `Windows.winmd` plus `System.Runtime.dll` / `System.Runtime.WindowsRuntime.dll`
  from the Windows SDK and the .NET Framework directory. The newest installed
  `UnionMetadata` version is picked automatically; no NuGet package is involved.
- `run.ps1` can no longer use `Add-Type` (it calls `Assembly.Load()` on every
  reference and fails on a winmd, HRESULT `0x80131047`). It now compiles the
  sources with `csc.exe` into a temporary DLL and loads the bytes, so Smart App
  Control still sees no executable.
- `Voltide-Test.exe --test` prints a `bluetooth` section from `Diagnose()`:
  paired BLE devices, address, connection state, GATT services, and the status
  of every step when the battery cannot be read.

### Limits

- Only **BLE** devices are enumerated. Classic-only headphones/controllers do
  not appear here.
- A keyboard that is paired over BLE but currently active over 2.4G/wired can
  produce a second card next to the HID one; the BT card then shows the cached
  value or a sleep/error state.
- The cached value can lag behind the hardware. It is what Windows last
  observed, not a fresh measurement.

## Adding a provider

1. Create `src/Providers/YourBrandProvider.cs`.
2. Implement discovery and a single read path.
3. Register it in `DeviceManager`.
4. Build and run the console test.

```csharp
using System;
using System.Collections.Generic;
using Voltide.Core;
using Voltide.Interop;

namespace Voltide.Providers
{
    public class YourBrandProvider : IDeviceProvider
    {
        private const ushort VendorId = 0x0000;
        private const int ReportSize = 64;

        public string Name { get { return "YourBrand HID"; } }

        public List<DeviceInfo> Discover(List<HidDeviceInfo> catalog)
        {
            List<DeviceInfo> found = new List<DeviceInfo>();
            if (catalog == null) return found;

            foreach (HidDeviceInfo h in catalog)
            {
                if (h == null || h.VendorId != VendorId) continue;
                if (h.InputReportLength != ReportSize &&
                    h.OutputReportLength != ReportSize) continue;

                DeviceInfo d = new DeviceInfo();
                d.Id = "yourbrand-" + h.VendorId.ToString("X4") + ":" +
                       h.ProductId.ToString("X4");
                d.Brand = "YourBrand";
                d.Model = "Model";
                d.Name = d.Brand + " " + d.Model;
                d.ShortModel = d.Model;
                d.Kind = DeviceKind.Keyboard;
                d.VendorId = h.VendorId;
                d.ProductId = h.ProductId;
                d.HidPath = h.Path;
                d.ProviderName = Name;
                found.Add(d);
            }
            return found;
        }

        public DeviceReading Read(DeviceInfo device)
        {
            DeviceReading r = new DeviceReading();
            r.UpdatedAt = DateTime.Now;
            r.Level = BatteryLevel.Unknown;

            if (device == null || string.IsNullOrEmpty(device.HidPath))
            {
                r.Error = "设备路径为空";
                return r;
            }

            try
            {
                using (HidSession s = new HidSession(device.HidPath, ReportSize, ReportSize))
                {
                    s.Flush(30);
                    byte[] reply = s.Read(300);
                    if (reply == null)
                    {
                        r.Sleeping = true;
                        r.Error = "设备休眠";
                        return r;
                    }

                    int pct = reply[0];
                    if (pct > 100)
                    {
                        r.Online = true;
                        r.Error = "读数异常";
                        return r;
                    }

                    r.Percent = pct;
                    r.Level = BatteryMath.FromPercent(pct);
                    r.Online = true;
                    r.Raw = reply[0].ToString("X2");
                }
            }
            catch (Exception ex)
            {
                r.Error = ex.Message;
            }

            return r;
        }
    }
}
```

The sample above is a skeleton, not a protocol. Replace the constants and
parsing with values backed by a capture. Keep the C# 5 constraints: no string
interpolation, no `?.`, no expression-bodied members.

## Provider checklist

- [ ] Discovery filters before opening anything.
- [ ] One physical device produces one `DeviceInfo`.
- [ ] `Read()` sets `UpdatedAt`, `Online`, and `Percent` or `Error`.
- [ ] Failure to parse returns no percentage, not a guess.
- [ ] `HidSession` is disposed on every path.
- [ ] Charging, when inferred, sets `ChargingKnown = false`; the UI then shows
      "充电状态未知" rather than a charging or discharging claim.
- [ ] Registered in `DeviceManager`.
- [ ] `build.ps1` passes and `Voltide-Test.exe --test` shows no new exception.
- [ ] Protocol claims recorded in `docs/logs/`; unverified items in
      `docs/bugs/known-issues.md`.
