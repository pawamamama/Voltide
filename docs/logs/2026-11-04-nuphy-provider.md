# 2026-11-04 — NuPhy battery provider port

## Goal

Add NuPhy keyboard battery support to Voltide without touching the UI or the
refresh pipeline. A new brand must remain one self-contained provider class.

## Source

Ported from **FerrisPulse**, `src/Hardware/NuphyDeviceHelper.cs`. The framing,
checksum, command IDs, reply validation, endpoint preference, and product-name
cleanup follow that implementation. Voltide-specific changes are limited to the
`IDeviceProvider` contract and `DeviceReading` mapping.

## Files changed

| File | Change |
|---|---|
| `src/Providers/NuphyProvider.cs` | New provider (discovery + mode/battery queries) |
| `src/Core/DeviceManager.cs` | One line: `_providers.Add(new NuphyProvider());` |

No other source file was modified.

## Protocol

Transport: HID output/input reports of **65 bytes**, report id `0`.

### Request frame

| Index | Value | Meaning |
|---|---|---|
| `[0]` | `0x00` | Report id |
| `[1]` | `0x55` | Start mark |
| `[2]` | command | `0x04` = mode, `0x05` = battery |
| `[3]` | `0x00` | Reserved |
| `[4]` | checksum | 8-bit sum of bytes `[5..64]` |
| `[5]` | length | Payload length |
| `[6..7]` | offset | Little-endian payload offset |
| `[8]` | `0x00` | Reserved |
| `[9..64]` | payload | Request data (empty for both queries) |

### Reply

- Device data at offset `N` is returned at `reply[9 + N]`.
- The reply is accepted only when `reply[1]` is `0xAA` or `0x55` and
  `reply[2]` echoes the command.

### Two commands

1. **Mode probe** — `0x04`, offset `0`, length `16`, up to 3 attempts.
   - `reply[9]`: active profile, `0 = wired, 1 = 2.4G, 2 = BT1, 3 = BT2`.
   - The value is clamped to `1` when out of range.
2. **Battery read** — `0x05`, offset `profile * 64 + 32`, length `1`,
   up to 2 attempts.
   - `reply[9] & 0x7F`: battery percentage.
   - Values above 100 are rejected and surfaced as `读数异常`.

Writes use `HidSession.Write()` first, then `HidSession.SetOutputReport()` as a
fallback. Replies are polled in six short slices (total about 300 ms).

## Discovery

- Candidate filter: `InputReportLength == 65` and `OutputReportLength == 65`,
  plus a NuPhy signal (VID `0x19F5`, path/product/manufacturer containing
  `nuphy`, path containing `vid_19f5` or `wh80`).
- Results are deduplicated by `VID:PID`. Within a key, the wired interface
  (`PID 0xA011` or `pid_a011` in the path) wins, then the `mi_01` collection.
- Model resolution prefers the cleaned product string; generic USB names are
  discarded and a PID table is used as fallback.

## Verification

| Check | Result |
|---|---|
| `build.ps1` compiles GUI and console test builds | Passed, exit code 0 |
| `Voltide-Test.exe --test` | `devices: 0` — no supported HID device attached to this machine |
| Real NuPhy hardware | **Not tested** |

`devices: 0` confirms the provider does not crash discovery or `Read()` on a
machine without NuPhy hardware. It does **not** confirm the protocol.

## Pending hardware verification

- [ ] Confirm Node 75 uses a 64-byte profile stride with battery at `+32`.
- [ ] Confirm the mode byte mapping (`0..3`) on Node 75.
- [ ] Capture the reply while charging and look for a charge flag.
- [ ] Confirm which HID collection answers on a dongle with multiple interfaces.
- [ ] Record the raw replies here and update `docs/bugs/known-issues.md`.

## Design decisions

- **No guessing.** If the frame does not match, return `Percent = null` and an
  error instead of a plausible-looking number.
- **Charging is inferred.** `ChargingKnown = false` tells the UI the value was
  not measured.
- **No UI changes.** The provider only fills `DeviceInfo` and `DeviceReading`.
- **Endpoint preference mirrors FerrisPulse** so one keyboard yields one card.

## Rollback

Remove `src/Providers/NuphyProvider.cs` and the registration line in
`src/Core/DeviceManager.cs`, then rebuild. Other providers are unaffected.
