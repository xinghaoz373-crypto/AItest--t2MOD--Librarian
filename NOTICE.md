# 素材归属与免责声明

## 本仓库的授权范围

`LICENSE` 里的 MIT 协议**只覆盖本仓库的 C# 源代码**（`*.cs`、`.csproj`、`tools/` 下的
Python 脚本，以及各类文档）。

**它不覆盖 `assets/`、`T2Mod.pck` 与 `RuinaEmotion.pck` 中的美术素材** —— 那些素材的版权属于各自的原始
权利人，本项目只是以粉丝作品的形式引用，无权转授。详见下节。

## 美术素材来源

| 内容 | 来源 | 权利人 |
|---|---|---|
| 书页卡面（`assets/lor/`，412 张） | 《废墟图书馆》游戏内卡面 | Project Moon |
| 状态效果图标（`assets/eff_*.png`，17 个） | 《废墟图书馆》状态图标 | Project Moon |
| 通用书页卡面（`assets/card_generic_*.png`） | 《废墟图书馆》游戏内素材 | Project Moon |
| 战斗立绘（食指苦行者 Spine 骨架） | 《废墟图书馆》 | Project Moon |
| 游戏程序集、原版图标、字体 | 《Slay the Spire 2》 | Mega Crit |

流血派的「后巷规矩」（406007）和「血振纳刀」（406008）沿用 Project Moon 原作卡面。两张图与 Wiki 收录图逐像素核对一致。[黑云会接待与书页](https://libraryofruina.huijiwiki.com/wiki/黑云会（接待）) · [紗世及战斗书页原图](https://libraryofruina.wiki.gg/wiki/Sayo)

起始遗物「紗世之页」取原作被动「锋利一击」与「黑云道」作尖塔化改编。遗物图标采用 Project Moon 的黑云会徽记。[核心书页](https://libraryofruina.huijiwiki.com/wiki/紗世之页) · [黑云会徽记来源](https://libraryofruina.wiki.gg/wiki/File:KurokumoClanIcon.png)

无色 E.G.O 卡面沿用本地项目的 Project Moon 书页图片。异想体书卡面取自 Wiki 收录的原作图。[E.G.O书页](https://libraryofruina.huijiwiki.com/wiki/E.G.O书页) · [审判](https://libraryofruina.wiki.gg/wiki/File:Abnopage_Judgement.png) · [血之渴望](https://libraryofruina.wiki.gg/wiki/File:Abnopage_Obsession.png) · [第七颗子弹](https://libraryofruina.wiki.gg/wiki/File:Abnopage_TheSeventhBullet.png)

v1.1.0 新增的楼层、同化、异想体与衍生书页卡图取自本机安装的 Project Moon 原作资源。书页效果和中文牌面说明按《杀戮尖塔 2》的结算重新编写。 [E.G.O 书页](https://libraryofruina.wiki.gg/wiki/EGO_Pages) · [异想体书页](https://libraryofruina.wiki.gg/wiki/Abnormality_Pages)

本仓库**不包含**《Slay the Spire 2》或 BaseLib 的任何游戏程序集（`sts2.dll`、
`0Harmony.dll` 等均由构建时从本机游戏安装目录引用，不进版本库）。

## 免责声明

这是一个**非官方粉丝作品**，与 Mega Crit, LLC 和 Project Moon 均无隶属或合作关系。
《Slay the Spire 2》为 Mega Crit 的商标，《废墟图书馆》及《Library of Ruina》为
Project Moon 的商标，相关素材版权归各自权利人所有。

本项目以非商业方式免费提供。如果你是上述权利人之一，对本项目引用相关素材有异议，
请通过仓库的 Issue 联系，我会配合处理。

## 构建产物

`T2Mod.pck` 与 `RuinaEmotion.pck` 是本地构建产物，不进版本库。后者使用前者中与楼层书页相关的纹理。两者所含素材的权利归属相同。
