# PROMPT · 2026-11-06 · 狼蛛 AULA F87 Pro 真机状态验收与最小修复

> 自包含指令。执行会话只看本 PROMPT、它引用的仓库文档和当前源码，不需要回翻聊天。
> **用户会配合真机测试。先读旧文档和逆向报告，不重复已证伪的协议路径；直接修到可用并实测。**

## 角色与范围

你是执行会话；用户是唯一裁决人。本轮只处理 **狼蛛 AULA F87 Pro 键盘**，不碰多彩、Node 75、手柄、其它 provider 或全局状态机。

当前分支 `fix/battery-accuracy`，本地提交基线 `7a1d4d8`（已保存多彩 / Node 75 / 经验沉淀）。不要 push、不要合并 main、不要改 `.git` 历史。

## 必读旧资料（不要重新逆向）

1. `docs/logs/2026-11-04-aula-protocol.md`：AULA F87 Pro 协议日志；
2. `docs/sessions/2026-11-04-aula-states/REPORT.md`：上一轮卡片状态语义；
3. `docs/sessions/2026-11-04-aula-states/PROMPT.md`：上一轮边界；
4. `docs/bugs/known-issues.md` 的 KI-11 / KI-13 / KI-14；
5. `src/Providers/AulaProvider.cs` 当前实现与文件头注释；
6. `docs/logs/2026-11-04-battery-accuracy.md` 的「狼蛛：0x44 是静态配置块，不是电量」段；
7. `docs/sessions/2026-11-05-transport-charging-semantics/DECISION.md`：用户裁决的产品语义；
8. 根 `README.md`：注意 `:150` 仍写「有线不显示卡片」，与当前实现冲突，属于待同步文档。

## 已有结论，作为起点

- 2.4G 接收器：`3554:FA09`，产品名 `2.4G Wireless Receiver`；靠额外 `FF04/0002` 8 字节 Feature 集合与 MCHOSE 区分；
- 2.4G 电量通道：20 字节 report `0x13`，命令 `0x4A`，`frame[5]` 百分比，`frame[6]` 低半字节 / 高半字节承载充电相关状态；
- 真机已测：放电 `13 4A 01 00 02 64 01 ... C5`；插线且 dongle 仍在、键盘仍 2.4G 时 `13 4A 01 00 02 64 10 ... D4`；拔线回 `01`；
- 官方驱动 `0x48a910` 把 `0x4A` 字节原样透传，无档位映射；
- `0x44` 是配置块，**不是电量**；`0x0A` 无回复；官方驱动 `0x15/0x54/0x1A` 帧在本接收器被拒。**不要重试这些死路，不要盲扫 6 字节有线命令**（可能把键盘切进 `0603:1020` ISP 模式）；
- 有线模式：`258A:010C`，产品字符串 `Gaming Keyboard`；有线通道没有电量命令；当前实现显示 `Online=true / Percent=null / Charging=true / ChargingKnown=false / Detail="USB 有线 · 仅充电状态"`；
- KI-14：`258A:010C` 是通用键盘 ID，可能被误标成 AULA；没有新证据不得扩大匹配；
- KI-13：`0x4A` 只见过 100，可能只是粗档位，是否降到 75/50/25 未长期放电验证；当前 `Detail` 标 `2.4G · 档位`；
- 用户已裁决通用语义：插线即充电；无线未断开时继续从无线读本轮真实值；纯有线本轮读到才显示，读不到不回显旧值、只显示连接方式；灰色状态按证据区分，不量化。

## 目标

用已有协议和真机配合，把狼蛛修到以下状态可用：

| 状态 | 期望 |
|---|---|
| A：2.4G 在线、未插线 | 一张 AULA 卡；`detail=2.4G · 档位`；显示本轮 `0x4A frame[5]` 可信数值；不充电 |
| B：2.4G 在线 + 插线 | 仍走 2.4G 读本轮 `0x4A`；`charging=true`；不切换成有线数据通道 |
| C：拔线回 2.4G | 不充电；显示本轮 `0x4A` 值 |
| D：纯有线（接收器拔掉 / 无线丢失） | 一张有线卡；`charging=true`；`percent=null`；`detail=USB 有线` 或现有等价文案；不回显旧值 |
| E：2.4G 接收器 + 有线键盘同时枚举 | 只有一张物理设备卡；不要让幽灵 `MCHOSE` 重复卡出现；具体胜出字段可用 `CollapseTransports` / 现有路径去重解释 |
| F：断开 / HID 消失 | 该消失的卡片消失，其它设备不受影响 |

若 `0x4A frame[5]` 在真机出现 100 以外数值，记录原始帧；不要强行解释成精确百分比或档位，除非有用户确认的长期放电证据。

## 非目标与禁止

- 不改 `IDeviceProvider`、不改 `DeviceManager` 注册顺序、不引入第三方 DLL / NuGet、不写 C# 6+ 语法；
- 不重试 `0x44` 作电量、不重试 `0x0A`、不重试官方驱动 `0x15/0x54/0x1A`、不盲扫有线 6 字节命令；
- 不修改 `run.ps1` / `run.cmd` / `build.ps1`；Smart App Control / GUI 启动问题不在本轮；
- 不做 GUI / 托盘截图，用户自己实测界面；后端字段与原始帧是验收证据；
- 不修多彩、Node 75、手柄、ZD-S32、Inphic 或蓝牙 provider；
- 不新增时间阈值、系统空闲兜底、FF 硬门槛；
- 不提交、不 push、不合并 main；
- 不把旧 README「有线不显卡」当现行规范，但可在允许文档中标注过时。

