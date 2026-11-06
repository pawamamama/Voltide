# REPORT · 2026-11-05 · 多彩 M700 Pro+ 状态语义（部分完成 / 阻塞）

## 结论

**阻塞：等待用户裁决。** 本轮按 PROMPT 完成了 A–D 真机复现和 E 的技术证据采集，但用户最新提出的灰色/断开产品口径与现有 PROMPT、DECISION 冲突且尚未定案，执行会话不能自行裁决。**未修改任何源码，未进行修复后复测，不宣称修复完成。**

已核对的当前实现基线：A、B、C 的本轮 `--test` 输出符合 PROMPT 表中的字段语义；D 的 `--test` 字段符合，但只读 `code-reviewer` 指出 `CardRenderer` 仍可能用 UI 缓存画灰色旧百分比，因此不能仅凭 `percent=null` 宣称卡片不回显旧值。E 的灰色卡片是否显示旧百分比、休眠与断开是否区分、读不到是否删除卡片属于产品口径，用户明确表示「这个我无法确定怎么算的」，触发 PROMPT 的停止条件；第二轮 PROMPT 已裁决口径，相关实现与复测留给第二轮。

## 根因（现状分析，不是已完成修复）

1. 当前 `src/Providers/DeluxProvider.cs` 仍有 `BatteryWindowMs=900`、`StaleAfterMs=180000`、`SystemIdleLimitMs=180000` 等时间/系统空闲启发式；PROMPT 明确要求按 E 的「不量化灰色状态」重新判断并不得保留只为好看。因 E 口径未裁决，本轮未擅自删除或替换这些逻辑。
2. `src/UI/CardRenderer.cs:574`–`577` 在 `Percent` 为空时读取 UI 的 `lastPct` 显示灰色旧百分比；`src/UI/MainForm.cs:399`–`410` 在无新百分比时保留动画的 `Target`。这与 PROMPT 验收第 5 条「E 中灰色卡片不把旧百分比当实时值显示」如何解释有关：它显示为灰色而非实时色，但用户最新提出了「灰色显示上次数值明确表示休眠中」，与「不显示旧值 / 读不到删卡」等多个候选，尚无裁决。
3. B 状态下 `320F:2289` 有线 HID 通道并未枚举；插线已通过无线通道的充电字节 `01`/`02` 体现。是否需要把「USB-A 与双 C 混用线两端」显式纳入供电识别，属于用户现场提出但 PROMPT 未写明的范围，未自行新增线材协议或产品规则。
4. 2.4G 深度休眠时接收器仍枚举且回放缓存 `0x1A`；链路帧 `04 AA 00 AA ... 00` 是技术上的本轮链路断开证据。拔掉接收器时 HID 通道消失，是另一种可观察事实。产品上是否把两者显示成不同状态，当前 PROMPT 与用户最新说法冲突。

## 改动清单

| 文件 | 改了什么 | 行数变化 |
|---|---|---|
| `docs/sessions/2026-11-05-delux-fix/REPORT.md` | 新建本报告 | 新增 |
| `docs/sessions/2026-11-05-delux-fix/evidence/*` | 新建本轮命令输出、原始帧、只读探针脚本与断言 | 新增 |
| `src/Providers/DeluxProvider.cs` | **未改** | 0 |
| `docs/logs/2026-11-04-delux-protocol.md` | **未改** | 0 |
| `docs/bugs/known-issues.md` | **未改** | 0 |
| `src/UI/CardRenderer.cs` / `src/UI/TrayApp.cs` / `src/UI/MainForm.cs` | **未改** | 0 |

没有提交、push 或合并 main。

## 逐状态证据

所有输出均在共享工作目录 `D:\claudework\Voltide` 下采集，运行的是该目录的 `Voltide-Test.exe`；用户依次确认了 A、B、C、D 状态，并在 E 期间说明设备使用多彩驱动设置的深度休眠模式。

### A：2.4G 无线、未插线

用户动作：鼠标切到 2.4G 无线在线、未插 USB 线，确认「A 已就绪」。

命令：`./Voltide-Test.exe --test > docs/sessions/2026-11-05-delux-fix/evidence/A-baseline.txt 2>&1`，另跑 `assert-test-output.ps1` 和 `probe-delux-liveness.ps1`。

