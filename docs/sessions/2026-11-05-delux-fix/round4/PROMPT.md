# PROMPT · 2026-11-05 · 多彩无 FF 缓存态裁决后直接修复（第四轮）

> 自包含指令。执行会话只看本 PROMPT、前几轮 REPORT / evidence、驱动逆向报告和当前源码，不需要回翻聊天。
> **用户最新裁决：2.4G 只有缓存 `0x1A`、没有本轮 `FF` 链路帧时，按「证据不足」处理。**
> **直接修复到可运行并实测；不做 GUI 截图，不改 `run.ps1`。**

## 角色与优先级

你是执行会话，用户是唯一裁决人。文件优先级：

1. 本 PROMPT（最新裁决）；
2. `docs/sessions/2026-11-05-delux-fix/round3/PROMPT.md`、`round3/REPORT.md`、`evidence/round3/`（第三轮实现与证据）；
3. `docs/sessions/2026-11-05-delux-fix/round2/REPORT.md`、`round2/PROMPT.md`（第二轮边界）；
4. `docs/sessions/2026-11-05-delux-driver-reverse/REPORT.md`（独立 worktree 的驱动逆向报告；注意其基线为 `main 6450541`，落后主工作树 67 个提交，只作静态线索，不作当前实现证据）；
5. `docs/sessions/2026-11-05-transport-charging-semantics/DECISION.md`（通用产品语义）。

## 用户最新裁决（唯一口径）

**多彩 2.4G 无线，只有缓存 `0x1A`、没有本轮 `FF` 链路帧时，按「证据不足」处理：**

- 不显示实时百分比；
- 不显示绿色「放电中」；
- 不把缓存 `0x1A` 写进当前 `Percent`；
- 不显示旧百分比作为实时值；灰色历史值是否显示按第三轮「按证据区分」的既有规则，但不得画实时液面、不得标「放电中」；
- 等鼠标活动产生本轮 `FF` 链路帧后，才恢复正常实时百分比与充放电状态；
- 有明确 `00` 链路帧时仍是休眠；拔掉接收器 / HID 通道消失时仍是真实断开、删卡；
- **允许同一轮刷新内有限重读**：在现有刷新预算内重读到首个 `FF` 或 `00`；`FF` → 实时，`00` → 休眠；重读预算用完后仍无链路帧 → 证据不足。重读预算由实现决定并在注释说明，仅作采集策略，**不得把 3.56s 写成产品常量**，不得引入 3 分钟 / 系统空闲等状态阈值；
- 不因为「A 要显示百分比」而放宽 FF 条件；但有限重读让 A 在活跃时有机会抓到 FF。

这意味着 **A 防回退在本轮不再以「必须显示 92%」为通过条件**：有限重读后若出现 `FF`，A 应显示实时值；若仍无 `FF`，A 显示证据不足/无实时值，是正确结果。用户已确认这一点。

## 驱动逆向结论（只作背景，不改协议）

`docs/sessions/2026-11-05-delux-driver-reverse/REPORT.md` 的结论：

- 已定位官方驱动 `D:\DELUX Gaming Mouse Driver\DELUX Gaming Mouse Driver.exe`，主程序导入 HID / SetupDi / `RegisterDeviceNotificationW`；
- **未找到** `FF` 链路帧之外、可直接用于 Voltide 的等价「ON 活跃」证据；
- 未定位官方驱动「休眠读不到、动鼠标可读到」的具体代码触发路径；
- 官方配置 `DormancyTime` / `DeepSleepOff` / `sleeptime` 只是设置项，不能当运行时阈值；
- 运行时只读观察看到约 330 ms 的 `FF` 心跳和 `0x1A` 回复，但无法证明查询者身份；
- 180 秒只读 HID 已直接复现 `00 → FF`：休眠期 `0x1A 60` 是缓存，`FF` 才是在线/唤醒；唤醒后首个 `0x1A` 约在 `FF` 后 3.56 秒，但该间隔未控制官方查询周期，**不能写成固定常量**；
- 报告明确建议由用户裁决「无 FF 只有缓存 `0x1A`」的产品语义。

因此本轮不得新增协议常量、不得把 Feature Report / PnP 通知 / 固件字符串当作在线信号；`FF/00` 仍是在线/休眠的直接证据。

## 目标

在第三轮实现基础上做最小修复：

1. 无 `FF`、只有缓存 `0x1A` → 证据不足，不显示实时百分比、不显示绿色放电；
2. 有 `FF` → 恢复本轮实时百分比与充放电状态；
3. 有 `00` → 休眠灰卡；
4. HID 通道消失 → 删卡；
5. R1 / R2 / R3 / R4 继续符合第三轮后端语义；
6. A 状态按新口径验收：同一轮有限重读后，有 `FF` 则恢复 92% 等本轮真实值；仍无 `FF` 则 `percent=null`、证据不足，不得绿色放电。

## 非目标与禁止

- 不做 GUI / 托盘 / 侧栏截图，不尝试打开窗口，不改 `run.ps1` / `run.cmd` / `build.ps1`。
- 不改其它设备、其它 provider、接口或注册顺序。
- 不新增 3 分钟 / 系统空闲等状态阈值；不恢复 `StaleAfterMs` / `GetLastInputInfo`；允许同一轮有限重读预算，但不得把 3.56s 写成产品常量。
- 不新增协议常量、不把驱动静态线索当协议、不运行官方驱动、不抓包。
- 不提交、不 push、不合并 main。
- 不修改前几轮 `PROMPT.md` / `REPORT.md` / `evidence/`。

## 允许改的文件

