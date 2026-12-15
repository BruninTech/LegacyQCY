#!/usr/bin/env python3
"""Verify that all 7 EQ preset tables in QCYEQPresets.m (and optionally the compiled
armv7 binary) are 142 bytes, frame to 147 bytes, and match qcyx/crates/core/src/eq.rs
byte-for-byte."""

import argparse
import re
import sys


EXPECTED_IDS = {
    "DEFAULT": 0x01,
    "POPULAR": 0x02,
    "BASS_BOOST": 0x03,
    "ROCK": 0x04,
    "SOFT": 0x05,
    "CLASSIC": 0x06,
    "SPATIAL": 0x0A,
}


def parse_rust_tables(rust_text: str) -> dict:
    pattern = re.compile(
        r"pub\s+const\s+([A-Z_]+)\s*:\s*\[u8;\s*142\]\s*=\s*\[(.*?)\];",
        re.DOTALL,
    )
    tables = {}
    for name, body in pattern.findall(rust_text):
        raw_bytes = [int(h, 16) for h in re.findall(r"0x([0-9a-fA-F]{2})", body)]
        tables[name] = bytes(raw_bytes)
    return tables


def parse_objc_tables(objc_text: str) -> dict:
    pattern = re.compile(
        r"static\s+const\s+uint8_t\s+kQCYEQTable_([A-Z_]+)\[142\]\s*=\s*\{(.*?)\};",
        re.DOTALL,
    )
    tables = {}
    for name, body in pattern.findall(objc_text):
        raw_bytes = [int(h, 16) for h in re.findall(r"0x([0-9a-fA-F]{2})", body)]
        tables[name] = bytes(raw_bytes)
    return tables


def parse_objc_ids(objc_text: str) -> dict:
    enum_to_name = {
        "QCYEQPresetDefault": "DEFAULT",
        "QCYEQPresetPopular": "POPULAR",
        "QCYEQPresetBassBoost": "BASS_BOOST",
        "QCYEQPresetRock": "ROCK",
        "QCYEQPresetSoft": "SOFT",
        "QCYEQPresetClassic": "CLASSIC",
        "QCYEQPresetSpatial": "SPATIAL",
    }
    ids = {}
    for enum_name, key in enum_to_name.items():
        m = re.search(
            rf"case\s+{enum_name}\s*:\s*return\s+0x([0-9a-fA-F]{{2}})\s*;",
            objc_text,
        )
        if m:
            ids[key] = int(m.group(1), 16)
    return ids


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--ref", required=True, help="Path to qcyx crates/core/src/eq.rs")
    parser.add_argument("--source", required=True, help="Path to Sources/Protocol/QCYEQPresets.m")
    parser.add_argument("--binary", required=False, help="Path to compiled QCYOS7 Mach-O binary")
    args = parser.parse_args()

    with open(args.ref, "r", encoding="utf-8") as f:
        rust_tables = parse_rust_tables(f.read())
    with open(args.source, "r", encoding="utf-8") as f:
        objc_text = f.read()

    objc_tables = parse_objc_tables(objc_text)
    objc_ids = parse_objc_ids(objc_text)

    binary_data = None
    if args.binary:
        with open(args.binary, "rb") as f:
            binary_data = f.read()

    if set(rust_tables.keys()) != set(EXPECTED_IDS.keys()):
        print(f"ERROR: reference table keys mismatch: {sorted(rust_tables.keys())}", file=sys.stderr)
        return 1

    if set(objc_tables.keys()) != set(EXPECTED_IDS.keys()):
        print(f"ERROR: Objective-C table keys mismatch: {sorted(objc_tables.keys())}", file=sys.stderr)
        return 1

    if objc_ids != EXPECTED_IDS:
        print(f"ERROR: Preset ID mismatch: got {objc_ids}, expected {EXPECTED_IDS}", file=sys.stderr)
        return 1

    for name, preset_id in EXPECTED_IDS.items():
        rt = rust_tables[name]
        ot = objc_tables[name]
        if len(rt) != 142:
            print(f"ERROR: reference {name} length {len(rt)} != 142", file=sys.stderr)
            return 1
        if len(ot) != 142:
            print(f"ERROR: Objective-C {name} length {len(ot)} != 142", file=sys.stderr)
            return 1
        if rt != ot:
            print(f"ERROR: byte mismatch in {name}", file=sys.stderr)
            return 1

        frame = bytes([0xFF, 0x91, 0x22, 0x8F, preset_id]) + ot
        if len(frame) != 147:
            print(f"ERROR: {name} frame length {len(frame)} != 147", file=sys.stderr)
            return 1

        bin_status = "skipped"
        if binary_data is not None:
            if ot not in binary_data:
                print(f"ERROR: 142-byte table for {name} not found in binary {args.binary}", file=sys.stderr)
                return 1
            bin_status = "verified in binary"

        print(f"OK {name:10s} id=0x{preset_id:02X} table=142B frame=147B ({bin_status})")

    return 0


if __name__ == "__main__":
    sys.exit(main())
