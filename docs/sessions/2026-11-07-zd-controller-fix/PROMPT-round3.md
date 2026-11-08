# PROMPT · 2026-11-07 · ZD-S32 混合态发现与充电口径（第三轮）

> 本文件按用户直接指令「然后写第三轮」生成；对 `PROMPT.md` 与 `PROMPT-round2.md` 是补充，冲突处以本文件为准。
> 前置状态：三个源码文件已回退到 `6842c3d`（当前源码 diff 为 0）；第一轮改动存档 `evidence/revert/attempted-fix.diff`，**不得整体重放**。

## 用户裁决（2026-11-07，原文）

> 混合态能读到实时电量就读-能检测到充电中就显示，拔掉有线蓝牙在线自动退回到蓝牙（看狼蛛的充电口径就不错）然后写第三轮

口径拆解（与 `docs/sessions/2026-11-05-transport-charging-semantics/DECISION.md` 3.2 三态表一致）：

1. **蓝牙+有线混合态**：数据连接保持蓝牙，电量从 BLE 私有协议读本轮真实值；能读到就显示。
2. **充电显示**：检测到充电才显示「充电中」；检测不到不伪造——诚实显示「充电状态未知」（`Charging=false, ChargingKnown=false`）并登记 known-issues。
3. **拔线 → 蓝牙在线**：自动退回蓝牙态，`charging=false`，恢复真实百分比；不回显旧值。
4. **充电口径参照狼蛛 AULA 已验证模型**：`docs/sessions/2026-11-06-aula-fix/REPORT.md`（无线在+插线 → `charging=true` + 无线读数；纯有线读不到 → 只显示连接方式，不回显旧值）。

## 背景与已确认证据

- **混合态基线**（`evidence/revert/test-bt-plus-usb.txt`，`6842c3d` 二进制，只跑一次）：`devices: 5`，**无致动卡**；`ZD-S-C3` 的 `0x180F` 废卡 + `Xbox 手柄 type=0` 废卡；诊断段 `ZD-S-C3 Connected + FF00`。
- **失败链**：混合态 `11C0:5505` 不作为 HID 枚举 → `zdUsb=false`；BLE 已连接不广播 → 被动扫描漏扫；保存地址回退被 `zdUsb` 门槛挡住 → 无卡。
- **混合态充电信号现状**：`11C0:5505` 无 HID 枚举、XInput `type=0 level=0`（插线也不变）——基线看不到插线。
- **第一轮回归教训**（`evidence/round2/regression-review/regression-analysis.md`，2+2 HIGH / 0 CRITICAL）：配对身份直接认领 `@xinput:slot` 绕过 `63ea646` 保护；`Discover()` 打开 BLE 违背「发现不连接」且超时泄漏；静默吞异常；注册提前 + 排除导致死卡吞掉其它卡。
- 「FF01 写入 API 与历史不一致」已被 git 历史否证（`e88f353`/`6842c3d` 均用 `WriteValueWithResultAsync(..., WriteWithoutResponse)`，历史真机读到 `04 87 64 01`），**不做写入方式探针**。

## 目标

A 纯蓝牙 / B 蓝牙+有线混合 / C 拔线回蓝牙 三态都只出**一张** `致动超级传奇S` 卡：

- 电量：本轮 `04 87 <percent> <sn>` 真实值；读不到不回显、不伪造。
- 充电：按用户口径；混合态检测到充电才显示充电中。
- 其它设备卡（AULA / Node 75 / Delux 等）不受影响；经典 Xbox 输入 / 游戏 / Home 不受影响。

## 第一步：只读探针（先于实现，不改 src）

用户确认硬件状态后执行，全部输出存 `evidence/round3/`：

1. `probe-usb.txt`：混合态下 USB 层是否存在 `VID_11C0`（PowerShell `Get-PnpDevice` 过滤即可），同时记录 `Get-PnpDevice -Class Bluetooth` 中 ZD/Xbox 两通道状态。
2. `probe-ble-identity.txt`：新进程只读枚举（**不打开 BLE 连接**）：已配对 BLE 列表（名称/Id 原文）；`GattDeviceService.GetDeviceSelectorFromUuid(FF00)` 的 AQS 命中列表与**原始 Id 格式**（用于设计地址解析，防止把 UUID 尾部误当地址）。
3. `probe-xinput.txt`：混合态 XInput battery type（复核 `type=0`）。

探针结论决定第二步方案；若混合态确实无任何充电信号，按用户口径显示「充电状态未知」并登记 `docs/bugs/known-issues.md`（仅 KI-12/ZD 相关）。

