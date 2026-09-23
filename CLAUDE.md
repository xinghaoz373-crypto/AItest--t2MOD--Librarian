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
- **`CustomCardPoolModel` 子类会被 BaseLib 自动扫描注册**，哪怕你不显式注册；
  DLL 里只要有这个子类就会被扫到。游戏自带的池类（`IroncladCardPool` 等）都是 **sealed**，
  不能继承。要拿池用 `ModelDb.CardPool<T>()` **查找**，不要 `new`。违反会
  `DuplicateModelException`，症状是**所有角色黑屏**。
- **`ConstructedCardModel` 构造函数总是向 ModelDb 注册**；`autoAdd: false` 只阻止进奖励池，
  **不阻止注册**。`[Pool]` 特性同样会触发扫描注册。所以「构造函数 + `[Pool]` + `ModEntry` 里
  `AddModel`」是三重来源 —— 多重来源 = `DuplicateModelException`。
- **`CustomRelicModel` 构造函数会自己注册**：`public CustomRelicModel(bool autoAdd = true)`，
  内部 `if (autoAdd) CustomContentDictionary.AddModel(GetType())`。本项目的遗物没写显式构造函数
  （即 `autoAdd: true`），与 `ModEntry.cs` 的 AddModel 构成两处来源 —— 已被自动去重，暂时没炸，
  但加遗物时注意别再多一处。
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

- 商店遗物 = `Rarity => RelicRarity.Shop`，**没有独立的 ShopRelicPool**。
  `MerchantInventory.PopulateRelicEntries()` 每次固定刷一个 Shop 稀有度格。
  `RelicRarity` 在 `MegaCrit.Sts2.Core.Entities.Relics`（**不是** `Models`）。
- 有「获得时」效果必须 `HasUponPickupEffect => true`，否则 `IsTradable` 判定错误。
- 触发钩子 `public override async Task AfterObtained()`（**无参**）。
- `AfterCardDiscarded(ctx, card)` 是**两参数**。

### 本地化

- `CardLoc` 参数名就是 `Title` / `Description`，命名参数**合法**：
  `new CardLoc(Title: "…", Description: "#…")`。
- `RelicLoc` 是 `record RelicLoc(string Title, string Description, string Flavor, params (string,string)[] ExtraLoc)`
  —— **只有 3 个位置参数**，没有 `Name` / `FlavorText` / `Speaker`。用**位置参数**写。
- **`#` 前缀是必需的**：本项目从未调用 `EnableSimpleLoc`，所以只有 `#` 开头的字符串才走
  `Simplify()`。不加 `#`，`!D!` 不会被替换成伤害值。
- 占位符：`D`→Damage、`CD`→CalculatedDamage、`B`→Block、`CB`→CalculatedBlock、
  `C`→Cards、`E`→Energy、`H`→Heal。
- 换行用 `\n`（真实换行字符），**不支持 STS1 的 `NL`**。

## 资源与卡图

> 完整规范、生成脚本、`ilspycmd` 相关坑见 memory `t2mod-card-art-specs`。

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
Patching/ExamplePatches.cs 目前 100% 是注释 —— 项目当前有 0 个真实 patch
Cards/                     4 张卡：ContinuousSlash / OminousForce / CalmMindCard / CloneCopy
Relics/ContinuousSlashRelic.cs  商店遗物
assets/                    源图 + 生成的 .png/.ctex
tools/build_ctex_pck.py    assets → .ctex → T2Mod.pck
```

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

- [ ] 添加更多卡牌（扩展无色牌池）
- [ ] 重新设计司书角色（用 `ModelDb.GetById` 模式）
- [ ] 重建遗物「转移的被动」（待角色重做后）
- [x] 实机验证平心静气（2026-09-19）

`Mods\T2Mod\librarian_portrait.png` 是已删除司书角色的残留，代码中无引用，可清理。
