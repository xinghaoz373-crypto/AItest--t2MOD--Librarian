"""把原作的书页、骰子脚本翻译为尖塔结算。这里只有改编规则和数值。"""
from dataclasses import dataclass
import re


@dataclass(frozen=True)
class Rule:
    when: str
    action: str
    amount: int = 1
    target: str = "Self"
    delay: int = 0
    repeat: int = 1
    condition: str = "Always"
    threshold: int = 0


def use(action, amount=1, target="Self", *, delay=0, repeat=1, condition="Always", threshold=0):
    return Rule("Use", action, amount, target, delay, repeat, condition, threshold)


def start(action, amount=1, target="Self", *, condition="Always", threshold=0):
    return Rule("Start", action, amount, target, 0, 1, condition, threshold)


def hit(action, amount=1, target="Enemy", *, delay=0, repeat=1, condition="Always", threshold=0):
    return Rule("Hit", action, amount, target, delay, repeat, condition, threshold)


def win(action, amount=1, target="Self", *, delay=0, condition="Always", threshold=0):
    return Rule("Win", action, amount, target, delay, 1, condition, threshold)


def lose(action, amount=1, target="Self"):
    return Rule("Lose", action, amount, target)


def roll(action, amount=1, *, condition="Always", threshold=0):
    return Rule("Roll", action, amount, condition=condition, threshold=threshold)


def discarded(action, amount=1, target="Self", *, delay=0):
    return Rule("Discard", action, amount, target, delay)


def spent(when, kind, cost, action, amount, target="Self"):
    return [when("Spend" + kind, cost, "Self"),
            when(action, amount, target, condition="Spent", threshold=cost)]


# 通用原作脚本中的数字和触发后缀仍由数据决定。中文解释由游戏端按结算规则生成。
STATUS_DICE = {
    "bleeding": ("Bleed", 1),
    "burn": ("Burn", 0),
    "vulnerable": ("Fragile", 1),
    "paralysis": ("Paralyze", 1),
    "binding": ("Bind", 1),
    "disarm": ("Brittle", 1),
    "weak": ("Weak", 1),
    "fairy": ("Spirit", 0),
    "smoke": ("Smoke", 0),
}
TIMING_SUFFIX = {"atk": "Hit", "pw": "Win", "pl": "Lose", "dfn": "Defend"}


SETTINGS = {
    "exhaust": ("Exhaust",),
    "limit1": ("Exhaust",),
    "argaliaDistortedArea": ("TurnThree", "Exhaust"),
    "bremenArea": ("TurnThree", "Exhaust"),
    "eileenArea": ("TurnThree", "Exhaust"),
    "elenaNewArea": ("TurnThree", "Exhaust"),
    "oswaldArea": ("TurnThree", "Exhaust"),
    "plutoArea": ("TurnThree", "Exhaust"),
    "blackSilenceSpecial": ("Furioso",),
    "estherCard": ("BladeStage",),
    "gloriaCard": ("BladeStage",),
    "hubertCard": ("BladeStage",),
    "fixedCost": ("FixedCost",),
    "rolandDrawUtil": ("FixedCost",),
    "limit1_goldan": ("Exhaust", "CounterOnly"),
    "limit3": ("Fabric",),
    "nodice": ("CounterOnly",),
    "maximCard": ("ChargeGate",),
    "myoCard": ("ChargeGate",),
    "nicolaiCard2": ("ChargeGate",),
    "rudolphCard": ("ChargeGate",),
    "philipArea": ("Ethereal", "Exhaust"),
    "philipEgo": ("EmotionGate",),
    "thumbBullet1": ("Ammo", "Exhaust"),
    "thumbBullet2": ("Ammo", "Exhaust"),
    "thumbBullet3": ("Ammo", "Exhaust"),
    "costDown1emotion3": ("EmotionDiscount",),
    "costDown1self": ("CombatDiscount",),
    "costDownAndPowerUp": ("InjuryDiscount",),
    "costdown": ("CopyDiscount",),
    "costdecrease1allcardExhaust": ("Exhaust",),
    "powerUp1speed6exhaust": ("Exhaust",),
    "powerUp2speed6exhaust": ("Exhaust",),
    "yanSword": ("EnergyMaxCost",),
    "negatePower": ("Unmodified",),
    "gréta": (),
}


