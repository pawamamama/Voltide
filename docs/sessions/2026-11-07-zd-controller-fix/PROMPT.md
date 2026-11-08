# PROMPT · 2026-11-07 · 致动 ZD-S32 手柄蓝牙态最小修复

> 自包含指令。执行会话只看本 PROMPT、它引用的仓库文档和当前源码，不需要回翻聊天。
> **用户明确同意开工；目标是恢复「只用有线和蓝牙」时手柄可用，不重新逆向、不研究 2.4G。**

## 背景与已知事实

当前设备：致动 ZD-S32「超级传奇S」手柄。用户只用 **有线** 和 **蓝牙** 两种模式，没有 2.4G 接收器。

Windows 里同一只手柄会同时露出两套通道，不是两只手柄：

| Windows 名称 | 地址 / PnP | 作用 |
|---|---|---|
| `Xbox Wireless Controller` | 经典蓝牙 `A05A5E20C0C3`，`VID_045E&PID_02E0`，`BTHENUM\{00001124…}`，XInput slot 0 | 游戏 / Home / 实际输入输出，XInput `type=0 level=0`，无电量 |
| `ZD-S-C3` | BLE `A05A592CC0C3`，`BTHLE\DEV_A05A592CC0C3`，有 `FF00` / `FF10` / `1800` / `1801` / `180A` / `1812` | 厂商私有电量 / 配置通道，不是标准 `0x180F` |

私有电量协议已由历史逆向和真机验证，**不要重新逆向、不要抓包、不要运行官方 App**：

- 服务 `0000ff00-0000-1000-8000-00805f9b34fb`
- 写特征 `0000ff01-…`：`WriteWithoutResponse`
- 通知特征 `0000ff02-…`：`Notify`
- 查询：`03 87 <sn>`
- 回复：`04 87 <percent> <sn>`
- `percent` 是回复下标 2，0–100；`sn` 必须匹配本次查询
- 读后即断，不常驻 BLE 连接；历史实测经典 HID / Home / 游戏仍正常
- 有线：`11C0:5505` 或 XInput `type=1` 表示充电；BLE 回复没有充电位，`ChargingKnown=false` 只是协议证据字段，不覆盖产品「插线即充电」文案

## 当前故障（用户实测）

当前 `./Voltide-Test.exe --test` 把同一只手柄拆成两张废卡：

```text
name : ZD-S-C3
error: 设备未提供电池服务（0x180F）

name : Xbox 手柄
raw  : type=0 level=0
error: 蓝牙手柄电量不可读
```

根因不是协议缺失，而是 `ZhidongBleProvider.Discover()` 在当前蓝牙态没有接管：

- `BluetoothBatteryProvider` 看到 `ZD-S-C3` 是已配对 BLE，按标准 `0x180F` 建卡，但没有 `0x180F`；
- `XInputProvider` 看到经典 Xbox / slot 0，又建一张 `type=0` 无电量卡；
- `ZhidongBleProvider` 依赖 BLE 广播扫描、`11C0:5505` 有线证据或 30 分钟进程内 `_known`，冷启动 / 蓝牙态 / 广播漏扫时返回空；
- 注册表 `HKCU\Software\Voltide\ZhidongBleAddress = A05A592CC0C3` 已存在，PnP 里 `ZD-S-C3` 与 `FF00` 服务也在，但当前蓝牙态没有用它们稳定接管。

## 目标

只修「发现 / 认领 / 去重」，让 Voltide 在用户的两种模式下都只显示**一张** `致动超级传奇S / ZD-S32` 卡：

| 状态 | 期望 |
|---|---|
| A：蓝牙模式，`ZD-S-C3` + `Xbox Wireless Controller` 都已连接 | 一张 `致动超级传奇S` 卡；用 `FF00` 私有协议读真实百分比；`charging=false`；`detail` 标明蓝牙/私有 BLE 来源；`error` 空；不出现 `ZD-S-C3` 标准 BLE 废卡，不出现 `Xbox 手柄` 废卡 |
| B：插 USB 有线，`11C0:5505` / XInput type=1 | 仍一张 `致动超级传奇S` 卡；`charging=true`；BLE 可读则显示实时百分比；BLE 不可读则 `percent=null` + 「充电中 · 读不到」或等效文案；不回显旧值、不伪造 100% |
| C：拔线回蓝牙 | 不充电，恢复真实百分比；仍一张卡 |

