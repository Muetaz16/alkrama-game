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
    static Texture2D d1001, d1002;

    public static void Dress(GameObject root)
    {
        if (!Desert || !root) return;
        if (!d1001) { d1001 = Resources.Load<Texture2D>("Uniform/desert_1001"); d1002 = Resources.Load<Texture2D>("Uniform/desert_1002"); }
        if (!d1001 || !d1002) return;
        foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach (var m in r.materials)
            {
                if (!m.HasProperty("_BaseMap")) continue;
                var t = m.GetTexture("_BaseMap");
                if (!t) continue;
                if (t.name.StartsWith("Ch15_1001_Diffuse")) m.SetTexture("_BaseMap", d1001);
                else if (t.name.StartsWith("Ch15_1002_Diffuse")) m.SetTexture("_BaseMap", d1002);
            }
    }
}
