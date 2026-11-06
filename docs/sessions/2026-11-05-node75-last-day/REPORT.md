# REPORT · 2026-11-05 · Node 75 换货前真机验收与证据留存

> **完成（本轮范围内）：本轮只做报告与核验收尾，不再碰硬件；未改源码、未重编译；旧分段与新分段不做跨二进制逐帧差分。** 旧分段 N-A 至 N-E 保留；新基线 `9c1fe05e…` 的 N-D-rebaseline、N-E-rebaseline、N-F-rebaseline-retry、N-G-rebaseline-full 已完成。N-G-full 中 Node 75 HID 卡消失、BLE 卡以 `Sleeping` 保留且缓存不展示，整机断开成立。N-F 第一次拔错设备的尝试与 N-G 部分尝试均保留，不覆盖。

## 结论

- 已完成：读取 `PROMPT.md`、工作流 §三/§四、前序只读逆向 REPORT / DECISION、KI-01/02/07/08/09 与 2026-11-04 NuPhy 真机日志；一次编译通过；四条 Git 门禁已如实留存；只读探针与逐态采集脚本已写入本轮 `evidence/probes/`。旧分段 N-A 至 N-E、新分段 N-D-rebaseline 至 N-G-rebaseline-full 的全部证据均已采集并纳入自动核验；本轮范围内完成，不再碰硬件。
- N-A 本轮结论（旧二进制 `cb29545a…`）：BLE `Node 75 LP-1` 在线且本轮实时读到 `2A19=64`（100%），GATT 六个标准服务与历史 KI-09 一致；当前没有可打开的 `19F5` HID 配置口，控制台只有一张 Node 75 BLE 卡，未出现 HID+BLE 双卡。插线即充电属于用户已裁决的产品口径，本态未插线、协议字段 `Charging=False / ChargingKnown=False`，不把它写成实测充电位。
- N-B 本轮结论（新二进制 `1239180982…`）：用户确认「蓝牙在线 + 插线」后，多彩会话明确冻结；14:25:01Z 本地复核 SHA-256 / mtime / size 与对方回报一致，38 个源码/脚本聚合哈希 `b82b2a7a…`。N-B 采集 `TEST_EXIT=0`、`PROBE_EXIT=0`、`EVIDENCE_RELIABLE=YES`。`devices: 6` 中 Node 75 仍只有一张 BLE 卡，`Connected`、本轮 `2A19=64`（100%）、`error=空`；`HID_NUPHY_COUNT=0`、`HID_65_CANDIDATES=0`，PnP `-PresentOnly` 仅 BLE Node 75 LP-1。协议字段仍为 `Charging=False / ChargingKnown=False`；「插线即充电」保持为已裁决产品口径，不当作实测充电位。用户 14:34:35Z 补充说明：N-B 当时「插有线不拨到有线档位也还是蓝牙」，即插线但未切有线档位时数据连接仍是蓝牙；该说明记录在 `N-C.confirmation.txt` 的 `N_B_SUPPLEMENT` 与本节，未回改 N-B 原始输出或 N-B 确认文件。
- N-C 本轮结论（新二进制 `1239180982…`）：用户原话「插有线不拨到有线档位也还是蓝牙，确认是蓝牙　没有插线」，按 N-C「拔线回蓝牙」确认。采集 `TEST_EXIT=0`、`PROBE_EXIT=0`、`EVIDENCE_RELIABLE=YES`。`devices: 6` 中 Node 75 仍只有一张 BLE 卡，`Connected`、本轮 `2A19=64`（100%）、`online=True / sleeping=False / charging=False / chgKnown=False / detail=蓝牙 / error=空`；`HID_NUPHY_COUNT=0`、`HID_65_CANDIDATES=0`，PnP `-PresentOnly` 仅 BLE Node 75 LP-1。
- N-D 本轮结论（新二进制 `1239180982…`）：用户确认 2.4G 在线、未插线。`TEST_EXIT=0`、`PROBE_EXIT=0`、`EVIDENCE_RELIABLE=YES`。`devices: 6` 中 Node 75 出现两张卡：HID `NuPhy Node 75 LP`（`19F5:2620`、`mi_03`、`detail=2.4G`、`online=True`、`percent=null`、`error=电量不可读（该通道返回空值）`）和 BLE `Node 75 LP-1`（`online=False`、`sleeping=True`、`percent=null`、`error=蓝牙未连接，缓存值不展示`；`raw 2A19=64` 只是缓存值，不作为本轮读数）。探针实际打开 1 个 65 字节配置口：`0x04` mode 回复 `00 AA 04 FF 10 10 …`、`MODE_BYTE_AT_9=0`；`0x05` profile 0–3 的 56+8 字节块和 `+32` 单字节全部为零，所有 `REQUESTED_PAYLOAD_NONZERO_BYTES=0`。与 KI-07 一致：2.4G 配置口没有可用电量；不把全零解释为 0%。HID 卡字段为 `charging=False / chgKnown=True`，这是现有 dongle 分支的默认值，不当作已验证充电位；与 KI-02「HID 无已验证充电位」并列记录。双通道卡片只记录「两张卡同时出现」，不替用户裁决。
- N-E 本轮结论（新二进制 `1239180982…`）：用户确认 2.4G 在线并插线。`TEST_EXIT=0`、`PROBE_EXIT=0`、`EVIDENCE_RELIABLE=YES`。`devices: 7`：新增 `19F5:1030` 有线 HID 卡（`detail=USB 有线`、`online=True`、`percent=null`、`charging=True`、`chgKnown=False`、`error=电量不可读（该通道返回空值）`），2.4G dongle 卡仍在（`19F5:2620`、`detail=2.4G`、`charging=False`、`chgKnown=True`），BLE `Node 75 LP-1` 仍 `Disconnected/Sleeping`、缓存不展示。探针发现 `HID_NUPHY_COUNT=12`、`HID_65_CANDIDATES=2`（`2620 mi_03` 与 `1030 mi_03`）；两个接口的 `0x04 mode=0`，`0x05` profile 0–3 与电量字节全部为零。Node 75 此时有两张 HID 卡 + 一张离线 BLE 卡；双通道方案不裁决。
- N-E 后共享 exe 变化（历史事实，不再阻塞）：N-E 采集窗口为 `15:25:31Z–15:26:01Z`，采集前后 exe 都是 `1239180982…`，N-E 证据仍有效；15:27:07Z 共享 `Voltide-Test.exe` / `Voltide.exe` 被重编译为 `9c1fe05e…`（size 160,256），38 个源码/脚本哈希未变。当时按 PROMPT 停止条件 3 暂停；随后多彩重新冻结，用户裁决用 `9c1fe05e…` 从 N-D-rebaseline 起重建基线，本轮范围内已完成 N-D 至 N-G，不再等待硬件状态。详细留证见 `evidence/00-exe-change-after-N-E.txt`。
- 本轮范围内完成：新分段 `N-D-rebaseline`、`N-E-rebaseline`、`N-F-rebaseline-retry`、`N-G-rebaseline-full` 已采齐；旧分段与失败尝试保留，不做跨二进制逐帧差分；不再请用户切换硬件状态。
- 本轮不修改 `src/**/*.cs`、不写 provider、不改协议常量、不运行官方 NuPhyIO、不抓包、不下载 exe、不做 GUI 截图、不提交 / push / 合并 main、不替用户裁决 HID+BLE 双通道卡片。未修多彩源码、未重建 / 回滚 / 替换测试版；N-B 起没有重跑 `build.ps1`。

## 根因（如果是修 bug）

