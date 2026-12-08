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
    static Texture own; static readonly System.Collections.Generic.Dictionary<string, Texture> sheets = new();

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
        : rolled ? null : "body_desert_long";

    public static void Apply(GameObject root, int kind, bool rolled)
    {
        if (!root) return;
        foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mesh = r.sharedMesh; if (!mesh) continue;
            if (mesh.name == MeshName)
            {
                var mats = r.materials;
                if (mats.Length > 0 && mats[0].HasProperty("_BaseMap"))
                {
                    if (!own) own = mats[0].GetTexture("_BaseMap");
                    var name = BodySheet(kind, rolled); var t = name != null ? Sheet(name) : null;
                    mats[0].SetTexture("_BaseMap", t ? t : own);
                }
                r.materials = mats;
            }
            else
                foreach (var m in r.materials)        // the first-person arms' gloves (HeroMeshy put them on the old body)
                    if (m && m.name.StartsWith("PlayerBodyFPGlove") && m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Glove);
        }
    }
}
