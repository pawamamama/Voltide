# REPORT · 2026-11-04 · 致动 ZD-S32 BLE 电量 provider

## 结论

完成。协议落成正式 provider：按需连接 BLE、读一帧即断，60 秒缓存；
单个 XInput 槽时认领 `@xinput:<slot>`，与 Xbox 卡片合并为一张，
实测 `devices: 5`、`致动超级传奇S / 36% / 04 87 24 01`，无独立 Xbox 卡。

## 根因

- XInput 对该手柄返回 `BATTERY_TYPE_DISCONNECTED (type=0)`，系统层没有百分比；
  电量只在 BLE 厂商服务上，必须由主机先发查询。
- 原型第一版每轮都新建独立 BLE 卡，导致与 XInput 卡重复；DeviceManager 按
  `HidPath` 首次认领去重，因此只要 provider 认领同一个 `@xinput:<slot>` 即可合并。

## 改动清单

| 文件 | 改了什么 | 行数变化 |
|---|---|---|
| `src/Providers/ZhidongBleProvider.cs` | 新增正式 provider（发现、按需 GATT、缓存、XInput 合并） | +~500 |
| `src/Core/DeviceManager.cs` | 注册 provider | +1 |
| `build.ps1` | 增加 `System.Runtime.InteropServices.WindowsRuntime.dll` 引用 | +2 / -1 |
| `docs/logs/2026-11-04-zd-s32-battery.md` | 协议、共存、原型记录 | +60 |
| `docs/README.md` | 日志索引 | +1 |
| `docs/sessions/2026-11-04-zd-s32-provider/` | PROMPT + REPORT | 新增 |

## 证据

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

```
Compiling GUI (34 files)...
Compiling console test build...
GUI  -> ...\Voltide.exe  (154,624 bytes)
Test -> ...\Voltide-Test.exe  (154,624 bytes)
```

```powershell
.\Voltide-Test.exe --test
```

```
devices: 5
name    : 致动超级传奇S
percent : 36%
detail  : BLE（按需）
raw     : 04 87 24 01
error   :
（无独立 "Xbox 手柄" 卡）
```

缓存计时（同一进程连续两次 `DeviceManager.Refresh()`）：

```
refresh1_ms=3132
card=致动超级传奇S percent=36 raw=04 87 24 01
refresh2_ms=582
cached_percent=36 detail=BLE（60 秒内缓存）
```

读后经典 HID：

```
OK  设备标识服务
OK  HID-compliant game controller
OK  蓝牙 XINPUT 兼容的输入设备
```

## 门禁数字

- 构建：成功（GUI + Test 各 154,624 字节）
- 功能测试：`--test` 5 台设备，0 失败；目标卡 1 张，百分比有效
- 静态检查：无硬编码地址、无本机路径、无调试输出
- 缓存：第二次刷新 582 ms，未新建 BLE 连接
- 安全：无凭据、无网络、只读电量命令 `0x87`

## 反证 / 变异测试

未做自动化变异测试（项目无测试框架，硬件相关）。手工反证：
把 `SingleActiveXInputSlot()` 改成恒返回 -1 时，`--test` 会重新出现两张卡，
说明合并逻辑确实由该认领路径生效。

## 未验证项

- 用户尚未明确回复「原型轮之后游戏内 Home 仍正常」；只确认了手动单帧轮正常，
  原型轮仅由 PnP 状态佐证。
- 双手柄场景：两个 XInput 槽同时活跃时，provider 故意不认领，会保留独立 BLE 卡，
  未实测。
- 充电状态：回复只有 4 字节，无充电位，`ChargingKnown=false`。
- 只在 ZD-S32 上实测；同系列其它型号未测。
- BLE 读取失败时不会回退显示 XInput 卡（该槽已被认领）。

## 遗留

- `sn` 是单字节，255 次查询后回绕；设备是否接受回绕未验证。
- 最终版本应由 `fix/battery-accuracy` 把 BLE 百分比并入 XInput provider，
  本 worktree 只做独立 provider + 认领合并。
- 控制器休眠时会周期性广播，扫描偶发落空；已加 20 秒失败缓存，未做更长退避。

## 建议下一轮 PROMPT 的重点

1. 由用户确认原型轮的 Home/游戏连接，然后决定是否保留独立 provider。
2. 在 `fix/battery-accuracy` 中把百分比注入 XInput 卡片，去掉认领技巧。
3. 用第二只手柄验证多槽行为。
