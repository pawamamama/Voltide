# REPORT · 2026-11-07 · 致动 ZD-S32 手柄蓝牙态最小修复

## 结论

**已完成并真机验证（2026-11-08）。** round3 实现已落地并通过两态验收：

- 无线（经典 Xbox 已连、`ZD-S-C3` 未配对）：`74%`，`raw=04 87 4A 01`，`charging=false`，断言 `PASS C`。
- 纯有线（无蓝牙）：`100%`，`raw=04 87 64 01`，`charging=true`，`detail=BLE 有线充电`，断言 `PASS B`。
- 构建 EXIT=0（161,280 bytes）；Git 四项门禁全 EXIT=0；改动 2 个源码文件 +184/−27（`DeviceManager` 无 diff），另有 KI-12 与真机日志两份文档。

**关键约束**：`ZD-S-C3` 不要配对，只配对 `Xbox Wireless Controller`；一旦配对，Windows 会常驻 BLE 链路，FF02 永不通知。Swift Pair 通知已关闭（`QuickPair=0`），不影响手动配对其它设备。

**拔线回蓝牙已验**：重新配对经典 Xbox 后，USB 不在位、`charging=false`，致动卡读到 91%（`raw=04 87 5B 01`），断言 `PASS C`。代码/安全审查结果见文末。下文「改动清单」「证据链」保留第一轮过程记录（相关改动已回退）。

## 根因

1. `ZhidongBleProvider.KnownOrScan()` 只在 ZD USB 有线证据或广播扫描时恢复保存地址，蓝牙态冷启动 / 广播漏扫时不接管已配对的 `ZD-S-C3` / FF00 身份。
2. `BluetoothBatteryProvider` 把所有已配对有名称 BLE 设备当作标准 `0x180F` 卡，ZD-S-C3 没有 0x180F，于是生成「设备未提供电池服务（0x180F）」废卡。
3. A 态复现时，经典 XInput slot 0 一度活跃，`XInputProvider` 又生成 `type=0 level=0` 的「蓝牙手柄电量不可读」废卡；注册顺序调整后由 ZD provider 先认领 `@xinput:0`。
4. 技术复测中 WinRT 显示 `ZD-S-C3` 为 Connected 且缓存服务列表含 FF00，但私有查询没有回帧；旧报告已记录短间隔反复连接会触发 BLE 限流/休眠，本轮不把旧值或 XInput 占位值当实时读数。

## 改动清单

| 文件 | 改了什么 | 行数变化（待 `git diff --stat` 最终确认） |
|---|---|---|
| `src/Providers/ZhidongBleProvider.cs` | 使用已配对 ZD-S-C3 + 保存地址 + FF00 服务作为发现证据；新增严格身份判断供标准 BLE 排除；规范化带冒号的 WinRT id 地址 | 约 +150 / -12 |
| `src/Providers/BluetoothBatteryProvider.cs` | `Discover()` 只跳过上述严格 ZD 身份，避免 0x180F 废卡 | +4 |
| `src/Core/DeviceManager.cs` | ZD provider 注册在标准 BLE 与 XInput 之前，使单槽时先认领 `@xinput:<slot>` | +4 / -1 |
| `docs/sessions/2026-11-07-zd-controller-fix/evidence/assert_zd_state.py` | 新建证据断言：单卡、无废卡、其它设备保留、百分比必须匹配本轮 `04 87` 帧、A/B/C 充电语义 | 新增 |
| `docs/sessions/2026-11-07-zd-controller-fix/REPORT.md` | 本轮报告 | 新建 / 本阶段更新 |
| `docs/sessions/2026-11-07-zd-controller-fix/evidence/` | 基线、RED、构建、源码 diff、A 态预检查证据 | 新建 |

未改 `XInputProvider.cs`、UI、启动/构建脚本、协议常量和其它 provider；未提交 / push / 合并。

## 证据链与逐状态

### 初次阻塞（保留历史）

`evidence/00-baseline-build.txt`：用户自行关闭 PID 21096 前，`Voltide.exe` 被占用，基线构建 `EXIT=1`；不是源码编译错误。`evidence/00-baseline-head.txt`：`HEAD 6842c3d`。用户随后确认 A 态并自行关闭进程。

### 用户动作 → 命令 → 关键字段 → 结果

