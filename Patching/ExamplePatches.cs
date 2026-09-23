using HarmonyLib;

namespace T2Mod.Patching;

/// <summary>
/// Harmony 补丁示例。
/// 如需修改原版行为，在这里添加 [HarmonyPatch] 类。
/// </summary>
public static class ExamplePatches
{
    // 示例：修改打击牌伤害
    // [HarmonyPatch(typeof(Strike), nameof(Strike.OnPlay))]
    // public static class Strike_OnPlay_Patch
    // {
    //     public static void Prefix(ref int __state) { /* ... */ }
    // }
}