# 补全数字脚本之外的行为，包括书页、各颗骰子及其时序。
SPECIAL = {
    "AddBullet1AndDraw": [use("Ammo", 1), use("Draw", 1)],
    "AddBullet2": [use("Ammo", 2)],
    "addRecoverHp3Atkalldice": [hit("Heal", 3, "Self")],
    "allyBuf": [start("Guard", 2, "Ally"), start("Tempo", 2, "Ally"), start("TempStrength", 1, "Ally")],
    "argaliaChangeVibrate": [hit("SetTremor", 4)],
    "argaliaDistortedArea": [use("Create", 707001)],
    "argaliaDistortedDice1": [hit("Tremor", 3)],
    "argaliaDistortedDice2": [roll("Multiply", 50, condition="PreviousHit"), hit("Stagger", 10)],
    "argaliaDownWithCond": [hit("Tremor", -1, condition="EnemyTremor", threshold=6)],
    "argaliaVibrateUp2": [hit("Tremor", 2)],
    "awlofnight1": [use("SpeedDamage", 2)],
    "badaCardRemake": spent(use, "Charge", 4, "PageBonus", 3),
    "binahShockwaveDice1": [win("Stagger", 6, "Enemy")],
    "binahShockwaveDice2": [hit("Weak", 1)],
    "blackSilenceSpecialDice": [win("Interrupt", target="Enemy"), win("Stagger", 18, "Enemy")],
    "bleeding3atkTwoRound": [hit("Bleed", 3, delay=1, repeat=2)],
    "bleedingPlus": [start("BleedBoost", 2)],
    "bleedingSlash1thisRound": [start("SlashBleed", 2)],
    "bleedingXsmoke": [hit("BleedFromSmoke", 2, delay=1)],
    "breakChargeRemake": spent(hit, "Charge", 2, "Stagger", 18, "Enemy"),
    "breakdmgbyselfbreak": [hit("Stagger", 24)],
    "breakDmg2thisRoundHit": [start("BluntStagger", 6)],
    "bremen_chorus_atk": [hit("Paralyze", 1, delay=1)],
    "bremen_special_atk": [hit("Draw", 1, "Self")],
    "bremenCard": [start("TempStrength", 2, "Allies")],
    "burn1atk2times": [hit("Burn", 3)],
    "burnAll": [hit("Burn", 3, "Enemies")],
    "burnBoth": [hit("Burn", 3), hit("Burn", 2, "Self")],
    "burnPlus": [start("BurnBoost", 2)],
    "burnSpread": [hit("Burn", 3, "Enemies", condition="EnemyBurn", threshold=4), hit("Burn", 2)],
    "cardPowerDown1targetHighlander": [start("Paralyze", 2, "Enemy", condition="Unique")],
    "cardPowerDown2target": [start("Paralyze", 2, "Enemy")],
    "carnival": [hit("Create", 401007, "Self"), hit("Guard", 3)],
    "charge2pl": [lose("Charge", 2)],
    "chargeDestroy": spent(win, "Charge", 2, "Paralyze", 3, "Enemy"),
    "chargeDestroyDesc": [],
    "chargeEnergy": spent(use, "Charge", 4, "Energy", 3),
    "chargeProtection": [
        use("SpendCharge", 2),
        use("Guard", 2, "Allies", repeat=2, condition="Spent", threshold=2),
    ],
    "clashPowerUp": [start("SelfDamage", 4), start("PageBonus", 4)],
    "clockEgoDice": [win("Paralyze", 2, "Enemy")],
    "contract1": [use("Contract", 1)],
    "contract2": [use("Contract", 2)],
    "contract3": [use("Contract", 3)],
    "contract4": [use("Contract", 4)],
    "contract5": [use("Contract", 5)],
    "copyMostCost": [use("CopyHighest")],
    "costdecrease1allcardExhaust": [use("HandDiscount", 1)],
    "cryingChildAreaDice": [hit("Burn", 2), win("Stagger", 5, "Enemy")],
    "debufHalf": [start("Cleanse"), start("Guard", 2)],
    "debufsSmoke": [hit("Paralyze", 2, delay=1, condition="EnemySmoke", threshold=7),
                   hit("Weak", 1, delay=1, condition="EnemySmoke", threshold=7)],
    "deerCard": [use("SelfDamage", 3), use("Charge", 2)],
    "deerDice": spent(hit, "Charge", 3, "Stagger", 24, "Enemy"),
    "discard1": [use("DiscardLow")],
    "discard2draw1": [use("DiscardLow", 2), use("Draw")],
    "discard4bullet": [use("DiscardAmmo", 4), use("DiscardBonus", 3)],
    "discard_lowest": [use("DiscardLow")],
    "discardall": [use("DiscardAll"), use("DiscardBonus", 2)],
    "discardAllAndPower2": [use("DiscardAll"), use("PageBonus", 3)],
    "discardAllEnergy1": [discarded("Energy", 1, "Allies")],
    "discardAndEnergy": [use("DiscardLow"), use("Energy", 2)],
    "discardRandomAndEnergy": [use("DiscardRandom"), use("Energy")],
    "dmgUp1thisRound": [start("TempStrength", 1)],
    "dmgUpbybleedingbuf": [roll("BleedBonus", 1)],
    "dmgUpFriend3": [use("TempStrength", 2, "Allies", delay=1)],
    "downgradeNext1pw": [win("Paralyze", 1, "Enemy")],
    "draw1CardAndHighlanderEnergy": [use("Draw"), use("Energy", 2, condition="Unique")],
    "drawAndEnergy": [use("Energy"), use("Draw")],
    "drawCard": [use("Draw")],
    "drawCard3highlander": [use("Draw", 3, condition="Unique")],
    "drawCardWarp": [use("Tempo", 1, delay=1)] + spent(use, "Charge", 3, "Draw", 2),
    "drawDiscard": [discarded("Draw", 2)],
    "drawSmoke": [hit("Draw", 2, "Self", condition="EnemySmoke", threshold=3)],
    "elenaAreaDice": [hit("LifeSteal", 50, "Self")],
    "elenaNewAreaDice": [hit("Heal", 3, "Self")],
    "endurance1emotion": [use("TempDexterity", 1, delay=1),
                         use("TempDexterity", 1, delay=1, condition="Emotion", threshold=3)],
    "energy1atkAndHp": [hit("Energy", 1, "Self", condition="LowHealth", threshold=25)],
    "energy1paralysis1": [use("Energy"), use("Paralyze", 1, delay=1)],
    "energy3AndDraw1": [use("Energy", 3), use("Draw")],
    "energyAndCharge": [use("Energy"), use("Charge", 3)],
    "energySmoke": [use("Energy"), use("Smoke", 2)],
    "energySmoke2": [use("Energy", 2), use("Smoke", 2)],
    "estherDice": [hit("EchoDamage", 150), hit("Stagger", 20)],
    "fairy3atkCard": [hit("Spirit", 3)],
    "fireIlsum": [use("DiscardCopies"), use("Draw", 1, condition="Discarded"),
                  use("CopyFirstDie", 1, condition="Discarded")],
    "forbidCardAtk": [hit("Paralyze", 2, delay=1)],
    "forbidReuseDice": [lose("Paralyze", 2, "Enemy")],
    "gainNegative1": [use("Emotion", 3)],
    "gainPositive1": [use("Emotion", 2)],
    "gloriaDice": [hit("Weak", 1)],
    "greta_destroyDice": [win("Interrupt", 1, "Enemy"), lose("SkipDice", 1)],
    "greta_dmgUpbybleedingbufatk": [roll("BleedBonus", 1)],
    "gyeongmiRemake": [use("BorrowAttack")],
    "hanaDiscardDraw": [use("DiscardRandom"), use("Draw", 2, delay=1)],
    "hanaPassive1": [use("Trigram", 1)],
    "hanaPassive2": [use("Trigram", 2)],
    "hanaPassive3": [use("Trigram", 3)],
    "hanaPassive4": [use("Trigram", 4)],
    "hanaQuick": [use("Tempo", 2, delay=1)],
    "hanaSpecial": [use("InvokeTrigram")],
    "handCountDmgUp": [use("HandBonus", 1), use("DiscardAll")],
    "hubertDice": [hit("Weak", 1, delay=1), hit("Bleed", 8, delay=1)],
    "increaseMaxLast2pw": [win("LastBonus", 3)],
    "indexRelease1": [use("CreateFree", 605009)],
    "indexRelease2": [use("CreateFree", 605010)],
    "jaeheonPassive": [use("PuppetThread")],
    "kali": [Rule("End", "Followup", 2, "Enemy")],
    "kaliAttackBuf": [hit("TempStrength", 3, "Self", delay=1)],
    "kaliEgoAwaken": [use("Energy", 2), use("RedMist", 4)],
    "kaliNormalAttackH": [Rule("End", "Energy", 2, condition="TotalDamage", threshold=8),
                          Rule("End", "DiscountCopies", condition="TotalDamage", threshold=8)],
    "kaliNormalAttackJ": [Rule("End", "Draw", condition="TotalDamage", threshold=8),
                          Rule("End", "DiscountCopies", condition="TotalDamage", threshold=8)],
    "kaliNormalAttackZ": [Rule("End", "Draw", condition="TotalDamage", threshold=8),
                          Rule("End", "DiscountCopies", condition="TotalDamage", threshold=8)],
    "kurokumo": [],
    "lifeInsuranceAreaAtk": [hit("Heal", 2, "Self"), hit("Brittle", 2, delay=1),
                             hit("Bind", 2, delay=1), hit("Weak", 2, delay=1)],
    "light1smoke3atk": [hit("Energy", 1, "Self"), hit("Smoke", 3)],
    "liuBurnDice": [hit("EmotionBurn")],
    "liuUnique": [use("EmotionBonus", 2)],
    "lowelDice": [hit("Burn", 4)],
    "lowelonly": [use("CreateFreeNext", 601014), use("SkipDice")],
    "myoDice1": [win("Tremor", 2, "Enemy")],
    "myoDice2": [roll("DieBonus", 10, condition="Focused")],
    "nextCostDown": [use("Draw", 4), use("Energy", 2), use("HandDiscount", 1, delay=1)],
    "nicolaiDice1": [win("Interrupt", target="Enemy"), lose("SkipDice")],
    "nicolaiDice2": [roll("Multiply", 60, condition="Marked"), hit("Stagger", 10)],
    "oswald_break8areaatk": [hit("Stagger", 22)],
    "otherAlly2protection2": [use("Guard", 3, "Allies", delay=1)],
    "otherAlly2strength1thisRound": [start("TempStrength", 1, "Allies")],
    "paralysis5bleeding3atk": [hit("Paralyze", 5, delay=1), hit("Bleed", 5, delay=1)],
    "penetrateup1recoverplayerpoint1": [start("PierceBoost", 2), start("Energy", 1)],
    "penetrateUp2thisRound": [start("PierceBoost", 3)],
    "philipSpecial": [use("CreateFreeNext", 705022, condition="Emotion", threshold=3),
                       use("Burn", 3, "Enemies", delay=1, condition="Emotion", threshold=3)],
    "pierre": [hit("HealFromBleed", 1, "Self")],
    "plutoCard": [discarded("Energy")],
    "power3costCharge": spent(use, "Charge", 3, "PageBonus", 4),
    "power_2": [use("PageBonus", -2)],
    "powerDouble": [roll("DoubleStrength")],
    "powerDown1target": [roll("Pressure", 2)],
    "powerDown2targetDfn": [roll("DieBonus", 3, condition="EnemyDefends")],
    "powerDown3targetDfn": [roll("DieBonus", 5, condition="EnemyDefends")],
    "powerDown2thisRound": [start("TempStrength", -2), start("TempDexterity", -1)],
    "powerDown3thisRound": [start("TempStrength", -3), start("TempDexterity", -2)],
    "powerDownAndEnergy": [use("Energy"), use("PageBonus", -2)],
    "powerDownNext2pwTarget": [win("Paralyze", 2, "Enemy")],
    "powerDownNext2pwTargetHighlander": [win("Paralyze", 2, "Enemy", condition="Unique")],
    "powerPerHand": [roll("HandBonus", 1)],
    "powerUp1highlander": [use("PageBonus", 2, condition="Unique")],
    "powerUp1Hp": [use("PageBonus", 3, condition="LowHealth", threshold=25)],
    "powerUp1speed6exhaust": [use("PageBonus", 3, condition="Fast", threshold=5)],
    "powerUp1targetHp50": [roll("DieBonus", 4, condition="EnemyLowHealth", threshold=50)],
    "powerUp1targetParalysis": [roll("DieBonus", 3, condition="EnemyParalyzed")],
    "powerUp2fullCard": [use("PageBonus", 4, condition="HandSize", threshold=6)],
    "powerUp2smoke": spent(use, "Smoke", 2, "PageBonus", 4),
    "powerUp2speed6": [use("PageBonus", 4, condition="Fast", threshold=5)],
    "powerUp2speed6exhaust": [use("PageBonus", 4, condition="Fast", threshold=5)],
    "powerUpDice4highlander": [roll("DieBonus", 7, condition="Unique")],
    "powerUpNext1pw": [win("NextBonus", 2)],
    "powerUpNext2pl": [lose("NextBonus", 4)],
    "powerUpNext2pw": [win("NextBonus", 4)],
    "protection3friendThisRound": [use("Guard", 4, "Allies")],
    "protection3start": [start("Guard", 4)],
    "punchDraw": [use("FetchCopies", 3, delay=1)],
    "purpleAreaDice1": [hit("TrueDamage", 5)],
    "purpleAreaDice2": [hit("Stagger", 15)],
    "purpleAreaDice3": [hit("Bleed", 5, repeat=2), hit("Fragile", 2, repeat=2)],
    "purpleSpecialDice": [use("ExploitDefense", 4)],
    "quick1discard": [discarded("Tempo", 2, delay=1)],
    "reBurnAttackCard": [use("Burn", 2), use("DiscountNamed", 508010)],
    "repeat3": [roll("Repeat", 2)],
    "resistance1atk": [hit("Guard", 2, "Self")],
    "resonanceControl": [start("TuneResonance")],
    "rhinoCard": [start("Guard", 3)],
    "rudolphDice": [hit("Stagger", 18)],
    "ruru2": [hit("SelfDamage", 2, "Self"), hit("Burn", 4)],
    "sakura": [use("DiscardRandom", 4, condition="HandSize", threshold=4),
               use("PageBonus", 6, condition="Discarded", threshold=4)],
    "sealTargetAtk": [hit("Seal", 1, delay=1)],
    "selfbleeding1": [use("Bleed", 1, delay=1)],
    "selfbleeding1energy1": [use("Energy"), use("Bleed", 1, delay=1)],
    "selfbleeding3powerup2": [use("Bleed", 2), use("PageBonus", 4)],
    "selfbleeding5powerup3": [use("Bleed", 3), use("PageBonus", 6)],
    "selfstunwithabil": [use("CreateFree", 616007), use("LoseEnergy", 2),
                        use("TempStrength", 4, delay=1), use("SkipDice")],
    "Seven_Engagement": [use("CreateFree", 511005)],
    "Seven_EnGarde": [use("TempStrength", 2, delay=1), use("TempStrength", 1, "Enemy", delay=1)],
    "Seven_Fleche": [win("Stagger", 12, "Enemy"), win("Fragile", 1, "Enemy", delay=1)],
    "shyaoDice1": [hit("Burn", 5)],
    "shyaoSelfBurn": [start("Quench", 10), start("Guard", 3)],
    "smoke2selfsmoke1atk": [hit("Smoke", 2), hit("Smoke", 1, "Self")],
    "smoke3atkparalysis3atkbytagetsmoke5": [hit("Smoke", 4),
                                           hit("Paralyze", 3, delay=1, condition="EnemySmoke", threshold=5)],
    "smokeOnly1": [use("Draw", 2)],
    "smokePowerUp": [use("PageBonus", 3, condition="EnemySmoke", threshold=2)],
    "smokeSelf4draw": [use("Smoke", 4), use("Draw", 2)],
    "strength1friendKill": [Rule("Kill", "TempStrength", 2, "Allies", 1)],
    "sweeperOnly": [hit("Heal", 2, "Self")],
    "sweeperOnlyDice": [roll("RepeatChance", 3)],
    "sweeperUnique": [use("Tenacity", 4)],
    "Sword_getbonecuttingcardpl": [lose("CreateFree", 512006)],
    "tanyaOnlyCardDice": [win("Paralyze", 5, "Enemy")],
    "tanyaSpeed": [use("PageBonus", 6, condition="Faster")],
    "thumbBullet1": [hit("Fragile", 2), discarded("AmmoBuff", 1)],
    "thumbBullet2": [hit("Paralyze", 2), discarded("AmmoBuff", 2)],
    "thumbBullet3": [hit("Burn", 4), discarded("AmmoBuff", 3)],
    "tomerry1": [use("PageBonus", 5, condition="LowHealth", threshold=30)],
    "tomerry2": [use("SelfDamage", 6), use("PageBonus", 6)],
    "uniteAttack": [use("Formation", 1)],
    "uniteDefense": [use("Formation", 2)],
    "unitePower": [use("Formation", 3)],
    "upgradeNext2atk": [hit("NextBonus", 4, "Self")],
    "usett_adddice": [Rule("End", "GuardFollowup", 1, "Enemy")],
    "usett_eye": [hit("Guard", 3, "Allies", delay=1)],
    "vibrateActivatePlayer": [use("ResonanceBonus", 5)],
    "vibrateAddition": [Rule("End", "Draw", 2, condition="Resonated")],
    "vibrateAdditionEnergy": [Rule("End", "Draw", 1, condition="Resonated"),
                              Rule("End", "Energy", 1, condition="Resonated")],
    "voidEgoDice": [hit("Seal", 2), hit("Stagger", 20)],
    "vulnerable1atkTwoRound": [hit("Fragile", 2, delay=1, repeat=2)],
    "warpOvercharge": [use("Charge", 10), use("EnergyDebt", 1)],
    "warpSkill": [use("EmptyCharge", 1), use("WarpBonus")],
    "warpSkillDice": [roll("DieBonus", 7, condition="Spent", threshold=10)],
    "weakDisarmBinding1atk": [hit("Weak", 1, delay=1), hit("Brittle", 1, delay=1), hit("Bind", 1, delay=1)],
    "yanAreaDice": [hit("Corrosion", 3)],
    "yanInstantEnergy": [use("Energy", 3), use("EnergyDebt", 3)],
    "yanOnly1Dice": [hit("Corrosion", 3)],
    "yanOnly2Dice": [win("Seal", 1, "Enemy")],
    "yanSpecial2": [use("Directive")],
    "yujin": [roll("Boundary", 36)],
}


