"""生成 Sec-MS-GEC v2 参考向量，用于校验 C# 移植是否逐字节一致。"""
import pathlib

ref = pathlib.Path(__file__).parent / "edge-tts-ref"
src = (ref / "drm.py").read_text(encoding="utf-8")
src = src.replace(
    "from .constants import TRUSTED_CLIENT_TOKEN",
    'TRUSTED_CLIENT_TOKEN = "6A5AA1D4EAFF4E9FB37E23D68491D6F4"',
)
src = src.replace(
    "from .exceptions import SkewAdjustmentError",
    "class SkewAdjustmentError(Exception): pass",
)
src = src.replace("import aiohttp", "class _Aiohttp:\n    ClientResponseError = Exception\naiohttp = _Aiohttp()")
ns: dict = {}
exec(compile(src, "drm.py", "exec"), ns)

WIN_EPOCH = 11644473600
S_TO_NS = 1e9

print("unix_ts | ticks_str_to_hash_prefix | sha256 | cs64 | token")
for ts in [0.0, 1761354900.0, 1792889999.0, 1792890000.0, 1761354901.5, 1793000000.25]:
    ticks = float(ts) + WIN_EPOCH
    ticks -= ticks % 300
    ticks *= S_TO_NS / 100
    data = f"{ticks:.0f}{ns['TRUSTED_CLIENT_TOKEN']}".encode("ascii")
    digest = ns["_sha256_digest"](data)
    cs64 = ns["_cs64_digest"](data, digest)
    cs64_hex = __import__("struct").pack("<II", *cs64).hex().upper()
    token = ns["generate_sec_ms_gec_v2"](ts)
    print(f"{ts} | {data[:12].decode()}...len={len(data)} | {digest.hex().upper()} | {cs64_hex} | {token}")
    assert token == f"{cs64_hex}-{digest.hex().upper()}", "token mismatch with components!"
print("OK")
