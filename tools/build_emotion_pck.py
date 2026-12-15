"""Build the independent emotion pack from the existing project's local, compiled textures."""
from pathlib import Path
import hashlib
import struct
from build_ctex_pck import build_pck

ROOT = Path(__file__).resolve().parents[1]


def textures(pack):
    if pack[:4] != b"GDPC" or struct.unpack_from("<I", pack, 4)[0] != 3:
        raise ValueError("需要本项目生成的 Godot 4.5 PCK")
    base, cursor = struct.unpack_from("<QQ", pack, 24)
    count, = struct.unpack_from("<I", pack, cursor)
    cursor += 4
    for _ in range(count):
        n, = struct.unpack_from("<I", pack, cursor)
        cursor += 4
        name = pack[cursor:cursor+n].rstrip(b"\0").decode()
        cursor += n
        offset, length, digest, flags = struct.unpack_from("<QQ16sI", pack, cursor)
        cursor += 36
        if not name.endswith(".ctex") or not name.startswith((
            "mod/library_", "mod/eff_", "mod/abno_", "mod/ego_", "mod/relic_directive.",
            "mod/page_607008_", "mod/card_generic_", "mod/aegis_", "mod/ominous_force_power.",
            "mod/page_602020_", "mod/page_602021_", "mod/page_602022_", "mod/page_701021_",
            "mod/page_701022_", "mod/page_704102_", "mod/page_704106_"
        )):
            continue
        data = pack[base+offset:base+offset+length]
        if flags or hashlib.md5(data).digest() != digest:
            raise ValueError(f"纹理校验失败 {name}")
        yield name, data


if __name__ == "__main__":
    files = list(textures((ROOT/"T2Mod.pck").read_bytes()))
    if len([p for p, _ in files if p.startswith("mod/library_")]) != 257:
        raise ValueError("楼层书页资源不全")
    pack = build_pck(files)
    (ROOT/"RuinaEmotion"/"RuinaEmotion.pck").write_bytes(pack)
    print(f"RuinaEmotion.pck · {len(files)} textures · {len(pack):,} bytes")
