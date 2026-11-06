# PROMPT · 2026-11-05 · 多彩 OFF + 插线回归直接修复（第三轮）

> 自包含指令。执行会话只看本 PROMPT、前两轮 REPORT / evidence 与当前源码，不需要回翻聊天。
> **用户最新裁决：继续修复；截图不用了，用户自己实际测试，执行会话只要把后端字段和原始帧验对。**
> **直接修复到可运行并实测，不是只写文档、不是只给建议。**

## 角色与优先级

你是执行会话，用户是唯一裁决人。文件优先级：

1. 本 PROMPT（用户最新回归与裁决）；
2. `docs/sessions/2026-11-05-delux-fix/round2/REPORT.md` 与 `docs/sessions/2026-11-05-delux-fix/evidence/round2/final/`（第二轮最终基线）；
3. `docs/sessions/2026-11-05-delux-fix/round2/PROMPT.md`（第二轮边界，冲突处以本 PROMPT 为准）；
4. `docs/sessions/2026-11-05-transport-charging-semantics/DECISION.md`（通用产品语义；其中「灰色不区分」已由多彩第二轮撤回）。

## 用户新回归（本轮主问题）

用户现场实测的动作序列：

1. **状态 R1**：2.4G 接收器仍插着，鼠标档位拨到 `OFF`；界面一直显示绿色「放电中」，没有置灰。
2. **状态 R2**：保持 `OFF` 且 2.4G 接收器不拔，再插入 USB 有线；卡片仍绿色「放电中」。
3. **状态 R3**：真正拔掉 2.4G 接收器，卡片消失；用户确认这是正常行为。
4. 之后出现灰色卡片显示「充电中」；用户没有测试很久，但用了软件手动刷新。
5. 其余状态正常通过；休眠本次未测试。
6. 用户说「截图不用了我实际测试快他看后端没问题就行」：**本轮不要求 GUI / 托盘截图，不授权修 `run.ps1`，不授权为解决 GUI 启动改任何构建脚本。以 `Voltide-Test.exe --test` 的字段、枚举和原始帧作为后端验收；界面手感由用户自己测。**

执行会话转来的「可能仍把 OFF 时 FF / 缓存 `0x1A` 当在线，或双快照合并保留旧无线在线卡」是**推测，不是结论**；必须先复现、看本轮原始帧，再定位。

## 目标

修到以下四个状态在后端 `--test` 输出中可验证：

| 状态 | 硬件动作 | 期望后端语义 |
|---|---|---|
| R1 | 2.4G 接收器插着，鼠标 `OFF` | 不能显示在线绿色放电；按本轮直接证据给出 `online=false / sleeping=true / percent=null`，或明确写「证据不足」且不得把缓存 `0x1A` 写进当前 `Percent` |
| R2 | `OFF` + 接收器仍在 + 插入 USB 有线 | 同一物理设备不能继续以旧无线在线卡胜出；应有充电中的有线状态，且不回显无线旧百分比；若同时有 `228A` / `2289` 快照，必须能从字段和 `CollapseTransports` 条件解释最终取舍 |
| R3 | 从 R2 拔掉 2.4G 接收器，只剩纯有线 | 保留纯有线：充电中；本轮读不到可信电量则 `percent=null`、只显示连接方式；其它设备卡不受影响 |
| R4 | 驱动深度休眠 | 按第二轮已有裁决「按证据区分」：有本轮链路位 `00` 证据时 `sleeping=true`，不把缓存 `0x1A` 当实时值；拔掉接收器时无多彩卡 |

补充回归（防带坏）：A 无线在线未插线、B 无线在线插线、C 拔线回无线，至少各跑一次 `--test`，确认不回退第二轮已通过的字段。

## 非目标

- 不做 GUI / 托盘 / 侧栏截图，不尝试打开窗口，不改 `run.ps1` / `run.cmd` / `build.ps1`。
- 不修手柄、Node 75、AULA、ZD-S32、MCHOSE 或其它 provider。
- 不整理 `docs/architecture/state-semantics.md`，不改正式架构文档。
- 不新增时间阈值、系统空闲兜底、固定时长判定；不恢复第二轮已删除的 `StaleAfterMs` / `GetLastInputInfo` 启发式。
- 不新增没有本轮原始帧支撑的协议常量。
- 不提交、不 push、不合并 main。

## 允许改的文件

- `src/Providers/DeluxProvider.cs`
- `src/UI/CardRenderer.cs`、`src/UI/MainForm.cs`、`src/UI/TrayApp.cs`：仅允许为多彩 R1–R4 的后端状态 / 双快照取舍做最小改动，条件必须继续限定 `Brand == "Delux" && Model == "M700 Pro+"`，并证明其它设备语义不变
- `docs/logs/2026-11-04-delux-protocol.md`：仅追加第三轮原始帧证据
- `docs/bugs/known-issues.md`：仅更新多彩相关未验证项
- `docs/sessions/2026-11-05-delux-fix/round3/REPORT.md`：新建
- `docs/sessions/2026-11-05-delux-fix/round3/PROMPT.md`：只读，不改
- `docs/sessions/2026-11-05-delux-fix/evidence/round3/`：新建，放本轮命令输出、原始帧、探针文本与断言

其余文件一律只读。**明确禁止改 `run.ps1`**；GUI 启动问题与本轮无关。需要改清单外文件时停下问用户。

## 逐个处理顺序

