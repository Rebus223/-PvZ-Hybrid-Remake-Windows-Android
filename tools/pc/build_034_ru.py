#!/usr/bin/env python3
"""
build_034_ru.py — Builds RU_0.34_work\game_0.34_RU without touching originals or PlantsVsZombies.dll.
"""
import hashlib
import json
import os
import shutil
import struct
import sys
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")

BASE = Path(r"C:\Users\Администратор\Desktop\Новая папка (2)")
WORK = BASE / "RU_0.34_work"
SRC_034 = WORK / "game_0.34" / "植物大战僵尸杂交重制版"
SRC_033_RU = BASE / "PvZHybridRemake_PC_0.33_RU_@ModsForPvZ"
DST_034_RU = WORK / "game_0.34_RU"

PCK_033_RU = SRC_033_RU / "PvZ_Hybrid_Remake.pck"
PCK_034_ORIG = SRC_034 / "植物大战僵尸杂交版发布版0.34.0.Csharp.pck"
PCK_034_DST = DST_034_RU / "植物大战僵尸杂交版发布版0.34.0.Csharp.pck"


def read_pck_index(pck_path: Path):
    with open(pck_path, "rb") as f:
        hdr = f.read(112)
        assert hdr[:4] == b"GDPC"
        flags = struct.unpack("<I", hdr[20:24])[0]
        file_base = struct.unpack("<Q", hdr[24:32])[0]
        idx_off = struct.unpack("<Q", hdr[32:40])[0]
        f.seek(idx_off)
        cnt = struct.unpack("<I", f.read(4))[0]
        entries = []
        by_path = {}
        for _ in range(cnt):
            plen = struct.unpack("<I", f.read(4))[0]
            pb = f.read(plen)
            path = pb.decode("utf-8", errors="replace").rstrip("\x00")
            off, sz = struct.unpack("<QQ", f.read(16))
            md5 = f.read(16)
            eflags = struct.unpack("<I", f.read(4))[0]
            real_off = off + file_base if (flags & 2) else off
            e = {"path": path, "pb": pb, "off": off, "real_off": real_off, "size": sz, "md5": md5, "eflags": eflags}
            entries.append(e)
            by_path[path] = e
        return hdr, flags, file_base, idx_off, entries, by_path


def build_034_translation_binary(raw_34_zh: bytes, trans_map: dict) -> bytes:
    # Locate bucket_table (type 32) and string_data (type 31)
    b_start = b_cnt = s_start = s_len = None
    for i in range(100, min(len(raw_34_zh) - 24, 200000)):
        v0, v1, count = struct.unpack("<III", raw_34_zh[i : i + 12])
        if v1 == 32 and 500 <= count <= 100000:
            after = i + 12 + count * 4
            if after + 12 <= len(raw_34_zh):
                v2, v3, slen = struct.unpack("<III", raw_34_zh[after : after + 12])
                if v3 == 31 and 500 <= slen <= 10000000:
                    b_start = i + 12
                    b_cnt = count
                    s_start = after + 12
                    s_len = slen
                    break
    assert b_start is not None, "Could not locate OptimizedTranslation tables"

    b_ints = list(struct.unpack(f"<{b_cnt}I", raw_34_zh[b_start : b_start + b_cnt * 4]))
    raw_strs = raw_34_zh[s_start : s_start + s_len]

    new_b_ints = []
    new_strings_buf = bytearray()
    pos = 0
    while pos < b_cnt:
        n = b_ints[pos]
        unk = b_ints[pos + 1]
        new_b_ints.append(n)
        new_b_ints.append(unk)
        pos += 2
        for _ in range(n):
            h, off, slen_item, clen = b_ints[pos : pos + 4]
            pos += 4
            orig_cn = raw_strs[off : off + slen_item].decode("utf-8", errors="replace").rstrip("\x00")
            hk = f"0x{h:08x}"
            ru_str = trans_map.get(hk, {}).get("ru", orig_cn)
            enc = ru_str.encode("utf-8") + b"\x00"
            new_off = len(new_strings_buf)
            new_strings_buf.extend(enc)
            new_slen = len(enc) - 1
            new_b_ints.extend([h, new_off, new_slen, new_slen])

    # Rebuild OptimizedTranslation binary: header up to b_start, new b_ints, s_header (v2, 31, new_slen), new_strings_buf + 4-byte pad, tail
    s_header_pos = s_start - 12
    v2, v3, _ = struct.unpack("<III", raw_34_zh[s_header_pos : s_start])
    orig_pad = (4 - (s_len % 4)) % 4
    tail = raw_34_zh[s_start + s_len + orig_pad :]
    new_pad = (4 - (len(new_strings_buf) % 4)) % 4

    out = bytearray()
    out.extend(raw_34_zh[:b_start])
    out.extend(struct.pack(f"<{len(new_b_ints)}I", *new_b_ints))
    out.extend(struct.pack("<III", v2, v3, len(new_strings_buf)))
    out.extend(new_strings_buf)
    out.extend(b"\x00" * new_pad)
    out.extend(tail)
    return bytes(out)


