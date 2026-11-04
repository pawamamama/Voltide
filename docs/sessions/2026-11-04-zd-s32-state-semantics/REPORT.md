# REPORT · 2026-11-04 · 手柄状态语义对齐

## 结论

完成。已合并 `ebe53f3`；`BatteryType==1` 不再编造 100%，改为
`Percent=null / Charging=true / ChargingKnown=false / Detail=XInput 有线 · 充电中`。
ZD 卡在 BLE 可达时显示 live 百分比并保持 `ChargingKnown=false`；两卡合并为一张。

## 根因

- `ebe53f3` 只修了 UI 层（`ChargingKnown=false` 显示「充电状态未知」）。
- `XInputProvider` 的 `BatteryType==1` 分支仍返回 `Percent=100`，
  把一个「有线」占位值当成真实满电，导致有线卡片出现假的 100%。

## 改动清单

| 文件 | 改了什么 | 行数变化 |
|---|---|---|
| `src/Providers/XInputProvider.cs` | type 1：去掉 100%，改为 null + 充电推断 + 新 Detail | +9 / -6 |
| `src/Providers/ZhidongBleProvider.cs` | 无线失败时 Detail 补 `BLE 无线` | +4 / -1 |
| `src/UI/CardRenderer.cs` | 合入 `ebe53f3`（未知充电态文案） | +1 |
| `docs/logs/2026-11-04-zd-s32-battery.md` | 状态语义记录 | +8 |
| `docs/sessions/2026-11-04-zd-s32-state-semantics/` | PROMPT + REPORT | 新增 |

## 证据

合并后构建：

```
GUI  -> ...\Voltide.exe  (157,696 bytes)
Test -> ...\Voltide-Test.exe  (157,696 bytes)
```

直接读取两个 provider 的返回值（反射，绕开 UI）：

```
ZD     pct=87  chg=True  known=False  sleeping=False  detail=BLE 有线充电
XInput pct=    chg=True  known=False  detail=XInput 有线 · 充电中  raw=type=1 level=3
```

`--test` BLE 可达时：

```
name    : 致动超级传奇S
percent : 87%
charging: True
detail  : BLE 有线充电
raw     : 04 87 57 01
```

## 门禁数字

- 构建：成功
- 语义：XInput type 1 `Percent=null`、`ChargingKnown=false`，不再出现 100%
- 合并：单卡、BLE 百分比优先
- 静态检查：无硬编码地址、无调试输出

## 反证 / 变异测试

未做自动化变异。手工验证：反射直接调用 `XInputProvider.Read`，type 1 返回
`Percent=null`；合并前同一条路径返回 `100`，差异来自本次改动。

## 补充修复：有线时 BLE 失败不标休眠

有线已证明手柄在供电/连接中，BLE 链路静默是传输问题，不是手柄休眠。失败路径现在：

```
card=致动超级传奇S online=True sleeping=False pct= charging=True
known=False detail=BLE 有线 error=BLE 打开超时
```

UI 显示「电量不可读」而不是「设备休眠中」。成功路径不变：

```
percent : 91%
charging: True
chgKnown: False
detail  : BLE 有线充电
raw     : 04 87 5B 01
```

## 地址自动保存（已端到端验证）

删除 `HKCU\Software\Voltide\ZhidongBleAddress` 后运行一次 `--test`，
第一次扫描成功即写回：

```
before=
run 1 after=A05A592CC0C3
run 2 after=A05A592CC0C3
run 3 after=A05A592CC0C3
```

## UI 决策合并（9048eca）

已合并 `9048eca`（`Charging=true` 即显示「电池充电中」；只有不充电且
`ChargingKnown=false` 才显示「充电状态未知」）。但该提交的“无百分比”分支仍要求
`ChargingKnown=true`，与决策文字「有线无百分比仍是充电中 · 读不到」不一致，
本分支按文字补了一行：`Percent=null && Charging` → 「充电中 · 读不到」。

反射调用 `CardText.From` 的实测：

```
pct=93  charging=True known=False -> 电池充电中
pct=--  charging=True known=False -> 充电中 · 读不到
```

## 静态检查（无硬件）

- `sn`：单字节 `_sequence` 自增，255 后回绕到 0；handler 要求回复 `data[3]`
  与本次 sn 完全相等，回绕不引入错配（回绕本身未真机跑到）。
- 缓存：无线成功 60 s、有线成功 30 s、失败 15 s；`Charging` 状态变化时绕过缓存。
- 双 provider 认领：仅当恰好一个 XInput 槽活跃时认领 `@xinput:<slot>`；
  多槽时不认领，保留独立 BLE 卡，XInput 卡正常显示。
- 文件 745 行（< 800）；无硬编码地址、无调试输出；`ReadOnce` 已拆分到 < 50 行。

## 未验证项

- 经典 BT / type 0 卡片在拔掉 USB 后的实际显示未在本轮复测（代码路径未改）。
- UI 最终文案未截图确认；按 `ebe53f3` 逻辑，`ChargingKnown=false` 且有百分比时
  显示「充电状态未知」。
- 用户尚未确认本轮之后游戏内手柄/Home 正常。
- 双手柄多槽未测。

## 遗留

- ZD 卡在有线且 BLE 不应答时显示 null + 充电，不回退到 XInput 的 null 值
  （两边都是 null，语义一致）。
- ~~注册表地址自动保存~~：已隔离验证，扫描成功即写入。

## 建议下一轮 PROMPT 的重点

1. 拔线复测 type 0 的「电量不可读」与卡片保留。
2. 用户确认游戏/Home。
3. 若产品希望有线充电卡显示「充电中」而非「充电状态未知」，需要在
   ChargingKnown 上做明确决策（当前按约定为 false）。
