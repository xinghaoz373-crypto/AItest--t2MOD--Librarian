# T2Mod 开发日志

> **最后更新**: 2026-09-25
> **状态**: 卡牌 4 张 + 商店遗物「连续切割」已注册；4 张卡牌均有横版卡面（`.ctex`）、能力「不祥之力」+ 遗物「连续切割」均有图标（`.ctex`）；连续切割为「手中同名卡牌减费（棘轮·只降不升，每回合重置）」；已修复 raw `.png` 无法加载的 BUG
>
> **2026-09-25 补充**: 司书角色以**骨架版**重建（零自制美术 / 自建专属卡池），角色与卡池的注册
> 机制已彻底查清 —— 见 §19。**代码已部署，但尚未实机验证**（验证时 Steam 被占用，游戏起不来）。
>
> **2026-09-23 补充**: 开发工具链已建好（`CLAUDE.md`、两个 skill、两条 hookify 规则、权限白名单、git 仓库）。见下方「开发工具链」一节。

---

## 项目概述

为 STS2 (Slay the Spire 2) 开发自定义卡牌模组，包含 4 张卡牌和 1 个能力。

**STS2 版本**: Godot 4.5.1, BaseLib v3.3.5

---

## 已完成内容

### 卡牌 (Cards/) — 共 4 张（均有横版卡面 `*_card.ctex`）

| 文件 | 类名 | 说明 |
|------|------|------|
| `ContinuousSlash.cs` | `ContinuousSlashCard` | 连续切割 — 手中每有一张同名卡牌，此牌费用减 1（棘轮·只降不升，每回合重置） |
| `OminousForce.cs` | `OminousForceCard` + `EnergyDebtPower` | 不祥之力（能力含图标 `ominous_force_power.ctex`） |
| `CalmMindCard.cs` | `CalmMindCard` | **平心静气** — 5(→7) 伤害 + 选牌丢弃 + 下回合抽2张 |
| `CloneCopy.cs` | `CloneCopyCard` | **克隆复制** — 伤害+格挡+复制最高费牌入弃牌堆，消耗 |

### 遗物 (Relics/) — 共 1 个

| 文件 | 类名 | 说明 |
|------|------|------|
| `ContinuousSlashRelic.cs` | `ContinuousSlashRelic` | **连续切割**（商店遗物）— 获得时选择最多 5 张牌变为「连续切割」卡牌 |

### 删除内容 (2026-07-06)

- **角色**: `LibrarianEntry.cs` / `LibrarianCharacter` — 司书角色（已移除）
- **遗物**: `TransferPassiveRelic.cs` — 转移的被动（已移除）

### 注册 (ModEntry.cs)

```csharp
CustomContentDictionary.AddModel(typeof(ContinuousSlashCard));
CustomContentDictionary.AddModel(typeof(OminousForceCard));
CustomContentDictionary.AddModel(typeof(CalmMindCard));
CustomContentDictionary.AddModel(typeof(CloneCopyCard));
CustomContentDictionary.AddModel(typeof(EnergyDebtPower));
CustomContentDictionary.AddModel(typeof(ContinuousSlashRelic));
```

---

## 关键踩坑记录

### 1. DuplicateModelException（导致所有角色黑屏）

**原因**: `new IroncladCardPool()` / `new LibrarianCardPool()` 会在 ModelDb 中重复注册已存在的模型 ID。

**关键发现**:
- 所有游戏池类 (`IroncladCardPool`, `IroncladRelicPool`, `SharedPotionPool` 等) 都是 **sealed**，不能继承
- `CustomCardPoolModel` 子类会被 **BaseLib 自动扫描** 并注册到 ModelDb
- 在 `CharacterModel` 的 `CardPool`/`RelicPool`/`PotionPool` getter 中 `new` 池会导致第二次注册 → 崩溃
- 即使 `Lazy<T>` + `static` 也只能保证创建一次，但 BaseLib 的自动扫描会先于代码创建实例
- **DLL 中只要存在 `CustomCardPoolModel` 子类，即使不注册也会被 BaseLib 扫描到并注册**

**解决方案**: 使用 `ModelDb` 的泛型方法查找已有池实例，而非创建新实例：

```csharp
// ✅ 正确：查找已有实例
public override CardPoolModel CardPool => ModelDb.CardPool<IroncladCardPool>();
public override RelicPoolModel RelicPool => ModelDb.RelicPool<IroncladRelicPool>();
public override PotionPoolModel PotionPool => ModelDb.PotionPool<IroncladPotionPool>();

// ❌ 错误：创建新实例 → DuplicateModelException
public override CardPoolModel CardPool => new IroncladCardPool();
```

### 2. ModelDb API

`ModelDb` 位于 `MegaCrit.Sts2.Core.Models`，提供以下关键方法：

```csharp
static T CardPool<T>()         // 查找卡牌池
static T RelicPool<T>()        // 查找遗物池
static T PotionPool<T>()       // 查找药水池
static T Character<T>()        // 查找角色
static T GetById<T>(ModelId)   // 按 ID 查找
```

### 3. CharacterModel 抽象成员

`CustomCharacterModel` 继承自 `CharacterModel`，需要实现以下抽象成员：

```csharp
public override Color NameColor          // Godot.Color
public override CharacterGender Gender   // Neutral/Feminine/Masculine
public override int StartingHp
public override int StartingGold
public override CardPoolModel CardPool
public override RelicPoolModel RelicPool
public override PotionPoolModel PotionPool
public override IEnumerable<CardModel> StartingDeck
public override IReadOnlyList<RelicModel> StartingRelics
public override float AttackAnimDelay / CastAnimDelay
public override List<string> GetArchitectAttackVfx()
protected override CharacterModel? UnlocksAfterRunAs
```

### 4. RelicLoc 构造函数

`RelicLoc` (BaseLib v3.3.5) 使用**位置参数**，与文档中的命名参数不同：

```csharp
// ✅ 正确（位置参数）
new RelicLoc("名称", "#描述", "风味文字", [])

// ❌ 文档中的写法（不支持）
new RelicLoc(Name: "...", Description: "...", FlavorText: "...", Speaker: ...)
```

### 5. CustomRelicModel 构造函数

`CustomRelicModel` 在 BaseLib v3.3.5 中使用**无参构造函数**：

```csharp
// ✅ 正确
public MyRelic() : base() { }

// ❌ 文档中的写法（不支持）
public MyRelic() : base(tier: RelicTier.Common, ...) { }
```

### 6. CardSelectCmd 选牌 API（已完善 2026-07-06）

`FromHandForDiscard` 签名：
```csharp
Task<CardModel?> FromHandForDiscard(
    PlayerChoiceContext context,
    Player player,
    CardSelectorPrefs prefs,    // new CardSelectorPrefs() 即可
    Func<CardModel, bool> filter, // _ => true 允许所有
    AbstractModel source
)
```

`CardSelectorPrefs` 使用默认无参构造函数，`MinSelect` 等属性为只读。需要 `using MegaCrit.Sts2.Core.CardSelection;`。

### 7. AfterCardDiscarded 签名

```csharp
// RelicModel 虚方法
public override async Task AfterCardDiscarded(PlayerChoiceContext ctx, CardModel card)
```

需要两个参数，不是文档中的一个 `Card` 参数。

### 8. DuplicateModelException 深度分析（2026-07-06）

**根本原因**: `ConstructedCardModel` 构造函数**始终向 ModelDb 注册**，`autoAdd` 参数只控制是否加入奖励池，不控制 ModelDb 注册。加上 `[Pool]` 特性也会触发 BaseLib 扫描注册，`CustomContentDictionary.AddModel()` 再次注册，形成多重注册源。

**关键发现**:
- `autoAdd: false` 只阻止加入奖励池，**不阻止 ModelDb 注册**
- `[Pool(typeof(XxxPool))]` 特性 → BaseLib 扫描 DLL 时自动注册
- `CustomContentDictionary.AddModel()` → 显式注册
- `new CardClass()` 构造函数 → 无论 autoAdd 是什么都会注册
- 三选一即可，多重来源 = `DuplicateModelException`

**解决方案**: 
- 统一使用 `AddModel` 注册类型
- 所有卡牌 `autoAdd: false`
- `StartingDeck` / `StartingRelics` 中用 `ModelDb.GetById<T>()` 查找已注册实例，**绝不 `new`**

```csharp
// ✅ 正确：查找已有实例
ModelDb.GetById<CardModel>(new ModelId("CARD", "T2MOD-CONTINUOUS_SLASH_CARD"));

// ❌ 错误：创建新实例 → 必定重复注册
new ContinuousSlashCard()
```

### 9. ModelId 构造函数

`ModelId` 位于 `MegaCrit.Sts2.Core.Models`，构造函数签名：

```csharp
new ModelId(string type, string entry)
// type  = "CARD" | "RELIC" | "POWER" | "CHARACTER" | "EVENT" | "POTION"
// entry = "MODID-CLASS_NAME" (SCREAMING_SNAKE_CASE)
```

**注意**: `ModelId` 不支持从 string 隐式转换，必须显式构造。

### 10. CardSelectCmd.FromHandForDiscard

```csharp
Task<CardModel?> FromHandForDiscard(
    PlayerChoiceContext context,
    Player player,
    CardSelectorPrefs prefs,       // new CardSelectorPrefs() 即可
    Func<CardModel, bool> filter,  // _ => true 允许所有
    AbstractModel source           // this (卡牌自身)
)
```

`CardSelectorPrefs` 使用默认无参构造函数，`MinSelect` 等属性为只读。

### 11. 卡牌动态费用（手中同名卡牌减费）—— TryModifyEnergyCostInCombat（2026-09-19）

**场景**: 让卡牌费用随「手牌内容」动态变化（例如连续切割：手中每有一张同名卡牌，此牌费用减 1）。

**关键发现**:
- `CardModel : AbstractModel`，且卡牌本身是战斗钩子监听者——`CombatState.IterateHookListeners()` 会遍历所有牌堆中的卡牌
- 因此卡牌可以直接重写 `TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)` 实现纯动态费用
- 该钩子在 `EnergyCost.GetWithModifiers(CostModifiers.All)` 中被调用，同时作用于「显示的费用数字」和「实际扣除能量」，费用会随手牌变化自动刷新
- 只在 `card == this` 时生效（即每张卡只影响自己的费用），避免误改其他卡牌

```csharp
public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
{
    modifiedCost = originalCost;
    if (card != this || originalCost <= 0m)
        return false;

    int copies = CountOtherCopiesInHand();
    if (copies <= 0)
        return false;

    modifiedCost = Math.Max(0m, originalCost - copies);
    return true;
}
```

需要 `using MegaCrit.Sts2.Core.Models;`（`CardModel` 的命名空间）。

**棘轮·只降不升（2026-09-19 强化）**：上面的写法是「按当前手中同名数减费」，费用会随打出同名牌而回升。改为棘轮后，减费幅度取决于本场战斗同名牌同时在手的**历史最高值**（只增不减），因此费用只降不升。实现要点：

- **战斗全局共享状态**：所有同名卡需共享一个计数器，用 `ConditionalWeakTable<ICombatState, RatchetCounter>` 以战斗实例作弱键存储历史最高值（战斗结束 CombatState 被 GC 后条目自动清除，无泄漏）。
- `ICombatState` 命名空间为 `MegaCrit.Sts2.Core.Combat`；卡牌的 `CombatState` 属性在战斗内（牌处于战斗牌堆）返回 `_owner.Creature.CombatState`，与 `Hook.ModifyEnergyCostInCombat` 收到的实例一致，可作键。
- 减费公式：`reduction = 历史最高同名数 - 1`（N 张同名 → 每张减 N-1），与旧写法「`otherCopies = 当前总数 - 1`」对齐。
- `ConditionalWeakTable` 需要 `using System.Runtime.CompilerServices;`；`GetValue(key, _ => new Counter())` 保证每键只创建一次，避免 `GetOrCreateValue` 对私有嵌套类要求 public 无参构造。

**⚠️ 最终方案：棘轮每回合重置（2026-09-19）**：保留「回合内只降不升」，但计数器**每回合清零**——用 `ConditionalWeakTable<ICombatState, TurnRatchet>` 以战斗实例作弱键，值 `TurnRatchet { int Turn; int Max; }` 记（回合号 + 本回合最高同名数）。每次算费时读 `Owner.PlayerCombatState.TurnNumber`，回合号变了就 `Max = 0` 重新棘轮。这样：回合内打出同名牌费用不回升，但到新回合减费重新按当前手牌累计。

### 12. CardSelectCmd.FromHandForDiscard 真实签名 + 正确的弃牌写法（2026-09-19）

**重要勘误**: 之前的记录（#6、#10）把 `FromHandForDiscard` 的返回值写成了 `Task<CardModel?>`，**这是错的**。实际签名：

```csharp
Task<IEnumerable<CardModel>> FromHandForDiscard(
    PlayerChoiceContext context,
    Player player,
    CardSelectorPrefs prefs,         // 用 new CardSelectorPrefs(CardSelectorPrefs.DiscardSelectionPrompt, 1)
    Func<CardModel, bool>? filter,   // null = 允许所有
    AbstractModel source
)
```

它返回的是**选中的卡牌集合**（不是单张），且**只负责弹出选牌 UI，不负责真正丢弃**。正确用法参考原版 `Survivor`：

```csharp
var card = (await CardSelectCmd.FromHandForDiscard(
    ctx, player,
    new CardSelectorPrefs(CardSelectorPrefs.DiscardSelectionPrompt, 1),
    null, this
)).FirstOrDefault();

if (card != null)
    await CardCmd.Discard(ctx, card);
```