- `src/Providers/DeluxProvider.cs`
- `src/UI/CardRenderer.cs`、`src/UI/MainForm.cs`、`src/UI/TrayApp.cs`：仅允许为多彩「无 FF 证据不足」的显示/删卡/双快照取舍做最小改动，条件继续限定 `Brand == "Delux" && Model == "M700 Pro+"`
- `docs/logs/2026-11-04-delux-protocol.md`：仅追加本轮真机证据
- `docs/bugs/known-issues.md`：仅更新多彩相关未验证项
- `docs/sessions/2026-11-05-delux-fix/round4/REPORT.md`：新建
- `docs/sessions/2026-11-05-delux-fix/round4/PROMPT.md`：只读，不改
- `docs/sessions/2026-11-05-delux-fix/evidence/round4/`：新建

其余文件只读；需要改清单外文件时停下问用户。

## 逐个处理顺序

1. 先让用户切到 **A**（2.4G 在线、未插线），确认后跑修复前 `--test` 与只读探针，保存 `evidence/round4/pre-A.txt` / `pre-A-frames.txt`；
2. 再让用户确认 **R1**（接收器在、鼠标 OFF）→ **R2**（OFF + 插线）→ **R3**（拔接收器纯有线）→ **R4**（驱动深度休眠），每态保存修复前输出；
3. 先写失败断言：A 在无 FF 时必须 `percent=null` / 非绿色实时；有限重读出现 FF 时必须恢复实时；R1/R4 不得把缓存当在线；
4. 写最小修复；`build.ps1`；
5. 修复后让用户按 A → R1 → R2 → R3 → R4 逐态确认并跑 `--test`，输出另存 `evidence/round4/final-*.txt`，不得覆盖修复前证据；
6. 若 A 在有限重读内出现 FF，记录 `final-A-with-FF.txt`；若重读预算用尽仍无 FF，记录 `final-A-no-FF.txt`，按新口径判「证据不足符合预期」；不得为了凑 PASS 延长到固定 3.56s；
7. 每一步在 REPORT 写「用户动作 → 命令 → 关键字段 → 原始帧 → PASS/FAIL/证据不足符合预期」。

## 验收标准

1. `build.ps1` 退出码 0，GUI/Test 均产出；输出存 `evidence/round4/build-final.txt`。
2. 修复后 A/R1/R2/R3/R4 各一份 `--test` 输出，退出码 0；列出 `devices`、`name`、`vid/pid`、`online`、`sleeping`、`percent`、`charging`、`chgKnown`、`detail`、`raw`、`error`。
3. A 无 FF（有限重读后仍无）：`percent=null`，不得 `charging=true` 绿色放电；`error` 明确写「证据不足：没有链路证据，电量回复可能是缓存」或等价文案；不得回显旧值。
4. A 有 FF（有限重读内出现）：恢复本轮真实百分比与充放电状态；与第二轮 A 基线语义一致；不得为了出现 FF 而把 3.56s 写成常量。
5. R1：缓存 `0x1A` 不写当前 `Percent`；有 `00` 则 `sleeping=true`。
6. R2：双快照中 `228A` 旧无线百分比不得压过有线；有线充电中、读不到则 `percent=null`。
7. R3：只剩纯有线，无幽灵无线卡。
8. R4：`00` 链路证据 → `sleeping=true`、不写当前 `Percent`；拔接收器无多彩卡。
9. 不新增 3 分钟 / 系统空闲阈值；有限重读预算需在代码注释与 REPORT 写明，且不得伪装成产品状态阈值；`git diff` 可核对。
10. 默认 `git diff --check` 的 CRLF `EXIT=2` 如实记录，附一次性 `cr-at-eol` 结果，不改 Git 配置。
11. `round4/REPORT.md` 明确写「本轮不做 GUI 截图，按用户裁决由用户实际测试；后端字段与原始帧是唯一验收证据」。

## 必跑命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
./Voltide-Test.exe --test
git status --short --branch
git diff --check
git -c core.whitespace=cr-at-eol diff --check
git diff --stat
```

每态都要跑 `--test` 并保存；Git Bash 的 `-File .\build.ps1` 路径问题沿用正斜杠写法。

## 验证与审查

1. 先写失败断言，再修；不得改测试输出格式或隐藏错误。
2. 收尾点名 `verification-loop`：构建、C# 5、`--test`、diff review、安全 grep、门禁数字。
3. 点名 `/code-review` 或 `code-reviewer` 与 `security-reviewer`；先处理 CRITICAL / HIGH。
4. 用户逐态确认硬件；执行会话不得替用户宣布已 OFF / 已插线 / 已拔接收器。
5. 不做 GUI 截图，不启动 GUI。

## 分支与版本

- 工作目录：`D:\claudework\Voltide`（共享当前目录）
- 分支：`fix/battery-accuracy`
- 基线：`9821967`
- 当前工作树已有前几轮四个源码文件改动；本轮不撤销、不提交、不覆盖。
- 多彩执行会话此前已冻结；本轮开工后由它按本 PROMPT 解冻并改源码，Node 75 验收会话不得再使用该二进制做逐态基线，需在 REPORT 说明。

## 报告要求

按 `D:\claudework\_templates\claude-workspace-workflow.md` 第 4.5 节模板写到
`docs/sessions/2026-11-05-delux-fix/round4/REPORT.md`：结论、根因、A/R1–R4 逐态证据、双快照解释、改动清单、必跑命令、门禁数字、审查结果、未验证项、遗留。

## 停止条件

1. 用户尚未确认当前硬件状态；
2. A 无 FF 的原始帧与「缓存 `0x1A`」判断冲突；
3. UI 最小改动影响其它设备且无法隔离；
4. 需要改允许清单外文件或启动脚本；
5. 用户表示不再配合物理操作。

满足任一条件时写「阻塞：等待用户裁决」，附已完成输出，不自行补结论。
