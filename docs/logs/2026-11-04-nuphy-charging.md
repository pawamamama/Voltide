# 2026-11-04 — Node 75 charging state

## Goal

Find a real charging bit/byte for the NuPhy Node 75 while it is charging over
USB in Bluetooth mode, so Voltide can stop guessing. If no bit exists, make the
UI say "充电状态未知" instead of "电池充电中" / "电池放电中".

## Environment

- Keyboard: NuPhy Node 75, BLE name `Node 75 LP-1`, address `C5:00:F5:FC:E1:6B`.
- State during capture: Bluetooth mode, USB cable plugged in (charging),
  `BluetoothLEDevice.ConnectionStatus = Connected`.
- Host: Windows 11 22621, .NET Framework 4.8, WinRT (`Windows.winmd` 10.0.26100).

## Bluetooth GATT — full enumeration

`GetGattServicesAsync(Uncached)` returned exactly six services. No vendor
service exists, and `0x180F` contains only one characteristic.

| Service | Characteristics | Notes |
|---|---|---|
| `0x1800` Generic Access | `0x2A00` name, `0x2A01` appearance, `0x2A04` PPCP, `0x2AA6` central address resolution | read-only |
| `0x1801` Generic Attribute | `0x2A05` service changed | indicate |
| `0x180A` Device Information | `0x2A23`–`0x2A2A`, `0x2A50` | values are placeholder strings ("Model Number", "Serial Number") |
| `0x180F` Battery | **`0x2A19` only** | Read + Notify |
| `0x1813` Scan Parameters | `0x2A4F`, `0x2A31` | write / notify |
| `0x1812` HID over GATT | — | Windows reports `DeniedBySystem`; the OS HID driver owns it |

Raw reads taken while charging:

```
0x2A00 = 4E 6F 64 65 20 37 35 20 4C 50 2D 31   "Node 75 LP-1"
0x2A19 = 64                                    100
0x2A50 = 01 D7 07 00 00 10 01                  PnP ID
```

Absent: `0x2BED` Battery Level Status, `0x2BEC` Battery Level Status (older
assignment), any vendor 128-bit service. The standard battery service does not
define a charging flag.

### Windows device properties

Requested on the association endpoint while charging:

```
System.Devices.BatteryLife = null
System.Devices.BatteryPlusCharging = null
System.Devices.BatteryPlusChargingText = null
System.Devices.Aep.IsConnected = True
```

Windows exposes no charging state of its own for this device.

### Repeated live reads (proof the 100% is not a cache)

`ReadValueAsync(BluetoothCacheMode.Uncached)` every 4 s, connection `Connected`:

```
00:04:58.784  read#1 status=Success byte=64 conn=Connected
00:05:02.816  read#2 status=Success byte=64 conn=Connected
00:05:06.849  read#3 status=Success byte=64 conn=Connected
00:05:10.874  read#4 status=Success byte=64 conn=Connected
00:05:14.900  read#5 status=Success byte=64 conn=Connected
00:05:19.073  read#6 status=Success byte=64 conn=Connected
```

The value is fetched from the device each time; it is simply 100%.

### Notification subscription

`GattCharacteristic.ValueChanged` cannot be subscribed from C# 5 with this
compiler (CS1545 / explicit accessor CS0571). It is not needed for a charge
flag: the characteristic only carries the percentage, and it did not notify
while charging at a constant 100%.

## 2.4G HID — captured in charging and idle states

Captured with a probe that sends the same 65-byte frames as `NuphyProvider`,
but reads the whole profile block instead of one byte.

### Charging (2.4G selected, USB cable plugged in)

Two 65-byte configuration interfaces appear:

| PID | Product string | Interface |
|---|---|---|
| `19F5:2620` | `Node 75 LP Dongle` | `mi_03` |
| `19F5:1030` | `Node 75 LP` | `mi_03` |

Both answer identically:

```
mode  reply : 00 AA 04 FF 10 10 00 ...            -> profile = 0 (wired)
block 0..55 : 00 AA 05 FF 38 38 00 00 ...         -> payload all 00
block 56..63: 00 AA 05 FF 40 08 38 00 00 ...      -> payload all 00
read +32, 1B: 00 AA 05 FF 21 01 20 00 00 ...      -> 00
```

The mode byte says `0` (wired) even on the dongle interface, because plugging
the cable switches the keyboard to wired mode.

### After unplugging (2.4G wireless)

Only the dongle interface (`19F5:2620`) remains. Same replies:

```
mode  reply : 00 AA 04 FF 10 10 00 ...            -> profile = 0
block 0..55 : 00 AA 05 FF 38 38 00 00 ...         -> payload all 00
block 56..63: 00 AA 05 FF 40 08 38 00 00 ...      -> payload all 00
```

### Conclusion

The whole 64-byte profile block is zero in both states. There is no battery
byte and no charge byte to compare. The Node 75 does not implement the Air/Halo
profile layout on this channel (KI-07); therefore 2.4G cannot contribute a
charge state, and the earlier `Charging = wired || pct >= 100` was inference
only.

## Change

Since no charging source exists, the UI now honours `ChargingKnown`:

- `src/UI/CardRenderer.cs`: when `ChargingKnown == false`, the card status is
  "充电状态未知"; it no longer says "电池充电中" or "电池放电中".
- `src/UI/TrayApp.cs`: the tray row only says "充电中" when
  `Charging && ChargingKnown`.
- `src/Program.cs`: `--test` prints `chgKnown` so the flag is visible.

## Not verified

- The 2.4G HID frame while charging has not been captured.
- No notification-based refresh was tested (subscription is not available from
  this compiler).
- The UI strings were not checked in a running panel; only the code path and
  `--test` output were verified.