**平心静气曾经的 bug**: 旧代码用默认 `new CardSelectorPrefs()`（MinSelect/MaxSelect 都为 0）+ 忽略返回值，导致「只弹选牌、不丢弃」。已修复。

### 13. 卡牌复制进弃牌堆 + 消耗关键字（2026-09-19）

**场景**: 「克隆复制」——把一张卡的复制品加入弃牌堆，且自身消耗。

**关键发现**:
- **复制卡牌**: `card.CreateClone()`（`CardModel.CreateClone`）生成一张战斗内复制品，保留原卡费用/升级/数值，`_cloneOf` 指向原卡
- **加入牌堆**: `CardPileCmd.AddGeneratedCardToCombat(card, PileType.Discard, owner)` —— 只能加入**战斗牌堆**（Hand/Draw/Discard/Exhaust），且传入的卡**不能已有 Pile**（`CreateClone` 出来的卡满足此条件）
- **消耗关键字**: 没有 `WithExhaust()` 方法，用 `WithKeyword(CardKeyword.Exhaust)`；关键字会自动在卡面追加「消耗」文本，**描述里不要再手写**（参考 OminousForce 的 Retain 同理）
- **费用比较**: `card.EnergyCost.GetWithModifiers(CostModifiers.All)` 返回当前有效费用（含全局/局部增减，下限 0）；X 费卡（`CostsX`）会返回 0，属可接受的边缘情况
- **⚠️ 必须用 `CardCmd.PreviewCardPileAdd` 包裹**（2026-09-19 踩坑）：弃牌堆数量角标（`NCombatCardPile.AddCard`）只监听 `CardPile.CardAddFinished` 事件；而 `CardPileCmd.Add` → `AddInternal` 只发 `CardAdded`/`ContentsChanged`，**不发 `CardAddFinished`**。`CardAddFinished` 唯一由飞入动画 `NCardFlyVfx` 完成时调用 `InvokeCardAddFinished()` 触发，而该动画只有 `CardCmd.PreviewCardPileAdd(...)` 才会创建。漏掉它 → 牌进了弃牌堆但数量角标不 +1（原版 Anger/Turbo/Overclock 全都要包这一层）

```csharp
var highest = hand.Cards
    .Where(c => c != this)
    .OrderByDescending(c => c.EnergyCost.GetWithModifiers(CostModifiers.All))
    .FirstOrDefault();

if (highest != null)
{
    var clone = highest.CreateClone();
    // 返回 CardPileAddResult，交给 PreviewCardPileAdd 触发飞入动画 + 数量刷新
    CardCmd.PreviewCardPileAdd(await CardPileCmd.AddGeneratedCardToCombat(clone, PileType.Discard, Owner));
}
```

需要 `using System.Linq;`（`OrderByDescending`/`FirstOrDefault`）。

### 14. 商店遗物 + 牌变指定卡（2026-09-19）

**场景**: 商店遗物「连续切割」——获得时选择最多 N 张牌，变为指定的「连续切割」卡牌。

**关键发现**:
- **商店遗物 = `Rarity => RelicRarity.Shop`**，没有独立的 ShopRelicPool。`MerchantInventory.PopulateRelicEntries()` 每次固定刷一个 `RelicRarity.Shop` 稀有度遗物格，所以只需 `[Pool(typeof(SharedRelicPool))]` + `Rarity => RelicRarity.Shop` 即可只出现在商店。
- `RelicRarity` 枚举在 `MegaCrit.Sts2.Core.Entities.Relics` 命名空间（不是 `Models`）。
- **`CustomRelicModel` 构造函数只有 `bool autoAdd = true`**，没有 03 文档里的 `(tier, order, triggerGroup)` 构造；稀有度靠重写 `Rarity`，触发靠重写 `AfterObtained()`（无参）。
- **`RelicLoc` 是位置参数 record**：`new RelicLoc("名称", "#描述", "风味")`（03 文档的命名参数 `Name:/FlavorText:/Speaker:` 已失效）。
- **「获得时」效果**要同时置 `HasUponPickupEffect => true`（否则 `IsTradable` 判定错误，可被交易）。
- **选牌 + 变牌**：
  ```csharp
  public override async Task AfterObtained()
  {
      var cards = (await CardSelectCmd.FromDeckForTransformation(
          Owner,
          new CardSelectorPrefs(CardSelectorPrefs.TransformSelectionPrompt, 0, 5)  // min,max
      )).ToList();
      foreach (var card in cards)
          await CardCmd.TransformTo<ContinuousSlashCard>(card);  // 变指定类型，走 CreateCard<T>，不会 DuplicateModelException
  }
  ```
- `CardSelectorPrefs(LocString prompt, int min, int max)`：`(0, 5)` = 最多 5 张、可手动确认（`RequireManualConfirmation` 自动为 true）。
- **遗物图标需 .pck**：`PackedIconPath`/`BigIconPath` 走 `ResourceLoader.Load`（`res://` 资源），纯代码模组无 .pck 时无法加载自定义图标，只能用占位图。将来要图标需打包 .pck 并改 `has_pck: true`。

### 15. 卡图 + 遗物图标接入（.pck 打包 + 路径重写，2026-09-19）

**场景**: 给「连续切割」卡牌换卡图、给同名遗物换图标，图片来自用户提供的 webp（`Desktop\连续切割.webp`）。

**关键发现**:
- **卡图**: 重写 `CustomCardModel.CustomPortraitPath`（`public virtual string?`，默认 null）返回 `res://` 路径即可；BaseLib 补丁 `CustomCardPortraitPath` 会 `ResourceLoader.Load<Texture2D>(CustomPortraitPath, null, CacheMode 1)`。
- **遗物图标**: `RelicModel` 三个虚属性 —— `PackedIconPath`（`public virtual`，遗物栏/提示小图，`Icon => ResourceLoader.Load(PackedIconPath)`）、`BigIconPath`（`protected virtual`，详情大图）、`PackedIconOutlinePath`（`protected virtual`，描边）。自定义遗物直接 override 这三个即可（`RelicImageOverridePatch.AddOverride` 是给原版/角色遗物用的，自定义遗物不用）。
- **自定义图片必须打 .pck**：`res://` 资源在纯 DLL 模组里不存在，必须打包进 `<ModId>.pck` 并把 `has_pck` 改 `true`。

**Godot 4.5 PCK 二进制格式**（逆向 BaseLib.pck 得出，脚本生成 `T2Mod.pck` 时内联验证通过）:
- 头部 112 字节：`"GDPC"`(4) + `pack_version`=3(4) + `ver_major`=4/`minor`=5/`patch`=1(各4) + `pack_flags`=2 = PACK_REL_FILEBASE(4) + `file_base`(uint64，文件数据起始绝对偏移) + `dir_offset`(uint64，目录起始绝对偏移) + 72 字节零填充。
- 目录（在 `dir_offset`）: `file_count`(uint32)，每条: `path_len`(uint32，=路径长+补齐到 4 字节) + 路径字节(UTF-8，**不含 `res://` 前缀**) + 补齐零 + `offset`(uint64，相对 file_base) + `size`(uint64) + `md5`(16 字节，文件内容真实 MD5) + `flags`(uint32)。
- 绝对文件偏移 = `file_base + offset`；绝对目录偏移 = `dir_offset`。内部路径示例：`mod/continuous_slash.png`。
- 图片先转 PNG 再打包：用 Pillow `Image.open(webp).convert("RGBA").save(png)` 转码，**保留 alpha 透明通道**（WIC 只能转成 RGB、会丢透明，带透明圆角/镂空的图标会显示黑底或白底），放入 `assets/`，脚本打包进 `T2Mod.pck`。

**落地改动**: `assets/continuous_slash.png`（335×410 RGBA）→ `T2Mod.pck`（单文件）；卡牌加 `CustomPortraitPath`；遗物加三个 icon override；`T2Mod.json` `has_pck: true` + 版本 v0.5.3；`deploy.bat` 增加拷贝 `.pck`。

**⚠️ 环境工具备注（Python 两个版本别搞混）**:
- Git Bash 里的 `python3` / `python` = MSYS2 mingw64 的 Python 3.14，**没有 pip、也没有 PIL**（`python3 -m pip` → `No module named pip`）。
- 要用 Pillow/图片处理，请用 Windows Python 启动器 **`py`**（3.13.7，`D:\python.exe`，自带 pip 25.1.1，**Pillow 12.0.0 已装**）。纯 `.pck` 打包（只用标准库 `struct`/`hashlib`）两个 Python 都行，但统一用 `py` 最省心。

### 16. 修复卡图/遗物/商店 BUG：raw `.png` 无法被 `ResourceLoader` 加载（2026-09-19）

**症状**: 换图后卡牌、遗物、商店全部出 BUG —— 日志 `ERROR: No loader found for resource: res://mod/continuous_slash.png`，`CustomCardPortraitPath.UseAltTexture` 里 `ResourceLoader.Load<Texture2D>(...).ResourcePath` 对 null 取成员 → `NullReferenceException`，战斗回合循环直接死亡；遗物 `Icon`/`BigIcon` 返回 null，商店遗物格图标损坏。

**根因**: 这个游戏的 Godot 构建**剥离了 raw 图片加载器 `ResourceFormatLoaderImage`**。游戏 pck 里只有 3555 个 `.ctex` + 3970 个 `.import`，**没有任何 raw `.png`**。所以 `ResourceLoader.Load<Texture2D>("xxx.png")` 找不到 loader → 返回 null（不抛 C# 异常，只打 error 日志），卡牌补丁再对 null 取 `.ResourcePath` 就炸了。`.pck` 本身加载正常、路径也已注册（报错是 "No loader found" 而非 "Cannot open file"）。

**修复**: 把图片生成成 Godot 可加载的 **`.ctex`（StreamTexture2D）**，代码里直接引用 `res://mod/continuous_slash.ctex`。`.ctex` 是编译纹理格式，加载器 `ResourceFormatLoaderStreamTexture2D` 是核心内置、游戏每张纹理都靠它，必然存在。

**`.ctex`（GST2）格式**（逆向游戏自带 3555 个 `.ctex` 文件，逐字节比对验证）:
- 小图/任意尺寸非 2 幂图用 **WebP 无损（VP8L，`data_format=1`）**；大图/2 幂方图用 GPU 压缩（`.s3tc.ctex` fmt=19 DXT5、`.bptc.ctex` fmt=22 BPTC，`f36=0` 且多 mipmap 块）。卡图 335×410 非 2 幂 → 用 WebP 无损。
- 头部 56 字节（相对偏移）:
  ```
  0  "GST2"(4)
  4  data_format u32 = 1        (WebP 无损)
  8  width u32
  12 height u32
  16 flags u32 = 00 00 00 0d
  20 reserved u32 = ff ff ff ff
  24/28/32 = 0
  36 = 02 00 00 00
  40 mip0 width u16
  42 mip0 height u16
  44 = 0
  48 format u32 = 5 (RGBA8) / 4 (RGB8) / 0 (L8)
  52 size u32 = WebP 数据字节数
  56 WebP 数据（完整 RIFF ... WEBPVP8L）
  ```
  单 mipmap（`56 + size == 文件总长`），非 2 幂尺寸也合法（游戏里 668×508、1000×760 都是这样）。
- 生成方式: Pillow `img.convert("RGBA").save(buf, "WEBP", lossless=True, method=6)` → 得 VP8L（含 alpha），按上表拼头部。

**落地改动**: 新增 `assets/continuous_slash.ctex`（126230 字节，335×410 RGBA）；`T2Mod.pck` 改为双文件（`mod/continuous_slash.png` 源图 + `mod/continuous_slash.ctex` 编译纹理，309159 字节）；卡牌 `CustomPortraitPath` 与遗物三个 icon path 全部从 `.png` 改成 `.ctex`。

### 17. 卡面与遗物图标拆分：卡面改横版铺满（2026-09-19）

**需求**: 用户反馈「连续切割」卡面留白太多。根因：游戏卡面原画节点 `scenes/cards/card.tscn` 的 `Portrait` TextureRect 是 **250×190 横版**、`stretch_mode=5`（STRETCH_KEEP_ASPECT_CENTERED 保持比例居中），而源图是竖版 335×410，被等比缩小居中后左右留白。

**改动**:
- 卡面与遗物共用同一张 `.ctex` → 拆成两张：遗物图标继续用竖版 `continuous_slash.ctex`（335×410，未变）；卡面新用横版 `continuous_slash_card.ctex`（500×380 = 游戏 250×190 的 2 倍，等比居中裁剪自原图）。
- `ContinuousSlashCard.CustomPortraitPath` 改为 `res://mod/continuous_slash_card.ctex`；`ContinuousSlashRelic` 三个 icon path 不变（仍指向 `continuous_slash.ctex`）。
- `tools/build_ctex_pck.py` 打包 4 个文件（遗物 png/ctex + 卡面 png/ctex）。
- 注：之前误将整图放大 20%（遗物也一起变了）已回退。

### 18. 删除雷霆一击 + 能力改名/图标 + 补 3 张卡面（2026-09-19）

**需求**: 删除「雷霆一击」卡牌；能力「能量透支」改名「不祥之力」；能力图标规则与遗物一致；补全不祥之力/平心静气/克隆复制 3 张卡面。

**关键发现**:
- **能力图标**：`CustomPowerModel`（BaseLib）提供三个虚属性 —— `CustomPackedIconPath`（能力栏小图）、`CustomBigIconPath`（详情大图）、`CustomBigBetaIconPath`（Beta 版大图）。直接 override 这三个返回 `res://mod/xxx.ctex` 即可，规则与遗物 `PackedIconPath`/`BigIconPath` 完全一致（都是 `ResourceLoader.Load<Texture2D>`，只认 `.ctex`）。
- **删除卡牌**：删 `Cards/ThunderStrike.cs` + 移除 `ModEntry.cs` 里对应 `AddModel(typeof(ThunderStrikeCard))` 即可，无残留引用。
- **改名**：Power 的 `Title` 与卡牌名统一为「不祥之力」（曾误写「不详之力」，详→祥）。

