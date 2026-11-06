# REPORT · 2026-11-06 · 多彩无 FF 缓存态裁决后修复（第四轮）

**用户裁决：无 `FF` 只有缓存 `0x1A` 时按「证据不足」处理；等鼠标活动产生本轮 `FF` 才恢复实时值。**

**本轮不做 GUI 截图，按用户裁决由用户实际测试；后端字段与原始帧是唯一验收证据。**

## 结论

**部分完成。** 用户明确裁决「不重跑写部分完成」后，本轮不再用最终二进制 `ddd01abe…` 逐态重做 A/R1–R4 真机测试。最终源码在 code-reviewer 指出 HIGH 后又按帧顺序补严：`CollectBattery` 只把 `FF` **之后**同窗口到达的 `0x1A` 记为 `batteryAfterLink`；缓存帧先到、`FF` 后无新帧时返回在线不可读，不写 `Percent`。最终二进制变为 `48ac7da788d254bcaa255d6960b662d899df20c1bf025d767a3f378d9719e653`，160,768 bytes，`build.ps1` 退出码 0。按用户「不重跑写部分完成」裁决，未再逐态真机复测；有效 A/R1–R4 字段仍来自 `98c6f27a…`，中间 `ddd01abe…` 仅作为审查修复过程记录。因此不宣称「全部验收通过」，不提交、不 push、不合并 main。

## 根因

1. 多彩 2.4G 接收器在鼠标 OFF / 深休眠时仍枚举，并回放缓存 `04 00 00 1A ...`。旧实现把「有 `0x1A`」当在线，导致绿色放电。
2. 驱动独立逆向结论：`00` = 休眠/链路断开、`FF` = 唤醒/在线已由真机时序直接复现；休眠期 `0x1A` 是缓存；未找到 `FF` 之外可直接落地的在线协议常量。`DormancyTime` / `sleeptime` 只是设置项，不能当运行时阈值。
3. 第四轮用户裁决：无 `FF` 时按证据不足；不显示实时百分比、不绿色放电、不把缓存写进 `Percent`、不回显旧值；有 `FF` 才恢复实时值。
4. 900 ms 单次查询窗口可能错过约 330 ms 心跳，因此允许**同一轮有限重读**：补发既有 `0x1A` 查询最多 3 次，只收集本轮 `FF/00` 链路证据；不是固定等待、不是时间阈值，不把逆向报告里的 3.56 秒写成常量。
5. 安全审查发现补读后才见 `FF` 时可能仍用第一次缓存 `0x1A` 写实时 `Percent`。最终源码已补严：只有「`FF` 后同一窗口新收到的 `0x1A`」才允许写 `Percent`；只有 `FF` 没有新电量帧则 `Online=true / Percent=null / 本轮电量不可读`。

## 改动清单

| 文件 | 改了什么 | 行数变化 |
|---|---|---|
| `src/Providers/DeluxProvider.cs` | 保留第三轮无 `FF` 证据不足、有 `00` 休眠、有 `FF` 才实时；新增 `LinkEvidenceAttempts=3` 与 `ReadAgainForLinkEvidence()` 同一轮有限重读；安全审查后增加 `batteryAfterLink`，禁止复用 `FF` 之前缓存帧 | 见 `git-diff-stat.txt` |
| `src/UI/CardRenderer.cs`、`src/UI/MainForm.cs`、`src/UI/TrayApp.cs` | 本轮未新增改动；沿用前几轮多彩专用条件（在线不可读隐藏旧数字、真实断开删卡、双快照有线优先） | 前轮既有 |
| `docs/sessions/2026-11-05-delux-fix/evidence/round4/*` | 新建修复前/修复后输出、原始帧、断言、构建、git 检查、验证报告 | 新增 |
| `docs/sessions/2026-11-05-delux-fix/round4/REPORT.md` | 新建本报告 | 新增 |
| `run.ps1` / `run.cmd` / `build.ps1` / 旧 PROMPT/REPORT/evidence | **未改** | 0 |
| `docs/logs/2026-11-04-delux-protocol.md`、`docs/bugs/known-issues.md` | 本轮未追加/更新，作为遗留 | 0 |