关键输出（`evidence/A-baseline.txt`）：

```text
devices: 4
name    : Delux M700 Pro+
vid/pid : 320F:228A
online  : True
sleeping: False
percent : 92%
charging: False
chgKnown: True
detail  : 2.4G
raw     : 04 00 00 1A 00 00 00 00 5C 00 00 ...
error   :
EXIT=0
```

`raw` byte 8 为 `5C` = 92，与 `percent` 一致。字段断言 8/8 PASS、退出码 0（`evidence/A-assertion.txt`）。只读时序探针在 49 ms 记录同一条本轮 `0x1A`，后续 5.5 秒没有第二条帧或链路帧（`evidence/A-liveness-probe.txt`）。结论：A 字段语义符合 PROMPT；不能把「第二条回复」写成在线必需条件。

### B：2.4G 无线、同时插线

用户动作：保持 2.4G，插入 USB-A ↔ 双 C 混用线；用户补充「两个都要正常读取但是我觉得都是usb 应该行」。

关键输出（`evidence/B-baseline.txt`）：

```text
name    : Delux M700 Pro+
vid/pid : 320F:228A
online  : True
sleeping: False
percent : 97%
charging: True
chgKnown: True
detail  : 2.4G
raw     : 04 00 00 1A 00 00 00 00 61 01 00 ...
error   :
EXIT=0
```

byte 8 `61` = 97，byte 9 `01` = 充电；仍从 2.4G 数据通道读取。双通道探针 `evidence/B-channels.txt`：`channel_count=1`，只有 `320F:228A`；另记录一条 `64 02` 的充满帧。结论：B 字段语义符合 PROMPT；当前线材未在 Windows 额外枚举 `320F:2289` 有线 HID。USB-A ↔ 双 C 两端兼容性只作为现场事实，未写成协议常量。

### C：从 B 拔掉有线

用户动作：拔掉 USB 线，保持 2.4G 在线，确认「C 已就绪」。

关键输出（`evidence/C-baseline.txt`）：

```text
name    : Delux M700 Pro+
vid/pid : 320F:228A
online  : True
sleeping: False
percent : 98%
charging: False
chgKnown: True
detail  : 2.4G
raw     : 04 00 00 1A 00 00 00 00 62 00 00 ...
error   :
EXIT=0
```

byte 8 `62` = 98，byte 9 `00` = 不充电，没有回显 B 的充电状态。结论：C 字段语义符合 PROMPT。

### D：失去无线、只剩纯有线

用户动作：插回 USB 线并切到纯有线，确认「D 已就绪」。

关键输出（`evidence/D-baseline.txt`）：

```text
name    : Delux M700 Pro+
vid/pid : 320F:2289
online  : True
sleeping: False
percent : null
charging: True
chgKnown: False
detail  : USB 有线 · 充电中
raw     : 04 00 00 1A 00 00 00 00 63 01 00 ...
error   : 有线模式读不到电量
EXIT=0
```

双通道探针 `evidence/D-channels.txt`：`channel_count=1`，只有 `320F:2289`，原始帧同为 `63 01`。`raw 63 01` 对应既有伪值，`percent=null` 证明 provider 没有把 C 的 98% 写进本轮读数。但只读 `code-reviewer` 指出 `src/UI/CardRenderer.cs:574`–`577` 仍可能把 UI 的 `lastPct` 画成灰色旧值，而第一轮没有 GUI 截图/绘制断言，所以这里只能判「字段语义符合、UI 不回显旧值未验证」。该 HIGH 发现交由第二轮按新裁决最小修复并实测。

### E：灰色 / 深度休眠 / 断开

用户说明：设备只有开/关，关闭插线即纯有线，开启即 2.4G，没有蓝牙；「使用的深度休眠模式」「多彩驱动」；并提出「三分中就休眠了」「一动肯定从休眠模式到正常模式」。3 分钟是驱动侧观察等待，不是本轮写入 Voltide 的判定阈值。

在线基线 `evidence/E-online-baseline.txt`：`95%`，`raw ... 5F 00`，`online=True`。在线通道探针 `evidence/E-online-channels.txt` 抓到 `04 AA 00 AA ... FF` 链路帧和 `5F 00` 电量帧。

