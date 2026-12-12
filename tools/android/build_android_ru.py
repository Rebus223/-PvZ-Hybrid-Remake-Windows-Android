import hashlib
import io
import os
import struct
import zipfile
from PIL import Image

import apk_signer

ORIG_APK = r"C:\Users\Администратор\Desktop\Новая папка (2)\PvZHybridRemake_Android_0.34_@ModsForPvZ.APK"
PC_ORIG_PCK = r"C:\Users\Администратор\Desktop\Новая папка (2)\RU_0.34_work\game_0.34\植物大战僵尸杂交重制版\植物大战僵尸杂交版发布版0.34.0.Csharp.pck"
PC_RU_PCK = r"C:\Users\Администратор\Desktop\Новая папка (2)\RU_0.34_work\game_0.34_RU\植物大战僵尸杂交版发布版0.34.0.Csharp.pck"
PATCHED_DLL = r"C:\Users\Администратор\.gemini\antigravity\brain\fe138566-ec40-4ea7-a7de-29e6f4fe24c0\scratch\android_port\apk_PvZ_patched.dll"
OUT_DIR = r"C:\Users\Администратор\Desktop\Новая папка (2)\RU_0.34_work"
UNSIGNED_ZIP = r"C:\Users\Администратор\.gemini\antigravity\brain\fe138566-ec40-4ea7-a7de-29e6f4fe24c0\scratch\android_port\unsigned_034_ru.zip"
OUT_APK = os.path.join(OUT_DIR, "PvZHybridRemake_Android_0.34_RU_@ModsForPvZ.APK")
KEY_DIR = r"C:\Users\Администратор\.gemini\antigravity\brain\fe138566-ec40-4ea7-a7de-29e6f4fe24c0\scratch\android_port"

APP_LABEL_CN = "植物大战僵尸杂交版"
APP_LABEL_RU = "PvZ Hybrid 0.34 RU"

ANDROID_OVERRIDE_CFG = """[application]

config/name="PvZ Hybrid Remake 0.34 RU"
run/low_processor_mode=false

[threading]

worker_pool/max_threads=-1
worker_pool/low_priority_thread_ratio=0.75

[rendering]

shader_compiler/shader_cache/enabled=true
""".encode("utf-8")


def read_pck_entries(path: str):
    entries = {}
    with open(path, "rb") as f:
        hdr = f.read(112)
        fbase, dbase = struct.unpack("<QQ", hdr[24:40])
        f.seek(dbase)
        cnt = struct.unpack("<I", f.read(4))[0]
        for _ in range(cnt):
            pl = struct.unpack("<I", f.read(4))[0]
            raw_p = f.read(pl)
            p = raw_p.rstrip(b"\x00").decode("utf-8", "strict")
            off, sz = struct.unpack("<QQ", f.read(16))
            md5 = f.read(16)
            ef = struct.unpack("<I", f.read(4))[0]
            entries[p] = (fbase + off, sz, md5, ef)
    return entries


def read_pck_payload(f, entry):
    off, sz, _, _ = entry
    f.seek(off)
    return f.read(sz)


def patch_resources_arsc(arsc: bytes) -> bytes:
    rt_type, rt_hdr, rt_sz, pkg_cnt = struct.unpack_from("<HHII", arsc, 0)
    assert rt_type == 0x0002 and rt_sz == len(arsc)
    off = rt_hdr
    sp_type, sp_hdr, sp_sz, scnt, stcnt, flags, str_start, style_start = struct.unpack_from("<HHIIIIII", arsc, off)
    assert sp_type == 0x0001 and stcnt == 0 and (flags & 0x100) == 0, "Expected UTF-16 StringPool without styles"

    offs = struct.unpack_from(f"<{scnt}I", arsc, off + sp_hdr)
    str_base = off + str_start

    # Decode strings in order
    strings = []
    for o in offs:
        p = str_base + o
        u16len = struct.unpack_from("<H", arsc, p)[0]
        p += 2
        if u16len & 0x8000:
            low = struct.unpack_from("<H", arsc, p)[0]
            p += 2
            u16len = ((u16len & 0x7FFF) << 16) | low
        s = arsc[p : p + 2 * u16len].decode("utf-16le")
        strings.append(s)

    replaced = 0
    for i, s in enumerate(strings):
        if s == APP_LABEL_CN:
            strings[i] = APP_LABEL_RU
            replaced += 1
    assert replaced > 0, "Target CN app label not found in resources.arsc"

    # Re-encode UTF-16LE StringPool
    new_offs = []
    str_blob = bytearray()
    for s in strings:
        new_offs.append(len(str_blob))
        enc = s.encode("utf-16le")
        u16len = len(s)
        if u16len < 0x8000:
            str_blob.extend(struct.pack("<H", u16len))
        else:
            str_blob.extend(struct.pack("<HH", 0x8000 | (u16len >> 16), u16len & 0xFFFF))
        str_blob.extend(enc)
        str_blob.extend(b"\x00\x00")

    while (sp_hdr + 4 * scnt + len(str_blob)) % 4 != 0:
        str_blob.append(0)

    new_sp_sz = sp_hdr + 4 * scnt + len(str_blob)
    sp_hdr_bytes = bytearray(arsc[off : off + sp_hdr])
    struct.pack_into("<I", sp_hdr_bytes, 4, new_sp_sz)
    struct.pack_into("<I", sp_hdr_bytes, 20, sp_hdr + 4 * scnt)  # str_start

    new_sp = bytes(sp_hdr_bytes) + struct.pack(f"<{scnt}I", *new_offs) + bytes(str_blob)
    tail = arsc[off + sp_sz :]
    new_rt_sz = rt_hdr + len(new_sp) + len(tail)
    rt_hdr_bytes = bytearray(arsc[:rt_hdr])
    struct.pack_into("<I", rt_hdr_bytes, 4, new_rt_sz)
    out = bytes(rt_hdr_bytes) + new_sp + tail
    print(f"Patched resources.arsc: replaced {replaced} app label strings ({len(arsc)} -> {len(out)} bytes)")
    return out


