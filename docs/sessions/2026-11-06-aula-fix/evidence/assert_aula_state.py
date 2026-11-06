#!/usr/bin/env python3
"""Read-only assertions for AULA F87 Pro A-F snapshots saved from --test."""
from __future__ import annotations

import sys
from pathlib import Path

OTHER_DEVICE_NAMES = {"ZD-S-C3", "Node 75 LP-1", "Delux M700 Pro+"}

EXPECTED = {
    "A": {"count": 1, "vid/pid": "3554:FA09", "path_marker": "vid_3554&pid_fa09",
          "online": "True", "sleeping": "False", "percent": "value",
          "charging": "False", "chgKnown": "True", "detail": "2.4G · 档位",
          "raw": "frame", "error": ""},
    "B": {"count": 1, "vid/pid": "3554:FA09", "path_marker": "vid_3554&pid_fa09",
          "online": "True", "sleeping": "False", "percent": "value",
          "charging": "True", "chgKnown": "True", "detail": "2.4G · 档位",
          "raw": "frame", "error": ""},
    "C": {"count": 1, "vid/pid": "3554:FA09", "path_marker": "vid_3554&pid_fa09",
          "online": "True", "sleeping": "False", "percent": "value",
          "charging": "False", "chgKnown": "True", "detail": "2.4G · 档位",
          "raw": "frame", "error": ""},
    "D": {"count": 1, "vid/pid": "258A:010C", "path_marker": "vid_258a&pid_010c",
          "online": "True", "sleeping": "False", "percent": "null",
          "charging": "True", "chgKnown": "False", "detail": "USB 有线",
          "raw": "empty", "error": "有线模式不提供电量"},
    "E": {"count": 1, "vid/pid": "3554:FA09", "path_marker": "vid_3554&pid_fa09",
          "online": "True", "sleeping": "False", "percent": "null",
          "charging": "True", "chgKnown": "False", "detail": "USB 有线",
          "raw": "empty", "error": "有线模式不提供电量"},
    "F": {"count": 0, "others": True},
}

FIELDS = ("name", "brand", "model", "vid/pid", "path", "online", "sleeping",
          "percent", "charging", "chgKnown", "detail", "raw", "error")


def parse(path: Path):
    blocks = []
    current = None
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        if line == "----------------------------------------":
            if current is not None and "name" in current:
                blocks.append(current)
            current = {}
            continue
        if current is None:
            continue
        if ": " in line:
            key, value = line.split(": ", 1)
            if key.strip() in FIELDS:
                current[key.strip()] = value.strip()
        elif line == "bluetooth":
            if current is not None and "name" in current:
                blocks.append(current)
            current = None
    if current is not None and "name" in current:
        blocks.append(current)
    return blocks


def has_exit_zero(path: Path):
    lines = path.read_text(encoding="utf-8", errors="replace").splitlines()
    while lines and not lines[-1].strip():
        lines.pop()
    return bool(lines) and lines[-1].strip() == "EXIT=0"


def is_aula(block):
    name = block.get("name", "")
    brand = block.get("brand", "")
    return "AULA" in name.upper() or "AULA" in brand.upper()


def is_mchose(block):
    return "MCHOSE" in block.get("name", "").upper() or "MCHOSE" in block.get("brand", "").upper()


def assert_fields(block):
    missing = [f for f in FIELDS if f not in block]
    if missing:
        return ["missing fields: " + ",".join(missing)]
    return []


def assert_frame(raw, percent, charging):
    tokens = raw.split()
    if len(tokens) != 20:
        return [f"raw: expected 20 bytes, got {len(tokens)}"]
    try:
        frame = [int(token, 16) for token in tokens]
    except ValueError:
        return [f"raw: non-hex token in {raw!r}"]

    errors = []
    if frame[0] != 0x13 or frame[1] != 0x4A or frame[2] != 0x01 or frame[3] != 0x00 or frame[4] != 0x02:
        errors.append("raw: unexpected 0x13/0x4A header")
    if frame[19] != (sum(frame[:19]) & 0xFF):
        errors.append("raw: checksum mismatch")
    if not percent.endswith("%"):
        errors.append(f"percent: cannot compare with raw, got {percent!r}")
    else:
        try:
            reported = int(percent[:-1])
        except ValueError:
            errors.append(f"percent: invalid number {percent!r}")
        else:
            if reported != frame[5]:
                errors.append(f"raw frame[5]={frame[5]} does not match percent={reported}")
    high_nibble = frame[6] >> 4
    if high_nibble not in (0, 1):
        errors.append(f"raw frame[6] high nibble is unverified: {high_nibble}")
    elif (high_nibble == 1) != (charging == "True"):
        errors.append(f"raw frame[6] high nibble={high_nibble} contradicts charging={charging}")
    return errors


def check(state: str, path: Path):
    errors = []
    if not has_exit_zero(path):
        errors.append("test output does not end with EXIT=0")
    blocks = parse(path)
    aula = [b for b in blocks if is_aula(b)]
    expected = EXPECTED[state]
    if len(aula) != expected["count"]:
        errors.append(f"AULA card count: expected {expected['count']}, got {len(aula)}")
    if [b for b in blocks if is_mchose(b)]:
        errors.append("MCHOSE ghost card present")

    if state == "F":
        names = {b.get("name", "") for b in blocks if not is_aula(b) and not is_mchose(b)}
        if names != OTHER_DEVICE_NAMES:
            errors.append(f"other device cards: expected {sorted(OTHER_DEVICE_NAMES)}, got {sorted(names)}")
        return errors

    if not aula:
        return errors
    block = aula[0]
    errors.extend(assert_fields(block))
    for key in ("vid/pid", "online", "sleeping", "charging", "chgKnown"):
        if key in expected and block.get(key) != expected[key]:
            errors.append(f"{key}: expected {expected[key]}, got {block.get(key)!r}")
    path_value = block.get("path", "").lower()
    if expected.get("path_marker") not in path_value:
        errors.append(f"path: expected marker {expected.get('path_marker')!r}, got {block.get('path')!r}")
    percent = block.get("percent", "")
    if expected.get("percent") == "null" and percent != "null":
        errors.append(f"percent: expected null, got {percent!r}")
    if expected.get("percent") == "value" and (percent == "null" or not percent.endswith("%")):
        errors.append(f"percent: expected this-round value, got {percent!r}")
    if "detail" in expected and expected["detail"] not in block.get("detail", ""):
        errors.append(f"detail: expected substring {expected['detail']!r}, got {block.get('detail')!r}")
    if "error" in expected and block.get("error") != expected["error"]:
        errors.append(f"error: expected {expected['error']!r}, got {block.get('error')!r}")
    raw = block.get("raw", "")
    if expected.get("raw") == "frame":
        errors.extend(assert_frame(raw, percent, block.get("charging", "")))
    elif expected.get("raw") == "empty" and raw != "":
        errors.append(f"raw: expected empty, got {raw!r}")
    return errors


def main(argv):
    if len(argv) != 3 or argv[1].upper() not in EXPECTED:
        print("usage: assert_aula_state.py <A|B|C|D|E|F> <test-output.txt>")
        return 2
    state = argv[1].upper()
    path = Path(argv[2])
    if not path.is_file():
        print(f"FAIL {state}: evidence file not found: {path}")
        return 1
    errors = check(state, path)
    if errors:
        print(f"FAIL {state}: {path}")
        for error in errors:
            print("  - " + error)
        return 1
    print(f"PASS {state}: {path}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
