using BaseLib.Extensions;
using Godot;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace T2Mod.Characters;

/// <summary>
/// 在**运行时**用 C# 造出食指苦行者的战斗形象（Spine 骨架）。
///
/// 为什么不用「正规」的 Godot 导入流程：
/// 游戏构建里 **导入插件是 editor-only，发布版已被剥掉**
/// （DLL 里 <c>ImportPlugin</c> 相关符号为 0，初始化时还报
/// <c>Unable to load GDExtension interface function editor_add_plugin()</c>）。
/// 运行时只剩普通的 <c>ResourceFormatLoader</c>，但 spine-godot 把
/// <c>load_from_file</c> / <c>load_from_atlas_file</c> 导出成了**可调方法**，
/// 所以可以在代码里把三个资源拼出来。先例：Nexus 的 `Custom Skeleton Loader`（mod 505）。
///
/// ⚠️ 本文件是**一次性验证（spike）**：只求「能画出来」。
/// 动画触发名接线、站位精调、低血量形态、商店/篝火动画都不在这里。
///
/// ⚠️ 全程 <see cref="Log"/>，**不要用 Console.WriteLine** —— 那个不进 godot.log，
/// 模组里等于没输出。
/// </summary>
internal static class IndexAsceticVisuals
{
    private const string Tag = "[T2Mod/Spine]";

    // 进包路径见 tools/build_ctex_pck.py 的 spine_files()
    // ⚠️ .ctex 必须和 .atlas 同目录 —— spine-godot 按「atlas 所在目录 + 页名」找纹理
    private const string CtexPath  = "res://mod/animations/index_ascetic.ctex";
    private const string AtlasPath = "res://mod/animations/index_ascetic.atlas";
    private const string SkelPath  = "res://mod/animations/index_ascetic.spine-json";

    // 骨架单位 = 源图像素，角色高约 476 单位。铁甲战士的 Bounds 高 278px，
    // 这里取 0.55 让身高落到 ~262px。**需要实机微调。**
    private const float VisualScale = 0.55f;

    /// <summary>
    /// 造出 NCreatureVisuals。**任何一步失败都返回 null** ——
    /// BaseLib 的 prefix 见到 null 会回落到原版（铁甲战士）形象，
    /// 所以失败只是「没换成功」，绝不会把战斗搞崩。
    /// </summary>
    public static NCreatureVisuals? TryBuild()
    {
        try
        {
            return Build();
        }
        catch (Exception e)
        {
            Log.Error($"{Tag} 构造视觉时抛异常，回落到占位形象：{e}");
            return null;
        }
    }

    /// <summary>ClassDB.Instantiate 返回 Variant，统一在这里转成 GodotObject 并判空。</summary>
    private static GodotObject? New(string className)
    {
        // Godot 4 C# 的 ClassDB.Instantiate 返回 Variant，不是 GodotObject
        var v = ClassDB.Instantiate(className);
        var o = v.AsGodotObject();
        if (o == null)
        {
            Log.Error($"{Tag} ClassDB 造不出 {className} —— GDExtension 没注册？");
        }
        return o;
    }

