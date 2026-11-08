# VERIFICATION REPORT · 2026-11-08 · round3（ZD-only）

```text
Build:     PASS  161,280 bytes (GUI/Test), BUILD_EXIT=0
Types:     PASS  C# 5 forbidden-syntax scan: 0 hits
Lint:      PASS  git diff --check / cr-at-eol: EXIT=0
Tests:     PASS  2/2 device states (wireless 74%, wired 100%)
Security:  PASS (static grep 0; security-reviewer 0 CRITICAL/0 HIGH)
Diff:      2 source files +184 / -27 (DeviceManager has no diff); 2 docs updated
Overall:   READY for user acceptance, with known limits
```

## 实测

| 状态 | 证据 | 关键字段 | 断言 |
|---|---|---|---|
| 无线（经典 Xbox 已连，ZD 未配对） | `final-classic-only.txt` | `percent=74%`, `raw=04 87 4A 01`, `charging=false`, `detail=BLE 无线`, `error` 空 | `PASS C` |
| 拔线回蓝牙（重新配对 Xbox 后） | `final-after-repair.txt` | `percent=91%`, `raw=04 87 5B 01`, `charging=false`, `detail=BLE 无线` | `PASS C` |
| 纯有线（无蓝牙） | `final-wired-final.txt` | `percent=100%`, `raw=04 87 64 01`, `charging=true`, `detail=BLE 有线充电`, `error` 空 | `PASS B` |

两次均为 `devices: 5`：AULA / Node 75 / 致动 / Delux / Xbox；`ZD-S-C3` 标准 BLE 废卡未出现。

## 门禁

`git status --short --branch`、`git diff --check`、`git -c core.whitespace=cr-at-eol diff --check`、`git diff --stat` 全 EXIT=0。改动仅 `ZhidongBleProvider.cs` 与 `BluetoothBatteryProvider.cs`；`DeviceManager.cs` 无 diff。

## 已知限制

- `ZhidongBleProvider.cs` 952 行，超过 800 行软上限。
- `ZD-S-C3` 必须保持不配对；配对后 Windows 常驻 BLE 链路，FF02 不通知。
- 拔线回蓝牙过渡态未验：当前无经典 Xbox 配对，拔线即关机。
- `BluetoothBatteryProvider` 在 FF00 枚举失败时保留带错误的 `0x180F` 卡（保守，不静默）。

## 只读审查

- code-reviewer：0 CRITICAL / 0 HIGH / 2 MEDIUM / 5 LOW，APPROVE。M1 身份路径缺在线判据（风险未实测）；M2 最终 PASS 走的是未配对旧发现路径，FF00 身份分支未在最终三态覆盖。
- security-reviewer：0 CRITICAL / 0 HIGH / 1 MEDIUM / 4 LOW，无阻断。