**落地改动**: 删除 `ThunderStrike.cs`；`EnergyDebtPower` 改名 + 加 3 个 icon override；`build_ctex_pck.py` 改为 job 驱动，打包 12 文件（4 卡面 png/ctex + 遗物 png/ctex + 能力 png/ctex）；`T2Mod.json` version v0.5.3 → v0.6.0，description 移除雷霆一击。

### 19. 司书角色重建：角色/卡池注册机制彻底查清（2026-09-25）

**背景**: 司书角色 2026-07-06 因 `DuplicateModelException`（所有角色黑屏）被删除。本轮反编译
`sts2.dll` + `BaseLib.dll` 3.3.5 把角色与卡池的注册机制彻底查清，重建为**骨架版可玩角色**。

**机制（理解一切的关键）**: 游戏本体的 `ModelDb.Init`（`ModelDb.cs:423-432`）遍历
`AllAbstractModelSubtypes`，后者在 `ModelDb.cs:81` 调
`ReflectionHelper.GetSubtypesInMods<AbstractModel>()` —— 即**模组 DLL 里的所有 `AbstractModel` 子类**，
逐个 `Activator.CreateInstance` 注册进 `_contentById`。
时序上 `ModManager.Initialize`（`OneTimeInitialization.cs:59`）先于 `ModelDb.Init()`（`:81`）。

由此推出三条结论：
1. **自定义角色与自定义卡池无需任何手动注册**，游戏启动时自动实例化
   → `LibrarianCharacter` / `LibrarianCardPool` **不用写进 `ModEntry`**。
2. **`new` 任何已注册的模型 = 抛 `DuplicateModelException`**（`AbstractModel.cs:76-87` 构造函数
   检测 ID 冲突）。这正是上次的崩溃点。
3. `CustomContentDictionary.AddModel` 用 `RegisterType`（HashSet）去重，**重复调用无害**。
   真正的危险只有 `new` —— 见下方勘误对「§8」的修正。

**「所有角色黑屏」的成因**: `ModelDb.Preload()`（`ModelDb.cs:484-508`）在启动阶段批量求值
`AllCharacterCardPools`（`:140`）→ `AllCardPools`（`:120`）→ 即**每个角色的 `CardPool` getter**。
任何一个 getter 抛异常都会让整个 `Preload` 崩掉，症状即所有角色黑屏。
**与「是不是自定义池」无关** —— 任何角色的 getter 里 `new` 池都会炸。

**零自制美术方案**: BaseLib 的 `PlaceholderCharacterModel` 把 `creature_visuals`、角色图标
（顶栏/选人/地图标记）、能量计数器、商店与篝火动画、多人猜拳手臂贴图、选人背景、SFX
全部指向 `PlaceholderID`（默认 `"ironclad"`）的原版资源。加载链已逐环核实：
`CharacterModel.VisualsPath`（`:117`，**private**）被 `CustomCharacterVisualPath.cs` 的
HarmonyPrefix 劫持 → 返回 `CustomVisualPath` → `CreateVisuals()`（`:237-240`）实际加载铁甲战士的场景。
动画同理：`GenerateAnimatorPatch.cs` 在 `SetupCustomAnimationStates` 返回 null 时回落到原版
`GenerateAnimator`，其状态名 `idle_loop` / `die` / `low_health_loop` 正是铁甲战士自己的 Spine 动画名
—— **因为复用的就是它的视觉，命名天然对齐**，无需一行自定义动画代码。
占位指向的资源已在 `SlayTheSpire2.pck` 中逐个确认存在（含唯一一条硬编码而非经 `SceneHelper` 的
`ironclad_transition_mat`）。

**角色自动进选人界面**: `CustomCharacterModel` 构造函数自调
`CustomContentDictionary.AddCharacter(this)`（`CustomCharacterModel.cs:83`）；
`AddCustomCharacters.cs` 用 postfix 挂到 `ModelDb.AllCharacters`。
`HideVanillaCharacterSelectCharactersPatch.cs:40` 是**过滤**逻辑（只隐藏显式声明
`HideFromVanillaCharacterSelect` 的），默认可见 → **不需要写 `CustomCharacterSelectEntry`**。

**自定义卡池**: `CustomCardPoolModel` 只默认实现了 `CardFrameMaterialPath`（`"card_frame_red"`）与
`EnergyColorName`；`Title` / `IsColorless` / `DeckEntryCardColor` 仍是抽象成员，**必须自己实现**。
保持 `IsShared => false`（置 `true` 的语义是追加到 `AllSharedCardPools` —— 全角色共享，且
`PreloadManager.cs:188-189` 会让**每一局**都预加载该池全部卡资源）。
卡进池走 `[Pool(typeof(池))]` + `CustomContentDictionary.AddModel`：
`CardPoolModel.AllCards`（`:44-55`）= `GenerateAllCards()` + `ModHelper.ConcatModelsFromMods(...)`；
`ModHelper.cs:66` 在池首次枚举后即置 `isFrozen` 并抛异常
→ **`AddModel` 必须在 `ModEntry.Initialize` 早期调用**（与现有卡牌一致）。

**上游 issue 核实（勿再依据 issue 描述行事）**:
- **BaseLib Issue #4**（`PlaceholderCharacterModel` 缺 4 个 override → 存档/退出软锁）:
  本地 3.3.5 **已修**，`CustomMapMarkerPath` / `CustomIconTexturePath` /
  `CustomCharacterSelectIconPath` / `CustomCharacterSelectLockedIconPath` 四个 override 都在。
- **BaseLib Issue #21**（通关软锁，`TheArchitect.Dialogue` 为 null）: 本机游戏版本的
  `TheArchitect.cs` 空值路径**全部有守卫**（`:158` 返回 `CreateProceedOption()`、`:178` 判空、
  `:468` 的 `PlayCurrentLine` 判空返回），不会卡死。其 `ProgressSaveManager` 崩溃点
  也已由 `UnknownCharacterPatches.cs:71-99` 修掉。

**`CharacterLoc` 是 14 个必填位置参数**的 record：`Title` / `TitleObject` / `Description` /
`PronounObject` / `PronounSubject` / `PronounPossessive` / `PossessiveAdjective` / `AromaPrinciple` /
`EndTurnPingAlive` / `EndTurnPingDead` / `EventDeathPrevention` / `GoldMonologue` /
`CardsModifierTitle` / `CardsModifierDescription`。
其中 `titleObject` 与各 `pronoun*` / `possessive*` 是给需要格位变化的语言用的（中文与原形相同）。
文案可照原版 `IRONCLAD.<键>` 的语气写：定位文本在 `SlayTheSpire2.pck` 里是 JSON，形如
`"IRONCLAD.aromaPrinciple": "[sine][red]…[/red][/sine]"`；`aromaPrinciple` 的合法颜色标签
只有 `blue` / `green` / `orange` / `purple` / `red`（角色主题色）。

**新增卡牌必须给 `CustomPortraitPath`（再次确认）**: `CustomCardPortraitPath.cs:23` 在它为 null 时
回落到原版 getter（`CardModel.cs:143`），路径 `atlases/card_atlas.sprites/<池>/<entry>.tres`
对自定义卡必然不存在 → null → NRE 打死战斗回合循环。骨架阶段复用已有 `.ctex` 规避。

**⛔ 隐藏陷阱：自定义卡池里若全是 `CardRarity.Basic` 的牌，第一次战斗奖励必崩（本轮实机前查出）**

建立卡池时发现的一条完整崩溃链，**原版内容天然踩不到，是模组角色的陷阱**：
1. 奖励抽稀有度只抽 `Common` / `Uncommon` / `Rare` —— `CardRarityOdds.cs:161-175` 的
   `RegularEncounter` / `Shop` / `Uniform` 三张 odds 表里**都没有 `Basic`**，
   传其他稀有度直接抛 `ArgumentOutOfRangeException`。
2. `CardFactory.CreateForReward`（`:227`）取 `allowedRarities` = **池内实际存在的稀有度集合**。
3. `GetNextAllowedRarity`（`:263-281`）从抽到的稀有度**向上环绕**查找允许值，而
   `CardRarityExtensions.cs:16-30` 定义的环绕循环是
   **`Common→Uncommon→Rare→Common`（`Basic` 不在循环里）** —— 所以「池内只有 Basic」时
   绕一圈也命中不了，返回 `CardRarity.None`。
4. `CardFactory.cs:229-232` 见 `None` 即抛
   `InvalidOperationException("Tried to create a card for a reward, but we couldn't generate a valid rarity!")`。
5. → **症状：司书打完第一场普通战斗、进卡牌奖励时崩溃。**

原版为什么没事：铁甲战士池里除 2 张 Basic 外还有 88 张 Common/Uncommon/Rare，环绕必然命中。
**修复**：基础牌保持 `Basic`（语义正确：基础牌不该进奖励），另行新增 3 张 `Common` 牌充池。

**落地改动**:
- 新增 `Characters/LibrarianCardPool.cs`、`Characters/LibrarianCharacter.cs`。
- 新增司书牌 5 张：`Cards/StrikeLibrarian.cs`（Basic 1费 6伤害）、
  `Cards/DefendLibrarian.cs`（Basic 1费 5格挡）、
  `Cards/PageSlash.cs`（Common 1费 7伤害）、
  `Cards/ChainPages.cs`（Common 1费 4伤害×2）、
  `Cards/BindTome.cs`（Common 2费 13格挡，大格挡）。
  后 3 张正是为避开上述陷阱而加 —— 它们**不是可选装饰，是卡池能正常出奖励的必要条件**。
  骨架阶段卡面一律复用已有 `.ctex`（`continuous_slash_card` / `ominous_force_card` 等），不新增美术。
- `ModEntry.cs` 追加 5 行 `AddModel`（只有**卡牌**需要；角色与卡池自动注册）。
- `T2Mod.json` v0.6.0 → v0.7.0，BaseLib 依赖下限 3.1.0 → 3.3.5。

**⚠️ 尚未实机验证**: 编译 0 警告 0 错误、部署成功，但验证时 Steam 被他人占用无法登录，
游戏起不来（日志 `Steamworks initialization failed ... Steam is probably not running`），
**骨架未跑通实机**。下次会话需补：选人界面是否出现司书 → 开局数值 → 卡面显示 → 卡池注入
→ 存读档 → 通关不软锁 → 日志无 `DuplicateModelException` / NRE。

---

### 20. ⛔ 自定义卡池用 `CustomCardPoolModel` + `[Pool]`/`AddModel` 是空池，会打断整个 Preload（2026-09-26）

**背景**: §19 记为「未实机验证（Steam 被占用）」。实际上 09-26 11:32 已跑过一次带 v0.7.0 DLL 的
完整会话（日志正常退出），**这次验证是失败的，司书当时不可用**。本节是那次日志的复盘。

**症状**: `godot.log:465`
```
[ERROR] System.InvalidProgramException: Card CARD.T2MOD-STRIKE_LIBRARIAN (44066325) is not in any card pool!
   at MegaCrit.Sts2.Core.Models.CardModel.get_Pool()
   at MegaCrit.Sts2.Core.Models.ModelDb.Preload_Patch2()
```

**⚠️ 读日志的陷阱（差点误判）**: 日志只点名 `STRIKE_LIBRARIAN` / `DEFEND_LIBRARIAN` 两张，
很容易读成「只缺这两张」。**真相是池里一张卡都没有**。原因：
`ModelDb.AllCards`（`ModelDb.cs:114`）= **所有池的卡 + 各角色 `StartingDeck`**。
书页斩/连页斩/装订既不在池里、也不在起始牌组 → **连 `AllCards` 都进不去** →
对任何基于 `AllCards` 的检查都天然隐身（RitsuLib 在 `:565-566` 也只报了同样 2 张）。
「只报起始牌组里那两张」正是**池为空**的指纹。

**后果不止一张卡**: `ModelDb.Preload`（`:484-508`）会
`foreach (c in AllCards) { _ = c.Pool; _ = c.AllPortraitPaths; }`，
而 `CardModel.Pool`（`:299-318`）找不到池就 `throw`
→ **循环中断，整个 Preload 报废**（不是跳过那一张）。

**根因（❗曾误判，此处是订正后的版本）**:
`ModEntry.Initialize` 原先用一个**大 try/catch** 把所有 `AddModel` 包在一起，而其中
`AddModel(typeof(EnergyDebtPower))` **每次必抛**（下面「Power 不能 AddModel」一条）。
异常在**第 5 行**抛出 → **它之后的全部注册被静默跳过**：
`ContinuousSlashRelic`、以及 5 张司书卡的 `AddModel` **一次都没执行过**
→ 没有任何东西注入 `LibrarianCardPool` → **池是空的**。

> ⚠️ **订正说明**：第一版本节把根因写成「BaseLib 3.4.7 的 `CustomCardPoolModel`
> 注入失效」。**那是错的** —— 该路径**从未被真正执行过**（卡根本没走到 AddModel），
> 所以当时那些「证据」（日志只报 2 张牌、原版池正常）只是与错误结论**恰好相容**，
> 并不能证明注入有问题。真正暴露真相的是修完日志盲区后的第一条实机日志：
> `[ERROR] [T2Mod] 注册 EnergyDebtPower 失败: ...`。

