# PROMPT · 2026-11-04 · 合并后电量/状态语义审查与修复

> 自包含；执行会话只看这一份即可开工。

## 背景与证据

- 分支 `fix/battery-accuracy`，基线 `926fb37`（已合并 Delux / AULA / ZD-S32 状态修复）。
- 未 push、未合 main；主工作区不动，只在独立 worktree 工作。
- 已知状态见 `docs/bugs/known-issues.md` 与
  `C:\Users\wangw\AppData\Local\Claude-3p\side-session-notes\local_c1554010-c647-40bb-9dd8-da20c83e0254\2026-11-04-final-state.md`。

## 目标

对以下文件做代码审查，只修真实 bug / 高风险问题，最小 diff：

- `src/Providers/DeluxProvider.cs`、`AulaProvider.cs`、`BluetoothBatteryProvider.cs`、
  `NuphyProvider.cs`、`XInputProvider.cs`、`ZhidongBleProvider.cs`
- `src/UI/CardRenderer.cs`、`TrayApp.cs`、`MainForm.cs`
- `src/Core/Models.cs`、`DeviceManager.cs`

重点：状态语义一致性、缓存值是否被当实时值、断连是否保卡、重复卡片与误合并、
资源释放、C# 5 兼容、线程安全、百分比边界。

## 非目标

- 不加新功能、不重构 UI、不改协议常量。
- 不做需要用户物理插拔 / 抓包才能验证的改动。
- 不 push、不合 main、不改主工作区。

## 允许改的文件

上述范围 + `src/Program.cs`（仅诊断输出）+ 相关 `docs/`。

## 验收标准

1. 每个修复单独 commit，提交信息说明根因。
2. 每个修复后 `build.ps1` 通过、`Voltide-Test.exe --test` 无新增异常。
3. 无硬件无法验证的场景写进 REPORT 的「未验证项」。

## 必跑命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\Voltide-Test.exe --test
```

## 禁止事项

- 不为了让输出好看而改测试或诊断。
- 不用猜测的协议常量补洞。
- 不在没有编译验证的情况下声称完成。

## 分支与版本

- 分支：`claude/strange-varahamihira-030baa`（基于 `926fb37`）
- 版本号：不改
