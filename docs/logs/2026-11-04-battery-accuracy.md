# 电量准确性修复记录 — 2026-11-04

本次工作把五台设备的电量读数按「可验证」原则收紧。记录每台设备的根因、
改动和实测证据；未验证项继续留在 `docs/bugs/known-issues.md`。

## 阶段 1：休眠 / 离线判定

### 多彩 M700 Pro+（320F:228A，2.4G）

**根因（实测）**

- 鼠标关闭后，接收器仍对 `04 01 00 1A …` 回复缓存的电池值，60 秒后仍然
  逐字节相同：`04 00 00 1A 00 00 00 00 5A 00 …`（90%）。
  因此旧代码永远 `Online=true`，界面显示「电池放电中 90%」。
- 接收器在同一中断 IN 通道每 ~340 ms 主动推送 64 字节心跳：

  ```
  04 AA 00 AA 00 00 00 00 FF …   鼠标开机，链路正常
  04 AA 00 AA 00 00 00 00 00 …   鼠标关闭，链路断开
  ```

  第 8 字节是链路位。心跳与电池回复靠第 1、3 字节区分
  （`AA/AA` vs `00/1A`）。
- 链路刚建立时，第一次 `0x1A` 回复是全零（`04 00 00 1A 00 …`），
  这是「还没准备好」，不是 0%。

**修复**（`src/Providers/DeluxProvider.cs`）

- `Read()` 在发查询前先读一次心跳；`0x00` 直接返回
  `Sleeping=true, Online=false, Error="设备休眠"`。
- 收到全零电池回包时返回 `Sleeping=true, Error="设备未就绪"`。
- 开机时仍按原协议读取百分比与充电位。

**实测**

```
鼠标开机：online True / percent 85%（raw 04 00 00 1A … 55 00）
鼠标关闭：online False / percent null / error 设备休眠
          raw 04 AA 00 AA 00 00 00 00 00 …
连续三次一致。
```

### Xbox 手柄（致动-S 超级传奇，蓝牙）

**取证**

- PnP：`BTHENUM\{00001124-…}_VID&0002045E_PID&02E0`，即经典蓝牙 HID，
  不是 BLE。
- `BluetoothLEDevice.FromBluetoothAddressAsync(0xA05A5E20C0C3)` 返回 `null`
  → Windows 不把它当作 BLE 设备，**没有 GATT 服务可枚举**（0x180F 也不存在）。
- Windows 没有为该手柄创建 Battery 类设备节点。
- HID 只有 `0001/0005` 一个集合，输入 16 字节、Feature 长度 0；
  XInput 返回 `type=0 level=0`（`BATTERY_TYPE_DISCONNECTED`）。
- 后台监听该 HID 集合 45 秒收到 0 条输入报告（无法据此判断电量字节是否存在；
  系统可能未在该句柄上投递报告）。

**修复**（`src/Providers/XInputProvider.cs`、`src/UI/CardRenderer.cs`）

- `BatteryType == 0` 不再标记 `Sleeping`，改为
  `Online=true, Percent=null, Detail="蓝牙手柄"`,
  `Error="蓝牙手柄电量不可读"`。
- 卡片状态新增第四态：在线但无百分比显示「电量不可读」，
  不再画成休眠灰卡。

**未解决**

- 手机 Xbox App 能显示约 58%，说明厂商私有通道存在；Windows 标准 API
  （XInput / BLE GATT / HID feature）都拿不到。需要厂商协议或抓包才能实现。
