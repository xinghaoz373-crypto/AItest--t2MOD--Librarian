# T2Mod

以《废墟图书馆》为主题的《Slay the Spire 2》模组：新增可玩角色「**司书**」、流派系统，
以及 400 余张书页卡牌。

> ⚠️ **开发中的版本** —— v0.7.0 有多项功能**尚未实机验证**，详见 [开发状态](#开发状态-)。
> 装之前请先读那一节。

---

## 内容

### 可玩角色「司书」

- **开局选流派**：目前有「流血」「食指」两条，界面是纯代码搭建的
- 每个流派有**独立的初始牌组**，以及**奖励倾向** —— 卡牌奖励里没有本流派的牌就会重掷
  （拒绝采样，最多 10 次）
- 所有流派**共用同一个大混池**，流派差异只体现在初始牌组、初始遗物、奖励倾向上
- 战斗形象是运行时构造的「食指苦行者」Spine 骨架；每次攻击在三种动作间随机且不连着重复，
  攻击被完全格挡时会播放闪避／招架

### 书页卡牌

400 余张卡牌，按《废墟图书馆》分为 普通 / 罕见 / 稀有 / 衍生 四档，带机制特效
（流血、烧伤、烟气、充能、拼点等）。

### 无色卡牌

| 卡牌 | 费用 | 效果 |
|---|---|---|
| 连续切割 | 4 → 3 | 攻击 |
| 不祥之力 | 0 | 施加「不祥之力」：下回合扣能量后自毁 |
| 平心静气 | 0 | — |
| 克隆复制 | 1 → 0 | 复制手牌 |

### 遗物

- **连续切割**（商店遗物）—— 选最多 5 张牌变成「连续切割」
- **指令** / **指令加护** —— 食指流派专属

---

## 安装

1. 先安装 **BaseLib ≥ 3.3.5**（NuGet 包 `Alchyr.Sts2.BaseLib`）—— 本模组依赖它
2. 到 [Releases](../../releases) 下载最新的 `T2Mod-vX.Y.Z.zip`
3. 把压缩包**整个解压到游戏的 `Mods\` 目录**下（zip 里已经带好了 `T2Mod/` 这一层，
   直接解压即可，不用手动改名）。装好后结构应当是这样：
   ```
   Mods\
   └── T2Mod\
       ├── T2Mod.dll
       ├── T2Mod.json
       └── T2Mod.pck
   ```
4. 启动游戏

各平台 `Mods` 目录位置：

| 平台 | 路径 |
|---|---|
| Windows | `<Steam 库>\steamapps\common\Slay the Spire 2\Mods\T2Mod\` |
| Linux | `~/.local/share/Steam/steamapps/common/Slay the Spire 2/Mods/T2Mod/` |
| macOS | `~/Library/Application Support/Steam/steamapps/common/Slay the Spire 2/SlayTheSpire2.app/Contents/Resources/Mods/T2Mod/` |

> ⚠️ **嵌套层级是常见的翻车点**：`T2Mod.json` 必须直接位于 `Mods\T2Mod\` 下。
> 如果解开后变成了 `Mods\T2Mod\T2Mod\T2Mod.json`，模组不会被加载。
>
> 另外 STS2 **不支持热重载**：每次换版本都必须**完全退出游戏**再启动，
> 退回主菜单不算退出（进程还在，文件被占用）。

---

## 开发状态 ⚠️

这是**个人开发中的模组**，v0.7.0 里以下内容**代码完成但尚未实机验证**。
遇到问题欢迎提 [Issue](../../issues)，但请先确认不是下面这些已知的未验证项：

- 进商店是否正常（修过一版「进商店黑屏」）
- 食指流派 17 张手写牌的数值与效果
- 「未解禁」状态是否正常出现／拿到「剑刃解放」后是否消失，三张受限牌是否正确变灰
- 选人界面立绘、顶栏图标、地图标记是否都已换成食指苦行者
- 生成卡（300 余张，带效果的那批）的数值与效果
- **拼点**机制的群体攻击是否每个敌人独立判定
- 妖灵 / 腐蚀的额外伤害是否**没有**递归
- 奖励守门的筛选是否符合预期
- 战斗动画的随机与不重复

已知问题：

- 编译期引用 BaseLib 3.3.5，但游戏实际加载的是 3.4.7（暂未对齐，实测可用）
- 流血流派还没有自己的专属遗物与美术（仍复用铁甲战士的占位资源）
- 商店的能力卡槽只会刷出「乾」「坤」两张

---

## 从源码构建

### 需要

- **.NET 9 SDK**
- 通过 Steam 安装的《Slay the Spire 2》
- Python + Pillow（**只在重建 `.pck` 资源包时需要**）

### 构建

```bash
dotnet build -c Release
```

游戏目录会**自动探测**：先看 `-p:SteamCommonDir=…` 和环境变量 `STEAM_COMMON_DIR`，
然后扫 Steam 的 `libraryfolders.vdf`（所以游戏装在非默认库也能找到），
最后试常见默认路径。都失败会报一条带修复命令的 `T2MOD001` 错误，照着改即可：

```bash
dotnet build -p:SteamCommonDir="E:\SteamLibrary\steamapps\common\Slay the Spire 2"
```

### 重建资源包（改过 `assets/` 时）

```bash
py tools/build_ctex_pck.py
```

产出 `T2Mod.pck`（约 46MB），**在项目根目录**，不在 `bin/` 下 —— 手动部署时最容易漏。
该脚本从作者本机的素材目录读取源图，换机器时用环境变量 `T2MOD_DESKTOP` 覆盖路径。

> `.pck` 与 `assets/lor/`（412 张书页卡面，约 42MB）都**不进版本库**：
> 前者是构建产物，只随 Releases 分发；后者可由数据重建。
> 因此**克隆本仓库后无法直接重建出完整的 `.pck`**，需要自备素材。

### 部署

```bash
deploy.bat
```

`deploy.bat` 会向 MSBuild 查询游戏目录（与构建用同一个路径），然后复制
`T2Mod.dll` / `T2Mod.json` / `T2Mod.pck` 到 `Mods\T2Mod\`。

---

## 项目结构

```
Bootstrap/ModEntry.cs       [ModInitializer] 入口；Harmony.PatchAll；注入原版池的模型注册
Patching/                   奖励守门（零 Harmony）+ 2 个战斗动画补丁
Cards/                      手写卡（无色牌 + 司书的 Basic/Common 充池牌）
Cards/Generated/            由 tools/gen_cards.py 从数据生成的数百张书页卡 —— 不要手改
Characters/                 司书角色、专属卡池、流派基类与各流派、战斗立绘
Relics/                     遗物与食指专属遗物池
Powers/                     能力（Power）
assets/                     源图 + 生成的 .png/.ctex（不含 assets/lor/，见上）
tools/                      卡表生成、卡图打包、图标派生等脚本
```

文档：

- `CLAUDE.md` —— 开发约束与踩坑清单（写代码前**务必**先读，里面记了大量引擎陷阱）
- `DEVELOPMENT_LOG.md` —— 完整开发日志，按编号记录了每一次踩坑的根因与修法
- `DESIGN_FACTIONS.md` —— 流派与卡牌设计

---

## 授权与素材

- **代码**以 [MIT](LICENSE) 授权
- **美术素材不属于 MIT 覆盖范围** —— 卡面、图标、立绘来自《废墟图书馆》(Project Moon)，
  游戏程序集与原版资源属于 Mega Crit。详见 [NOTICE.md](NOTICE.md)

本模组是**非官方粉丝作品**，与 Mega Crit, LLC 和 Project Moon 均无隶属或合作关系。
以非商业方式免费提供。如果你是相关权利人且对素材引用有异议，请通过 Issue 联系。