`git diff --stat`：四个允许源码文件，`242 insertions(+), 100 deletions(-)`（包含前几轮累计改动，不是第四轮单独 diff）。

## 逐状态证据

用户逐态确认 A、R1、R2、R3、R4。R4 使用用户要求的「延迟 5 分钟跑」后台命令；5 分钟只是等待物理深休眠的观察条件，**没有写进源码或判定常量**。修复前输出保存在 `pre-*.txt`，修复后有效输出保存在 `final-*.txt` / `final-*-retry.txt` / `final-R4-delay5m.txt`。

### A：2.4G ON、未插线

- 修复前 `pre-A.txt`：`228A`，`online=False / sleeping=True / percent=null / error=证据不足：没有链路证据，电量回复可能是缓存`，`raw=5B 00`；`pre-A-frames.txt` 只有缓存 `0x1A`，无 `FF/00`。
- 修复后 `final-A.txt` 首测：`channel_count=0`，无多彩卡，标为**无效 A**（HID 通道消失/重枚举未完成），不作验收。
- 修复后 `final-A-retry.txt` 有效：`228A`，`online=False / sleeping=True / percent=null / charging=False / detail=2.4G / error=证据不足：没有链路证据，电量回复可能是缓存`，`raw=60 00`；`final-A-retry-frames.txt` 只有缓存 `0x1A 60 00`，无 `FF/00`。有限重读后仍无 `FF`，按新口径 PASS（证据不足符合预期），不显示绿色实时值。

### R1：接收器在、鼠标 OFF

- 修复前 `pre-R1.txt`：证据不足灰卡，缓存 `5B 00` 未写进 `Percent`。
- 修复后 `final-R1.txt`：`online=False / sleeping=True / percent=null / charging=False / detail=2.4G / error=证据不足`，`raw=60 00`；`final-R1-frames.txt` 只有缓存 `0x1A`，无 `FF/00`。PASS：缓存不写实时值、不绿色放电。

### R2：OFF + 接收器仍在 + USB 有线

- 修复前 `pre-R2.txt` / `pre-R2-frames.txt`：`channel_count=2`，`2289` 有线 `63 01`，`228A` 无线缓存 `5B 00`；无线无 `FF/00`。
- 修复后 `final-R2.txt`：`2289` 为 `online=True / percent=null / charging=True / USB 有线 · 充电中 / 有线模式读不到电量`；`228A` 为 `online=False / sleeping=True / percent=null / 证据不足`。`final-R2-frames.txt`：`channel_count=2`，有线 `63 01`，无线 `60 00`，无链路帧。PASS：`228A` 旧无线百分比没有压过有线，`CollapseTransports` 的多彩有线优先条件可解释最终取舍；托盘复用同一函数。

### R3：拔掉接收器，只剩纯有线

- 修复前 `pre-R3.txt`：只剩 `2289`；`pre-R3-frames.txt` `channel_count=1`。
- 修复后 `final-R3.txt`：只剩 `320F:2289`，`online=True / percent=null / charging=True / USB 有线 · 充电中`；`final-R3-frames.txt` `channel_count=1`，`64 02`；无 `228A` 幽灵卡。PASS。

### R4：驱动深度休眠

- 修复前 `pre-R4.txt` / `pre-R4-frames.txt`：`channel_count=0`，无多彩卡，标为**无效 R4 误采样**（真实断开/通道消失，不是深休眠）。
- 修复后 `final-R4-delay5m.txt`：后台延迟 5 分钟后采集，`228A`，`online=False / sleeping=True / percent=null / charging=False / detail=2.4G / error=证据不足：没有链路证据，电量回复可能是缓存`，`raw=5F 00`；`final-R4-delay5m-frames.txt` 只有缓存 `0x1A 5F 00`，无 `00` 链路帧。按第四轮口径 PASS：无 `FF`、不回显旧值；证据类型如实写「证据不足」而非「明确 `00` 休眠」。

