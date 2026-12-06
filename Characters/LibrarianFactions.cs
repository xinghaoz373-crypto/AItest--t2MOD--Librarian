using MegaCrit.Sts2.Core.Models;

namespace T2Mod.Characters;

/// <summary>
/// 司书流派清单 —— 选人界面的流派列表就来自这里。
///
/// ⚠️ 刻意用 <c>Func</c> 工厂而不是直接持有实例/类型：
/// 工厂体在**被调用时**才求值，那时 <c>ModelDb</c> 早已初始化完毕。
/// 若写成静态字段直接取实例（如 <c>ModelDb.Character&lt;X&gt;()</c>），
/// 会在类型初始化阶段就访问 ModelDb —— 按 CLAUDE.md 的硬约束，那是崩溃的来源。
///
/// 加新流派 = 写一个新的 <see cref="LibrarianFactionBase"/> 子类，然后往这里加一行。
/// </summary>
public static class LibrarianFactions
{
    /// <summary>全部可选流派（顺序即界面上的显示顺序）。</summary>
    public static readonly Func<LibrarianFactionBase>[] All =
    {
        () => ModelDb.Character<Factions.BleedFaction>(),
        () => ModelDb.Character<Factions.IndexFaction>(),
        () => ModelDb.Character<Factions.CustomFaction>(),
    };

    /// <summary>默认流派（玩家还没点之前先顶上，避免 <c>SelectedCharacter == null</c>）。</summary>
    public static LibrarianFactionBase Default => All[0]();
}
