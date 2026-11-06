#!/usr/bin/env bash
# 逐态采集包装脚本：只在用户确认文件存在后运行 --test 与只读探针。
# 所有输出写入本轮 evidence/，不改源码、不重建、不提交。
set -u

STATE="${1:-}"
PREFIX="${2:-$STATE}"
case "$STATE" in
  N-[A-G]) ;;
  *) printf 'INVALID_STATE=%s\n' "$STATE" >&2; exit 2 ;;
esac

ROOT="$(pwd)"
EVID="$ROOT/docs/sessions/2026-11-05-node75-last-day/evidence"
CONFIRM="$EVID/$PREFIX.confirmation.txt"
PROBE_PS="$EVID/probes/probe-node75.ps1"
TEST_EXE="$ROOT/Voltide-Test.exe"
PROBE_PS_WIN="$(cygpath -w "$PROBE_PS")"
TEST_EXE_WIN="$(cygpath -w "$TEST_EXE")"

if [ ! -f "$CONFIRM" ]; then
  printf 'MISSING_CONFIRMATION=%s\n' "$CONFIRM" >&2
  exit 3
fi

confirmed=0
while IFS= read -r line; do
  case "$line" in
    USER_CONFIRMED=YES) confirmed=1 ;;
  esac
done < "$CONFIRM"
if [ "$confirmed" -ne 1 ]; then
  printf 'USER_CONFIRMED_NOT_SET=%s\n' "$CONFIRM" >&2
  exit 4
fi

case "$STATE" in
  N-A) REQUESTED='Node 75 蓝牙模式在线、未插线' ;;
  N-B) REQUESTED='保持蓝牙在线，插入 USB 有线' ;;
  N-C) REQUESTED='拔掉 USB 线，回到蓝牙在线' ;;
  N-D) REQUESTED='切到 2.4G 无线在线、未插线' ;;
  N-E) REQUESTED='2.4G 在线 + 插线' ;;
  N-F) REQUESTED='失去无线、只剩纯有线（按用户实际可操作方式）' ;;
  N-G) REQUESTED='灰色 / 休眠 / 断开：至少做「设备休眠或断开」一个可稳定构造的状态' ;;
esac

hash_sources() {
  while IFS= read -r -d '' file; do
    sha256sum "$file"
  done < <(git ls-files -z -- '*.cs' '*.ps1' '*.cmd')
}

hash_sources > "$EVID/$PREFIX.sources-before.sha256"
EXE_HASH_BEFORE="$(sha256sum "$TEST_EXE")"
EXE_MTIME_BEFORE="$(stat -c '%y' "$TEST_EXE")"
CONFIRM_HASH="$(sha256sum "$CONFIRM")"

CTX="$EVID/$PREFIX.context.txt"
{
  printf 'STATE=%s\n' "$STATE"
  printf 'REQUESTED_HARDWARE_STATE=%s\n' "$REQUESTED"
  printf 'CAPTURE_START_UTC=%s\n' "$(date -u '+%Y-%m-%dT%H:%M:%SZ')"
  printf 'PWD=%s\n' "$ROOT"
  printf 'USER_CONFIRMATION_FILE=%s\n' "$CONFIRM"
  printf 'USER_CONFIRMATION_SHA256=%s\n' "$CONFIRM_HASH"
  printf 'TEST_EXE=%s\n' "$TEST_EXE"
  printf 'TEST_EXE_SHA256_BEFORE=%s\n' "$EXE_HASH_BEFORE"
  printf 'TEST_EXE_MTIME_BEFORE=%s\n' "$EXE_MTIME_BEFORE"
  printf 'SOURCE_HASHES_BEFORE_FILE=%s.sources-before.sha256\n' "$EVID/$PREFIX"
  printf 'COMMANDS=./Voltide-Test.exe --test ; probe-node75.ps1\n'
  printf '\nGIT_STATUS_BEFORE\n'
  git status --short --branch
  printf '\nGIT_DIFF_STAT_BEFORE\n'
  git diff --stat
} > "$CTX"

