# AULA F87 Pro (狼蛛) battery protocol

Date: 2026-11-04
Machine: LAPTOP-N0QJE165, Windows 11 22621
Probed with: `D:\claudework\_inbox\aula-probe\` (throwaway, not in repo)

## Device

| Field | Value |
|---|---|
| 2.4G VID / PID | `3554:FA09` |
| Product string | `2.4G Wireless Receiver` |
| Wired VID / PID | `258A:010C`, product string `Gaming Keyboard` |
| Wired (BT) VID / PID per vendor | `3554:FA09` (KB.ini `VID_Wireless`) |
| Official driver | `AULA F87 PRO Setup v2.1 20240514新板.exe` (Inno Setup, MFC `OemDrv.exe`) |

The vendor `app\Dev\kb\F87PRO\KB.ini` lists `VID=0x258a PID=0x010C` for wired and
`VID_Wireless=0x3554 PID_Wireless=0xfa09` for the 2.4G dongle, which confirms the
README note that AULA and MCHOSE share the receiver id.

## Dongle HID interfaces (3554:FA09)

| Interface | Usage | In | Out | Feature | Note |
|---|---|---|---|---|---|
| MI_00 | `0001/0006` | 9 | 2 | 0 | boot keyboard |
| MI_01 col01 | `FF02/0002` | 20 | 20 | 0 | **battery channel** |
| MI_01 col02 | `000C/0001` | 3 | 0 | 0 | consumer |
| MI_01 col03 | `0001/0080` | 2 | 0 | 0 | system control |
| MI_01 col04 | `0001/0006` | 21 | 0 | 0 | NKRO keyboard |
| MI_01 col05 | `0001/0002` | 8 | 0 | 0 | mouse |
| MI_01 col06 | `FF04/0002` | 0 | 0 | 8 | extra vendor collection |

The `FF04` feature collection is what `AulaProvider` uses to tell this receiver
apart from a plain MCHOSE one (see KI-11).

## Protocol

20-byte frame on report id `0x13`, sent with `HidD_SetOutputReport`, answered on
the interrupt-IN endpoint:

```
13 4A 01 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 5E   query
^^ ^^                                                 ^^
|  |                                                  +-- checksum = sum(byte 0..18) & 0xFF
|  +-- 0x4A = battery
+----- report id
```

Reply (observed, three times in a row):

```
13 4A 01 00 02 64 01 00 00 00 00 00 00 00 00 00 00 00 00 C5
            ^^ ^^ ^^
            |  |  +-- frame[6]: low nibble fullStatus, high nibble chargeStatus
            |  +----- frame[5]: percent (0x64 = 100)
            +-------- frame[4]: payload length (2)
