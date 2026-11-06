# REPORT · 2026-11-06 · 狼蛛 AULA F87 Pro 真机状态验收与最小修复

## 结论

**完成（无产品源码修复）**：用户逐态确认硬件后，修复前与同一最终二进制复测的 A–F 六个可构造状态全部通过。当前 `src/Providers/AulaProvider.cs` 已经满足 PROMPT 的目标语义，没有可复现的产品缺陷；为避免猜测协议或扩大范围，本轮**未改产品源码、未改 UI、未改启动/构建脚本**。

仅同步了三份允许的文档，并在 `evidence/` 新建断言脚本、只读 `0x4A` 探针和全部前后证据。加固后的断言对 12 份有效状态证据全部 PASS，并能抓住误构造、非空 `error`、`EXIT=1`、raw/百分比不一致等变异。

**未做 GUI 截图，按用户裁决由用户实际测试；后端字段与原始帧是唯一验收证据。**

## 根因（为什么无需修产品代码）

上一轮文档 KI-14 记录了「检测到 `258A:010C` 就提前返回有线读数，可能不查 `0x4A`」的风险。本轮真机区分了两种硬件状态：

1. 物理开关仍在 **2.4G** 档并插线时，Windows 只枚举 `3554:FA09` 接收器，不枚举 `258A:010C`；`0x4A` 回复 `frame[6]=0x10`，产品继续从无线读本轮 `100%` 并标充电。状态 B 符合裁决。
2. 开关切到 **有线** 档时，`258A:010C` 才出现。纯有线 D 或双接口 E 下，独立探针向接收器 `FF02/0002` 通道发已验证的 `13 4A` 查询，修复前/后各 3 次均 `timeout`；因此有线卡不显示百分比、不回显旧值是正确的产品退化，不是 `Read()` 漏读。

物理开关为「蓝牙—2.4G—有线」；有线档不插线时相当于关机（用户本轮补充）。

## A–F 逐状态证据

每态均由用户先确认硬件，再执行同一个 `./Voltide-Test.exe --test`；修复前使用基线二进制，最终使用 `build-final.txt` 对应的重建二进制。完整字段见对应 evidence 文件。

| 状态 | 用户动作 / 构造 | 修复前命令 → 关键字段 → 原始帧 | 最终命令 → 关键字段 → 原始帧 | 判定 |
| --- | --- | --- | --- | --- |
| A | 2.4G 在线、未插线 | `00-baseline-test.txt`：`100% / charging=false / chgKnown=true / detail=2.4G · 档位 / error 空`；`13 4A 01 00 02 64 01 ... C5` | `final-A.txt`：同字段与本轮帧 | PASS（`review-before-A.txt`、`review-final-A.txt`） |
| B | 2.4G 档 + 插线，键盘提示充电中 | `before-B.txt`：`100% / charging=true / chgKnown=true / detail=2.4G · 档位 / error 空`；`13 4A 01 00 02 64 10 ... D4` | `final-B.txt`：同字段与本轮帧 | PASS（`review-before-B.txt`、`review-final-B.txt`） |
| C | 拔线回 2.4G | `before-C.txt`：`100% / charging=false / detail=2.4G · 档位 / error 空`；`frame[6]=0x01` | `final-C.txt`：同字段与本轮帧 | PASS（`review-before-C.txt`、`review-final-C.txt`） |
| D | 有线档 + 数据线，接收器拔掉 | 初次 `before-D.txt` 因用户后来说明「忘了拔接收器」而无效；`before-D-retry.txt`：`258A:010C / percent=null / charging=true / chgKnown=false / detail=USB 有线 · 仅充电状态 / raw 空 / error=有线模式不提供电量` | `final-D.txt`：同字段与有线 HID 路径 | PASS（`review-before-D.txt`、`review-final-D.txt`）；`review-invalid-D.txt` 正确判 FAIL |
| E | 有线档 + 数据线 + 接收器同时枚举 | `before-E.txt`：一张 AULA 卡、无 MCHOSE 幽灵卡、`percent=null / charging=true / USB 有线`；`wired-switch-pnp.txt` 同时列出 `258A:010C` 与 `3554:FA09`；`before-E-probe.txt` 三次 `13 4A ... 5E` 查询均 timeout | `final-E.txt` 同字段；`final-E-probe.txt` 三次 timeout | PASS（`review-before-E.txt`、`review-final-E.txt`） |
| F | 数据线拔掉 + 接收器拔掉，HID 消失 | 初次 `before-F.txt` 接收器仍插，AULA 灰色卡保留（`online=false / sleeping=true / error=设备休眠`），严格 F 未构造；用户裁决拔接收器后 `before-F-retry.txt`：`devices: 3`，无 AULA/MCHOSE 卡 | `final-F.txt`：`devices: 3`，ZD-S-C3 / Node 75 LP-1 / Delux M700 Pro+ 仍在 | PASS（`review-before-F.txt`、`review-final-F.txt`）；`review-invalid-F.txt` 正确判 FAIL |

