# -*- coding: utf-8 -*-
"""
从图书馆（Library of Ruina）战斗书页数据生成 C# 卡牌定义。

数据源：C:/Users/Administrator/Desktop/战斗书页图片/友方书页/_索引.csv（424 行）
输出：  Cards/Generated/Pages_<稀有度>.cs  —— 每张卡三行，逻辑全在 Cards/Generated/LorPage.cs

为什么用「数字 ID」当类名：书页名含中文与全角括号（如 `Furioso（Roland10）`），
不能做 C# 标识符。CSV 里的 `ID` 列 424 个全唯一且是纯数字，拿它当 ASCII 键最稳
（类名 Page704011、资源名 page_704011），中文名只用于卡面标题。

⚠️ 生成物落在项目树内会被编译（.csproj 没有 <Compile> 排除规则）——这是**故意**的。
   脚本每次运行会先删掉旧的 Pages_*.cs，避免残留。LorPage.cs 是手写的，不受影响。

数值映射（骨架阶段，见 DESIGN_FACTIONS.md 第五节）：
  光芒消耗        → 费用（**4 以上钳到 3**：LoR 光芒到 7，而 StS2 每回合只有 3 能量；
                    0-3 的原值全部保留，只影响 49/424 张高昂卡）
  骰子 斩击/打击/突刺 A~B → 伤害（每个骰取区间中位数）
  骰子 招架/闪避/反击 A~B → 格挡（各骰中位数**求和**）
  伤害骰个数      → 段数（WithHitCount）；每次伤害取各伤害骰中位数的平均值，使总伤≈中位数之和
  等级            → 稀有度（平装→Common / 精装→Uncommon / 限定→Rare；艺术共 67 张暂并入 Rare）
  类别标签含衍生书页 → CardRarity.Token（不进奖励：奖励只抽 Common/Uncommon/Rare）
  类型 群体攻击    → TargetType.AllEnemies
  12 张无骰子的装备/被动页 → **跳过**（留待特效阶段）

用法：py tools/gen_cards.py [--portrait reuse|percard]
  reuse   （默认）卡面循环复用已有的 4 张 .ctex —— 骨架期安全，不会因资源缺失而 NRE
  percard 卡面指向 res://mod/page_<id>_card.ctex —— 等卡图管线（阶段 4）就绪后再切
"""
import argparse
import csv
import os
import re
import sys

PROJ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CSV_PATH = "C:/Users/Administrator/Desktop/战斗书页图片/友方书页/_索引.csv"
GEN_DIR = os.path.join(PROJ, "Cards", "Generated")

# 艺术并入 Rare（共 4 档，见模块注释）
RARITY_MAP = {"平装": "Common", "精装": "Uncommon", "限定": "Rare", "艺术": "Rare"}

# portrait=reuse 时循环使用这几张（都是已打进 .pck 的 .ctex）
REUSE_PORTRAITS = [
    "res://mod/continuous_slash_card.ctex",
    "res://mod/ominous_force_card.ctex",
    "res://mod/clone_copy_card.ctex",
    "res://mod/calm_mind_card.ctex",
]

DICE_RE = re.compile(r"(斩击|打击|突刺|招架|闪避|反击)\s*([0-9]+)(?:\s*[~\-–]\s*([0-9]+))?")
DMG_KINDS = ("斩击", "打击", "突刺")

MAX_COST = 3

# 排除名单：这些书页**不再由生成器产出**，改为手写卡（见 Cards/Index/）。
#
# 原因：用户在 `Desktop/司书-食指流派卡表.xlsx` 里手工重做了食指示威的 17 张牌 ——
# 数值与原始抓取数据已经脱钩（例如 剑刃解放-Ⅰ 从 4 伤改为 5 伤、苦行之刃 从 8×2 改为 12×2），
# 而且每张都有具体效果，无法再用映射规则生成。
#
# ⚠️ 手写卡**沿用同样的 `Page<ID>` 类名**，因为 ModelId 是按类名算的
# （`ModelDb.GetEntry(type) = Slugify(type.Name)`），改名会让进行中的存档里这些卡失效。
# ⚠️ 排除后它们不会出现在 `LorPageRegistry` 里，所以**必须显式补进 `LibrarianCardPool`**，
# 否则它们出现在起始牌组里却不在任何池中 → `CardModel.Pool` 抛异常 → 打断整个 Preload。
SKIP_IDS = {
    "605008", "605009", "605010",           # 剑刃解放-Ⅰ/Ⅱ/Ⅲ
    "605007", "505006", "505005", "505007", # 乱剑劈砍 / 搜捕目标 / 狂热信仰 / 苦行之刃
    "605004", "505002", "505001", "505003", # 严穆代行 / 执行指令 / 指令所向 / 残酷刑罚
    "605006", "605003", "605005",           # 铁索捆缚 / 一剑斩首 / 全数歼灭
    "505004", "605001", "605002",           # 指令之意 / 斩尽杀绝 / 激流送葬
}


def median(a, b):
    a = int(a)
    b = int(b) if b else a
    return (a + b) // 2