```

- `frame[19]` of the reply = plain sum of `frame[0..18]`, verified.
- Charge flag measured 2026-11-04 on the same keyboard:
  - on battery: `13 4A 01 00 02 64 01 ... C5` → `frame[6] = 0x01`, high nibble 0
  - USB cable plugged in (dongle still attached, keyboard stays on 2.4G):
    `13 4A 01 00 02 64 10 ... D4` → `frame[6] = 0x10`, high nibble 1
  - percentage stayed at 100 in both states.
- `0x44` also answers (`13 44 0A 00 0E 00 03 03 01 00 00 04 04 07 00 11 20 01 00 B7`),
  a 14-byte status block; the fields are not decoded.
- The official driver's frame id `0x15` (and its `0x54` / `0x1A` variants) are
  **rejected** by this dongle: `SetOutputReport` and `WriteFile` both fail. Only
  the `0x13` family works, i.e. the MCHOSE frame layout.

### Is 0x4A a percentage or a level?

Still open. Static analysis of the official driver (`0x48a910`, wireless vtable
`+0x7c`) shows the reply byte is copied out **verbatim** — no mapping, no clamp,
no divide — so nominally it is a 0–100 percentage field; whether the firmware
steps it in 100/75/50/25 jumps is not observable at 100%.

Two other candidate channels were checked and are dead ends:

- `0x0A` (the driver's 15-byte block read) never answers on this receiver.
  `13 0A 00 00`, `13 0A 0A 00` and `13 0A 01 01` all send fine but produce no
  input report within 600 ms. That path uses the driver's `0x15` frame family,
  which this dongle rejects.
- `0x44` is a configuration block. Its 14-byte first packet changed one byte
  between two reads (`...07 00 11 20...` → `...07 00 01 20...`) while `0x4A`
  stayed at 100, so the changing byte is not a gauge.

Settling it needs a long discharge observation; until then the card keeps the
`2.4G · 档位` label and never invents a number.

## Wired mode

Wired mode does **not** expose battery. Command channel is a 6-byte feature
report (id `0x05`, usage `FF00/0001`), replies come back on the 520-byte feature
report (id `0x06`):

```
set  05 81 00 00 00 00
get6 05 81 00 00 00 00 06 00 00 0A 03 30 00 30 00 ...
```

Read-only commands `0x81`, `0x84 0xD4 00 40`, `0x88 0xB8` all answer; the
official driver's wired class has only config read/write commands
(`0x03/0x04/0x05/0x08/0x09/0x0a/0x81/0x83/0x84/0x88`) and no battery query.
The 8-byte input report on col06 stays silent (0 reports in 6 s).

### Card behaviour while wired

Switching the keyboard to wired mode makes it enumerate as `258A:010C`. The
receiver may stay plugged in, in which case the RF link is down and `0x4A` times
out; older builds showed that as an empty grey card ("设备休眠"), first under the
AULA name and then under the MCHOSE name once the AULA provider declined the
receiver.

Current behaviour:

- `Discover` always produces exactly one AULA card. Its HID path is the
  receiver when the receiver is plugged in (so the same-path dedup in
  `DeviceManager` keeps `MchoseProvider` away from it), and the wired keyboard's
  own collection when only the cable is connected.
- `Read` reports `Online = true`, `Percent = null`, `Charging = true`,
  `ChargingKnown = false`, `Detail = "USB 有线 · 仅充电状态"`. Charging is
  inferred from the cable, not measured — the wired channel has no battery
  command.
- The card id (`aula-f87pro`) does not depend on the transport, so switching
  between 2.4G and USB keeps one card instead of fading one out and another in.

Verified 2026-11-04 with wired + receiver: the card was reported as
`percent: null / USB 有线 · 仅充电状态`. The cable-only path (receiver
unplugged) is implemented but **not yet verified on hardware** — the keyboard
stopped enumerating before that test could run.

### 2026-11-06 six-state hardware verification

The physical switch has Bluetooth / 2.4G / wired positions; with no cable,
the wired position powers the keyboard off. Baseline and rebuilt console test
binaries produced the same results. The 0x4A query stayed on the verified
20-byte `13 4A 01 00 ...` frame; no configuration or wired command was swept.

| State | Hardware setup | Reading | Reply / probe |
| --- | --- | --- | --- |
| A | 2.4G dongle, no cable | `100%`, charging false, `2.4G · 档位` | `13 4A 01 00 02 64 01 00 00 00 00 00 00 00 00 00 00 00 00 C5` |
| B | 2.4G dongle, cable plugged, switch still 2.4G | `100%`, charging true, `2.4G · 档位` | `13 4A 01 00 02 64 10 00 00 00 00 00 00 00 00 00 00 00 00 D4` |
| C | cable removed, switch still 2.4G | `100%`, charging false, `2.4G · 档位` | `13 4A 01 00 02 64 01 00 00 00 00 00 00 00 00 00 00 00 00 C5` |
| D | wired switch + cable, dongle unplugged | one `258A:010C` card, percent null, charging true, `USB 有线 · 仅充电状态` | no battery command on the wired channel |
| E | wired switch + cable, dongle replugged | one AULA card, no MCHOSE duplicate, percent null, charging true | `13 4A ... 5E` sent to the receiver's `FF02/0002` channel timed out 3/3 times |
| F | cable and dongle removed | no AULA/MCHOSE card, other cards unchanged | `devices: 3` in the final test |

In state B, a present-only PnP listing showed `3554:FA09` but not `258A:010C`:
plugging the cable while the switch stays on 2.4G changes charging evidence,
not the data transport. In state E, the read-only `0x4A` probe confirms that
the receiver path is enumerable but the RF keyboard does not answer; the wired
card therefore must not reuse the previous wireless percentage. Full console
outputs and assertions are in
`docs/sessions/2026-11-06-aula-fix/evidence/`.

## Caution

A blind sweep of the 6-byte wired command channel switched the keyboard into
`0603:1020` ("Gaming KB"), which serves a stable 2050-byte memory image and looks
like an ISP/bootloader mode. Only a USB power cycle (unplug/replug) restored
`258A:010C`. Do not brute-force opcodes on this device.