E 态只有一张物理设备卡：`DeviceManager` 的 `claimed` 按 HID path 去重，AULA 先占用接收器路径，后续 `MchoseProvider` 对同路径的候选被丢弃；REPORT 未改任何 `DeviceManager` 或 UI 合并逻辑。

## 改动清单

| 文件 | 改了什么 | 行数变化 |
| --- | --- | --- |
| `README.md` | 把旧「有线不显示卡片」改为实测「纯有线仍显示一张卡，但不显示百分比，仅标注有线连接与充电状态」 | +1 / -1 |
| `docs/logs/2026-11-04-aula-protocol.md` | 追加 2026-11-06 A–F 六态真机帧、B 的 PnP 结论、E 的 3/3 `0x4A` timeout 与物理开关说明 | +24 / 0 |
| `docs/bugs/known-issues.md` | 仅补 KI-11 / KI-13 / KI-14 的本轮验证范围和证据路径；通用 `258A:010C` 误标风险仍保持 open | +22 / -2 |
| `docs/sessions/2026-11-06-aula-fix/REPORT.md` | 新建本报告 | 新增 |
| `docs/sessions/2026-11-06-aula-fix/evidence/` | 新建前后 `--test` 输出、断言、只读探针、变异证据、PnP 清单、构建与 Git 门禁输出 | 新增，未提交 |

`src/Providers/AulaProvider.cs`、`src/UI/`、`src/Core/DeviceManager.cs`、`build.ps1`、`run.ps1`、`run.cmd`、`PROMPT.md` 均未修改。`PROMPT.md` 保持只读。

## 证据与必跑命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
./Voltide-Test.exe --test
git status --short --branch
git diff --check
git -c core.whitespace=cr-at-eol diff --check
git diff --stat
```

关键输出：

```text
# 00-baseline-build.txt / build-final.txt / verification-loop 再次构建
GUI  -> D:\claudework\Voltide\Voltide.exe  (159,744 bytes)
Test -> D:\claudework\Voltide\Voltide-Test.exe  (159,744 bytes)
EXIT=0

# final-A.txt ... final-F.txt
EXIT=0  （六态各一次）
devices: 4 / 4 / 4 / 4 / 4 / 3

# 加固后断言：review-before-*.txt 与 review-final-*.txt
PASS A / PASS B / PASS C / PASS D / PASS E / PASS F  （前后各六份，共 12 份）

# git-gates.txt
STATUS_EXIT=0
README.md:150: trailing whitespace.
DIFF_CHECK_EXIT=2
CR_AT_EOL_EXIT=0
README.md                             |  2 +-
docs/bugs/known-issues.md             | 22 ++++++++++++++++++++--
docs/logs/2026-11-04-aula-protocol.md | 24 ++++++++++++++++++++++++
3 files changed, 45 insertions(+), 3 deletions(-)
DIFF_STAT_EXIT=0

