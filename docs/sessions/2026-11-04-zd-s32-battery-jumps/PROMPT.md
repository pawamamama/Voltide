# PROMPT · 2026-11-04 · ZD-S32 电量跳变与卡片丢失

> 执行会话自包含指令。先抓原始通知序列，再按数据修复。

## 背景与证据

- 用户看到 34% → 切有线几秒后 60%；连续 `--test` 66→67%，随后同一分钟内
  卡片 4 次消失。
- 已知协议：`03 87 <sn>` → `04 87 <percent> <sn>`；有线时 BLE 停止广播；
  短间隔连接会让手柄暂时不应答。
- 现有实现已有 sn 校验，但 handler 取第一帧后才校验，迟到帧会导致误报错误。

## 目标

1. 确认并加固序号校验：只接受 `data[1]==0x87` 且 `data[3]==本次 sn` 的帧，
   旧序号/迟到帧直接忽略并继续等，不得采信。
2. 标注读数来源：无线为 `BLE 无线`，有线为 `BLE 有线充电`，缓存分别标注；
   传输切换不得伪装成同一来源。
3. 读取失败/休眠时保留卡片：`Sleeping=true`、保留上次值由 UI 灰显；
   有线时仍 `Charging=true`。
4. 广播漏扫时不要丢卡：若 XInput 槽仍活跃，用记住的 BLE 地址继续尝试。
5. 有线充电标记保持（上一轮已实现）。

## 非目标

- 不添加数值平滑/伪造中间值。
- 不逆向 USB HID 电量通道。
- 不 push、不合 main、不改主工作区。

## 允许改的文件

- `src/Providers/ZhidongBleProvider.cs`
- `docs/logs/2026-11-04-zd-s32-battery.md`
- `docs/sessions/2026-11-04-zd-s32-battery-jumps/*`

## 验收标准

1. `build.ps1` 成功。
2. 原始通知抓包显示每次回复的 sn 与请求一致，无迟到帧被采用。
3. `--test` 读成功时 `detail` 为 `BLE 有线充电` 或 `BLE 无线`，百分比连续。
4. 强制不可达地址时卡片仍存在：`online=False, sleeping=True, charging=True`。
5. 有线读后 USB/经典 Xbox PnP 仍 `OK`。

## 必跑命令

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\Voltide-Test.exe --test
```

## 禁止事项

- 不写死地址到源码。
- 不把跳变值平滑成编造值。
- 不扩大范围。

## 分支与版本

- 分支：`fix/zd-s32-battery-jumps`
- 基于：`3a911d2`（`4f1e6af` + 有线充电修复）
- 版本号：不改

## 报告要求

写 `docs/sessions/2026-11-04-zd-s32-battery-jumps/REPORT.md`。