不适用。本轮不是修 bug，而是换货前的只读验收与证据留存。N-A 后共享 `Voltide-Test.exe` 曾被多彩会话重编译，导致停止条件 3；解决方式不是修源码，而是按决策会话转达的用户裁决等待多彩明确冻结，复核一致后把 N-A 与 N-B 起拆成两个二进制分段。N-A、N-B 各自可信，但不跨段做逐帧差分。本会话不修多彩文件。

## 只读准备证据

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
git status --short --branch
git diff --check
git -c core.whitespace=cr-at-eol diff --check
git diff --stat
```

关键输出（完整原文见 `evidence/00-build.txt`、`evidence/00-git-gates.txt`）：

```text
Compiling GUI (34 files)...
Compiling console test build...
GUI  -> D:\claudework\Voltide\Voltide.exe  (160,256 bytes)
Test -> D:\claudework\Voltide\Voltide-Test.exe  (160,256 bytes)
BUILD_EXIT=0
GIT_STATUS_EXIT=0
GIT_DIFF_CHECK_EXIT=2
GIT_DIFF_CHECK_CR_AT_EOL_EXIT=0
GIT_DIFF_STAT_EXIT=0
4 files changed, 180 insertions(+), 101 deletions(-)
```

本次 `git diff --check` 有 87 条 `trailing whitespace.` 和 1 条 `LF will be replaced by CRLF` 警告；均来自共享工作树中多彩的四个既有 `src` 改动，未修改、未绕过、未替它宣布修复。`git -c core.whitespace=cr-at-eol diff --check` 为一次性命令，退出码 0；未改 `.gitattributes` 或 Git 配置。`Voltide-Test.exe` 为本次编译产物，SHA-256 `cb29545ac803668e0d35e655014d80bc2986a054ab0060e32ade800101b86914`。

只读探针位于 `evidence/probes/probe-node75.ps1`，调用包装位于 `evidence/probes/capture-state.sh`，语法检查位于 `evidence/probes/verify-probe-syntax.ps1`。语法检查实测 `PROBE_SYNTAX_EXIT=0`（1268 tokens）、`CAPTURE_SCRIPT_SYNTAX_EXIT=0`；采集前还实测 `git ls-files 'src/**/*.cs'`=33（该 glob 未含 `src/Program.cs`；实际 `.cs`=34，加 4 个 `.ps1/.cmd` 共 38）、`PS_VERSION=5.1.22621.2506`，并把 PowerShell `-File` / `-AssemblyPath` 显式转为 Windows 路径。包装脚本仅在用户确认文件存在时串行运行 `./Voltide-Test.exe --test` 与只读探针，并核对运行前后 38 个已跟踪 `.cs/.ps1/.cmd` 与 `Voltide-Test.exe` 哈希；任何变化都会把该态标为 `EVIDENCE_RELIABLE=NO`。探针复用已编译的 `HidNative.Enumerate()`，读取 PnP/HID 枚举，并通过 HID `Write` / `SetOutputReport` 发送仓库既有的 `0x04/0x05` 查询帧。协议语义是查询，但 Node 75 是否严格只读未验证；本轮 N-A/B/C 因 `HID_65_CANDIDATES=0` 实际没有发送这些帧。探针代码不进入 `src/`，不改设备配置；后续是否执行取决于下一态用户确认。

## 基线变更与重做决定（2026-11-05）

- 旧分段 A：N-A 用 `cb29545a…`。
- 旧分段 B：N-B / N-C / N-D / N-E 用 `1239180982…`；这些原始输出全部保留，不覆盖。
- 2026-11-05T15:27:07Z 多彩重编译出新 exe `9c1fe05e…`（size 160,256），源码工作树未变（38 个源码/脚本聚合哈希 `b82b2a7a…`），随后重新冻结。
- 决策会话裁决：用 `9c1fe05e…` 重做 N-D，保存为 `N-D-rebaseline.*`，随后继续 N-E、N-F、N-G；N-A/B/C 保留旧分段，N-D-rebaseline 起为新分段，不跨二进制做逐帧差分。
- N-D-rebaseline 已完成：用户原话「这个自动回复有问题，是的且回去了」按 N-D 重新确认；`TEST_EXIT=0`、`PROBE_EXIT=0`、`EVIDENCE_RELIABLE=YES`。`devices: 6`，HID `19F5:2620`（2.4G，`percent=null`、`error=电量不可读`）+ BLE `Node 75 LP-1`（`Disconnected/Sleeping`，缓存不展示）；`HID_NUPHY_COUNT=6`、`HID_65_CANDIDATES=1`、`PNP_PRESENT_COUNT=12`；`mode=0`、profile 0–3 全零。旧 `N-D.*` 未覆盖，证据在 `evidence/N-D-rebaseline.*`。
- N-E-rebaseline 已完成：用户原话「好像慢电量了但是条件达成了」、补充「满」按 N-E 条件达成处理；`TEST_EXIT=0`、`PROBE_EXIT=0`、`EVIDENCE_RELIABLE=YES`。`devices: 7`：HID `19F5:2620`（2.4G）+ HID `19F5:1030`（USB 有线，`charging=True/chgKnown=False`）+ BLE `Node 75 LP-1`（`Disconnected/Sleeping`，缓存不展示）；两 HID 卡均 `percent=null`；`HID_NUPHY_COUNT=12`、`HID_65_CANDIDATES=2`、`PNP_PRESENT_COUNT=23`；两接口 `mode=0`、profile 0–3 全零。旧 `N-E.*` 未覆盖，证据在 `evidence/N-E-rebaseline.*`。
- N-F 第一次尝试（`N-F-rebaseline.*`）**条件未成立**：用户当时拔错了设备，采集仍同时枚举 `19F5:2620` dongle 与 `19F5:1030` 有线；该证据保留为失败尝试，不作为 N-F 结论。
- N-F 重试（`N-F-rebaseline-retry.*`）**纯有线成立**：用户原话「把错了 现在是的拔下来了」；`devices: 6`，当前只有 HID `19F5:1030`（USB 有线，`percent=null`、`charging=True/chgKnown=False`、`error=电量不可读`）+ 离线 BLE `Node 75 LP-1`；`2620` 只出现在 PnP 历史/非 present 列表。`HID_NUPHY_COUNT=6`、`HID_65_CANDIDATES=1`、`PNP_PRESENT_COUNT=12`；`mode=0`、profile 0–3 全零。`TEST_EXIT=0`、`PROBE_EXIT=0`、`EVIDENCE_RELIABLE=YES`。
- N-G 部分尝试（`N-G-rebaseline.*`）：用户称「可能休眠了几十分钟」；`devices: 5`，有线 HID `19F5:1030` 仍 `online=True/sleeping=False`，BLE `Node 75 LP-1` 为 `Disconnected/Sleeping`、缓存不展示。结论：BLE 通道休眠成立、整机休眠未成立。
- N-G 完整尝试（`N-G-rebaseline-full.*`）：用户拔掉有线后采集；`devices: 5`，`HID_NUPHY_COUNT=0`、`HID_65_CANDIDATES=0`，Node 75 HID 卡已消失；PnP `-PresentOnly` 只剩 1 条 BLE `Node 75 LP-1`，其 `online=False/sleeping=True/percent=null`，`raw 2A19=64` 缓存不展示。**整机断开成立**：HID 通道消失，BLE 卡保留为休眠卡且不展示缓存。
- 当前动作：本轮采集结束；报告收口。未改源码、未重编译、未提交；旧 N-G 部分证据与 N-F 失败尝试均保留。
- 核验说明：新分段 `N-D-rebaseline`、`N-E-rebaseline`、`N-F-rebaseline`、`N-F-rebaseline-retry`、`N-G-rebaseline`、`N-G-rebaseline-full` 与旧分段 N-A 至 N-E 均已纳入 `verify-evidence.sh` 自动逐项核验；详见「验证记录」与 `evidence/00-verification.txt`。旧分段与新分段不做跨二进制逐帧差分。
- 当前结论：本轮范围内完成；旧分段 120 PASS / 1 FAIL 的旧核验记录只保留为历史证据，最终门禁数字以本轮扩展后的 `verify-evidence.sh` / `00-verification.txt` 为准。

> 下表 N-B 至 N-E 标题里的「新二进制」是相对 N-A 的旧基线 `1239180982…`，不是当前 `9c1fe05e…`；新分段见上方决定。

## 状态表 N-A 至 N-G

| 状态 | 用户需切换到 | 用户确认 | `--test` 退出码 | 只读探针退出码 | 本轮关键字段 / 原始帧 | 证据等级 | 结论 |
|---|---|---|---|---|---|---|---|
| N-A（旧二进制 `cb29545a…`） | 蓝牙模式在线、未插线 | 已确认（「是的」，`evidence/N-A.confirmation.txt`） | 0 | 0 | `devices: 5`；Node 75 LP-1：`online=True / sleeping=False / percent=100% / charging=False / chgKnown=False / detail=蓝牙 / raw=2A19=64 / error=空`；BLE `Connected`，6 个标准服务；`HID_NUPHY_COUNT=0`、`HID_65_CANDIDATES=0`；PnP `-PresentOnly` 仅 BLE Node 75 LP-1 | 本轮 `--test` + 本轮只读探针 | 旧二进制独立证据：本轮实时读到 `0x2A19=64`；无当前 Node 75 HID 配置口；控制台仅一张 Node 75 BLE 卡，未见 HID+BLE 双卡 |
| N-B（新二进制 `1239180982…`） | 保持蓝牙在线，插入 USB 有线 | 已确认（「ok了」，`evidence/N-B.confirmation.txt`） | 0 | 0 | `devices: 6`；Node 75 LP-1：`online=True / sleeping=False / percent=100% / charging=False / chgKnown=False / detail=蓝牙 / raw=2A19=64 / error=空`；BLE `Connected`，6 个标准服务；`HID_NUPHY_COUNT=0`、`HID_65_CANDIDATES=0`；PnP `-PresentOnly` 仅 BLE Node 75 LP-1 | 本轮 `--test` + 本轮只读探针 | 新基线首态：插线后仍从蓝牙读本轮 100%；后端没有新可打开 HID 配置口，也没有 Node 75 HID+BLE 双卡；充电字段未变，产品口径与协议证据分开 |
| N-C（新二进制 `1239180982…`） | 拔 USB 线，回到蓝牙在线 | 已确认（「确认是蓝牙　没有插线」，`evidence/N-C.confirmation.txt`） | 0 | 0 | `devices: 6`；Node 75 LP-1：`online=True / sleeping=False / percent=100% / charging=False / chgKnown=False / detail=蓝牙 / raw=2A19=64 / error=空`；BLE `Connected`，6 个标准服务；`HID_NUPHY_COUNT=0`、`HID_65_CANDIDATES=0`；PnP `-PresentOnly` 仅 BLE Node 75 LP-1 | 本轮 `--test` + 本轮只读探针 | 拔线回蓝牙后仍实时读到 `2A19=64`；仅一张 Node 75 BLE 卡；协议字段未显示充电位 |
| N-D（新二进制 `1239180982…`） | 2.4G 无线在线、未插线 | 已确认（「是的」，`evidence/N-D.confirmation.txt`） | 0 | 0 | `devices: 6`；HID `NuPhy Node 75 LP`（`19F5:2620`、`mi_03`、`detail=2.4G`、`online=True`、`percent=null`、`charging=False`、`chgKnown=True`、`raw=00 AA 05 FF 21 01 20 00 …`、`error=电量不可读（该通道返回空值）`）；BLE `Node 75 LP-1`（`online=False`、`sleeping=True`、`percent=null`、`raw=2A19=64` 但为缓存、`error=蓝牙未连接，缓存值不展示`）；`HID_NUPHY_COUNT=6`、`HID_65_CANDIDATES=1`；`PNP_PRESENT_COUNT=12`；`0x04 mode=0`，profile 0–3 全零，单字节电量 0 | 本轮 `--test` + 本轮只读探针 | 2.4G 配置口真实存在但无可用电量；全零不解释为 0%；BLE 卡断开且缓存不展示；Node 75 出现 HID+BLE 两张卡，双通道方案不裁决 |
| N-E（新二进制 `1239180982…`） | 2.4G 在线 + 插线 | 已确认（「好了」，`evidence/N-E.confirmation.txt`） | 0 | 0 | `devices: 7`；HID `19F5:2620`（2.4G，`charging=False/chgKnown=True`）+ HID `19F5:1030`（`USB 有线`，`charging=True/chgKnown=False`）+ BLE `Node 75 LP-1`（`Disconnected/Sleeping`，缓存不展示）；两 HID 卡均 `percent=null/error=电量不可读`；`HID_NUPHY_COUNT=12`、`HID_65_CANDIDATES=2`；两接口 `mode=0`，profile 0–3 全零 | 本轮 `--test` + 本轮只读探针 | 插线新增有线 HID 接口，但配置口仍全零、无可信百分比；Node 75 出现两张 HID + 一张离线 BLE，双通道不裁决 |
| N-F（旧分段失败尝试 → 新分段成功） | 失去无线、只剩纯有线 | 已确认；第一次拔错设备，重试原话「把错了 现在是的拔下来了」 | 0（重试） | 0（重试） | `N-F-rebaseline.*`：仍枚举 `2620`+`1030`，条件未成立；`N-F-rebaseline-retry.*`：仅当前 `19F5:1030` 有线 HID 卡 + 离线 BLE，`2620` 仅历史条目；`HID_NUPHY_COUNT=6`、`HID_65_CANDIDATES=1`、`PNP_PRESENT_COUNT=12`；`mode=0`、profile 全零、`percent=null`、`error=电量不可读` | 本轮 `--test` + 本轮只读探针 | 纯有线成立；可信百分比不可读；第一次失败尝试保留不覆盖 |
| N-G（旧分段/部分尝试 → 新分段完整） | 设备休眠或断开 | 已确认；部分尝试「可能休眠了我好几十分钟没动了」，完整尝试「拔掉线了」 | 0（完整） | 0（完整） | `N-G-rebaseline.*`：BLE `Disconnected/Sleeping`、缓存不展示，但 `19F5:1030` 有线 HID 仍 `online=True`；`N-G-rebaseline-full.*`：Node 75 HID 卡消失，`HID_NUPHY_COUNT=0`、`HID_65_CANDIDATES=0`，PnP 当前只剩 1 条 BLE，BLE 卡 `online=False/sleeping=True/percent=null`、缓存不展示 | 本轮 `--test` + 本轮只读探针 | 整机断开成立：HID 通道消失，BLE 卡保留为休眠卡且不展示缓存；部分尝试保留不覆盖 |

证据等级按 PROMPT 使用：`本轮 --test / 本轮只读探针 / 仓库既有真机报文 / 静态线索 / 推断 / 未验证`。N-A 至 N-E 旧分段，以及 N-D-rebaseline 至 N-G-rebaseline-full 新分段/失败尝试，均为「本轮 `--test` + 本轮只读探针」；本轮范围内 N-A 至 N-G 均有可引用证据。N-A、N-B 起、N-D-rebaseline 起三个二进制分段只分别陈述本态事实，不做跨二进制逐帧差分；前序日志只作对照。

### N-B 冻结 / 新基线与本轮采集

多彩会话明确回复「已冻结」，回报 exe SHA-256 `1239180982…`、mtime `2026-11-05 13:21:03.828368800 +0000`、size 160,256 bytes；本地 14:25:01Z 复核完全一致，38 个已跟踪源码/脚本聚合 SHA-256 `b82b2a7a…`。完整基线与四条门禁结果见 `evidence/00-new-baseline-N-B.txt`：`git status` 退出 0、`git diff --check` 2、`cr-at-eol` 0、`git diff --stat` 0（4 文件、181 insertions、100 deletions）。没有重跑 `build.ps1`，没有替换或重建 exe。决策会话较晚再次转达同一冻结要求后，14:30:35Z 又做只读复核：`MATCH_N_B_BASELINE=YES`、N-B `EVIDENCE_RELIABLE=YES`、`N_C_CONFIRMATION_EXISTS=NO`；不需要重复采集 N-B，也不把该消息当成 N-C 硬件确认。

- `evidence/N-B.confirmation.txt`：用户「ok了」确认、冻结后恢复时间、二进制分段说明。
- `evidence/N-B.test.txt`：`./Voltide-Test.exe --test` 完整 stdout+stderr；`START_UTC=2026-11-05T14:25:44Z`、`END_UTC=2026-11-05T14:25:51Z`、`TEST_EXIT=0`。
- `evidence/N-B.probe.txt`：PnP / HID 枚举完整原文；`START_UTC=2026-11-05T14:25:51Z`、`END_UTC=2026-11-05T14:26:08Z`、`PROBE_EXIT=0`。本态 `HID_NUPHY_COUNT=0` / `HID_65_CANDIDATES=0`，因此没有 `0x04/0x05` 请求或回复帧；这不是「帧全零」，而是「当前无候选接口」。
- `evidence/N-B.context.txt`：确认文件哈希、exe SHA-256 前后值、38 个源码/脚本哈希前后清单、Git status / diff stat 前后快照；`SOURCE_HASHES_UNCHANGED=YES`、`TEST_EXE_UNCHANGED=YES`、`EVIDENCE_RELIABLE=YES`。
- `evidence/N-B.sources-before.sha256` / `evidence/N-B.sources-after.sha256`：新基线逐态哈希清单。

N-B 关键输出（摘自完整文件）：

```text
devices: 6
name    : Node 75 LP-1
online  : True
sleeping: False
percent : 100%
charging: False
chgKnown: False
detail  : 蓝牙
raw     : 2A19=64
error   :
已配对 BLE 设备：2
  地址: C000F5FCE16B  连接: Connected
  服务列表: 成功，数量 6
    0000180f-0000-1000-8000-00805f9b34fb
  电量: 100%（服务:成功 特征:成功 读取:成功）
