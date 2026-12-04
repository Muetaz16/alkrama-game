// The main character is the owner's own body (Tripo scan, Dec 2026), in army camouflage: the light, fitted body
// that Tools/blender/player_body.py makes (Characters/Player/PlayerBody.glb, stood in the soldier's bind pose) is
// skinned to the soldier's skeleton here and put on the player in place of the soldier's body and Adam's head.
// Each vertex takes the bone weights of the nearest part of the soldier's own body (never from the other leg or
// the other arm), so every clip, the rifle hold and the IK work on him as they did on the soldier. Only the
// player wears it; the squad and the enemy keep the soldier.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod PlayerBody.Run
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class PlayerBody
{
    const string Dir = "Assets/Benghazi/Characters/Player";
    const string Glb = Dir + "/PlayerBody.glb";
    const string SoldierFbx = "Assets/Benghazi/Characters/Soldier/Soldier.fbx";
    const float HandX = 0.475f;         // his scanned forearms and hands are taken off past this (the soldier's elbow is at 0.44)
    const float SoldierArmX = 0.455f;   // ...and the soldier's own forearms and gloves go on from here (a little overlap at the join)
    const float BootCut = 0.13f;        // his scanned feet (socks) are taken off below this, and the soldier's boots go on
    const float BootTop = 0.20f;        // the soldier's boots: everything of his below this

    public static void Run()
    {
        var mesh = Skin();
        if (!mesh) return;
        var mat = Material();
        Apply(mesh, mat);
        CutStretched();
        Shots();
        Debug.Log("[player body] done");
    }

    static Mesh Skin()
    {
        AssetDatabase.ImportAsset(Glb, ImportAssetOptions.ForceUpdate);
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(Glb);
        var mf = go ? go.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault() : null;
        if (!mf || !mf.sharedMesh) { Debug.LogError("[player body] no mesh in " + Glb); return null; }
        var src = mf.sharedMesh;
        var toRoot = go.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
        var v = src.vertices.Select(p => toRoot.MultiplyPoint3x4(p)).ToArray();
        var nrm = src.normals.Select(n => toRoot.MultiplyVector(n).normalized).ToArray();
        var b = new Bounds(v[0], Vector3.zero); foreach (var p in v) b.Encapsulate(p);
        Debug.Log($"[player body] scan body: {v.Length} vertices, {src.triangles.Length / 3} triangles, bounds {b.min:F3} .. {b.max:F3}");

        var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierFbx).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        var sm = soldier.sharedMesh; var sv = sm.vertices; var sw = sm.boneWeights;
        var sb = new Bounds(sv[0], Vector3.zero); foreach (var p in sv) sb.Encapsulate(p);
        Debug.Log($"[player body] soldier body: bounds {sb.min:F3} .. {sb.max:F3}");
        int Bone(string n) => System.Array.FindIndex(soldier.bones, x => x.name.EndsWith(":" + n) || x.name == n);

        // The scan as a whole stands a few cm behind the soldier's skeleton. Moving only his shins and his chest
        // forward put kinks in his lower legs and at the waist: he is moved forward in one piece first (by how far
        // the front of his chest and belly is behind the soldier's), and only what is left is fitted below.
        {
            var d = new List<float>();
            for (float y0 = 0.90f; y0 < 1.40f; y0 += 0.02f)
            {
                var hz = v.Where(p => p.y >= y0 && p.y < y0 + 0.02f && Mathf.Abs(p.x) < 0.16f).Select(p => p.z).OrderBy(z => z).ToList();
                var sz = sv.Where(p => p.y >= y0 && p.y < y0 + 0.02f && Mathf.Abs(p.x) < 0.16f).Select(p => p.z).OrderBy(z => z).ToList();
                if (hz.Count > 30 && sz.Count > 30) d.Add(sz[(int)(0.98f * (sz.Count - 1))] - hz[(int)(0.98f * (hz.Count - 1))]);
            }
            d.Sort(); float shift = d.Count > 0 ? d[d.Count / 2] : 0f;
            for (int i = 0; i < v.Length; i++) v[i].z += shift;
            Debug.Log($"[player body] whole body moved forward {shift * 100:F1} cm on to the soldier's skeleton");
        }

        // His legs: which leg a point belongs to is found at each height from where the gap between them really is
        // (the emptiest strip between them), not just by the side of the middle line.
        const float Sl = 0.02f; int nS = 46;
        var legSide = new int[v.Length]; var split = new float[nS];
        for (int s = 0; s < nS; s++)
        {
            float y0 = s * Sl; var h = new float[50];
            foreach (var p in v) if (p.y >= y0 && p.y < y0 + Sl && Mathf.Abs(p.x) < 0.25f) h[Mathf.Clamp((int)((p.x + 0.25f) / 0.01f), 0, 49)]++;
            int best = -1; float bestN = float.MaxValue;
            for (int i = 16; i <= 39; i++) { float n3 = h[i - 1] + h[i] + h[i + 1]; if (n3 < bestN) { bestN = n3; best = i; } }
            split[s] = -0.25f + (best + 0.5f) * 0.01f;
        }
        for (int s = 39; s < nS; s++) split[s] = split[38];                 // above ~0.78 m the legs have joined: keep the gap found lower
        var med = (float[])split.Clone();
        for (int s = 0; s < nS; s++) { var w5 = Enumerable.Range(s - 2, 5).Where(q => q >= 0 && q < nS).Select(q => split[q]).OrderBy(q => q).ToArray(); med[s] = w5[w5.Length / 2]; }
        split = med;
        int SliceOf(float y) => Mathf.Clamp((int)(y / Sl), 0, nS - 1);
        for (int i = 0; i < v.Length; i++) legSide[i] = v[i].y < 0.92f ? (v[i].x > split[SliceOf(v[i].y)] ? 1 : -1) : 0;
        var offs = new Vector3[nS, 2];
        for (int s = 0; s < nS; s++)
            for (int sd = 0; sd < 2; sd++)
            {
                int sign = sd == 0 ? -1 : 1; float y0 = s * Sl;
                Vector3 hs = Vector3.zero; int hn = 0; Vector3 ss = Vector3.zero; int sn = 0;
                for (int i = 0; i < v.Length; i++) if (legSide[i] == sign && v[i].y >= y0 && v[i].y < y0 + Sl) { hs += v[i]; hn++; }
                foreach (var q in sv) if (q.y >= y0 && q.y < y0 + Sl && q.x * sign > 0) { ss += q; sn++; }
                var o = hn > 0 && sn > 0 ? ss / sn - hs / hn : Vector3.zero; o.y = 0; offs[s, sd] = o;
            }
        var offS = new Vector3[nS, 2];
        for (int s = 0; s < nS; s++) for (int sd = 0; sd < 2; sd++) { Vector3 a = Vector3.zero; int n = 0; for (int q = s - 3; q <= s + 3; q++) if (q >= 0 && q < nS) { a += offs[q, sd]; n++; } offS[s, sd] = a / n; }
        // (moving his legs on to the soldier's was tried: the hips sagged and bowed between them. The legs are left
        // where he stands - the gap between them is in the middle - and only told apart.)
        Debug.Log($"[player body] legs: the gap between them at knee height is at x {split[SliceOf(0.48f)]:F3}; his knees are {offS[SliceOf(0.48f), 0]:F3} (right) and {offS[SliceOf(0.48f), 1]:F3} (left) off the soldier's");

        // His shins and ankles are moved on to the soldier's (fading out by the knee, so the hips stay where they
        // are): the soldier's boots go on his feet below.
        for (int i = 0; i < v.Length; i++)
        {
            if (legSide[i] == 0) continue;
            float bl = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BootCut + 0.06f, 0.50f, v[i].y));
            var o = offS[SliceOf(Mathf.Max(v[i].y, BootCut + 0.02f)), legSide[i] > 0 ? 1 : 0];                  // his cuffs over the boots
            v[i] += o * bl;
        }

        // His back. The scan stood with his chest back and his head forward, and the big hood made a hump between his
        // shoulders: on the soldier's spine he looked hunched. Each 2 cm of his torso is moved (front to back) on to
        // the soldier's at that height, and the hood is pressed flat against his back.
        {
            const float T0 = 0.84f, Ts = 0.02f; const int nT = 50;     // 0.84 .. 1.84
            float Pct(List<float> l, float q) { if (l.Count == 0) return float.NaN; l.Sort(); return l[Mathf.Clamp((int)(q * (l.Count - 1)), 0, l.Count - 1)]; }
            var dz = new float[nT]; var hisBack = new float[nT]; var solBack = new float[nT]; var mid = new float[nT];
            for (int s = 0; s < nT; s++)
            {
                float y0 = T0 + s * Ts;
                var hz = v.Where(p => p.y >= y0 && p.y < y0 + Ts && Mathf.Abs(p.x) < 0.16f).Select(p => p.z).ToList();
                var sz = sv.Where(p => p.y >= y0 && p.y < y0 + Ts && Mathf.Abs(p.x) < 0.16f).Select(p => p.z).ToList();
                float hF = Pct(hz, 0.98f), hB = Pct(hz, 0.02f), sF = Pct(sz, 0.98f), sB = Pct(sz, 0.02f);
                // the front (chest, belly) sets where he is; the soldier's is only trusted up to his neck
                dz[s] = y0 < 1.46f && sz.Count > 30 && hz.Count > 30 ? sF - hF : float.NaN;
                hisBack[s] = hB; solBack[s] = y0 < 1.50f && sz.Count > 30 ? sB : float.NaN; mid[s] = (hF + hB) * 0.5f;
            }
            for (int s = 1; s < nT; s++) if (float.IsNaN(dz[s])) dz[s] = dz[s - 1];       // the neck and head go with the top of the chest
            for (int s = nT - 2; s >= 0; s--) if (float.IsNaN(dz[s])) dz[s] = dz[s + 1];
            var dzS = new float[nT];
            for (int s = 0; s < nT; s++) { float a = 0; int n = 0; for (int q = s - 4; q <= s + 4; q++) if (q >= 0 && q < nT) { a += dz[q]; n++; } dzS[s] = a / n; }
            int TS(float y) => Mathf.Clamp((int)((y - T0) / Ts), 0, nT - 1);
            // the hood: wherever his back stands out more than 3 cm past the soldier's (or, above the soldier's neck,
            // past a straight line up from his shoulder blades), it is pressed in towards his middle
            float blade = hisBack[TS(1.36f)];
            var squash = new float[nT];
            for (int s = 0; s < nT; s++)
            {
                float y0 = T0 + s * Ts; float want = float.IsNaN(solBack[s]) ? blade + 0.02f : Mathf.Max(solBack[s] - dzS[s] - 0.03f, blade);
                if (y0 < 1.30f || y0 > 1.72f || float.IsNaN(hisBack[s]) || hisBack[s] >= want) { squash[s] = 1; continue; }
                squash[s] = Mathf.Clamp((want - mid[s]) / (hisBack[s] - mid[s]), 0.55f, 1f);
            }
            var sqS = new float[nT];
            for (int s = 0; s < nT; s++) { float a = 0; int n = 0; for (int q = s - 2; q <= s + 2; q++) if (q >= 0 && q < nT) { a += squash[q]; n++; } sqS[s] = a / n; }
            for (int i = 0; i < v.Length; i++)
            {
                if (v[i].y < T0) continue;
                int s = TS(v[i].y); float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(T0, T0 + 0.12f, v[i].y));
                var p = v[i];
                if (p.z < mid[s] && Mathf.Abs(p.x) < 0.30f) { float k = Mathf.Lerp(1f, sqS[s], 1f - Mathf.InverseLerp(0.20f, 0.30f, Mathf.Abs(p.x))); p.z = mid[s] + (p.z - mid[s]) * k; }
                p.z += dzS[s] * fade;
                v[i] = p;
            }
            Debug.Log("[player body] back: moved " + string.Join(" ", Enumerable.Range(0, nT).Where(s => s % 5 == 0).Select(s => $"{T0 + s * Ts:F2}:{dzS[s] * 100:F0}cm")) +
                      "; hood pressed " + string.Join(" ", Enumerable.Range(0, nT).Where(s => sqS[s] < 0.99f).Select(s => $"{T0 + s * Ts:F2}:x{sqS[s]:F2}")));
        }

        // a grid over the soldier's vertices for the nearest-point search
        const float cell = 0.05f;
        var grid = new Dictionary<Vector3Int, List<int>>();
        Vector3Int C(Vector3 p) => Vector3Int.FloorToInt(p / cell);
        for (int i = 0; i < sv.Length; i++) { var c = C(sv[i]); if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<int>(); l.Add(i); }

        var weights = new BoneWeight[v.Length]; float far = 0; int farN = 0;
        var full = new Dictionary<int, float>[v.Length];
        var near = new List<(float d, int i)>();
        for (int i = 0; i < v.Length; i++)
        {
            var p = v[i]; near.Clear();
            // the side: arms and shoulders past 5 cm from the middle; below the hips every point belongs to one leg
            // (a crotch point that took weights from both legs stretched into a web between them as they parted)
            int side = legSide[i] != 0 ? legSide[i] : Mathf.Abs(p.x) > 0.05f ? (p.x > 0 ? 1 : -1) : 0;
            for (int r = 1; r <= 8 && near.Count < 10; r++)
            {
                near.Clear();
                var c0 = C(p);
                for (int x = -r; x <= r; x++) for (int y = -r; y <= r; y++) for (int z = -r; z <= r; z++)
                    if (grid.TryGetValue(c0 + new Vector3Int(x, y, z), out var l))
                        foreach (var j in l)
                        {
                            if (side != 0 && sv[j].x * side < (legSide[i] != 0 ? 0.005f : -0.02f)) continue;   // never from the other arm or leg
                            near.Add(((sv[j] - p).sqrMagnitude, j));
                        }
            }
            near.Sort((a, c) => a.d.CompareTo(c.d));
            var acc = new Dictionary<int, float>();
            int k = Mathf.Min(10, near.Count);
            for (int n = 0; n < k; n++)
            {
                float w = 1f / (Mathf.Sqrt(near[n].d) + 0.01f); w *= w;
                var bw = sw[near[n].i];
                void Add(int bone, float bwt) { if (bwt <= 0) return; acc[bone] = (acc.TryGetValue(bone, out var o) ? o : 0) + bwt * w; }
                Add(bw.boneIndex0, bw.weight0); Add(bw.boneIndex1, bw.weight1); Add(bw.boneIndex2, bw.weight2); Add(bw.boneIndex3, bw.weight3);
            }
            if (k > 0) { float d0 = Mathf.Sqrt(near[0].d); if (d0 > 0.06f) farN++; far = Mathf.Max(far, d0); }
            float tot = acc.Values.Sum(); if (tot <= 0) tot = 1;
            full[i] = acc.ToDictionary(x => x.Key, x => x.Value / tot);
        }

        // Smooth the weights over his surface: next to each other, two points took their weights from different
        // bits of the soldier, and the triangle between them tore as he moved. Points at the same place (the
        // mesh is split along its texture seams) are one point here, so the seams cannot open either.
        var weld = new int[v.Length]; var key = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < v.Length; i++) { var kk = Vector3Int.RoundToInt(v[i] * 20000f); if (!key.TryGetValue(kk, out var id)) key[kk] = id = key.Count; weld[i] = id; }
        var nb = Enumerable.Range(0, key.Count).Select(_ => new HashSet<int>()).ToArray();
        var tr0 = src.triangles;
        for (int t = 0; t < tr0.Length; t += 3)
            for (int e = 0; e < 3; e++) { int va = weld[tr0[t + e]], vb = weld[tr0[t + (e + 1) % 3]]; if (va != vb) { nb[va].Add(vb); nb[vb].Add(va); } }
        var wW = new Dictionary<int, float>[key.Count];
        for (int i = 0; i < v.Length; i++) if (wW[weld[i]] == null) wW[weld[i]] = full[i];
        var sideOf = new int[key.Count]; for (int i = 0; i < v.Length; i++) sideOf[weld[i]] = legSide[i];
        for (int it = 0; it < 8; it++)
        {
            var next = new Dictionary<int, float>[key.Count];
            for (int a = 0; a < key.Count; a++)
            {
                var d = new Dictionary<int, float>(); foreach (var kv in wW[a]) d[kv.Key] = kv.Value;
                int n = 0;
                foreach (var nbI in nb[a])
                {
                    if (sideOf[a] != 0 && sideOf[nbI] != 0 && sideOf[a] != sideOf[nbI]) continue;       // not across from leg to leg
                    foreach (var kv in wW[nbI]) d[kv.Key] = (d.TryGetValue(kv.Key, out var o) ? o : 0) + kv.Value;
                    n++;
                }
                float s2 = 1 + n; next[a] = d.ToDictionary(x => x.Key, x => x.Value / s2);
            }
            wW = next;
        }
        // His jacket's thick collar and hood sit where the soldier's helmet straps and hood were, which follow the
        // head: they bent his upper back with every nod (a hunch when he aims). Below the jaw they follow the neck,
        // and the collar and shoulders the chest.
        int bHead = Bone("Head"), bNeck = Bone("Neck"), bChest = Bone("Spine2"), bForeL = Bone("LeftForeArm"), bForeR = Bone("RightForeArm");
        var handBones = Enumerable.Range(0, soldier.bones.Length).Where(q => soldier.bones[q].name.Contains("Hand")).ToArray();
        Debug.Log($"[player body] sleeves off the hand bones ({handBones.Length}) on to the forearms {bForeL}/{bForeR}");
        for (int i = 0; i < v.Length; i++)
        {
            var dct = new Dictionary<int, float>(wW[weld[i]]);
            void Move(int from, int to) { if (from < 0 || to < 0 || !dct.TryGetValue(from, out var w0)) return; dct.Remove(from); dct[to] = (dct.TryGetValue(to, out var o) ? o : 0) + w0; }
            bool front = v[i].z > 0.02f;
            if (v[i].y < 1.47f) { Move(bHead, bChest); Move(bNeck, bChest); }
            else if (v[i].y < (front ? 1.53f : 1.60f)) Move(bHead, bNeck);
            // his hands are off (the soldier's gloves are on): his sleeves follow the forearm only. With some of the
            // hand's weight the end of the sleeve twisted with every turn of the wrist, stretched, and was cut away -
            // a hole between the glove and the arm
            foreach (var hb in handBones) Move(hb, hb == -1 ? -1 : (soldier.bones[hb].name.Contains("Left") ? bForeL : bForeR));
            wW[weld[i]] = dct;
        }
        // His legs are weighted the way a rigged leg is: the thigh follows the thigh bone and the shin the shin bone,
        // with only a short blend at the knee (and at the ankle, inside the boot). Taken from the soldier's nearest
        // points and smoothed, the weights ran far past the joints and the whole leg bent in one long curve, like
        // rubber; near the top of the thigh they fade back into those weights (the hips, the seat).
        {
            var bp = sm.bindposes; Vector3 J(int bi) => bp[bi].inverse.MultiplyPoint3x4(Vector3.zero);
            var legs = new[] { "Left", "Right" }.Select(sd => (up: Bone(sd + "UpLeg"), knee: Bone(sd + "Leg"), foot: Bone(sd + "Foot"))).ToArray();
            if (legs.All(l => l.up >= 0 && l.knee >= 0 && l.foot >= 0))
            {
                int done = 0; var seen = new HashSet<int>();
                for (int i = 0; i < v.Length; i++)
                {
                    if (legSide[i] == 0 || !seen.Add(weld[i])) continue;      // one point per welded position
                    var l = legs.OrderBy(q => Mathf.Abs(J(q.up).x - v[i].x)).First();       // the leg on this side
                    float hipY = J(l.up).y, kneeY = J(l.knee).y, ankleY = J(l.foot).y, y = v[i].y;
                    var leg = new Dictionary<int, float>();
                    float thigh = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(kneeY - 0.04f, kneeY + 0.05f, y));
                    float foot = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ankleY - 0.01f, ankleY + 0.06f, y));
                    if (thigh > 0) leg[l.up] = thigh;
                    if (1 - thigh - foot > 0) leg[l.knee] = 1 - thigh - foot;
                    if (foot > 0) leg[l.foot] = foot;
                    float keep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hipY - 0.16f, hipY - 0.02f, y));     // the top of the thigh: as it was
                    var was = wW[weld[i]]; var mixW = new Dictionary<int, float>();
                    foreach (var kv in leg) mixW[kv.Key] = kv.Value * (1 - keep);
                    foreach (var kv in was) mixW[kv.Key] = (mixW.TryGetValue(kv.Key, out var o) ? o : 0) + kv.Value * keep;
                    wW[weld[i]] = mixW; done++;
                }
                Debug.Log($"[player body] legs weighted on the skeleton: hips {J(legs[0].up).y:F2}, knees {J(legs[0].knee).y:F2}, ankles {J(legs[0].foot).y:F2} m ({done} points)");
            }
            // ...and his arms the same way (he stands with them straight out, as the skeleton was bound): the sleeve
            // follows the upper arm to the elbow and the forearm past it, a short blend at the elbow; near the shoulder
            // it fades back into the weights it had (the shoulder, the chest). With the elbow smeared along the arm the
            // forearm did not come round with the hand: a stump of sleeve beside the glove on the handguard.
            var arms = new[] { "Left", "Right" }.Select(sd => (up: Bone(sd + "Arm"), fore: Bone(sd + "ForeArm"))).ToArray();
            if (arms.All(q => q.up >= 0 && q.fore >= 0))
            {
                int done = 0; var seen = new HashSet<int>();
                for (int i = 0; i < v.Length; i++)
                {
                    if (legSide[i] != 0 || v[i].y < 1.15f || !seen.Add(weld[i])) continue;
                    var arm = arms.OrderBy(q => Mathf.Abs(J(q.up).x - v[i].x)).First();
                    float sx = Mathf.Sign(J(arm.up).x), d = v[i].x * sx;                 // how far out along this arm
                    float shoulderD = J(arm.up).x * sx, elbowD = J(arm.fore).x * sx;
                    if (d < shoulderD) continue;
                    float fore = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(elbowD - 0.04f, elbowD + 0.04f, d));
                    float keep = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(shoulderD, shoulderD + 0.10f, d));
                    var was = wW[weld[i]]; var mixW = new Dictionary<int, float>();
                    if (1 - fore > 0) mixW[arm.up] = (1 - fore) * (1 - keep);
                    if (fore > 0) mixW[arm.fore] = fore * (1 - keep);
                    foreach (var kv in was) mixW[kv.Key] = (mixW.TryGetValue(kv.Key, out var o) ? o : 0) + kv.Value * keep;
                    wW[weld[i]] = mixW; done++;
                }
                Debug.Log($"[player body] arms weighted on the skeleton: shoulders {J(arms[0].up).x:F2}, elbows {J(arms[0].fore).x:F2} m out ({done} points)");
            }
        }
        for (int i = 0; i < v.Length; i++)
        {
            var top = wW[weld[i]].OrderByDescending(x => x.Value).Take(4).ToArray();
            float sum = top.Sum(x => x.Value); if (sum <= 0) sum = 1;
            var o4 = new BoneWeight();
            if (top.Length > 0) { o4.boneIndex0 = top[0].Key; o4.weight0 = top[0].Value / sum; }
            if (top.Length > 1) { o4.boneIndex1 = top[1].Key; o4.weight1 = top[1].Value / sum; }
            if (top.Length > 2) { o4.boneIndex2 = top[2].Key; o4.weight2 = top[2].Value / sum; }
            if (top.Length > 3) { o4.boneIndex3 = top[3].Key; o4.weight3 = top[3].Value / sum; }
            weights[i] = o4;
        }
        Debug.Log($"[player body] skinned: furthest from the soldier's surface {far * 100:F0} cm, {farN} vertices more than 6 cm off it");

        // The scan joins the insides of his legs with a thin sheet (he stood with them close): with each leg now
        // following its own bones it stretched into a flap between them. Triangles in the gap between the legs, or
        // spanning from one leg to the other below the crotch, are taken out.
        var tri = src.triangles; var keepTris = new List<int>(tri.Length); int webbed = 0;
        int handsOff = 0, feetOff = 0;
        for (int t = 0; t < tri.Length; t += 3)
        {
            int ia = tri[t], ib = tri[t + 1], ic = tri[t + 2];
            int la = legSide[ia], lb = legSide[ib], lc = legSide[ic];
            bool cross = la != 0 && lb != 0 && lc != 0 && (la != lb || la != lc) && Mathf.Max(v[ia].y, Mathf.Max(v[ib].y, v[ic].y)) < 0.84f;
            if (cross) { webbed++; continue; }
            // his own hands (the scan's are flat, fingers spread and fused - they could never close on a rifle)
            if (Mathf.Abs(v[ia].x) > HandX || Mathf.Abs(v[ib].x) > HandX || Mathf.Abs(v[ic].x) > HandX) { handsOff++; continue; }
            // his scanned feet (in socks)
            if (v[ia].y < BootCut || v[ib].y < BootCut || v[ic].y < BootCut) { feetOff++; continue; }
            keepTris.Add(ia); keepTris.Add(ib); keepTris.Add(ic);
        }
        Debug.Log($"[player body] {webbed} triangles of the sheet between the legs taken out; his scanned hands ({handsOff} triangles) and feet ({feetOff}) off");

        // ...and the soldier's gloved hands on instead: made for the grip, every finger on its own bones, and in the
        // uniform's colours (SoldierUniform dresses them)
        var isHand = soldier.bones.Select(x => x.name.Contains("Hand")).ToArray();
        bool HandV(int j) { var w = sw[j]; float s = 0; if (isHand[w.boneIndex0]) s += w.weight0; if (isHand[w.boneIndex1]) s += w.weight1; if (isHand[w.boneIndex2]) s += w.weight2; if (isHand[w.boneIndex3]) s += w.weight3; return Mathf.Abs(sv[j].x) > SoldierArmX && sv[j].y > 1.1f || sv[j].y < BootTop; }       // the soldier's forearms and gloves (first person shows them close up: his thick bare forearm ended in an open tube beside the thin glove), and his boots
        var allV = v.ToList(); var allN = nrm.ToList(); var allUv = src.uv.ToList(); var allW = weights.ToList();
        var sN = sm.normals; var sUv = sm.uv; var map = new Dictionary<int, int>(); var handSubs = new List<int>[sm.subMeshCount];
        for (int s = 0; s < sm.subMeshCount; s++)
        {
            handSubs[s] = new List<int>(); var st = sm.GetTriangles(s);
            for (int t = 0; t < st.Length; t += 3)
            {
                if (!HandV(st[t]) || !HandV(st[t + 1]) || !HandV(st[t + 2])) continue;
                for (int e = 0; e < 3; e++)
                {
                    int j = st[t + e];
                    if (!map.TryGetValue(j, out var ni)) { ni = allV.Count; map[j] = ni; allV.Add(sv[j]); allN.Add(sN[j]); allUv.Add(sUv[j]); allW.Add(sw[j]); }
                    handSubs[s].Add(ni);
                }
            }
        }
        Debug.Log($"[player body] the soldier's hands and boots: {map.Count} vertices, {handSubs.Sum(x => x.Count) / 3} triangles");

        var m = new Mesh { name = "PlayerBody", indexFormat = v.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
        m.SetVertices(allV); m.SetNormals(allN); m.SetUVs(0, allUv);
        m.subMeshCount = 1 + sm.subMeshCount; m.SetTriangles(keepTris, 0);
        for (int s = 0; s < sm.subMeshCount; s++) m.SetTriangles(handSubs[s], 1 + s);
        m.boneWeights = allW.ToArray(); m.bindposes = sm.bindposes;
        m.RecalculateBounds(); m.RecalculateTangents();
        Save(m, Dir + "/PlayerBody.asset");
        return AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "/PlayerBody.asset");
    }

    static Material Material()
    {
        var path = Dir + "/PlayerBody.mat";
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/PlayerBody_Albedo.png");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.12f); mat.SetFloat("_Metallic", 0f);
        // both faces: where the scan was cut (between the legs, the odd torn web) the inside shows as cloth, not a hole
        mat.SetFloat("_Cull", 0f); mat.doubleSidedGI = true;
        EditorUtility.SetDirty(mat); AssetDatabase.SaveAssets();
        return mat;
    }

    static void Apply(Mesh mesh, Material mat)
    {
        var root = PrefabUtility.LoadPrefabContents(SoldierSetup.PrefabPath);
        var body = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        var soldierMats = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.EnemyPrefabPath).GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15").sharedMaterials;
        body.sharedMesh = mesh; body.sharedMaterials = new[] { mat }.Concat(soldierMats.Take(mesh.subMeshCount - 1)).ToArray(); body.updateWhenOffscreen = true;
        Debug.Log($"[player body] materials: {string.Join(", ", body.sharedMaterials.Select(x => x ? x.name : "-"))}");
        var face = body.transform.parent.Find("Face"); if (face) Object.DestroyImmediate(face.gameObject);     // Adam's head: he has his own
        PrefabUtility.SaveAsPrefabAsset(root, SoldierSetup.PrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
    }

    // Triangles that join parts of him which move apart (the scan fused them: inside the legs, under the arms,
    // the jacket to the trousers) stretch into flaps as he moves. He is posed through his moves, and any triangle
    // whose edges grow past three times their length in any of them is taken out.
    static void CutStretched()
    {
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath));
        var anim = inst.GetComponentInChildren<Animator>();
        var smr = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Ch15");
        var mesh = smr.sharedMesh; var tri = mesh.GetTriangles(0); var rest = mesh.vertices;      // his body (the gloved hands are the soldier's own)
        var worst = new float[tri.Length / 3];
        float Edge(Vector3[] p, int a, int b) => (p[a] - p[b]).magnitude;
        var baked = new Mesh();
        var clips = anim.runtimeAnimatorController.animationClips.Where(c => c.name.StartsWith("idle") || c.name.StartsWith("walk") || c.name.StartsWith("run") || c.name.StartsWith("sprint")).Distinct().ToArray();
        int poses = 0;
        AnimationMode.StartAnimationMode();
        try
        {
            foreach (var clip in clips)
                for (int s = 0; s < 4; s++)
                {
                    AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(anim.gameObject, clip, clip.length * s / 4f); AnimationMode.EndSampling();
                    smr.BakeMesh(baked, true); var p = baked.vertices; poses++;
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        int a = tri[t], b = tri[t + 1], c = tri[t + 2];
                        float k = Mathf.Max(Edge(p, a, b) / Mathf.Max(1e-4f, Edge(rest, a, b)), Mathf.Max(Edge(p, b, c) / Mathf.Max(1e-4f, Edge(rest, b, c)), Edge(p, c, a) / Mathf.Max(1e-4f, Edge(rest, c, a))));
                        if (k > worst[t / 3]) worst[t / 3] = k;
                    }
                }
        }
        finally { AnimationMode.StopAnimationMode(); }
        var keep = new List<int>(); int cut = 0; var where = new Bounds(); bool any = false;
        for (int t = 0; t < tri.Length; t += 3)
        {
            if (worst[t / 3] > 3.0f)
            {
                cut++; var c = (rest[tri[t]] + rest[tri[t + 1]] + rest[tri[t + 2]]) / 3f;
                if (!any) { where = new Bounds(c, Vector3.zero); any = true; } else where.Encapsulate(c);
                continue;
            }
            keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]);
        }
        Object.DestroyImmediate(inst);
        Debug.Log($"[player body] posed {poses} ways ({clips.Length} clips): {cut} triangles stretched past 3x and taken out" + (any ? $", within {where.min:F2} .. {where.max:F2}" : ""));
        if (cut == 0) return;
        mesh.SetTriangles(keep, 0); mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh); AssetDatabase.SaveAssets();
    }

    // the player prefab posed by the idle and run clips, front / back / side (../unity_shots/player_body_*.png)
    static void Shots()
    {
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath));
        var anim = inst.GetComponentInChildren<Animator>();
        var camGo = new GameObject("cam"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 30; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.72f, 0.72f, 0.74f);
        var lightGo = new GameObject("sun"); var lt = lightGo.AddComponent<Light>(); lt.type = LightType.Directional; lt.intensity = 1.4f; lightGo.transform.rotation = Quaternion.Euler(40, 150, 0);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.58f);
        var clips = anim.runtimeAnimatorController.animationClips;
        foreach (var (clipName, t) in new[] { ("idle aiming", 0.3f), ("sprint forward", 0.15f) })
        {
            var clip = clips.FirstOrDefault(c => c.name == clipName);
            if (clip) { AnimationMode.StartAnimationMode(); AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(anim.gameObject, clip, t); AnimationMode.EndSampling(); }
            foreach (var (view, dir) in new[] { ("front", new Vector3(0, 0, 1)), ("back", new Vector3(0, 0, -1)), ("side", new Vector3(1, 0, 0.25f)) })
            {
                cam.transform.position = inst.transform.position + Vector3.up * 1.0f + dir.normalized * 4.6f;
                cam.transform.LookAt(inst.transform.position + Vector3.up * 0.95f);
                var rt = new RenderTexture(900, 1100, 24); cam.targetTexture = rt; cam.aspect = 900f / 1100f; cam.Render();
                RenderTexture.active = rt; var tex = new Texture2D(900, 1100, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 900, 1100), 0, 0); tex.Apply();
                System.IO.Directory.CreateDirectory("../unity_shots");
                System.IO.File.WriteAllBytes($"../unity_shots/player_body_{clipName.Split(' ')[0]}_{view}.png", tex.EncodeToPNG());
                RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt);
            }
            if (clip) AnimationMode.StopAnimationMode();
        }
        Object.DestroyImmediate(inst); Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo);
    }

    static void Save(Object o, string path)
    {
        var have = AssetDatabase.LoadMainAssetAtPath(path);
        if (have) { EditorUtility.CopySerialized(o, have); EditorUtility.SetDirty(have); }
        else AssetDatabase.CreateAsset(o, path);
        AssetDatabase.SaveAssets();
    }
}