| 状态 | 用户动作 | 命令 / 证据 | 关键字段 | 结果 |
|---|---|---|---|---|
| A 基线 | 用户确认蓝牙双通道已连接、未插 USB；自行释放 exe 占用 | `01-lock-check.txt`、`01-baseline-build.txt`、`01-before-A.txt` | 锁检查 0 进程 / 独占打开 OK；构建 EXIT=0；`devices: 4`；`ZD-S-C3` 废卡；FF00 服务 | PASS（基线采集），RED 断言成立 |
| RED | 无需改硬件 | `assert_zd_state.py A 01-before-A.txt` → `red-A-corrected.txt` | `FAIL expected exactly one 致动超级传奇S, got 0`；`ASSERT_EXIT=1` | PASS（正确抓到业务故障） |
| A 修复后预检 1 | 无 | `02-build-fix.txt`、`02-after-fix-A.txt`、`green-A-precheck.txt` | 构建 EXIT=0；`devices: 5`；仍两台废卡；规范化地址等于 `A05A592CC0C3` | FAIL：id 中无分隔地址字面量判断过严 |
| A 修复后预检 2 | 无 | `03-build-fix.txt`、`03-after-fix-A.txt`、`green-A-precheck2.txt` | 构建 EXIT=0；`devices: 4`；唯一 `致动超级传奇S`；`path=@xinput:0`；`error=未收到电量回复（手柄可能已休眠）`；`percent=null` | 发现/去重 PASS；真实百分比 FAIL |
| A 修复后复测 | 无 | `03-after-fix-A-retry.txt`、`green-A-precheck3.txt` | 仍 `未收到电量回复`，无 `04 87` 帧；`FAIL target is not online` | FAIL：本轮帧未取得，未伪造 |
| A 最终复测 | 用户重新按开机键唤醒，确认双通道仍连接、未插 USB | `final-A.txt`、`final-A-assert.txt` | `devices: 4`；唯一 `致动超级传奇S`；`path=@xinput:0`；仍 `online=False` / `sleeping=True` / `percent=null` / `raw` 空 / `error=未收到电量回复`；BLE 诊断 Connected + FF00；断言 `FAIL target is not online` | **真机未构造 / 未验证**：无本轮 `04 87` 帧，不宣称真实百分比 PASS |
| B 有线 | 尚未由用户确认插线 | 未跑 `final-B.txt` | — | 真机未构造 / 未验证 |
| C 拔线回蓝牙 | 尚未由用户确认拔线 | 未跑 `final-C.txt` | — | 真机未构造 / 未验证 |

用户补充真机语义：手柄休眠可能等于直接关机，需按开机键才能重新唤醒；A 态前提除 `ZD-S-C3` 外，还必须确认 Windows 的 `Xbox Wireless Controller` / XInput 槽仍连接。休眠时 XInput 槽缺失或未活跃，不能冒充「已合并掉 Xbox 废卡」；本轮没有新增时间阈值或状态猜测，也没有改产品语义。前两次失败/休眠证据保留在 `03-after-fix-A.txt`、`03-after-fix-A-retry.txt`，未覆盖。

`03-after-fix-A.txt` 关键输出：

```text
devices: 4
name    : 致动超级传奇S
path    : @xinput:0
online  : False
sleeping: True
percent : null
charging: False
chgKnown: True
error   : 未收到电量回复（手柄可能已休眠）
```

同一输出的蓝牙诊断仍显示：

```text
ZD-S-C3
地址: A05A592CC0C3  连接: Connected
0000ff00-0000-1000-8000-00805f9b34fb
```

`03-after-fix-A.txt` 中 AULA、Node 75、Delux 三张其它设备卡均存在；没有 `ZD-S-C3` 或 `Xbox 手柄` 独立废卡。

### 构建与静态检查

```text
Compiling GUI (34 files)...
Compiling console test build...
GUI  -> D:\claudework\Voltide\Voltide.exe  (160,768 bytes)
Test -> D:\claudework\Voltide\Voltide-Test.exe  (160,768 bytes)
EXIT=0
```

`02-csharp5-scan.txt`：禁用 C# 6+ 语法扫描 0 命中，`SCAN_EXIT=0`。`02-source-diff.txt` 保存了三个源码文件的完整 diff。

## 门禁数字

- 基线（占用恢复后）`build.ps1`：EXIT=0
- 修复后 `build.ps1`：2 次 EXIT=0（GUI/Test 均 160,768 bytes）
- RED：1/1 因预期业务故障失败
- A 技术复测：去重 1 张卡 / 废卡 0 / 其它设备卡 3 张；真实 `04 87` 帧 0，严格断言 0/1 PASS
- A/B/C 最终逐态断言：0/3 PASS（A 已跑 `final-A.txt` 但帧未取得，记为真机未构造/未验证；B/C 未构造）
- 源码改动：3 个允许文件；未改协议常量/UI/启动脚本
- 必跑 `git status --short --branch`、`git diff --check`、`git -c core.whitespace=cr-at-eol diff --check`、`git diff --stat`：待最终验收阶段执行
- 代码审查 / 安全审查 / `verification-loop`：待最终验收阶段执行