**⛔ Power 不能走 `AddModel`**: `AddModel` 要求类型带 `[Pool]` 特性，而
`CustomContentDictionary.PoolTypes` 只登记 `CardPoolModel` / `RelicPoolModel` /
`PotionPoolModel`（`CustomContentDictionary.cs:50-52`）—— **Power 没有对应的池类型**，
即使补一个 `[Pool]` 也会在 `IsValidPool`（`:146-158`）抛
「is assigned to … which is not a valid pool type」。
Power 由 `ModelDb.Init` 扫描 `AbstractModel` 子类自动注册，**本来就不需要池**。
**修法：删掉那一行，而不是补特性。**

**✅ 顺带确立的写法（原版 `IroncladCardPool` 与已发布角色模组 Ryoshu `RyoshuCardPool` 一致）**:
```csharp
public class MyCardPool : CardPoolModel          // 直接继承 CardPoolModel
{
    protected override CardModel[] GenerateAllCards() => new CardModel[]
    {
        ModelDb.Card<MyStrike>(), ModelDb.Card<MyDefend>(),   // Basic 也要列
        ModelDb.Card<MyCommon>(), ...
    };
}
```
- 自定义池**显式列出全部卡**，不依赖注入时序。BaseLib 3.4.7 的
  `CustomCardPoolModel.GenerateAllCards()` 返回 `Array.Empty<CardModel>()`
  （反编译 `BaseLib.Abstracts/CustomCardPoolModel.cs:78`）—— 用它的自定义池**必须**靠
  `ModHelper.AddModelToPool` + `ConcatModelsFromMods` 注入才能有卡，
  一旦注入没发生（如本例）池就是空的，而且**症状极不直观**（见上面「读日志的陷阱」）。
  显式列卡则天然免疫这类时序问题，这是换写法的真正理由。
- **Basic 卡必须列进去**：原版 `IroncladCardPool` 就显式列了 Basic 的 `DefendIronclad`。
  「卡在池里」≠「会进奖励」—— 奖励侧另由 `CardFactory`（`:47/72/223`）按稀有度排除 `Basic`。
- 卡本身**不需要 `AddModel`**：`ModelDb.Init`（`:423-432`）会扫描模组 DLL 里所有
  `AbstractModel` 子类自动注册（`ReflectionHelper.GetSubtypesInMods<AbstractModel>()`）。
- 换基类后 `IsShared` 不存在（那是 `CustomCardPoolModel` 的成员）；但要多实现一个
  `CardFrameMaterialPath`（抽自 `CardPoolModel`）。
- 参照实现可反编译本机：`Ryoshu.dll`（workshop `3747528329`）。
- ℹ️ **未验证项**：BaseLib 的自定义池注入到底能不能用，本项目**至今没有验证过**（没走到那步）。
  现已改用显式列卡，无需再验证。

**落地改动（v0.7.0 后）**:
- `Bootstrap/ModEntry.cs`: **删掉 `AddModel(typeof(EnergyDebtPower))`**（真正的根因修复）；
  `Console.WriteLine` → `Log.Info/Error`（见下一条）；`AddModel` 改为**逐个 try/catch**
  （正因为这个改动，复测时才能看见 `已注册 ContinuousSlashRelic` 活了下来）。
- `Characters/LibrarianCardPool.cs`: `CustomCardPoolModel` → `CardPoolModel`，
  新增 `GenerateAllCards()` 显式列 5 张、`CardFrameMaterialPath => "card_frame_red"`、
  `EnergyOutlineColor => "802020"`（跟着复用的 ironclad 图标走）。
- 司书 5 张卡**去掉 `[Pool]` 特性**（故意不给，防止将来有人重新加 `AddModel` 造成**静默的
  重复卡**；删掉后同类误操作会直接抛「must be marked with a PoolAttribute」＝响亮失败）。

**⛔ 最该记住的一条 —— 初始化器里的大 try/catch 是灾难**:
`ModEntry` 原来把**全部**注册包在一个 try/catch 里，于是「一个模型注册失败」的代价是
「**它之后的所有注册全部消失**」，而且**悄无声息**。本次就是被这个坑掉的：
一行 `EnergyDebtPower` 的失败，赔上了整个司书卡池 + 遗物。

两条硬约束：
1. **逐个注册单元各自 try/catch**，别让一个失败带走后面所有。
2. **诊断/报错一律用 `MegaCrit.Sts2.Core.Logging.Log`**（`Log.Info` / `Log.Error`）——
   `Console.WriteLine` **根本不进 `godot.log`**（grep 确认没有 `[T2Mod] 模组加载成功！` 这行）。
   排查一度完全瞎眼，就是因为它。

**⚠️ 尚未复测**: 上述修复已编译（0 警告 0 错误）并部署，**但还没在游戏里验证过**。
下次会话需确认：日志无 `is not in any card pool`、Preload 跑完、
`[T2Mod] 已注册 …` 五条齐全且无 `注册 … 失败`、选人界面能真正**切到**司书并开局、
第一次战斗奖励出牌。

**顺带观察项（本次未修）**:
- **编译期/运行期 BaseLib 版本不一致**: `.csproj` 引用 **3.3.5**，游戏实际加载 **3.4.7**
  （`godot.log:151` 明说禁用本地 3.3.5、启用 Steam 3.4.7；3.4.7 在 NuGet 上有）。
  本次按决定**未动**，作为独立一项另办。

---

### 21. ⛔ 角色不给起始遗物 → 选人界面点它会抛异常，且**开局成别的角色**（2026-09-26）

**症状**: 选人界面里司书**能显示、能点**，但点下去后：
- 日志抛 `System.ArgumentOutOfRangeException: Index was out of range...` at
  `NCharacterSelectScreen.SelectCharacter_Patch3` → `System.SZArrayHelper.get_Item[T](Int32)`
- **开局进去是铁甲战士**，不是司书。玩家视角就是「点了司书，结果和战士一模一样、没有变化」。

**根因**: `LibrarianCharacter.StartingRelics` 原先返回 `Array.Empty<RelicModel>()`。而
`NCharacterSelectScreen.SelectCharacter`（`NCharacterSelectScreen.cs:847` 与 `:880`）**无条件**读
```csharp
RelicModel relicModel = characterModel.StartingRelics[0];   // 无判空、无判长度
```
原版角色的 `StartingRelics` 返回**包装类型**（如 `ReadOnlySingleElementList`，自带 `get_Item`）；
而 `Array.Empty<RelicModel>()` 是**真数组**，经 `IReadOnlyList<T>` 索引会走
`SZArrayHelper.get_Item(0)` → 空数组抛 `ArgumentOutOfRangeException`。
异常打断 `SelectCharacter`，于是它后面那句 `_lobby.SetLocalCharacter(characterModel)`（`:863`）
**永远不执行** → 大厅里选中的仍是上一个角色（铁甲战士）→ 点开始就是铁甲战士。

> 全 sts2 里只有这**两处**索引 `StartingRelics[`，所以给出非空列表即可根治。

**⚠️ 为什么难查**: 异常被 Godot 的 `Callable` 边界吞掉（游戏不崩，只是**静默不生效**），
而且 `_name` / `_description`（`:840-842`）在抛异常**之前**已经刷新 —— 界面上会看到司书的名字，
但实际选中没生效，**「显示对了」正是最误导的地方**。另外这是**上次日志里就出现过**的异常
（当时被我误判为「Preload 中断的连带后果」，见 §20 顺带观察项），修复卡池后**依然复现**，
才确认它是独立 bug。CLAUDE.md 里当初那条「⚠️ 观察点：原版角色都有起始遗物……
真出问题就改成复用 `ModelDb.Relic<BurningBlood>()`」**完全应验**。

**落地改动**: `Characters/LibrarianCharacter.cs` 的 `StartingRelics` 改为
`new RelicModel[] { ModelDb.Relic<BurningBlood>() }`（骨架阶段复用铁甲战士的燃烧之血，
与全套复用铁甲战士美术的策略一致）。需要 `using MegaCrit.Sts2.Core.Models.Relics;`。

---

### 22. ✅ 第 3 轮实机复测：司书跑通（2026-09-26）

§20 + §21 两处修复一起部署后的实机结果，**全部通过**。证据均取自 `godot.log`：

| 检查项 | 结果 | 日志证据 |
|---|---|---|
| 模组注册 | ✅ | `[T2Mod] 已注册 …` **5 条齐全** + `模组加载成功`，**无一条「注册 … 失败」**（`:301-306`）|
| 开局角色 | ✅ **是司书** | `Embarking on a singleplayer T2MOD-LIBRARIAN_CHARACTER run`（`:561`）|
| 卡池为空 | ✅ 已消失 | `is not in any card pool` **0 次** |
| Preload | ✅ 跑完 | `Preloading 'characters=T2MOD-LIBRARIAN_CHARACTER' … Complete`（`:562-563`）|
| 选人越界异常 | ✅ 不再复现 | 全日志无 `ArgumentOutOfRangeException` |
| 其他异常 | ✅ 无 | 无 `InvalidProgramException` / `DuplicateModelException` / NRE |
| 卡池旁证 | ✅ | RitsuLib 的 `not contained in any card pool` 警告由 2 条变 **0 条** |
| 战斗可玩 | ✅ | 4 回合击败 `TOADPOLES_WEAK`；司书牌实际打出（打击/防御/平心静气），有选目标 |
| **战斗后卡牌奖励** | ✅ **未崩** | `Card rarity: Rolled …` 抽 3 次无异常；`Player 1 selected card reward`；陷阱文本 `couldn't generate a valid rarity` **0 次** |
| 存档写入 | ✅ | 退出时 `progress.save` / `prefs.save` / `profile.save` 正常写入 |

**结论**：司书角色骨架版**已可正常游玩**——可选、可开局、卡池有卡、战斗能打、奖励能出。
「实机验证司书」这个长期阻塞项**到此关闭**。

**仍未覆盖**（下次有余力再看）：通关/死亡是否软锁、存档**读回**、多人模式、
卡面在实战中的观感（日志看不到）。

---

### 23. 司书流派系统：大混池 + 纯代码选人界面 + 奖励守门（2026-09-26）

**需求（用户提出）**：司书开局**选择流派**，一个选择决定「初始遗物 / 初始牌组 / 奖励倾向」。
卡池是**一个大混池**（不按流派拆池），但**卡牌奖励要按所选流派变化**。
用户的机制设计是**拒绝采样**：奖励显示前检查，若这组里没有本流派的牌就重掷，**最多 10 次**。

**数据源**：`C:/Users/Administrator/Desktop/战斗书页图片/友方书页/`
—— 424 张图书馆战斗书页（`_索引.csv` + 424 张 PNG，与行数一一对应）。

**落地**：

| 文件 | 作用 |
|---|---|
| `tools/gen_cards.py` | CSV → `Cards/Generated/Pages_{Common,Uncommon,Rare,Token}.cs`（**412 张**）+ `LorPageRegistry.cs` |
| `Cards/Generated/LorPage.cs` | 生成卡的**手写**共同基类（逻辑全在这里，每张生成卡只有一行） |
| `Characters/LibrarianCardPool.cs` | **大混池**：412 张书页卡 + 5 张司书底牌 |
| `Characters/LibrarianFactionBase.cs` | 流派角色共同基类（abstract） |
| `Characters/Factions/{BleedFaction,IndexFaction}.cs` | 两个流派：流血 / 食指 |
| `Characters/LibrarianSelectEntry.cs` | **纯代码**搭的流派选择界面 |
| `Characters/LibrarianFactions.cs` | 流派清单（用 `Func` 工厂延迟求值） |
| `Patching/LibrarianRewardGate.cs` | **奖励守门**（拒绝采样） |
| `DESIGN_FACTIONS.md` | 流派名册（机制统计、各流派完整牌单、数值映射规则） |

**关键发现（都是硬约束，写进 CLAUDE.md 了）**：

1. ⛔ **`CustomCharacterSelectEntry` 必须由模组自己 `new`**：它靠**构造函数**把自己注册进
   `CustomCharacterSelectEntryRegistry`，而 BaseLib **全库没有任何自动扫描**
   （已核实：只有那个 patch 在读 `Registry.Entries`，没有任何地方实例化它）。
   不 `new` 的话选人界面里根本不会出现「司书」条目。本机其它角色模组（Ryoshu / LoR）
   都没用这个 API（它们用普通可见角色），所以**没有先例可抄**。
2. ✅ **抽象模型基类是安全的**：`ReflectionHelper.GetSubtypesFromList` 里有
   `!type.IsAbstract && !type.IsInterface` 过滤 —— 所以 `LorPage` / `LibrarianFactionBase`
   这类抽象基类不会被 `ModelDb.Init` 拿去 `Activator.CreateInstance`。
3. **奖励侧全是官方 API，零 Harmony**：
   * 入口 `ModHelper.SubscribeForRunStateHooks(id, del)`（`Modding/ModHelper.cs:100`）
   * 钩子 `AbstractModel.TryModifyCardRewardOptions(player, List<CardCreationResult>, options)`
     —— `CardFactory.CreateForReward` 在**正常奖励生成路径**末尾会调它（`CardFactory.cs:104`），
     传进来的正是那 N 张牌，可增删改
   * 重掷 `CardFactory.CreateForReward(Player, int, CardCreationOptions)` 是 **public**
   * ⚠️ **必须防递归**：`CreateForReward` 内部会再触发上面的钩子 → 用静态标志重入即返回
4. **引擎没有「权重」**：奖励选牌是等概率 `rng.NextItem(items)`（Factories/Rewards/Cards 里
   没有任何 Weight 概念）。有意思的是 `Rng` 里**同时有** `WeightedNextItem(items, weightFetcher)`，
   但奖励路径没用它。所以「按流派加权」只能靠拒绝采样或 Harmony 改选牌——
   **本项目选了拒绝采样（用户方案），零 Harmony。**
