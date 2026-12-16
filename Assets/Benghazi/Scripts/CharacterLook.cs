using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// EVERY CHARACTER'S SKIN, AT RUN TIME (owner, Dec 2026, the documentary-look brief: "one system for every character,
// now and to come - not the hero alone"). Whoever is in the stage - the hero, his squad, the BTR's troopers, every
// enemy, the man on the set-up screen - has his URP Lit (or Benghazi/HeroSkin) materials drawn with Benghazi/CharacterSkin:
// skin that lets light in, an oily second sheen, pores close up, a point of sky in a wet eye, a fuzz on cloth.
//   - one copy per material, not per man: the men who share a body share its skin (the SRP batcher keeps them in one batch)
//   - nothing else of the material changes: every texture, colour and keyword is the one it had (the skin shader is URP
//     Lit's own passes with its own fragment); of a renderer's MaterialPropertyBlock one value is added (_SkyVisibility,
//     how much sky the man sees) and nothing in it is taken away or changed
//   - only keyword sets Tools > Character look > Set up has seen are changed (a build keeps a shader's variants only
//     for what its materials use); anything else is left as it is and named once in the log
// "-oldlook" or "-nocharlook" on the command line leaves every character as it was (before/after in one build).
public class CharacterLook : MonoBehaviour
{
    public static bool Enabled = !System.Environment.CommandLine.Contains("-oldlook") && !System.Environment.CommandLine.Contains("-nocharlook") && !System.Environment.CommandLine.Contains("-lookbefore");
    public static int Converted => made.Count;
    public static bool Active => me;
    public static string Info = "";

    static CharacterLookSet set; static Shader skin, heroSkin; static Material template;
    static readonly Dictionary<Material, Material> made = new();
    static readonly Dictionary<Material, Material> passed = new();
    static readonly HashSet<string> sets = new();
    static readonly HashSet<string> named = new();
    static CharacterLook me;

