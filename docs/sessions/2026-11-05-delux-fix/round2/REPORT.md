# REPORT · 2026-11-05 · 多彩 E 状态裁决后直接修复（第二轮）

**用户裁决：按证据区分；撤回灰色不区分。**

## 结论

**部分完成：最终二进制已重跑 A–D、E-sleep、E-disconnect 六态真机并全部通过；E-unreadable 真机未构造，GUI/托盘侧栏截图因后台没有 Voltide 窗口而未验证；默认 `git diff --check` 的 CRLF 门禁差异仍在。** 因此不宣称「全部验收通过」，不提交、不 push、不合并 main。

源码只改了 round2 PROMPT 允许的四个文件；第一轮 `REPORT.md` / `evidence/` 未覆盖。修复前证据在 `evidence/round2/`，**审查 HIGH 修复后的最终二进制证据单独保存在 `evidence/round2/final/`，两者不混用**。

## 根因

1. 旧 `DeluxProvider` 用 `StaleAfterMs=180000`、`SystemIdleLimitMs=180000`、`GetLastInputInfo` 等时间/系统空闲启发式替代本轮证据；同时把无线 `0x1A` 缓存回复当实时读数。
2. 2.4G 接收器在深度休眠时仍枚举并回放缓存 `0x1A`，但会给出 `04 AA 00 AA ... 00` 链路帧；在线时给出 `... FF`。产品裁决要求用这类直接证据区分休眠，不能再用固定时长猜测。
3. 旧 UI 在 `Percent=null` 时按 `lastPct` 画灰色旧数字，对多彩「在线但读不到」不适用；旧卡片生命周期也没有区分「HID 通道消失」与「通道仍在但证据不足」。
4. 只读审查又发现一版实现把 `!Online && !Sleeping` 直接当真实断开，导致「证据不足/发送失败」也会删卡。已按 E1 表收紧。

## 改动清单

| 文件 | 改了什么 | 行数变化 |
|---|---|---|
| `src/Providers/DeluxProvider.cs` | 删除 3 分钟/系统空闲启发式与 `GetLastInputInfo`；用本轮 `FF/00` 链路帧与 HID 枚举作证据；`00` → 休眠且不写 `Percent`；`FF` 但无电量 → 在线不可读；证据不足 → 未决灰卡并保留；HID 通道消失自然不产生快照 | +84 / -105 |
| `src/UI/CardRenderer.cs` | 仅对 `Delux` + `M700 Pro+` 的「在线但读不到」隐藏旧百分比；其它设备保留原灰色旧值语义 | +15 / -1 |
| `src/UI/MainForm.cs` | 增加多彩专用 `IsDeluxDisconnected`；仅明确真实断开时立即从面板 `_anim/_order` 删除；未决/休眠保留 | +33 / -0 |
| `src/UI/TrayApp.cs` | 侧栏/托盘同步相同条件，只跳过明确真实断开的多彩快照；其它设备排序与文案不变 | +11 / -0 |
| `docs/sessions/2026-11-05-delux-fix/evidence/round2/*` | 新建：red/assert、补丁辅助脚本、构建/检查、六态真机输出、验证报告 | 新增 |
| `docs/sessions/2026-11-05-delux-fix/round2/REPORT.md` | 新建本报告 | 新增 |
| 第一轮 `PROMPT.md` / `REPORT.md` / `evidence/`、旧 `DECISION.md` | **未改** | 0 |
| `docs/logs/2026-11-04-delux-protocol.md`、`docs/bugs/known-issues.md` | 本轮未追加/更新，作为遗留 | 0 |

`apply-round2-patch.ps1`、`normalize-*.ps1`、`strip-listed-cr.ps1` 是本次为绕开 Windows CRLF/Edit 工具副作用留下的 evidence 辅助脚本；最终源码补丁已通过 `git diff --numstat` 核对为局部改动，没有整文件行尾误伤。

## 逐状态证据

用户依次确认了 A、B、C、D、E-sleep、E-disconnect 状态。B 三次运行：`B-fixed.txt` 最初记录「线另一端未插且鼠标深度休眠」的无效输出，但为了断言脚本读取有效 B，该文件后来被 `B-fixed-final.txt` 覆盖；首次无效 B 的同一帧证据仍保存在 `B-link-probe.txt`，第二次唤醒后仍未充电的输出保存在 `B-fixed-awake.txt`。有效 B 原始文件是 `B-fixed-final.txt`，断言读取的副本是 `B-fixed.txt`。这两次无效物理状态不计入验收。

### A：2.4G 无线、未插线

