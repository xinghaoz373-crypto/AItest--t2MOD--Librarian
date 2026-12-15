using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using System.Runtime.InteropServices;
using BaseLib.Patches.Content;
using T2Mod.Cards;
using T2Mod.Characters;
using T2Mod.Patching;
using T2Mod.Relics;
using T2Mod.Powers;
using MegaCrit.Sts2.Core.Commands;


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
            PageRuntime.Install();
            PageRuntime.LibrarianAssembly = typeof(ModEntry).Assembly;
            PageRuntime.IsLibrarian = player => player.Character is LibrarianFactionBase or LibrarianCharacter;
            PageRuntime.BonusSpeed = owner => owner.GetPower<KeyPageStatusPower>()?.BonusSpeed ?? 0;
            PageRuntime.SmokeRate = owner => owner.GetPower<KeyPageStatusPower>()?.SmokeRate ?? 0;
            PageRuntime.ChargeCapacity = owner => owner.GetPower<KeyPageStatusPower>()?.ChargeCapacity;
            PageRuntime.MassBoost = KeyPageStatusPower.MassBoost;
            PageRuntime.UnlockBlade = owner => PowerCmd.Remove<IndexLockedPower>(owner);
            PageRuntime.FindCombatPage = LorPageRegistry.Find;
            PageRuntime.TemporaryOrigin = () => ModelDb.Relic<IndexDirectiveRelic>();
            PageRuntime.OtherSlash = card => card is ContinuousSlashCard or CloneCopyCard or StrikeLibrarian
                or IndexStrike1 or IndexStrike2 or IndexStrike3 or IndexStrike4;
            PageRuntime.SlashTipPrefix = () => ModelDb.Relic<SayoKeyPage>().Id.Entry + ".slash.";

            // 动画补丁失败时，仍需注册卡牌与选人条目，否则模型预加载会中断。
            try
            {
                var harmony = new Harmony(HarmonyId);
                harmony.PatchAll(typeof(ModEntry).Assembly);
                IndexAttackVariants.ReportStatus();
            }
            catch (Exception ex)
            {
                Log.Error($"[T2Mod/Spine] 无法安装战斗动画补丁：{ex}", 2);
            }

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

            // ⛔ 司书自家的牌（StrikeLibrarian / DefendLibrarian / 412 张书页卡 / 食指示威手写卡）
            // **故意不在这里注册**：它们由 LibrarianCardPool.GenerateAllCards 显式列出，
            // 卡本身则由 ModelDb.Init 扫描 AbstractModel 子类自动注册。
            // 多此一举地 AddModel 反而会在池里造出重复卡。

            RegisterSelectEntry();

            SubscribeRewardGate();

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

    /// <summary>
    /// 注册「司书」选人条目。
    ///
    /// ⚠️ **必须由模组自己 <c>new</c> 出来**：<see cref="LibrarianSelectEntry"/> 继承的
    /// <c>CustomCharacterSelectEntry</c> 是**靠构造函数**把自己塞进
    /// <c>CustomCharacterSelectEntryRegistry</c> 的，而 BaseLib **没有任何自动扫描**
    /// （已核实：全库只有那个 patch 在读 <c>Registry.Entries</c>，没有任何地方实例化它）。
    /// 不 new 的话选人界面里根本不会出现「司书」条目。
    ///
    /// 本类不是 <c>AbstractModel</c>，所以与 ModelDb 注册无关，也不会有
    /// <c>DuplicateModelException</c>；重复 new 由 <c>RegisterType</c> 的 HashSet 去重。
    /// </summary>
    private static void RegisterSelectEntry()
    {
        try
        {
            _ = new LibrarianSelectEntry();
            Log.Info("[T2Mod] 已注册「司书」选人条目。", 2);
        }
        catch (Exception ex)
        {
            Log.Error($"[T2Mod] 注册选人条目失败: {ex}", 2);
        }
    }

    /// <summary>
    /// 把「奖励守门」挂进 run hook 循环 —— 流派机制（奖励按流派倾向）就靠它生效。
    ///
    /// ⚠️ **取模型实例必须放在 lambda 里面延迟求值**：本方法在 <c>ModelDb.Init</c>
    /// **之前**执行，此刻 ModelDb 还没有任何模型；而 lambda 体要等到一局游戏里
    /// 生成奖励时才会被调用，那时一切都就绪了。
    ///
    /// ⚠️ 用 <c>GetByIdOrNull</c> 而不是 <c>new</c>：本类型会被 `ModelDb.Init` 扫描自动注册，
    /// 再 `new` 一次会撞 ID 冲突抛 `DuplicateModelException`。
    /// </summary>
    private static void SubscribeRewardGate()
    {
        try
        {
            ModHelper.SubscribeForRunStateHooks("T2Mod", _ =>
            {
                var gate = ModelDb.GetByIdOrNull<LibrarianRewardGate>(
                    ModelDb.GetId(typeof(LibrarianRewardGate)));

                if (gate == null)
                {
                    // 走到这里说明守门模型没被 ModelDb 注册，流派倾向不会生效
                    Log.Error("[T2Mod] 奖励守门模型未注册，流派奖励倾向不会生效。", 2);
                    return Array.Empty<AbstractModel>();
                }

                return new AbstractModel[] { gate };
            });
            Log.Info("[T2Mod] 奖励守门已订阅。", 2);
        }
        catch (Exception ex)
        {
            Log.Error($"[T2Mod] 订阅奖励守门失败: {ex}", 2);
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