TEST="$EVID/$PREFIX.test.txt"
{
  printf 'STATE=%s\n' "$STATE"
  printf 'REQUESTED_HARDWARE_STATE=%s\n' "$REQUESTED"
  printf 'COMMAND=./Voltide-Test.exe --test\n'
  printf 'START_UTC=%s\n' "$(date -u '+%Y-%m-%dT%H:%M:%SZ')"
  printf 'TEST_EXE_SHA256_BEFORE=%s\n' "$EXE_HASH_BEFORE"
  printf '\n--- FULL STDOUT+STDERR ---\n'
} > "$TEST"
"$TEST_EXE" --test >> "$TEST" 2>&1
TEST_RC=$?
{
  printf '\n--- END OF FULL OUTPUT ---\n'
  printf 'TEST_EXIT=%s\n' "$TEST_RC"
  printf 'END_UTC=%s\n' "$(date -u '+%Y-%m-%dT%H:%M:%SZ')"
} >> "$TEST"

PROBE="$EVID/$PREFIX.probe.txt"
{
  printf 'STATE=%s\n' "$STATE"
  printf 'REQUESTED_HARDWARE_STATE=%s\n' "$REQUESTED"
  printf 'COMMAND=powershell.exe -NoProfile -ExecutionPolicy Bypass -File %s -State %s -AssemblyPath %s\n' \
    "$PROBE_PS_WIN" "$STATE" "$TEST_EXE_WIN"
  printf 'START_UTC=%s\n' "$(date -u '+%Y-%m-%dT%H:%M:%SZ')"
  printf '\n--- FULL STDOUT+STDERR ---\n'
} > "$PROBE"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PROBE_PS_WIN" \
  -State "$STATE" -AssemblyPath "$TEST_EXE_WIN" >> "$PROBE" 2>&1
PROBE_RC=$?
{
  printf '\n--- END OF FULL OUTPUT ---\n'
  printf 'PROBE_EXIT=%s\n' "$PROBE_RC"
  printf 'END_UTC=%s\n' "$(date -u '+%Y-%m-%dT%H:%M:%SZ')"
} >> "$PROBE"

hash_sources > "$EVID/$PREFIX.sources-after.sha256"
EXE_HASH_AFTER="$(sha256sum "$TEST_EXE")"
EXE_MTIME_AFTER="$(stat -c '%y' "$TEST_EXE")"
if cmp -s "$EVID/$PREFIX.sources-before.sha256" "$EVID/$PREFIX.sources-after.sha256"; then
  SOURCES_UNCHANGED=YES
else
  SOURCES_UNCHANGED=NO
fi
if [ "$EXE_HASH_BEFORE" = "$EXE_HASH_AFTER" ]; then
  EXE_UNCHANGED=YES
else
  EXE_UNCHANGED=NO
fi
if [ "$SOURCES_UNCHANGED" = YES ] && [ "$EXE_UNCHANGED" = YES ]; then
  RELIABLE=YES
else
  RELIABLE=NO
fi

{
  printf '\nCAPTURE_END_UTC=%s\n' "$(date -u '+%Y-%m-%dT%H:%M:%SZ')"
  printf 'TEST_EXIT=%s\n' "$TEST_RC"
  printf 'PROBE_EXIT=%s\n' "$PROBE_RC"
  printf 'TEST_EXE_SHA256_AFTER=%s\n' "$EXE_HASH_AFTER"
  printf 'TEST_EXE_MTIME_AFTER=%s\n' "$EXE_MTIME_AFTER"
  printf 'TEST_EXE_UNCHANGED=%s\n' "$EXE_UNCHANGED"
  printf 'SOURCE_HASHES_AFTER_FILE=%s.sources-after.sha256\n' "$EVID/$PREFIX"
  printf 'SOURCE_HASHES_UNCHANGED=%s\n' "$SOURCES_UNCHANGED"
  printf 'EVIDENCE_RELIABLE=%s\n' "$RELIABLE"
  printf '\nGIT_STATUS_AFTER\n'
  git status --short --branch
  printf '\nGIT_DIFF_STAT_AFTER\n'
  git diff --stat
} >> "$CTX"

printf 'STATE=%s TEST_EXIT=%s PROBE_EXIT=%s SOURCE_HASHES_UNCHANGED=%s TEST_EXE_UNCHANGED=%s EVIDENCE_RELIABLE=%s\n' \
  "$STATE" "$TEST_RC" "$PROBE_RC" "$SOURCES_UNCHANGED" "$EXE_UNCHANGED" "$RELIABLE"
exit 0
