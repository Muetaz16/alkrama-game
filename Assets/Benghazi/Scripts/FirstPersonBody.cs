using UnityEngine;

// The arms seen in first person when the hero wears his Meshy body (owner, 8 Dec 2026). The Meshy hands are mittens -
// the fingers joined in one piece - and cannot close round a grip, so the first-person copy of him (ViewModel.BuildArms)
// wears the old body instead: its own hands, every finger on its bones, that every grip in the game was fitted to,
// in the uniform the player chose. Third person is the Meshy body.
// Put on the body's renderer by Editor/HeroMeshy.cs.
public class FirstPersonBody : MonoBehaviour
{
    public Mesh mesh;
    public Material[] materials;

    /// <summary>On the first-person copy: its body back to the old one. True when it did.</summary>
    public static bool Apply(GameObject copy)
    {
        var f = copy.GetComponentInChildren<FirstPersonBody>(true);
        if (!f || !f.mesh) return false;
        var r = f.GetComponent<SkinnedMeshRenderer>(); if (!r || r.bones.Length != f.mesh.bindposes.Length) return false;
        r.sharedMesh = f.mesh; r.sharedMaterials = f.materials;
        return true;
    }

    /// <summary>Dresses the first-person copy in the player's own uniform, as before (its gloves' colour: HeroOutfit).</summary>
    public static void Dress(GameObject copy)
    {
        SoldierUniform.Dress(copy, SoldierUniform.PlayerKind, SoldierUniform.PlayerRolled);
    }
}
