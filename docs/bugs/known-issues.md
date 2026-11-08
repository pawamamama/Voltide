# Known issues and limitations

> Scope: current implementation as committed. Status values mean:
> **Unverified** — no hardware evidence; **Inferred** — derived from indirect
> signals; **By design** — accepted limitation; **Open** — needs work.

## KI-01 — NuPhy profile layout is not verified on Node 75

- **Status:** Unverified
- **Area:** `src/Providers/NuphyProvider.cs`
- **Symptom:** A NuPhy Node 75 may report no battery, or a wrong percentage,
  even though the device is discovered correctly.
- **Cause:** The profile block layout (`64` bytes per profile, battery at
  offset `+32`, active profile encoded as `0 = wired, 1 = 2.4G, 2 = BT1,
  3 = BT2`) was reverse-engineered from the Air/Halo generation in FerrisPulse.
  It has not been confirmed on a Node 75.
- **Impact:** The provider deliberately returns `Percent = null` with an error
  when the reply does not fit the expected frame, so a wrong value is unlikely
  but a missing value is possible.
- **Mitigation:** Capture USB traffic from the official NuPhy tool on a Node 75
  and confirm the profile stride and battery offset before advertising support.
- **Related:** `docs/logs/2026-11-04-nuphy-provider.md`, roadmap item P0.

## KI-02 — No charge bit on the NuPhy HID channel

- **Status:** Inferred; the UI now shows "充电状态未知"
- **Area:** `Read()` in `src/Providers/NuphyProvider.cs`, `src/UI/CardRenderer.cs`,
  `src/UI/TrayApp.cs`
- **Symptom:** The HID channel cannot say whether the keyboard is charging, so a
  wired or full keyboard used to be presented as "电池充电中" even when it was
  neither measured nor certain.
- **Cause:** The battery reply uses bit 7 of the value byte as a flag, but no
  verified charging flag exists on this channel. The provider sets
  `Charging = wired || percent >= 100` and `ChargingKnown = false`.
- **Impact:** Charging state is a guess, not a measurement. Since 2026-11-04 the
  UI honours `ChargingKnown`: when it is `false` the card shows
  "充电状态未知" and the tray never claims "充电中". A verified bit would be
  needed to show charging/discharging again.
- **Mitigation:** Probe other offsets/commands for a charging bit (roadmap P1),
  or read the value while the keyboard is known to be charging and compare.

## KI-03 — Only battery is implemented

- **Status:** By design (current scope)
- **Area:** `src/Providers/NuphyProvider.cs`
- **Symptom:** Lighting, key remapping, sleep timeout, and firmware information
  are not available in Voltide.
- **Cause:** Voltide is a battery monitor. The NuPhy port intentionally exposes
  only the two commands needed for mode and battery.
- **Impact:** Feature requests for configuration must not be treated as bugs.
- **Mitigation:** Treat as a separate feature; see roadmap P4.

## KI-04 — Devices sharing a VID may be misidentified

- **Status:** Open
- **Area:** `Discover()` in `src/Providers/NuphyProvider.cs`
- **Symptom:** Two different NuPhy models, or a non-NuPhy device that presents
  the same vendor ID / product string, can be labeled with the wrong model.
- **Cause:** The NuPhy wired PID `0xA011` is shared by multiple keyboards, and
  detection falls back to VID `0x19F5`, path substrings (`vid_19f5`, `nuphy`,
  `wh80`), and generic product strings.
- **Impact:** The card may show an incorrect model name. Battery readings may
  also be wrong if the device speaks a different protocol behind the same VID.
- **Mitigation:** Prefer the product string, keep the PID table as a fallback,
  and require a raw reply before declaring a new model supported. Related
  limitation already documented for MCHOSE/Wolf Spider in the root README.

## KI-05 — Multiple HID collections collapse to one device

- **Status:** By design (current heuristic)
- **Area:** `Discover()` in `src/Providers/NuphyProvider.cs`
- **Symptom:** A keyboard exposing several 65-byte collections produces one
  card, not several.
- **Cause:** Results are keyed by `VID:PID`; the provider prefers the wired
  interface, then the `mi_01` collection, mirroring FerrisPulse endpoint
  selection.
- **Impact:** If the preferred collection does not answer the battery command,
  the provider reports an error even though another collection might work.
