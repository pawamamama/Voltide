# 经验沉淀 · 2026-11-06 · Voltide 多彩状态语义修复

> 本文记录本次从「语义统一 → 多轮真机修复 → 用户实测纠偏 → 最小修复恢复可用」的经验教训。只作项目内复盘，不修改源码，不提交，不合并。

## 1. 最终结论

第五轮最小修复通过用户实测：正常 2.4G 在线时多彩恢复实时百分比，拔掉 2.4G 接收器后卡片消失。第四轮「部分完成」和之前所有 FF 硬门槛相关结论均作为历史记录，不再代表当前可用状态。

当前可用规则：

- `0x1A` 且没有明确 `00` 链路帧 → 在线，显示 byte 8 百分比、byte 9 充电状态；
- 明确 `00` → 休眠；
- HID 通道消失 / 拔接收器 → 删卡；
- 纯有线 → 充电中，读不到真实电量不显示数字；
- 无回复 / 全零首包 / 发送失败 / 异常 → 在线不可读，不误删卡；
- 不再要求本轮看到 `FF`。

## 2. 最大的错误：把实验室信号当日常硬条件

第四轮及驱动逆向观察到 `04 AA 00 AA ... FF` 心跳与 `00` 休眠帧，便把「本轮必须看到 `FF`」写成 `Percent` 的硬门槛。结果用户正常使用时，Voltide 自己查询窗口里经常只拿到 `0x1A`，抓不到 `FF`，于是设备一直显示「证据不足 / 休眠中」。

**教训：**

1. 探针里能稳定观察到的信号，不等于产品每次查询都能稳定取得；
2. 驱动 / 另一进程读到的帧，不等于 Voltide 进程读到的帧；
3. 「不显示错误数据」不能压过「日常可用」；保守规则如果让正常设备永远不可用，就是错误规则；
4. 用户实测优先于台架报告，尤其当台架结论来自不同二进制、不同进程、不同观察窗口；
5. 不要把自己判断出的「极端情况」当成产品事实，必须在真实 UI 上由用户确认。

## 3. 第五轮为什么改成最小方案

第五轮不再重建状态机，只做一件事：

> 删除 `FF` 复杂度，恢复 `0x1A` 为在线读数来源；只保留明确 `00` 休眠和 HID 消失删卡。

只改 `src/Providers/DeluxProvider.cs`，删除或停用：

- `LinkEvidenceAttempts`
- `ReadAgainForLinkEvidence`
- `batteryAfterLink`
- `freshBattery`
- `lastAfterLink`
- 「只有 `FF` 之后的新 `0x1A` 才能写 `Percent`」限制

没有改 UI、Core、其它 provider、启动脚本或协议常量。

**教训：** 当用户说「最小修复」时，不要再引入新的抽象、探针、产品裁决或状态哲学；先恢复主路径可用，再谈边界。

## 4. 已知代价必须明说

如果鼠标确实 OFF / 深休眠，但接收器仍回放缓存 `0x1A` 且没有明确 `00`，第五轮可能再次显示旧百分比，也就是第一轮「绿色缓存」风险的一部分回归。

这是为了恢复日常可用接受的产品取舍：**用户实测显示「一直休眠」是常态，绿色缓存至多是边界风险。** 以后若能稳定取得 `00`，再单独处理，不要把 `FF` 条件以另一个名字偷偷加回来。

## 5. 双会话循环的有效部分

有效的做法：

- 决策会话只写 PROMPT / DECISION，不碰源码；
- 执行会话按 PROMPT 改代码、跑门禁、写 REPORT；
- 用户逐态确认硬件状态；
- 每轮 PROMPT / REPORT / evidence 独立目录，不覆盖历史；
- 真机证据保存完整 `--test` 输出、原始帧、哈希、门禁数字；
- 代码审查发现 HIGH 后修严并复跑构建。

失效的做法：

- 决策会话写了过长矩阵，把产品语义、协议常量、具体设备实现混在一起；
- 执行会话多次按「最新裁决」覆盖前一版语义，导致语义漂移；
- 把子会话转述当成用户授权；USBPcap / ETW / run.ps1 授权必须回到用户确认；
- 多会话共享同一工作树时没有预先冻结二进制，造成 Node 75 证据分段反复重做。

## 6. 二进制基线冻结与共享工作树

本次一次重编译会让所有逐态证据变成跨二进制比较。后续规则：

