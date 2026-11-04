# REPORT · 2026-11-04 · 狼蛛 F87 Pro 卡片状态语义

## 结论

状态语义已按 `ebe53f3` 统一，并在其上补了两个缺口：

1. **纯有线也能出卡**：`Discover` 以前只在检测到接收器时建卡；现在接收器不在、
   只插线时用 `258A:010C` 的 HID 路径建卡，`Read` 返回
   `Online=true / Percent=null / Charging=true / ChargingKnown=false /
   Detail="USB 有线 · 仅充电状态"`。
2. **卡片 id 稳定**：改为固定 `aula-f87pro`。以前 id 由传输方式决定，切换
   2.4G / 有线会让 UI 淡出一张再淡入一张。

接收器与有线键盘同时在列时，卡片仍以接收器路径为键，`DeviceManager` 的同路径
去重继续挡住 `MchoseProvider`，不会出现第二张卡。

## 证据

- 充电位真机实测（`0x4A` 回复）：电池 `13 4A 01 00 02 64 01 ...`；
  插线 `13 4A 01 00 02 64 10 ...`；拔线回到 `01`。
- 官方驱动 `0x48a910` 把 `0x4A` 字节原样透传，无档位映射。
- `0x0A` 在本接收器上不回复（三种帧都试过）；`0x44` 是配置块。

## 验证

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

```
GUI  -> ...\Voltide.exe  (157,696 bytes)
Test -> ...\Voltide-Test.exe  (157,696 bytes)
```

`Voltide-Test.exe --test`（键盘当前未枚举，只能做回归）：

```
devices: 4
NuPhy Node 75 LP   percent null  error 电量不可读（该通道返回空值）
Node 75 LP-1       percent null  error 蓝牙未连接，缓存值不展示
致动超级传奇S        percent null  error 未找到 FF01/FF02 特征
Delux M700 Pro+    percent null
```

## 未验证

- **纯有线卡片未在真机验证**：用户切到有线并拔掉接收器后，系统里既没有
  `258A:010C` 也没有 `3554:FA09`（键盘未枚举，疑似线缆/模式开关/电源问题），
  实测被迫跳过。
- 2.4G 卡片在本次改动前验证过（`100% / 2.4G · 档位`）；改动后未再测。
- `0x4A` 究竟是连续百分比还是 100/75/50/25 档位仍未定论，需长时间放电观察。

## 下一步

1. 键盘能正常枚举后，分别验证：纯有线、有线+接收器、2.4G 三种状态各一张卡。
2. 若要定档位结论，做一次数小时放电采样（脚本在 `_inbox`，未入库）。
