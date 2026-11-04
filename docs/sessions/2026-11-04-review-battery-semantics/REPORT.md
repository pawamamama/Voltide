# REPORT · 2026-11-04 · 合并后电量/状态语义审查与修复

## 结论

完成。基线 `926fb37` 上审查了 11 个文件，修复 20 个真实问题：17 个代码修复
commit（3 个 commit 各含两处同源问题），另有 KI-14 与会话记录等文档提交。最终
`build.ps1` 退出 0，`Voltide-Test.exe --test` 退出 0、`devices: 5`，状态输出与
真机一致；合并逻辑用反射探针 9/9 通过。未 push、未合 main、未动主工作区。

真实 bug 里最值得注意的两条：

1. **Delux 2.4G 心跳缺失时，接收器缓存值会被当成实时值**（HIGH）。心跳只处理了
   “链路为 0”，没处理“根本没读到心跳”，而接收器会永远回放最后一次 0x1A。
2. **ZD-S32 会把任意一个活跃 XInput 槽位认成自己**（HIGH）。它注册在
   `XInputProvider` 之前，一旦认领，`DeviceManager` 就丢掉那支手柄自己的卡片。

## 根因与修复

### ZD-S32 BLE（5 个 commit）

| commit | 根因 | 修复 |
|---|---|---|
| `b675718` | 通知帧只要求 ≥3 字节；3 字节回显 `[03 87 sn]` 会把序号当百分比 | 只接受 `[04 87 pct sn]`，handler 与 `Parse()` 同时收紧；`NotifySink.Frame` 加 `volatile` |
| `237449f` | 订阅/写入/异常失败返回 `Online=false, Sleeping=false`，被 `MainForm` 过滤，而它已占用 XInput 的卡 | 失败一律 `Sleeping=true`，保住手柄唯一卡片 |
| `e14aa5a` | 缓存只按“是否充电”区分，换手柄/换槽位会继承旧值；扫描结果跨线程无发布 | 缓存绑定设备 Id；`Found` 改 `volatile`，结果在锁内读取 |
| `63ea646` | 任意单个 XInput 槽位都被当成 ZD；有保存地址时会把别人的手柄显示成 ZD | 只有 ZD USB 集合（11C0:5505）或本次扫描真的看到广播才认领；扫描失败不再回退保存地址 |
| `f9a842f` | 每次读取只释放 `BluetoothLEDevice`，`GattDeviceService` 留给 GC | 在同一 `finally` 里释放，in-flight 时跳过（避免阻塞刷新） |

### Delux（2 个 commit）

| commit | 根因 | 修复 |
|---|---|---|
| `857ab1d` | `TryHeartbeat` 返回 false 时继续查询；接收器缓存应答能通过全部校验 | 没读到心跳即 `Sleeping=true`、不报百分比 |
| `24c00ce` | 全零首帧在有线通道也被标休眠 | 有线改 `Online=true + 充电推断`；无线保持休眠 |

### AULA（1 个 commit + 1 条文档）

| commit | 根因 | 修复 |
|---|---|---|
| `b02d613` | 高半字节只有 0/1 被实测；其他值被当成 `Charging=false` 且 `ChargingKnown=true` → “电池放电中”；无效回复还丢卡 | 未确认档位 `ChargingKnown=false`；回复无效时 `Online=true` 保卡 |
| `05977f6` | `258A:010C` 是无型号信息的通用键盘 ID | 登记 KI-14，不凭猜测加过滤 |

### Bluetooth（2 个 commit）

| commit | 根因 | 修复 |
|---|---|---|
| `8be55f6` | 任何缓存值都被当成“链路断开”，连接仍在但实时读失败时卡片消失 | 用读取前的 `ConnectionStatus` 区分：连接中保卡（无百分比），断开才走未连接语义 |
| `8bb2997` | 同一“链路断开”在两条路径上一个丢卡、一个保卡 | 统一 `Sleeping=true`：保卡、上次值灰显、不展示缓存值；同步 providers.md 与 KI-09 |

### NuPhy / XInput / Core（各 1 个 commit）

