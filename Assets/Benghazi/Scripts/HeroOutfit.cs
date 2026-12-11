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
    static Texture own, ownN, longN; static readonly System.Collections.Generic.Dictionary<string, Texture> sheets = new();

    static Texture Sheet(string name)
    {
        if (!sheets.TryGetValue(name, out var t)) sheets[name] = t = Resources.Load<Texture2D>("HeroOutfits/" + name);
        return t;
    }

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
                        if (mk) { mats[0].SetFloat("_SkinMaskMode", 2); mats[0].SetTexture("_SkinMaskMap", mk); }
                    }
                    // the sleeves down: the forearms' fold map is the cloth's, not the bare skin's (hero_outfits.py, normal_long)
                    if (mats[0].HasProperty("_BumpMap"))
                    {
                        if (!ownN) ownN = mats[0].GetTexture("_BumpMap");
                        if (!longN) longN = Sheet("normal_long");
                        mats[0].SetTexture("_BumpMap", !rolled && longN ? longN : ownN);
                    }
                    // the shine for the sleeves he wears: the forearms skin rolled, cloth down (HeroMeshy.Shine)
                    if (mats[0].HasProperty("_MetallicGlossMap") && mats[0].IsKeywordEnabled("_METALLICSPECGLOSSMAP"))
                    { var sh = Sheet(rolled ? "shine_rolled" : "shine_long"); if (sh) mats[0].SetTexture("_MetallicGlossMap", sh); }
                }
                r.materials = mats;
                // the sleeves down are cloth, not paint (HeroMeshy.SleevesDown): the rolled cuff let down, the forearm in a sleeve
                int bs = mesh.GetBlendShapeIndex("SleevesDown"); if (bs >= 0) r.SetBlendShapeWeight(bs, rolled ? 0f : 100f);
                HeroShoulder.Attach(r);          // the cap turned on his own shoulder joint (HeroMeshy.ShoulderPivot)
            }
            else
                foreach (var m in r.materials)        // the first-person arms' gloves (HeroMeshy put them on the old body)
                    if (m && m.name.StartsWith("PlayerBodyFPGlove") && m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Glove);
        }
    }
}
