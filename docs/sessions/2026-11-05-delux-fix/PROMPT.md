# PROMPT · 2026-11-05 · 直接修复多彩 M700 Pro+ 状态语义

> 自包含指令。执行会话不需要回翻聊天历史；只看本 PROMPT、它引用的决策文件和仓库现状。
> **用户明确要求：直接修复到可运行并实测，不是只写文档、不是只给建议。设备都在，用户配合物理插拔/开关。**

## 角色与总目标

你是**执行会话**。只按本 PROMPT 干活、按模板写 REPORT；遇到本 PROMPT 没写清的产品口径，停下来问，不改需求、不扩大范围。

用户裁决后的统一语义见 `docs/sessions/2026-11-05-transport-charging-semantics/DECISION.md`，核心是：

1. 检测到有线插入，不论当前数据连接是蓝牙还是 2.4G，都判定「充电中」；插线只改变供电判定，不接管数据通道。
2. 无线连接未断开时继续从无线读取本轮真实电量。
3. 退化：拔掉有线回到纯无线；失去无线回到纯有线。
4. 纯有线本轮真能读到电量就显示；读不到不补数字、不回显上次电量、只显示连接方式。
5. 能否在纯有线读到靠真机实测适配；规范不预设、不量化。
6. 灰色卡片表示当前不能证明本轮在线，可能休眠也可能真实断开；不区分、不量化、不设阈值。
7. 不讨论上一版第 6 条，不解释、不定义、不量化。

本轮只处理 **Delux M700 Pro+（多彩）**。手柄、NuPhy、AULA、ZD-S32、其它 provider 一律不动。

## 背景与证据

当前分支 `fix/battery-accuracy`，基线 `9821967`；工作区另有未提交目录 `docs/sessions/2026-11-05-transport-charging-semantics/` 与本目录，这两处是决策会话产物，不得覆盖或改写其中的 `DECISION.md` / `PROMPT.md`。

多彩当前代码：`src/Providers/DeluxProvider.cs`。

- 识别 `320F:228A`（2.4G）与 `320F:2289`（USB 有线），共用 `FF1C/0092` 64 字节通道。
- 无线 `0x1A` 回复：byte 8 是百分比，byte 9 是充电位（`0x00` 放电、`0x01` 充电、`0x02` 充满）。实测原始帧见 `docs/logs/2026-11-04-delux-protocol.md`。
- 有线 2289 的 99–100% 是伪值；旧代码不把它当真实电量，见 `docs/logs/2026-11-04-battery-accuracy.md:91`。
- 2026-11-05 用户实测：这台 dongle 不发稳定心跳，关机后仍可能回放 `0x1A` 缓存值；全零首包不能简单当 0%；旧版「没心跳即休眠」会把连接中的鼠标误判休眠。详见 `docs/sessions/2026-11-04-delux-state/REPORT.md` 与 `src/Providers/DeluxProvider.cs:57` 的当前注释。
- 当前实现有 `BatteryWindowMs=900`、`StaleAfterMs=180000`、`SystemIdleLimitMs=180000` 等启发式兜底（`src/Providers/DeluxProvider.cs:94`），与用户「不量化灰色状态」的裁决冲突，必须按真机证据重新判断，不得保留只为好看。
- `DeviceReading` 字段与 UI 现状见 `src/Core/Models.cs:40`、`src/UI/CardRenderer.cs:596`、`src/UI/TrayApp.cs:223`、`src/UI/MainForm.cs:534`。
- 最新历史 REPORT 已声明「停止修复、交接下一会话」，见 `docs/sessions/2026-11-04-delux-state/REPORT.md:3`；本轮就是接手它的修复会话。

## 目标（直接修复）

把多彩修到以下三态在真机上可运行、可复现、可验收：

