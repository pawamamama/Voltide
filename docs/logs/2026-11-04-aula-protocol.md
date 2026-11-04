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

Switching the keyboard to wired mode makes it enumerate as `258A:010C` while the
receiver stays plugged in. The RF link is down, so `0x4A` times out, and the UI
used to keep an empty grey card ("设备休眠") for it — first as AULA, then as
MCHOSE once the AULA provider declined the receiver.

`AulaProvider.Discover` therefore still claims the receiver when a `258A:010C`
keyboard is in the catalog (that blocks `MchoseProvider` through the same-path
dedup in `DeviceManager`), but `Read` returns a reading with `Online = false`,
`Sleeping = false`, `Detail = "USB 有线"`. The UI only draws cards for online or
sleeping devices, so no card is shown for wired mode — correct, since the wired
channel cannot produce a percentage.

Verified 2026-11-04 with both connected: `Voltide-Test.exe --test` lists
`AULA F87 Pro / percent: null / detail: USB 有线 / error: 有线模式不提供电量`
and no MCHOSE entry.

## Caution

A blind sweep of the 6-byte wired command channel switched the keyboard into
`0603:1020` ("Gaming KB"), which serves a stable 2050-byte memory image and looks
like an ISP/bootloader mode. Only a USB power cycle (unplug/replug) restored
`258A:010C`. Do not brute-force opcodes on this device.
