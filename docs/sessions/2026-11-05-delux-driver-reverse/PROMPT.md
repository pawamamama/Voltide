# PROMPT · 2026-11-05 · 官方多彩驱动只读逆向

> 自包含指令。执行会话在独立 worktree 中工作，不需要回翻聊天。
> **只做只读逆向与报告：不改源码、不跑真机、不编译 Voltide、不碰共享工作树。**

## 背景

Voltide 当前工作目录 `D:\claudework\Voltide`，分支 `fix/battery-accuracy`，基线 `9821967`。主工作树里有多彩前几轮未提交的源码改动；Node 75 换货前验收正在使用当前共享 `Voltide-Test.exe` 采证据。为避免与它们冲突，本会话使用**独立 worktree**，所有结论只写到本会话自己的 `REPORT.md` 与 `evidence/`。

多彩 M700 Pro+ 当前问题：`round3` 为修复「接收器在、鼠标 OFF / 深度休眠但仍绿色放电中」，把无线写 `Percent` 收紧为必须有本轮 `FF` 链路帧；R1/R2/R3/R4 后端复测符合置灰，但 A 防回退时真机只有缓存 `0x1A 61 00`、没有 `FF`，导致 A 也被判 `sleeping=true / percent=null`。执行会话按停止条件停在证据冲突，不再改源码或重编译。

用户已通过官方驱动确认：休眠 / 未唤醒时驱动也读不到电量，用户一动鼠标就能读到。需要逆向官方驱动，找出它如何判断鼠标唤醒 / OFF、是否用私有 HID 通道 / 额外帧 / 电源事件，以及 ON 活跃时如何拿到 `FF` 或等价在线证据。

## 资料入口

用户给出的快捷方式路径：

```text
C:\Users\wangw\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\DELUX Gaming Mouse Driver\DELUX Gaming Mouse Driver.lnk
```

这只是 `.lnk` 快捷方式。执行会话必须**自己解析快捷方式目标**，定位驱动本体、配置、协议实现或日志，不得要求其它会话代查，也不得把 `.lnk` 本身当作协议证据。

前序证据可读：

- `docs/sessions/2026-11-05-delux-fix/evidence/round3/pre-R1.txt`、`pre-R2.txt`、`pre-R4.txt`
- `docs/sessions/2026-11-05-delux-fix/evidence/round3/final-R1.txt`、`final-R2.txt`、`final-R3.txt`、`final-R4.txt`、`final-R4-delay5m.txt`、`final-A.txt`
- 对应 `*-frames.txt` 原始帧探针
- `docs/logs/2026-11-04-delux-protocol.md`、`docs/logs/2026-11-04-battery-accuracy.md`
- `docs/sessions/2026-11-05-delux-fix/round3/PROMPT.md`

注意：独立 worktree 从已提交分支切出，**可能看不到主工作树里这些未提交的 evidence**。如在本 worktree 找不到，直接用绝对路径只读主工作树上述文件；不复制、不修改、不写入主工作树。

## 目标

写一份可交给多彩执行会话的只读逆向报告，明确回答：

1. 官方驱动如何判断鼠标 `ON / 活跃 / 休眠 / OFF`；
2. 是否有额外 HID 通道、Feature Report、电源 / PnP 事件、轮询帧或驱动侧状态；
3. ON 活跃时是否有 `FF` 链路帧之外的等价「本轮在线」证据；
4. 驱动在休眠 / 未唤醒时「读不到」与用户一动鼠标「能读到」之间，具体触发条件是什么；
5. 是否存在可直接用于 Voltide C# 5 / 零依赖实现的候选信号；没有就明确写没有，不编造常量。

## 非目标与禁止

