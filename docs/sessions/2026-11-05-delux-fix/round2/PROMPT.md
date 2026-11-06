# PROMPT · 2026-11-05 · 多彩 E 状态裁决后直接修复（第二轮）

> 自包含指令。执行会话只按本 PROMPT、上一轮 `REPORT.md` / `evidence/` 和本轮指定的决策口径工作，不需要回翻聊天。
> **用户已裁决：E 状态「按证据区分」。本轮直接修复到可运行并实测，不是只写文档。**

## 角色与优先级

你是执行会话；用户是唯一裁决人。文件优先级：

1. 本 PROMPT（用户最新裁决）；
2. `docs/sessions/2026-11-05-delux-fix/REPORT.md` 与 `docs/sessions/2026-11-05-delux-fix/evidence/`（上一轮真机证据）；
3. `docs/sessions/2026-11-05-delux-fix/PROMPT.md`（第一轮，仅用于复用流程与边界；与本 PROMPT 冲突处一律以本 PROMPT 为准）；
4. `docs/sessions/2026-11-05-transport-charging-semantics/DECISION.md`（仅供理解背景；其中「灰色状态不区分、不量化」已被本轮裁决撤回）。

## 用户最新裁决（唯一产品口径）

### E1 能区分就区分

技术上已实测可区分，就按证据区分，不再把所有无读数状态合并成一种灰卡。

| 可观察证据 | 产品状态 | 卡片行为 |
|---|---|---|
| 接收器 / HID 通道仍枚举，且本轮收到链路位 `00` 的链路帧 | 休眠 | 保留灰色卡片；允许显示上次百分比，明确表示「休眠中」；不画实时液面、不写当前 `Percent` |
| 接收器 / HID 通道消失，或 2.4G 接收器 / 有线被拔掉，本轮无可用通道 | 真实断开 | 删除卡片 |
| 通道仍枚举、链路帧仍表明在线，但本轮读不到数值 | 在线但电量不可读 | 保留卡片；显示当前连接方式；不显示旧百分比 |
| 既没有链路位 `00`，也没有可读数值，且无法判断设备状态 | 未决 | 保持当前已有卡片，不新增时间阈值、不猜「休眠」或「断开」，在 `Error` 中写清证据不足 |

### E2 明确撤回

- 撤回上一版「灰色卡片不区分休眠与真实断开」；
- 撤回上一版「不量化」被误解为「不允许使用本轮直接链路证据」；本轮允许使用**本轮直接观察到的链路帧 / HID 枚举**；
- 仍禁止用时间阈值、系统空闲、3 分钟不变等间接启发式替代证据；
- 仍禁止把缓存 / 回放的旧百分比写进当前 `Percent`；灰色旧值只允许由 UI 明确标为历史值。

### E3 实现方式裁决

- **允许**为多彩做最小 UI 改动，以表达「灰色卡显示上次值 = 休眠中」和「真实断开 = 删卡」，并证明其它设备语义不变；
- **必须删除** `src/Providers/DeluxProvider.cs` 的 `StaleAfterMs=180000`、`SystemIdleLimitMs=180000` 及 `GetLastInputInfo` 空闲启发式；
- `BatteryWindowMs=900` 是否保留、是否调整，由本轮真机证据决定；不得再把它包装成「固定在线/休眠阈值」；
- 链路帧 byte 8 `FF` / `00` 已在本轮 `evidence/E-sleep-transition.txt`、`E-online-channels.txt`、`E-sleep-channels.txt` 有真机依据，可作为本轮直接证据；
- 不新增没有真机抓包的协议常量。

## 上一轮已确认事实（不要重做无意义调研）

