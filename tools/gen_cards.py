"""生成司书牌面。书页 ID/卡面来自本地索引，骰序和触发来自原作安装数据。"""
import argparse
import csv
from collections import Counter
from dataclasses import dataclass, replace
import json
import os
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

from page_rules import Rule, SETTINGS, hit, roll, translate, use, win

ROOT = Path(__file__).resolve().parents[1]
MATERIALS = Path(os.environ.get("T2MOD_DESKTOP", "C:/Users/Administrator/Desktop")) / "请阅读00---t2MOD开发"
CSV_PATH = MATERIALS / "战斗书页图片/友方书页/_索引.csv"
GEN_DIR = ROOT / "Cards/Generated"
RUINA = Path(os.environ.get("T2MOD_RUINA_DIR",
                            "D:/SteamLibrary/steamapps/common/Library Of Ruina"))
STAT_DIR = Path("LibraryOfRuina_Data/Managed/BaseMod/StaticInfo/Card")

RARITIES = {"平装": "Common", "精装": "Uncommon", "限定": "Rare", "艺术": "Rare"}
# 食指牌是已有的牌组与奖励档位。装备页与衍生页的档位按尖塔用途保留。
RARITY_OVERRIDE = {
    605008:"Common", 605009:"Token", 605010:"Token", 605007:"Common",
    505006:"Rare", 505005:"Common", 505007:"Uncommon", 605004:"Uncommon",
    505002:"Uncommon", 505001:"Uncommon", 505003:"Rare", 605006:"Uncommon",
    605003:"Rare", 605005:"Rare", 505004:"Common", 605001:"Rare", 605002:"Rare",
    701021:"Rare", 701022:"Rare", 701023:"Rare", 701024:"Rare", 611042:"Token",
    512006:"Token", 511005:"Token", 401007:"Token", 705022:"Token",
    602020:"Token", 602021:"Token", 602022:"Token",
}
COST_OVERRIDE = {
    406007:0, 406008:1, 607008:2, 705033:2, 607007:2, 702010:3,
    605008:0, 605009:0, 605010:0, 505006:1, 505007:1, 605003:2, 605005:2,
    505004:2, 512006:2, 611005:3, 701021:0, 701022:1, 701023:0, 701024:1,
    401007:1, 705022:1, 616006:1, 616007:2, 601014:1, 506004:3,
}
# 这些规则补足原作以独立被动或装备提供的机制。
PAGE_RULE_OVERRIDES = {
    401003: [use("Draw", 1)],
    406007: [],
    406008: [use("Energy", 2)],
    506001: [use("EmptyCharge"), use("WarpBonus"), use("Charge", 2)],
    605010: [use("Energy", 1), use("Draw", 1), use("LiberateBlade")],
    607008: [use("Energy", 2), use("RedMist", 4)],
    607007: [Rule("End", "Followup", 2, "Enemy")],
    608003: [use("Guard", 5)],
    608004: [use("Mark", 1, "Enemy")],
    608007: [use("Ammo", 2)],
    608009: [use("Mark", 2, "RandomEnemy")],
    608014: [use("Energy"), use("Charge", 4)],
    611042: [use("Directive")],
    616007: [use("Mark", 1, "Enemy")],
}
DIE_RULE_OVERRIDES = {
    (406007, 0): [hit("Draw", 1, "Self")],
    (406008, 0): [hit("Bleed", 2, delay=1)],
    (507002, 1): [hit("BleedFromSmoke", 2, delay=1), hit("Bleed", 2)],
    (607007, 0): [hit("Stagger", 22)],
    (603004, 2): [hit("Charge", 2, "Self", condition="Spent", threshold=4)],
    (702010, 0): [win("Interrupt", target="Enemy"), hit("Bleed", 8, delay=1), hit("Stagger", 22)],
}
EXTRA_DIE_RULES = {
    (606001, 0): [win("Burn", 3, "Enemy")],
    (608001, 0): [hit("Stagger", 12)],
    (705022, 0): [hit("Burn", 5)],
}
# 唯一依赖原作额外衍生物的两张牌，复用其来源书页的本地画面。
EXTRA_TOKENS = {
    601014: ("燎原烈火", "六协会", 601008),
    616007: ("一点突破", "贝亚德关系事务所", 616006),
}
# 档位是“单体、无效果”的数值基准。群攻、衍生物和特殊耗费按各自的原作动作缩放。
BUDGET = (7, 12, 20, 29, 39)
RAW_KINDS = {"Slash": "Slash", "Hit": "Blunt", "Penetrate": "Pierce",
             "Guard": "Guard", "Evasion": "Evade", None: "Blunt"}
