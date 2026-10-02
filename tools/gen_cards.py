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

用法：py tools/gen_cards.py [--portrait percard|reuse]
  percard （默认）卡面指向 res://mod/page_<id>_card.ctex —— 卡图管线（阶段 4）已就绪
  reuse   卡面循环复用 4 张已有 .ctex —— 只在卡图缺失时应急用

⚠️ 别再让它退回 reuse：reuse 会把**全部 395 张卡**的卡面都改成循环那 4 张图，
   而改动是静默的（生成器照常报成功）。2026-09-26 差点因此误伤全部卡图。
"""
import argparse
import csv
import os
import re
import sys

PROJ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

# ⚠️ 素材根目录统一从常量派生 —— 别再写死绝对路径。
# 2026-09-26 素材被整体收进「请阅读00---t2MOD开发/」，写死的旧路径让本脚本直接跑不起来
# （`build_ctex_pck.py` 踩过同一个坑）。下次再搬素材只改 MATERIALS 这一行。
# 换机器时用环境变量 T2MOD_DESKTOP 覆盖（默认是作者本机的桌面）。
DESKTOP = os.environ.get("T2MOD_DESKTOP", "C:/Users/Administrator/Desktop")
MATERIALS = DESKTOP + "/请阅读00---t2MOD开发"
CSV_PATH = MATERIALS + "/战斗书页图片/友方书页/_索引.csv"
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

# ⚠️ `反击` 是**前缀**不是独立骰种：数据里它永远写成 `反击斩击4~8` / `反击招架2~6`。
# 用捕获组把它标出来，才能把这类骰单独处理 —— 旧正则把 `反击` 当独立骰种匹配，
# 结果 `反击斩击4~8` 被当成普通 `斩击` 骰，**23 张卡白拿了一大块属性**。
DICE_RE = re.compile(
    r"(反击)?\s*(斩击|打击|突刺|招架|闪避)\s*([0-9]+)(?:\s*[~\-–]\s*([0-9]+))?")
DMG_KINDS = ("斩击", "打击", "突刺")

MAX_COST = 3

# ── 势力别名 ──────────────────────────────────────────────────────────────
# 抓取数据里有些势力是**同一阵营的乱码名/别名**，会让奖励守门认不出来。
# 别名的处理方式是**追加到机制标签里**（不动 `势力` 字段，原始信息保留），
# 因为 `LorPage.HasTag` 同时看「来源势力」与「机制标签」，加进后者即可命中。
FACTION_ALIASES = {
    # rnfmabj 是图书馆里食指那条线的角色 —— 它的卡名就是「指令接收」「不祥之力」
    # 「盲目信念」「都市之意」这些食指味十足的东西，但势力字段是乱码名。
    # 用户 2026-09-26 确认：这 8 张也算食指。
    "rnfmabj": "食指",
}

# ── 每费预算 V(c) ─────────────────────────────────────────────────────────
# 取自用户手写卡的实测曲线（见 `司书-食指流派卡表.xlsx` 与 Cards/Index/）：
#   0 费 5~8 伤 / 1 费 6~10 伤（稀有 12~16）/ 2 费 12~16 / 3 费 18~22
# 取的是各段的**上半段**（用户 2026-09-26 反馈"数值可以稍高一点"）。**这套曲线只约束生成卡，
# 用户手写的 17 张已脱钩、不受影响。**
BUDGET = {0: 8, 1: 10, 2: 15, 3: 22}

# 缩放后的总价值允许落在标准值的这一区间内（防止个别离谱骰子把卡做爆，
# 也防止某张卡因为同费桶里强者太多而被压成废牌）。
VALUE_LO, VALUE_HI = 0.60, 1.35

# 压缩指数：<1 会把同费桶内的强度差压扁，避免少数离群骰子吃掉整个区间。
# 实测 0.65 能让各费用桶的最终数值分布铺开又不撞上下限。
COMPRESS = 0.65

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
    """→ (伤害骰, 格挡骰, 反击伤害骰, 反击格挡骰) 各自的中位数列表

    反击骰（`反击斩击4~8` 这种）单独返回、**不计入伤害/格挡**：它在图书馆里只在
    拼点赢时才结算，算成白送属性是错的。数量单独返回用于报告。
    调用方**仅在整张卡只有反击骰时**才退而使用它们（否则会把卡丢掉）。
    """
    dmg, blk, cdmg, cblk = [], [], [], []
    for is_counter, kind, a, b in DICE_RE.findall(text or ""):
        target = cdmg if (is_counter and kind in DMG_KINDS) else \
                 cblk if is_counter else \
                 dmg if kind in DMG_KINDS else blk
        target.append(median(a, b))
    return dmg, blk, cdmg, cblk


def tag_effects(mechanics, cost, is_token):
    """把图书馆的机制标签翻译成可执行的效果声明。

    ⚠️ 这里只映射**已有能力**能表达的（项目自己的易损/束缚 + 原版的强弱状态与资源）。
    图书馆特有的机制（流血/充能/混乱…）由 T2Mod.Powers 里各自的 Power 承接，
    见 EFFECT_SPECIAL。

    金额随费用分级 —— 不这样做会出现「0 费上 5 层易损」这类新失衡。
    """
    out = []
    tags = set(mechanics)

    def add(kind, amount):
        if amount > 0:
            out.append(f"{kind}={amount}")

    # 光芒 = 图书馆的"光"，正对应 StS 的能量。**0 费卡不给** —— 免费的净回能
    # 会变成无限循环引擎。
    if "光芒" in tags and cost >= 1:
        add("energy", 1)

    if "抽取" in tags:
        add("draw", 2 if cost >= 3 else 1)

    if "体力" in tags:
        add("heal", 2 + cost)

    # 威力 = 骰子威力提升，对应原版 Vigor（本回合伤害 +N）
    if "威力" in tags:
        add("vigor", 1 + cost // 2 * 1 + (1 if cost >= 2 else 0))

    if "强壮" in tags:
        add("strength", 2 if cost >= 3 else 1)

    if "迅捷" in tags:
        add("dexterity", 2 if cost >= 3 else 1)

    if "忍耐" in tags:
        add("tempdex", 1 + cost // 2)

    # 虚弱与麻痹在 StS 里都归到 Weak（麻痹也是"降低骰子值"，最接近）
    if "虚弱" in tags or "麻痹" in tags:
        add("weak", 2 if cost >= 2 else 1)

    # 破绽与易损是同一个意思（受到伤害提高），合并成项目自己的**加法**易损
    if "易损" in tags or "破绽" in tags:
        add("fragile", 1 + (cost // 2))

    if "束缚" in tags:
        add("bind", 2 if cost >= 2 else 1)

    # ── 图书馆特有机制（各自的 Power 见 Powers/LorPowers.cs）──────────────
    # 设计经用户逐条确认（2026-09-26）。

    # 守护 = 受到伤害 -N（不是格挡！见 GuardPower 的注释）
    if "守护" in tags:
        add("guard", 1 + cost // 2)

    # 流血：攻击时受到 N 点伤害、层数 ×0.7
    if "流血" in tags:
        add("bleed", 2 + cost)

    # 烧伤：回合结束受到 N 点伤害、层数 ×0.5
    if "烧伤" in tags:
        add("burn", 2 + cost)

    # 烟气：每层受到伤害 +10%（上限 9）
    if "烟气" in tags:
        add("smoke", 2 if cost >= 3 else 1)

    # 混乱：层数 ≥ 目标当前血量时眩晕。阈值是对手的血量（几十点），
    # 所以单卡得给得**很大**才叠得到 —— 这是刻意的"堆到刚好打晕再爆发"。
    if "混乱" in tags:
        add("stagger", 4 + cost * 6)

    # 充能 / 震颤：纯计数（用户要求先只做层数，效果待定）
    if "充能" in tags:
        add("charge", 2 + cost)

    if "震颤" in tags:
        add("tremor", 2 + cost)

    # 妖灵 = 流血 + 烧伤合一（造成伤害后受伤 + 回合结束受伤），层数回合结束 ×0.7
    if "妖灵" in tags:
        add("spirit", 2 + cost)

    # 腐蚀：受到伤害时额外掉 X 血并获得 X 混乱，回合结束 -1
    if "腐蚀" in tags:
        add("corrosion", 1 + cost // 2)

    # 交锋 / 清算 = **拼点**（用户确认两个标签是同一套机制）。
    # 打出时比本卡总伤害与目标本回合的意图伤害：高则伤害生效**并让敌人本次攻击作废**，
    # 否则本卡不造成伤害。实现在 LorPage 的 `_clash` 分支里。
    if "交锋" in tags or "清算" in tags:
        out.append("clash=1")

    # 独一：牌组无重名时的额外收益（与手写卡同一套判据，见 IndexState.IsUnique）
    if "独一" in tags:
        out.append("u_draw=1")

    return out


# 每种效果按"相当于几点伤害"折算 —— 效果会**从同一份数值预算里扣**，
# 否则「曲线上的数值 + 白送的效果」就是双重计价，生成卡会整体强过用户手写卡。
EFFECT_COST = {
    "energy": 5, "draw": 4, "heal": 1, "vigor": 1,
    "strength": 3, "dexterity": 3, "tempdex": 1,
    "weak": 3, "fragile": 3, "bind": 2,
    # 图书馆机制。折算得低是因为它们**要对手或自己付出代价才兑现**：
    # 流血/烧伤是慢性的，混乱要叠到对手血量那么高，充能/震颤目前根本没有效果
    # （所以折算 0 —— 它们不该占用数值预算）。
    "guard": 3, "bleed": 2, "burn": 2, "smoke": 4,
    "stagger": 0.5, "charge": 0, "tremor": 0,
    # 妖灵是流血+烧伤合一（两条触发路），但一回合只衰减一次 → 比两者都持久
    "spirit": 4, "corrosion": 3,
    # 拼点**不扣预算**：伤害正是它用来拼点的筹码，扣伤害等于直接降低胜率，自相矛盾。
    # 赌注本身是对称的（赢=伤害+作废对方攻击，输=只损失伤害），近似公平。
    "clash": 0,
}


def effect_value(effects):
    total = 0
    for e in effects:
        body = e[2:] if e.startswith("u_") else e
        name, _, amount = body.partition("=")
        total += EFFECT_COST.get(name, 0) * int(amount or 1)
    return total


def upgrade_step(base):
    """升级增量。

    替换掉原 `LorPage.UpgradeAmount` 的 `max(1, 基础/3)` —— 那条规则对 6 伤只给 +1，
    而用户手写的基础牌是 6 → 9（**+3**）；对 19 伤又只给 +6 的一半。
    这里对齐用户的手感：小数值给足 +3（与司书打击/司书防御一致），
    大数值按比例给到 +2~+6。
    """
    if base <= 6:
        return 3
    return min(6, max(2, (base + 2) // 4))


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
        dmg, blk, cdmg, cblk = parse_dice(dice_text)
        if not dmg and not blk and not cdmg and not cblk:
            skipped.append(row.get("书页名称", "?"))
            continue
        # 整张卡只有反击骰时，把反击骰当普通骰用 —— 否则这张卡会因为"载荷为 0"被丢掉
        if not dmg and not blk:
            dmg, blk = cdmg, cblk
            cdmg, cblk = [], []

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

        # 段数 = 伤害骰个数。**伤害与格挡的最终数值在下面统一归一化**（见 normalize），
        # 这里只记原始载荷（图书馆骰子的中位数之和）——那才是"这张卡在图书馆里有多强"。
        hits = len(dmg) if dmg else 1
        cost = int((row.get("光芒消耗") or "0").strip() or 0)
        cost = max(0, min(MAX_COST, cost))

        portrait = (REUSE_PORTRAITS[i % len(REUSE_PORTRAITS)]
                    if portrait_mode == "reuse"
                    else f"res://mod/page_{page_id}_card.ctex")

        # 势力别名：乱码/别名势力要额外挂上规范名，奖励守门靠它认人（见 FACTION_ALIASES）
        mech = mechanics_of(row)
        faction = (row.get("势力") or "").strip()
        alias = FACTION_ALIASES.get(faction)
        if alias and alias not in mech:
            mech.append(alias)

        cards.append({
            "cls": f"Page{page_id}",
            "cost": cost,
            "type": card_type,
            "rarity": rarity,
            "target": target,
            # damage/hits/block 由 normalize() 填；这里先记原始载荷
            "damage": 0,
            "hits": hits,
            "block": 0,
            "dmg_payload": sum(dmg),
            "blk_payload": sum(blk),
            "payload": sum(dmg) + sum(blk),
            "counters": len(cdmg) + len(cblk),
            "effects": tag_effects(mech, cost, rarity == "Token"),
            "title": row.get("书页名称") or page_id,
            "portrait": portrait,
            "mechanics": mech,
            # 势力也带上：机制往往过于稀疏（如「独一」全库仅 7 张），
            # 流派改用势力筛（如「食指」17 张）时就能直接命中。见 LorPage.HasTag。
            "faction": faction,
            "dice": dice_text,
        })

    normalize(cards)
    return cards, skipped


def _mid(vals):
    """有序列表的中位数（列表已排序）。"""
    if not vals:
        return 0
    n = len(vals)
    return vals[n // 2] if n % 2 else (vals[n // 2 - 1] + vals[n // 2]) // 2


def normalize(cards):
    """把每张卡的**原始载荷**映射到「它所处费用的预算」上，再拆成伤害与格挡。

    为什么必须整桶一起算：图书馆的骰子绝对值跟 StS 的能量经济没有可比性
    （光芒每回合 3~7，StS 固定 3 能量），直接搬过来就会像旧版那样产出
    「3 费打 24 还白送 22 格挡」。所以做法是 **保住同费内部的相对强弱序，
    把中位数对齐到用户手写卡的曲线**：

        total = V(费用) × (载荷 / 同费载荷中位数) ^ COMPRESS   → 再钳进 [0.6V, 1.45V]

    然后按「伤害载荷 : 格挡载荷」的比例拆分 —— 这一步同时修掉旧版
    「格挡取求和、伤害取平均」那套两套口径的问题。
    """
    buckets = {}
    for c in cards:
        buckets.setdefault(c["cost"], []).append(c)

    for cost, group in buckets.items():
        budget = BUDGET[cost]
        pmed = _mid(sorted(c["payload"] for c in group)) or 1
        lo, hi = budget * VALUE_LO, budget * VALUE_HI

        for c in group:
            total = budget * (c["payload"] / pmed) ** COMPRESS
            total = max(lo, min(hi, total))

            # ⚠️ 拼点卡**不扣效果预算**：它靠伤害大小去拼，扣伤害等于直接降低胜率。
            # 拼点的赌注（输了就什么都不做）本身就是它的代价，不该再罚一道。
            # 不这样做会产出「3 费打 9 点还带拼点」的死卡 —— 9 点永远拼不过普通敌人的意图。
            if "clash=1" in c["effects"]:
                # 但豁免**要有上界**：否则一张带 5 个效果的拼点卡会同时拿满伤害和全部效果，
                # 3 费总价值能飙到 56。这里把「数值部分」钉在 [预算, 上限] 之间。
                total = min(hi, max(total, budget))
            if "clash=1" not in c["effects"]:
                # 效果从**同一份预算**里扣：否则「曲线上的数值 + 白送的效果」= 双重计价。
                # ⚠️ 扣完的下限是**很小的绝对值 2**，不是 lo —— 用 lo 当下限会把效果重的卡
                # 又抬回 0.6×预算，叠上效果就整体超额（实测中位会从 13 涨到 16）。
                total = max(2.0, total - effect_value(c["effects"]))

            d, b = c["dmg_payload"], c["blk_payload"]
            share = d + b
            t_dmg = total * d / share if share else 0
            t_blk = total * b / share if share else 0

            if t_dmg > 0:
                per_hit = max(1, int(round(t_dmg / c["hits"])))
                block = int(round(t_blk))
            else:
                per_hit, block = 0, max(1, int(round(t_blk)))

            # 兜底：不能产出「既无伤害也无格挡」的卡（末尾自检会拦，但那样整轮白跑）
            if per_hit == 0 and block == 0:
                per_hit, block = 1, 0

            c["damage"], c["block"] = per_hit, block
            if per_hit == 0:
                c["hits"] = 1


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
            eff = ("new[] { " + ", ".join(cs_str(e) for e in c["effects"]) + " }"
                   if c["effects"] else "System.Array.Empty<string>()")
            lines.append(f"/// <summary>{c['title']}　原始骰子：{c['dice']}"
                         + (f"　效果：{' '.join(c['effects'])}" if c["effects"] else "")
                         + "</summary>")
            lines.append(f"public sealed class {c['cls']} : LorPage")
            lines.append("{")
            lines.append(f"    public {c['cls']}() : base({c['cost']}, CardType.{c['type']}, "
                         f"CardRarity.{c['rarity']}, TargetType.{c['target']}, "
                         f"{c['damage']}, {c['hits']}, {c['block']}, "
                         f"{cs_str(c['title'])}, {cs_str(c['portrait'])}, {mech}, "
                         f"{cs_str(c['faction'])}, {eff}) {{ }}")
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
    # Windows 控制台默认是 GBK，打印 ⚠️ 这类 emoji 会抛 UnicodeEncodeError
    # **直接崩在最后的报告上**，看起来像是生成失败（其实卡已经写完了）。
    # errors="replace" 让映射不了的字符退化成 "?"，中文照常输出。
    try:
        sys.stdout.reconfigure(errors="replace")
    except Exception:
        pass

    ap = argparse.ArgumentParser()
    ap.add_argument("--portrait", choices=["percard", "reuse"], default="percard")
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
    print("    ⚠️ 本表**只统计生成卡**。手写的十七张食指示威不算在内 —— 但奖励守门是认它们的")
    print("       （见 LibrarianRewardGate.ContainsFactionCard 的第二条分支），")
    print("       所以「食指」的真实可抽数远高于这里显示的 6，失败率也远低于这里显示的 66%。")
    print("       拿这表做流派决策前先把这一条算进去。")

    # 健壮性自检
    problems = []
    if not any(c["rarity"] != "Basic" for c in cards):
        problems.append("卡池里没有任何非 Basic 卡 —— 第一次战斗奖励会崩！")
    if len(set(c["cls"] for c in cards)) != len(cards):
        problems.append("类名有重复！")
    if any(c["damage"] == 0 and c["block"] == 0 for c in cards):
        problems.append("有卡既无伤害也无格挡")

    # ── 强度曲线自检 ──────────────────────────────────────────────────────
    # 上面那三条是"能不能跑"，下面这几条是"平不平衡"。
    # 旧版没有这一层，才让「3 费打 24 还白送 22 格挡」「0 费 15 伤普通卡」
    # 一路生成到实机才被发现。
    for c in cards:
        total = c["damage"] * max(1, c["hits"]) + c["block"]
        cap = BUDGET[c["cost"]] * 1.55
        if total > cap:
            problems.append(f"{c['cls']}（{c['title']}）{c['cost']} 费总价值 {total} "
                            f"超过上限 {cap:.0f}")
        if c["cost"] == 0 and c["damage"] * max(1, c["hits"]) > BUDGET[0] * 1.4:
            problems.append(f"{c['cls']}（{c['title']}）0 费却有 "
                            f"{c['damage'] * max(1, c['hits'])} 点伤害")
        if c["block"] > BUDGET[c["cost"]] * 1.45 + 1:
            problems.append(f"{c['cls']}（{c['title']}）格挡 {c['block']} 过高")

    # 分布报告：每次生成都打出来，改映射时一眼能看出有没有跑偏。
    # ⚠️ 必须把**效果折算值**算进去 —— 效果是从同一份预算里扣的，
    # 只看「伤害+格挡」会以为卡被做弱了。
    print("\n强度分布（总价值 = 伤害×段数 + 格挡 + 效果折算）：")
    print(f"  {'费用':<5}{'张数':>5}{'带效果':>7}{'中位':>6}{'区间':>12}{'预算':>6}")
    for cost in sorted({c["cost"] for c in cards}):
        group = [c for c in cards if c["cost"] == cost]
        withfx = sum(1 for c in group if c["effects"])
        vals = sorted(c["damage"] * max(1, c["hits"]) + c["block"]
                      + effect_value(c["effects"]) for c in group)
        print(f"  {cost:<5}{len(group):>5}{withfx:>7}{vals[len(vals) // 2]:>6}"
              f"{f'{vals[0]}~{vals[-1]}':>12}{BUDGET[cost]:>6}")

    if problems:
        print("\n!! 自检失败：")
        for p in problems:
            print("   " + p)
        sys.exit(1)
    print("\n自检通过。")


if __name__ == "__main__":
    main()