| 用户动作 | 期望语义 |
|---|---|
| A. 2.4G 无线连接、未插线 | 在线；显示本轮无线真实百分比；不充电 |
| B. 2.4G 无线连接、同时插线 | 在线；充电中；仍走 2.4G 读取本轮真实百分比与充电进度，不从 USB 抢数据通道 |
| C. 从 B 拔掉有线 | 回到 A；不充电；显示本轮无线真实百分比 |
| D. 从 B 失去无线、只剩纯有线 | 在线；充电中；本轮真能从有线读到才显示数字，读不到不显示数字、不回显上次值、只显示连接方式 |
| E. 无线关闭 / 拔掉接收器 / 灰色状态 | 允许显示灰色卡片；不区分休眠与真实断开、不量化、不设阈值、不把旧百分比当实时值 |

必须按用户已裁决的口径修，不要用旧版「`ChargingKnown=false` 一律显示充电状态未知」覆盖「插线即充电」。若现有 UI 文案无法表达「插线即充电」，先检查能否只靠 `DeluxProvider` 的字段组合达成；需要改 UI 时，只允许做**多彩复用、且不影响其它设备语义**的最小改动，并在 REPORT 里写明为什么必须改。

## 逐个处理顺序（不要并行改多个状态）

1. 先复现 A，记录当前 `Voltide-Test.exe --test` 输出和原始帧；
2. 修 A 到通过，再让用户配合进入 B，记录输出；
3. 修 B 到通过，再做 C；
4. 修 C 到通过，再做 D；
5. 最后做 E；
6. 每一步都把「用户动作 → 命令 → 关键输出 → 是否符合上表」写进 REPORT。

用户说设备都在、会配合行动：**需要插线、拔线、关鼠标、切模式时，明确用一句话告诉用户做什么，等用户确认状态后再跑 `--test`**。不要替用户假设硬件状态，不要编造真机输出。

## 非目标

- 不修手柄、NuPhy、AULA、ZD-S32、蓝牙 provider、XInput provider 或其它设备。
- 不整理/实现 `docs/architecture/state-semantics.md`，那属于另一个文档任务。
- 不全局重构 UI、不改 `IDeviceProvider` 接口、不改 `DeviceManager` 注册顺序。
- 不引入 NuGet / 第三方 DLL；不写 C# 6+ 语法。
- 不新增没有真机证据的协议常量；不把推断写成实测。
- 不讨论上一版第 6 条；不解释、不定义、不量化。
- 不提交、不 push、不合并 main，除非用户后来明确要求。

## 允许改的文件

- `src/Providers/DeluxProvider.cs`
- `docs/logs/2026-11-04-delux-protocol.md`：仅追加本轮真机证据
- `docs/bugs/known-issues.md`：仅更新多彩相关未验证项
- `docs/sessions/2026-11-05-delux-fix/REPORT.md`：新建
- `docs/sessions/2026-11-05-delux-fix/PROMPT.md`：只读，不改
- `docs/sessions/2026-11-05-delux-fix/evidence/`：新建，放本轮命令输出与原始帧文本

**条件允许**：仅当多彩三态无法在不改 UI 的前提下表达，且改动能保持其它设备语义不变时，才允许最小修改 `src/UI/CardRenderer.cs` / `src/UI/TrayApp.cs` / `src/UI/MainForm.cs`。改前先在 REPORT 写明必要性；改后必须在同一 REPORT 附其它设备不受影响的证据。改这些文件之外的内容，先停下来问用户。

## 验收标准

