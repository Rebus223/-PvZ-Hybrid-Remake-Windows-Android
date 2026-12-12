import base64
import hashlib
import os
import struct
import zipfile
from datetime import datetime, timedelta, timezone

from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import padding, rsa, ec
from cryptography.hazmat.primitives.serialization import pkcs7
from cryptography.x509.oid import NameOID


CHUNK_SIZE = 1024 * 1024  # 1 MB
APK_SIG_BLOCK_MAGIC = b"APK Sig Block 42"
APK_V2_ID = 0x7109871A
APK_V3_ID = 0xF05368C0
VERITY_PAD_ID = 0x42726577
SIG_RSA_PKCS1_V15_SHA256 = 0x0103
SIG_ECDSA_SHA256 = 0x0201


def _lp(data: bytes) -> bytes:
    return struct.pack("<I", len(data)) + data


def _read_lp(buf: bytes, pos: int):
    ln = struct.unpack_from("<I", buf, pos)[0]
    pos += 4
    return buf[pos : pos + ln], pos + ln


def _parse_seq(buf: bytes):
    items = []
    pos = 0
    while pos < len(buf):
        item, pos = _read_lp(buf, pos)
        items.append(item)
    return items


def compute_apk_content_digest_sha256(apk_bytes: bytes, sec1_end: int, cd_off: int, eocd_off: int, sig_block_off: int) -> bytes:
    # Patch EOCD CD offset in memory copy to point to sig_block_off per APK v2/v3 spec
    eocd = bytearray(apk_bytes[eocd_off:])
    struct.pack_into("<I", eocd, 16, sig_block_off)

    sections = [
        memoryview(apk_bytes)[:sec1_end],
        memoryview(apk_bytes)[cd_off:eocd_off],
        memoryview(eocd),
    ]
    chunk_digests = []
    for sec in sections:
        off = 0
        n = len(sec)
        while off < n:
            chunk = sec[off : min(off + CHUNK_SIZE, n)]
            h = hashlib.sha256()
            h.update(b"\xa5")
            h.update(struct.pack("<I", len(chunk)))
            h.update(chunk)
            chunk_digests.append(h.digest())
            off += len(chunk)

    top = hashlib.sha256()
    top.update(b"\x5a")
    top.update(struct.pack("<I", len(chunk_digests)))
    for d in chunk_digests:
        top.update(d)
    return top.digest()


def verify_apk_v2_v3(apk_path: str):
    with open(apk_path, "rb") as f:
        raw = f.read()
    eocd_off = raw.rfind(b"PK\x05\x06")
    assert eocd_off > 0, "EOCD not found"
    cd_size, cd_off = struct.unpack_from("<II", raw, eocd_off + 12)
    assert raw[cd_off - 16 : cd_off] == APK_SIG_BLOCK_MAGIC, "Missing APK Sig Block 42"
    blk_sz = struct.unpack_from("<Q", raw, cd_off - 24)[0]
    blk_start = cd_off - blk_sz - 8
    assert struct.unpack_from("<Q", raw, blk_start)[0] == blk_sz, "Sig Block size mismatch"

    expected_sha256 = compute_apk_content_digest_sha256(raw, blk_start, cd_off, eocd_off, blk_start)

    pos = blk_start + 8
    results = {}
    while pos < cd_off - 24:
        pair_len = struct.unpack_from("<Q", raw, pos)[0]
        pos += 8
        pair_id = struct.unpack_from("<I", raw, pos)[0]
        val = raw[pos + 4 : pos + pair_len]
        pos += pair_len
        if pair_id in (APK_V2_ID, APK_V3_ID):
            signers = _parse_seq(_read_lp(val, 0)[0])
            for s_bytes in signers:
                sp = 0
                signed_data, sp = _read_lp(s_bytes, sp)
                if pair_id == APK_V3_ID:
                    min_sdk, max_sdk = struct.unpack_from("<II", s_bytes, sp)
                    sp += 8
                sigs_raw, sp = _read_lp(s_bytes, sp)
                pub_der, sp = _read_lp(s_bytes, sp)

                # Verify digests inside signed_data
                sdp = 0
                digs_raw, sdp = _read_lp(signed_data, sdp)
                certs_raw, sdp = _read_lp(signed_data, sdp)
                dig_items = _parse_seq(digs_raw)
                digest_ok = False
                for di in dig_items:
                    alg_id = struct.unpack_from("<I", di, 0)[0]
                    dig, _ = _read_lp(di, 4)
                    if dig == expected_sha256:
                        digest_ok = True

                # Verify cryptographic signature over signed_data
                pub = serialization.load_der_public_key(pub_der)
                cert_der = _parse_seq(certs_raw)[0]
                cert = x509.load_der_x509_certificate(cert_der)
                assert cert.public_key().public_bytes(
                    serialization.Encoding.DER,
                    serialization.PublicFormat.SubjectPublicKeyInfo,
                ) == pub_der, "Cert public key != SPKI"

                sig_ok = False
                for si in _parse_seq(sigs_raw):
                    salg = struct.unpack_from("<I", si, 0)[0]
                    sval, _ = _read_lp(si, 4)
                    if salg == SIG_RSA_PKCS1_V15_SHA256:
                        pub.verify(sval, signed_data, padding.PKCS1v15(), hashes.SHA256())
                        sig_ok = True
                    elif salg == SIG_ECDSA_SHA256:
                        pub.verify(sval, signed_data, ec.ECDSA(hashes.SHA256()))
                        sig_ok = True

                results[f"0x{pair_id:08x}"] = (digest_ok and sig_ok, str(cert.subject))
    assert APK_V2_ID in [int(k, 16) for k in results], "No v2 signature!"
    for k, (ok, subj) in results.items():
        assert ok, f"Signature {k} failed verification!"
    return results


