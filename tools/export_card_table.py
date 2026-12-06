"""导出逐骰书页表。数值、次序和效果都来自与游戏相同的生成输入。"""
import argparse
from pathlib import Path

import xlsxwriter

from gen_cards import RUINA, build_cards

RARITY = {"Common": "普通", "Uncommon": "罕见", "Rare": "稀有", "Token": "衍生"}
KIND = {"Slash": "斩击", "Blunt": "打击", "Pierce": "突刺", "Guard": "招架", "Evade": "闪避"}
WHEN = {"Use": "使用", "Start": "开打前", "Hit": "命中", "Win": "拼赢", "Lose": "拼输",
        "Roll": "结算本骰", "Defend": "拼赢或平局", "End": "结算完", "Kill": "击杀", "Discard": "弃置"}
STYLE = {"Normal": "近战", "Ranged": "远程", "Summation": "清算", "Individual": "交锋"}


def rule_text(rule):
    turn = f" 下一幕起×{rule.repeat}" if rule.delay else f" 共{rule.repeat}幕" if rule.repeat > 1 else ""
    condition = f" {rule.condition} {rule.threshold}".rstrip() if rule.condition != "Always" else ""
    return f"{WHEN[rule.when]} {rule.action} {rule.amount} {rule.target}{condition}{turn}"


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("output", nargs="?", type=Path, default=Path("司书-生成卡表.xlsx"))
    parser.add_argument("--ruina-dir", type=Path, default=RUINA)
    args = parser.parse_args()
    cards, _ = build_cards(ruina_root=args.ruina_dir)

    with xlsxwriter.Workbook(args.output, {"strings_to_formulas": False, "strings_to_urls": False}) as book:
        sheet = book.add_worksheet("战斗书页")
        header = book.add_format({"bold": True, "bg_color": "#332C28", "font_color": "#FFFFFF",
                                  "valign": "vcenter"})
        wrap = book.add_format({"text_wrap": True, "valign": "top"})
        columns = (("ID", 10), ("书页", 22), ("稀有度", 10), ("势力", 19), ("能量", 8),
                   ("范围", 10), ("书页触发", 46), ("骰序及逐骰触发", 82), ("限制", 27), ("流派标签", 24))
        for i, (title, width) in enumerate(columns):
            sheet.set_column(i, i, width, wrap)
            sheet.write(0, i, title, header)
        sheet.freeze_panes(1, 2)
        sheet.autofilter(0, 0, len(cards), len(columns)-1)
        for row, card in enumerate(cards, 1):
            dice = []
            for die in card["dice"]:
                amount = f"{die.amount} → {die.amount+die.upgrade}"
                effects = " / ".join(map(rule_text, die.rules))
                face = ("反击" if die.counter else "") + KIND[die.kind] + " " + amount
                dice.append(f"{face}　{effects}" if effects else face)
            vals = [f"{card['id']:06d}", card["title"], RARITY[card["rarity"]], card["faction"],
                    card["cost"], STYLE[card["style"]], "\n".join(map(rule_text, card["rules"])),
                    "\n".join(dice), " / ".join(card["flags"]), " / ".join(card["mechanics"])]
            sheet.write_row(row, 0, vals)
            sheet.set_row(row, max(len(dice), len(card["rules"]), 1)*17)

    print(f"{len(cards)} 张书页 -> {args.output}")


if __name__ == "__main__":
    main()
