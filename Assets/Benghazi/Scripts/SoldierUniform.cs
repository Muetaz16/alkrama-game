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
    static Texture2D d1001, d1002, h1001, h1002, w1001, w1002, hr1001, wr1001, rolledN;

    /// <summary>'hero': the player's own (owner, Dec 2026) - three-colour desert camouflage on the cloth, coyote brown on
    /// the plate carrier, chest rig and pouches, desert-tan boots, black gloves (Resources/Uniform/hero_*.png, made by
    /// Tools/blender/hero_uniform_raster.py and Tools/hero_uniform.py). Only he wears it: the squad keeps the olive, so
    /// the hero stands out among his men and our side still reads apart from the enemy's flat pale khaki.</summary>
    public static void Dress(GameObject root, bool hero = false) => Dress(root, hero ? Hero : Olive);

    /// <summary>The uniforms a man can wear: the hero's three-colour desert with sand-tan gloves, the army's olive, the
    /// model's own urban grey. The player's is HeroRoster.Uniform, chosen before the stage; PlayerKind is what he has on.</summary>
    public const int Hero = 0, Olive = 1, Urban = 2, Woodland = 3, Kinds = 4;
    /// <summary>ONE MAN, OUTFITS THAT CHANGE ON HIM (owner, Dec 2026). The man is the same in every one - his head, his
    /// body, his rig and its weights are never touched; an outfit is only which sheets his cloth and kit are drawn from:
    /// the camouflage (three-colour desert, four-colour woodland, the army's olive, urban grey) and, for the first two,
    /// the sleeves down or rolled above the elbow (the forearm bare: skin on the sleeve's own texels and the cloth's
    /// folds taken out of its normal map there). Nothing is added to or taken off the mesh, so no outfit can put cloth
    /// through an arm, a thigh or a gun that another does not.</summary>
    public static bool CanRoll(int kind) => kind == Hero || kind == Woodland;
    public static bool PlayerRolled => HeroRoster.Sleeves == 1 && CanRoll(PlayerKind);
    static Texture n1001;             // the cloth sheet's own normal map, kept for when the sleeves come down again
    public static int PlayerKind => Desert ? Mathf.Clamp(HeroRoster.Uniform, 0, Kinds - 1) : Urban;
    static Texture u1001, u1002;      // the model's own two, kept for the urban grey once something else has been put on

    /// <summary>Puts uniform 'kind' on every skinned mesh under root - also over another uniform already on it. The
    /// player's body and the copy of his arms seen in first person (ViewModel.BuildArms) both come through here with
    /// PlayerKind, so the sleeves and gloves in his hands are always the ones on his body.</summary>
    public static void Dress(GameObject root, int kind, bool rolled = false)
    {
        if (!root) return;
        if (!Desert) kind = Urban;
        if (!d1001) { d1001 = Resources.Load<Texture2D>("Uniform/desert_1001"); d1002 = Resources.Load<Texture2D>("Uniform/desert_1002"); }
        if (kind == Hero && !h1001) { h1001 = Resources.Load<Texture2D>("Uniform/hero_1001"); h1002 = Resources.Load<Texture2D>("Uniform/hero_1002"); }
        if (kind == Hero && !(h1001 && h1002)) kind = Olive;
        if (kind == Woodland && !w1001) { w1001 = Resources.Load<Texture2D>("Uniform/wood_1001"); w1002 = Resources.Load<Texture2D>("Uniform/wood_1002"); }
        if (kind == Woodland && !(w1001 && w1002)) kind = Olive;
        rolled &= CanRoll(kind);
        if (rolled && !rolledN) { hr1001 = Resources.Load<Texture2D>("Uniform/hero_r_1001"); wr1001 = Resources.Load<Texture2D>("Uniform/wood_r_1001"); rolledN = Resources.Load<Texture2D>("Uniform/rolled_1001_normal"); }
        if (rolled && !(hr1001 && wr1001 && rolledN)) rolled = false;
        if (kind == Olive && !(d1001 && d1002)) kind = Urban;
        foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach (var m in r.materials)
            {
                if (!m.HasProperty("_BaseMap")) continue;
                var t = m.GetTexture("_BaseMap");
                if (!t) continue;
                int which = Sheet(t);
                if (which == 1 && t.name.StartsWith("Ch15_") && !u1001) u1001 = t;
                if (which == 2 && t.name.StartsWith("Ch15_") && !u1002) u1002 = t;
                Texture to = which == 1 ? (kind == Hero ? (rolled ? hr1001 : h1001) : kind == Woodland ? (rolled ? wr1001 : w1001) : kind == Olive ? d1001 : u1001) : which == 2 ? (kind == Hero ? h1002 : kind == Woodland ? w1002 : kind == Olive ? d1002 : u1002) : null;
                if (which == 1 && m.HasProperty("_BumpMap"))
                {
                    var bn = m.GetTexture("_BumpMap"); if (bn && bn != rolledN && !n1001) n1001 = bn;
                    var want = rolled ? rolledN : n1001; if (want && bn != want) m.SetTexture("_BumpMap", want);
                }
                if (to && to != t) m.SetTexture("_BaseMap", to);
                Matte(m);
            }
    }

    /// <summary>The player's choice put on him, body and first-person arms - when the mission starts from the menu
    /// (he is in the scene before the choice is made) and when a save is loaded.</summary>
    public static void DressPlayer()
    {
        var pc = Object.FindFirstObjectByType<PlayerController>(); if (!pc) return;
        var an = pc.GetComponentInChildren<Animator>(); if (an) Dress(an.gameObject, PlayerKind, PlayerRolled);
        var wc = pc.GetComponent<WeaponController>(); if (wc && wc.View) wc.View.Redress();
    }

    // which of the soldier's two texture sheets this is (1 cloth, 2 kit, gloves and boots), whatever uniform is on it; 0 neither
    static int Sheet(Texture t)
    {
        var n = t.name; bool ours = n.StartsWith("Ch15_") || n.StartsWith("desert_") || n.StartsWith("hero_") || n.StartsWith("wood_");
        return !ours ? 0 : n.Contains("1001") ? 1 : n.Contains("1002") ? 2 : 0;
    }

    /// <summary>What is on him now, for the tests: the names of his two sheets.</summary>
    public static string Worn(GameObject root)
    {
        var s = new System.Collections.Generic.SortedSet<string>();
        if (root) foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach (var m in r.sharedMaterials) { if (!m || !m.HasProperty("_BaseMap")) continue; var t = m.GetTexture("_BaseMap"); if (t && Sheet(t) > 0) s.Add(t.name); }
        return string.Join("+", s);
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