## 第二步：实现（允许改的文件）

- `src/Providers/ZhidongBleProvider.cs`：
  - 发现 = 已配对 BLE 列表 + FF00 AQS selector 命中 + 保存地址匹配，全程**不打开 BLE 设备**、不建 GATT 连接；
  - `@xinput:<slot>` 认领证据 = 配对身份 + 下列之一：新鲜广播扫描命中 / ZD USB `11C0:5505`（HID 或探针证实的 USB 层信号）/ 探针证实的强证据（如本轮实时 `ZD BLE Connected` + 恰一个活跃槽）；证据不足时保留独立 `ble:<address>` 卡，不吞 Xbox 卡；
  - 充电判定按探针结论 + 用户口径；检测不到 → `Charging=false, ChargingKnown=false`，detail 标明蓝牙；
  - 协议常量、`03 87 / 04 87` 帧、sn 匹配、读后即断、缓存窗口一律不改；
  - 异常必须可诊断（区分枚举失败/打开失败/服务失败），不得静默当「不是 ZD」。
- `src/Providers/BluetoothBatteryProvider.cs`：仅对「严格 ZD 身份」（FF00 AQS 命中 + 地址匹配）做排除；排除逻辑失败时不得静默产生 `0x180F` 废卡——要么保留卡并报错，要么跳过并记录原因。
- `src/Core/DeviceManager.cs`：仅按实现需要最小调整注册顺序/去重，不得影响其它设备。
- `src/Interop/UsbNative.cs`（**仅当**探针证实 USB 层信号且需要它做充电判定时新建）：SetupDi 或 WinRT `UsbDevice.GetDeviceSelector` 之一，风格沿用 `HidNative.cs`，不新增程序集引用、不改 `build.ps1`。
- `docs/bugs/known-issues.md`：仅 KI-12/ZD 状态；`docs/logs/2026-11-04-zd-s32-battery.md`：仅追加本轮真机证据。
- `docs/sessions/2026-11-07-zd-controller-fix/REPORT.md`、`evidence/round3/`：新建/追加。

**禁止**：改 `XInputProvider.cs`（除非发现必须且能严格隔离，先停下问）；改 UI 绘制/启动脚本/协议常量；`Discover()` 打开 BLE；仅凭注册表地址+活跃槽认领；静默吞异常；提交/push/合并；GUI 截图。

## 逐态验收（每态用户确认后只跑一次）

| 状态 | 期望 |
|---|---|
| A 纯蓝牙 | 一张致动卡；`percent` 本轮真实值；`charging=false`；无 `ZD-S-C3` / `Xbox 手柄` 废卡 |
| B 蓝牙+有线 | 一张致动卡；`percent` 本轮真实值（读不到 → null+错误，不回显）；检测到充电 → `charging=true`；检测不到 → `charging=false, chgKnown=false`；无两张废卡 |
| C 拔线回蓝牙 | 自动退回：`charging=false`；恢复真实百分比；仍一张卡 |
| D（可选）纯有线模式 | `11C0:5505` HID 在；`charging=true`；BLE 读不到 → `percent=null` + 「充电中·读不到」语义，不回显 |

其它设备卡保留；`--test` EXIT=0；每态证据 `evidence/round3/final-*.txt` + 同一断言脚本结果。

## 必跑命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
./Voltide-Test.exe --test
git status --short --branch
git diff --check
git -c core.whitespace=cr-at-eol diff --check
git diff --stat
```

收尾点名 `verification-loop`、`/code-review` 或 `code-reviewer`、`security-reviewer`。

## 分支与版本

- 工作目录 `D:\claudework\Voltide`；分支 `fix/battery-accuracy`；源码基线 `6842c3d`（当前工作树即此状态）；版本号不改。

## 停止条件

1. 用户未确认硬件状态；
2. 探针发现混合态充电完全不可测，且用户未确认「充电状态未知」口径；
3. FF00 AQS selector 在真机不可用或 Id 无法可靠解析地址；
4. 需要改允许清单外文件或 UI；
5. 真机帧与 `04 87 <percent> <sn>` 结论冲突；
6. 用户表示不再配合。

满足任一条：写「阻塞：等待用户裁决」，附已有证据，不猜、不扩范围。

## 报告要求

按工作流 4.5 模板在 `REPORT.md` 追加本轮章节：探针结论、逐态「用户动作 → 命令 → 关键字段 → PASS/FAIL」、门禁数字、审查结果、未验证项、遗留。本轮不做 GUI 截图；后端字段与 `--test` 是唯一验收证据。
