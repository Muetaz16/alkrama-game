using UnityEngine;

// The hero's outfits on his Meshy body (owner, 8 Dec 2026: the new main character, three-colour desert with the
// sleeves rolled and the coyote plate carrier, "and use these as clothes" - his seven pictures: the three-colour desert,
// the green woodland and the brown forest woodland, each with the sleeves rolled or down, the carrier matching the
// uniform - coyote, plain olive, the forest print - so there is no choice of carrier any more: "it comes with the
// clothes"). Tools/blender/hero_outfits.py baked one sheet of his body per outfit (Resources/HeroOutfits/body_*); the
// desert with the sleeves rolled is the Meshy sheet itself. His own olive fingerless gloves are on every one.
// Called from SoldierUniform.Dress, so the body and the man on the character screen change with the choice; the
// first-person arms (the old body: FirstPersonBody) take the same uniform there and their gloves' olive here.
public static class HeroOutfit
{
    public const string MeshName = "PlayerBodyHero";
    static Texture own, ownN, longN, rolledN; static readonly System.Collections.Generic.Dictionary<string, Texture> sheets = new();
    static Mesh kitCollarPatch, kitLongCuffs; static Material flagMat; static bool kitLoaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void EnsureFullResTextures()
    {
        // Keep all hero & enemy character textures at full native FHD/2K/4K resolution with crisp anisotropic filtering
        QualitySettings.globalTextureMipmapLimit = 0;
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
    }

    static void LoadKit()
    {
        if (kitLoaded) return;
        kitLoaded = true;
        kitCollarPatch = Resources.Load<Mesh>("Uniform/HeroCollarAndPatch");
        kitLongCuffs = Resources.Load<Mesh>("Uniform/HeroLongCuffs");
        flagMat = Resources.Load<Material>("HeroOutfits/LibyaFlagPatch");
    }

    static Material MakeClothMat(Material bodyMat, Texture baseTex)
    {
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = new Material(sh ? sh : bodyMat.shader) { name = "HeroKitCloth" };
        m.SetTexture("_BaseMap", baseTex ? baseTex : bodyMat.GetTexture("_BaseMap"));
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", 0.14f); // Crisp matte military BDU cotton weave
        return m;
    }

    static Material MakeUndershirtMat(Material bodyMat, int kind)
    {
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = new Material(sh ? sh : bodyMat.shader) { name = "HeroTacticalUndershirt" };
        // Authentic matte tactical crew-neck undershirt (Reference Image 3: sand-tan on Desert, olive-drab on Woodland/Forest)
        Color c = kind == SoldierUniform.Woodland || kind == SoldierUniform.Forest
            ? new Color(0.27f, 0.30f, 0.21f, 1f)
            : new Color(0.67f, 0.61f, 0.50f, 1f);
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", 0.08f);
        return m;
    }

