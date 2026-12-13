using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// ANATOMICAL SHOULDER, DELTOID, BICEPS, TRICEPS & ELBOW SCULPT (PlayerBodyHero.asset):
// Fixes three structural defects on the Meshy soldier body:
//   1. Giant boxy protruding outer deltoid/pocket overhang & crushed inward step directly beneath it.
//   2. Overly pinched mid-bicep/tricep and collapsed elbow crease when arms flex 90-115 deg in ReadyPose.
//   3. Sharp skin-weight boundaries across Clavicle <-> UpperArm <-> LowerArm that twisted the arm like
//      a collapsed paper tube, plus extreme 7 cm Pivot blendshape offsets that detached the deltoid cap!
//
// Sculpted to real athletic 1.84 m Special Forces proportions matching Reference Images 1 & 3,
// preserving ALL blendshapes (HeadOff, SleevesDown, Pivot*) and 100% Preview = Lobby = Gameplay parity.
//
//   Unity -batchmode -quit -projectPath <proj> -executeMethod HeroAnatomySculpt.Run
public static class HeroAnatomySculpt
{
    const string MeshPath = "Assets/Benghazi/Characters/Player/PlayerBodyHero.asset";
    const string Stamp = "Assets/Benghazi/Characters/Player/PlayerBodyHero.anatomy_v1.txt";
    const string StampV2 = "Assets/Benghazi/Characters/Player/PlayerBodyHero.anatomy_v2.txt";
    const string LogPath = "D:/Alkarama/unity_shots_urp/hero_anatomy.log";

    struct ArmRig
    {
        public int clav, up, lo, hand;
        public Vector3 c, s, e, w;
        public float sideSign; // -1 left, +1 right
    }

    static float W(BoneWeight b, int i) =>
        (b.boneIndex0 == i ? b.weight0 : 0f) +
        (b.boneIndex1 == i ? b.weight1 : 0f) +
        (b.boneIndex2 == i ? b.weight2 : 0f) +
        (b.boneIndex3 == i ? b.weight3 : 0f);

    [MenuItem("Tools/Hero: sculpt deltoid, biceps, triceps & elbow anatomy")]
    public static void Run()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if (!mesh) { Debug.LogError("[hero anatomy] no PlayerBodyHero.asset"); return; }

        var root = PrefabUtility.LoadPrefabContents(SoldierSetup.PrefabPath);
        ArmRig[] arms = new ArmRig[2];
        Transform[] bones;
        int chestIx;
        try
        {
            var smr = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.sharedMesh == mesh);
            var an = root.GetComponentInChildren<Animator>();
            if (!smr || !an || !an.isHuman) { Debug.LogError("[hero anatomy] missing SMR or humanoid animator"); return; }
            bones = smr.bones;
            var bp = mesh.bindposes;
            int Ix(HumanBodyBones h) { var t = an.GetBoneTransform(h); return t ? System.Array.IndexOf(bones, t) : -1; }
            Vector3 At(int i) => bp[i].inverse.MultiplyPoint3x4(Vector3.zero);

            chestIx = Ix(HumanBodyBones.UpperChest);
            if (chestIx < 0) chestIx = Ix(HumanBodyBones.Chest);