## 允许改的文件

- `src/Providers/AulaProvider.cs`
- `docs/logs/2026-11-04-aula-protocol.md`：仅追加本轮真机帧证据
- `docs/bugs/known-issues.md`：仅更新 AULA 相关已知问题
- `README.md`：仅修正与当前 AULA 有线行为直接冲突的一句已知限制；其它功能/截图/协议说明不动
- `docs/sessions/2026-11-06-aula-fix/REPORT.md`：新建
- `docs/sessions/2026-11-06-aula-fix/PROMPT.md`：只读，不改
- `docs/sessions/2026-11-06-aula-fix/evidence/`：新建

**条件允许**：只有当现有 UI 无法表达 A–F 且改动能严格隔离 AULA 时，才允许最小修改 `src/UI/CardRenderer.cs` / `src/UI/MainForm.cs` / `src/UI/TrayApp.cs`；改前在 REPORT 写明必要性，并证明其它设备语义不变。否则一律不动 UI。

其余文件只读。清单外需要改时停下问用户。

## 逐个处理顺序

每步先一句话告诉用户该切到什么硬件状态，等用户确认后再跑命令；不得连续跑完再补确认。

1. 基线：`build.ps1` 与一次 `Voltide-Test.exe --test`，保存 `evidence/00-baseline.*`；
2. 按 A → B → C → D → E → F 逐态复现，保存修复前 `--test` 输出与必要原始帧探针；
3. 先写失败断言：指出当前哪一态不符合表；
4. 做最小修复；
5. `build.ps1` 后，用同一最终二进制按 A → B → C → D → E → F 逐态复测，另存 `evidence/final-*.txt`，不得覆盖修复前证据；
6. 每态在 REPORT 写「用户动作 → 命令 → 关键字段 → 原始帧 → PASS/FAIL」。

若某状态真机无法稳定构造，写「真机未构造 / 未验证」，不要伪造、不要拿旧日志冒充本轮输出。

## 验收标准

1. `build.ps1` 退出码 0，GUI/Test 均产出；保存 `evidence/build-final.txt`。
2. 修复后 A–F 中能构造的状态 `--test` 退出码 0；每份列出 `name / vid/pid / online / sleeping / percent / charging / chgKnown / detail / raw / error`。
3. A/C：2.4G 卡读到本轮 `0x4A frame[5]`，`detail=2.4G · 档位`，不回显旧值。
4. B：仍标 2.4G，`charging=true`，充电证据来自本轮 `frame[6]` 或「插线即充电」产品口径，不从 USB 抢数据通道。
5. D：纯有线 `percent=null`、`charging=true`、只显示连接方式 / 现有充电文案，不显示上次 2.4G 百分比。
6. E：同一物理键盘只出一张 AULA 卡；不出现 `MCHOSE` 重复卡；若同时有两条快照，REPORT 解释 `DeviceManager` 同路径去重或 UI 合并。
7. F：HID 消失时卡片不残留；其它设备卡仍在。
8. 不改测试输出格式、不隐藏 `error`、不静默吞异常；C# 5 兼容。
9. 默认 `git diff --check` 若仍因既有 CRLF 报 `EXIT=2`，如实记录；允许附 `git -c core.whitespace=cr-at-eol diff --check`，但不改 `.gitattributes` / Git 配置。
10. REPORT 明确写「未做 GUI 截图，按用户裁决由用户实际测试；后端字段与原始帧是唯一验收证据」。

## 必跑命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
./Voltide-Test.exe --test
git status --short --branch
git diff --check
git -c core.whitespace=cr-at-eol diff --check
git diff --stat
```

若 Git Bash 把 `-File .\build.ps1` 误转，用 `./build.ps1` 正斜杠写法。

## 验证与审查

1. 先写失败断言，再修；不得改测试来迁就实现；
2. 收尾点名 `verification-loop`：构建、C# 5、`--test`、diff review、安全 grep、门禁数字；
3. 点名 `/code-review` 或 `code-reviewer` 与 `security-reviewer` 做只读审查；先处理 CRITICAL / HIGH；
4. 用户逐态确认硬件；执行会话不得替用户宣布已插线 / 已拔线 / 已切模式。

## 分支与版本

- 工作目录：`D:\claudework\Voltide`（共享当前目录）
- 分支：`fix/battery-accuracy`
- 基线：`7a1d4d8`
- 版本号：不改
- 已有本地提交保存了多彩 / Node 75；本轮不要撤销、不要覆盖、不要提交 / push / 合并。

## 报告要求

按 `D:\claudework\_templates\claude-workspace-workflow.md` 第 4.5 节模板，写到
`docs/sessions/2026-11-06-aula-fix/REPORT.md`：结论、根因、A–F 逐状态证据、改动清单、必跑命令及关键输出、门禁数字、审查结果、未验证项、遗留、建议下一轮重点。

## 停止条件

1. 用户尚未确认硬件状态；
2. 需要重试已证伪协议路径或盲扫有线命令；
3. 需要改允许清单外源码 / 启动脚本；
4. 真机帧与既有协议结论冲突，继续改常量会变成猜测；
5. UI 最小改动影响其它设备且无法隔离；
6. 用户表示不再配合。

满足任一条件时写「阻塞：等待用户裁决」，附已完成输出，不自行补结论。
