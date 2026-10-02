# T2Mod — Slay the Spire 2 模组

纯代码模组（无 Godot 工程）。栈：**.NET 9 + Harmony + BaseLib 3.3.5**（唯一 NuGet 依赖 `Alchyr.Sts2.BaseLib`）。
交流、注释、文档一律用**中文**。

## 路径

| 用途 | 路径 |
|---|---|
| 项目 | `C:\Users\Administrator\t2\T2Mod` |
| 游戏 | `D:\SteamLibrary\steamapps\common\Slay the Spire 2` |
| 游戏托管 DLL | `…\data_sts2_windows_x86_64\`（`sts2.dll`、`0Harmony.dll`） |
| 部署目标 | `…\Mods\T2Mod\` |
| 游戏日志 | `%APPDATA%\SlayTheSpire2\logs\godot.log` |
| 开发文档 | `C:\Users\Administrator\Desktop\请阅读00---t2MOD开发\`（14 个 md） |

## 会话约定

**从项目目录启动会话**：`cd t2/T2Mod` 再 `claude`。这样本文件、项目级权限和项目级
`.claude/` 规则才会加载（它们都是 **cwd 相对**的，从 `C:\Users\Administrator` 开会话
则全部不生效）。

- 两个 skill（`deploy-t2mod`、`sts2-ilspy-reference`）装在用户级
  `C:\Users\Administrator\.claude\skills\`，**任意 cwd 都能用**，与本约定无关。
- hookify 规则**只存在于 `.claude/hookify.*.local.md`（项目内）**。hookify 按 cwd
  相对路径加载，所以**从家目录开会话时这两条规则不生效** —— 这是选择「在项目目录开会话」
  的必然代价。
- 权限白名单在 `.claude/settings.json`（已 `git init`，会进版本库）。它覆盖
  `deploy.py`、`dotnet build`、`build_ctex_pck.py`、`decompile_sts2.py`、`ilspycmd`
  以及往 `Mods\T2Mod\` 复制产物的命令，减少权限提示。
- ⚠️ **hookify 规则文件只能写纯 ASCII**：插件用 `open()` 不指定 encoding 读取，
  Windows 下按 GBK 解码，含中文会抛 `UnicodeDecodeError` 并被吞掉，规则**静默失效**。
  中文说明写进 skill，规则里写 `Details: skill <name>` 指过去。

## 构建与部署

> **STS2 模组没有热重载。** 改代码后必须：完全退出游戏 → build → 复制 → 重启。
> 退回主菜单**不算退出** —— 进程还在，文件被锁。

用 skill **`deploy-t2mod`**，它一把做完并会先校验游戏确实已退出：

```bash
py "C:/Users/Administrator/.claude/skills/deploy-t2mod/scripts/deploy.py"          # 常规
py "C:/Users/Administrator/.claude/skills/deploy-t2mod/scripts/deploy.py" --with-pck  # 动了 assets/
```

手动等价于 `deploy.bat`：`dotnet build -c Debug`，然后从
`bin\Debug\net9.0\` 复制 `T2Mod.dll` / `T2Mod.json`，**另从项目根目录**复制 `T2Mod.pck`
（`T2Mod.pck` 不在 `bin/` 下，最容易漏的一个）。

### Python 用 `py`，不要用 `python3`

Git Bash 的 `python3` 是 MSYS2 版，**无 PIL**。`build_ctex_pck.py` 必须用
**`py`**（Windows Python，Pillow 已装）。

## 踩过的坑（硬约束，改代码前务必读）

### 编译与注册

- **`.csproj` 没有 `<Compile>` 也没有 `EnableDefaultCompileItems`** → SDK 默认通配 `**/*.cs`
  （隐式排除 `bin/`、`obj/`）。**任何落进项目树的反编译 `.cs` 都会被编进 `T2Mod.dll`**，
  一次事故报了 863 个错误。反编译产物一律输出到项目树外（默认 `%TEMP%`）。
- **所有模型（含卡池、角色）由游戏本体自动注册，不是 BaseLib 扫描的**：
  `ModelDb.Init`（`ModelDb.cs:423-432`）遍历 `AllAbstractModelSubtypes`，后者（`ModelDb.cs:81`）含
  `ReflectionHelper.GetSubtypesInMods<AbstractModel>()` —— **模组 DLL 里的所有 `AbstractModel`
  子类**都会被 `Activator.CreateInstance` 注册进 ModelDb。游戏自带的池类（`IroncladCardPool` 等）
  都是 **sealed**，不能继承。要拿池用 `ModelDb.CardPool<T>()` **查找**，**绝不 `new`** ——
  `new` 任何已注册的模型都会撞 `AbstractModel` 构造函数的 ID 冲突检查（`AbstractModel.cs:76-87`）
  抛 `DuplicateModelException`；而 `ModelDb.Preload()` 会批量求值每个角色的 `CardPool` getter，
  一个炸整个 Preload 就崩，症状是**所有角色黑屏**。
- **`[Pool(typeof(池))]` 只在「要把内容注入某个池」时才需要**：`AddModel` 靠它决定进哪个池，
  缺了直接抛 `must be marked with a PoolAttribute`。**只给卡牌/遗物/药水用**：
  ⛔ **Power 不能 `AddModel`** —— Power 没有对应的池类型
  （`CustomContentDictionary.PoolTypes` 只登记 `CardPoolModel`/`RelicPoolModel`/`PotionPoolModel`），
  补 `[Pool]` 也会在 `IsValidPool` 抛「is not a valid pool type」。Power 由 `ModelDb.Init`
  扫描自动注册，**不需要池，也不要在 `ModEntry` 里注册它**。
  ⛔ **自定义卡池不要走 `[Pool]`+`AddModel`**，改为在池里显式列卡，见下方「卡进自定义池」。
  `ConstructedCardModel` 构造函数在 `autoAdd: true` 时会自动调 `AddModel(GetType())`，
  所以 `ModEntry` 里对同一类型再调一次是**幂等的**（`AddModel` 内部用 `HashSet<Type>` 去重）。
  ⚠️ `autoAdd` 的语义是「构造函数是否自动 `AddModel`」＝**是否自动进池**，
  不是「是否进奖励池」（奖励侧由 `CardFactory` 按稀有度过滤 `Basic`，与此无关）。
  **真正会炸的只有 `new`，不是「多重来源」** —— 旧版本此处曾把两者混为一谈。
- ⛔⛔ **初始化器里绝不要用一个 try/catch 包住全部注册**（`ModEntry` 的头号教训，2026-09-26）：
  「一个模型注册失败」的代价会是「**它之后的所有注册全部消失**」，而且**悄无声息**。
  本次就是一行 `AddModel(typeof(EnergyDebtPower))` 必抛，赔上了整个司书卡池 + 遗物，
  排查绕了一整轮。**逐个注册单元各自 try/catch**。
- ⛔ **诊断/报错一律用 `MegaCrit.Sts2.Core.Logging.Log`**（`Log.Info` / `Log.Error`）：
  `Console.WriteLine` **根本不进 `godot.log`**，模组里的任何诊断输出都看不见。
- ⛔⛔ **新增遗物时，构造函数不是可选项**（2026-09-26 实机事故，见 DEVELOPMENT_LOG §24）：
  `CustomRelicModel(bool autoAdd = true)` 内部是
  `if (autoAdd) CustomContentDictionary.AddModel(GetType())`，而 **`AddModel` 要求类型带 `[Pool]`**。
  于是：
  * 想让它**进某个池** → 带 `[Pool(typeof(那个池))]`，构造函数可省（`autoAdd` 默认 true）——
    本项目 `ContinuousSlashRelic` 就是这样。
  * 想让它**不进任何池**（例如只作为流派起始遗物）→ **必须显式写
    `public XxxRelic() : base(false) { }`**，且不带 `[Pool]`。
    ⚠️ **漏写构造函数不会编译报错，但会在 `ModelDb.Init` 构造该模型时抛
    「must be marked with a PoolAttribute」→ 整个 `ModelDb.Init` 失败 → 游戏启动即弹错误框、根本进不去。**
    这个坑 2026-09-26 踩过一次（补上这一行即修复）。
- 同一类检查对**新模型**通用：`CustomCardModel` / `CustomPotionModel` 的构造函数也会
  `if (autoAdd) AddModel(...)`。**新建任何自定义模型后，先确认「要么有 `[Pool]`、要么显式 `autoAdd: false`」**。
  （`CustomPowerModel` **没有构造函数**、从不 AddModel，Power 安全；角色走 `AddCharacter`，也不需要池。）
- `ModelId(type, entry)`：`type` = `CARD|RELIC|POWER|…`，`entry` = `MODID-CLASS_NAME`。
  **不支持 string 隐式转换。**

### 卡牌

- 构造签名（反编译 BaseLib 实测，**优先信这个，不信 `02_卡牌开发.md`**）：
  ```csharp
  protected ConstructedCardModel(int baseCost, CardType type, CardRarity rarity,
                                 TargetType target, bool showInCardLibrary = true, bool autoAdd = true)
  ```
  第 5、6 个参数**不是** `canUpgrade` / `isUnique`（文档注释已过时）。本项目一律显式传 6 个。
- **升级参数是增量**：`WithDamage(6, 3)` = 基础 6、升级 +3 = **9**。不是「升级后是 3」。
- **没有 `WithExhaust()` / `WithRetain()` / `WithInnate()`**（BaseLib 3.3.5 均不存在）。
  用 `WithKeyword(CardKeyword.Exhaust)`、`WithKeyword(CardKeyword.Retain, UpgradeType.Add)`。
  **关键字会自动在卡面追加文本，描述里不要手写「消耗」「保留」。**
- 格挡用 **`CreatureCmd.GainBlock`**。`BlockCmd` 在 `sts2.dll` 里**根本不存在**（检出数 0）。
- `CardSelectCmd.FromHandForDiscard` 返回 **`Task<IEnumerable<CardModel>>`**，
  而且**只弹选牌 UI、不负责丢弃**，必须自己配 `CardCmd.Discard`。
  另外别用默认的 `new CardSelectorPrefs()`（Min/Max 都是 0，必然出错）。
- 往战斗牌堆塞复制牌：`card.CreateClone()` +
  `CardPileCmd.AddGeneratedCardToCombat(card, PileType.Discard, owner)`。
  只能加**战斗**牌堆，且传入的卡**不能已有 Pile**。
  ⚠️ **必须用 `CardCmd.PreviewCardPileAdd` 包起来**，否则弃牌堆数量角标不 +1
  （`AddInternal` 只发 `CardAdded`/`ContentsChanged`，角标要等飞入动画 `NCardFlyVfx`
  完成才 +1）。
- 动态费用重写 `TryModifyEnergyCostInCombat`（卡牌本身是战斗钩子监听者），
  该钩子在 `EnergyCost.GetWithModifiers(CostModifiers.All)` 内被调用，
  **同时作用于显示数字与实际扣费**。需要「每回合重置」时用
  `ConditionalWeakTable<ICombatState, TurnRatchet>` 以战斗实例作弱键。

### 遗物

- ⛔⛔ **遗物必须在某个遗物池里**（2026-09-26 第二次实机事故，见 DEVELOPMENT_LOG §25）：
  `RelicModel.Pool` 会遍历 `ModelDb.AllRelicPools` 找 `AllRelicIds` 含该遗物的池，
  **一个都没命中就抛 `InvalidOperationException: Sequence contains no matching element`**
  —— 与 `CardModel.Pool` 是同一类陷阱（见上方「卡池为空时的症状」）。
  ⚠️ 触发点很隐蔽：**选人界面读遗物描述**就会碰它
  （`ApplyCharacterPanel` → `RelicModel.DynamicDescription` → `EnergyIconHelper.GetPool` → `RelicModel.Pool`）。
  后果是**点击该流派的按钮抛异常 → 回调中断 → 大厅仍是上一个角色 → 开局成别的流派**；
  症状与 §21 一模一样（点了不生效），但根因完全不同 —— 别照着 §21 去查 `StartingRelics`。
  * 普通遗物：`[Pool(typeof(某个原版池))]`（`autoAdd` 默认 true）让 `AddModel` 注入即可
    —— `ContinuousSlashRelic` 就是这样。
  * **流派专属遗物**：既要「在某个池里」又要「只归本流派」，就给它建一个**专属池**
    （`RelicPoolModel` 子类，`GenerateAllRelics()` 拼
    `ModelDb.RelicPool<SharedRelicPool>().AllRelics` + 自己的遗物），
    并把该流派的 `RelicPool` 指向它 —— 见 `Relics/IndexRelicPool.cs`。
    这样专属遗物既**能被解析**（在池里）又**不泄给其他角色**，普通遗物奖励也不被掏空。
    ⚠️ 该遗物自身用 `autoAdd: false`（不调 `AddModel`），所以不会被
    `ConcatModelsFromMods` 再注入一次 → 池里只出现一次，不会重复。
- **遗物想显示「计数」或动态文本** —— 引擎自带，别自己造（本项目 `IndexDirectiveRelic` 已用）：
  * **图标上的数字角标**：重写 `ShowCounter => true` 与 `DisplayAmount`；数字变化后调
    `InvokeDisplayAmountChanged()` 通知 UI（UI 侧见 `NRelicInventoryHolder` 的 `%AmountLabel`）。
    原版参照 `HappyFlower`（「还差几回合」）。
  * **动态文本**：在 `CanonicalVars` 里声明动态变量，说明里写 `{变量名}` ——
    `RelicModel.DynamicDescription` 会自动 `DynamicVars.AddTo(...)`。
    ⚠️ 要显示**任意字符串**（如卡名清单）就用 **`StringVar`**（字符串型 DynamicVar，
    其 `ToString()` 返回字符串），**不是**普通的数值型 `DynamicVar`。
    字符串值有公开 setter，改完悬停时会重新读取，**不需要**额外通知。
  * ⚠️ `DisplayAmount` 会被 UI 在**任意时刻**读取 —— 包括**图鉴/选人界面**（那时遗物还没有持有者，
    既无 `Owner` 也无战斗）。**必须先判 `IsMutable` 再兜 try/catch，绝不抛。**
- 商店遗物 = `Rarity => RelicRarity.Shop`，**没有独立的 ShopRelicPool**。
  `MerchantInventory.PopulateRelicEntries()` 每次固定刷一个 Shop 稀有度格。
  `RelicRarity` 在 `MegaCrit.Sts2.Core.Entities.Relics`（**不是** `Models`）。
- 有「获得时」效果必须 `HasUponPickupEffect => true`，否则 `IsTradable` 判定错误。
- 触发钩子 `public override async Task AfterObtained()`（**无参**）。
- `AfterCardDiscarded(ctx, card)` 是**两参数**。

### 角色与卡池

- **角色与自定义卡池都不需要写进 `ModEntry.cs`** —— 见上「编译与注册」第 1 条，
  `ModelDb.Init` 会自动实例化它们。只有**注入原版池**的卡牌/遗物需要 `AddModel`。
- ⛔⛔ **`StartingRelics` 绝对不能返回空列表**（2026-09-26 实机踩到，且**极难查**）：
  `NCharacterSelectScreen.SelectCharacter`（`NCharacterSelectScreen.cs:847` 与 `:880`）
  **无条件**读 `characterModel.StartingRelics[0]`，没有判空、没有判长度。
  原版角色返回的是**包装类型**（自带 `get_Item`），而 `Array.Empty<RelicModel>()` 是**真数组**，
  经 `IReadOnlyList<T>` 索引会走 `SZArrayHelper.get_Item(0)` → 抛 `ArgumentOutOfRangeException`。
  该异常打断 `SelectCharacter`，导致它后面那句 `_lobby.SetLocalCharacter(...)`（`:863`）
  **永不执行** → **点司书却开局成铁甲战士**（大厅里选中的还是上一个角色）。
  ⚠️ 之所以难查：异常被 Godot 的 `Callable` 边界吞掉（**游戏不崩，只是静默不生效**），
  且界面上角色名/描述（`:840-842`）在抛异常**之前**已刷新 —— **「显示对了」正是最误导的地方**。
  全 sts2 只有这两处索引 `StartingRelics[`，给个非空列表即可根治。
  骨架阶段复用 `ModelDb.Relic<BurningBlood>()`（铁甲战士的起始遗物）。
- **零美术角色用 `PlaceholderCharacterModel`**（BaseLib）：继承它并把 `PlaceholderID`
  指到某个原版角色（默认 `"ironclad"`），则 `creature_visuals`、角色图标、
  能量计数器、商店/篝火动画、多人猜拳手臂贴图、选人背景、SFX **全部复用该原版角色的资源**，
  连 Spine 动画状态名都天然对齐（`GenerateAnimatorPatch` 的回落分支用的就是原版状态名）。
  角色会自动出现在原版选人界面（`HideFromVanillaCharacterSelect` 默认 `false` = 可见），
  **不需要写 `CustomCharacterSelectEntry`**。
- **角色必须实现的成员**（`PlaceholderCharacterModel` 已补齐其余全部）：
  `NameColor` / `Gender` / `StartingHp` / `StartingGold` / `CardPool` / `RelicPool` /
  `PotionPool` / `StartingDeck` / `StartingRelics` / `Localization`。
  `CardPool` 等三个池**必须是表达式体属性**（惰性求值），**不能**写成字段初始化器 ——
  `ModelDb.Init` 按 `HashSet` 迭代顺序构造模型，构造函数期间别的模型可能还没构造，
  此时查找会抛 `ModelNotFoundException`。
- **自建卡池继承 `CardPoolModel`（不是 `CustomCardPoolModel`），并显式列出全部卡**：
  ```csharp
  public class MyCardPool : CardPoolModel
  {
      protected override CardModel[] GenerateAllCards() => new CardModel[]
      { ModelDb.Card<MyStrike>(), ModelDb.Card<MyDefend>(), ModelDb.Card<MyCommon>() };
  }
  ```
  必须实现 `Title` / `IsColorless` / `DeckEntryCardColor` / `CardFrameMaterialPath`
  （**都是抽象成员**）。`EnergyColorName` 建议指向原版已有色名（如 `"ironclad"`），
  否则会得到一条**不存在**的能量图标路径；同时把 `EnergyOutlineColor` 也一起换成
  对应色（如 `"802020"`），否则描边与图标不搭。
  ✅ 这是原版 `IroncladCardPool` 与本机已发布角色模组 Ryoshu 一致的写法（可反编译
  `Ryoshu.dll` 验证），**不依赖任何注入时序**。
  换写法的理由：BaseLib 3.4.7 的 `CustomCardPoolModel.GenerateAllCards()` 返回
  **空数组**，用它的池**必须**靠 `ModHelper` 注入才有卡；一旦注入没发生，池就是空的，
  而且**症状极不直观**（见下一条陷阱）。显式列卡天然免疫这类时序问题。
- **卡进自定义池 = 在上面 `GenerateAllCards()` 里列出来**，**不要**标 `[Pool]`、
  **不要**在 `ModEntry` 里 `AddModel`。卡本身由 `ModelDb.Init` 扫描模组 DLL 里所有
  `AbstractModel` 子类自动注册，无需手动注册。
  ⛔ **Basic 卡也要列进去**（原版 `IroncladCardPool` 就列了 Basic 的 `DefendIronclad`）；
  「卡在池里」≠「会进奖励」。
  ⛔ 删掉 `[Pool]` 是**故意**的：留着的话将来有人重新加 `AddModel` 会**静默**在池里
  造出重复卡，删掉则直接抛「must be marked with a PoolAttribute」＝响亮失败。
- ⛔ **卡池为空时的症状极不直观，别被日志骗了**：`ModelDb.AllCards` = **所有池的卡 +
  各角色 `StartingDeck`**。池空时，只有**起始牌组里**那几张会暴露出来（`ModelDb.Preload`
  会对每张卡读 `card.Pool`，读不到就抛 `InvalidProgramException: ... is not in any card pool!`
  并**打断整个 Preload**），其余卡**连 `AllCards` 都进不去、对所有检查隐身**。
  所以「日志只报起始牌组那两张」是**池为空**的指纹，不是「只缺那两张」——2026-09-26 差点误判。
- ⛔ **卡池里必须至少有一张非 `CardRarity.Basic` 的牌**，否则**第一次普通战斗的卡牌奖励就崩**。
  原因链：奖励抽稀有度只抽 `Common`/`Uncommon`/`Rare`（`CardRarityOdds.cs` 的 odds 表里
  **没有 `Basic`**，传其他值直接抛 `ArgumentOutOfRangeException`）→ `allowedRarities` 取池内实际
  存在的稀有度 → `GetNextAllowedRarity`（`CardFactory.cs:263-281`）的环绕循环是
  `Common→Uncommon→Rare→Common`，**永远到不了 `Basic`** → 返回 `CardRarity.None`
  → `CardFactory.cs:229-232` 抛 `InvalidOperationException`。
  原版内容天然踩不到（铁甲战士池里有 88 张非 Basic 牌），**这是模组角色的隐藏陷阱**。
  本项目的做法：基础牌保持 `Basic`，另配若干 `Common` 牌充池。
- ⛔⛔ **卡池必须覆盖游戏会点名的「卡牌类型」—— 至少要有一张 `CardType.Power`**
  （2026-09-26 实机踩到：**进商店直接黑屏**，见 DEVELOPMENT_LOG §29）。
  商店固定有一个 Power 卡槽：`MerchantInventory._coloredCardTypes` =
  `Attack, Attack, Skill, Skill, **Power**`（5 个彩色卡位）。池里一张 Power 都没有时，
  `CardFactory.CreateForMerchant`（`CardFactory.cs:40-54`）的
  `GetNextAllowedRarity(r, r => options.Any(c => c.Rarity == r && c.Type == type))` 找不到候选
  → 抛 `InvalidOperationException: Can't generate valid rarity for merchant card type Power`
  → **整个商店房间异常 → 黑屏**。
  ⚠️ **这与上面那条「池内不能全 Basic」是同一类陷阱的两种表现**：
  **池子必须覆盖游戏会点名的类别** —— 上面点名的是**稀有度**，这里点名的是**卡牌类型**。
  教训：做自定义卡池时，先想清楚「游戏会在哪些地方按稀有度/类型/池 去池子里点菜」。
  本项目的做法：把抓取数据里跳过的那批「装备」页（`乾` / `坤`）实现成 0 费 `CardType.Power` 卡
  —— 「装备」在 LoR 里本就是**持续生效**的页面，正对应 StS2 的 Power 牌。
- 新增卡牌**必须**给 `CustomPortraitPath`（理由见「卡牌」与「资源与卡图」两节）。
- ⛔ **`IsPlayable` 之类「会被 UI 在任意时刻读取」的成员必须防御性取值**
  （2026-09-26，见 DEVELOPMENT_LOG §28）：
  `IsPlayable` 会在**卡牌图鉴/卡牌库**里被读取，那时手里是**规范实例（非 mutable）**，
  而 **`CardModel.Owner` 内部有 `AssertMutable()`，直接取会抛异常**。
  写法：先判 `IsMutable`（非可变实例一律返回「可打出/默认值」），再兜一层 `try/catch`。
  同一类坑在遗物的 `DisplayAmount` 上已经踩过一次（见「遗物」节）。
  **另外**：`IsPlayable` 只影响「能不能打出」，卡面变灰由引擎自己处理。
- **`IsPlayable` / `DisplayAmount` 用 `IsMutable` 判断**：`IsMutable` 来自 `AbstractModel`，
  `true` = 局内可变实例，`false` = 规范实例（图鉴、选人界面、卡池里那些）。

### 选人界面与奖励干预（2026-09-26 新建，全部实机验证过）

- ⛔ **`CustomCharacterSelectEntry` 必须由模组自己 `new`**：它靠**构造函数**把自己注册进
  `CustomCharacterSelectEntryRegistry`，而 BaseLib **全库没有任何自动扫描**
  （只有那个 patch 在读 `Registry.Entries`）。不 `new` → 选人界面里根本不出现该条目。
  本机其它角色模组（Ryoshu / LoR）都用普通可见角色，**没抄的先例**。
  它**不是 `AbstractModel`**，所以与 ModelDb 注册无关，也不会有 `DuplicateModelException`。
- ✅ **抽象模型基类是安全的**：`ReflectionHelper.GetSubtypesFromList` 里有
  `!type.IsAbstract && !type.IsInterface` 过滤，所以抽象基类不会被 `ModelDb.Init` 拿去
  `Activator.CreateInstance`（`LorPage` / `LibrarianFactionBase` 就是这么用的）。
- **纯代码搭 Godot UI 可行**：`CustomCharacterSelectEntry.CreateCharacterSelectScene()` 是 `virtual`，
  直接 `new Control()` 返回即可（不必有 `.tscn`/`CharacterSelectScenePath`）。
  BaseLib 把它挂到 `screen._bgContainer`，再调 `RegisterScene(root, context)` 让模组绑交互。
  布局用 `CenterContainer` + `VBoxContainer` 最省心（不必手算锚点）。
- **奖励干预三件套（零 Harmony）**：
  * 入口 `ModHelper.SubscribeForRunStateHooks(id, del)`（`Modding/ModHelper.cs:100`），
    返回的模型会参与 `runState.IterateHookListeners`。⚠️ **取模型实例必须写在 lambda 里延迟求值** ——
    `ModEntry.Initialize` 跑在 `ModelDb.Init` **之前**，此刻 ModelDb 是空的。
    取实例用 `ModelDb.GetByIdOrNull<T>(ModelDb.GetId(typeof(T)))`（`Get<T>` 是 private）。
  * 钩子 `AbstractModel.TryModifyCardRewardOptions(player, List<CardCreationResult>, options)` ——
    `CardFactory.CreateForReward` 在正常奖励路径末尾会调它（`CardFactory.cs:104`），
    传进来的正是那 N 张牌，可增删改（重写它返回 `true` 表示「我改过」）。
  * 重掷 `CardFactory.CreateForReward(Player, int, CardCreationOptions)` 是 **public**。
  * ⚠️ **必须防递归**：`CreateForReward` 内部会再触发该钩子 → 静态标志，重入即返回。
  * 造一张指定的牌用 `RunState.CreateCard(canonicalCard, player)`（public），
    包成 `new CardCreationResult(card)`（ctor public）。
- ⛔ **引擎没有「权重」**：奖励选牌是等概率 `rng.NextItem(items)`。`Rng` 里**另有**
  `WeightedNextItem(items, weightFetcher)`，但**奖励路径没用它**，全库 Factories/Rewards/Cards
  里也没有任何 Weight 概念。要做「按条件加权」只能靠拒绝采样（本项目做法）或 Harmony 改选牌。
- ⛔ **刷新（拒绝采样）的失败率 = 标签密度问题**：一组 N 张里至少一张命中标签的概率约为
  `1-(1-p)^N`，重掷 M 次后仍全败的概率约 `(1-(1-p)^N)^(M+1)`。标签太稀疏就必然频繁失败
  ——**挑流派标签前先用 `tools/gen_cards.py` 打印的密度表核对**。

### 本地化

- `CharacterLoc` 是 **14 个必填位置参数**的 record（`Title` / `TitleObject` / `Description` /
  `PronounObject` / `PronounSubject` / `PronounPossessive` / `PossessiveAdjective` /
  `AromaPrinciple` / `EndTurnPingAlive` / `EndTurnPingDead` / `EventDeathPrevention` /
  `GoldMonologue` / `CardsModifierTitle` / `CardsModifierDescription`）。
  用**位置参数**写；`titleObject` 与各 `pronoun*` / `possessive*` 是给需要格位变化的语言用的
  （中文与 `title` 相同）。`aromaPrinciple` 的合法颜色标签只有
  `blue` / `green` / `orange` / `purple` / `red`。
  可查原版取值：`SlayTheSpire2.pck` 内是 JSON，如 `"IRONCLAD.aromaPrinciple": "…"`。
- `CardLoc` 参数名就是 `Title` / `Description`，命名参数**合法**：
  `new CardLoc(Title: "…", Description: "#…")`。
- `RelicLoc` 是 `record RelicLoc(string Title, string Description, string Flavor, params (string,string)[] ExtraLoc)`
  —— **只有 3 个位置参数**，没有 `Name` / `FlavorText` / `Speaker`。用**位置参数**写。
- **`#` 前缀是必需的**：本项目从未调用 `EnableSimpleLoc`，所以只有 `#` 开头的字符串才走
  `Simplify()`。不加 `#`，`!D!` 不会被替换成伤害值。
- ⛔ **`#` 开头的文本里，绝不要出现「被两个 `+` 包起来」的片段**（两个 `-` 同理）
  （2026-09-26 踩到，见 DEVELOPMENT_LOG §26）：
  BaseLib 的 `SimpleLoc.UpgradeSwapRegex` 把 `+…+` 当作「升级前后对照」的简写，
  重写成 `{IfUpgraded:show:…|…}`；而 **`IfUpgraded` 是卡牌专属的动态变量**
  （`CardModel.cs:1378` 才注入），**遗物 / 能力 / 角色都没有它** →
  格式化时抛 `No source extension could handle the selector named "IfUpgraded"`，
  文本在界面上显示成原始的 `{IfUpgraded:…}` 字样。
  实例：遗物描述原写「`+1 力量、能量上限 +1`」正好两个 `+` → 每条相关日志一行报错。
  ✅ **写法：用「提高 N / 各提高 1」而不是「+N」**。
  （另一种是转义 `/+`，`SimpleLoc` 末尾会把 `/+` 还原成 `+`，但更容易再次踩坑。）
  ⚠️ 该错误**不致命**（只影响显示），但会持续刷日志、描述变乱码。
- 占位符：`D`→Damage、`CD`→CalculatedDamage、`B`→Block、`CB`→CalculatedBlock、
  `C`→Cards、`E`→Energy、`H`→Heal。
- 换行用 `\n`（真实换行字符），**不支持 STS1 的 `NL`**。

## 资源与卡图

> 完整规范与踩坑经过见 `DEVELOPMENT_LOG.md` §15-18；生成/打包脚本见 `tools/build_ctex_pck.py`。
> （原先此处指向 memory `t2mod-card-art-specs`，但该 memory 文件并不存在 —— 2026-09-26 修正。）

- **只认 `.ctex`，`.png` 会静默失败**：游戏剥离了 `ResourceFormatLoaderImage`，
  raw `.png` 经 `ResourceLoader` 返回 null 且只打一行 error 日志；卡牌补丁对 null 取
  `.ResourcePath` 会直接 **NRE 打死战斗回合循环**。`.ctex`（GST2）加载器是核心内置，必然可用。
- **卡面是横版 250×190**（游戏 `card.tscn` 的 `Portrait` TextureRect，`stretch_mode=5`
  保持比例居中）→ 自制卡图必须是 **25:19**，建议 500×380（2 倍）。竖版图会左右留白。
- **卡面与遗物图标必须分两张图**：宽高比需求不同，不能共用。
- 源图一律 `assets/<snake_case>.png` **竖版 335×410**；卡面输出 `<name>_card.{png,ctex}`。
- 打包：`py tools/build_ctex_pck.py`。**新增卡图必须往脚本的 `JOBS` 表里加一行**
  （`:29-36`），否则不会进 `.pck`。脚本副作用：会**写文件到 `assets/`**，
  其中 `continuous_slash` 那条 `out_png == src_path`，会**原地重写源图**。
- 图片进 `.pck` 前**必须先转 PNG**（Pillow 保 alpha；WIC 会丢透明通道）。
- `.pck` 内路径是 `mod/<name>.ctex`，代码里引用 `res://mod/<name>_card.ctex`。
  包内那份 `.png` 是冗余源图（游戏加载不了），真正生效的是同目录 `.ctex`。
- `T2Mod.json` **没有声明 pck 的字段**，只有布尔开关 `"has_pck": true`；
  pck 文件名按约定 = `<id>.pck`。

## 项目结构

```
Bootstrap/ModEntry.cs      [ModInitializer] 入口；Harmony.PatchAll；6 次 AddModel 注册
                           （4 张无色牌 + 1 Power + 1 Relic）
                           ⚠️ 只有注入**原版池**的模型才在此注册；司书自家的牌由
                           LibrarianCardPool.GenerateAllCards 显式列出，**故意不注册**
                           （角色与卡池本身由 ModelDb.Init 自动注册）
                           另有 RegisterSelectEntry / SubscribeRewardGate 两步
Patching/LibrarianRewardGate.cs  「奖励守门」——按流派筛选卡牌奖励（拒绝采样，零 Harmony）
Patching/ExamplePatches.cs 目前 100% 是注释 —— 项目当前有 0 个真实 Harmony patch
Cards/                     9 张手写卡：ContinuousSlash / OminousForce / CalmMindCard / CloneCopy
                           + 司书 5 张：StrikeLibrarian / DefendLibrarian（Basic 底牌）
                             + PageSlash / ChainPages / BindTome（Common，充奖励池）
Cards/Generated/           ⚙️ 由 tools/gen_cards.py 生成，**不要手改**：
                           LorPage.cs（手写的共同基类）+ Pages_*.cs（**395 张**）+ LorPageRegistry.cs
                           ⚠️ 生成数不是 412 —— 17 张食指示威被 SKIP_IDS 移出、改手写
Characters/                大混池 LibrarianCardPool（395 张生成卡 + 手写卡）
                           IndexAsceticVisuals.cs —— **战斗形象**：运行时构造 Spine 骨架（§30）
                           LibrarianCharacter（第一个跑通的司书，已隐藏，留作对照）
                           LibrarianFactionBase（流派基类）+ Factions/{Bleed,Index}Faction
                           LibrarianSelectEntry（**纯代码**搭的流派选择界面）
                           LibrarianFactions（流派清单）
Relics/ContinuousSlashRelic.cs  商店遗物
assets/                    源图 + 生成的 .png/.ctex
tools/gen_cards.py         图书馆书页 CSV → Cards/Generated/*.cs
                           ⚠️ **默认 --portrait 是 percard**；改回 reuse 会把 395 张卡面
                           全部退成循环复用那 4 张图，而且静默成功
tools/export_card_table.py 生成卡 → 桌面 Excel（与 gen_cards 共用 build_cards，数值不会脱节）
tools/build_ctex_pck.py    assets → .ctex → T2Mod.pck
DESIGN_FACTIONS.md         流派名册：机制统计、各流派完整牌单、数值映射规则
```

### 流派系统（当前核心设计）

司书开局**选流派**（`LibrarianSelectEntry` 的纯代码界面）→ `context.SetCharacter(某流派角色)`。
**所有流派共用同一个大混池**（`LibrarianCardPool`），流派差异只有三处：

1. **初始牌组**（`LibrarianFactionBase.SignatureCards`）
2. **初始遗物**（骨架阶段统一复用燃烧之血）
3. **奖励倾向**（`MechanicTag` → `LibrarianRewardGate` 拒绝采样：一组奖励里没有本流派的牌就重掷，最多 10 次）

⛔ **筛选标签要选够厚的**：太稀疏的标签会让守门频繁失败（「独一」7 张 → 10 次重掷仍有一半概率失败；
「食指」17 张 → 约四分之一）。`LorPage.HasTag` 同时认**机制标签**与**来源势力**，两种口径都能用。
`gen_cards.py` 每次运行会打印各标签的可用张数，**挑流派前先看密度**。

### 卡牌骨架

```csharp
using BaseLib.Abstracts;                          // ConstructedCardModel
using BaseLib.Utils;                              // CardLoc
using MegaCrit.Sts2.Core.Entities.Cards;          // CardType / CardRarity / TargetType
using MegaCrit.Sts2.Core.Models.CardPools;        // ColorlessCardPool

namespace T2Mod.Cards;

[Pool(typeof(ColorlessCardPool))]                 // 无色牌池；不是 SharedCardPool（它不存在）
public class MyCard : ConstructedCardModel
{
    public MyCard() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy, true, false)
    {
        WithDamage(6, 3);                         // 基础 6，升级 +3（增量！）
        WithBlock(5, 2);
        WithCostUpgradeBy(-1);                    // 升级后费用 -1（负值降费）
        WithKeyword(CardKeyword.Exhaust);         // 描述里不要手写「消耗」
    }

    public override List<(string, string)> Localization => new CardLoc(
        Title: "卡名",
        Description: "#造成 !D! 点伤害。\n获得 !B! 点格挡。"   // # 必需；\n 是真换行
    );

    public override string CustomPortraitPath => "res://mod/my_card.ctex";  // 必须 .ctex

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .FromCard(this, play).Targeting(play.Target!).Execute(ctx);
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, play, fast: false);
    }
}
```

新增卡牌后**必须**在 `Bootstrap/ModEntry.cs` 加一行
`CustomContentDictionary.AddModel(typeof(MyCard));`，否则不进池。

### 遗物骨架

```csharp
using BaseLib.Abstracts;                        // CustomRelicModel
using BaseLib.Utils;                            // RelicLoc
using MegaCrit.Sts2.Core.Entities.Relics;       // RelicRarity
using MegaCrit.Sts2.Core.Models.RelicPools;     // SharedRelicPool

namespace T2Mod.Relics;

[Pool(typeof(SharedRelicPool))]
public class MyRelic : CustomRelicModel
{
    public override RelicRarity Rarity => RelicRarity.Shop;  // 商店遗物靠稀有度
    public override bool HasUponPickupEffect => true;        // 有获得时效果必须置 true

    public override List<(string, string)> Localization =>
        new RelicLoc("遗物名", "#描述文字。", "风味文字。");   // 位置参数

    public override string PackedIconPath => "res://mod/my.ctex";
    protected override string BigIconPath => "res://mod/my.ctex";
    protected override string PackedIconOutlinePath => "res://mod/my.ctex";

    public override async Task AfterObtained() { }           // 无参
}
```

### 角色骨架

```csharp
using BaseLib.Abstracts;                          // PlaceholderCharacterModel / CharacterLoc
using Godot;                                      // Color
using MegaCrit.Sts2.Core.Entities.Characters;     // CharacterGender
using MegaCrit.Sts2.Core.Models;                  // ModelDb / CardModel / CardPoolModel …
using MegaCrit.Sts2.Core.Models.PotionPools;      // SharedPotionPool
using MegaCrit.Sts2.Core.Models.RelicPools;       // SharedRelicPool

namespace T2Mod.Characters;

/// 零自制美术：继承 PlaceholderCharacterModel，复用某个原版角色的全部资源。
public class MyCharacter : PlaceholderCharacterModel   // PlaceholderID 默认 "ironclad"
{
    public override CharacterGender Gender => CharacterGender.Neutral;
    public override Color NameColor => new Color("D4A94E");
    public override int StartingHp => 75;
    public override int StartingGold => 99;

    // ⚠️ 必须表达式体（惰性求值，见「角色与卡池」节）；绝不 new
    public override CardPoolModel   CardPool   => ModelDb.CardPool<MyCardPool>();
    public override RelicPoolModel  RelicPool  => ModelDb.RelicPool<SharedRelicPool>();
    public override PotionPoolModel PotionPool => ModelDb.PotionPool<SharedPotionPool>();

    public override IEnumerable<CardModel> StartingDeck => new CardModel[]
    {
        ModelDb.Card<MyStrike>(), ModelDb.Card<MyStrike>(),
        ModelDb.Card<MyDefend>(), ModelDb.Card<MyDefend>(),
    };

    // ⛔ 绝不能是空列表！见「角色与卡池」节第 2 条：会让选人界面点你时抛异常、开局成别的角色。
    public override IReadOnlyList<RelicModel> StartingRelics => new RelicModel[]
    {
        ModelDb.Relic<BurningBlood>(),   // 需 using MegaCrit.Sts2.Core.Models.Relics;
    };

    // 14 个位置参数，一个都不能少
    public override List<(string, string)>? Localization => new CharacterLoc(
        Title: "角色名", TitleObject: "角色名", Description: "描述。",
        PronounObject: "他", PronounSubject: "他",
        PronounPossessive: "他的", PossessiveAdjective: "他的",
        AromaPrinciple: "[sine][gold]风味台词。[/gold][/sine]",
        EndTurnPingAlive: "请快些。", EndTurnPingDead: "……",
        EventDeathPrevention: "我还不能死。",
        GoldMonologue: "[sine]这些金币……[/sine]",
        CardsModifierTitle: "角色卡牌", CardsModifierDescription: "…出现在奖励和商店中。"
    );
}

/// 专属卡池。
/// ⛔ 继承 CardPoolModel（**不是** CustomCardPoolModel），并显式列出全部卡 —— 理由见「角色与卡池」节。
public class MyCardPool : CardPoolModel
{
    public override string Title => "my_pool";
    public override bool IsColorless => false;
    public override Color DeckEntryCardColor => new Color("B08D57");
    public override string EnergyColorName => "ironclad";     // 复用原版能量图标
    public override Color EnergyOutlineColor => new Color("802020");  // 跟着同一套图标走
    public override string CardFrameMaterialPath => "card_frame_red";

    protected override CardModel[] GenerateAllCards() => new CardModel[]
    {
        ModelDb.Card<MyStrike>(), ModelDb.Card<MyDefend>(),   // Basic 也要列
        ModelDb.Card<MyCommon>(),                             // 池里必须至少有一张非 Basic
    };
}
```

**不需要**在 `ModEntry.cs` 注册角色、卡池，也**不需要**注册进了自建池的卡
（`ModelDb.Init` 会扫描模组 DLL 里所有 `AbstractModel` 子类自动实例化）。
只有**注入原版池**的模型才要在 `ModEntry` 里 `AddModel`。
实际实现见 `Characters/LibrarianCharacter.cs` 与 `Characters/LibrarianCardPool.cs`。

## 可用的 skill

| Skill | 用途 |
|---|---|
| `deploy-t2mod` | build + 部署一条龙，前置校验游戏是否已退出 |
| `sts2-ilspy-reference` | 反编译 `sts2.dll` / `Mods\BaseLib\BaseLib.dll` 成可 `rg` 的 C# 树查 API |

查 API 一律**以反编译结果为准**，不要相信 `02_卡牌开发.md` / `03_遗物开发.md`
里的 API 描述（多处已过时，上面「踩过的坑」已列出主要差异）。

## 文档可信度

`请阅读00---t2MOD开发/` 是权威开发文档，但**部分内容已过时**。可信度排序：

1. 反编译输出 + 本项目现有代码
2. `DEVELOPMENT_LOG.md`（踩坑记录，含勘误小节）
3. `12_社区经验与协作约定.md`（有 `[!ERR:]` 勘误标注）
4. `00_流程总览.md`（7 条关键原则仍准确）
5. `02_卡牌开发.md` / `03_遗物开发.md` —— **API 描述多处已过时**

## 未完成

> **下次从这里继续** ↓ 流派系统原型（大混池 + 选人界面 + 奖励守门）**已实机验证跑通**（2026-09-26，§23）。
> 接下来按下面的顺序推进。

- [x] 重建司书角色（骨架版，2026-09-25）—— 零美术占位 + 自建专属卡池，代码已编译部署
- [x] **第 1 轮实机：司书卡池是空的 → 整个 `ModelDb.Preload` 中断**（2026-09-26，§20）。
  已修。真正根因是 `ModEntry` 用**一个大 try/catch** 包住全部注册，其中
  `AddModel(typeof(EnergyDebtPower))` 必抛（Power 没有池类型），**其后的注册全被静默跳过**
  （含 5 张司书卡 + 遗物）。已改为逐个 try/catch + `Log.Info/Error`，并删掉那行 Power 注册。
  同时把卡池改为 `CardPoolModel` + 显式 `GenerateAllCards()`（原版/Ryoshu 写法）
- [x] **第 2 轮实机：司书「能点但点不中」→ 开局成铁甲战士**（2026-09-26，§21）。
  已修。根因：`StartingRelics` 返回空列表，而 `SelectCharacter` 无条件读 `StartingRelics[0]`
  → 空数组抛异常 → 后面的 `_lobby.SetLocalCharacter()` 永不执行。已改为复用
  `ModelDb.Relic<BurningBlood>()`。⚠️ 该异常**游戏不崩、静默不生效**，且界面名字会**先**刷新，
  极具迷惑性
- [x] **⭐ 第 3 轮实机复测：司书跑通**（2026-09-26，§22）。已验证：注册 5 条齐全无失败、
  开局**确实是** `T2MOD-LIBRARIAN_CHARACTER`（不再是铁甲战士）、无卡池/Preload/越界异常、
  4 回合打赢 `TOADPOLES_WEAK`、**战斗后卡牌奖励正常出牌并选走**、存档正常写入。
  「实机验证司书」这个长期阻塞项**关闭**。
  仍未覆盖：通关/死亡软锁、存档**读回**、多人模式、卡面实战观感
- [x] **⭐ 流派系统原型**（2026-09-26，§23）。大混池 + 纯代码选人界面 + 奖励守门，
  全部实机验证通过：条目注册、流派界面渲染并可点、开局是对应流派、无任何异常、两次奖励都被守门处理。
  - [x] **阶段 4 卡图管线**（同日完成，见下）
  - 未覆盖验证：多人模式、通关/死亡软锁、存档读回
- [x] **食指示威 17 张牌按手工表重做**（§28）—— 含机制特效 + 3 个新能力（易损/束缚/力量流失）。
  ⚠️ **尚未实机验证**
- [x] **卡图管线** —— 书页图 → `.ctex` → `.pck`；预检「卡类 ↔ 卡面」全对应
- [x] **图标全部接上真实素材** +「未解禁」状态 + 删掉 3 张充池卡（书页斩/连页斩/装订）
- [x] **修「进商店黑屏」**（§29）—— 卡池补 Power 卡（乾 / 坤）。⚠️ **尚未实机验证**
- [ ] **⭐ 下次第一件事：把下面这批一次性跑完实机**（最近几轮的改动都还没测）：
  ⚠️ **开测前先做两件事**（2026-10-02）：
  * 上次启动（10-01）**T2Mod 是「已禁用」状态**（日志 `Skipping loading mod T2Mod,
    it is set to disabled in settings`，整份日志 0 条 `[T2Mod/...]`）——**先在游戏里启用**。
  * **重新部署一次**：当前部署的 DLL（09-26 20:20）里还带着已删除的临时诊断
    `SpineTriggerTrace.cs`（§34），重新部署后 DLL 才与源码一致。
  1. **进商店**是否正常（§29 的修复）
  2. 食指 17 张牌的**数值与效果**（§28，尤其激流送葬的伤害量）
  3. **未解禁**状态是否出现 / 拿到剑刃解放后消失；三张受限牌是否变灰
  4. **选人界面立绘 / 顶栏图标 / 地图标记**是否变成食指苦行者；各能力与遗物图标
  5. 书页斩 / 连页斩 / 装订 是否彻底消失
  6. **生成卡的新数值与效果**（§31）—— 315/395 张带了效果，重点看：
     中位是否落在 8/10/16/22 附近；带**流血**的卡打人时自己掉血是否**一次一次**；
     **流血/烧伤**的层数是否按 ×0.7 / ×0.5 一层层衰减（不是瞬间清零）
  7. **拼点**（交锋/清算 18 张，§31）—— 群体攻击时**每个敌人独立判定**；
     日志搜 `[T2Mod/Clash]` 应逐目标列出胜负；拼赢的敌人回合应跳过攻击
  8. **妖灵 / 腐蚀**（§31）—— 腐蚀的额外伤害有没有**递归**（掉血应该只掉一次）
  9. **奖励守门的两处修复**（§32）—— 食指流派的奖励里应该开始出现
     手写的 17 张与 `rnfmabj` 那批（「指令接收-Ⅱ」等）
  10. **战斗动画**（§34）—— 每次攻击在三种动作间随机、且**不连着重复**；
      被完全挡下时播「闪避 / 招架」。日志搜 `[T2Mod/Spine]`：
      `SetTrigger 补丁状态：prefixes=1`（补丁挂上了没）+ `攻击动作随机到 …`（触发来了没）
- [x] **巨大扭蛋卡死已定位并修复**（§33）—— 根因是**基础牌没有 `CardTag`**：
  原版 `LargeCapsule.AfterObtained` 用 `.First(c => c.Rarity == Basic && c.Tags.Contains(CardTag.Strike))`
  反查玩家的打击牌，`First` 找不到就抛异常、被 Godot 的 `Callable` 边界吞掉 →
  **能操作但流程走不下去**。已给四类基础牌补上标签。⚠️ **尚未实机验证。**
  ⛔ 写法：BaseLib 把 `CanonicalTags` 密封了，必须用 `WithTags(...)`，覆写会编译不过。
  ⚠️ 这只是**已知会炸的那一处**；别的原版功能按别的 `CardTag` 反查时可能还有同类雷
  —— **新加自定义基础牌时先想清楚它该带哪些 `CardTag`**。
- [ ] **10 张「装备」页待设计** —— 数据里剩下那些多依赖「指定 1 名友方角色」的同伴机制，
  StS2 无对应概念，需用户给设计（已实现乾 / 坤两张）
- [ ] 商店的能力槽目前只会刷出乾 / 坤（池里仅这两张 Power），需要的话再补几张
- [x] **战斗形象已换成食指苦行者 Spine 骨架**（2026-09-26，见 DEVELOPMENT_LOG §30）。
  ⚠️ 旧描述「`CustomVisualPath` 要的是 `.json`+`.atlas`+`.png`」**是错的**：
  它收的是一个 `.tscn` 场景，而**我们根本没走它** —— 改成了覆写
  `LibrarianFactionBase.CreateCustomVisuals()`，在 C# 里运行时构造 Spine 资源
  （`Characters/IndexAsceticVisuals.cs`）。也**不需要 Godot 编辑器** ——
  发布版里导入插件已被剥掉，但 `load_from_file`/`load_from_atlas_file` 运行时可调。
- [x] **战斗动画：三种攻击随机 + 被完全格挡时「闪避 / 招架」**（2026-09-26，见 §34）。
  覆写 `LibrarianFactionBase.GenerateAnimator` 接状态机；两个 Harmony 补丁
  （`RandomAttackPatch` 改触发名 / `BlockedReactionPatch` 补游戏没发的受击事件）。
  ⚠️ **尚未实机验证**
- [ ] **（独立项）编译期/运行期 BaseLib 版本对齐** —— `.csproj` 引用 3.3.5，游戏实际加载 **3.4.7**
- [ ] 扩流派 —— 目前只有「流血」「食指」；加流派 = 写一个 `LibrarianFactionBase` 子类
  + 往 `LibrarianFactions.All` 加一行（**先看生成器打印的标签密度**）
- [ ] 流血流派还没有自己的专属遗物与美术（仍用燃烧之血 + 铁甲战士占位）
- [ ] 重建遗物「转移的被动」
- [x] 实机验证平心静气（2026-09-19）

`Mods\T2Mod\librarian_portrait.png` 是旧版司书角色的残留，代码中无引用，可清理。
**新版司书不使用它** —— 骨架版继承 `PlaceholderCharacterModel`，美术全套复用铁甲战士。
