using BaseLib.Abstracts;
using Godot;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;

namespace T2Mod.Characters;

/// <summary>
/// 选人界面里的「司书」条目 —— 点开后在原版选人界面里显示**流派选择**。
///
/// ⛔ 本项目是**纯代码模组、没有 Godot 工程**，所以界面不用 `.tscn`：
/// 覆盖 <see cref="CreateCharacterSelectScene"/> 用 C# 搭 Control 树即可
/// （已核实 BaseLib 只调用该方法，不会强制去读 <c>CharacterSelectScenePath</c>）。
///
/// 工作流程（BaseLib 的 <c>CustomCharacterSelectEntryPatch</c>）：
///   1. 点「司书」按钮 → 调 <see cref="CreateCharacterSelectScene"/> 拿到我们的 Control
///   2. 把它挂到 <c>screen._bgContainer</c>，再调 <see cref="RegisterScene"/> 让我们绑交互
///   3. 我们在按钮里调 <c>context.SetCharacter(某流派)</c> → 该流派成为「已选中角色」
///   4. 若始终没选过，BaseLib 用 <see cref="InitialCharacter"/> 兜底
///
/// 所以「选流派」= 在选人界面就换成一个具体的 <see cref="LibrarianFactionBase"/> 角色，
/// 进局时大厅里已经是那个角色 —— **不需要任何运行期状态，也不用改存档格式**。
/// </summary>
public sealed class LibrarianSelectEntry : CustomCharacterSelectEntry
{
    /// <summary>
    /// 选人按钮的图标（BaseLib 用 <c>ResourceLoader.Load&lt;Texture2D&gt;</c> 加载它，
    /// 所以必须是能加载的纹理路径）。
    /// 用「食指苦行者」的顶部正方裁切 —— 与选人界面立绘同一套素材。
    /// </summary>
    public override string ButtonIconPath => "res://mod/char_icon_librarian.ctex";

    public override string EntryTitle => "司书";

    public override string EntryDescription => "从流派中选择其一，开始这一局。";

    /// <summary>排在最前，尽量靠近原版角色。</summary>
    public override int SortOrder => -1;

    /// <summary>
    /// 兜底角色：玩家从没点过任何流派按钮时用它。
    /// 表达式体（惰性）—— 不在类型初始化阶段碰 ModelDb。
    /// </summary>
    public override CharacterModel? InitialCharacter => LibrarianFactions.Default;

    /// <summary>
    /// 创建承载流派界面的根节点。这里只建一个铺满屏幕的空 Control，
    /// 真正的控件在 <see cref="RegisterScene"/> 里建（那里才拿得到 context 来绑回调）。
    /// </summary>
    public override Control CreateCharacterSelectScene()
    {
        var root = new Control { Name = "LibrarianFactionSelectRoot" };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return root;
    }

    public override void RegisterScene(Control root, CustomCharacterSelectContext context)
    {
        try
        {
            // CenterContainer 会自动把子节点居中并按其最小尺寸摆放 ——
            // 纯代码搭 UI 时这是最省心的布局方式（不用手算锚点/偏移）。
            var center = new CenterContainer { Name = "FactionCenter" };
            center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            root.AddChild(center);

            var box = new VBoxContainer { Name = "FactionList" };
            box.AddThemeConstantOverride("separation", 14);
            center.AddChild(box);

            var title = new Label
            {
                Text = "选择流派",
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            title.AddThemeFontSizeOverride("font_size", 40);
            box.AddChild(title);

            var descLabel = new Label
            {
                Text = string.Empty,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            descLabel.AddThemeFontSizeOverride("font_size", 20);

            foreach (var factory in LibrarianFactions.All)
            {
                var faction = factory();

                var button = new Button
                {
                    Text = faction.FactionTitle,
                    CustomMinimumSize = new Vector2(420f, 64f),
                };
                // 闭包捕获：factory / faction 都是每轮独立的局部变量，不会串味
                button.Pressed += () =>
                {
                    context.SetCharacter(faction);
                    descLabel.Text = faction.FactionDescription;
                    Log.Info($"[T2Mod] 已选择流派：{faction.FactionTitle}（机制标签「{faction.MechanicTag}」）", 2);
                };
                box.AddChild(button);
            }

            box.AddChild(descLabel);

            // 默认先选中第一个流派，并同步一次说明文字
            var first = LibrarianFactions.Default;
            context.SetCharacter(first);
            descLabel.Text = first.FactionDescription;

            Log.Info("[T2Mod] 流派选择界面已建立。", 2);
        }
        catch (Exception ex)
        {
            // ⚠️ 诊断一律走游戏日志（Console.WriteLine 不进 godot.log）
            Log.Error($"[T2Mod] 建立流派选择界面失败: {ex}", 2);
        }
    }
}
