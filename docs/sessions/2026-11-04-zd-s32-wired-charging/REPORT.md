# REPORT · 2026-11-04 · ZD-S32 有线充电状态

## 结论

完成。有线时识别 USB `11C0:5505` / XInput type 1，`Charging=true`，
卡片只保留一张「致动超级传奇S」；BLE 应答成功时显示实时百分比
（实测 69→72→74→75%），失败时显示「充电中 · 读不到」，不再误报「放电中」。

## 根因

1. `ZhidongBleProvider` 把 `Charging` 写死为 `false`：BLE 回复只有 4 字节、
   没有充电位，旧实现因此一律当作放电。
2. 有线时 BLE 侧停止广播（实测连续 12 秒 0 包），新进程无法通过扫描发现地址，
   只能退回 XInput 卡片（100% 占位值）。
3. 短间隔反复连接会让手柄暂时不应答，需要缓存/退避。

## 改动清单

| 文件 | 改了什么 | 行数变化 |
|---|---|---|
| `src/Providers/ZhidongBleProvider.cs` | 有线检测、充电标记、30 秒充电缓存、状态切换绕缓存、地址持久化、扫描 4 秒 | +147 / -22 |
| `docs/logs/2026-11-04-zd-s32-battery.md` | 有线充电实测记录 | +22 |
| `docs/sessions/2026-11-04-zd-s32-wired-charging/` | PROMPT + REPORT | 新增 |

## 证据

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

```
GUI  -> ...\Voltide.exe  (157,184 bytes)
Test -> ...\Voltide-Test.exe  (157,184 bytes)
```

连续几轮 `--test`（每轮间隔 ≥30 秒，避免手柄限流）：

```
69%  04 87 45 01
72%  04 87 4A 01
74%  04 87 4A 01
75%  04 87 4B 01   charging=True  detail=BLE（有线充电）  path=@xinput:0
```

同一进程连续刷新（最终验证）：

```
refresh1_ms=1341
card=致动超级传奇S prc=75 chg=True known=False detail=BLE（有线充电） raw=04 87 4B 01
refresh2_ms=614
cached prc=75 chg=True detail=BLE（有线·缓存）
```

BLE 被限流时的卡片（不误报放电）：

```
name    : 致动超级传奇S
percent : null
charging: True
detail  : BLE（有线）
error   : 未收到电量回复（手柄可能已休眠）
```

读后 PnP：USB `VID_11C0&PID_5505` 各接口与经典 Xbox HID 均为 `OK`。

## 门禁数字

- 构建：成功（GUI/Test 各 157,184 字节）
- 功能测试：`--test` 目标卡 1 张；BLE 成功时 69→75% 实时上升，失败时 null
- 缓存：第二次刷新 614 ms，30 秒内未连 BLE
- 静态检查：源码无硬编码 BLE 地址、无本机路径、无调试输出
- 安全：只写 `HKCU\Software\Voltide` 一个字符串值，只读电量命令 `0x87`

## 反证 / 变异测试

未做自动化变异测试。手工反证：把 `IsWired` 强制返回 false，`--test` 会回到
`charging=False` 的「放电中」路径，说明充电标记确实来自新逻辑。

## 未验证项

- 注册表地址的**扫描→自动保存**没有端到端跑过：本次测试前用 PowerShell 预置了
  `HKCU\Software\Voltide\ZhidongBleAddress=A05A592CC0C3`。加载路径已实测；
  写入方法 `SaveAddress` 已用反射单独验证能写出正确值，但「扫描成功后调用它」
  这一步需要在无线/广播状态下跑一次才能确认。
- 用户尚未确认有线读取后游戏内手柄与 Home 正常（无线轮已确认正常）。
- 插入/拔出切换绕过缓存只做了代码审查，未做真机插拔计时。
- 双手柄多槽、其它 11C0:5505 设备、其它 ZD 型号未测。
- BLE 限流导致的空读数未量化成功率；30 秒缓存是否足够取决于实际刷新间隔。

## 遗留

- BLE 不应答时卡片会显示「充电中 · 读不到」，而不是 XInput 的 100% 占位值；
  这是有意的诚实取舍，若产品要求「必须有数字」需要决策。
- USB HID 上是否存在同一套 `03 87` 命令未探测。
- `sn` 单字节回绕未验证。

## 建议下一轮 PROMPT 的重点

1. 让用户在无线状态跑一次，确认地址自动写入注册表。
2. 用户确认有线读取后游戏/Home 正常，再收尾。
3. 若要消除 BLE 限流导致的空值，评估 USB HID 厂商通道或更长的读取退避。