def convert_ctex_to_dims(pc_ctex: bytes, target_w: int, target_h: int) -> bytes:
    assert pc_ctex[:4] == b"GST2" and pc_ctex[56:60] == b"RIFF", "Unexpected PC CTEX WebP layout"
    pw, ph = struct.unpack_from("<II", pc_ctex, 8)
    if (pw, ph) == (target_w, target_h):
        return pc_ctex
    webp_len = struct.unpack_from("<I", pc_ctex, 52)[0]
    pc_webp = pc_ctex[56 : 56 + webp_len]
    im = Image.open(io.BytesIO(pc_webp)).convert("RGBA")
    if im.size != (target_w, target_h):
        im = im.resize((target_w, target_h), Image.Resampling.LANCZOS)
    buf = io.BytesIO()
    im.save(buf, format="WEBP", lossless=True, quality=90, method=4)
    new_webp = buf.getvalue()

    hdr = bytearray(pc_ctex[:56])
    struct.pack_into("<II", hdr, 8, target_w, target_h)
    struct.pack_into("<HH", hdr, 40, target_w, target_h)
    struct.pack_into("<I", hdr, 52, len(new_webp))
    return bytes(hdr) + new_webp


def rebuild_sparsepck(orig_sp: bytes, entries_data_map: dict) -> bytes:
    # orig_sp: GDPC v4 flags=6 (fbase=0, dbase=104)
    hdr = bytearray(orig_sp[:104])
    magic, pver, gmajor, gminor, gpatch, flags = struct.unpack_from("<4sIIIII", hdr, 0)
    fbase, dbase = struct.unpack_from("<QQ", hdr, 24)
    assert magic == b"GDPC" and pver == 4 and flags == 6 and fbase == 0 and dbase == 104

    pos = dbase
    cnt = struct.unpack_from("<I", orig_sp, pos)[0]
    pos += 4

    records = []
    seen = set()
    for _ in range(cnt):
        plen = struct.unpack_from("<I", orig_sp, pos)[0]
        pos += 4
        raw_p = orig_sp[pos : pos + plen]
        pos += plen
        path = raw_p.rstrip(b"\x00").decode("utf-8", "strict")
        off, sz = struct.unpack_from("<QQ", orig_sp, pos)
        pos += 16
        md5 = orig_sp[pos : pos + 16]
        pos += 16
        ef = struct.unpack_from("<I", orig_sp, pos)[0]
        pos += 4
        if path in entries_data_map:
            new_sz, new_md5 = entries_data_map[path]
            records.append((raw_p, 0, new_sz, new_md5, ef))
        else:
            records.append((raw_p, off, sz, md5, ef))
        seen.add(path)

    # Add new files not in orig sparsepck (excluding dexopt/* and _cl_)
    skip = {"_cl_", "dexopt/baseline.prof", "dexopt/baseline.profm"}
    added_cnt = 0
    for path, (new_sz, new_md5) in sorted(entries_data_map.items()):
        if path not in seen and path not in skip:
            pb = path.encode("utf-8") + b"\x00"
            while len(pb) % 4 != 0:
                pb += b"\x00"
            records.append((pb, 0, new_sz, new_md5, 0))
            added_cnt += 1

    print(f"Rebuilding sparsepck: orig={cnt}, added={added_cnt}, total={len(records)}")
    out = bytearray(hdr)
    out.extend(struct.pack("<I", len(records)))
    for raw_p, off, sz, md5, ef in records:
        out.extend(struct.pack("<I", len(raw_p)))
        out.extend(raw_p)
        out.extend(struct.pack("<QQ", off, sz))
        out.extend(md5)
        out.extend(struct.pack("<I", ef))
    return bytes(out)


