import base64
import hashlib
import os
import struct
import zipfile

import apk_signer
import build_android_ru

OUT_APK = build_android_ru.OUT_APK
PATCHED_DLL = build_android_ru.PATCHED_DLL
KEY_DIR = build_android_ru.KEY_DIR
TMP_UNSIGNED = build_android_ru.UNSIGNED_ZIP
TMP_SIGNED = OUT_APK + ".tmp"


def update_publish_manifest(man_bytes: bytes, dll_bytes: bytes) -> bytes:
    new_b64 = base64.b64encode(hashlib.sha512(dll_bytes).digest()).decode("ascii")
    lines = man_bytes.decode("utf-8").splitlines(keepends=True)
    out = []
    updated = False
    for line in lines:
        if line.startswith("PlantsVsZombies.dll\t"):
            nl = "\r\n" if line.endswith("\r\n") else ("\n" if line.endswith("\n") else "")
            out.append(f"PlantsVsZombies.dll\t{new_b64}{nl}")
            updated = True
        else:
            out.append(line)
    assert updated, "PlantsVsZombies.dll missing in .dotnet-publish-manifest"
    return "".join(out).encode("utf-8")


def bump_manifest_version_code(am: bytes, target_vc: int = 2) -> bytes:
    str_count = struct.unpack_from("<I", am, 16)[0]
    flags = struct.unpack_from("<I", am, 24)[0]
    str_start = struct.unpack_from("<I", am, 28)[0] + 8
    offsets = struct.unpack_from(f"<{str_count}I", am, 8 + 28)
    strings = []
    for o in offsets:
        p = str_start + o
        if flags & (1 << 8):
            l = am[p + 1]
            s = am[p + 2 : p + 2 + l].decode("utf-8", "ignore")
        else:
            l = struct.unpack_from("<H", am, p)[0]
            s = am[p + 2 : p + 2 + l * 2].decode("utf-16-le", "ignore")
        strings.append(s)

    buf = bytearray(am)
    pos = 8
    bumped = False
    while pos < len(buf):
        ctype, hdr_sz, chunk_sz = struct.unpack_from("<HHI", buf, pos)
        if ctype == 0x0102:
            _, name_idx, _, _, attr_cnt = struct.unpack_from("<IIHHH", buf, pos + 16)
            if 0 <= name_idx < len(strings) and strings[name_idx] == "manifest":
                for i in range(attr_cnt):
                    ap = pos + 16 + 20 + i * 20
                    _, aname_idx, _, _, _, atype, adata = struct.unpack_from("<IIIHBBi", buf, ap)
                    if 0 <= aname_idx < len(strings) and strings[aname_idx] == "versionCode" and atype == 0x10:
                        new_vc = max(adata + 1, target_vc)
                        struct.pack_into("<i", buf, ap + 16, new_vc)
                        print(f"Bumped AndroidManifest versionCode: {adata} -> {new_vc}")
                        bumped = True
                        break
            if bumped:
                break
        pos += chunk_sz
    assert bumped, "Could not locate versionCode in AndroidManifest.xml"
    return bytes(buf)


def main():
    dll_bytes = open(PATCHED_DLL, "rb").read()
    dll_rel = ".godot/mono/publish/arm64/PlantsVsZombies.dll"
    dll_zip = "assets/" + dll_rel
    man_rel = ".godot/mono/publish/arm64/.dotnet-publish-manifest"
    man_zip = "assets/" + man_rel

    file_specs = []
    v1_inputs = []
    with zipfile.ZipFile(OUT_APK, "r") as zin:
        new_man = update_publish_manifest(zin.read(man_zip), dll_bytes)
        new_am = bump_manifest_version_code(zin.read("AndroidManifest.xml"), target_vc=2)
        sparse_updates = {
            dll_rel: (len(dll_bytes), hashlib.md5(dll_bytes).digest()),
            man_rel: (len(new_man), hashlib.md5(new_man).digest()),
        }
        orig_sp = zin.read("assets/assets.sparsepck")
        new_sp = build_android_ru.rebuild_sparsepck(orig_sp, sparse_updates)
        for info in zin.infolist():
            fn = info.filename
            if fn.startswith("META-INF/"):
                continue
            if fn == dll_zip:
                data, comp = dll_bytes, 8
            elif fn == man_zip:
                data, comp = new_man, 8
            elif fn == "AndroidManifest.xml":
                data, comp = new_am, info.compress_type
            elif fn == "assets/assets.sparsepck":
                data, comp = new_sp, 0
            else:
                data, comp = zin.read(fn), info.compress_type
            file_specs.append((fn, data, comp))
            v1_inputs.append((fn, data))

    priv, cert = apk_signer.ensure_signing_key(KEY_DIR)
    v1_files = apk_signer.build_v1_signatures(v1_inputs, priv, cert)
    v1_specs = [(k, v, 8) for k, v in v1_files.items()]
    all_specs = v1_specs + file_specs

    print(f"Writing aligned APK ({len(all_specs)} entries)...")
    build_android_ru.write_aligned_zip(TMP_UNSIGNED, all_specs)
    print("Signing v2+v3...")
    apk_signer.sign_apk_v2_v3(TMP_UNSIGNED, TMP_SIGNED, priv, cert)
    os.remove(TMP_UNSIGNED)
    os.replace(TMP_SIGNED, OUT_APK)

    res = apk_signer.verify_apk_v2_v3(OUT_APK)
    print("Verified v2+v3:", res)


if __name__ == "__main__":
    main()