| commit | 根因 | 修复 |
|---|---|---|
| `a5fd03d` | 注释说 dongle 的 mode=0 不代表有线，代码仍把 0 折进 `wired`；有线读不到电量时不标充电 | dongle 不再因 mode=0 判有线；真实有线读不到时显示“充电中 · 读不到” |
| `10674cc` | type 2/3 只表示“用电池”，XInput 没有充电位，却显示“电池放电中” | `ChargingKnown=false` → “充电状态未知” |
| `f22dbdb` | provider 抛异常时兜底 `Online=false, Sleeping=false`，卡片静默消失 | 兜底改 `Sleeping=true`，异常文本仍进 `--test` |

### 卡片 / 托盘合并（4 个 commit）

| commit | 根因 | 修复 |
|---|---|---|
| `2d0546e` | `LooseKey` 剥掉所有末尾数字，`G304`→`logitechg`、`DeathAdder V2`→`razerdeathadderv`，不同型号被判成同一设备 | 只剥分隔符后的实例后缀（`-1`、` 2`） |
| `957886e` | 面板合并了双传输，托盘仍按原始快照出行，同一设备两行 | 托盘复用 `CollapseTransports` |
| `b86dab4` | 两支 Xbox 手柄 Brand/Model 相同，有线+无线时被“有百分比者胜”合成一张 | XInput 卡片不参与合并（幽灵槽位由 provider 自己过滤） |
| `05546f8` | 有线设备无百分比且有上次值时，托盘只显示旧值，不显示“充电中” | 充电状态优先于旧值 |

## 证据

构建（最终）：

```
Compiling GUI (34 files)...
Compiling console test build...
GUI  -> ...\Voltide.exe   (158,720 bytes)
Test -> ...\Voltide-Test.exe  (158,720 bytes)
BUILD_EXIT=0
```

`Voltide-Test.exe --test`（最终，真机）：`devices: 5`、`TEST_EXIT=0`

| 设备 | online | sleeping | percent | charging | chgKnown | detail / error |
|---|---|---|---|---|---|---|
| AULA F87 Pro（有线） | True | False | null | True | False | USB 有线 · 仅充电状态 / 有线模式不提供电量 |
| NuPhy Node 75 LP（2.4G） | True | False | null | False | True | 2.4G / 电量不可读（该通道返回空值） |
| Node 75 LP-1（BLE 断开） | False | **True** | null | False | False | 蓝牙 / 蓝牙未连接，缓存值不展示 |
| 致动超级传奇S（BLE 有线） | True | False | 100% | True | False | BLE 有线充电 / （空） |
| Delux M700 Pro+（有线） | True | False | null | True | False | USB 有线 · 充电中 / 有线模式读不到电量 |

合并逻辑反射探针（针对最终 `Voltide.exe`，`PROBE_EXIT=0`，9/9 PASS）：

```
PASS Node 75 LP (HID)          node75lp
PASS Node 75 LP-1 (BLE)        node75lp
PASS AULA F87 Pro-1 suffix     aulaf87pro
PASS G304 vs G502 differ       logitechg304 | logitechg502
PASS Razer V2 vs V3 differ     razerdeathadderv2 | razerdeathadderv3
PASS NuPhy HID + sleeping BLE -> one row
PASS G304 live + G502 unreadable -> two rows
PASS two live identical mice -> two rows
PASS two Xbox pads (wired + wireless) -> two rows
```

探针位于系统临时目录（`%TEMP%\voltide-loosekey`），未进仓库。

过程中观察到一次 ZD BLE `服务枚举失败（无结果）`，数秒后复跑恢复为
`04 87 64 01 / 100%`；属链路偶发，非本次改动引入（改动前后读路径未变）。

## 独立审查发现与处置

`code-reviewer` 只读审查（基线 `926fb37` → 工作树）报 0 CRITICAL / 2 HIGH /
6 MEDIUM / 5 LOW。处置：

- HIGH 1（Delux 缓存当实时）→ `857ab1d`
- HIGH 2（ZD 抢占他人 XInput 卡）→ `63ea646`
- MEDIUM 3（XInput 未知充电态）→ `10674cc`
- MEDIUM 4（两支 Xbox 手柄被合并）→ `b86dab4`
- MEDIUM 5（AULA 通用 258A 认领）→ 只记录 KI-14：实测产品串是通用
  “Gaming Keyboard / BY Tech”，没有安全的名称过滤依据
- MEDIUM 6（蓝牙断开语义相反）→ `8bb2997`
- MEDIUM 7（GattDeviceService 未释放）→ ZD 已修（`f9a842f`）；
  `BluetoothBatteryProvider` 未改，见「剩余风险」
