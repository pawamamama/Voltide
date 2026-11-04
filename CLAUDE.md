# CLAUDE.md —— 接手 Voltide 前先读

> 给新会话的 Claude：读完这份就能编译、测试、新增设备适配。
> 不写死版本号、文件数和 commit hash；需要时用 `git log -1`、`git status` 查。

## 执行摘要（每轮先读）

### 这是什么
Voltide 是 Windows 托盘工具，用一块面板显示 2.4G 无线键鼠的电量，不依赖厂商软件。
代码是 C# 5 / .NET Framework 4.8，没有 `.csproj`；`build.ps1` 调用系统自带的
`csc.exe` 直接编译 `src/**/*.cs`。界面是 WinForms 自绘（`src/UI/`），
设备协议按品牌拆成 `src/Providers/` 下的独立适配器。

### 常用命令（可直接粘贴）

```powershell
cd D:\claudework\Voltide

# 编译：同时产出 GUI 版 Voltide.exe 和测试版 Voltide-Test.exe
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# 测试：枚举 HID 设备，逐个适配器读取并打印结果
.\Voltide-Test.exe --test

# 打包单文件分发版到 dist\
powershell -NoProfile -ExecutionPolicy Bypass -File .\pack.ps1 -Target .\dist

# 直接运行（本机 Smart App Control 拦截未签名 exe 时用这个）
.\run.cmd
```

`run.cmd` 走 `run.ps1` 的内存编译，绕开本机对未签名 exe 的拦截；
改了源码但 exe 启动不了时先试它。

### 做事顺序
1. 先读 `src/Providers/IDeviceProvider.cs` 与 `src/Core/Models.cs`，弄清
   `DeviceInfo` / `DeviceReading` 每个字段的含义。
2. 改协议只动对应的 `src/Providers/*.cs`；不要为一个品牌改刷新逻辑或 UI。
3. 新增适配器后，在 `src/Core/DeviceManager.cs` 构造函数里注册。
4. 编译 → `Voltide-Test.exe --test` → 看 `devices: N` 和每台设备的
   `percent` / `error`。
5. 协议结论写进适配器文件头注释；跨会话记录写进 `docs/logs/`。