用户动作：鼠标切到 2.4G 在线、未插 USB 线，确认「A 已就绪」。

命令：`./Voltide-Test.exe --test > evidence/round2/A-fixed.txt 2>&1`。

关键输出：

```text
devices: 4
name    : Delux M700 Pro+
vid/pid : 320F:228A
online  : True
sleeping: False
percent : 95%
charging: False
chgKnown: True
detail  : 2.4G
raw     : 04 00 00 1A 00 00 00 00 5F 00 00 ...
error   :
EXIT=0
```

`5F`=95 与 percent 一致，byte 9 `00` 与 not charging 一致。同份输出列出 Node 75、ZD-S32、英菲克 IN9 等其它设备。PASS。

### B：2.4G 无线 + USB 两端插好

用户动作：保持 2.4G 数据连接，USB-A ↔ 双 C 混用线两端接好，确认「B 已就绪」。

关键输出（`evidence/round2/B-fixed-final.txt`，副本 `B-fixed.txt`）：

```text
name    : Delux M700 Pro+
vid/pid : 320F:228A
online  : True
sleeping: False
percent : 98%
charging: True
chgKnown: True
detail  : 2.4G
raw     : 04 00 00 1A 00 00 00 00 62 01 00 ...
error   :
EXIT=0
```

`62`=98，`01`=充电，仍从 2.4G 读本轮真实值。PASS。

无效 B 记录：首次输出因鼠标深度休眠给出持续 `00` 链路帧，`B-link-probe.txt` 另存了同一状态的 1.5 秒时序；第二次 `B-fixed-awake.txt` 因 USB 另一端未插给出 `5F 00`。用户明确说明「刚才另一端没插」，这两次不用于验收，也未据此改协议常量。

### C：从 B 拔掉有线

用户动作：拔掉鼠标端 USB 线，保持无线唤醒，确认「C 已就绪」。

关键输出（`evidence/round2/C-fixed.txt`）：

```text
name    : Delux M700 Pro+
vid/pid : 320F:228A
online  : True
sleeping: False
percent : 97%
charging: False
chgKnown: True
detail  : 2.4G
raw     : 04 00 00 1A 00 00 00 00 61 00 00 ...
error   :
EXIT=0
```

`61`=97，`00`=不充电，未回显 B 的充电状态。PASS。

### D：纯有线、2.4G 接收器仍插着

用户动作：USB 两端接好，鼠标档位拨到有线；用户明确说明 2.4G 接收器仍插着。

关键输出（`evidence/round2/D-fixed.txt`）：

```text
name    : Delux M700 Pro+
vid/pid : 320F:2289
online  : True
sleeping: False
percent : null
charging: True
chgKnown: False
detail  : USB 有线 · 充电中
raw     : 04 00 00 1A 00 00 00 00 64 02 00 00 00 88 ...
error   : 有线模式读不到电量
```

有线 `2289` 的 `percent=null`、`charging=True`、不回显 C 的 97%，符合验收。因 2.4G 接收器仍插着，同一 `--test` 还列出一条 `320F:228A`、`online=False / sleeping=True / percent=null` 的休眠灰卡；这是真实双通道枚举，不是伪造。面板/托盘的 `CollapseTransports` 是否最终只显示一张有线卡，本轮没有 GUI 截图，列为未验证。字段层面 PASS，UI 合并效果未截图验证。

### E-sleep：2.4G 深度休眠、HID 仍在

用户动作：档位回 2.4G，接收器保留，等设备进入多彩驱动设置的深度休眠，确认「E-sleep 已就绪」。

关键输出（`evidence/round2/E-sleep-fixed.txt`）：

```text
name    : Delux M700 Pro+
vid/pid : 320F:228A
online  : False
sleeping: True
percent : null
charging: False
chgKnown: True
detail  : 2.4G
raw     : 04 AA 00 AA 00 00 00 00 00 00 ...
error   : 设备休眠
EXIT=0
```

本轮 `00` 链路帧是休眠直接证据；缓存电量帧未写进 `Percent`。`CardRenderer` 其它设备仍保留灰色旧值逻辑，多彩休眠卡明确显示「设备休眠中」。PASS（GUI 文字由源码条件与首轮证据支持，本轮未截图）。

### E-disconnect：HID 通道消失

用户动作：拔掉 2.4G 接收器，使多彩 HID 通道完全消失，确认「E-disconnect 已就绪」。

关键输出（`evidence/round2/E-disconnect-fixed.txt`）：