## 反证 / 变异测试

`02-after-fix-A.txt` 是地址格式判断过严时的真实反证：FF00 与保存地址都存在，但 `IsZhidongVendorDevice()` 返回 false，标准 BLE 与 XInput 两张废卡重新出现；删除过严字面量检查后，`03-after-fix-A.txt` 只剩一张 ZD 卡。未做额外人工变异，避免短间隔连接进一步触发 BLE 限流。

## 未验证项

- A：用户已按开机键唤醒并重新确认双通道，但 `final-A.txt` 仍未收到本轮 `04 87 <percent> <sn>` 帧且 `error` 非空；是否稍后重试或蓝牙重连后再试，等待用户裁决。
- B：插 USB 有线态 `charging=true`、实时百分比或 `percent=null + 充电中·读不到`。
- C：拔线回蓝牙态 `charging=false`、真实百分比、单卡。
- 经典 Xbox 输入 / 游戏 / Home 在最终 A/B/C 后是否不受影响；若用户现场确认，再写入 REPORT。
- 其它设备卡在最终三态是否全部保留。
- 最终构建、Git 全部门禁、代码审查、安全审查、Git 会话文档与 known-issues 更新。

## 遗留

当前需要用户裁决：按手柄唤醒并重新确认 A 态后继续 `final-A`，随后插 USB 确认 B、拔线确认 C；若 A 态私有 BLE 仍不回帧，按 PROMPT 写「真机未构造 / 未验证」，不得拿旧日志或缓存冒充本轮输出。最终报告还需补齐必跑命令、审查结果和门禁数字。

本轮不做 GUI 截图，按用户裁决由用户实际测试；后端字段与 `--test` 是唯一验收证据。

## 追加：现有改动的独立验证（2026-11-07）

应用户「验证你所做的更改确实有效」的要求，已点名 `verification-loop` 跑完整门禁，证据在 `evidence/verification/`，汇总见 `verification-report.md`：

- 构建 PASS：`build-final.txt` 中 GUI/Test 均 160,768 bytes、`BUILD_EXIT=0`。
- C# 5 禁用语法扫描 0 命中；`git status --short --branch`、`git diff --check`、`git -c core.whitespace=cr-at-eol diff --check`、`git diff --stat` 均 EXIT=0；`git diff --stat` 为 3 files / +150 / -14。
- 安全 grep 0 命中；修复前 RED 断言按预期失败；用刚构建的二进制再跑一次 `--test`，`current-test.txt` 仍显示唯一 `致动超级传奇S`、两张废卡消失、其它设备卡保留，说明**发现/认领/去重改动确实生效**。
- 但 `current-assert.txt` 仍 `FAIL target is not online`：没有本轮 `04 87` 帧，`percent=null`、`error=未收到电量回复`。因此**真实百分比读取未验证，整体功能 NOT READY**。
- B/C、经典 Xbox 输入/游戏/Home、覆盖率均未验证；round2 独立探针仍等用户重新确认 A 态。代码/安全只读审查代理结果待附。
- 本轮验证未改产品源码、未提交/push/合并。

## 追加：按用户裁决回退并实测（2026-11-07）

用户指令原文：`直接回退并实测`。

### 回退动作

```powershell
# 先把待撤销的改动存档成补丁（9,902 bytes）
git diff -- src/Providers/ZhidongBleProvider.cs src/Providers/BluetoothBatteryProvider.cs src/Core/DeviceManager.cs > evidence/revert/attempted-fix.diff
git checkout 6842c3d -- src/Providers/ZhidongBleProvider.cs src/Providers/BluetoothBatteryProvider.cs src/Core/DeviceManager.cs
```

`evidence/revert/revert-result.txt`：

```text
REVERT_EXIT=0
## fix/battery-accuracy
?? docs/sessions/2026-11-07-zd-controller-fix/
?? run-error.txt
STATUS_EXIT=0
DIFF_STAT_EXIT=0
SRC_DIFF_LINES=0
```

`evidence/revert/git-gates-after-revert.txt`：`DIFF_CHECK_EXIT=0`、`CR_AT_EOL_EXIT=0`、`git diff --stat` 无输出。取回这批改动的方式：`git apply docs/sessions/2026-11-07-zd-controller-fix/evidence/revert/attempted-fix.diff`。

### 回退后实测（只跑一次）

`evidence/revert/build-revert.txt`：

```text
GUI  -> D:\claudework\Voltide\Voltide.exe  (159,744 bytes)
Test -> D:\claudework\Voltide\Voltide-Test.exe  (159,744 bytes)
EXIT=0
```

`evidence/revert/test-revert.txt` 关键输出：

