using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// THE CHARACTER LOOK, SET UP IN ONE STEP (owner, Dec 2026, the documentary-look brief). For a new character there is
// nothing to do but this: Tools > Character look > Set up (it also runs before every build). It
//   1. imports the pores (Materials/Templates/SkinPores_Normal.png) as a normal map
//   2. makes the template of the character skin (Materials/Templates/CharacterSkin_Template.mat): every value of the
//      skin in one place - the scatter's colour and reach, the second sheen, the pores, the catchlight, the cloth fuzz
//   3. finds every character material (Characters/, Resources/EnemyBodies/, and what any prefab's skinned mesh wears) and
//      keeps one material of the skin per keyword set among them (Materials/Templates/Variants), so the build has the
//      skin shader's variant for each; CharacterLook (run time) draws them all with the skin
//   4. writes the one look (LookStandard) into the pipeline's assets: the occlusion, the shadows' biases and splits
//   5. audits every material's albedo and smoothness against a photograph's range (Tools > Character look > PBR audit)
// A character the game spawns (hero, squad, troopers, enemies, the set-up screen's copy) needs nothing more; one placed
// by hand in a scene: CharacterLook.Apply(itsGameObject) when it is made.
public class CharacterLookSetup : IPreprocessBuildWithReport
{
    const string Templates = "Assets/Benghazi/Materials/Templates", Variants = Templates + "/Variants";
    const string TemplatePath = Templates + "/CharacterSkin_Template.mat", PoresPath = Templates + "/SkinPores_Normal.png";
    const string SetPath = "Assets/Benghazi/Resources/Look/CharacterLook.asset";
    static readonly string[] CharacterFolders = { "Assets/Benghazi/Characters", "Assets/Benghazi/Resources/EnemyBodies" };
    // what the game makes at run time from URP Lit (Rp.Lit: no keyword) and the common sets of a body
    static readonly string[] AlwaysSets = { "-", "_NORMALMAP", "_NORMALMAP _METALLICSPECGLOSSMAP", "_NORMALMAP _OCCLUSIONMAP" };

