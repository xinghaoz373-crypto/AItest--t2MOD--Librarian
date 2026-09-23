# -*- coding: utf-8 -*-
"""
把卡面/图标源图打包成 .ctex（Godot StreamTexture2D 编译纹理）+ T2Mod.pck。

源图统一放 assets/ 下（PNG，竖版 335×410）：
  - 卡面：脚本做「等比居中裁剪」成横版 500×380（= 游戏卡面窗口 250×190 的 2 倍）
  - 图标：遗物/能力图标，原样尺寸打包

JOBS 列表：(源图前缀, 输出前缀, 模式)
  模式 "card"：等比居中裁剪到 500×380
  模式 "icon"：原样（遗物/能力图标）

为什么 .ctex：游戏 Godot 构建剥离了 raw 图片加载器，`res://xxx.png` 会 "No loader found"，
`.ctex` 是核心内置编译纹理格式，必然可加载。

用法（Windows Python 带 Pillow）：py tools/build_ctex_pck.py
"""
import struct, hashlib, io, os

from PIL import Image

PROJ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = os.path.join(PROJ, "assets")
PCK_PATH = os.path.join(PROJ, "T2Mod.pck")

CARD_SIZE = (500, 380)  # 横版卡面（游戏 250×190 的 2 倍）

# (源图前缀, 输出前缀, 模式)
JOBS = [
    ("continuous_slash", "continuous_slash",      "icon"),  # 连续切割遗物图标（竖版原样）
    ("continuous_slash", "continuous_slash_card", "card"),  # 连续切割卡面
    ("ominous_force",    "ominous_force_power",   "icon"),  # 不祥之力能力图标（竖版原样）
    ("ominous_force",    "ominous_force_card",    "card"),  # 不祥之力卡面
    ("clone_copy",       "clone_copy_card",       "card"),  # 克隆复制卡面
    ("calm_mind",        "calm_mind_card",        "card"),  # 平心静气卡面
]


def cover_crop(img: Image.Image, tw: int, th: int) -> Image.Image:
    """等比放大填满 (tw, th) 后居中裁剪，不变形。"""
    w, h = img.size
    tr = tw / th
    sr = w / h
    if sr > tr:  # 源更宽 → 裁左右
        nw = int(round(h * tr))
        x0 = (w - nw) // 2
        img = img.crop((x0, 0, x0 + nw, h))
    else:        # 源更高 → 裁上下
        nh = int(round(w / tr))
        y0 = (h - nh) // 2
        img = img.crop((0, y0, w, y0 + nh))
    return img.resize((tw, th), Image.LANCZOS)


def build_ctex(img: Image.Image) -> bytes:
    img = img.convert("RGBA")
    w, h = img.size
    buf = io.BytesIO()
    img.save(buf, format="WEBP", lossless=True, method=6)  # VP8L，含 alpha
    webp = buf.getvalue()

    header = b"GST2"
    header += struct.pack("<I", 1)            # data_format = WebP 无损
    header += struct.pack("<I", w)            # width
    header += struct.pack("<I", h)            # height
    header += struct.pack("<I", 0x0D000000)   # flags (00 00 00 0d)
    header += struct.pack("<I", 0xFFFFFFFF)   # reserved
    header += struct.pack("<I", 0)
    header += struct.pack("<I", 0)
    header += struct.pack("<I", 0)
    header += struct.pack("<I", 2)            # (02 00 00 00)
    header += struct.pack("<H", w)            # mip0 width
    header += struct.pack("<H", h)            # mip0 height
    header += struct.pack("<I", 0)
    header += struct.pack("<I", 5)            # format RGBA8
    header += struct.pack("<I", len(webp))    # size
    assert len(header) == 56, len(header)
    return header + webp


def pack_path(p: str) -> bytes:
    raw = p.encode("utf-8") + b"\x00"
    while len(raw) % 4 != 0:
        raw += b"\x00"
    return raw


def build_pck(files: list[tuple[str, bytes]]) -> bytes:
    file_base = 112  # Godot 4.5: 40 字节头 + 72 字节零填充

    data_blob = b""
    offsets = []
    for path, content in files:
        offsets.append(len(data_blob))
        data_blob += content

    dir_entries = b""
    for (path, content), off in zip(files, offsets):
        pbytes = pack_path(path)
        dir_entries += struct.pack("<I", len(pbytes))
        dir_entries += pbytes
        dir_entries += struct.pack("<Q", off)
        dir_entries += struct.pack("<Q", len(content))
        dir_entries += hashlib.md5(content).digest()
        dir_entries += struct.pack("<I", 0)  # flags

    dir_offset = file_base + len(data_blob)

    header = b"GDPC"
    header += struct.pack("<I", 3)            # pack_version
    header += struct.pack("<I", 4)            # ver major
    header += struct.pack("<I", 5)            # ver minor
    header += struct.pack("<I", 1)            # ver patch
    header += struct.pack("<I", 2)            # pack_flags
    header += struct.pack("<Q", file_base)
    header += struct.pack("<Q", dir_offset)
    assert len(header) == 40, len(header)

    pck = header + (b"\x00" * (file_base - len(header))) + data_blob
    pck += struct.pack("<I", len(files))
    pck += dir_entries
    return pck


def main():
    files = []
    for src_name, out_name, mode in JOBS:
        src_path = os.path.join(ASSETS, src_name + ".png")
        img = Image.open(src_path).convert("RGBA")
        if mode == "card":
            img = cover_crop(img, *CARD_SIZE)

        out_png = os.path.join(ASSETS, out_name + ".png")
        out_ctex = os.path.join(ASSETS, out_name + ".ctex")
        img.save(out_png)
        ctex = build_ctex(img)
        with open(out_ctex, "wb") as f:
            f.write(ctex)
        with open(out_png, "rb") as f:
            png = f.read()

        files.append((f"mod/{out_name}.png", png))
        files.append((f"mod/{out_name}.ctex", ctex))
        print(f"{mode:4s} {out_name}: {img.size[0]}x{img.size[1]}  png {len(png)}B  ctex {len(ctex)}B")

    pck = build_pck(files)
    with open(PCK_PATH, "wb") as f:
        f.write(pck)
    print(f"pck: {len(pck)} bytes, {len(files)} files -> {os.path.relpath(PCK_PATH, PROJ)}")


if __name__ == "__main__":
    main()
