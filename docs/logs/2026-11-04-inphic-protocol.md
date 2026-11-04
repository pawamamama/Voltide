# 2026-11-04 — 英菲克 IN9 电量适配器

## 目标

让 Voltide 读出英菲克 IN9 无线鼠标（2.4G dongle）的电量。
官方驱动 `Inphic IN9 GM.exe` 能显示电量，但协议未知，且直接 HID 写入全被拒。

## 结论

协议在 **usage page 0xFF00 / usage 0x0001 的 33 字节 feature report** 上，
report ID 为 **0x0C**。之前所有写入失败是因为用了 report ID 0，不是设备拒绝。

## 证据链

### 1. USBPcap 抓包失败（记录原因，避免下次重复踩坑）

- USBPcap 1.5.4 通过 winget 安装，服务 `USBPcap` 状态 Running。
- `\\.\USBPcap1`～`11` 全部 `CreateFile` 失败 `err=2`（设备不存在）。
- `pnputil /enum-drivers` 起初查不到 USBPcap：winget 只装了 exe，INF 未进驱动库。
  手动 `pnputil /add-driver "C:\Program Files\USBPcap\USBPcap.inf" /install` 后，
  驱动包 `oem0.inf` 入库，重启三个 `USB\ROOT_HUB30` 后系统日志出现
  `Detected unrecognized USB driver (\Driver\USBPcap)` —— 过滤器确实挂上了，
  但**控制设备对象仍未创建**，`GLOBALROOT\Device\USBPcapN` 也是 `err=3`。
- 本机根集线器全部是 AMD xHCI（`USB\ROOT_HUB30&VID1022&PID15B7/15B8/15B6`），
  `USBPcapCMD -I` 报 `Found standard HWID`，不需要 NonStandardHWIDs。
- 结论：这台机器上 USBPcap 1.5.4 无法用。没有继续在驱动层深挖。

### 2. 静态分析官方驱动（实际采用的路径）

`Inphic IN9 GM.exe` 是 32 位 MFC 程序（8.7 MB），导入表只有
`HidD_GetHidGuid / HidD_GetAttributes / HidD_GetPreparsedData / HidP_GetCaps /
HidD_FreePreparsedData / HidD_SetFeature / HidD_GetFeature`，说明它就是一个
纯 HID 应用。用 `objdump -d -M intel` 反汇编后：

- `HidD_SetFeature` IAT = `0x005EC1E0`，`HidD_GetFeature` IAT = `0x005EC1E4`。
- 电量函数在 **RVA `0x00432BCC`**，解析函数在 **RVA `0x00432E80`**。
- 构造帧（`0x00432C04`～`0x00432C2F`）：

```
buf 先 memset 0（0x400 字节），然后：
buf[0] = 0x0C                 ; report id
WORD[buf+1] = 0x2001          ; → buf[1]=0x01, buf[2]=0x20
buf[3] = 0x00
buf[4] = 递增计数器
WORD[buf+5] = 0x0000
HidD_SetFeature(handle, buf, 0x21)   ; 33 字节
Sleep(10)                             ; call ds:0x5EC450, push 0xa
memset(buf, 0xFF, 0x400); buf[0]=0x0C
HidD_GetFeature(handle, buf, 0x21)
```

- 有效性判断（`0x00432E8D` 起）：`buf[2]==0x20 && buf[3]==0x00`；
  调用方另判 `buf[6]!=0`。不满足时驱动会**重发一次查询再读**。
- 型号串：`buf[8..11]` 与 `"M909"`（0x4D 0x39 0x30 0x39）比较。
- 电量：`0x004331B2` `movzx eax,[ebx+0x12]` → `[esi+0xdeb2c]`，
  该字段在 UI 层与 `0x64` 比较，确认是 0–100 的百分比。
- 充电：`0x004331BC` 读 `buf[0x13]`：`1` → 状态 1；`2` → 状态 2 且电量强制
  `0x64`；其他 → 0。

### 3. 真机验证（2026-11-04，驱动运行中，未插线）

```
TX 0C 01 20 00 01 00 00 00 ...（33 字节）
RX 0C 01 20 00 01 01 10 00 4D 39 30 39 30 01 00 25 26 FF 41 00 FF 01 00 00 7E 5D 30 38 FF C7 67 09 6D
                                              M 9 0 9        ^^ 0x41 = 65       ^^ 0x13 = 0（未充电）
```

连续 3 轮结果一致；`Voltide-Test.exe --test` 输出 `percent : 65%`，`error` 为空。
官方驱动界面同时显示 **65%**（用户 2026-11-04 现场确认），与适配器读数一致。

### 4. 插线验证（2026-11-04）

插上 USB 线后（同一只 IN9 同时保留 2.4G 接收器）：

```
RX 0C 01 20 00 01 01 10 00 4D 39 30 39 30 01 00 25 26 FF 64 01 ...
                                                              ^^ 0x64 = 100   ^^ 0x13 = 1（充电中）
```

`Voltide-Test.exe --test` 输出 `percent : 100%`、`charging: True`、
`detail : 2.4G 充电中`，`[0x13]` 的 `1` = 充电中由此实测确认。

同一只鼠标插线时会额外枚举出有线接口 **PID `0x5B2E`**（同样是 `FF00/0001`、
33 字节 feature，回复格式与 `0x5B2F` 一致）。适配器只匹配 2.4G 接收器的
`0x5B2F`，否则同一只鼠标会出现两张卡片。

注意：插线瞬间电量字段从 65 跳到 100 并一直保持 100，属于固件在充电时的上报
行为，适配器照实显示、不做修正。

## 协议表

传输：usage page `0xFF00` / usage `0x0001`，feature report，**33 字节，report id `0x0C`**。

请求：

| 下标 | 值 | 含义 |
|---|---|---|
| `[0]` | `0x0C` | report id |
| `[1]` | `0x01` | 固定 |
| `[2]` | `0x20` | 查询标志（回复中原样回显） |
| `[3]` | `0x00` | 固定 |
| `[4]` | seq | 计数器，驱动每查一次 +1，设备回显 |
| `[5..32]` | `0x00` | 其余填零 |

回复（33 字节，读前缓冲区填 `0xFF`）：

| 下标 | 含义 |
|---|---|
| `[0]` | `0x0C` |
| `[2]` | `0x20`，有效标记 |
| `[3]` | `0x00` |
| `[6]` | 非 0 表示数据就绪 |
| `[8..11]` | 型号串，本机为 `"M909"` |
| `[0x12]` | **电量百分比 0–100** |
| `[0x13]` | 充电状态：`1` 充电中，`2` 充电且满电，其他为未充电 |

## 改动文件

| 文件 | 改动 |
|---|---|
| `src/Providers/InphicProvider.cs` | 新增适配器 |
| `src/Core/DeviceManager.cs` | 一行注册 `_providers.Add(new InphicProvider());` |

## 未验证项

- 充电状态字节 `[0x13]` 的 `1`（充电中）已插线实测；`2`（充满）仍来自反汇编，
  **未实测**——本机插线后一直读 `1` 且电量报 100，没有出现 `2`。
- 充电时电量字段固定在 100 的原因未解释（固件行为），适配器原样显示。
- `[0x15]` 在型号 `M909` 分支里被驱动当作额外标志使用，语义未确定，
  适配器不读该字节。
- 型号串 `"M909"` 只在本机这一只 IN9 上见到；适配器不强制校验它，
  以免同系列其他型号被拒。