- 不改任何 `src/**/*.cs`、不改 `build.ps1` / `run.ps1` / `run.cmd`、不编译 Voltide、不跑 `Voltide-Test.exe --test`。
- 不运行官方多彩驱动主程序，不安装 / 启动后台服务，不改注册表，不改设备配置，不抓 USB 包，不要求用户插拔。
- 不在主工作树写任何文件；不改 Node 75 证据；不碰共享 `Voltide-Test.exe`。
- 不替用户裁决产品口径；只给证据与候选信号。
- 不下载可执行文件；不执行从驱动目录找到的 `.exe` / `.dll` / 脚本。
- 不提交、不 push、不合并 main，不改 `.git` 历史或 remote。

## 只读方法

1. 解析 `.lnk` 的 TargetPath / WorkingDirectory / Arguments，记录原始值与来源。
2. 只读列出驱动安装目录：文件清单、版本元数据、配置文件、日志文件、资源字符串、导入表；优先明文 JSON / INI / XML / 日志 / JS / C# / 文本资源。
3. 对二进制只做静态字符串 / 资源 / 导入表观察；如需反汇编，先用一句话说明目的，只记录结论和必要片段，不动态调试。
4. 若发现安装包 / 压缩包，必须复制到本 worktree 内新建空目录后静态查看；**不要从该目录运行解释器、构建工具或脚本**；路径作为参数传入。
5. 搜索关键词：电池 / 电量 / percent / battery / charge / sleep / wake / OFF / ON / link / heartbeat / HID / feature report / `04 AA` / `1A` / `FF1C` / `0092` / `320F` / `228A` / `2289`，以及任何「唤醒后读取」相关日志文案。
6. 每条结论标注证据等级：`官方源码 / 官方配置 / 静态二进制线索 / 日志 / 仓库既有真机报文 / 推断 / 未定位`。不得把静态线索写成实测协议。

## 允许写入的文件

- 本 worktree 内 `docs/sessions/2026-11-05-delux-driver-reverse/REPORT.md`
- 本 worktree 内 `docs/sessions/2026-11-05-delux-driver-reverse/evidence/` 下文本文件

本 `PROMPT.md` 只读，不改。其它文件只读。由于 worktree 从已提交分支切出，若目录不存在可在上述路径新建；但不得写回主工作树。

## 验收标准

1. REPORT 写明 `.lnk` 解析结果、驱动本体路径、版本 / 文件清单与搜索范围。
2. REPORT 有一张「驱动状态信号 → 证据 → 可否用于 Voltide → 风险」表，至少覆盖 ON 活跃、休眠、OFF、插线、唤醒触发。
3. 对「是否能找到 FF 之外等价在线证据」给出明确结论：找到 / 未找到 / 只有候选但需真机验证；不猜。
4. 所有协议常量候选必须附原始字符串 / 文件偏移 / 配置行；没有证据的写「未定位」。
5. REPORT 末尾给多彩执行会话 1–3 条「下一轮实现 PROMPT 重点」，但不启动实现、不改代码。
6. REPORT 明确写「本轮未运行驱动、未改共享工作树、未重编译、未做真机测试」。

## 必跑检查

在独立 worktree 内：

```powershell
git status --short --branch
git rev-parse --show-toplevel
git diff --check
```

把输出写入 `evidence/`。`git diff --check` 若因 worktree 基线无改动应为 0；若出现既有仓库配置问题，如实记录，不修。

## 报告要求

按 `D:\claudework\_templates\claude-workspace-workflow.md` 第 4.5 节模板写到
`docs/sessions/2026-11-05-delux-driver-reverse/REPORT.md`：结论、资料清单、逆向得到的状态机 / 字段、证据、门禁数字、未验证项、遗留、建议下一轮 PROMPT 重点。

## 停止条件

1. 无法解析 `.lnk` 或定位驱动本体；
2. 继续分析必须运行官方程序、动态调试或抓包；
3. 找到的材料与现有真机证据冲突，需要用户先裁决；
4. 用户表示不再提供资料；
5. 需要写入主工作树或清单外文件。

满足任一条件时，已完成部分写进 REPORT，开头写「阻塞：等待用户提供材料 / 等待用户裁决」，不猜、不改源码。
