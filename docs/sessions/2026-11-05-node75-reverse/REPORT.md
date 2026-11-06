# REPORT · 2026-11-05 · NuPhy Node 75 LP 只读逆向与产品对齐清单

**阻塞：等待用户提供材料 / 等待用户裁决**

本轮已找到本地官方 exe 及其 Electron 配套前端资源，并从静态文本中提取到设备表、电量/充电状态枚举、休眠与无线状态文案。但 FerrisPulse 源码及 NuPhyIO 网页版正文均未能实际取得；底层 HID 帧、字段偏移与真机状态对应关系仍只能靠真机验收。另有「官方驱动充电状态」与「用户裁决的插线即充电」之间的口径问题需要用户先裁决。按 `PROMPT.md` 停止条件 3、4，本报告记录已完成部分并停止，不实现、不自行选口径。

> 工作角色：执行会话；只读逆向。报告按 `D:\claudework\_templates\claude-workspace-workflow.md` §4.5 模板组织。
> 本报告是唯一新增交付物；产品对齐清单只写在本节所在的本轮会话记录，不写入 `docs/architecture/` 或根 `README.md`。

## 结论

1. **本地官方 exe：已定位。** 卸载注册表显示 `NuPhyIO 2.2.9`，显示图标路径 `D:\nuphy\NuPhyIO\uninstallerIcon.ico`；开始菜单快捷方式 `C:\ProgramData\Microsoft\Windows\Start Menu\Programs\NuPhyIO.lnk` 指向 `D:\nuphy\NuPhyIO\NuPhyIO.exe`。exe 版本元数据显示 `ProductName: NuPhyIO`、`ProductVersion: 2.2.9.0`、长度 210,918,912 bytes。下载目录还保留安装包 `C:\Users\wangw\Downloads\NuPhyIO-2.2.9-1793672721816.exe`（155,696,548 bytes），更新缓存有同尺寸 `C:\Users\wangw\AppData\Local\nuphyio-updater\installer.exe`。**没有执行任何 exe，也没有复制/解包/运行安装包。**
2. **配套资源：已定位。** `D:\nuphy\NuPhyIO\resources\app\package.json` 显示 Electron 应用、版本 `2.2.9`、入口 `electronMain/main.js`；`build/index.html` 检测 `navigator.hid`（WebHID），`build/asset-manifest.json` 含 Node75 LP 图片资源，`build/static/js/main.8e5a3b17.js` 与 `build/i18n/*.json` 是明文文本资源。本轮只读取这些文件元数据与文本，不运行 JS。
3. **网页资料：URL 已定位，正文未取得。** 仓库文档只写了 FerrisPulse 的 `src/Hardware/NuphyDeviceHelper.cs` 来源名，没有 URL；只读 WebSearch 定位到 GitHub 仓库 `https://github.com/Ferris-echo/FerrisPulse` 与适配指南 `https://github.com/Ferris-echo/FerrisPulse/blob/main/docs/AI_DEVICE_ADAPTATION_GUIDE.md`，但 WebFetch 对 `github.com`、`raw.githubusercontent.com`、`api.github.com`、`gitee.com`、`r.jina.ai` 均返回域名安全策略阻断，magpie crawl 因未登录不可用；因此 **未打开 `NuphyDeviceHelper.cs` 源码正文，不能把它当作本轮实际读取的「官方源码」证据**。仓库中的移植记录仍是网页开源实现的间接记录。
4. **NuPhyIO 网页版：URL 已定位，正文未取得。** 官方本地应用资源中出现 `https://drive.nuphyio.com`、`https://drive.nuphy.io` 与 `https://nuphy.io`；WebSearch 还定位到 `http://nuphyio.com/zh-CN/` 与 `https://nuphy.dev/en/`，摘要称前者列出 Node75 LP 支持、后者说明连接快捷键与电池档位。但 WebFetch 对这些域名均返回域名安全策略阻断，因此正文、下载链接与 JS bundle 未实际取得；本机 `C:\Users\wangw\AppData\Local\Temp\nuphyjs\`、`nuphy-kb-js\` 保存的 JS 文本中未发现可归属于 NuPhyIO 电量 API 的状态枚举或协议常量，不能冒充网页正文证据。
5. **能否支撑下一轮实现：只能部分支撑。** 已有材料足以列出厂商侧的状态轴、字段名称与用户裁决之间的对齐问题；不足以新增或改写 HID/GATT 协议常量。`NuphyProvider` 的 65 字节 `0x04 / 0x05 / stride 64 / +32` 仍属 Air/Halo 代移植，未在 Node 75 上验证；KI-07 的「Node 75 有线/2.4G 配置通道全零」不被本轮推翻。
6. 本轮**未改源码、未跑真机、未执行官方 exe、未下载可执行文件、未跑 `Voltide-Test.exe --test`、未编译、未提交/push/合并 main**。

## 根因（如果是修 bug）

不适用；本轮不是修 bug，而是逆向资料与产品语义对齐。当前阻塞的直接原因是：网页正文受域名策略/MCP 登录状态限制，本地官方资料只给到前端状态模型而未给到可独立采用的底层帧证据；且官方前端把充电分成更细的状态，而用户裁决把「插线」作为产品充电判定，二者不是同一层语义。

## 资料清单

### 仓库内资料（均只读）

| 文件:行 | 内容 | 本轮用途 |
|---|---|---|
| `docs/sessions/2026-11-05-node75-reverse/PROMPT.md:6-18` | 角色、Node 75 LP 边界、材料形态、网页来源名无 URL | 本轮唯一指令 |
| `docs/sessions/2026-11-05-node75-reverse/PROMPT.md:47-53` | 只读搜索顺序、静态二进制/网页文本限制 | 材料定位规则 |
| `docs/sessions/2026-11-05-node75-reverse/PROMPT.md:55-80` | 产品对齐清单固定列、状态轴、验收标准 | 报告格式与证据等级 |
| `docs/logs/2026-11-04-nuphy-provider.md:8-13` | 现有 provider 移植自 FerrisPulse `src/Hardware/NuphyDeviceHelper.cs` | 网页来源名出处 |
| `docs/logs/2026-11-04-nuphy-provider.md:26-59` | 65 字节帧、`0x04` mode、`0x05` battery、`profile*64+32`、回复校验 | 既有协议线索，非 Node 75 实测 |
| `docs/logs/2026-11-04-nuphy-provider.md:71-88` | `devices: 0`、真机未测、待测清单 | 限制 KI-01 证据等级 |
| `docs/bugs/known-issues.md:7-22`（KI-01） | Air/Halo profile 布局未在 Node 75 验证 | 不新增猜测常量 |
| `docs/bugs/known-issues.md:24-40`（KI-02） | HID 无已验证充电位，旧 UI 显示「充电状态未知」 | 与用户新裁决的冲突项 |
| `docs/bugs/known-issues.md:68-80`（KI-05） | 多个 HID 集合折叠为一张卡，优先有线/mi_01 | 双通道卡片取舍现状 |
| `docs/bugs/known-issues.md:95-117`（KI-07） | Node 75 有线/2.4G profile block 全零；BLE GATT 是唯一可读电量路径 | 既有真机证据 |
| `docs/bugs/known-issues.md:119-132`（KI-08） | 全零载荷曾被误当 0%，现返回 `电量不可读` | 不编造百分比底线 |
| `docs/bugs/known-issues.md:134-161`（KI-09） | BLE 配对设备可能重复成卡；缓存值不展示；`0x2A19` 无充电位 | 缓存、双通道、充电口径 |
| `docs/logs/2026-11-04-nuphy-charging.md:16-53` | GATT 全量枚举、Windows 属性为空、充电时 `0x2A19=64` | 既有真机报文 |
| `docs/logs/2026-11-04-nuphy-charging.md:77-119` | 插线/拔线两组 2.4G profile block 全零 | 既有真机报文 |
| `docs/sessions/2026-11-05-transport-charging-semantics/DECISION.md:5-16` | 用户裁决六项，插线即充电、无线不掉继续走无线 | 唯一产品口径 |
| `docs/sessions/2026-11-05-transport-charging-semantics/DECISION.md:29-76` | 供电/数据连接两维度、三态表、灰色状态、字段目标口径 | 映射依据 |
| `docs/architecture/providers.md:92-148` | 蓝牙 GATT 读取、实时/缓存策略、旧 `ChargingKnown` UI 规则 | 现状证据，不是本轮最终规范 |
| `docs/optimization/roadmap.md:16-26` | P0 要求运行官方工具 + USBPcap 抓包确认 Node 75 | 下一轮真机验收边界 |
| `src/Providers/NuphyProvider.cs:9-35` | 文件头协议说明，明确 Air/Halo 布局未在 Node 75 验证 | 只读源码现状 |
| `src/Providers/NuphyProvider.cs:60-117` | VID/PID 过滤、按 `VID:PID` 折叠、优先有线/mi_01 | 识别与卡片取舍现状 |
| `src/Providers/NuphyProvider.cs:132-226` | mode/battery 查询、全零不读数、旧充电推断 | 现状与裁决冲突点 |
| `src/Providers/BluetoothBatteryProvider.cs:25-42` | 配对 BLE 设备、实时读、缓存不展示、无充电位 | 蓝牙状态轴 |
| `src/Providers/BluetoothBatteryProvider.cs:134-180` | `ConnectionStatus`、实时/缓存、无百分比、充电字段 | 状态与 `ChargingKnown` 现状 |
| `src/Core/Models.cs:25-56` | `DeviceInfo` / `DeviceReading` 公开字段 | 字段映射目标 |
| `src/Core/DeviceManager.cs:26-49` | provider 注册顺序 | 只读现状 |
| `src/Core/DeviceManager.cs:90-106` | 相同 HID path 去重 | 双通道取舍现状 |
| `src/UI/MainForm.cs:385-403` | 只保留 Online/Sleeping 快照并折叠传输 | 灰色卡片与双通道现状 |
| `src/UI/MainForm.cs:527-591` | `CollapseTransports`：Online、Percent 优先 | 双通道卡片取舍现状 |
| `src/UI/CardRenderer.cs:585-618` | 旧值显示、`ChargingKnown=false` → 充电状态未知 | 与用户裁决冲突点 |
| `src/UI/TrayApp.cs:213-257` | 托盘读不到时显示充电/旧值/在线/休眠/未连接 | 与用户裁决冲突点 |
| `CLAUDE.md:47` | 禁止处理 `D:\claudework\_inbox\` | 搜索范围约束 |
| 根 `README.md` | 未发现 FerrisPulse、NuPhyIO 网页版 URL 或官方 exe 路径；仅有 USBPcap 抓包通用介绍 | 仓库搜索结论 |

### 本机官方程序与配套资源（只读元数据/文本）

| 路径 / 证据 | 关键内容 | 等级 |
|---|---|---|
| 卸载注册表 `HKLM/HKCU ...\Uninstall` | `DisplayName : NuPhyIO 2.2.9`、`DisplayIcon : D:\nuphy\NuPhyIO\uninstallerIcon.ico` | 静态二进制线索 |
| `C:\ProgramData\Microsoft\Windows\Start Menu\Programs\NuPhyIO.lnk` | `Target : D:\nuphy\NuPhyIO\NuPhyIO.exe` | 静态二进制线索 |
| `D:\nuphy\NuPhyIO\NuPhyIO.exe` 版本元数据 | `ProductName: NuPhyIO`、`ProductVersion: 2.2.9.0`、210,918,912 bytes | 静态二进制线索 |
| `D:\nuphy\NuPhyIO\resources\app\package.json:1-14` | `name/version/main` 分别为 `NuPhyIO/2.2.9/electronMain/main.js`，依赖 Electron 更新器 | 静态二进制线索 |
| `D:\nuphy\NuPhyIO\resources\app\build\index.html:1` | `navigator.hid` 检测；`origin.includes("nuphy.io") || origin.includes("nuphyio.com")`；入口 `static/js/main.8e5a3b17.js` | 静态二进制线索 |
| `D:\nuphy\NuPhyIO\resources\app\build\asset-manifest.json:55,57,127,164` | `Node75HP.webp`、`Node75LP.webp`、`Node75_slide1/2.webp` | 静态二进制线索 |
| `...\build\static\js\main.8e5a3b17.js` 字符串 `main.js OFFSET 174091 起` | WebHID 设备表：`vendorId:6645`、`usagePage:1`、Node 75 六个 PID（十进制 4144–4149 / 十六进制 `0x1030–0x1035`） | 静态二进制线索 |
| `...\main.8e5a3b17.js` 模块 `62060`，OFFSET 1585573 | `BatteryChargeStatus` 枚举：`0 Idle / 1 Charging / 2 FastCharging / 3 SlowCharging / 4 Charged`；事件名数组含 `BatteryStateReport`、`WirelessStateChange` | 静态二进制线索 |
| `...\main.8e5a3b17.js` OFFSET 544475–545373 | `{percentage:100,status:Idle}` 默认值；`window.keyboardApi.getBatteryState()`；`BatteryStateReport` 事件；读取 `percentage` 用于颜色分档；`isOverfilling:!1` | 静态二进制线索 |
| `...\main.8e5a3b17.js` OFFSET 546051–547429 | `P.modeNames / P.currentMode`，订阅 `ModeStateChange`，事件载荷 `e.currentMode` | 静态二进制线索 |
| `...\main.8e5a3b17.js` OFFSET 1668316 | 事件集合：`ModeStateChange / SleepConfigChange / WirelessStateChange / BatteryStateReport` | 静态二进制线索 |
| `...\main.8e5a3b17.js` 模块 `40877`，OFFSET 1920405 | 另一套 64 字节命令协议：`PACKET_SIZE:64`、`DATA_INDEX:8`、命令 ID 若干；未见 `GetBatteryState` 字面量 | 静态二进制线索，未验证是否服务 Node 75 |
| `...\build\i18n\en-US.json:105,116,128-162,196,294,299-302,536,697-728` | 唤醒/断开/一二级休眠/HID 授权/电量显示快捷键/BLE1-3/2.4G/有线回报率文案 | 静态二进制线索（前端文案） |
| `...\build\i18n\zh-CN.json:105,116,128-162,196,697-728` | 同上中文；二级休眠会关闭灯光和通讯 | 静态二进制线索（前端文案） |
| `C:\Users\wangw\AppData\Roaming\NuPhyIO\logs\main.log:1-5` | 国内/国外服务域名 `drive.nuphyio.com`、`drive.nuphy.io` | 静态二进制线索 |
| `C:\Users\wangw\AppData\Roaming\NuPhyIO\logs\main.log:14-87` | 版本 2.2.9、更新说明、安装包文件名 | 静态二进制线索 |

### 网页只读检索记录

| URL / 查询 | 取得内容 | 限制 |
|---|---|---|
| `https://github.com/Ferris-echo/FerrisPulse` | WebSearch 摘要确认仓库名、C#、NuPhy 在支持列表，列出 `src`、`docs`、`AGENTS.md` 等 | WebFetch 被域名安全策略阻断，未取得源码正文 |
| `https://github.com/Ferris-echo/FerrisPulse/blob/main/docs/AI_DEVICE_ADAPTATION_GUIDE.md` | WebSearch 摘要确认适配指南存在、要求在 `src/Hardware/` 新建 `DeviceHelper.cs` 并注册；给出 Gitee 仓库名 | 未取得文件正文 |
| `https://api.github.com/repos/Ferris-echo/FerrisPulse/git/trees/main?recursive=1`、`https://raw.githubusercontent.com/Ferris-echo/FerrisPulse/main/src/Hardware/NuphyDeviceHelper.cs` | 无内容 | 域名安全策略阻断 |
| `https://gitee.com/Ferris-echo/ferris-pulse/raw/main/src/Hardware/NuphyDeviceHelper.cs` | 无内容；WebSearch 未索引到该文件 | 域名安全策略阻断 / 未定位正文 |
| `http://nuphyio.com/zh-CN/` | WebSearch 摘要称 NuPhyIO 2.0 页面列出 Node75 LP / ISO / JIS | WebFetch 阻断，未取得正文 |
| `https://nuphy.dev/en/` | WebSearch 摘要给出 Node75 有线/2.4G/BLE 快捷键、电量显示档位、休眠开关 | WebFetch 阻断，未取得正文 |
| `https://nuphy.com/pages/nuphy-console` | WebSearch 摘要：旧 NuPhy Console v1.0.3 仅 Air/Halo，未列 Node 75 | WebFetch 阻断，未取得正文；与本机 NuPhyIO 2.2.9 不是同一工具 |
| `https://r.jina.ai/http://raw.githubusercontent.com/...`、`https://r.jina.ai/http://nuphyio.com/zh-CN/` | 无内容 | 域名安全策略阻断 |
| magpie `search1api.crawl/search` | 无内容 | `Sign in with magpie plugin login search1api ...` 未登录 |