- MEDIUM 8（托盘旧值压过充电）→ `05546f8`
- LOW 9（NuPhy 有线不显示充电）→ `a5fd03d`
- LOW 10（Delux 有线全零标休眠）→ `24c00ce`
- LOW 11（XInput 幽灵过滤可能误删闲置蓝牙手柄）→ 需真机，未改
- LOW 12（静默吞异常）→ Read 兜底已修（`f22dbdb`）；`Discover` 的
  `catch { continue; }` 保留，见「剩余风险」
- LOW 13（所有已配对 BLE 设备建卡）→ 既有设计（KI-09），未改

## 门禁数字

- 构建：成功（两次最终验证均为退出码 0）
- 无硬件测试：`devices: 5`，无新增异常，退出码 0
- 合并逻辑探针：9/9 PASS
- 代码规范：改动文件均 < 800 行（`ZhidongBleProvider.cs` 779、
  `MainForm.cs` 1583 为既有 UI 文件、`BluetoothBatteryProvider.cs` 555）
- C# 5：全部经 `csc.exe` 实际编译，未使用禁用语法
- 工作区：干净；17 个代码修复提交 + 文档提交，全部在
  `claude/strange-varahamihira-030baa`（完整清单：`git log --oneline 926fb37..HEAD`）

## 未验证项（需要硬件 / 用户操作）

1. **Delux 2.4G 真实回放**：拔掉鼠标电源后心跳从 FF→00、以及“心跳丢失”分支的
   实际显示。当前设备只有有线 2289。
2. **AULA 接收器 + 有线同时在线**：是否会按 `_wired` 进入“仅充电状态”、
   以及这是否符合产品预期（当前设备只有 258A:010C）。
3. **Bluetooth “连接中但实时读失败”**：只有断开状态可复现；连接中的失败路径
   仅静态审查。
4. **ZD 换手柄 / 换槽位**：缓存按 Id 隔离已改，但没有第二支手柄实测；
   进程内 30 分钟 `_known` 复用窗口未缩短。
5. **UI 截图**：卡片与托盘的最终文案（“充电中”、灰显旧值、休眠）未截图；
   托盘布局改动只经编译验证。
6. **双手柄**：XInput 合并豁免按逻辑验证，未接第二支手柄。
7. **经典 Xbox 连接**：ZD 按需 BLE 查询对经典链路的影响未在本轮复测
   （代码路径未改，仍按需连接/断开）。

## 剩余风险

- `BluetoothBatteryProvider` 的 `GattDeviceService` 仍未显式释放；每次刷新由 GC
  兜底。改动需要把 100+ 行的早退路径包进 `try/finally`，无硬件时风险高于收益。
- `DeviceManager.RefreshCore` 对 `Discover()` 的异常仍是 `catch { continue; }`，
  整个 provider 的设备会静默消失；没有日志设施可挂错误。
- ZD 的 `_known` 地址在进程内复用 30 分钟；运行中把 ZD 换成另一支手柄时，
  最长 30 分钟内仍可能误认领（启动路径已修）。
- NuPhy 把“满电”推断为充电（`pct>=100`）+ `ChargingKnown=false`，UI 规则会显示
  “电池充电中”；这是既定产品决策，未改。
- AULA 有线 `258A:010C` 的通用匹配（KI-14）；`MchoseProvider` 存在与 AULA
  相同的“未知充电档位→放电中”问题，不在本轮范围，未改。
- `TrayApp.RefreshNow` 的 `_refreshing` / `_refreshQueued` 是两个线程共享的普通
  `bool`，没有锁或 `volatile`。极端时序下可能丢掉一次手动刷新（下一次定时刷新
  会补上）；影响小，本轮未改。

## 遗留 / 建议下一轮

1. 接回 Delux 2.4G，验证心跳丢失与 FF→00 两种状态的实际输出。
2. 若有第二支 Xbox 手柄，验证 `b86dab4` 与 `63ea646` 的双手柄场景。
3. 统一修复 `MchoseProvider.TryParseBattery` 的未知充电档位语义（与 `b02d613` 同型）。
4. 给 `BluetoothBatteryProvider` 的 service 生命周期做一次有硬件在旁的重构。
5. 若产品接受 `--test` 增加更多字段，可把 `Detail` 中的“缓存/实时”也单独输出。
