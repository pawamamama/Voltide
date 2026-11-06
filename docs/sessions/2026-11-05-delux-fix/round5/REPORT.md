# REPORT · 2026-11-06 · 多彩最小修复：恢复日常可用（第五轮）

## 结论

**完成：多彩 M700 Pro+ 已恢复日常可用。** 第五轮按用户最新裁决删除「本轮必须有 `FF` 才写 `Percent`」的全部复杂度，改回「收到 `0x1A` 且无明确 `00` 链路帧即在线显示 byte8/byte9；明确 `00` 才休眠；拔接收器由 HID 枚举消失自然删卡」。三步验收全部通过，用户不需要再逐态复测旧轮状态。

本轮未改 UI / 启动脚本 / 其它设备 / 协议常量；未提交 / 未 push / 未合并 main。

## 根因

第四轮把短查询窗口内不稳定的 `FF` 链路帧当成写实时电量的硬门槛，导致鼠标正常活跃、`0x1A` 电量帧可读时仍显示「设备休眠中 / 证据不足」。用户实际试用证明这比 OFF 时偶尔回放缓存值更不可接受。第五轮按用户裁决恢复以 `0x1A` 为在线读数依据，只保留明确 `00` 作为休眠信号。

## 改动清单

| 文件 | 改了什么 | 行数变化 |
|---|---|---|
| `src/Providers/DeluxProvider.cs` | 删除 `LinkEvidenceAttempts`、`ReadAgainForLinkEvidence`、`batteryAfterLink`、`freshBattery`、`lastAfterLink`、`linkUp` 与「无 FF 即证据不足」分支；`CollectBattery` 只识别明确 `00` 链路帧；有 `0x1A` 且无 `00` 写 `Online=true / Percent=byte8 / Charging=byte9 / Detail=2.4G / Error=空`；纯有线保持不变 | 见 `git-diff-stat.txt` |
| `src/UI/CardRenderer.cs`、`src/UI/MainForm.cs`、`src/UI/TrayApp.cs` | 本轮未改；工作树里三处 `M` 均为前几轮遗留，按第五轮 PROMPT 不撤销、不提交、不覆盖 | 0（本轮） |
| `docs/sessions/2026-11-05-delux-fix/evidence/round5/*` | 新建构建、在线、断开、git 门禁、源码 grep 证据 | 新增 |
| `docs/sessions/2026-11-05-delux-fix/round5/REPORT.md` | 新建本报告 | 新增 |
| `run.ps1` / `run.cmd` / `build.ps1` / `src/Core/*` / 其它 provider / 旧 PROMPT/REPORT/evidence | **未改** | 0 |

补充审计后，发送失败、无 `0x1A` 回复、异常、全零首包均改为 `Online=true / Percent=null / Error=本轮不可读或设备未就绪`，不会因缺少回复而被 UI 隐藏/灰掉；只有明确 `00` 保留 `Sleeping=true`。只读 code-reviewer 指出纯有线异常帧会被误标 `2.4G`，已按 PID 选择 `USB 有线` 或 `2.4G`，并重编译为最终二进制。

## 三步验收

### 1. 构建

