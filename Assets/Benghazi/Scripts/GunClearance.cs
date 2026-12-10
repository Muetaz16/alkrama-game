using System.Collections.Generic;
using UnityEngine;

// The owner: "the gun turns the full 360 degrees, but as a real one does - where the barrels would meet the cab and the
// body it does not pass through them: it rises a little, goes round over them, and comes down again."
// For each heading of the gun on its pedestal (every 5 degrees) the least elevation at which the barrels, the cradle
// and the gun's body clear the cab, its windows and roof and the bonnet (with 10 cm to spare) - worked out once per
// truck from where the muzzles really are, so it holds for the ZU-23-2's long twin barrels and the KPV alike.
// And the truck rocks on its springs as the gun fires (Sway): each round kicks the body away from the barrels' line,
// sideways when firing over the side, nose-down/tail-down when firing fore and aft; the gunner and his gun with it.
public static class GunClearance
{
    static readonly Dictionary<TechnicalModel.Built, float[]> table = new();
    static readonly Dictionary<TechnicalModel.Built, Vector3> sway = new();     // x pitch, z roll (deg); and their speeds kept below
    static readonly Dictionary<TechnicalModel.Built, Vector3> swayV = new();
    public static int Tables, Lifts; public static float HighestLift;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { table.Clear(); sway.Clear(); swayV.Clear(); Tables = Lifts = 0; HighestLift = 0; }

    // the truck as the barrels may meet it, in the body's space (TechnicalModel.Build): bonnet, cab, glasshouse, roof
    static readonly (Vector3 c, Vector3 s)[] cab =
    {
        (new Vector3(0, 0.80f, 1.70f), new Vector3(1.80f, 0.62f, 1.76f)),
        (new Vector3(0, 0.80f, 0.10f), new Vector3(1.80f, 0.60f, 1.80f)),
        (new Vector3(0, 1.42f, -0.17f), new Vector3(1.62f, 0.66f, 1.12f)),
        (new Vector3(0, 1.74f, -0.17f), new Vector3(1.62f, 0.07f, 1.12f)),
    };

    /// <summary>The least elevation (degrees, up positive) the gun must have at this heading (degrees, 0 = ahead).</summary>
    public static float MinUp(TechnicalModel.Built m, float yaw)
    {
        if (m == null || !m.yaw || !m.cradle || !m.body) return -90f;
        if (!table.TryGetValue(m, out var t)) { t = Build(m); table[m] = t; }
        float y = Mathf.Repeat(yaw, 360f) / 5f; int i = (int)y; float f = y - i;
        return Mathf.Lerp(t[i % 72], t[(i + 1) % 72], f);
    }

    static float[] Build(TechnicalModel.Built m)
    {
        var t = new float[72];
        var yr = m.yaw.localRotation; var cr = m.cradle.localRotation;
        // the points of the gun that sweep out furthest: both muzzles, and the cradle's pivot
        for (int k = 0; k < 72; k++)
        {
            float need = -10f;
            for (float up = -10f; up <= 70f; up += 1f)
            {
                m.yaw.localRotation = Quaternion.Euler(0, k * 5f, 0); m.cradle.localRotation = Quaternion.Euler(-up, 0, 0);
                var a = m.body.InverseTransformPoint(m.cradle.position);
                bool hit = false;
                foreach (var mz in new[] { m.muzzleA, m.muzzleB })
                {
                    if (!mz) continue;
                    var b = m.body.InverseTransformPoint(mz.position); var dir = (b - a);
                    b += dir.normalized * 0.12f;                                  // the flash hider and a little air
                    foreach (var (c, s) in m.clearance ?? cab) if (SegBox(a, b, c, s * 0.5f + Vector3.one * 0.10f)) { hit = true; break; }
                    if (hit) break;
                }
                need = up; if (!hit) break;
            }
            t[k] = need;
        }
        m.yaw.localRotation = yr; m.cradle.localRotation = cr;
        Tables++;
        return t;
    }

    static bool SegBox(Vector3 a, Vector3 b, Vector3 c, Vector3 h)
    {
        Vector3 d = b - a; float t0 = 0f, t1 = 1f;
        for (int i = 0; i < 3; i++)
        {
            float lo = c[i] - h[i], hi = c[i] + h[i];
            if (Mathf.Abs(d[i]) < 1e-6f) { if (a[i] < lo || a[i] > hi) return false; continue; }
            float u = (lo - a[i]) / d[i], v = (hi - a[i]) / d[i]; if (u > v) (u, v) = (v, u);
            t0 = Mathf.Max(t0, u); t1 = Mathf.Min(t1, v); if (t0 > t1) return false;
        }
        return true;
    }

    /// <summary>The elevation to show: what is asked, lifted where the cab is in the way (and counted).</summary>
    public static float Lift(TechnicalModel.Built m, float yaw, float up)
    {
        float min = MinUp(m, yaw);
        if (up < min) { Lifts++; HighestLift = Mathf.Max(HighestLift, min - up); return min; }
        return up;
    }

    /// <summary>A round fired: the truck's springs take the kick (heavier for the twin 23 mm).</summary>
    public static void Kick(TechnicalModel.Built m)
    {
        if (m == null || !m.yaw) return;
        swayV.TryGetValue(m, out var v);
        float yaw = m.yaw.localEulerAngles.y * Mathf.Deg2Rad, k = m.twin23 ? 9f : 6.5f;
        // the recoil pushes back along the barrels: over the side it rolls the truck, fore and aft it pitches it
        v.z += -Mathf.Sin(yaw) * k * Random.Range(0.8f, 1.2f);
        v.x += -Mathf.Cos(yaw) * k * 0.55f * Random.Range(0.8f, 1.2f);
        v.z += Random.Range(-1f, 1f) * k * 0.25f;                                     // and it never kicks quite straight
        swayV[m] = v;
    }

    /// <summary>Each frame: the springs bring the body back (a damped rock of ~2 Hz), set on the body.</summary>
    public static void Sway(TechnicalModel.Built m, float dt)
    {
        if (m == null || !m.body) return;
        sway.TryGetValue(m, out var s); swayV.TryGetValue(m, out var v);
        const float w = 2f * Mathf.PI * 2.1f, z = 0.32f;
        v += (-w * w * s - 2f * z * w * v) * dt; s += v * dt;
        s.x = Mathf.Clamp(s.x, -2.2f, 2.2f); s.z = Mathf.Clamp(s.z, -3.2f, 3.2f);
        sway[m] = s; swayV[m] = v;
        m.body.localRotation = Quaternion.Euler(s.x, 0, s.z);
    }

    public static float Rock(TechnicalModel.Built m) => m != null && sway.TryGetValue(m, out var s) ? Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)) : 0f;
}
