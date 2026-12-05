using UnityEngine;

// The enemy's jalabiya (جلابية): a long robe with wide sleeves, made and skinned to the soldier skeleton by
// Editor/EnemyRobes.cs and put on the enemy prefab, with the soldier's body under it taken off (only boots,
// hands and head show), with a cloth wrap on his head instead of a helmet. Each man's robe is a plain colour of his own: white, cream, sand, greys, grey-blue,
// browns, olive (no black). The squad is made from the same prefab: SquadMateAI takes the robe off again.
public class EnemyRobe : MonoBehaviour
{
    public SkinnedMeshRenderer body, robe, wrap;     // wrap: the cloth over his head (no helmet)
    public Texture2D checkCloth;                      // the red-and-white check of a shemagh
    public Mesh fullBody;          // the soldier's body with nothing taken off (for the squad)

    static readonly Color[] Cloth =
    {
        new(0.92f, 0.91f, 0.87f), new(0.86f, 0.81f, 0.69f), new(0.75f, 0.67f, 0.53f), new(0.68f, 0.68f, 0.66f),
        new(0.46f, 0.51f, 0.57f), new(0.44f, 0.34f, 0.25f), new(0.56f, 0.45f, 0.33f), new(0.43f, 0.43f, 0.32f),
        new(0.36f, 0.37f, 0.39f), new(0.80f, 0.76f, 0.70f),
    };

    /// <summary>A colour of his own (after EnemyAI has lightened the rest of his kit).</summary>
    public void Colour()
    {
        if (!robe) return;
        var c = Cloth[Random.Range(0, Cloth.Length)] * Random.Range(0.92f, 1.05f); c.a = 1f;
        Paint(robe, c, null);
        if (wrap)
        {
            // the head cloth: a red-and-white check shemagh on about a third of them, otherwise plain white, sand, grey or olive
            bool check = checkCloth && Random.value < 0.35f;
            var w = check ? Color.white : Wrap[Random.Range(0, Wrap.Length)];
            Paint(wrap, w, check ? checkCloth : null);
        }
    }

    static readonly Color[] Wrap = { new(0.93f, 0.92f, 0.88f), new(0.80f, 0.72f, 0.56f), new(0.62f, 0.62f, 0.60f), new(0.47f, 0.47f, 0.36f), new(0.86f, 0.82f, 0.74f) };

    static void Paint(SkinnedMeshRenderer r, Color c, Texture2D tex)
    {
        foreach (var m in r.materials)
        {
            if (tex && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", c * 0.035f);   // like the rest of him: never lost in shadow
        }
    }

    /// <summary>A squad mate made from the enemy prefab: back to the whole soldier, no robe.</summary>
    public void Remove()
    {
        if (body && fullBody) body.sharedMesh = fullBody;
        if (robe) DestroyImmediate(robe.gameObject);
        if (wrap) DestroyImmediate(wrap.gameObject);
        DestroyImmediate(this);
    }
}