命令：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./build.ps1
```

最终 `evidence/round5/build.txt`：

```text
Compiling GUI (34 files)...
Compiling console test build...
GUI  -> D:\claudework\Voltide\Voltide.exe  (159,744 bytes)
Test -> D:\claudework\Voltide\Voltide-Test.exe  (159,744 bytes)
EXIT=0
5cd3cfda0d0833e9e7322fcfeab3edf6f8268edd6d22f98d005732f6a89c4b11 *Voltide-Test.exe
```

中间曾有两个编译版本：`4f33ce3b…`（初版最小修复）与 `86340802…`（补充审计修复）；最终 `5cd3cfda…` 仅再修纯有线异常帧 `Detail`，不影响 2.4G 在线/断开路径。

### 2. 正常 2.4G 在线、未插线

用户确认「在线已就绪」后运行：

```powershell
./Voltide-Test.exe --test
```

`evidence/round5/online.txt` 关键输出：

```text
devices: 4
name    : Delux M700 Pro+
vid/pid : 320F:228A
online  : True
sleeping: False
percent : 93%
charging: False
chgKnown: True
detail  : 2.4G
raw     : 04 00 00 1A 00 00 00 00 5D 00 ...
error   :
EXIT=0
```

`raw` byte 8 `5D` = 93，与 percent 一致；byte 9 `00` 与 `charging=False` 一致；不再出现「证据不足：没有链路证据」或「设备休眠」。其它设备卡仍在。PASS。

### 3. 拔掉 2.4G 接收器

用户确认「已拔接收器」后运行：

```powershell
./Voltide-Test.exe --test
```

`evidence/round5/disconnected.txt` 关键输出：

```text
devices: 3
name    : AULA F87 Pro
name    : ZD-S
name    : Node 75 LP-1
EXIT=0
```

输出中无 `Delux M700 Pro+` / `320F` 卡，其它设备卡仍在。PASS。

可选明确 `00` 深休眠状态本轮未构造，按 PROMPT 记为未验证，不伪造。

## 已知代价（用户已裁决接受）

如果鼠标确实 OFF / 深休眠，但接收器仍回放缓存 `0x1A` 且本轮没有明确 `00` 链路帧，会再次显示旧百分比。用户已明确「一直休眠」更不可接受，因此本轮优先恢复日常可用；没有把 `FF` 条件以另一个名字偷偷加回来，也没有恢复时间阈值、系统空闲或固定等待。

## 门禁数字

- 构建：最终 `build.ps1` 1/1 成功，退出码 0，GUI/Test 均 159,744 bytes。
- 在线 `--test`：1/1 `EXIT=0`，`online=True / 93% / 2.4G / error 空`，byte8 `5D` 一致。
- 断开 `--test`：1/1 `EXIT=0`，`devices=3`，无 Delux/320F 卡。
- 源码复杂度 grep：`source-grep.txt` 为空，确认无 `LinkEvidenceAttempts`、`ReadAgainForLinkEvidence`、`batteryAfterLink`、`freshBattery`、`lastAfterLink`、`StaleAfterMs`、`GetLastInputInfo`、3.56 秒、5 分钟、`Sleep(`。
- `git status --short --branch`：`fix/battery-accuracy`，四个源码文件 `M`（其中三个 UI 文件为前轮遗留），多个未跟踪 `docs/sessions/` 目录及 `run-error.txt`。
- `git diff --check`：默认仍因既有 UI 文件 CRLF 新增行报 trailing whitespace，记录为 `EXIT=2`；`git -c core.whitespace=cr-at-eol diff --check` 为 `EXIT=0`。未改 `.gitattributes` / Git 配置。
- `git diff --stat`：四个源码文件，138 insertions / 113 deletions（含前轮累计，不是第五轮单独 diff）。
- 只读 `code-reviewer`：`APPROVE`，0 CRITICAL / 0 HIGH / 2 MEDIUM / 0 LOW。MEDIUM 1（纯有线异常帧误标 2.4G）已修；MEDIUM 2（工作树仍有前轮 UI 改动）按 PROMPT 不扩范围，仅在 REPORT 说明。
- 未提交、未 push、未合并 main；`.git` 历史与 remote 未改。

## 反证 / 变异测试

本轮没有新增独立测试框架；三步真机验收即 PROMPT 指定的反证：正常在线不再显示「设备休眠/证据不足」而是 `online=True / 93%`；拔接收器 `--test` 从 `devices: 4` 变为 `devices: 3` 且无多彩卡。`source-grep.txt` 为空证明第四轮 `FF` 复杂度没有残留。未做源码级变异测试。

## 未验证项

1. 明确 `00` 链路帧的深休眠状态本轮未构造；可选验收写「未验证」。
2. 纯有线 `320F:2289` 真实帧本轮未逐态测；只由源码保留既有路径，并修复了异常帧 `Detail`。
3. GUI / 托盘 / 侧栏视觉按用户裁决不做截图，由用户自己实测。
4. 默认 `git diff --check` 的 CRLF `EXIT=2` 仍存在，未改 Git 配置。
5. 最终 `5cd3cfda…` 与 `online.txt` / `disconnected.txt` 对应的 `86340802…` 之间只差纯有线异常帧 `Detail`；按第五轮 PROMPT 未重跑旧状态，这两份验收输出用于证明 2.4G 在线/断开路径，未覆盖纯有线异常帧。

## 遗留

1. OFF / 深休眠但无 `00` 时可能显示缓存旧值，是用户明确接受的已知代价。
2. 前几轮 UI 的三处源码改动仍在工作树，本轮不改、不撤销、不提交。
3. `code-reviewer` MEDIUM 2 关于「交付范围仍含前轮 UI 改动」若后续要求单文件交付，需要用户/决策会话单独裁决，不能用第五轮 PROMPT 扩范围。
4. 默认 CRLF 门禁差异保留；是否统一 `.gitattributes` / Git 配置由用户决定。
5. `docs/logs/2026-11-04-delux-protocol.md`、`docs/bugs/known-issues.md` 本轮未追加/更新。

## 建议下一轮 PROMPT 的重点

1. 若用户要求消除「OFF 无 00 显示缓存旧值」的已知代价，必须重新给出明确产品裁决；不要静默恢复 `FF` 条件。
2. 若要求单文件交付或提交，需明确如何处理前几轮遗留 UI 改动与 CRLF 门禁。
3. 若要验证明确 `00` 深休眠，给出稳定物理构造步骤并单独验收，不要重做 A/R1–R4。
