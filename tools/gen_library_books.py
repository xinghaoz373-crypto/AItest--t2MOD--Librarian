"""Build the Library's special pages from the installed game and the mod's rules."""

import argparse
import csv
import re
import sys
import xml.etree.ElementTree as ET
from collections import Counter, defaultdict
from pathlib import Path

from gen_cards import GEN_DIR, RAW_KINDS, ROOT, RUINA, Die, balance_rules, card_cs, distribute, quote, read_game_cards
from library_ego_rules import CARD_RULES, DIE_RULES, COSTS, FIXED_DICE

STATIC = Path("LibraryOfRuina_Data/Managed/BaseMod/StaticInfo")
CHINESE = STATIC.parent / "Localize/cn"
FLOORS = {
    "Keter": "综合层", "Malkuth": "历史层", "Yesod": "科技层", "Hod": "文学层",
    "Netzach": "艺术层", "Tiphereth": "自然科学层", "Gebura": "语言层",
    "Chesed": "社会科学层", "Binah": "哲学层", "Hokma": "宗教层", "None": "来宾",
}
LEGACY_EGO = {607008, 607022, 910001, 910005, 910018, 910049}
LEGACY_BOOKS = {"LongBird_Judgement": "JudgementBook", "RedShoes_Desire": "BloodObsessionBook",
                "Matan_Seven": "SeventhBulletBook"}
PERSONAL = {607008: "殷红迷雾", 607021: "殷红迷雾", 607022: "殷红迷雾",
            610001: "邵", 610021: "邵", 610022: "邵"} | {i: "安吉拉" for i in range(9910011, 9910021)}
SYNCHRONIZATION = {i for base, count in ((920000, 5), (920100, 5), (920200, 4),
                   (920300, 3), (920400, 3), (920500, 3), (920600, 3))
                   for i in range(base + 1, base + count + 1)}
RELATED = {1100001, 1100006, 910117, *range(1100011, 1100021), *range(1100023, 1100028)}
GUEST_TITLES = {"Enemy_Fight": "来宾·奋战", "Enemy_Gloom": "来宾·忧郁",
                "Enemy_Friend": "来宾·同伴", "Enemy_Bind": "来宾·固守",
                "Enemy_Liu1atkFire": "来宾·燃锋", "Enemy_Liu1addFire": "来宾·余火"}
ART_DIR = ROOT / "assets/ruina_library"
ACTION_COLUMNS = ("Target", "Condition", "Threshold", "Every", "Limit", "Chance", "Delay")


def xml(path):
    return ET.parse(path).getroot()


def read_original(root):
    static, cn = root / STATIC, root / CHINESE
    floor_ego = {int(row.findtext("Card")): row.findtext("Sephirah")
                 for row in xml(static / "EmotionEgo/EmotionEgo.txt").findall("EmotionEgo")}
    localization = {int(row.attrib["ID"]): row.findtext("LocalizedName")
                    for path in sorted((cn / "BattlesCards").glob("*.txt"))
                    for row in xml(path).iter("BattleCardDesc") if row.findtext("LocalizedName")}
    book_text = {row.attrib["ID"]: row for row in
                 xml(cn / "AbnormalityCards/AbnormalityCards.txt").iter("AbnormalityCard")}
    books = {}
    rates = {}
    for path in sorted((static / "EmotionCard").glob("*.txt")):
        for row in xml(path).findall("EmotionCard"):
            key = row.findtext("Name")
            floor = row.findtext("Sephirah")
            floor = "None" if floor == "None" else ("Gebura" if floor == "Geburah" else floor)
            level = int(row.findtext("EmotionLevel") or 1)
            record = book_text.get(key)
            title = GUEST_TITLES.get(key) or record.findtext("CardName")
            rates[key] = int(row.findtext("EmotionRate", "0"))
            books[key] = (title, FLOORS[floor], level, row.findtext("State"), key)
    if Counter(floor_ego.values()) != dict.fromkeys(list(FLOORS)[:-1], 5):
        raise ValueError("楼层 E.G.O 清单和预期不同。")
    expected_books = Counter({floor: 15 for floor in list(FLOORS.values())[:-1]} | {"来宾": 6})
    if Counter(book[1] for book in books.values()) != expected_books:
        raise ValueError("异想体楼层清单和预期不同。")
    return read_game_cards(root), localization, floor_ego, books, rates


def class_name(key):
    return LEGACY_BOOKS.get(key, "Abnormality_" + key)


def book_art(key):
    return "library_abno_" + key.lower()


