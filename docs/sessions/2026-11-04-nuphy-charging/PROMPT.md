# PROMPT · 2026-11-04 · Node 75 充电状态

> 执行会话自包含指令。基线：`fix/battery-accuracy`（merge `4f1e6af`）。
> 独立 worktree/分支，不改主工作区、不动旧分支、不 push、不合 main。

## 背景与证据

- 现状（用户与上一会话实测）：蓝牙模式插着 USB 线充电时，Voltide 仍显示
  “电池放电中 / Full”；2.4G 模式同样。
- `--test` 输出：`percent 100% / charging False / detail 蓝牙（实时） / raw 2A19=64`。
- 键盘 `0x180F` 只有 `0x2A19`（Read+Notify），枚举不到 `0x2BED` 等充电特征。
- `NuphyProvider` 只读 profile 块 `+32` 的 1 字节电量；KI-02 记载“没有验证过的
  充电位”，`Charging = wired || pct >= 100` 是推断。
- 参考实现 FerrisPulse 也只是推断。

## 目标

1. 插线充电时抓 BT GATT（0x180F 全部特征、任何厂商服务）与 2.4G 的 65 字节
   HID 电量回复，找真实充电位/状态字节，记录原始帧。
2. 找到就实现并实测；找不到就让 UI 尊重 `ChargingKnown=false`，显示
   “充电状态未知”，不编“充电中”，也不误报“放电中”。

## 非目标

- 不改 UI 布局与视觉稿。
- 不改其它品牌 provider 的协议。
- 不 push、不合 main、不改旧分支。

## 验收

- `build.ps1` 成功；`Voltide-Test.exe --test` 无异常。
- 报告包含 BT 原始 GATT 字节、缓存/实时判定、2.4G 帧（若已抓）、改动前后对比。
- 需要用户操作时一次只提一个。