HID_NUPHY_COUNT 0
HID_65_CANDIDATES 0
PNP_PRESENT_COUNT 1
PNP_ALL_COUNT 25
TEST_EXIT=0
PROBE_EXIT=0
EVIDENCE_RELIABLE=YES
```

`devices: 6` 中其它五张卡为 AULA、ZD-S-C3、英菲克、Delux、Xbox 手柄；完整输出没有裁剪，但不纳入 Node 75 结论。`PNP_ALL_COUNT 25` 仍包含非 present 的历史 / 未在线 `19F5` 条目；`Get-PnpDevice -PresentOnly` 只列出当前 BLE Node 75 LP-1，与 `HidNative.Enumerate()` 的 0 个当前可打开 `19F5` HID 接口不矛盾。用户已裁决「插线即充电」，但本轮 `--test` 的 `Charging=False / ChargingKnown=False` 是既有字段，不改写、不把它升级为实测充电位。用户 14:34:35Z 又补充 N-B 当时未拨到有线档位、数据连接仍是蓝牙；这解释了为什么 N-B 与 N-C 的后端数据连接都表现为蓝牙，但不改变两段原始输出，也不单独构成协议帧证据。

### N-C 本轮采集

- `evidence/N-C.confirmation.txt`：用户原话「插有线不拨到有线档位也还是蓝牙，确认是蓝牙　没有插线」按原文留证（以文件内 `USER_ANSWER_VERBATIM` 为准），以及 N-B 补充说明的处理边界、采集前 `MATCH_N_B_BASELINE=YES`。
- `evidence/N-C.test.txt`：`./Voltide-Test.exe --test` 完整 stdout+stderr；`START_UTC=2026-11-05T14:35:21Z`、`END_UTC=2026-11-05T14:35:28Z`、`TEST_EXIT=0`。
- `evidence/N-C.probe.txt`：PnP / HID 枚举完整原文；`START_UTC=2026-11-05T14:35:28Z`、`END_UTC=2026-11-05T14:35:48Z`、`PROBE_EXIT=0`。`HID_NUPHY_COUNT=0` / `HID_65_CANDIDATES=0`，因此没有 `0x04/0x05` 请求或回复帧。
- `evidence/N-C.context.txt`：确认文件哈希、exe SHA-256 前后值、38 个源码/脚本哈希前后清单、Git status / diff stat 前后快照；`SOURCE_HASHES_UNCHANGED=YES`、`TEST_EXE_UNCHANGED=YES`、`EVIDENCE_RELIABLE=YES`。
- `evidence/N-C.sources-before.sha256` / `evidence/N-C.sources-after.sha256`：新基线逐态哈希清单。

N-C 关键输出（摘自完整文件）：

```text
devices: 6
name    : Node 75 LP-1
online  : True
sleeping: False
percent : 100%
charging: False
chgKnown: False
detail  : 蓝牙
raw     : 2A19=64
error   :
地址: C000F5FCE16B  连接: Connected
服务列表: 成功，数量 6
  0000180f-0000-1000-8000-00805f9b34fb
