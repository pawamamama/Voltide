# REPORT · 2026-11-04 · Node 75 充电状态

## 结论

完成。蓝牙侧确认**没有任何充电位**（GATT 全量枚举 + Windows 属性 + 连续 6 次
实时读取）；2.4G 在插线与拔线两种状态下整块 64 字节 profile 数据全为 `00`，
同样没有电量或充电字节。UI 已改为尊重 `ChargingKnown=false`，显示“充电状态未知”。

## 根因

- 标准 BLE 电池服务 `0x180F` 只定义 `0x2A19`（百分比），不定义充电状态；
  Node 75 没有厂商服务，也没有 `0x2BED` Battery Level Status。
- Windows 对该设备不暴露 `System.Devices.BatteryLife` /
  `BatteryPlusCharging`（均为 null）。
- `NuphyProvider` 的 `Charging = wired || pct >= 100` 是推断，不是协议位。
- 旧 UI 直接使用 `Charging`，没有检查 `ChargingKnown`，于是把推断显示成了
  “电池充电中 / 电池放电中”。

## 改动清单

| 文件 | 改了什么 | 行数变化 |
|---|---|---|
| `src/UI/CardRenderer.cs` | `ChargingKnown=false` 时状态显示“充电状态未知” | +6 / -3 |
| `src/UI/TrayApp.cs` | 托盘仅在 `Charging && ChargingKnown` 时显示“充电中” | +2 / -2 |
| `src/Program.cs` | `--test` 增加 `chgKnown` 输出 | +1 |
| `docs/bugs/known-issues.md` | KI-02 更新为 UI 已尊重未知状态；KI-09 补 GATT 枚举证据 | +8 / -3 |
| `docs/architecture/providers.md` | 蓝牙章节与 provider 检查清单补充 UI 约定 | +4 / -2 |
| `docs/logs/2026-11-04-nuphy-charging.md` | GATT 原始字节、Windows 属性、连续读取记录 | 新增 |
| `docs/README.md` | 日志索引 | +1 |
| `docs/sessions/2026-11-04-nuphy-charging/` | PROMPT + REPORT | 新增 |

## 证据

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
./Voltide-Test.exe --test
```

GATT 全量枚举（插线充电、蓝牙模式）：

```
SERVICE 00001800 / 00001801 / 0000180A / 0000180F / 00001813 / 00001812
0x180F CHAR 00002a19-... props=Read, Notify
0x2A19 READ = 64
```

无厂商 128-bit 服务；无 `0x2BED` / `0x2BEC`；`0x1812` 为 `DeniedBySystem`。

连续实时读取（每 4 秒，`Uncached`）：

```
00:04:58.784 read#1 byte=64 conn=Connected
00:05:02.816 read#2 byte=64 conn=Connected
...
00:05:19.073 read#6 byte=64 conn=Connected
```

`--test` 关键行：

```
name    : Node 75 LP-1
percent : 100%
charging: False
chgKnown: False
detail  : 蓝牙（实时）
raw     : 2A19=64
```

2.4G 配置口（插线充电 / 拔线无线两组）：

```
# 插线：两个接口 19F5:2620 (Dongle) 与 19F5:1030 (wired)
mode  reply : 00 AA 04 FF 10 10 00 ...        profile=0
block 0..55 : 00 AA 05 FF 38 38 00 00 ...     payload 全 00
block 56..63: 00 AA 05 FF 40 08 38 00 00 ...  payload 全 00
read +32, 1B: 00 AA 05 FF 21 01 20 00 00 ...  00

# 拔线：只剩 19F5:2620，回复与上面完全相同
```

## 门禁数字

- 测试：`devices: 4`，无异常，进度约 1 秒
- 构建：成功（GUI 156,160 bytes；Test 156,160 bytes）
- 静态检查：未跑（无 lint 配置）

## 反证 / 变异测试

未做。UI 文案分支没有自动化测试；只能通过代码审查和 `--test` 的
`chgKnown` 字段确认数据侧行为。

## 未验证项

- 面板实际渲染文案（未启动 GUI 截图）。
- GATT 通知订阅（C# 5 编译器无法订阅 WinRT 事件，CS1545）。
- 2.4G 抓包时键盘是否处于唤醒状态未单独确认；插线和拔线两组回复一致，
  但无法区分“键盘休眠返回全零”和“固件本就不填数据”。

## 遗留

- 若要继续找充电位，需要尝试未公开的命令或抓 USB 流量；现有两组帧中
  没有任何候选字节，不能据此猜测。
- 若找到充电位，在 `NuphyProvider` 设置 `Charging` 与 `ChargingKnown=true`，
  并更新 KI-02。

## 建议下一轮 PROMPT 的重点

1. 2.4G 充电/放电两组帧的对比与结论。
2. 若确认无充电位，评估是否把“充电状态未知”改为更短的文案。

## 追加：状态语义统一

按“Detail 只表示传输，状态只表示连接/电量/充电”的规则收敛：

| 条件 | 卡片状态 | 托盘 |
|---|---|---|
| `Sleeping` | 设备休眠中 | 休眠中 |
| `!Online && !Sleeping` | 设备未连接 | 未连接 |
| `Online && !Percent` | 电量不可读 | — |
| `Online && Percent && !ChargingKnown` | 充电状态未知 | 百分比 |
| `Online && Percent && ChargingKnown` | 电池充电中 / 电池放电中 | 百分比 |

- `Detail` 统一为传输来源：`蓝牙` / `2.4G` / `USB 有线`；不再混入
  “实时 / 缓存 / 未连接”等状态词。
- `NuphyProvider`：PID `0x2620`（`Node 75 LP Dongle`）即使 mode 回复为 0，
  也标 `2.4G`；`0x1030` 标 `USB 有线`。
- `BluetoothBatteryProvider`：无实时链路时 `Online=false`、`Sleeping=false`，
  不展示缓存值，状态为“设备未连接”。
