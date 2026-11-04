# PROMPT · 2026-11-04 · 手柄状态语义对齐

> 执行会话自包含指令。把状态字段统一到 `ebe53f3` 的语义，并接入 ZD-S32。

## 背景与证据

- `fix/battery-accuracy` 的 `ebe53f3` 只改了 UI：`ChargingKnown=false` 时显示
  「充电状态未知」，不再显示「电池放电中」。
- 但 `XInputProvider` 在 `BatteryType==1` 时仍返回 `Percent=100`，这是编造的满电。
- ZD provider 已按需读 BLE，`ChargingKnown=false`，有线时 `Charging=true`。

## 目标

1. 经典 BT / XInput type 0：`Percent=null`、`Sleeping=false`、`Detail=蓝牙手柄`
   （已是现状，不改）。
2. 有线 / XInput type 1：`Percent=null`、`Charging=true`、`ChargingKnown=false`、
   `Detail=XInput 有线 · 充电中`，**不得报 100%**。
3. BLE 按需：`ChargingKnown=false`、百分比 live、sn 不匹配丢弃、失败保卡休眠。
4. 有线 + BLE 合并一张卡，有百分比时显示 BLE 值。
5. 合并 `ebe53f3` 到修复分支。

## 非目标

- 不改 UI 绘制（`ebe53f3` 已提供文案）。
- 不逆向 USB HID 电量。
- 不 push、不合 main。

## 允许改的文件

- `src/Providers/XInputProvider.cs`
- `src/Providers/ZhidongBleProvider.cs`
- `docs/logs/2026-11-04-zd-s32-battery.md`
- `docs/sessions/2026-11-04-zd-s32-state-semantics/*`

## 验收标准

1. `build.ps1` 成功。
2. 有线时 XInput 读数：`Percent=null, Charging=true, ChargingKnown=false,
   Detail="XInput 有线 · 充电中"`。
3. 有线 + BLE 可达时只有一张致动卡：`Percent=87, Charging=true,
   ChargingKnown=false, Detail="BLE 有线充电"`。
4. 经典 type 0 的语义不变（代码审查；需拔线实测）。
5. `--test` 不再出现 `XInput 100%`。

## 必跑命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\Voltide-Test.exe --test
```

## 禁止事项

- 不写死地址。
- 不为了让测试通过而改测试。
- 不扩大范围。

## 分支与版本

- 分支：`fix/zd-s32-battery-jumps`
- 基于：`4f1e6af` + `3a911d2` + `b0de57f` + merge `ebe53f3`
- 版本号：不改

## 报告要求

写 `docs/sessions/2026-11-04-zd-s32-state-semantics/REPORT.md`。
