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

**BLE 侧补充（2026-11-04，致动 ZD-S32 超级传奇）**

手柄是双模：经典蓝牙地址 `A05A5E20C0C3`（Windows 配对、XInput 用），
同时以另一个地址 `A05A592CC0C3`、名称 `ZD-S-C3` 广播 BLE。
连接后枚举到的服务：

| 服务 | 特征 | 属性 |
|---|---|---|
| 0x1800 设备名 | 0x2A00 / 0x2A01 / 0x2A04 | Read |
| 0x1801 | 0x2A05 | Notify |
| **0xFF10 厂商** | **0xFF11 通知+写无响应 / 0xFF12 写无响应** | 私有 |
| 0x180A 设备信息 | 0x2A26 / 0x2A29=`Alante` / 0x2A50 | Read |
| **0xFF00 厂商** | **0xFF01 写无响应 / 0xFF02 通知** | 私有 |
| 0x1812 HID | — | 系统占用，AccessDenied |

- **没有 0x180F 电池服务**。
- 被动订阅 0xFF11 / 0xFF02 通知 15 秒，**0 条推送**；必须由 App 主动写命令。
- 官方说明书写明“查看电量：连 App 进行查看”，即厂商私有协议。
- 结论：要显示百分比必须逆向官方 App 的 0xFF10/0xFF00 命令帧，
  不在当前 Windows 标准 API 能解决的范围内。

## 多彩：有线模式直接显示“充电中 / 读不到”

有线模式（320F:2289）没有真实电量，固件在充电时给 99-100%。不保存、不
回退“上次值”，也不猜数字：

```
有线模式：
online True / percent null / charging True
detail USB 有线 · 充电中
error  有线模式读不到电量
```

早期版本曾用“上次放电值”兜底，实测会把真实 96% 显示成旧的 88%，
因此已删除该逻辑。

### 充电过程中能不能看到逐渐变满

- **2.4G 模式插线**：固件返回真实百分比。实测 `04 00 00 1A … 58 01`
  = 88% 充电中，会随充电上升。要观察充电进度请保持底部开关在 2.4G 档再插线。
- **有线模式（2289）**：协议只有 `63 01` / `64 02`（99-100% + 充电位），
  官方驱动也显示“有线模式、无电量”。这一档没有真实电量，
  Voltide 显示“USB 有线 · 充电中”且没有百分比。

## 狼蛛：0x4A 固定 100，改用 0x44 状态块

- 开灯使用 1 小时后，`0x4A` 仍返回 `13 4A 01 00 02 64 01 …`（100%）。
- `0x44` 返回 10 包状态块：`13 44 0A <seq> <len> <payload …>`；
  第 9 包长度为 `0x02`，内容 `5A A5`，`0x5A` = 90%。
- 官方软件没有电量页，无法交叉确认；把第 9 包首字节作为“状态块电量”接入，
  Detail 标注 `2.4G · 状态块`。偏移是推断值，见 KI-13。
- 实测：`percent 90% / detail 2.4G · 状态块 / raw … | 44=90`。

## Node 75：断开后不再把缓存值当实时值

- 蓝牙断开后，WinRT 的 `Cached` 读取仍能拿到最后一次 `2A19=64`。
- 旧逻辑把它标成在线，卡片一直显示“放电中 Full”。
- 现在只要使用了缓存回退，就返回 `Online=false / Sleeping=true / Percent=null`，
  Detail `蓝牙（未连接）`。键盘真正连接时仍走 `Uncached` 实时读。

## NuPhy：有线 HID 与 BLE 双卡合并

有线模式下同一把键盘同时出现：
- `NUPhy Node 75 LP`（USB HID，Online，无百分比）
- `Node 75 LP-1`（BLE 已配对，缓存回退后 Sleeping）

`MainForm.CollapseTransports` 在原 brand+model 键之外，增加归一化设备名兜底键
（去标点、尾部数字后缀、开头 `NuPhy`）：两者都归一为 `node75lp`，保留在线的
USB 卡片，BLE 卡片不再单独出现。