def main():
    if not DST_034_RU.exists():
        print(f"Copying {SRC_034} -> {DST_034_RU}...")
        shutil.copytree(SRC_034, DST_034_RU)
    else:
        print(f"Using existing {DST_034_RU} (refreshing PCK from clean 0.34)...")
        shutil.copy2(PCK_034_ORIG, PCK_034_DST)

    # 1. Build translation_ru_full.json for 0.34
    trans_33 = json.loads((SRC_033_RU / "translation_ru_full.json").read_text(encoding="utf-8"))
    trans_carbon = json.loads((WORK / "translated_034_carbon.json").read_text(encoding="utf-8"))
    manifest = json.loads((WORK / "delta_manifest_033.json").read_text(encoding="utf-8"))

    hdr33, fl33, fb33, io33, ent33, by33 = read_pck_index(PCK_033_RU)
    hdr34, fl34, fb34, io34, ent34, by34 = read_pck_index(PCK_034_ORIG)

    # Extract raw Translate.zh.translation from 0.34
    with open(PCK_034_ORIG, "rb") as f34:
        te = by34["Asset/Translate/Translate.zh.translation"]
        f34.seek(te["real_off"])
        raw_34_zh = f34.read(te["size"])

    # Build 0.34 translation_ru_full.json
    # Re-parse 0.34 entries for exact keys
    b_start = b_cnt = s_start = s_len = None
    for i in range(100, min(len(raw_34_zh) - 24, 200000)):
        v0, v1, count = struct.unpack("<III", raw_34_zh[i : i + 12])
        if v1 == 32 and 500 <= count <= 100000:
            after = i + 12 + count * 4
            if after + 12 <= len(raw_34_zh):
                v2, v3, slen = struct.unpack("<III", raw_34_zh[after : after + 12])
                if v3 == 31 and 500 <= slen <= 10000000:
                    b_start, b_cnt, s_start, s_len = i + 12, count, after + 12, slen
                    break
    b_ints = struct.unpack(f"<{b_cnt}I", raw_34_zh[b_start : b_start + b_cnt * 4])
    raw_strs = raw_34_zh[s_start : s_start + s_len]
    trans_034_full = {}
    pos = 0
    reused_cnt = carbon_cnt = 0
    while pos < b_cnt:
        n = b_ints[pos]
        pos += 2
        for _ in range(n):
            h, off, slen_item, _ = b_ints[pos : pos + 4]
            pos += 4
            orig_cn = raw_strs[off : off + slen_item].decode("utf-8", errors="replace").rstrip("\x00")
            hk = f"0x{h:08x}"
            if hk in trans_carbon:
                trans_034_full[hk] = {"hash": hk, "orig_cn": orig_cn, "ru": trans_carbon[hk]["ru"], "status": "CARBON"}
                carbon_cnt += 1
            elif hk in trans_33 and trans_33[hk].get("orig_cn") == orig_cn:
                trans_034_full[hk] = {"hash": hk, "orig_cn": orig_cn, "ru": trans_33[hk]["ru"], "status": "PRESERVED"}
                reused_cnt += 1

    (DST_034_RU / "translation_ru_full.json").write_text(json.dumps(trans_034_full, ensure_ascii=False, indent=2), encoding="utf-8")
    shutil.copy2(SRC_033_RU / "almanac_ru.json", DST_034_RU / "almanac_ru.json")
    shutil.copy2(SRC_033_RU / "override.cfg", DST_034_RU / "override.cfg")
    print(f"translation_ru_full.json: {len(trans_034_full)} (PRESERVED={reused_cnt}, CARBON={carbon_cnt})")

    # 2. Collect PCK replacements from 0.33 RU:
    #    - Compiled Translate.zh.translation
    #    - 64 unchanged Prefab/GUI/*.tscn
    #    - 16 C_font files
    #    - 848 unchanged + 14 added B_tex files
    replacements = {}
    replacements["Asset/Translate/Translate.zh.translation"] = build_034_translation_binary(raw_34_zh, trans_034_full)

    copy_paths = []
    for x in manifest["A_text"]:
        if x["path"] != "Asset/Translate/Translate.zh.translation" and x["in_034"] and not x["changed_in_034"]:
            copy_paths.append(x["path"])
    for x in manifest["C_font"]:
        copy_paths.append(x["path"])
    for x in manifest["B_tex"]:
        if not x["changed_in_034"]:
            copy_paths.append(x["path"])

    with open(PCK_033_RU, "rb") as f33:
        for p in copy_paths:
            if p in by33:
                e33 = by33[p]
                f33.seek(e33["real_off"])
                replacements[p] = f33.read(e33["size"])

    print(f"Total PCK replacements/additions: {len(replacements)}")

    # 3. Stream-rebuild 0.34 PCK in game_0.34_RU
    tmp_pck = PCK_034_DST.with_name(PCK_034_DST.name + ".tmp")
    with open(PCK_034_ORIG, "rb") as f_src, open(tmp_pck, "wb") as f_dst:
        f_dst.write(hdr34)
        if fb34 > 112:
            f_dst.write(b"\x00" * (fb34 - 112))
        cur = fb34
        new_idx = []
        seen = set()

        for e in ent34:
            p = e["path"]
            seen.add(p)
            if p in replacements:
                data = replacements[p]
            else:
                f_src.seek(e["real_off"])
                data = f_src.read(e["size"])
            pad = (16 - (cur % 16)) % 16
            if pad:
                f_dst.write(b"\x00" * pad)
                cur += pad
            rel_off = cur - fb34 if (fl34 & 2) else cur
            md5 = hashlib.md5(data).digest()
            f_dst.write(data)
            cur += len(data)
            new_idx.append((e["pb"], rel_off, len(data), md5, e["eflags"]))

        # Add new files from 0.33 RU (fonts & added textures)
        for p, data in replacements.items():
            if p in seen:
                continue
            pb = p.encode("utf-8")
            # Pad path_bytes to 4-byte alignment as Godot PCK requires
            while len(pb) % 4 != 0:
                pb += b"\x00"
            pad = (16 - (cur % 16)) % 16
            if pad:
                f_dst.write(b"\x00" * pad)
                cur += pad
            rel_off = cur - fb34 if (fl34 & 2) else cur
            md5 = hashlib.md5(data).digest()
            f_dst.write(data)
            cur += len(data)
            new_idx.append((pb, rel_off, len(data), md5, 0))

        idx_buf = bytearray()
        idx_buf.extend(struct.pack("<I", len(new_idx)))
        for pb, roff, sz, md5, efl in new_idx:
            idx_buf.extend(struct.pack("<I", len(pb)))
            idx_buf.extend(pb)
            idx_buf.extend(struct.pack("<QQ", roff, sz))
            idx_buf.extend(md5)
            idx_buf.extend(struct.pack("<I", efl))

        if 112 + len(idx_buf) <= fb34:
            f_dst.seek(112)
            f_dst.write(idx_buf)
            new_io = 112
        else:
            f_dst.seek(cur)
            f_dst.write(idx_buf)
            new_io = cur

        if new_io != io34:
            f_dst.seek(32)
            f_dst.write(struct.pack("<Q", new_io))

    os.replace(tmp_pck, PCK_034_DST)
    print(f"SUCCESS! Built {PCK_034_DST} ({PCK_034_DST.stat().st_size / (1024**2):.2f} MB, {len(new_idx)} entries)")


if __name__ == "__main__":
    main()