1. 先让用户切到 **R1**，确认后跑一次修复前 `--test`，保存 `evidence/round3/pre-R1.txt`，并另存本轮链路帧 / `0x1A` 原始帧探针；
2. 再依次让用户确认 **R2 / R3 / R4**，每态跑一次修复前输出和必要的原始帧探针；不得连续跑完再补用户确认；
3. 用这些原始帧判断：OFF 时究竟还有没有 `FF` 链路帧、缓存 `0x1A` 是否被当在线、插线后 `228A` / `2289` 各是什么 `Online/Sleeping/Percent/Charging`；
4. 写最小修复；先用失败断言捕获本轮回归，再使其通过；
5. 修复后重跑 `build.ps1`，再请用户按 R1 → R2 → R3 → R4 → A → B → C 逐态确认并跑 `--test`，输出另存 `final-R*.txt` / `final-ABC*.txt`，不得覆盖修复前证据；
6. 每一步在 REPORT 写「用户动作 → 命令 → 关键字段 → 原始帧 → PASS/FAIL」。

若 R1 / R2 的物理状态无法稳定构造，明确写「真机未构造」，不伪造、不把旧轮 E-sleep 输出冒充本轮。

## 验收标准

1. `build.ps1` 退出码 0，GUI/Test 均产出；输出保存到 `evidence/round3/build-final.txt`。
2. 修复后 R1/R2/R3/R4 与 A/B/C 共 7 份 `--test` 输出退出码 0、字段断言通过；每份列出 `devices`、`name`、`vid/pid`、`online`、`sleeping`、`percent`、`charging`、`chgKnown`、`detail`、`raw`、`error`。
3. R1：`percent=null`，缓存 `0x1A` 不写进当前 `Percent`；`online=true` 时必须是「在线不可读」而非绿色旧百分比；若有链路 `00` 证据则 `sleeping=true`。
4. R2：同时出现 `228A` / `2289` 时，最终卡片取舍能由字段或 `CollapseTransports` 条件解释；不得让 `228A` 的旧无线在线百分比压过有线；充电状态服从「插线即充电」；不回显旧无线数字。
5. R3：拔掉接收器后只剩纯有线；其它设备卡仍在；不出现幽灵无线在线卡。
6. R4：有 `00` 链路证据即休眠且不写当前 `Percent`；真实断开无多彩卡。
7. A/B/C 与第二轮最终基线语义一致：B 仍 `2.4G` + 本轮真实百分比 + `charging=true`；C 不充电；不回显 B 的充电状态。
8. 默认 `git diff --check` 若仍因既有 CRLF 报 `EXIT=2`，如实记录；允许同时附 `git -c core.whitespace=cr-at-eol diff --check` 结果，但**不改 `.gitattributes` / Git 配置**。
9. 不隐藏错误、不改 `--test` 输出格式来迁就实现；`Error` 仍进 `--test`；C# 5 兼容；`HidSession` 每路径释放。
10. `round3/REPORT.md` 明确写「本轮不做 GUI 截图，按用户裁决由用户自己实际测试；后端字段与原始帧是唯一验收证据」。

## 必跑命令

在 `D:\claudework\Voltide` 下执行；每个物理状态都要跑第 2 条并保存输出：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
./Voltide-Test.exe --test
git status --short --branch
git diff --check
git -c core.whitespace=cr-at-eol diff --check
git diff --stat
```

若 Git Bash 把 `-File .\build.ps1` 误转成 `.build.ps1`，沿用已验证的正斜杠写法，不作为新故障处理。

## 验证与审查

1. 修复前先写失败断言；修复后用同一断言转 PASS，禁止改测试输出格式或隐藏错误。
2. 收尾点名 `verification-loop`：构建、C# 5 语法、`--test`、diff review、安全 grep、门禁数字；输出写进 `evidence/round3/`。
3. 点名 `/code-review` 或 `code-reviewer` 与 `security-reviewer` 做只读审查；先处理 CRITICAL / HIGH，再复跑构建和字段断言。
4. GUI 截图 / 托盘视觉不作为本轮门禁；`run.ps1` 不修、不启动、不截图。
5. 用户逐态确认物理状态；执行会话不得替用户宣布「已 OFF」「线已插好」「接收器已拔」。

## 禁止事项

- 不改 `run.ps1`、`run.cmd`、`build.ps1` 或任何启动脚本；不为 GUI 截图扩范围。
- 不恢复时间 / 系统空闲启发式。
- 不把缓存 / 回放 `0x1A` 写成本轮实时百分比。
- 不把「有线」自动当成数据通道切换；插线只判充电，无线未断开时仍按既有语义处理。
- 不改其它 provider、其它设备 UI 语义、接口或注册顺序。
- 不提交、不 push、不改 `.git` 历史、不新增 remote。
- 不在没有修复后逐态真机输出时声称完成。

## 分支与版本

- 工作目录：`D:\claudework\Voltide`（共享当前目录）
- 分支：`fix/battery-accuracy`
- 基线：`9821967`
- 版本号：不改
- 当前工作树已有前两轮四个源码文件改动和多个未跟踪 `docs/sessions/` 目录；本轮不得撤销、提交或覆盖它们。

## 报告要求

按 `D:\claudework\_templates\claude-workspace-workflow.md` 第 4.5 节模板，写到
`docs/sessions/2026-11-05-delux-fix/round3/REPORT.md`，至少包含：结论、根因、R1–R4 + A/B/C 逐状态证据、双快照字段解释、改动清单、必跑命令及关键输出、门禁数字、审查结果、未验证项、遗留、建议下一轮重点。

## 停止条件

1. 用户尚未确认当前物理状态；
2. R1 / R2 的原始帧与既有协议证据冲突，继续改常量会变成猜测；
3. UI 最小改动影响其它设备且无法隔离；
4. 需要改允许清单外的源码或启动脚本；
5. 用户表示不再配合物理操作。

满足任一条件时写「阻塞：等待用户裁决」，附已完成输出，不自行补结论。