def parse_dice(text):
    """→ (伤害骰中位数列表, 格挡骰中位数列表)"""
    dmg, blk = [], []
    for kind, a, b in DICE_RE.findall(text or ""):
        (dmg if kind in DMG_KINDS else blk).append(median(a, b))
    return dmg, blk


def cs_str(s):
    return '"' + s.replace("\\", "\\\\").replace('"', '\\"') + '"'


def mechanics_of(row):
    out = set()
    for col in ("效果分类", "机制标签"):
        for tok in re.split(r"[;；]", (row.get(col) or "")):
            tok = tok.strip()
            if tok:
                out.add(tok)
    return sorted(out)


def build_cards(portrait_mode):
    rows = list(csv.DictReader(open(CSV_PATH, encoding="utf-8-sig")))
    cards, skipped = [], []

    for i, row in enumerate(rows):
        dice_text = (row.get("骰子与效果") or "").strip()
        dmg, blk = parse_dice(dice_text)
        if not dmg and not blk:
            skipped.append(row.get("书页名称", "?"))
            continue

        page_id = (row.get("ID") or "").strip()
        if not page_id.isdigit():
            skipped.append(row.get("书页名称", "?") + "（ID 非数字）")
            continue

        # 手写卡：不由生成器产出（见 SKIP_IDS 的说明）
        if page_id in SKIP_IDS:
            skipped.append(row.get("书页名称", "?") + "（手写卡）")
            continue

        # 稀有度：衍生书页一律 Token
        tags = row.get("类别标签") or ""
        if "衍生书页" in tags:
            rarity = "Token"
        else:
            rarity = RARITY_MAP.get((row.get("等级") or "").strip(), "Common")

        # 目标与卡类型
        kind = (row.get("类型") or "").strip()
        if dmg:
            card_type = "Attack"
            target = "AllEnemies" if kind == "群体攻击" else "AnyEnemy"
        else:
            card_type = "Skill"
            target = "Self"

        # 段数：每次伤害取各伤害骰中位数的平均值，使总伤 ≈ 中位数之和
        hits = len(dmg) if dmg else 1
        per_hit = round(sum(dmg) / len(dmg)) if dmg else 0
        block = sum(blk)

        cost = int((row.get("光芒消耗") or "0").strip() or 0)
        cost = max(0, min(MAX_COST, cost))

        portrait = (REUSE_PORTRAITS[i % len(REUSE_PORTRAITS)]
                    if portrait_mode == "reuse"
                    else f"res://mod/page_{page_id}_card.ctex")

        cards.append({
            "cls": f"Page{page_id}",
            "cost": cost,
            "type": card_type,
            "rarity": rarity,
            "target": target,
            "damage": per_hit,
            "hits": hits,
            "block": block,
            "title": row.get("书页名称") or page_id,
            "portrait": portrait,
            "mechanics": mechanics_of(row),
            # 势力也带上：机制往往过于稀疏（如「独一」全库仅 7 张），
            # 流派改用势力筛（如「食指」17 张）时就能直接命中。见 LorPage.HasTag。
            "faction": (row.get("势力") or "").strip(),
            "dice": dice_text,
        })

    return cards, skipped


def emit(cards, portrait_mode):
    if not os.path.isdir(GEN_DIR):
        os.makedirs(GEN_DIR)

    # 先清掉旧的生成物（保留手写的 LorPage.cs）
    removed = 0
    for fn in os.listdir(GEN_DIR):
        if fn.startswith("Pages_") and fn.endswith(".cs"):
            os.remove(os.path.join(GEN_DIR, fn))
            removed += 1

    groups = {}
    for c in cards:
        groups.setdefault(c["rarity"], []).append(c)

    for rarity, group in groups.items():
        group.sort(key=lambda c: c["cls"])
        lines = [
            "// <auto-generated>",
            "// 由 tools/gen_cards.py 从图书馆战斗书页数据生成 —— 不要手改，改生成器后重跑。",
            f"// 稀有度分组：{rarity}，共 {len(group)} 张。",
            "// 逻辑全在 Cards/Generated/LorPage.cs，这里每张卡只是一行构造调用。",
            "// </auto-generated>",
            "using MegaCrit.Sts2.Core.Entities.Cards;",
            "",
            "namespace T2Mod.Cards;",
            "",
        ]
        for c in group:
            mech = ("new[] { " + ", ".join(cs_str(m) for m in c["mechanics"]) + " }"
                    if c["mechanics"] else "System.Array.Empty<string>()")
            lines.append(f"/// <summary>{c['title']}　原始骰子：{c['dice']}</summary>")
            lines.append(f"public sealed class {c['cls']} : LorPage")
            lines.append("{")
            lines.append(f"    public {c['cls']}() : base({c['cost']}, CardType.{c['type']}, "
                         f"CardRarity.{c['rarity']}, TargetType.{c['target']}, "
                         f"{c['damage']}, {c['hits']}, {c['block']}, "
                         f"{cs_str(c['title'])}, {cs_str(c['portrait'])}, {mech}, "
                         f"{cs_str(c['faction'])}) {{ }}")
            lines.append("}")
            lines.append("")

        path = os.path.join(GEN_DIR, f"Pages_{rarity}.cs")
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(lines))

    write_registry(cards)
    return removed, groups