- 基线 `build.ps1` 退出码 0；6 次 `--test` 退出码 0；`git diff --check` 退出码 0；源码未改。
- A：`320F:228A`，`92%`，`5C 00`，在线、未充电、`2.4G`。
- B：`320F:228A`，`97%`，`61 01`，在线、充电中、`2.4G`；保持无线数据通道；混用线没有额外枚举 `320F:2289`。
- C：`320F:228A`，`98%`，`62 00`，在线、不充电、`2.4G`。
- D：`320F:2289`，`percent=null`、`charging=True`、`chgKnown=False`、`USB 有线 · 充电中`，`raw 63 01` 是既有伪值，不显示数字、不回显旧值。
- E 在线基线：`95%`、`5F 00`、链路帧 `FF`；驱动深度休眠后首个链路位 `00` 在 33.17 秒，接收器仍枚举，电量帧仍回放 `5F 00`，当前 `--test` 为 `online=false / sleeping=true / percent=null / error=设备休眠`。
- 上一轮完整输出在 `docs/sessions/2026-11-05-delux-fix/evidence/`；修复后证据必须另存到 `docs/sessions/2026-11-05-delux-fix/evidence/round2/`，不得覆盖基线。

## 目标

直接修复多彩，使 A–E 全部满足：

1. A/B/C/D 保持上一轮已验证的产品语义，不回退；
2. E 按上面的「按证据区分」表工作；
3. 删除固定时间 / 系统空闲启发式；
4. 真实断开时卡片消失；
5. 休眠时灰色卡可显示上次值、明确表示休眠；
6. 在线但读不到时显示连接方式，不显示旧数字；
7. 其它设备的卡片语义不被多彩改动破坏。

## 非目标

- 不修手柄、NuPhy、AULA、ZD-S32、MCHOSE、蓝牙 provider、XInput provider；
- 不整理 `docs/architecture/state-semantics.md`；
- 不新增通用字段或重构 `IDeviceProvider`；
- 不讨论数据缓存 / 新鲜度细化的产品哲学；只按本轮证据表实现；
- 不为 B 的混用线两端分别新增验收硬件状态；
- 不提交、不 push、不合并 main。

## 允许改的文件

- `src/Providers/DeluxProvider.cs`
- `src/UI/CardRenderer.cs`、`src/UI/MainForm.cs`、`src/UI/TrayApp.cs`：仅允许为了多彩 E1 三类卡片行为做最小改动；必须保证其它设备语义不变
- `docs/logs/2026-11-04-delux-protocol.md`：仅追加第二轮真机证据
- `docs/bugs/known-issues.md`：仅更新多彩相关未验证项
- `docs/sessions/2026-11-05-delux-fix/round2/REPORT.md`：新建
- `docs/sessions/2026-11-05-delux-fix/round2/PROMPT.md`：只读，不改
- `docs/sessions/2026-11-05-delux-fix/evidence/round2/`：新建，放第二轮输出

其余文件只读。需要改清单外文件，停下问用户。

## 逐个处理顺序

1. 先按 E1 做最小实现；A–D 不得被带坏；
2. 跑一次 `build.ps1`；
3. 请用户依次切到 A / B / C / D，每个状态跑一次 `--test`，保存到 `evidence/round2/`；
4. E 分三段实测并分别保存：
   - E-sleep：2.4G 在线后进入驱动深度休眠，链路帧 `00`、接收器仍在；
   - E-disconnect：拔掉 2.4G 接收器，或纯有线状态下拔掉 USB 线，HID 通道消失；
   - E-unreadable：通道仍在线但本轮读不到数值（若真机无法稳定构造，写「未验证」，不得伪造）；
5. 若用户需时间等待驱动休眠，执行会话明确说「请保持不动，等设备进入休眠后告诉我」，不得自己编造等待结果；
6. 每一步记录「用户动作 → 命令 → 关键输出 → 对应 E1 哪一行 → PASS/FAIL」。

## 验收标准

