using UnityEngine;
using UnityEngine.Rendering;

// (15 Dec 2026, owner: "the machine guns' belts must move a little as the body moves, as the gun changes hands and as the box
//  is changed; not the last round split down the middle between the belt and the box; the hand seen putting the belt in its
//  tray before the cover is shut, the handle drawn and firing again - as each maker's manual has it")
// The generated belts were one rigid lump, cut where the box hid it: the round at the box's mouth was only half there, and
// with the box gone it stood split down its length. Here each gun's belt is made of whole rounds in their links, laid on
// that gun's own path from the cartridge stop on the feed tray, out of the receiver and down into the box's mouth (Paths,
// measured off the generated belt's rounds). It bends as one length: its middle swings with what the gun does - the body's
// steps, the turn of the head, the gun going across to the other shoulder, the recoil, each round drawn in - as a damped
// spring (4.5 Hz, half a centimetre for a quarter of a g across it), gravity and the gun's own acceleration felt in the gun's
// frame; its ends are held, one on the tray and one in the box. Each shot draws it one link in; as the rounds run out it
// gets shorter, to the last one; out of the PKM and the PKP the empty links come joined, from the left of the receiver.
// In the reload (ViewModel.PkmReload) it rides with the old box, sticks two rounds out of the new one, and the support hand
// takes its first round at the box's mouth, lifts it over and lays it on the tray against the stop, the belt drawn out of
// the box behind it; the hand holds it there, then goes to the cover.
[DefaultExecutionOrder(5000)]
public sealed class MgBelt : MonoBehaviour
{
    public enum Mode { Rest, Carry, FromBox, Lay, Gone }

    // ---- set by the ViewModel for the gun in the hands; every other machine gun's belt stays as it was made
    [System.NonSerialized] public int rounds = int.MaxValue;
    [System.NonSerialized] public Mode mode;
    [System.NonSerialized] public Transform box;          // Carry / FromBox: the box it rides with
    [System.NonSerialized] public float layK, seatK;       // Lay: the first round lifted from the box's mouth (0) onto the tray (1); pressed home

    // for the tests: links drawn in, the furthest a round moved in one pull, the furthest the belt swung
    public static int Steps; public static float MaxShift, MaxSway;

    // the path in the gun's (x, y), from the cartridge stop to inside the box: per gun (GunFactory.MgKeys order)
    static Vector2 V(float x, float y) => new Vector2(x, y);
    static readonly Vector2[][] Paths =
    {
        new[] { V(0.012f, 0.058f), V(0.027f, 0.061f), V(0.045f, 0.057f), V(0.056f, 0.050f), V(0.063f, 0.037f), V(0.068f, 0.023f), V(0.072f, 0.008f), V(0.076f, -0.006f), V(0.080f, -0.040f) },            // PKM, from the right
        new[] { V(-0.012f, 0.062f), V(-0.031f, 0.064f), V(-0.043f, 0.054f), V(-0.051f, 0.043f), V(-0.060f, 0.033f), V(-0.065f, 0.022f), V(-0.069f, 0.010f), V(-0.071f, -0.003f), V(-0.072f, -0.040f) },  // M249, from the left
        new[] { V(-0.0123f, 0.0585f), V(-0.0223f, 0.0570f), V(-0.0363f, 0.0550f), V(-0.0493f, 0.0490f), V(-0.0553f, 0.0380f), V(-0.0603f, 0.0250f), V(-0.0643f, 0.0110f), V(-0.0653f, -0.0025f), V(-0.0673f, -0.0170f), V(-0.0680f, -0.0400f) },      // HK MG5: the photographs' own column, over the tan feed plate down into the pouch (Tools/blender/gun_hd_mg5.py)
        new[] { V(-0.010f, 0.056f), V(-0.022f, 0.059f), V(-0.035f, 0.055f), V(-0.043f, 0.046f), V(-0.045f, 0.032f), V(-0.045f, 0.016f), V(-0.045f, 0.001f), V(-0.045f, -0.040f) },                         // M240B
        new[] { V(0.012f, 0.055f), V(0.030f, 0.056f), V(0.045f, 0.052f), V(0.053f, 0.040f), V(0.056f, 0.026f), V(0.057f, 0.012f), V(0.056f, -0.002f), V(0.055f, -0.040f) },                               // PKP
    };
    // the empty links of the non-disintegrating belt, out of the left of the receiver and hanging down its side
    static readonly Vector2[][] Tails =
    {
        new[] { V(-0.030f, 0.060f), V(-0.050f, 0.058f), V(-0.061f, 0.048f), V(-0.067f, 0.034f), V(-0.069f, 0.018f) },
        null, null, null,
        new[] { V(-0.028f, 0.057f), V(-0.046f, 0.056f), V(-0.058f, 0.047f), V(-0.064f, 0.033f), V(-0.066f, 0.017f) },
    };
    // the rounds' middles along the bore (the generated belts' own; the MG5's in the middle of its feed window, 72-135 mm, as in
    // the photographs), and the links' pitch: 7.62x54R 13.5 mm, 5.56 (M27) 9.8, 7.62x51 (M13 / DM6) 12.7
    static readonly float[] Mid = { 0.1376f, 0.1081f, 0.0900f, 0.1343f, 0.1446f };
    static readonly float[] Pitches = { 0.0135f, 0.0098f, 0.0127f, 0.0127f, 0.0135f };
    const float PullTime = 0.055f, W0 = 28.27f, Zeta = 0.22f, MaxD = 0.010f;

