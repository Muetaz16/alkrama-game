using System.Collections.Generic;
using UnityEngine;

// WHOSE FACE IS ON THE BODY (owner, 10 Dec 2026, the AAA heroes-and-legends brief). Every hero and every comrade wears the one
// body (PlayerBodyHero: its rig, weights, uniforms, kit, shoulder and clips); a man is told from another by his head - a
// head of his own fitted on that body (Editor/HeroHeads.cs: Resources/Heads/head_<key>), on the body's own bones - and by
// his skin: the forearms and fingers out of the gloves take his face's tone (CharacterSkin _SkinToneShift, through the
// renderer's MaterialPropertyBlock - the six outfit sheets are shared, nothing is copied per man).
//   Wear(man, key): the body's own head folded away (its blend shape HeadOff) and his put on; Wear(man, null) gives him
//   the main hero's (HeadFor; the body's own old face is retired). Heads are loaded the first time a man wears them (Resources), never all at once.
public static class CharacterHeads
{
    [System.Serializable] public class Entry { public string key; public int tris; public bool faceLost; public float scale, deltaE, deltaEBefore; public float[] tone, skinLab, neckTone; }
    [System.Serializable] class Manifest { public Entry[] heads; }
    [System.Serializable] public class Person { public string key, nameAr, nameEn, source; }
    [System.Serializable] class People { public Person[] heroes, legends; }

    static Dictionary<string, Entry> entries; static People people;
    static readonly Dictionary<string, (Mesh mesh, Material mat)> loaded = new();
    static readonly int ToneId = Shader.PropertyToID("_SkinToneShift"), NeckToneId = Shader.PropertyToID("_NeckToneShift");
    static MaterialPropertyBlock block;          // (the tones are ratios of linear light: SetVector - SetColor would bend them as colours, 1.38 into 2.04, in linear space)
    // (owner, 16 Dec 2026: the body's own face is an OLD soldier and never shown again - the main hero takes its place. A man
    //  with no head of his own, or one not built, wears the main hero's; the old head's triangles are off the body's mesh,
    //  Editor/OldHeadRetired.cs. ProbeBare: HeroesProbe's measure of what the heads cost, alone.)
    public const string RealSoldier = "hero_0_main";
    public static bool ProbeBare;
    public static string HeadFor(string key) => Has(key) || !Has(RealSoldier) ? key : RealSoldier;
    public static string Info = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { entries = null; people = null; loaded.Clear(); Info = ""; }

    static void Load()
    {
        if (entries != null) return;
        entries = new Dictionary<string, Entry>();
        var t = Resources.Load<TextAsset>("Data/heads");
        if (t) { var m = JsonUtility.FromJson<Manifest>(t.text); if (m?.heads != null) foreach (var e in m.heads) if (e != null && !string.IsNullOrEmpty(e.key)) entries[e.key] = e; }
        var p = Resources.Load<TextAsset>("Data/legends_manifest");
        people = p ? JsonUtility.FromJson<People>(p.text) : null;
        people ??= new People();
        people.heroes ??= new Person[0]; people.legends ??= new Person[0];
    }
    /// <summary>The four playable heroes and the seven legends, by the names of their source files.</summary>
    public static Person[] Heroes { get { Load(); return people.heroes; } }
    public static Person[] Legends { get { Load(); return people.legends; } }
    public static bool Has(string key) { if (string.IsNullOrEmpty(key)) return false; Load(); return entries.TryGetValue(key, out var e) && !e.faceLost; }
    /// <summary>A head built but with no face left (11 Dec 2026, legend_02: the curls of his bust take every triangle of the
    /// budget): not worn - the man keeps his name and the body's own face until his bust is made again.</summary>
    public static bool FaceLost(string key) { if (string.IsNullOrEmpty(key)) return false; Load(); return entries.TryGetValue(key, out var e) && e.faceLost; }
    public static Entry Get(string key) { Load(); return key != null && entries.TryGetValue(key, out var e) ? e : null; }
    /// <summary>His face's skin lightness, L* (heads.json, as HeroHeads measured it); 56 when not known.</summary>
    public static float SkinL(string key) { var e = Get(key); return e?.skinLab != null && e.skinLab.Length == 3 ? e.skinLab[0] : 56f; }
    /// <summary>His throat's own shift over the tone (owner, 12 Dec 2026, "fix the seam": the body's throat in the V matched to
    /// the head's neck over it in the render - HeroHeads.NeckTones; the skin mask's green, CharacterSkin).</summary>
    public static Color NeckTone(string key) { var e = Get(key); return e?.neckTone != null && e.neckTone.Length == 3 ? new Color(e.neckTone[0], e.neckTone[1], e.neckTone[2], 1) : Color.white; }
    public static Color Tone(string key) { var e = Get(key); return e?.tone != null && e.tone.Length == 3 ? new Color(e.tone[0], e.tone[1], e.tone[2], 1) : Color.white; }