1. `build.ps1` 退出码 0，GUI/Test 均产出。
2. `Voltide-Test.exe --test` 在 A/B/C/D/E-sleep/E-disconnect 各跑一次；E-unreadable 能构造就跑，不能构造写未验证。全部退出码 0，输出存 `evidence/round2/`。
3. A/B/C/D 的关键字段与上一轮一致：`percent` 来自本轮可解释的原始帧；B 仍 `2.4G` + `charging=true`；C 不再充电；D `percent=null` 且不回显旧值。
4. E-sleep：`--test` 输出 `online=false / sleeping=true / percent=null`，并在 GUI / 托盘规则上允许「灰色上次值 + 休眠中」；不得把旧值写回 `Percent`。
5. E-disconnect：多彩卡片从面板和托盘消失；若仍出现，必须说明是其它设备卡片而非多彩。
6. E-unreadable：若实现，卡片保留、显示连接方式、不显示旧百分比；`Error` 说明读不到。
7. `DeluxProvider.cs` 不再包含 `StaleAfterMs` / `SystemIdleLimitMs` / `GetLastInputInfo`；`git diff` 可核对。
8. 其它设备语义不变的证据：至少在一份 `--test` 中列出同时枚举到的其它设备名称与状态，并用只读审查确认 UI 改动有条件限定在多彩；不能仅凭口头。
9. 不隐藏错误、不改 `--test` 输出格式来迁就实现；不静默吞异常；C# 5 兼容。
10. 第二轮 REPORT 写明结论、根因、改动清单、逐状态证据、必跑命令、门禁数字、审查结果、未验证项、遗留；不得把第一轮基线输出当成修复后证据。

## 必跑命令

在 `D:\claudework\Voltide` 下执行；每个状态都要跑第 2 条并保存输出：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
./Voltide-Test.exe --test
git status --short --branch
git diff --check
git diff --stat
```

若 Git Bash 把 `-File .\build.ps1` 转成 `.build.ps1`，沿用上一轮已验证的正斜杠写法，不需要再次解释为新问题。

## 验证与审查

1. 修复前用上一轮 `evidence/A-baseline.txt` 等文件作为回归基线；实现后逐状态对照，不为通过验收改基线。
2. 完成后点名 `verification-loop`：构建、C# 5 语法、`--test`、diff review、安全 grep、门禁数字；把输出写入 `evidence/round2/`。
3. 点名 `/code-review` 或 `code-reviewer` 与 `security-reviewer` 做只读审查；先处理 CRITICAL / HIGH 再复跑门禁。
4. 用户现场确认每个物理状态；执行会话不得替用户宣布「已拔线 / 已休眠」。

## 禁止事项

- 不把上一轮「灰色不区分」继续当规范；
- 不保留 3 分钟 / 系统空闲 / 固定时长判定；
- 不使用没有真机证据的新协议常量；
- 不把休眠回放帧写成本轮实时百分比；
- 不改其它 provider 的协议或状态语义；
- 不修改旧 `PROMPT.md` / `DECISION.md` / 第一轮 `REPORT.md` 与 `evidence/`；
- 不提交、不 push、不改 `.git` 历史；
- 不在没有修复后真机输出时声称完成。

## 分支与版本

- 工作目录：`D:\claudework\Voltide`（共享当前目录）
- 分支：`fix/battery-accuracy`
- 基线：`9821967`
- 版本号：不改

## 报告要求

按 `D:\claudework\_templates\claude-workspace-workflow.md` 第 4.5 节模板，写到
`docs/sessions/2026-11-05-delux-fix/round2/REPORT.md`。同时在该 REPORT 开头明确写：「用户裁决：按证据区分；撤回灰色不区分」。

## 停止条件

1. 用户尚未确认硬件状态；
2. E-disconnect 真机无法产生「HID 通道消失」的稳定输出；
3. UI 最小改动会影响其它设备，且无法给出隔离方案；
4. 需要改允许清单外的源码；
5. 真机链路帧证据与本 PROMPT 冲突。

满足任一条件时写「阻塞：等待用户裁决」，附已完成输出，停止猜测。
