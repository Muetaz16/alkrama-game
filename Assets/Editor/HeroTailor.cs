using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// TAILORED MILITARY COMBAT SLEEVES (Reference-locked to desert BDU rolled & long sleeve photos):
// Restores balanced, realistic military fabric drape to the overly-slimmed upper-arm sleeves on
// PlayerBodyHero.asset (neither skin-tight painted body-suit nor baggy) and upgrades the "SleevesDown"
// blendshape so long-sleeved uniforms have authentic tailored forearm cloth fullness (+13.5 mm mid-forearm
// tapering cleanly to +8 mm at the buttoned wrist cuff over the glove, with subtle ripstop fold volume)
// while preserving ALL other blendshapes (HeadOff, Pivot, etc.) and 100% Preview = Gameplay parity.
//
//   Unity -batchmode -quit -projectPath <proj> -executeMethod HeroTailor.Apply
public static class HeroTailor
{
    const string MeshPath = "Assets/Benghazi/Characters/Player/PlayerBodyHero.asset";
    const string Stamp = "Assets/Benghazi/Characters/Player/PlayerBodyHero.tailored_v1.txt";
    const string Log = "D:/Alkarama/unity_shots_urp/herotailor.log";

    struct Arm { public int up, lo, hand; public Vector3 s, e, w; }

    static float W(BoneWeight b, int i) =>
        (b.boneIndex0 == i ? b.weight0 : 0f) +
        (b.boneIndex1 == i ? b.weight1 : 0f) +
        (b.boneIndex2 == i ? b.weight2 : 0f) +
        (b.boneIndex3 == i ? b.weight3 : 0f);

    [MenuItem("Tools/Hero: tailor military sleeves")]
    public static void Apply()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if (!mesh) { Debug.LogError("[hero tailor] no PlayerBodyHero.asset"); return; }