```text
devices: 4
name    : Node 75 LP-1
name    : ZD-S
name    : 致动超级传奇S
name    : 英菲克 IN9
EXIT=0
```

输出中没有 `Delux M700 Pro+` 或 `320F` 卡片，其它四张设备卡仍在。`MainForm.IsDeluxDisconnected` 与 `TrayApp.IsDeluxDisconnected` 条件完全一致，侧栏/面板不会继续保留多彩断开卡。PASS（`--test` 证明枚举消失，GUI 删除动作未截图）。

### E-unreadable：在线但本轮读不到

真机未构造出「通道仍在线、链路帧仍 `FF`、但本轮无 `0x1A` 数值」的稳定状态。按 PROMPT 写「未验证」，没有伪造输出。实现分支已由 code-review HIGH 修复：有 `FF` 但 `resp==null` 时 `Online=true / Percent=null / Detail=2.4G / Error=本轮电量不可读`；`CardRenderer` 对该多彩在线不可读卡隐藏旧数字。该分支只有编译和源码断言，没有真机原始帧。

## 最终二进制复测（审查 HIGH 修复后）

决策会话要求不得把审查 HIGH 修复前的六态输出当最终版验收，因此用当前源码重新跑 `build.ps1`，再用同一个最终 `Voltide-Test.exe` 逐态复测；输出全部另存 `evidence/round2/final/`，不覆盖修复前证据。

最终构建（`final/build-final.txt`）：

```text
Compiling GUI (34 files)...
Compiling console test build...
GUI  -> D:\claudework\Voltide\Voltide.exe  (159,744 bytes)
Test -> D:\claudework\Voltide\Voltide-Test.exe  (159,744 bytes)
EXIT=0
```

| 状态 | 最终输出 | 多彩关键字段 | 原始帧 | 结果 |
|---|---|---|---|---|
| A | `final/A.txt` | `online=True / sleeping=False / 96% / charging=False / chgKnown=True / detail=2.4G / error=` | `60 00` | PASS |
| B | `final/B.txt` | `online=True / sleeping=False / 97% / charging=True / chgKnown=True / detail=2.4G / error=` | `61 01` | PASS |
| C | `final/C.txt` | `online=True / sleeping=False / 98% / charging=False / chgKnown=True / detail=2.4G / error=` | `62 00` | PASS |
| D | `final/D.txt` | `320F:2289 / online=True / percent=null / charging=True / detail=USB 有线 · 充电中 / error=有线模式读不到电量` | `63 01` 为既有伪值 | PASS；另有接收器 `228A` 休眠灰卡，属真实双通道 |
| E-sleep | `final/E-sleep.txt` | `online=False / sleeping=True / percent=null / detail=2.4G / error=设备休眠` | `04 AA 00 AA ... 00` | PASS |
| E-disconnect | `final/E-disconnect.txt` | `devices: 4`，无 `Delux M700 Pro+` / `320F` 卡，其它四张卡仍在 | 无多彩 HID 通道 | PASS |

六份输出均 `EXIT=0`。A/B/C 的百分比都等于本轮 `raw` byte 8；B 的 byte 9 `01` 与 `charging=True` 一致；C 的 `00` 与不充电一致；D 不回显 C 的 98%；E-sleep 不把缓存 `0x1A` 写进 `Percent`。其它设备（Node 75、ZD-S / ZD-S32、英菲克 IN9）在 final 输出中持续出现，UI 条件仍严格限定多彩。

### E-unreadable 尝试

用户重新插回 2.4G 接收器并唤醒到在线后确认「E-unreadable 已就绪」。`final/E-unreadable-probe.txt` 在 1.5 秒内连续读到 5 条 `04 AA 00 AA ... FF` 链路帧，但查询仍立即返回 `04 00 00 1A ... 60 00`；`final/E-unreadable.txt` 也是 `online=True / 96% / error=` 为空。**结论：真机未构造出「有 FF 但本轮无 0x1A 数值」的状态，未伪造该状态。** 最终源码中 `linkUp && resp==null` 的在线不可读分支仍只有编译和源码断言支持。

### GUI / 托盘侧栏截图

`final/capture-screen.ps1` 成功截取 1707×1067 的 `final/panel.png`，`capture-panel-log.txt` 退出码 0；但截图内容是 Claude 桌面会话，不是 Voltide 面板。按项目 `run.cmd` 内存编译方式启动后，进程检查没有可见 Voltide 窗口句柄，也没有 `run-error.txt`；用户确认「后台没有」。`final/gui-screenshot-status.md` 明确记录 **NOT VERIFIED**：`panel.png` 仅作为启动失败时的桌面状态留档，不能当 UI 证据。面板、托盘/侧栏的视觉删卡与灰卡显示仍未截图验证。