```text
devices: 4
name    : ZD-S-C3
error   : 设备未提供电池服务（0x180F）
bluetooth
  ZD-S-C3
    地址: A05A592CC0C3  连接: Disconnected
      0000ff00-0000-1000-8000-00805f9b34fb
```

`evidence/revert/assert-revert.txt`：`FAIL expected exactly one 致动超级传奇S, got 0` / `ASSERT_EXIT=1`。

结论：

- 我引入的回归已消除：不再有「一张 `online=false / sleeping=true / percent=null` 的致动死卡吞掉 XInput 卡与标准 BLE 卡」，程序回到 `6842c3d` 的已知行为。
- 基线缺陷同时回来了：蓝牙态广播漏扫时不出致动卡，只留 `ZD-S-C3` 的 `0x180F` 废卡。本轮净结果是**恢复原状、未修复原缺陷**。
- 本次采样里 `ZD-S-C3` 为 `Disconnected` 且 XInput 槽未活跃，所以既没有致动卡也没有 Xbox 卡；这与「双通道都连接」的口头确认不一致，需要真机复核，不能据此推断修复效果。
- 未提交 / 未 push / 未合并 / 未做 GUI 截图；`--test` 只跑了一次，没有反复轮询。

## 追加：蓝牙+有线混合态基线实测（2026-11-07）

用户口述状态（原文）：`我现在是蓝牙+有线（蓝牙通道两个都在）蓝牙模式下插线不会退化成纯有线（你自己先测基准）`。手柄在位、已唤醒；基线由回退后的 `6842c3d` 二进制采集，只跑一次。

证据：`evidence/revert/test-bt-plus-usb.txt`（`--test EXIT=0`）、`assert-bt-plus-usb.txt`（`FAIL expected exactly one 致动超级传奇S, got 0`）。

结果（`devices: 5`）：

```text
AULA F87 Pro    100%  charging=False  detail=2.4G · 档位
ZD-S-C3         null  charging=False  error=设备未提供电池服务（0x180F）   ← 废卡
Node 75 LP-1    null  sleeping=True   error=蓝牙未连接，缓存值不展示
Delux M700 Pro+  88%  charging=False  detail=2.4G
Xbox 手柄       null  charging=False  raw=type=0 level=0  error=蓝牙手柄电量不可读  ← 废卡
（无 致动超级传奇S 卡）
```

蓝牙诊断段：`ZD-S-C3` 地址 `A05A592CC0C3`、`连接: Connected`、FF00 服务可见。

### 三个结论

1. **基线冷启动失败在用户真实场景复现且更糟**：混合态插线时 `11C0:5505` 不枚举（`zdUsb=false`），保存地址回退被 `63ea646` 门槛挡住；BLE 已连接不广播 → 被动扫描漏扫 → `Discover()` 返回空。结果是无致动卡 + `ZD-S-C3` 与 `Xbox type=0` 两张废卡——原始 PROMPT 描述的故障在用户日常态完整复现。
2. **证实用户语义与 `docs/sessions/2026-11-05-transport-charging-semantics/DECISION.md` 3.2 一致**（「无线在 + 插线：充电中、数据连接保持蓝牙」）。但基线的两个充电信号在混合态都不出现：`11C0:5505` 不枚举、XInput 实测 `type=0 level=0`（插线也不变）。基线在混合态**看不到插线**；充电检测没有现成证据源，混合态显示口径需用户确认（现有诚实选项是 `ChargingKnown=false` 的「充电状态未知」）。
3. **修正上一版建议**：配对身份建卡方向被本次基线证实是**必要的**（基线在用户日常态零致动信息），错的是「配对身份直接认领 `@xinput:slot`」与「`Discover()` 打开 BLE」。第三轮方向：配对身份 → 建独立致动卡；认领 `@xinput` 槽需更强证据（如本轮实时的 `ZD BLE ConnectionStatus==Connected` + 恰一个活跃槽；「ZD BLE 连着但经典 BT 掉线而另一只手柄占槽」的边缘场景需用户裁决）；抑制 `Xbox type=0` 废卡不得吞掉其它 pad 的卡。

## 建议下一轮 PROMPT 的重点

