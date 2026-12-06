"""Spire effects for the floor, personal, synchronized, and generated pages."""

from page_rules import Rule, use, hit, win, roll


def start(action, amount=1, target="Self", **kwargs):
    return Rule("Start", action, amount, target, **kwargs)


def end(action, amount=1, target="Self", **kwargs):
    return Rule("End", action, amount, target, **kwargs)


def kill(action, amount=1, target="Self"):
    return Rule("Kill", action, amount, target)


def spell(number):
    return [use("AbnormalitySpell", number)]


CARD_RULES = {
    "egoDummy": (),
    "schorchedArea": (),
    "snowwhiteArea": (),
    "bloodEgo": [hit("PurgeBuffs")],
    "heartEgo": [use("SacrificeHp", 50), use("TempStrength", 3, "Allies", delay=1)],
    "pinochioego": [use("HandTax", 1, delay=1)],
    "silentEgo": [hit("RandomAfflictions", 1, "RandomEnemy")],
    "murderEgo": (),
    "helperEgo": (),
    "singingMachineEgo": [hit("HarmonyCost", target="Ally"), kill("TempStrength", 3, "Allies")],
    "buterflyEgo": (),
    "freischutzEgo2": [use("Synchronize", 1)],
    "redshoesEgo": [start("PreserveBleed", 1, "Enemies")],
    "latitiaAreaEgo": (),
    "blackSwanAreaEgo": (),
    "cardPowerDown4target": [start("Paralyze", 4, "Enemy")],
    "hateEgo": (),
    "greedEgo": (),
    "wrathEgo": [use("SelfDamage", 7), use("TempStrength", 3)],
    "voidEgo": [use("RandomAfflictions", 3, "Enemies", condition="EmptyHand"),
                use("Bind", 4, "Enemies", condition="EmptyHand"),
                use("Paralyze", 3, "Enemies", condition="EmptyHand", delay=1)],
    "redHoodEgo": [use("Synchronize", 2)],
    "wolfEgo": (),
    "nothingEgo": [hit("LifeSteal", 100, "Self")],
    "wizardEgoDice": [use("BorrowedLife", 1, delay=1)],
    "bigBirdEgo": [start("PowerSeal", 1, "Enemies")],
    "smallBirdEgo": [use("DiscountRandom", 2)],
    "bossBirdSecondEgo": [use("PageBonus", 9, condition="LowHealth", threshold=50)],
    "clockEgo": [use("Tempo", 3, delay=1)],
    "oneBadManyGoodEgo": [use("Heal", 15, "Allies"), use("Steady", 6, "Allies")],
    "whiteNightEgo": [use("Synchronize", 3)],
    "shyaoAreaStrength": [use("TempStrength", 3, delay=1), use("TempDexterity", 3, delay=1)],
    "kaliArea": (),
    "angela_final_ego": [use("FinalRevelation")],
    "cancelChangeEgo": [use("EndSynchronization")],
    "energy1": [use("Energy", 1)],
    "energy2": [use("Energy", 2)],
    "whiteNightCard1": [start("TempStrength", 2, "Allies")],
    "whiteNightCard2": [start("Heal", 7, "Allies"), start("Steady", 4, "Allies")],
    "whiteNightArea": [use("HealPerOpponent", 8)],
    "protection1friend": [use("Guard", 3, "Allies", delay=1)],
    "pinocchio": [start("ReadOpponent", 10)],
    "orchestra_emotion": spell(1100006),
    "magicalgirl_emotion_nihil": spell(1100011),
    "silence_emotion_silence": spell(1100012),
    "silence_emotion_haste": spell(1100013),
    "ozma_forgotten": spell(1100014),
    "oz_emerald": spell(1100015),
    "oz_control": spell(1100016),
    "emotion_small_beak": spell(1100017),
    "emotion_martyr": spell(1100018),
    "emotion_bless": spell(1100019),
    "emotion_bless_upgraded": spell(1100020),
    "Wizard_potion": spell(1100023),
    "Wizard_poket": spell(1100024),
    "Wizard_heart": spell(1100025),
    "Wizard_home": spell(1100026),
    "Wizard_change": spell(1100027),
}