电量: 100%（服务:成功 特征:成功 读取:成功）
HID_NUPHY_COUNT 0
HID_65_CANDIDATES 0
PNP_PRESENT_COUNT 1
PNP_ALL_COUNT 25
TEST_EXIT=0
PROBE_EXIT=0
EVIDENCE_RELIABLE=YES
```

### N-D 本轮采集

- `evidence/N-D.confirmation.txt`：用户「是的」确认 2.4G 在线、未插线；采集前 `PRE_CAPTURE_MATCH_N_C_BASELINE=YES`。
- `evidence/N-D.test.txt`：`./Voltide-Test.exe --test` 完整 stdout+stderr；`START_UTC=2026-11-05T15:12:44Z`、`END_UTC=2026-11-05T15:12:51Z`、`TEST_EXIT=0`。
- `evidence/N-D.probe.txt`：PnP/HID 枚举与原始帧完整原文；`START_UTC=2026-11-05T15:12:51Z`、`END_UTC=2026-11-05T15:13:12Z`、`PROBE_EXIT=0`。`HID_NUPHY_COUNT=6`、`HID_65_CANDIDATES=1`、`PNP_PRESENT_COUNT=12`、`PNP_ALL_COUNT=25`。
- `evidence/N-D.context.txt`：确认文件哈希、exe SHA-256 前后值、38 个源码/脚本哈希前后清单、Git status / diff stat 前后快照；`SOURCE_HASHES_UNCHANGED=YES`、`TEST_EXE_UNCHANGED=YES`、`EVIDENCE_RELIABLE=YES`。

N-D 关键原始帧（摘自 `N-D.probe.txt`）：

```text
HID vidpid=19F5:2620 usagePage=0x0001 usage=0x0000 in=65 out=65 product=Node 75 LP Dongle path=...mi_03...
QUERY label=mode cmd=0x04 offset=0 len=16 write=True
RESPONSE_HEX 00 AA 04 FF 10 10 00 00 ...
MODE_BYTE_AT_9 0
QUERY label=profile0_battery_1 cmd=0x05 offset=32 len=1 write=True
RESPONSE_HEX 00 AA 05 FF 21 01 20 00 ...
REQUESTED_PAYLOAD_HEX 00
REQUESTED_PAYLOAD_NONZERO_BYTES 0
profile0/1/2/3 的 block0_56、block1_8、battery_1 全部 REQUESTED_PAYLOAD_NONZERO_BYTES=0
PROBE_EXIT=0
```

`N-D.test.txt` 同时出现两张 Node 75 卡：HID `NuPhy Node 75 LP`（2.4G，电量不可读）与 BLE `Node 75 LP-1`（`Disconnected` / `Sleeping`，缓存值不展示）。这回答了「2.4G 时是否有 BLE 第二张卡」：有，但 BLE 已断开；是否合并成一张卡仍待用户裁决。

### N-E 本轮采集

- `evidence/N-E.confirmation.txt`：用户「好了」确认 2.4G 在线 + 插线；采集前 `PRE_CAPTURE_MATCH_N_D_BASELINE=YES`。
- `evidence/N-E.test.txt`：`START_UTC=2026-11-05T15:25:32Z`、`END_UTC=2026-11-05T15:25:39Z`、`TEST_EXIT=0`。
- `evidence/N-E.probe.txt`：`START_UTC=2026-11-05T15:25:39Z`、`END_UTC=2026-11-05T15:25:59Z`、`PROBE_EXIT=0`；`HID_NUPHY_COUNT=12`、`HID_65_CANDIDATES=2`、`PNP_PRESENT_COUNT=23`、`PNP_ALL_COUNT=25`。
- `evidence/N-E.context.txt`：`SOURCE_HASHES_UNCHANGED=YES`、`TEST_EXE_UNCHANGED=YES`、`EVIDENCE_RELIABLE=YES`。

N-E 关键原始帧：`19F5:2620 mi_03` 与 `19F5:1030 mi_03` 两个 65 字节接口都回复 `mode=0`；每个接口的 profile 0–3 的 `block0_56`、`block1_8`、`battery_1` 全部 `REQUESTED_PAYLOAD_NONZERO_BYTES=0`。`N-E.test.txt` 中 `19F5:1030` 卡为 `USB 有线 / charging=True / chgKnown=False`，`19F5:2620` 卡为 `2.4G / charging=False / chgKnown=True`，两张 HID 卡都 `percent=null`；BLE 卡仍 `Disconnected/Sleeping`、`raw 2A19=64` 为缓存且不展示。

### 共享工作树变化历史（解释为什么证据分两段）

```text
SHARED_WORKTREE_CHECK_UTC=2026-11-05T13:25:02Z
USER_N_B_CONFIRMATION=ok了
N_A_REFERENCE_TEST_EXE_SHA256=cb29545ac803668e0d35e655014d80bc2986a054ab0060e32ade800101b86914
CURRENT_TEST_EXE_SHA256=1239180982e182dbe96970180db32fcef6edf9916ac1ee417db1404e94b43243
CURRENT_TEST_EXE_MTIME=2026-11-05 13:21:03.828368800 +0000
N_A_GIT_DIFF_STAT=4 files changed, 180 insertions(+), 101 deletions(-)
CURRENT_GIT_DIFF_STAT=4 files changed, 181 insertions(+), 100 deletions(-)
REAL_CHANGED_TRACKED_CODE_FILES=src/Providers/DeluxProvider.cs only
CURRENT_GIT_DIFF_CHECK_EXIT=2
CURRENT_CR_AT_EOL_DIFF_CHECK_EXIT=0
STOP_CONDITION=PROMPT.md 停止条件 3
```

以相同 POSIX 路径格式重算 38 个已跟踪 `.cs/.ps1/.cmd` 哈希后，真正变化仅 `DeluxProvider.cs`；`src/Program.cs`、`NuphyProvider.cs`、`BluetoothBatteryProvider.cs`、`HidNative.cs`、`DeviceManager.cs`、`Models.cs` 及四个构建/运行脚本未变。第一次临时对照命令把 Windows 路径哈希与 N-A 的 POSIX 路径哈希直接比较，误报 38 个文件变化，已在 `evidence/00-shared-worktree-change.txt` 更正；以精确对照为准。

多彩会话回复后的 15 秒双快照（13:28:04Z–13:28:19Z）显示 `SHORT_WINDOW_STABLE=YES`，但它当时没有承诺冻结；决策会话随后转达用户裁决「先抢 Node 证据」。14:23:14Z 冻结等待期快照仍为 `1239180982…`、聚合哈希 `b82b2a7a…`。直到多彩明确回复「已冻结」且本地 14:25:01Z 复核一致后，才建立 N-B 起的新基线并恢复采集。完整状态流与跨会话消息摘要见 `evidence/00-shared-worktree-change.txt`。

### N-A 本轮原始证据索引

- `evidence/N-A.confirmation.txt`：用户答复「是的」、确认问题、UTC 时间、证据来源。
- `evidence/N-A.test.txt`：`./Voltide-Test.exe --test` 的完整 stdout+stderr；`START_UTC=2026-11-05T13:17:34Z`、`END_UTC=2026-11-05T13:17:42Z`、`TEST_EXIT=0`。
- `evidence/N-A.probe.txt`：PnP / HID 枚举完整原文；`START_UTC=2026-11-05T13:17:42Z`、`END_UTC=2026-11-05T13:17:57Z`、`PROBE_EXIT=0`。本态没有可打开的 65 字节配置口，因此没有 `0x04/0x05` 请求或回复帧；这不是「帧全零」，而是「该态无候选接口」。
- `evidence/N-A.context.txt`：确认文件哈希、测试版 SHA-256 前后值、38 个源码/脚本哈希前后清单、Git status / diff stat 前后快照；`SOURCE_HASHES_UNCHANGED=YES`、`TEST_EXE_UNCHANGED=YES`、`EVIDENCE_RELIABLE=YES`。
- `evidence/N-A.sources-before.sha256` / `evidence/N-A.sources-after.sha256`：用于排除多彩并发改源码污染证据的完整哈希清单。
- `devices: 5` 中另外四张卡是 AULA、ZD-S、英菲克、Delux，不属于本轮 Node 75；完整输出没有裁剪，但不把它们纳入 Node 75 结论。

### N-A 本轮关键输出（摘自完整文件）

```text
devices: 5
name    : Node 75 LP-1
online  : True
sleeping: False
percent : 100%
charging: False
chgKnown: False
detail  : 蓝牙
raw     : 2A19=64
error   :
已配对 BLE 设备：2
  地址: C000F5FCE16B  连接: Connected
  服务列表: 成功，数量 6
    0000180f-0000-1000-8000-00805f9b34fb
  电量: 100%（服务:成功 特征:成功 读取:成功）