def write_aligned_zip(out_zip_path: str, file_specs: list):
    """
    Write ZIP cleanly with exact Android zipalign rules:
      - comp=0 (`ZIP_STORED`): pad local header extra field with NULs so payload starts aligned to:
          - 4096 bytes for *.so
          - 4 bytes for all other stored files
      - comp=8 (`ZIP_DEFLATED`): raw zlib deflate stream (wbits=-15)
    file_specs: list of (filename, data_bytes, compress_type)
    """
    import zlib

    cd_records = []
    with open(out_zip_path, "wb") as f:
        for fname, data, comp_type in file_specs:
            fn_bytes = fname.encode("utf-8")
            crc = zlib.crc32(data) & 0xFFFFFFFF
            usize = len(data)
            if comp_type == 8:
                co = zlib.compressobj(level=6, method=zlib.DEFLATED, wbits=-15)
                payload = co.compress(data) + co.flush()
            else:
                payload = data
            csize = len(payload)

            lhoff = f.tell()
            extra = b""
            if comp_type == 0:
                align = 4096 if fname.endswith(".so") else 4
                data_pos = lhoff + 30 + len(fn_bytes)
                rem = data_pos % align
                if rem != 0:
                    extra = b"\x00" * (align - rem)

            flags = 0x0800  # UTF-8 filename flag
            lh = struct.pack(
                "<IHHHHHIIIHH",
                0x04034B50,
                20,
                flags,
                comp_type,
                0,
                0x5421,
                crc,
                csize,
                usize,
                len(fn_bytes),
                len(extra),
            )
            f.write(lh)
            f.write(fn_bytes)
            f.write(extra)
            f.write(payload)

            cd_records.append((flags, comp_type, crc, csize, usize, fn_bytes, lhoff))

        cd_off = f.tell()
        for flags, comp_type, crc, csize, usize, fn_bytes, lhoff in cd_records:
            cd = struct.pack(
                "<IHHHHHHIIIHHHHHII",
                0x02014B50,
                20,
                20,
                flags,
                comp_type,
                0,
                0x5421,
                crc,
                csize,
                usize,
                len(fn_bytes),
                0,
                0,
                0,
                0,
                0,
                lhoff,
            )
            f.write(cd)
            f.write(fn_bytes)
        cd_size = f.tell() - cd_off
        eocd = struct.pack(
            "<IHHHHIIH",
            0x06054B50,
            0,
            0,
            len(cd_records),
            len(cd_records),
            cd_size,
            cd_off,
            0,
        )
        f.write(eocd)


