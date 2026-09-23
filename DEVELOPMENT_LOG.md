# T2Mod 开发日志

> **最后更新**: 2026-09-23
> **状态**: 角色已移除；卡牌 4 张 + 商店遗物「连续切割」已注册；4 张卡牌均有横版卡面（`.ctex`）、能力「不祥之力」+ 遗物「连续切割」均有图标（`.ctex`）；连续切割为「手中同名卡牌减费（棘轮·只降不升，每回合重置）」；已修复 raw `.png` 无法加载的 BUG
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
- `Patching/ExamplePatches.cs` 目前 **100% 是注释** —— 项目当前有 **0 个真实 Harmony patch**，
  `PatchAll` 是空操作。
- `Mods\T2Mod\librarian_portrait.png` 是已删除司书角色的残留，代码中 0 引用，可清理（未动）。

---

## 当前文件结构

```
t2/T2Mod/
├── T2Mod.csproj
├── T2Mod.json (v0.6.0)
├── T2Mod.pck                    ← 资源包（4 卡面 + 2 图标，共 12 文件）
├── deploy.bat
├── CLAUDE.md                    ← 项目说明书（给 AI 看，2026-09-23 新增）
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
│   └── ModEntry.cs              ← 注册 4 卡牌 + 1 Power + 1 Relic
├── Cards/
│   ├── ContinuousSlash.cs       (autoAdd: false，含 CustomPortraitPath)
│   ├── OminousForce.cs          (含 EnergyDebtPower，能力有图标)
│   ├── CalmMindCard.cs          ← 平心静气（5伤害+选牌丢弃+抽牌）
│   └── CloneCopy.cs             ← 克隆复制（伤害+格挡+复制最高费牌）
├── Relics/
│   └── ContinuousSlashRelic.cs  ← 连续切割（商店遗物：选最多5张牌变连续切割）
└── Patching/
    └── ExamplePatches.cs
```

**已删除**: `Cards/ThunderStrike.cs`（2026-09-19）、`Characters/LibrarianEntry.cs`, `Relics/TransferPassiveRelic.cs`

---

## 待办事项

- [x] **实机验证平心静气** — 已修复「选牌后未丢弃」bug，实机确认选牌 + 丢弃正常（2026-09-19）
- [x] **首次 git 提交** — 分支 `main`，35 个文件（2026-09-23）。身份 `Administrator <administrator@localhost>`，**仅本仓库生效**（全局未配置 git 身份，见下方「开发工具链」）
- [ ] **添加更多卡牌** — 扩展无色牌池
- [ ] **重新设计司书角色** — 使用 ModelDb.GetById 模式
- [ ] **重建遗物「转移的被动」** — 待角色重新设计后加入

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