    int kind, feedSide; float pitch, z0, boxTopY, radius;
    Vector2[] rest, tail; float[] restS, tailS; float restLen, mouthS, tailLen;
    Transform gun; Matrix4x4 boxRestInv = Matrix4x4.identity;
    Transform[] units, tails;
    Vector2 d, dv; Vector3 lastP, lastV; int primed; float shotT = -9f; int shotsTaken, shotsShown, spent;
    readonly Vector2[] lay = new Vector2[20]; readonly float[] layS = new float[20]; float layLen;

    public float Pitch => pitch;
    public int Kind => kind;

    /// <summary>The belt of machine gun "kind" under beltNode (the gun's own space), its box the Magazine node.</summary>
    public static MgBelt Build(Transform beltNode, Transform gunRoot, Transform magNode, int kind, GunFactory.GpmgMeta meta)
    {
        var b = beltNode.gameObject.AddComponent<MgBelt>();
        b.kind = kind; b.gun = gunRoot; b.feedSide = meta.feedSide >= 0 ? 1 : -1;
        b.pitch = Pitches[kind]; b.z0 = Mid[kind]; b.rest = Paths[kind]; b.restS = Arc(b.rest, out b.restLen);
        b.boxTopY = meta.MagPivotV.y;
        int cal = GunFactory.MgCalibre(kind); b.radius = GunFactory.Calibres[cal].rad;
        b.mouthS = b.restLen; for (int i = 1; i < b.rest.Length; i++) if (b.rest[i].y < b.boxTopY) { float t = Mathf.InverseLerp(b.rest[i - 1].y, b.rest[i].y, b.boxTopY); b.mouthS = Mathf.Lerp(b.restS[i - 1], b.restS[i], t); break; }
        if (magNode) b.boxRestInv = Matrix4x4.TRS(magNode.localPosition, magNode.localRotation, Vector3.one).inverse;
        if (Tails[kind] != null && !GunFactory.MgThrowsLinks(kind)) { b.tail = Tails[kind]; b.tailS = Arc(b.tail, out b.tailLen); }

        var rm = GunFactory.RoundMesh(cal, out var caseMat, out var bulletMat);
        int n = Mathf.CeilToInt((b.mouthS + 0.6f * b.pitch) / b.pitch) + 1;
        b.units = new Transform[n];
        for (int k = 0; k < n; k++)
        {
            var u = new GameObject("belt round " + k).transform; u.SetParent(beltNode, false);
            var r = new GameObject("belt case"); r.transform.SetParent(u, false);
            r.AddComponent<MeshFilter>().sharedMesh = rm;
            var mr = r.AddComponent<MeshRenderer>(); mr.sharedMaterials = new[] { caseMat, bulletMat }; mr.shadowCastingMode = ShadowCastingMode.Off;
            GunFactory.BeltLink(u, kind, b.pitch, b.feedSide);
            b.units[k] = u;
        }
        if (b.tail != null)
        {
            b.tails = new Transform[Mathf.CeilToInt(b.tailLen / b.pitch) + 1];
            for (int k = 0; k < b.tails.Length; k++) { var u = new GameObject("belt empty link " + k).transform; u.SetParent(beltNode, false); GunFactory.BeltLink(u, kind, b.pitch, -b.feedSide); b.tails[k] = u; }
        }
        b.Pose(0f);
        b.enabled = false;           // the ViewModel wakes the one in the hands
        return b;
    }

