# PROMPT · 2026-11-07 · ZD-S32 私有通知探针与官方软件只读逆向（第二轮补充）

> 本文件是对 `PROMPT.md` 的补充，不覆盖原 PROMPT。冲突处以本文件为准。
> 用户最新裁决：先试 `FF00/FF01/FF02` 最小探针；若仍无通知，必要时用本机已加载的 REA / magpie 工具只读逆向本机官方软件。

## 背景

第一轮最小修复已把卡片结构修对：A 态只剩一张 `致动超级传奇S / @xinput:0`，`ZD-S-C3` 标准 BLE 废卡与 Xbox 废卡消失，其它设备卡保留。但严格断言仍 FAIL：

- `final-A.txt`：没有本轮 `04 87 <pct> <sn>` 帧；
- `online=False / sleeping=True / percent=null / raw 空 / error=未收到电量回复`；
- `ZD-S-C3 Connected + FF00` 服务可见。

用户指出：电量/配置读数确实来自 `ZD-S-C3`，连官方程序改配置也要连 ZD 那条，不是 `Xbox Wireless Controller`。代码核对也确认当前 `ZhidongBleProvider` 是用保存地址 `A05A592CC0C3` 打开 BLE，再枚举 `FF00`；问题在「写 `FF01` 后没收到 `FF02` 通知」。

## 本轮唯一目标

分清到底是哪一种原因：

1. 设备休眠 / 私有通知窗口未打开；
2. 经典 Xbox 已连接时，Windows / 官方驱动占用了 `ZD-S-C3` 链路，Voltide 虽能枚举服务但通知不投递；
3. 当前写入 API 与历史探针不一致：历史验证用 `WriteWithoutResponse` 直接写 `FF01`；当前代码 `WriteValueWithResultAsync(..., WriteWithoutResponse)`，可能没有真正触发通知；
4. 官方软件连接 `ZD-S-C3` 前还有额外初始化 / 服务选择 / CCCD / 连接参数 / 写入方式。

## 第一步：最小私有通知探针（必须先做）

请用户确认 A 态（`ZD-S-C3` 与 `Xbox Wireless Controller` 都连接、手柄已按开机键唤醒、未插 USB 线）后，用一个**独立探针脚本**做：

1. 打开 `ZD-S-C3` / `A05A592CC0C3`；
2. 枚举 `FF00` 服务；
3. 取 `FF01` / `FF02`；
4. 订阅 `FF02` Notify，记录 CCCD 写入状态；
5. 写一次 `03 87 00`；
6. 等待 `04 87 pct sn` 或任何通知；
7. 至少记录：`open status`、`service status`、`FF01 props`、`FF02 props`、`subscribe status`、`write status`、`notifications`、`raw hex`、耗时、退出码。

探针要求：

- 不改 `src/**/*.cs`，不改产品 provider；
- 不抓包、不运行官方程序；
- 不伪造读数；
- 输出保存到 `docs/sessions/2026-11-07-zd-controller-fix/evidence/round2/`；
- 同时试两种写法（若 WinRT C# 5 可行）：
  - A：当前产品用的 `WriteValueWithResultAsync(..., WriteWithoutResponse)` 等价路径；
  - B：历史真机探针用的纯 `WriteWithoutResponse` / `WriteValueAsync` 等价路径；
- 若某种写法拿到 `04 87`，记录差异即可，不立刻改产品源码，先写 REPORT 等用户裁决。

## 第二步：只读逆向官方软件（仅在探针仍无通知或写法不明时做）

用户明确本机有 REA / magpie 工具，且官方软件已在本机；若第一步不能解释，可用 **REA MCP / magpie rea 工具** 只读分析官方软件。

目标只回答四个问题：

1. 官方软件连接 `ZD-S-C3` 时用的是哪种设备选择方式：`FromBluetoothAddressAsync` / `FromIdAsync` / WebHID / 别的；
2. 写 `FF01` 时具体用什么 API / 选项（是否 `WriteWithoutResponse`、是否带响应、是否先写别的初始化帧）；
3. 是否订阅 `FF02` 的 CCCD，订阅前有没有打开 `FF10` / HID / 配置服务、握手帧或连接参数步骤；
4. 是否有「经典 Xbox 连接存在时」的特殊处理，或强制断开/重连 ZD BLE 的证据。

边界：

- 只做静态 / 文本 / 资源 / 导入表 / JS / C# / 配置分析；不运行官方程序、不附加调试器、不抓 USB/BLE 包、不写设备；
- 不可信材料只读放进独立 `evidence/round2/rea/`，不运行其中脚本；
- 每条结论附证据路径、工具输出、字符串/函数/偏移；没有证据写「未定位」；
- 不把逆向线索直接写成协议常量；
- 不下载 exe、不安装依赖、不改系统服务；
- 若 REA / magpie 工具不可用，写「工具不可用 / 未定位」，不要伪造。

## 允许写入

- `docs/sessions/2026-11-07-zd-controller-fix/evidence/round2/`
- `docs/sessions/2026-11-07-zd-controller-fix/REPORT.md`：允许追加本轮探针 / 逆向结论
- 本文件 `PROMPT-round2.md` 只读，不改
- 原 `PROMPT.md` 只读，不改

**本轮不改产品源码。** 原 PROMPT 允许改的 `src/Providers/*.cs` / `DeviceManager.cs` 在本补充轮暂停；等用户看完探针/逆向结论后，再另写第三轮修复 PROMPT。

## 验收

1. 探针有完整输出与退出码；
2. 若拿到 `04 87`，说明当前设备能回帧，并指出是哪种写法成功；
3. 若仍拿不到，明确写「订阅成功但无通知」还是「写入失败 / 服务失败 / 打开失败」；
4. 若做了逆向，报告只列证据和候选原因，不改代码；
5. REPORT 追加「下一步修复建议」，但不自行实施。

## 停止条件

1. 用户未确认 A 态；
2. 需要运行官方程序 / 抓包 / 写设备配置；
3. REA / magpie 工具不可用且无法继续静态分析；
4. 结论需要改产品源码或协议常量；
5. 用户表示不再配合。

任何停止条件出现时，把已有证据写入 REPORT，开头标明「部分完成 / 阻塞」，等待用户裁决。
