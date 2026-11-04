# Delux M700 Pro+ (M700 8K 2.4G) battery protocol

Date: 2026-11-04
Machine: LAPTOP-N0QJE165, Windows 11 22621
Probed with: `D:\claudework\_inbox\delux-probe\DeluxProbe.exe` (throwaway, not in repo)

## Device

| Field | Value |
|---|---|
| VID / PID | `320F:228A` |
| Product string | `M700 8K 2.4G` |
| Manufacturer string | (empty) |
| Transport | 2.4G receiver |
| Composite | USB `320F:228A`, MI_00 (mouse), MI_01 (keyboard + vendor), MI_02 (vendor) |

The `0x320F` VID is also used by ATK, Glorious and Lamzu dongles. The parallel
`248A:5B2F` receiver on this machine is an Inphic IN9 and is not this device.

## HID interfaces

| Interface | Usage | In | Out | Feature | Note |
|---|---|---|---|---|---|
| MI_00 col01 | `0001/0002` | 8 | 0 | 0 | mouse |
| MI_01 col01 | `0001/0006` | 8 | 2 | 0 | keyboard |
| MI_01 col02 | `FF01/0001` | 5 | 0 | 0 | small vendor status |
| MI_01 col03 | `000C/0001` | 3 | 0 | 0 | consumer |
| MI_01 col04 | `FF1C/0092` | 64 | 64 | 0 | **battery channel** |
| MI_01 col05 | `0001/0080` | 2 | 0 | 0 | system control |
| MI_02 col01 | `FF0B/0104` | 61 | 61 | 61 | feature writes rejected |
| MI_02 col02 | `FF02/0001` | 0 | 0 | 21 | feature writes rejected |

Notes:

- `HidD_SetFeature` returns FALSE on `FF0B` (61/64/65-byte buffers) and on
  `FF02` (21/64/65-byte buffers). The CompX `0x83` and Acer `0x10` feature
  queries therefore never reach the firmware.
- `WriteFile` on the `FF1C` 64-byte handle works.

## Protocol

Query (64 bytes, `WriteFile` on the `FF1C/0092` handle):

```
04 01 00 1A 00 00 ...
^^    ^^
|     +-- marker 0x1A: battery opcode
+-------- report id 0x04
   ^^----- request sequence, not echoed by this firmware
```

Reply (64 bytes, `ReadFile` on the same handle):

```
04 00 00 1A 00 00 00 00 18 00 00 ...
^^       ^^             ^^ ^^
|        |              |  +-- charging flag, 0x00 = discharging
|        |              +----- percent, 0x18 = 24
|        +-------------------- 0x1A opcode echo
+----------------------------- report id echo
```

Evidence that `0x1A` is the opcode (same frame, marker changed to `0x00`):

```
TX  04 01 00 00 00 ...          TX  04 01 00 1A 00 ...
RX  04 01 00 00 00 00 ...       RX  04 00 00 1A 00 00 00 00 18 00 ...
    (echo only, no data)            (status frame, percent = 0x18)
```

Sequence variants `00 00`, `01 00`, `34 12` all produce the identical reply, so
the firmware does not echo or use the sequence bytes.

Repeated `Voltide-Test.exe --test` runs returned 24% with no error.

## Conclusion

The M700 Pro+ uses the ATK V75X battery layout on the same `0xFF1C/0x0092`
64-byte channel: report id `0x04`, marker `0x1A`, percent at byte 8, charging
flag at byte 9. `src/Providers/DeluxProvider.cs` implements exactly this.

## Limits

- Both charging states are now verified on this unit. Discharging
  (`24%`): `04 00 00 1A 00 00 00 00 18 00`. Charging with the cable plugged
  in (`27%`): `04 00 00 1A 00 00 00 00 1B 01`. Byte 9 is the charging flag.
- The 24% reading was confirmed by the device owner on 2026-11-04: the mouse
  really was at 24%.
- `FF0B/0104` (61-byte) was not reverse engineered; it rejects all writes tried
  here and is not needed for battery.