# verification-loop 静态检查
CSHARP5_GREP=PASS
SECURITY_GREP=PASS
EVIDENCE_SECURITY=PASS
```

`before-D-pnp.txt` 为 0 字节：对应只读 PnP 命令被用户取消，未执行、未产出证据；保留文件但不纳入结论。`run-error.txt` 是会话开始前已存在的未跟踪产物，本轮未创建、未读取内容、未移动或删除；`git-gates.txt` 如实登记其存在。

## 门禁数字

- 构建：基线 1 次、最终 1 次、验证循环 1 次，均 `EXIT=0`；GUI/Test 各 `159,744 bytes`。
- `--test`：修复前有效状态 6 次 + 误构造 2 次；最终状态 6 次；有效输出均 `EXIT=0`。
- 状态断言：加固前有效态通过，脚本解析 bug 的 `red-A.txt` 已保留并用 `red-A-corrected.txt` 纠正；加固后 12/12 有效前后证据 PASS，2/2 误构造证据 FAIL，3/3 变异证据 FAIL。
- C# 5 禁用语法 grep：0 命中；安全 grep（源码 + evidence 脚本）：0 命中。
- Git：`status=0`；默认 `diff --check=2`（1 条既有 CRLF 行尾警告）；`cr-at-eol diff --check=0`；`diff --stat=0`。
- 审查：code-reviewer 初始 1 HIGH / 2 MEDIUM / 1 LOW / 0 CRITICAL；HIGH 已修复并复跑验证。security-reviewer 0 CRITICAL / 0 HIGH / 0 MEDIUM / 4 LOW。

## 反证 / 变异测试

- 旧 `before-D.txt`（接收器未拔）被加固断言判 FAIL：`vid/pid` 仍是 `3554:FA09`、路径仍是接收器，见 `review-invalid-D.txt`。
- 旧 `before-F.txt`（接收器仍插）被判 FAIL：AULA 卡未消失，见 `review-invalid-F.txt`。
- 人工篡改 `final-A.txt`：注入非空 `error`、`EXIT=1`、把 `frame[5]` 从 `0x64` 改成 `0x32`，三种变体均被断言判 FAIL，见 `review-mutation-summary.txt`。

这证明断言不是只会对正确文件变绿；同时未修改任何产品测试输出格式，未隐藏 `error`/`raw`。

## 验证与审查结果

- `tdd-workflow`：按要求先写失败断言，再真机逐态验收；该技能的 checkpoint commit 与 PROMPT「不提交」冲突，故以 PROMPT 为准，未提交。
- `verification-loop`：构建、C# 5 兼容、真机测试、安全 grep、diff review 均执行；项目无 npm/Jest/Bun/覆盖率工具，故不适用「80% 覆盖率」模板，未伪造覆盖率。
- `code-reviewer` 初始 HIGH：断言脚本可能假阳性。已只改 `evidence/assert_aula_state.py`，补齐 `EXIT=0`、`error`、`chgKnown`、vid/pid/path、raw 校验和、`frame[5]`/`frame[6]` 与字段一致性、E 态字段、F 态其它设备集合；旧断言结果未覆盖，另存 `review-*.txt`。
- `security-reviewer`：无阻断问题；确认探针只发已验证 `0x4A`、不过问 `258A:010C` 或有线 Feature、无网络/凭据/第三方依赖、C# 5 兼容、未进入产品构建。
- 代码审查 MEDIUM「`run-error.txt` 在允许清单外」：该文件是既有未跟踪产物，本轮不删除/移动（PROMPT 要求删除移动先列清单确认），仅登记；不纳入本轮改动。
- 代码审查 LOW「探针未用 `FF04` 指纹锁定 AULA」：本轮 `final-E.txt` 与 `final-E-probe.txt` 的 HID path 完全一致，已排除误选；后续复用前可加路径断言。
- 安全审查 LOW：探针 exe 哈希可由安全审查报告复核；证据中的本机 HID 实例路径若对外公开应脱敏；探针会发满 3 次 `0x4A`（与产品「收到即停」不同但不影响安全）；README CRLF 警告已记录。

## 未验证项

- 未做 GUI / 托盘截图，界面表现由用户按裁决自行实测；本轮只以 `--test` 后端字段和原始帧验收。
- `0x4A frame[5]` 在本轮 A/B/C 仍只见 `0x64`（100）；是否降到 75/50/25 未长期放电验证，保留 `2.4G · 档位` 与 KI-13。
- KI-11 的「MCHOSE 接收器是否也暴露 `FF04`」未用另一台 MCHOSE 接收器验证；本轮只证明 AULA 双接口下无重复卡。
- KI-14 的「任意 `258A:010C` 通用键盘可能误标 AULA」仍未解决；本轮未加设备识别过滤。
- 蓝牙档不在 PROMPT A–F 范围，未测。

## 遗留

- 工作区仍有本轮未跟踪的 `docs/sessions/2026-11-06-aula-fix/` 与会话前已有的 `run-error.txt`；未提交、未 push、未合并 main。
- 默认 `git diff --check` 的 CRLF 警告按 PROMPT 保留，不改 `.gitattributes` 或 Git 配置。
- `evidence/aula-probe.exe` 是本地诊断产物，被 `*.exe` 忽略，不进入产品构建或分发。

## 建议下一轮 PROMPT 的重点

1. 若用户要改「接收器仍插但键盘不应答」的灰色卡语义，单独裁决是否让 AULA 卡消失；本轮未改全局灰色状态规则。
2. 若需要解决 KI-14，用另一台 `258A:010C` 设备或厂商识别接口做真机证据，再决定过滤条件；不要凭通用产品名猜。
3. 长时间放电记录 `0x4A frame[5]` 是否出现 100 以外数值，再决定「档位」文案是否需要调整。