1. 真机验收开始前冻结 `Voltide-Test.exe` SHA256、mtime、size；
2. 每个状态采集前后核对源码哈希与 exe 哈希；
3. 若 exe 改变，旧证据保留为独立分段，新证据重新建基线；
4. 不同二进制分段不做逐帧差分；
5. 只读验收会话不能与写源码会话同时依赖同一共享 exe。

## 7. 独立 worktree 逆向是对的

官方多彩驱动逆向使用独立 worktree，避免污染共享工作树，这是正确做法。该 worktree 从 `main` 切出，落后 `fix/battery-accuracy` 67 个提交；报告必须用绝对路径只读主工作树证据，并明确「旧 main 源码不代表当前实现」。

驱动逆向最终有价值的结论：

- `00` = 休眠 / 断开，`FF` = 唤醒 / 在线；
- 休眠期 `0x1A` 是缓存；
- 没有找到 FF 之外可直接落地的在线协议常量；
- 官方查询者身份未证明（USBPcap job limit flags、管理员 ETW PID 46344 事件 0 行）。

但这些结论不能替代用户在 Voltide 自己进程里的实测。最终第五轮证明：**Voltide 不能把 FF 当硬门槛。**

## 8. GUI 启动与 run.ps1 边界

- `Voltide.exe` 在本机会被 Smart App Control 拦截；
- `run.cmd` → `run.ps1` 的内存编译缺 `System.Runtime.InteropServices.WindowsRuntime.dll` 引用，触发 `CS1545`；
- `build.ps1` 已包含该引用，所以它能成功编译 GUI/Test；
- 本次不改启动脚本，采用与 `build.ps1` 同参数的临时编译方式启动 `%TEMP%\voltide-launch-gui.exe`；
- 托盘程序 `MainWindowHandle=0` 不等于没运行，需结合 `Responding=True`、进程路径、托盘截图/用户观察判断；
- 旧临时 GUI 会占用 `%TEMP%` exe，重新编译前必须只关闭该临时进程。

后续若要正式修启动体验，需单独授权改 `run.ps1` 一行 WinRT 引用；本次明确不做。

## 9. 文档与工作区状态

当前重要文档：

- `docs/sessions/2026-11-05-transport-charging-semantics/DECISION.md`：通用语义历史记录，部分旧灰态口径已撤回；
- `docs/sessions/2026-11-05-node75-reverse/REPORT.md` 与 `DECISION.md`：Node 75 只读逆向与裁决；
- `docs/sessions/2026-11-05-node75-last-day/REPORT.md`：Node 75 换货前真机证据，已收口 152 PASS / 0 FAIL；
- `docs/sessions/2026-11-05-delux-fix/round4/REPORT.md`：第四轮部分完成历史；
- `docs/sessions/2026-11-05-delux-fix/round5/REPORT.md`：第五轮最小修复，恢复日常可用；
- `.claude/worktrees/musing-feynman-0bfdcb/docs/sessions/2026-11-05-delux-driver-reverse/REPORT.md`：独立 worktree 驱动逆向报告；
- 根 `README.md`、正式 `docs/architecture` 未同步为第五轮最终语义，后续若交付需统一更新。

工作区仍为：

- 分支：`fix/battery-accuracy`
- 四个源码文件为未提交 `M`
- 多个 `docs/sessions/` 目录与 `run-error.txt` 未跟踪
- 默认 `git diff --check` 因 CRLF / 行尾空白仍 `EXIT=2`
- 未提交、未 push、未合并 main

## 10. 下一步建议（等用户方向，不主动开工）

1. 若准备交付：先统一 `README.md` / `docs/architecture` / `known-issues.md` 与第五轮语义；
2. 若要干净提交：单独处理 CRLF 或接受一次性 `core.whitespace=cr-at-eol` 门禁记录；
3. 若要正式启动体验：授权最小修 `run.ps1` 一行 WinRT 引用；
4. 若要继续 Node 75：等用户对 HID+BLE 双通道「一张卡 / 两张卡」裁决；
5. 若要补绿缓存边界：只能用真机稳定取得 `00`，不得恢复 FF 硬门槛。

## 11. /retrospect 运行结果

`/retrospect` 实际加载 `continuous-learning-v2` 的 evolve 流程。本机 `CLAUDE_PLUGIN_ROOT` 未设置，`python3` 不可用，改用 `py -3` 成功运行脚本；结果为：

```text
Need at least 3 instincts to analyze patterns.
Currently have: 0
```

因此没有可自动进化的 skill / command / agent 候选；本文作为本次项目内的经验沉淀。