5. **卡图宽高比几乎白送**：书页图 423 张是 **410×310（比例 1.323）**，目标卡面 **500×380（1.316）**
   —— `cover_crop` 只需裁一两像素，几乎无形变。
6. **命名必须用 ASCII 键**：书页名含中文与全角括号（如 `Furioso（Roland10）`）不能做 C# 类名，
   故取 CSV 里唯一且纯数字的 `ID` 列 → 类名 `Page704011`、资源名 `page_704011`，中文名只用于卡面标题。
7. **数值映射**（骨架阶段，详见 `DESIGN_FACTIONS.md` 第五节）：光芒消耗→费用（**4 以上钳到 3**：
   LoR 光芒到 7 而 StS2 每回合 3 能量；0-3 原值全保留，只影响 49/424 张）；
   骰子中位数→伤害/格挡；伤害骰个数→段数；`等级`→稀有度（平装/精装/限定/艺术 → Common/Uncommon/Rare/Rare）；
   `衍生书页`→`CardRarity.Token`；12 张无骰子的装备/被动页**跳过**。

**✅ 实机验证通过（2026-09-26，日志为准）**：

| 验收点 | 结果 |
|---|---|
| 「司书」选人条目注册 | ✅ `[T2Mod] 已注册「司书」选人条目。` |
| **纯代码流派界面渲染**（唯一没有先例的一环） | ✅ `[T2Mod] 流派选择界面已建立。` |
| 流派按钮可点、可切换 | ✅ 连续切换 6 次全部记入日志 |
| 开局是所选流派 | ✅ `Embarking on a singleplayer T2MOD-INDEX_FACTION run` |
| 异常 | ✅ **全空**（无越界 / 卡池 / Preload / NRE / DuplicateModel） |
| 奖励守门生效 | ✅ `第 2 次重掷后出现「独一」牌。`；3 场战斗、2 次卡牌奖励都被守门处理 |

**⚠️ 发现的设计问题：机制太稀疏时守门会失败**。实机日志出现
`重掷 10 次仍未出现「独一」牌，采用原始奖励。` 算了一下概率（池内可抽取 417 张，
稀有度概率按 0.6/0.3/0.1，一组 3 张、最多重掷 10 次）：

| 筛选标签 | 张数 | 一组 3 张至少中一张 | **10 次重掷后仍失败** |
|---|---|---|---|
| 流血 | 57 | 35.3% | **0.8%** |
| 烧伤 / 麻痹 / 充能 | 33 / 27 / 26 | 约 17% | 约 13% |
| 烟气 | 18 | 13.4% | 20.6% |
| **独一** | **7** | **5.9%** | **51.4%** |
| 震颤 | 5 | 3.3% | 68.8% |

→ **结论：流派筛选标签要选够厚的**。已按用户决定改掉：`LorPage` 新增 `SourceFaction` +
`HasTag(tag)`（**机制标签与来源势力都认**），食指流派的标签从机制「独一」（7 张）改为
势力「**食指**」（17 张），失败率 51% → 约 25%。生成器现在会打印各标签的可用张数，便于挑流派时先看密度。

**仍未做**：
- **阶段 4 卡图管线**：424 张书页图 → `.ctex` → `.pck`（`build_ctex_pck.py` 的 JOBS 表扩容）。
  当前 412 张卡的 `CustomPortraitPath` **循环复用已有的 4 张 `.ctex`**（`gen_cards.py --portrait reuse`），
  等管线就绪后加 `--portrait percard` 重新生成即可，**代码不用改**。
- **机制特效**：流血/烧伤/独一这些**目前只是筛选标签**，尚未实现成 debuff（用户明确要求先略过）。
- 未覆盖验证：多人模式、通关/死亡软锁、存档读回。
- `LibrarianCharacter`（第一个跑通的司书）已 `HideFromVanillaCharacterSelect` 保留作对照，未删除。

---

### 24. ⛔ 漏写遗物构造函数 → `ModelDb.Init` 整体失败 → 游戏启动即弹错误框（2026-09-26）

**症状**：加入食指专属遗物后**游戏打不开**，启动就弹错误框。

**日志**：
```
[ERROR] Encountered error on game startup! Attempting to show error dialog
[ERROR] System.Reflection.TargetInvocationException: ...
 ---> System.Exception: Model T2Mod.Relics.IndexDirectiveRelic must be marked with a PoolAttribute
   at System.RuntimeType.CreateInstanceDefaultCtor(...)   ← Activator.CreateInstance，即 ModelDb.Init
```

**根因**：`CustomRelicModel(bool autoAdd = true)` 的构造函数内部是
`if (autoAdd) CustomContentDictionary.AddModel(GetType())`，而 **`AddModel` 要求类型带 `[Pool]`**。
本遗物**刻意不进任何遗物池**（只作流派起始遗物），所以既不带 `[Pool]`、也**必须显式写
`public IndexDirectiveRelic() : base(false) { }`** —— 但那一行**漏写了**，于是走隐式默认构造
→ `autoAdd = true` → `AddModel` → 抛异常 → `ModelDb.Init` 在构造模型阶段就崩 →
**整个游戏起不来**（不是「某个角色不可用」，是启动即失败）。

**⚠️ 为什么编译期抓不到**：漏写构造函数是**合法的 C#**，编译 0 警告 0 错误。
这一轮我报了「编译通过、已部署、请验证」，但从未验证**游戏能否启动** —— 教训：
**新增/修改模型类后，验证的第一步必须是「游戏能进主菜单」**，而不是直奔功能。

**修复**：补上 `public IndexDirectiveRelic() : base(false) { }`。

**排查方法（已固化为规则）**：新建任何自定义模型后，确认「**要么有 `[Pool]`、要么显式
`autoAdd: false`**」。本项目全量审计过一遍：
* 卡牌（含 412 张生成卡 + 8 张指令基础牌 + 指令加护）全部显式传了 `autoAdd: false` ✓
* `CustomPowerModel` **没有构造函数**、从不 AddModel → Power 安全 ✓
* 角色走 `AddCharacter`，不需要池 ✓
* **只有这个遗物漏了**，已补。

---

### 25. ⛔ 遗物不在任何遗物池里 → `RelicModel.Pool` 抛异常 → **点该流派没反应、开局成别的流派**（2026-09-26）

**症状**：选人界面点「司书 · 食指」，**面板不切换、开局仍是默认的流血**
（用户原话：「我选指令，进去是流血」）。

**日志（含精确堆栈，一眼定位）**：
```
System.InvalidOperationException: Sequence contains no matching element
   at MegaCrit.Sts2.Core.Models.RelicModel.get_Pool()              ← 抛在这
   at MegaCrit.Sts2.Core.Helpers.EnergyIconHelper.GetPool(AbstractModel model)
   at MegaCrit.Sts2.Core.Models.RelicModel.get_DynamicDescription_Patch1(RelicModel this)
   at BaseLib.Patches.UI.CustomCharacterSelectEntryPatch.ApplyCharacterPanel(...)
   at T2Mod.Characters.LibrarianSelectEntry.<>c__DisplayClass11_2.<RegisterScene>b__0()
```

**根因**：**`RelicModel.Pool` 与 `CardModel.Pool` 是同一类陷阱** —— 它遍历
`ModelDb.AllRelicPools` 找 `AllRelicIds` 含该遗物的池，**一个都没命中就抛异常**（见 §20 的卡牌版）。

我为了「专属」而让遗物**不进任何池**（见 §24 的 `autoAdd: false`），结果：
点击食指 → 我们的按钮回调 → `context.SetCharacter(食指)` → `ApplyCharacterPanel`
→ 读遗物描述 `RelicModel.DynamicDescription` → `EnergyIconHelper.GetPool` → **`RelicModel.Pool` 抛**
→ 回调中断 → **`screen._lobby.SetLocalCharacter()` 永不执行** → 大厅仍是上一个角色（流血）
→ 开局就是流血。

**⚠️ 症状与 §21 一模一样（「点了不生效、开局成别的角色」），但根因完全不同** ——
§21 是 `StartingRelics` 为空数组，这次是遗物不在池里。**排查时别照着 §21 去查 `StartingRelics`。**

> 为什么默认的流血没事：`BleedingBlood`（原版遗物）本就在原版池里，`Pool` 能解析；
> **只有食指的专属遗物是「不进池」的**，所以只有点食指才炸。
> 这也解释了堆栈里的 `b__0` —— 那是**我们按钮的点击回调**，即异常确实由「点食指」触发。

**修复**：新建**流派专属遗物池** `Relics/IndexRelicPool.cs`
（`GenerateAllRelics()` = `ModelDb.RelicPool<SharedRelicPool>().AllRelics` + 食指专属遗物），
并让 `IndexFaction.RelicPool` 指向它。三件事同时成立：
1. 专属遗物**能被解析**（在池里）→ 不再抛；
2. **只归食指**（其他角色不指向此池）→ 真专属；
3. **普通遗物奖励不被掏空**（共享池内容原样带上）。

⚠️ 遗物自身仍用 `autoAdd: false` → 不会被 `ConcatModelsFromMods` 再注入一次 → 池里只出现一次。
✅ 这个模式正是「流派各自的商店遗物」所需的基础设施（用户最初的设计里就有这一条）。

---

### 26. ⛔ `#` 文本里「两个 `+` 包起来」的片段会被改写成 `{IfUpgraded:…}`（2026-09-26）

**症状**：遗物描述在界面上显示成 `…获得「剑刃解放」：{IfUpgraded:show:1 力量、能量上限 |}1。`，
且日志每次显示该描述都报一行：
```
[ERROR] Localization formatting error! message=Error parsing format string:
  No source extension could handle the selector named "IfUpgraded" at 136
table=relics key=T2MOD-INDEX_DIRECTIVE_RELIC.description
```

**根因**：BaseLib 的 `SimpleLoc.UpgradeSwapRegex`（模式
`(?<=^|[^/])(?:(?:-(.+?)-)|(?:\+(.*?[^/])\+))(?:\+(.*?[^/])\+)?`）
会把「**被两个 `+` 包起来**」的片段当作「升级前后对照」的简写，重写为
`{IfUpgraded:show:…|…}`；而 **`IfUpgraded` 是卡牌专属的动态变量**
（`CardModel.cs:1378` 才注入），**遗物 / 能力 / 角色都没有** → 格式化器处理不了 → 报错 + 原样显示。

我原文写的是「`+1 力量、能量上限 +1`」—— 正好两个 `+`，命中。
（`SimpleLoc` 最后有 `loc.Replace("/+", "+")`，说明 **`/+` 是官方转义**；
但更省事的做法是干脆别用 `+N` 写法。）

**修复**：改成「力量与能量上限**各提高 1**」。

**⚠️ 该错误不致命**（游戏能正常玩，只影响显示 + 刷日志），
但它是**本项目第三次**「症状相似、根因不同」的坑，所以特别记一笔。

**已固化的预防**：脚本扫过全项目所有字符串字面量，
凡是含 2 个以上 `+` 或 `-` 的都列出来（当前 0 处）——
新增含 `#` 的描述文本时可以再跑一次。

---

### 27. ✅ 指令遗物：计数角标 + 动态列出已打出的卡名（2026-09-26）

用户要在遗物上「加一个计数并显示已打出过的卡名」。**引擎自带这套机制，不用自己造**：

| 需求 | 落点 |
|---|---|
| 图标上的**数字角标** | `ShowCounter => true` + `DisplayAmount`；变化时 `InvokeDisplayAmountChanged()` 通知 UI |
| 说明里的**动态文本** | `CanonicalVars` 里声明变量 + 说明写 `{变量名}`；`RelicModel.DynamicDescription` 会自动注入 |
| 显示**任意字符串** | 用 **`StringVar`**（字符串型 DynamicVar，`ToString()` 返回字符串），**不是**数值型 `DynamicVar` |

原版参照：`HappyFlower`（`ShowCounter` 显示「还差几回合」）；UI 侧 `NRelicInventoryHolder` 的 `%AmountLabel`。

**实现要点**：
- 状态里同时维护 `HashSet<ModelId>`（判重 = 「名称不同」）与 `List<string>`（显示名，**保持打出顺序**）
  —— ⚠️ 不能用 `Dictionary`，它不保证顺序。
- ⚠️ **达到门槛后仍继续记账**：角标封顶在门槛值（读作「还差多少」），但说明里的卡名清单必须继续更新。
- ⚠️ `DisplayAmount` 会被 UI 在**任意时刻**读取 —— 包括**图鉴/选人界面**（遗物还没有持有者，
  既无 `Owner` 也无战斗）。**先判 `IsMutable`、再兜 `try/catch`，绝不抛。**
- 取卡名用 `TitleLocString.GetFormattedText()`，失败退回 `ModelId.Entry`（三层兜底）。
- 每场战斗重置：角标靠「状态以战斗实例为键」天然归零；卡名清单在 `BeforeCombatStart` 清空。

**✅ 实机验证通过**（日志：`T2MOD-INDEX_FACTION` 开局、打赢 `SLUDGE_SPINNER_WEAK`、无任何异常；
§26 的 `{IfUpgraded}` 报错计数为 **0**，描述修复同时生效）。

**顺带观察（非 bug）**：日志出现一次
`奖励守门：重掷 10 次仍未出现「食指」牌，采用原始奖励。`
—— 与 §23 算的一致：食指可抽 15 张 / 池 417 张，一组 3 张命中率 10.1%，
重掷 10 次仍有约 **31%** 失败（约每三次奖励一次）。若要收紧，可提高上限、
失败后同稀有度兜底替换一张（可到 100%）、或多生成几张食指衍生牌。

---

### 28. 按手工表重做食指示威 17 张牌（含机制特效）—— 2026-09-26

