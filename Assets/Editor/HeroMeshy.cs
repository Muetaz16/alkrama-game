// The main character from the owner's Meshy model (owner, 8 Dec 2026: "this is the main character, the new one" - his
// "Desert Sentinel": three-colour desert, sleeves rolled, a coyote plate carrier, olive fingerless gloves, knee pads, his own face).
// Tools/blender/enemy_body.py stands it in the soldier's bind pose, hero_outfits.py bakes his outfits (Characters/Player/HeroSoldier.glb);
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
        EnemyBodies.Reshape = FitArms;
        try { if (!EnemyBodies.Build(Glb, OutMesh, OutMat, MeshName)) return; } finally { EnemyBodies.Reshape = null; }
        // the sleeves' fold map (hero_outfits.py): a normal map, as large as the sheets
        if (AssetImporter.GetAtPath("Assets/Benghazi/Resources/HeroOutfits/normal_long.png") is TextureImporter ni && (ni.textureType != TextureImporterType.NormalMap || ni.maxTextureSize != 4096))
        { ni.textureType = TextureImporterType.NormalMap; ni.maxTextureSize = 4096; ni.SaveAndReimport(); }
        AssetDatabase.SaveAssets();
        FixHands(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh));
        SleevesDown(AssetDatabase.LoadAssetAtPath<Mesh>(OutMesh)); AssetDatabase.SaveAssets();
        var mat = AssetDatabase.LoadAssetAtPath<Material>(OutMat);
        mat.SetFloat("_Smoothness", 0.22f); EditorUtility.SetDirty(mat); AssetDatabase.SaveAssets();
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
