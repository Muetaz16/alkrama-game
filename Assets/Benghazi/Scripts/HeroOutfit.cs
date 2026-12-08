using UnityEngine;

// The uniforms and the two plate carriers on the hero's Meshy body (owner, 8 Dec 2026: "make the clothes work" - and
// his two pictures of the carrier, coyote tan and woodland). Tools/blender/hero_outfits.py baked one sheet of his body
// per uniform (Resources/HeroOutfits/body_*), the cloth in that print and, with the sleeves down, the forearms too;
// the woodland with sleeves rolled is the Meshy sheet itself. Editor/HeroMeshy.cs gave the body three parts: 0 the
// body, 1 the gloves, 2 the carrier. Called from SoldierUniform.Dress, so the body, and the man on the character
// screen, change with the choice; the first-person arms (the old body: FirstPersonBody) take the same uniform there
// and their gloves' colour here.
public static class HeroOutfit
{
    public const string MeshName = "PlayerBodyHero";
    static Texture own, ownVest; static readonly System.Collections.Generic.Dictionary<string, Texture> sheets = new();

    static Texture Sheet(string name)
    {
        if (!sheets.TryGetValue(name, out var t)) sheets[name] = t = Resources.Load<Texture2D>("HeroOutfits/" + name);
        return t;
    }

    /// <summary>The gloves of each uniform: sand-tan with the desert, olive with the olive, black with the urban grey,
    /// coyote with the woodland (as the uniform's names on the character screen say).</summary>
    public static Color Glove(int kind) => kind == SoldierUniform.Olive ? new Color(0.20f, 0.21f, 0.13f) : kind == SoldierUniform.Urban ? new Color(0.045f, 0.045f, 0.045f)
        : kind == SoldierUniform.Woodland ? new Color(0.36f, 0.29f, 0.19f) : new Color(0.50f, 0.42f, 0.29f);

    public static string BodySheet(int kind, bool rolled) => kind == SoldierUniform.Olive ? "body_olive_long" : kind == SoldierUniform.Urban ? "body_urban_long"
        : kind == SoldierUniform.Woodland ? (rolled ? null : "body_wood_long") : rolled ? "body_desert_rolled" : "body_desert_long";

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
                if (mats.Length > 1 && mats[1].HasProperty("_BaseColor")) mats[1].SetColor("_BaseColor", Glove(kind));
                if (mats.Length > 2 && mats[2].HasProperty("_BaseMap"))
                {
                    if (!ownVest) ownVest = mats[2].GetTexture("_BaseMap");
                    var v = HeroRoster.Vest == 1 ? Sheet("vest_wood") : null;
                    mats[2].SetTexture("_BaseMap", v ? v : ownVest);
                }
                r.materials = mats;
            }
            else
                foreach (var m in r.materials)        // the first-person arms' gloves (HeroMeshy put them on the old body)
                    if (m && m.name.StartsWith("PlayerBodyFPGlove") && m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Glove(kind));
        }
    }
}
