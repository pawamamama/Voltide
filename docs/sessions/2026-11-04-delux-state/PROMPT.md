# PROMPT · 2026-11-04 · 多彩 M700 Pro+ 状态语义

> 自包含指令。协议已实测，目标是把多彩的在线/休眠/充电语义对齐到
> `fix/battery-accuracy`，并把有线 320F:2289 纳入同一 provider。

## 基线

- 分支：`feat/delux-state`，基于 `fceccf3`（已含 `ebe53f3` 的统一状态语义）。
- 不基于旧的 `feat/delux-wired`、`feat/delux-m700`。

## 背景与证据

- 无线 `320F:228A`（`M700 8K 2.4G`）与有线 `320F:2289`（`M700 8K wired`）
  共用 `FF1C/0092` 64 字节中断通道，查询帧相同。
- 电池回复：`04 00 00 1A 00 00 00 00 <pct> <charge> …`
  - `<pct>` = byte 8，`<charge>` = byte 9。
  - 无线实测：24% 放电 `18 00`、27% 充电 `1B 01`；有线实测：87% `57 01`、99% `63 01`。
- 链路心跳（无线）：`04 AA 00 AA 00 00 00 00 FF …`（开）/ `… 00 …`（关），
  每 ~340ms；关机后接收器仍回复缓存的电池值，必须靠心跳判休眠。
- 链路刚建立时首个 `0x1A` 回复 payload 全零，是“未就绪”，不是 0%。

## 状态分配（必须逐条满足）

1. 2.4G：`0x00` 放电、`0x01` 充电、`0x02` 充满；`ChargingKnown = true`。
   心跳 byte 8 为 `0x00` → `Sleeping=true, Online=false`。
2. 有线 2289：`Percent=null`、`Charging=true`（推断）、`ChargingKnown=false`、
   `Detail="USB 有线 · 充电中"`；不回退上次值，不把 99 当真实电量。
3. 2.4G/有线切换、关闭电源都要保持 `Online/Sleeping` 语义正确。

## 允许改的文件

- `src/Providers/DeluxProvider.cs`
- `docs/sessions/2026-11-04-delux-state/*`

## 验收

1. 编译通过（`build.ps1` 或等价的 csc 参数）。
2. `Voltide-Test.exe --test` 在无线、有线、关机三种状态下语义正确。
3. 不改变其它 provider、不改 UI 绘制。

## 禁止

- 不 push、不合并 main。
- 不为了显示数字而伪造百分比或充电状态。
- 不在没有实测依据时改协议常量。