游戏 / Home / 经典 Xbox HID 不受影响；历史已验证「按需连接、读完即断」可共存。

## 非目标与禁止

- 不碰 Node 75、多彩、狼蛛、Inphic、AULA 或其它 provider；
- 不做 2.4G 接收器逻辑；
- 不重新反编译官方 App、不抓 USB/BLE 包、不下载 exe、不运行官方程序；
- 不改 `run.ps1` / `run.cmd` / `build.ps1`；不修 Smart App Control / GUI 启动；
- 不做 GUI / 托盘截图，用户自己实测；后端字段与 `--test` 是验收证据；
- 不改 UI 绘制，除非发现必须的最小状态文案改动且能严格隔离 ZD；
- 不新增时间阈值、系统空闲兜底、固定等待；
- 不把旧值 / XInput 100% 占位值当实时百分比；
- 不改协议常量，不改 `03 87 / 04 87` 帧结构；
- 不提交、不 push、不合并 main；
- 不修改前几轮 PROMPT / REPORT / evidence。

## 允许改的文件

- `src/Providers/ZhidongBleProvider.cs`
- `src/Providers/BluetoothBatteryProvider.cs`：仅允许为已知 `ZD-S-C3` / `A05A592CC0C3` / `FF00` 身份做最小排除，避免标准 BLE 废卡
- `src/Providers/XInputProvider.cs`：仅允许为避免同一个 ZD 手柄再出 `Xbox 手柄` 废卡做最小排除 / 认领协调
- `src/Core/DeviceManager.cs`：仅允许调整 provider 注册顺序或同路径去重，若确有必要；不得改变其它设备行为
- `docs/logs/2026-11-04-zd-s32-battery.md`：仅追加本轮真机证据
- `docs/bugs/known-issues.md`：仅更新 KI-12 与 ZD 当前状态
- `docs/sessions/2026-11-07-zd-controller-fix/REPORT.md`：新建
- `docs/sessions/2026-11-07-zd-controller-fix/PROMPT.md`：只读，不改
- `docs/sessions/2026-11-07-zd-controller-fix/evidence/`：新建

其余文件只读。需要改清单外文件时停下问用户。

## 最小实现方向（不要扩大）

优先只改 `ZhidongBleProvider.Discover()`：

1. 在蓝牙态下，除广播扫描外，也允许把 **已配对 / 已连接且带 `FF00` 服务的 `ZD-S-C3` BLE 身份** 或注册表已保存地址作为可信识别证据；
2. 不要在没有任何 ZD 证据时，仅因一个 XInput slot 活跃就认领它，避免误认领别的 Xbox 手柄；
3. 用现有 `@xinput:<slot>` 认领机制，把经典 Xbox 卡合并为一张 `致动超级传奇S` 卡；
4. 若 `BluetoothBatteryProvider` 仍输出 `ZD-S-C3` 废卡，做**明确限定 ZD 名称 / 地址 / FF00 服务**的最小排除，不影响 Node 75、耳机等其它 BLE 设备。

不要重写 provider，不要新增框架，不要引入第三方依赖，不写 C# 6+ 语法。

## 逐个处理顺序

1. 基线：`build.ps1` 与一次 `./Voltide-Test.exe --test`，保存 `evidence/00-baseline.*`；记录当前两张废卡；
2. 请用户确认 **A：蓝牙模式、`ZD-S-C3` 与 `Xbox Wireless Controller` 都已连接**，跑修复前 `--test`；
3. 先写失败断言：应只有一张 ZD 卡且 `error` 空，当前不是 → RED；
4. 做最小修复；
5. `build.ps1`；
6. 请用户确认 A 后跑最终 `final-A.txt`；
7. 请用户切到 **B：插 USB 有线**，确认后跑 `final-B.txt`；
8. 请用户切到 **C：拔线回蓝牙**，确认后跑 `final-C.txt`；
9. 每态保存完整输出、关键字段、必要时原始帧；不得覆盖修复前证据；
10. 每一步在 REPORT 写「用户动作 → 命令 → 关键字段 → PASS/FAIL」。

