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
    # 角色 UI 图标（源图在 assets/，由 tools/build_char_icons.py 从「食指苦行者」姿态图派生）
    ("char_select_librarian",         "char_select_librarian",         "icon"),
    ("char_select_librarian_locked",  "char_select_librarian_locked",  "icon"),
    ("char_icon_librarian",           "char_icon_librarian",           "icon"),
    ("char_icon_librarian_outline",   "char_icon_librarian_outline",   "icon"),
]

# ── 素材根目录 ────────────────────────────────────────────────────────
# ⚠️ 2026-09-26：素材曾经散在桌面根目录（`Desktop/战斗书页图片/`、`Desktop/食指苦行者SD/`），
#    后来被整体收进「请阅读00---t2MOD开发/」。下面统一从一个根派生，
#    **下次再搬素材只需要改 MATERIALS 这一行**，别再写死一堆绝对路径。
#    换机器时用环境变量 T2MOD_DESKTOP 覆盖（默认是作者本机的桌面）：
#      set T2MOD_DESKTOP=D:\somewhere     （cmd）
#      $env:T2MOD_DESKTOP="D:\somewhere"  （PowerShell）
DESKTOP = os.environ.get("T2MOD_DESKTOP", "C:/Users/Administrator/Desktop")
MATERIALS = DESKTOP + "/请阅读00---t2MOD开发"

# ── 图书馆书页卡面（412 张）────────────────────────────────────────────
# 源图是抓取数据（426 张 PNG），放在**项目外面**的本地目录，不进版本库；
# 生成物也单独放 assets/lor/ 便于整体忽略（合计约 42MB，不适合进 git）。
LOR_DIR = MATERIALS + "/战斗书页图片/友方书页"
LOR_CSV = LOR_DIR + "/_索引.csv"
LOR_OUT = os.path.join(ASSETS, "lor")

# ── 效果图标 / 通用卡面（Source: Library of Ruina 抓取数据）─────────────────
# 这些是**精挑细选**的少量素材（10 个状态图标 + 3 张通用页），体积小，
# 所以生成物照旧放 assets/ 并**进版本库**（与上面 412 张批量卡面区别对待）。
# 图标多为 128×128 正方形，正是能力图标要的尺寸，所以用 "icon" 模式**原样打包不缩放**。
EFF_DIR = MATERIALS + "/战斗书页图片/效果图标"
PAGE_DIR = MATERIALS + "/战斗书页图片/友方书页"
SD_DIR = MATERIALS + "/食指苦行者SD"     # 食指苦行者姿态图（+ Spine 骨架见 spine/）

# ── Spine 骨架（食指苦行者 SD）──────────────────────────────────────────
# 由 SD_DIR/spine/tools/gen_spine.py 生成。三份文件进包：
#   index_ascetic.ctex        图集页（游戏只认 .ctex，raw png 加载器被剥了）
#   animations/index_ascetic.spine-json   骨架。**扩展名必须是 .spine-json**
#       —— spine-godot 的 SpineSkeletonFileResourceFormatLoader 只认
#       .skel/.spskel/.json/.spjson/.spine-json，而 .spskel 要的是 Spine 二进制，
#       我们是从 JSON 生成的，所以走 .spine-json 这条（社区也确认过这个改名技巧）。
#   animations/index_ascetic.atlas        图集文本。用 .game.atlas 那份 ——
#       它的页名被改成了 index_ascetic.ctex（spine-godot 按页名在同目录找纹理）。
#       普通那份页名是 .png，留给 spine/tools 的预览页用，别混。
SPINE_DIR = SD_DIR + "/spine"
SPINE_NAME = "index_ascetic"