def read_overrides():
    rows = {}
    with (ROOT / "tools/library_abnormalities.tsv").open(encoding="utf-8", newline="") as file:
        for key, cost, description, rules in csv.reader((line for line in file if line.strip() and
                                                          not line.startswith("#")), delimiter="\t"):
            if key in rows or not description or not rules:
                raise ValueError(f"重复或空的异想体规则：{key}")
            # BaseLib 的 CardLoc 会把成对的半角加号之间的文字当作升级标记。
            if description.count("+") >= 2:
                raise ValueError(f"{key} 的多个半角加号会截断牌文，请改用“提高”或“额外”等表述")
            rows[key] = (int(cost), description, rules)
    return rows


def book_rule_cs(encoded):
    moment, action, amount, *options = encoded.strip().split()
    args = [f"BookMoment.{moment}", f"BookEffect.{action}", str(int(amount))]
    fields = {}
    for option in options:
        key, value = option.split("=")
        if key not in ACTION_COLUMNS or key in fields:
            raise ValueError(f"无效的异想体参数：{encoded}")
        fields[key] = value
    for field, value in fields.items():
        value = ("Book" + field + "." + value) if field in {"Target", "Condition"} else str(int(value))
        args.append(f"{field}: {value}")
    return "new(" + ", ".join(args) + ")"


def emit_books(books):
    rows = read_overrides()
    unknown = rows.keys() ^ (books.keys() - LEGACY_BOOKS.keys())
    if unknown:
        raise ValueError(f"异想体官方清单和改编规则有出入：{sorted(unknown)}")
    source = [
        "// <auto-generated>运行 tools/gen_library_books.py 更新。</auto-generated>",
        "using T2Mod.Powers;", "",
        "namespace T2Mod.Cards;", "",
    ]
    for key, (title, floor, tier, state, _) in books.items():
        if key in LEGACY_BOOKS:
            continue
        cost, description, encoded = rows[key]
        polarity = "觉醒" if state == "Positive" else "崩坏"
        status = class_name(key) + "Status"
        lines = [f"public sealed class {class_name(key)} : LibraryAbnormalityBook", "{",
                 f"    internal const string EffectText = {quote(description)};", "",
                 f"    public {class_name(key)}() : base({quote(key)}, {quote(title)}, {cost},",
                 f"        {quote(book_art(key))}, {quote(floor)}, {quote(polarity)}, {tier},",
                 f"        EffectText, typeof({status}),", "        ["]
        lines.extend(f"            {book_rule_cs(rule)}," for rule in encoded.split(";"))
        lines.extend(["        ]) { }", "}", "",
                      f"public sealed class {status} : LibraryBookBadgePower", "{",
                      f"    public {status}() : base({quote(key)}, {quote(title)},",
                      f"        {class_name(key)}.EffectText, {quote(book_art(key))}) {{ }}", "}", ""])
        source.extend(lines)
    (GEN_DIR / "LibraryAbnormalities.cs").write_text("\n".join(source), encoding="utf-8", newline="\n")