    static float[] Arc(Vector2[] p, out float len)
    {
        var s = new float[p.Length]; for (int i = 1; i < p.Length; i++) s[i] = s[i - 1] + (p[i] - p[i - 1]).magnitude; len = s[s.Length - 1]; return s;
    }
    static Vector2 At(Vector2[] p, float[] s, float len, float x)
    {
        if (x <= 0f) return p[0] + (p[1] - p[0]).normalized * x;
        if (x >= len) { int m = p.Length - 1; return p[m] + (p[m] - p[m - 1]).normalized * (x - len); }
        int i = 1; while (i < p.Length - 1 && s[i] < x) i++;
        return Vector2.Lerp(p[i - 1], p[i], Mathf.InverseLerp(s[i - 1], s[i], x));
    }
    static float Sm(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    Vector2 RestAt(float s) => At(rest, restS, restLen, s);
    float Sway(float s) => s <= 0f || s >= mouthS ? 0f : Mathf.Sin(Mathf.PI * s / mouthS);      // the ends held, the middle free

    /// <summary>Where the first round is in the gun's space when the hand has lifted it layK of the way and pressed it home seatK.</summary>
    public Vector3 TipGun(float lk, float sk) { var p = Vector2.Lerp(LayTip(lk), RestAt(0f), Sm(sk)); return new Vector3(p.x, p.y, z0); }
    /// <summary>The way the belt runs at its first round (gun space, x-y), towards the box.</summary>
    public Vector3 TipDir(float lk, float sk) { var a = TipGun(lk, sk); BuildLay(lk); var b = Vector2.Lerp(At(lay, layS, layLen, 0.004f), RestAt(0.004f), Sm(sk)); return (new Vector3(b.x, b.y, z0) - a).normalized; }
    Vector2 LayTip(float k)
    {
        // out of the box's mouth, up and over (out to the feed side, above the receiver's edge), down onto the tray
        Vector2 e0 = RestAt(mouthS - 1.5f * pitch), e1 = RestAt(0f) + V(0f, 0.012f);
        var apex = V(Mathf.Lerp(e0.x, e1.x, 0.45f) + feedSide * 0.022f, Mathf.Max(e0.y, e1.y) + 0.028f);
        float u = Sm(k); return (1 - u) * (1 - u) * e0 + 2 * u * (1 - u) * apex + u * u * e1;
    }
    void BuildLay(float lk)
    {
        // from the first round in the hand round to the box's mouth, then straight down into the box
        Vector2 e = LayTip(lk), m = RestAt(mouthS), c = V(m.x + feedSide * 0.012f, Mathf.Max(e.y, m.y));
        int nb = lay.Length - 3;
        for (int i = 0; i < nb; i++) { float u = i / (float)(nb - 1); lay[i] = (1 - u) * (1 - u) * e + 2 * u * (1 - u) * c + u * u * m; }
        for (int i = 0; i < 3; i++) lay[nb + i] = m + V(0f, -0.02f * (i + 1));
        layS[0] = 0f; for (int i = 1; i < lay.Length; i++) layS[i] = layS[i - 1] + (lay[i] - lay[i - 1]).magnitude; layLen = layS[lay.Length - 1];
    }

    /// <summary>A round fired: the belt is drawn one link in, and pulled.</summary>
    public void Shot()
    {
        shotT = Time.time; shotsTaken++; spent++;
        var tdir = (RestAt(mouthS * 0.5f - 0.004f) - RestAt(mouthS * 0.5f + 0.004f)).normalized;      // towards the tray
        dv += tdir * 0.11f + V(Random.Range(-0.02f, 0.02f), 0.02f);
    }

    Vector2 Fs;
    static float Tanh(float x) { float e = Mathf.Exp(-2f * Mathf.Abs(x)); return Mathf.Sign(x) * (1f - e) / (1f + e); }

    void LateUpdate()
    {
        float dt = Mathf.Clamp(Time.deltaTime, 1e-4f, 0.05f);
        // what the middle of the belt feels: gravity less the gun's own acceleration, in the gun's frame, less the gravity it hangs in when level
        var mp = RestAt(mouthS * 0.5f); var mid = gun.TransformPoint(new Vector3(mp.x, mp.y, z0));
        var F = Vector2.zero;
        if (primed > 0)
        {
            var v = (mid - lastP) / dt;
            if (primed > 1)
            {
                var a = (v - lastV) / dt;
                if (a.sqrMagnitude < 400f * 400f)          // (not a jump to another place)
                {
                    var f = gun.InverseTransformDirection(Physics.gravity - a);
                    F = Vector2.ClampMagnitude(V(f.x, f.y - Physics.gravity.y), 60f);
                }
            }
            lastV = v;
        }
        lastP = mid; primed = Mathf.Min(primed + 1, 2);
        // (15 Dec 2026, the probe: every move took it to the 10 mm stop) the view model's own frame-to-frame jitter, twice
        // differentiated, read as tens of m/s2: the force is smoothed over 60 ms (the belt is a few hundred grams of brass,
        // it does not feel a millimetre's tremor) and taken at 0.6 (it hangs from the box and the tray, not free)
        Fs = Vector2.Lerp(Fs, F * 0.6f, 1f - Mathf.Exp(-dt / 0.06f));
        for (int i = 0; i < 2; i++)
        {
            float h = dt * 0.5f;
            var acc = Fs - W0 * W0 * d - 2f * Zeta * W0 * dv;
            dv += acc * h; d += dv * h;
        }
        float dm = d.magnitude; if (dm > MaxD * 0.6f) { float k = (MaxD * 0.6f + MaxD * 0.4f * Tanh((dm - MaxD * 0.6f) / (MaxD * 0.4f))) / dm; d *= k; dv *= Mathf.Lerp(1f, k, 0.5f); }      // (a soft stop, not a wall)
        MaxSway = Mathf.Max(MaxSway, d.magnitude);
        if (mode == Mode.Carry || mode == Mode.Gone) spent = 0;
        Pose(dt);
    }

    void Pose(float dt)
    {
        float since = Time.time - shotT, step = since < PullTime ? Sm(since / PullTime) : 1f;
        bool fresh = shotsShown != shotsTaken;
        if (since < PullTime || fresh) { if (fresh) { shotsShown = shotsTaken; Steps++; } MaxShift = Mathf.Max(MaxShift, (1f - step) * pitch); }
        var D = Matrix4x4.identity;
        if ((mode == Mode.Carry || mode == Mode.FromBox) && box) D = gun.worldToLocalMatrix * box.localToWorldMatrix * boxRestInv;
        var Dr = D.rotation;
        if (mode == Mode.Lay) BuildLay(layK);
        float sk = Sm(seatK);
        int show = mode == Mode.Gone ? 0 : mode == Mode.Rest || mode == Mode.Carry ? Mathf.Min(rounds, units.Length) : units.Length;
        for (int k = 0; k < units.Length; k++)
        {
            float s;
            if (mode == Mode.FromBox) s = mouthS - 1.5f * pitch + k * pitch;
            else if (mode == Mode.Lay) s = k * pitch;
            else s = (k + (mode == Mode.Rest ? 1f - step : 0f)) * pitch;
            var p = Place(s);
            bool on = k < show && p.y > boxTopY - radius * 0.6f && (mode != Mode.FromBox || k < 3);
            var u = units[k]; if (u.gameObject.activeSelf != on) u.gameObject.SetActive(on);
            if (!on) continue;
            var t = (Place(s + 0.002f) - Place(s - 0.002f)).normalized;
            var n = V(-t.y, t.x) * feedSide;
            u.localPosition = D.MultiplyPoint3x4(new Vector3(p.x, p.y, z0));
            u.localRotation = Dr * Quaternion.LookRotation(Vector3.forward, new Vector3(n.x, n.y, 0f));
        }
        if (tails == null) return;
        int nt = mode == Mode.Rest ? Mathf.Min(spent, tails.Length) : 0;
        for (int k = 0; k < tails.Length; k++)
        {
            float s = (k + step) * pitch;
            bool on = k < nt && s <= tailLen + 0.3f * pitch;
            var u = tails[k]; if (u.gameObject.activeSelf != on) u.gameObject.SetActive(on);
            if (!on) continue;
            Vector2 P(float x) => At(tail, tailS, tailLen, x) + V(-d.x, d.y) * (0.7f * Mathf.Clamp01(x / tailLen));
            var p = P(s); var t = (P(s + 0.002f) - P(s - 0.002f)).normalized; var n = V(-t.y, t.x) * -feedSide;
            u.localPosition = new Vector3(p.x, p.y, z0);
            u.localRotation = Quaternion.LookRotation(Vector3.forward, new Vector3(n.x, n.y, 0f));
        }
    }

    // a point of the belt at arc s from its first round, as it lies now (rest, ridden, or lifted by the hand)
    Vector2 Place(float s)
    {
        var r = RestAt(s) + d * Sway(s);
        if (mode != Mode.Lay) return r;
        var l = At(lay, layS, layLen, s) + d * (0.5f * Mathf.Clamp01(s / Mathf.Max(layLen, 1e-4f)));
        return Vector2.Lerp(l, r, Sm(seatK));
    }
}

public static partial class GunFactory
{
    static MeshPlan beltLinkPlan;
    /// <summary>(15 Dec 2026) One link of a machine gun's belt round a case lying along z, its middle at 0: two loops round the
    /// case, open on the belt's inner side, and the tabs that join it to the next link across the gap (the next round is
    /// "side" along x). In dark parkerised steel, worn bright on its edges.</summary>
    internal static Transform BeltLink(Transform unit, int kind, float pitch, int side)
    {
        InitPkm();
        if (beltLinkPlan == null) { beltLinkPlan = One(0.05f, 0.05f, 2, true); beltLinkPlan.mats[0] = Rp.Lit("BeltLink", new Color(0.15f, 0.15f, 0.16f), 0.62f, 0.36f); }
        int cal = MgCalibre(kind); var c = Calibres[cal]; float oal = RoundLength(cal), zb = -oal / 2f;
        const float th = 0.00055f; float r = c.rad + 0.0002f + th, bw = kind == 0 || kind == 4 ? 0.0056f : 0.0046f;
        return Emit(unit, $"belt link {kind} {(side > 0 ? "r" : "l")}", beltLinkPlan, s =>
        {
            var arc = new Vector2[19];
            for (int i = 0; i < arc.Length; i++) { float a = Mathf.Lerp(-58f, 238f, i / (float)(arc.Length - 1)) * Mathf.Deg2Rad; arc[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r); }
            var band = Band(arc, th);
            foreach (float zf in new[] { 0.24f, 0.64f })
            {
                float z = zb + c.len * zf;
                s.SlabZ(z, band, bw, 0.00018f, 1);
                s.Box(V3(side * pitch * 0.5f, r * 0.93f - th * 0.5f, z), V3(Mathf.Max(0.001f, pitch - r * 0.7f), th, bw * 0.72f), 0.0002f);
            }
        });
    }
}