200 秒过渡探针 `evidence/E-sleep-transition.txt` 汇总：

```text
summary_battery_count=5
summary_link_up_count=115
summary_link_down_count=568
summary_first_link_down_ms=33170
summary_last_link_up_ms=32828
summary_last_frame_ms=199484
elapsed_ms=200016
EXIT=0
```

链路帧 byte 8 从 `FF` 变为 `00`，首个 `00` 在 33.17 秒；之后持续出现 `00` 帧，缓存电量帧仍为 `5F 00`。休眠后的 `--test`（`evidence/E-sleep-baseline.txt`）：

```text
name    : Delux M700 Pro+
vid/pid : 320F:228A
online  : False
sleeping: True
percent : null
charging: False
chgKnown: True
detail  : 2.4G
raw     : 04 00 00 1A 00 00 00 00 5F 00 00 ...
error   : 设备休眠
EXIT=0
```

休眠后通道探针 `evidence/E-sleep-channels.txt` 仍枚举 `320F:228A`，收到缓存 `5F 00` 和多条链路位 `00` 帧。

技术结论：2.4G 深度休眠时接收器仍枚举、有链路位 `00`；拔掉接收器时 HID 通道按现有枚举逻辑应消失，这是**推断**，第一轮未做拔接收器实测，不能写成已观察事实。产品上是否区分、灰卡是否显示旧百分比、读不到是否删卡，用户最新说法与 PROMPT/DECISION 冲突且尚未裁决，因此本轮没有写实现，也没有宣布 E 验收通过。

