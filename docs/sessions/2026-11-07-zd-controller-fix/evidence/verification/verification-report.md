# VERIFICATION REPORT · 2026-11-07 · ZD 发现/认领/去重改动

> 范围：仅验证本会话已落地的 3 个源码文件改动；不改源码、不做 round2 独立探针、不运行官方程序。后台代码/安全审查结果另附，不在本文件预先断言。

```text
VERIFICATION REPORT
==================

Build:     PASS  (build-final.txt BUILD_EXIT=0)
Types:     PASS  (C# 5 禁用语法扫描 0 命中；项目无独立 tsc/pyright)
Lint:      PASS  (项目无 linter；git diff --check / cr-at-eol 均 EXIT=0)
Tests:     PARTIAL / NOT READY
           修复前断言按预期 RED：01-before-A.txt FAIL，EXIT=1
           当前最终二进制 current-test.txt：EXIT=0，唯一 ZD 卡、无两张废卡、其它卡保留；
           但 strict A 断言 FAIL target is not online，EXIT=1
Security:  PASS  (安全 grep 0 命中；安全代理审查待附)
Diff:      3 files changed, 150 insertions(+), 14 deletions(-)
Overall:   NOT READY for PR / 功能验收未通过
```

## 已跑命令与实际输出

| 门禁 | 证据 | 命令 / 关键输出 | 结果 |
|---|---|---|---|
| 构建 | `build-final.txt` | `powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1`；`GUI/Test -> 160,768 bytes`；`BUILD_EXIT=0` | PASS |
| C# 5 | `csharp5-scan.txt` | 三个改动文件扫描 `$"..."` / `?.` / `?[]` / `nameof` / 表达式体 / `using static` / `out var`；每文件 0 命中；`SCAN_EXIT=0` | PASS |
| Git status | `git-status.txt` | `## fix/battery-accuracy`；3 个预期源码文件 `M`；`STATUS_EXIT=0` | PASS |
| Git diff check | `git-diff-check.txt` | 无空白错误；`DIFF_CHECK_EXIT=0` | PASS |
| Git diff check（CRLF） | `git-diff-check-cr-at-eol.txt` | `CR_AT_EOL_EXIT=0` | PASS |
| Git diff stat | `git-diff-stat.txt` | `3 files changed, 150 insertions(+), 14 deletions(-)`；`DIFF_STAT_EXIT=0` | PASS |
| RED 断言 | `assert-existing-evidence.txt` | `01-before-A.txt`: `FAIL expected exactly one 致动超级传奇S, got 0` / `ASSERT_EXIT=1` | PASS（正确捕获故障） |
| final-A 断言 | `assert-existing-evidence.txt` | `final-A.txt`: `FAIL target is not online` / `ASSERT_EXIT=1` | FAIL（无本轮帧） |
| 当前二进制复测 | `current-test.txt` / `current-assert.txt` | `--test EXIT=0`；`devices: 4`；唯一 `致动超级传奇S`；`path=@xinput:0`；`online=False` / `sleeping=True` / `percent=null` / `raw` 空 / `error=未收到电量回复（手柄可能已休眠）`；`FAIL target is not online` | 去重 PASS / 读数 FAIL |
| 安全 grep | `security-grep.txt` | `password|api_key|secret|token|http(s)://|Console.Write|Debug.Write` 在三个改动文件 0 命中；`SECURITY_GREP_EXIT=0` | PASS |
| Diff review | `source-diff.txt` | `git diff --` 三个允许文件；`DIFF_EXIT=0`；改动范围与注册顺序/身份判断/标准 BLE 排除一致 | PASS（范围） |

## 已验证的结论

- 当前源码可编译为 GUI/Test 两个 exe，退出码 0，无 C# 6+ 禁用语法。
- 修复前 RED 与修复后去重形成可复核差异：`01-before-A.txt` 无致动卡；`current-test.txt` 只剩一张 `致动超级传奇S`（`@xinput:0`），`ZD-S-C3` 与 `Xbox 手柄` 废卡消失。
- AULA / Node 75 / Delux 三张其它设备卡仍存在，未观察到被 ZD 排除逻辑误删。
- 当前工作树只改 PROMPT 允许的 3 个源码文件；`run-error.txt` 与会话目录是未跟踪文件，未提交/push/合并。

## 未通过 / 未验证

- 当前最终二进制仍没有本轮 `04 87 <percent> <sn>` 帧，`percent=null`、`error=未收到电量回复`，strict A 断言 FAIL；因此不能宣称「真实百分比读取有效」。
- B 有线、C 拔线回蓝牙未由用户逐态确认，未跑 `final-B.txt` / `final-C.txt`。
- 经典 Xbox 输入 / 游戏 / Home 在本轮改动后是否保持正常，未现场验证。
- 覆盖率：项目无测试框架/覆盖率工具；本轮用 `--test` 输出断言作为硬件集成证据，无法给出 80% 覆盖率数字。
- round2 独立 FF00/FF01/FF02 探针尚未启动：按 `PROMPT-round2.md` 停止条件，需用户重新确认 A 态。
- 代码/安全审查代理仍在后台运行，结论未纳入本报告的 PASS/FAIL 判定。

## Issues to Fix / 继续条件

1. 按 round2 补充 PROMPT，由用户重新确认 A 态后跑独立探针，定位「订阅成功但无通知」或写入方式差异；不得把旧值/缓存当本轮读数。
2. 探针若取得 `04 87`，另写第三轮修复 PROMPT；本轮暂停改产品源码。
3. 只有在 A/B/C 三态均有本轮证据且 strict 断言 PASS 后，才可把整体功能标为 READY。
