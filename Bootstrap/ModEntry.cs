using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using System.Runtime.InteropServices;
using BaseLib.Patches.Content;
using T2Mod.Cards;
using T2Mod.Relics;


namespace T2Mod.Bootstrap;

[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    private const string HarmonyId = "sts2.T2Mod";
    private static int _initialized;

    public static void Initialize()
    {
        if (Interlocked.Exchange(ref _initialized, 1) != 0)
            return;

        try
        {
            EnsureHarmonyNativeDependencies();

            var harmony = new Harmony(HarmonyId);
            harmony.PatchAll(typeof(ModEntry).Assembly);

            // 向 BaseLib 注册自定义模型。
            // ⚠️ 只有**注入原版池**的模型需要这一步：AddModel 把类型塞进 ModHelper 的待注入表，
            // 再由该池的 ConcatModelsFromMods 取走（走这条路的池必须是原版的，
            // 自定义池的注入实测不可靠 —— 见 Characters/LibrarianCardPool.cs 的注释）。
            RegisterModel(typeof(ContinuousSlashCard));
            RegisterModel(typeof(OminousForceCard));
            RegisterModel(typeof(CalmMindCard));
            RegisterModel(typeof(CloneCopyCard));
            RegisterModel(typeof(ContinuousSlashRelic));

            // ⛔ Power **不要**走 AddModel：`AddModel` 要求类型带 `[Pool]` 特性，
            // 而 Power 没有对应的池类型（`CustomContentDictionary.PoolTypes` 只认
            // CardPoolModel / RelicPoolModel / PotionPoolModel），加了特性也会在
            // IsValidPool 抛「is not assigned to a valid pool type」。
            // Power 由 `ModelDb.Init` 扫描 AbstractModel 子类自动注册，**本来就不需要池**。
            // 2026-09-26：原先这里有一行 `AddModel(typeof(EnergyDebtPower))`，
            // 它每次必抛 —— 而旧代码整批共用一个 try/catch，于是**它之后的全部注册被静默跳过**
            // （含 5 张司书卡与遗物），这才是「司书卡池是空的」的真正原因。

            // ⛔ 司书那 5 张牌（StrikeLibrarian / DefendLibrarian / PageSlash / ChainPages / BindTome）
            // **故意不在这里注册**：它们由 LibrarianCardPool.GenerateAllCards 显式列出，
            // 卡本身则由 ModelDb.Init 扫描 AbstractModel 子类自动注册。
            // 多此一举地 AddModel 反而会在池里造出重复卡。

            Log.Info("[T2Mod] 模组加载成功！", 2);
        }
        catch (Exception ex)
        {
            // ⚠️ 必须用游戏的 Log 而不是 Console.WriteLine：后者**根本不进 godot.log**，
            // 之前整个注册流程被静默吞掉、排查时完全看不见（2026-09-26）。
            Log.Error($"[T2Mod] 加载失败: {ex}", 2);
        }
    }

    /// <summary>
    /// 注册单个模型到它所属的池，**失败只影响它自己**。
    ///
    /// ⚠️ 逐个 try/catch 而不是整批共用一个：<see cref="CustomContentDictionary.AddModel"/>
    /// 是会抛的（缺 <c>[Pool]</c> 特性、池类型不合法、池已冻结等），
    /// 若共用一个大 try，一次失败会把**后面所有注册静默跳过** —— 2026-09-26 排查时正是被这个挡住。
    /// </summary>
    private static void RegisterModel(Type type)
    {
        try
        {
            CustomContentDictionary.AddModel(type);
            Log.Info($"[T2Mod] 已注册 {type.Name}", 2);
        }
        catch (Exception ex)
        {
            Log.Error($"[T2Mod] 注册 {type.Name} 失败: {ex}", 2);
        }
    }

    private static void EnsureHarmonyNativeDependencies()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            return;

        PreloadLinuxNativeLibrary("libgcc_s.so.1", "/usr/lib/libgcc_s.so.1", "/lib64/libgcc_s.so.1", "/lib/libgcc_s.so.1");
        PreloadLinuxNativeLibrary("libunwind.so.8", "/usr/lib/libunwind.so.8", "/lib64/libunwind.so.8", "/lib/libunwind.so.8");
    }

    private static void PreloadLinuxNativeLibrary(params string[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (TryDlopenGlobal(candidate, out _, out _))
                return;
        }
    }

    private static bool TryDlopenGlobal(string libraryName, out IntPtr handle, out string? error)
    {
        const int RtldNow = 2;
        const int RtldGlobal = 0x100;
        const string libdl = "libdl.so.2";

        handle = IntPtr.Zero;
        error = null;

        try
        {
            if (!NativeLibrary.TryLoad(libdl, out var libdlHandle))
            {
                error = $"failed to load {libdl}";
                return false;
            }

            if (!NativeLibrary.TryGetExport(libdlHandle, "dlopen", out var dlopenPtr) ||
                !NativeLibrary.TryGetExport(libdlHandle, "dlerror", out var dlerrorPtr))
            {
                error = "failed to resolve dlopen/dlerror";
                return false;
            }

            var dlopen = Marshal.GetDelegateForFunctionPointer<DlopenDelegate>(dlopenPtr);
            var dlerror = Marshal.GetDelegateForFunctionPointer<DlerrorDelegate>(dlerrorPtr);

            dlerror();
            handle = dlopen(libraryName, RtldNow | RtldGlobal);
            if (handle != IntPtr.Zero)
                return true;

            var errorPtr = dlerror();
            error = errorPtr == IntPtr.Zero ? "unknown dlopen error" : Marshal.PtrToStringAnsi(errorPtr);
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr DlopenDelegate([MarshalAs(UnmanagedType.LPUTF8Str)] string fileName, int flags);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr DlerrorDelegate();
}
