using UnityEngine;

// The three hand grenades a man can carry (HeroRoster.Grenade), turned and pressed like the real ones rather than
// drawn: the same models are shown in the armoury and thrown in the fight.
//
//   0  fragmentation  the round steel body of the M67 pattern in olive paint, a yellow ring at the neck (high
//                     explosive), the M213 fuze with its spoon down the side and the pull ring with its pin
//   1  stun           the M84 pattern: a steel tube pierced all round so the flash and the bang get out, the
//                     same fuze on top; it does not break up, so there is no fragmentation body
//   2  smoke          the M18 pattern: a tall sheet-steel can in grey-green, a pale band naming the smoke, four
//                     vent holes in the top round the fuze
//
// Built along +z and stood up on the node, so +y is the fuze end. Sizes in metres from the published drawings.
public static partial class GunFactory
{
    /// <summary>For the last Grenade() built, in the returned node's own frame (the fuze along +z, the spoon on the +y side,
    /// the ring off -x): the ring's middle, the spoon's lower end, the top of the fuze, the body's radius and its bottom.</summary>
    public static Vector3 RingAt, SpoonTip; public static float FuzeTop, BodyR, BodyLow;
    static MeshPlan nadeYellow, nadeBand, nadeGrey, nadeOlive, nadeSteel, nadeFuze;

    static void InitNade()
    {
        InitPkm();
        if (nadeYellow != null) return;
        MeshPlan Plan(Material mat, bool metal) { var p = One(0.06f, 0.06f, 2, metal); p.mats[0] = mat; return p; }
        nadeYellow = Plan(Rp.Lit("NadeYellow", new Color(0.78f, 0.62f, 0.12f), 0f, 0.24f), false);
        nadeBand = Plan(Rp.Lit("NadeBand", new Color(0.50f, 0.50f, 0.46f), 0f, 0.24f), false);
        nadeGrey = Plan(Rp.Lit("NadeGrey", new Color(0.27f, 0.30f, 0.26f), 0.03f, 0.22f), false);
        nadeOlive = Plan(Rp.Lit("NadeOlive", new Color(0.17f, 0.20f, 0.12f), 0.03f, 0.22f), false);          // olive drab paint on steel
        nadeSteel = Plan(Rp.Lit("NadeSteel", new Color(0.18f, 0.19f, 0.19f), 0.52f, 0.32f), true);           // the stun tube: dark phosphated steel
        nadeFuze = Plan(Rp.Lit("NadeFuze", new Color(0.42f, 0.42f, 0.40f), 0.58f, 0.36f), false);              // zinc-plated fuze, spoon and ring
    }