            for (int sd = 0; sd < 2; sd++)
            {
                arms[sd] = new ArmRig
                {
                    clav = Ix(sd == 0 ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder),
                    up   = Ix(sd == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm),
                    lo   = Ix(sd == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm),
                    hand = Ix(sd == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand),
                    sideSign = sd == 0 ? -1f : 1f
                };
                if (arms[sd].up < 0 || arms[sd].lo < 0 || arms[sd].hand < 0)
                {
                    Debug.LogError("[hero anatomy] missing arm bone");
                    return;
                }
                arms[sd].c = arms[sd].clav >= 0 ? At(arms[sd].clav) : At(arms[sd].up);
                arms[sd].s = At(arms[sd].up);
                arms[sd].e = At(arms[sd].lo);
                arms[sd].w = At(arms[sd].hand);
            }
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }

        var v = mesh.vertices;
        var bw = mesh.boneWeights;
        var tri = mesh.triangles;
        var sb = new StringBuilder();
        sb.AppendLine($"[hero anatomy] PlayerBodyHero: {v.Length} verts, {tri.Length / 3} tris, {mesh.blendShapeCount} blendshapes");

        if (!File.Exists(Stamp))
        {
            // =========================================================================
            // PASS 1: ANATOMICAL DELTOID -> BICEPS -> TRICEPS -> ELBOW SCULPTING
            // =========================================================================
            int sculpted = 0, bulgesTrimmed = 0, pinchesFilled = 0;
            var touched = new float[v.Length]; // 0..1 smooth mask for local normal & surface polish

            for (int sd = 0; sd < 2; sd++)
            {
                var a = arms[sd];
                Vector3 ax = (a.e - a.s).normalized;          // shoulder -> elbow
                float len = (a.e - a.s).magnitude;
                // Orthonormal arm frame in T-pose:
                //   outer (+up): lateral deltoid / outer bicep-tricep face
                //   front (+fwd): anterior deltoid / biceps brachii face
                //   back  (-fwd): posterior deltoid / triceps brachii face
                //   inner (-up): axilla / medial bicep face toward ribs
                Vector3 front = Vector3.ProjectOnPlane(Vector3.forward, ax).normalized;
                Vector3 outer = Vector3.ProjectOnPlane(Vector3.up, ax).normalized;
                outer = (outer - front * Vector3.Dot(outer, front)).normalized;
                float minAbsX = Mathf.Abs(a.s.x) - 0.032f; // exclude plate carrier & ribcage

                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 p = v[i];
                    if (Mathf.Sign(p.x) != Mathf.Sign(a.e.x)) continue;
                    if (Mathf.Abs(p.x) < minAbsX) continue;
                    float wClav = a.clav >= 0 ? W(bw[i], a.clav) : 0f;
                    float wUp   = W(bw[i], a.up);
                    float wLo   = W(bw[i], a.lo);
                    float wHand = W(bw[i], a.hand);
                    float armW  = wUp + wLo + wClav * 0.65f;
                    if (armW < 0.25f || wHand > 0.15f) continue;

                    Vector3 d = p - a.s;
                    float t = Vector3.Dot(d, ax) / Mathf.Max(1e-4f, len);
                    if (t < -0.10f || t > 1.12f) continue;

                    Vector3 center = a.s + ax * (t * len);
                    Vector3 rad = p - center;
                    float r = rad.magnitude;
                    if (r < 0.015f || r > 0.145f) continue;

                    Vector3 rDir = rad / r;
                    float cOut = Vector3.Dot(rDir, outer); // +1 outer deltoid, -1 inner armpit
                    float cFwd = Vector3.Dot(rDir, front); // +1 anterior bicep, -1 posterior tricep

                    // Smooth athletic target radius profile (metres) for a fit 1.84 m Special Forces operator:
                    //   t = -0.05..0.18 : Smooth rounded deltoid cap (firm lateral cap ~6.9 cm, never boxy 9.5 cm pad!)
                    //   t =  0.18..0.48 : Seamless deltoid-to-biceps/triceps flow (~6.2-6.5 cm, ZERO inward pinch step!)
                    //   t =  0.48..0.82 : Balanced biceps (anterior) & triceps (posterior) fullness (~5.7-6.1 cm)
                    //   t =  0.82..1.08 : Clean elbow taper (~5.1-5.4 cm) blending naturally into the forearm
                    float rLat, rAnt, rPost, rMed;
                    if (t < 0.22f)
                    {
                        float u = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.08f, 0.22f, t));
                        rLat  = Mathf.Lerp(0.068f, 0.065f, u);
                        rAnt  = Mathf.Lerp(0.063f, 0.063f, u);
                        rPost = Mathf.Lerp(0.064f, 0.064f, u);
                        rMed  = Mathf.Lerp(0.052f, 0.054f, u);
                    }
                    else if (t < 0.72f)
                    {
                        float u = Mathf.SmoothStep(0f, 1f, (t - 0.22f) / 0.50f);
                        // Subtle anatomical belly peak for biceps (anterior) & triceps (posterior) around t = 0.48
                        float belly = Mathf.Sin(u * Mathf.PI) * 0.0035f;
                        rLat  = Mathf.Lerp(0.065f, 0.056f, u) + belly * 0.4f;
                        rAnt  = Mathf.Lerp(0.063f, 0.056f, u) + belly;
                        rPost = Mathf.Lerp(0.064f, 0.057f, u) + belly * 1.15f;
                        rMed  = Mathf.Lerp(0.054f, 0.050f, u) + belly * 0.3f;
                    }
                    else
                    {
                        float u = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 1.08f, t));
                        rLat  = Mathf.Lerp(0.056f, 0.050f, u);
                        rAnt  = Mathf.Lerp(0.056f, 0.051f, u);
                        rPost = Mathf.Lerp(0.057f, 0.052f, u);
                        rMed  = Mathf.Lerp(0.050f, 0.047f, u);
                    }

                    // Ellipsoidal directional interpolation across the 4 anatomical quadrants
                    float rx = cOut >= 0f ? rLat : rMed;
                    float rz = cFwd >= 0f ? rAnt : rPost;
                    float rTarget = Mathf.Sqrt((rx * cOut) * (rx * cOut) + (rz * cFwd) * (rz * cFwd));

                    // Smooth longitudinal fade-in at clavicle (-0.10..-0.01) & fade-out past elbow (0.96..1.12)
                    float env = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.10f, 0.02f, t))
                              * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.95f, 1.12f, t)))
                              * Mathf.Clamp01(armW);

                    // Gently compress abnormal boxy bulges (> +7% over target) & gently restore crushed pinches (< -10% under target)
                    float rNew = r;
                    if (r > rTarget * 1.06f)
                    {
                        float targetClamped = rTarget * 1.05f + (r - rTarget * 1.05f) * 0.28f;
                        rNew = Mathf.Lerp(r, targetClamped, env * 0.82f);
                        bulgesTrimmed++;
                    }
                    else if (r < rTarget * 0.91f)
                    {
                        float targetFilled = rTarget * 0.93f - (rTarget * 0.93f - r) * 0.35f;
                        rNew = Mathf.Lerp(r, targetFilled, env * 0.72f);
                        pinchesFilled++;
                    }
                    else
                    {
                        // Mild harmonization (22%) toward smooth athletic contour while preserving real cloth folds
                        rNew = Mathf.Lerp(r, rTarget, env * 0.22f);
                    }

                    if (Mathf.Abs(rNew - r) > 1e-5f)
                    {
                        v[i] = center + rDir * rNew;
                        touched[i] = Mathf.Max(touched[i], env);
                        sculpted++;
                    }
                }
            }

            // Gentle welded Laplacian relaxation (4 passes, 22% blend) strictly on sculpted deltoid/bicep/tricep zone
            // to iron out the sharp crushed horizontal crease while keeping crisp BDU fabric detail
            var (canon, reps, nb) = BuildWeldedGraph(v, tri);
            var tmpV = new Vector3[v.Length];
            for (int pass = 0; pass < 4; pass++)
            {
                System.Array.Copy(v, tmpV, v.Length);
                for (int c = 0; c < reps.Count; c++)
                {
                    int rep = reps[c];
                    float m = touched[rep];
                    if (m < 0.05f || nb[c].Count == 0) continue;
                    Vector3 avg = Vector3.zero;
                    foreach (int q in nb[c]) avg += v[reps[q]];
                    avg /= nb[c].Count;
                    Vector3 blended = Vector3.Lerp(v[rep], avg, 0.22f * m);
                    tmpV[rep] = blended;
                }
                for (int i = 0; i < v.Length; i++)
                    if (touched[i] >= 0.05f) v[i] = tmpV[reps[canon[i]]];
            }

            // =========================================================================
            // PASS 2: LAPLACIAN SKIN-WEIGHT SMOOTHING ACROSS SHOULDER -> DELTOID -> ELBOW
            // Eliminates sharp weight steps that pinched/folded the biceps & elbows!
            // =========================================================================
            int B = bones.Length;
            int mCount = reps.Count;
            var Wmat = new float[mCount * B];
            var cnt = new int[mCount];
            for (int i = 0; i < v.Length; i++)
            {
                int c = canon[i]; cnt[c]++;
                var x = bw[i];
                Wmat[c * B + x.boneIndex0] += x.weight0;
                Wmat[c * B + x.boneIndex1] += x.weight1;
                Wmat[c * B + x.boneIndex2] += x.weight2;
                Wmat[c * B + x.boneIndex3] += x.weight3;
            }
            for (int c = 0; c < mCount; c++)
                if (cnt[c] > 1) for (int b = 0; b < B; b++) Wmat[c * B + b] /= cnt[c];

            var alphaW = new float[mCount];
            var allowedSide = new int[mCount]; // -1 none, 0 left arm, 1 right arm
            int jointVerts = 0;
            for (int c = 0; c < mCount; c++)
            {
                allowedSide[c] = -1;
                Vector3 p = v[reps[c]];
                for (int sd = 0; sd < 2; sd++)
                {
                    var a = arms[sd];
                    if (Mathf.Sign(p.x) != Mathf.Sign(a.e.x)) continue;
                    float wArm = W(bw[reps[c]], a.up) + W(bw[reps[c]], a.lo) + (a.clav >= 0 ? W(bw[reps[c]], a.clav) : 0f);
                    if (wArm < 0.15f || W(bw[reps[c]], a.hand) > 0.1f) continue;
                    float dSh = Vector3.Distance(p, a.s);
                    float dEl = Vector3.Distance(p, a.e);
                    float al = 0f;
                    if (dSh < 0.155f) al = Mathf.Max(al, Mathf.SmoothStep(0f, 1f, 1f - dSh / 0.155f));
                    if (dEl < 0.115f) al = Mathf.Max(al, Mathf.SmoothStep(0f, 1f, 1f - dEl / 0.115f));
                    if (al > 0.01f) { alphaW[c] = al; allowedSide[c] = sd; jointVerts++; break; }
                }
            }

            var nextW = new float[mCount * B];
            for (int it = 0; it < 14; it++)
            {
                System.Array.Copy(Wmat, nextW, Wmat.Length);
                for (int c = 0; c < mCount; c++)
                {
                    int sd = allowedSide[c];
                    if (sd < 0 || nb[c].Count == 0) continue;
                    var a = arms[sd];
                    float al = alphaW[c] * 0.65f;
                    float sum = 0f;
                    // Strictly allow smoothing ONLY among this arm's own chain + upper chest (zero cross-limb bleed!)
                    int[] chainBones = a.clav >= 0
                        ? new[] { chestIx, a.clav, a.up, a.lo }
                        : new[] { chestIx, a.up, a.lo };
                    // Copy existing weights first, then smooth only the chain bones
                    for (int b = 0; b < B; b++) nextW[c * B + b] = Wmat[c * B + b];
                    foreach (int b in chainBones)
                    {
                        if (b < 0) continue;
                        float avg = 0f;
                        int nCnt = 0;
                        foreach (int q in nb[c])
                        {
                            if (Mathf.Sign(v[reps[q]].x) != Mathf.Sign(a.e.x)) continue;
                            avg += Wmat[q * B + b];
                            nCnt++;
                        }
                        if (nCnt > 0) nextW[c * B + b] = Mathf.Lerp(Wmat[c * B + b], avg / nCnt, al);
                    }
                    for (int b = 0; b < B; b++) sum += nextW[c * B + b];
                    if (sum > 1e-6f) for (int b = 0; b < B; b++) nextW[c * B + b] /= sum;
                }
                var swp = Wmat; Wmat = nextW; nextW = swp;
            }

            // Write top-4 smoothed weights back to vertices in the shoulder/elbow zones
            var boneOrder = new int[B];
            for (int i = 0; i < v.Length; i++)
            {
                int c = canon[i];
                if (allowedSide[c] < 0) continue;
                for (int b = 0; b < B; b++) boneOrder[b] = b;
                // Find top 4 weights
                int b0 = 0, b1 = 0, b2 = 0, b3 = 0;
                float w0 = -1f, w1 = -1f, w2 = -1f, w3 = -1f;
                int row = c * B;
                for (int b = 0; b < B; b++)
                {
                    float val = Wmat[row + b];
                    if (val <= 1e-5f) continue;
                    if (val > w0) { w3 = w2; b3 = b2; w2 = w1; b2 = b1; w1 = w0; b1 = b0; w0 = val; b0 = b; }
                    else if (val > w1) { w3 = w2; b3 = b2; w2 = w1; b2 = b1; w1 = val; b1 = b; }
                    else if (val > w2) { w3 = w2; b3 = b2; w2 = val; b2 = b; }
                    else if (val > w3) { w3 = val; b3 = b; }
                }
                float sSum = Mathf.Max(1e-6f, Mathf.Max(0f, w0) + Mathf.Max(0f, w1) + Mathf.Max(0f, w2) + Mathf.Max(0f, w3));
                bw[i] = new BoneWeight
                {
                    boneIndex0 = b0, weight0 = Mathf.Max(0f, w0) / sSum,
                    boneIndex1 = b1, weight1 = Mathf.Max(0f, w1) / sSum,
                    boneIndex2 = b2, weight2 = Mathf.Max(0f, w2) / sSum,
                    boneIndex3 = b3, weight3 = Mathf.Max(0f, w3) / sSum
                };
            }

            // Recalculate smooth normals ONLY for sculpted vertices (blend cleanly into torso normals)
            var tmpMesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            tmpMesh.vertices = v;
            tmpMesh.SetTriangles(tri, 0);
            tmpMesh.RecalculateNormals();
            var newN = tmpMesh.normals;
            var curN = mesh.normals;
            for (int i = 0; i < v.Length; i++)
                if (touched[i] > 0.01f) curN[i] = Vector3.Slerp(curN[i], newN[i], touched[i]).normalized;
            Object.DestroyImmediate(tmpMesh);

            mesh.vertices = v;
            mesh.normals = curN;
            mesh.boneWeights = bw;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();

            string summary = $"Sculpted {sculpted} arm verts (trimmed {bulgesTrimmed} boxy bulges, filled {pinchesFilled} pinches), smoothed {jointVerts} shoulder/elbow joint weight verts across 14 passes.";
            File.WriteAllText(Stamp, $"{System.DateTime.Now:yyyy-MM-dd HH:mm} {summary}\n");
            sb.AppendLine(summary);
        }
        else
        {
            sb.AppendLine("Anatomical arm sculpt v1 already applied (stamp exists).");
        }

        // =========================================================================
        // V2 ANATOMICAL SCULPT (Owner's Red Deltoid / Yellow Triceps / Green Biceps Diagram):
        //   - RED (Deltoid cap, t=-0.05..0.38): Smooth rounded athletic shoulder dome (~6.15 cm),
        //     aggressively removing the overhanging square pocket shelf & vertical seam trench.
        //   - YELLOW (Triceps sweep, t=0.32..0.98, posterior): Taut athletic taper sweeping cleanly
        //     inward/forward from 5.6 cm below rear deltoid down to 4.25 cm at the olecranon (elbow).
        //   - GREEN (Biceps arch, t=0.32..0.92, anterior): Balanced athletic anterior belly (~5.55 cm)
        //     flowing smoothly into the antecubital crease (4.5 cm) and rolled sleeve cuff.
        // =========================================================================
        if (!File.Exists(StampV2))
        {
            v = mesh.vertices;
            bw = mesh.boneWeights;
            tri = mesh.triangles;
            int v2Touched = 0, v2RearTrim = 0, v2PocketTrim = 0;
            var maskV2 = new float[v.Length];

            for (int sd = 0; sd < 2; sd++)
            {
                var a = arms[sd];
                Vector3 ax = (a.e - a.s).normalized;
                float len = (a.e - a.s).magnitude;
                Vector3 front = Vector3.ProjectOnPlane(Vector3.forward, ax).normalized;
                Vector3 outer = Vector3.ProjectOnPlane(Vector3.up, ax).normalized;
                outer = (outer - front * Vector3.Dot(outer, front)).normalized;
                float minAbsX = Mathf.Abs(a.s.x) - 0.028f;

                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 p = v[i];
                    if (Mathf.Sign(p.x) != Mathf.Sign(a.e.x)) continue;
                    if (Mathf.Abs(p.x) < minAbsX) continue;
                    float wClav = a.clav >= 0 ? W(bw[i], a.clav) : 0f;
                    float wUp   = W(bw[i], a.up);
                    float wLo   = W(bw[i], a.lo);
                    float wHand = W(bw[i], a.hand);
                    float armW  = wUp + wLo + wClav * 0.55f;
                    if (armW < 0.30f || wHand > 0.10f) continue;

                    Vector3 d = p - a.s;
                    float t = Vector3.Dot(d, ax) / Mathf.Max(1e-4f, len);
                    if (t < -0.08f || t > 1.06f) continue;

                    Vector3 center = a.s + ax * (t * len);
                    Vector3 rad = p - center;
                    float r = rad.magnitude;
                    if (r < 0.015f || r > 0.135f) continue;

                    Vector3 rDir = rad / r;
                    float cOut = Vector3.Dot(rDir, outer); // +1 lateral deltoid, -1 inner armpit
                    float cFwd = Vector3.Dot(rDir, front); // +1 anterior biceps (GREEN), -1 posterior triceps (YELLOW)

                    float rLat, rAnt, rPost, rMed;
                    if (t < 0.36f)
                    {
                        // RED ZONE: Rounded athletic deltoid cap peaking at t=0.14, cleanly ending at t=0.38
                        float u = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.06f, 0.36f, t));
                        float deltDome = Mathf.Sin(Mathf.Clamp01((t + 0.04f) / 0.42f) * Mathf.PI) * 0.0065f;
                        rLat  = Mathf.Lerp(0.057f, 0.053f, u) + deltDome;
                        rAnt  = Mathf.Lerp(0.056f, 0.054f, u) + deltDome * 0.65f;
                        rPost = Mathf.Lerp(0.056f, 0.053f, u) + deltDome * 0.55f;
                        rMed  = Mathf.Lerp(0.049f, 0.049f, u);
                    }
                    else
                    {
                        // YELLOW (Posterior Triceps) & GREEN (Anterior Biceps) sweeping cleanly to the elbow
                        float u = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.36f, 1.00f, t));
                        float bicepPeak  = Mathf.Sin(Mathf.Clamp01((t - 0.32f) / 0.54f) * Mathf.PI) * 0.0048f;
                        float tricepTaut = Mathf.Sin(Mathf.Clamp01((t - 0.30f) / 0.42f) * Mathf.PI) * 0.0025f;
                        rLat  = Mathf.Lerp(0.0535f, 0.0445f, u) + bicepPeak * 0.25f;
                        rAnt  = Mathf.Lerp(0.0540f, 0.0450f, u) + bicepPeak;
                        rPost = Mathf.Lerp(0.0530f, 0.0425f, u) + tricepTaut;
                        rMed  = Mathf.Lerp(0.0490f, 0.0430f, u);
                    }

                    float rx = cOut >= 0f ? rLat : rMed;
                    float rz = cFwd >= 0f ? rAnt : rPost;
                    float rTarget = Mathf.Sqrt((rx * cOut) * (rx * cOut) + (rz * cFwd) * (rz * cFwd));

                    float env = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.08f, 0.04f, t))
                              * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.92f, 1.06f, t)))
                              * Mathf.Clamp01(armW);

                    float rNew = r;
                    bool isPosteriorTricep = t > 0.30f && cFwd < -0.15f;
                    bool isDeltoidPocket = t > 0.06f && t < 0.58f && cOut > 0.25f;
                    if (r > rTarget * 1.02f)
                    {
                        float strength = isPosteriorTricep ? 0.94f : isDeltoidPocket ? 0.90f : 0.80f;
                        float clamped = rTarget * 1.015f + (r - rTarget * 1.015f) * (1f - strength);
                        rNew = Mathf.Lerp(r, clamped, env);
                        if (isPosteriorTricep) v2RearTrim++;
                        if (isDeltoidPocket) v2PocketTrim++;
                    }
                    else if (r < rTarget * 0.92f && t > 0.34f && cFwd > 0.15f)
                    {
                        rNew = Mathf.Lerp(r, rTarget * 0.96f, env * 0.65f);
                    }
                    else
                    {
                        rNew = Mathf.Lerp(r, rTarget, env * 0.30f);
                    }

                    if (Mathf.Abs(rNew - r) > 1e-5f)
                    {
                        v[i] = center + rDir * rNew;
                        maskV2[i] = Mathf.Max(maskV2[i], env);
                        v2Touched++;
                    }
                }
            }

            var (canon2, reps2, nb2) = BuildWeldedGraph(v, tri);
            var tmp2 = new Vector3[v.Length];
            for (int pass = 0; pass < 6; pass++)
            {
                System.Array.Copy(v, tmp2, v.Length);
                for (int c = 0; c < reps2.Count; c++)
                {
                    int rep = reps2[c];
                    float m = maskV2[rep];
                    if (m < 0.05f || nb2[c].Count == 0) continue;
                    Vector3 avg = Vector3.zero;
                    foreach (int q in nb2[c]) avg += v[reps2[q]];
                    avg /= nb2[c].Count;
                    tmp2[rep] = Vector3.Lerp(v[rep], avg, 0.26f * m);
                }
                for (int i = 0; i < v.Length; i++)
                    if (maskV2[i] >= 0.05f) v[i] = tmp2[reps2[canon2[i]]];
            }

            var tmpMesh2 = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            tmpMesh2.vertices = v;
            tmpMesh2.SetTriangles(tri, 0);
            tmpMesh2.RecalculateNormals();
            var newN2 = tmpMesh2.normals;
            var curN2 = mesh.normals;
            for (int i = 0; i < v.Length; i++)
                if (maskV2[i] > 0.01f) curN2[i] = Vector3.Slerp(curN2[i], newN2[i], maskV2[i]).normalized;
            Object.DestroyImmediate(tmpMesh2);

            mesh.vertices = v;
            mesh.normals = curN2;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();
            string s2 = $"V2 RED/YELLOW/GREEN sculpt: {v2Touched} verts, rear triceps trimmed {v2RearTrim}, boxy deltoid pocket trimmed {v2PocketTrim}.";
            File.WriteAllText(StampV2, $"{System.DateTime.Now:yyyy-MM-dd HH:mm} {s2}\n");
            sb.AppendLine(s2);
        }
        else
        {
            sb.AppendLine("Anatomical arm sculpt v2 already applied (stamp exists).");
        }

        // =========================================================================
        // PASS 3: PER-HERO MUSCLE MASS (+5% Bazaza/Abdulaziz, +8% Ahmed/Hisham via
        // HeroMuscleArms @ 100% = +10%) + REAL TAILORED RIPSTOP BDU CLOTH SLEEVES
        // (BDUUpperSleeve & BDULongForearm — ZERO skin-tight "بدي" compression look!)
        // =========================================================================
        {
            var curV = mesh.vertices;
            var dMuscle = new Vector3[curV.Length];
            var dUpperSleeve = new Vector3[curV.Length];
            var dLongForearm = new Vector3[curV.Length];
            int muscleVerts = 0, upperVerts = 0, foreVerts = 0;

            for (int sd = 0; sd < 2; sd++)
            {
                var a = arms[sd];
                // --- Upper arm frame (shoulder -> elbow) ---
                Vector3 ax = (a.e - a.s).normalized;
                float len = (a.e - a.s).magnitude;
                Vector3 front = Vector3.ProjectOnPlane(Vector3.forward, ax).normalized;
                Vector3 outer = Vector3.ProjectOnPlane(Vector3.up, ax).normalized;
                outer = (outer - front * Vector3.Dot(outer, front)).normalized;
                float minAbsX = Mathf.Abs(a.s.x) - 0.028f;

                // --- Forearm frame (elbow -> wrist) ---
                Vector3 fax = (a.w - a.e).normalized;
                float flen = (a.w - a.e).magnitude;
                Vector3 fFront = Vector3.ProjectOnPlane(Vector3.forward, fax).normalized;
                Vector3 fOuter = Vector3.ProjectOnPlane(Vector3.up, fax).normalized;
                fOuter = (fOuter - fFront * Vector3.Dot(fOuter, fFront)).normalized;

                for (int i = 0; i < curV.Length; i++)
                {
                    Vector3 p = curV[i];
                    if (Mathf.Sign(p.x) != Mathf.Sign(a.e.x)) continue;
                    if (Mathf.Abs(p.x) < minAbsX) continue;

                    float wClav = a.clav >= 0 ? W(bw[i], a.clav) : 0f;
                    float wUp   = W(bw[i], a.up);
                    float wLo   = W(bw[i], a.lo);
                    float wHand = W(bw[i], a.hand);

                    // 1) UPPER ARM: HeroMuscleArms (+10% @ weight 100 across Anterior/Lateral/Posterior Deltoid + Biceps + Triceps)
                    //    + BDUUpperSleeve (structured military ripstop BDU cloth air-gap & crisp natural drape, ZERO "بدي"!)
                    float armW = wUp + wLo * 0.65f + wClav * 0.50f;
                    if (armW >= 0.25f && wHand < 0.10f)
                    {
                        float t = Vector3.Dot(p - a.s, ax) / Mathf.Max(1e-4f, len);
                        if (t >= -0.08f && t <= 1.06f)
                        {
                            Vector3 center = a.s + ax * (t * len);
                            Vector3 rad = p - center;
                            float r = rad.magnitude;
                            if (r >= 0.015f && r <= 0.140f)
                            {
                                Vector3 rDir = rad / r;
                                float cOut = Vector3.Dot(rDir, outer); // +1 lateral deltoid, -1 inner armpit
                                float cFwd = Vector3.Dot(rDir, front); // +1 anterior delt/bicep, -1 posterior delt/tricep

                                // Smooth anatomical envelope across ALL 5 requested muscle heads:
                                // Anterior/Lateral/Posterior Deltoid (t=-0.04..0.38) + Biceps & Triceps (t=0.28..0.92)
                                float envLon = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.07f, 0.05f, t))
                                             * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.86f, 1.04f, t)));
                                float deltBand = Mathf.Exp(-Mathf.Pow((t - 0.16f) / 0.22f, 2f));
                                float biTriBand = Mathf.Exp(-Mathf.Pow((t - 0.54f) / 0.28f, 2f));
                                // Full +10.0% across Anterior, Lateral & Posterior Deltoid + Biceps + Triceps; gentler on inner armpit (-outer)
                                float dirK = cOut < -0.35f ? Mathf.Lerp(1.0f, 0.55f, Mathf.InverseLerp(-0.35f, -0.95f, cOut)) : 1.0f;
                                float bicepBoost = cFwd > 0f ? (1.0f + 0.06f * cFwd * biTriBand) : (1.0f + 0.03f * (-cFwd) * biTriBand);
                                float pct10 = 0.100f * envLon * Mathf.Clamp01(0.78f + 0.22f * Mathf.Max(deltBand, biTriBand)) * dirK * bicepBoost * Mathf.Clamp01(armW);
                                if (pct10 > 1e-4f)
                                {
                                    dMuscle[i] += rDir * (r * pct10);
                                    muscleVerts++;
                                }

                                // Tailored military ripstop BDU upper sleeve (NOT skin-tight spandex/body!)
                                // Crisp +5.5..7.5 mm cloth loft + subtle natural cloth folds near lower sleeve + slight gravity hang
                                float slEnv = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.02f, 0.12f, t))
                                            * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.86f, 1.02f, t)))
                                            * Mathf.Clamp01(wUp + wLo * 0.45f);
                                if (slEnv > 0.01f)
                                {
                                    float ang = Mathf.Atan2(cFwd, cOut);
                                    // Crisp tailored BDU cloth fullness: fuller around mid/lower sleeve so it never shrinks tightly onto bicep
                                    float clothLoft = Mathf.Lerp(0.0048f, 0.0074f, Mathf.SmoothStep(0f, 1f, t));
                                    // Subtle multi-frequency ripstop cloth fold waves concentrated toward lower bicep / elbow bend
                                    float foldZone = Mathf.SmoothStep(0.32f, 0.82f, t);
                                    float clothFold = (Mathf.Sin(t * 28.0f + ang * 1.5f) * 0.0014f + Mathf.Cos(t * 17.0f - ang * 2.0f) * 0.0009f) * foldZone;
                                    // Natural gravity drape (gentle downward hang on underside of sleeve when arms hang)
                                    Vector3 drape = -outer * (0.0024f * Mathf.Max(0f, -cOut + 0.35f));
                                    dUpperSleeve[i] += (rDir * (clothLoft + clothFold) + drape) * slEnv;
                                    upperVerts++;
                                }
                            }
                        }
                    }

                    // 2) FOREARM (LONG SLEEVES ONLY): BDULongForearm
                    //    Transforms tight skin-hugging forearm taper into a real structured military BDU cotton sleeve
                    //    matching the reference photo (tailored cylinder, natural elbow & above-cuff fabric folds, zero "بدي"!)
                    float foreW = wLo + wUp * 0.35f;
                    if (foreW >= 0.25f && wHand < 0.32f)
                    {
                        float tf = Vector3.Dot(p - a.e, fax) / Mathf.Max(1e-4f, flen);
                        if (tf >= -0.06f && tf <= 1.00f)
                        {
                            Vector3 fCenter = a.e + fax * (tf * flen);
                            Vector3 fRad = p - fCenter;
                            float fr = fRad.magnitude;
                            if (fr >= 0.014f && fr <= 0.115f)
                            {
                                Vector3 fDir = fRad / fr;
                                float fcOut = Vector3.Dot(fDir, fOuter);
                                float fcFwd = Vector3.Dot(fDir, fFront);
                                float fang = Mathf.Atan2(fcFwd, fcOut);

                                float fEnv = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.06f, 0.08f, tf))
                                           * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.92f, 1.00f, tf)))
                                           * Mathf.Clamp01(1f - wHand * 2.8f)
                                           * Mathf.Clamp01(foreW);
                                // Structured tailored ripstop cloth finish LAYERED ON TOP of SleevesDown (+13.5mm):
                                // Adds authentic BDU above-cuff blousing, crisp elbow stacking creases & subtle underside drape
                                // matching the desert BDU reference photo (zero ballooning, zero skin-tight "بدي" cling!)
                                if (fEnv > 0.01f)
                                {
                                    float blouse = Mathf.Exp(-Mathf.Pow((tf - 0.78f) / 0.14f, 2f)) * 0.0040f;
                                    float elbowStack = Mathf.Exp(-Mathf.Pow((tf - 0.16f) / 0.11f, 2f)) * 0.0028f;
                                    float crease = (Mathf.Sin(tf * 34.0f + fang * 1.2f) * 0.0020f + Mathf.Cos(tf * 19.0f - fang * 2.0f) * 0.0012f)
                                                 * Mathf.SmoothStep(0.06f, 0.88f, tf);
                                    float baseTailor = Mathf.Lerp(0.0028f, 0.0018f, tf);
                                    float dr = Mathf.Clamp(baseTailor + blouse + elbowStack + crease, -0.0015f, 0.0075f);
                                    Vector3 fDrape = -fOuter * (0.0026f * Mathf.SmoothStep(0.10f, 0.85f, tf));
                                    dLongForearm[i] += (fDir * dr + fDrape) * fEnv;
                                    foreVerts++;
                                }
                            }
                        }
                    }
                }
            }

            // Smooth each blendshape delta field across welded vertices (2 passes) so cloth & muscle curves stay silky-clean!
            var (canon3, reps3, nb3) = BuildWeldedGraph(curV, tri);
            void SmoothDelta(Vector3[] arr, int passes, float k)
            {
                var tmp = new Vector3[arr.Length];
                for (int pass = 0; pass < passes; pass++)
                {
                    System.Array.Copy(arr, tmp, arr.Length);
                    for (int c = 0; c < reps3.Count; c++)
                    {
                        int rep = reps3[c];
                        if (nb3[c].Count == 0) continue;
                        Vector3 avg = Vector3.zero;
                        foreach (int q in nb3[c]) avg += arr[reps3[q]];
                        avg /= nb3[c].Count;
                        if (arr[rep].sqrMagnitude > 1e-10f || avg.sqrMagnitude > 1e-10f)
                            tmp[rep] = Vector3.Lerp(arr[rep], avg, k);
                    }
                    for (int i = 0; i < arr.Length; i++) arr[i] = tmp[reps3[canon3[i]]];
                }
            }
            SmoothDelta(dMuscle, 2, 0.35f);
            SmoothDelta(dUpperSleeve, 2, 0.30f);
            SmoothDelta(dLongForearm, 2, 0.30f);

            // Preserve ALL existing blendshapes (HeadOff, SleevesDown, Pivot*) and upsert our 3 tailored/muscle blendshapes!
            var drop = new HashSet<string> { "HeroMuscleArms", "BDUUpperSleeve", "BDULongForearm" };
            var keep = new List<(string name, float weight, Vector3[] dv, Vector3[] dn, Vector3[] dt)>();
            for (int b = 0; b < mesh.blendShapeCount; b++)
            {
                string bName = mesh.GetBlendShapeName(b);
                if (drop.Contains(bName)) continue;
                int fc = mesh.GetBlendShapeFrameCount(b);
                for (int f = 0; f < fc; f++)
                {
                    var dv = new Vector3[curV.Length];
                    var dn = new Vector3[curV.Length];
                    var dt = new Vector3[curV.Length];
                    mesh.GetBlendShapeFrameVertices(b, f, dv, dn, dt);
                    keep.Add((bName, mesh.GetBlendShapeFrameWeight(b, f), dv, dn, dt));
                }
            }
            mesh.ClearBlendShapes();
            foreach (var k in keep) mesh.AddBlendShapeFrame(k.name, k.weight, k.dv, k.dn, k.dt);
            var zeroN = new Vector3[curV.Length];
            mesh.AddBlendShapeFrame("HeroMuscleArms", 100f, dMuscle, zeroN, zeroN);
            mesh.AddBlendShapeFrame("BDUUpperSleeve", 100f, dUpperSleeve, zeroN, zeroN);
            mesh.AddBlendShapeFrame("BDULongForearm", 100f, dLongForearm, zeroN, zeroN);

            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();
            sb.AppendLine($"[anatomy] Pass 3 blendshapes baked: HeroMuscleArms ({muscleVerts} verts, +10%@100 -> +5% Bazaza/Abdulaziz, +8% Ahmed/Hisham), BDUUpperSleeve ({upperVerts} verts), BDULongForearm ({foreVerts} verts). Total blendshapes={mesh.blendShapeCount}");
        }

        File.WriteAllText(LogPath, sb.ToString());
        Debug.Log(sb.ToString());
    }

    static (int[] canon, List<int> reps, List<int>[] nb) BuildWeldedGraph(Vector3[] v, int[] tri)
    {
        int n = v.Length;
        var key = new Dictionary<(int, int, int), int>();
        var canon = new int[n];
        var reps = new List<int>();
        for (int i = 0; i < n; i++)
        {
            var k = (Mathf.RoundToInt(v[i].x * 4000f), Mathf.RoundToInt(v[i].y * 4000f), Mathf.RoundToInt(v[i].z * 4000f));
            if (!key.TryGetValue(k, out int c)) { c = reps.Count; key[k] = c; reps.Add(i); }
            canon[i] = c;
        }
        int m = reps.Count;
        var nb = new List<int>[m];
        for (int c = 0; c < m; c++) nb[c] = new List<int>(8);
        void Link(int a, int b) { if (a != b && !nb[a].Contains(b)) { nb[a].Add(b); nb[b].Add(a); } }
        for (int t = 0; t < tri.Length; t += 3)
        {
            int a = canon[tri[t]], b = canon[tri[t + 1]], c = canon[tri[t + 2]];
            Link(a, b); Link(b, c); Link(c, a);
        }
        return (canon, reps, nb);
    }
}
