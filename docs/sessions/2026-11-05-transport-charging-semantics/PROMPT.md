# PROMPT · 2026-11-05 · 按用户裁决统一传输与充电语义文档

> 自包含指令。执行会话不需要回翻历史对话；只按本 PROMPT 和它引用的 `DECISION.md` 工作。
> **本轮只写规范与文档，不修复代码、不实现 provider、不讨论具体设备怎么适配。**

## 背景与证据

项目 Voltide 是 Windows 托盘电量工具。当前分支 `fix/battery-accuracy`，基线 `9821967`。决策会话已按用户 2026-11-05 的最终裁决，写出
`docs/sessions/2026-11-05-transport-charging-semantics/DECISION.md`。

用户裁决的要点：

1. 只要检测到有线插入，不论当前数据连接是蓝牙还是 2.4G，都判定「充电中」；插线不改变数据连接，无线未断开时仍从无线读本轮真实电量。只插充电器、没有数据线的情况不处理。
2. 退化通过：拔掉有线退回纯无线；失去无线退回纯有线。
3. 纯有线模式本轮真能读到电量才显示；读不到不显示数字、不显示上次电量。能否读到靠具体设备实测适配，规范不预设、不量化。读不到时只显示连接方式即可。
4. 规范适用于所有外设；但有些设备仍需特殊处理，所以规范只定义语义，不决定具体实现。
5. 用户所说的 BLE 是手柄；手柄只使用蓝牙和有线，没有 2.4G 接收器。
6. 用户不理解上一版第 6 条；本轮不讨论、不定义、不量化，不设阈值、不设置待选题。只沿用项目既有「不编造百分比」底线。

现有开发文档有 provider 通用契约、旧版 `ChargingKnown=false → 充电状态未知` 规则，以及分散的设备日志和会话结论，但没有上述统一三态语义，也没有「供电」与「数据连接」两个独立维度。`docs/architecture/providers.md:285` 的旧规则与用户裁决冲突；部分 README、known-issues、roadmap 描述也已过时。

## 目标

把 `DECISION.md` 整理成正式规范 `docs/architecture/state-semantics.md`，并同步校正现有文档中与新规范直接冲突或明显过时的表述。完成后，任何新会话只查这一份规范就能回答：

1. 插线充电的产品判定是什么；
2. 供电与数据连接为什么是两个独立维度；
3. 「无线在 + 插线 / 纯无线 / 纯有线」三态如何退化；
4. 纯有线读不到电量、以及无线读不到电量时怎么显示；
5. 灰色状态包含哪些情况，为什么规范不量化；
6. 为什么规范适用于所有外设，却不规定具体设备的实现。

## 非目标

- **不改任何 `src/**/*.cs`**，不修 `CardRenderer` / `TrayApp` / `MainForm` / provider。
- 不写设备矩阵、VID/PID 表、协议字节表，不逐台设备规定状态。
- 不替具体设备决定如何实现插线检测、报文解析、链路判断或特殊处理。
- 不讨论上一版细化问题，不设置待选题或阈值。
- 不把「有线 ≠ 实测充电」「`ChargingKnown=false` 一律显示充电状态未知」等旧结论写成规范。
- 不跑真机插拔、不要求用户物理操作。
- 不合并 main、不 push、不提交，除非用户后来明确要求。

## 允许改的文件

- 新增 `docs/architecture/state-semantics.md`
- `docs/architecture/providers.md`
- `docs/README.md`
- `docs/bugs/known-issues.md`
- `docs/optimization/roadmap.md`
- 根 `README.md`：仅允许修正与正式规范直接冲突的「已知限制 / 状态显示」表述；产品功能介绍、协议说明、截图不动
- `docs/sessions/2026-11-05-transport-charging-semantics/REPORT.md`（新建）
- `docs/sessions/2026-11-05-transport-charging-semantics/PROMPT.md`（只读，不修改）
- `docs/sessions/2026-11-05-transport-charging-semantics/DECISION.md`（只读，不修改）

其余文件一律只读。需要改清单外文件时停下来问用户。

## 验收标准

1. `docs/architecture/state-semantics.md` 存在，并包含：
   - 用户裁决逐条转写；
   - 「供电 / 数据连接」两个独立维度；
   - 三态退化表；
   - 纯有线「能读到才显示、读不到不回显旧值、只显示连接方式」；
   - 无线读不到时只显示连接方式；
   - 灰色状态包含休眠与真实断开但不区分、不量化；
   - 适用于所有外设、但不规定具体实现的边界；
   - 手柄只有蓝牙 + 有线；
   - 不讨论上一版第 6 条。
2. 规范不出现设备矩阵、逐设备特殊规则、协议字节、阈值、时间兜底或待选题。
3. `docs/README.md` 增加 `state-semantics.md` 入口；`docs/architecture/providers.md` 的旧版 `ChargingKnown` checklist 不再与「插线即充电」的产品裁决冲突。
4. `docs/bugs/known-issues.md`、`docs/optimization/roadmap.md`、根 `README.md` 中明显过时的状态描述被标为历史记录或按正式规范修正；**不删除原始协议证据**。
5. 明确写出「当前代码与新规范冲突的位置」作为后续修复依据，但本轮不修代码。至少登记：
   - `src/UI/CardRenderer.cs:596`
   - `src/UI/TrayApp.cs:223`
   - `src/UI/MainForm.cs:534`
   - `src/Providers/DeluxProvider.cs:221`
6. REPORT 写明：改了哪些文件、每处改动依据、未验证项、不修代码的原因。

## 必跑命令

本轮只改 Markdown，不编译 C#。仍必须跑以下只读检查并把关键输出贴进 REPORT：

```powershell
git status --short --branch
git diff --check
git diff --stat
```

若 `git diff --check` 报出空白错误，先修正文档空白再复跑；不得通过改测试或忽略错误绕过。

## 禁止事项

- 不为了让「文档看起来完整」而发明协议、充电位或设备行为。
- 不把会话 REPORT 的阶段性结论写成永久规范；被用户裁决推翻的规则必须撤回。
- 不把规范写成「逐设备实现清单」。
- 不修改 `src/UI/` 的绘制与布局。
- 不使用 C# 6+ 语法（本轮不写代码，但文档中示例代码若出现也须符合 C# 5）。
- 不执行 `git push`、不新增 remote、不改 `.git` 历史。

## 分支与版本

- 分支：`fix/battery-accuracy`
- 基线：`9821967`
- 版本号：不改
- 若执行会话使用独立 worktree，须在 REPORT 写明 worktree 路径和分支；不要把改动留在无法追溯的临时目录。

## 报告要求

按 `D:\claudework\_templates\claude-workspace-workflow.md` 第 4.5 节 REPORT 模板，写在
`docs/sessions/2026-11-05-transport-charging-semantics/REPORT.md`，至少包含：结论、改动清单、证据、门禁数字、未验证项、遗留、建议下一轮 PROMPT 重点。

## 停止条件

若发现本 PROMPT 与 `DECISION.md` 冲突，以 `DECISION.md` 的用户裁决为准；若冲突无法按裁决解决，则：

1. 已完成部分照常写入 REPORT；
2. 在 REPORT 开头写「阻塞：等待用户裁决」，只列出需要用户回答的新问题；
3. 停止，不自行猜测，不改代码。