def spine_files() -> list[tuple[str, bytes]]:
    """把 Spine 三件套读出来准备进包。缺文件就**响亮报错**，不静默跳过。

    ⚠️ 图集页 **必须和 .atlas 放在同一个目录**（这里是 mod/animations/）：
    spine-godot 的 `GodotSpineTextureLoader::load` 是按「atlas 的所在目录 + 页名」
    去找纹理的。放错目录不会报错退出，而是打印
    `Can't load texture: "res:///…"` 然后拿到空纹理 —— **渲染时直接段错误闪退**。
    （实测踩过：2026-09-26，图集页原本放在 mod/ 根目录。）
    """
    jobs = [("mod/animations/%s.ctex" % SPINE_NAME, "%s.png" % SPINE_NAME, "图集页"),
            ("mod/animations/%s.spine-json" % SPINE_NAME,
             "%s.json" % SPINE_NAME, "骨架"),
            ("mod/animations/%s.atlas" % SPINE_NAME,
             "%s.game.atlas" % SPINE_NAME, "图集文本")]
    out = []
    for in_pck, src_name, label in jobs:
        src = os.path.join(SPINE_DIR, src_name)
        if not os.path.exists(src):
            raise SystemExit(f"缺 Spine 资源（{label}）：{src}\n"
                             f"  先跑 py \"{SPINE_DIR}/tools/gen_spine.py\"")
        if in_pck.endswith(".ctex"):
            with Image.open(src) as im:
                blob = build_ctex(im.convert("RGBA"))
        else:
            with open(src, "rb") as f:
                blob = f.read()
        out.append((in_pck, blob))
        print(f"spine {label}: {in_pck}  {len(blob)}B")
    return out

ICON_JOBS = [
    # (源文件名（绝对路径）, 输出前缀, 模式)
    (f"{SD_DIR}/指令目标.png",      "eff_target",           "icon"),  # 指令目标（能力）—— 用户提供的更合适版本
    (f"{EFF_DIR}/剑刃解放.png",     "eff_blade_liberation", "icon"),  # 剑刃解放（能力）
    # 指令加护的能力图标用用户专配的 webp（128×128，**自带透明通道**，所以不用抠底）
    (f"{SD_DIR}/指令加护.webp",     "eff_aegis",            "icon"),
    (f"{EFF_DIR}/易损.png",         "eff_fragile",          "icon"),  # 易损（能力）
    (f"{EFF_DIR}/束缚.png",         "eff_bind",             "icon"),  # 束缚（能力）
    (f"{EFF_DIR}/力量.png",         "eff_strength",         "icon"),  # 力量流失 / 临时力量（能力）
    (f"{EFF_DIR}/忍耐.png",         "eff_endurance",        "icon"),  # 临时敏捷（能力）
    (f"{EFF_DIR}/解禁中…….png",     "eff_locked",           "icon"),  # 未解禁（提示状态）
    # 生成卡用的图书馆机制（2026-09-26 加，见 Powers/LorPowers.cs）
    (f"{EFF_DIR}/流血.png",         "eff_bleed",            "icon"),  # 流血
    (f"{EFF_DIR}/烧伤.png",         "eff_burn",             "icon"),  # 烧伤
    (f"{EFF_DIR}/充能.png",         "eff_charge",           "icon"),  # 充能（纯计数）
    (f"{EFF_DIR}/混乱.png",         "eff_stagger",          "icon"),  # 混乱
    (f"{EFF_DIR}/烟气.png",         "eff_smoke",            "icon"),  # 烟气
    (f"{EFF_DIR}/震颤.png",         "eff_tremor",           "icon"),  # 震颤（纯计数）
    (f"{EFF_DIR}/守护.png",         "eff_guard",            "icon"),  # 守护（受到伤害 -N）
    (f"{EFF_DIR}/妖灵.png",         "eff_spirit",           "icon"),  # 妖灵（流血+烧伤合一）
    (f"{EFF_DIR}/腐蚀.png",         "eff_corrosion",        "icon"),  # 腐蚀（受伤时额外掉血+混乱）
    (f"{EFF_DIR}/指令遗物.png",     "relic_directive",      "icon_alpha"),  # 遗物「指令」（用户提供的食指徽记：食指手势＋蓝花＋月牙）
    # 没有专属插画的卡（司书/指示威的基础牌与几张手写牌）→ 用图书馆的通用低阶页
    # ⚠️ **按文件名对应，不要对调**（2026-09-26 用户实机指出：对调后攻击/防御图是反的）。
    #   轻微攻击.png = 单人突刺 → 攻击牌
    #   轻微招架.png = 双刃交击迸火星 → 防御牌
    # 历史：这里曾写成对调，并附了一条"用户指定按视觉选、与文件名相反"的注释 ——
    # 那条注释是错的（且带着它会让后来的人再翻回去一次），已删除。
    (f"{PAGE_DIR}/轻微攻击.png",    "card_generic_attack",  "card_native"),
    (f"{PAGE_DIR}/轻微招架.png",    "card_generic_defend",  "card_native"),
    # 卡面用 card_fit：徽记近正方形（720×706），cover_crop 会切掉约 22% 高度
    # （把顶部的花或底部的月牙切没），改成就地缩进去、两侧补透明。
    (f"{EFF_DIR}/指令遗物.png",     "aegis_card",           "card_fit_alpha"),
    # 卦象页（乾/坤）—— 它们是「无骰子」的装备页，不在 lor_jobs() 的范围内（那里会跳过无骰子行），
    # 但已实现成 CardType.Power 的卡（也是修商店黑屏所必需），所以单独列出来要卡面。
    (f"{PAGE_DIR}/乾.png",         "page_701021_card",     "card_native"),
    (f"{PAGE_DIR}/坤.png",         "page_701022_card",     "card_native"),
]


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