### 最终门禁与差异

`final/assert-final.ps1` 对最终构建、四个源码条件、六态输出、E-unreadable「仍可读所以未构造」共 20 项断言，`TOTAL=20 PASS=20 FAIL=0 / ASSERT=PASS / EXIT=0`（`final/assert-final.txt`）。`final/verification-report.txt` 结论 `READY with unverified UI screenshot and E-unreadable state`：Build/Types/Tests/Security 均 PASS，Lint N/A，6/6 final `--test EXIT=0`，20/20 断言。

`final/git-status.txt`、`final/git-diff-stat.txt` 显示仍是四个允许源码文件、143+/106-；`final/git-diff-check-crlf.txt` 用一次性 `git -c core.whitespace=cr-at-eol diff --check` 为 `EXIT=0`；`final/git-diff-check-default.txt` 的默认 `git diff --check` 因新增 CRLF 行仍为 `EXIT=2`。没有改 `.gitattributes`、Git 配置或 `.git` 历史。`final/csharp5-grep.txt`、`final/security-grep.txt` 均为空。

## 必跑命令与关键输出

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
./Voltide-Test.exe --test
git status --short --branch
git diff --check
git diff --stat
```

最终源码定稿后的构建共有两次：`build-after-review.txt` 与 third-round `final/build-final.txt`，均为 159,744 bytes、`EXIT=0`。本报告的「最终验收」以 `final/` 下六态为准；`A-fixed` 等修复前输出仅作历史对照，不再承担最终验收。

`final/A.txt` 至 `final/E-disconnect.txt` 六份最终二进制输出均 `EXIT=0`，关键字段见「最终二进制复测」。另外 `final/E-unreadable.txt` 也是一次 `EXIT=0` 的构造尝试输出，但真机仍可读，不能当 E-unreadable 验收。

收尾检查（最终以 `final/git-*.txt` 为准）：

```text
git status --short --branch:
## fix/battery-accuracy
 M src/Providers/DeluxProvider.cs
 M src/UI/CardRenderer.cs
 M src/UI/MainForm.cs
 M src/UI/TrayApp.cs
?? docs/sessions/2026-11-05-delux-fix/
?? docs/sessions/2026-11-05-transport-charging-semantics/

git diff --numstat:
84 105 src/Providers/DeluxProvider.cs
15 1   src/UI/CardRenderer.cs
33 0   src/UI/MainForm.cs
11 0   src/UI/TrayApp.cs

