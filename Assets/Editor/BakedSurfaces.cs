using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

// (16 Dec 2026, the materials pass) Puts the surface bake (Tools/surface_bake.py -> Textures/Baked) on the city's materials:
//  1. the small surfaces CityDetail drew in code at 64-256 px (shutters, railings, air conditioners, manholes, shell holes, cracks,
//     stains, signs, grass) get their 2K colour, normal and mask (R metal, G occlusion, A smoothness), all from one relief;
//  2. the props that had a flat colour (or a 128 px grey noise) get a real surface by what they are made of - painted or rusted
//     steel, plastic, cloth, brick, sacking, rubber - with their colour kept;
//  3. the boulders and the ruin's broken concrete, which had no texture at all, go over to Benghazi/CityStone (laid by the place);
//  4. every scanned stone, plaster, sand and road gets the occlusion and smoothness its scan lacked.
// Safe to run again.   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod BakedSurfaces.Run
public static class BakedSurfaces
{
    const string Mats = "Assets/Benghazi/Materials", Baked = "Assets/Benghazi/Textures/Baked", Gen = "Assets/Benghazi/Textures/Generated";
    // soft stains hold nothing past 1K
    static readonly HashSet<string> Soft = new() { "Grime", "Streak", "Soot", "SandSheet", "Sand", "Crater" };
    static readonly HashSet<string> Tiling = new() { "Shutter", "Grass", "WornPaint", "Railing", "MetalPainted", "MetalRust", "Burlap", "Cloth", "Plastic", "Clay", "Rubber" };
    static readonly Dictionary<string, string> GenToBaked = new() { { "Rust", "MetalRust" } };

    static readonly (string mat, string set)[] Props =
    {
        ("Detail_Brick", "Clay"), ("Detail_LampPole", "MetalPainted"), ("Detail_Sandbag", "Burlap"), ("Detail_PoleWood", "rough_pine_door"),
        ("Interior_BarberLeather", "Plastic"), ("Interior_Cardboard", "Burlap"), ("Interior_Enamel", "Plastic"), ("Interior_ShopPlastic", "Plastic"),
        ("Interior_Mattress", "Cloth"), ("Interior_Rug", "Cloth"), ("Interior_SofaCloth", "Cloth"),
        ("Interior_Goods0", "Plastic"), ("Interior_Goods1", "Plastic"), ("Interior_Goods2", "Plastic"), ("Interior_Goods3", "Plastic"), ("Interior_Goods4", "Plastic"),
        ("Interior_Goods5", "Plastic"), ("Interior_Goods6", "Plastic"), ("Interior_Goods7", "Plastic"), ("Interior_Goods8", "Plastic"), ("Interior_Goods9", "Plastic"),
        ("Detail_AcBody", "Plastic"), ("Detail_DrainPipe", "Plastic"), ("Detail_Dish", "MetalPainted"), ("Detail_DishArm", "MetalPainted"), ("Detail_LampHead", "MetalPainted"),
        ("Detail_ShutterBox", "MetalPainted"), ("Detail_Prop_SteelDark", "MetalPainted"), ("Detail_Prop_Rust", "MetalRust"), ("Detail_Tyre", "Rubber"), ("Detail_Prop_Rubber", "Rubber"),
        ("Detail_Prop_BagBlack", "Plastic"), ("Detail_Prop_BagBlue", "Plastic"), ("Detail_Prop_BagWhite", "Plastic"), ("Hero_urban_ruin_Weathered_steel", "MetalPainted"),
        ("TargetSteel", "MetalPainted"), ("TargetPost", "MetalPainted"),
    };
    // world-laid stone: scan, folder, repeats per metre, relief, dust
    static readonly (string mat, string scan, float tile, float bump, float dirt)[] Stones =
    {
        ("Boulder", "rock_boulder_dry", 0.45f, 1.5f, 0.7f),
        ("Hero_urban_ruin_Fracture_aggregate_0", "broken_wall", 0.55f, 1.8f, 1f), ("Hero_urban_ruin_Fracture_aggregate_1", "broken_wall", 0.55f, 1.8f, 1f),
        ("Hero_urban_ruin_Fracture_aggregate_2", "broken_wall", 0.55f, 1.8f, 1f), ("Hero_urban_ruin_Fracture_aggregate_3", "broken_wall", 0.55f, 1.8f, 1f),
        ("Hero_urban_ruin_Deep_narrow_cracks", "broken_wall", 0.55f, 1.8f, 1f),
    };

