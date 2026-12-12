import hashlib
import io
import json
import os
import struct
import zipfile
from PIL import Image

import apk_signer
import build_android_ru

PC_RU_PCK = r"C:\Users\Администратор\Desktop\Новая папка (2)\RU_0.34_work\game_0.34_RU\植物大战僵尸杂交版发布版0.34.0.Csharp.pck"
ORIG_APK = r"C:\Users\Администратор\Desktop\Новая папка (2)\PvZHybridRemake_Android_0.34_@ModsForPvZ.APK"
OUT_APK = build_android_ru.OUT_APK
PATCHED_APK_DLL = build_android_ru.PATCHED_DLL
STAR_FIXED_PNG = r"C:\Users\Администратор\.gemini\antigravity\brain\fe138566-ec40-4ea7-a7de-29e6f4fe24c0\scratch\android_port\StarExchangeTitle_fixed.png"
KEY_DIR = build_android_ru.KEY_DIR

STAR_CTEX_KEY = ".godot/imported/StarExchangeTitle.png-16f7d60e6eb9c222f3dc02ac59fc2823.ctex"

TEXT_PUNCT_TRANS = str.maketrans({
    "\u2014": "-",   # —
    "\u2013": "-",   # –
    "\u00AB": "'",   # « (safe inside JSON/TRES/TSCN)
    "\u00BB": "'",   # »
    "\u201C": "'",   # “
    "\u201D": "'",   # ”
    "\u201E": "'",   # „
    "\u300C": "'",   # 「
    "\u300D": "'",   # 」
    "\u2018": "'",   # ‘
    "\u2019": "'",   # ’
    "\u2026": "...", # …
    "\u2022": "*",   # •
    "\u00B7": "-",   # ·
    "\u2550": "=",   # ═
    "\uFF01": "!",   # ！
    "\uFF1A": ":",   # ：
    "\uFF0C": ", ",  # ，
    "\uFF08": "(",   # （
    "\uFF09": ")",   # ）
    "\u200B": "",    # ZWSP
})

TR_BIN_TRANS = str.maketrans({
    "\u2014": "-",   # —
    "\u2013": "-",   # –
    "\u00AB": '"',   # «
    "\u00BB": '"',   # »
    "\u201C": '"',   # “
    "\u201D": '"',   # ”
    "\u201E": '"',   # „
    "\u300C": '"',   # 「
    "\u300D": '"',   # 」
    "\u2018": "'",   # ‘
    "\u2019": "'",   # ’
    "\u2026": "...", # …
    "\u2022": "*",   # •
    "\u00B7": "-",   # ·
    "\u2116": "#",   # №
    "\uFF1E": ">",   # ＞
    "\uFF01": "!",   # ！
    "\uFF1A": ":",   # ：
    "\uFF0C": ", ",  # ，
    "\uFF08": "(",   # （
    "\uFF09": ")",   # ）
    "\u2460": "(1)",
    "\u2461": "(2)",
    "\u2462": "(3)",
    "\u2463": "(4)",
    "\u2464": "(5)",
    "\u2465": "(6)",
    "\u200B": "",
})


def sanitize_optimized_translation(raw_zh: bytes) -> tuple[bytes, int]:
    b_start = b_cnt = s_start = s_len = None
    for i in range(100, min(len(raw_zh) - 24, 200000)):
        v0, v1, count = struct.unpack("<III", raw_zh[i : i + 12])
        if v1 == 32 and 500 <= count <= 100000:
            after = i + 12 + count * 4
            if after + 12 <= len(raw_zh):
                v2, v3, slen = struct.unpack("<III", raw_zh[after : after + 12])
                if v3 == 31 and 500 <= slen <= 10000000:
                    b_start = i + 12
                    b_cnt = count
                    s_start = after + 12
                    s_len = slen
                    break
    assert b_start is not None, "Could not locate OptimizedTranslation tables"

    b_ints = list(struct.unpack(f"<{b_cnt}I", raw_zh[b_start : b_start + b_cnt * 4]))
    raw_strs = raw_zh[s_start : s_start + s_len]

    new_b_ints = []
    new_strings_buf = bytearray()
    changed = 0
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
            cur = raw_strs[off : off + slen_item].decode("utf-8", errors="replace").rstrip("\x00")
            nxt = cur.translate(TR_BIN_TRANS)
            if nxt != cur:
                changed += 1
            enc = nxt.encode("utf-8") + b"\x00"
            new_off = len(new_strings_buf)
            new_strings_buf.extend(enc)
            new_slen = len(enc) - 1
            new_b_ints.extend([h, new_off, new_slen, new_slen])

    s_header_pos = s_start - 12
    v2, v3, _ = struct.unpack("<III", raw_zh[s_header_pos : s_start])
    orig_pad = (4 - (s_len % 4)) % 4
    tail = raw_zh[s_start + s_len + orig_pad :]
    new_pad = (4 - (len(new_strings_buf) % 4)) % 4

    out = bytearray()
    out.extend(raw_zh[:b_start])
    out.extend(struct.pack(f"<{len(new_b_ints)}I", *new_b_ints))
    out.extend(struct.pack("<III", v2, v3, len(new_strings_buf)))
    out.extend(new_strings_buf)
    out.extend(b"\x00" * new_pad)
    out.extend(tail)
    return bytes(out), changed


