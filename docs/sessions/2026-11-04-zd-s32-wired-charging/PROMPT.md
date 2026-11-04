# PROMPT · 2026-11-04 · ZD-S32 有线充电状态

> 执行会话自包含指令。只修有线模式的充电标记与卡片合并。

## 背景与证据

- 合并提交 `4f1e6af` 之后，有线模式实测：
  - USB `VID_11C0&PID_5505`（XnaComposite）在线；经典 `Xbox Wireless Controller`
    （BTHENUM A05A5E20C0C3）也在线。
  - XInput 只有 slot 0 活跃，`BatteryType=1`（wired）、`BatteryLevel=3`。
  - BLE 读数为 `04 87 45 01`（69%）、`04 87 4A 01`（74%），说明在充电上升。
  - 旧代码 `Charging=false`，卡片显示「电池放电中」。
- 有线时 BLE 侧**停止广播**（连续 12 秒 0 包）；只有记住地址才能连。
- 频繁短间隔连接会让手柄暂时不应答，间隔 30 秒后恢复。

## 目标

1. 有线（USB `11C0:5505` 或 XInput type 1）时 `Charging=true`、
   `ChargingKnown=false`；即使 BLE 读不到百分比，也不得显示「电池放电中」。
2. 与 XInput 卡片合并成一张：单槽时认领 `@xinput:<slot>`，优先显示 BLE 实时百分比。
3. 有线时每 30 秒内复用缓存，避免高频连接导致手柄不应答；插入/拔出状态变化时
   必须绕过缓存重新读。
4. 记住上次扫描到的 BLE 地址（`HKCU\Software\Voltide\ZhidongBleAddress`），
   解决有线时无法广播发现的问题。

## 非目标

- 不逆向 USB HID 上的电量协议。
- 不改 XInput provider 或 UI 绘制。
- 不改主工作区、不 push、不合 main。

## 允许改的文件

- `src/Providers/ZhidongBleProvider.cs`
- `docs/logs/2026-11-04-zd-s32-battery.md`
- `docs/sessions/2026-11-04-zd-s32-wired-charging/*`

## 验收标准

1. `build.ps1` 成功。
2. 有线时 `--test` 只有一张致动卡，`charging=True`，`detail` 含「充电」；
   BLE 应答成功时 `percent` 为实时值（连续多轮应上升），失败时为 `null`
   并显示「充电中 · 读不到」，绝不出现「放电中」。
3. 读后 USB 与经典 Xbox PnP 仍为 `OK`。
4. 同一进程 30 秒内第二次刷新不再连 BLE。
5. 拔出后状态切换会绕过缓存（代码审查确认；真机插拔由用户确认）。

## 必跑命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\Voltide-Test.exe --test
```

## 禁止事项

- 不写死 BLE 地址到源码（地址只允许存在注册表运行时状态）。
- 不做全量命令扫描。
- 不为了让测试通过而改测试。
- 不 push、不合并 main。

## 分支与版本

- 分支：`fix/zd-s32-wired-charging`
- 基于：`4f1e6af`
- 版本号：不改

## 报告要求

按 REPORT 模板写 `docs/sessions/2026-11-04-zd-s32-wired-charging/REPORT.md`。