**WebFetch/WebSearch 只取文本，没有下载、打开或运行可执行文件。**

## 逆向得到的状态机 / 字段

### 本轮只读逆向线索（不是实测）

1. 官方 NuPhyIO 2.2.9 是 Electron/WebHID 前端：入口检测 `navigator.hid`，设备表用 `vendorId/productId/usagePage/usage` 识别键盘；Node 75 低压与高压、ISO/JIS 共六条记录，`vendorId` 十进制 6645（`0x19F5`），`productId` 十进制 4144–4149（十六进制 `0x1030–0x1035`）。这是官方前端识别表，不等同于 Node 75 真机当前 VID/PID 枚举，也不等同于 Voltide 的 65 字节配置口 VID/PID。
2. 官方前端存在电量 API：`window.keyboardApi.getBatteryState()` 返回 `{ success, data }`，并订阅 `BatteryStateReport` 事件；UI 使用 `data.percentage` 着色，默认 `{percentage:100,status:Idle}`。静态文本未给出 `getBatteryState` 的底层实现、帧格式、字段偏移或回复字节。
3. 官方前端定义 `BatteryChargeStatus` 五态：`Idle(0) / Charging(1) / FastCharging(2) / SlowCharging(3) / Charged(4)`。这是产品侧能表达的充电状态集合；静态文本没有证明 Node 75 LP 真机在每种插线/拔线状态下会返回哪个值，也没有把它与 Voltide 字段绑定。
4. 官方前端还定义/使用 `ModeStateChange`（载荷 `currentMode`）、`WirelessStateChange`、`SleepConfigChange`、`BatteryStateReport` 等事件；i18n 文案区分 2.4G 接收器、BLE 1–3、有线模式、一级/二级休眠、无线断开、按任意键唤醒。二级休眠文案明确「关闭灯光和通讯」。这些是驱动可配置/可提示的状态轴，不是本轮真机状态记录。
5. 本机官方 JS 还有 `PACKET_SIZE:64 / DATA_INDEX:8` 的命令模块及一组数值命令 ID，但没有 `GetBatteryState` 字面量，也没有证据表明它对应 FerrisPulse 的 65 字节 `0x04/0x05` 协议；按 PROMPT 不补协议常量。