def main():
    pc_orig = read_pck_entries(PC_ORIG_PCK)
    pc_ru = read_pck_entries(PC_RU_PCK)

    # Identify all files changed/added on PC RU
    modified_keys = [
        k for k, v in pc_ru.items()
        if k in pc_orig and (v[2] != pc_orig[k][2] or v[1] != pc_orig[k][1])
    ]
    added_keys = [
        k for k in pc_ru
        if k not in pc_orig and not k.startswith("res://")
    ]
    print(f"PC RU -> Android: modified={len(modified_keys)}, added={len(added_keys)}")

    overrides = {}  # zip_path -> (bytes, compress_type)
    sparse_updates = {}  # asset_rel_path -> (len, md5)

    with zipfile.ZipFile(ORIG_APK, "r") as zin, open(PC_RU_PCK, "rb") as fpck:
        apk_infos = {i.filename: i for i in zin.infolist()}

        # Check target dimensions for ModManagement.png in APK so ModManagement_active.png matches
        mod_ctex_name = ".godot/imported/ModManagement.png-c02c4401f00c4b2e93be1372210dfe79.ctex"
        mod_apk_raw = zin.read("assets/" + mod_ctex_name)
        mod_aw, mod_ah = struct.unpack_from("<II", mod_apk_raw, 8)
        print(f"APK ModManagement target ctex dims: {mod_aw}x{mod_ah}")

        resized_ctex = 0
        copied_ctex = 0
        for k in modified_keys:
            zpath = "assets/" + k
            assert zpath in apk_infos, f"Missing in APK: {zpath}"
            comp = apk_infos[zpath].compress_type
            raw = read_pck_payload(fpck, pc_ru[k])
            if k.endswith(".ctex"):
                orig_apk_ctex = zin.read(zpath)
                aw, ah = struct.unpack_from("<II", orig_apk_ctex, 8)
                pw, ph = struct.unpack_from("<II", raw, 8)
                if (pw, ph) != (aw, ah):
                    raw = convert_ctex_to_dims(raw, aw, ah)
                    resized_ctex += 1
                else:
                    copied_ctex += 1
                comp = 0
            elif k.endswith(".fontdata"):
                comp = 0
            overrides[zpath] = (raw, comp)
            sparse_updates[k] = (len(raw), hashlib.md5(raw).digest())

        print(f"CTEX converted: same={copied_ctex}, resized_to_apk_dims={resized_ctex}")

        # Added assets (.res, .tres.remap, .ttf, .png, .import, ModManagement_active.ctex, SIMHEI.fontdata)
        for k in added_keys:
            zpath = "assets/" + k
            raw = read_pck_payload(fpck, pc_ru[k])
            comp = 0 if k.endswith((".ctex", ".fontdata")) else 8
            if k == ".godot/imported/ModManagement_active.png-d61775afa2c7a37b6ba3ba9a48263fe6.ctex":
                raw = convert_ctex_to_dims(raw, mod_aw, mod_ah)
            overrides[zpath] = (raw, comp)
            sparse_updates[k] = (len(raw), hashlib.md5(raw).digest())

        # Also add Russian.ttf fontdata if import expects it (avoid fallback warning if loaded)
        rus_fd_key = ".godot/imported/Russian.ttf-ad3f1d927140c66360f82183d4510212.fontdata"
        if rus_fd_key not in sparse_updates and "Asset/Font/Russian.ttf.import" in added_keys:
            simhei_fd = read_pck_payload(fpck, pc_ru[".godot/imported/SIMHEI.ttf-32cb4e0dddcb81c3f9253c166c7a9378.fontdata"])
            overrides["assets/" + rus_fd_key] = (simhei_fd, 0)
            sparse_updates[rus_fd_key] = (len(simhei_fd), hashlib.md5(simhei_fd).digest())

        # Patched PlantsVsZombies.dll (with embedded Optimizer & NoticeManager!)
        dll_bytes = open(PATCHED_DLL, "rb").read()
        dll_rel = ".godot/mono/publish/arm64/PlantsVsZombies.dll"
        overrides["assets/" + dll_rel] = (dll_bytes, 8)
        sparse_updates[dll_rel] = (len(dll_bytes), hashlib.md5(dll_bytes).digest())

        # Android override.cfg
        overrides["assets/override.cfg"] = (ANDROID_OVERRIDE_CFG, 8)
        sparse_updates["override.cfg"] = (len(ANDROID_OVERRIDE_CFG), hashlib.md5(ANDROID_OVERRIDE_CFG).digest())

        # Patched resources.arsc (app label -> PvZ Hybrid 0.34 RU)
        new_arsc = patch_resources_arsc(zin.read("resources.arsc"))
        overrides["resources.arsc"] = (new_arsc, 0)

        # Rebuilt assets/assets.sparsepck
        new_sp = rebuild_sparsepck(zin.read("assets/assets.sparsepck"), sparse_updates)
        overrides["assets/assets.sparsepck"] = (new_sp, 0)

        # Build file list excluding old META-INF/* (regenerated for v1 signing)
        file_specs = []
        v1_inputs = []
        seen_paths = set()
        for info in zin.infolist():
            fn = info.filename
            if fn.startswith("META-INF/"):
                continue
            if fn in overrides:
                data, comp = overrides[fn]
            else:
                data, comp = zin.read(fn), info.compress_type
            file_specs.append((fn, data, comp))
            v1_inputs.append((fn, data))
            seen_paths.add(fn)

        for fn in sorted(overrides):
            if fn not in seen_paths:
                data, comp = overrides[fn]
                file_specs.append((fn, data, comp))
                v1_inputs.append((fn, data))

    # Sign v1, assemble aligned unsigned ZIP, and sign v2+v3
    priv, cert = apk_signer.ensure_signing_key(KEY_DIR)
    v1_files = apk_signer.build_v1_signatures(v1_inputs, priv, cert)
    v1_specs = [(k, v, 8) for k, v in v1_files.items()]
    all_specs = v1_specs + file_specs

    print(f"Writing aligned APK payload ({len(all_specs)} ZIP entries)...")
    write_aligned_zip(UNSIGNED_ZIP, all_specs)
    print(f"Signing APK v2+v3 -> {OUT_APK} ...")
    apk_signer.sign_apk_v2_v3(UNSIGNED_ZIP, OUT_APK, priv, cert)
    if os.path.exists(UNSIGNED_ZIP):
        os.remove(UNSIGNED_ZIP)

    # Verify signatures immediately!
    v_res = apk_signer.verify_apk_v2_v3(OUT_APK)
    print("Signature verification:", v_res)
    print(f"DONE! APK size: {os.path.getsize(OUT_APK) / (1024*1024):.2f} MB")


if __name__ == "__main__":
    main()