DIE_RULES = {
    "schorchedAreaDice": [hit("Burn", 7)],
    "teddyEgo": [win("Interrupt", target="Enemy")],
    "fairy_ego": [roll("RepeatChance", 5), hit("Heal", 3, "Self")],
    "vulnerable5atk": [hit("Fragile", 5, delay=1)],
    "snowwhiteAreaDice": [hit("Bind", 1)],
    "voidEgoDice": (),
    "damage5atk": [hit("TrueDamage", 7)],
    "snowqueenEgoDice": [hit("Bind", 2, delay=1), hit("Weak", 1, delay=1)],
    "murderDice1": [hit("StaggerPercent", 12)],
    "murderDice2": [hit("StaggerPercent", 50)],
    "helperDice": [hit("Bleed", 3, delay=1)],
    "singingMachineDice": [roll("RepeatChance", 2)],
    "buterflyDice": [roll("Repeat", 7), hit("FuneralEcho", 3)],
    "shyLookEgoDice": [roll("DieBonus", 12, condition="EnemyStaggered")],
    "redshoesEgoDice1": [hit("Bleed", 3)],
    "redshoesEgoDice2": [roll("BleedBonus", 2)],
    "spiderBudEgoDice": [hit("Bind", 3, delay=1), hit("Weak", 3, delay=1), hit("Paralyze", 3, delay=1)],
    "latitiaEgoDice": [hit("GiftTrap", 2)],
    "blackSwanEgoDice1": [hit("Brittle", 2)],
    "blackSwanEgoDice2": [hit("Bind", 3, delay=1), hit("Seal", 2, delay=1)],
    "universeDice": [hit("Stagger", 12)],
    "galaxyEgoDice": [hit("LifeSteal", 60, "Self")],
    "porccubusEgoDice": [roll("EnemyEmotion", 2)],
    "porccubusEgoDice2": [roll("Repeat", 2), hit("Bleed", 3, delay=1)],
    "aliuneEgoDice": [hit("TrueDamage", 9, condition="EnemyStaggered")],
    "orchestraEgoDice1": [hit("Seal", 2, delay=1)],
    "orchestraEgoDice2": [hit("Bind", 6, delay=1)],
    "orchestraEgoDice3": [hit("Weak", 2), hit("Paralyze", 2)],
    "hateEgoDice": [hit("Mark", 3)],
    "despairEgoDice": [hit("Seal", 2, delay=1)],
    "greedEgoDice": [hit("Energy", 1, "Self"), hit("TempStrength", 2, "Self", delay=1)],
    "wolfEgoDice1": [roll("BankRolls", 4)],
    "wolfEgoDice2": [roll("ReleaseRolls")],
    "mountainEgoDice": [hit("Weak", 2), hit("Paralyze", 2)],
    "nosferatuEgoDice": [hit("Heal", 6, "Self"), hit("TempStrength", 2, "Self", delay=1),
                         hit("TempStrength", 1, "Enemy", delay=1), hit("Bleed", 6, delay=1)],
    "nothingEgoDice": [hit("Bleed", 10, delay=1)],
    "scarecrowEgoDice": [roll("AllyBonus", 4)],
    "lumberjackEgoDice1": [win("LastBonus", 3)],
    "bleeding3atk": [hit("Bleed", 4, delay=1)],
    "homeEgo": [hit("TeamEnergyOnce", 2, "Self")],
    "ozmaEgoDice": [hit("TeamDrawOnce", 1, "Self")],
    "cryingChildAreaDice": (),
    "longBirdEgo": [hit("MaxHpDamage", 10)],
    "bossBirdFirstEgoDice": [hit("Paralyze", 2, delay=1)],
    "bossBirdSecondEgoDice": [roll("Multiply", 50, condition="EnemyLowHealth", threshold=50)],
    "bloodyTreeEgoDice": [hit("Seal", 3, delay=1)],
    "clockEgoDice": [win("WorsenIntent", 4, "Enemy")],
    "blueStarEgoDiceRemake": [hit("TrueDamage", 12, condition="SteadyOwner"),
                             hit("Stagger", 12, condition="SteadyOwner")],
    "shyaoDebufDice": [hit("Weak", 2, delay=1), hit("Paralyze", 2, delay=1)],
    "burn1AreaEachDice": [hit("Burn", 3)],
    "shyaoBurnAreaDice": [hit("Burn", 9)],
    "kaliAreaDice": [hit("Bleed", 6, delay=1)],
    "rudolphDice": [hit("Stagger", 9)],
    "matanEgoDice1": [hit("Seal", 2, delay=1)],
    "powerUpNext2pw": [win("NextBonus", 3)],
    "powerDownNext2pwTarget": [win("WorsenIntent", 2, "Enemy")],
    "vulnerable1atk": [hit("Fragile", 1, delay=1)],
    "bleeding1atk": [hit("Bleed", 2, delay=1)],
    "disarm1atk": [hit("Paralyze", 2, delay=1)],
    "weak1atk": [hit("Weak", 1, delay=1)],
    "break2atk": [hit("Stagger", 6)],
}

COSTS = {
    910008: 1, 910014: 3, 910015: 1, 910031: 1, 910041: 2, 910050: 3,
    9910020: 0, 920002: 2, 920102: 2, 920204: 2, 1100006: 2, 1100015: 2,
    1100016: 2, 1100019: 1, 1100020: 1,
}

FIXED_DICE = {
    910003: [6, 13], 910014: [5], 910015: [8], 910025: [8, 10, 12], 910031: [10],
    910032: [8, 25], 910050: [12, 12], 9910014: [9, 11, 13], 910117: [2],
    920003: [10], 920201: [11], 920204: [11, 11, 15],
}