### 现有仓库真机证据（历史，不是本轮新测）

1. BLE GATT 全量枚举只有 `0x1800/0x1801/0x180A/0x180F/0x1813/0x1812`；`0x180F` 只有 `0x2A19`，插线充电且蓝牙连接时连续 6 次 `Uncached` 读取均为 `64`（100%）。Windows 属性 `BatteryLife` / `BatteryPlusCharging` 为空。
2. 插线充电与拔线后，2.4G 配置口的两个接口 `19F5:2620`（Dongle）与 `19F5:1030`（wired）的 mode 回复均为 `profile=0`，64 字节 profile block 全零；拔线后只剩 dongle 接口。KI-07 由此认为该通道没有可用电量与充电字节。
3. `BluetoothBatteryProvider` 只在 `ConnectionStatus=Connected` 时尝试实时读；缓存值不展示为当前读数；`0x2A19` 无充电位时 `Charging=false`、`ChargingKnown=false`。
4. `NuphyProvider` 现有 `Charging = wired || pct >= 100` 是旧推断，并保留 `ChargingKnown=false`；该实现与本轮用户裁决不是同一层语义。

## 产品对齐清单

> 证据等级只允许：`官方源码 / 官方文档 / 网页开源实现 / 静态二进制线索 / 仓库既有真机报文 / 推断`。
> 「映射后的 Voltide 产品语义」只陈述 `DECISION.md` 已裁决的口径；冲突项只列问题，不写推荐实现。