用户在 `Desktop/司书-食指流派卡表.xlsx` 里**手工重做**了食指示威的 17 张牌，
在数值列之外新增了「效果」列 —— 也就是把此前一直「先略过」的**机制特效真正做了出来**。

**两个用户确认的机制定义**：
1. **「独一」= 牌组里没有任何同名卡** —— 是**构筑约束**，不是状态 buff。
   于是 `处于独一状态` = 扫牌组判重（`IndexState.IsUnique`）。
   这解释了两件事：为什么要把 4 张基础牌拆成 8 个不同名（让开局即独一），
   以及为什么奖励拿重复牌是**有代价的**（会破坏独一）—— 天然的构筑张力，是设计意图。
2. **「易伤」是乘法**（原版 `VulnerablePower` ×1.5）；**「易损」是加法**（每层额外 +1 点）——
   两个不同机制，易损自定义。

**机制盘点（重要：先查清哪些是现成件）**：

| 机制 | 结论 |
|---|---|
| 力量/强壮、虚弱、**活力**、易伤 | ✅ 原版 `StrengthPower` / `WeakPower` / `VigorPower` / `VulnerablePower` |
| **易损（加法）** | ⚠️ 自定义 `IndexFragilePower`：`ModifyDamageAdditive` 返回 `Amount` |
| **束缚** | ⚠️ 自定义。原版 `ChainsOfBindingPower` 是「**卡牌**被束缚无法打出」，**语义完全不同** —— 别被名字骗了 |
| **力量流失** | ⚠️ 自定义 `IndexStrengthLossPower`（负加法修正）—— **一个能力覆盖五处用法** |
| 消耗 / 抽牌 / 回能量 / 置入弃牌堆 | ✅ 全现成 |
| 「仅剑刃解放时可用」 | ✅ 重写 `IsPlayable`（`protected virtual`，**未被 `ConstructedCardModel` 封**）|

**落点**：
- `Cards/Index/IndexCards.cs`（17 张手写卡 + `IndexCard` 共同基类）、`Index/IndexState.cs`（公共判定）
- `Powers/IndexPowers.cs`（三个新能力）
- `tools/gen_cards.py` 的 **`SKIP_IDS`**：这 17 个 ID 不再由生成器产出（412 → 395）
- ⛔ 类名**沿用 `Page<ID>`**：ModelId 按类名算（`Slugify(type.Name)`），改名会让进行中的存档失效
- ⛔ 这 17 张**必须显式补进 `LibrarianCardPool`**：它们已不在 `LorPageRegistry` 里，
  但出现在起始牌组 → 会进 `ModelDb.AllCards` → Preload 读 `.Pool` → 不在池里就**打断整个 Preload**（§20）

**⛔ 本轮新踩的坑：`IsPlayable` 里的 `Owner` 会抛异常**
最初写成 `protected override bool IsPlayable => IndexState.HasBladeLiberation(Owner);` ——
但 **`CardModel.Owner` 内部有 `AssertMutable()`**，而 `IsPlayable` 会在**卡牌图鉴/卡牌库**里
被读取（那时是**规范实例**，非 mutable）→ 抛异常。
修法：先判 `IsMutable`（非可变实例返回 `true`），再兜 `try/catch`。
**这与 §27 遗物 `DisplayAmount` 是同一类坑**（「会被 UI 在任意时刻读取的成员必须防御」），
本轮已经是第二次，故一并写进 CLAUDE.md 作为通用规则。

**⚠️ 实现时做的解读（已随方案获批，但实机后请留意手感）**：
1. **激流送葬「每次命中追加 7 点伤害」按每一段都 +7 实现**（1+7=8/段 × 7 段 = **56**；
   升级 10 段则 80）。数字偏大，若本意是「整张牌总共 +7」需改。
2. 多段攻击的「伤害 +N」一律按**每段 +N** 实现（执行指令 / 残酷刑罚 / 铁索捆缚）。
3. 「失去与受到伤害等值的力量」用**本次攻击的伤害数值**（非实际扣血量，后者会被格挡影响）。
4. 搜捕目标的手牌门槛按「基础 7、升级降到 5」实现（升级让触发**更容易**）。
5. 全部 17 张里**只有苦行之刃是扣自己力量**，其余都是扣敌人（用户中途确认）。

**仍未实机验证**：本轮只做到「编译 0 警告 0 错误 + 部署 + 进包核实」。

---

### 29. ⛔ 卡池里一张 `CardType.Power` 都没有 → **进商店黑屏**（2026-09-26）

**症状**：走进商店房间直接黑屏。

**日志**：
```
[ERROR] System.InvalidOperationException: Can't generate valid rarity for merchant card type Power
with card options: CARD.T2MOD-PAGE000002,CARD.T2MOD-PAGE000003,...
   at ...MoveToMapCoordAction...   ← 进商店时触发
```

**根因**：商店固定有一个 **Power（能力）卡槽** ——
`MerchantInventory._coloredCardTypes`（`:17-21`）写死了 5 个彩色卡位：
`Attack, Attack, Skill, Skill, **Power**`。
而本项目的卡池是 **395 张书页卡 + 一些基础/手写卡，全是 `Attack` / `Skill`，一张 Power 都没有**
（抓取数据里的「装备」页因为 `骰子与效果` 为 `-` 被生成器跳过了）。

于是 `CardFactory.CreateForMerchant`（`:40-54`）里
`GetNextAllowedRarity(rarity, r => options.Any(c => c.Rarity == r && c.Type == type))`
在池子里找不到「Rare + Power」的候选 → 抛异常 → **商店房间异常 → 黑屏**。

**⚠️ 这是与 §19 同一类陷阱的第二种表现**：
> **池子必须覆盖游戏会点名的类别。**
§19 点名的是**稀有度**（奖励只抽 Common/Uncommon/Rare，池内不能全 Basic），
本节点名的是**卡牌类型**（商店固定要一个 Power）。

**教训**：做自定义卡池时，要先想清楚「游戏会在哪些地方、按什么维度去池子里点菜」——
已知至少两处：卡牌奖励（按稀有度）、商店（按类型 + 按稀有度）。

**修复**：把抓取数据里跳过的那批「装备」页实现成 `CardType.Power` 卡 ——
「装备」在 LoR 里本就是**持续生效**的页面，正对应 StS2 的 Power 牌。本次先做两张：
* **乾**（原页 701021，0 费 Rare Power）：本回合造成的伤害提高 2 点（升级 3）
* **坤**（原页 701022，0 费 Rare Power）：本回合受到的伤害降低 30%（升级 40）

配套 `Powers/TrigramPowers.cs`（`QianPower` / `KunPower`），都是「本回合」自身增益，
在承载者回合结束时自清（本项目已查证：**Power 层数不会自动递减**，得自己清）。
`KunPower` 的层数存的就是**减伤百分比**（30 → 受到 70%），所以升级 40% 能自然生效。

**⚠️ 其余 10 张装备页没有实现**：它们的效果多依赖「指定 1 名友方角色」这类
**多人/同伴机制**（未署名合同系列的互换、傀儡线等），在 StS2 里没有对应概念，
硬凑就是瞎编 —— 等用户给设计。

---

### 30. ✅ 战斗形象换成「食指苦行者」Spine 骨架（2026-09-26）

长期待办「战斗中的角色形象仍是铁甲战士」**关闭**。做法是**在 C# 里运行时构造 Spine 资源**，
`CustomVisualPath` 那条路完全没走。资产在 `Desktop/请阅读00---t2MOD开发/食指苦行者SD/spine/`。

**推翻了此前的判断**：旧笔记写「必须装 Godot 编辑器 + spine-godot 导入插件」——**不成立**。
游戏发布版里**导入插件已被剥掉**（DLL 里 `ImportPlugin` 符号为 0，启动还报
`Unable to load GDExtension interface function editor_add_plugin()`），但 spine-godot 把
`load_from_file` / `load_from_atlas_file` 导成了**运行时可调方法**，所以能在代码里把三个资源拼出来。
先例：Nexus 的 `Custom Skeleton Loader`（mod 505）。

落点与要点：
* `Characters/IndexAsceticVisuals.cs` —— 构造逻辑 + 全程 `Log.Info`（`[T2Mod/Spine]` 前缀）
* `Characters/LibrarianFactionBase.CreateCustomVisuals()` 覆写一次覆盖全流派
  （返回非 null 会**完全绕过** `CustomVisualPath` 的场景加载）
* 资产进包见 `tools/build_ctex_pck.py` 的 `spine_files()`：`.ctex` + `.spine-json` + `.atlas`
* 动画走覆写 `GenerateAnimator`（**不是** BaseLib 的 `SetupCustomAnimationStates` ——
  后者拿不到 `creature`，做不到原版那套「低血量切 `low_health_loop`」的条件分支）

⛔ **踩过：图集页 `.ctex` 必须和 `.atlas` 同目录**。spine-godot 按「atlas 所在目录 + 页名」
找纹理，放错目录只打印一行 `Can't load texture`，然后**拿着空纹理继续跑，渲染时直接段错误闪退**
（没有崩溃日志、托管异常也没有）。现已加「建 SpineSprite 之前先探纹理」的主动拦截。

⛔ **手写 Spine JSON 的坑**（都在 `食指苦行者SD/spine/README.md` 里）：
旋转关键帧字段是 `value` 不是 `angle`（写错不报错、骨骼一动不动）；
atlas 区域之间**不能有空行**（会被当成新的一页）；atlas 必须 **LF 换行**；
网格 attachment 必须开 `triangleRendering`。

### 31. ✅ 生成卡数值重做 + 效果补全（2026-09-26）

395 张生成卡此前是**机械映射 + 零效果**。重做了数值并补上效果，覆盖率 0 → 315/395。
**用户手写的卡一律未动。**

**修掉的四个结构性 bug**：
1. **格挡取「求和」而伤害取「平均」**（同一张卡两套口径）→ 产出过 3 费 24 伤 + **22 格挡**、
   2 费 **22 格挡**、连**普通**卡都有 18 格挡。
2. **光芒 4~7 被硬钳成 3 费** → 46 张**系统性欠费**。
3. **0 费卡有真实输出** → 39 张，含 0 费 15 伤普通卡。
4. **`反击` 骰被当普通骰** → 23 张卡白拿属性（它本该只在拼点赢时结算）。
   旧正则把 `反击` 当独立骰种，而数据里它永远是**前缀**（`反击斩击4~8`）。

新模型（`gen_cards.py` 的 `normalize()`）：费用仍由 `光芒消耗` 决定（保住相对强度序），
但伤害/格挡按**每费预算** `{0:8, 1:10, 2:15, 3:22}` 重新分配，
`total = 预算 × (载荷/同费中位)^0.65` 再钳区间。
⚠️ **效果从同一份预算里扣**，否则「曲线上的数值 + 白送的效果」是双重计价；
但**扣完的下限是绝对值 2，不是 `0.6×预算`** —— 用后者会把效果重的卡抬回 0.6 倍，整体超额。

**效果**：`效果分类`/`机制标签` → 已有能力（威力→Vigor、光芒→能量、抽取→抽牌、
麻痹/虚弱→Weak、易损/破绽→项目的加法易损、束缚→Bind…）。
图书馆特有机制各写了 Power（`Powers/LorPowers.cs`）：守护/流血/烧伤/烟气/混乱/充能/震颤/妖灵/腐蚀。
**拼点**（交锋+清算共 18 张）：比本卡总伤害与目标意图伤害，高于则伤害生效并作废其攻击。

⛔ **踩过：自伤型 Power 的递归**。`Hook.AfterDamageGiven` 的调用点就在 `CreatureCmd.Damage`
里面 —— 流血造成的伤害若带 `dealer`，会**再触发自己** → 无限递归。
实测 5 层流血打出 **5+4+3+2+1 = 15 点**（应为 5）。**自伤时 `dealer` 必须传 null**。
腐蚀更甚：它挂的是 `AfterDamageReceived`（受伤触发，与 dealer 无关），
**传 null 拦不住**，必须有 `_resolving` 重入保护。

### 32. ⛔ 两处「手写卡不算本阵营」的守门 bug（2026-09-26）

用户反馈「阳的卡应该也属于食指」，查下来是**两个独立的 bug**，都不在数据里：

1. **手写卡根本不算任何阵营**：`LibrarianRewardGate.ContainsFactionCard` 原本只认
   `result.Card is LorPage` —— 而十七张食指示威是 `IndexCard`、**不是 `LorPage`**，
   所以**它们从来不算食指**。已加第二条分支（并显式排除乾/坤 —— 它们是图书馆的卦象页，
   不是食指，否则奖励守门会被两张充数用的 0 费能力牌蒙混过关）。
2. **乱码势力名 `rnfmabj` 认不出来**：它的卡名就是「指令接收-Ⅱ」「不祥之力」「盲目信念」
   「都市之意」——明明是食指的牌，但势力字段是乱码名。
   已在生成器加 `FACTION_ALIASES`，把规范名追加进**机制标签**（`势力` 字段保留原始值）。

⚠️ **标签密度表会误导**：它只统计生成卡。修好后「食指」从 **0 → 6 张可抽**，
表上仍显示「10 次重掷失败 66.5%」，但算上用户手写的 15 张可奖励食指示威，
真实失败率约 20%。生成器里已加警告，别照着表做流派决策。

---

### 33. ⛔ 基础牌**没有 `CardTag`** → 原版按标签找牌的逻辑抛异常（2026-09-26）

**症状**（用户报）：用**指令（食指）流派**拿到**原版遗物「巨大扭蛋」**（`LargeCapsule`）时
**卡住** —— 但**界面还能操作，只是流程走不下去**。

**根因（已定位，非猜测）**：`LargeCapsule.AfterObtained`（`Core/Models/Relics/LargeCapsule.cs`）里：

