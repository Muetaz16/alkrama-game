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
    const float BootTop = 0.20f;
    // Owner, Dec 2026: his head on the soldier's whole body. The scan wears a T-shirt; built on to the soldier's
    // forearms, gloves and boots it always showed a join (a cut arm, two colours, a pinched ankle). Now everything
    // from the collar down is the soldier's own uniform - made for this skeleton, long-sleeved, gloved and booted,
    // in our desert camouflage - with the sci-fi kit taken off it, and only his head and neck are from the scan.
    // false brings back the whole scanned body.
    const bool HeadOnSoldier = true;
    const float Collar = 1.555f, NeckCut = 1.545f;        // the soldier's boots: everything of his below this

    public static void Run()
    {
        var mesh = Skin();
        if (!mesh) return;
        var mat = Material();
        Apply(mesh, mat);
        CutStretched();
        Shots();
        HeroHead.Run();          // the head's UVs on to its own texture again (Tools/hero_head.py then paints it from ../hero_head/map.bin)
        HeroLegs.Trim();         // the plates on the outside of his shins, off again (owner, Dec 2026)
        HeroKnees.Trim();        // and the knee pads with their straps (owner, Dec 2026)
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
        // His wrists (owner, Dec 2026: "weak and thin"). The soldier's are 7.0 x 8.5 cm between a 10 cm sleeve and a 12.6 cm
        // gloved hand - a pinch. They are filled out by an eighth round the forearm's own line, most a centimetre above
        // the joint and fading to nothing 6 cm either way: still thinner than the forearm and smaller than the hand.
        // Only places move; weights, triangles and UVs are the soldier's.
        {
            int filled = 0;
            foreach (var side in new[] { "Left", "Right" })
            {
                int bf = Bone(side + "ForeArm"), bh = Bone(side + "Hand"); if (bf < 0 || bh < 0) continue;
                Vector3 E = sm.bindposes[bf].inverse.GetColumn(3), H = sm.bindposes[bh].inverse.GetColumn(3), dir = (H - E).normalized;
                for (int j = 0; j < sv.Length; j++)
                {
                    float t = Vector3.Dot(sv[j] - H, dir); if (t < -0.08f || t > 0.06f) continue;
                    var radial = sv[j] - (H + dir * t); if (radial.magnitude > 0.09f) continue;
                    float g = Mathf.Exp(-(t + 0.01f) * (t + 0.01f) / (2 * 0.026f * 0.026f));
                    sv[j] += radial * (0.125f * g); filled++;
                }
            }
            Debug.Log($"[player body] wrists filled out: {filled} points");
        }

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

        // ...and bloused over the boot tops (owner, Dec 2026: "his foot looks crooked at the bottom" - the trouser
        // leg narrowed in to the ankle above the wider boot, a pinch that read as a bent ankle). Below 0.30 m each
        // trouser leg is let out round the soldier's leg until it stands just clear of the boot's widest, fading out
        // by 0.30 m, so the cloth falls straight on to the boot the way trousers bloused into boots do.
        {
            var bootC = new Vector2[2]; var bootR = new float[2]; var shaft = new List<Vector3>[2];
            for (int sd = 0; sd < 2; sd++)
            {
                int sign = sd == 0 ? -1 : 1;
                var pts = sv.Where(q => q.y > 0.19f && q.y < 0.23f && q.x * sign > 0.01f).ToList();      // the shaft, above the foot
                shaft[sd] = sv.Where(q => q.y > 0.18f && q.y < BootTop + 0.005f && q.x * sign > 0.01f).ToList();
                if (pts.Count == 0) continue;
                bootC[sd] = new Vector2(pts.Average(q => q.x), pts.Average(q => q.z));
                var rs = pts.Select(q => (new Vector2(q.x, q.z) - bootC[sd]).magnitude).OrderBy(r => r).ToList();
                bootR[sd] = rs[(int)(rs.Count * 0.7f)];
            }
            int let = 0;
            for (int i = 0; i < v.Length; i++)
            {
                if (legSide[i] == 0 || v[i].y > 0.30f || v[i].y < BootCut) continue;
                int sd = legSide[i] > 0 ? 1 : 0; if (bootR[sd] <= 0) continue;
                var d = new Vector2(v[i].x, v[i].z) - bootC[sd]; float r = d.magnitude; if (r < 1e-4f) continue;
                // how far the boot's shaft reaches out this way (within 20 degrees), at the top of the boot
                float boot = 0;
                foreach (var q in shaft[sd]) { var e = new Vector2(q.x, q.z) - bootC[sd]; if (Vector2.Angle(e, d) < 20f) boot = Mathf.Max(boot, e.magnitude); }
                if (boot <= 0) continue;
                boot = Mathf.Min(boot, 0.065f);
                float want, f;
                if (v[i].y < BootTop - 0.005f)
                {
                    // tucked: inside the boot's shaft, so its rim covers the hem (the scan's frayed cuff never shows)
                    want = boot - 0.008f; f = 1f;
                    if (r <= want) continue;
                }
                else
                {
                    // just above the rim the cloth sits flush on it, easing back to his own leg by 0.30 m
                    want = boot + 0.006f; f = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BootTop, 0.30f, v[i].y));
                    if (r >= want) continue;
                }
                var nd = d / r * Mathf.Lerp(r, want, f);
                v[i].x = bootC[sd].x + nd.x; v[i].z = bootC[sd].y + nd.y; let++;
            }
            Debug.Log($"[player body] trousers bloused over the boots: {let} points let out (boot tops {bootR[0] * 100:F1} / {bootR[1] * 100:F1} cm across the half)");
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
        var tri = src.triangles; var keepTris = new List<int>(tri.Length); var neckBand = new List<int>(); int webbed = 0;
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
        bool[] soldierKeep = null;
        if (HeadOnSoldier)
        {
            // the soldier's mesh in its separate pieces (welded by position): the exoskeleton's pieces are dropped whole
            var parent = Enumerable.Range(0, sv.Length).ToArray();
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
            var byPos = new Dictionary<Vector3Int, int>();
            for (int j = 0; j < sv.Length; j++) { var k = Vector3Int.RoundToInt(sv[j] * 100000f); if (byPos.TryGetValue(k, out var o)) Union(j, o); else byPos[k] = j; }
            for (int sub = 0; sub < sm.subMeshCount; sub++) { var st = sm.GetTriangles(sub); for (int t = 0; t < st.Length; t += 3) { Union(st[t], st[t + 1]); Union(st[t], st[t + 2]); } }
            var lo = new Dictionary<int, Vector3>(); var hi = new Dictionary<int, Vector3>();
            for (int j = 0; j < sv.Length; j++)
            {
                int r = Find(j); var q = new Vector3(Mathf.Abs(sv[j].x), sv[j].y, -sv[j].z);       // across, up, backwards
                lo[r] = lo.TryGetValue(r, out var qa) ? Vector3.Min(qa, q) : q; hi[r] = hi.TryGetValue(r, out var qb) ? Vector3.Max(qb, q) : q;
            }
            bool SciFi(Vector3 l, Vector3 h)
            {
                float cx = (l.x + h.x) / 2;
                // the spine with its lights, its rods and the arms off it over the shoulders and hips: all behind him
                if (l.z >= 0.06f && l.y >= 0.84f && h.y <= 1.52f && cx < 0.32f) return true;
                if (l.z >= 0.02f && h.z >= 0.12f && l.y >= 0.84f && h.y <= 0.96f) return true;
                // the braces down the outside of his legs
                if (l.x >= 0.15f && h.x <= 0.28f && l.y >= 0.15f && h.y <= 1.0f && h.y - l.y >= 0.3f) return true;
                // the rails along the backs of his arms
                if (l.x >= 0.38f && h.x <= 0.65f && l.z >= 0.02f && h.z - l.z <= 0.05f && h.y - l.y <= 0.06f) return true;
                return false;
            }
            var dropIsland = lo.Keys.Where(r => SciFi(lo[r], hi[r])).ToHashSet();
            soldierKeep = new bool[sv.Length];
            int dropped = 0;
            for (int j = 0; j < sv.Length; j++) { soldierKeep[j] = !dropIsland.Contains(Find(j)) && sv[j].y <= Collar && !(sv[j].y > 1.535f && sv[j].z > 0.03f);       // (and what is left of the mask's chin piece under the cut: a black fin standing out in front of his throat)
                if (dropIsland.Contains(Find(j))) dropped++; }
            // the collar's rim, cut clean: a triangle that crosses the cut keeps its points below it, and its points above
            // are slid down their own edge on to the cut (Dec 2026: every such triangle was left out whole, so the collar
            // ended in a saw edge of notches and spikes round his neck)
            {
                bool Below(Vector3 q) => q.y <= Collar && !(q.y > 1.535f && q.z > 0.03f);
                var slid = new Dictionary<int, Vector3>();
                for (int s = 0; s < sm.subMeshCount; s++)
                {
                    var st = sm.GetTriangles(s);
                    for (int t = 0; t < st.Length; t += 3)
                    {
                        int kept = -1; for (int e = 0; e < 3; e++) if (soldierKeep[st[t + e]]) kept = st[t + e];
                        if (kept < 0) continue;
                        for (int e = 0; e < 3; e++)
                        {
                            int j = st[t + e]; if (soldierKeep[j] || slid.ContainsKey(j) || dropIsland.Contains(Find(j))) continue;
                            Vector3 lo2 = sv[kept], hi2 = sv[j];
                            for (int it = 0; it < 10; it++) { var mid2 = (lo2 + hi2) * 0.5f; if (Below(mid2)) lo2 = mid2; else hi2 = mid2; }
                            slid[j] = lo2;
                        }
                    }
                }
                foreach (var kv in slid) { sv[kv.Key] = kv.Value; soldierKeep[kv.Key] = true; }
                Debug.Log($"[player body] the collar's rim: {slid.Count} points slid on to the cut");
            }
            Debug.Log($"[player body] head on the soldier: {dropIsland.Count} pieces of sci-fi kit off ({dropped} vertices), the helmet and mask above {Collar} m off");

            // his head and neck only, stood in the middle of the soldier's collar
            Vector2 Mid(IEnumerable<Vector3> pts) { var l = pts.ToList(); return new Vector2(l.Average(q => q.x), l.Average(q => q.z)); }
            var collarC = Mid(sv.Where(q => q.y > 1.53f && q.y < 1.56f && Mathf.Abs(q.x) < 0.12f));
            var neckC = Mid(v.Where(q => q.y > 1.57f && q.y < 1.60f && Mathf.Abs(q.x) < 0.12f));
            var shift = new Vector3(collarC.x - neckC.x, 0, collarC.y - neckC.y);
            // the neck, and all of the head above his shoulders (chin and jaw too). Above 1.59 m nothing of him is shoulder, so
            // the whole width of the head is kept (it was cut at 10 cm from the middle: his ears and, at the step from 8 to
            // 10 cm, the nape had holes that showed the inside of his face as pale triangles in the hair)
            bool HeadV(int i) => v[i].y > NeckCut && ((v[i].y > 1.59f && Mathf.Abs(v[i].x - neckC.x) < 0.14f) || (v[i].y > 1.565f && Mathf.Abs(v[i].x - neckC.x) < 0.08f) || new Vector2(v[i].x - neckC.x, v[i].z - neckC.y).magnitude < 0.075f);
            var head = new List<int>();
            for (int t = 0; t < keepTris.Count; t += 3) if (HeadV(keepTris[t]) && HeadV(keepTris[t + 1]) && HeadV(keepTris[t + 2])) { head.Add(keepTris[t]); head.Add(keepTris[t + 1]); head.Add(keepTris[t + 2]); }
            keepTris.Clear(); keepTris.AddRange(head);
            for (int i = 0; i < allV.Count; i++) allV[i] += shift;
            Debug.Log($"[player body] his head: {head.Count / 3} triangles, moved {shift.x * 100:F1} cm across and {shift.z * 100:F1} cm forward on to the collar");
            // His face against his photos (owner, Dec 2026, front and side close-ups): across the cheekbones it is 2.1-2.2
            // times the distance between his eyes; the scan's is 2.37 (135 mm for eyes 57 mm apart) - a wide round face that
            // is not his. Everything further than 30 mm from the middle line of his face (the ridge of his nose; his head
            // is turned 26 deg in the bind pose) is drawn in by a tenth: cheeks, jaw, temples and ears together, so nothing
            // tears; his eyes, nose and mouth, inside those 30 mm, stay as they are. It fades out down his neck, so the
            // collar join is not touched. No point changes its weights, its UV or its triangles.
            {
                var faceL = new Vector3(0.899f, 0f, 0.438f); var faceMid = new Vector3(-0.0251f, 0f, 0.0886f); int narrowed = 0;
                foreach (int i in new HashSet<int>(head))
                {
                    var q = allV[i]; float a0 = Vector3.Dot(q - faceMid, faceL), over = Mathf.Abs(a0) - 0.030f; if (over <= 0) continue;
                    float fade = Mathf.SmoothStep(0, 1, (q.y - 1.585f) / 0.04f); if (fade <= 0) continue;
                    allV[i] = q - faceL * (Mathf.Sign(a0) * over * 0.10f * fade); narrowed++;
                }
                Debug.Log($"[player body] his face narrowed to his photos: {narrowed} points drawn in towards the line of his nose");
            }
            // His jaw, nose and hair against the same two photos, measured in the distance between his eyes (61 mm here):
            //   jaw   his face is 1.87 across at the mouth and 1.6 at the jaw, tapering to a narrow chin 1.77 under his eyes;
            //         the scan's is 2.17 and 2.1 - a square block - and its chin hangs 2.0 under. The front of the face is
            //         drawn in towards the middle line, more the lower it is (a tenth at the mouth, a quarter at the chin),
            //         and everything under the nose is lifted a tenth of its distance below it; both fade out back to the
            //         ear and down the throat, so the nape, the ears and the collar join stay where they are.
            //   nose  his nostrils are 0.47 across, the scan's 0.62: the nose alone is drawn in by 22 %, the cheeks beside it
            //         stretch to fill; his eyes (30 mm out) are outside it.
            //   hair  swept up and back off his forehead, short at the sides: the top of the scalp stands 4 mm out and the
            //         front of it, above the hairline 57 mm over his eyes, another 7 mm - the lift of the hair there.
            // No point changes its weights, its UV or its triangles.
            {
                var fL = new Vector3(0.884f, 0f, 0.4674f); var fF = new Vector3(-0.4674f, 0f, 0.884f); var fM = new Vector3(-0.02375f, 1.68615f, 0.08925f);
                const float Eyes = 0.061f; var skull = fM - fF * 0.085f + Vector3.up * 0.035f; int jawN = 0, noseN = 0, hairN = 0;
                foreach (int i in new HashSet<int>(head))
                {
                    var q = allV[i]; var r = q - fM; float a = Vector3.Dot(r, fL), h = r.y / Eyes, d = Vector3.Dot(r, fF); var move = Vector3.zero;
                    float front = Mathf.SmoothStep(0, 1, (d + 0.085f) / 0.05f);
                    float side = 1f;
                    // The middle of his face: from his eyes to his mouth is 0.92 eye-distances in his photos, 0.99 here (a nose and
                    // upper lip 4 mm too long - with the raised hairline it read as a long face). Everything under his eyes is
                    // lifted, from nothing under the lower lid to 4 mm at the mouth and the same below; it fades out back to
                    // the ear and down the throat like the jaw's own lift.
                    float mid = h < -0.12f && h > -2.35f ? 0.07f * Mathf.SmoothStep(0, 1, (-0.12f - h) / 0.83f) * (h > -2.0f ? 1f : 1 - Mathf.SmoothStep(0, 1, (-2.0f - h) / 0.35f)) : 0f;
                    if (mid > 0) move += Vector3.up * (mid * Eyes * front);
                    if (h < -0.55f && h > -2.35f && front > 0)
                    {
                        float k = h > -0.92f ? Mathf.Lerp(1f, 0.90f, Mathf.SmoothStep(0, 1, (-0.55f - h) / 0.37f)) : h > -1.8f ? Mathf.Lerp(0.90f, 0.75f, (-0.92f - h) / 0.88f) : Mathf.Lerp(0.75f, 1f, Mathf.SmoothStep(0, 1, (-1.8f - h) / 0.55f));
                        side = 1 - (1 - k) * front;
                        float up = h > -2.0f ? 0.10f * Mathf.Max(0, -0.6f - h) : 0.14f * (1 - Mathf.SmoothStep(0, 1, (-2.0f - h) / 0.35f));
                        move += Vector3.up * (up * Eyes * front); jawN++;
                    }
                    // His neck under the jaw: in his photos 1.7 eye-distances across, the scan's 2.1 - as wide as the jaw, so the
                    // line of the jaw did not show. All round, front and back, it is drawn in by 14 % between the jaw and the
                    // collar, fading to nothing under the ears above and at the collar's cut below (the join is not touched).
                    float neck = h > -1.25f || h < -2.45f ? 1f : h > -1.75f ? Mathf.Lerp(1f, 0.86f, Mathf.SmoothStep(0, 1, (-1.25f - h) / 0.5f)) : h > -2.0f ? 0.86f : Mathf.Lerp(0.86f, 1f, Mathf.SmoothStep(0, 1, (-2.0f - h) / 0.45f));
                    side = Mathf.Min(side, neck);
                    if (side < 1) move -= fL * (a * (1 - side));
                    float nw = Mathf.SmoothStep(0, 1, (-0.05f - h) / 0.30f) * Mathf.SmoothStep(0, 1, (h + 0.80f) / 0.14f) * Mathf.SmoothStep(0, 1, (0.027f - Mathf.Abs(a)) / 0.012f) * (d > 0 ? 1 : 0);
                    if (nw > 0) { move -= fL * (a * 0.22f * nw); noseN++; }
                    var rad = (q - skull).normalized; float hm = r.y;
                    float lift = 0.004f * Mathf.SmoothStep(0, 1, (rad.y - 0.55f) / 0.30f) + 0.004f * Mathf.SmoothStep(0, 1, (hm - 0.057f) / 0.011f) * Mathf.SmoothStep(0, 1, (d + 0.075f) / 0.055f) * Mathf.SmoothStep(0, 1, (0.068f - Mathf.Abs(a)) / 0.020f);
                    if (lift > 0) { move += rad * lift; hairN++; }
                    allV[i] = q + move;
                }
                Debug.Log($"[player body] his jaw, nose and hair to his photos: {jawN} points of his jaw drawn in and lifted, {noseN} of his nose drawn in, {hairN} of his scalp raised");
            }
            // The scan's own collar, low on his nape and the sides of his neck: its last two centimetres above the cut
            // stand 1.7 cm out from the neck above them - a ledge round the back of his neck. They are drawn in to the
            // neck's own width just above (taken round the neck in twelve directions), widening a little downward as a neck does.
            // (round his neck's own middle, from the scan just above the cut: midway between its sides, and half a neck - 5.7 cm - in from the nape)
            var ringPts = head.Select(i => allV[i]).Where(q => q.y > 1.58f && q.y < 1.60f).ToList();
            var neckMid = new Vector2((ringPts.Min(q => q.x) + ringPts.Max(q => q.x)) / 2f, ringPts.Min(q => q.z) + 0.057f);
            Debug.Log($"[player body] his neck's middle {neckMid.x:F4} {neckMid.y:F4} (the collar's {collarC.x:F4} {collarC.y:F4})");
            {
                var hs = new HashSet<int>(head); var ring = new List<float>[12]; for (int k = 0; k < 12; k++) ring[k] = new List<float>();
                float Ang(Vector3 q) => Mathf.Atan2(q.x - neckMid.x, q.z - neckMid.y) * Mathf.Rad2Deg;      // 0 in front, +-180 behind
                foreach (int i in hs) { var q = allV[i]; if (q.y >= 1.60f && q.y < 1.62f) ring[Mathf.Clamp(Mathf.FloorToInt((Ang(q) + 180f) / 30f), 0, 11)].Add(new Vector2(q.x - neckMid.x, q.z - neckMid.y).magnitude); }
                var refR = ring.Select(l => { if (l.Count == 0) return 1f; l.Sort(); return l[l.Count / 2]; }).ToArray();
                int ledge = 0;
                foreach (int i in hs)
                {
                    var q = allV[i]; if (q.y >= 1.60f) continue;
                    float f = (Ang(q) + 180f) / 30f - 0.5f; int k0 = Mathf.FloorToInt(f); float fr = f - k0;
                    float lim = Mathf.Lerp(refR[(k0 + 12) % 12], refR[(k0 + 13) % 12], fr); if (lim > 0.078f) continue;          // (the jaw and chin, not the neck)
                    lim += 0.002f + 0.10f * (1.60f - q.y);
                    var r = new Vector2(q.x - neckMid.x, q.z - neckMid.y); float mr = r.magnitude;
                    // behind, the scan's collar is folded on to his neck: a slit under the fold, its points inside the neck's
                    // line and their normals turned down (a dark crack across his nape). There every point is set on the line
                    // and faces straight out, so the nape is one plain surface down into the collar
                    float nape = Mathf.SmoothStep(0, 1, (Mathf.Abs(Ang(q)) - 95f) / 30f) * Mathf.SmoothStep(0, 1, (1.60f - q.y) / 0.012f);
                    if (mr <= lim && nape <= 0f) continue;
                    float nr = mr > lim ? lim : Mathf.Lerp(mr, lim, nape); if (mr < 1e-5f) continue;
                    r *= nr / mr; allV[i] = new Vector3(neckMid.x + r.x, q.y, neckMid.y + r.y); ledge++;
                    if (nape > 0f) allN[i] = Vector3.Slerp(allN[i], new Vector3(r.x, 0, r.y).normalized, nape).normalized;
                }
                Debug.Log($"[player body] the scan's collar ledge round his nape: {ledge} points drawn in to his neck");
            }
            // The neck's open edge, where the scan was cut. The head is kept whole above 1.59 m, the neck only within
            // 7.5 cm of its middle, so the edge runs round the bottom of his neck at the back and climbs under his chin
            // and along the underside of his jaw at the front and sides. Those points were once pulled straight down into
            // the collar: that dragged his chin and jaw down with them and hung one flat slab from his lips to the collar -
            // a long square face with no chin and no jaw line (owner, Dec 2026). Now his chin and jaw stay where the scan
            // has them, and a short neck is stitched on under them: every point of the open edge gets a twin inside the
            // collar, no further out than his neck, and the band between closes the gap. Under the chin and the jaw the
            // band slopes back and in to the throat, as a man's does; at the nape it is a centimetre or two of neck.
            // (the scan's points are split along the seams of its texture, so its surface is read with the points at one
            // place taken as one: otherwise every seam is an open edge too)
            var atPlace = new Dictionary<Vector3Int, int>(); var same = new Dictionary<int, int>();
            int Same(int i) { if (same.TryGetValue(i, out var w)) return w; var q = allV[i] * 20000f; var key = new Vector3Int(Mathf.RoundToInt(q.x), Mathf.RoundToInt(q.y), Mathf.RoundToInt(q.z)); if (!atPlace.TryGetValue(key, out w)) atPlace[key] = w = i; same[i] = w; return w; }
            var edgeUse = new Dictionary<(int, int), int>(); var dirEdge = new List<(int, int)>(); var upFrom = new Dictionary<(int, int), int>();
            for (int t = 0; t < head.Count; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a0 = head[t + e], b0 = head[t + (e + 1) % 3], wa = Same(a0), wb = Same(b0); var k = wa < wb ? (wa, wb) : (wb, wa);
                    edgeUse[k] = edgeUse.TryGetValue(k, out var c0) ? c0 + 1 : 1; dirEdge.Add((a0, b0)); upFrom[(a0, b0)] = head[t + (e + 2) % 3];
                }
            var open = dirEdge.Where(d => { int wa = Same(d.Item1), wb = Same(d.Item2); return wa != wb && edgeUse[wa < wb ? (wa, wb) : (wb, wa)] == 1; }).ToList();
            // the open edges as loops: only the loop that reaches down to the cut is his neck (the others are the scan's
            // own holes - his eyes - and stay as they are)
            var root = new Dictionary<int, int>();
            int LoopOf(int x) { while (root.TryGetValue(x, out var p) && p != x) x = p; return x; }
            foreach (var (a1, b1) in open) { int a0 = Same(a1), b0 = Same(b1); if (!root.ContainsKey(a0)) root[a0] = a0; if (!root.ContainsKey(b0)) root[b0] = b0; int ra = LoopOf(a0), rb = LoopOf(b0); if (ra != rb) root[ra] = rb; }
            var loopLow = new Dictionary<int, float>();
            foreach (var i in root.Keys) { int r0 = LoopOf(i); loopLow[r0] = Mathf.Min(loopLow.TryGetValue(r0, out var y0) ? y0 : float.MaxValue, allV[i].y); }
            var neckLoops = new HashSet<int>(loopLow.Where(kv => kv.Value < NeckCut + 0.012f).Select(kv => kv.Key));
            var rimEdges = open.Where(d => neckLoops.Contains(LoopOf(Same(d.Item1))) && allV[d.Item1].y < 1.62f && allV[d.Item2].y < 1.62f).ToList();   // (higher up the loop runs on into the scan's holes)
            var low = new List<float>();
            foreach (int t in head) { var q = allV[t]; if (q.y > NeckCut && q.y < NeckCut + 0.02f) low.Add(new Vector2(q.x - neckMid.x, q.z - neckMid.y).magnitude); }
            low.Sort(); float neckR = low.Count > 0 ? low[low.Count / 2] : 0.06f;
            const float Tuck = 1.45f;           // well inside the shirt (the collar's top is at 1.53-1.555 m, lower in front)
            // His throat inside the soldier's collar. The collar's opening is 4.4-5 cm from its middle in front, 6.3 at the
            // sides and 7.2 behind; the neck stitched on was his own neck's width all round (6.2-6.8 cm in front), so in
            // front it stood outside the shirt as a square tube with its cut end showing. Now the throat is narrower than
            // the collar everywhere - set back under the chin as a man's is - and runs down out of sight.
            float Throat(Vector2 dir)
            {
                float a = Mathf.Abs(Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg);
                return a < 40f ? 0.045f : a < 90f ? Mathf.Lerp(0.045f, 0.058f, Mathf.SmoothStep(0, 1, (a - 40f) / 50f)) : a < 130f ? 0.058f : Mathf.Lerp(0.058f, 0.066f, (a - 130f) / 50f);      // (behind, the collar stands 7.2 cm off: his nape runs straight down into it - narrowed to 5.4 cm it stepped in a centimetre under the cut, a dark slit across his nape)
            }
            var deep = new Dictionary<int, int>();
            var twin = new Dictionary<int, int>(); float rimLow = float.MaxValue, rimHigh = float.MinValue; int drawnIn = 0;
            int Twin(int i, int above)
            {
                if (twin.TryGetValue(i, out var n0)) return n0;
                var p = allV[i]; var r = new Vector2(p.x - neckMid.x, p.z - neckMid.y); float mr = r.magnitude;
                var dir = mr > 1e-5f ? r / mr : Vector2.up;
                float want = Mathf.Min(mr * 0.96f, Throat(dir)); if (mr * 0.96f > Throat(dir)) drawnIn++;
                rimLow = Mathf.Min(rimLow, p.y); rimHigh = Mathf.Max(rimHigh, p.y);
                n0 = allV.Count; twin[i] = n0;
                allV.Add(new Vector3(neckMid.x + dir.x * want, p.y - 0.018f, neckMid.y + dir.y * want));
                allN.Add(new Vector3(dir.x, 0, dir.y)); allUv.Add(allUv[above]); allW.Add(allW[i]);
                deep[n0] = allV.Count;                                // and the same point again, down inside the shirt
                allV.Add(new Vector3(neckMid.x + dir.x * want, Tuck, neckMid.y + dir.y * want));
                allN.Add(new Vector3(dir.x, 0, dir.y)); allUv.Add(allUv[above]); allW.Add(new BoneWeight { boneIndex0 = bChest, weight0 = 1f });       // (with the chest, as the shirt round it is: with the neck it swung out through the shirt front when he looked down)   // (its colour from the skin a step up his neck: the edge's own texels are the scan's pale cut)
                return n0;
            }
            // each open edge a -> b of a head triangle: the band's quad b, a, a', b' (wound the same way as his skin)
            foreach (var (a0, b0) in rimEdges)
            {
                int up = upFrom[(a0, b0)], ta = Twin(a0, up), tb = Twin(b0, up);
                neckBand.Add(b0); neckBand.Add(a0); neckBand.Add(ta);
                neckBand.Add(b0); neckBand.Add(ta); neckBand.Add(tb);
                // and its back face as well: the scan's own winding is not the same all the way round the cut, so a band
                // wound one way showed the inside of his neck through a gap at the nape (a hundred triangles)
                neckBand.Add(a0); neckBand.Add(b0); neckBand.Add(ta);
                neckBand.Add(ta); neckBand.Add(b0); neckBand.Add(tb);
                int da = deep[ta], db = deep[tb];                      // the throat itself, from under the jaw down into the shirt
                neckBand.Add(tb); neckBand.Add(ta); neckBand.Add(da); neckBand.Add(tb); neckBand.Add(da); neckBand.Add(db);
                neckBand.Add(ta); neckBand.Add(tb); neckBand.Add(da); neckBand.Add(da); neckBand.Add(tb); neckBand.Add(db);
            }
            // the scan's own small holes low on his neck and nape (it lost the points there; the old pull into the collar
            // used to drag them shut): each is closed with a fan from its middle, both faces, in its own skin's colour
            var holeEdges = open.Where(d => !neckLoops.Contains(LoopOf(Same(d.Item1)))).GroupBy(d => LoopOf(Same(d.Item1)));
            int capped = 0;
            foreach (var hole in holeEdges)
            {
                var pts = hole.SelectMany(d => new[] { d.Item1, d.Item2 }).Distinct().ToList();
                if (pts.Max(i => allV[i].y) > 1.60f || pts.Count > 40) continue;          // (his eyes, higher up, stay open: the iris shows through them)
                var mid = Vector3.zero; foreach (int i in pts) mid += allV[i]; mid /= pts.Count;
                var outw = new Vector3(mid.x - collarC.x, 0, mid.z - collarC.y).normalized;
                int c = allV.Count; allV.Add(mid); allN.Add(outw); allUv.Add(allUv[pts[0]]); allW.Add(allW[pts[0]]);
                foreach (var (a0, b0) in hole) { neckBand.Add(b0); neckBand.Add(a0); neckBand.Add(c); neckBand.Add(a0); neckBand.Add(b0); neckBand.Add(c); }
                capped++;
            }
            Debug.Log($"[player body] the scan's small holes in his neck closed: {capped}");
            Debug.Log($"[player body] his neck {neckR * 100:F1} cm round; the open edge under his chin, jaw and nape: {twin.Count} points " +
                      $"({rimLow:F3}..{rimHigh:F3} m, {rimEdges.Count} edges in {neckLoops.Count} loop(s); {open.Count - rimEdges.Count} edges of the scan's other holes left) " +
                      $"left where they are, a neck stitched on under them down to {Tuck} m inside the collar ({drawnIn} drawn in to his neck's width)");
        }
        // A long-sleeved combat shirt (owner, Dec 2026: his scan wears a T-shirt, so the arm went shirt - bare skin - the
        // soldier's camouflage - glove, and looked cut off). From partway down his short sleeve to the glove, his arm
        // and the soldier's forearm become one sleeve in the cloth of his own shirt: a patch of his chest is drawn into
        // a texture (PlayerSleeve.png) and wrapped round the arm (round = across the patch, along = down it, mirrored
        // at the edges so the camouflage never breaks). The gloves stay the soldier's.
        const float ArmCut = 0.30f;
        var hv = soldier.bones.Select(x => x.name.Contains("Hand")).ToArray();
        float HandW(int j) { var w = sw[j]; float h = 0; if (hv[w.boneIndex0]) h += w.weight0; if (hv[w.boneIndex1]) h += w.weight1; if (hv[w.boneIndex2]) h += w.weight2; if (hv[w.boneIndex3]) h += w.weight3; return h; }
        bool Sleeve(int a, int b, int c) => !HeadOnSoldier && sv[a].y > 1.1f && (HandW(a) + HandW(b) + HandW(c)) / 3f < 0.5f;
        SleeveTexture(v, src.uv, keepTris);
        // the arm's axis, slice by slice, to wrap round
        var axis = new Dictionary<(int, int), Vector2>();
        Vector2 Axis(float sg, float ax)
        {
            var k = ((int)sg, (int)Mathf.Round(ax * 100));
            if (axis.TryGetValue(k, out var c)) return c;
            var pts = sv.Where(q => Mathf.Sign(q.x) == sg && Mathf.Abs(Mathf.Abs(q.x) - ax) < 0.012f && q.y > 1.1f).Select(q => new Vector2(q.y, q.z)).ToList();
            return axis[k] = pts.Count == 0 ? new Vector2(1.38f, 0f) : new Vector2(pts.Average(q => q.x), pts.Average(q => q.y));
        }
        Vector2 SleeveUv(Vector3 p)
        {
            float sg = Mathf.Sign(p.x), ax = Mathf.Abs(p.x); var c = Axis(sg, Mathf.Clamp(ax, 0.2f, 0.7f));
            float ang = Mathf.Atan2(p.z - c.y, -(p.y - c.x));          // the seam (+-180 deg) on top of the arm, mirrored so it never shows
            return new Vector2(ang / (2 * Mathf.PI) * 0.29f / SleevePatchW, ax / SleevePatchH);
        }
        var sleeveSub = new List<int>(); var scanSleeve = new Dictionary<int, int>();
        // his own arm beyond the cut moves to the sleeve
        if (!HeadOnSoldier)
        {
            var still = new List<int>(keepTris.Count);
            for (int t = 0; t < keepTris.Count; t += 3)
            {
                int ia = keepTris[t], ib = keepTris[t + 1], ic = keepTris[t + 2];
                float cx = Mathf.Abs((v[ia].x + v[ib].x + v[ic].x) / 3f), cy = (v[ia].y + v[ib].y + v[ic].y) / 3f;
                if (cx < ArmCut || cy < 1.1f) { still.Add(ia); still.Add(ib); still.Add(ic); continue; }
                foreach (var i in new[] { ia, ib, ic })
                {
                    if (!scanSleeve.TryGetValue(i, out var ni)) { ni = allV.Count; scanSleeve[i] = ni; allV.Add(v[i]); allN.Add(nrm[i]); allUv.Add(SleeveUv(v[i])); allW.Add(weights[i]); }
                    sleeveSub.Add(ni);
                }
            }
            keepTris.Clear(); keepTris.AddRange(still);
        }
        var sleeveMap = new Dictionary<int, int>(); int sleeveTris = 0;
        for (int s = 0; s < sm.subMeshCount; s++)
        {
            handSubs[s] = new List<int>(); var st = sm.GetTriangles(s);
            for (int t = 0; t < st.Length; t += 3)
            {
                if (HeadOnSoldier ? !soldierKeep[st[t]] || !soldierKeep[st[t + 1]] || !soldierKeep[st[t + 2]] : !HandV(st[t]) || !HandV(st[t + 1]) || !HandV(st[t + 2])) continue;
                if (Sleeve(st[t], st[t + 1], st[t + 2]))
                {
                    // the forearm of the sleeve, in his own shirt (owner, Dec 2026: the soldier's camouflage below the
                    // elbow against his scanned shirt above it made the arm look cut off)
                    for (int e = 0; e < 3; e++)
                    {
                        int j = st[t + e];
                        if (!sleeveMap.TryGetValue(j, out var ni)) { ni = allV.Count; sleeveMap[j] = ni; allV.Add(sv[j]); allN.Add(sN[j]); allUv.Add(SleeveUv(sv[j])); allW.Add(sw[j]); }
                        sleeveSub.Add(ni);
                    }
                    sleeveTris++; continue;
                }
                for (int e = 0; e < 3; e++)
                {
                    int j = st[t + e];
                    if (!map.TryGetValue(j, out var ni)) { ni = allV.Count; map[j] = ni; allV.Add(sv[j]); allN.Add(sN[j]); allUv.Add(sUv[j]); allW.Add(sw[j]); }
                    handSubs[s].Add(ni);
                }
            }
        }
        Debug.Log($"[player body] the soldier's hands and boots: {map.Count} vertices, {handSubs.Sum(x => x.Count) / 3} triangles");
        Debug.Log($"[player body] long sleeves: the soldier's forearms {sleeveTris} triangles, his own arm past {ArmCut} m {scanSleeve.Count} points");

        var m = new Mesh { name = "PlayerBody", indexFormat = allV.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
        m.SetVertices(allV); m.SetNormals(allN); m.SetUVs(0, allUv);
        m.subMeshCount = 2 + sm.subMeshCount; keepTris.AddRange(neckBand); m.SetTriangles(keepTris, 0);   // (the neck's band last: its points are not the scan's, so the sleeve pass above never sees it)
        for (int s = 0; s < sm.subMeshCount; s++) m.SetTriangles(handSubs[s], 1 + s);
        m.SetTriangles(sleeveSub, 1 + sm.subMeshCount);           // the sleeves, last (PlayerSleeve.mat)
        m.boneWeights = allW.ToArray(); m.bindposes = sm.bindposes;
        m.RecalculateBounds(); m.RecalculateTangents();
        Save(m, Dir + "/PlayerBody.asset");
        return AssetDatabase.LoadAssetAtPath<Mesh>(Dir + "/PlayerBody.asset");
    }

    const float SleevePatchW = 0.26f, SleevePatchH = 0.30f;
    // A patch of his shirt front (x -0.13..0.13, y 1.10..1.40), drawn from his own scan and texture into an image: the
    // cloth for his sleeves.
    static void SleeveTexture(Vector3[] v, Vector2[] uv, List<int> tris)
    {
        var albedo = new Texture2D(2, 2); albedo.LoadImage(System.IO.File.ReadAllBytes(Dir + "/PlayerBody_Albedo.png"));
        const int W = 260, H = 300; float x0 = -SleevePatchW / 2, y0 = 1.10f;
        var px = new Color[W * H]; var depth = new float[W * H]; for (int i = 0; i < depth.Length; i++) depth[i] = float.MinValue;
        for (int t = 0; t < tris.Count; t += 3)
        {
            int a = tris[t], b = tris[t + 1], c = tris[t + 2];
            if (v[a].z < 0 || v[b].z < 0 || v[c].z < 0) continue;              // the front only
            Vector2 P(int i) => new Vector2((v[i].x - x0) / SleevePatchW * W, (v[i].y - y0) / SleevePatchH * H);
            Vector2 pa = P(a), pb = P(b), pc = P(c);
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.x, Mathf.Min(pb.x, pc.x)))), maxX = Mathf.Min(W - 1, Mathf.CeilToInt(Mathf.Max(pa.x, Mathf.Max(pb.x, pc.x))));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.y, Mathf.Min(pb.y, pc.y)))), maxY = Mathf.Min(H - 1, Mathf.CeilToInt(Mathf.Max(pa.y, Mathf.Max(pb.y, pc.y))));
            if (minX > maxX || minY > maxY) continue;
            float den = (pb.y - pc.y) * (pa.x - pc.x) + (pc.x - pb.x) * (pa.y - pc.y); if (Mathf.Abs(den) < 1e-6f) continue;
            for (int yy = minY; yy <= maxY; yy++) for (int xx = minX; xx <= maxX; xx++)
            {
                var q = new Vector2(xx + 0.5f, yy + 0.5f);
                float l1 = ((pb.y - pc.y) * (q.x - pc.x) + (pc.x - pb.x) * (q.y - pc.y)) / den, l2 = ((pc.y - pa.y) * (q.x - pc.x) + (pa.x - pc.x) * (q.y - pc.y)) / den, l3 = 1 - l1 - l2;
                if (l1 < -0.001f || l2 < -0.001f || l3 < -0.001f) continue;
                float z = l1 * v[a].z + l2 * v[b].z + l3 * v[c].z; int k = yy * W + xx; if (z <= depth[k]) continue;
                depth[k] = z; var u = l1 * uv[a] + l2 * uv[b] + l3 * uv[c]; px[k] = albedo.GetPixelBilinear(u.x, u.y);
            }
        }
        // any holes from their neighbours
        for (int pass = 0; pass < 6; pass++)
            for (int k = 0; k < px.Length; k++)
            {
                if (depth[k] != float.MinValue) continue;
                int x = k % W, y = k / W; Color sum = Color.clear; int n = 0;
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int xx = x + dx, yy = y + dy; if (xx < 0 || yy < 0 || xx >= W || yy >= H) continue; int q = yy * W + xx; if (depth[q] != float.MinValue) { sum += px[q]; n++; } }
                if (n > 0) { px[k] = sum / n; depth[k] = 0; }
            }
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.SetPixels(px); tex.Apply();
        var path = Dir + "/PlayerSleeve.png"; System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        AssetDatabase.ImportAsset(path);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path); ti.wrapMode = TextureWrapMode.Mirror; ti.sRGBTexture = true; ti.SaveAndReimport();
    }

    static Material SleeveMaterial()
    {
        var path = Dir + "/PlayerSleeve.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/PlayerSleeve.png")); mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.12f); mat.SetFloat("_Metallic", 0f); mat.SetFloat("_Cull", 0f); mat.doubleSidedGI = true;
        EditorUtility.SetDirty(mat); AssetDatabase.SaveAssets();
        return mat;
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
        body.sharedMesh = mesh; body.sharedMaterials = new[] { mat }.Concat(soldierMats.Take(mesh.subMeshCount - 2)).Append(SleeveMaterial()).ToArray(); body.updateWhenOffscreen = true;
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
            // his head and neck are never taken out here: a hole in them shows the inside of his face (the head is closed
            // whatever a pose does to a triangle of it)
            bool headTri = HeadOnSoldier || (rest[tri[t]].y > 1.56f && rest[tri[t + 1]].y > 1.56f && rest[tri[t + 2]].y > 1.56f);   // on the soldier, this part of the mesh is only his head and neck
            if (worst[t / 3] > 3.0f && !headTri)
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