    private static NCreatureVisuals? Build()
    {
        // ── 1) 骨架文件 ───────────────────────────────────────────────────
        var skelFile = New("SpineSkeletonFileResource");
        if (skelFile == null) return null;

        var loadErr = skelFile.Call("load_from_file", SkelPath);
        Log.Info($"{Tag} load_from_file({SkelPath}) -> Error={loadErr.AsInt64()}");
        if (loadErr.AsInt64() != 0)   // Godot Error.OK == 0
        {
            Log.Error($"{Tag} 骨架加载失败，到此为止");
            return null;
        }

        // ── 2) 图集 ───────────────────────────────────────────────────────
        var atlas = New("SpineAtlasResource");
        if (atlas == null) return null;

        var atlasErr = atlas.Call("load_from_atlas_file", AtlasPath);
        Log.Info($"{Tag} load_from_atlas_file({AtlasPath}) -> Error={atlasErr.AsInt64()}");
        if (atlasErr.AsInt64() != 0)
        {
            // 退路：直接喂 atlas 文本 + 自己把 .ctex 塞进 textures。
            // spine-godot 是「按页名在同目录找纹理」，如果它没走通，这里手动补。
            Log.Warn($"{Tag} load_from_atlas_file 失败，改用 atlas_data + textures 手动拼");
            if (!FeedAtlasManually(atlas)) return null;
        }

        // ── 2b) 图集页纹理：**必须在造 SpineSprite 之前先验**
        // 纹理取不到时 spine-godot 只是打印一行 "Can't load texture"，然后拿着空纹理
        // 继续跑，**渲染那一刻直接段错误闪退**（实测踩过）。所以这里主动拦下来，
        // 宁可回落到铁甲战士，也不能让游戏崩。
        var probeTex = PreloadManager.Cache.GetTexture2D(CtexPath);
        if (probeTex == null)
        {
            Log.Error($"{Tag} 图集页纹理取不到：{CtexPath} —— 主动放弃，回落到占位形象");
            return null;
        }
        Log.Info($"{Tag} 图集页纹理 OK：{CtexPath} {probeTex.GetSize()}");

        // ── 3) 骨架数据 ───────────────────────────────────────────────────
        var data = New("SpineSkeletonDataResource");
        if (data == null) return null;

        data.Set("atlas_res", atlas);
        data.Set("skeleton_file_res", skelFile);
        data.Call("update_skeleton_data");

        var loaded = data.Get("is_skeleton_data_loaded").AsBool();
        var anims = data.Call("get_animations").AsGodotArray();
        Log.Info($"{Tag} is_skeleton_data_loaded={loaded}  动画数={anims.Count}");
        if (!loaded)
        {
            Log.Error($"{Tag} 骨架数据没加载成功 —— 到此为止");
            return null;
        }

        // 可选：把前几个动画名打出来，确认导出的是我们要的那套名字。
        // 注意用 Call("get_name")—— 这些是 spine-godot 的原生对象，属性得走 getter。
        var names = new List<string>();
        foreach (var a in anims)
        {
            var obj = a.AsGodotObject();
            if (obj == null) continue;
            var name = obj.Call("get_name").AsString();
            names.Add(string.IsNullOrEmpty(name) ? "?" : name);
            if (names.Count >= 8) break;
        }
        Log.Info($"{Tag} 动画名（前几个）= {string.Join(", ", names)}");

        // ── 4) SpineSprite ────────────────────────────────────────────────
        var spriteObj = New("SpineSprite");
        if (spriteObj is not Node2D sprite)
        {
            Log.Error($"{Tag} SpineSprite 不是 Node2D");
            return null;
        }
        sprite.Set("skeleton_data_res", data);
        sprite.Position = Vector2.Zero;      // 骨架原点就在脚下，对上 NCreatureVisuals 的约定
        sprite.Scale = new Vector2(VisualScale, VisualScale);

        // ── 5) 组装 NCreatureVisuals ──────────────────────────────────────
        // NCreatureVisuals._Ready 里 GetNode<...>("%Visuals"/"%Bounds"/"%IntentPos"/"%CenterPos")
        // 是**必填**的（GetNode 找不到会抛），AddUnique 会把 UniqueNameInOwner 设上。
        var visuals = new NCreatureVisuals();
        visuals.Name = "IndexAsceticVisuals";
        visuals.AddUnique(sprite, "Visuals");

        var bounds = new Control();
        bounds.Position = new Vector2(-140f, -300f);
        bounds.Size = new Vector2(280f, 300f);
        visuals.AddUnique(bounds, "Bounds");

        var center = new Marker2D();
        center.Position = new Vector2(0f, -150f);
        visuals.AddUnique(center, "CenterPos");

        var intent = new Marker2D();
        intent.Position = new Vector2(0f, -330f);
        visuals.AddUnique(intent, "IntentPos");

        var formVfx = new Control();          // 可选，但 AddFormVfx 会用到，先给上
        visuals.AddUnique(formVfx, "FormVfx");

        Log.Info($"{Tag} NCreatureVisuals 组装完成（scale={VisualScale}）");
        return visuals;
    }

    /// <summary>退路：把 atlas 文本直接喂进去，并手动把 .ctex 塞进 textures 数组。</summary>
    private static bool FeedAtlasManually(GodotObject atlas)
    {
        if (!Godot.FileAccess.FileExists(AtlasPath))
        {
            Log.Error($"{Tag} {AtlasPath} 在包里不存在");
            return false;
        }
        using var f = Godot.FileAccess.Open(AtlasPath, Godot.FileAccess.ModeFlags.Read);
        if (f == null)
        {
            Log.Error($"{Tag} 打不开 {AtlasPath}");
            return false;
        }
        var text = f.GetAsText();
        atlas.Set("atlas_data", text);
        atlas.Set("source_path", AtlasPath);

        var tex = PreloadManager.Cache.GetTexture2D(CtexPath);
        if (tex == null)
        {
            Log.Error($"{Tag} 取不到图集页纹理 {CtexPath}");
            return false;
        }
        atlas.Set("textures", new Godot.Collections.Array { tex });
        Log.Info($"{Tag} 已手动喂入 atlas_data（{text.Length} 字符）+ 纹理 {tex.GetSize()}");
        return true;
    }
}