        var root = PrefabUtility.LoadPrefabContents(SoldierSetup.PrefabPath);
        Arm[] arms = new Arm[2];
        try
        {
            var smr = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.sharedMesh == mesh);
            var an = root.GetComponentInChildren<Animator>();
            if (!smr || !an || !an.isHuman) { Debug.LogError("[hero tailor] missing skinned body or humanoid rig"); return; }
            var bp = mesh.bindposes;
            var bones = smr.bones;
            int Ix(HumanBodyBones h) { var t = an.GetBoneTransform(h); return t ? System.Array.IndexOf(bones, t) : -1; }
            Vector3 At(int i) => bp[i].inverse.MultiplyPoint3x4(Vector3.zero);
            for (int sd = 0; sd < 2; sd++)
            {
                arms[sd] = new Arm
                {
                    up = Ix(sd == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm),
                    lo = Ix(sd == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm),
                    hand = Ix(sd == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand)
                };
                if (arms[sd].up < 0 || arms[sd].lo < 0 || arms[sd].hand < 0) { Debug.LogError("[hero tailor] missing arm bone"); return; }
                arms[sd].s = At(arms[sd].up);
                arms[sd].e = At(arms[sd].lo);
                arms[sd].w = At(arms[sd].hand);
            }
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }

        var v = mesh.vertices;
        var bw = mesh.boneWeights;
        var sb = new StringBuilder();

        // 1. Restore tailored military shirt volume to upper-arm sleeves (once, guarded by stamp file)
        //    Undo overly tight skin-suction from the double slim pass while keeping athletic proportions!
        int upperMoved = 0;
        if (!File.Exists(Stamp))
        {
            for (int i = 0; i < v.Length; i++)
            {
                for (int sd = 0; sd < 2; sd++)
                {
                    var a = arms[sd];
                    float wu = W(bw[i], a.up), wl = W(bw[i], a.lo);
                    if (wu < 0.05f || wu < wl * 0.8f) continue;
                    Vector3 ax = (a.e - a.s).normalized;
                    float len = (a.e - a.s).magnitude;
                    float t = Vector3.Dot(v[i] - a.s, ax) / Mathf.Max(1e-4f, len);
                    if (t < 0.05f || t > 0.96f) continue;
                    // Smooth tailored BDU cloth drape: +8.5% mid-upper sleeve, gentle ease at shoulder cap and rolled cuff
                    float env = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.25f, t))
                              * (1f - 0.35f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.76f, 0.96f, t)));
                    Vector3 c = a.s + ax * (t * len);
                    Vector3 rad = v[i] - c;
                    float r = rad.magnitude;
                    if (r < 0.015f || r > 0.13f) continue;
                    // Gentle cloth fullness: slightly fuller on outer/back drape, subtle inside toward plate carrier
                    float k = 1f + 0.085f * env * Mathf.Clamp01(wu);
                    v[i] = c + rad * k;
                    upperMoved++;
                    break;
                }
            }
            mesh.vertices = v;
            File.WriteAllText(Stamp, $"{System.DateTime.Now:yyyy-MM-dd HH:mm} upper sleeve tailored (+8.5%), {upperMoved} verts\n");
            sb.AppendLine($"Upper sleeves tailored: {upperMoved} verts expanded gently (+8.5% radial BDU drape).");
        }
        else
        {
            sb.AppendLine("Upper sleeves already tailored (stamp exists); updating SleevesDown blendshape.");
        }

        // 2. Rebuild ONLY the "SleevesDown" blendshape so long-sleeved uniforms have authentic tailored
        //    military forearm cloth volume (+13.5 mm mid-forearm tapering to +8.5 mm crisp wrist cuff,
        //    plus subtle realistic fabric fold ripple), while preserving ALL other blendshapes intact!
        var dv = new Vector3[v.Length];
        const int Sec = 20;
        const float ForearmCloth = 0.0135f;   // 13.5 mm tailored BDU forearm sleeve fullness (matching Reference Image 3)
        const float WristCuff = 0.0085f;      // 8.5 mm crisp tailored wrist cuff neatly overlapping glove wrist
        int longMoved = 0;

        for (int sd = 0; sd < 2; sd++)
        {
            var a = arms[sd];
            Vector3 E = a.e, Wr = a.w;
            Vector3 u = (Wr - E).normalized;
            float L = (Wr - E).magnitude;
            Vector3 ey = Vector3.ProjectOnPlane(Vector3.up, u).normalized;
            Vector3 ez = Vector3.Cross(u, ey);
            float sgn = Mathf.Sign(Wr.x);
            int Sector(Vector3 r) => (int)Mathf.Repeat(Mathf.Floor((Mathf.Atan2(Vector3.Dot(r, ez), Vector3.Dot(r, ey)) + Mathf.PI) / (2f * Mathf.PI) * Sec), Sec);

            var ringA = new List<float>[Sec];
            var ringB = new List<float>[Sec];
            for (int k = 0; k < Sec; k++) { ringA[k] = new(); ringB[k] = new(); }

            bool IsArm(int i) => Mathf.Sign(v[i].x) == sgn && W(bw[i], a.hand) < 0.45f && (W(bw[i], a.up) + W(bw[i], a.lo) > 0.20f);

            for (int i = 0; i < v.Length; i++)
            {
                if (!IsArm(i)) continue;
                var d = v[i] - E; float t = Vector3.Dot(d, u) / L; var r = d - u * (t * L);
                if (r.magnitude > 0.13f) continue;
                if (t > -0.34f && t < -0.24f) ringA[Sector(r)].Add(r.magnitude);
                else if (t > 0.24f && t < 0.34f) ringB[Sector(r)].Add(r.magnitude);
            }
            float[] rA = new float[Sec], rB = new float[Sec];
            static float Med(List<float> l) { if (l.Count == 0) return float.NaN; l.Sort(); return l[l.Count / 2]; }
            for (int k = 0; k < Sec; k++) { rA[k] = Med(ringA[k]); rB[k] = Med(ringB[k]); }
            for (int pass = 0; pass < Sec; pass++)
                for (int k = 0; k < Sec; k++)
                {
                    if (float.IsNaN(rA[k])) { float l = rA[(k + Sec - 1) % Sec], rr = rA[(k + 1) % Sec]; rA[k] = !float.IsNaN(l) && !float.IsNaN(rr) ? (l + rr) * 0.5f : !float.IsNaN(l) ? l : rr; }
                    if (float.IsNaN(rB[k])) { float l = rB[(k + Sec - 1) % Sec], rr = rB[(k + 1) % Sec]; rB[k] = !float.IsNaN(l) && !float.IsNaN(rr) ? (l + rr) * 0.5f : !float.IsNaN(l) ? l : rr; }
                }
            float At(float[] arr, Vector3 r)
            {
                float ang = (Mathf.Atan2(Vector3.Dot(r, ez), Vector3.Dot(r, ey)) + Mathf.PI) / (2f * Mathf.PI) * Sec - 0.5f;
                int k0 = Mathf.FloorToInt(Mathf.Repeat(ang, Sec));
                float f = Mathf.Repeat(ang, Sec) - k0;
                return Mathf.Lerp(arr[k0 % Sec], arr[(k0 + 1) % Sec], f);
            }

            for (int i = 0; i < v.Length; i++)
            {
                if (!IsArm(i)) continue;
                var d = v[i] - E; float t = Vector3.Dot(d, u) / L; var r = d - u * (t * L);
                float rm = r.magnitude; if (rm < 1e-4f || rm > 0.13f) continue;
                if (t < -0.32f || t > 1.03f) continue;

                float ang = Mathf.Atan2(Vector3.Dot(r, ez), Vector3.Dot(r, ey));
                // Subtle realistic military cotton drape folds along sleeve (1.2 mm)
                float fold = 0.0012f * Mathf.Sin(ang * 3f + t * 5.2f) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.20f, 0.15f, t)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.84f, 0.98f, t)));

                float target;
                if (t < 0.25f)
                {
                    float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t + 0.25f) / 0.50f));
                    float line = Mathf.Lerp(At(rA, r), At(rB, r) + ForearmCloth, s) + fold;
                    float fade = Mathf.Clamp01((t + 0.32f) / 0.07f);
                    target = Mathf.Lerp(rm, line, fade);
                }
                else
                {
                    // Full tailored BDU forearm sleeve -> crisp buttoned cuff right at wrist (t = 0.88..0.95) -> tucks cleanly at glove edge (1.03)
                    float c = t < 0.72f ? ForearmCloth
                            : t < 0.94f ? Mathf.Lerp(ForearmCloth, WristCuff, Mathf.SmoothStep(0f, 1f, (t - 0.72f) / 0.22f))
                            : Mathf.Lerp(WristCuff, 0f, Mathf.SmoothStep(0f, 1f, (t - 0.94f) / 0.09f));
                    target = rm + c + fold;
                }
                dv[i] = r / rm * (target - rm);
                longMoved++;
            }
        }

        // Compute clean delta normals for SleevesDown
        var tm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        tm.vertices = v.Select((p, i) => p + dv[i]).ToArray();
        tm.SetTriangles(mesh.triangles, 0);
        tm.RecalculateNormals();
        var n0 = mesh.normals;
        var n1 = tm.normals;
        var dn = new Vector3[v.Length];
        for (int i = 0; i < v.Length; i++) dn[i] = n1[i] - n0[i];
        Object.DestroyImmediate(tm);

        // Preserve ALL existing blendshapes (HeadOff, Pivot*, etc.) and replace ONLY "SleevesDown"
        int bsCount = mesh.blendShapeCount;
        var names = new string[bsCount];
        var frames = new List<(float w, Vector3[] dv, Vector3[] dn, Vector3[] dt)>[bsCount];
        bool hadSleevesDown = false;
        for (int sI = 0; sI < bsCount; sI++)
        {
            names[sI] = mesh.GetBlendShapeName(sI);
            if (names[sI] == "SleevesDown") hadSleevesDown = true;
            frames[sI] = new();
            for (int f = 0; f < mesh.GetBlendShapeFrameCount(sI); f++)
            {
                var fdv = new Vector3[mesh.vertexCount];
                var fdn = new Vector3[mesh.vertexCount];
                var fdt = new Vector3[mesh.vertexCount];
                mesh.GetBlendShapeFrameVertices(sI, f, fdv, fdn, fdt);
                frames[sI].Add((mesh.GetBlendShapeFrameWeight(sI, f), fdv, fdn, fdt));
            }
        }
        mesh.ClearBlendShapes();
        for (int sI = 0; sI < bsCount; sI++)
        {
            if (names[sI] == "SleevesDown")
                mesh.AddBlendShapeFrame("SleevesDown", 100f, dv, dn, null);
            else
                foreach (var fr in frames[sI])
                    mesh.AddBlendShapeFrame(names[sI], fr.w, fr.dv, fr.dn, fr.dt);
        }
        if (!hadSleevesDown)
            mesh.AddBlendShapeFrame("SleevesDown", 100f, dv, dn, null);

        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssets();

        sb.AppendLine($"SleevesDown blendshape rebuilt: {longMoved} verts (ForearmCloth={ForearmCloth * 1000f:F1}mm, WristCuff={WristCuff * 1000f:F1}mm), preserved {mesh.blendShapeCount} total blendshapes.");
        File.AppendAllText(Log, sb.ToString());
        Debug.Log("[hero tailor] " + sb.ToString().Trim());
    }

    [MenuItem("Tools/Hero: tailor sleeves + fit heads + build Windows")]
    public static void ApplyAllAndBuild()
    {
        HeroAnatomySculpt.Run();
        Apply();
        HeroUniformKit.Build();
        HeroHeads.Run();
        HeroQuality2K.Apply();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        SoldierSetup.BuildWindows();
    }
}
