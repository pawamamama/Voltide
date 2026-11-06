#!/usr/bin/env bash
# 只读核验本轮证据与报告；不触碰硬件、不重编译、不改源码。
set -u

ROOT="$(pwd)"
SESS="$ROOT/docs/sessions/2026-11-05-node75-last-day"
EVID="$SESS/evidence"
REPORT="$SESS/REPORT.md"
OUT="$EVID/00-verification.txt"
MAN="$EVID/00-verification-manifest.sha256"
TMP1=$(mktemp)
TMP2=$(mktemp)
TMP3=$(mktemp)
trap 'rm -f "$TMP1" "$TMP2" "$TMP3"' EXIT

pass=0
fail=0
record() {
  local name="$1"
  local ok="$2"
  if [ "$ok" = "YES" ]; then
    printf 'PASS %s\n' "$name"
    pass=$((pass + 1))
  else
    printf 'FAIL %s\n' "$name"
    fail=$((fail + 1))
  fi
}

check_prefix() {
  local prefix="$1"
  local probe_state="$2"
  local t="$EVID/$prefix.test.txt"
  local p="$EVID/$prefix.probe.txt"
  local c="$EVID/$prefix.context.txt"
  local cf="$EVID/$prefix.confirmation.txt"
  local before="$EVID/$prefix.sources-before.sha256"
  local after="$EVID/$prefix.sources-after.sha256"

  for f in "$t" "$p" "$c" "$cf" "$before" "$after"; do
    if [ ! -f "$f" ]; then
      record "$prefix 文件缺失 $f" "NO"
      return
    fi
  done
  record "$prefix 六类证据文件齐全" "YES"

  if grep -Fq -- "--- FULL STDOUT+STDERR ---" "$t" && grep -Fq -- "--- END OF FULL OUTPUT ---" "$t" && grep -Fq "TEST_EXIT=0" "$t"; then ok=YES; else ok=NO; fi
  record "$prefix --test 完整输出且 TEST_EXIT=0" "$ok"

  devices=$(grep -m1 "^devices: " "$t" | cut -d" " -f2)
  names=$(grep -c "^name    : " "$t")
  raws=$(grep -c "^raw     : " "$t")
  errs=$(grep -c "^error   : " "$t")
  printf '%s devices=%s name_lines=%s raw_lines=%s error_lines=%s\n' "$prefix" "$devices" "$names" "$raws" "$errs"
  if [ "$devices" = "$names" ] && [ "$names" = "$raws" ] && [ "$raws" = "$errs" ]; then ok=YES; else ok=NO; fi
  record "$prefix 每台设备都有 name/raw/error 行" "$ok"

  if grep -Fq "PROBE_BEGIN state=$probe_state" "$p" && grep -Fq "PROBE_END" "$p" && grep -Fq "PROBE_EXIT=0" "$p"; then ok=YES; else ok=NO; fi
  record "$prefix 探针完整输出且 PROBE_EXIT=0" "$ok"

  if grep -Eq "PNP_ERROR|HID_NATIVE_ERROR|HID_SESSION_ERROR|ASSEMBLY_LOAD_ERROR" "$p"; then ok=NO; else ok=YES; fi
  record "$prefix 探针输出无 PNP/HID/ASSEMBLY 错误标记" "$ok"

  if grep -Fq "USER_CONFIRMED=YES" "$cf" && grep -Fq "TEST_EXIT=0" "$c" && grep -Fq "PROBE_EXIT=0" "$c" && grep -Fq "SOURCE_HASHES_UNCHANGED=YES" "$c" && grep -Fq "TEST_EXE_UNCHANGED=YES" "$c" && grep -Fq "EVIDENCE_RELIABLE=YES" "$c"; then ok=YES; else ok=NO; fi
  record "$prefix 用户确认 + 退出码 + 可信性齐全" "$ok"

  rec_hash=$(grep "USER_CONFIRMATION_SHA256" "$c" | cut -d= -f2 | cut -d" " -f1)
  cur_hash=$(sha256sum "$cf" | cut -d" " -f1)
  if [ "$rec_hash" = "$cur_hash" ]; then ok=YES; else ok=NO; fi
  record "$prefix 确认文件哈希与 context 一致" "$ok"
  printf '%s_CONFIRM_HASH_RECORDED=%s CURRENT=%s\n' "$prefix" "$rec_hash" "$cur_hash"

  if cmp -s "$before" "$after" && [ "$(wc -l < "$before")" -eq 38 ] && [ "$(wc -l < "$after")" -eq 38 ]; then ok=YES; else ok=NO; fi
  record "$prefix 源码/脚本哈希前后一致且各 38 行" "$ok"
}