    // the keywords URP Lit's materials choose (its shader_feature_local list): the rest are the pipeline's, compiled for all
    static readonly string[] MaterialKeywords = { "_NORMALMAP", "_PARALLAXMAP", "_RECEIVE_SHADOWS_OFF", "_DETAIL_MULX2", "_DETAIL_SCALED",
        "_SURFACE_TYPE_TRANSPARENT", "_ALPHATEST_ON", "_ALPHAPREMULTIPLY_ON", "_ALPHAMODULATE_ON", "_EMISSION", "_METALLICSPECGLOSSMAP",
        "_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A", "_OCCLUSIONMAP", "_SPECULARHIGHLIGHTS_OFF", "_ENVIRONMENTREFLECTIONS_OFF",
        "_SCREENSPACEREFLECTIONS_OFF", "_SPECULAR_SETUP" };
    public static string KeySet(Material m)
    {
        var on = new List<string>();
        foreach (var k in MaterialKeywords) if (m.IsKeywordEnabled(k)) on.Add(k);
        return on.Count == 0 ? "-" : string.Join(" ", on);
    }
    public static bool Convertible(Material m) => m && m.shader && (m.shader.name == "Universal Render Pipeline/Lit" || m.shader.name == "Benghazi/HeroSkin");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (me || !Enabled) return;
        set = Resources.Load<CharacterLookSet>("Look/CharacterLook");
        template = set ? set.template : null; skin = template ? template.shader : null;
        if (!skin || !skin.isSupported) { Debug.LogWarning("[charlook] no character skin (Resources/Look/CharacterLook: Tools > Character look > Set up) - characters drawn as before"); return; }
        sets.Clear(); if (set.keywordSets != null) foreach (var s in set.keywordSets) sets.Add(s);
        var go = new GameObject("CharacterLook") { hideFlags = HideFlags.HideInHierarchy }; DontDestroyOnLoad(go); me = go.AddComponent<CharacterLook>();
        RenderPipelineManager.beginCameraRendering += BeginCamera;
    }

    // ---------------------------------------------------------------- the light every character carries
    // (it was HeroLight's: three point lights on the hero alone, on a layer of his own - the squad and the enemy stood in
    // the street's light with their faces' shaded side at 0.08-0.1 on the screen). Now the skin shader lights every
    // character with two values set here each frame, at no cost per man:
    //   fill  from the lens's side, as strong as it takes for the face's shaded side to sit KeyToFill under its lit side:
    //         the sun's strength against the sky's light at a face (the ambient probe, four ways round), never more than
    //         half the sun, nothing where the sky alone already does it
    //   rim   the sky's light along the edges facing up and away (the shader takes it down in shade)
    public const float KeyToFill = 3.5f, RimShare = 0.35f, MinFill = 0.07f;
    static readonly int FillId = Shader.PropertyToID("_CharacterFill"), RimId = Shader.PropertyToID("_CharacterRim");
    static Vector4 fill, rim; public static string LightInfo = "";
    static readonly Vector3[] Round = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left, Vector3.up };
    static readonly Color[] RoundLight = new Color[5];
    static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
    void LateUpdate()
    {
        var sun = RenderSettings.sun;
        float key = sun && sun.isActiveAndEnabled ? sun.intensity * Lum(sun.color) : 0f;
        RenderSettings.ambientProbe.Evaluate(Round, RoundLight);
        float sky = 0; Color skyCol = Color.black;
        for (int i = 0; i < 4; i++) { sky += Lum(RoundLight[i]) * 0.25f; skyCol += RoundLight[i] * 0.25f; }
        // (the sky's light measured four ways round overstates what reaches a cheek under a brow and a cap: with it alone the
        // shaded cheek sat at 0.11 at noon, so the fill is never under MinFill of the sun)
        float want = key / (KeyToFill - 1f) - sky, f = Mathf.Clamp(Mathf.Max(want, key * MinFill), 0f, key * 0.5f);
        Color tone = sun ? Color.Lerp(sun.color, skyCol.maxColorComponent > 0 ? skyCol / skyCol.maxColorComponent : Color.white, 0.5f) : Color.white;
        fill = tone * f; fill.w = 0;
        Color up = RoundLight[4]; rim = up * RimShare; rim.w = 0;
        LightInfo = $"key {key:F2}, sky at a face {sky:F2}, fill {f:F2}, rim {Lum(up) * RimShare:F2}";
    }
    static void BeginCamera(ScriptableRenderContext ctx, Camera c)
    {
        bool stage = c == CharacterPreview.Cam || (c.targetTexture && c.targetTexture.name.StartsWith("Outfit"));
        Shader.SetGlobalVector(FillId, stage ? Vector4.zero : fill); Shader.SetGlobalVector(RimId, stage ? Vector4.zero : rim);
    }

    float next;
    void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + 0.5f;
        var pc = Player ? Player : (Player = FindFirstObjectByType<PlayerController>());
        if (pc) Apply(pc.gameObject);
        foreach (var m in SquadManager.Mates) if (m) Apply(m.gameObject);
        foreach (var m in SquadManager.Troopers) if (m) Apply(m.gameObject);
        foreach (var e in EnemyAI.All) if (e) Apply(e.gameObject);
        if (CharacterPreview.Man) Apply(CharacterPreview.Man);
        // the sky each man sees (not the set-up screen's man: his studio has no street over it)
        if (SkyShade)
        {
            if (pc) Sky(pc.gameObject);
            foreach (var m in SquadManager.Mates) if (m) Sky(m.gameObject);
            foreach (var m in SquadManager.Troopers) if (m) Sky(m.gameObject);
            foreach (var e in EnemyAI.All) if (e) Sky(e.gameObject);
        }
        Info = $"{made.Count} materials in the character skin, {named.Count} left as they were";
    }
    static PlayerController Player;
    static Texture2D MaskFor(Material from)
    {
        var st = set ? set : Resources.Load<CharacterLookSet>("Look/CharacterLook");
        if (!st || st.maskFor == null || !from || !from.HasProperty("_BaseMap")) return null; var t = from.GetTexture("_BaseMap"); if (!t) return null;
        for (int i = 0; i < st.maskFor.Length && i < st.masks.Length; i++) if (st.maskFor[i] == t) return st.masks[i];
        return null;
    }

    // ---------------------------------------------------------------- the sky each man sees
    // (owner, Dec 2026, the documentary-look brief: "light probes" - left for later at first, as a group of baked probes
    // holds one time of day's light and the stage has five). Instead, every half second, a fan of 19 rays up from just over
    // each man's head (cosine-weighted: three rings at 15, 40 and 70 degrees and the zenith, 40 m): the share that reaches
    // the sky. In an alley or under an arcade his sky light, its reflection, the fill and the rim go down with it, at any
    // time of day, with nothing baked; the sun's light is left to its shadow. Eased half way to the new value each time,
    // so a man walking under a balcony darkens over a second, not at once. "-noskyshade" leaves it at 1 (before/after).
    public static bool SkyShade = !System.Environment.CommandLine.Contains("-noskyshade");
    public const float SkyFloor = 0.35f;            // a man under a roof still has the street's bounced light
    static readonly int SkyId = Shader.PropertyToID("_SkyVisibility");
    static readonly Dictionary<GameObject, float> seen = new();
    static MaterialPropertyBlock block;
    static Vector3[] fan; static float[] fanW; static float fanSum;
    /// <summary>How much of the sky this man sees now, 0-1, as last measured (1 if not measured).</summary>
    public static float SkySeen(GameObject who) => who && seen.TryGetValue(who, out var v) ? v : 1f;
    static void Sky(GameObject who)
    {
        if (fan == null)
        {
            var d = new List<Vector3>(); var w = new List<float>();
            foreach (var el in new[] { 15f, 40f, 70f }) for (int k = 0; k < 6; k++) { float az = (k + (el == 40f ? 0.5f : 0f)) * 60f * Mathf.Deg2Rad, e = el * Mathf.Deg2Rad; d.Add(new Vector3(Mathf.Sin(az) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(az) * Mathf.Cos(e))); w.Add(Mathf.Sin(e)); }
            d.Add(Vector3.up); w.Add(1f); fan = d.ToArray(); fanW = w.ToArray(); fanSum = 0; foreach (var x in fanW) fanSum += x;
        }
        var from = who.transform.position + Vector3.up * 2.05f; float open = 0;
        for (int i = 0; i < fan.Length; i++) if (!Physics.Raycast(from, fan[i], 40f, ~(1 << 2), QueryTriggerInteraction.Ignore)) open += fanW[i];
        float v = Mathf.Lerp(SkyFloor, 1f, open / fanSum);
        float now = seen.TryGetValue(who, out var was) ? Mathf.Lerp(was, v, 0.5f) : v; seen[who] = now;
        block ??= new MaterialPropertyBlock();
        foreach (var r in who.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            bool any = false; foreach (var m in r.sharedMaterials) if (m && m.shader == skin) { any = true; break; }
            if (!any) continue;
            r.GetPropertyBlock(block); block.SetFloat(SkyId, now); r.SetPropertyBlock(block);
        }
    }

    /// <summary>Draws one character's skin, hair and clothes with the character skin. Safe to call every frame: what
    /// is done already costs a look at its materials.</summary>
    public static int Apply(GameObject who)
    {
        if (!who || !skin) return 0; int n = 0;
        foreach (var r in who.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var ms = r.sharedMaterials; bool changed = false;
            for (int i = 0; i < ms.Length; i++) { var s = Skin(ms[i], r); if (s != ms[i]) { ms[i] = s; changed = true; n++; } }
            if (changed) r.sharedMaterials = ms;
        }
        return n;
    }

    static Material Skin(Material m, SkinnedMeshRenderer r)
    {
        if (!m || m.shader == skin) return m;
        if (made.TryGetValue(m, out var s)) return s;
        if (passed.ContainsKey(m)) return m;
        if (!Convertible(m)) { passed[m] = m; return m; }
        string key = KeySet(m);
        if (!sets.Contains(key)) { passed[m] = m; if (named.Add(m.name)) Debug.Log($"[charlook] '{m.name}' left as it was: its keywords ({key}) are not in the set-up (Tools > Character look > Set up)"); return m; }
        bool hero = m.shader.name == "Benghazi/HeroSkin";
        int queue = m.renderQueue;
        s = new Material(m) { name = m.name + " (skin)" }; s.shader = skin; s.renderQueue = queue;
        Settle(s, m, r.sharedMesh, r.transform.lossyScale.x, hero, template);
        made[m] = s;
        return s;
    }

    /// <summary>The skin's own values on a material that has just been given the skin shader (shared with the editor's set-up).</summary>
    public static void Settle(Material s, Material from, Mesh mesh, float scale, bool head, Material tmpl)
    {
        foreach (var p in new[] { "_SubsurfaceColor" }) if (tmpl) s.SetColor(p, tmpl.GetColor(p));
        foreach (var p in new[] { "_SubsurfaceStrength", "_SubsurfaceRadius", "_TransmissionStrength", "_SkinRoughnessMin", "_SkinRoughnessMax",
                                  "_SecondLobeWeight", "_SecondLobeRoughness", "_MicroNormalStrength", "_MicroNormalFadeStart", "_MicroNormalFadeEnd",
                                  "_CavityStrength", "_CatchlightStrength", "_CatchlightSmoothness", "_HairShift", "_ClothFuzz" })
            if (tmpl) s.SetFloat(p, tmpl.GetFloat(p));
        if (tmpl) s.SetTexture("_MicroNormalMap", tmpl.GetTexture("_MicroNormalMap"));
        // a head with its own fine relief (the hero's scan has one): the pores at half, over it
        if (from.HasProperty("_DetailNormalMap") && from.GetTexture("_DetailNormalMap") && from.IsKeywordEnabled("_DETAIL_MULX2")) s.SetFloat("_MicroNormalStrength", s.GetFloat("_MicroNormalStrength") * 0.5f);
        s.SetFloat("_SkinMaskMode", 0);
        // a texture with a mask of its own (Tools > Character look > Set up): skin is where the mask says, not every texel of
        // a skin colour (Dec 2026: the shemagh's red and white checks passed the colour test - lit as skin, measured as a cheek)
        var mask = MaskFor(from);
        if (mask) { s.SetFloat("_SkinMaskMode", 2); s.SetTexture("_SkinMaskMap", mask); }
        // (the hero's body dressed before this shader was on him: its own mask, or his tone - Bazaza's - tints the whole uniform)
        else if (from.HasProperty("_BaseMap") && HeroOutfit.SkinMaskOf(from.GetTexture("_BaseMap")) is { } hm) { s.SetFloat("_SkinMaskMode", 2); s.SetTexture("_SkinMaskMap", hm); s.SetFloat("_ThroatMask", 1); }
        // pores 14 mm a tile, whatever the mesh's texture density: from how much of the texture a square metre of it takes
        float tiles = 48f;
        if (mesh) { float metric = mesh.GetUVDistributionMetric(0); if (metric > 0 && !float.IsInfinity(metric)) tiles = Mathf.Clamp(Mathf.Sqrt(metric) * Mathf.Max(0.01f, scale) / 0.014f, 4f, 400f); }
        s.SetFloat("_MicroNormalTiling", tiles);
        // a point of sky only where the material says how wet each texel is (its smoothness from a texture): with one
        // smoothness over all of it every texel would be an eye
        bool perTexel = from.IsKeywordEnabled("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A") || from.IsKeywordEnabled("_METALLICSPECGLOSSMAP");
        if (!perTexel) s.SetFloat("_CatchlightStrength", 0f);
        // a sheen along the hair: on the head's own texture (the hero's), where dark is hair and beard; a body's texture
        // has a black vest in it as dark as any hair
        s.SetFloat("_HairSheen", head ? 0.35f : 0f);
        // cloth fuzz: on a body; on the head's own texture there is no cloth
        if (head) s.SetFloat("_ClothFuzz", 0f);
    }
}
