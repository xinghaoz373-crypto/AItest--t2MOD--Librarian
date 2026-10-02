# -*- coding: utf-8 -*-
"""把 `gen_cards.py` 生成的卡导成一张 Excel 表，方便通读与验收。

为什么单独一个脚本而不是塞进 gen_cards.py：
`gen_cards.py` 的职责是**产出 C# 源码**，导出表格是另一件事（还有自己的排版逻辑）。
两者共用 `build_cards()`，所以数值永远一致，不会各算各的。

输出（默认桌面）：
  司书-生成卡表.xlsx
    · 生成卡      395 行：费用/伤害/段数/格挡/升级后/效果/标签/原始骰子
    · 强度分布    按费用统计中位与区间，对齐每费预算
    · 机制说明    本次新写的图书馆机制各自做什么

用法：py tools/export_card_table.py [输出路径]
"""
import os
import sys

import xlsxwriter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gen_cards import BUDGET, effect_value, upgrade_step, build_cards  # noqa: E402

# 默认输出到作者本机桌面；换机器用 T2MOD_DESKTOP 覆盖，或直接给命令行参数
# （`py tools/export_card_table.py <输出路径.xlsx>`）。
OUT_DEFAULT = os.environ.get(
    "T2MOD_DESKTOP", "C:/Users/Administrator/Desktop"
) + "/司书-生成卡表.xlsx"

# 效果声明 → 中文（表格里给人看，不是给代码看）
KIND_CN = {
    "energy": "回能", "draw": "抽牌", "heal": "回血", "vigor": "活力",
    "strength": "力量", "dexterity": "敏捷", "tempdex": "临时敏捷",
    "weak": "虚弱", "fragile": "易损", "bind": "束缚",
    "guard": "守护", "charge": "充能", "bleed": "流血", "burn": "烧伤",
    "smoke": "烟气", "stagger": "混乱", "tremor": "震颤",
}

TARGET_CN = {"AnyEnemy": "单体敌人", "AllEnemies": "所有敌人", "Self": "自身"}
TYPE_CN = {"Attack": "攻击", "Skill": "技能", "Power": "能力"}
RARITY_CN = {"Common": "普通", "Uncommon": "罕见", "Rare": "稀有", "Token": "衍生(不可奖励)"}


