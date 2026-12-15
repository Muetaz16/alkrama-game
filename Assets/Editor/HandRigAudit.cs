// Read-only audit of the hero's finger bones (Soldier.fbx, the rig the first-person arms are copied from, so both views
// share it): for every finger bone which local axis runs down the bone and which one (and which sign) bends it toward the
// palm, how far the real hinge lies from that axis (the bone's roll), the Avatar's finger muscle limits, and what the
// game's own curl rules (ViewModel.Curl, PlayerBodyPose.FistL) do to it at full curl: each joint's bend, its sideways
// lean and its turn about its own length, and the nearest the thumb comes to the index finger.
// Run: Unity -batchmode -quit -projectPath ... -executeMethod HandRigAudit.Run   (writes D:/Alkarama/handrig_audit.log; saves nothing)
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class HandRigAudit
{
    const string ModelPath = "Assets/Benghazi/Characters/Soldier/Soldier.fbx";
    static readonly string[] Names = { "Index", "Middle", "Ring", "Little", "Thumb" };
    static readonly float[] BendVM = { 62f, 78f, 55f };      // ViewModel.Bend
    static readonly float[] BendTP = { 55f, 70f, 45f };      // PlayerBodyPose.FistL

    static HumanBodyBones Bone(bool left, int f, int j)
    {
        string s = (left ? "Left" : "Right") + Names[f] + (j == 0 ? "Proximal" : j == 1 ? "Intermediate" : "Distal");
        return (HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), s);
    }

    static string AxisName(Vector3 v, out float offDeg)
    {
        int k = 0; float best = 0; for (int i = 0; i < 3; i++) if (Mathf.Abs(v[i]) > Mathf.Abs(best)) { best = v[i]; k = i; }
        var e = Vector3.zero; e[k] = Mathf.Sign(best); offDeg = Vector3.Angle(v, e);
        return (best >= 0 ? "+" : "-") + "XYZ"[k];
    }

    class Hand
    {
        public bool left; public Transform hand; public Transform[][] f = new Transform[5][];
        public Vector3 aF, across, palm;
        public Vector3 Tip(int i)
        {
            var d = f[i][2]; if (!d) return f[i][1] ? f[i][1].position : f[i][0].position;
            if (d.childCount > 0) return d.GetChild(0).position;
            return d.position + (d.position - f[i][1].position) * 0.9f;
        }
        public Vector3 Pt(int i, int j) => j < 3 ? f[i][j].position : Tip(i);
        public void Frame()
        {
            aF = (f[1][0].position - hand.position).normalized;
            across = (f[0][0].position - f[3][0].position).normalized;          // little -> index
            palm = Vector3.Cross(aF, across).normalized * (left ? -1 : 1);      // back of the hand -> palm (ViewModel.Curl's convention)
        }
        // where a bone should bend toward: the palm for the four fingers; for the thumb, the palm below the ring knuckle (opposition)
        public Vector3 FlexAxis(int i, int j)
        {
            var d = (Pt(i, j + 1) - Pt(i, j)).normalized;
            var to = i < 4 ? palm : Vector3.ProjectOnPlane(Vector3.Lerp(hand.position, f[2][0].position, 0.75f) + palm * 0.02f - Pt(i, j), d);
            return Vector3.Cross(d, to.normalized).normalized;      // turning the bone about this by + moves its tip toward 'to'
        }
    }

    static Hand Get(Animator an, bool left)
    {
        var h = new Hand { left = left, hand = an.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand) };
        for (int i = 0; i < 5; i++) { h.f[i] = new Transform[3]; for (int j = 0; j < 3; j++) h.f[i][j] = an.GetBoneTransform(Bone(left, i, j)); }
        h.Frame(); return h;
    }

    // closest distance between segments p0-p1 and q0-q1
    static float SegDist(Vector3 p0, Vector3 p1, Vector3 q0, Vector3 q1)
    {
        Vector3 d1 = p1 - p0, d2 = q1 - q0, r = p0 - q0; float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        float s, t; float c = Vector3.Dot(d1, r), b = Vector3.Dot(d1, d2), den = a * e - b * b;
        s = den > 1e-9f ? Mathf.Clamp01((b * f - c * e) / den) : 0f; t = (b * s + f) / e;
        if (t < 0) { t = 0; s = Mathf.Clamp01(-c / a); } else if (t > 1) { t = 1; s = Mathf.Clamp01((b - c) / a); }
        return Vector3.Distance(p0 + d1 * s, q0 + d2 * t);
    }

    // the state of every joint against the rest pose: bend toward the palm, sideways lean, turn about the bone's own length
    static void Measure(StringBuilder sb, Hand h, Quaternion[][] restLocal, Vector3[][] restFlexLocal, Vector3[][] restHinge)
    {
        for (int i = 0; i < 5; i++)
        {
            sb.Append($"    {Names[i],-6}");
            for (int j = 0; j < 3; j++)
            {
                var b = h.f[i][j]; if (!b) { sb.Append(" -"); continue; }
                var parentDir = j == 0 ? (i < 4 ? h.aF : (h.f[i][0].position - h.hand.position).normalized) : (h.Pt(i, j) - h.Pt(i, j - 1)).normalized;
                var d = (h.Pt(i, j + 1) - h.Pt(i, j)).normalized;
                var hinge = restHinge[i][j];      // (a finger's hinge is fixed in the hand: the hand does not move here)
                // bend: the angle from the parent's line to this bone's, signed + toward the palm (in the plane square to the hinge)
                var pp = Vector3.ProjectOnPlane(parentDir, hinge); var dp = Vector3.ProjectOnPlane(d, hinge);
                float bend = Vector3.SignedAngle(pp, dp, hinge);
                // lean: how far the bone leaves its bending plane (sideways, splay)
                float lean = 90f - Vector3.Angle(d, hinge);
                // twist: the bone's own hinge axis (as it was at rest, carried with it) against the true hinge, about the bone
                var own = b.TransformDirection(restFlexLocal[i][j]);
                float twist = Vector3.SignedAngle(Vector3.ProjectOnPlane(own, d), Vector3.ProjectOnPlane(hinge, d), d);
                sb.Append($" | {(j == 0 ? "MCP" : j == 1 ? "PIP" : "DIP")} bend {bend,6:F0} lean {90f - Vector3.Angle(d, hinge) - 0f,5:F0} twist {twist,5:F0}");
            }
            sb.AppendLine();
        }
        // the thumb against the index finger: the nearest two segments come (radii 12 + 9.5 mm: the slimmed fingers)
        float near = 1e9f; string where = "";
        for (int a = 0; a < 3; a++) for (int c = 0; c < 3; c++)
        {
            float dd = SegDist(h.Pt(4, a), h.Pt(4, a + 1), h.Pt(0, c), h.Pt(0, c + 1));
            if (dd < near) { near = dd; where = $"thumb bone {a} / index bone {c}"; }
        }
        float side = Vector3.Dot(h.Tip(4) - h.f[0][0].position, -h.palm) * 1000f;      // + = the thumb tip on the back-of-hand side of the index knuckle
        float overIdx = Vector3.Dot(h.Tip(4) - h.f[0][0].position, -h.across) * 1000f;   // + = the thumb tip past the index knuckle toward the little finger
        sb.AppendLine($"    thumb to index: {near * 1000f:F1} mm between their centre lines at {where} ({(near < 0.0215f ? "THROUGH EACH OTHER" : "clear")}, 21.5 mm = touching); thumb tip {overIdx:F0} mm across the index knuckle toward the little finger, {side:F0} mm on its back side");
    }

    public static void Run()
    {
        var sb = new StringBuilder();
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var mi = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
        sb.AppendLine($"hand rig audit: {ModelPath} (animation type {mi.animationType}, avatar {mi.avatarSetup})");
        sb.AppendLine("Avatar finger limits (HumanDescription; default = Unity's muscle ranges):");
        foreach (var hb in mi.humanDescription.human)
            if (hb.humanName.Contains("Thumb") || hb.humanName.Contains("Index") || hb.humanName.Contains("Middle") || hb.humanName.Contains("Ring") || hb.humanName.Contains("Little"))
                sb.AppendLine($"  {hb.humanName,-26} <- {hb.boneName,-24} {(hb.limit.useDefaultValues ? "default" : $"min {hb.limit.min} max {hb.limit.max} centre {hb.limit.center}")}");
        sb.AppendLine("Unity's default finger muscle ranges (deg):");
        for (int m = 0; m < HumanTrait.MuscleCount; m++)
        {
            string n = HumanTrait.MuscleName[m];
            if (n.StartsWith("Right") && (n.Contains("Thumb") || n.Contains("Index") || n.Contains("Little"))) sb.AppendLine($"  {n,-32} {HumanTrait.GetMuscleDefaultMin(m),6:F0} .. {HumanTrait.GetMuscleDefaultMax(m),5:F0}");
        }

        var go = (GameObject)Object.Instantiate(src); go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.identity;
        var an = go.GetComponent<Animator>();
        foreach (bool left in new[] { false, true })
        {
            var h = Get(an, left);
            sb.AppendLine($"== {(left ? "LEFT" : "RIGHT")} hand ({h.hand.name}) at rest; fingers point {h.aF:F2}, knuckle row (little->index) {h.across:F2}, palm faces {h.palm:F2}");
            var restLocal = new Quaternion[5][]; var restFlexLocal = new Vector3[5][]; var restHinge = new Vector3[5][];
            for (int i = 0; i < 5; i++)
            {
                restLocal[i] = new Quaternion[3]; restFlexLocal[i] = new Vector3[3]; restHinge[i] = new Vector3[3];
                for (int j = 0; j < 3; j++)
                {
                    var b = h.f[i][j]; if (!b) { sb.AppendLine($"  {Names[i]} {j}: MISSING"); continue; }
                    restLocal[i][j] = b.localRotation;
                    var d = h.Pt(i, j + 1) - h.Pt(i, j);
                    var ld = b.InverseTransformDirection(d).normalized; var lf = b.InverseTransformDirection(h.FlexAxis(i, j)).normalized;
                    restFlexLocal[i][j] = lf; restHinge[i][j] = h.FlexAxis(i, j);
                    string along = AxisName(ld, out float offA), flex = AxisName(lf, out float offF);
                    sb.AppendLine($"  {Names[i],-6} {(j == 0 ? "proximal    " : j == 1 ? "intermediate" : "distal      ")} {b.name,-22} length {d.magnitude * 1000:F1} mm; down the bone {along} ({offA:F0} deg off it); bends to the palm about {flex} ({offF:F0} deg off it: the bone's roll); local {ld:F2} / hinge {lf:F2}");
                }
            }
            sb.AppendLine("  at rest:"); Measure(sb, h, restLocal, restFlexLocal, restHinge);

            // ViewModel.Curl at 1 (every bone about the one knuckle-row axis; the thumb 35 / 30 deg about the fingers' line)
            {
                var axis = h.across; var palm = h.palm; var aF = h.aF;
                for (int i = 0; i < 4; i++)
                {
                    var f = h.f[i]; var tipT = f[2];
                    var before = f[0].rotation; f[0].rotation = Quaternion.AngleAxis(30f, axis) * before; float plus = Vector3.Dot(tipT.position - f[0].position, palm);
                    f[0].rotation = Quaternion.AngleAxis(-30f, axis) * before; float minus = Vector3.Dot(tipT.position - f[0].position, palm); f[0].rotation = before;
                    float sgn = plus >= minus ? 1 : -1;
                    for (int j = 0; j < 3; j++) f[j].rotation = Quaternion.AngleAxis(BendVM[j] * sgn, axis) * f[j].rotation;
                }
                var th = h.f[4]; var tip = th[2];
                var b1 = th[1].rotation; th[1].rotation = Quaternion.AngleAxis(25f, aF) * b1; float p = Vector3.Dot(tip.position - th[0].position, palm);
                th[1].rotation = Quaternion.AngleAxis(-25f, aF) * b1; float mn = Vector3.Dot(tip.position - th[0].position, palm); th[1].rotation = b1;
                float sg = p >= mn ? 1 : -1;
                th[1].rotation = Quaternion.AngleAxis(35f * sg, aF) * th[1].rotation; th[2].rotation = Quaternion.AngleAxis(30f * sg, aF) * th[2].rotation;
                sb.AppendLine("  ViewModel.Curl at full curl (first person: the plain hold, the cab-roof fist, the knife's start):"); Measure(sb, h, restLocal, restFlexLocal, restHinge);
                for (int i = 0; i < 5; i++) for (int j = 0; j < 3; j++) if (h.f[i][j]) h.f[i][j].localRotation = restLocal[i][j];
            }
            // PlayerBodyPose.FistL (third person, left hand) at w = 1, closing toward a point a hand's width in front of the palm
            if (left)
            {
                var at = h.f[1][0].position + h.palm * 0.04f + h.aF * 0.03f;
                Vector3 ax = h.across, f0 = h.aF; var n = Vector3.ProjectOnPlane(at - h.f[1][0].position, ax).normalized;
                float sgn = Vector3.Dot(Quaternion.AngleAxis(30f, ax) * f0, n) > Vector3.Dot(Quaternion.AngleAxis(-30f, ax) * f0, n) ? 1f : -1f;
                for (int i = 0; i < 4; i++)
                {
                    float acc = 0f;
                    for (int j = 0; j < 3; j++)
                    {
                        var b = h.f[i][j]; acc += BendTP[j];
                        var want = Quaternion.AngleAxis(acc * sgn, ax) * f0; var next = j < 2 ? h.f[i][j + 1] : null;
                        if (!next) { b.rotation = Quaternion.AngleAxis(BendTP[j] * sgn, ax) * b.rotation; continue; }
                        b.rotation = Quaternion.FromToRotation(next.position - b.position, want) * b.rotation;
                    }
                }
                var t0 = h.f[4][0]; var t1 = h.f[4][1];
                t0.rotation = Quaternion.FromToRotation(t1.position - t0.position, (f0 * 0.55f + n * 0.6f + ax * 0.25f).normalized) * t0.rotation;
                sb.AppendLine("  PlayerBodyPose.FistL at full weight (third person, the left hand closed on something):"); Measure(sb, h, restLocal, restFlexLocal, restHinge);
                for (int i = 0; i < 5; i++) for (int j = 0; j < 3; j++) if (h.f[i][j]) h.f[i][j].localRotation = restLocal[i][j];
            }
        }
        // the two hands' local axes side by side: a mirrored rig has the same axes with the side axis flipped
        Object.DestroyImmediate(go);
        File.WriteAllText("D:/Alkarama/handrig_audit.log", sb.ToString());
        Debug.Log("[handrig] audit written: D:/Alkarama/handrig_audit.log");
    }
}