| 厂商/驱动状态或字段 | 证据来源（文件:行 / URL / 字符串） | 证据等级 | 映射后的 Voltide 产品语义 | 是否冲突 | 需要用户裁决的问题 |
|---|---|---|---|---|---|
| WebHID 设备表：`vendorId:6645`、`productId:4144..4149`、`usagePage:1`、`Node75/Node75High/ISO/JIS` | `D:\nuphy\NuPhyIO\resources\app\build\static\js\main.8e5a3b17.js` OFFSET 174091 起；`...\asset-manifest.json:55,57` | 静态二进制线索 | 传输识别可分别落到「有线 / 2.4G / 蓝牙」；型号优先取产品字符串，设备表只证明官方前端识别 | 否（材料层级不同） | 官方 WebHID 设备表识别能否作为下一轮 Node 75 LP 的只读识别依据，还是必须等真机枚举验收？ |
| `KC_FN_CONNECT_MODE_BLE1/2/3`、`KC_FN_CONNECT_MODE_RF24G`、`Dongle` / `WiredModeResponseRate` | `...\build\i18n\en-US.json:141,299-302,728`；`zh-CN.json:141,728`；`main.8e5a3b17.js` 中 `RF24G/BLE/2.4G` 字符串 | 静态二进制线索 | 有线/2.4G/蓝牙属于「数据连接」维度；BLE 通道号只用于识别，不改变产品语义 | 否 | 无 |
| `FwUpdateTipMsgC`：固件升级必须插 USB 线并切有线模式 | `...\build\i18n\en-US.json:151` | 静态二进制线索 | 用户裁决：插线只改变供电判定，不接管数据通道；无线未断开时仍从无线读本轮真实值 | 否（不同场景） | 无 |
| `mode reply profile=0`；插线时 `19F5:2620` 与 `19F5:1030` 同时出现，拔线后只剩 dongle | `docs/logs/2026-11-04-nuphy-charging.md:84-107`；`docs/bugs/known-issues.md:95-117` | 仓库既有真机报文 | 「插线」与「数据连接」是独立维度；插线不自动把数据连接改成 USB；无线掉线退化纯有线 | 是（旧实现把有线/mode 用于推断充电） | 下一轮是否允许保留「mode/PID 只作连接方式」的历史结论，还是要把插线检测独立成产品判定？ |
| `BatteryChargeStatus = Idle/Charging/FastCharging/SlowCharging/Charged` | `...\main.8e5a3b17.js` 模块 62060，OFFSET 1585573；字符串表旋转 20 次后解码 | 静态二进制线索 | 用户裁决只有「插线即充电中 / 未插线不充电」；充电速度细分未在裁决里定义 | 是（驱动状态 ≠ 产品裁决） | Voltide 是否需要保留快充/慢充/已充满的厂商细分状态；若不需要，哪些状态应折叠为「充电中」？ |
| `getBatteryState()` → `{success,data}`，`BatteryStateReport`，`data.percentage` | `...\main.8e5a3b17.js` OFFSET 544665–545342、1668375 | 静态二进制线索 | `Percent` 只能放本轮可信数字；读不到不补旧值 | 未验证（缺底层帧与真机对应） | 是否把该官方 API 的状态报告作为下一轮真机验收对象；在验收前能否把它视为「本轮可信数字」？ |
| `{percentage:100,status:Idle}` 默认值；`isOverfilling:false` | `...\main.8e5a3b17.js` OFFSET 544475、545373 | 静态二进制线索 | UI 默认值不能冒充本轮读数；读不到不显示数字 | 是（默认值可能显示为 100） | 若官方 API 失败或尚未回报，Voltide 是否一律显示无数字，而不使用官方前端的 100 默认值？ |
| `0x2A19=64`，插线充电、蓝牙 Connected 时 6 次实时读取均为 100 | `docs/logs/2026-11-04-nuphy-charging.md:30-68`；`docs/sessions/2026-11-04-nuphy-charging/REPORT.md:39-67` | 仓库既有真机报文 | 无线未断开时从无线读本轮真实值；本例可读 100%，且插线即产品判定「充电中」 | 是（协议无充电位，旧 UI 显示未知） | 标准 `0x2A19` 无充电位时，产品裁决「插线即充电」应如何与 `ChargingKnown=false` 的旧文案并存？ |
| GATT 无 `0x2BED` / 厂商服务；Windows 充电属性为 null | `docs/logs/2026-11-04-nuphy-charging.md:16-53`；`docs/bugs/known-issues.md:134-153` | 仓库既有真机报文 | 充电是产品判定，不依赖协议充电位 | 是（旧实现据协议证据覆盖产品口径） | 是否撤回旧「`ChargingKnown=false` 时不得声称充电」文案，还是另设字段表达产品充电？ |
| `ChargingKnown=false` → UI「充电状态未知」 | `src/UI/CardRenderer.cs:603-616`；`docs/architecture/providers.md:145-148`；`DECISION.md:69-72` 指出现规则冲突 | 推断（代码实现现状，不是协议证据） | `ChargingKnown` 不得覆盖用户裁决的产品充电口径 | 是 | 产品裁决与旧字段/文案由谁优先，需用户确认；本轮不自行改字段或写实现 |
| 托盘无电量时 `Charging` → 「充电中」或显示旧值 | `src/UI/TrayApp.cs:213-257` | 推断（代码实现现状） | 纯有线读不到不补旧值，只显示连接方式 | 是 | 托盘无电量时是否也撤回旧值，与「读不到不补旧值」保持一致？ |
| 一级休眠关灯；二级休眠关灯并关闭通讯；按任意键唤醒 | `...\i18n\en-US.json:105,128-162`；`zh-CN.json:105,128-162` | 静态二进制线索 | 灰色状态表示当前不能证明本轮在线，不区分休眠与真实断开、不量化 | 是（驱动区分两级，产品不区分） | 官方两级休眠信息是否只作诊断，不进入卡片状态？ |
| `WirelessDisconnected`：2.4G 接收器与键盘断开，需切回 2.4G 重连 | `...\i18n\en-US.json:116`；`zh-CN.json:116` | 静态二进制线索 | 灰色状态不区分休眠与真实断开 | 是（驱动文案区分） | 官方「无线断开」是否只写 Error，不扩展为产品状态？ |
| BLE 无实时链路时 `Online=false/Sleeping=true`，缓存值不展示 | `src/Providers/BluetoothBatteryProvider.cs:134-180`；`docs/bugs/known-issues.md:154-157` | 仓库既有真机报文 | 读不到不补旧值；灰色状态不区分休眠/断开 | 部分冲突（UI 可能保留上次百分比作灰色显示） | `CardRenderer` 的灰色旧值展示是否仍允许，还是统一按「不补旧值」收口？ |
| 2.4G/有线 + BLE 配对可能出现第二张卡 | `docs/bugs/known-issues.md:144-145`；`docs/architecture/providers.md:168-170` | 仓库既有真机报文 | 双通道同时出现时仍要服从三态表：无线在则保留无线数据连接，插线只判充电 | 是（已有双卡与取舍逻辑） | 双通道卡片是否只能保留一张；若保留，哪条连接作为 `Detail` 与电量来源？ |
| `CollapseTransports` 按 `Brand|Model` / 归一化名称合并，优先 Online，其次 Percent | `src/UI/MainForm.cs:527-591` | 推断（代码实现现状） | 产品规范不决定具体实现；同一物理设备不应出现互相矛盾的供电与数据连接 | 未验证（Node 75 双通道未在本轮实测） | 下一轮实现是否允许按设备名合并 Node 75 的 HID/BLE 卡片；验收口径是什么？ |
| `NuphyProvider` 65 字节帧、`0x04/0x05`、`profile*64+32` | `docs/logs/2026-11-04-nuphy-provider.md:26-59`；`src/Providers/NuphyProvider.cs:9-35` | 网页开源实现（仓库移植记录） | 无直接产品映射；只能作为待真机验收的协议候选 | 未验证 | 是否允许下一轮只做真机验收，不因官方前端出现新命令模块而改写现有常量？ |
| 本机官方 JS 的 `PACKET_SIZE:64/DATA_INDEX:8` 命令模块 | `...\main.8e5a3b17.js` 模块 40877，OFFSET 1920405 | 静态二进制线索 | 无；未证明对应 Node 75 电量、协议或 Voltide 现有通道 | 未验证 | 该命令模块是否属于下一轮逆向范围，还是必须先由用户授权抓包/材料？ |

