# Optimization roadmap

> Ordered by risk reduction per unit of effort. P0 must come before any claim
> of NuPhy support. Do not reorder without recording the reason here.

## Priority overview

| Priority | Item | Why now | Done when |
|---|---|---|---|
| P0 | Verify Node 75 on real hardware | Wrong layout means wrong or missing battery | Raw replies captured, stride and offset confirmed |
| P1 | Probe for a charging bit | `Charging` is currently inferred | A byte/bit correlates with charging across states |
| P2 | Adaptive profile layout | The hard-coded `64 + 32` may differ by model | Layout is read or selected per model, with a tested fallback |
| P3 | Multi-device deduplication | Two identical keyboards collapse into one card | Distinct devices produce distinct cards |
| P4 | Optional lighting/remap/sleep | Out of scope for a battery tool | Only if user demand justifies the extra protocol surface |

## P0 — Verify Node 75

**Problem:** The profile block layout comes from Air/Halo devices, not Node 75.
**Approach:**
1. Run the official NuPhy tool on a Node 75 with USBPcap enabled.
2. Locate the battery reply and record the full 65-byte frame.
3. Confirm the active-profile byte and `profile * 64 + 32` offset.
4. Add the captured frames to `docs/logs/` and mark KI-01 resolved.

**Risks:** Firmware revisions may differ. Capture 2.4G, wired, and Bluetooth.
**Do not:** Promote Node 75 to "supported" in the root README before this.

## P1 — Charging-state probe

**Problem:** No verified charge bit; `Charging` is `wired || percent >= 100`.
**Approach:**
1. Capture battery replies while charging and while discharging at the same
   percentage.
2. Diff the frames; test candidate bits by toggling charger state.
3. If found, set `ChargingKnown = true` and document the bit.
4. If not found, keep inference and state it explicitly in the UI/docs.

**Done when:** The behavior is either measured or documented as unknowable on
this channel.

## P2 — Adaptive profile layout

**Problem:** `ModeBlockSize = 64` and `BatteryInBlock = 32` are constants.
**Approach:**
- Prefer reading a profile count/size from the device if a command exposes it.
- Otherwise keep a per-model table keyed by product string/PID, defaulting to
  the current layout.
- Add a fixture-based parser test so layout changes can be checked without
  hardware (see KI-06).

**Done when:** Adding a model with a different stride does not require editing
shared protocol code.

## P3 — Multi-device deduplication

**Problem:** `Discover()` keys by `VID:PID`; two identical keyboards appear as
one device.
**Approach:**
- Extend the key with the HID collection suffix or a stable instance path.
- Keep the current "prefer wired, then `mi_01`" rule per physical device.
- Verify that one keyboard with several collections still yields one card.

**Done when:** Two devices of the same model show two independent readings, and
one device still shows one card.

## P4 — Optional lighting/remap/sleep

**Problem:** Voltide exposes battery only.
**Approach:**
- Treat as a separate feature, not a provider bug.
- Reuse the same framing/checksum layer; add commands one at a time.
- Define UI scope before implementing; do not expand the panel silently.

**Done when:** A written proposal exists and is accepted. Until then, no work.

## Maintenance notes

- Keep docs in English, code comments in the existing English style, and UI
  strings in Chinese.
- Any protocol change must update `docs/bugs/known-issues.md` in the same
  commit.
- Rebuild and run `Voltide-Test.exe --test` after every provider change.