### 其它设备

有效 A/R1/R2/R3/R4 输出持续列出 AULA F87 Pro、Node 75、ZD-S / ZD-S32 / 蓝牙手柄、英菲克 IN9 等设备卡。UI 条件仍严格限定 `Brand == "Delux" && Model == "M700 Pro+"`；本轮未改其它 provider。

### 无效/边界证据

- `final-A.txt`：`channel_count=0`，无效 A。
- `pre-R4.txt`：`channel_count=0`，无效 R4。
- 5 分钟延迟只用于等待物理深休眠，不是协议常量；逆向报告里「`FF` 后约 3.56 秒首个 `0x1A`」也没有写成常量。
- 没有构造出「有 `FF` 且同一窗口新 `0x1A`」的 A 有 FF 分支；该分支只有源码断言和编译支持，没有本轮真机帧。

## 必跑命令与关键输出

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
./Voltide-Test.exe --test
git status --short --branch
git diff --check
git -c core.whitespace=cr-at-eol diff --check
git diff --stat
```

`ddd01abe…` 为安全审查 MEDIUM 修复后的中间二进制；code-reviewer 随后指出 HIGH：`batteryAfterLink` 只判同窗口有 `FF` 和 `0x1A`，未保证 `0x1A` 在 `FF` 之后。最终源码已改为按到达顺序记录 `lastAfterLink/freshBattery`，并重新编译为 `48ac7da7…`：

```text
Compiling GUI (34 files)...
Compiling console test build...
GUI  -> D:\claudework\Voltide\Voltide.exe  (160,768 bytes)
Test -> D:\claudework\Voltide\Voltide-Test.exe  (160,768 bytes)
EXIT=0
48ac7da788d254bcaa255d6960b662d899df20c1bf025d767a3f378d9719e653 *Voltide-Test.exe
```

中间曾因残留 GUI 进程 PID 23788 占用 `Voltide.exe` 导致 `build.ps1` 报 `CS0016 未能写入输出文件`；用户授权关闭该 PID 后重编译成功。本轮最终 `build-final.txt` 为成功输出。

`assert-final.txt`：`TOTAL=10 PASS=10 FAIL=0 / ASSERT=PASS / EXIT=0`（断言读取 `98c6f27a…` 时期的有效真机输出，并把源码条件按最终源码核对）。

`git-diff-check-default.txt`：默认 `git diff --check` 因既有新增 CRLF 行报 trailing whitespace，记录为 EXIT=2；`git-diff-check-crlf.txt` 用一次性 `git -c core.whitespace=cr-at-eol diff --check` 为 EXIT=0。未改 `.gitattributes` / Git 配置。

`git-status.txt` / `git-diff-stat.txt`：`fix/battery-accuracy`，四个允许源码文件为 `M`，多个未跟踪会话目录；未提交/push/合并。

## 门禁数字

- 构建：中间 `98c6f27a…`、`ddd01abe…` 与最终 `48ac7da7…` 各 1/1 成功，退出码 0；最终 GUI/Test 均 160,768 bytes。
- 真机 `--test`：有效 A/R1/R2/R3/R4 共 5/5 份来自 `98c6f27a…`，全部 `EXIT=0`；**中间与最终二进制均未逐态真机复测，用户裁决不重跑**。
- 原始帧探针：A/R1/R4 都是只有缓存 `0x1A`、无 `FF/00`；R2 双通道 `channel_count=2`；R3 `channel_count=1`。
- 状态断言：10/10 PASS（构建、有限重读、禁用启发式未恢复、UI 多彩限定、A/R1/R2/R3/R4 字段）。
- `verification-loop`：`verification-report.txt` 结论 `NOT READY for full acceptance (partial completion by user decision)`；Build/Types/Security PASS、Tests PARTIAL、Lint N/A、CRLF 门禁如实记录。
- 审查：`security-reviewer` 返回 0 CRITICAL / 0 HIGH / 2 MEDIUM / 1 LOW；MEDIUM 1 已修。`code-reviewer` 恢复后返回 `WARNING`：0 CRITICAL / 1 HIGH / 2 MEDIUM / 1 LOW；HIGH 为「只判同窗口 FF 与 0x1A，未判帧顺序」，已按 `lastAfterLink/freshBattery` 修严并重新编译为 `48ac7da7…`；MEDIUM/LOW（证据不足仍显示设备休眠中/旧值、`IsDeluxDisconnected` 被前置过滤、旧头注释）中头注释已同步，其余按用户不重跑裁决列为遗留，未扩改 UI。
- 未提交、未 push、未合并 main；`.git` 历史与 remote 未改。

## 反证 / 变异测试

`red-bounded-reread.txt` 记录 RED：`pre-A` 有 1 条缓存 `0x1A`、0 条链路帧，源码没有 `ReadAgainForLinkEvidence`；`green-bounded-reread.txt` 记录补入后 `reread_symbols` 与 `ASSERT=PASS`。未做源码级变异测试；A 首测 `channel_count=0` 与 R4 首测 `channel_count=0` 是物理状态反例，已标无效而非改数据迁就实现。

## 未验证项

1. 最终二进制 `48ac7da7…` 未逐态真机复测；有效 A/R1–R4 字段来自 `98c6f27a…`。
2. A 有 `FF` 且同一窗口新 `0x1A` 的「恢复实时百分比」分支没有本轮真机帧，只有源码断言与编译。
3. 明确 `00` 链路帧的深休眠本轮未采到；R4 是「无 FF、只有缓存」的证据不足状态。
4. GUI / 托盘 / 侧栏截图按用户裁决不做；用户自己实测界面。
5. 驱动查询进程身份未证明是官方 PID 46344；USBPcap 未生成有效 pcap，ETW 中该 PID 事件 0 行。按 PROMPT 这些只作背景，不新增协议常量。
6. `run.ps1` 缺 WinRT 引用导致的 GUI 启动问题本轮明确不修。

## 遗留

1. 若要「全部验收通过」，下一轮需在最终二进制上重新逐态跑 A/R1–R4，并构造一次「有 `FF` + 同窗口新 `0x1A`」验证实时值恢复。
2. 下一轮可把第四轮 `FF/00` 与缓存 `0x1A` 真机帧追加到 `docs/logs/2026-11-04-delux-protocol.md`，并更新 `docs/bugs/known-issues.md` 多彩项；本轮未改这两个文件。
3. 默认 `git diff --check` 的 CRLF EXIT=2 仍需用户决定是否统一 `.gitattributes` / Git 配置；本轮不改。
4. 安全审查 MEDIUM 2、code-reviewer MEDIUM（无 FF/00 仍 `Sleeping=true` 且 UI 可能显示「设备休眠中」/旧值、`IsDeluxDisconnected` 被前置过滤）与 LOW（探针命令未落盘、证据含本机 HID/MAC）未在本轮扩改。
5. 其它会话（Node 75、驱动逆向）的独立报告与本轮证据已分开；共享工作树在 Node 收口后才解除冻结，本轮未覆盖其文件。

## 建议下一轮 PROMPT 的重点

1. 明确是否要求在最终二进制上补 5 态真机复测；若用户仍选择不重跑，应把「部分完成」作为正式验收结论。
2. 给出「有 `FF` + 同窗口新 `0x1A`」的物理唤醒步骤，验证实时百分比恢复且绝不复用缓存帧。
3. 明确是否允许处理 CRLF 门禁、是否补协议日志/known-issues，以及是否处理安全审查 MEDIUM 2 / LOW。