def translate(script):
    if not script:
        return []
    if script in SPECIAL:
        return SPECIAL[script]
    if script in SETTINGS:
        return []
    base_script = script.removesuffix("_pierre")
    m = re.fullmatch(r"(bleeding|burn|vulnerable|paralysis|binding|disarm|weak|fairy|smoke)(\d+)(atk|pw|pl)", base_script)
    if m:
        kind, amount, suffix = m.groups()
        action, delay = STATUS_DICE[kind]
        value = int(amount)
        if action == "Bleed":
            value += 1
        if action == "Burn":
            value += 1
        return [Rule(TIMING_SUFFIX[suffix], action, value, "Enemy", delay)]
    m = re.fullmatch(r"(energy|drawCard|recoverHp|recoverBreak|damage|break|warpCharge|charge|smokeSelf)(\d+)(atk|pw|pl|dfn)?", script)
    if m:
        kind, amount, suffix = m.groups()
        action, target, multiplier = {
            "energy": ("Energy", "Self", 1), "drawCard": ("Draw", "Self", 1),
            "recoverHp": ("Heal", "Self", 1), "recoverBreak": ("Steady", "Self", 1),
            "damage": ("TrueDamage", "Enemy", 1), "break": ("Stagger", "Enemy", 3),
            "warpCharge": ("Charge", "Self", 1), "charge": ("Charge", "Self", 1),
            "smokeSelf": ("Smoke", "Self", 1),
        }[kind]
        return [Rule(TIMING_SUFFIX[suffix] if suffix else "Use", action, int(amount) * multiplier, target)]
    m = re.fullmatch(r"(strength|endurance|quickness|protect|protection)(\d+)(friend|atk|pw)?", script)
    if m:
        kind, amount, suffix = m.groups()
        action = {"strength": "TempStrength", "endurance": "TempDexterity",
                  "quickness": "Tempo", "protect": "Guard", "protection": "Guard"}[kind]
        target = "Allies" if suffix == "friend" else "Self"
        return [Rule(TIMING_SUFFIX.get(suffix, "Use"), action, int(amount), target, 1)]
    m = re.fullmatch(r"(?:ally|otherAlly)(\d+)(strength|protection|recover)(\d+)(thisRound|atk)", script)
    if m:
        count, kind, amount, suffix = m.groups()
        action = {"strength": "TempStrength", "protection": "Guard", "recover": "Heal"}[kind]
        return [Rule("Start" if suffix == "thisRound" else "Hit", action, int(amount),
                     "Ally" if count == "1" else "Allies",
                     int(suffix == "atk" and kind == "strength"))]
    m = re.fullmatch(r"enemy(\d+)weak(\d+)thisRound", script)
    if m:
        return [start("Weak", int(m[2]), "RandomEnemy" if m[1] == "1" else "Enemies")]
    m = re.fullmatch(r"slashUp(\d+)thisRound", script)
    if m:
        return [start("SlashBoost", int(m[1]) + 1)]
    m = re.fullmatch(r"upgradeNext(\d+)pw", script)
    if m:
        return [win("NextBonus", int(m[1]) + 2)]
    raise ValueError(f"没有改编原作脚本 {script!r}")