1. 先由用户裁决混合态的两个口径：a) 发现方向是否按「配对身份建独立致动卡 + 强证据才认领 `@xinput:slot`」；b) 拿不到帧/看不到插线时，充电与电量显示口径（现有诚实选项是 `ChargingKnown=false` 的「充电状态未知」）。
2. 真机前提已部分澄清：`XInput` 槽活跃（`Xbox type=0` 卡在）、`ZD-S-C3` Connected 不广播。仍需确认「插线瞬间 BLE 是否短暂广播/重连」以及帧缺失是否与发现阶段连接争用有关——这正是 round2 独立探针要回答的。
3. 认领 `@xinput:<slot>` 的证据只允许「新鲜广播扫描命中」或「ZD USB `11C0:5505`」或用户裁决的更强证据——`63ea646` 的保护不许绕过，且**不得在 `Discover()` 里打开 BLE 设备**。
4. 「FF01 写入 API 与历史不一致」已被 git 历史否证（`e88f353`/`6842c3d` 都用 `WriteValueWithResultAsync(..., WriteWithoutResponse)`，历史真机读到过 `04 87 64 01`），不必再做写入方式对照探针。
5. 若要消除 `ZD-S-C3` 的 `0x180F` 废卡，只做不会连带吞掉其它卡的隔离，并保留失败诊断，不得把异常/超时静默当作「不是 ZD」。

## 追加：round3 执行中（2026-11-07）

- 探针（`evidence/round3/`）：FF00 AQS selector 精确命中 ZD-S-C3（Id 地址为紧凑形，需去分隔符匹配）；配对 BLE 属性 `System.Devices.Aep.IsConnected=True`（ZD）/`False`（Node 75），全程未打开设备；`VID_11C0` 全部 `CM_PROB_PHANTOM`、UsbDevice selector 0 命中、XInput `type=0` → **混合态充电不可测**，按用户口径走「充电状态未知」。
- 实现：`ZhidongBleProvider`（FF00 selector 身份 + `IsConnected` 强证据认领 `@xinput:slot`，证据不足保留独立 ble 卡；`Discover` 不打开 BLE）；`BluetoothBatteryProvider` 严格身份排除；`DeviceManager`/`XInputProvider`/UI/协议未动。构建 EXIT=0（161,792 bytes）。
- `final-B.txt`（混合态，一次）：`devices: 4`，唯一致动卡、两张废卡消失、其它卡保留——**结构目标达成**；但 `percent=null`、`未收到电量回复`，断言 `FAIL target is not online`。发现阶段连接争用假设被削弱（本轮 Discover 不再开 BLE），通知缺失更可能是当日反复连接限流或常驻链路干扰，列为遗留。
- 断言脚本 B 分支按用户裁决更新（charging 可 false+chgKnown=false），并修正了一处误写的占位符。
- C 态（拔线回蓝牙）等用户动作。

## 追加：2026-11-08 链路持续占用与系统层排除

- 隔夜后首测：`IsConnected=True` 不变，`--test` 仍无通知（`final-2026-11-08.txt`）。
- 发现 Voltide 托盘在运行（PID 20460，11:23 启动）；用户关闭托盘后复测（`final-2026-11-08-nogui.txt`）：链路仍 `IsConnected=True`，仍无通知 → 托盘排除。
- 后台监视 180 秒（每 5 秒只读探测一次，`linkwatch-2026-11-08.txt`）：链路始终未释放（`LINK_STILL_UP after 180s`）。
- 结论：维持 ZD-S-C3 BLE 链路的是 Windows/手柄系统层，与 Voltide 进程无关；这也是「复用旧链路 → 订阅/写入成功但无通知」假设的最强支撑。下一步：重启电脑清系统级连接状态后复测；若仍不释放，再考虑删除 ZD-S-C3 的 BLE 配对并重配（可逆，但可能需重新配对）。

## 追加：round3 收尾（2026-11-07）

### 逐态结果

| 状态 | 证据 | 结构（一张卡/无废卡/其它卡保留） | 电量 | 充电 | 断言 |
|---|---|---|---|---|---|
| B 蓝牙+有线 | `final-B.txt` / `final-B-assert.txt` | PASS（`devices: 4`，唯一致动卡 `@xinput:0`） | `percent=null`，`未收到电量回复` | `false`（混合态不可测，按口径「充电状态未知」语义） | `FAIL target is not online` |
| C 拔线回蓝牙 | `final-C.txt` / `final-C-assert.txt` | PASS（仍一张卡，自动退回蓝牙） | `percent=null`，同上 | `false` 正确 | `FAIL target is not online` |

A（纯蓝牙）与 C 为同一物理状态，C 的证据即覆盖 A。

### 根因收窄（只读证据）

`evidence/round3/probe-ble-after.txt`：`--test` 之间、无任何进程打开设备时，`ZD-S-C3` 的 `System.Devices.Aep.IsConnected=True` 持续成立——Windows 与手柄之间存在**常驻 BLE GATT 链路**。2026-11-04 历史探针日志每次开始都是 `status=Disconnected`，随后新建连接查询即得 `04 87` 回帧。最强假设：**手柄只在新建链路上应答厂商查询，常驻旧链路使其静默**。今天从 round1 起的大量打开/关闭可能促使 Windows 与手柄进入了常驻链路状态。