def effects_cn(effects):
    if not effects:
        return ""
    parts = []
    for e in effects:
        unique = e.startswith("u_")
        body = e[2:] if unique else e
        name, _, amount = body.partition("=")
        if name == "clash":
            parts.append("拼点")
            continue
        cn = KIND_CN.get(name, name)
        parts.append(f"{cn}{amount}" + ("(独一限定)" if unique else ""))
    return "、".join(parts)


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else OUT_DEFAULT
    cards, _ = build_cards("percard")

    wb = xlsxwriter.Workbook(out)
    head = wb.add_format({"bold": True, "bg_color": "#F2F2F2", "border": 1,
                          "align": "center", "valign": "vcenter", "text_wrap": True})
    cell = wb.add_format({"border": 1, "valign": "top"})
    num = wb.add_format({"border": 1, "align": "center", "valign": "top"})
    wrap = wb.add_format({"border": 1, "valign": "top", "text_wrap": True})
    # 拼点卡与带效果的卡分别上色，便于扫读
    clash = wb.add_format({"border": 1, "align": "center", "valign": "top", "bg_color": "#FDE9E9"})
    effc = wb.add_format({"border": 1, "valign": "top", "text_wrap": True, "bg_color": "#EAF3FB"})

    # ── 生成卡 ────────────────────────────────────────────────────────────
    ws = wb.add_worksheet("生成卡")
    cols = [
        ("类名", 12), ("卡名", 20), ("费用", 5), ("类型", 6), ("稀有度", 14),
        ("目标", 10), ("每次伤害", 8), ("段数", 5), ("总伤害", 7), ("格挡", 5),
        ("升级+每段", 9), ("升级后总伤", 10), ("升级后格挡", 10),
        ("效果", 26), ("机制标签", 18), ("来源势力", 14), ("原始骰子", 30),
    ]
    for c, (name, width) in enumerate(cols):
        ws.set_column(c, c, width)
        ws.write(0, c, name, head)
    ws.freeze_panes(1, 2)

    rows = sorted(cards, key=lambda c: (c["cost"], c["cls"]))
    for r, c in enumerate(rows, start=1):
        has_clash = "clash=1" in c["effects"]
        dmg, hits, blk = c["damage"], c["hits"], c["block"]
        d_up = dmg + upgrade_step(dmg) if dmg > 0 else 0
        b_up = blk + upgrade_step(blk) if blk > 0 else 0
        vals = [
            c["cls"], c["title"], c["cost"], TYPE_CN.get(c["type"], c["type"]),
            RARITY_CN.get(c["rarity"], c["rarity"]), TARGET_CN.get(c["target"], c["target"]),
            dmg, hits, dmg * max(1, hits), blk,
            d_up, d_up * max(1, hits), b_up,
            effects_cn(c["effects"]), "、".join(c["mechanics"]), c["faction"], c["dice"],
        ]
        for col, v in enumerate(vals):
            if col in (2, 3, 4, 5):                       # 费用/类型/稀有度/目标
                fmt = clash if (has_clash and col == 2) else num
            elif col == 13:                               # 效果
                fmt = effc if c["effects"] else cell
            elif col in (1, 6, 7, 8, 9, 10, 11, 12):
                fmt = num
            else:
                fmt = wrap
            ws.write(r, col, v, fmt)

    # ── 强度分布 ──────────────────────────────────────────────────────────
    ws2 = wb.add_worksheet("强度分布")
    for c, (name, width) in enumerate([("费用", 6), ("张数", 7), ("带效果", 8),
                                       ("总价值中位", 11), ("区间", 12), ("每费预算", 10)]):
        ws2.set_column(c, c, width)
        ws2.write(0, c, name, head)
    for r, cost in enumerate(sorted({c["cost"] for c in cards}), start=1):
        g = [c for c in cards if c["cost"] == cost]
        vals = sorted(c["damage"] * max(1, c["hits"]) + c["block"] + effect_value(c["effects"])
                      for c in g)
        for col, v in enumerate([cost, len(g), sum(1 for c in g if c["effects"]),
                                 vals[len(vals) // 2], f"{vals[0]}~{vals[-1]}", BUDGET[cost]]):
            ws2.write(r, col, v, num)
    ws2.write(len({c["cost"] for c in cards}) + 2, 0,
              "总价值 = 每次伤害×段数 + 格挡 + 效果折算。中位对齐每费预算即为平衡。")

    # ── 机制说明 ──────────────────────────────────────────────────────────
    ws3 = wb.add_worksheet("机制说明")
    ws3.set_column(0, 0, 12)
    ws3.set_column(1, 1, 62)
    ws3.write(0, 0, "机制", head)
    ws3.write(0, 1, "在 StS2 里的表现", head)
    notes = [
        ("守护", "每层使受到的伤害减少 1 点。在敌方回合结束时解除（不是玩家回合结束 —— 伤害是敌人回合打过来的）。"),
        ("流血", "承载者每次造成伤害后受到等量伤害，然后层数 ×0.7。"),
        ("烧伤", "承载者回合结束时受到等量伤害，然后层数 ×0.5。"),
        ("烟气", "每层使受到的伤害 +10%（上限 9 层）；回合结束 -1 层；满 9 层时获得 1 点本回合力量。"),
        ("混乱", "层数达到目标当前生命值时，目标眩晕一回合并清空层数。"),
        ("充能", "纯计数（上限 10），暂无效果。"),
        ("震颤", "纯计数，暂无效果。"),
        ("拼点", "（交锋/清算）打出时比较本卡总伤害与目标本回合的意图伤害：高于则伤害生效并"
                 "作废该目标的攻击，否则本卡不造成伤害。群体攻击对每个敌人独立判定。"),
        ("威力", "原版活力：本回合造成的伤害提高 N 点。"),
        ("易损", "本项目的加法易伤：每层使受到的伤害提高 1 点（与原版乘法易伤是两回事）。"),
    ]
    for r, (a, b) in enumerate(notes, start=1):
        ws3.write(r, 0, a, cell)
        ws3.write(r, 1, b, wrap)

    wb.close()
    print(f"导出 {len(rows)} 张卡 → {out}")


if __name__ == "__main__":
    main()
