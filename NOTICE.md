# 素材归属与免责声明

## 本仓库的授权范围

`LICENSE` 里的 MIT 协议**只覆盖本仓库的 C# 源代码**（`*.cs`、`.csproj`、`tools/` 下的
Python 脚本，以及各类文档）。

**它不覆盖 `assets/` 与 `T2Mod.pck` 中的美术素材** —— 那些素材的版权属于各自的原始
权利人，本项目只是以粉丝作品的形式引用，无权转授。详见下节。

## 美术素材来源

| 内容 | 来源 | 权利人 |
|---|---|---|
| 书页卡面（`assets/lor/`，412 张） | 《废墟图书馆》游戏内卡面 | Project Moon |
| 状态效果图标（`assets/eff_*.png`，17 个） | 《废墟图书馆》状态图标 | Project Moon |
| 通用书页卡面（`assets/card_generic_*.png`） | 《废墟图书馆》游戏内素材 | Project Moon |
| 战斗立绘（食指苦行者 Spine 骨架） | 《废墟图书馆》 | Project Moon |
| 游戏程序集、原版图标、字体 | 《Slay the Spire 2》 | Mega Crit |

本仓库**不包含**《Slay the Spire 2》或 BaseLib 的任何游戏程序集（`sts2.dll`、
`0Harmony.dll` 等均由构建时从本机游戏安装目录引用，不进版本库）。

## 免责声明

这是一个**非官方粉丝作品**，与 Mega Crit, LLC 和 Project Moon 均无隶属或合作关系。
《Slay the Spire 2》为 Mega Crit 的商标，《废墟图书馆》及《Library of Ruina》为
Project Moon 的商标，相关素材版权归各自权利人所有。

本项目以非商业方式免费提供。如果你是上述权利人之一，对本项目引用相关素材有异议，
请通过仓库的 Issue 联系，我会配合处理。

## 构建产物

`T2Mod.pck` 是构建产物，**不进版本库**，仅在 GitHub Releases 中提供下载。它由
`tools/build_ctex_pck.py` 从上述素材打包而成。
