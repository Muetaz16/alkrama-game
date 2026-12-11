// The main character from the owner's Meshy model (owner, 8 Dec 2026: "this is the main character, the new one" - his
// "Desert Sentinel": three-colour desert, sleeves rolled, a coyote plate carrier, olive fingerless gloves, knee pads, his own face).
// Tools/blender/enemy_body.py stands it in the soldier's bind pose, hero_outfits.py bakes his outfits (Characters/Player/HeroSoldier.glb);
// here it is skinned to the soldier's skeleton the same way as the enemies' characters (EnemyBodies.Build) and put on
// the player in place of the old body (the scanned head on the soldier's uniform). The first-person arms are a copy of
// whatever body he wears; with this one they wear the old body (FirstPersonBody), whose hands can close on a grip.
// The old body is left as it was (PlayerBody.asset and its materials); Restore() puts it back on the player.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod HeroMeshy.Run      (or HeroMeshy.Restore)
using System.Collections.Generic;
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
        EnemyBodies.Reshape = FitArms;
        try { if (!EnemyBodies.Build(Glb, OutMesh, OutMat, MeshName)) return; } finally { EnemyBodies.Reshape = null; }
        // the sleeves' fold map (hero_outfits.py): a normal map, as large as the sheets
        if (AssetImporter.GetAtPath("Assets/Benghazi/Resources/HeroOutfits/normal_long.png") is TextureImporter ni && (ni.textureType != TextureImporterType.NormalMap || ni.maxTextureSize != 4096))
        { ni.textureType = TextureImporterType.NormalMap; ni.maxTextureSize = 4096; ni.SaveAndReimport(); }
        AssetDatabase.SaveAssets();
        FixHands(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh));
        SleevesDown(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh)); AssetDatabase.SaveAssets();
        ShoulderCap(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh)); AssetDatabase.SaveAssets();
        ShoulderMeshyWeights(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh)); AssetDatabase.SaveAssets();
        DeltoidFill(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh)); AssetDatabase.SaveAssets();
        ShoulderPivot(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh)); AssetDatabase.SaveAssets();
        if (System.Environment.GetEnvironmentVariable("HERO_ARM_ENVELOPE") != "0") { ArmEnvelope(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh)); AssetDatabase.SaveAssets(); }          // (HERO_ARM_ENVELOPE=0: without it; after the pivot's shapes - it works in the stand they make)
        for (int i = 0; i < 3; i++) { SlimFingers(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh)); AssetDatabase.SaveAssets(); }
        CleanCollar(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh)); AssetDatabase.SaveAssets();          // (never more than a quarter at a time: three times, to the size)
        if (System.Environment.GetEnvironmentVariable("HERO_NOFACE") != "1") { SculptFace(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh)); AssetDatabase.SaveAssets(); }          // (HERO_NOFACE=1: without it, to measure against)
        var mat = AssetDatabase.LoadAssetAtPath<Material>(OutMat);
        mat.SetFloat("_Smoothness", 0.22f); EditorUtility.SetDirty(mat); AssetDatabase.SaveAssets();
        Shine();
        // (owner, 8 Dec 2026: the "Desert Sentinel" - his own fingerless gloves with fingers that close; the outfits are baked
        // sheets with the carrier in them, HeroOutfit: one part, one material)
        Put(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh), new[] { mat }, true);
        Debug.Log("[hero meshy] done");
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
        g.SetColor("_BaseColor", glove3p ? glove3p.GetColor("_BaseColor") : HeroOutfit.Glove);
        g.SetFloat("_Smoothness", 0.28f); g.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(g); AssetDatabase.SaveAssets();
        Debug.Log($"[hero meshy] first-person gloves: {hand.Count / 3} triangles");
        return (AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "/PlayerBodyFP.asset"), mats.Append(g).ToArray());
    }

    // His hands skinned as Meshy rigged them (owner, 9 Dec 2026: "the hand like an alien's - put the fighter's own hand
    // with his glove"). EnemyBodies skins every point from the nearest points of the soldier's body, whose fingers lie
    // elsewhere: closed, his fingers tore. Meshy's rig has a weight for every joint of every finger, on the same model
    // with the same UVs: each point of his hands (the hand and finger bones of that side hold it, or it is past the
    // wrist) takes the weights of the point of Meshy's mesh nearest it on the UV sheet, among that hand's points; the
    // bones by name (both skeletons are Mixamo's). Meshy's mesh: any of his moves as downloaded (MESHY_RIG, a .fbx).
    const string Rig = "D:/Alkarama/meshy_hero/clips/Alert_Quick_Turn_Right.fbx";
    static void FixHands(Mesh hero)
    {
        var src = System.Environment.GetEnvironmentVariable("MESHY_RIG") ?? Rig;
        if (!System.IO.File.Exists(src)) { Debug.LogWarning("[hero meshy] no Meshy rig at " + src + ": the hands keep the soldier's weights"); return; }
        System.IO.Directory.CreateDirectory(MeshyClips.Tmp); AssetDatabase.Refresh();
        string tmp = MeshyClips.Tmp + "/rig.fbx"; System.IO.File.Copy(src, tmp, true);
        MeshyClipImport.FirstPass.Add(tmp); AssetDatabase.ImportAsset(tmp, ImportAssetOptions.ForceSynchronousImport); MeshyClipImport.FirstPass.Remove(tmp);
        try
        {
            var msmr = AssetDatabase.LoadAssetAtPath<GameObject>(tmp).GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.sharedMesh ? r.sharedMesh.vertexCount : 0).First();
            var mm = msmr.sharedMesh; var muv = mm.uv; var mw = mm.boneWeights; var mNames = msmr.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray();
            var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyBodies.SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
            var sNames = soldier.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray();
            int[] map = mNames.Select(n => System.Array.IndexOf(sNames, n)).ToArray();
            var hv = hero.vertices; var huv = hero.uv; var hw = hero.boneWeights;
            int fixedN = 0, missing = 0; double uvGap = 0;
            var sbp = hero.bindposes; Vector3 J(string n) => sbp[System.Array.IndexOf(sNames, n)].inverse.GetColumn(3);
            int skipped = 0;
            foreach (var side in new[] { "Left", "Right" })
            {
                Vector3 wrist = J(side + "Hand"), along = (J(side + "HandMiddle1") - wrist).normalized;          // a point behind the wrist is the forearm: no finger holds it
                bool Hand(string n) => n.StartsWith(side + "Hand");          // (the whole arm tried, 9 Dec 2026: no better at the elbow, and the shoulder tore in a sprint)
                float On(BoneWeight w, System.Func<int, bool> f) => (f(w.boneIndex0) ? w.weight0 : 0) + (f(w.boneIndex1) ? w.weight1 : 0) + (f(w.boneIndex2) ? w.weight2 : 0) + (f(w.boneIndex3) ? w.weight3 : 0);
                // Meshy's points of this hand (and its glove's cuff): the hand and finger bones hold some of each
                var pool = Enumerable.Range(0, mw.Length).Where(j => On(mw[j], b => Hand(mNames[b])) > 0.05f).ToArray();
                if (pool.Length == 0) { missing++; continue; }
                const float Cell = 0.01f; var grid = new System.Collections.Generic.Dictionary<(int, int), System.Collections.Generic.List<int>>();
                foreach (int j in pool) { var c = (Mathf.FloorToInt(muv[j].x / Cell), Mathf.FloorToInt(muv[j].y / Cell)); if (!grid.TryGetValue(c, out var l)) grid[c] = l = new System.Collections.Generic.List<int>(); l.Add(j); }
                for (int i = 0; i < hv.Length; i++)
                {
                    if (On(hw[i], b => Hand(sNames[b])) < 0.05f) continue;
                    var c = (Mathf.FloorToInt(huv[i].x / Cell), Mathf.FloorToInt(huv[i].y / Cell)); int best = -1; float bd = float.MaxValue;
                    for (int r = 0; r <= 3 && best < 0; r++)
                        for (int dx = -r; dx <= r; dx++) for (int dy = -r; dy <= r; dy++)
                            if (grid.TryGetValue((c.Item1 + dx, c.Item2 + dy), out var l)) foreach (int j in l) { float d = (muv[j] - huv[i]).sqrMagnitude; if (d < bd) { bd = d; best = j; } }
                    if (best < 0) continue;
                    var w = mw[best]; var acc = new System.Collections.Generic.Dictionary<int, float>();
                    void Add(int bi, float x) { if (x <= 0 || bi < 0 || map[bi] < 0) return; acc.TryGetValue(map[bi], out float o); acc[map[bi]] = o + x; }
                    Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                    if (Vector3.Dot(hv[i] - wrist, along) < 0.01f && acc.Keys.Any(k => sNames[k].StartsWith(side + "Hand") && sNames[k] != side + "Hand" && acc[k] > 0.02f)) { skipped++; continue; }          // (across a seam on the UV sheet)
                    var top = acc.OrderByDescending(kv => kv.Value).Take(4).ToArray(); float sum = top.Sum(kv => kv.Value); if (sum <= 0) continue;
                    var nw = new BoneWeight();
                    if (top.Length > 0) { nw.boneIndex0 = top[0].Key; nw.weight0 = top[0].Value / sum; }
                    if (top.Length > 1) { nw.boneIndex1 = top[1].Key; nw.weight1 = top[1].Value / sum; }
                    if (top.Length > 2) { nw.boneIndex2 = top[2].Key; nw.weight2 = top[2].Value / sum; }
                    if (top.Length > 3) { nw.boneIndex3 = top[3].Key; nw.weight3 = top[3].Value / sum; }
                    hw[i] = nw; fixedN++; uvGap += Mathf.Sqrt(bd);
                }
            }
            hero.boneWeights = hw; EditorUtility.SetDirty(hero); AssetDatabase.SaveAssets();
            Debug.Log($"[hero meshy] hands: {fixedN} points take Meshy's own finger weights ({mm.vertexCount} points in Meshy's mesh, {mNames.Length} bones; {missing} hands not found; {skipped} forearm points kept off the fingers; mean distance on the UV sheet {(fixedN > 0 ? uvGap / fixedN * 4096 : 0):F1} texels)");
        }
        finally { AssetDatabase.DeleteAsset(tmp); }
    }

    // HIS ARMS ON THE SKELETON'S JOINTS (owner, 9 Dec 2026: "compare the arms in Meshy, the picture and the game - the
    // forearm, the biceps, the triceps"). Measured (Joints): Meshy's arm is longer than the soldier's - its elbow 2.9 cm
    // and its wrist 4.1 cm further out than the joints he is skinned to - so the arm bent short of his elbow, the hand
    // bent inside his forearm and the forearm came out drawn thin and long. Before the skinning each arm, from where
    // the arm begins (as EnemyBodies tells an arm) out, is fitted along its length so that Meshy's elbow and wrist fall
    // on the soldier's (the hand moved whole, its size kept), and up/down and front/back by the same small amounts.
    static Vector3[] FitArms(Vector3[] v, Vector2[] uv)
    {
        var mj = MeshyJoints(v, uv, ("LeftArm", "LeftForeArm"), ("LeftForeArm", "LeftHand"), ("RightArm", "RightForeArm"), ("RightForeArm", "RightHand"));
        if (mj == null) return v;
        var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyBodies.SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        var sNames = soldier.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray(); var bp = soldier.sharedMesh.bindposes;
        Vector3 J(string n) => bp[System.Array.IndexOf(sNames, n)].inverse.GetColumn(3);
        var o = (Vector3[])v.Clone(); var sb = new System.Text.StringBuilder("[hero meshy] arms fitted to the soldier's joints:");
        foreach (var side in new[] { "Left", "Right" })
        {
            float sg = Mathf.Sign(J(side + "Hand").x); Vector3 sh = J(side + "Arm");
            float k0 = Mathf.Abs(sh.x) + 0.05f, yMin = sh.y - 0.25f;
            Vector3 me = mj[side + "ForeArm"], mw = mj[side + "Hand"], se = J(side + "ForeArm"), sw = J(side + "Hand");
            float k1 = Mathf.Abs(me.x), k2 = Mathf.Abs(mw.x), t1 = Mathf.Abs(se.x), t2 = Mathf.Abs(sw.x);
            if (!(k0 < k1 && k1 < k2 && k0 < t1 && t1 < t2)) { sb.Append($" {side}: joints out of order, left as it is"); continue; }
            Vector3 de = se - me, dw = sw - mw; de.x = 0; dw.x = 0; int n = 0;
            for (int i = 0; i < v.Length; i++)
            {
                var p = v[i]; if (Mathf.Sign(p.x) != sg || p.y < yMin) continue; float ax = Mathf.Abs(p.x); if (ax <= k0) continue;
                float nx; Vector3 d;
                if (ax <= k1) { float t = (ax - k0) / (k1 - k0); nx = k0 + t * (t1 - k0); d = de * t; }
                else if (ax <= k2) { float t = (ax - k1) / (k2 - k1); nx = t1 + t * (t2 - t1); d = Vector3.Lerp(de, dw, t); }
                else { nx = ax + (t2 - k2); d = dw; }
                o[i] = new Vector3(sg * nx, p.y + d.y, p.z + d.z); n++;
            }
            sb.Append($" {side}: {n} points, elbow {(k1 - t1) * 100:F1} cm and wrist {(k2 - t2) * 100:F1} cm in;");
        }
        Debug.Log(sb.ToString());
        SculptArms(o, uv);
        return FitHands(o, uv);
    }

    // THE SHINE (owner, 10 Dec 2026, the AAA brief: "skin, eyes and cloth each its own sheen"): one material for all of
    // him had one smoothness, 0.22 - the eyes as dull as the cotton, the cotton as glossy as the skin. A mask now (its alpha,
    // URP's metallic map): the eyes 0.92 (wet, a catchlight), the face and the bare hands 0.42/0.40, the hair 0.30, the
    // cloth, the webbing and the carrier 0.12. Two of them (Resources/HeroOutfits/shine_*.png, from face.py): the forearms
    // are skin with the sleeves rolled and cloth with them down; HeroOutfit puts on the one for the sleeves he wears.
    public static void Shine()
    {
        foreach (var n in new[] { "shine_rolled", "shine_long" })
        {
            var path = "Assets/Benghazi/Resources/HeroOutfits/" + n + ".png";
            if (AssetImporter.GetAtPath(path) is TextureImporter ti) { ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.maxTextureSize = 2048; ti.mipmapEnabled = true; ti.SaveAndReimport(); }
        }
        var mat = AssetDatabase.LoadAssetAtPath<Material>(OutMat);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Benghazi/Resources/HeroOutfits/shine_rolled.png");
        if (!mat || !tex) { Debug.LogWarning("[hero meshy] shine: no material or mask"); return; }
        mat.SetTexture("_MetallicGlossMap", tex); mat.EnableKeyword("_METALLICSPECGLOSSMAP"); mat.SetFloat("_Smoothness", 1f); mat.SetFloat("_SmoothnessTextureChannel", 0f); mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat); AssetDatabase.SaveAssets(); Debug.Log("[hero meshy] shine: the mask on " + mat.name);
    }

    // THE SHOULDER'S CAP TURNS WITH THE ARM (owner, 10 Dec 2026, the AAA brief: "the shelf on his shoulders - the deltoid
    // must turn with the arm"). Measured (Joints): Meshy's shoulder joint is 4.9 cm out, 3.1 up and 1.8 back of the
    // soldier's he is skinned to, and its weights hand the cap over to the upper arm in 4 cm - 0.05 two centimetres
    // inside the soldier's joint, 0.76 two outside. With the arm down, the cap's inner half stayed with the collarbone
    // and the chest, the outer half went down with the arm about a pivot 5 cm in from its own, and between them the
    // sleeve's top stood up as a ledge. The upper arm's share is now eased in over the whole cap instead: none 4 cm inside
    // the soldier's joint, all of it 3 cm past Meshy's (a smooth step), and less of it below the joint (the armpit and
    // the side of the chest stay with the trunk). Only ever raised; the rest of each point's weight is shared as it was.
    // The skeleton and every other weight are untouched; HeroMeshy.Run without this step gives the old cap back.
    public static bool CapEase = false;          // (off since the shoulder takes Meshy's own weights: ShoulderMeshyWeights)
    static void ShoulderCap(Mesh hero)
    {
        if (!CapEase || !hero) return;
        var hv = hero.vertices; var mj = MeshyJoints(hv, hero.uv, ("LeftShoulder", "LeftArm"), ("RightShoulder", "RightArm"));
        if (mj == null) { Debug.LogWarning("[hero meshy] shoulder cap: no Meshy joints"); return; }
        var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyBodies.SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        var sNames = soldier.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray(); var bp = hero.bindposes;
        Vector3 J(string n) => bp[System.Array.IndexOf(sNames, n)].inverse.GetColumn(3);
        var w = hero.boneWeights; var sb = new System.Text.StringBuilder("[hero meshy] shoulder cap eased onto the upper arm:");
        foreach (var side in new[] { "Left", "Right" })
        {
            int arm = System.Array.IndexOf(sNames, side + "Arm"); if (arm < 0) continue;
            var sj = J(side + "Arm"); var m = mj[side + "Arm"]; float sg = Mathf.Sign(sj.x);
            float x0 = Mathf.Abs(sj.x) - 0.04f, x1 = Mathf.Abs(m.x) + 0.03f; int n = 0; float added = 0;
            for (int i = 0; i < hv.Length; i++)
            {
                var p = hv[i]; float ax = Mathf.Abs(p.x); if (Mathf.Sign(p.x) != sg || ax < x0 || ax > x1 + 0.02f || Mathf.Abs(p.z - sj.z) > 0.13f || p.y < sj.y - 0.12f || p.y > sj.y + 0.20f) continue;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(x0, x1, ax)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(sj.y - 0.10f, sj.y - 0.02f, p.y));
                var bw = w[i]; int[] ix = { bw.boneIndex0, bw.boneIndex1, bw.boneIndex2, bw.boneIndex3 }; float[] wt = { bw.weight0, bw.weight1, bw.weight2, bw.weight3 };
                float cur = 0; int slot = -1; for (int k = 0; k < 4; k++) if (ix[k] == arm) { cur += wt[k]; slot = k; }
                if (t <= cur + 1e-3f) continue;
                if (slot < 0) { slot = 0; for (int k = 1; k < 4; k++) if (wt[k] < wt[slot]) slot = k; float lost = wt[slot]; ix[slot] = arm; wt[slot] = 0; float rest0 = 1f - lost; if (rest0 > 1e-4f) for (int k = 0; k < 4; k++) if (k != slot) wt[k] /= rest0; cur = 0; }
                float rest = 1f - cur, keep = rest > 1e-4f ? (1f - t) / rest : 0f;
                for (int k = 0; k < 4; k++) wt[k] = k == slot ? t : wt[k] * keep;
                // (sorted heaviest first, as Unity keeps them)
                var order = Enumerable.Range(0, 4).OrderByDescending(k => wt[k]).ToArray();
                w[i] = new BoneWeight { boneIndex0 = ix[order[0]], weight0 = wt[order[0]], boneIndex1 = ix[order[1]], weight1 = wt[order[1]], boneIndex2 = ix[order[2]], weight2 = wt[order[2]], boneIndex3 = ix[order[3]], weight3 = wt[order[3]] };
                added += t - cur; n++;
            }
            sb.Append($" {side}: {n} points, from {x0 * 100:F1} to {x1 * 100:F1} cm out, upper arm's share up {added / Mathf.Max(1, n):F2} on average;");
        }
        hero.boneWeights = w; EditorUtility.SetDirty(hero); Debug.Log(sb.ToString());
    }

    // THE WINGS ON HIS SHOULDERS (owner, 10 Dec 2026, his picture ringed red: "two triangles stand out over the shoulders
    // when the arms come down"). Measured (ShoulderProbe, the set-up screen, rifle at 45 deg): the widest point of the left
    // shoulder stood 14 cm over the joint, 39.0 cm out - 3.3 cm past the upper arm. Its points (#58793 and its
    // neighbours) lie in the T on top of the shoulder, 20.7 cm out at 156.7 cm - above and inside the joint - and the
    // upper arm held them whole: EnemyBodies skins every point from the soldier's nearest, and the soldier's shoulder is
    // narrower, so the nearest to the top of Meshy's was the soldier's upper arm. Turned down with the arm, a point above
    // and inside the joint swings out: the wing; the pivot shapes lifted it 5.9 cm more. Meshy's own rig, made for this
    // very mesh, shares that top between the collarbone and the arm about its own joint; its weights are taken here for the
    // whole shoulder (each point from Meshy's point at the same place on the UV sheet, the bones by name - the same
    // Mixamo skeleton), eased into the weights it had over 4-6 cm at the edges (down the upper arm, under the armpit), and
    // HeroShoulder turns them about Meshy's joint at the full gain: Meshy's own shoulder.
    public static bool MeshyCap = true;
    static void ShoulderMeshyWeights(Mesh hero)
    {
        if (!MeshyCap || !hero) return;
        var src = System.Environment.GetEnvironmentVariable("MESHY_RIG") ?? Rig;
        if (!System.IO.File.Exists(src)) { Debug.LogWarning("[hero meshy] shoulder weights: no Meshy rig at " + src); return; }
        var hv = hero.vertices; var huv = hero.uv; var hw = hero.boneWeights;
        var mj = MeshyJoints(hv, huv, ("LeftShoulder", "LeftArm"), ("RightShoulder", "RightArm"), ("LeftArm", "LeftForeArm"), ("RightArm", "RightForeArm"));
        if (mj == null) { Debug.LogWarning("[hero meshy] shoulder weights: no Meshy joints"); return; }
        System.IO.Directory.CreateDirectory(MeshyClips.Tmp); AssetDatabase.Refresh();
        string tmp = MeshyClips.Tmp + "/rig.fbx"; System.IO.File.Copy(src, tmp, true);
        MeshyClipImport.FirstPass.Add(tmp); AssetDatabase.ImportAsset(tmp, ImportAssetOptions.ForceSynchronousImport); MeshyClipImport.FirstPass.Remove(tmp);
        try
        {
            var msmr = AssetDatabase.LoadAssetAtPath<GameObject>(tmp).GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.sharedMesh ? r.sharedMesh.vertexCount : 0).First();
            var mm = msmr.sharedMesh; var muv = mm.uv; var mw = mm.boneWeights; var mNames = msmr.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray();
            var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyBodies.SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
            var sNames = soldier.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray();
            int[] map = mNames.Select(n => System.Array.IndexOf(sNames, n)).ToArray();
            var bp = hero.bindposes; Vector3 J(string n) => bp[System.Array.IndexOf(sNames, n)].inverse.GetColumn(3);
            const float Cell = 0.004f; var grid = new Dictionary<(int, int), List<int>>();
            for (int j = 0; j < muv.Length; j++) { var c = (Mathf.FloorToInt(muv[j].x / Cell), Mathf.FloorToInt(muv[j].y / Cell)); if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<int>(); l.Add(j); }
            var sb = new System.Text.StringBuilder("[hero meshy] shoulder weights from Meshy's own rig:");
            foreach (var side in new[] { "Left", "Right" })
            {
                int arm = System.Array.IndexOf(sNames, side + "Arm"), fore = System.Array.IndexOf(sNames, side + "ForeArm");
                Vector3 sj = J(side + "Arm"), m = mj[side + "Arm"], el = mj[side + "ForeArm"]; float sg = Mathf.Sign(sj.x); var axis = el - m;
                int n = 0, top = 0; float armBefore = 0, armAfter = 0;
                for (int i = 0; i < hv.Length; i++)
                {
                    var p = hv[i]; if (Mathf.Sign(p.x) != sg || Mathf.Abs(p.x) < 0.07f || Mathf.Abs(p.z - m.z) > 0.17f || p.y < m.y - 0.20f || p.y > m.y + 0.20f) continue;
                    var w = hw[i]; float Wt(int b) => (w.boneIndex0 == b ? w.weight0 : 0) + (w.boneIndex1 == b ? w.weight1 : 0) + (w.boneIndex2 == b ? w.weight2 : 0) + (w.boneIndex3 == b ? w.weight3 : 0);
                    if (Wt(fore) > 0.3f) continue;
                    // how far it is taken over: all of it on the cap and the top, eased out down the upper arm (from 35 to 55 % of
                    // the way to the elbow), down the side (8 to 16 cm under the joint) and in toward the neck (9 to 7 cm out)
                    float t = Vector3.Dot(p - m, axis) / axis.sqrMagnitude;
                    float r = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.55f, t)))
                            * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(m.y - 0.17f, m.y - 0.09f, p.y))
                            * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.07f, 0.09f, Mathf.Abs(p.x)));
                    if (r < 0.01f) continue;
                    var c = (Mathf.FloorToInt(huv[i].x / Cell), Mathf.FloorToInt(huv[i].y / Cell)); int best = -1; float bd = float.MaxValue;
                    for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (grid.TryGetValue((c.Item1 + dx, c.Item2 + dy), out var l)) foreach (int j in l) { float d = (muv[j] - huv[i]).sqrMagnitude; if (d < bd) { bd = d; best = j; } }
                    if (best < 0 || bd > 0.003f * 0.003f) continue;
                    var acc = new Dictionary<int, float>();
                    void Add(int bi, float x) { if (x <= 0 || bi < 0) return; acc.TryGetValue(bi, out float o); acc[bi] = o + x; }
                    var q = mw[best]; float mapped = 0;
                    foreach (var (bi, x) in new[] { (q.boneIndex0, q.weight0), (q.boneIndex1, q.weight1), (q.boneIndex2, q.weight2), (q.boneIndex3, q.weight3) }) if (x > 0 && map[bi] >= 0) { Add(map[bi], x * r); mapped += x; }
                    if (mapped < 0.95f) continue;          // (a bone the soldier has not: left as it was)
                    var keys = acc.Keys.ToList(); foreach (var kk in keys) acc[kk] /= mapped;
                    Add(w.boneIndex0, w.weight0 * (1 - r)); Add(w.boneIndex1, w.weight1 * (1 - r)); Add(w.boneIndex2, w.weight2 * (1 - r)); Add(w.boneIndex3, w.weight3 * (1 - r));
                    var best4 = acc.OrderByDescending(kv => kv.Value).Take(4).ToArray(); float sum = best4.Sum(kv => kv.Value); if (sum <= 0) continue;
                    armBefore += Wt(arm);
                    var nw = new BoneWeight();
                    if (best4.Length > 0) { nw.boneIndex0 = best4[0].Key; nw.weight0 = best4[0].Value / sum; }
                    if (best4.Length > 1) { nw.boneIndex1 = best4[1].Key; nw.weight1 = best4[1].Value / sum; }
                    if (best4.Length > 2) { nw.boneIndex2 = best4[2].Key; nw.weight2 = best4[2].Value / sum; }
                    if (best4.Length > 3) { nw.boneIndex3 = best4[3].Key; nw.weight3 = best4[3].Value / sum; }
                    hw[i] = nw; n++;
                    armAfter += (nw.boneIndex0 == arm ? nw.weight0 : 0) + (nw.boneIndex1 == arm ? nw.weight1 : 0) + (nw.boneIndex2 == arm ? nw.weight2 : 0) + (nw.boneIndex3 == arm ? nw.weight3 : 0);
                    if (p.y > m.y + 0.03f && Mathf.Abs(p.x) < Mathf.Abs(m.x) + 0.02f) top++;
                }
                sb.Append($" {side}: {n} points ({top} on the top), the upper arm's share {armBefore / Mathf.Max(1, n):F2} -> {armAfter / Mathf.Max(1, n):F2} on average; Meshy's joint {(m.x - sj.x) * 100 * sg:F1} cm out, {(m.y - sj.y) * 100:F1} up of the soldier's;");
            }
            hero.boneWeights = hw; EditorUtility.SetDirty(hero); Debug.Log(sb.ToString());
        }
        finally { AssetDatabase.DeleteAsset(tmp); }
    }

    // THE DELTOID KEPT FULL (owner, 10 Dec 2026: "the left shoulder 1.3 cm narrower - give it back"). With Meshy's own
    // shoulder and the full turn about his joint the wing went, and with it 1.3 cm of the shoulder's width at the upper
    // arm (ShoulderProbe, the set-up screen: 35.7 -> 34.4 cm from his middle). The deltoid is filled back out: the upper
    // arm's points (the arm holding half of them or more) from the joint to 40 % of the way to the elbow are moved away
    // from the arm's own line, most at 15 % (DeltoidGain at the outside of the cap - what hangs outermost with the arm down
    // - a third of it in front, behind and under), easing to nothing at both ends: a rounder cap, not a ridge. Moves only
    // points, never the UVs; the normals barely turn (the whole round of the arm is moved out together).
    public static float DeltoidGain = 0.016f;
    static void DeltoidFill(Mesh hero)
    {
        if (!hero || DeltoidGain <= 0) return;
        var hv = hero.vertices; var hw = hero.boneWeights;
        var mj = MeshyJoints(hv, hero.uv, ("LeftShoulder", "LeftArm"), ("RightShoulder", "RightArm"), ("LeftArm", "LeftForeArm"), ("RightArm", "RightForeArm"));
        if (mj == null) { Debug.LogWarning("[hero meshy] deltoid: no Meshy joints"); return; }
        var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyBodies.SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        var sNames = soldier.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray();
        var sb = new System.Text.StringBuilder("[hero meshy] deltoid filled:");
        foreach (var side in new[] { "Left", "Right" })
        {
            int arm = System.Array.IndexOf(sNames, side + "Arm"); if (arm < 0) continue;
            Vector3 m = mj[side + "Arm"], el = mj[side + "ForeArm"], ax = el - m; float len = ax.magnitude; var dir = ax / len;
            int n = 0; float most = 0;
            // (the arm's share taken per place, the most of any point there: the copies of a point along a UV seam may hold
            // a little different weights, and moved by different amounts the seam would open)
            float A(BoneWeight w) => (w.boneIndex0 == arm ? w.weight0 : 0) + (w.boneIndex1 == arm ? w.weight1 : 0) + (w.boneIndex2 == arm ? w.weight2 : 0) + (w.boneIndex3 == arm ? w.weight3 : 0);
            var place = new Dictionary<Vector3Int, float>();
            Vector3Int Key(Vector3 p) => new(Mathf.RoundToInt(p.x * 1e5f), Mathf.RoundToInt(p.y * 1e5f), Mathf.RoundToInt(p.z * 1e5f));
            for (int i = 0; i < hv.Length; i++) { var k = Key(hv[i]); float a0 = A(hw[i]); if (!place.TryGetValue(k, out var o) || a0 > o) place[k] = a0; }
            var orig = (Vector3[])hv.Clone();
            for (int i = 0; i < hv.Length; i++)
            {
                float a = place[Key(orig[i])];
                if (a < 0.5f) continue;
                float t = Vector3.Dot(orig[i] - m, dir) / len; if (t < 0.10f || t > 0.55f) continue;
                var radial = orig[i] - m - dir * (t * len); float rl = radial.magnitude; if (rl < 0.02f || rl > 0.12f) continue;
                var rd = radial / rl;
                // (first at 15 %: the shapes lift the top of the cap 6-8 cm with the arm down, and a bulge there stood over the
                // shoulder line - a new small wing, 0.6 cm. At 30 % it is the side of the arm under the joint)
                float bell = t < 0.10f ? 0f : Mathf.Exp(-0.5f * Mathf.Pow((t - 0.30f) / 0.10f, 2f)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, 0.18f, t));
                float outer = Mathf.Lerp(0.33f, 1f, Mathf.Clamp01(Vector3.Dot(rd, Vector3.up)));          // the T's top is the outside of the arm hanging down
                float d = DeltoidGain * bell * outer * Mathf.InverseLerp(0.5f, 0.8f, a);
                if (d < 1e-5f) continue;
                hv[i] = orig[i] + rd * d; n++; most = Mathf.Max(most, d);
            }
            sb.Append($" {side}: {n} points, most {most * 1000:F1} mm;");
        }
        hero.vertices = hv; hero.RecalculateBounds(); EditorUtility.SetDirty(hero); Debug.Log(sb.ToString());
    }


    // THE DELTOID THE WIDEST (owner, 11 Dec 2026, the preview with two circles: "the cap narrow and sloping in, and under
    // it, mid upper arm, a lump - the sleeve's pocket and the triceps - wider than the deltoid itself, then a step before
    // the elbow"). Measured in the rifle stand with the shoulder's shapes on (ArmProbe), the outline off the arm's axis on
    // its outer side: right 99 mm at the deltoid (t 0.15), 96 at 0.22, then 104 at 0.26 - the pocket's top, and
    // DeltoidFill's 16 mm at 0.30; left 107 -> 110 at 0.30. Worked where the owner sees it, in that stand: the player
    // posed ("up idle", HeroShoulder's shapes as the game sets them), per arm the outline of 24 angles round it, bin by bin
    // down it; (1) the deltoid filled 6 mm at t 0.16 - the front, the outside and the back of it, never the top of the
    // cap (the old wings) nor the inside; (2) from t 0.16 to 0.55 (the groove under the cap in it), the outside (within ~75 degrees of it: in the stand the pocket faces half forward), the pocket and
    // the lumps faired away: the radius smoothed over the surface (150 passes, the region's edge held) and a fifth of the
    // relief given back (15 %) - the pocket's 15 mm edge 2-3 mm, the pocket still drawn on the cloth; (3) what groove is left under
    // the cap filled to the straight line from the cap to t 0.32, raised only, 10 mm at the most. The inside (the armpit's
    // side), the top of the cap, the elbow and the forearm are not touched; 20 mm in and 10 out at the most. Each move
    // taken back to the bind space through the inverse of the point's own skinning; moved by place, never by copy, so no UV seam opens; the normals made again, welded.
    // (A first try in the bind space, 11 Dec: there the deltoid is not at the stand's 0.15 - the shoulder's shapes slide
    // the top of the arm 3.5 cm - and the envelope cut the biceps 35 mm. Hence the stand. Then a falling envelope, and a
    // straight taper, on the outline: both caught on the pocket's top corner, 35-45 degrees round, and dug a groove under
    // the cap; and a few mm on the outline left the pocket's edges as they were in the pictures. Hence the fairing.)
    public static float ArmFill = 0.006f, ArmPullMost = 0.020f, ArmRaiseMost = 0.010f, ArmRelief = 0.15f; public static int ArmPasses = 150;
    static void ArmEnvelope(Mesh hero)
    {
        if (!hero) return;
        var root = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath));
        try
        {
            var anim = root.GetComponentInChildren<Animator>();
            var body = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.sharedMesh && r.sharedMesh.name.StartsWith("PlayerBody"));
            body.sharedMesh = hero;
            for (int b = 0; b < hero.blendShapeCount; b++) body.SetBlendShapeWeight(b, 0f);
            var clip = anim.runtimeAnimatorController.animationClips.FirstOrDefault(c => c.name == "up idle");
            if (!clip) { Debug.LogWarning("[hero meshy] arm envelope: no 'up idle' clip"); return; }
            AnimationMode.StartAnimationMode();
            try
            {
                AnimationMode.SampleAnimationClip(anim.gameObject, clip, 0.5f);
                HeroShoulder.Attach(body); var hs = body.GetComponent<HeroShoulder>();
                if (hs) typeof(HeroShoulder).GetMethod("LateUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(hs, null);
                Sculpt(hero, root, anim, body);
            }
            finally { AnimationMode.StopAnimationMode(); }
        }
        finally { Object.DestroyImmediate(root); }
    }

    static void Sculpt(Mesh hero, GameObject man, Animator anim, SkinnedMeshRenderer body)
    {
        var baked = new Mesh(); body.BakeMesh(baked, true);
        var v = hero.vertices; int n = v.Length; var bw = hero.boneWeights; var bones = body.bones; var bp = hero.bindposes;
        var Lr = body.transform.localToWorldMatrix; var pv = baked.vertices; var w = new Vector3[n];
        for (int i = 0; i < n; i++) w[i] = Lr.MultiplyPoint3x4(pv[i]);
        Object.DestroyImmediate(baked);
        System.Func<Vector3, Vector3Int> key = p => new Vector3Int(Mathf.RoundToInt(p.x * 1e5f), Mathf.RoundToInt(p.y * 1e5f), Mathf.RoundToInt(p.z * 1e5f));
        var keys = new Vector3Int[n]; for (int i = 0; i < n; i++) keys[i] = key(v[i]);
        Matrix4x4 Skin(int i)          // the point's own skinning, bind space to the world (3x3 part)
        {
            var b = bw[i]; var m = new Matrix4x4();
            void Add(int bi, float wt) { if (wt <= 0f || bi < 0 || bi >= bones.Length || !bones[bi]) return; var k = bones[bi].localToWorldMatrix * bp[bi]; for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) m[r, c] += k[r, c] * wt; }
            Add(b.boneIndex0, b.weight0); Add(b.boneIndex1, b.weight1); Add(b.boneIndex2, b.weight2); Add(b.boneIndex3, b.weight3); m[3, 3] = 1f; return m;
        }
        const int NS = 24, NB = 40; const float DT = 0.02f;
        var tris = new List<int>(); for (int sm = 0; sm < hero.subMeshCount; sm++) tris.AddRange(hero.GetTriangles(sm));
        var moved = new bool[n]; var sb = new System.Text.StringBuilder("[hero meshy] arm envelope (the rifle stand):");
        foreach (var (side, armB, foreB) in new[] { ("Left", HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm), ("Right", HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm) })
        {
            Transform A = anim.GetBoneTransform(armB), F = anim.GetBoneTransform(foreB); int ia = System.Array.IndexOf(bones, A), ifo = System.Array.IndexOf(bones, F); if (ia < 0 || ifo < 0) continue;
            float Share(BoneWeight b) => (b.boneIndex0 == ia || b.boneIndex0 == ifo ? b.weight0 : 0) + (b.boneIndex1 == ia || b.boneIndex1 == ifo ? b.weight1 : 0) + (b.boneIndex2 == ia || b.boneIndex2 == ifo ? b.weight2 : 0) + (b.boneIndex3 == ia || b.boneIndex3 == ifo ? b.weight3 : 0);
            var place = new Dictionary<Vector3Int, (float a, int i)>();
            for (int i = 0; i < n; i++) { float a0 = Share(bw[i]); if (!place.TryGetValue(keys[i], out var o) || a0 > o.a) place[keys[i]] = (a0, i); }
            Vector3 S = A.position, E = F.position, u = (E - S).normalized; float L = (E - S).magnitude;
            var outDir = side == "Right" ? man.transform.right : -man.transform.right;
            Vector3 eo = Vector3.ProjectOnPlane(outDir, u).normalized, ef = Vector3.Cross(u, eo).normalized;
            (float t, float r, float ang, Vector3 rd) Polar(Vector3 p) { var d = p - S; float t = Vector3.Dot(d, u) / L; var r = d - u * (t * L); float rm = r.magnitude; return (t, rm, Mathf.Atan2(Vector3.Dot(r, ef), Vector3.Dot(r, eo)), rm > 1e-6f ? r / rm : Vector3.zero); }
            float SecF(float ang) => Mathf.Repeat((ang + Mathf.PI) / (2 * Mathf.PI) * NS - 0.5f, NS);
            float AngOf(int s) => ((s + 0.5f) / NS) * 2 * Mathf.PI - Mathf.PI;
            var R = new float[NS, NB]; for (int s = 0; s < NS; s++) for (int b = 0; b < NB; b++) R[s, b] = float.NaN;
            for (int i = 0; i < n; i++)
            {
                if (place[keys[i]].a < 0.5f) continue;
                var (t, r, ang, _) = Polar(w[i]); if (t < 0f || t >= NB * DT || r > 0.14f) continue;
                int s = Mathf.RoundToInt(SecF(ang)) % NS, b = Mathf.Min(NB - 1, (int)(t / DT));
                if (float.IsNaN(R[s, b]) || r > R[s, b]) R[s, b] = r;
            }
            for (int pass = 0; pass < 8; pass++) for (int s = 0; s < NS; s++) for (int b = 0; b < NB; b++)
                    if (float.IsNaN(R[s, b])) { float a = 0; int c = 0; foreach (var (ds, db) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) { int s2 = (s + ds + NS) % NS, b2 = b + db; if (b2 < 0 || b2 >= NB || float.IsNaN(R[s2, b2])) continue; a += R[s2, b2]; c++; } if (c > 0) R[s, b] = a / c; }
            var Rs = new float[NS, NB];
            for (int s = 0; s < NS; s++) for (int b = 0; b < NB; b++) Rs[s, b] = 0.25f * R[(s + NS - 1) % NS, b] + 0.5f * R[s, b] + 0.25f * R[(s + 1) % NS, b];
            // (the angle 0 is the outside as seen from the front; +-90 the front and the back)
            float Fill(float t, float ang) => ArmFill * Mathf.Exp(-0.5f * Mathf.Pow((t - 0.16f) / 0.055f, 2f)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.07f, 0.12f, t)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.25f, 0.25f, Mathf.Cos(ang)));
            float Outer(float ang) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.40f, 0.75f, Mathf.Cos(ang)));
            // (2) the pocket and the lumps under the cap faired away: the arm's radius, in the stand, smoothed over the surface
            // itself (each place toward the mean of its neighbours, ArmPasses times, the places round the region held), then a fifth
            // of the relief given back - a 15 mm edge of the pocket becomes 3, its seams and folds still there, softer
            float Bil(float[,] Arr, float sf, float t) { float bf = Mathf.Clamp(t / DT - 0.5f, 0, NB - 1.001f); int s0 = (int)sf, b0 = (int)bf; float fs = sf - s0, fb = bf - b0; int s1 = (s0 + 1) % NS; s0 %= NS; return Mathf.Lerp(Mathf.Lerp(Arr[s0, b0], Arr[s1, b0], fs), Mathf.Lerp(Arr[s0, b0 + 1], Arr[s1, b0 + 1], fs), fb); }
            float Region(float t, float ang) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.13f, 0.19f, t)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.52f, 0.60f, t))) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.10f, 0.30f, Mathf.Cos(ang)));
            var info = new Dictionary<Vector3Int, (float t, float r, float ang, Vector3 rd, float wgt, float fill)>();
            foreach (var kv in place)
            {
                var (a, i) = kv.Value; if (a < 0.25f) continue;
                var (t, r, ang, rd) = Polar(w[i]); if (t < 0.06f || t > 0.66f || r > 0.14f || r < 0.01f) continue;
                float fa = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.6f, a));
                info[kv.Key] = (t, r, ang, rd, Region(t, ang) * fa, Fill(t, ang) * fa * Mathf.Clamp01((r - (Bil(Rs, SecF(ang), t) - 0.03f)) / 0.03f));
            }
            var nb = new Dictionary<Vector3Int, HashSet<Vector3Int>>();
            for (int k = 0; k < tris.Count; k += 3)
                for (int e = 0; e < 3; e++)
                {
                    var p0 = keys[tris[k + e]]; var p1 = keys[tris[k + (e + 1) % 3]];
                    if (!info.ContainsKey(p0) || !info.ContainsKey(p1)) continue;
                    if (!nb.TryGetValue(p0, out var s0n)) nb[p0] = s0n = new HashSet<Vector3Int>(); s0n.Add(p1);
                    if (!nb.TryGetValue(p1, out var s1n)) nb[p1] = s1n = new HashSet<Vector3Int>(); s1n.Add(p0);
                }
            var rsm = info.ToDictionary(x => x.Key, x => x.Value.r);
            for (int it = 0; it < ArmPasses; it++)
            {
                var next = new Dictionary<Vector3Int, float>(rsm.Count);
                foreach (var kv in rsm)
                {
                    var f = info[kv.Key]; if (f.wgt <= 0f || !nb.TryGetValue(kv.Key, out var ns) || ns.Count == 0) { next[kv.Key] = kv.Value; continue; }
                    float m = 0; foreach (var q in ns) m += rsm[q]; m /= ns.Count;
                    next[kv.Key] = Mathf.Lerp(kv.Value, m, 0.5f * f.wgt);
                }
                rsm = next;
            }
            var dPlace = new Dictionary<Vector3Int, Vector3>(); int np = 0; float most = 0, fillMost = 0;
            foreach (var kv in info)
            {
                var f = kv.Value; float faired = rsm[kv.Key] + ArmRelief * (f.r - rsm[kv.Key]);
                float dr = Mathf.Clamp((faired - f.r) * f.wgt, -ArmPullMost, ArmRaiseMost) + f.fill; if (Mathf.Abs(dr) < 1e-5f) continue;
                int i = place[kv.Key].i;
                dPlace[kv.Key] = Skin(i).inverse.MultiplyVector(f.rd * dr);          // (the world move back to the bind space: the point's skinning, undone)
                np++; most = Mathf.Max(most, Mathf.Abs(dr - f.fill)); fillMost = Mathf.Max(fillMost, f.fill);
            }
            // (3) the groove under the cap filled, never dug: the outline measured again after the fairing, and each outer
            // angle raised to the straight line from the cap (t 0.16) to 0.32 where it falls under it, 10 mm at the most -
            // on the right the pocket's corner, drawn in, had left the surface under it at 88 mm between 103 and 97
            {
                var R2 = new float[NS, NB]; for (int s2 = 0; s2 < NS; s2++) for (int b = 0; b < NB; b++) R2[s2, b] = float.NaN;
                var post = new Dictionary<Vector3Int, (float t, float r, float ang, Vector3 rd)>();
                foreach (var kv in info)
                {
                    var f = kv.Value; float dr0 = 0f; if (dPlace.TryGetValue(kv.Key, out var db)) dr0 = Vector3.Dot(Skin(place[kv.Key].i).MultiplyVector(db), f.rd);
                    var pp = Polar(w[place[kv.Key].i] + f.rd * dr0); post[kv.Key] = pp;
                    if (place[kv.Key].a < 0.5f || pp.t < 0f || pp.t >= NB * DT) continue;
                    int s2 = Mathf.RoundToInt(SecF(pp.ang)) % NS, b2 = Mathf.Min(NB - 1, (int)(pp.t / DT));
                    if (float.IsNaN(R2[s2, b2]) || pp.r > R2[s2, b2]) R2[s2, b2] = pp.r;
                }
                for (int pass = 0; pass < 8; pass++) for (int s2 = 0; s2 < NS; s2++) for (int b = 0; b < NB; b++)
                        if (float.IsNaN(R2[s2, b])) { float a2 = 0; int c = 0; foreach (var (ds, dbn) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) { int s3 = (s2 + ds + NS) % NS, b3 = b + dbn; if (b3 < 0 || b3 >= NB || float.IsNaN(R2[s3, b3])) continue; a2 += R2[s3, b3]; c++; } if (c > 0) R2[s2, b] = a2 / c; }
                var need = new float[NS, NB]; int g0 = Mathf.RoundToInt(0.16f / DT - 0.5f), g1 = Mathf.RoundToInt(0.32f / DT - 0.5f);
                for (int s2 = 0; s2 < NS; s2++)
                {
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.55f, Mathf.Cos(AngOf(s2))));
                    for (int b = g0 + 1; b < g1; b++) need[s2, b] = k * Mathf.Clamp(Mathf.Lerp(R2[s2, g0], R2[s2, g1], (float)(b - g0) / (g1 - g0)) - R2[s2, b], 0f, ArmRaiseMost);
                }
                var R2s = new float[NS, NB]; for (int s2 = 0; s2 < NS; s2++) for (int b = 0; b < NB; b++) R2s[s2, b] = R2[s2, b];
                float filled = 0;
                foreach (var kv in post)
                {
                    var pp = kv.Value; if (pp.t < 0.15f || pp.t > 0.33f) continue;
                    float sf = SecF(pp.ang), nd = Bil(need, sf, pp.t); if (nd < 1e-5f) continue;
                    float near = Mathf.Clamp01((pp.r - (Bil(R2s, sf, pp.t) - 0.02f)) / 0.02f), fa = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.6f, place[kv.Key].a));
                    float up = nd * near * fa; if (up < 1e-5f) continue;
                    var add = Skin(place[kv.Key].i).inverse.MultiplyVector(pp.rd * up);
                    dPlace[kv.Key] = dPlace.TryGetValue(kv.Key, out var d0) ? d0 + add : add; filled = Mathf.Max(filled, up);
                }
                sb.Append($" {side}: the groove under the cap filled {filled * 1000:F1} mm at the most;");
            }
            var wAfter = (Vector3[])w.Clone();
            for (int i = 0; i < n; i++) if (dPlace.TryGetValue(keys[i], out var d)) { v[i] += d; moved[i] = true; wAfter[i] = w[i] + Skin(i).MultiplyVector(d); }
            // (the outline of the outer side in the stand, as ArmProbe reads it: the farthest along the outside, square to the axis)
            string Prof(Vector3[] P, float minA = 0.5f) => string.Join(" ", new[] { 0.10f, 0.15f, 0.19f, 0.22f, 0.26f, 0.30f, 0.35f, 0.40f, 0.45f, 0.50f, 0.55f }.Select(t0 =>
            { float m = -1; for (int i = 0; i < n; i++) { if (place[keys[i]].a < minA) continue; var dd = P[i] - S; float t = Vector3.Dot(dd, u) / L; if (Mathf.Abs(t - t0) > 0.025f) continue; var r = dd - u * (t * L); if (r.magnitude > 0.13f) continue; m = Mathf.Max(m, Vector3.Dot(r, eo)); } return $"{t0:F2}:{m * 1000:F0}"; }));
            sb.Append($" {side}: {np} places, the deltoid +{fillMost * 1000:F1} mm, the most moved by the fairing {most * 1000:F1} mm; the outside before {Prof(w)}; after {Prof(wAfter)};");
        }
        // the normals again, around what moved, welded across the seams (as SculptFace)
        var nk = new Vector3Int[n]; for (int i = 0; i < n; i++) nk[i] = key(v[i]);
        var hotN = new HashSet<Vector3Int>(); for (int i = 0; i < n; i++) if (moved[i]) hotN.Add(nk[i]);
        var ring = new HashSet<Vector3Int>(hotN);
        for (int k = 0; k < tris.Count; k += 3) if (hotN.Contains(nk[tris[k]]) || hotN.Contains(nk[tris[k + 1]]) || hotN.Contains(nk[tris[k + 2]])) { ring.Add(nk[tris[k]]); ring.Add(nk[tris[k + 1]]); ring.Add(nk[tris[k + 2]]); }
        var acc = new Dictionary<Vector3Int, Vector3>();
        for (int k = 0; k < tris.Count; k += 3)
        {
            int a = tris[k], b = tris[k + 1], c = tris[k + 2];
            if (!ring.Contains(nk[a]) && !ring.Contains(nk[b]) && !ring.Contains(nk[c])) continue;
            var fn = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            foreach (int q in new[] { a, b, c }) if (ring.Contains(nk[q])) { acc.TryGetValue(nk[q], out var wv); acc[nk[q]] = wv + fn; }
        }
        var nr = hero.normals; var tg2 = hero.tangents; int renorm = 0;
        for (int i = 0; i < n; i++)
        {
            if (!ring.Contains(nk[i]) || !acc.TryGetValue(nk[i], out var wv) || wv.sqrMagnitude < 1e-14f) continue;
            var nn = wv.normalized; if (Vector3.Dot(nn, nr[i]) < 0.2f) continue;
            nr[i] = nn; renorm++;
            if (tg2 != null && tg2.Length == n) { var t3 = new Vector3(tg2[i].x, tg2[i].y, tg2[i].z); t3 = (t3 - nn * Vector3.Dot(t3, nn)).normalized; tg2[i] = new Vector4(t3.x, t3.y, t3.z, tg2[i].w); }
        }
        hero.vertices = v; hero.normals = nr; if (tg2 != null && tg2.Length == n) hero.tangents = tg2; hero.RecalculateBounds();
        EditorUtility.SetDirty(hero); sb.Append($" {renorm} normals made again"); Debug.Log(sb.ToString());
    }

    // THE SHOULDER TURNS ON HIS OWN JOINT (owner, 10 Dec 2026: "the shoulder: the fold stays because the pivot is still the
    // soldier's - how do I fix it?"). The arm turns about the soldier's joint, 4.9 cm in, 3.1 cm down and 1.8 cm forward
    // of the Meshy body's own; with the arm down from the T it was built in, the cap - the deltoid - swings about a point
    // inside the chest and its top sinks 7 cm below the trunk's shoulder line: the shelf. The skeleton is not moved (the
    // first-person arms, the aim and the eye all hang on it). Instead three corrective shapes a side (bind-space X, Y, Z:
    // each the cap's points moved 10 cm along that axis, the share falling from the cap to nothing at the elbow, times
    // the upper arm's own weight on the point); HeroShoulder sets them each frame to (Rarm^-1 Rclavicle - I)(m - s) - the
    // difference between turning about the hero's joint m and the soldier's s, in the bind space the shapes are in.
    // The pivot's offset is written in the shapes' names, "Pivot Left X|dx|dy|dz".
    public static void ShoulderPivot(Mesh hero)
    {
        if (!hero) return;
        var hv = hero.vertices; var mj = MeshyJoints(hv, hero.uv, ("LeftShoulder", "LeftArm"), ("RightShoulder", "RightArm"));
        if (mj == null) { Debug.LogWarning("[hero meshy] shoulder pivot: no Meshy joints"); return; }
        var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyBodies.SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        var sNames = soldier.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray(); var bp = hero.bindposes;
        Vector3 J(string n) => bp[System.Array.IndexOf(sNames, n)].inverse.GetColumn(3);
        // the shapes he has that are not these (SleevesDown, the face's) kept as they are
        var keep = new System.Collections.Generic.List<(string n, float w, Vector3[] dv, Vector3[] dn, Vector3[] dt)>();
        for (int b = 0; b < hero.blendShapeCount; b++)
        {
            var nm = hero.GetBlendShapeName(b); if (nm.StartsWith("Pivot ")) continue;
            for (int f = 0; f < hero.GetBlendShapeFrameCount(b); f++)
            { var dv = new Vector3[hv.Length]; var dn = new Vector3[hv.Length]; var dt = new Vector3[hv.Length]; hero.GetBlendShapeFrameVertices(b, f, dv, dn, dt); keep.Add((nm, hero.GetBlendShapeFrameWeight(b, f), dv, dn, dt)); }
        }
        hero.ClearBlendShapes();
        foreach (var k in keep) hero.AddBlendShapeFrame(k.n, k.w, k.dv, k.dn, k.dt);
        var w = hero.boneWeights; var sb = new System.Text.StringBuilder("[hero meshy] shoulder pivot shapes:");
        foreach (var side in new[] { "Left", "Right" })
        {
            int arm = System.Array.IndexOf(sNames, side + "Arm"); if (arm < 0) continue;
            Vector3 sj = J(side + "Arm"), se = J(side + "ForeArm"), m = mj[side + "Arm"], d = m - sj, ax = se - m;
            var share = new float[hv.Length]; int n = 0;
            for (int i = 0; i < hv.Length; i++)
            {
                var bw = w[i]; float a = (bw.boneIndex0 == arm ? bw.weight0 : 0) + (bw.boneIndex1 == arm ? bw.weight1 : 0) + (bw.boneIndex2 == arm ? bw.weight2 : 0) + (bw.boneIndex3 == arm ? bw.weight3 : 0);
                if (a < 0.002f) continue;
                float t = Vector3.Dot(hv[i] - m, ax) / ax.sqrMagnitude;
                float f = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.40f, 0.95f, t));
                share[i] = a * f; if (share[i] > 0.002f) n++;
            }
            foreach (var (an, axis) in new[] { ("X", Vector3.right), ("Y", Vector3.up), ("Z", Vector3.forward) })
            {
                var dv = new Vector3[hv.Length]; for (int i = 0; i < hv.Length; i++) dv[i] = axis * (0.1f * share[i]);
                hero.AddBlendShapeFrame($"Pivot {side} {an}|{d.x:F4}|{d.y:F4}|{d.z:F4}", 100f, dv, null, null);
            }
            sb.Append($" {side}: {n} points, his joint {d.x * 100:F1}, {d.y * 100:F1}, {d.z * 100:F1} cm from the soldier's;");
        }
        EditorUtility.SetDirty(hero); Debug.Log(sb.ToString());
    }
    // HIS FACE SHAPED TOWARD THE OWNER'S PICTURES (10 Dec 2026: "the brows, the nose, the lips, the chin"): Meshy's face
    // was round and soft - a short nose, full lips, a small chin. Moved a few millimetres, each by a smooth weight, on the
    // front of the head only and never on the eyelids: the brow ridge forward (2.8 mm), the bridge higher (to 4.5 mm at its
    // middle), the tip forward and down (3.2, 2.2 mm: a longer nose), the lips back into the mouth (1.1-1.3 mm: thinner), the
    // chin forward and down, broad (3.6, 1.5 mm: firmer and squarer), the cheeks in (3 mm: leaner). Worked out on the GLB in
    // Blender (sculptfn.py, rendered matte beside the pictures) in its frame - x his left, y back, z up, from the nose's tip -
    // and carried here from the tip of the nose found on this mesh. Only from the GLB (Run): run twice, it would move twice.
    // The normals of the points moved and their neighbours are made again from the faces, welded across UV seams.
    static readonly Vector3 TipB = new(0f, -0.08672f, 1.67803f);
    public static float CheekIn = 0.0012f, JawOut = 0.0020f;
    public static void SculptFace(Mesh hero)
    {
        if (!hero) return;
        var v = hero.vertices; int n = v.Length;
        int tip = -1; for (int i = 0; i < n; i++) if (v[i].y > 1.5f && v[i].y < 1.9f && Mathf.Abs(v[i].x) < 0.01f && (tip < 0 || v[i].z > v[tip].z)) tip = i;
        if (tip < 0) { Debug.LogWarning("[hero meshy] face: no nose found"); return; }
        float minY = v.Min(p => p.y), sc = (v[tip].y - minY) / TipB.z; var T = v[tip];
        static float G(float x, float y, float z, float cx, float cy, float cz, float sx, float sy, float sz) { float a = (x - cx) / sx, b = (y - cy) / sy, c = (z - cz) / sz; return Mathf.Exp(-0.5f * (a * a + b * b + c * c)); }
        var moved = new bool[n]; int count = 0; float most = 0f;
        for (int i = 0; i < n; i++)
        {
            var r = (v[i] - T) / sc; float x = -r.x, y = TipB.y - r.z, z = TipB.z + r.y;
            float face = Mathf.Clamp01((-y - 0.005f) / 0.03f) * (z > 1.55f && z < 1.80f ? 1f : 0f); if (face <= 0f) continue;
            float lid = Mathf.Clamp01((z - 1.722f) / 0.006f); float dx = 0, dy = 0, dz = 0;
            for (int s = -1; s <= 1; s += 2) dy -= 0.0028f * G(x, y, z, s * 0.033f, -0.060f, 1.737f, 0.016f, 0.02f, 0.007f) * lid;
            dy -= 0.0014f * G(x, y, z, 0, -0.066f, 1.733f, 0.012f, 0.02f, 0.007f) * lid;
            float t = Mathf.Clamp01((1.712f - z) / (1.712f - 1.676f));
            float ridge = (z < 1.718f && z > 1.668f) ? Mathf.Exp(-0.5f * (x / 0.0065f) * (x / 0.0065f)) * Mathf.Exp(-0.5f * Mathf.Pow((y + 0.075f + 0.012f * t) / 0.012f, 2)) : 0f;
            dy -= ridge * (0.0015f + 0.0030f * Mathf.Sin(t * Mathf.PI));
            float tp = G(x, y, z, 0, -0.086f, 1.674f, 0.010f, 0.012f, 0.008f); dy -= 0.0032f * tp; dz -= 0.0022f * tp;
            dy += 0.0011f * G(x, y, z, 0, -0.071f, 1.648f, 0.016f, 0.008f, 0.0045f) + 0.0013f * G(x, y, z, 0, -0.069f, 1.634f, 0.015f, 0.008f, 0.0045f);
            float ch = Mathf.Exp(-0.5f * Mathf.Pow(Mathf.Max(Mathf.Abs(x) - 0.012f, 0f) / 0.012f, 2)) * Mathf.Exp(-0.5f * Mathf.Pow((z - 1.600f) / 0.011f, 2)) * Mathf.Clamp01((-y - 0.03f) / 0.02f);
            dy -= 0.0036f * ch; dz -= 0.0015f * ch;
            // (10 Dec 2026, his two pictures, front and profile: a full face, broad at the jaw - the cheeks were taken in 3 mm,
            // now 1.2; the jaw's sides out 2 mm, low, toward its angle)
            for (int s = -1; s <= 1; s += 2) dx -= s * CheekIn * G(x, y, z, s * 0.060f, -0.035f, 1.655f, 0.018f, 0.02f, 0.02f);
            for (int s = -1; s <= 1; s += 2) dx += s * JawOut * G(x, y, z, s * 0.056f, -0.030f, 1.612f, 0.014f, 0.02f, 0.014f);
            var d = new Vector3(-dx, dz, -dy) * (face * sc);
            if (d.sqrMagnitude < 1e-12f) continue;
            v[i] += d; moved[i] = true; count++; most = Mathf.Max(most, d.magnitude);
        }
        // the normals again, around what moved
        System.Func<Vector3, Vector3Int> key = p => new Vector3Int(Mathf.RoundToInt(p.x * 1e5f), Mathf.RoundToInt(p.y * 1e5f), Mathf.RoundToInt(p.z * 1e5f));
        var keys = new Vector3Int[n]; for (int i = 0; i < n; i++) keys[i] = key(v[i]);
        var hot = new HashSet<Vector3Int>(); for (int i = 0; i < n; i++) if (moved[i]) hot.Add(keys[i]);
        var tris = new List<int>(); for (int sm = 0; sm < hero.subMeshCount; sm++) tris.AddRange(hero.GetTriangles(sm));
        var ring = new HashSet<Vector3Int>(hot);
        for (int k = 0; k < tris.Count; k += 3) if (hot.Contains(keys[tris[k]]) || hot.Contains(keys[tris[k + 1]]) || hot.Contains(keys[tris[k + 2]])) { ring.Add(keys[tris[k]]); ring.Add(keys[tris[k + 1]]); ring.Add(keys[tris[k + 2]]); }
        var acc = new Dictionary<Vector3Int, Vector3>();
        for (int k = 0; k < tris.Count; k += 3)
        {
            int a = tris[k], b = tris[k + 1], c = tris[k + 2];
            if (!ring.Contains(keys[a]) && !ring.Contains(keys[b]) && !ring.Contains(keys[c])) continue;
            var fn = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            foreach (int q in new[] { a, b, c }) if (ring.Contains(keys[q])) { acc.TryGetValue(keys[q], out var w); acc[keys[q]] = w + fn; }
        }
        var nr = hero.normals; var tg = hero.tangents; int renorm = 0;
        for (int i = 0; i < n; i++)
        {
            if (!ring.Contains(keys[i]) || !acc.TryGetValue(keys[i], out var w) || w.sqrMagnitude < 1e-14f) continue;
            var nn = w.normalized; if (Vector3.Dot(nn, nr[i]) < 0.2f) continue;          // (a point shared by a fold's two sides: left as it was)
            nr[i] = nn; renorm++;
            if (tg != null && tg.Length == n) { var t3 = new Vector3(tg[i].x, tg[i].y, tg[i].z); t3 = (t3 - nn * Vector3.Dot(t3, nn)).normalized; tg[i] = new Vector4(t3.x, t3.y, t3.z, tg[i].w); }
        }
        hero.vertices = v; hero.normals = nr; if (tg != null && tg.Length == n) hero.tangents = tg; hero.RecalculateBounds();
        EditorUtility.SetDirty(hero);
        Debug.Log($"[hero meshy] face: the nose's tip at {T.x:F4},{T.y:F4},{T.z:F4} (scale {sc:F3}), {count} points moved, most {most * 1000:F1} mm, {renorm} normals made again");
    }

    public static void PivotOnly() { ShoulderPivot(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh)); AssetDatabase.SaveAssets(); }

    // HIS FINGERS A MAN'S (owner, 10 Dec 2026: "the fingers thick"). Meshy's fingers out of the fingerless glove are
    // measured, each finger's root segment (its points held 0.8 or more by it, their distance from the bone's line, the
    // median, doubled), and drawn in toward the bone's line to a man's: thumb 2.4 cm (its root sits in the palm's ball), index 1.9, middle 1.95, ring 1.8,
    // little 1.6 - never by more than a quarter, never made thicker. Every point moves by the share each finger bone holds
    // of it, so the knuckles, held partly by the hand, ease in half way. Measured first: run again, it finds them at size.
    static readonly (string f, float d)[] FingerSize = { ("Thumb", 0.024f), ("Index", 0.019f), ("Middle", 0.0195f), ("Ring", 0.018f), ("Pinky", 0.016f) };
    public static void SlimFingers(Mesh hero)
    {
        if (!hero) return;
        var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyBodies.SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        var sNames = soldier.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray(); var bp = hero.bindposes;
        int Ix(string n) => System.Array.IndexOf(sNames, n);
        Vector3 J(int i) => bp[i].inverse.GetColumn(3);
        var v = hero.vertices; var w = hero.boneWeights; var o = (Vector3[])v.Clone(); var sb = new System.Text.StringBuilder("[hero meshy] fingers:");
        foreach (var side in new[] { "Left", "Right" })
            foreach (var (f, want) in FingerSize)
            {
                // the finger's segments: each bone to the next (the last to its end bone, or on as far again)
                var seg = new System.Collections.Generic.Dictionary<int, (Vector3 a, Vector3 b)>();
                for (int k = 1; k <= 3; k++)
                {
                    int bi = Ix($"{side}Hand{f}{k}"), ni = Ix($"{side}Hand{f}{k + 1}"); if (bi < 0) continue;
                    Vector3 a = J(bi), b = ni >= 0 ? J(ni) : a + (a - J(Ix($"{side}Hand{f}{k - 1}") >= 0 ? Ix($"{side}Hand{f}{k - 1}") : bi));
                    if ((b - a).sqrMagnitude < 1e-8f) b = a + (a - J(Ix(side + "Hand"))).normalized * 0.02f;
                    seg[bi] = (a, b);
                }
                if (seg.Count == 0) { sb.Append($" {side} {f}: no bones;"); continue; }
                float Rad(Vector3 p, (Vector3 a, Vector3 b) s, out Vector3 c) { var ab = s.b - s.a; float t = Mathf.Clamp01(Vector3.Dot(p - s.a, ab) / ab.sqrMagnitude); c = s.a + ab * t; return (p - c).magnitude; }
                // (measured over the whole finger: each point by the finger bone holding most of it, at 0.5 or more - Meshy's
                //  finger weights are spread over the joints, few points are held 0.8 by one bone)
                var rs = new System.Collections.Generic.List<float>();
                for (int i = 0; i < v.Length; i++)
                {
                    var bw = w[i]; int top = bw.boneIndex0; float tw = bw.weight0;
                    if (bw.weight1 > tw) { top = bw.boneIndex1; tw = bw.weight1; } if (bw.weight2 > tw) { top = bw.boneIndex2; tw = bw.weight2; } if (bw.weight3 > tw) { top = bw.boneIndex3; tw = bw.weight3; }
                    if (tw >= 0.5f && seg.TryGetValue(top, out var sg0)) rs.Add(Rad(v[i], sg0, out _));
                }
                if (rs.Count < 30) { sb.Append($" {side} {f}: {rs.Count} points;"); continue; }
                rs.Sort(); float dia = rs[rs.Count / 2] * 2f, k0 = Mathf.Clamp(want / dia, 0.75f, 1f); int n = 0;
                if (k0 < 0.995f)
                    for (int i = 0; i < v.Length; i++)
                    {
                        var bw = w[i]; Vector3 move = Vector3.zero; bool any = false;
                        void Do(int bi, float x) { if (x <= 0 || !seg.TryGetValue(bi, out var sg)) return; Rad(v[i], sg, out var c); move += (c + (v[i] - c) * k0 - v[i]) * x; any = true; }
                        Do(bw.boneIndex0, bw.weight0); Do(bw.boneIndex1, bw.weight1); Do(bw.boneIndex2, bw.weight2); Do(bw.boneIndex3, bw.weight3);
                        if (any) { o[i] += move; n++; }
                    }
                sb.Append($" {side} {f} {dia * 100:F2} cm -> {dia * k0 * 100:F2} ({n} points);");
            }
        hero.vertices = o; hero.RecalculateBounds(); EditorUtility.SetDirty(hero); Debug.Log(sb.ToString());
    }
    // HIS COLLAR ONE CLEAN EDGE (the cinema-polish brief: "a crisp tailored edge, no clipping"; 11 Dec 2026, the close-up at
    // three-quarters: a long flat sliver stood off the left leaf toward his throat and the leaves' edges were torn in teeth).
    // In the ring round his neck only (1.44-1.60 m, within 17 cm of the neck's line), a point standing more than 8 mm off the
    // mean of its neighbours - a spike, a tooth - is drawn 70% of the way to that mean, six times. Points that share a place
    // (the seams of the sheet) move as one. Only places change: the bones, weights, UVs, normals and blend shapes are the mesh's own.
    public static string CollarInfo = "";
    public static void CleanCollar(Mesh hero)
    {
        if (!hero) return;
        var v = hero.vertices; var tri = hero.triangles;
        var nk = Enumerable.Range(0, v.Length).Where(i => v[i].y > 1.57f && v[i].y < 1.59f && Mathf.Abs(v[i].x) < 0.08f).ToArray(); if (nk.Length < 10) { Debug.LogWarning("[hero meshy] collar: no neck"); return; }
        var axis = new Vector2(nk.Average(i => v[i].x), nk.Average(i => v[i].z));
        bool In(Vector3 p) => p.y > 1.44f && p.y < 1.60f && (new Vector2(p.x, p.z) - axis).magnitude < 0.17f;
        // one place, one point
        var key = new System.Collections.Generic.Dictionary<Vector3Int, int>(); var grp = new int[v.Length];
        Vector3Int K(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 1e5f), Mathf.RoundToInt(p.y * 1e5f), Mathf.RoundToInt(p.z * 1e5f));
        for (int i = 0; i < v.Length; i++) { var k = K(v[i]); if (!key.TryGetValue(k, out var g)) { g = key.Count; key[k] = g; } grp[i] = g; }
        var pos = new Vector3[key.Count]; for (int i = 0; i < v.Length; i++) pos[grp[i]] = v[i];
        var nb = new System.Collections.Generic.HashSet<int>[key.Count];
        for (int t = 0; t < tri.Length; t += 3)
            for (int k = 0; k < 3; k++)
            {
                int a0 = grp[tri[t + k]], a1 = grp[tri[t + (k + 1) % 3]]; if (a0 == a1) continue;
                (nb[a0] ??= new()).Add(a1); (nb[a1] ??= new()).Add(a0);
            }
        var zone = Enumerable.Range(0, pos.Length).Where(g => nb[g] != null && In(pos[g])).ToArray();
        var moved = new System.Collections.Generic.HashSet<int>(); float most = 0;
        for (int it = 0; it < 6; it++)
        {
            var np = (Vector3[])pos.Clone();
            foreach (var g in zone)
            {
                var m = Vector3.zero; foreach (var n in nb[g]) m += pos[n]; m /= nb[g].Count;
                float d = (pos[g] - m).magnitude; if (d <= 0.008f) continue;
                np[g] = Vector3.Lerp(pos[g], m, 0.7f); moved.Add(g); most = Mathf.Max(most, d);
            }
            pos = np;
        }
        for (int i = 0; i < v.Length; i++) v[i] = pos[grp[i]];
        hero.vertices = v; hero.RecalculateBounds(); EditorUtility.SetDirty(hero);
        CollarInfo = $"collar: {zone.Length} places round the neck (its line at {axis.x:F3}, {axis.y:F3}), {moved.Count} spikes and teeth drawn in, the worst {most * 100:F1} cm off its neighbours";
        Debug.Log("[hero meshy] " + CollarInfo);
    }
    public static void CollarOnly() { CleanCollar(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh)); AssetDatabase.SaveAssets(); }
    public static void FingersOnly() { SlimFingers(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh)); AssetDatabase.SaveAssets(); }

    // HIS ARMS A FIGHTER'S (owner, 9 Dec 2026, his picture beside the game: "the forearms, the biceps and the triceps -
    // compare and fix"). Measured on the fitted body (left arm, across x front-back, cm): upper arm 15.6x15.9 at a quarter,
    // 16.7x15.1 at the middle (the first measure, 11.1, was cut short by its own 9 cm reach: the sleeve hangs forward of
    // the bone), 14.7x14.9 at three quarters - a sleeve with little under it; forearm 10.9x9.9, 9.4x8.7, 6.7x7.1 - a
    // smooth taper, no brachioradialis. The sculpt: each point of the arm (by Meshy's own weights on the arm bones,
    // matched on the UV sheet) moved out from the bone's axis -
    //  upper arm: front and back (the biceps' belly and the triceps' long head, deepest past the middle) +10%, the sides
    //   -3% so the girth stays a man's; the deltoid's cap +5%;
    //  forearm: +7% all round at its upper third, the brachioradialis - the ridge from above the elbow down the thumb's
    //   side - a further 7 mm on that side, and the wrist flatter than deep (-6% / +4%);
    // nothing medial (toward the trunk and the carrier) grows, so the hanging arm meets nothing it did not before; the
    // hands are not touched, the cuff of the rolled sleeve keeps its own roll.
    static void SculptArms(Vector3[] v, Vector2[] uv)
    {
        var m = MeshyMatch(v, uv); if (m.w == null) return;
        var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyBodies.SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        var sNames = soldier.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray(); var bp = soldier.sharedMesh.bindposes;
        Vector3 J(string n) => bp[System.Array.IndexOf(sNames, n)].inverse.GetColumn(3);
        float Wt(int vi, string n) { var w = m.w[vi]; float s2 = 0; if (m.names[w.boneIndex0] == n) s2 += w.weight0; if (m.names[w.boneIndex1] == n) s2 += w.weight1; if (m.names[w.boneIndex2] == n) s2 += w.weight2; if (m.names[w.boneIndex3] == n) s2 += w.weight3; return s2; }
        float G(float t, float c, float w) => Mathf.Exp(-((t - c) / w) * ((t - c) / w));
        var o = (Vector3[])v.Clone(); var sb = new System.Text.StringBuilder("[hero meshy] arms sculpted:");
        foreach (var side in new[] { "Left", "Right" })
        {
            Vector3 S = J(side + "Arm"), E = J(side + "ForeArm"), Wr = J(side + "Hand");
            Vector3 u1 = (E - S).normalized, u2 = (Wr - E).normalized; float L1 = (E - S).magnitude, L2 = (Wr - E).magnitude;
            // the brachioradialis lies up and forward on the forearm as he stands in the T (palms down, thumbs forward)
            Vector3 br = new Vector3(0, 0.6f, 0.8f).normalized; int n = 0;
            for (int i = 0; i < v.Length; i++)
            {
                if (!m.ok[i]) continue;
                float wa = Wt(i, side + "Arm"), wf = Wt(i, side + "ForeArm"); if (wa + wf < 0.15f) continue;
                var p = v[i]; if (Mathf.Sign(p.x) != Mathf.Sign(Wr.x)) continue;
                Vector3 d = Vector3.zero;
                if (wa > 0.01f)
                {
                    float t = Vector3.Dot(p - S, u1) / L1;
                    if (t > -0.1f && t < 1.05f)
                    {
                        var r = p - S - u1 * (t * L1);
                        float g = G(t, 0.55f, 0.26f), dl = G(t, 0.15f, 0.14f);
                        float sz = 1f + 0.10f * g + 0.05f * dl, sy = 1f - 0.03f * g + 0.05f * dl;
                        d += new Vector3(0, r.y * (sy - 1f), r.z * (sz - 1f)) * wa;
                    }
                }
                if (wf > 0.01f)
                {
                    float t = Vector3.Dot(p - E, u2) / L2;
                    if (t > -0.05f && t < 1.0f)
                    {
                        var r = p - E - u2 * (t * L2); float end = Mathf.Clamp01((0.97f - t) / 0.12f);
                        float h = G(t, 0.3f, 0.3f) * end, k = Mathf.Clamp01((t - 0.7f) / 0.25f) * end;
                        float sz = 1f + 0.07f * h + 0.04f * k, sy = 1f + 0.07f * h - 0.06f * k;
                        var dd = new Vector3(0, r.y * (sy - 1f), r.z * (sz - 1f));
                        float ca = Vector3.Dot(r.normalized, br);
                        if (ca > 0.3f) dd += r.normalized * (0.007f * (ca - 0.3f) / 0.7f * G(t, 0.25f, 0.2f) * end);
                        d += dd * wf;
                    }
                }
                if (d != Vector3.zero) { o[i] = p + d; n++; }
            }
            sb.Append($" {side}: {n} points;");
        }
        System.Array.Copy(o, v, v.Length);
        // the girth after (the same slices as Joints: left arm, up-down x front-back)
        foreach (var (a, b) in new[] { ("LeftArm", "LeftForeArm"), ("LeftForeArm", "LeftHand") })
        {
            Vector3 p0 = J(a), p1 = J(b), ax = (p1 - p0).normalized; float len = (p1 - p0).magnitude;
            foreach (float f in new[] { 0.25f, 0.5f, 0.75f })
            {
                float lo = 1e9f, hi = -1e9f, flo = 1e9f, fhi = -1e9f;
                for (int i = 0; i < v.Length; i++)
                {
                    var d = v[i] - p0; float t = Vector3.Dot(d, ax) / len; if (Mathf.Abs(t - f) > 0.02f) continue;
                    var perp = d - ax * Vector3.Dot(d, ax); if (perp.magnitude > 0.13f) continue;
                    lo = Mathf.Min(lo, perp.y); hi = Mathf.Max(hi, perp.y); flo = Mathf.Min(flo, perp.z); fhi = Mathf.Max(fhi, perp.z);
                }
                sb.Append($" {a} at {f:F2}: {(hi - lo) * 100:F1} x {(fhi - flo) * 100:F1} cm;");
            }
        }
        Debug.Log(sb.ToString());
    }

    // THE SLEEVES DOWN AS CLOTH (owner, 9 Dec 2026: "in the long sleeves the print is painted on the skin of his forearm" -
    // the model's sleeves are rolled above the elbow, so a sleeve down was the bare forearm, hair and taper and all, in
    // the cloth's colour, with the rolled cuff still standing out above the elbow). A blend shape on the body,
    // "SleevesDown", which HeroOutfit turns on with any long-sleeved uniform: the rolled cuff is let down - its ring
    // brought to the line from the upper arm's sleeve just above it to the forearm just below, at each angle round the
    // arm its own - and the forearm wears a centimetre of cloth all round, narrowing to a cuff at the glove.
    static void SleevesDown(Mesh hero)
    {
        var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyBodies.SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        var sNames = soldier.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray(); var bp = soldier.sharedMesh.bindposes;
        Vector3 J(string n) => bp[System.Array.IndexOf(sNames, n)].inverse.GetColumn(3);
        var v = hero.vertices; var bw = hero.boneWeights; var dv = new Vector3[v.Length];
        float Wt(int vi, string n) { var w = bw[vi]; float s2 = 0; if (sNames[w.boneIndex0] == n) s2 += w.weight0; if (sNames[w.boneIndex1] == n) s2 += w.weight1; if (sNames[w.boneIndex2] == n) s2 += w.weight2; if (sNames[w.boneIndex3] == n) s2 += w.weight3; return s2; }
        const int Sec = 16; const float Cloth = 0.010f;
        var sb = new System.Text.StringBuilder("[hero meshy] sleeves down:");
        foreach (var side in new[] { "Left", "Right" })
        {
            Vector3 E = J(side + "ForeArm"), Wr = J(side + "Hand"); Vector3 u = (Wr - E).normalized; float L = (Wr - E).magnitude;
            Vector3 ey = Vector3.ProjectOnPlane(Vector3.up, u).normalized, ez = Vector3.Cross(u, ey);
            float sgn = Mathf.Sign(Wr.x);
            int Sector(Vector3 r) => (int)Mathf.Repeat(Mathf.Floor((Mathf.Atan2(Vector3.Dot(r, ez), Vector3.Dot(r, ey)) + Mathf.PI) / (2 * Mathf.PI) * Sec), Sec);
            var ringA = new System.Collections.Generic.List<float>[Sec]; var ringB = new System.Collections.Generic.List<float>[Sec];
            for (int k = 0; k < Sec; k++) { ringA[k] = new(); ringB[k] = new(); }
            bool Arm(int i) => Mathf.Sign(v[i].x) == sgn && Wt(i, side + "Hand") < 0.5f && (Wt(i, side + "Arm") + Wt(i, side + "ForeArm") > 0.2f);
            for (int i = 0; i < v.Length; i++)
            {
                if (!Arm(i)) continue;
                var d = v[i] - E; float t = Vector3.Dot(d, u) / L; var r = d - u * (t * L); if (r.magnitude > 0.12f) continue;
                if (t > -0.32f && t < -0.24f) ringA[Sector(r)].Add(r.magnitude);
                else if (t > 0.26f && t < 0.34f) ringB[Sector(r)].Add(r.magnitude);
            }
            float[] rA = new float[Sec], rB = new float[Sec];
            float Med(System.Collections.Generic.List<float> l) { if (l.Count == 0) return float.NaN; l.Sort(); return l[l.Count / 2]; }
            for (int k = 0; k < Sec; k++) { rA[k] = Med(ringA[k]); rB[k] = Med(ringB[k]); }
            for (int pass = 0; pass < Sec; pass++) for (int k = 0; k < Sec; k++)          // a sector with no points takes its neighbours'
                {
                    if (float.IsNaN(rA[k])) { float l = rA[(k + Sec - 1) % Sec], rr = rA[(k + 1) % Sec]; rA[k] = !float.IsNaN(l) && !float.IsNaN(rr) ? (l + rr) * 0.5f : !float.IsNaN(l) ? l : rr; }
                    if (float.IsNaN(rB[k])) { float l = rB[(k + Sec - 1) % Sec], rr = rB[(k + 1) % Sec]; rB[k] = !float.IsNaN(l) && !float.IsNaN(rr) ? (l + rr) * 0.5f : !float.IsNaN(l) ? l : rr; }
                }
            float At(float[] arr, Vector3 r)          // the ring's radius at this angle, between sectors
            {
                float a = (Mathf.Atan2(Vector3.Dot(r, ez), Vector3.Dot(r, ey)) + Mathf.PI) / (2 * Mathf.PI) * Sec - 0.5f; int k0 = Mathf.FloorToInt(Mathf.Repeat(a, Sec)); float f = Mathf.Repeat(a, Sec) - k0;
                return Mathf.Lerp(arr[k0 % Sec], arr[(k0 + 1) % Sec], f);
            }
            int n = 0; float cuffIn = 0, cuffN = 0;
            for (int i = 0; i < v.Length; i++)
            {
                if (!Arm(i)) continue;
                var d = v[i] - E; float t = Vector3.Dot(d, u) / L; var r = d - u * (t * L); float rm = r.magnitude; if (rm < 1e-4f || rm > 0.12f) continue;
                float target;
                if (t < -0.30f || t > 1.02f) continue;
                else if (t < 0.26f)
                {
                    float s = Mathf.SmoothStep(0, 1, Mathf.Clamp01((t + 0.24f) / 0.5f)); float line = Mathf.Lerp(At(rA, r), At(rB, r) + Cloth, s);
                    float fade = Mathf.Clamp01((t + 0.30f) / 0.06f);
                    target = Mathf.Lerp(rm, line, fade); if (t > -0.24f && t < 0.26f) { cuffIn += rm - line; cuffN++; }
                }
                else
                {
                    float c = t < 0.75f ? Cloth : t < 0.95f ? Mathf.Lerp(Cloth, 0.006f, (t - 0.75f) / 0.2f) : Mathf.Lerp(0.006f, 0f, (t - 0.95f) / 0.07f);
                    target = rm + c;
                }
                dv[i] = r / rm * (target - rm); n++;
            }
            sb.Append($" {side}: {n} points, the cuff let in {(cuffN > 0 ? cuffIn / cuffN * 1000 : 0):F1} mm on average;");
        }
        var tm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; tm.vertices = v.Select((p, i) => p + dv[i]).ToArray(); tm.SetTriangles(hero.triangles, 0); tm.RecalculateNormals();
        var n0 = hero.normals; var n1 = tm.normals; var dn = new Vector3[v.Length]; for (int i = 0; i < v.Length; i++) dn[i] = n1[i] - n0[i]; Object.DestroyImmediate(tm);
        hero.ClearBlendShapes(); hero.AddBlendShapeFrame("SleevesDown", 100f, dv, dn, null);
        EditorUtility.SetDirty(hero); Debug.Log(sb.ToString());
    }

    // HIS HANDS ON THE SKELETON'S FINGERS (owner, 9 Dec 2026: "the grip on the gun is a disaster, the fingers do not show
    // from the glove"). Measured: every joint of Meshy's fingers lay 2.3 - 3.3 cm off the soldier's finger bones (higher,
    // further back, the little finger spread 2.4 cm wider), so each finger the grip closed turned about a point beside it
    // and went into the gun. First the hand whole - the palm turned, moved and sized as one so that Meshy's wrist and
    // knuckles fall on the soldier's (least squares); then each finger, bone by bone, its joints on the soldier's: each
    // part of a finger carried from Meshy's joint to the soldier's and turned along the soldier's bone, its length
    // matched and its thickness kept; the end of the finger only turned. Each point moves by Meshy's own weights on
    // these bones, so the knuckles and the wrist blend; the forearm does not move.
    static readonly string[] Fingers = { "Thumb", "Index", "Middle", "Ring", "Pinky" };
    static Vector3[] FitHands(Vector3[] v, Vector2[] uv)
    {
        var m = MeshyMatch(v, uv); if (m.w == null) return v;
        var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyBodies.SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        var sNames = soldier.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray(); var bp = soldier.sharedMesh.bindposes;
        Vector3 S(string n) { int i = System.Array.IndexOf(sNames, n); return i < 0 ? new Vector3(float.NaN, 0, 0) : (Vector3)bp[i].inverse.GetColumn(3); }
        float Wt(int vi, string n) { var w = m.w[vi]; float s2 = 0; if (m.names[w.boneIndex0] == n) s2 += w.weight0; if (m.names[w.boneIndex1] == n) s2 += w.weight1; if (m.names[w.boneIndex2] == n) s2 += w.weight2; if (m.names[w.boneIndex3] == n) s2 += w.weight3; return s2; }
        Vector3 Ring(Vector3[] pts, string a, string b, out int n)
        {
            Vector3 sum = Vector3.zero; n = 0;
            for (int i = 0; i < pts.Length; i++) if (m.ok[i] && Wt(i, a) > 0.25f && Wt(i, b) > 0.25f) { sum += pts[i]; n++; }
            return n > 0 ? sum / n : Vector3.zero;
        }
        var o = (Vector3[])v.Clone(); var sb = new System.Text.StringBuilder("[hero meshy] hands fitted to the soldier's fingers:");
        foreach (var side in new[] { "Left", "Right" })
        {
            string H = side + "Hand";
            // Meshy's joints: the wrist and three of each finger (a ring too thin to find: carried on from the two before it)
            var J = new System.Collections.Generic.Dictionary<string, Vector3>(); J[H] = S(H);
            foreach (var f in Fingers)
            {
                string f1 = H + f + "1", f2 = H + f + "2", f3 = H + f + "3";
                var j1 = Ring(v, H, f1, out int n1); var j2 = Ring(v, f1, f2, out int n2); var j3 = Ring(v, f2, f3, out int n3);
                if (n1 < 3 || n2 < 3) continue;
                if (n3 < 3) j3 = j2 + (j2 - j1) * 0.8f;
                J[f1] = j1; J[f2] = j2; J[f3] = j3;
            }
            // the palm: Meshy's wrist and knuckles onto the soldier's (turned, moved, sized as one)
            var src = new System.Collections.Generic.List<Vector3> { J[H] }; var dst = new System.Collections.Generic.List<Vector3> { S(H) };
            foreach (var f in Fingers) if (J.ContainsKey(H + f + "1")) { src.Add(J[H + f + "1"]); dst.Add(S(H + f + "1")); }
            if (src.Count < 4) { sb.Append($" {side}: fingers not found"); continue; }
            var (rot, scl, cs, cd) = Similarity(src, dst);
            Vector3 Palm(Vector3 p) => cd + rot * ((p - cs) * scl);
            float before = 0, after = 0; for (int k = 0; k < src.Count; k++) { before += (src[k] - dst[k]).magnitude; after += (Palm(src[k]) - dst[k]).magnitude; }
            // each finger's parts: from Meshy's joint (on the palm as it now lies) to the soldier's
            var seg = new System.Collections.Generic.Dictionary<string, System.Func<Vector3, Vector3>>();
            foreach (var f in Fingers)
            {
                string f1 = H + f + "1", f2 = H + f + "2", f3 = H + f + "3"; if (!J.ContainsKey(f1)) continue;
                Vector3 a1 = Palm(J[f1]), a2 = Palm(J[f2]), a3 = Palm(J[f3]); Vector3 b1 = S(f1), b2 = S(f2), b3 = S(f3);
                if (float.IsNaN(b1.x) || float.IsNaN(b2.x) || float.IsNaN(b3.x)) continue;
                seg[f1] = Part(a1, a2, b1, b2, true); seg[f2] = Part(a2, a3, b2, b3, true);
                seg[f3] = Part(a3, a3 + (a3 - a2), b3, b3 + (b3 - b2).normalized * (a3 - a2).magnitude, false);
            }
            int moved = 0;
            for (int i = 0; i < v.Length; i++)
            {
                if (!m.ok[i]) continue;
                float wh = Wt(i, H), wf = 0; foreach (var kv in seg) wf += Wt(i, kv.Key);
                if (wh + wf < 0.02f) continue;
                var p = Palm(v[i]); Vector3 acc = v[i] * (1f - wh - wf) + p * wh;
                foreach (var kv in seg) { float w = Wt(i, kv.Key); if (w > 0) acc += kv.Value(p) * w; }
                o[i] = acc; moved++;
            }
            sb.Append($" {side}: {moved} points, wrist and knuckles {before / src.Count * 100:F1} cm off before, {after / src.Count * 100:F1} cm after the palm, {seg.Count} finger bones;");
        }
        Debug.Log(sb.ToString());
        return o;
    }

    // a finger's part: the segment a0-a1 carried onto b0-b1 - its start on b0, turned along it, its length matched (or kept), its thickness kept
    static System.Func<Vector3, Vector3> Part(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, bool stretch)
    {
        var ua = (a1 - a0).normalized; var r = Quaternion.FromToRotation(ua, (b1 - b0).normalized);
        float k = stretch ? (b1 - b0).magnitude / Mathf.Max(1e-4f, (a1 - a0).magnitude) : 1f;
        return p => { var d = p - a0; float al = Vector3.Dot(d, ua); return b0 + r * (ua * al * k + (d - ua * al)); };
    }

    // the turn, size and move that best lay points 'a' on points 'b' (Horn's method through a 4x4 power iteration)
    static (Quaternion, float, Vector3, Vector3) Similarity(System.Collections.Generic.List<Vector3> a, System.Collections.Generic.List<Vector3> b)
    {
        Vector3 ca = Vector3.zero, cb = Vector3.zero; for (int i = 0; i < a.Count; i++) { ca += a[i]; cb += b[i]; } ca /= a.Count; cb /= b.Count;
        double sxx = 0, sxy = 0, sxz = 0, syx = 0, syy = 0, syz = 0, szx = 0, szy = 0, szz = 0, na = 0, nb = 0;
        for (int i = 0; i < a.Count; i++)
        {
            var p = a[i] - ca; var q = b[i] - cb; na += p.sqrMagnitude; nb += q.sqrMagnitude;
            sxx += p.x * q.x; sxy += p.x * q.y; sxz += p.x * q.z; syx += p.y * q.x; syy += p.y * q.y; syz += p.y * q.z; szx += p.z * q.x; szy += p.z * q.y; szz += p.z * q.z;
        }
        double[,] N = { { sxx + syy + szz, syz - szy, szx - sxz, sxy - syx }, { syz - szy, sxx - syy - szz, sxy + syx, szx + sxz }, { szx - sxz, sxy + syx, -sxx + syy - szz, syz + szy }, { sxy - syx, szx + sxz, syz + szy, -sxx - syy + szz } };
        double sh = 0; for (int i = 0; i < 4; i++) sh = System.Math.Max(sh, System.Math.Abs(N[i, i])); sh = sh * 4 + 1;
        double[] q4 = { 1, 0, 0, 0 };
        for (int it = 0; it < 200; it++)
        {
            var nq = new double[4]; for (int r = 0; r < 4; r++) { nq[r] = sh * q4[r]; for (int c = 0; c < 4; c++) nq[r] += N[r, c] * q4[c]; }
            double l = System.Math.Sqrt(nq.Sum(x => x * x)); for (int r = 0; r < 4; r++) q4[r] = nq[r] / l;
        }
        var rot = new Quaternion((float)q4[1], (float)q4[2], (float)q4[3], (float)q4[0]);
        float scl = (float)System.Math.Sqrt(nb / System.Math.Max(1e-9, na));
        return (rot, scl, ca, cb);
    }

    // each point of a body made from the same model: the weights of Meshy's nearest point on the UV sheet, and Meshy's bone names
    static (BoneWeight[] w, string[] names, bool[] ok) MeshyMatch(Vector3[] hv, Vector2[] huv)
    {
        if (!System.IO.File.Exists(Rig)) return (null, null, null);
        System.IO.Directory.CreateDirectory(MeshyClips.Tmp); AssetDatabase.Refresh();
        string tmp = MeshyClips.Tmp + "/rig.fbx"; System.IO.File.Copy(Rig, tmp, true);
        MeshyClipImport.FirstPass.Add(tmp); AssetDatabase.ImportAsset(tmp, ImportAssetOptions.ForceSynchronousImport); MeshyClipImport.FirstPass.Remove(tmp);
        try
        {
            var msmr = AssetDatabase.LoadAssetAtPath<GameObject>(tmp).GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.sharedMesh ? r.sharedMesh.vertexCount : 0).First();
            var mm = msmr.sharedMesh; var muv = mm.uv; var mw = mm.boneWeights; var names = msmr.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray();
            const float Cell = 0.004f; var grid = new System.Collections.Generic.Dictionary<(int, int), System.Collections.Generic.List<int>>();
            for (int j = 0; j < muv.Length; j++) { var c = (Mathf.FloorToInt(muv[j].x / Cell), Mathf.FloorToInt(muv[j].y / Cell)); if (!grid.TryGetValue(c, out var l)) grid[c] = l = new System.Collections.Generic.List<int>(); l.Add(j); }
            var w = new BoneWeight[hv.Length]; var ok = new bool[hv.Length];
            for (int i = 0; i < hv.Length; i++)
            {
                var c = (Mathf.FloorToInt(huv[i].x / Cell), Mathf.FloorToInt(huv[i].y / Cell)); int best = -1; float bd = float.MaxValue;
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (grid.TryGetValue((c.Item1 + dx, c.Item2 + dy), out var l)) foreach (int j in l) { float d = (muv[j] - huv[i]).sqrMagnitude; if (d < bd) { bd = d; best = j; } }
                if (best >= 0) { w[i] = mw[best]; ok[i] = true; }
            }
            return (w, names, ok);
        }
        finally { AssetDatabase.DeleteAsset(tmp); }
    }

    // Meshy's joints found on a body made from the same model (same UVs): each the middle of the ring of points that
    // Meshy's own weights share between the two bones meeting there. Null without Meshy's rig.
    static System.Collections.Generic.Dictionary<string, Vector3> MeshyJoints(Vector3[] hv, Vector2[] huv, params (string a, string b)[] pairs)
    {
        if (!System.IO.File.Exists(Rig)) { Debug.LogWarning("[hero meshy] no Meshy rig at " + Rig); return null; }
        System.IO.Directory.CreateDirectory(MeshyClips.Tmp); AssetDatabase.Refresh();
        string tmp = MeshyClips.Tmp + "/rig.fbx"; System.IO.File.Copy(Rig, tmp, true);
        MeshyClipImport.FirstPass.Add(tmp); AssetDatabase.ImportAsset(tmp, ImportAssetOptions.ForceSynchronousImport); MeshyClipImport.FirstPass.Remove(tmp);
        try
        {
            var msmr = AssetDatabase.LoadAssetAtPath<GameObject>(tmp).GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.sharedMesh ? r.sharedMesh.vertexCount : 0).First();
            var mm = msmr.sharedMesh; var muv = mm.uv; var mw = mm.boneWeights; var mNames = msmr.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray();
            const float Cell = 0.004f; var grid = new System.Collections.Generic.Dictionary<(int, int), System.Collections.Generic.List<int>>();
            for (int j = 0; j < muv.Length; j++) { var c = (Mathf.FloorToInt(muv[j].x / Cell), Mathf.FloorToInt(muv[j].y / Cell)); if (!grid.TryGetValue(c, out var l)) grid[c] = l = new System.Collections.Generic.List<int>(); l.Add(j); }
            float W(BoneWeight w, string n) { float s = 0; if (mNames[w.boneIndex0] == n) s += w.weight0; if (mNames[w.boneIndex1] == n) s += w.weight1; if (mNames[w.boneIndex2] == n) s += w.weight2; if (mNames[w.boneIndex3] == n) s += w.weight3; return s; }
            var sum = new Vector3[pairs.Length]; var cnt = new int[pairs.Length];
            for (int i = 0; i < hv.Length; i++)
            {
                var c = (Mathf.FloorToInt(huv[i].x / Cell), Mathf.FloorToInt(huv[i].y / Cell)); int best = -1; float bd = float.MaxValue;
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (grid.TryGetValue((c.Item1 + dx, c.Item2 + dy), out var l)) foreach (int j in l) { float d = (muv[j] - huv[i]).sqrMagnitude; if (d < bd) { bd = d; best = j; } }
                if (best < 0) continue;
                for (int k = 0; k < pairs.Length; k++) if (W(mw[best], pairs[k].a) > 0.25f && W(mw[best], pairs[k].b) > 0.25f) { sum[k] += hv[i]; cnt[k]++; }
            }
            var r2 = new System.Collections.Generic.Dictionary<string, Vector3>();
            for (int k = 0; k < pairs.Length; k++) { if (cnt[k] < 20) return null; r2[pairs[k].b] = sum[k] / cnt[k]; }
            return r2;
        }
        finally { AssetDatabase.DeleteAsset(tmp); }
    }

    // Where Meshy's joints lie on his body against the soldier's skeleton he is skinned to (owner, 9 Dec 2026: "compare the
    // arms in Meshy, the picture and the game"). Each joint of Meshy's rig is found on his body as the ring of points that
    // Meshy's weights share between the two bones meeting there (matched on the UV sheet); beside it, the soldier's joint.
    public static void Joints()
    {
        var hero = AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh);
        System.IO.Directory.CreateDirectory(MeshyClips.Tmp); AssetDatabase.Refresh();
        string tmp = MeshyClips.Tmp + "/rig.fbx"; System.IO.File.Copy(Rig, tmp, true);
        MeshyClipImport.FirstPass.Add(tmp); AssetDatabase.ImportAsset(tmp, ImportAssetOptions.ForceSynchronousImport); MeshyClipImport.FirstPass.Remove(tmp);
        try
        {
            var msmr = AssetDatabase.LoadAssetAtPath<GameObject>(tmp).GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.sharedMesh ? r.sharedMesh.vertexCount : 0).First();
            var mm = msmr.sharedMesh; var muv = mm.uv; var mw = mm.boneWeights; var mNames = msmr.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray();
            var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyBodies.SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
            var sNames = soldier.bones.Select(b => b.name.Replace("mixamorig:", "")).ToArray(); var sbp = hero.bindposes;
            Vector3 J(string n) => sbp[System.Array.IndexOf(sNames, n)].inverse.GetColumn(3);
            const float Cell = 0.004f; var grid = new System.Collections.Generic.Dictionary<(int, int), System.Collections.Generic.List<int>>();
            for (int j = 0; j < muv.Length; j++) { var c = (Mathf.FloorToInt(muv[j].x / Cell), Mathf.FloorToInt(muv[j].y / Cell)); if (!grid.TryGetValue(c, out var l)) grid[c] = l = new System.Collections.Generic.List<int>(); l.Add(j); }
            var hv = hero.vertices; var huv = hero.uv; var match = new int[hv.Length];
            for (int i = 0; i < hv.Length; i++)
            {
                var c = (Mathf.FloorToInt(huv[i].x / Cell), Mathf.FloorToInt(huv[i].y / Cell)); int best = -1; float bd = float.MaxValue;
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (grid.TryGetValue((c.Item1 + dx, c.Item2 + dy), out var l)) foreach (int j in l) { float d = (muv[j] - huv[i]).sqrMagnitude; if (d < bd) { bd = d; best = j; } }
                match[i] = best;
            }
            float W(BoneWeight w, string n) { float s = 0; if (mNames[w.boneIndex0] == n) s += w.weight0; if (mNames[w.boneIndex1] == n) s += w.weight1; if (mNames[w.boneIndex2] == n) s += w.weight2; if (mNames[w.boneIndex3] == n) s += w.weight3; return s; }
            var sb = new System.Text.StringBuilder("[hero meshy] joints - Meshy's on his body / the soldier's (cm):");
            foreach (var (a, b) in new[] { ("LeftShoulder", "LeftArm"), ("LeftArm", "LeftForeArm"), ("LeftForeArm", "LeftHand"), ("RightArm", "RightForeArm"), ("RightForeArm", "RightHand"), ("LeftUpLeg", "LeftLeg"), ("LeftLeg", "LeftFoot"), ("Spine2", "Neck"), ("Neck", "Head"), ("LeftHand", "LeftHandIndex1"), ("LeftHandIndex1", "LeftHandIndex2"), ("LeftHandIndex2", "LeftHandIndex3"), ("LeftHand", "LeftHandMiddle1"), ("LeftHandMiddle1", "LeftHandMiddle2"), ("LeftHandMiddle2", "LeftHandMiddle3"), ("LeftHand", "LeftHandPinky1"), ("LeftHandPinky1", "LeftHandPinky2"), ("LeftHand", "LeftHandThumb1"), ("LeftHandThumb1", "LeftHandThumb2"), ("LeftHandThumb2", "LeftHandThumb3") })
            {
                Vector3 sum = Vector3.zero; int n = 0;
                for (int i = 0; i < hv.Length; i++) { if (match[i] < 0) continue; var w = mw[match[i]]; float wa = W(w, a), wb = W(w, b); if (wa > 0.25f && wb > 0.25f) { sum += hv[i]; n++; } }
                var mj = n > 0 ? sum / n : Vector3.zero; var sj = J(b);
                sb.Append($"\n  {b}: Meshy {mj * 100:F1} ({n} points)  soldier {sj * 100:F1}  apart {(mj - sj).magnitude * 100:F1}");
            }
            // the arm's thickness: its girth across, at a quarter, half and three-quarters of the forearm and the upper arm
            foreach (var side in new[] { "Left" })
                foreach (var (a, b) in new[] { (side + "Arm", side + "ForeArm"), (side + "ForeArm", side + "Hand") })
                {
                    Vector3 p0 = J(a), p1 = J(b), ax = (p1 - p0).normalized; float len = (p1 - p0).magnitude;
                    foreach (float f in new[] { 0.25f, 0.5f, 0.75f })
                    {
                        float lo = 1e9f, hi = -1e9f, flo = 1e9f, fhi = -1e9f;
                        for (int i = 0; i < hv.Length; i++)
                        {
                            var d = hv[i] - p0; float t = Vector3.Dot(d, ax) / len; if (Mathf.Abs(t - f) > 0.02f) continue;
                            var perp = d - ax * Vector3.Dot(d, ax); if (perp.magnitude > 0.09f) continue;
                            lo = Mathf.Min(lo, perp.y); hi = Mathf.Max(hi, perp.y); flo = Mathf.Min(flo, perp.z); fhi = Mathf.Max(fhi, perp.z);
                        }
                        sb.Append($"\n  {a} at {f:F2}: up-down {(hi - lo) * 100:F1} cm, front-back {(fhi - flo) * 100:F1} cm");
                    }
                }
            // the shoulder's cap: across from the soldier's shoulder joint, the top of the arm and who holds it (his own weights)
            {
                var hw = hero.boneWeights; float HW(BoneWeight w, string n) { float r = 0; if (sNames[w.boneIndex0] == n) r += w.weight0; if (sNames[w.boneIndex1] == n) r += w.weight1; if (sNames[w.boneIndex2] == n) r += w.weight2; if (sNames[w.boneIndex3] == n) r += w.weight3; return r; }
                var js = J("LeftArm"); var jc = J("LeftShoulder"); sb.Append($"\n  soldier LeftShoulder (collarbone) at {jc * 100:F1}, LeftArm at {js * 100:F1}; the cap, |x| from the arm joint (cm): top y, weights collarbone / upper arm / Spine2 / Neck");
                for (float dx = -0.10f; dx <= 0.121f; dx += 0.02f)
                {
                    float top = -1e9f, wc = 0, wa = 0, ws = 0, wn = 0; int n = 0;
                    for (int i = 0; i < hv.Length; i++)
                    {
                        var p = hv[i]; if (Mathf.Sign(p.x) != Mathf.Sign(js.x) || Mathf.Abs(Mathf.Abs(p.x) - Mathf.Abs(js.x) - dx) > 0.01f || p.y < js.y - 0.02f || Mathf.Abs(p.z - js.z) > 0.08f) continue;
                        top = Mathf.Max(top, p.y); wc += HW(hw[i], "LeftShoulder"); wa += HW(hw[i], "LeftArm"); ws += HW(hw[i], "Spine2"); wn += HW(hw[i], "Neck"); n++;
                    }
                    if (n > 0) sb.Append($"\n    {dx * 100:+0;-0}: top {(top - js.y) * 100:+0.0;-0.0} cm over the joint, {wc / n:F2} / {wa / n:F2} / {ws / n:F2} / {wn / n:F2} ({n})");
                }
            }
            Debug.Log(sb.ToString());
        }
        finally { AssetDatabase.DeleteAsset(tmp); }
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
        // the first-person arms are his own (owner, 9 Dec 2026: "the hand like an alien's - put the fighter's own hand with
        // his glove"): the newest Meshy body has every finger, skinned as Meshy rigged it (FixHands), so the old body's
        // arms (FirstPersonBody, FirstPersonGloved) are no longer put on in first person
        var fp = body.GetComponent<FirstPersonBody>();
        if (fp) Object.DestroyImmediate(fp, true);
        PrefabUtility.SaveAsPrefabAsset(root, SoldierSetup.PrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
        Debug.Log($"[hero meshy] the player wears {AssetDatabase.GetAssetPath(mesh)} ({mesh.vertexCount} points), materials {string.Join(", ", mats.Select(m => m ? m.name : "-"))}");
    }
}
