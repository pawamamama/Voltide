# 2026-11-04 — Bluetooth battery provider

## Goal

Show a NuPhy Node 75 battery percentage in Voltide while the keyboard is in
Bluetooth mode. The HID configuration channel is unusable there (KI-07): the
battery byte comes back as zero in wired / 2.4G mode, and Windows claims the
other interfaces.

## Evidence

Measured on the Node 75 (`19F5:1030`, paired BLE name `Node 75 LP-1`) with
`Windows.Devices.Bluetooth` on Windows 11 22621, C# 5 / .NET Framework 4.8:

| Step | Result |
|---|---|
| `BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)` | 1 device: `Node 75 LP-1` |
| `BluetoothLEDevice.FromIdAsync` | 62 ms, `ConnectionStatus = Disconnected` |
| `GetGattServicesAsync` (cached) | 6 services |
| Battery service `0x180F` | present, characteristic `0x2A19` (`Read`, `Notify`) |
| `ReadValueAsync` (cached) | `0x64` = 100% |
| `GetGattServicesForUuidAsync` (uncached, sleeping keyboard) | `Unreachable` after ~7.7 s |

The value matches what Windows Settings displays, because Settings reads the
same GATT cache.

## Files changed

| File | Change |
|---|---|
| `src/Providers/BluetoothBatteryProvider.cs` | New provider (WinRT discovery + GATT read + `Diagnose()`) |
| `src/Core/DeviceManager.cs` | One line: register the provider |
| `src/Providers/NuphyProvider.cs` | Zero byte now means "unreadable", not 0% |
| `src/Program.cs` | `--test` prints the Bluetooth diagnostics section |
| `build.ps1` | Adds `Windows.winmd` + WinRT framework references |
| `run.ps1` | `Add-Type` replaced by `csc.exe` + `Assembly.Load(bytes)` |

## Design notes

- Discovery enumerates paired BLE devices; `DeviceInformation` exposes no
  service list, so `Read()` decides whether a battery service exists.
- A live (`Uncached`) read is only attempted when Windows reports the link as
  connected. Otherwise the cached value is shown and `Detail` says
  `蓝牙（缓存）`; a cached number is never labelled as live.
- `BluetoothLEDevice.Dispose()` is skipped when a GATT deadline passed:
  disposing with an operation in flight blocked for 40 s+ in testing.

## Verification

- `build.ps1`: GUI and test builds compile, exit code 0.
- `run.ps1` path tested with `--test` substituted for `--show`: compiles,
  loads, and runs.
- `Voltide-Test.exe --test`, keyboard paired over BLE but idle:
  - `devices: 3`
  - NuPhy HID card: `percent: null`, `error: 电量不可读（该通道返回空值）`
  - Bluetooth card: `percent: 100%`, `detail: 蓝牙（缓存）`, empty `error`
  - runtime ~1 s
- `NuphyProvider` no longer reports a fabricated 0%.

## Not verified

- A **live** (`Uncached`) read has not succeeded yet: the keyboard was asleep
  or off the BLE link during every attempt, so only the cached path was proven.
  The live path is exercised as soon as Windows reports `Connected`.
- No test with the keyboard switching between Bluetooth, 2.4G, and wired while
  Voltide is running.
- `Diagnose()` output when the keyboard is awake and connected.