    public int callbackOrder => 0;
    public void OnPreprocessBuild(BuildReport report) { Template(); KeywordSets(); SaveOwn(); }
    // only what this set-up made or changed is written: a project-wide save also wrote back every material Unity had
    // tidied on load (dropped keywords of 60-odd facade materials nobody had asked to change)
    static void SaveOwn()
    {
        foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { Templates })) AssetDatabase.SaveAssetIfDirty(new GUID(g));
        foreach (var p in new[] { SetPath, "Assets/Settings/URP_PC.asset", "Assets/Settings/URP_Renderer.asset" }) AssetDatabase.SaveAssetIfDirty(AssetDatabase.GUIDFromAssetPath(p));
        foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { MaskDir })) AssetDatabase.SaveAssetIfDirty(new GUID(g));
    }

    [MenuItem("Tools/Character look/Set up (all characters)")]
    public static void All()
    {
        Pores(); Template(); KeywordSets(); SkinMasks(); Pipeline(); Audit(false);
        SaveOwn();
        Debug.Log("[charlook] set up");
    }

    static void Pores()
    {
        var imp = AssetImporter.GetAtPath(PoresPath) as TextureImporter;
        if (!imp) { Debug.LogError("[charlook] no pores texture at " + PoresPath); return; }
        if (imp.textureType != TextureImporterType.NormalMap || imp.wrapMode != TextureWrapMode.Repeat || imp.maxTextureSize != 512 || imp.anisoLevel != 4)
        { imp.textureType = TextureImporterType.NormalMap; imp.wrapMode = TextureWrapMode.Repeat; imp.maxTextureSize = 512; imp.mipmapEnabled = true; imp.anisoLevel = 4; imp.SaveAndReimport(); }
    }

    public static Material Template()
    {
        var shader = Shader.Find("Benghazi/CharacterSkin");
        if (!shader) { Debug.LogError("[charlook] Benghazi/CharacterSkin not found (Shaders/CharacterSkin.shader)"); return null; }
        Directory.CreateDirectory(Templates); Directory.CreateDirectory(Path.GetDirectoryName(SetPath));
        var t = AssetDatabase.LoadAssetAtPath<Material>(TemplatePath);
        if (!t) { t = new Material(shader) { name = "CharacterSkin_Template" }; AssetDatabase.CreateAsset(t, TemplatePath); }
        if (t.shader != shader) t.shader = shader;
        // the skin's values (pre-integrated scatter, two sheens, pores) - the shader's own defaults, written out so the
        // template is where they are changed for every character at once
        t.SetColor("_SubsurfaceColor", new Color(0.82f, 0.44f, 0.32f));      // (0.86 0.36 0.24 first: a face at sunset went brick red)
        t.SetFloat("_SubsurfaceStrength", 0.26f); t.SetFloat("_SubsurfaceRadius", 0.48f); t.SetFloat("_TransmissionStrength", 0.18f);
        t.SetFloat("_SkinRoughnessMin", 0.50f); t.SetFloat("_SkinRoughnessMax", 0.62f);
        t.SetFloat("_SecondLobeWeight", 0.06f); t.SetFloat("_SecondLobeRoughness", 0.22f);
        t.SetTexture("_MicroNormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>(PoresPath));
        t.SetFloat("_MicroNormalStrength", 0.55f); t.SetFloat("_MicroNormalFadeStart", 1.2f); t.SetFloat("_MicroNormalFadeEnd", 4.5f);
        t.SetFloat("_CavityStrength", 0.35f); t.SetFloat("_CatchlightStrength", 1.4f); t.SetFloat("_CatchlightSmoothness", 0.78f);
        t.SetFloat("_HairShift", 0.12f); t.SetFloat("_ClothFuzz", 0.18f);
        EditorUtility.SetDirty(t);
        return t;
    }

    /// <summary>Every material a character wears (that the skin can take), from the character folders and every prefab's skinned meshes.</summary>
    public static List<Material> CharacterMaterials()
    {
        var found = new HashSet<Material>();
        foreach (var g in AssetDatabase.FindAssets("t:Material", CharacterFolders))
        { var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g)); if (CharacterLook.Convertible(m)) found.Add(m); Untouched(m); }
        foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Benghazi", "Assets/Resources" }))
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)); if (!go) continue;
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) foreach (var m in r.sharedMaterials) if (CharacterLook.Convertible(m)) found.Add(m);
        }
        return found.OrderBy(m => m.name).ToList();
    }

    static void KeywordSets()
    {
        var t = AssetDatabase.LoadAssetAtPath<Material>(TemplatePath) ?? Template(); if (!t) return;
        var mats = CharacterMaterials();
        var sets = new SortedSet<string>(AlwaysSets);
        foreach (var m in mats) sets.Add(CharacterLook.KeySet(m));
        Directory.CreateDirectory(Variants);
        var keep = new List<Material>();
        foreach (var k in sets)
        {
            string path = $"{Variants}/Skin_{(k == "-" ? "plain" : k.Replace(" ", "+").Trim('_'))}.mat";
            var v = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!v) { v = new Material(t); AssetDatabase.CreateAsset(v, path); }
            v.CopyPropertiesFromMaterial(t); v.shaderKeywords = k == "-" ? new string[0] : k.Split(' ');
            if (k.Contains("_SURFACE_TYPE_TRANSPARENT")) { v.SetFloat("_Surface", 1); v.renderQueue = 3000; }
            if (k.Contains("_ALPHATEST_ON")) { v.SetFloat("_AlphaClip", 1); v.renderQueue = 2450; }
            EditorUtility.SetDirty(v); keep.Add(v);
        }
        foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { Variants }))
        { var p = AssetDatabase.GUIDToAssetPath(g); if (!keep.Any(v => AssetDatabase.GetAssetPath(v) == p)) AssetDatabase.DeleteAsset(p); }
        var set = AssetDatabase.LoadAssetAtPath<CharacterLookSet>(SetPath);
        if (!set) { set = ScriptableObject.CreateInstance<CharacterLookSet>(); AssetDatabase.CreateAsset(set, SetPath); }
        set.template = t; set.keywordSets = sets.ToArray(); set.variants = keep.ToArray();
        EditorUtility.SetDirty(set);
        Debug.Log($"[charlook] {mats.Count} character materials, {sets.Count} keyword sets: " + string.Join(" | ", sets) + "\n" + string.Join(", ", mats.Select(m => m.name)));
    }

    // ---------------------------------------------------------------- what is skin, texture by texture
    // (owner, Dec 2026: "the shemagh is taken for skin"). The skin shader tells skin by colour; the red and white checks of a
    // shemagh pass that test texel by texel. A character's texture (Meshy's: an atlas cut in small islands) has its skin as
    // solid patches of skin colour, a shemagh's checks as a speckle of it among white and black: skin is where the colour
    // test holds over a whole 11-texel neighbourhood (its mean 0.55-0.85 and up), grown back 2 texels to the patch's edge
    // and never past the colour test itself. One mask per texture with any skin (Resources/Look/SkinMasks, 1024, red), the
    // texture and its mask kept in the set; CharacterLook gives a material the mask of its texture. The hero is left as he
    // is (his own head's colour test is right, and his uniform has no skin-coloured cloth).
    const string MaskDir = "Assets/Benghazi/Resources/Look/SkinMasks";
    static void SkinMasks()
    {
        Directory.CreateDirectory(MaskDir);
        var forT = new List<Texture>(); var masks = new List<Texture2D>(); var made = new List<string>();
        foreach (var m in CharacterMaterials())
        {
            if (m.shader.name == "Benghazi/HeroSkin" || m.name.StartsWith("PlayerBody")) continue;
            var tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null; if (!tex || forT.Contains(tex)) continue;
            int S = Mathf.Min(1024, Mathf.Max(tex.width, tex.height));
            var rt = RenderTexture.GetTemporary(S, S, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); Graphics.Blit(tex, rt);
            var was = RenderTexture.active; RenderTexture.active = rt; var rd = new Texture2D(S, S, TextureFormat.RGBA32, false); rd.ReadPixels(new Rect(0, 0, S, S), 0, 0); rd.Apply(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
            var px = rd.GetPixels(); Object.DestroyImmediate(rd);
            var h = new float[S * S]; int any = 0;
            for (int i = 0; i < px.Length; i++) { h[i] = SkinTest(px[i]); if (h[i] > 0.5f) any++; }
            if (any < S * S / 500) continue;          // (under 0.2 %: no skin to speak of)
            var mean = Box(h, S, 5);
            var core = new float[S * S]; for (int i = 0; i < core.Length; i++) core[i] = Mathf.Clamp01((mean[i] - 0.55f) / 0.30f);
            var grown = MaxFilter(core, S, 2);
            var outp = new Color32[S * S]; int on = 0;
            for (int i = 0; i < outp.Length; i++) { float v = grown[i] * Mathf.Clamp01(h[i] * 2f); byte b = (byte)Mathf.RoundToInt(v * 255f); outp[i] = new Color32(b, b, b, 255); if (v > 0.5f) on++; }
            var o = new Texture2D(S, S, TextureFormat.RGBA32, false); o.SetPixels32(outp); o.Apply();
            string path = $"{MaskDir}/{San(m.name)}_skin.png"; File.WriteAllBytes(path, o.EncodeToPNG()); Object.DestroyImmediate(o);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti) { ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.None; ti.maxTextureSize = 1024; ti.mipmapEnabled = true; ti.textureCompression = TextureImporterCompression.Compressed; ti.SaveAndReimport(); }
            forT.Add(tex); masks.Add(AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            made.Add($"{m.name} ({100f * any / (S * S):F1} % skin colour, {100f * on / (S * S):F1} % skin)");
        }
        var set = AssetDatabase.LoadAssetAtPath<CharacterLookSet>(SetPath); if (!set) return;
        set.maskFor = forT.ToArray(); set.masks = masks.ToArray(); EditorUtility.SetDirty(set);
        Debug.Log($"[charlook] skin masks: {made.Count}: " + string.Join(", ", made));
    }
    static string San(string n) { foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_'); return n.Replace(' ', '_'); }
    // the shader's own colour test (CharacterSkinMask), on a texel
    static float SkinTest(Color c)
    {
        float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
        float sat = (mx - mn) / Mathf.Max(mx, 0.001f), hue = (c.g - c.b) / Mathf.Max(mx - mn, 0.001f);
        float S(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        return S(0f, 0.015f, c.r - Mathf.Max(c.g, c.b)) * S(-0.08f, 0.06f, hue) * (1 - S(0.56f, 0.68f, hue)) * S(0.14f, 0.24f, sat) * (1 - S(0.9f, 0.97f, sat)) * S(0.025f, 0.07f, mx);
    }
    static float[] Box(float[] a, int S, int r)
    {
        var t = new float[a.Length]; var o = new float[a.Length];
        for (int y = 0; y < S; y++) { float acc = 0; int n = 0; for (int x = -r; x < S + r; x++) { if (x + r < S && x + r >= 0) { acc += a[y * S + x + r]; n++; } if (x - r - 1 >= 0) { acc -= a[y * S + x - r - 1]; n--; } if (x >= 0 && x < S) t[y * S + x] = acc / Mathf.Max(1, n); } }
        for (int x = 0; x < S; x++) { float acc = 0; int n = 0; for (int y = -r; y < S + r; y++) { if (y + r < S && y + r >= 0) { acc += t[(y + r) * S + x]; n++; } if (y - r - 1 >= 0) { acc -= t[(y - r - 1) * S + x]; n--; } if (y >= 0 && y < S) o[y * S + x] = acc / Mathf.Max(1, n); } }
        return o;
    }
    static float[] MaxFilter(float[] a, int S, int r)
    {
        var t = new float[a.Length]; var o = new float[a.Length];
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) { float m = 0; for (int k = Mathf.Max(0, x - r); k <= Mathf.Min(S - 1, x + r); k++) m = Mathf.Max(m, a[y * S + k]); t[y * S + x] = m; }
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) { float m = 0; for (int k = Mathf.Max(0, y - r); k <= Mathf.Min(S - 1, y + r); k++) m = Mathf.Max(m, t[k * S + x]); o[y * S + x] = m; }
        return o;
    }

    // ---------------------------------------------------------------- the one look, into the pipeline's assets
    static void Pipeline()
    {
        foreach (var path in new[] { "Assets/Settings/URP_PC.asset" })
        {
            var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path); if (!rp) { Debug.LogError("[charlook] no " + path); continue; }
            rp.cascade4Split = LookStandard.CascadeSplits; rp.shadowDepthBias = LookStandard.ShadowDepthBias; rp.shadowNormalBias = LookStandard.ShadowNormalBias;
            EditorUtility.SetDirty(rp);
            Debug.Log($"[charlook] {path}: splits {rp.cascade4Split}, bias {rp.shadowDepthBias}/{rp.shadowNormalBias}");
        }
        var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/URP_Renderer.asset");
        var ssao = data ? data.rendererFeatures.FirstOrDefault(f => f && f.GetType().Name == "ScreenSpaceAmbientOcclusion") : null;
        if (!ssao) { Debug.LogError("[charlook] no SSAO on URP_Renderer"); return; }
        var so = new SerializedObject(ssao);
        void Flt(string n, float v) { var p = so.FindProperty("m_Settings." + n); if (p == null) Debug.LogError("[charlook] SSAO has no " + n); else p.floatValue = v; }
        void Int(string n, int v) { var p = so.FindProperty("m_Settings." + n); if (p == null) Debug.LogError("[charlook] SSAO has no " + n); else p.intValue = v; }
        Flt("Radius", LookStandard.SsaoRadius); Flt("Intensity", LookStandard.SsaoIntensity); Flt("DirectLightingStrength", LookStandard.SsaoDirect); Flt("Falloff", LookStandard.SsaoFalloff);
        Int("Samples", 0); Int("BlurQuality", 0);       // High, bilateral: no grain on the white steps
        so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(ssao); EditorUtility.SetDirty(data);
        Debug.Log($"[charlook] SSAO radius {LookStandard.SsaoRadius}, intensity {LookStandard.SsaoIntensity}, direct {LookStandard.SsaoDirect}");
    }

    // ---------------------------------------------------------------- PBR audit
    // a photograph's range: nothing whiter than fresh snow (sRGB 0.82 albedo is already whitewash) nor blacker than
    // charcoal (0.035 - a "black" uniform is 0.05-0.1), no colour as strong as poster paint, and not every surface at
    // URP's default smoothness of 0.5 (concrete, cloth, leather and rubber are all far duller)
    [MenuItem("Tools/Character look/PBR audit")]
    public static void AuditMenu() => Audit(true);
    public static void Audit(bool fix)
    {
        var lines = new List<string>(); int bad = 0, seen = 0, fixedN = 0;
        foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Benghazi" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(g); if (path.StartsWith(Templates)) continue;     // the skin's own template and variant holders: white on purpose
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m || !m.shader || !(m.shader.name.StartsWith("Universal Render Pipeline/Lit") || m.shader.name.StartsWith("Benghazi/CharacterSkin") || m.shader.name == "Benghazi/HeroSkin")) continue;
            seen++;
            Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
            var tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") as Texture2D : null;
            Color mean = c; float sat = 0, lo = 0, hi = 0;
            if (tex) { var st = Stats(tex); mean = st.mean * c; sat = st.sat; lo = st.lo * Lum(c); hi = st.hi * Lum(c); }
            else { float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b)); sat = mx > 0 ? (mx - mn) / mx : 0; lo = hi = Lum(c); }
            float L = Lum(mean); var why = new List<string>();
            if (L > 0.82f) why.Add($"albedo {L:F2} > 0.82");
            if (L < 0.035f) why.Add($"albedo {L:F2} < 0.035");
            if (sat > 0.8f && L > 0.15f) why.Add($"saturation {sat:F2}");
            bool texSmooth = m.IsKeywordEnabled("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A") || m.IsKeywordEnabled("_METALLICSPECGLOSSMAP");
            float sm = m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 0;
            string n = (m.name + " " + path).ToLowerInvariant();
            bool dull = new[] { "concrete", "cloth", "leather", "rubber", "tyre", "tire", "plaster", "brick", "asphalt", "sand", "fabric", "canvas", "burlap", "uniform", "wall", "stone" }.Any(n.Contains);
            if (!texSmooth && dull && Mathf.Abs(sm - 0.5f) < 0.001f) { why.Add("smoothness 0.5 on a dull surface"); if (fix) { m.SetFloat("_Smoothness", n.Contains("leather") ? 0.32f : n.Contains("rubber") || n.Contains("tyre") || n.Contains("tire") ? 0.22f : 0.12f); EditorUtility.SetDirty(m); fixedN++; } }
            if (!(fix && EditorUtility.IsDirty(m) && why.Contains("smoothness 0.5 on a dull surface"))) Untouched(m);
            if (why.Count > 0) { bad++; lines.Add($"{path}: {string.Join(", ", why)} (texture {(tex ? tex.name : "-")}, colour {c})"); }
        }
        var report = $"PBR audit {System.DateTime.Now:yyyy-MM-dd HH:mm}: {seen} materials, {bad} outside the range{(fix ? $", {fixedN} smoothness fixed" : "")}\n" + string.Join("\n", lines);
        var outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../pbr_audit.txt"));
        File.WriteAllText(outPath, report);
        Debug.Log($"[pbr] {seen} materials, {bad} outside the range - {outPath}");
    }
    // Unity tidies a material's keywords when it is loaded (a facade with both _DETAIL_MULX2 and _DETAIL_SCALED loses one) and
    // marks it changed, and the editor writes every changed asset when it quits: 60-odd materials nobody asked to change
    // were rewritten. What this set-up only reads is marked unchanged again.
    static void Untouched(Object o) { if (o && !AssetDatabase.GetAssetPath(o).StartsWith(Templates)) EditorUtility.ClearDirty(o); }
    static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
    // the texture's mean colour (linear), its mean saturation and its 5th / 95th luminance centiles, from a small copy
    static (Color mean, float sat, float lo, float hi) Stats(Texture2D t)
    {
        var rt = RenderTexture.GetTemporary(64, 64, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        Graphics.Blit(t, rt); var was = RenderTexture.active; RenderTexture.active = rt;
        var c = new Texture2D(64, 64, TextureFormat.RGBA32, false, true); c.ReadPixels(new Rect(0, 0, 64, 64), 0, 0); c.Apply(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
        var px = c.GetPixels(); Object.DestroyImmediate(c);
        Color sum = Color.black; float s = 0; var ls = new List<float>(px.Length);
        foreach (var p in px)
        {
            // the blit is linear in, linear out for an sRGB texture: these are the albedo's own linear values
            sum += p; float mx = Mathf.Max(p.r, Mathf.Max(p.g, p.b)), mn = Mathf.Min(p.r, Mathf.Min(p.g, p.b)); s += mx > 0.02f ? (mx - mn) / mx : 0; ls.Add(Lum(p));
        }
        ls.Sort();
        return (sum / px.Length, s / px.Length, ls[(int)(ls.Count * 0.05f)], ls[(int)(ls.Count * 0.95f)]);
    }

    // ---------------------------------------------------------------- a character placed by hand
    [MenuItem("Tools/Character look/Apply to selection (keep in the scene or prefab)")]
    static void ApplyToSelection()
    {
        var t = AssetDatabase.LoadAssetAtPath<Material>(TemplatePath) ?? Template(); if (!t) return; int n = 0;
        foreach (var go in Selection.gameObjects)
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var ms = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < ms.Length; i++)
                {
                    var m = ms[i]; if (!CharacterLook.Convertible(m)) continue;
                    string src = AssetDatabase.GetAssetPath(m); if (string.IsNullOrEmpty(src)) continue;
                    string dst = Path.Combine(Path.GetDirectoryName(src), Path.GetFileNameWithoutExtension(src) + "_Skin.mat").Replace('\\', '/');
                    var s = AssetDatabase.LoadAssetAtPath<Material>(dst);
                    if (!s) { s = new Material(m) { name = m.name + "_Skin" }; s.shader = t.shader; AssetDatabase.CreateAsset(s, dst); }
                    CharacterLook.Settle(s, m, r.sharedMesh, r.transform.lossyScale.x, m.shader.name == "Benghazi/HeroSkin", t);
                    EditorUtility.SetDirty(s); ms[i] = s; changed = true; n++;
                }
                if (changed) { Undo.RecordObject(r, "Character look"); r.sharedMaterials = ms; }
            }
        AssetDatabase.SaveAssets(); KeywordSets(); SaveOwn();
        Debug.Log($"[charlook] {n} materials of the selection in the character skin");
    }
}
