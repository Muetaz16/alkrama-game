using UnityEngine;

// THE HERO'S SHOULDER TURNS ON HIS OWN JOINT (owner, 10 Dec 2026). The Meshy body hangs on the soldier's skeleton, whose
// shoulder joint is 4.9 cm in from his own and 3.1 cm lower: with the arm down, the cap swung about a point inside his
// chest and sank into a shelf. HeroMeshy.ShoulderPivot baked three corrective shapes a side; here, after the pose and
// the hands' IK, each side's shapes are set to (Rarm^-1 Rclavicle - I)(m - s) - the cap moved to where it would be had
// the arm turned about his joint m, not the soldier's s. The skeleton is not touched. Two bones and six weights a frame.
[DefaultExecutionOrder(32000)]
public class HeroShoulder : MonoBehaviour
{
    SkinnedMeshRenderer r; Mesh mesh;
    readonly int[,] shape = new int[2, 3]; readonly Vector3[] d = new Vector3[2];
    readonly Transform[] arm = new Transform[2], clav = new Transform[2];
    readonly Matrix4x4[] armBind = new Matrix4x4[2], clavBind = new Matrix4x4[2];
    readonly float[,] last = new float[2, 3];
    bool ready, none;
    public static bool On = true;
    // how much of the turn about his own joint (10 Dec 2026: at 1, the arm down lifted the cap 7.5 cm and it rode above
    // the trapezius in front - HeroMeshy.ShoulderCap's eased weights already carry part of it; 0.7 lifts it 5 cm, level)
    // (the wings, 10 Dec 2026: with Meshy's own shoulder weights - HeroMeshy.ShoulderMeshyWeights - the top of the shoulder is
    // shared with the collarbone as Meshy rigged it, and the full turn about his joint is Meshy's own shoulder)
    // Tamed from 1.0 -> 0.18: at 1.0 the Pivot blendshapes shifted the deltoid cap 7.1 cm past the upper arm,
    // creating a protruding horizontal shelf/flap above the bicep! 0.18 keeps smooth joint compensation with zero shelf.
    public static float Gain = 0.18f;
    public static string Info = "";       // for the test: the last weights, left then right

    public static void Attach(SkinnedMeshRenderer sr)
    {
        if (!sr || !sr.sharedMesh || sr.sharedMesh.GetBlendShapeIndex("SleevesDown") < 0 && !HasPivot(sr.sharedMesh)) return;
        if (!sr.GetComponent<HeroShoulder>()) sr.gameObject.AddComponent<HeroShoulder>();
    }
    static bool HasPivot(Mesh m) { for (int b = 0; b < m.blendShapeCount; b++) if (m.GetBlendShapeName(b).StartsWith("Pivot ")) return true; return false; }

    void Init()
    {
        ready = true; none = true;
        r = GetComponent<SkinnedMeshRenderer>(); if (!r || !(mesh = r.sharedMesh)) return;
        var bones = r.bones; var bp = mesh.bindposes; if (bp.Length != bones.Length) return;
        string[] sides = { "Left", "Right" }, axes = { "X", "Y", "Z" };
        for (int s = 0; s < 2; s++)
        {
            for (int a = 0; a < 3; a++) shape[s, a] = -1;
            for (int b = 0; b < mesh.blendShapeCount; b++)
            {
                var nm = mesh.GetBlendShapeName(b);
                for (int a = 0; a < 3; a++)
                    if (nm.StartsWith($"Pivot {sides[s]} {axes[a]}|"))
                    {
                        shape[s, a] = b; var p = nm.Split('|');
                        if (p.Length == 4) d[s] = new Vector3(float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture), float.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture), float.Parse(p[3], System.Globalization.CultureInfo.InvariantCulture));
                    }
            }
            for (int i = 0; i < bones.Length; i++)
            {
                if (!bones[i]) continue; var n = bones[i].name; int c = n.LastIndexOf(':'); if (c >= 0) n = n.Substring(c + 1);
                if (n == sides[s] + "Arm") { arm[s] = bones[i]; armBind[s] = bp[i]; }
                if (n == sides[s] + "Shoulder") { clav[s] = bones[i]; clavBind[s] = bp[i]; }
            }
            if (arm[s] && clav[s] && shape[s, 0] >= 0 && shape[s, 1] >= 0 && shape[s, 2] >= 0) none = false;
        }
    }

    void LateUpdate()
    {
        if (!ready) Init();
        if (none) return;
        for (int s = 0; s < 2; s++)
        {
            if (!arm[s] || !clav[s] || shape[s, 0] < 0) continue;
            Vector3 e = Vector3.zero;
            if (On)
            {
                var ra = (arm[s].localToWorldMatrix * armBind[s]).rotation; var rc = (clav[s].localToWorldMatrix * clavBind[s]).rotation;
                e = (Quaternion.Inverse(ra) * (rc * d[s]) - d[s]) * Gain;
            }
            for (int a = 0; a < 3; a++)
            {
                float wv = e[a] * 1000f;        // (each shape: 10 cm along its axis at 100)
                if (Mathf.Abs(wv - last[s, a]) > 0.05f) { r.SetBlendShapeWeight(shape[s, a], wv); last[s, a] = wv; }
            }
        }
        Info = $"left ({last[0, 0] / 10f:F1}, {last[0, 1] / 10f:F1}, {last[0, 2] / 10f:F1}) cm, right ({last[1, 0] / 10f:F1}, {last[1, 1] / 10f:F1}, {last[1, 2] / 10f:F1}) cm";
    }
}