1. `build.ps1` 退出码 0，输出包含 GUI 与 Test 两个产物。
2. `Voltide-Test.exe --test` 在 A/B/C/D/E 五个状态各跑一次，退出码 0；REPORT 贴每次的 `name / vid/pid / online / sleeping / percent / charging / chgKnown / detail / raw / error` 关键行。
3. A/B/C 中无线真实百分比与本轮原始帧 byte 8 一致；B 的 `charging=true` 且 `detail` 仍标 2.4G；C 不再充电。
4. D 中若本轮有线读不到可信电量，则 `percent=null`、不显示上次电量、显示有线连接标记；若本轮确实读到可信电量，必须贴原始帧与真机确认，才允许显示数字。两种结果都不得回显旧值。
5. E 中灰色卡片不把旧百分比当实时值显示；不新增时间阈值、空闲兜底或量化判断。
6. 不为通过验收改测试输出、改 `--test` 诊断或隐藏错误；`Error` 仍写入 `--test`。
7. 改动符合 C# 5；无静默吞异常；`HidSession` 每路径释放。
8. REPORT 写明「结论 / 根因 / 改动清单 / 证据 / 门禁数字 / 未验证项 / 遗留」。

## 必跑命令

在 `D:\claudework\Voltide` 下分别执行；每个真机状态都要跑第 2 条，把输出保存到 `docs/sessions/2026-11-05-delux-fix/evidence/`：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\Voltide-Test.exe --test
```

Windows 环境若 `.exe` 被 Smart App Control 拦截，改用项目既有 `run.cmd` / `run.ps1` 的内存编译方式做 GUI 侧确认，并在 REPORT 写明；**不能用它替代 `build.ps1` 与 `--test` 的门禁输出**。

收尾另跑：

```powershell
git status --short --branch
git diff --check
git diff --stat
```

## 验证与审查流程

1. 先按项目规则复现并定位；修 bug 前写一个能暴露该状态的失败用例/探针，或用等价的 `--test` 状态断言，不能只靠肉眼。
2. 实现最小修复；每修一个状态立刻 `build.ps1` + `--test`。
3. 五个状态都通过后，按 `verification-loop` 做最终验证（构建、类型/语法、测试、安全 grep、diff review），把门禁数字写进 REPORT。
4. 用 `/code-review` 或 `code-reviewer` 只读审查；涉及外部 HID 读写，再点名 `security-reviewer`。先修 CRITICAL / HIGH，再复跑门禁。
5. 用户是唯一裁决人：真机状态是否符合上表，由用户在现场确认；不得自己宣布「全部通过」而缺少对应输出。

## 禁止事项

- 不为了让显示好看而伪造百分比、充电状态或连接方式。
- 不改本目录之外的 PROMPT/DECISION；不改 `.git` 历史、不新增 remote。
- 不并发跑共享状态的门禁命令；不在用户还没确认硬件状态时连续跑完 A–E。
- 不把手柄/其它设备带进本轮；不在 REPORT 里替它们写实现建议。
- 不在没有编译和 `--test` 输出时声称完成。

## 分支与版本

- 分支：`fix/battery-accuracy`
- 基线：`9821967`
- 版本号：不改
- 若使用独立 worktree：在 REPORT 写明 worktree 路径、分支、HEAD；不要把改动留在无法追溯的临时目录。用户配合真机时，执行会话应明确告诉用户它运行的是哪个目录下的 `Voltide-Test.exe`。

## 报告要求

按 `D:\claudework\_templates\claude-workspace-workflow.md` 第 4.5 节模板，写到
`docs/sessions/2026-11-05-delux-fix/REPORT.md`。至少包含：结论、根因、A–E 逐状态证据、改动清单、必跑命令及关键输出、门禁数字、code-review / security-review 结果、未验证项、遗留、建议下一轮 PROMPT 重点。

## 停止条件

出现以下任一情况，停止并写「阻塞：等待用户裁决」：

1. 用户尚未把设备切到要求的物理状态；
2. B 状态下无线与有线同时在线，但现有硬件无法判断「插线不改变数据通道」该由哪个字段表达，且需要改 UI 影响其它设备；
3. D 状态真机读数与已有协议证据冲突，继续写常量会变成猜测；
4. 需要改「允许改的文件」清单之外的源码；
5. 用户表示不再配合物理操作。

停止前把已完成的命令、输出和部分改动写进 REPORT；不要自行补结论。