    static readonly Dictionary<string, Texture2D> portraits = new();
    /// <summary>His portrait (Resources/Portraits/<key>: the bust lit as a studio would, 512).</summary>
    public static Texture2D Portrait(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        if (!portraits.TryGetValue(key, out var t)) portraits[key] = t = Resources.Load<Texture2D>("Portraits/" + key);
        return t;
    }

    static bool Fetch(string key, out Mesh mesh, out Material mat)
    {
        mesh = null; mat = null; if (!Has(key)) return false;
        if (!loaded.TryGetValue(key, out var lm)) loaded[key] = lm = (Resources.Load<Mesh>("Heads/head_" + key), Resources.Load<Material>("Heads/head_" + key));
        mesh = lm.mesh; mat = lm.mat; return mesh && mat;
    }

    public static SkinnedMeshRenderer Body(GameObject man)
    {
        if (!man) return null;
        foreach (var r in man.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.sharedMesh && r.sharedMesh.name.StartsWith(HeroOutfit.MeshName) && r.name != "FP Arms") return r;
        return null;
    }
    /// <summary>What he wears on his neck now (null: the body's own head).</summary>
    public static string Worn(GameObject man)
    {
        var b = Body(man); if (!b || !b.transform.parent) return null;
        foreach (Transform c in b.transform.parent) if (c.name.StartsWith("Head ") && c.GetComponent<SkinnedMeshRenderer>()) return c.name.Substring(5);
        return null;
    }

    /// <summary>Per-hero muscular arm mass (HeroMuscleArms blendshape @ 100 = +10% across Anterior/Lateral/Posterior Deltoid + Biceps + Triceps):
    /// +5% (50f) for Bazaza (hero_0_main) & Abdulaziz (hero_2), +8% (80f) for Ahmed (hero_1) & Hisham (hero_3).</summary>
    public static float MuscleWeightFor(string key) =>
        key == "hero_0_main" || key == "hero_2" ? 50f
        : key == "hero_1" || key == "hero_3" ? 80f
        : 60f;

    public static void ApplyMuscleMass(SkinnedMeshRenderer body, string key)
    {
        if (!body || !body.sharedMesh) return;
        int idx = body.sharedMesh.GetBlendShapeIndex("HeroMuscleArms");
        if (idx >= 0) body.SetBlendShapeWeight(idx, MuscleWeightFor(key));
    }

    /// <summary>His head on the hero's body under man ('key' null or unknown: the main hero's - HeadFor). Returns the head's renderer.</summary>
    public static SkinnedMeshRenderer Wear(GameObject man, string key)
    {
        var body = Body(man); if (!body) return null;
        if (!ProbeBare) key = HeadFor(key);
        ApplyMuscleMass(body, key);
        var parent = body.transform.parent;
        if (Worn(man) == key && key != null) return parent.Find("Head " + key)?.GetComponent<SkinnedMeshRenderer>();
        for (int i = parent.childCount - 1; i >= 0; i--) { var c = parent.GetChild(i); if (c.name.StartsWith("Head ") && c.GetComponent<SkinnedMeshRenderer>()) { c.name = "head off"; c.gameObject.SetActive(false); c.SetParent(null, false); Object.Destroy(c.gameObject); } }          // (out at once: Destroy waits for the frame's end)
        int off = body.sharedMesh.GetBlendShapeIndex("HeadOff");
        block ??= new MaterialPropertyBlock();
        if (!Fetch(key, out var mesh, out var mat) || off < 0 || mesh.bindposes.Length != body.bones.Length)
        {
            if (off >= 0) body.SetBlendShapeWeight(off, 0f);
            body.GetPropertyBlock(block); block.SetVector(ToneId, Color.white); block.SetVector(NeckToneId, Color.white); body.SetPropertyBlock(block);
            if (!string.IsNullOrEmpty(key)) Info = $"{key}: no head to put on ({(off < 0 ? "the body has no HeadOff - run Tools > Heroes and legends: fit their heads" : mesh ? "bones differ" : "not built")})";
            return null;
        }
        var go = new GameObject("Head " + key) { layer = body.gameObject.layer };
        go.transform.SetParent(parent, false);
        go.transform.SetLocalPositionAndRotation(body.transform.localPosition, body.transform.localRotation); go.transform.localScale = body.transform.localScale;
        var r = go.AddComponent<SkinnedMeshRenderer>();
        r.sharedMesh = mesh; r.bones = body.bones; r.rootBone = body.rootBone; r.localBounds = body.localBounds; r.sharedMaterial = mat;
        r.shadowCastingMode = body.shadowCastingMode; r.receiveShadows = body.receiveShadows; r.updateWhenOffscreen = body.updateWhenOffscreen;
        r.renderingLayerMask = body.renderingLayerMask;
        go.AddComponent<Follow>().body = body;
        body.SetBlendShapeWeight(off, 100f);
        body.GetPropertyBlock(block); block.SetVector(ToneId, Tone(key)); block.SetVector(NeckToneId, NeckTone(key)); body.SetPropertyBlock(block);
        Info = $"{key}: {mesh.triangles.Length / 3} triangles on {man.name}, tone {Tone(key)}";
        return r;
    }