OFFENSIVE = {"Slash", "Blunt", "Pierce"}
DIE_VALUES = {
    406007: [6], 406008: [6], 607008: [8, 6], 705033: [7, 6, 4],
    607007: [17], 702010: [33], 605008: [6], 605009: [5, 3],
    605010: [7, 5], 601014: [28], 602020: [5], 602021: [4], 602022: [4],
}


@dataclass(frozen=True)
class Die:
    kind: str
    amount: int
    upgrade: int
    counter: bool
    rules: tuple[Rule, ...]
    low: int
    high: int


def read_page_rows():
    with CSV_PATH.open(encoding="utf-8-sig", newline="") as source:
        return list(csv.DictReader(source))


def read_game_cards(ruina_root):
    folder = Path(ruina_root) / STAT_DIR
    if not folder.is_dir():
        raise FileNotFoundError(f"找不到原作书页数据：{folder}。可用 --ruina-dir 指定安装目录。")
    cards = {}
    for source in sorted(folder.glob("CardInfo_*.txt")):
        for card in ET.parse(source).getroot().findall("Card"):
            cards[int(card.attrib["ID"])] = card
    return cards


def source_rules(script, source_id, allow_extra=False):
    # 原作附属的“只能在某回合使用”在额外衍生牌上由虚无/消耗表达。
    if allow_extra and script in {"lowelCreated", "bayard2", "bayard2dice", "bayardDice2"}:
        return []
    try:
        return list(translate(script))
    except ValueError as error:
        raise ValueError(f"{source_id}: {error}") from error


def distribute(points, weights):
    if not weights:
        return []
    values = [max(1, int(points * value / sum(weights))) for value in weights]
    for i in sorted(range(len(weights)), key=lambda j: (points * weights[j] / sum(weights) - values[j], -j),
                    reverse=True)[:max(0, points - sum(values))]:
        values[i] += 1
    return values


def balance_rules(rules):
    def balance(rule):
        amount = rule.amount
        if (rule.action == "Energy" and amount >= 2) or (rule.action == "Draw" and amount >= 3):
            return replace(rule, amount=amount - 1)
        if rule.action in {"Bleed", "Burn", "Guard", "TempStrength", "TempDexterity"} and amount >= 5:
            return replace(rule, amount=amount - 1)
        if rule.action in {"Stagger", "TrueDamage", "Heal", "PageBonus", "DieBonus", "Boundary"} and amount >= 8:
            return replace(rule, amount=round(amount * 0.83))
        return rule

    return tuple(balance(rule) for rule in rules)