```csharp
return character.CardPool.AllCards
    .First((CardModel c) => c.Rarity == CardRarity.Basic && c.Tags.Contains(CardTag.Strike));
```

`Enumerable.First(...)` 是**找不到就抛 `InvalidOperationException`** 的那个重载。
而本项目的基础牌**一条 `CardTag` 都没有** ——

* 原版：`StrikeIronclad` 声明 `protected override HashSet<CardTag> CanonicalTags
  => new HashSet<CardTag> { CardTag.Strike };`
* 本项目：`StrikeLibrarian` / `DefendLibrarian` / `IndexStrike1-4` / `IndexDefend1-4`
  **全都没有 `CanonicalTags`**（grep `Tag` 零命中）

⇒ 司书卡池里按 `Basic + Strike` 找 → 找不到 → 抛异常 → 异常被 Godot 的 `Callable`
边界吞掉（**游戏不崩**）→ `AfterObtained` 后面那半截永不执行 →
**「能操作但流程走不下去」**。这就是 §21 / §25 那个症状模式的第三次出现。

⚠️ **影响面远大于巨大扭蛋**：任何「按 `CardTag.Strike` / `CardTag.Defend` 找玩家的基础牌」
的原版逻辑，在自定义角色上都会炸。这是**自定义角色的通用坑**，不是这一件遗物的问题。

**修法（已实施）**：给四类基础牌补标签 —— `IndexBasicCard` 基类按 `damage > 0` 二选一，
`StrikeLibrarian` / `DefendLibrarian` 各补一条。**改的是引擎要求的元数据，不是数值。**

⛔ **写法有坑**：BaseLib 把 `ConstructedCardModel.CanonicalTags` 声明成了
`protected sealed override`，**直接覆写会编译不过**（`CS0239 继承成员是密封的`）。
正确写法是构造函数里调 **`WithTags(params CardTag[])`**：
```csharp
WithTags(damage > 0 ? CardTag.Strike : CardTag.Defend);
```
（`CanonicalTags` 的默认实现是**空集合**，所以不写就等于一张都没标签 —— 这就是前面全漏的原因。）

⛔ **教训**：自定义卡牌**不能只写数值和描述**。原版会按 `CardTag` 反查玩家的牌，
缺标签 = 迟早炸，而且症状五花八门（哪件原版内容先按标签找牌，就表现在哪）。
已修的只是**已知会炸的那处**；别的原版功能按别的标签反查时，可能还有同类雷 ——
新加自定义基础牌时**先想清楚它该带哪些 `CardTag`**。

---

### 34. ✅ 食指苦行者战斗动画：三种攻击随机 + 被完全格挡时补「闪避 / 招架」（2026-09-26）

骨架能显示之后，动画还有两处观感问题：**攻击动作永远同一个**、**被挡下时毫无反应**。

落点：
* `Patching/SpineVariant.cs` —— 「一组可以随机挑一个的触发名」的挑选器
* `Patching/RandomAttackPatch.cs` —— 把 `"Attack"` 随机改写成三种攻击之一
* `Patching/BlockedReactionPatch.cs` —— 被挡下时补发「闪避 / 招架」
* `Characters/LibrarianFactionBase.GenerateAnimator` 覆写 —— 动画状态机（一次覆盖全流派）

**为什么覆写 `GenerateAnimator` 而不是用 BaseLib 的 `SetupCustomAnimationStates`**：
后者**拿不到 `creature`**，因而做不到原版那套「低血量切 `low_health_loop`」的条件分支
（判据 `CharacterModel.IsLowHealth(creature)`）。`GenerateAnimator` 签名里就有 creature，
可以逐句照抄原版 `CharacterModel.GenerateAnimator`（`CharacterModel.cs:247-265`），只换动画名。
✅ 与 BaseLib 不冲突：`GenerateAnimatorPatch` 是 prefix，`SetupCustomAnimationStates` 返回 null
时才落到方法本体；我们没覆写那个，所以默认返回 null ⇒ 本体执行 ⇒ 走到我们的覆写。

⛔ **Spine 动画本身没有随机分支**：`CreatureAnimator.SetTrigger` 是拿触发名去
`_anyState.CallTrigger(trigger)` **按顺序取第一个条件成立的分支**，所以「触发名 → 动画」是死的。
要随机只能**在触发名进来的时候做手脚** —— 用 Harmony prefix 把原版的 `"Attack"` 改写成
`AttackBlunt` / `AttackPierce` / `Attack`（斩击沿用原触发名，省一次注册）。
作用域靠 `HasTrigger(AttackPierce)` 认「**这是我们的 animator**」——
⛔ 别改成判「是不是玩家」，那要拿 character/creature，容易出岔子。

⛔ **不要纯随机**：只有两三个候选时，纯随机会有 1/3~1/2 的概率**连着播同一个**，
观感上像是「随机没生效」。所以按 animator 实例（`ConditionalWeakTable`）记住上次的选择并排除。
随机源用 `Rng.Chaotic`（按挂钟播种），**不动战斗的随机种子**。

⛔ **被完全挡下时游戏压根不发 `Hit`**：`CreatureCmd.Damage` 里是
```csharp
if (damage > 0)                    // damage 是**未被格挡**的部分
    hitTriggers.Add(TriggerAnim(receiver, "Hit", 0f));
```
所以「闪避 / 招架」**不是替换受击动画，而是补一个游戏没给的事件**。
挂在 `Creature.LoseHpInternal` 的 postfix 上，用返回值
`DamageResult.UnblockedDamage = currentHp - CurrentHp` 判「完全没掉血」——
它是**实际掉的血**（已过格挡结算与上下限钳制），比自己猜「挡没挡住」精确，
也比同路径上游的 `WasFullyBlocked` 更宽松（闪避同样算）。
⚠️ **刻意的取舍**：按「本次伤害实际掉血为 0」触发，**不限于敌人攻击** ——
中毒、能力之类的 0 伤害来源同样会触发。想收窄成「只对敌人攻击生效」，
在补丁里判 dealer 的来源即可。

**调试岔口（值得保留的做法）**：`ModEntry` 里 `PatchAll` 之后调
`IndexAttackVariants.ReportStatus()`，把 `SetTrigger` 的 prefix 数量打进日志（期望 1）。
因为「补丁没挂上」和「游戏没发触发」在日志里长得**一模一样**（都是什么都没有），
这一个日志就是用来分开它们的。

**骨架资产核对**：`index_ascetic.json` 里
`attack / attack_blunt / attack_pierce / attack_slash / cast / die / dodge / guard / hurt /
idle_loop / low_health_loop / move / relaxed_loop / revive` **全部存在**，
代码引用的动画名一个不差。

📌 排查期间曾加过一份**临时诊断** `Patching/SpineTriggerTrace.cs`
（把 `NCreature.SetAnimationTrigger` 的触发名记进日志），定位完后**已整份删除**。
它当时是**未跟踪**文件，所以删掉在 git 里不留痕迹。
⚠️ 但**当前部署的那份 DLL 里还带着它** —— 源码已删，**需重新部署才与源码一致**。

⚠️ **尚未实机验证**（2026-10-01 那次启动 T2Mod 是「已禁用」状态，见下）。

---

## 开发工具链（2026-09-23）

本次没有改动任何模组功能代码，只搭了开发工具链。

### 新增文件

| 文件 | 位置 | 作用 |
|---|---|---|
| `CLAUDE.md` | 项目根 | 项目说明书（给 AI 看）：硬约束、卡牌/遗物代码骨架、资源规范、踩坑清单。**内容比本日志更详细，做模组前先读它。** |
| `.claude/settings.json` | 项目内 | 权限白名单 12 条：`deploy.py`、`dotnet build`、`build_ctex_pck.py`、`decompile_sts2.py`、`ilspycmd`、复制产物、查看 Mods 目录 |
| `.claude/hookify.block-ilspy-output-into-mod-tree.local.md` | 项目内 | 拦截「反编译输出指向项目树」 |
| `.claude/hookify.warn-rebuild-after-mod-code-edit.local.md` | 项目内 | 提醒「改了 `.cs` 要 build + 部署」 |
| `.gitignore` | 项目根 | 排除 `bin/`、`obj/`、`__pycache__/`、`.claude/settings.local.json` |
| `deploy-t2mod` (skill) | `~\.claude\skills\` | 构建 + 部署一条龙，前置校验游戏是否已退出 |
| `sts2-ilspy-reference` (skill) | `~\.claude\skills\` | 反编译 `sts2.dll` / `BaseLib.dll` 成可搜索的 C# 树 |
| `T2Mod 工具与使用方法.md` | 桌面 | 给人看的速查文档 |

### 运维约定

- **从项目目录启动会话**（`cd t2/T2Mod` 再 `claude`）。`CLAUDE.md`、`.claude/` 下的规则和
  权限都是 **cwd 相对**的，从别的目录启动会全部静默失效。两个 skill 装在用户级，不受影响。
- **hookify 规则文件只能写纯 ASCII**：插件用 `open()` 不指定 encoding 读取，Windows 下按
  GBK 解码，含中文会抛 `UnicodeDecodeError` 并被吞掉 → 规则静默失效（不报错、就是不触发）。
  中文说明写进 skill，规则里写 `Details: skill <name>` 指过去。
- 项目已 `git init`，**尚未做第一次 commit**。

### 修正与勘误

- **本文档原「部署命令」一节漏了 `T2Mod.pck`**（`deploy.bat` 本身没漏，它第 10 行有复制）。
  `T2Mod.pck` 在项目根目录、不在 `bin/` 下，手动部署时最易漏，漏了会导致卡图/图标不更新。
  现已补上（见下方「部署命令」）。
- **`02_卡牌开发.md` / `03_遗物开发.md` 的 API 描述多处已过时**，勿信。已核实的差异见
  `CLAUDE.md`「踩过的坑」，主要有：卡牌构造函数第 5/6 参数是 `showInCardLibrary`/`autoAdd`
  （不是 `canUpgrade`/`isUnique`）；`RelicLoc` 只有 3 个位置参数；没有 `WithExhaust()` /
  `WithRetain()`；`CustomPortraitPath` 必须指向 `.ctex` 而非 `.png`。
- **⚠️ 修正「关键踩坑记录 §8」的说法（2026-09-25）**：§8 把两件不同的事混为一谈了。
  准确机制是：
  - `[Pool]` 特性本身**不注册**，它只是元数据；真正注册的是 `CustomContentDictionary.AddModel()`
    （读该特性后调 `ModHelper.AddModelToPool`）。
  - `AddModel` 内部用 `RegisterType`（`HashSet<Type>`）去重，**重复调用无害**。
  - 唯一会抛 `DuplicateModelException` 的是 **`new` 一个已注册的模型**：
    `ModelDb.Init` 已把模组里所有 `AbstractModel` 子类实例化注册，`AbstractModel`
    构造函数（`AbstractModel.cs:76-87`）检测到 ID 已被占用即抛。
  - 所以「三重来源」的真正含义不是「三处都会注册所以冲突」，而是
    **「构造函数 + `[Pool]` + `AddModel` 共存时，只要有一处是 `new` 就会炸」**。
    现有 4 张卡（`autoAdd: false` + `[Pool]` + `AddModel`）是安全组合，无需改动。
- `Patching/ExamplePatches.cs` 目前 **100% 是注释** —— 项目当前有 **0 个真实 Harmony patch**，
  `PatchAll` 是空操作。
- `Mods\T2Mod\librarian_portrait.png` 是已删除旧版司书角色的残留，代码中 0 引用，可清理（未动）。
  注意：**新版司书不使用它** —— 骨架版继承 `PlaceholderCharacterModel`，美术全套复用铁甲战士。

---

## 发布到 GitHub（2026-10-02）

仓库：`https://github.com/xinghaoz373-crypto/AItest--t2MOD--Librarian`（Public）
—— **仓库名 ≠ 模组名**：模组内部标识仍是 `T2Mod`，只有 GitHub 仓库用了这个带连字符的名字。

### ⛔ 为什么模组不能跟着改名（重要，别再试一次）

曾打算把模组 id 一起改成 `AItest--t2MOD--Librarian`，**技术上不可行**：

- 模型 id 的前缀（日志里的 `T2MOD-LIBRARIAN_CHARACTER`）**不是**从 `T2Mod.json` 的 `id` 来的。
  BaseLib 的 `PrefixIdPatch`（`Baselib.Patches.Content/PrefixIdPatch.cs:33`）是
  `IdCache[type] = type.GetPrefix() + __result`，而 `TypePrefix.GetPrefix()`
  （`BaseLib.Extensions/TypePrefix.cs:20`）取的是 **C# 命名空间的根段**，大写后加 `-`。
- 所以**改 manifest 的 `id` 完全不会改变任何模型 id**；真要改只能改命名空间，
  而 **C# 标识符不允许连字符**（`--` 会被解析成减减运算符），编译直接失败。
- 结论：连字符只能出现在仓库名里。模组侧要改名就得用一个合法标识符，且牵动
  `AssemblyName` / `RootNamespace` / 全部 `namespace` / `.pck` 名 / 部署路径 / 旧存档。

### 构建路径不再硬编码（`T2Mod.csproj`）

原来 `SteamCommonDir` 写死 `D:\SteamLibrary\...`，别人克隆下来必然构建失败。现改为分级探测：

1. `-p:SteamCommonDir=…` 或环境变量 `STEAM_COMMON_DIR`
2. 扫 Steam 的 `libraryfolders.vdf`（支持游戏装在非默认库 —— 本机就是这种情况：
   主目录在 `C:\Program Files (x86)\Steam`，游戏在 `D:\SteamLibrary`）
