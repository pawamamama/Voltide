# 本轮回归分析 · 2026-11-07

> 仅使用仓库文档、git 历史与当前未提交 diff；不做新逆向、不跑产品测试、不构建、不改源码。

## 结论

「完全不可用」最可能是本会话对发现/认领逻辑的回归，不是 FF00/FF01/FF02 协议未知。证据保存在本目录 `git-log-zd.txt`、`pickaxe.txt`、`current-vs-baseline.diff`、`history-fixes.txt`、`history-guard-details.txt`、`history-write-and-registration.txt`。

## 具体改坏了什么

1. **绕过历史 guard `63ea646`**
   - 提交说明：只有 ZD USB `11C0:5505` 或新鲜广播扫描能证明 XInput 槽属于 ZD；保存地址 + 活跃槽不能作为身份证据，否则别的 Xbox pad 会被误标为致动并盖掉真卡。
   - 本轮新增 `FindPairedIdentity()`：以「已配对 ZD-S-C3 + 保存地址 + 缓存 FF00 服务」提前返回，并据此认领 `@xinput:<slot>`。这重新引入了「仅凭保存身份/槽活跃就认领」的缺陷。
   - `HasVendorService()` 在发现阶段用 `FromIdAsync()` 打开设备并查缓存 GATT，违背基线注释「Discovery never connects；Read() 按需连接、读完即断」；也可能与随后 `Read()` 的私有通知链路争用。

2. **把失败路径做成唯一死卡**
   - 本轮把 `ZhidongBleProvider` 注册到 `BluetoothBatteryProvider` 之前，且在标准 BLE provider 中排除了 ZD 身份。
   - 当 ZD provider 占住 `@xinput:0` 却读不到 `04 87` 时：标准 BLE 的 ZD-S-C3 卡被排除，XInputProvider 的同路径卡被 `DeviceManager` 去重丢弃，只剩 `online=False / sleeping=True / percent=null / error=未收到电量回复` 的致动卡。
   - 这与用户反馈「完全不可用」一致；不是「没有百分比但 Xbox 输入卡仍在」。

3. **注册顺序与历史基线不一致**
   - `6842c3d` 的 `DeviceManager.cs`：`BluetoothBatteryProvider` 在 `ZhidongBleProvider` 之前。
   - 本轮 diff 把两者对调，使 ZD 先占 XInput 路径；`63ea646` 的保护依赖「有可信 ZD 证据时才先占」，不是无条件提前注册。

## 不是本轮改坏的部分

- `e88f353` 初版与 `6842c3d` 基线都用 `WriteValueWithResultAsync(ToBuffer(frame), GattWriteOption.WriteWithoutResponse)`；本轮 diff 未改 `SubscribeAndQuery()` / 查询帧 / 回复解析。
- `63ea646`、`f9a842f` 的提交说明都记录真机读取过 `04 87 64 01`；因此「当前产品写入 API 与历史纯 WriteWithoutResponse 不同」在 git 历史中没有证据。
- 协议常量、sn 匹配、读后释放 GATT service 均保持基线行为。

## 后台 code-reviewer 只读复核（自动任务结果，非用户裁决）

- 结论：2 HIGH / 3 MEDIUM / 0 CRITICAL，Verdict WARNING；未改源码、未跑构建/真机测试。
- HIGH 1：`FindPairedIdentity()` 在 `zdUsb` 检查前接受缓存配对身份，重新打开 `63ea646` 修掉的「误认领唯一 XInput 槽」缺陷；ZD 关机且另一只 Xbox 手柄活跃时，可能把那只手柄标成致动并盖掉真卡。与本文第 1 点一致。
- HIGH 2：`HasVendorService()` 在 GATT 查询超时时设置 `abandoned=true`，但 `finally` 只在不 abandoned 时同步 Dispose，未使用既有 `DisposeDevice(bt, abandoned)` 的线程池释放路径；超时会留下未确定性释放的 `BluetoothLEDevice`。
- MEDIUM：发现阶段反复打开 BLE 与历史「短间隔连接会限流」记录吻合，但没有独立探针证明因果；`FindPairedIdentity()` / `HasVendorService()` 静默吞 WinRT 异常；`ZhidongBleProvider.cs` 约 915 行、`KnownOrPairedIdentity()` 约 61 行，超过项目软上限。
- 审查也确认：本轮 diff 未改 `ReadOnce()` / `QueryBattery()` / `SubscribeAndQuery()` / `Parse()`；Node 75 等其它设备未观察到被误排除；C# 5 与构建门禁通过。
- 该通知是后台任务结果，不是用户对是否回退的确认；当前仍等待用户裁决。

## 后台 security-reviewer 只读复核（自动任务结果，非用户裁决）

- 结论：0 CRITICAL / 2 HIGH / 若干 MEDIUM、LOW；全程只读，未改文件、未构建、未跑 `--test`、未抓包、未运行官方程序。
- HIGH 1：`HasVendorService()` 的 WinRT 超时释放路径不完整；未复用既有 `DisposeDevice(bt, abandoned)` 的线程池释放，可能累积 BLE 句柄/连接尝试并放大后续读数失败。与 code-reviewer 的 HIGH 2 一致。
- HIGH 2：`FindPairedIdentity()` / `HasVendorService()` / `LoadSavedAddress()` 把异常或超时静默转成「不是 ZD」；`BluetoothBatteryProvider` 因而可能重新生成 `ZD-S-C3` 的 `0x180F` 废卡，或让 ZD 卡消失且无诊断，破坏「只显示一张正确卡」。
- MEDIUM：名称 + 地址 + 缓存 FF00 三重身份能隔离普通 Node 75 等 BLE 设备，但不足以证明 XInput slot 属于该 ZD；`Discover()` 现在创建 `BluetoothLEDevice` 并查 GATT，与类注释「Discovery never connects」冲突，标准 BLE provider 每轮还可能再打开一次。
- 专项核对：注册表仍只读写 `HKCU\Software\Voltide` 下的 `ZhidongBleAddress`；未新增网络请求、第三方 DLL、凭据、固定本机路径、CCCD/FF01 写入、设备配置写入、协议常量或调试输出；静态 C# 5 兼容（实际构建由主会话另行记录）。
- 该通知同样是后台任务结果，不是用户对是否回退的确认；当前仍等待用户裁决。

## 建议的最小恢复（待用户裁决，不在本文件实施）

1. 把 `src/Core/DeviceManager.cs`、`src/Providers/BluetoothBatteryProvider.cs`、`src/Providers/ZhidongBleProvider.cs` 三个文件恢复到 `6842c3d` 的已验证行为，撤销本轮 +150/-14 的发现/注册/排除改动。
2. 编译一次并跑一次 `--test` 确认回到基线的设备卡集合；不得反复轮询。
3. 若仍需消除「ZD-S-C3 标准 BLE 废卡」，只做显示层/去重层的最小隔离，并保留 XInput 卡，直到 ZD provider 有本轮 `04 87` 帧才允许认领 XInput 路径；不得再用缓存 GATT 或注册表地址作为「槽属于 ZD」的证据。
4. 第三轮修复 PROMPT 必须由用户/决策会话确认产品语义后再写；本执行会话不自行扩范围。