HID_NUPHY_COUNT 0
HID_65_CANDIDATES 0
PNP_PRESENT_COUNT 1
PNP_ALL_COUNT 25
TEST_EXIT=0
PROBE_EXIT=0
EVIDENCE_RELIABLE=YES
```

`PNP_ALL_COUNT 25` 包含 24 条 `status=Unknown` 的 `19F5` 历史 / 未在线 PnP 项和 1 条 `status=OK` 的 BLE 项；`Get-PnpDevice -PresentOnly` 只列出 1 条当前存在的 BLE 项。`HidNative.Enumerate()` 本态返回 `HID_NUPHY_COUNT 0`，两者不矛盾：前者是设备管理器全量条目，后者是当前可打开 HID 接口。本轮不把非 present 的 `19F5:1030/2620/1020` 条目误判为在线 HID 卡。

## 与 KI / 前序报告对照（截至 N-G-full，本轮范围内完成）

| 条目 | 前序证据与等级 | 本轮状态 |
|---|---|---|
| KI-01 | Air/Halo `profile*64+32` 布局未在 Node 75 验证（网页开源实现的移植记录） | N-D / N-E 及新分段 N-D-rebaseline / N-E-rebaseline / N-F-rebaseline-retry 实际取到 `0x04/0x05` 帧：mode=0，profile 0–3 全零；只证明该布局在 Node 75 上没有可用电量，不等于布局已适配，仍不改常量 |
| KI-02 | HID 无已验证充电位，旧 `wired || 100%` 为推断 | N-D dongle 卡 `charging=False/chgKnown=True`；N-E 与 N-F-rebaseline-retry 有线卡 `charging=True/chgKnown=False`，都只是现有字段分支，没有充电位证据 |
| KI-07 | 2026-11-04 真机：2.4G / 有线配置口 profile block 全零，BLE `0x180F/0x2A19` 是既有唯一可读电量路径（仓库既有真机报文） | N-D 复验 `2620 mi_03` 全零；N-E 复验 `2620 mi_03` 与 `1030 mi_03` 两个配置口全零；N-F-rebaseline-retry 纯有线仅 `1030 mi_03` 仍全零、单字节电量 0；与 KI-07 一致 |
| KI-08 | 全零曾误显示为 0%，现返回「电量不可读」（仓库既有真机报文 / 已修实现） | N-D / N-E / N-F-rebaseline-retry 全零回复均显示「电量不可读（该通道返回空值）」，未编造 0%；不把全零解释为真实 0% |
| KI-09 | 配对 BLE 可能产生第二张卡；缓存值不展示；`0x2A19` 无充电位；只枚举标准服务（仓库既有真机报文） | N-D 为 1 HID + 1 BLE；N-E 为 2 HID + 1 BLE；N-G-rebaseline-full 为 HID 消失、仅 BLE 休眠卡。BLE 断开时 `raw 2A19=64` 为缓存且 `percent=null`，符合缓存不展示；多卡方案不裁决 |
| Node 75 只读逆向 REPORT | 官方前端有 `getBatteryState()`、`BatteryChargeStatus` 五态、Node 75 WebHID PID 表；均为静态二进制线索，网页正文未取得 | 本轮不运行官方 exe、不打开网页正文；静态线索不升级成协议已验证 |
| DECISION | 用户已裁决插线即充电、按证据区分、本轮只验收不改协议常量；双通道卡片待裁决 | 本轮照用，不重新裁决 |

## 门禁数字

- 编译：1 次成功，`BUILD_EXIT=0`；GUI 与 console test 两个产物各 160,256 bytes。
- Git 门禁：预检 4/4 已执行；`git status` 0、`git diff --check` 2（87 条 trailing whitespace + 1 条 CRLF 警告）、`cr-at-eol` 一次性检查 0、`git diff --stat` 0（4 文件、180 insertions、101 deletions）。N-B 停止条件复核：当前 `git diff --check` 仍为 2，`cr-at-eol` 仍为 0，`git diff --stat` 变为 4 文件、181 insertions、100 deletions。
- 探针静态语法：PowerShell 0、bash 0；路径修正后 `bash -n capture-state.sh` 再测为 0。
- 真机 `--test`：旧分段 5/7 状态（N-A 至 N-E）与失败尝试 2 份均 `TEST_EXIT=0`；新分段 N-D-rebaseline、N-E-rebaseline、N-F-rebaseline-retry、N-G-rebaseline-full 以及 N-G 部分尝试均 `TEST_EXIT=0`。本轮范围内 N-A 至 N-G 已全部取得可引用证据，不再等待硬件状态。
- 只读探针：与上述每个采集状态对应，均 `PROBE_EXIT=0`；`evidence/00-verification.txt` 自动核验共覆盖 11 份采集证据（旧分段 5 份 + 新分段/失败尝试 6 份）。
- 最终核验：`verify-evidence.sh` 已覆盖旧分段、失败尝试与新分段；`VERIFICATION_EXIT=0`、`CHECKS_PASS=152`、`CHECKS_FAIL=0`、`MANIFEST_LINES=78`、`MANIFEST_VERIFY_EXIT=0`、`Overall: READY（本轮范围内完成）`。完整结果在 `evidence/00-verification.txt`。
- 新基线：14:25:01Z 多彩明确冻结后，`Voltide-Test.exe` SHA-256 / mtime / size 与对方回报一致；38 个源码/脚本聚合哈希 `b82b2a7a…`；`git diff --check` 2、`cr-at-eol` 0、`git diff --stat` 0；`BUILD_RERUN=NO EXE_REPLACED=NO SOURCE_EDITED=NO`。14:30:35Z 按较晚到达的决策消息再次复核，`MATCH_N_B_BASELINE=YES`，未重复采集。
- N-A 可信性（旧二进制 `cb29545a…`）：`SOURCE_HASHES_UNCHANGED=YES`、`TEST_EXE_UNCHANGED=YES`、`EVIDENCE_RELIABLE=YES`。
- N-B / N-C 可信性（新二进制 `1239180982…`）：采集前后 `SOURCE_HASHES_UNCHANGED=YES`、`TEST_EXE_UNCHANGED=YES`、`EVIDENCE_RELIABLE=YES`。
- N-D 可信性（新二进制 `1239180982…`）：采集前 `MATCH_N_C_BASELINE=YES`，采集后 `SOURCE_HASHES_UNCHANGED=YES`、`TEST_EXE_UNCHANGED=YES`、`EVIDENCE_RELIABLE=YES`。
- N-A 字段：`devices: 5`；Node 75 卡 1 张，`percent=100%`、`raw=2A19=64`、`online=True`、`sleeping=False`、`charging=False`、`chgKnown=False`、`error=空`；BLE 服务 6 个，连接 `Connected`；当前可打开 `19F5` HID 接口 0、65 字节候选 0。
- N-B 字段：`devices: 6`；Node 75 卡 1 张，`percent=100%`、`raw=2A19=64`、`online=True`、`sleeping=False`、`charging=False`、`chgKnown=False`、`error=空`；BLE 服务 6 个，连接 `Connected`；当前可打开 `19F5` HID 接口 0、65 字节候选 0。
- N-C 字段：`devices: 6`；Node 75 卡 1 张，`percent=100%`、`raw=2A19=64`、`online=True`、`sleeping=False`、`charging=False`、`chgKnown=False`、`error=空`；BLE 服务 6 个，连接 `Connected`；当前可打开 `19F5` HID 接口 0、65 字节候选 0。
- N-D 字段：`devices: 6`；HID `NuPhy Node 75 LP`（`19F5:2620`、`mi_03`、`online=True`、`percent=null`、`charging=False`、`chgKnown=True`、`error=电量不可读（该通道返回空值）`）与 BLE `Node 75 LP-1`（`online=False`、`sleeping=True`、`percent=null`、`raw=2A19=64` 但为缓存、`error=蓝牙未连接，缓存值不展示`）同时存在；`HID_NUPHY_COUNT=6`、`HID_65_CANDIDATES=1`、`PNP_PRESENT_COUNT=12`；`0x04 mode=0`，profile 0–3 全零，单字节电量 0。N-A 段不与新二进制段做逐帧差分。
- N-E 可信性（新二进制 `1239180982…`）：采集前 `MATCH_N_D_BASELINE=YES`，采集后 `SOURCE_HASHES_UNCHANGED=YES`、`TEST_EXE_UNCHANGED=YES`、`EVIDENCE_RELIABLE=YES`。
- N-E 字段：`devices: 7`；HID `19F5:2620`（2.4G，`charging=False/chgKnown=True`）+ HID `19F5:1030`（`USB 有线`，`charging=True/chgKnown=False`）+ BLE `Node 75 LP-1`（`Disconnected/Sleeping`，缓存不展示）；两张 HID 卡均 `percent=null`、`error=电量不可读`；`HID_NUPHY_COUNT=12`、`HID_65_CANDIDATES=2`、`PNP_PRESENT_COUNT=23`；两接口 `mode=0`，profile 0–3 全零。
- N-G-full 字段（新二进制 `9c1fe05e…`）：`devices: 5`；Node 75 HID 卡消失，`HID_NUPHY_COUNT=0`、`HID_65_CANDIDATES=0`、`PNP_PRESENT_COUNT=1`；BLE `Node 75 LP-1` 为 `online=False/sleeping=True/percent=null`，`raw 2A19=64` 缓存且不展示，`error=蓝牙未连接，缓存值不展示`。整机断开成立。
- 最终 Git 门禁复查：`GIT_STATUS_EXIT=0`、`GIT_DIFF_CHECK_EXIT=2`（87 条 trailing whitespace + 1 条 CRLF 警告）、`GIT_DIFF_CHECK_CR_AT_EOL_EXIT=0`、`GIT_DIFF_STAT_EXIT=0`、HEAD=`9821967`；均为共享工作树多彩既有改动，本会话未修、未提交、未合并。
- 源码改动：本会话 0 个 `src/**/*.cs`；写入仅限 `REPORT.md` 与 `evidence/`。
- 官方 exe 执行次数 0；USB/BLE 抓包 0；GUI 截图 0；下载 exe 0；提交 / push / 合并 0。

## 改动清单

| 文件 | 改了什么 | 行数变化 |
|---|---|---|
| `docs/sessions/2026-11-05-node75-last-day/REPORT.md` | 新建并逐态更新本轮验收报告 | 新建 |
| `docs/sessions/2026-11-05-node75-last-day/evidence/00-build.txt` / `00-git-gates.txt` / `00-shared-worktree-change.txt` / `00-new-baseline-N-B.txt` | 保存编译、四条 Git 门禁、共享工作树变化史与 N-B 新基线原文 | 新建 |
| `docs/sessions/2026-11-05-node75-last-day/evidence/probes/` | 保存只读探针、语法检查、逐态采集脚本 | 新建 |
| `docs/sessions/2026-11-05-node75-last-day/evidence/N-A.*` / `N-B.*` / `N-C.*` / `N-D.*` / `N-E.*` | 保存旧分段五态确认、完整 `--test`、完整探针输出、上下文与源码哈希清单；N-D/N-E 含 0x04/0x05 原始帧 | 新建 |
| `docs/sessions/2026-11-05-node75-last-day/evidence/N-D-rebaseline.*` 至 `N-G-rebaseline-full.*` | 保存新分段、失败尝试、纯有线重试、N-G 部分/完整断开的全部证据；旧文件未覆盖 | 新建 |
| `docs/sessions/2026-11-05-node75-last-day/evidence/probes/capture-state-rebaseline.sh` / `verify-evidence.sh` | 支持输出前缀的重基线采集脚本，以及覆盖旧分段/新分段/失败尝试的只读自动核验脚本 | 新建 / 更新 |
| `docs/sessions/2026-11-05-node75-last-day/evidence/00-verification.txt` / `00-verification-manifest.sha256` | 最终逐项核验结果与全部会话文件 SHA-256 清单 | 更新 |

未改 `PROMPT.md`、`src/**/*.cs`、`build.ps1` / `run.ps1` / `run.cmd`、协议常量、`.gitattributes`、Git 配置、`docs/architecture/` 或根 `README.md`；未提交、未 push、未合并。

## 反证 / 变异测试

未做，且本轮不做代码变异。可信性保障措施为：每态记录用户确认文本哈希、命令开始/结束 UTC 时间、完整 stdout+stderr、38 个已跟踪 `.cs/.ps1/.cmd` 运行前后哈希、`Voltide-Test.exe` 运行前后 SHA-256，以及 Git status / diff stat 前后快照；若共享 exe 重建则建立新的分段，不跨二进制做逐帧差分。旧分段 N-A 至 N-E、新分段 `N-D-rebaseline` 至 `N-G-rebaseline-full` 以及失败/部分尝试均由 `verify-evidence.sh` 自动逐项核验。`PNP_ALL_COUNT 25` 仍含历史条目，不当作当前可打开 HID 接口；N-G-full 的 `PNP_PRESENT_COUNT 1` 与 `HID_NUPHY_COUNT 0` 用来反证整机断开成立。

## 未验证项

1. BLE `0x2A19` 今天是否仍可读：**N-A / N-B / N-C 实时读到 `2A19=64` / 100%**；N-D / N-E 蓝牙断开时 `raw 2A19=64` 只是缓存，`percent=null`，不作为本轮读数。
2. 2.4G / 有线配置口今天是否仍全零：**N-D 验证 2.4G 全零；N-E 验证 `2620 mi_03` 与 `1030 mi_03` 两个配置口都全零**（`mode=0`，profile 0–3 和单字节电量均为零）。
3. 插线时 HID / BLE 是否新增接口、是否改变数据连接：**N-E 插线后新增 `19F5:1030` 有线 HID 卡**，2.4G dongle 卡仍在，BLE 仍断开；N-B 当时未拨有线档位，所以没出现该接口。插线不自动把数据连接改成有线，产品「插线即充电」口径不变。
4. 同一物理键盘今天是否出现多张卡：**N-D 为 1 张 HID + 1 张 BLE；N-E 为 2 张 HID + 1 张 BLE**；N-A/B/C 只有 1 张 BLE。双通道/多卡方案仍不裁决。
5. 休眠 / 断开时通道是否消失、缓存值是否仍出现：**N-G-rebaseline-full 已验证整机断开成立**：HID 卡消失、`HID_NUPHY_COUNT=0`；BLE 卡 `Disconnected/Sleeping`，`raw 2A19=64` 为缓存且 `percent=null`，缓存值不展示。
6. 纯有线本轮能否读到可信百分比：**N-F-rebaseline-retry 已验证不可读**：`percent=null`、`error=电量不可读（该通道返回空值）`，`charging=True/chgKnown=False` 只是现有字段分支，不补旧值。
7. 官方前端 `getBatteryState()` / `BatteryStateReport` 与真机帧之间的对应：本轮不探索、不补协议常量。
8. `ChargingKnown=False` 与「插线即充电」产品文案的字段落地：本轮只验收、不写实现，需后续用户裁决与实现 PROMPT。

## 遗留

- 本轮范围内完成：不再要求用户切换硬件状态；报告、证据、自动核验与清单已收口。
- 共享工作树仍有多彩的四个 `src` 未提交修改，CRLF 门禁如实保留；本轮不修、不撤销、不提交。
- 双通道卡片方案仍待用户裁决；N-D 出现 1 张 HID + 1 张 BLE，N-E 出现 2 张 HID + 1 张 BLE，N-G-full HID 消失、仅 BLE 休眠卡，报告只记录事实，不替用户选 A / B。
- 换货后不再能补的真机帧已在「仍缺证据清单」中明确列出；实现 PROMPT 与双通道裁决不属于本轮。

## 换货后可用证据清单

1. `PROMPT.md`：本轮目标、产品裁决、动作顺序、允许写入清单与停止条件。
2. `evidence/00-build.txt`：2026-11-05 当前共享工作树一次编译的完整输出、退出码、产物路径与大小。
3. `evidence/00-git-gates.txt`：四条 Git 门禁的完整输出、退出码与 CRLF 差异原文。
4. `evidence/00-shared-worktree-change.txt`：N-A 后共享测试版 / 源码变化、停止条件 3 的实测数字、冻结回复与更正说明；换货后可用它解释为什么证据分两段。
5. `evidence/00-new-baseline-N-B.txt`：多彩明确冻结后当前 exe / 源码哈希与门禁，定义 N-B 起的新基线。
6. `evidence/probes/`：本轮只读探针、语法检查脚本、逐态采集包装脚本，可据此复现采集方式。
7. `evidence/N-A.*`：旧二进制段的 N-A 用户确认、完整控制台输出、PnP/HID 枚举、BLE 字段与可信性哈希；本态没有 `0x04/0x05` 原始帧。
8. `evidence/N-B.*`：新二进制段的 N-B 用户确认、冻结恢复说明、完整控制台输出、PnP/HID 枚举、BLE 字段与可信性哈希；本态没有 `0x04/0x05` 原始帧。
9. `evidence/N-C.*`：新二进制段的 N-C 用户原话、N-B 物理状态补充说明、完整控制台输出、PnP/HID 枚举、BLE 字段与可信性哈希；本态没有 `0x04/0x05` 原始帧。
10. `evidence/N-D.*`：新二进制段的 N-D 用户确认、完整控制台输出、PnP/HID 枚举、BLE 断开/缓存字段，以及 `19F5:2620 mi_03` 的 `0x04/0x05` 原始请求与回复帧（profile 0–3 全零）。
11. `docs/sessions/2026-11-05-node75-reverse/REPORT.md`、`DECISION.md`：静态逆向线索与已裁决产品语义，但只能作为线索 / 口径，不是本轮真机帧。
12. `docs/logs/2026-11-04-nuphy-charging.md`、`docs/bugs/known-issues.md`：2026-11-04 的既有真机报文与 KI-01/02/07/08/09 对照，明确标注为历史证据。
13. `evidence/00-verification.txt` / `evidence/00-verification-manifest.sha256`：逐项核验结果与文件哈希清单；换货后可据此快速复查证据完整性。
14. `evidence/probes/verify-evidence.sh`：最终只读核验脚本；覆盖旧分段、失败尝试与新分段，不执行硬件采集。
15. `evidence/N-E.*`：N-E 用户确认、完整控制台输出、PnP/HID 枚举、两个 65 字节配置口的 `0x04/0x05` 原始帧（全零）、HID/BLE 字段与可信性哈希。
16. `evidence/00-exe-change-after-N-E.txt`：N-E 采集窗口、N-E exe 哈希、采集后新 exe `9c1fe05e…` 的 mtime/size、源码未变与重基线决定的完整留证。
17. `evidence/N-D-rebaseline.*`：新基线 `9c1fe05e…` 的 N-D 重新确认、完整 `--test`、PnP/HID 枚举、`0x04/0x05` 全零帧、上下文与哈希；旧 N-D 未被覆盖。
18. `evidence/probes/capture-state-rebaseline.sh`：支持 `PREFIX` 的采集脚本，用 `N-D-rebaseline.*` 输出，不改原 `capture-state.sh`。
19. `evidence/N-E-rebaseline.*`：新基线的 N-E 重新确认（含「慢电量」「满」用户观察）、完整 `--test`、两个配置口全零帧、HID/BLE 字段与哈希；旧 N-E 未覆盖。
20. `evidence/N-F-rebaseline.*`：第一次 N-F 尝试，因拔错设备仍枚举 `2620` + `1030`；保留为失败尝试，不作为 N-F 结论。
21. `evidence/N-F-rebaseline-retry.*`：纠正后纯有线成立；只有 `19F5:1030` 有线 HID 卡 + 离线 BLE，`2620` 仅历史条目；配置口全零、电量不可读。
22. `evidence/N-G-rebaseline.*`：N-G 部分尝试；BLE 卡 `Disconnected/Sleeping`、缓存不展示，但有线 HID 仍 `online=True`，证明整机休眠未成立。
23. `evidence/N-G-rebaseline-full.*`：用户拔线后的整机断开；HID 卡消失、`HID_NUPHY_COUNT=0`，BLE 卡保留为 `Sleeping` 且缓存不展示，整机断开成立。

## 仍缺证据清单

1. 真实设备更换后无法在本机复现的旧分段 A–E 与新分段 N-D-rebaseline 至 N-G-rebaseline-full 的全部真机帧；本轮已留存完整 `--test` / 探针输出，但换货后不能再补同类帧。
2. 官方 `getBatteryState()` / `BatteryStateReport` 与真机帧之间的对应；本 PROMPT 不授权运行官方 exe、抓包或补协议常量。
3. HID/BLE 双通道卡片「一张卡 / 两张卡」的产品裁决，以及 `ChargingKnown=False` 与「插线即充电」文案的字段落地；本轮只记录事实，不替用户裁决、不写实现。

## 验证记录（verification-loop）

- 只读核验脚本 `evidence/probes/verify-evidence.sh` 已覆盖旧分段、失败尝试与新分段；最终 `VERIFICATION_EXIT=0`、`CHECKS_PASS=152`、`CHECKS_FAIL=0`、`MANIFEST_LINES=78`、`MANIFEST_VERIFY_EXIT=0`、`Overall: READY（本轮范围内完成）`。完整逐项结果在 `evidence/00-verification.txt`，完整性清单在 `evidence/00-verification-manifest.sha256`。该脚本不跑 `--test`、不重编译、不调用官方 exe、不抓包、不执行硬件采集。
- 构建：使用 13:06 一次 `build.ps1` 记录（`BUILD_EXIT=0`），本轮收尾未重跑；后续两次 exe 重建均由多彩会话完成，源码未变，并以 `00-new-baseline-N-B.txt` / `00-exe-change-after-N-E.txt` 分段留证。
- 证据范围：旧分段 N-A（旧二进制 `cb29545a…`）、N-B/N-C/N-D/N-E（`1239180982…`），新分段 N-D-rebaseline / N-E-rebaseline / N-F-rebaseline / N-F-rebaseline-retry / N-G-rebaseline / N-G-rebaseline-full（`9c1fe05e…`）；共 11 份采集证据均逐项核验 `TEST_EXIT=0`、`PROBE_EXIT=0`、`SOURCE_HASHES_UNCHANGED=YES`、`TEST_EXE_UNCHANGED=YES`、`EVIDENCE_RELIABLE=YES`，确认文件哈希与各自 context 一致，源码/脚本哈希清单各 38 行。
- 已跟踪文件：`.cs=34`、`.cs+.ps1+.cmd=38`；`src/**/*.cs` 旧 glob 为 33，是因为漏掉 `src/Program.cs`，报告中已改正说明。HEAD 仍为 `9821967`，无 staged、无 merge；已跟踪 diff 仅 4 个多彩既有 `src` 文件，本会话未改源码。
- 独立只读审查：`code-reviewer` 与 `security-reviewer` 均未发现 CRITICAL；此前共同指出的 1 个 HIGH（核验脚本可能调用采集脚本）已修复为静态门禁，并保留 MEDIUM/LOW 作为已知限制：`EVIDENCE_RELIABLE` 只表示哈希稳定、不表示测试成功；采集/探针脚本固定 `exit 0`；`Assembly.LoadFrom` 未内建哈希白名单；`0x04/0x05` 通过 HID `Write`/`SetOutputReport` 发送，协议语义是查询但 Node 75 是否严格只读未验证；Dispose 空 catch；N-B 确认文件采集后被追加又恢复，当前哈希与 `N-B.context` 一致。
- 最终结论：本轮范围内完成；不再碰硬件；未改源码、未重编译；旧分段与新分段不做跨二进制逐帧差分。

## 建议下一轮实现 PROMPT 的重点（不启动实现）

1. 等本 REPORT 补齐逐态证据、并由用户裁决双通道卡片后，再写实现 PROMPT；当前不预写实现指令。
2. 实现 PROMPT 应把「本轮 --test」「本轮只读探针」「2026-11-04 既有报文」「官方前端静态线索」分层列清，禁止把后者升级成协议已验证。
3. 实现 PROMPT 应沿用「插线即充电」「按证据区分」产品口径，继续禁止改 `0x04/0x05/stride 64/+32` 常量，直到出现用户授权且有真机帧的新验收轮次。