## 与既有 KI / 日志的冲突或补强

1. **补强 KI-01**：本机官方前端确实包含 Node 75 设备表与电量状态 API，但静态文本没有证明 `profile*64+32` 或 65 字节 `0x04/0x05` 在 Node 75 有效；KI-01 的「未验证」不推翻。
2. **补强 KI-07 / KI-08**：官方前端存在 `getBatteryState` 与充电状态枚举，说明驱动可能通过另一条 WebHID 路径取得状态；但本轮没有真机帧，不能据此否认既有「有线/2.4G 配置口全零」报文，也不能把全零解释为真实 0%。
3. **与 KI-02 / KI-09 语义冲突**：KI-02、KI-09 与旧 UI 把「协议无充电位」映射成「充电状态未知」；`DECISION.md:69-72` 已明确 `ChargingKnown` 不得覆盖用户裁决的「插线即充电」。这是产品口径冲突，不是协议证据冲突，交由用户裁决。
4. **与旧会话 REPORT 的关系**：`docs/sessions/2026-11-04-nuphy-charging/REPORT.md:111-129` 的 Detail/状态语义表是历史记录，不是本轮最终规范；本轮以 `DECISION.md` 为唯一产品口径。
5. **与 roadmap P0 的关系**：`docs/optimization/roadmap.md:16-26` 要求运行官方工具并以 USBPcap 抓包确认帧。本轮未运行、不抓包，因此不能标记 P0 完成。