3. 常见默认路径兜底
4. 都失败则由 `VerifyGamePath` target 报 `T2MOD001`，附可直接复制的修复命令

踩到的两个坑（都已验证修复）：

- **`<Reference>` 的 `HintPath` 在评估阶段就解析，比任何 Target 都早** —— 所以探测逻辑
  不能放 Target，只能用属性函数在 `PropertyGroup` 里算完。
- **`Split(';')[n]` 越界会让 MSBuild 直接抛 `MSB4184` 终止构建**，不是返回空串。
  库数量不定，所以末尾固定补 6 个 `;` 占位，多出来的槽位是空串、由 `!= ''` 挡掉。
  ⚠️ 第一版探针只测了 `[0]` 和 `[1]`，没暴露这个问题 —— 测边界要测到越界的那一档。

`deploy.bat` 同步改为向 MSBuild 问路径（`dotnet msbuild -getProperty:SteamCommonDir`），
不再三处硬编码同一个路径。

### 本次新增的文件

| 文件 | 用途 |
|---|---|
| `LICENSE` | MIT，**只覆盖 C# 源码** |
| `NOTICE.md` | 素材归属（Project Moon / Mega Crit）+ 非官方粉丝作品免责声明 |
| `.gitattributes` | 二进制标记 + LF 归一 + `*.bat` 保留 CRLF |

`tools/*.py` 的桌面路径改为 `T2MOD_DESKTOP` 环境变量可覆盖（本机默认值不变）。

### 当时的状态

- ✅ 仓库整理、构建路径探测、授权与归属声明全部完成
- ⏳ **`.pck` 尚未重建** —— 最后一份是 09-26 20:06，其后有 10+ 个 `.cs` 改动，
  发 Release 前必须先 `dotnet build -c Release` + `py tools/build_ctex_pck.py`
- ⏳ 推送与 Release 待用户手工执行（走 HTTPS + Git Credential Manager，未装 `gh`）

---

## 当前文件结构

> [!OUTDATED: 下面这棵树停留在 2026-09-19 左右的规模，**缺** `Cards/Generated/`、
> `Characters/Factions/`、`Powers/`、`tools/`、`DESIGN_FACTIONS.md` 等后来新增的内容。
> 更接近现状的树见 `CLAUDE.md` 的「项目结构」一节。此处只补齐根目录的新增文件。]

```
t2/T2Mod/
├── T2Mod.csproj
├── T2Mod.json (v0.7.0)
├── T2Mod.pck                    ← 资源包（4 卡面 + 2 图标，共 12 文件）
├── deploy.bat
├── CLAUDE.md                    ← 项目说明书（给 AI 看，2026-09-23 新增）
├── LICENSE                      ← MIT，只覆盖 C# 源码（2026-10-02）
├── NOTICE.md                    ← 素材归属 + 非官方粉丝作品免责声明（2026-10-02）
├── README.md                    ← 面向使用者（2026-10-02 重写，此前是模板原文）
├── .gitattributes               ← 二进制标记 + LF 归一（2026-10-02）
├── .gitignore                   ← 排除 bin/obj/__pycache__（2026-09-23）
├── .claude/                     ← settings.json（权限白名单）+ 2 条 hookify 规则（2026-09-23）
├── assets/
│   ├── continuous_slash.png / .ctex      ← 连续切割遗物图标（竖版 335×410）
│   ├── continuous_slash_card.png / .ctex ← 连续切割卡面（横版 500×380）
│   ├── ominous_force.png                  ← 不祥之力源图（竖版 335×410）
│   ├── ominous_force_card.png / .ctex     ← 不祥之力卡面（横版 500×380）
│   ├── ominous_force_power.png / .ctex    ← 不祥之力能力图标（竖版）
│   ├── clone_copy.png                     ← 克隆复制源图（竖版 335×410）
│   ├── clone_copy_card.png / .ctex        ← 克隆复制卡面（横版 500×380）
│   ├── calm_mind.png                      ← 平心静气源图（竖版 335×410）
│   └── calm_mind_card.png / .ctex         ← 平心静气卡面（横版 500×380）
├── Bootstrap/
│   └── ModEntry.cs              ← 注册 9 卡牌 + 1 Power + 1 Relic（共 11 次 AddModel；
│                                   角色与卡池自动注册，不在此列）
├── Cards/
│   ├── ContinuousSlash.cs       (autoAdd: false，含 CustomPortraitPath)
│   ├── OminousForce.cs          (含 EnergyDebtPower，能力有图标)
│   ├── CalmMindCard.cs          ← 平心静气（5伤害+选牌丢弃+抽牌）
│   ├── CloneCopy.cs             ← 克隆复制（伤害+格挡+复制最高费牌）
│   ├── StrikeLibrarian.cs       ← 司书打击（Basic 1费 6伤害，升级+3；LibrarianCardPool）
│   ├── DefendLibrarian.cs       ← 司书防御（Basic 1费 5格挡，升级+3）
│   ├── PageSlash.cs             ← 书页斩（Common 1费 7伤害）──┐
│   ├── ChainPages.cs            ← 连页斩（Common 1费 4伤害×2）├ 这 3 张是充奖励池的
│   └── BindTome.cs              ← 装订（Common 2费 13格挡）  ──┘ 必需项，见 §19
├── Characters/                  ← 司书角色（2026-09-25 骨架版重建）
│   ├── LibrarianCharacter.cs    ← 继承 PlaceholderCharacterModel（零自制美术）
│   └── LibrarianCardPool.cs     ← 专属卡池（IsShared => false）
├── Relics/
│   └── ContinuousSlashRelic.cs  ← 连续切割（商店遗物：选最多5张牌变连续切割）
└── Patching/
    └── ExamplePatches.cs
```

**已删除**: `Cards/ThunderStrike.cs`（2026-09-19）、`Characters/LibrarianEntry.cs`（旧版司书，2026-07-06；已于 2026-09-25 以骨架版重建）、`Relics/TransferPassiveRelic.cs`

---

## 待办事项

> **下次从这里继续**: 2026-09-26 一天做了 17 个提交（§20-§33）。
> ⚠️ **最近几轮的改动大多还没实机验证** —— 下次第一件事是**把下面那份清单一次性跑完**。

### ⭐ 下次第一件事：一次性实机验证（最近几轮都没测）

0. **开测前先做两件事**（2026-10-02 加）：
   * 上次启动（10-01）**T2Mod 是「已禁用」状态** —— 日志里
     `Skipping loading mod T2Mod, it is set to disabled in settings`，
     整份日志 0 条 `[T2Mod/...]`。**先在游戏里把它启用**。
   * **重新部署一次**：当前部署的 DLL（09-26 20:20）里还带着已删除的临时诊断
     `SpineTriggerTrace.cs`（见 §34），重新部署后 DLL 才与源码一致。
1. **进商店**是否正常（§29 修的「卡池没有 Power 卡 → 商店黑屏」）
2. **食指 17 张牌**的数值与效果（§28 按手工表重做，含易损/束缚/力量流失三个新能力）
   —— 尤其 **激流送葬**的伤害量（我按「每段 +7」实现 = 56，偏强，可能与本意不符）
3. **未解禁**状态是否出现 / 拿到剑刃解放后消失；三张「仅剑刃解放可用」的牌是否变灰
4. **选人界面立绘 / 顶栏图标 / 地图标记**是否变成「食指苦行者」；各能力与遗物图标
5. 坤 / 乾 两张新卡（0 费 Power）是否正常：乾 → 本回合伤害 +2；坤 → 本回合受伤 -30%
6. 书页斩 / 连页斩 / 装订 是否彻底消失（已按用户要求删除）
7. **战斗动画**（§34）—— 每次攻击在三种动作间随机、且**不连着重复**；
   被完全挡下时播「闪避 / 招架」。日志搜 `[T2Mod/Spine]`：
   * `SetTrigger 补丁状态：prefixes=1` —— 补丁挂上了没
   * `攻击动作随机到 ...` —— 触发名到底有没有来

### 待设计 / 待办
- **10 张「装备」页待用户设计** —— 数据里剩下那些多依赖「指定 1 名友方角色」的同伴机制，
  StS2 无对应概念，硬凑就是瞎编（已实现乾 / 坤两张，同时也是修商店所必需）
- [x] ~~战斗中的角色形象仍是铁甲战士~~ —— **2026-09-26 已完成**，见 §30。
  （旧描述「`CustomVisualPath` 要的是 `.json`+`.atlas`+`.png`」不准确：它收的是 `.tscn`，
  且实际做法是覆写 `CreateCustomVisuals()` 在运行时构造，绕开了 `CustomVisualPath`。）
- [x] **战斗动画：三种攻击随机 + 被完全格挡时「闪避 / 招架」** —— **2026-09-26 代码完成**，见 §34。
  ⚠️ **尚未实机验证**
- 商店的能力槽目前只会刷出乾 / 坤（池里仅这两张 Power）
- 流血流派还没有自己的专属遗物与美术

- [x] **实机验证平心静气** — 已修复「选牌后未丢弃」bug，实机确认选牌 + 丢弃正常（2026-09-19）
- [x] **首次 git 提交** — 分支 `main`，35 个文件（2026-09-23）。身份 `Administrator <administrator@localhost>`，**仅本仓库生效**（全局未配置 git 身份，见下方「开发工具链」）
- [x] **重建司书角色（骨架版）** — 2026-09-25 代码完成 + 部署成功。零自制美术（`PlaceholderCharacterModel` 复用铁甲战士）、自建专属卡池 `LibrarianCardPool`、5 张司书牌（2 Basic + 3 Common）+ 复用平心静气作招牌。另查出并修复「卡池全 Basic 导致奖励崩溃」的隐藏陷阱（§19）。机制与美术留待后续
- [x] **第一次实机验证司书 —— 失败，已定位修复**（2026-09-26，见 §20）。❗该节含**根因订正**：初版把根因写成「BaseLib 自定义池注入失效」，实为 `ModEntry` 用**一个大 try/catch** 包住全部注册、其中 `AddModel(typeof(EnergyDebtPower))` 必抛（Power 没有池类型），于是**其后所有注册被静默跳过**（含 5 张司书卡与遗物）→ 池为空。已改为逐个 try/catch + `Log.Info/Error`，并删掉那行 Power 注册
- [x] **第 2 轮：司书「能点但点不中」→ 开局成铁甲战士** — 已修（§21）：`StartingRelics` 不能为空
- [x] **第 3 轮复测：司书跑通**（§22）—— HP/牌组/战斗/奖励/存档全部正常
- [x] **⭐ 流派系统原型**（§23）—— 大混池 412 张 + 纯代码选人界面 + 奖励守门，全部实机验证通过
- [x] **阶段 4：卡图管线** — 412 张书页图 → `.ctex` → 44MB `.pck`（§阶段4，同日完成）
- [x] **食指示威 17 张牌按手工表重做**（§28）—— 含机制特效 + 3 个新能力。⚠️ 尚未实机验证
- [x] **图标接上真实素材 +「未解禁」状态 + 删掉 3 张充池卡**。⚠️ 尚未实机验证
- [x] **修「进商店黑屏」**（§29）—— 卡池补 Power 卡（乾 / 坤）。⚠️ 尚未实机验证
- [x] **角色 UI 换用「食指苦行者」立绘**（选人 / 顶栏 / 地图；战斗形象见上「待设计」）
- [ ] **机制特效（其余流派）** — 流血/烧伤/烟气等目前仍只是**筛选标签**
- [ ] **（独立项）编译期/运行期 BaseLib 版本对齐** — `.csproj` 引用 3.3.5，游戏实际加载 **3.4.7**（NuGet 上有 3.4.7）。按决定未动
- [x] **（观察项）选人时 `SelectCharacter_Patch3` 越界异常** — 已确认是 `StartingRelics[0]` 空数组所致（§21），随修复消失，未再复现
- [ ] **添加更多卡牌** — 扩展无色牌池
- [ ] **司书专属机制** — 书页/印记等，含配套 Power；卡池目前仅骨架规模
- [ ] **司书自制美术** — 骨骼动画（Spine）、卡面、选人图标；目前全为占位
- [ ] **重建遗物「转移的被动」** — 待司书机制确定后加入

---

## 部署命令

**首选**（会先校验游戏是否已退出，改过 `assets/` 时加 `--with-pck` 重打包卡图）：

```bash
py "C:/Users/Administrator/.claude/skills/deploy-t2mod/scripts/deploy.py"
```

**手动等价操作**：

```bash
cd C:/Users/Administrator/t2/T2Mod
py tools/build_ctex_pck.py          # 仅在改了 assets/ 时需要，重新生成 T2Mod.pck
dotnet build -c Debug
cp bin/Debug/net9.0/T2Mod.dll  "D:/SteamLibrary/steamapps/common/Slay the Spire 2/Mods/T2Mod/"
cp bin/Debug/net9.0/T2Mod.json "D:/SteamLibrary/steamapps/common/Slay the Spire 2/Mods/T2Mod/"
cp T2Mod.pck                   "D:/SteamLibrary/steamapps/common/Slay the Spire 2/Mods/T2Mod/"
```

> ⚠️ **`T2Mod.pck` 在项目根目录，不在 `bin/` 下** —— 手动部署时最容易漏这一个，
> 漏了会导致卡图/图标不更新。

**重要**: STS2 不支持 DLL 热重载，每次部署后必须**完全关闭游戏 → 重新启动**。
退回主菜单**不算**退出 —— 进程还在，文件被锁，改动不会生效。

## 调试

游戏日志位置: `%APPDATA%/SlayTheSpire2/logs/godot.log`

```bash
grep -iE "error|exception|T2Mod|duplicate" godot.log | grep -v "RID\|shader\|leaked\|freed"
```