    /// <summary>A comrade in the hero's own body (owner, 10 Dec 2026: "the squad never in another uniform than the player's"):
    /// the player's body mesh put on his skeleton (bones matched by name), his other parts off, the player's uniform and
    /// sleeves on him, and his own head. False: no player body to take (he keeps the soldier's look).</summary>
    public static bool DressMate(GameObject mate, string headKey)
    {
        var pc = Object.FindFirstObjectByType<PlayerController>(); var src = pc ? Body(pc.gameObject) : null;
        var anim = mate ? mate.GetComponentInChildren<Animator>() : null;
        if (!src || !anim) return false;
        SkinnedMeshRenderer body = Body(mate);
        if (!body)
            foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (r.name == "Ch15" || !body || r.sharedMesh && body.sharedMesh && r.sharedMesh.vertexCount > body.sharedMesh.vertexCount) body = r;
        if (!body) return false;
        var byName = new Dictionary<string, Transform>();
        foreach (var t in anim.GetComponentsInChildren<Transform>(true)) byName.TryAdd(t.name, t);
        var sb = src.bones; var bones = new Transform[sb.Length];
        for (int i = 0; i < sb.Length; i++) if (!sb[i] || !byName.TryGetValue(sb[i].name, out bones[i])) { Debug.LogWarning($"[heads] {mate.name}: no bone {(sb[i] ? sb[i].name : "?")} for the hero's body"); return false; }
        body.sharedMesh = src.sharedMesh; body.bones = bones;
        if (src.rootBone && byName.TryGetValue(src.rootBone.name, out var rb)) body.rootBone = rb;
        body.localBounds = src.localBounds; body.sharedMaterials = src.sharedMaterials;
        body.enabled = true; body.gameObject.SetActive(true);
        foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r != body && !r.name.StartsWith("Head ") && r.name != "Collar" && r.name != "HeroCollarAndPatch" && r.name != "HeroLongCuffs") r.enabled = false;
        SoldierUniform.Dress(anim.gameObject, SoldierUniform.PlayerKind, SoldierUniform.PlayerRolled);
        Wear(anim.gameObject, headKey);
        return true;
    }

    /// <summary>The same tone on another renderer of his (the first-person arms, a copy of the body).</summary>
    public static void ToneOn(Renderer r, string key)
    {
        if (!r) return; block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(block); block.SetVector(ToneId, Has(key) ? Tone(key) : Color.white); block.SetVector(NeckToneId, Has(key) ? NeckTone(key) : Color.white); r.SetPropertyBlock(block);
    }

    // the head is drawn whenever the body is, and casts its shadow as the body does (in first person: the shadow alone)
    class Follow : MonoBehaviour
    {
        public SkinnedMeshRenderer body; SkinnedMeshRenderer me;
        void LateUpdate()
        {
            if (!me) me = GetComponent<SkinnedMeshRenderer>();
            if (!body) { Destroy(gameObject); return; }
            bool on = body.enabled && body.gameObject.activeInHierarchy;
            if (me.enabled != on) me.enabled = on;
            if (me.shadowCastingMode != body.shadowCastingMode) me.shadowCastingMode = body.shadowCastingMode;
            if (me.forceRenderingOff != body.forceRenderingOff) me.forceRenderingOff = body.forceRenderingOff;
        }
    }
}
