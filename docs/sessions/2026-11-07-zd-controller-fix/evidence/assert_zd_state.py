# -*- coding: utf-8 -*-
"""Assert one ZD-S32 card against one Voltide-Test.exe --test transcript.

Usage: python -I assert_zd_state.py <A|B|C> <transcript.txt>

This script is test-only evidence tooling. It never changes the application's
output format, never reads cached/stale results from another run, and never
accepts a fabricated percentage: a numeric percent must match this run's
04 87 <percent> <sn> frame.
"""
from __future__ import print_function

import re
import sys
from pathlib import Path

TARGET_NAME = "致动超级传奇S"
# 2026-11-08 用户裁决：蓝牙下只监控 ZD，Xbox 卡保留、不再合并。
# 因此只禁止 ZD-S-C3 的标准 BLE 废卡；Xbox 手柄卡允许存在。
BAD_NAMES = {"ZD-S-C3"}
EXPECTED_OTHER_NAMES = {"AULA F87 Pro", "Node 75 LP-1", "Delux M700 Pro+"}
LABELS = ("name", "brand", "model", "vid/pid", "path", "online", "sleeping",
          "percent", "charging", "chgKnown", "detail", "raw", "error")


def fail(message):
    print("FAIL %s" % message)
    sys.exit(1)


def parse_cards(text):
    cards = []
    current = None
    for line in text.splitlines():
        if line.strip() == "----------------------------------------":
            if current is not None:
                cards.append(current)
                current = None
            continue
        match = re.match(r"^([a-zA-Z/]+)\s*:\s?(.*)$", line)
        if current is None and match and match.group(1) == "name":
            current = {key: "" for key in LABELS}
            current["name"] = match.group(2).strip()
        elif current is not None and match and match.group(1) in LABELS:
            current[match.group(1)] = match.group(2).strip()
    if current is not None:
        cards.append(current)
    return cards


def expect(condition, message):
    if not condition:
        fail(message)


def parse_percent(value):
    match = re.match(r"^(\d{1,3})%$", value)
    return int(match.group(1)) if match else None


def main():
    if len(sys.argv) != 3:
        fail("usage: assert_zd_state.py <A|B|C> <transcript>")
    state, transcript = sys.argv[1], sys.argv[2]
    expect(state in ("A", "B", "C"), "unknown state %s" % state)

    path = Path(transcript)
    expect(path.is_file(), "transcript missing: %s" % path)
    text = path.read_text(encoding="utf-8", errors="replace")
    expect(re.search(r"^EXIT=0$", text, re.M) is not None, "test EXIT is not 0")

    devices = re.search(r"^devices:\s*(\d+)$", text, re.M)
    expect(devices is not None, "devices count missing")
    cards = parse_cards(text)
    expect(len(cards) == int(devices.group(1)),
           "devices=%s but parsed %s cards" % (devices.group(1), len(cards)))

    names = [card["name"] for card in cards]
    expect(names.count(TARGET_NAME) == 1,
           "expected exactly one %s, got %s" % (TARGET_NAME, names.count(TARGET_NAME)))
    for bad in BAD_NAMES:
        expect(bad not in names, "stale duplicate card present: %s" % bad)
    for name in EXPECTED_OTHER_NAMES:
        expect(name in names, "other device card was lost: %s" % name)

    target = next(card for card in cards if card["name"] == TARGET_NAME)
    expect(target["online"].lower() == "true", "target is not online")
    expect(target["sleeping"].lower() == "false", "target is sleeping")
    expect(target["chgKnown"].lower() == "false", "charge-known flag changed")
    expect(target["detail"].startswith("BLE"),
           "detail does not name private BLE source: %s" % target["detail"])

    charging = target["charging"].lower() == "true"
    chg_known = target["chgKnown"].lower() == "true"
    if state in ("A", "C"):
        expect(not charging, "state %s must not be charging" % state)
    else:
        # 2026-11-07 用户裁决：混合态能检测到充电才显示充电中；检测不到时
        # 不伪造，允许 charging=false + chgKnown=false（「充电状态未知」）。
        if not charging:
            expect(not chg_known,
                   "state B with charging=false must keep chgKnown=false")

    percent = parse_percent(target["percent"])
    raw = target["raw"]
    frame = re.match(r"^04 87 ([0-9A-Fa-f]{2}) ([0-9A-Fa-f]{2})$", raw)
    if percent is not None:
        expect(frame is not None,
               "numeric percent without this run's 04 87 frame: %s" % raw)
        frame_percent = int(frame.group(1), 16)
        expect(frame_percent == percent,
               "percent %s does not match frame byte %s" % (percent, frame.group(1)))
        if charging:
            expect("充电" in target["detail"],
                   "charging state B must name charging in detail: %s" % target["detail"])
        expect(target["error"] == "",
               "successful live read has an error: %s" % target["error"])
    else:
        expect(state == "B", "state %s must have a live percent" % state)
        expect(any(w in target["error"] for w in ("BLE", "电量回复", "FF0")),
               "missing live percent needs an explicit BLE read failure")

    print("PASS %s: %s" % (state, transcript))
    print("  cards=%s percent=%s charging=%s detail=%s raw=%s error=%s" %
          (len(cards), target["percent"], target["charging"], target["detail"],
           raw, target["error"] or "(empty)"))


if __name__ == "__main__":
    main()