git -c core.whitespace=cr-at-eol diff --check: EXIT=0
git diff --stat: 4 files changed, 143 insertions(+), 106 deletions(-)
```

默认 `git diff --check` 在本机把新增 CRLF 行报为 trailing whitespace、退出码 2；这是仓库未设置 `core.whitespace=cr-at-eol` 且源码原本 CRLF/LF 混合造成的格式门禁差异。用一次性 `git -c core.whitespace=cr-at-eol diff --check` 退出码 0。没有为通过默认检查而整文件换行，避免更大 diff；该 MEDIUM 审查意见如实登记。

## 门禁数字

- 构建：审查 HIGH 修复后 `build-after-review.txt` 与最终补验 `final/build-final.txt` 各 1/1 成功，均 159,744 bytes、退出码 0。
- 真机 `--test`：修复前有效 A/B/C/D/E-sleep/E-disconnect 6/6 `EXIT=0`（历史证据）；**最终二进制再次 6/6 `EXIT=0`**（`final/`）。另有 2 次无效 B、1 次 E-unreadable 构造尝试，均不计入六态验收。
- 状态断言：RED 13 项中 12 FAIL；修复前断言 16/16 PASS；最终二进制 `final/assert-final.ps1` 20/20 PASS。
- C# 5 / 安全 grep：禁用语法 `final/csharp5-grep.txt` 为空；硬编码凭据 `final/security-grep.txt` 为空。
- `verification-loop`：`final/verification-report.txt` 为 `READY with unverified UI screenshot and E-unreadable state`；Build/Types/Tests/Security 均 PASS，Lint N/A，DiffCheck 如实记录默认 CRLF EXIT=2 / cr-at-eol EXIT=0。
- 审查：code-reviewer 与 security-reviewer 都发现同一 HIGH（未决/在线不可读被误删卡），已修复；审查 MEDIUM 为默认 `diff --check` CRLF，已说明；两条 LOW 为既有 `RefreshNow` 空 catch / `HidNative` 枚举句柄边缘路径及证据含本机 HID/MAC，未在本轮范围修。
- 其它设备：六态输出反复列出 Node 75、ZD-S / ZD-S32、英菲克 IN9 等卡；UI 条件源码均含 `Brand == "Delux" && Model == "M700 Pro+"`，只读审查确认未误伤其它设备。
- 未提交、未 push、未合并 main；`.git` 历史与 remote 未改。

## 反证 / 变异测试

RED 断言记录在 `evidence/round2/red-assert.txt`：修复前 `TOTAL=13 PASS=1 FAIL=12 / ASSERT=FAIL / EXIT=1`，明确暴露禁用启发式仍存在、UI 条件缺失、六态输出缺失。修复后同一脚本 16/16 PASS。没有做源码级变异测试；B 的两次线未接通输出是物理状态反例，证明实现没有把 `5F 00` 伪装成 `charging=True`。

## 未验证项

1. E-unreadable 真机未构造；`final/E-unreadable-probe.txt` 与 `final/E-unreadable.txt` 证明设备仍每次返回 `0x1A` 数值。`linkUp && resp==null` 在线不可读分支只有编译和源码断言，无真机帧。
2. GUI 面板、托盘/侧栏的真实绘制/删卡截图未取得；`final/panel.png` 截到的是 Claude 桌面会话，`run.cmd` 后用户确认「后台没有」，`final/gui-screenshot-status.md` 标为 NOT VERIFIED。
3. D 保留 2.4G 接收器时出现 `2289` 在线有线 + `228A` 休眠双快照，`CollapseTransports` 最终一张卡的视觉效果未截图。
4. 有线模式深度休眠、USB-A ↔ 双 C 混用线两端分别换接，未单独实测。
5. 默认 `git diff --check` 因 CRLF 报 EXIT=2；一次性 `cr-at-eol` 检查通过，但未改仓库 Git 配置。

## 遗留

1. 下一轮需构造 E-unreadable 并补 GUI/侧栏截图，尤其验证面板与托盘删卡同步、休眠灰卡显示上次值、在线不可读显示 `--` 与连接方式；最终二进制六态已重跑，不再需要重复 A–E 六态作为首要遗留。
2. 默认 `git diff --check` 的 CRLF 门禁需要由用户决定是否统一仓库 `.gitattributes` / `core.whitespace`；本轮不改配置。
4. `docs/logs/2026-11-04-delux-protocol.md` 与 `docs/bugs/known-issues.md` 本轮未追加，下一轮可把第二轮链路帧与未验证项按允许范围补入。
5. 审查 LOW 的既有 `RefreshNow` 空 catch、`HidNative.Enumerate` 句柄边缘路径，以及证据文本中的本机 HID 路径/BLE MAC 脱敏，均属范围外。

## 建议下一轮 PROMPT 的重点

1. 下一轮聚焦：给出 E-unreadable 的物理构造步骤，并用可启动 GUI 的方式补面板 + 托盘/侧栏截图；六态 `--test` 已有最终二进制证据。
2. 明确由谁处理 CRLF 门禁：允许改 `.gitattributes` / Git 配置，还是继续用一次性 `core.whitespace=cr-at-eol` 记录。
3. 若要求「完成」而非「部分完成」，必须给出 E-unreadable 的物理构造步骤和 GUI 截图方案，以及未决状态的用户确认口径。

## 审查结果摘要

- `security-reviewer`：无 CRITICAL；1 HIGH（未决被误判断开，非安全漏洞）；无 MEDIUM；3 LOW（既有空 catch、枚举句柄边缘路径、证据脱敏）。HIGH 已修复。
- `code-reviewer`：无 CRITICAL；1 HIGH（同上的未决/在线不可读删卡）；1 MEDIUM（默认 `diff --check` CRLF 与报告写法不一致）；无 LOW。HIGH 已修复，MEDIUM 已在本报告如实记录。
- 第三轮只读差异审查：`final/diff-review.txt` 结论 `APPROVE — 补证非阻塞`，0 CRITICAL / 0 HIGH / 0 MEDIUM / 1 LOW。LOW 为 E-sleep/E-disconnect 与修复前文本相同、缺 exe 哈希与逐态日志；已补 `final/binary-hashes.txt`（最终 GUI/Test SHA256）和 `final/log-order.txt`（构建早于六态输出），不构成复用旧输出。
- 两个代理均确认：四个源码改动条件限定多彩，其它 provider/设备未被改写；C# 5 编译、HID 会话释放、缓存值未写入 `Percent`、`--test` 格式未改。