def build_cards(portrait_mode="percard", rows=None, ruina_root=RUINA):
    rows = read_page_rows() if rows is None else list(rows)
    existing_rows = {int(row["ID"]): row for row in rows}
    if len(existing_rows) != len(rows):
        raise ValueError("书页索引包含重复的 ID")
    game_cards = read_game_cards(ruina_root)
    if missing := existing_rows.keys() - game_cards.keys():
        raise ValueError(f"原作数据缺少这些书页 ID：{sorted(missing)}")
    sources = Counter()
    cards = []
    for source_id in sorted(existing_rows.keys() | EXTRA_TOKENS.keys()):
        source = game_cards[source_id]
        row = existing_rows.get(source_id)
        extra = source_id in EXTRA_TOKENS
        if extra:
            title, faction, art_id = EXTRA_TOKENS[source_id]
            tags = ["烧伤"] if source_id == 601014 else ["威力"]
            rarity = "Token"
        else:
            title, faction, art_id = row["书页名称"], row["势力"], source_id
            tags = sorted({part.strip() for col in ("效果分类", "机制标签")
                           for part in row[col].replace("；", ";").split(";") if part.strip()})
            if faction == "rnfmabj":
                tags.append("食指")
            if source_id == 611042:
                tags.append("食指")
            rarity = RARITY_OVERRIDE.get(source_id, "Token" if "衍生书页" in row["类别标签"]
                                         else RARITIES[row["等级"].strip()])
        spec = source.find("Spec")
        source_range = spec.get("Range", "Near")
        style = {"FarArea": "Summation", "FarAreaEach": "Individual",
                 "Far": "Ranged"}.get(source_range, "Normal")
        original_cost = int(spec.get("Cost", "0"))
        cost = COST_OVERRIDE.get(source_id, original_cost if original_cost < 4 else 3 if original_cost < 6 else 4)
        script = source.findtext("Script", "").strip()
        if script: sources[script] += 1
        rules = source_rules(script, source_id, extra)
        rules = balance_rules(PAGE_RULE_OVERRIDES.get(source_id, rules))
        flags = list(SETTINGS.get(script, ()))
        if source_id == 607008:
            flags.append("NeutralFrame")
        options = {node.text for node in source.findall("Option")}
        if "ExhaustOnUse" in options or extra:
            flags.append("Exhaust")
        if extra:
            flags.append("Ethereal")
        if rarity == "Token" and source_id in {401007, 511005}:
            flags.append("Exhaust")
        if "ExhaustOnDiscard" in options:
            flags.append("ExhaustOnDiscard")
        if source_id == 705033:
            flags.append("Exhaust")

        raw = source.findall("./BehaviourList/Behaviour")
        dice = []
        for index, die in enumerate(raw):
            die_script = (die.get("Script") or "").strip()
            if die_script: sources[die_script] += 1
            orig = source_rules(die_script, source_id, extra)
            die_rules = DIE_RULE_OVERRIDES.get((source_id, index), orig)
            # “每颗骰子命中时”定义在原作的书页脚本上。
            die_rules = list(balance_rules(list(die_rules) + EXTRA_DIE_RULES.get((source_id, index), [])))
            kind = RAW_KINDS[die.get("Detail")]
            if kind in OFFENSIVE:
                die_rules += [rule for rule in rules if rule.when == "Hit"]
            dice.append((kind, die.get("Type") == "Standby", int(die.get("Min", "1")),
                         int(die.get("Dice", "1")), tuple(die_rules)))
        rules = tuple(rule for rule in rules if rule.when != "Hit")
        if source_id in {601008, 616006}:
            dice = []  # 两张原作的骰子会在出牌时被摧毁，尖塔直接将其作为准备技能。
            rules = tuple(rule for rule in rules if rule.action != "SkipDice")
        active_attack = any(kind in OFFENSIVE and not counter for kind, counter, *_ in dice)
        selectable = active_attack or any(counter is False and r.target == "Enemy"
                                           for _, counter, _, _, effects in dice for r in effects
                                           if r.when in {"Win", "Lose", "Defend"})
        selectable |= any(r.target == "Enemy" for r in rules)
        card_type = "Power" if source_range == "Instance" or source_id == 607008 else "Attack" if active_attack else "Skill"
        if source_id == 616006:
            card_type = "Skill"
        target = "AllEnemies" if style in {"Summation","Individual"} else "AnyEnemy" if selectable else "Self"

        # 原作骰子的强弱比例和次序不变，费用、稀有度和群攻范围共同决定尖塔面板。
        rank = {"Common":0, "Uncommon":2, "Rare":5, "Token":1}[rarity]
        fixed_effects = sum(r.when in {"Use", "Start", "Hit", "Defend"} and r.action in {"Draw", "Energy"}
                            for r in (*rules, *(r for _, _, _, _, effects in dice for r in effects)))
        budget = BUDGET[cost] + rank + min(2, max(0, original_cost - cost))
        budget -= min(4, fixed_effects * 2)
        if style in {"Summation", "Individual"}: budget = round(budget * 0.75)
        weights = [max(2, low + high) * (0.65 if counter else 1) for _, counter, low, high, _ in dice]
        values = DIE_VALUES.get(source_id, distribute(budget, weights))
        upgrades = distribute(max(len(dice), 2 + cost + (1 if rarity == "Rare" else 0)), weights)
        if source_id in {406007, 406008}: upgrades = [2]
        if source_id == 607008: upgrades = [3, 2]
        if len(values) != len(dice):
            raise ValueError(f"{title} 的面板覆盖与骰数不符")
        dice = tuple(Die(kind, amount, up, counter, rules_for_die, low, high)
                     for (kind, counter, low, high, rules_for_die), amount, up in zip(dice, values, upgrades, strict=True))
        if not dice and not rules:
            raise ValueError(f"{title} 没有可结算的效果")
        portrait = f"res://mod/page_{art_id:06d}_card.ctex" if portrait_mode == "percard" else "res://mod/card_generic_attack.ctex"
        cards.append(dict(id=source_id, cls=f"Page{source_id:06d}", title=title, faction=faction,
                          mechanics=list(dict.fromkeys(tags)), rarity=rarity, type=card_type,
                          target=target, portrait=portrait, style=style, cost=cost, rules=rules,
                          dice=dice, flags=tuple(dict.fromkeys(flags))))
    validate_references(cards)
    return cards, sources


def validate_references(cards):
    ids = {c["id"] for c in cards}
    refs = {r.amount for c in cards for r in (*c["rules"], *(r for d in c["dice"] for r in d.rules))
            if r.action in {"Create", "CreateFree", "CreateFreeNext", "DiscountNamed"}}
    if refs - ids:
        raise ValueError(f"牌面引用缺失：{sorted(refs - ids)}")


