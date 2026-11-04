# Voltide documentation

This directory holds engineering notes. User-facing documentation stays in the
repository root `README.md`; the images here are referenced by it.

## Index

| Document | Problem it solves | When to read |
|---|---|---|
| [architecture/providers.md](architecture/providers.md) | Explains the `IDeviceProvider` contract, `HidSession`, registration, and the steps to add a device | Before adding or changing a provider |
| [bugs/known-issues.md](bugs/known-issues.md) | Lists known limitations, unverified protocol assumptions, and their impact | Before promising support, or when a reading looks wrong |
| [optimization/roadmap.md](optimization/roadmap.md) | Orders the follow-up work and defines what "done" means for each item | When planning the next change |
| [logs/2026-11-04-nuphy-provider.md](logs/2026-11-04-nuphy-provider.md) | Records the NuPhy provider port: source, frame layout, commands, verification | When auditing or revisiting the NuPhy implementation |
| [logs/2026-11-04-bluetooth-battery.md](logs/2026-11-04-bluetooth-battery.md) | Records the Bluetooth (BLE GATT) battery provider: measurements, cache policy, verification | When auditing the Bluetooth path or a missing BLE reading |
| [logs/2026-11-04-nuphy-charging.md](logs/2026-11-04-nuphy-charging.md) | Records the search for a Node 75 charging flag: GATT dump, live reads, Windows properties, UI decision | When the charging state on a card looks wrong |
| [logs/2026-11-04-inphic-protocol.md](logs/2026-11-04-inphic-protocol.md) | Records how the Inphic IN9 protocol was recovered (USBPcap failure, driver disassembly, live frames) | When auditing the IN9 provider or adding another Inphic model |
| [logs/2026-11-04-aula-protocol.md](logs/2026-11-04-aula-protocol.md) | Records the AULA F87 Pro dongle protocol (3554:FA09, 0x13/0x4A), the wired-mode dead end, and the ISP-mode caution | When auditing the AULA provider or another 3554:FA09 receiver |
| [logs/2026-11-04-xinput-ghost.md](logs/2026-11-04-xinput-ghost.md) | Records the XInput duplicate-card investigation: slot evidence, stale-slot dedup, type-0 battery handling | When an Xbox pad shows two cards or no percentage |
| [logs/2026-11-04-battery-accuracy.md](logs/2026-11-04-battery-accuracy.md) | Records the battery-accuracy pass: Delux link heartbeat, cached readings, Xbox Bluetooth evidence | When a device stays "live" after power-off or shows a bogus percentage |
| [logs/2026-11-04-zd-s32-battery.md](logs/2026-11-04-zd-s32-battery.md) | Records the ZhiDong ZD-S32 BLE battery protocol recovered from the official Flutter app: FF00/FF01/FF02, `03 87 sn` | When adding or auditing the ZhiDong controller provider |

## Document rules

- Directory and file names are English and kebab-case.
- One document answers one question; details belong in the narrowest file.
- Every protocol claim must say whether it was verified on hardware.
- New session records go under `logs/YYYY-MM-DD-topic.md`.
- Do not copy the root `README.md` feature list here.

## Related workspace docs

These documents live outside the repository and apply to every project on this
machine. They are not part of the Voltide source tree.

| Document | Purpose |
|---|---|
| `C:\Users\wangw\.claude\CLAUDE.md` | Behavior baseline, injected every turn |
| `C:\Users\wangw\.claude\CLAUDE-WORKFLOW-HANDOFF.md` | Machine setup facts (skills count, hooks, magpie endpoint, pitfalls) |
| `C:\Users\wangw\.claude\WORKFLOW-ALIGNMENT.md` | Open-source skill sources inventory |

## Screenshots

The root `README.md` references these files:

| File | Content |
|---|---|
| `panel.png` | The panel with two or three devices, at least one asleep |
| `panel-2-devices.png` | A two-device layout |
| `panel-4-devices.png` | A four-device layout showing horizontal scrolling |
| `tray-menu.png` | The tray context menu with one row hovered |
| `empty.png` | The empty state with the designer credit |
| `icon.png` | Application icon |

Capture them with the panel open and real hardware attached. Do not scale them
up: the interface is drawn at native resolution and looks best unmodified.
