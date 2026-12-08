// The main character from the owner's Meshy model (owner, 8 Dec 2026: "this is the new design of the main character" -
// a soldier in woodland camouflage, sleeves rolled, a tan plate carrier with three magazine pouches, knee pads, boots,
// his own face). Tools/blender/enemy_body.py stands it in the soldier's bind pose (Characters/Player/HeroSoldier.glb);
// here it is skinned to the soldier's skeleton the same way as the enemies' characters (EnemyBodies.Build) and put on
// the player in place of the old body (the scanned head on the soldier's uniform). The first-person arms are a copy of
// whatever body he wears; with this one they wear the old body (FirstPersonBody), whose hands can close on a grip.
// The old body is left as it was (PlayerBody.asset and its materials); Restore() puts it back on the player.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod HeroMeshy.Run      (or HeroMeshy.Restore)
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class HeroMeshy
{
    const string Dir = "Assets/Benghazi/Characters/Player";
    const string Glb = Dir + "/HeroSoldier.glb", OutMesh = Dir + "/PlayerBodyHero.asset", OutMat = Dir + "/PlayerBodyHero.mat";
    // (the mesh's name starts PlayerBody, as the game finds the player's body by; it is not "PlayerBody" itself, whose
    // eye points PlayerBodyPose reads off the old head)
    const string MeshName = "PlayerBodyHero";

    public static void Run()
    {
        if (!EnemyBodies.Build(Glb, OutMesh, OutMat, MeshName)) return;
        AssetDatabase.SaveAssets();
        var mat = AssetDatabase.LoadAssetAtPath<Material>(OutMat);
        mat.SetFloat("_Smoothness", 0.22f); EditorUtility.SetDirty(mat); AssetDatabase.SaveAssets();
        var glove = Gloves(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh), mat);
        var vest = Vest(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh), mat);
        Put(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh), new[] { mat, glove, vest }, true);
        Debug.Log("[hero meshy] done");
    }

    // Gloves (owner, 8 Dec 2026: "make him wear gloves if the hand does not look good"): the Meshy hands are mittens,
    // the fingers one piece. Everything past the wrist (the soldier's wrist joint is at 0.69 m out; the cuff starts a
    // little up the forearm) goes on a second submesh in dark nylon, the model's own folds (normal map) kept.
    const float GloveX = 0.665f;
    static Material Gloves(Mesh mesh, Material skin)
    {
        var v = mesh.vertices; var tri = mesh.GetTriangles(0);
        bool G(int i) => Mathf.Abs(v[i].x) > GloveX && v[i].y > 1.2f;
        var body = new System.Collections.Generic.List<int>(); var hand = new System.Collections.Generic.List<int>();
        for (int t = 0; t < tri.Length; t += 3)
            ((G(tri[t]) && G(tri[t + 1]) && G(tri[t + 2])) ? hand : body).AddRange(new[] { tri[t], tri[t + 1], tri[t + 2] });
        mesh.subMeshCount = 2; mesh.SetTriangles(body, 0); mesh.SetTriangles(hand, 1);
        EditorUtility.SetDirty(mesh);
        var path = Dir + "/PlayerBodyHeroGlove.mat";
        var g = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!g) { g = new Material(skin); AssetDatabase.CreateAsset(g, path); } else g.CopyPropertiesFromMaterial(skin);
        g.name = "PlayerBodyHeroGlove";
        g.SetTexture("_BaseMap", null); g.SetColor("_BaseColor", new Color(0.075f, 0.075f, 0.065f));
        g.SetFloat("_Smoothness", 0.28f); g.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(g); AssetDatabase.SaveAssets();
        Debug.Log($"[hero meshy] gloves: {hand.Count / 3} triangles past {GloveX} m");
        return g;
    }

    // The plate carrier on a part of its own (submesh 2), so the coyote and the woodland carriers can be changed on him
    // (HeroOutfit): Tools/blender/hero_outfits.py sorted the Meshy sheet's pieces and wrote the sort into the glb as a
    // vertex colour (red 0.5: the carrier). EnemyBodies keeps the glb's points in their order, so the colours line up.
    static Material Vest(Mesh mesh, Material skin)
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(Glb);
        var col = go.GetComponentsInChildren<MeshFilter>(true).First().sharedMesh.colors;
        if (col == null || col.Length != mesh.vertexCount) { Debug.LogError($"[hero meshy] no part colours in {Glb} ({col?.Length} for {mesh.vertexCount} points)"); return skin; }
        bool V(int i) => Mathf.Abs(col[i].r - 0.5f) < 0.1f;
        var tri = mesh.GetTriangles(0); var body = new System.Collections.Generic.List<int>(); var vest = new System.Collections.Generic.List<int>();
        for (int t = 0; t < tri.Length; t += 3) ((V(tri[t]) && V(tri[t + 1]) && V(tri[t + 2])) ? vest : body).AddRange(new[] { tri[t], tri[t + 1], tri[t + 2] });
        mesh.subMeshCount = 3; mesh.SetTriangles(body, 0); mesh.SetTriangles(vest, 2);
        EditorUtility.SetDirty(mesh);
        var path = Dir + "/PlayerBodyHeroVest.mat";
        var g = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!g) { g = new Material(skin); AssetDatabase.CreateAsset(g, path); } else g.CopyPropertiesFromMaterial(skin);
        g.name = "PlayerBodyHeroVest"; EditorUtility.SetDirty(g); AssetDatabase.SaveAssets();
        Debug.Log($"[hero meshy] carrier: {vest.Count / 3} triangles");
        return g;
    }

    // The first-person arms (the old body) gloved too: every triangle the hand and finger bones hold any real part of (the cuff of the glove reaches up over the wrist, where the old body was bare skin under a long sleeve)
    // goes on a submesh of its own in the glove's dark nylon (plain: the Meshy glove's folds are on other UVs).
    static (Mesh, Material[]) FirstPersonGloved(Transform[] bones, Material glove3p)
    {
        var (old, mats) = Old();
        var m = Object.Instantiate(old); m.name = old.name;
        var bw = m.boneWeights; var isHand = bones.Select(b => b && b.name.Contains("Hand")).ToArray();
        float H(int i) { var w = bw[i]; float s = 0; if (isHand[w.boneIndex0]) s += w.weight0; if (isHand[w.boneIndex1]) s += w.weight1; if (isHand[w.boneIndex2]) s += w.weight2; if (isHand[w.boneIndex3]) s += w.weight3; return s; }
        var hand = new System.Collections.Generic.List<int>(); int subs = m.subMeshCount;
        var keep = new System.Collections.Generic.List<int>[subs];
        for (int sm = 0; sm < subs; sm++)
        {
            keep[sm] = new System.Collections.Generic.List<int>(); var t = m.GetTriangles(sm);
            for (int i = 0; i < t.Length; i += 3)
                (H(t[i]) + H(t[i + 1]) + H(t[i + 2]) >= 0.15f ? hand : keep[sm]).AddRange(new[] { t[i], t[i + 1], t[i + 2] });
        }
        m.subMeshCount = subs + 1;
        for (int sm = 0; sm < subs; sm++) m.SetTriangles(keep[sm], sm, false);
        m.SetTriangles(hand, subs, false);
        Save(m, Dir + "/PlayerBodyFP.asset");
        var path = Dir + "/PlayerBodyFPGlove.mat";
        var g = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!g) { g = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(g, path); }
        g.name = "PlayerBodyFPGlove";
        g.SetColor("_BaseColor", glove3p ? glove3p.GetColor("_BaseColor") : new Color(0.075f, 0.075f, 0.065f));
        g.SetFloat("_Smoothness", 0.28f); g.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(g); AssetDatabase.SaveAssets();
        Debug.Log($"[hero meshy] first-person gloves: {hand.Count / 3} triangles");
        return (AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "/PlayerBodyFP.asset"), mats.Append(g).ToArray());
    }

    static void Save(Object o, string path)
    {
        var a = AssetDatabase.LoadAssetAtPath<Object>(path);
        if (a) { EditorUtility.CopySerialized(o, a); EditorUtility.SetDirty(a); } else AssetDatabase.CreateAsset(o, path);
    }

    public static void Restore() { var (m, mats) = Old(); Put(m, mats, false); }

    // the old body and its materials, as PlayerBody.Apply puts them on
    static (Mesh, Material[]) Old()
    {
        var soldierMats = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.EnemyPrefabPath).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15").sharedMaterials;
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "/PlayerBody.asset");
        var mats = new[] { AssetDatabase.LoadAssetAtPath<Material>(Dir + "/PlayerBody.mat") }.Concat(soldierMats.Take(mesh.subMeshCount - 2)).Append(AssetDatabase.LoadAssetAtPath<Material>(Dir + "/PlayerSleeve.mat")).ToArray();
        return (mesh, mats);
    }

    static void Put(Mesh mesh, Material[] mats, bool meshy)
    {
        var root = PrefabUtility.LoadPrefabContents(SoldierSetup.PrefabPath);
        var body = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.sharedMesh && r.sharedMesh.name.StartsWith("PlayerBody"));
        body.sharedMesh = mesh; body.sharedMaterials = mats;
        // the first-person arms keep the old body's hands (the Meshy hands are mittens): FirstPersonBody
        var fp = body.GetComponent<FirstPersonBody>();
        if (meshy) { if (!fp) fp = body.gameObject.AddComponent<FirstPersonBody>(); (fp.mesh, fp.materials) = FirstPersonGloved(body.bones, mats.Length > 1 ? mats[1] : null); }
        else if (fp) Object.DestroyImmediate(fp, true);
        PrefabUtility.SaveAsPrefabAsset(root, SoldierSetup.PrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
        Debug.Log($"[hero meshy] the player wears {AssetDatabase.GetAssetPath(mesh)} ({mesh.vertexCount} points), materials {string.Join(", ", mats.Select(m => m ? m.name : "-"))}");
    }
}
