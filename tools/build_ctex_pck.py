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

# ── 图书馆书页卡面（412 张）────────────────────────────────────────────
# 源图是抓取数据（424 张 PNG），放在**项目外面**的本地目录，不进版本库；
# 生成物也单独放 assets/lor/ 便于整体忽略（合计约 42MB，不适合进 git）。
LOR_DIR = "C:/Users/Administrator/Desktop/战斗书页图片/友方书页"
LOR_CSV = LOR_DIR + "/_索引.csv"
LOR_OUT = os.path.join(ASSETS, "lor")


def lor_jobs():
    """从抓取数据生成卡面任务：`(<绝对源路径>, page_<ID>_card, "card_raw")`。

    只包含**真正会生成卡**的行 —— 规则与 `tools/gen_cards.py` 保持一致：
      * `骰子与效果` 里能解析出骰子（无骰子的 12 张装备/被动页不生成卡，也就不需要卡面）；
      * ID 是纯数字且图片文件存在。

    ⚠️ 手写的那 17 张虽然不由生成器产出，但**仍然需要卡面**，所以这里不套用 SKIP_IDS。
    """
    import csv
    import re

    dice = re.compile(r"(斩击|打击|突刺|招架|闪避|反击)\s*[0-9]")
    jobs = []
    if not os.path.exists(LOR_CSV):
        print(f"!! 找不到图书馆数据 {LOR_CSV}，跳过 412 张卡面")
        return jobs

    with open(LOR_CSV, encoding="utf-8-sig") as f:
        for row in csv.DictReader(f):
            page_id = (row.get("ID") or "").strip()
            file_name = (row.get("文件名") or "").strip()
            if not page_id.isdigit() or not file_name:
                continue
            if not dice.search(row.get("骰子与效果") or ""):
                continue
            src = os.path.join(LOR_DIR, file_name)
            if not os.path.exists(src):
                print(f"!! 缺图，跳过: {file_name}")
                continue
            jobs.append((src, f"page_{page_id}_card", "card_raw"))
    return jobs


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
    bulk = 0
    bulk_bytes = 0

    for src_name, out_name, mode in JOBS + lor_jobs():
        # 图书馆那批任务给的是**绝对路径**（源图不在 assets/ 下，也不进版本库）
        src_path = src_name if os.path.isabs(src_name) else os.path.join(ASSETS, src_name + ".png")
        img = Image.open(src_path).convert("RGBA")

        if mode == "card":
            img = cover_crop(img, *CARD_SIZE)
        # mode "card_raw"：原样不缩放。图书馆源图 410×310，而游戏卡面窗口只有 250×190，
        # 已经够 1.6 倍；放大到 500×380 只会让 ctex 从 125KB 涨到 175KB，又大又糊。

        is_bulk = (mode == "card_raw")
        out_dir = LOR_OUT if is_bulk else ASSETS
        os.makedirs(out_dir, exist_ok=True)

        ctex = build_ctex(img)
        with open(os.path.join(out_dir, out_name + ".ctex"), "wb") as f:
            f.write(ctex)
        files.append((f"mod/{out_name}.ctex", ctex))

        if is_bulk:
            bulk += 1
            bulk_bytes += len(ctex)
            continue

        # 非批量任务保持旧行为：同时写一份源 png 并打进包。
        # （⚠️ 那份 png 游戏其实加载不了，见模块头的说明；批量任务就不写它了，纯浪费体积。）
        out_png = os.path.join(ASSETS, out_name + ".png")
        img.save(out_png)
        with open(out_png, "rb") as f:
            png = f.read()
        files.append((f"mod/{out_name}.png", png))
        print(f"{mode:4s} {out_name}: {img.size[0]}x{img.size[1]}  png {len(png)}B  ctex {len(ctex)}B")

    if bulk:
        print(f"card_raw 批量卡面: {bulk} 张, 合计 {bulk_bytes / 1048576:.1f} MB")

    pck = build_pck(files)
    with open(PCK_PATH, "wb") as f:
        f.write(pck)
    print(f"pck: {len(pck)} bytes ({len(pck) / 1048576:.1f} MB), {len(files)} files "
          f"-> {os.path.relpath(PCK_PATH, PROJ)}")


if __name__ == "__main__":
    main()