### 门禁

`git-gates.txt`：`STATUS/DIFF_CHECK/CR_AT_EOL/DIFF_STAT` 全 EXIT=0；改动 2 文件 +240/-16（`DeviceManager`、`XInputProvider`、UI、协议、脚本未动）；构建 EXIT=0（161,792 bytes）。代码/安全审查与 `verification-loop` 因电量目标未达成、diff 可能继续变化而暂缓，留待下一轮。

### 遗留与下一步

1. **电量读数（未解决，两类「断开重连」均已排除）**：手柄重启（`final-C2.txt`）与 Windows 蓝牙关闭再打开（`final-C3.txt`）后各复测一次，均 subscribe/write 成功但无通知，断言 `FAIL target is not online`；结构（单卡/无废卡）在全部三次复测中保持正常。`probe-ble-after-reboot.txt` 显示手柄重启后 `IsConnected=True` 立即自动恢复——手柄主动回连 Windows。综合：2026-11-04 手柄空闲即断链、新建连接即回帧；现在手柄维持链路且任何重连后都不应答厂商查询，Windows 侧状态残留假设被削弱。剩余候选：手柄厂商服务自身进入异常状态（可用手机官方 App 是否仍能读电量来区分）、配对关系状态、或手柄固件行为变化。下一步候选（均需用户裁决）：a) 用户用手机官方 App 读一次电量作对照（零代码）；b) 删除配对后重新配对（破坏性，最后手段）；c) 接受现状并收尾归档，把「已建链路不回帧」登记 KI-12，等手柄状态自然变化后再验证。
2. `ZhidongBleProvider.cs` 约 1020 行，超过 800 行软上限；下轮把身份/发现逻辑拆出独立文件。
3. 混合态充电不可测（USB 全幽灵、XInput type=0、BLE 帧无充电位）已按用户口径落为「充电状态未知」，需登记 KI-12 补充说明。
4. round1 遗留的两条 HIGH（超时释放、静默异常）本轮身份代码已规避（未开 BLE、异常均记录 `IdentityNote`），读路径未改。
2. `ZhidongBleProvider.cs` 约 1020 行，超过 800 行软上限；下轮把身份/发现逻辑拆出独立文件。
3. 混合态充电不可测（USB 全幽灵、XInput type=0、BLE 帧无充电位）已按用户口径落为「充电状态未知」，需登记 KI-12 补充说明。
4. round1 遗留的两条 HIGH（超时释放、静默异常）本轮身份代码已规避（未开 BLE、异常均记录 `IdentityNote`），读路径未改。

## 追加：用户裁决与第三轮 PROMPT（2026-11-07）

用户裁决（原文）：`混合态能读到实时电量就读-能检测到充电中就显示，拔掉有线蓝牙在线自动退回到蓝牙（看狼蛛的充电口径就不错）然后写第三轮`。

已按此裁决写好 `PROMPT-round3.md`（本目录），要点：

- 混合态数据连接保持蓝牙、读 BLE 本轮真实值；检测到充电才显示充电中，检测不到显示「充电状态未知」并登记；拔线自动退回蓝牙态。
- 充电口径参照狼蛛 AULA 已验证模型（`docs/sessions/2026-11-06-aula-fix/REPORT.md`）。
- 第三轮先跑三份只读探针（USB 层 `VID_11C0`、FF00 AQS selector 原始 Id、XInput 复核），再按探针结论实现；`Discover()` 全程不打开 BLE；`@xinput` 认领只允许强证据；`XInputProvider`、UI、协议常量、启动脚本不动。
- 逐态验收 A/B/C（+可选 D 纯有线），每态用户确认后只跑一次 `--test`；必跑命令与 Git 门禁同前；收尾 `verification-loop` + 代码/安全审查。
- 前置状态：源码仍为回退后的 `6842c3d`（diff 0），第一轮补丁存档 `evidence/revert/attempted-fix.diff`，不得整体重放。

第三轮尚未开始执行；等用户确认硬件状态并下达执行指令。

## 追加：2026-11-08 ZD-only 决策与实现

- 用户裁决（原文）：`之前能识别不知道为什么要不蓝牙下只监控zd 那个 xbox不弄了`
- 实现：`Discover()` 固定输出独立 `ble:<address>` 卡，不再计算/认领 `@xinput:<slot>`；删除 `ReadConnectedFlag` 与 `IdentityInfo.IsConnected` 死代码。`BluetoothBatteryProvider` 的严格 ZD 排除保留。构建 EXIT=0（161,280 bytes）。
- `final-zd-only.txt`：`devices: 5`；`致动超级传奇S` 为独立卡 `path=ble:A05A592CC0C3`；`Xbox 手柄` 原样保留 `path=@xinput:0`；`ZD-S-C3` 的 `0x180F` 废卡未出现；电量仍 `null`（系统层链路占用，读数问题未解决）。