def key_white_background(img: Image.Image, tol: int = 14) -> Image.Image:
    """把**与四边相连的**白色背景抠成透明。

    ⚠️ 必须用「从四边泛洪」而不是「全局替换白色」：徽记**内部**也有白色
    （例如手的填充是白色、只有黑描边），全局替换会把手掏空成只剩轮廓。

    四邻域泛洪，容差 tol（抗 JPEG 噪点/轻微灰白）。
    """
    from collections import deque

    img = img.convert("RGBA")
    w, h = img.size
    px = img.load()
    seen = bytearray(w * h)
    queue = deque()

    def is_bg(x, y):
        r, g, b, a = px[x, y]
        return a > 0 and r >= 255 - tol and g >= 255 - tol and b >= 255 - tol

    for x in range(w):
        for y in (0, h - 1):
            if not seen[y * w + x] and is_bg(x, y):
                seen[y * w + x] = 1
                queue.append((x, y))
    for y in range(h):
        for x in (0, w - 1):
            if not seen[y * w + x] and is_bg(x, y):
                seen[y * w + x] = 1
                queue.append((x, y))

    while queue:
        x, y = queue.popleft()
        px[x, y] = (0, 0, 0, 0)
        for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if 0 <= nx < w and 0 <= ny < h and not seen[ny * w + nx] and is_bg(nx, ny):
                seen[ny * w + nx] = 1
                queue.append((nx, ny))

    return img


def contain(img: Image.Image, tw: int, th: int) -> Image.Image:
    """等比缩放到能**完整放进** (tw, th) 内，居中，四周补透明 —— 不裁剪、不变形。

    用于「方形徽记当卡面」：源图近正方形（如 720×706，比例 1.02），
    而卡面窗口是 25:19（1.316），`cover_crop` 会切掉约 22% 高度（把徽记的
    顶部花或底部月牙切没了）。这里改成整体缩进去、两侧补透明，徽记完整保留。
    """
    w, h = img.size
    scale = min(tw / w, th / h)
    nw, nh = max(1, int(round(w * scale))), max(1, int(round(h * scale)))
    img = img.resize((nw, nh), Image.LANCZOS)
    canvas = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    canvas.paste(img, ((tw - nw) // 2, (th - nh) // 2), img)
    return canvas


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

    # 任务来源三处：
    #   JOBS       —— 手写美术（源图在 assets/）
    #   ICON_JOBS  —— 精挑的少量状态图标 / 通用卡面（源图在项目外，输出进 assets/ 并入库）
    #   lor_jobs() —— 412 张批量卡面（源图在项目外，输出进 assets/lor/ 不入库）
    for src_name, out_name, mode in JOBS + ICON_JOBS + lor_jobs():
        # 图书馆那批任务给的是**绝对路径**（源图不在 assets/ 下，也不进版本库）
        src_path = src_name if os.path.isabs(src_name) else os.path.join(ASSETS, src_name + ".png")
        img = Image.open(src_path).convert("RGBA")

        if mode == "card":
            img = cover_crop(img, *CARD_SIZE)
        elif mode == "card_fit":
            # 方形徽记当卡面：整体缩进去补透明，不裁掉徽记的任何一个角
            img = contain(img, *CARD_SIZE)
        elif mode == "icon_alpha":
            # 白底徽记当图标：抠掉外圈白底（源图 alpha 全 255，不抠会显示成白方块）
            img = key_white_background(img)
        elif mode == "card_fit_alpha":
            img = contain(key_white_background(img), *CARD_SIZE)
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

    files.extend(spine_files())

    pck = build_pck(files)
    with open(PCK_PATH, "wb") as f:
        f.write(pck)
    print(f"pck: {len(pck)} bytes ({len(pck) / 1048576:.1f} MB), {len(files)} files "
          f"-> {os.path.relpath(PCK_PATH, PROJ)}")


if __name__ == "__main__":
    main()