def ensure_signing_key(pem_dir: str):
    key_path = os.path.join(pem_dir, "ru_release_key.pem")
    cert_path = os.path.join(pem_dir, "ru_release_cert.pem")
    if os.path.exists(key_path) and os.path.exists(cert_path):
        priv = serialization.load_pem_private_key(open(key_path, "rb").read(), password=None)
        cert = x509.load_pem_x509_certificate(open(cert_path, "rb").read())
        return priv, cert

    priv = rsa.generate_private_key(public_exponent=65537, key_size=2048)
    name = x509.Name([
        x509.NameAttribute(NameOID.COMMON_NAME, "PvZ Hybrid Remake 0.34 RU"),
        x509.NameAttribute(NameOID.ORGANIZATION_NAME, "ModsForPvZ RU"),
    ])
    now = datetime.now(timezone.utc)
    cert = (
        x509.CertificateBuilder()
        .subject_name(name)
        .issuer_name(name)
        .public_key(priv.public_key())
        .serial_number(x509.random_serial_number())
        .not_valid_before(now - timedelta(days=1))
        .not_valid_after(now + timedelta(days=365 * 25))
        .sign(priv, hashes.SHA256())
    )
    open(key_path, "wb").write(
        priv.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8, serialization.NoEncryption())
    )
    open(cert_path, "wb").write(cert.public_bytes(serialization.Encoding.PEM))
    return priv, cert


def build_v1_signatures(entries_for_v1, priv, cert):
    # entries_for_v1: list of (filename, raw_bytes) excluding META-INF/*
    manifest_lines = ["Manifest-Version: 1.0", "Created-By: PvZ Hybrid RU Packager", ""]
    sf_entries = []
    for fname, data in sorted(entries_for_v1, key=lambda x: x[0]):
        d = base64.b64encode(hashlib.sha256(data).digest()).decode("ascii")
        sec = f"Name: {fname}\r\nSHA-256-Digest: {d}\r\n\r\n"
        manifest_lines.append(f"Name: {fname}")
        manifest_lines.append(f"SHA-256-Digest: {d}")
        manifest_lines.append("")
        sf_digest = base64.b64encode(hashlib.sha256(sec.encode("utf-8")).digest()).decode("ascii")
        sf_entries.append((fname, sf_digest))

    manifest_bytes = "\r\n".join(manifest_lines).encode("utf-8")
    m_digest = base64.b64encode(hashlib.sha256(manifest_bytes).digest()).decode("ascii")
    sf_lines = [
        "Signature-Version: 1.0",
        "Created-By: PvZ Hybrid RU Packager",
        f"SHA-256-Digest-Manifest: {m_digest}",
        "X-Android-APK-Signed: 2, 3",
        "",
    ]
    for fname, sd in sf_entries:
        sf_lines.append(f"Name: {fname}")
        sf_lines.append(f"SHA-256-Digest: {sd}")
        sf_lines.append("")
    sf_bytes = "\r\n".join(sf_lines).encode("utf-8")

    rsa_sig_der = (
        pkcs7.PKCS7SignatureBuilder()
        .set_data(sf_bytes)
        .add_signer(cert, priv, hashes.SHA256())
        .sign(serialization.Encoding.DER, [pkcs7.PKCS7Options.DetachedSignature, pkcs7.PKCS7Options.NoCapabilities])
    )
    return {
        "META-INF/MANIFEST.MF": manifest_bytes,
        "META-INF/ANDROIDD.SF": sf_bytes,
        "META-INF/ANDROIDD.RSA": rsa_sig_der,
    }


