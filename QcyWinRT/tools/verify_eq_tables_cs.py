#!/usr/bin/env python3
"""Verify that all 7 EQ preset tables in QcyEqPresets.cs are 142 bytes, frame to
147 bytes, and match LegacyQCY/Sources/Protocol/QCYEQPresets.m (and optionally
qcyx/crates/core/src/eq.rs) byte-for-byte."""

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

CS_TABLE_NAMES = {
    "DEFAULT": "TableDefault",
    "POPULAR": "TablePopular",
    "BASS_BOOST": "TableBassBoost",
    "ROCK": "TableRock",
    "SOFT": "TableSoft",
    "CLASSIC": "TableClassic",
    "SPATIAL": "TableSpatial",
}

CS_ENUM_NAMES = {
    "Default": "DEFAULT",
    "Popular": "POPULAR",
    "BassBoost": "BASS_BOOST",
    "Rock": "ROCK",
    "Soft": "SOFT",
    "Classic": "CLASSIC",
    "Spatial": "SPATIAL",
}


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


def parse_cs_tables(cs_text: str) -> dict:
    tables = {}
    for key, cs_field in CS_TABLE_NAMES.items():
        m = re.search(
            rf"private\s+static\s+readonly\s+byte\[\]\s+{cs_field}\s*=\s*new\s+byte\[142\]\s*\{{(.*?)\}};",
            cs_text,
            re.DOTALL,
        )
        if m:
            raw_bytes = [int(h, 16) for h in re.findall(r"0x([0-9a-fA-F]{2})", m.group(1))]
            tables[key] = bytes(raw_bytes)
    return tables


def parse_cs_ids(cs_text: str) -> dict:
    ids = {}
    for enum_member, key in CS_ENUM_NAMES.items():
        m = re.search(
            rf"case\s+QcyEqPreset\.{enum_member}\s*:\s*return\s+0x([0-9a-fA-F]{{2}})\s*;",
            cs_text,
        )
        if m:
            ids[key] = int(m.group(1), 16)
    return ids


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


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--objc", required=True, help="Path to LegacyQCY/Sources/Protocol/QCYEQPresets.m")
    parser.add_argument("--cs", required=True, help="Path to QcyWinRT/QcyWinRT/Protocol/QcyEqPresets.cs")
    parser.add_argument("--ref", required=False, help="Optional path to qcyx crates/core/src/eq.rs")
    args = parser.parse_args()

    with open(args.objc, "r", encoding="utf-8") as f:
        objc_tables = parse_objc_tables(f.read())
    with open(args.cs, "r", encoding="utf-8") as f:
        cs_text = f.read()

    cs_tables = parse_cs_tables(cs_text)
    cs_ids = parse_cs_ids(cs_text)

    rust_tables = None
    if args.ref:
        with open(args.ref, "r", encoding="utf-8") as f:
            rust_tables = parse_rust_tables(f.read())

    if set(objc_tables.keys()) != set(EXPECTED_IDS.keys()):
        print(f"ERROR: Objective-C table keys mismatch: {sorted(objc_tables.keys())}", file=sys.stderr)
        return 1

    if set(cs_tables.keys()) != set(EXPECTED_IDS.keys()):
        print(f"ERROR: C# table keys mismatch: {sorted(cs_tables.keys())}", file=sys.stderr)
        return 1

    if cs_ids != EXPECTED_IDS:
        print(f"ERROR: C# preset ID mismatch: got {cs_ids}, expected {EXPECTED_IDS}", file=sys.stderr)
        return 1

    if rust_tables is not None and set(rust_tables.keys()) != set(EXPECTED_IDS.keys()):
        print(f"ERROR: Rust reference table keys mismatch: {sorted(rust_tables.keys())}", file=sys.stderr)
        return 1

    for name, preset_id in EXPECTED_IDS.items():
        ot = objc_tables[name]
        ct = cs_tables[name]
        if len(ot) != 142:
            print(f"ERROR: Objective-C {name} length {len(ot)} != 142", file=sys.stderr)
            return 1
        if len(ct) != 142:
            print(f"ERROR: C# {name} length {len(ct)} != 142", file=sys.stderr)
            return 1
        if ot != ct:
            print(f"ERROR: byte mismatch between ObjC and C# in {name}", file=sys.stderr)
            return 1
        if rust_tables is not None and rust_tables[name] != ct:
            print(f"ERROR: byte mismatch between Rust ref and C# in {name}", file=sys.stderr)
            return 1

        frame = bytes([0xFF, 0x91, 0x22, 0x8F, preset_id]) + ct
        if len(frame) != 147:
            print(f"ERROR: {name} frame length {len(frame)} != 147", file=sys.stderr)
            return 1

        ref_note = " +rust" if rust_tables is not None else ""
        print(f"OK {name:10s} id=0x{preset_id:02X} table=142B frame=147B (objc==cs{ref_note})")

    return 0


if __name__ == "__main__":
    sys.exit(main())