def build_ego(cards, names, floors):
    all_ego = floors.keys() | PERSONAL.keys() | SYNCHRONIZATION | RELATED
    generated = []
    known_scripts = set(DIE_RULES) | set(CARD_RULES)
    for id in sorted(all_ego - LEGACY_EGO):
        card = cards[id]
        spec = card.find("Spec")
        style = {"Far": "Ranged", "FarAreaEach": "Individual", "FarArea": "Summation"}.get(spec.get("Range"), "Normal")
        token = id in SYNCHRONIZATION or id in RELATED or id == 9910020
        rarity = "Token" if token else "Rare"
        original_cost = int(spec.attrib["Cost"])
        cost = COSTS.get(id, min(4, max(1, original_cost - 1)) if not token else min(3, original_cost))
        script = card.findtext("Script", "").strip()
        if script and script not in known_scripts:
            raise ValueError(f"E.G.O {id} 缺少书页脚本规则：{script}")
        rules = balance_rules(CARD_RULES.get(script, ()))
        hit_rules = tuple(rule for rule in rules if rule.when == "Hit")
        rules = tuple(rule for rule in rules if rule.when != "Hit")
        dice_specs = card.findall(".//Behaviour")
        if spec.get("Range") == "Instance" or id in {1100006, 1100011}:
            dice_specs = []
            style = "Normal"
        weights = [(int(d.attrib["Min"]) + int(d.attrib["Dice"])) * (0.55 if d.get("Type") == "Standby" else 1)
                   for d in dice_specs]
        budget = (8, 18, 29, 41, 53)[cost]
        if not token:
            budget += 4
        if style in {"Individual", "Summation"}:
            budget = round(budget * .80)
        values = ([max(1, round(value * .86)) for value in FIXED_DICE[id]]
                  if id in FIXED_DICE else distribute(budget, weights))
        if len(values) != len(dice_specs):
            raise ValueError(f"E.G.O {id} 的数值没有覆盖全部骰子。")
        dice = []
        for d, value in zip(dice_specs, values):
            effect = d.get("Script", "").strip()
            if effect and effect not in DIE_RULES:
                raise ValueError(f"E.G.O {id} 缺少骰子脚本规则：{effect}")
            kind = RAW_KINDS[d.attrib["Detail"]]
            effects = balance_rules(DIE_RULES.get(effect, ()))
            if kind not in {"Guard", "Evade"}:
                effects += hit_rules
            dice.append(Die(kind, value, max(1, round(value * .19)),
                            d.get("Type") == "Standby", effects,
                            int(d.attrib["Min"]), int(d.attrib["Dice"])))
        active_attack = any(d.kind not in {"Guard", "Evade"} and not d.counter for d in dice)
        target = "AllEnemies" if style in {"Individual", "Summation"} else (
            "AnyEnemy" if active_attack or id == 1100015 else "Self")
        flags = ["NeutralFrame", "Exhaust"]
        if token:
            flags.append("Ethereal")
        if id in {1100017, 1100019, 1100020}:
            flags = ["NeutralFrame"]
        if id in floors or id in PERSONAL and id != 9910020:
            flags.append("EgoRecharge")
        title = names[id]
        if id == 920001:
            title += "·魔弹"
        if id == 920101:
            title += "·猩红"
        faction = FLOORS[floors[id]] if id in floors else PERSONAL.get(id, "衍生书页")
        generated.append({"id": id, "cls": f"Page{id}", "title": title, "faction": faction,
                          "mechanics": ["E.G.O"] if not token else ["衍生"],
                          "type": "Attack" if active_attack else "Skill", "rarity": rarity,
                          "target": target, "portrait": f"res://mod/library_ego_{id}.ctex",
                          "style": style, "cost": cost, "rules": rules, "dice": dice, "flags": flags})
    return generated


def emit_reception(floors, books, rates):
    """接待只开放十层原生书页。固定同层排序，让联机、回放能用短索引指向同一张牌。"""
    text = ["// <auto-generated>运行 tools/gen_library_books.py 更新。</auto-generated>",
            "using MegaCrit.Sts2.Core.Models;", "using T2Mod.Cards;", "",
            "namespace T2Mod.Reception;", "", "internal static partial class ReceptionCatalog", "{",
            "    private static LibraryFloor[] Build() =>", "    ["]
    for code, floor in FLOORS.items():
        if code == "None":
            continue
        entries = sorted((tier, key, state) for key, (_, f, tier, state, _) in books.items() if f == floor)
        if Counter(item[0] for item in entries) != {1: 6, 2: 6, 3: 3}:
            raise ValueError(f"{floor} 异想体书页阶位分布异常")
        text.append(f"        new({quote(floor)}, [")
        for tier, key, state in entries:
            if state not in ("Positive", "Negative"):
                raise ValueError(f"{key} 情感类型异常")
            negative = str(state == "Negative").lower()
            text.append(f"            new({quote(key)}, {tier}, {negative}, {rates[key]}, ModelDb.Card<{class_name(key)}>()),")
        for card_id in sorted(i for i, f in floors.items() if f == code):
            text.append(f'            new("{card_id}", 0, false, 0, ModelDb.Card<Page{card_id}>()),')
        text.append("        ]),")
    text.extend(["    ];", "}", ""])
    (GEN_DIR / "ReceptionCatalog.Generated.cs").write_text("\n".join(text), encoding="utf-8", newline="\n")


