# 2026-11-04 — XInput 手柄“幽灵设备”排查与修复

## 现象

Xbox / 致动手柄从**有线模式切到无线模式**后，面板偶尔留下两张
“XBOX CONTROLLER”卡片，截图中两张都是 **5%**、都显示“电池放电中”，
无法判断哪一张是当前手柄；有时残留卡片一直不消失。

## 结论（根因）

**识别限制 + 代码 bug 叠加**，不是 UI 缓存问题：

1. **识别限制**：XInput 不提供手柄序列号，`Id` 只能按槽位号
   （`xinput-0` … `xinput-3`）。有线切无线时，旧槽位仍可能继续对
   `XInputGetState` 返回 `ERROR_SUCCESS`，新连接落在另一个槽位，
   于是同一只手柄被枚举两次，且两者在 UI 看来完全一样。
2. **代码 bug**：`Read()` 只判断 `BatteryType == 1`（有线），其余情况
   一律把 `BatteryLevel` 折算成百分比。`BatteryType == 0` 在 XInput 文档里
   是 `BATTERY_TYPE_DISCONNECTED`（设备未连接），但 `level 0` 被
   `PercentFor()` 折成 **5%**，并且 `Online = true`。这就是两张 5% 卡片的来源。

DeviceManager 每次 `Refresh()` 都会整体重建快照（`_snapshots = next`），
UI 也会让消失的设备淡出，所以旧卡片不是缓存残留——它每一轮都被
`Discover()` 重新枚举出来。

## 实测证据

本机（Windows 11）当时通过蓝牙连接着一只 Xbox Wireless Controller
（PnP 中 `BTHENUM\DEV_A05A5E20C0C3` 与“蓝牙 XINPUT 兼容的输入设备”均为 OK）。
用 P/Invoke 探针逐槽打印 `XInputGetState` / `XInputGetBatteryInformation`：

```
0: state_rc=1167 packet=0  batt_rc=1167 type=0 level=0
1: state_rc=0    packet=20 batt_rc=0    type=0 level=0
2: state_rc=1167 packet=0  batt_rc=1167 type=0 level=0
3: state_rc=1167 packet=0  batt_rc=1167 type=0 level=0
```

- `1167` = `ERROR_DEVICE_NOT_CONNECTED`；只有槽位 1 在应答。
- 槽位 1 的 `XInputGetBatteryInformation` 返回成功，但 `type=0`：
  **蓝牙连接的 Xbox 手柄在 Windows 上拿不到 XInput 电量**。
  连续采样时 `packet` 从 20 → 21，说明这是真实在线的设备，不是幽灵。

修复前 `.\Voltide-Test.exe --test` 对这条真实记录的输出：

```
name    : Xbox 手柄
path    : @xinput:1
online  : True
percent : 5%
detail  : XInput 四档
raw     : type=0 level=0
error   :
```

即：**一只真实的蓝牙手柄被显示成 5%**，与幽灵槽位的显示完全相同，
用户自然分不清。

## 修复内容（`src/Providers/XInputProvider.cs`）

1. **不再把 `BatteryType == 0` 当成 0 档电量。**
   `Read()` 对 type 0 返回 `Percent = null`、`Sleeping = true`、
   `Error = "XInput 未提供电量"`。卡片显示 `--` / “设备休眠中”，
   不再伪造 5%。这是项目“协议未知不许编造百分比”红线的直接应用。

2. **枚举层去重（幽灵槽位过滤）。**
   - `Discover()` 记录每个槽位的 `dwPacketNumber` 活跃时间：
     packet 变化即刷新时间；槽位首次出现时给一个完整宽限期。
   - 判定为幽灵需要同时满足：**自身包号静默超过 `QuietSeconds = 20s`**、
     **读不到电量**（`type 0` 或电池查询失败）、且**存在另一个活跃槽位**。
     不再返回该槽位。
   - 有有效电量读数的槽位即使静默也**永不判为幽灵**——那只是闲置的
     第二只手柄。两只手柄都活跃或都无法判断时同样不去重，宁可多显示也不误删。
   - 单次轮询失败不会清空历史；连续两次未出现才忘记该槽位，
     避免幽灵槽“闪断一次就重新获得宽限期”。

3. `XInputGetState` 改为 `out XInputState` 结构体调用，从而能读到
   `dwPacketNumber`；`Connected()` 合并进 `TryGetState()`。

## 验证

- `build.ps1` 通过：`GUI -> ...`、`Test -> ...`，退出码 0。
- 修复后 `.\Voltide-Test.exe --test` 的 XInput 记录：

```
path    : @xinput:1
online  : True
percent : null
detail  : XInput 无电量信息
raw     : type=0 level=0
error   : XInput 未提供电量
```

  只剩一条，且不再出现 5% 假读数（本机当前只有这一只手柄，
  幽灵槽位未复现，故“两条变一条”由下面的逻辑测试覆盖）。

- 去重逻辑独立测试（用 C# 5 编译器把 `XInputProvider.cs` 与测试文件一起编译，
  构造合成槽位数据，不依赖真机）：

```
PASS  ghost at slot 0 dropped
PASS  live pad at slot 1 kept
PASS  type-0 ghost dropped against live 2.4G pad
PASS  live 2.4G pad kept
PASS  silent wired slot kept (has a reading)
PASS  two live pads both kept
PASS  idle pad with a reading kept
PASS  lone quiet pad kept
PASS  first-sight grace keeps both
PASS  failed-query silent slot dropped
ALL PASS
```

- 未能实测：拔插手柄后的卡片消失/重现。需要真机操作；代码路径上
  `Discover()` 只返回 `XInputGetState` 成功的槽位，设备拔掉后槽位失败即不再返回。

## 已知限制

- 幽灵过滤依赖 `dwPacketNumber` 停止变化。如果残留槽位仍在周期性更新 packet，
  或它仍能报出有效电量（例如保留着旧的 `type 1` 有线读数），就不会被删除——
  XInput 没有序列号，这种槽位与“闲置的真实手柄”无法区分。
  有电量读数的槽位一律保留，避免误删第二只手柄。
- 蓝牙 Xbox 手柄本身报 `type 0`。若它长时间无输入、同时另一只手柄在活动，
  理论上可能被当成幽灵隐藏，直到它再次产生 packet（实测该手柄会周期性更新）。
- 蓝牙连接的 Xbox 手柄在 XInput 下拿不到电量，现在会显示 `--`；
  若要显示电量，需要走 HID/蓝牙电池服务，另开任务。
