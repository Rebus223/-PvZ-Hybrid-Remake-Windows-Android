import os, re, struct, zlib
from collections import Counter

PC_RU_PCK = r"C:\Users\Администратор\Desktop\Новая папка (2)\RU_0.34_work\game_0.34_RU\植物大战僵尸杂交版发布版0.34.0.Csharp.pck"

def parse_ttf_cmap(ttf_bytes: bytes):
    sfnt, num_tables = struct.unpack_from(">IH", ttf_bytes, 0)
    tables = {}
    for i in range(num_tables):
        tag, csum, off, ln = struct.unpack_from(">4sIII", ttf_bytes, 12 + i * 16)
        tables[tag.decode("latin1")] = (off, ln)
    cmap_off, _ = tables["cmap"]
    ver, n_sub = struct.unpack_from(">HH", ttf_bytes, cmap_off)
    cps = set()
    for i in range(n_sub):
        _, _, sub_off = struct.unpack_from(">HHI", ttf_bytes, cmap_off + 4 + i * 8)
        p = cmap_off + sub_off
        fmt = struct.unpack_from(">H", ttf_bytes, p)[0]
        if fmt == 4:
            length, lang, segCountX2 = struct.unpack_from(">HHH", ttf_bytes, p + 2)
            segCount = segCountX2 // 2
            end_codes = struct.unpack_from(f">{segCount}H", ttf_bytes, p + 14)
            start_codes = struct.unpack_from(f">{segCount}H", ttf_bytes, p + 14 + 2 * segCount + 2)
            id_deltas = struct.unpack_from(f">{segCount}h", ttf_bytes, p + 14 + 4 * segCount + 2)
            id_range_offs = struct.unpack_from(f">{segCount}H", ttf_bytes, p + 14 + 6 * segCount + 2)
            for s, e, d, ro in zip(start_codes, end_codes, id_deltas, id_range_offs):
                if s == 0xFFFF: continue
                for cp in range(s, e + 1):
                    gid = (cp + d) & 0xFFFF if ro == 0 else 1
                    if gid != 0: cps.add(cp)
        elif fmt == 12:
            n_groups = struct.unpack_from(">I", ttf_bytes, p + 12)[0]
            for g in range(n_groups):
                sc, ec, _ = struct.unpack_from(">III", ttf_bytes, p + 16 + g * 12)
                for cp in range(sc, ec + 1): cps.add(cp)
    return cps

def read_pck(path):
    entries = {}
    with open(path, "rb") as f:
        hdr = f.read(112)
        fbase, dbase = struct.unpack("<QQ", hdr[24:40])
        f.seek(dbase)
        cnt = struct.unpack("<I", f.read(4))[0]
        for _ in range(cnt):
            pl = struct.unpack("<I", f.read(4))[0]
            p = f.read(pl).rstrip(b"\x00").decode("utf-8")
            off, sz = struct.unpack("<QQ", f.read(16))
            md5 = f.read(16)
            ef = struct.unpack("<I", f.read(4))[0]
            entries[p] = (fbase + off, sz, md5, ef)
    return entries

entries = read_pck(PC_RU_PCK)
with open(PC_RU_PCK, "rb") as f:
    o, s, _, _ = entries["Asset/Font/fzkt.ttf"]
    f.seek(o)
    cps = parse_ttf_cmap(f.read(s))
    print("fzkt supported non-ASCII cps:", sorted([hex(c) for c in cps if c >= 0x80 and not (0x400 <= c <= 0x45f)]))

    missing_txt = Counter()
    sample_f = {}
    for k, (o, s, _, _) in entries.items():
        if not k.endswith((".json", ".tres", ".tscn", ".cfg")) or "ModEditor" in k or "addons/" in k:
            continue
        f.seek(o)
        txt = f.read(s).decode("utf-8", "replace")
        for ch in txt:
            cp = ord(ch)
            if cp >= 0x80 and not (0x4E00 <= cp <= 0x9FFF) and cp not in cps:
                missing_txt[ch] += 1
                sample_f.setdefault(ch, set()).add(k)

    print("\nMissing glyphs in plain text PCK files (.json/.tres/.tscn):")
    for ch, c in missing_txt.most_common(30):
        print(f"  U+{ord(ch):04X} ({ch!r}) count={c} ex={list(sample_f[ch])[:2]}")

    # Inspect Translate.zh.translation RSRC structure!
    o, s, _, _ = entries["Asset/Translate/Translate.zh.translation"]
    f.seek(o)
    tb = f.read(s)
    # Check strings in Translate.zh.translation (contains UTF-8 Russian lines separated by 0x00 or length-prefixed)
    # In PHashTranslation, buckets/strings blob has UTF-8 text chunks + maybe zlib?
    # Look for known text like 'Магический' or 'Как установить'
    for needle in ["Магический", "Как установить", "ОБМЕНИК", "Звездный"]:
        nb = needle.encode("utf-8")
        print(f"Translate.zh.translation has {needle!r}?", nb in tb)

    # Search ALL PCK entries for 'Магический сад' and 'pmod-файл'
    print("\nSearching PCK for screenshot 2 & 3 strings...")
    for k, (o, s, _, _) in entries.items():
        if k.endswith((".json", ".tres", ".tscn", ".translation", ".import")):
            f.seek(o)
            b = f.read(s)
            if "Магический сад".encode("utf-8") in b or "pmod".encode("utf-8") in b:
                print("  MATCH in PCK:", k)

    # Extract StarExchangeTitle.ctex preview to PNG for inspection
    import io
    from PIL import Image
    for k in entries:
        if "StarExchangeTitle" in k and k.endswith(".ctex"):
            o, s, _, _ = entries[k]
            f.seek(o)
            raw = f.read(s)
            if raw[:4] == b"GST2" and raw[56:60] == b"RIFF":
                wlen = struct.unpack_from("<I", raw, 52)[0]
                im = Image.open(io.BytesIO(raw[56:56+wlen]))
                out_p = r"C:\Users\Администратор\.gemini\antigravity\brain\fe138566-ec40-4ea7-a7de-29e6f4fe24c0\scratch\android_port\StarExchangeTitle_pc.png"
                im.save(out_p)
                print("Saved StarExchangeTitle preview:", im.size, out_p)
