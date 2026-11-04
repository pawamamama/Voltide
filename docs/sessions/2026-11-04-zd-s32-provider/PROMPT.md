# PROMPT · 2026-11-04 · 致动 ZD-S32 BLE 电量 provider

> 执行会话自包含指令。协议已实测，目标是把原型落成正式 provider。

## 背景与证据

- 现状：经典 Xbox HID 连接可用；XInput 返回 `type=0`，读不到电量。
- 已确认：
  - BLE 广播名 `ZD-S-C3`，地址不写死，通过被动扫描发现。
  - 服务 `FF00`，写 `FF01`（WriteWithoutResponse），通知 `FF02`（Notify）。
  - 查询帧 `03 87 <sn>`；回复 `04 87 <percent> <sn>`，`percent` 为 0–100。
  - 实测：`04 87 31 00` = 49%，`04 87 29 00` = 41%，`04 87 28 01` = 40%。
  - 经典 Xbox 连接保持时读 BLE，PnP 经典 HID 仍为 `OK`；用户确认游戏内手柄/Home 正常。
- 相关文件：
  - `src/Providers/ZhidongBleProvider.cs`（原型）
  - `src/Core/DeviceManager.cs`（按 `HidPath` 首次认领去重）
  - `src/Providers/XInputProvider.cs`（XInput 卡片 `@xinput:<slot>`）
  - `docs/logs/2026-11-04-zd-s32-battery.md`

## 目标

1. 正式 provider：按需连接 BLE、读一帧、立即断开；成功缓存 60 秒。
2. 自动发现：被动扫描 `ZD-S` 广播，不写死地址。
3. 与 XInput 卡片去重：当且仅当只有一个 XInput 槽活跃时，认领
   `@xinput:<slot>`，让一张卡同时拥有手柄身份和 BLE 百分比；
   多槽时不得猜测，回退为独立 BLE 卡。
4. 卡片显示名「致动超级传奇S」。

## 非目标

- 不实现灯效、震动、宏等其它命令。
- 不改 `fix/battery-accuracy` 分支或主工作区。
- 不把 BLE 连接常驻；不做后台轮询。
- 不新增第三方依赖。

## 允许改的文件

- `src/Providers/ZhidongBleProvider.cs`
- `src/Core/DeviceManager.cs`（仅注册）
- `build.ps1`（仅 WinRT 事件所需引用）
- `docs/logs/2026-11-04-zd-s32-battery.md`
- `docs/sessions/2026-11-04-zd-s32-provider/*`
- `docs/README.md`（仅索引）

## 验收标准

1. `build.ps1` 退出码 0，GUI/Test 均生成。
2. `Voltide-Test.exe --test` 中只有一张致动手柄卡，名称为「致动超级传奇S」，
   `percent` 为 0–100，`error` 为空；不再出现独立的「Xbox 手柄」卡。
3. 读后经典 Xbox HID 仍在线（PnP 状态 `OK`）。
4. 同一进程内 60 秒内再次刷新不再新建 BLE 连接。
5. 只有一个 XInput 槽时才认领；多槽时保留独立 BLE 卡。

## 必跑命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\Voltide-Test.exe --test
```

关键输出贴进 REPORT。

## 禁止事项

- 不扩大范围，不动 UI 绘制。
- 不为了让测试通过而改测试。
- 不 push、不合并 main。
- 不写死 BLE 地址或本机路径。

## 分支与版本

- 分支：`claude/funny-panini-cc4130`（worktree）
- 基于：`6450541` + 本轮前两个提交（`7c7e294`、`e88f353`）
- 版本号：不改

## 报告要求

按 `REPORT 模板` 写 `docs/sessions/2026-11-04-zd-s32-provider/REPORT.md`。