    static void SyncPrecisionKit(SkinnedMeshRenderer body, Texture activeSheet, int kind, bool rolled)
    {
        if (!body || !body.transform.parent || body.name == "FP Arms") return;
        LoadKit();
        var parent = body.transform.parent;

        // 1. 3D Folded Military BDU Shirt Collar + 3D Embroidered Libyan Flag Velcro Arm Patches
        var oldCol = parent.Find("Collar");
        if (oldCol && oldCol.gameObject.activeSelf) oldCol.gameObject.SetActive(false);
        if (kitCollarPatch && kitCollarPatch.bindposes.Length == body.bones.Length)
        {
            var tr = parent.Find("HeroCollarAndPatch");
            SkinnedMeshRenderer kr;
            if (!tr)
            {
                var go = new GameObject("HeroCollarAndPatch") { layer = body.gameObject.layer };
                go.transform.SetParent(parent, false);
                go.transform.SetLocalPositionAndRotation(body.transform.localPosition, body.transform.localRotation);
                go.transform.localScale = body.transform.localScale;
                kr = go.AddComponent<SkinnedMeshRenderer>();
                kr.sharedMesh = kitCollarPatch; kr.bones = body.bones; kr.rootBone = body.rootBone; kr.localBounds = body.localBounds;
                kr.updateWhenOffscreen = body.updateWhenOffscreen;
                go.AddComponent<KitFollow>().body = body;
            }
            else kr = tr.GetComponent<SkinnedMeshRenderer>();

            if (kr)
            {
                var clothM = MakeClothMat(body.sharedMaterial, activeSheet);
                var shirtM = MakeUndershirtMat(body.sharedMaterial, kind);
                var fM = flagMat ? flagMat : clothM;
                kr.sharedMaterials = kitCollarPatch.subMeshCount >= 3 ? new[] { clothM, fM, shirtM } : new[] { clothM, fM };
                kr.shadowCastingMode = body.shadowCastingMode; kr.receiveShadows = body.receiveShadows;
                kr.renderingLayerMask = body.renderingLayerMask;
                kr.gameObject.layer = body.gameObject.layer;
                kr.enabled = body.enabled && body.gameObject.activeInHierarchy;
                if (!kr.GetComponent<KitFollow>()) kr.gameObject.AddComponent<KitFollow>().body = body;
            }
        }

        // 2. 3D Tailored Buttoned Wrist Cuffs (shown ONLY on Long Sleeves, cleanly overlapping glove wrists)
        if (kitLongCuffs && kitLongCuffs.bindposes.Length == body.bones.Length)
        {
            var tr = parent.Find("HeroLongCuffs");
            SkinnedMeshRenderer cr;
            if (!tr)
            {
                var go = new GameObject("HeroLongCuffs") { layer = body.gameObject.layer };
                go.transform.SetParent(parent, false);
                go.transform.SetLocalPositionAndRotation(body.transform.localPosition, body.transform.localRotation);
                go.transform.localScale = body.transform.localScale;
                cr = go.AddComponent<SkinnedMeshRenderer>();
                cr.sharedMesh = kitLongCuffs; cr.bones = body.bones; cr.rootBone = body.rootBone; cr.localBounds = body.localBounds;
                cr.updateWhenOffscreen = body.updateWhenOffscreen;
                go.AddComponent<KitFollow>().body = body;
            }
            else cr = tr.GetComponent<SkinnedMeshRenderer>();

            if (cr)
            {
                cr.sharedMaterial = MakeClothMat(body.sharedMaterial, activeSheet);
                cr.shadowCastingMode = body.shadowCastingMode; cr.receiveShadows = body.receiveShadows;
                cr.renderingLayerMask = body.renderingLayerMask;
                cr.gameObject.layer = body.gameObject.layer;
                var kf = cr.GetComponent<KitFollow>();
                if (!kf) { kf = cr.gameObject.AddComponent<KitFollow>(); kf.body = body; }
                kf.wantActive = !rolled;
                cr.enabled = !rolled && body.enabled && body.gameObject.activeInHierarchy;
            }
        }
    }

    class KitFollow : MonoBehaviour
    {
        public SkinnedMeshRenderer body; public bool wantActive = true; SkinnedMeshRenderer me;
        int bodyMuscle = -2, myMuscle = -2;
        void LateUpdate()
        {
            if (!me) me = GetComponent<SkinnedMeshRenderer>();
            if (!body) { Destroy(gameObject); return; }
            bool on = wantActive && body.enabled && body.gameObject.activeInHierarchy;
            if (me.enabled != on) me.enabled = on;
            if (me.shadowCastingMode != body.shadowCastingMode) me.shadowCastingMode = body.shadowCastingMode;
            if (me.forceRenderingOff != body.forceRenderingOff) me.forceRenderingOff = body.forceRenderingOff;
            if (bodyMuscle == -2 && body.sharedMesh) bodyMuscle = body.sharedMesh.GetBlendShapeIndex("HeroMuscleArms");
            if (myMuscle == -2 && me && me.sharedMesh) myMuscle = me.sharedMesh.GetBlendShapeIndex("HeroMuscleArms");
            if (bodyMuscle >= 0 && myMuscle >= 0) me.SetBlendShapeWeight(myMuscle, body.GetBlendShapeWeight(bodyMuscle));
        }
    }

    static Texture Sheet(string name)
    {
        if (!sheets.TryGetValue(name, out var t)) sheets[name] = t = Resources.Load<Texture2D>("HeroOutfits/" + name);
        return t;
    }

    /// <summary>What is skin on one of his six body sheets (null: not one of them).</summary>
    public static Texture SkinMaskOf(Texture bodySheet) => bodySheet && bodySheet.name.StartsWith("body_") ? Sheet(bodySheet.name.EndsWith("rolled") ? "skinmask_rolled" : "skinmask_long") : null;

    /// <summary>The olive of his gloves in the pictures (the first-person arms' gloves, on every uniform).</summary>
    public static readonly Color Glove = new Color(0.26f, 0.27f, 0.18f);

