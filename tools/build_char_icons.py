# -*- coding: utf-8 -*-
"""从「食指苦行者」姿态图派生角色 UI 图标，输出到 assets/。

源图：`C:/Users/Administrator/Desktop/请阅读00---t2MOD开发/食指苦行者SD/食指苦行者默认SD.png`
（334×478，透明底）

⚠️ 为什么是单独一个脚本而不是塞进 build_ctex_pck.py：
这几张是**一次性的定制变换**（正方裁切 / 白剪影 / 暗化），不具通用性；
而打包脚本的模式应当只负责「打包」。派生结果落进 assets/ 后，
由打包脚本当作普通 icon 任务打包。

⚠️ 战斗中的角色形象**换不了**：`CustomVisualPath` 指向的是 Spine 骨骼场景
（`creature_visuals/<角色>`），静态姿态图无法替代。能换的只有这些**图片槽位**：
  * `CustomCharacterSelectIconPath`  选人界面立绘（最显眼）
  * `CustomCharacterSelectLockedIconPath` 未解锁立绘
  * `CustomIconTexturePath`          顶栏角色小图标
  * `CustomIconOutlineTexturePath`   顶栏图标描边（白剪影）
  * `CustomMapMarkerPath`            地图标记

用法：py tools/build_char_icons.py
"""
import os

from PIL import Image, ImageEnhance

# ⚠️ 2026-09-26：SD 文件夹已从桌面移进「请阅读00---t2MOD开发/」，路径跟着改。
# 换机器时用环境变量 T2MOD_DESKTOP 覆盖（默认是作者本机的桌面）。
_DESKTOP = os.environ.get("T2MOD_DESKTOP", "C:/Users/Administrator/Desktop")
SRC = _DESKTOP + "/请阅读00---t2MOD开发/食指苦行者SD/食指苦行者默认SD.png"
PROJ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(PROJ, "assets")


def alpha_silhouette(img: Image.Image, rgb) -> Image.Image:
    """保留 alpha、把 RGB 统一换成指定颜色（白剪影 / 暗剪影都用它）。"""
    out = Image.new("RGBA", img.size, rgb + (0,))
    out.putalpha(img.getchannel("A"))
    return out


def main():
    os.makedirs(OUT, exist_ok=True)
    src = Image.open(SRC).convert("RGBA")
    w, h = src.size
    print(f"源图 {w}x{h}")

    # 1) 选人界面立绘：原图直接用（竖版 334×478）
    src.save(os.path.join(OUT, "char_select_librarian.png"))
    print("  char_select_librarian.png  （选人界面立绘）")

    # 2) 未解锁立绘：暗剪影（原版 locked 图就是这种「看不出是谁」的样子）
    alpha_silhouette(src, (24, 24, 28)).save(os.path.join(OUT, "char_select_librarian_locked.png"))
    print("  char_select_librarian_locked.png  （未解锁：暗剪影）")

    # 3) 顶栏小图标 / 地图标记：取**上半部**正方裁切。
    #    完整立绘是全身，直接取正中会切掉头；取顶部才能保住头与肩。
    side = min(w, h)
    top_square = src.crop((0, 0, side, side)) if w <= h else src.crop(((w - side) // 2, 0, (w + side) // 2, side))
    top_square.save(os.path.join(OUT, "char_icon_librarian.png"))
    print(f"  char_icon_librarian.png  （顶栏/地图标记：顶部正方 {side}x{side}）")

    # 4) 顶栏图标描边：同一裁切的白剪影
    alpha_silhouette(top_square, (255, 255, 255)).save(os.path.join(OUT, "char_icon_librarian_outline.png"))
    print("  char_icon_librarian_outline.png  （顶栏描边：白剪影）")


if __name__ == "__main__":
    main()