    /// <summary>One hand grenade of the given kind (0 frag, 1 stun, 2 smoke) under parent, fuze end up.</summary>
    public static Transform Grenade(Transform parent, int kind) => Finish(GrenadeMake(parent, kind));
    static Transform GrenadeMake(Transform parent, int kind)
    {
        InitNade();
        kind = Mathf.Clamp(kind, 0, 2);
        var g = Node(parent, kind == 0 ? "Frag grenade model" : kind == 1 ? "Stun grenade model" : "Smoke grenade model", Vector3.zero, new Vector3(-90f, 0, 0));
        float top, side;
        if (kind == 0)
        {
            const float R = 0.0318f;
            top = 0.0335f; side = R;
            Emit(g, "nade frag body", nadeOlive, s =>
            {
                s.seg = 36;
                var zr = new System.Collections.Generic.List<float>();
                for (int a = 0; a <= 156; a += 6) { float t = a * Mathf.Deg2Rad; zr.Add(-Mathf.Cos(t) * R); zr.Add(Mathf.Sin(t) * R); }
                zr.AddRange(new[] { 0.0300f, 0.0112f, 0.0335f, 0.0112f });
                s.Rev(0, 0, zr.ToArray());
                s.Rev(0, 0, -0.0322f, 0f, -0.0322f, 0.0085f, -0.0312f, 0.0095f, -0.0300f, 0f);   // the seam of the bottom
            });
            Emit(g, "nade frag mark", nadeYellow, s => { s.seg = 36; s.Ring(0, 0, 0.0268f, 0.0162f, 0.0290f, 0.0142f, 0.0290f, 0.0120f, 0.0268f, 0.0140f); });
        }
        else if (kind == 1)
        {
            const float R = 0.0215f;
            top = 0.047f; side = R;
            Emit(g, "nade stun body", nadeSteel, s =>
            {
                s.seg = 32;
                s.Rev(0, 0, -0.068f, 0f, -0.068f, 0.019f, -0.066f, R, -0.058f, R, -0.058f, 0.0205f, 0.037f, 0.0205f, 0.037f, R, 0.045f, R, 0.047f, 0.019f, 0.047f, 0f);
            });
            // the vents: four rows of six round holes, dark inside
            Emit(g, "nade stun holes", pkBlack, s =>
            {
                for (int row = 0; row < 4; row++) for (int k = 0; k < 6; k++)
                {
                    float a = (k * 60f + row * 30f) * Mathf.Deg2Rad; var n = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                    var p = new Vector3(0, 0, -0.045f + row * 0.024f) + n * 0.0206f;
                    s.Cyl(p - n * 0.0003f, p + n * 0.0003f, 0.0042f, 0, 12);
                }
            });
        }
        else
        {
            const float R = 0.0315f;
            top = 0.059f; side = R;
            Emit(g, "nade smoke body", nadeGrey, s =>
            {
                s.seg = 36;
                s.Rev(0, 0, -0.060f, 0f, -0.060f, 0.0292f, -0.0585f, R, 0.054f, R, 0.054f, 0.0322f, 0.057f, 0.0322f, 0.059f, 0.030f, 0.059f, 0f);
            });
            Emit(g, "nade smoke band", nadeBand, s => { s.seg = 36; s.Ring(0, 0, 0.018f, 0.0318f, 0.046f, 0.0318f, 0.046f, 0.0312f, 0.018f, 0.0312f); });
            Emit(g, "nade smoke vents", pkBlack, s =>
            {
                for (int k = 0; k < 4; k++)
                {
                    float a = (45f + k * 90f) * Mathf.Deg2Rad; var p = new Vector3(Mathf.Cos(a) * 0.020f, Mathf.Sin(a) * 0.020f, top);
                    s.Cyl(p - Vector3.forward * 0.0004f, p + Vector3.forward * 0.0003f, 0.0034f, 0, 12);
                }
            });
        }

        // the fuze: threaded into the top; the spoon pressed down the side and the pull ring with its pin are parts of their
        // own (owner, 11 Dec 2026, the grenade brief): the ring comes off on the support hand's finger, the spoon flies off
        // as the grenade leaves the hand
        float t0 = top;
        Emit(g, "nade fuze " + kind, nadeFuze, s =>
        {
            s.seg = 24;
            s.Rev(0, 0, t0 - 0.002f, 0f, t0 - 0.002f, 0.0098f, t0 + 0.004f, 0.0098f, t0 + 0.004f, 0.0084f, t0 + 0.019f, 0.0084f, t0 + 0.021f, 0.0062f, t0 + 0.023f, 0f);
        });
        // the spoon: over the top of the fuze and down the body, in the y direction
        Emit(g, "nade spoon " + kind, nadeFuze, s =>
        {
            s.Slab(Band(P(t0 + 0.0215f, 0.0015f, t0 + 0.0215f, 0.0092f, t0 + 0.017f, 0.0118f, t0 + 0.004f, 0.0120f, t0 - 0.006f, side * 0.80f + 0.002f,
                t0 - 0.030f, side + 0.0016f), 0.0016f), 0.0105f, 0.0005f, 1);
        }).gameObject.name = "Spoon";
        // the pin through the fuze and its ring standing off the side (-x)
        Emit(g, "nade ring " + kind, nadeFuze, s =>
        {
            s.Cyl(new Vector3(-0.011f, 0, t0 + 0.012f), new Vector3(0.012f, 0, t0 + 0.012f), 0.0012f, 0.0002f, 8);
            s.At(new Vector3(-0.022f, 0, t0 + 0.012f), new Vector3(90f, 0, 0));
            s.seg = 20; s.Ring(0, 0, -0.0009f, 0.0112f, 0.0009f, 0.0112f, 0.0009f, 0.0094f, -0.0009f, 0.0094f);
            s.Home();
        }).gameObject.name = "PinRing";
        // where they are in the model node's own frame (g: the fuze along +z, the spoon on the +y side, the ring off -x)
        RingAt = new Vector3(-0.022f, 0f, t0 + 0.012f); SpoonTip = new Vector3(0f, side + 0.0016f, t0 - 0.030f); FuzeTop = t0 + 0.023f; BodyR = side; BodyLow = kind == 0 ? -0.0322f : kind == 1 ? -0.068f : -0.060f;
        return g;
    }

    /// <summary>Hide a thrown grenade's stand-in shape and put the real model in it (the stand-in keeps its collider).</summary>
    public static void DressGrenade(GameObject thrown, int kind)
    {
        if (!thrown) return;
        if (thrown.TryGetComponent<MeshRenderer>(out var mr)) mr.enabled = false;
        for (int i = thrown.transform.childCount - 1; i >= 0; i--) thrown.transform.GetChild(i).gameObject.SetActive(false);
        var s = thrown.transform.lossyScale;
        var holder = new GameObject("model").transform; holder.SetParent(thrown.transform, false);
        holder.localScale = new Vector3(1f / Mathf.Max(s.x, 1e-4f), 1f / Mathf.Max(s.y, 1e-4f), 1f / Mathf.Max(s.z, 1e-4f));
        var m = Grenade(holder, kind);
        foreach (var r in m.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        // thrown: the pin is out and the spoon has flown off (GrenadeThrow)
        foreach (var n in new[] { "Spoon", "PinRing" }) { var t = m.Find(n); if (t) t.gameObject.SetActive(false); }
    }
}