def emit_ego(cards, names, floors, generated, books):
    heading = ("// <auto-generated>运行 tools/gen_library_books.py 更新。</auto-generated>\n"
               "using MegaCrit.Sts2.Core.Entities.Cards;\n\nnamespace T2Mod.Cards;\n\n")
    (GEN_DIR / "LibraryEgoPages.cs").write_text(heading + "\n".join(map(card_cs, generated)),
                                               encoding="utf-8", newline="\n")
    ids = sorted(floors.keys() | PERSONAL.keys() | SYNCHRONIZATION | RELATED)
    text = ["// <auto-generated>运行 tools/gen_library_books.py 更新。</auto-generated>", "#nullable enable",
            "using MegaCrit.Sts2.Core.Models;", "", "namespace T2Mod.Cards;", "",
            "internal static class LibrarySpecialRegistry", "{", "    internal static CardModel[] All() =>", "    ["]
    text.extend(f"        ModelDb.Card<Page{id}>()," for id in ids)
    text.extend(f"        ModelDb.Card<{class_name(key)}>()" + ","
                for key in books)
    text.extend(["    ];", "", "    internal static CardModel? Find(int id) => id switch", "    {"])
    text.extend(f"        {id} => ModelDb.Card<Page{id}>()," for id in ids)
    text.extend(["        _ => null,", "    };", "",
                 "    internal static string? Name(int id) => id switch", "    {"])
    text.extend(f"        {id} => {quote(names[id])}," for id in ids)
    text.extend(["        _ => null,", "    };", "}", ""])
    (GEN_DIR / "LibrarySpecialRegistry.cs").write_text("\n".join(text), encoding="utf-8", newline="\n")
    jobs = {f"library_ego_{item['id']}": cards[item["id"]].findtext("Artwork") for item in generated}
    jobs.update({book_art(key): artwork for key, (_, _, _, _, artwork) in books.items() if key not in LEGACY_BOOKS})
    return jobs


ART_ALIASES = {
    "enemy_liu1atkfire": ("Liu1_1", "ScorchedGirl_Atk"),
    "enemy_liu1addfire": ("Liu1_2", "ScorchedGirl_Ashes"),
}


def extract_art(root, jobs):
    import UnityPy

    data = root / "LibraryOfRuina_Data"
    pools = defaultdict(list)
    def wanted(name):
        return (name, name.replace("_", ""))
    keys = {key for name in jobs.values() for mapped in (name, *ART_ALIASES.get(name.lower(), ()))
            for key in wanted(mapped.lower())}
    for i, source in enumerate((data / "StreamingAssets/AssetBundles/card_art.pres", data / "resources.assets")):
        environment = UnityPy.load(str(source))
        for obj in environment.objects:
            if obj.type.name not in {"Texture2D", "Sprite"}:
                continue
            name = (obj.peek_name() or "").lower()
            for key in set(wanted(name)) & keys:
                pools[key].append((i, obj))

    ART_DIR.mkdir(parents=True, exist_ok=True)
    missing = []
    for file, name in jobs.items():
        candidates = []
        for requested in (name, *ART_ALIASES.get(name.lower(), ())):
            for key in dict.fromkeys(wanted(requested.lower())):
                if key in pools:
                    candidates = pools[key]
                    break
            if candidates:
                break
        if not candidates:
            missing.append((file, name))
            continue
        images = []
        for priority, obj in candidates:
            try:
                image = obj.read().image
                if image.width > 30 and image.height > 30:
                    images.append((image.width * image.height, -priority, image))
            except (ValueError, OSError, NotImplementedError):
                continue
        if not images:
            missing.append((file, name))
            continue
        max(images, key=lambda pair: pair[:2])[2].convert("RGBA").save(ART_DIR / (file + ".png"))
    if missing:
        raise ValueError(f"原作素材缺失：{missing}")
    print(f"已导入 {len(jobs)} 张原作卡图。")


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ruina-dir", type=Path, default=RUINA)
    parser.add_argument("--extract-art", action="store_true")
    parser.add_argument("--art-only", action="store_true")
    args = parser.parse_args()
    cards, names, floors, books, rates = read_original(args.ruina_dir)
    if args.art_only:
        ids = (floors.keys() | PERSONAL.keys() | SYNCHRONIZATION | RELATED) - LEGACY_EGO
        jobs = {f"library_ego_{id}": cards[id].findtext("Artwork") for id in sorted(ids)}
        jobs.update({book_art(key): artwork for key, (_, _, _, _, artwork) in books.items() if key not in LEGACY_BOOKS})
        extract_art(args.ruina_dir, jobs)
        return
    generated = build_ego(cards, names, floors)
    emit_reception(floors, books, rates)
    emit_books(books)
    jobs = emit_ego(cards, names, floors, generated, books)
    if args.extract_art:
        extract_art(args.ruina_dir, jobs)
    print(f"楼层 E.G.O {len(floors)}，个人 E.G.O {len(PERSONAL)}，同化书页 {len(SYNCHRONIZATION)}，"
          f"异想体能力 {len(books)}，衍生书页 {len(RELATED)}。")


if __name__ == "__main__":
    main()