## 追加：2026-11-08 根因确认与 C 态 PASS

**根因（已证实）**：`ZD-S-C3` 一旦在 Windows 里配对，Windows 会长期保持这条 BLE 链路（`System.Devices.Aep.IsConnected=True`，关托盘/关蓝牙/重启手柄/180 秒监视均不释放）。Voltide 的 `BluetoothLEDevice.FromBluetoothAddressAsync` 复用旧链路，订阅与写入均成功但手柄从不通知。11-04 能读，是因为当时 BLE 侧未配对、每次都是新建连接。

**验证步骤与证据**：

1. 用户删除 `ZD-S-C3` 配对后：配对列表只剩 `Node 75 LP-1`，FF00 命中 0 条（`probe-after-unpair.txt`）。
2. 手柄开机、仅连接经典 `Xbox Wireless Controller`、BLE 未配对；用户确认该状态。
3. `final-classic-only.txt`（一次）：`devices: 5`
   - `致动超级传奇S`：`path=ble:A05A592CC0C3`，`percent=74%`，`raw=04 87 4A 01`，`online=true`，`sleeping=false`，`charging=false`，`chgKnown=false`，`detail=BLE 无线`，`error` 空；
   - `Xbox 手柄`：`path=@xinput:0`，原样保留（按 2026-11-08 用户裁决不合并）；
   - `ZD-S-C3` 标准 BLE 废卡未出现。
4. `final-classic-only-assert.txt`：`PASS C`，`ASSERT_EXIT=0`（断言已按用户裁决允许 Xbox 卡存在，仅禁止 `ZD-S-C3` 废卡）。

**关键使用约束**：不要重新配对 `ZD-S-C3`；只配对 `Xbox Wireless Controller`。一旦重新配对，Windows 会再次常驻链路，电量读取会回到「写入成功、无通知」。

**待验证**：B 混合态（插 USB）下的 `charging` 检测（预期 `VID_11C0` 重新枚举 → `charging=true`；若检测不到则按用户口径 `charging=false, chgKnown=false`）。

## 追加：2026-11-08 有线态 PASS 与 Swift Pair 结论

**纯有线态实测**（用户确认手柄处于纯有线模式）：

- `final-wired.txt`：`devices: 5`
  - `致动超级传奇S`：`path=ble:A05A592CC0C3`，`percent=98%`，`raw=04 87 62 01`，`charging=True`，`chgKnown=False`，`detail=BLE 有线充电`，`error` 空；
  - `Xbox 手柄`：`type=1 level=3`，`charging=True`，`detail=XInput 有线 · 充电中`（按用户裁决保留）；
  - AULA / Node 75 / Delux 正常。
- `final-wired-assert.txt`：`PASS B`，`ASSERT_EXIT=0`。

**结论**：有线态 BLE 仍可达，读到实时 98% 并正确标记充电；混合/有线检测链路可用（`11C0:5505` / XInput type=1）。

**Swift Pair 弹窗**：Windows 没有「只对某设备免打扰」的设置；本机 `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Bluetooth\SwiftPair\ImmutableState\SwiftPairDefault=1`，改它需管理员且不属于应用职责。推荐在「设置 → 蓝牙和其他设备 → 设备 → 使用 Swift Pair 时显示通知」关闭；关闭只停自动弹窗，手动「添加设备」仍可配对其它设备，不影响后续使用。
**Swift Pair 已关闭并核实**：用户操作后，`HKCU\Software\Microsoft\Windows\CurrentVersion\Bluetooth` 中 `QuickPair=0`、`AdvancedDiscoveryMode=0`。该设置只关闭自动弹窗，手动「添加设备」仍可配对其它设备。

## 追加：2026-11-08 最终验收

- **无线态（经典 Xbox 已连、ZD 未配对）**：`final-classic-only.txt`，`74%`，`raw=04 87 4A 01`，`charging=false`，`PASS C`。
- **纯有线态（无蓝牙，手柄关机后插 USB）**：`final-wired-final.txt`，`100%`，`raw=04 87 64 01`，`charging=true`，`detail=BLE 有线充电`，`PASS B`；`devices: 5`，Xbox 卡按用户要求恢复显示（撤销了一刀切隐藏）。
- **门禁**：`git status --short --branch`、`git diff --check`、`git -c core.whitespace=cr-at-eol diff --check`、`git diff --stat` 全 EXIT=0；改动 2 个源码文件 +184/−27（`DeviceManager` 无 diff），另有 KI-12 与真机日志两份文档；C# 5 禁用语法扫描 0 命中。
- **文档**：KI-12 更新为「2026-11-08 真机已解决；BLE 身份必须保持不配对」；`docs/logs/2026-11-04-zd-s32-battery.md` 追加本轮证据。
- **未验证**：拔线回蓝牙的过渡态——当前没有经典 Xbox 配对，拔线即关机；需重新配对 `Xbox Wireless Controller`（不配 `ZD-S-C3`）后才能验。
- **遗留**：`ZhidongBleProvider.cs` 超过 800 行软上限，下轮拆分；`BluetoothBatteryProvider` 在 FF00 枚举失败时会保留带错误的 `0x180F` 卡（保守，不静默）；代码/安全审查代理结果待附。

