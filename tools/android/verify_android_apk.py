import hashlib
import os
import re
import struct
import zipfile

import apk_signer

ORIG_APK = r"C:\Users\Администратор\Desktop\Новая папка (2)\PvZHybridRemake_Android_0.34_@ModsForPvZ.APK"
RU_APK = r"C:\Users\Администратор\Desktop\Новая папка (2)\RU_0.34_work\PvZHybridRemake_Android_0.34_RU_@ModsForPvZ.APK"
PC_ORIG_PCK = r"C:\Users\Администратор\Desktop\Новая папка (2)\RU_0.34_work\game_0.34\植物大战僵尸杂交重制版\植物大战僵尸杂交版发布版0.34.0.Csharp.pck"
PC_RU_PCK = r"C:\Users\Администратор\Desktop\Новая папка (2)\RU_0.34_work\game_0.34_RU\植物大战僵尸杂交版发布版0.34.0.Csharp.pck"


def read_pck_entries(path: str):
    e = {}
    with open(path, "rb") as f:
        hdr = f.read(112)
        fbase, dbase = struct.unpack("<QQ", hdr[24:40])
        f.seek(dbase)
        cnt = struct.unpack("<I", f.read(4))[0]
        for _ in range(cnt):
            pl = struct.unpack("<I", f.read(4))[0]
            p = f.read(pl).rstrip(b"\x00").decode("utf-8", "strict")
            off, sz = struct.unpack("<QQ", f.read(16))
            md5 = f.read(16)
            ef = struct.unpack("<I", f.read(4))[0]
            e[p] = (fbase + off, sz, md5, ef)
    return e