def write_registry(cards):
    """生成 412 张卡的注册表 —— 让大混池不用手写 400 行列表。

    ⚠️ 返回的数组里用的是 `ModelDb.Card<T>()`（查已注册实例），**绝不 new**：
    这些卡的类型由 ModelDb.Init 扫描自动注册，new 会撞 ID 冲突抛 DuplicateModelException。
    """
    ordered = sorted(cards, key=lambda c: c["cls"])
    lines = [
        "// <auto-generated>",
        "// 由 tools/gen_cards.py 生成 —— 不要手改，改生成器后重跑。",
        f"// 图书馆书页卡总表，共 {len(ordered)} 张。",
        "// </auto-generated>",
        "using MegaCrit.Sts2.Core.Models;",
        "",
        "namespace T2Mod.Cards;",
        "",
        "/// <summary>书页卡总表。供 <c>LibrarianCardPool.GenerateAllCards()</c> 使用。</summary>",
        "public static class LorPageRegistry",
        "{",
        "    /// <summary>全部书页卡（顺序稳定，按类名排序）。</summary>",
        "    public static CardModel[] All()",
        "    {",
        "        return new CardModel[]",
        "        {",
    ]
    for c in ordered:
        lines.append(f"            ModelDb.Card<{c['cls']}>(),")
    lines += [
        "        };",
        "    }",
        "}",
        "",
    ]
    path = os.path.join(GEN_DIR, "LorPageRegistry.cs")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--portrait", choices=["reuse", "percard"], default="reuse")
    args = ap.parse_args()

    cards, skipped = build_cards(args.portrait)
    removed, groups = emit(cards, args.portrait)

    print(f"卡面模式: {args.portrait}")
    print(f"删除旧生成物: {removed} 个文件")
    print(f"生成卡牌: {len(cards)} 张")
    for rarity in sorted(groups):
        print(f"  {rarity:9s} {len(groups[rarity]):4d}")
    print(f"跳过（无骰子/无有效 ID）: {len(skipped)} 张")
    if len(skipped) <= 15:
        for n in skipped:
            print(f"    - {n}")

    # 流派筛选标签的可用规模 —— 太稀疏的标签会让奖励守门频繁失败（见 LorPage.HasTag 注释）
    #
    # ⚠️ 必须把 Token（衍生书页）排除在「可抽」之外：奖励只抽 Common/Uncommon/Rare，
    #    Token 永远不会出现在奖励里。按总数估会**高估**命中率
    #    （例：食指总数 17，但可抽只有 15 → 守门失败率 30.9% 而非 25%）。
    # 失败率算法：一组 3 张至少中一张 = 1-(1-p)^3；最多重掷 10 次 = 共 11 次尝试。
    # 稀有度概率按原版常见的 0.6/0.3/0.1 估（实际值由 CardRarityOdds 决定，仅作参考）。
    ODDS = {"Common": 0.6, "Uncommon": 0.3, "Rare": 0.1}
    pool = {}
    for r in ("Common", "Uncommon", "Rare"):
        pool[r] = sum(1 for c in cards if c["rarity"] == r)
    pool["Common"] += 3  # 另加 3 张 Common 司书底牌（PageSlash / ChainPages / BindTome）

    print("\n各流派筛选标签（机制标签 / 来源势力）：")
    print(f"    {'标签':<7}{'总数':>5}{'可抽':>5}{'一组3张命中':>12}{'10次重掷后仍失败':>18}")
    for tag in ("流血", "烧伤", "麻痹", "充能", "烟气", "独一", "震颤", "食指"):
        hit = [c for c in cards if tag in c["mechanics"] or c["faction"] == tag]
        rw = [c for c in hit if c["rarity"] != "Token"]
        per = {}
        for c in rw:
            per[c["rarity"]] = per.get(c["rarity"], 0) + 1
        p = sum(ODDS[r] * per.get(r, 0) / pool[r] for r in ODDS)
        p3 = 1 - (1 - p) ** 3
        fail = (1 - p3) ** 11
        print(f"    {tag:<7}{len(hit):>5}{len(rw):>5}{p3 * 100:>11.1f}%{fail * 100:>17.1f}%")
    print("    ⚠️ 「可抽」才是决定守门成败的数字（Token 不进奖励）；失败率越高说明标签越稀疏。")

    # 健壮性自检
    problems = []
    if not any(c["rarity"] != "Basic" for c in cards):
        problems.append("卡池里没有任何非 Basic 卡 —— 第一次战斗奖励会崩！")
    if len(set(c["cls"] for c in cards)) != len(cards):
        problems.append("类名有重复！")
    if any(c["damage"] == 0 and c["block"] == 0 for c in cards):
        problems.append("有卡既无伤害也无格挡")
    if problems:
        print("\n!! 自检失败：")
        for p in problems:
            print("   " + p)
        sys.exit(1)
    print("\n自检通过。")


if __name__ == "__main__":
    main()
