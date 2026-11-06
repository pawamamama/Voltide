# PROMPT · 2026-11-06 · 多彩最小修复：恢复日常可用

> 自包含指令。执行会话只看本 PROMPT、当前源码与前几轮证据，不需要回翻聊天。
> **用户最新裁决：不要继续解释、不要重做研究；直接做最小修复，让正常 2.4G 使用时不再「一直休眠中」。**

## 背景

第四轮把「本轮必须看到 `FF` 链路帧」当成写 `Percent` 的硬门槛。用户实际试用时，即使鼠标正常活跃、`0x1A` 电量帧可读，也一直显示「设备休眠中 / 证据不足」。这证明 `FF` 对 Voltide 日常查询窗口不是稳定可得信号。上一轮把「无 FF」称为极端情况是错误判断。

用户已接受第四轮「部分完成」作为历史结论，但现在要求恢复可用。不要重开第四轮验收，不要再讨论产品语义，不要写新的状态哲学。

## 目标

只改一个文件：

- `src/Providers/DeluxProvider.cs`

把无线 `320F:228A` 的在线判定改成：

| 情况 | 目标字段 / 行为 |
|---|---|
| 收到 `0x1A`，没有明确 `00` 链路帧 | `Online=true`、`Sleeping=false`、`Percent=byte 8`、`Charging=byte 9`、`Detail=2.4G`、`Error=空` |
| 明确收到 `00` 链路帧 | `Online=false`、`Sleeping=true`、`Percent=null`、`Error=设备休眠` |
| `0x1A` payload 全零 | 不写 0%，仍 `Percent=null`，`Error=设备未就绪` 或等价文案 |
| 拔掉接收器 / HID 通道消失 | 保持删卡；不改 `MainForm` / `TrayApp` 的既有逻辑 |
| 纯有线 `320F:2289` | 保持不变：`Online=true`、`Percent=null`、`Charging=true`、`Detail=USB 有线 · 充电中`、`Error=有线模式读不到电量` |
| 插线但 2.4G 仍在 | 仍从 `228A` 读真实百分比和充电字节；不让旧无线缓存压过有线，这条沿用既有 UI 条件 |

## 必做的删除 / 停用

删除或停用第四轮为 `FF` 引入的复杂度，避免残留逻辑继续拦截 `0x1A`：

- `LinkEvidenceAttempts`
- `ReadAgainForLinkEvidence`
- `batteryAfterLink`
- `freshBattery`
- `lastAfterLink`
- 「只有 `FF` 之后同窗口新 `0x1A` 才允许写 `Percent`」这条限制
- 无 `FF` 即 `证据不足：没有链路证据，电量回复可能是缓存` 的返回分支

简短说：**`FF` 不再是写实时电量的条件；`0x1A` 是。** 只有明确 `00` 仍判休眠。

## 非目标与禁止

- 不改 `src/UI/CardRenderer.cs`、`src/UI/MainForm.cs`、`src/UI/TrayApp.cs`。
- 不改 `src/Core/*`、其它 provider、`IDeviceProvider`、注册顺序。
- 不改 `build.ps1` / `run.ps1` / `run.cmd`；不修 GUI 启动脚本。
- 不改协议常量，不新增抓包、驱动逆向、ETW、USBPcap。
- 不改 Node 75、手柄、AULA 等其它设备。
- 不新增时间阈值、系统空闲判断、固定等待；不恢复 `StaleAfterMs` / `GetLastInputInfo`。
- 不做 GUI 截图；用户自己测界面。
- 不提交、不 push、不合并 main。
- 不修改前几轮 PROMPT / REPORT / evidence；第五轮证据另存。

## 已知代价（必须写进 REPORT）

如果鼠标确实 OFF / 深休眠，但接收器仍回放缓存 `0x1A` 且没有 `00`，会再次显示旧百分比。用户已明确当前「一直休眠」更不可接受，因此本轮优先恢复日常可用。不要为了消除这个代价偷偷把 `FF` 条件以另一个名字加回来。

## 允许改 / 写的文件

- `src/Providers/DeluxProvider.cs`
- `docs/sessions/2026-11-05-delux-fix/round5/REPORT.md`（新建）
- `docs/sessions/2026-11-05-delux-fix/evidence/round5/`（新建输出）
- 本文件 `PROMPT.md` 只读，不改

其余文件只读。需要改清单外文件时停下问用户。

## 验收（只要 3 步，不重做 A/R1–R4）

### 1. 构建

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
```

通过标准：退出码 0，GUI / Test 两个产物生成。保存输出到 `evidence/round5/build.txt`。

### 2. 正常 2.4G 在线、未插线

请用户确认「鼠标正常 2.4G 在线、未插 USB 线」后运行：

```powershell
./Voltide-Test.exe --test
```

保存 `evidence/round5/online.txt`。通过标准：

- `name : Delux M700 Pro+`
- `vid/pid : 320F:228A`
- `online : True`
- `sleeping : False`
- `percent : <数字>%`
- `detail : 2.4G`
- `error :` 为空
- `raw` 中 byte 8 与 `percent` 一致

不得再出现「证据不足：没有链路证据」或「设备休眠」。

### 3. 拔掉 2.4G 接收器

请用户确认拔掉 2.4G 接收器后运行：

```powershell
./Voltide-Test.exe --test
```

保存 `evidence/round5/disconnected.txt`。通过标准：输出中没有 `Delux M700 Pro+` / `320F` 卡，其它设备卡仍在。

### 可选：明确 `00`

若用户能稳定构造深休眠且探针看到 `00`，追加一次；不能构造就写「未验证」，不要伪造。

## 收尾门禁

```powershell
git status --short --branch
git diff --check
git -c core.whitespace=cr-at-eol diff --check
git diff --stat
```

默认 `git diff --check` 因既有 CRLF 可能 `EXIT=2`；如实记录，不改 `.gitattributes` / Git 配置。一次性 `cr-at-eol` 检查用于补充证据。

## 审查

- 用 `code-reviewer` 做一次只读审查，只处理 CRITICAL / HIGH；
- 不再启动 `security-reviewer` 做大面积审计；本轮只改一个 provider 的判定分支；
- 若审查建议恢复 `FF` 条件或扩大到 UI / 时间阈值，按「已知代价」拒绝，并写进 REPORT。

## 报告要求

按 `D:\claudework\_templates\claude-workspace-workflow.md` 第 4.5 节模板，写到
`docs/sessions/2026-11-05-delux-fix/round5/REPORT.md`，至少包含：

- 结论（是否恢复日常可用）；
- 改动清单；
- 三步验收的实际命令与关键输出；
- 已知代价；
- 门禁数字；
- 未验证项；
- 明确写「未改 UI / 启动脚本 / 其它设备 / 未提交 / 未合并」。

## 停止条件

1. 用户尚未确认当前物理状态；
2. 构建失败；
3. 需要改 `DeluxProvider.cs` 之外的源码；
4. 审查发现 CRITICAL 且无法用最小改动解决；
5. 用户表示不再配合。

满足任一条件时写「阻塞」或「部分完成」，附已有输出，不猜、不扩范围。