### 绝对不能碰
1. `src/UI/` 的绘制与布局，除非任务明确要求改界面 —— README 截图依赖它。
2. `.git` 历史与 remote —— 不要 push、不要新增 remote、不要改写已发布提交。
3. `D:\claudework\_inbox\` 下的任何内容 —— 那是临时投放区，不是项目源码；
   只维护 `D:\claudework\Voltide`。
4. `Fonts/`、`obj/`、`dist/`、`*.exe` —— 构建产物或本机资源，已被 `.gitignore` 排除。
5. 没有真机抓包依据的协议常量 —— 见「协议未实测的红线」。

## 行为底线

- **全程简体中文**。代码、命令、路径、变量名、报错原文、commit 信息保留原样。
- **动手前确认**。删除、移动、批量重命名、非平凡改动先列方案等确认；
  授权范围内的事一次做完，不反复确认。
- **诚实不夸大**。不确定就说不确定，推测要标明；完成一半就说一半；
  用实测数据说话；说错了直接认错更正。
- **代码规范**。函数 < 50 行，文件 < 800 行，嵌套 < 4 层；
  不静默吞异常；改 A 之前先查谁引用了 A。
- **不改测试来迁就实现**，除非确认测试本身写错了。

## 项目结构

| 目录 / 文件 | 放什么 | 能不能改 |
|---|---|---|
| `src/Providers/` | 各品牌协议适配器，一个品牌一个类 | 可以，新增设备只加这里 |
| `src/Core/` | `DeviceManager` 刷新调度、数据模型 | 可以，注册适配器要改 |
| `src/Interop/` | HID 枚举与 `HidSession` 读写封装 | 谨慎，所有适配器依赖 |
| `src/UI/` | WinForms 自绘面板、托盘、字体、图标 | 只在任务要求时改 |
| `src/Program.cs` | 入口；`--test` 走控制台测试分支 | 谨慎 |
| `build.ps1` / `pack.ps1` | 编译与打包脚本 | 可以，但先确认命令仍可跑 |
| `run.ps1` / `run.cmd` | 内存编译运行，绕开 Smart App Control | 可以 |
| `docs/` | 工程文档、截图 | 可以 |
| `Fonts/`、`obj/`、`dist/`、`*.exe` | 生成物或本机资源 | 不要手改 |

## 代码约定

- **语言版本锁死 C# 5**：编译器是 .NET Framework 自带的 `csc.exe`，不是 Roslyn。
- **禁用语法**（写了就编译失败）：
  - 字符串插值 `$"..."` —— 用 `string.Format` 或 `+` 拼接
  - null 条件运算符 `?.`、`?[]`
  - `nameof(...)`
  - 表达式体成员 `public int X => ...;`
  - 自动属性初始化器、`using static`、元组、模式匹配、`out var`
- 文件编码 UTF-8；`build.ps1` 已加 `/codepage:65001`。
- **零第三方依赖**：只能引用 `System.dll`、`System.Drawing.dll`、
  `System.Windows.Forms.dll`。产品要单文件分发，不引入 NuGet。
- 数据模型沿用 `Models.cs` 的公开字段风格，不改成属性。
- 源码注释沿用现有英文风格；界面文案用中文。
- 刷新在后台线程执行，UI 只读快照；不要在 UI 线程同步等 HID 读写。
- 适配器内部异常要转成 `DeviceReading.Error` 返回，不要静默丢弃。

## 新增 provider 的三步

1. 新建 `src/Providers/YourBrandProvider.cs`，实现 `IDeviceProvider`：
   - `Discover(catalog)`：按 VID/PID、报告长度、产品名过滤 `catalog`，
     返回 `DeviceInfo` 列表；不要在这里打开设备。
   - `Read(device)`：用 `new HidSession(path, inputLen, outputLen)` 打开，
     发送查询、解析回复，返回 `DeviceReading`；结束后 `Dispose`。
   - 无法确定读数时返回 `Percent = null` 并写 `Error`，不要猜一个百分比。
2. 在 `src/Core/DeviceManager.cs` 的构造函数里加一行
   `_providers.Add(new YourBrandProvider());`。
3. 编译并跑 `.\Voltide-Test.exe --test`，确认不新增异常、设备数符合预期。

完整模板与 `HidSession` 用法见 `docs/architecture/providers.md`。

## 协议未实测的红线

- NuPhy 的 profile 布局 `mode * 64 + 32` 来自 Air/Halo 代逆向，
  **未在 Node 75 上验证**。真机确认前，不要把它写成「已支持」。
- 该 HID 通道没有充电位；`Charging` 是由「有线或 100%」推断的，
  `ChargingKnown = false`，不要对外表述为实测。
- NuPhy 多个型号共用 VID `0x19F5`，型号优先取产品字符串，其次查 PID 表；
  没有证据时不要断言具体型号。
- 当前只实现电量；灯效、改键、休眠设置均不在范围内。
- 新协议常量必须有抓包或真机回复作为依据；否则写进
  `docs/bugs/known-issues.md`，标为未验证。

## 常用技能与代理

- 写新适配器前先用 `search-first`：先查项目里是否已有同类协议实现。
- 改协议或 HID 报文后，跑 `code-review`；涉及外部设备读写时加 `security-reviewer`。
- 声称完成前用 `verification-loop`：必须附上 `build.ps1` 与 `--test` 的实际输出。
- 大范围重构交给 `planner` / `architect` 代理；单文件改动留在主会话。
- 不确定用哪个技能时，先说明「打算用 X，因为 Y」再动手。

## 禁止清单

1. 写 C# 6+ 语法 —— 编译器是 C# 5，构建会直接失败。
2. 引入 NuGet 或第三方 DLL —— 分发目标是单个 exe，零依赖。
3. 手改 `obj/`、`dist/`、`Fonts/`、`*.exe` —— 下次构建会覆盖，且可能带坏本机资源。
4. 改 `IDeviceProvider` 的签名而不改全部实现 —— 所有适配器都实现该接口。
5. 在 `Read()` 里吞掉异常不写 `Error` —— 面板会显示空白，无法定位。
6. 协议未知时返回编造的百分比 —— 错误读数比没有读数更糟。
7. 把本机绝对路径或设备路径写死进源码 —— 换机器就失效。
8. 执行 `git push` 或新增 remote —— 本仓库没有配置推送凭据。

## 验证方式

- **必跑**：`powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1`
  - 通过标准：输出 `Compiling GUI ...` 与 `Compiling console test build...`
    之后出现 `GUI -> ...` 和 `Test -> ...`，进程退出码为 0。
  - 失败标准：任何 `error CS...`、`GUI compile failed`、`Test compile failed`。
- **必跑**：`.\Voltide-Test.exe --test`
  - 通过标准：输出 `devices: N`，N 与当前连接的受支持设备数一致；
    每台设备块里 `error` 为空或可解释。
  - 本机没有受支持硬件时 `devices: 0` 属正常，不能据此宣称协议可用。
- 改了协议：必须用真机或抓包验证，并把结论写入 `docs/logs/`；
  未验证项登记到 `docs/bugs/known-issues.md`。

## 文档入口

| 想知道 | 看 |
|---|---|
| 文档总索引 | `docs/README.md` |
| 已知限制与风险 | `docs/bugs/known-issues.md` |
| provider 架构与新增设备模板 | `docs/architecture/providers.md` |
| 后续优化优先级 | `docs/optimization/roadmap.md` |
| 本次 NuPhy 移植记录 | `docs/logs/2026-11-04-nuphy-provider.md` |
| 对外功能与支持列表 | `README.md`（根目录） |