## 证据

```powershell
# 本机定位（只读）
Get-ItemProperty HKLM:\...\Uninstall\*, HKCU:\...\Uninstall\*
Get-ChildItem "C:\ProgramData\Microsoft\Windows\Start Menu\Programs" -Filter *.lnk -Recurse
Get-ChildItem "D:\nuphy\NuPhyIO" -Recurse -Depth 3
(Get-Item "D:\nuphy\NuPhyIO\NuPhyIO.exe").VersionInfo

# 必跑门禁
git status --short --branch
git diff --check
```

`git status --short --branch` 关键输出：

```text
## fix/battery-accuracy
 M src/Providers/DeluxProvider.cs
 M src/UI/CardRenderer.cs
 M src/UI/MainForm.cs
 M src/UI/TrayApp.cs
?? docs/sessions/2026-11-05-delux-fix/
?? docs/sessions/2026-11-05-node75-reverse/
?? docs/sessions/2026-11-05-transport-charging-semantics/
GIT_STATUS_EXIT=0
```

以上四个 `M` 是进入本会话前已存在的多彩改动；本会话没有改 `src/**/*.cs`，也没有提交、撤销或合并。`docs/sessions/2026-11-05-node75-reverse/` 在写本报告前已含 `PROMPT.md`，写报告后仍为未跟踪目录。