def main():
    assert os.path.getsize(ORIG_APK) == 371213743, "Original APK size changed!"
    assert os.path.exists(RU_APK), f"Missing {RU_APK}"
    print(f"RU APK: {RU_APK} ({os.path.getsize(RU_APK)} bytes)")

    # 1. ZIP CRC32 + alignment check
    with zipfile.ZipFile(RU_APK, "r") as z, zipfile.ZipFile(ORIG_APK, "r") as zorig, open(RU_APK, "rb") as f:
        bad = z.testzip()
        assert bad is None, f"CRC corrupt entry: {bad}"
        infos = {i.filename: i for i in z.infolist()}
        print(f"ZIP CRC32 testzip() OK across {len(infos)} entries")

        unaligned_so = []
        unaligned_4 = []
        for i in infos.values():
            if i.compress_type == 0:
                f.seek(i.header_offset)
                lh = f.read(30)
                _, _, _, _, _, _, _, _, _, fnlen, exlen = struct.unpack("<IHHHHHIIIHH", lh)
                doff = i.header_offset + 30 + fnlen + exlen
                if i.filename.endswith(".so") and doff % 4096 != 0:
                    unaligned_so.append((i.filename, doff))
                elif doff % 4 != 0:
                    unaligned_4.append((i.filename, doff))
        assert not unaligned_so, f"4KB-unaligned .so: {unaligned_so}"
        assert not unaligned_4, f"4B-unaligned stored: {unaligned_4}"
        print("ZIP alignment OK: all .so 4096B aligned, all stored entries 4B aligned")

        # 2. Verify assets.sparsepck vs ZIP assets/
        sp = z.read("assets/assets.sparsepck")
        magic, pver, gmajor, gminor, gpatch, flags = struct.unpack_from("<4sIIIII", sp, 0)
        fbase, dbase = struct.unpack_from("<QQ", sp, 24)
        assert magic == b"GDPC" and pver == 4 and flags == 6 and dbase == 104
        cnt = struct.unpack_from("<I", sp, dbase)[0]
        pos = dbase + 4
        sp_map = {}
        for _ in range(cnt):
            plen = struct.unpack_from("<I", sp, pos)[0]; pos += 4
            path = sp[pos : pos + plen].rstrip(b"\x00").decode("utf-8", "strict"); pos += plen
            off, sz = struct.unpack_from("<QQ", sp, pos); pos += 16
            md5 = sp[pos : pos + 16]; pos += 16
            pos += 4
            sp_map[path] = (sz, md5)

        skip = {"_cl_", "dexopt/baseline.prof", "dexopt/baseline.profm"}
        zip_assets = {n[7:] for n in infos if n.startswith("assets/") and n != "assets/assets.sparsepck" and n[7:] not in skip}
        missing_in_sp = zip_assets - set(sp_map)
        extra_in_sp = set(sp_map) - zip_assets
        assert not missing_in_sp and not extra_in_sp, f"sparsepck mismatch: miss={missing_in_sp}, extra={extra_in_sp}"

        md5_bad = 0
        for rel in zip_assets:
            data = z.read("assets/" + rel)
            if (len(data), hashlib.md5(data).digest()) != sp_map[rel]:
                md5_bad += 1
        assert md5_bad == 0, f"sparsepck MD5/size mismatch count={md5_bad}"
        print(f"sparsepck verified: 1:1 exact size + MD5 match across all {len(sp_map)} asset entries")

        # 3. Verify resources.arsc
        arsc = z.read("resources.arsc")
        rt_type, rt_hdr, rt_sz, _ = struct.unpack_from("<HHII", arsc, 0)
        assert rt_type == 0x0002 and rt_sz == len(arsc)
        assert "植物大战僵尸杂交版".encode("utf-16le") not in arsc
        assert "PvZ Hybrid 0.34 RU".encode("utf-16le") in arsc
        print("resources.arsc verified: app label updated to 'PvZ Hybrid 0.34 RU'")

        # 4. Verify 100% parity across all 2151 modified + 1403 added PC RU entries!
        pc_orig = read_pck_entries(PC_ORIG_PCK)
        pc_ru = read_pck_entries(PC_RU_PCK)
        modified_keys = [k for k, v in pc_ru.items() if k in pc_orig and (v[2] != pc_orig[k][2] or v[1] != pc_orig[k][1])]
        added_keys = [k for k in pc_ru if k not in pc_orig and not k.startswith("res://")]

        ctex_checked = 0
        exact_checked = 0
        with open(PC_RU_PCK, "rb") as fpck:
            for k in modified_keys + added_keys:
                zp = "assets/" + k
                assert zp in infos, f"Missing asset in APK: {zp}"
                apk_b = z.read(zp)
                if k.endswith(".ctex"):
                    assert apk_b[:4] == b"GST2" and apk_b[56:60] == b"RIFF", f"Bad CTEX header: {k}"
                    assert struct.unpack_from("<I", apk_b, 36)[0] == 2
                    if k in modified_keys:
                        orig_b = zorig.read(zp)
                        assert apk_b[8:16] == orig_b[8:16], f"Dim mismatch on {k}"
                    ctex_checked += 1
                else:
                    o, s, _, _ = pc_ru[k]
                    fpck.seek(o)
                    assert apk_b == fpck.read(s), f"Byte mismatch on {k}"
                    exact_checked += 1

        print(f"PC-RU -> APK parity verified: exact={exact_checked} files, ctex_webp={ctex_checked} textures")

        bcast = z.read("assets/Core/BroadCastManager/BroadCastManager.tscn").decode("utf-8")
        assert "autowrap_mode = 3" in bcast
        mopt = z.read("assets/Prefab/GUI/DialogBox/MenuDialog/DialogMainMenuOption/DialogMainMenuOption.tscn").decode("utf-8")
        assert "ShovelBottomRightCheckBox" in mopt and "Лопата справа внизу" in mopt
        assert "assets/override.cfg" in infos
        assert "assets/Asset/Font/Russian.ttf" in infos
        assert "assets/.godot/imported/Russian.ttf-ad3f1d927140c66360f82183d4510212.fontdata" in infos

        import base64
        dll_b = z.read("assets/.godot/mono/publish/arm64/PlantsVsZombies.dll")
        assert b"LoadFullGameplayResourcesFastAsync>d__23" not in dll_b, "Stale d__23 state machine still in APK!"
        assert b"FastLoadRunner" in dll_b, "Missing FastLoadRunner in APK!"
        man_txt = z.read("assets/.godot/mono/publish/arm64/.dotnet-publish-manifest").decode("utf-8")
        dll_b64 = base64.b64encode(hashlib.sha512(dll_b).digest()).decode("ascii")
        assert f"PlantsVsZombies.dll\t{dll_b64}" in man_txt, ".dotnet-publish-manifest SHA-512 mismatch!"
        print("Publish manifest SHA-512 and non-async FastLoadRunner verified cleanly!")

    # 5. Cryptographic v2 + v3 verification
    vres = apk_signer.verify_apk_v2_v3(RU_APK)
    print("APK v2/v3 cryptographic verification:", vres)


if __name__ == "__main__":
    main()