若某状态真机无法稳定构造，写「真机未构造 / 未验证」，不要伪造、不要拿旧日志冒充本轮输出。

## 验收标准

1. `build.ps1` 退出码 0，GUI/Test 均产出；保存 `evidence/build-final.txt`。
2. 修复后 A/B/C 三态 `--test` 退出码 0；每份列出 `name / vid/pid / online / sleeping / percent / charging / chgKnown / detail / raw / error`。
3. A：`devices` 里没有独立 `ZD-S-C3` 标准 BLE 卡，也没有独立 `Xbox 手柄` 卡；只有一张 `致动超级传奇S`；`percent` 是本轮 `04 87 ...` 的真实值；`error` 空。
4. B：仍一张 `致动超级传奇S`；`charging=true`；可读时显示本轮真实百分比；不可读时 `percent=null`，错误写明 BLE 读取失败，不显示「放电中」，不回显旧值。
5. C：`charging=false`；恢复真实百分比；仍一张卡。
6. 经典 Xbox 输入 / 游戏 / Home 不受影响：若用户现场确认游戏或 Home 正常，写入 REPORT；若未测，列为未验证。
7. 其它设备卡仍存在，不因 ZD 排除逻辑被误删；特别检查 Node 75 BLE、AULA、Delux 等卡。
8. 不隐藏错误、不改 `--test` 输出格式；C# 5 兼容；`HidSession` / BLE 对象按现有方式释放。
9. 默认 `git diff --check` 若因既有 CRLF 报 `EXIT=2`，如实记录；允许附 `git -c core.whitespace=cr-at-eol diff --check`，但不改 `.gitattributes` / Git 配置。
10. REPORT 明确写「本轮不做 GUI 截图，按用户裁决由用户实际测试；后端字段与 --test 是唯一验收证据」。

## 必跑命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
./Voltide-Test.exe --test
git status --short --branch
git diff --check
git -c core.whitespace=cr-at-eol diff --check
git diff --stat
```

## 验证与审查

1. 先写失败断言，再修；不得改测试输出来迁就实现；
2. 收尾点名 `verification-loop`：构建、C# 5、`--test`、diff review、安全 grep、门禁数字；
3. 点名 `/code-review` 或 `code-reviewer` 与 `security-reviewer` 做只读审查；先处理 CRITICAL / HIGH；
4. 用户逐态确认硬件；执行会话不得替用户宣布已插线 / 已拔线 / 已切模式。

## 分支与版本

- 工作目录：`D:\claudework\Voltide`（共享当前目录）
- 分支：`fix/battery-accuracy`
- 基线：`6842c3d`
- 版本号：不改
- 已有本地提交保存了多彩 / 狼蛛 / Node 75 证据；本轮不撤销、不覆盖、不提交 / push / 合并。

## 报告要求

按 `D:\claudework\_templates\claude-workspace-workflow.md` 第 4.5 节模板写到
`docs/sessions/2026-11-07-zd-controller-fix/REPORT.md`：结论、根因、A/B/C 逐状态证据、改动清单、必跑命令及关键输出、门禁数字、审查结果、未验证项、遗留、建议下一轮重点。

## 停止条件

1. 用户尚未确认硬件状态；
2. 继续修需要重新逆向 / 抓包 / 运行官方 App；
3. 需要改允许清单外源码 / UI / 启动脚本；
4. 排除逻辑会影响其它 BLE / XInput 设备且无法隔离；
5. 真机帧与既有协议结论冲突；
6. 用户表示不再配合。

满足任一条件时写「阻塞：等待用户裁决」，附已完成输出，不猜、不扩范围。