- **Mitigation:** If hardware shows this, extend the key with the collection
  suffix or retry the remaining candidates (roadmap P2).

## KI-06 — No hardware-free protocol tests

- **Status:** Open
- **Area:** test coverage
- **Symptom:** `Voltide-Test.exe --test` exercises discovery and real HID I/O
  only. There is no fixture-based test for frame building or reply parsing.
- **Cause:** The project has no test framework or `.csproj`; the test build is
  the same sources compiled as a console executable.
- **Impact:** A regression in `BuildFrame()` or `WaitFor()` is only caught by
  review or by a real device.
- **Mitigation:** Add a small console fixture mode that feeds recorded replies
  into the parser (roadmap P2).

## KI-07 — Node 75 reports no battery in wired / 2.4G mode

- **Status:** Confirmed on hardware
- **Area:** NuPhy Node 75 HID configuration channel (interface `mi_03`)
- **Symptom:** In wired and 2.4G mode the keyboard answers the mode probe
  (`0x04`) but the battery command (`0x05`, offset `profile * 64 + 32`) returns
  an all-zero payload. Windows Settings shows no percentage in these modes
  either; only Bluetooth mode exposes a battery value.
- **Evidence (2026-11-04):** Reading the whole profile block (`0x05`, offset
  `profile * 64`, lengths 56 + 8) returns all zeros on both interfaces
  (`19F5:2620` dongle and `19F5:1030` wired) while charging with the cable
  plugged in, and again after unplugging in 2.4G mode. No byte differs between
  the two states, so there is no charge flag to read.
- **Cause:** The Node 75 firmware does not populate the Air/Halo profile block
  that `NuphyProvider` was written against. The HID interfaces `mi_00` /
  `mi_01` / `mi_02` are claimed by Windows (`CreateFile` fails with error 5),
  the config endpoint `mi_03` does not push unsolicited updates, and the 2.4G
  dongle's configuration channel answers `status=FF`.
- **Impact:** Wired and 2.4G battery is not readable through this channel. The
  standard BLE GATT battery service (`0x180F` / `0x2A19`) is the only working
  path, see `BluetoothBatteryProvider` and KI-09.
- **Mitigation:** Use Bluetooth mode. Do not add further protocol guesses to
  `NuphyProvider`; its constants stay as documented in KI-01.

## KI-08 — NuPhy HID channel used to show a false 0%

- **Status:** Fixed
- **Area:** `Read()` in `src/Providers/NuphyProvider.cs`
- **Symptom:** Before this change, wired / 2.4G mode produced `percent: 0%` with
  `charging: true` on every refresh, although the keyboard was powered.
- **Cause:** The reply byte was `0x00` (empty payload), and the provider only
  rejected values above 100, so zero was accepted as a reading.
- **Impact:** A fabricated 0% is worse than no reading: it looks like a dead
  battery. A real 0% cannot be distinguished here, because the keyboard shuts
  off instead of reporting it.
- **Mitigation:** `pct <= 0` now returns `Percent = null` with
  `电量不可读（该通道返回空值）`. Verified with `Voltide-Test.exe --test` on a
  Node 75 in wired mode.

## KI-09 — Bluetooth battery provider limitations

- **Status:** By design / Unverified
- **Area:** `src/Providers/BluetoothBatteryProvider.cs`
- **Limits:**
  - Only **BLE**-paired devices are enumerated. Classic-only devices (some
    headphones, older controllers) do not appear.
  - Discovery cannot tell whether a device has a battery service, because
    `DeviceInformation` has no service list. Every paired BLE device with a name
    becomes a card; `Read()` reports "设备未提供电池服务（0x180F）" for the others.
  - A 2.4G/wired NuPhy that is also BLE-paired can produce a second card. The
    Bluetooth card then shows the cached value or a sleep state.
  - `0x2A19` has no charge flag: `Charging` is always `false` and
    `ChargingKnown = false`. The UI therefore shows "充电状态未知".
  - The Node 75 exposes only the standard services (0x1800, 0x1801, 0x180A,
    0x180F, 0x1812, 0x1813). There is no vendor service, no `0x2BED` Battery
    Level Status, and Windows exposes no `System.Devices.BatteryLife` /
    `BatteryPlusCharging` property for the device. Measured 2026-11-04 while
    the keyboard was charging over USB in Bluetooth mode; see
    `docs/logs/2026-11-04-nuphy-charging.md`.
  - A live read is only attempted while Windows reports the link as connected.
    Without a live link no value is reported at all (`Online = false`,
    `Sleeping = true`), so the card stays as "设备休眠中" with its last value
    instead of showing a stale cached percentage.