## 必跑命令与关键输出

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
./Voltide-Test.exe --test
git status --short --branch
git diff --check
git diff --stat
```

基线构建输出（`build.ps1`，未改源码前）：

```text
Compiling GUI (34 files)...
Compiling console test build...
GUI  -> D:\claudework\Voltide\Voltide.exe  (159,232 bytes)
Test -> D:\claudework\Voltide\Voltide-Test.exe  (159,232 bytes)
EXIT=0
```

首次使用反斜杠 `-File .\build.ps1` 被 Git Bash 路径转换误写成 `.build.ps1`，已用正斜杠重跑成功；失败记录不构成源码失败。

`--test` 在 A、B、C、D、E 在线基线、E 休眠后各跑一次，六次均 `EXIT=0`；完整输出分别在对应 `evidence/*.txt`。E 尚缺「裁决后修复版」复测，不能把基线输出当成修复验证。

收尾检查（`evidence/final-status.txt`、`final-diff-check.txt`、`final-diff-stat.txt`）：

```text
git status --short --branch:
## fix/battery-accuracy
?? docs/sessions/2026-11-05-delux-fix/
?? docs/sessions/2026-11-05-transport-charging-semantics/

git diff --check: EXIT=0
git diff --stat: EXIT=0（无已跟踪源码改动）
```

## 门禁数字

- 构建：基线 `build.ps1` 1/1 成功，退出码 0；修复后构建 **未跑**（无源码改动）。
- 真机 `--test`：A/B/C/D/E 在线/E 休眠共 6 次，退出码均 0；A 字段断言 8/8 PASS。
- 原始帧一致性：A `5C`=92、B `61`=97、C `62`=98、D 伪值 `63`=99（按既有证据不显示）、E 在线/休眠缓存 `5F`=95（休眠时不显示）。
- 静态检查：`git diff --check` 退出码 0；`git diff --stat` 无已跟踪文件改动。
- 代码审查：`code-reviewer` 在第一轮仅用于只读审查，结果未在第一轮收尾前返回；`security-reviewer` 返回无 CRITICAL/HIGH/MEDIUM，三条 LOW 见下。本轮没有代码改动，且 E 产品口径阻塞导致任务未进入修复与最终审查阶段；VERIFICATION LOOP 只完成基线核验，结论 `NOT READY`，详见 `evidence/verification-report.txt`。

### security-reviewer 结果

无 CRITICAL/HIGH/MEDIUM。三条 LOW：

1. `probe-delux-liveness.ps1` / `probe-delux-sleep-transition.ps1` 构造 `HidSession` 后未立即进入 `try`，异常可能绕过 `Dispose()`；
2. `probe-delux-channels.ps1` / `probe-delux-sleep-transition.ps1` 的 `catch` 只写 `error=`，可能仍以 `EXIT=0` 结束；
3. 证据文本包含本机 HID 实例路径，公开前宜脱敏。

已按第 1、2 条最小修正三个 `evidence/` 探针（不覆盖已有真机输出），`verify-probe-syntax.ps1` 语法解析 3/3 PASS，输出见 `evidence/verification-probe-syntax.txt`。第 3 条只作为发布前提醒，本轮证据不对外发布。### code-reviewer 结果

只读审查返回 `WARNING`：0 CRITICAL / 1 HIGH / 2 MEDIUM / 1 LOW。HIGH 为「仅凭 `percent=null` 不能证明 UI 不回显旧百分比」，已按上方更正 D 的结论，并交由第二轮按用户新裁决最小修复 UI 且补证据。两条 MEDIUM 分别为「拔接收器通道消失属于推断，不能写成实测」（已更正）和「探针 `catch` 可能仍以 `EXIT=0` 结束」（已修正三个 `evidence/` 探针并通过语法解析）。LOW 为验证证据登记时间不齐；本段补齐 `security-reviewer` 结果后不再声称审查未执行。本轮结论仍是「源码未改、修复未完成」，verification-loop 结论为 `NOT READY`。

## 反证 / 变异测试

未做。没有实现变更可供变异；`assert-test-output.ps1` 首次运行因 PowerShell 保留变量 `$Error` 失败并输出 `EXIT=1`，改成 `$errorText` 后重跑 8/8 PASS，证明断言脚本确实执行了字段检查，而非空文件通过。该脚本只解析 A 输出，不是 provider 单元测试。

## 未验证项

1. E 的产品口径：灰卡显示旧百分比还是 `--`；休眠与真实断开是否以两种 UI 区分；读不到是否删除卡片；用户明确表示尚无法确定。
2. 有线模式 `320F:2289` 进入多彩驱动深度休眠后，链路帧与 HID 枚举是否仍存在；本轮只实测 2.4G 深度休眠。
3. B 状态 USB-A ↔ 双 C 混用线两端分别接入时的 HID 枚举与充电字节；本轮记录的是用户现场使用的混用线，未逐个换线材两端实测。
4. 修改后 A–E 五态回归、GUI 卡片实际绘制、托盘文案、其它设备不受影响的证据；均未产生，因为没有修改源码。
5. `verification-loop` 六阶段、只读 `code-reviewer` 与 `security-reviewer` 审查；均未执行，不能把基线编译与 `--test` 冒充完整验证。

## 遗留

1. 用户最新产品候选需由决策会话写入下一轮自包含 PROMPT：能区分尽量区分；卡片没了算断开；2.4G/有线拔掉就是断开；读不到数值是否也算断开；灰色显示上次数值是否明确表示休眠中；读不到是删除卡片还是用另一种灰色卡区分休眠与断开。
2. 下一轮需明确是否允许最小修改 `src/UI/CardRenderer.cs` / `MainForm.cs` / `TrayApp.cs`，以及如何证明其它设备语义不变。
3. 下一轮需明确是否删除 `DeluxProvider` 的 3 分钟/系统空闲启发式，以及用本轮已验证的 `FF`/`00` 链路帧还是 HID 枚举作为灰色证据；不能由执行会话自行决定。
4. 若决定支持线材两端兼容，需明确是否列入验收硬件状态并给出实测步骤。

## 建议下一轮 PROMPT 的重点

1. 先裁决 E 的唯一产品口径：休眠、真实断开、读不到数值、灰卡旧值分别对应什么 UI；删除或替换与 PROMPT 冲突的旧条目。
2. 明确允许改的文件、是否需要最小 UI 改动、其它设备不受影响的验收方式，以及 A–E 是否需重新逐个实测。
3. 指定修复后必须跑的完整门禁、审查代理和 REPORT 验收表，避免把基线输出误当修复证据。

## 阻塞记录

停止前已完成的命令、输出与部分结论均保存在本报告及 `evidence/`。没有自行补写「修复完成」、没有提交/push/合并 main、没有改动 PROMPT/DECISION、没有改其它 provider 或 UI。