`git diff --check` 关键输出：

```text
warning: in the working copy of 'src/Providers/DeluxProvider.cs', LF will be replaced by CRLF the next time Git touches it
src/UI/CardRenderer.cs:533: trailing whitespace.
...
src/UI/CardRenderer.cs:543: trailing whitespace.
...
src/UI/MainForm.cs:369: trailing whitespace.
...
src/UI/MainForm.cs:421: trailing whitespace.
...
src/UI/TrayApp.cs:266: trailing whitespace.
...
src/UI/TrayApp.cs:287: trailing whitespace.
GIT_DIFF_CHECK_EXIT=2
```

实际输出共 59 条 `trailing whitespace.` 报告，集中在 `src/UI/CardRenderer.cs:533-543、586-591`、`src/UI/MainForm.cs:369-384、405-421`、`src/UI/TrayApp.cs:266-275、287`，并伴有一条 `DeluxProvider.cs` 的 LF/CRLF 警告。它们来自多彩既有未提交改动，表现为每行补丁后的 CRLF 被 `git diff --check` 判为行尾空白；本轮**不修、不绕过、不归咎本轮**。`GIT_DIFF_CHECK_EXIT=2`，是现有工作树状态，不是本会话新增源码改动。

网页只读检索的关键失败输出：

```text
Unable to verify if domain github.com is safe to fetch. ...
Unable to verify if domain raw.githubusercontent.com is safe to fetch. ...
Unable to verify if domain nuphyio.com is safe to fetch. ...
Unable to verify if domain nuphy.dev is safe to fetch. ...
The MCP server search1api couldn't run crawl: Sign in with `magpie plugin login search1api` ...
```

本机官方 JS 静态解码关键输出：