    static Texture2D T(string p) => AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    static Texture2D Diff(string set) => T($"{Baked}/{set}_diff.jpg") ?? T($"{Baked}/{set}_diff.png");

    static Color Mean(Texture tex)
    {
        var big = RenderTexture.GetTemporary(128, 128, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); var rt = RenderTexture.GetTemporary(16, 16, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(tex, big); Graphics.Blit(big, rt); var was = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(16, 16, TextureFormat.RGBA32, false); t.ReadPixels(new Rect(0, 0, 16, 16), 0, 0);
        RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt); RenderTexture.ReleaseTemporary(big); var s = Color.clear; foreach (var c in t.GetPixels()) s += c; Object.DestroyImmediate(t); return s / 256f;
    }
    static float Lum(Color c) => c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;

    static void Import()
    {
        var old = Directory.GetFiles(Gen, "*.png").ToDictionary(f => Path.GetFileNameWithoutExtension(f), f => (TextureImporter)AssetImporter.GetAtPath(f.Replace('\\', '/')));
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var f in Directory.GetFiles(Baked).Where(f => !f.EndsWith(".meta")))
            {
                var path = f.Replace('\\', '/'); var ti = (TextureImporter)AssetImporter.GetAtPath(path); if (!ti) continue;
                string n = Path.GetFileNameWithoutExtension(path), set = n.Substring(0, n.LastIndexOf('_')), kind = n.Substring(n.LastIndexOf('_') + 1);
                bool scan = !Diff(set) && kind == "mask";      // a scan's mask: its colour and normal are PolyHaven's
                string src = GenToBaked.FirstOrDefault(p => p.Value == set).Key ?? set; old.TryGetValue(src, out var was);
                ti.textureType = kind == "nrm" ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = kind == "diff"; ti.alphaSource = kind == "diff" && path.EndsWith(".png") ? TextureImporterAlphaSource.FromInput : kind == "mask" ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.alphaIsTransparency = kind == "diff" && path.EndsWith(".png");
                ti.wrapMode = scan || Tiling.Contains(set) ? TextureWrapMode.Repeat : was ? was.wrapMode : TextureWrapMode.Clamp;
                ti.mipmapEnabled = true; ti.mipMapsPreserveCoverage = kind == "diff" && was && was.mipMapsPreserveCoverage; ti.alphaTestReferenceValue = 0.45f;
                ti.maxTextureSize = scan || Soft.Contains(set) ? 1024 : 2048; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.anisoLevel = 8; ti.filterMode = FilterMode.Trilinear;
                ti.isReadable = false; ti.SaveAndReimport();
            }
        }
        finally { AssetDatabase.StopAssetEditing(); }
    }

    static void Maps(Material m, string set, Texture nrm, Texture mask, float bump = 1)
    {
        m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", bump); m.EnableKeyword("_NORMALMAP");
        m.SetTexture("_MetallicGlossMap", mask); m.SetFloat("_Smoothness", 1); m.SetFloat("_SmoothnessTextureChannel", 0); m.EnableKeyword("_METALLICSPECGLOSSMAP");
        m.SetTexture("_OcclusionMap", mask); m.SetFloat("_OcclusionStrength", 1); m.EnableKeyword("_OCCLUSIONMAP");
        EditorUtility.SetDirty(m);
    }

    // 0. the scans PolyHaven also gives at 2K (downloaded 16 Dec 2026 with the owner's leave): import like their 1K copy, then every
    //    material slot on the 1K file moves to the 2K one. The 1K files stay.
    static int To2K()
    {
        const string P1 = "Assets/Benghazi/Textures/PolyHaven", P2 = "Assets/Benghazi/Textures/PolyHaven2k"; var map = new Dictionary<Texture, Texture>();
        foreach (var f in Directory.GetFiles(P1, "*_1k.jpg"))
        {
            var p1 = f.Replace('\\', '/'); var p2 = $"{P2}/{Path.GetFileName(p1).Replace("_1k.jpg", "_2k.jpg")}"; if (!File.Exists(p2)) continue;
            var a = (TextureImporter)AssetImporter.GetAtPath(p1); var b = (TextureImporter)AssetImporter.GetAtPath(p2); if (!a || !b) continue;
            if (b.textureType != a.textureType || b.sRGBTexture != a.sRGBTexture || b.maxTextureSize < 2048 || b.wrapMode != a.wrapMode)
            { b.textureType = a.textureType; b.sRGBTexture = a.sRGBTexture; b.wrapMode = a.wrapMode; b.maxTextureSize = 2048; b.mipmapEnabled = true; b.anisoLevel = Mathf.Max(a.anisoLevel, 8); b.textureCompression = TextureImporterCompression.CompressedHQ; b.SaveAndReimport(); }
            map[T(p1)] = T(p2);
        }
        int n = 0;
        foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Benghazi" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g)); if (!m) continue; bool ch = false;
            foreach (var prop in m.GetTexturePropertyNames()) { var t = m.GetTexture(prop); if (t && map.TryGetValue(t, out var t2)) { m.SetTexture(prop, t2); ch = true; } }
            if (ch) { EditorUtility.SetDirty(m); n++; Debug.Log($"[baked] {m.name}: scans to 2K"); }
        }
        return n;
    }

    public static void Run()
    {
        Import(); AssetDatabase.Refresh();
        Debug.Log($"[baked] {To2K()} materials moved to the 2K scans"); AssetDatabase.SaveAssets();
        var lit = Shader.Find("Universal Render Pipeline/Lit"); var stone = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Benghazi/Shaders/CityStone.shader");
        var used = new HashSet<Texture>(); int gen = 0, props = 0, stones = 0, scans = 0;

        // 1. what CityDetail drew in code
        foreach (var f in Directory.GetFiles(Mats, "*.mat"))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(f.Replace('\\', '/')); if (!m || m.shader != lit) continue;
            var b = m.GetTexture("_BaseMap"); if (!b) continue; var bp = AssetDatabase.GetAssetPath(b); if (!bp.StartsWith(Gen + "/")) continue;
            var name = Path.GetFileNameWithoutExtension(bp); var set = GenToBaked.TryGetValue(name, out var s) ? s : name; var d = Diff(set); if (!d) continue;
            m.SetTexture("_BaseMap", d); Maps(m, set, T($"{Baked}/{set}_nrm.png"), T($"{Baked}/{set}_mask.png"));
            if (set == "MetalRust") m.SetColor("_BaseColor", Color.white);
            used.Add(d); used.Add(m.GetTexture("_BumpMap")); used.Add(m.GetTexture("_MetallicGlossMap")); gen++;
            Debug.Log($"[baked] {m.name}: {name} {b.width}x{b.height} -> {set} {d.width}x{d.height}");
        }
        // 2. props by what they are made of; the colour kept: scaled by the old surface's mean over the new one's
        foreach (var (mn, set) in Props)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>($"{Mats}/{mn}.mat"); if (!m || m.shader != lit) { Debug.LogWarning("[baked] no Lit material " + mn); continue; }
            bool scan = !Diff(set); var d = scan ? T($"Assets/Benghazi/Textures/PolyHaven2k/{set}_diff_2k.jpg") ?? T($"Assets/Benghazi/Textures/PolyHaven/{set}_diff_1k.jpg") : Diff(set);
            var n = scan ? T($"Assets/Benghazi/Textures/PolyHaven2k/{set}_nor_gl_2k.jpg") ?? T($"Assets/Benghazi/Textures/PolyHaven/{set}_nor_gl_1k.jpg") : T($"{Baked}/{set}_nrm.png");
            var mask = T($"{Baked}/{set}_mask.png"); if (!d || !n || !mask) { Debug.LogError("[baked] missing set " + set); continue; }
            var was = m.GetTexture("_BaseMap"); if (was == d) continue;                  // already done
            float before = was ? Lum(Mean(was)) : 1, after = Lum(Mean(d)); var c = m.GetColor("_BaseColor"); var k = before / Mathf.Max(after, 0.05f);
            c = new Color(c.r * k, c.g * k, c.b * k, c.a);
            if (scan || set == "MetalRust") { var g = Lum(m.GetColor("_BaseColor")) * (was ? Lum(Mean(was)) : 1) / Mathf.Max(after, 0.05f); c = new Color(g, g, g, 1); }   // a surface with its own hue: only its lightness kept
            m.SetTexture("_BaseMap", d); m.SetColor("_BaseColor", c); Maps(m, set, n, mask); used.Add(d); used.Add(n); used.Add(mask); props++;
            Debug.Log($"[baked] {mn}: {(was ? was.name : "flat")} -> {set}, colour x{k:F2} = {c.r:F2} {c.g:F2} {c.b:F2}");
        }
        // 3. bare stone to the world-laid scan
        foreach (var (mn, scan, tile, bump, dirt) in Stones)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>($"{Mats}/{mn}.mat"); if (!m) { Debug.LogWarning("[baked] no material " + mn); continue; }
            var d = T($"Assets/Benghazi/Textures/PolyHaven2k/{scan}_diff_2k.jpg") ?? T($"Assets/Benghazi/Textures/PolyHaven/{scan}_diff_1k.jpg");
            var n = T($"Assets/Benghazi/Textures/PolyHaven2k/{scan}_nor_gl_2k.jpg") ?? T($"Assets/Benghazi/Textures/PolyHaven/{scan}_nor_gl_1k.jpg");
            var c = m.GetColor("_BaseColor"); var bt = m.GetTexture("_BaseMap"); if (bt && m.shader != stone) { var a = Mean(bt); c = new Color(c.r * a.r, c.g * a.g, c.b * a.b); }
            bool two = m.HasProperty("_Cull") && m.GetFloat("_Cull") == 0; float smooth = m.shader == stone ? m.GetFloat("_Smoothness") : Mathf.Min(m.GetFloat("_Smoothness"), 0.12f);
            m.shader = stone; m.shaderKeywords = new string[0];
            m.SetTexture("_BaseMap", d); m.SetTextureScale("_BaseMap", Vector2.one * tile); m.SetTextureOffset("_BaseMap", Vector2.zero); m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", bump);
            m.SetTexture("_MetallicGlossMap", T($"{Baked}/{scan}_mask.png")); m.SetTexture("_OcclusionMap", null); m.SetTexture("_DetailAlbedoMap", null); m.SetTexture("_DetailNormalMap", null);
            c.a = 1; m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0); m.SetFloat("_Parallax", dirt * 0.08f);
            m.SetFloat("_Cull", two ? 0 : 2); m.enableInstancing = true; EditorUtility.SetDirty(m); stones++;
            Debug.Log($"[baked] {mn} -> CityStone {scan}, colour {c.r:F2} {c.g:F2} {c.b:F2}");
        }
        // 4. the scans' occlusion and smoothness: on CityStone through its gloss map, on Lit through occlusion (and gloss, where it had none)
        foreach (var f in Directory.GetFiles(Mats, "*.mat"))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(f.Replace('\\', '/')); if (!m) continue;
            var b = m.GetTexture("_BaseMap"); if (!b) continue; var bp = AssetDatabase.GetAssetPath(b); if (!bp.Contains("/Textures/PolyHaven")) continue;
            var sn = Path.GetFileNameWithoutExtension(bp); sn = sn.Substring(0, sn.IndexOf("_diff_")); var mask = T($"{Baked}/{sn}_mask.png"); if (!mask) continue;
            if (m.shader == stone) { if (m.GetTexture("_MetallicGlossMap") != mask) { m.SetTexture("_MetallicGlossMap", mask); EditorUtility.SetDirty(m); scans++; } used.Add(mask); continue; }
            if (m.shader != lit) continue;
            bool ch = false;
            if (!m.GetTexture("_OcclusionMap")) { m.SetTexture("_OcclusionMap", mask); m.SetFloat("_OcclusionStrength", 1); m.EnableKeyword("_OCCLUSIONMAP"); ch = true; }
            if (!m.GetTexture("_MetallicGlossMap") && m.GetFloat("_Metallic") < 0.05f)
            {
                float a = Mean(mask).a, sm = Mathf.Clamp01(m.GetFloat("_Smoothness") / Mathf.Max(a, 0.05f));
                m.SetTexture("_MetallicGlossMap", mask); m.SetFloat("_Smoothness", sm); m.SetFloat("_SmoothnessTextureChannel", 0); m.EnableKeyword("_METALLICSPECGLOSSMAP"); ch = true;
            }
            if (ch) { EditorUtility.SetDirty(m); scans++; used.Add(mask); Debug.Log($"[baked] {m.name}: occlusion/smoothness from {sn}"); }
        }
        AssetDatabase.SaveAssets();
        // what the new maps take on the GPU (block-compressed, with mips)
        long bytes = 0; foreach (var t in used) if (t) bytes += (long)(t.width * t.height * (GraphicsFormatUtility.GetBlockSize(t.graphicsFormat) / (float)(GraphicsFormatUtility.GetBlockWidth(t.graphicsFormat) * GraphicsFormatUtility.GetBlockHeight(t.graphicsFormat))) * 4 / 3);
        Debug.Log($"[baked] done: {gen} drawn surfaces, {props} props, {stones} stones to CityStone, {scans} scanned materials; {used.Count} textures, {bytes / 1048576f:F0} MiB on the GPU");
    }
}
