using UnityEngine;

// Our side's uniform: army field camouflage, olive and tan, with a ranger-green vest and kit (Resources/Uniform/desert_*.png,
// made from the model's own urban-grey textures by mapping their light and dark to olive, tan and dark green).
// Worn by the player and his squad; the enemy keeps the model's own textures, which EnemyAI lightens to a plain
// pale khaki and tops with a sand headwrap, so the two sides still read apart: patterned olive against flat
// pale khaki. Only per-object material copies are changed (the model's shared materials are the enemy's too).
// "-urbancamo" on the command line keeps the old dark grey look.
public static class SoldierUniform
{
    public static readonly bool Desert = !System.Environment.CommandLine.Contains("-urbancamo");
    static Texture2D d1001, d1002, h1001, h1002;

    /// <summary>'hero': the player's own (owner, Dec 2026) - three-colour desert camouflage on the cloth, coyote brown on
    /// the plate carrier, chest rig and pouches, desert-tan boots, black gloves (Resources/Uniform/hero_*.png, made by
    /// Tools/blender/hero_uniform_raster.py and Tools/hero_uniform.py). Only he wears it: the squad keeps the olive, so
    /// the hero stands out among his men and our side still reads apart from the enemy's flat pale khaki.</summary>
    public static void Dress(GameObject root, bool hero = false)
    {
        if (!Desert || !root) return;
        if (!d1001) { d1001 = Resources.Load<Texture2D>("Uniform/desert_1001"); d1002 = Resources.Load<Texture2D>("Uniform/desert_1002"); }
        if (hero && !h1001) { h1001 = Resources.Load<Texture2D>("Uniform/hero_1001"); h1002 = Resources.Load<Texture2D>("Uniform/hero_1002"); }
        var t1 = hero && h1001 ? h1001 : d1001; var t2 = hero && h1002 ? h1002 : d1002;
        if (!t1 || !t2) return;
        foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach (var m in r.materials)
            {
                if (!m.HasProperty("_BaseMap")) continue;
                var t = m.GetTexture("_BaseMap");
                if (!t) continue;
                if (t.name.StartsWith("Ch15_1001_Diffuse")) m.SetTexture("_BaseMap", t1);
                else if (t.name.StartsWith("Ch15_1002_Diffuse")) m.SetTexture("_BaseMap", t2);
                Matte(m);
            }
    }

    /// <summary>Cloth reads as cloth (Dec 2026): the soldier model's two body materials came in at smoothness 0.45 with
    /// no gloss map - a wet, plastic sheen over the whole uniform and kit in the sun. Cotton ripstop and nylon webbing
    /// sit near 0.2; the normal map keeps the weave. The scanned face (PlayerBody) gets a skin's soft sheen instead of
    /// chalk: 0.12 -> 0.26. Used for our side here and for the enemy (EnemyAI).</summary>
    public static void Matte(Material m)
    {
        if (!m || !m.HasProperty("_Smoothness")) return;
        if (m.name.StartsWith("Ch15_body") && m.GetFloat("_Smoothness") > 0.3f) m.SetFloat("_Smoothness", 0.2f);
        else if (m.name.StartsWith("PlayerBody") && m.GetFloat("_Smoothness") < 0.2f) m.SetFloat("_Smoothness", 0.26f);
    }
}
