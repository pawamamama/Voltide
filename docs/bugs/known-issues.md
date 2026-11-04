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

- **Status:** Inferred
- **Area:** `Read()` in `src/Providers/NuphyProvider.cs`
- **Symptom:** The UI may show "charging" while the keyboard is simply wired or
  fully charged.
- **Cause:** The battery reply uses bit 7 of the value byte as a flag, but no
  verified charging flag exists on this channel. The provider sets
  `Charging = wired || percent >= 100` and `ChargingKnown = false`.
- **Impact:** Charging state is a guess, not a measurement. Consumers must not
  present it as measured data.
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