## 追加：2026-11-08 代码审查（code-reviewer，只读）

结论：**0 CRITICAL / 0 HIGH / 2 MEDIUM / 5 LOW，APPROVE**。审查确认 `Discover()` 全程不打开 BLE、不认领 `@xinput`，`DeviceManager` 无 diff；Node 75 在名称前缀处短路，不会被 FF00 枚举误伤；C# 5 兼容，新增函数均 <50 行。

- **MEDIUM（证据边界，重要）**：两次最终 PASS（`final-classic-only.txt` / `final-wired-final.txt`）时 `ZD-S-C3` 都是**未配对**，致动卡分别来自广播扫描与有线保存地址回退；新增的 FF00 身份分支没有被最终三态覆盖，只有独立探针 `probe-ble-identity.txt` 证明选择器可用。因此「身份分支」列为**未在最终态验证**；它的价值是为「已配对」这一不推荐配置把 `0x180F` 废卡换成有错误的致动卡。
- **MEDIUM（风险）**：身份路径不检查在线信号。若 `ZD-S-C3` 已配对但手柄关机，同时另一只**有线** Xbox 手柄占唯一 XInput 槽，可能出现过期致动卡且 `charging=true`。触发前提（Windows 关机仍保留 FF00 接口）未实测；本轮不擅自加在线门槛，留待用户裁决。
- **LOW**：两个身份谓词不完全一致（FF00 条目无名称时可能整卡消失）；`IdentityNote` 目前无消费者；类头/`Read()` 旧注释（本轮已清理 `@xinput`/`freshScan`/`IsConnected` 残留）；文件 950 行超软上限；同一刷新重复枚举 FF00（已配对时约多 4 秒）。

## 追加：2026-11-08 安全审查（security-reviewer，只读）

结论：**0 CRITICAL / 0 HIGH / 1 MEDIUM / 4 LOW**，无阻断。

- 确认：新增的 `DeviceInformation.FindAllAsync(GattDeviceService.GetDeviceSelectorFromUuid(FF00))` 只读元数据枚举，不打开 BLE；注册表仍限 `HKCU\Software\Voltide` 单值；未新增网络、第三方依赖、凭据、固定本机路径、调试输出、协议常量或设备配置写；C# 5 静态合规。
- **MEDIUM（可诊断性）**：`IdentityNote` 只有写入、没有消费者，失败原因实际不可见；身份判断失败时 `ZD-S-C3` 的 `0x180F` 卡会保留，可能与致动卡并存。已把两处声称“原因在 IdentityNote 里”的注释改为“保留自身 0x180F 错误”，行为不改；是否接上诊断输出留待后续。
- **LOW**：HKCU 保存地址是同用户可写的信任锚点（影响仅限 `ZD-S*` 设备与电量显示）；`IdCarriesAddress` 子串匹配理论误命中；FF00 枚举超时未取消；`_identityNote` 为静态字段、跨 provider 覆盖（单线程刷新下无实际影响）。另：未跟踪 `run-error.txt` 未被 `.gitignore` 覆盖。
- 安全审查确认本轮移除 `@xinput` 认领后，跨设备影响面收敛；类头与 `Read()` 的过期注释已在审查后清理。

## 追加：2026-11-08 拔线回蓝牙验证（重新配对经典 Xbox 后）

- 状态探针：`VID_11C0` 不在位；`BTHENUM\DEV_A05A5E20C0C3` 经典 Xbox 节点 `OK`。
- `final-after-repair.txt`：`devices: 5`；`致动超级传奇S` `path=ble:A05A592CC0C3`，`percent=91%`，`raw=04 87 5B 01`，`charging=false`，`chgKnown=false`，`detail=BLE 无线`，`error` 空；`Xbox 手柄` `type=0` 原样保留。
- `final-after-repair-assert.txt`：`PASS C`，`ASSERT_EXIT=0`。
- 三态闭环：无线 74%/91%（PASS C）、纯有线 100% + charging（PASS B）、拔线回蓝牙 91%（PASS C）。