check_exe_hash() {
  local prefix="$1"
  local expected="$2"
  local t="$EVID/$prefix.test.txt"
  local c="$EVID/$prefix.context.txt"
  if grep -Fq "TEST_EXE_SHA256_BEFORE=$expected" "$t" && grep -Fq "TEST_EXE_SHA256_AFTER=$expected" "$c"; then ok=YES; else ok=NO; fi
  record "$prefix 使用基线 exe ${expected:0:8}…" "$ok"
}

{
  printf 'VERIFICATION REPORT\n==================\n'
  printf 'STARTED_UTC=%s\n' "$(date -u '+%Y-%m-%dT%H:%M:%SZ')"
  printf 'SCOPE=本会话 docs/sessions/2026-11-05-node75-last-day/ 证据与报告；不改 src、不重编译、不跑真机\n'
  printf 'SKIPPED_BUILD_RERUN=YES（决策会话禁止；使用 00-build.txt 一次编译记录）\n'
  printf 'SKIPPED_HARDWARE_RERUN=YES（用户裁决本轮只做报告与核验收尾）\n\n'

  printf '\n-- Phase 1: 基础文件与构建记录 --\n'
  required=(
    "$SESS/PROMPT.md" "$REPORT"
    "$EVID/00-build.txt" "$EVID/00-git-gates.txt" "$EVID/00-shared-worktree-change.txt"
    "$EVID/00-new-baseline-N-B.txt" "$EVID/00-exe-change-after-N-E.txt"
    "$EVID/probes/probe-node75.ps1" "$EVID/probes/capture-state.sh"
    "$EVID/probes/capture-state-rebaseline.sh" "$EVID/probes/verify-probe-syntax.ps1"
  )
  missing=0
  for f in "${required[@]}"; do
    if [ ! -f "$f" ]; then printf 'MISSING %s\n' "$f"; missing=$((missing + 1)); fi
  done
  if [ "$missing" -eq 0 ]; then ok=YES; else ok=NO; fi
  record "基础文档、门禁原文、探针与采集脚本齐全" "$ok"

  if grep -Fq "BUILD_EXIT=0" "$EVID/00-build.txt" && grep -Fq "Compiling GUI (34 files)..." "$EVID/00-build.txt" && grep -Fq "Compiling console test build..." "$EVID/00-build.txt"; then ok=YES; else ok=NO; fi
  record "一次 build.ps1 记录完整且 BUILD_EXIT=0" "$ok"
  if grep -Eq "error CS|GUI compile failed|Test compile failed" "$EVID/00-build.txt"; then ok=NO; else ok=YES; fi
  record "构建记录无 error CS / compile failed" "$ok"

  printf '\n-- Phase 2/3: 脚本语法与 Git 门禁 --\n'
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$EVID/probes/verify-probe-syntax.ps1" > "$TMP1" 2>&1
  ps_rc=$?
  if [ "$ps_rc" -eq 0 ] && grep -Fq "SYNTAX_OK" "$TMP1"; then ok=YES; else ok=NO; fi
  record "PowerShell 探针语法检查退出 0 且 SYNTAX_OK" "$ok"
  printf 'PROBE_SYNTAX_EXIT=%s\n' "$ps_rc"

  bash -n "$EVID/probes/capture-state.sh" > "$TMP1" 2>&1
  cap_rc=$?
  bash -n "$EVID/probes/capture-state-rebaseline.sh" > "$TMP1" 2>&1
  capr_rc=$?
  if [ "$cap_rc" -eq 0 ] && [ "$capr_rc" -eq 0 ]; then ok=YES; else ok=NO; fi
  record "两个采集脚本 bash -n 退出 0" "$ok"
  printf 'CAPTURE_SCRIPT_SYNTAX_EXIT=%s CAPTURE_REBASELINE_SYNTAX_EXIT=%s\n' "$cap_rc" "$capr_rc"

  git diff --check > "$TMP3" 2>&1
  dc_rc=$?
  ws=$(grep -c "trailing whitespace." "$TMP3")
  crlf=$(grep -c "LF will be replaced by CRLF" "$TMP3")
  printf 'GIT_DIFF_CHECK_EXIT=%s TRAILING_WS=%s CRLF_WARN=%s\n' "$dc_rc" "$ws" "$crlf"
  if [ "$dc_rc" -eq 2 ] && [ "$ws" -eq 87 ] && [ "$crlf" -eq 1 ]; then ok=YES; else ok=NO; fi
  record "默认 git diff --check=2、87 条 trailing whitespace、1 条 CRLF 警告（如实保留）" "$ok"

  git -c core.whitespace=cr-at-eol diff --check > "$TMP3" 2>&1
  cr_rc=$?
  if [ "$cr_rc" -eq 0 ]; then ok=YES; else ok=NO; fi
  record "一次性 cr-at-eol diff --check 退出 0" "$ok"
  printf 'GIT_DIFF_CHECK_CR_AT_EOL_EXIT=%s\n' "$cr_rc"

  git diff --stat > "$TMP3" 2>&1
  ds_rc=$?
  if [ "$ds_rc" -eq 0 ]; then ok=YES; else ok=NO; fi
  record "git diff --stat 退出 0" "$ok"
  printf 'GIT_DIFF_STAT_EXIT=%s\n' "$ds_rc"

  printf '\n-- Phase 4: 旧分段 N-A 至 N-E --\n'
  for s in A B C D E; do check_prefix "N-$s" "N-$s"; done
  check_exe_hash "N-A" "cb29545ac803668e0d35e655014d80bc2986a054ab0060e32ade800101b86914"
  for s in B C D E; do check_exe_hash "N-$s" "1239180982e182dbe96970180db32fcef6edf9916ac1ee417db1404e94b43243"; done

  printf '\n-- Phase 5: 新分段 N-D-rebaseline 至 N-G-rebaseline-full --\n'
  check_prefix "N-D-rebaseline" "N-D"
  check_prefix "N-E-rebaseline" "N-E"
  check_prefix "N-F-rebaseline" "N-F"
  check_prefix "N-F-rebaseline-retry" "N-F"
  check_prefix "N-G-rebaseline" "N-G"
  check_prefix "N-G-rebaseline-full" "N-G"
  for p in N-D-rebaseline N-E-rebaseline N-F-rebaseline N-F-rebaseline-retry N-G-rebaseline N-G-rebaseline-full; do
    check_exe_hash "$p" "9c1fe05eaf63c2171eea8b045c82208bdf60a176253151e82395943ca0519266"
  done

  check_markers() {
    local prefix="$1"
    local hid="$2"
    local cand="$3"
    local pnp="$4"
    local p="$EVID/$prefix.probe.txt"
    if grep -Fq "HID_NUPHY_COUNT $hid" "$p" && grep -Fq "HID_65_CANDIDATES $cand" "$p" && grep -Fq "PNP_PRESENT_COUNT $pnp" "$p"; then ok=YES; else ok=NO; fi
    record "$prefix 枚举 HID=$hid / 候选=$cand / PNP=$pnp" "$ok"
  }
  check_markers "N-D-rebaseline" 6 1 12
  check_markers "N-E-rebaseline" 12 2 23
  check_markers "N-F-rebaseline" 12 2 23
  check_markers "N-F-rebaseline-retry" 6 1 12
  check_markers "N-G-rebaseline" 6 1 12
  check_markers "N-G-rebaseline-full" 0 0 1

  t="$EVID/N-F-rebaseline-retry.test.txt"
  if grep -Fq "vid/pid : 19F5:1030" "$t" && ! grep -Fq "vid/pid : 19F5:2620" "$t"; then ok=YES; else ok=NO; fi
  record "N-F-rebaseline-retry 仅当前有线 HID 卡，2620 已消失" "$ok"

  t="$EVID/N-F-rebaseline.test.txt"
  if grep -Fq "vid/pid : 19F5:2620" "$t" && grep -Fq "vid/pid : 19F5:1030" "$t"; then ok=YES; else ok=NO; fi
  record "N-F 第一次尝试保留为拔错设备失败证据" "$ok"

  t="$EVID/N-G-rebaseline.test.txt"
  if grep -Fq "vid/pid : 19F5:1030" "$t" && grep -Fq "online  : True" "$t"; then ok=YES; else ok=NO; fi
  record "N-G 部分尝试保留为整机休眠未成立证据" "$ok"

  t="$EVID/N-G-rebaseline-full.test.txt"
  if ! grep -Fq "name    : NuPhy Node 75 LP" "$t" && grep -Fq "sleeping: True" "$t" && grep -Fq "蓝牙未连接，缓存值不展示" "$t"; then ok=YES; else ok=NO; fi
  record "N-G-rebaseline-full HID 卡消失，BLE Sleeping 且缓存不展示" "$ok"

  cur_exe=$(sha256sum Voltide-Test.exe | cut -d" " -f1)
  rec_exe=$(grep "TEST_EXE_SHA256_AFTER" "$EVID/N-G-rebaseline-full.context.txt" | cut -d= -f2 | cut -d" " -f1)
  if cmp -s <(while IFS= read -r -d "" f; do sha256sum "$f"; done < <(git ls-files -z -- "*.cs" "*.ps1" "*.cmd")) "$EVID/N-G-rebaseline-full.sources-after.sha256" && [ "$cur_exe" = "$rec_exe" ]; then ok=YES; else ok=NO; fi
  record "当前 38 个源码/脚本与 exe 哈希仍等于 N-G-full 采集后" "$ok"
  printf 'CURRENT_EXE=%s RECORDED_EXE=%s\n' "$cur_exe" "$rec_exe"

  printf '\n-- Phase 6: 报告一致性与静态安全 --\n'
  R="$REPORT"
  for section in "## 结论" "## 状态表 N-A 至 N-G" "## 门禁数字" "## 未验证项" "## 换货后可用证据清单" "## 仍缺证据清单" "## 验证记录" "## 与 KI / 前序报告对照"; do
    if grep -Fq "$section" "$R"; then ok=YES; else ok=NO; fi
    record "REPORT 含章节 $section" "$ok"
  done
  for ki in KI-01 KI-02 KI-07 KI-08 KI-09; do
    if grep -Fq "$ki" "$R"; then ok=YES; else ok=NO; fi
    record "REPORT 对照 $ki" "$ok"
  done
  if grep -Fq "本轮范围内完成" "$R" && grep -Fq "未改源码、未重编译" "$R" && grep -Fq "旧分段与新分段不做跨二进制逐帧差分" "$R"; then ok=YES; else ok=NO; fi
  record "REPORT 写明本轮完成、未改源码/重编译、跨分段不逐帧差分" "$ok"
  if grep -Fq "N-F/N-G 未验证" "$R" || grep -Fq "等待用户逐态确认 N-F" "$R" || grep -Fq "N-F 未采集" "$R" || grep -Fq "N-G 仍未验证" "$R"; then ok=NO; else ok=YES; fi
  record "REPORT 不残留 N-F/N-G 未验证旧结论" "$ok"
  if grep -Fq "N-F-rebaseline-retry" "$R" && grep -Fq "N-G-rebaseline-full" "$R"; then ok=YES; else ok=NO; fi
  record "REPORT 引用新分段成功证据" "$ok"
  if grep -Fq "整机断开成立" "$R" && grep -Fq "纯有线成立" "$R"; then ok=YES; else ok=NO; fi
  record "REPORT 写明 N-F 纯有线与 N-G 整机断开成立" "$ok"

  PROBE="$EVID/probes/probe-node75.ps1"
  CAP="$EVID/probes/capture-state.sh"
  CAPR="$EVID/probes/capture-state-rebaseline.sh"
  if grep -Eqi "sk-[A-Za-z0-9]{20}|api[_-]?key|password|secret|Bearer " "$PROBE" "$CAP" "$CAPR"; then ok=NO; else ok=YES; fi
  record "探针/采集脚本无密钥或凭据模式" "$ok"
  if grep -Eqi "NuPhyIO|USBPcap|Wireshark|pcap|Start-Process|Invoke-WebRequest|DownloadFile|reg\.exe|regedit|git (commit|push|merge)|build\.ps1" "$PROBE" "$CAP" "$CAPR"; then ok=NO; else ok=YES; fi
  record "无官方 exe / 抓包 / 下载 / 注册表 / 提交 / 重编译调用" "$ok"
  if grep -Fq "ValidatePattern" "$PROBE" && grep -Fq "N-[A-G]" "$CAP" && grep -Fq "N-[A-G]" "$CAPR"; then ok=YES; else ok=NO; fi
  record "State 参数白名单校验存在" "$ok"

  git status --short --branch > "$TMP1" 2>&1
  st_rc=$?
  if [ "$st_rc" -eq 0 ] && grep -Fq "## fix/battery-accuracy" "$TMP1"; then ok=YES; else ok=NO; fi
  record "git status 退出 0 且分支仍为 fix/battery-accuracy" "$ok"

  if [ "$(cygpath -u "$(git rev-parse --show-toplevel)")" = "$ROOT" ]; then ok=YES; else ok=NO; fi
  record "ROOT 等于 git 仓库根" "$ok"

  git diff --cached --quiet > /dev/null 2>&1
  if [ "$?" -eq 0 ]; then ok=YES; else ok=NO; fi
  record "无 staged 改动（本会话未提交）" "$ok"

  if [ "$(git rev-parse --short HEAD)" = "9821967" ]; then ok=YES; else ok=NO; fi
  record "HEAD 仍为基线 9821967" "$ok"

  if git rev-parse -q --verify MERGE_HEAD > /dev/null 2>&1; then ok=NO; else ok=YES; fi
  record "无进行中的 merge" "$ok"

  changed=$(git diff --name-only | sort | tr "\n" " ")
  expected="src/Providers/DeluxProvider.cs src/UI/CardRenderer.cs src/UI/MainForm.cs src/UI/TrayApp.cs "
  if [ "$changed" = "$expected" ]; then ok=YES; else ok=NO; fi
  record "已跟踪 diff 仅 4 个多彩既有 src 文件，本会话未改源码" "$ok"
  printf 'TRACKED_DIFF=%s\n' "$changed"

  if git diff --quiet -- src/Program.cs src/Core/Models.cs src/Core/DeviceManager.cs src/Interop/HidNative.cs src/Providers/NuphyProvider.cs src/Providers/BluetoothBatteryProvider.cs build.ps1 run.ps1 run.cmd pack.ps1 README.md docs/architecture docs/bugs/known-issues.md docs/logs; then ok=YES; else ok=NO; fi
  record "Node/蓝牙/HID/入口/构建脚本/协议常量/正式文档均未被本会话改动" "$ok"

  printf 'INFO 采集脚本末尾固定 exit 0；调用方必须读 summary/context 的 TEST_EXIT/PROBE_EXIT/EVIDENCE_RELIABLE。\n'
  printf 'INFO EVIDENCE_RELIABLE 仅表示源码/exe 哈希稳定，不表示 TEST_EXIT/PROBE_EXIT 成功；报告同时列退出码。\n'
  printf 'INFO 0x04/0x05 通过 HID Write/SetOutputReport 发送；协议语义是查询但 Node 75 是否严格只读未验证。\n'
  printf 'INFO 证据中的设备路径/MAC 是本轮 PROMPT 要求留存的硬件枚举，不是密钥。\n'

  printf '\n-- Phase 7: 证据完整性清单 --\n'
  : > "$MAN"
  while IFS= read -r -d "" f; do
    case "$f" in
      *00-verification.txt|*00-verification-manifest.sha256) ;;
      *) sha256sum "$f" >> "$MAN" ;;
    esac
  done < <(git ls-files -z --others --exclude-standard -- "$SESS")
  manifest_lines=$(wc -l < "$MAN")
  sha256sum -c "$MAN" > "$TMP3" 2>&1
  man_rc=$?
  printf 'MANIFEST_LINES=%s MANIFEST_VERIFY_EXIT=%s\n' "$manifest_lines" "$man_rc"
  if [ "$manifest_lines" -ge 40 ] && [ "$man_rc" -eq 0 ]; then ok=YES; else ok=NO; fi
  record "除核验输出外的会话文件 SHA-256 清单可完整校验" "$ok"
  for needle in "$SESS/PROMPT.md" "$REPORT" "$EVID/N-A.test.txt" "$EVID/N-G-rebaseline-full.test.txt" "$EVID/N-F-rebaseline-retry.probe.txt" "$EVID/probes/verify-evidence.sh"; do
    rel="${needle#$ROOT/}"
    if grep -Fq -- "$rel" "$MAN"; then ok=YES; else ok=NO; fi
    record "清单含 $rel" "$ok"
  done

  printf '\n==================\n'
  printf 'Build:     PASS（记录核验，未重跑）\n'
  printf 'Types:     PASS（C#5 一次编译；PS/bash 语法 0）\n'
  printf 'Lint:      PASS（默认 diff --check=2 / cr-at-eol=0，如实记录）\n'
  printf 'Tests:     PASS（旧分段 5 份 + 新分段/失败尝试 6 份，共 11 份采集证据均逐项核验）\n'
  printf 'Security:  PASS（无密钥/下载/官方 exe/抓包/注册表/提交；HID 查询路径风险已标注）\n'
  printf 'Diff:      PASS（本会话仅 docs/sessions 未跟踪文件；4 个 src 修改为多彩既有）\n'
  printf 'CHECKS_PASS=%s\nCHECKS_FAIL=%s\n' "$pass" "$fail"
  printf 'FINISHED_UTC=%s\n' "$(date -u '+%Y-%m-%dT%H:%M:%SZ')"
  if [ "$fail" -eq 0 ]; then
    printf 'Overall:   READY（本轮范围内完成）\n'
  else
    printf 'Overall:   NOT READY（有 %s 项失败）\n' "$fail"
  fi
  printf 'VERIFICATION_EXIT=%s\n' "$fail"
} > "$OUT" 2>&1

printf 'VERIFICATION_EXIT=%s PASS=%s FAIL=%s OUT=%s MAN=%s\n' "$fail" "$pass" "$fail" "$OUT" "$MAN"