    public static string BodySheet(int kind, bool rolled) =>
        kind == SoldierUniform.Woodland ? (rolled ? "body_m81_rolled" : "body_m81_long")
        : kind == SoldierUniform.Forest ? (rolled ? "body_forest_rolled" : "body_forest_long")
        : rolled ? "body_desert_rolled" : "body_desert_long";          // (10 Dec 2026: the Meshy sheet with the head's work on it, face.py)

    public static void Apply(GameObject root, int kind, bool rolled)
    {
        if (!root) return;
        foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mesh = r.sharedMesh; if (!mesh) continue;
            if (mesh.name.StartsWith(MeshName))          // (SoldierUniform.SlimHands renames his mesh "... slim hands": an exact match never found it, he wore the desert in every outfit)
            {
                var mats = r.materials;
                if (mats.Length > 0 && mats[0].HasProperty("_BaseMap"))
                {
                    if (!own) own = mats[0].GetTexture("_BaseMap");
                    var name = BodySheet(kind, rolled); var t = name != null ? Sheet(name) : null;
                    mats[0].SetTexture("_BaseMap", t ? t : own);
                    // (owner, 11 Dec 2026, the heads-and-collar brief, Ahmed's picture: his desert shirt browned with his dark skin.)
                    // The skin shader told skin by colour alone, and the tan of the desert cloth passes the colour test: each man's
                    // tone (CharacterHeads.Wear) darkened his whole uniform. Skin is now what is skin in all three outfit sheets
                    // of these sleeves - skin coloured in each, and the same texel in each (cloth is a different camouflage in
                    // each sheet; skin, a hand or a throat, is painted once) - Tools/hero_skinmask.py, HeroOutfits/skinmask_*
                    if (mats[0].HasProperty("_SkinMaskMode") && t)
                    {
                        var mk = Sheet(rolled ? "skinmask_rolled" : "skinmask_long");
                        if (mk) { mats[0].SetFloat("_SkinMaskMode", 2); mats[0].SetTexture("_SkinMaskMap", mk); if (mats[0].HasProperty("_ThroatMask")) mats[0].SetFloat("_ThroatMask", 1); }          // (green: the throat - Tools/hero_throat_mask.py)
                    }
                    // the sleeves down: the forearms' fold map is the cloth's, not the bare skin's (hero_outfits.py, normal_long)
                    if (mats[0].HasProperty("_BumpMap"))
                    {
                        if (!ownN) ownN = mats[0].GetTexture("_BumpMap");
                        if (!longN) longN = Sheet("normal_long");
                        // (owner, 12 Dec 2026, "fix the seam": the body's own map, its throat flat - Tools/hero_throat_normal.py)
                        if (!rolledN) rolledN = Sheet("normal_rolled");
                        mats[0].SetTexture("_BumpMap", !rolled && longN ? longN : rolled && rolledN ? rolledN : ownN);
                    }
                    // the shine for the sleeves he wears: the forearms skin rolled, cloth down (HeroMeshy.Shine)
                    if (mats[0].HasProperty("_MetallicGlossMap") && mats[0].IsKeywordEnabled("_METALLICSPECGLOSSMAP"))
                    { var sh = Sheet(rolled ? "shine_rolled" : "shine_long"); if (sh) mats[0].SetTexture("_MetallicGlossMap", sh); }
                }
                r.materials = mats;
                // the sleeves down are cloth, not paint (HeroMeshy.SleevesDown + tailored ripstop BDU cloth drape — ZERO skin-tight "بدي"!)
                int bs = mesh.GetBlendShapeIndex("SleevesDown"); if (bs >= 0) r.SetBlendShapeWeight(bs, rolled ? 0f : 100f);
                int bu = mesh.GetBlendShapeIndex("BDUUpperSleeve"); if (bu >= 0) r.SetBlendShapeWeight(bu, 100f);
                int bf = mesh.GetBlendShapeIndex("BDULongForearm"); if (bf >= 0) r.SetBlendShapeWeight(bf, rolled ? 0f : 100f);
                CharacterHeads.ApplyMuscleMass(r, CharacterHeads.Worn(root) ?? CharacterRoster.Current.head);
                HeroShoulder.Attach(r);          // the cap turned on his own shoulder joint (HeroMeshy.ShoulderPivot)
                SyncPrecisionKit(r, mats.Length > 0 ? mats[0].GetTexture("_BaseMap") : null, kind, rolled);
            }
            else
                foreach (var m in r.materials)        // the first-person arms' gloves (HeroMeshy put them on the old body)
                    if (m && m.name.StartsWith("PlayerBodyFPGlove") && m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Glove);
        }
    }
}