- **Impact:** The card may be absent (classic-only), duplicated (2.4G + BLE
  paired), or one refresh behind the real percentage.
- **Mitigation:** Document the source in `DeviceReading.Detail`; do not remove
  the cached label to make the UI look fresher than it is.

## KI-10 — Building requires a Windows SDK

- **Status:** By design
- **Area:** `build.ps1`, `run.ps1`
- **Symptom:** Building fails with "Cannot find Windows.winmd" on a machine
  without the Windows 10/11 SDK.
- **Cause:** `BluetoothBatteryProvider` compiles against the WinRT projections
  in `C:\Program Files (x86)\Windows Kits\10\UnionMetadata\<version>\Windows.winmd`,
  plus `System.Runtime.dll` / `System.Runtime.WindowsRuntime.dll` from the .NET
  Framework directory. Both scripts pick the newest installed SDK version.
- **Impact:** No NuGet package and no extra runtime file is needed — WinRT ships
  with Windows 10/11 — but the build machine needs the SDK.
- **Mitigation:** Install any Windows 10/11 SDK, or remove the Bluetooth
  provider and its WinRT references from both scripts.

## KI-11 — AULA and MCHOSE receivers cannot be fully told apart

- **Status:** Unverified
- **Area:** `src/Providers/AulaProvider.cs`, `src/Providers/MchoseProvider.cs`
- **Symptom:** A 2.4G receiver is reported as "AULA F87 Pro" even if it belongs
  to a MCHOSE keyboard (or the other way round).
- **Cause:** Both brands ship `3554:FA09` receivers with the identical product
  string `2.4G Wireless Receiver` and the same 0x13/0x4A frame layout. The
  official AULA driver does not distinguish them either.
- **Impact:** `AulaProvider` claims a receiver only when the extra
  `FF04/0002` feature collection (8-byte feature report) is present, and is
  registered before `MchoseProvider`; `DeviceManager` then drops any later
  provider that resolves to the same HID path. A MCHOSE receiver that also
  exposes `FF04` would still be labelled AULA.
- **Mitigation:** Plug a MCHOSE receiver and compare its interface layout; if it
  also has `FF04`, look for a device-identifying query (the `0x44` status block
  answers 14 bytes and is not decoded yet) before trusting the label.
- **2026-11-06 verification:** With the AULA wired keyboard and its receiver
  both enumerated (state E), `--test` produced one AULA card and no MCHOSE
  duplicate. `DeviceManager` dropped the later provider on the same receiver
  HID path. This does **not** prove that no MCHOSE receiver exposes `FF04`.
- **Related:** `docs/logs/2026-11-04-aula-protocol.md`, README support list,
  `docs/sessions/2026-11-06-aula-fix/evidence/final-E.txt`.

## KI-12 — Xbox-compatible pad over Bluetooth exposes no battery to Windows

- **Status:** Resolved on hardware (2026-11-08); the BLE identity must stay unpaired
- **Area:** `src/Providers/ZhidongBleProvider.cs`,
  `src/Providers/BluetoothBatteryProvider.cs`, `src/Providers/XInputProvider.cs`
- **Symptom:** A Bluetooth pad stays on screen as connected but shows
  "电量不可读" with no percentage.
- **Cause:** The 致动-S 超级传奇 tested on 2026-11-04 enumerates as classic
  Bluetooth HID (BTHENUM, HID service `0x1124`), not BLE:
  `BluetoothLEDevice.FromBluetoothAddressAsync` returns `null`, there is no
  GATT service list, no Battery-class PnP node and no HID feature report.
  XInput returns `BATTERY_TYPE_DISCONNECTED` (type 0) for Bluetooth pads.
- **Impact:** Windows standard APIs cannot read it. The phone app's ~58% comes
  from the vendor service.