def quote(text):
    return json.dumps(text, ensure_ascii=False)


def rule_cs(rule):
    tail = []
    if rule.target != "Self": tail.append(f"Recipient: PageRecipient.{rule.target}")
    if rule.delay: tail.append(f"Delay: {rule.delay}")
    if rule.repeat != 1: tail.append(f"Repeat: {rule.repeat}")
    if rule.condition != "Always": tail.append(f"Condition: PageCondition.{rule.condition}")
    if rule.threshold: tail.append(f"Threshold: {rule.threshold}")
    args = [f"PageTiming.{rule.when}", f"PageAction.{rule.action}", str(rule.amount), *tail]
    return "new(" + ", ".join(args) + ")"


def rule_array(rules):
    return "[" + ", ".join(map(rule_cs, rules)) + "]"


def card_cs(card):
    c = card
    flags = " | ".join(f"PageSetting.{flag}" for flag in c["flags"]) or "PageSetting.None"
    lines = [f"public sealed class {c['cls']} : LorPage", "{",
             f"    public {c['cls']}() : base({c['id']}, {c['cost']}, CardType.{c['type']}, CardRarity.{c['rarity']}, TargetType.{c['target']},",
             f"        {quote(c['title'])}, {quote(c['portrait'])}, {quote(c['faction'])}, {quote(c['mechanics'])},",
             f"        PageStyle.{c['style']}, {flags},"]
    if c["dice"]:
        lines.append("        [")
        for d in c["dice"]:
            counter = "true" if d.counter else "false"
            lines.append(f"            new(PageDieKind.{d.kind}, {d.amount}, {d.upgrade}, {counter}, {d.low}, {d.high}, {rule_array(d.rules)}),")
        lines.append("        ],")
    else:
        lines.append("        [],")
    lines.extend([f"        {rule_array(c['rules'])}) {{ }}", "}", ""])
    return "\n".join(lines)


def emit(cards):
    for rarity in RARITIES_ORDER:
        heading = "// <auto-generated>运行 tools/gen_cards.py 更新。</auto-generated>\nusing MegaCrit.Sts2.Core.Entities.Cards;\n\nnamespace T2Mod.Cards;\n\n"
        text = heading + "\n".join(card_cs(card) for card in cards if card["rarity"] == rarity and card["id"] != 607008)
        (GEN_DIR / f"Pages_{rarity}.cs").write_text(text, encoding="utf8", newline="\n")

    manifestation = next(card for card in cards if card["id"] == 607008)
    (GEN_DIR / "LibraryManifestation.cs").write_text(heading + card_cs(manifestation).rstrip() + "\n", encoding="utf8", newline="\n")

    ordinary = [c["cls"] for c in cards if "NeutralFrame" not in c["flags"]]
    # 衍生页的查找表由原作 ID 定位，不依赖显示名称或反射。
    lines = ["// <auto-generated>书页 ID 和模型的对应表。</auto-generated>",
             "using MegaCrit.Sts2.Core.Models;", "", "namespace T2Mod.Cards;", "",
             "public static class LorPageRegistry", "{", "    public static CardModel[] All() =>", "    ["]
    lines.extend(f"        ModelDb.Card<{name}>()," for name in ordinary)
    lines.extend(["    ];", "", "    public static LorPage Find(int id) => id switch", "    {"])
    lines.extend(f"        {c['id']} => ModelDb.Card<{c['cls']}>()," for c in cards)
    lines.extend(['        _ => throw new ArgumentOutOfRangeException(nameof(id), id, "未知书页"),',
                  "    };", "}", ""])
    (GEN_DIR / "LorPageRegistry.cs").write_text("\n".join(lines), encoding="utf8", newline="\n")


RARITIES_ORDER = ("Common", "Uncommon", "Rare", "Token")


def main():
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(errors="replace")
    parser = argparse.ArgumentParser()
    parser.add_argument("--portrait", choices=["percard", "reuse"], default="percard")
    parser.add_argument("--ruina-dir", type=Path, default=RUINA)
    args = parser.parse_args()
    cards, sources = build_cards(args.portrait, ruina_root=args.ruina_dir)
    emit(cards)
    counts = Counter(card["rarity"] for card in cards)
    print(f"已生成 {len(cards)} 张书页；{len(sources)} 种原作脚本、{sum(sources.values())} 个触发已映射。")
    print("  " + "，".join(f"{key} {counts[key]}" for key in RARITIES_ORDER))


if __name__ == "__main__":
    main()