def sign_apk_v2_v3(unsigned_zip_path: str, signed_apk_path: str, priv, cert):
    with open(unsigned_zip_path, "rb") as f:
        raw = f.read()
    eocd_off = raw.rfind(b"PK\x05\x06")
    cd_size, cd_off = struct.unpack_from("<II", raw, eocd_off + 12)
    assert cd_off <= eocd_off

    # First compute exact APK Signing Block length so we know final cd_off (= sig_block_start + total_blk_bytes)
    cert_der = cert.public_bytes(serialization.Encoding.DER)
    pub_der = priv.public_key().public_bytes(serialization.Encoding.DER, serialization.PublicFormat.SubjectPublicKeyInfo)

    def make_block(content_digest: bytes, pad_to_4096_end: int = 0) -> bytes:
        digs_seq = _lp(struct.pack("<I", SIG_RSA_PKCS1_V15_SHA256) + _lp(content_digest))
        certs_seq = _lp(cert_der)
        attrs_seq = b""

        # v2 signer
        v2_sd = _lp(digs_seq) + _lp(certs_seq) + _lp(attrs_seq)
        v2_sig = priv.sign(v2_sd, padding.PKCS1v15(), hashes.SHA256())
        v2_sigs_seq = _lp(_lp(struct.pack("<I", SIG_RSA_PKCS1_V15_SHA256) + _lp(v2_sig)))
        v2_signer = _lp(v2_sd) + v2_sigs_seq + _lp(pub_der)
        v2_val = _lp(_lp(v2_signer))

        # v3 signer (minSdk=24, maxSdk=0x7fffffff)
        v3_sd = _lp(digs_seq) + _lp(certs_seq) + struct.pack("<II", 24, 0x7FFFFFFF) + _lp(attrs_seq)
        v3_sig = priv.sign(v3_sd, padding.PKCS1v15(), hashes.SHA256())
        v3_sigs_seq = _lp(_lp(struct.pack("<I", SIG_RSA_PKCS1_V15_SHA256) + _lp(v3_sig)))
        v3_signer = _lp(v3_sd) + struct.pack("<II", 24, 0x7FFFFFFF) + v3_sigs_seq + _lp(pub_der)
        v3_val = _lp(_lp(v3_signer))

        pairs = (
            struct.pack("<QI", 4 + len(v2_val), APK_V2_ID) + v2_val +
            struct.pack("<QI", 4 + len(v3_val), APK_V3_ID) + v3_val
        )
        # Pad block so total APK Sig Block size makes cd_off 4096-aligned (per apksigner!)
        min_total = 8 + len(pairs) + 8 + 16
        rem = (cd_off + min_total) % 4096
        if rem != 0:
            need = 4096 - rem
            if need < 12:
                need += 4096
            pad_val_len = need - 12  # 8B pair_len + 4B pair_id + pad_val
            pairs += struct.pack("<QI", 4 + pad_val_len, VERITY_PAD_ID) + (b"\x00" * pad_val_len)

        sz_field = len(pairs) + 8 + 16
        return struct.pack("<Q", sz_field) + pairs + struct.pack("<Q", sz_field) + APK_SIG_BLOCK_MAGIC

    # Note: content digest uses sig_block_off = cd_off (before block insertion!), matching section 4!
    digest = compute_apk_content_digest_sha256(raw, cd_off, cd_off, eocd_off, cd_off)
    sig_block = make_block(digest)
    new_cd_off = cd_off + len(sig_block)

    new_eocd = bytearray(raw[eocd_off:])
    struct.pack_into("<I", new_eocd, 16, new_cd_off)

    with open(signed_apk_path, "wb") as fout:
        fout.write(raw[:cd_off])
        fout.write(sig_block)
        fout.write(raw[cd_off:eocd_off])
        fout.write(new_eocd)


if __name__ == "__main__":
    orig = r"C:\Users\Администратор\Desktop\Новая папка (2)\PvZHybridRemake_Android_0.34_@ModsForPvZ.APK"
    print("Verifying original 0.34.APK v2/v3 signatures...")
    res = verify_apk_v2_v3(orig)
    for k, v in res.items():
        print(" ", k, v)