- **Mitigation:** The vendor service is `0xFF00` (`0xFF01` write, `0xFF02`
  notify). Query frame `03 87 00`; reply `04 87 <percent> <sn>`, byte 3 is the
  percentage. `ZhidongBleProvider` now connects on demand, writes one query,
  waits for one notification and disconnects. Do not keep a persistent BLE
  link or reuse a stale value.
- **2026-11-08 verification:** Wireless (classic Xbox connected, `ZD-S-C3`
  unpaired) read 74%, raw `04 87 4A 01`; pure wired read 98–100%, raw
  `04 87 62 01` / `04 87 64 01`, `charging=true`. **Keep `ZD-S-C3` unpaired**:
  once Windows pairs it, the OS keeps the BLE link open
  (`System.Devices.Aep.IsConnected=true` even with no app running) and the pad
  stops answering FF02 — subscribes and writes still report success, but no
  notification arrives. Pair only `Xbox Wireless Controller`. Disabling the
  Swift Pair notification stops the repeated "add ZD-S-C3" prompt without
  affecting manual pairing of other devices.
- **Related:** `docs/logs/2026-11-04-battery-accuracy.md`,
  `docs/sessions/2026-11-07-zd-controller-fix/REPORT.md`.

## KI-13 — AULA status-block battery offset is inferred

- **Status:** Resolved — `0x44` is not a battery gauge
- **Area:** `src/Providers/AulaProvider.cs`
- **Symptom:** `0x4A` stays at 100% even after RGB use; an earlier version
  showed 90% taken from the `0x44` block.
- **Cause:** `0x44` answers with 10 packets of configuration data. After a
  30-minute RGB discharge every packet was byte-identical, including the
  `5A A5` tail, so that byte is static and cannot be a battery level. The
  `0x44` path has been removed.
- **Impact:** `0x4A` is the only battery field. It has only ever answered 100;
  the card now labels it "2.4G · 档位" because the firmware appears to report a
  coarse level, not a precise percentage. Whether it steps 100/75/50/25 is
  still unverified.
- **Mitigation:** Observe `0x4A` over a long discharge. If it drops to
  75/50/25, record it as a level; if it never moves, document that the firmware
  only reports full.
- **2026-11-06 verification:** States A/B/C returned `frame[5] = 0x64` in both
  the baseline and final binaries. No value other than 100 was observed, so
  the coarse-level question remains open; no new mapping was introduced.
- **Related:** `docs/logs/2026-11-04-battery-accuracy.md`,
  `docs/sessions/2026-11-06-aula-fix/evidence/final-A.txt`, `final-B.txt`,
  `final-C.txt`.

## KI-14 — Any 258A:010C keyboard can be reported as an AULA F87 Pro

- **Status:** Unverified
- **Area:** `Discover()` in `src/Providers/AulaProvider.cs`
- **Symptom:** A non-AULA keyboard that enumerates as `258A:010C` gets an
  "AULA F87 Pro" card, and its HID path is claimed so no later provider can
  describe it.
- **Cause:** The wired-mode candidate is matched by VID/PID only. On the tested
  F87 Pro the product string is the generic "Gaming Keyboard" (manufacturer
  "BY Tech"), so no product-name filter can distinguish it.
- **Impact:** A mislabeled card. When the AULA dongle is also present, `_wired`
  is set and `Read()` returns the "USB 有线 · 仅充电状态" reading without
  querying `0x4A`, so the 2.4G percentage is not shown either.
- **2026-11-06 verification:** Cable-only state D is no longer unverified:
  `258A:010C` produced one AULA card with `percent=null`, `charging=true` and
  `USB 有线 · 仅充电状态`; no stale 2.4G percentage was shown. In state E
  (wired keyboard + receiver), a read-only `0x4A` probe on the receiver timed
  out 3/3, so the wired-only reading has hardware evidence. The generic ID
  false-positive risk remains open: no new device-identifying filter was added.
- **Mitigation:** Find a vendor-specific collection layout for the wired channel
  (the tested unit exposes a `0xFF00` collection with 6- and 520-byte feature
  reports) and require it before claiming the device. Do not guess a name
  filter from the generic string.
- **Related:** `docs/sessions/2026-11-06-aula-fix/evidence/final-D.txt`,
  `final-E.txt`, `final-E-probe.txt`.
