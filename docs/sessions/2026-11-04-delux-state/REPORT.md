# REPORT · 2026-11-04 / 最后更新 2026-11-05 · 多彩 M700 Pro+ 状态语义

## 最终结论（2026-11-05 收尾）

**本会话停止修复，按用户要求只做校验与交接。** 已保存全部改动：
`feat/delux-state` 上有 `321bf70`（PROMPT/REPORT）及本份报告更新；
未 push、未合并 main、未改他人文件。

用户今早反映的四个现象，与本会话昨日的代码审查结论**相冲突**，以用户实测为准：

1. 2.4G 连接时被误判“休眠中”；
2. 修补后连接中又显示“充电状态未知”；
3. 关机仍绿色 / 保持在线放电；
4. 这台 dongle **不发心跳**（8 秒 0 条），`0x1A` 查询后仍原样回放 96%，
   feature 报告全部 `err 87`，没有可靠关机信号；系统空闲兜底 3 分钟
   在用户操作电脑时不会触发。

因此下面 11-04 的“基线已实现全部要求”结论**已被新证据推翻**：
`TryHeartbeat` 依赖的心跳在这台 dongle 上并不存在，全零回复也未必代表未就绪。
这些属于待用户另开新会话逐项修复的问题，本会话不再改代码。

## 11-04 记录（保留作为历史，不应再当成验收结论）

**当时结论：基线已实现全部要求，无需新增代码改动。** 本轮只做代码审查与记录：

- `fceccf3` 的 `src/Providers/DeluxProvider.cs` 已逐条满足当时约定的状态分配；
- 编译通过；
- 硬件在 11-04 验证时不在线（没有任何 `320F` 接口），三种状态的 `--test`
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

`Voltide-Test.exe --test`（11-04，设备不在线）：

```
devices: 4
name    : NuPhy Node 75 LP
name    : Node 75 LP-1
name    : 致动超级传奇S
name    : （其余设备）
（没有 Delux 卡片：枚举不到任何 320F 接口）
```

## 2026-11-05 最后校验（用户要求）

`build.ps1` 本体在本 worktree 沙箱里被拒绝执行（PowerShell 被判定可能触发 git），
因此用**与 `build.ps1` 完全相同的 csc 参数**（`/codepage:65001 /optimize+ /nologo`、
3 个 WinRT 引用、`/win32icon:app.ico`、全部 34 个 `.cs`）分别编译：

```
Voltide.exe       157,696 bytes
Voltide-Test.exe  157,696 bytes
```

两次编译均无 `error CS...`，退出码 0。

`Voltide-Test.exe --test` 关键输出（`devices: 4`）：

```
name    : Delux M700 Pro+
vid/pid : 320F:228A
online  : False
percent : null
charging: False
chgKnown: True
detail  : 2.4G
raw     : 04 00 00 1A 00 00 00 00 00 00 ... (全零 payload)
error   : 设备未就绪
```

这条输出与用户反映的「2.4G 连接时被误判休眠」一致：设备已被 Discover，
但 `IsEmptyPayload` 把全零 0x1A 回复当成未就绪并置 `Sleeping`。
其余三张卡：`Node 75 LP-1` 100%、致动超级传奇S 100%、英菲克 IN9 69%。

## 未验证 / 遗留（用户明早另开新会话逐项修）

1. 无线 228A 连接时的真实百分比与 `ChargingKnown`：本轮 **96% 被全零回复覆盖**，
   未得到可信读数；基线协议字节 `[8]/[9]` 在 11-04 真机有效，但当前固件
   回放行为需要重新定位。
2. 充电状态：用户见到「充电状态未知」，本轮未能复现（当前卡片是未就绪）。
3. 关机判定：用户见到仍绿色 / 在线放电；今早实测 8 秒 0 条心跳，
   `TryHeartbeat` 的前提不成立。
4. 有线 2289：`percent:null / charging:True / chgKnown:False /
   USB 有线 · 充电中` 未在本轮复测（当前是 228A）。
5. 2.4G/有线同时枚举是否产生两张卡，仍未观察到。

## 分支

- 分支：`feat/delux-state`
- 基线：`fceccf3`
- HEAD：见 `git log -1`（含 `321bf70` 与本份报告更新）
- 未 push、未合并 main