def make_gst2_webp(orig_ctex: bytes, im: Image.Image) -> bytes:
    w, h = im.size
    buf = io.BytesIO()
    im.convert("RGBA").save(buf, format="WEBP", lossless=True, quality=90, method=4)
    webp = buf.getvalue()
    hdr = bytearray(orig_ctex[:56])
    struct.pack_into("<II", hdr, 8, w, h)
    struct.pack_into("<I", hdr, 36, 2)  # DATA_FORMAT_WEBP
    struct.pack_into("<HH", hdr, 40, w, h)
    struct.pack_into("<I", hdr, 52, len(webp))
    return bytes(hdr) + webp


def align16(v: int) -> int:
    return (v + 15) & ~15


def main():
    # 1. Read PC RU PCK and prepare patched payloads
    pck_repl = {}
    with open(PC_RU_PCK, "rb") as fin:
        hdr = bytearray(fin.read(112))
        magic, pver, _, _, _, flags = struct.unpack("<4sIIIII", hdr[:24])
        fbase, dbase = struct.unpack("<QQ", hdr[24:40])
        assert magic == b"GDPC" and pver == 4 and flags == 2

        fin.seek(dbase)
        cnt = struct.unpack("<I", fin.read(4))[0]
        records = []
        for _ in range(cnt):
            pl = struct.unpack("<I", fin.read(4))[0]
            raw_p = fin.read(pl)
            p = raw_p.rstrip(b"\x00").decode("utf-8", "strict")
            off, sz = struct.unpack("<QQ", fin.read(16))
            md5 = fin.read(16)
            ef = struct.unpack("<I", fin.read(4))[0]
            records.append((p, raw_p, fbase + off, sz, md5, ef))

        # Patch Translate.zh.translation
        for p, _, abs_off, sz, _, _ in records:
            if p == "Asset/Translate/Translate.zh.translation":
                fin.seek(abs_off)
                raw_tr = fin.read(sz)
                new_tr, tr_cnt = sanitize_optimized_translation(raw_tr)
                pck_repl[p] = new_tr
                print(f"Sanitized Translate.zh.translation: {tr_cnt} entries fixed ({len(raw_tr)} -> {len(new_tr)} bytes)")
            elif p == STAR_CTEX_KEY:
                fin.seek(abs_off)
                orig_ctex = fin.read(sz)
                star_im = Image.open(STAR_FIXED_PNG).convert("RGBA")
                aw, ah = struct.unpack_from("<II", orig_ctex, 8)
                if star_im.size != (aw, ah):
                    star_im = star_im.resize((aw, ah), Image.Resampling.LANCZOS)
                pck_repl[p] = make_gst2_webp(orig_ctex, star_im)
                print(f"Updated PC {STAR_CTEX_KEY}: {aw}x{ah}, {len(pck_repl[p])} bytes")
            elif p.endswith((".json", ".tres", ".tscn")) and "ModEditor" not in p and "addons/" not in p:
                fin.seek(abs_off)
                raw_b = fin.read(sz)
                txt = raw_b.decode("utf-8", "strict")
                nxt = txt.translate(TEXT_PUNCT_TRANS)
                if nxt != txt:
                    if p.endswith(".json"):
                        json.loads(nxt)  # strict syntax validation
                    pck_repl[p] = nxt.encode("utf-8")

        print(f"Total PC PCK entries to update: {len(pck_repl)} (incl. .json/.tres/.tscn sanitized)")

        # Rewrite PC_RU_PCK atomically
        tmp_pck = PC_RU_PCK + ".tmp"
        with open(tmp_pck, "wb") as fout:
            fout.write(hdr)
            fout.write(b"\x00" * (128 - len(hdr)))
            new_dir = []
            buf_size = 4 * 1024 * 1024
            for p, raw_p, abs_off, sz, md5, ef in records:
                cur_pos = fout.tell()
                al = align16(cur_pos)
                if al > cur_pos:
                    fout.write(b"\x00" * (al - cur_pos))
                    cur_pos = al
                rel_off = cur_pos - fbase
                if p in pck_repl:
                    data = pck_repl[p]
                    fout.write(data)
                    nsz, nmd5 = len(data), hashlib.md5(data).digest()
                else:
                    fin.seek(abs_off)
                    rem = sz
                    while rem > 0:
                        chunk = fin.read(min(buf_size, rem))
                        fout.write(chunk)
                        rem -= len(chunk)
                    nsz, nmd5 = sz, md5
                new_dir.append((raw_p, rel_off, nsz, nmd5, ef))

            cur_pos = fout.tell()
            new_dbase = align16(cur_pos)
            if new_dbase > cur_pos:
                fout.write(b"\x00" * (new_dbase - cur_pos))
            fout.write(struct.pack("<I", len(new_dir)))
            for raw_p, rel_off, nsz, nmd5, ef in new_dir:
                fout.write(struct.pack("<I", len(raw_p)))
                fout.write(raw_p)
                fout.write(struct.pack("<QQ", rel_off, nsz))
                fout.write(nmd5)
                fout.write(struct.pack("<I", ef))
            struct.pack_into("<Q", hdr, 32, new_dbase)
            fout.seek(0)
            fout.write(hdr)

    os.replace(tmp_pck, PC_RU_PCK)
    print("Updated PC PCK atomically.")

    # 2. Sync ALL pck_repl + StarExchangeTitle resized for Android + patched APK DLL into Android APK!
    apk_repl = {}
    sparse_updates = {}
    with zipfile.ZipFile(ORIG_APK, "r") as zorig:
        orig_star_apk = zorig.read("assets/" + STAR_CTEX_KEY)
        apk_sw, apk_sh = struct.unpack_from("<II", orig_star_apk, 8)
        star_apk_im = Image.open(STAR_FIXED_PNG).convert("RGBA")
        if star_apk_im.size != (apk_sw, apk_sh):
            star_apk_im = star_apk_im.resize((apk_sw, apk_sh), Image.Resampling.LANCZOS)
        star_apk_bytes = make_gst2_webp(orig_star_apk, star_apk_im)

    for k, v in pck_repl.items():
        if k == STAR_CTEX_KEY:
            apk_repl["assets/" + k] = (star_apk_bytes, 0)
            sparse_updates[k] = (len(star_apk_bytes), hashlib.md5(star_apk_bytes).digest())
        else:
            apk_repl["assets/" + k] = (v, 8)
            sparse_updates[k] = (len(v), hashlib.md5(v).digest())

    dll_bytes = open(PATCHED_APK_DLL, "rb").read()
    dll_rel = ".godot/mono/publish/arm64/PlantsVsZombies.dll"
    apk_repl["assets/" + dll_rel] = (dll_bytes, 8)
    sparse_updates[dll_rel] = (len(dll_bytes), hashlib.md5(dll_bytes).digest())

    file_specs = []
    v1_inputs = []
    with zipfile.ZipFile(OUT_APK, "r") as zin:
        new_sp = build_android_ru.rebuild_sparsepck(zin.read("assets/assets.sparsepck"), sparse_updates)
        apk_repl["assets/assets.sparsepck"] = (new_sp, 0)
        for info in zin.infolist():
            fn = info.filename
            if fn.startswith("META-INF/"):
                continue
            if fn in apk_repl:
                data, comp = apk_repl[fn]
            else:
                data, comp = zin.read(fn), info.compress_type
            file_specs.append((fn, data, comp))
            v1_inputs.append((fn, data))

    priv, cert = apk_signer.ensure_signing_key(KEY_DIR)
    v1_files = apk_signer.build_v1_signatures(v1_inputs, priv, cert)
    all_specs = [(k, v, 8) for k, v in v1_files.items()] + file_specs

    tmp_u = OUT_APK + ".unsigned"
    tmp_s = OUT_APK + ".signed"
    print(f"Writing aligned Android APK ({len(all_specs)} entries)...")
    build_android_ru.write_aligned_zip(tmp_u, all_specs)
    apk_signer.sign_apk_v2_v3(tmp_u, tmp_s, priv, cert)
    os.remove(tmp_u)
    os.replace(tmp_s, OUT_APK)
    print("Updated Android APK v2+v3 verified:", apk_signer.verify_apk_v2_v3(OUT_APK))


if __name__ == "__main__":
    main()
