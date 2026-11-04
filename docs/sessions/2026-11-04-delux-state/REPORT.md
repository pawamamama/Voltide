# REPORT · 2026-11-04 · 多彩 M700 Pro+ 状态语义

## 结论

**基线已实现全部要求，无需新增代码改动。** 本轮只做代码审查与记录：

- `fceccf3` 的 `src/Providers/DeluxProvider.cs` 已逐条满足状态分配；
- 编译通过；
- 硬件在本轮验证时不在线（没有任何 `320F` 接口），三种状态的 `--test`
  实测顺延到用户接回设备后。

## 逐条对照

| 要求 | 实现位置（`src/Providers/DeluxProvider.cs`） |
|---|---|
| 2.4G 心跳 `04 AA 00 AA … FF/00` 判休眠 | `TryHeartbeat`（`HeartbeatMarker=0xAA`, `LinkIndex=8`, 600ms）在查询前调用；`0x00` → `Sleeping=true, Online=false, Error="设备休眠"` |
| 充电位 `0x00/0x01/0x02`，`ChargingKnown=true` | `charging = chargeByte == 0x01 \|\| chargeByte == 0x02`；无线分支不改 `ChargingKnown`（默认 true） |
| 有线 2289：`Percent=null`、`Charging=true`、`ChargingKnown=false` | 有线分支显式设置三者，`Detail="USB 有线 · 充电中"`，`Error="有线模式读不到电量"` |
| 不回退上次值 | `755382a` 已移除该逻辑；本文件无线分支只写本次读数 |
| 不全零当 0% | `IsEmptyPayload` → `Sleeping=true, Error="设备未就绪"` |
| 2.4G/有线共用协议 | `Discover` 接受 `WirelessPid=0x228A`、`WiredPid=0x2289`，同一 `FF1C/0092` 通道 |

相关提交（均在基线历史中）：`f79b551`（心跳/休眠）、`4137aa3`（0x02 充满）、
`755382a`（移除上次值回退）。

## 证据

本轮之前在同一台真机上实测：

```
无线放电 24%：04 00 00 1A 00 00 00 00 18 00
无线充电 27%：04 00 00 1A 00 00 00 00 1B 01
有线充电 87%：04 01 00 1A 00 00 00 00 57 01
有线充电 99%：04 00 00 1A 00 00 00 00 63 01
```

基线日志 `docs/logs/2026-11-04-battery-accuracy.md` 另记录了鼠标关机时
`04 AA 00 AA 00 00 00 00 00 …` 与 `online False / error 设备休眠`。

## 编译与测试

使用与 `build.ps1` 相同的 csc 参数（含三个 WinRT 引用）编译
`Voltide-Test.exe` 与 `Voltide.exe`，均通过。

`Voltide-Test.exe --test`（本轮）：

```
devices: 4
name    : NuPhy Node 75 LP
name    : Node 75 LP-1
name    : 致动超级传奇S
name    : （其余设备）
（没有 Delux 卡片：枚举不到任何 320F 接口）
```

## 未验证（需要用户接回设备）

1. 2.4G `228A` 在 `fceccf3` 语义下的 `--test`（真实百分比、`ChargingKnown`）。
2. 鼠标关机：心跳 `FF→00` 后卡片应转 `Sleeping`，不再显示旧电量。
3. 有线 `2289`：`percent: null`、`charging: True`、`chgKnown: False`、
   `detail: USB 有线 · 充电中` 的实际输出。
4. 2.4G/有线切换时是否会出现两张卡（两者同时枚举的情况尚未观察到，
   此前实测两者互斥）。

## 分支

- 分支：`feat/delux-state`
- 基线：`fceccf3`
- 本报告提交：见分支 HEAD
- 未 push、未合并 main