```text
ROTATION 20
484 'Idle' / 470 'Charging' / 467 'FastCharging' / 466 'SlowCharging' / 483 'Charged'
{usage:0,usagePage:1,productId:4144,vendorId:6645,type:s.ui.Node75,...}
{usage:0,usagePage:1,productId:4145,vendorId:6645,type:s.ui.Node75High,...}
... productId:4146..4149 ... Node75JIS/ISO/HighJIS/HighISO
{percentage:100,status:Er.BatteryChargeStatus.Idle}
n.getBatteryState ... n.on("BatteryStateReport",c)
```

## 门禁数字

- 本轮必跑只读检查：2/2 已执行。
- `git status --short --branch`：退出码 0；`src/` 4 个既有修改；本会话新增改动 0 个源码文件。
- `git diff --check`：退出码 2；1 条 CRLF 警告、59 条既有 trailing whitespace 报告；均为多彩既有工作树状态。
- 构建 / `--test` / 真机协议测试：按 PROMPT **未跑**，不计通过或失败。
- 网页正文：`FerrisPulse NuphyDeviceHelper.cs` 0 份；NuPhyIO 网页版正文 0 份；仅取得 WebSearch 摘要。
- 本地官方 exe / 安装包：已定位 3 个路径；执行次数 0；下载次数 0。

## 改动清单

| 文件 | 改了什么 | 行数变化 |
|---|---|---|
| `docs/sessions/2026-11-05-node75-reverse/REPORT.md` | 新增本轮只读逆向报告与产品对齐清单 | 新建 |

未新增 `evidence/` 文件；未改 `PROMPT.md`、`src/**/*.cs`、`build.ps1`、`docs/architecture/`、根 `README.md`。

## 反证 / 变异测试

未做。本轮不写代码、不跑构建/测试，没有可变异的实现；只读结论通过文件路径、版本元数据、静态字符串偏移、仓库既有真机日志与两项 Git 门禁交叉核对。独立代码审查代理曾启动但超时且未回传结论，已停止；收尾改由主会话做只读结构核验：REPORT 模板 13 个必需节齐全、产品对齐清单固定六列表头存在、证据等级仅出现规定类别中的 4 类、`git diff --check` 计数已按实测修正为 59 条。该核验不等同于独立审查通过。

## 未验证项

1. FerrisPulse `NuphyDeviceHelper.cs` 源码正文、仓库 commit/分支、其中是否有 Node 75 专用逻辑：未取得。
2. NuPhyIO 网页版正文、官方 JS bundle URL、`getBatteryState` 的底层 WebHID 实现：未取得。
3. 官方 `BatteryChargeStatus` 五态在 Node 75 LP 真机插线、拔线、充满、快充/慢充时分别如何回报：未实测。
4. 官方 WebHID 设备表 PID `0x1030–0x1035` 与 Voltide 当前 `0xA011/0x2620/0x1030` 枚举、各 `mi_xx` 配置口的对应：未实测。
5. 本机官方 JS 的 64 字节命令模块是否用于 Node 75 电量、其数值命令 ID 与校验规则：未验证，不补常量。
6. 插线供电是否改变 Node 75 数据通道、纯有线本轮能否读到可信百分比、双通道卡片最终如何取舍：需真机验收。
7. `ChargingKnown=false`、灰色旧值、驱动快/慢充细分与用户裁决的字段/文案优先级：需用户裁决。

## 遗留

- 等待用户或有权会话提供 FerrisPulse 源码正文/可访问 URL，或解除 GitHub/Gitee/raw 域名读取限制；本轮不下载可执行文件。
- 等待用户对「产品对齐清单」中全部「是否冲突=是」的问题给出裁决；本轮不自行选口径。
- 等待后续实现会话在真机上验收官方前端状态与 Node 75 LP 实际报文；本轮不启动实现。
- 多彩既有 CRLF / trailing whitespace 与差异审查代理结果不在本轮范围；不修改、不替它宣布完成。
- 独立只读审查代理未回传结论，已停止；报告完成的是主会话结构核验，独立审查仍未完成。

## 建议下一轮「Node 实现 PROMPT」重点

1. 先把用户对本报告冲突项的裁决写成自包含产品口径，明确 `Charging`、`ChargingKnown`、`Percent`、`Detail`、旧值与双通道卡片的优先级；不要在执行会话里自行决定。
2. 把「真机验收」限定为验证官方 WebHID 设备表、`getBatteryState` 状态报告与 Node 75 LP 的实际数据连接/供电组合；在未取得可引用帧前不得新增或改写 HID/GATT 常量。
3. 要求下一轮 REPORT 分别列出「官方前端静态线索」「FerrisPulse 源码」「真机抓包/回复」三类证据，并保留 KI-07、KI-08 的全零报文与「不编造百分比」红线；验收命令和通过标准写进 PROMPT。
