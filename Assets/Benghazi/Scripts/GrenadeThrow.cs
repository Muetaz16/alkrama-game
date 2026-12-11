using UnityEngine;

// THE HAND GRENADE, TAKEN OUT, ARMED AND THROWN (owner, 11 Dec 2026, the grenade brief after TC 3-23.30 and the way
// close-quarters teams use them). One timeline for the first-person arms (ViewModel), the body in third person
// (PlayerBodyPose), the gun on its sling (BodyGear) and the grenade itself, so a change of view half way through a
// throw shows the same moment in both:
//
//   Draw      0.25 s  the grenade out of its pouch into the hand at the chest (the quick throw: 0.12 s, under the gun)
//   Ready             in the throwing hand, the thumb on the spoon, the ring toward the other hand
//   Pin       0.32 s  the other hand's finger into the ring, a quarter-turn twist and a hard pull: the ring stays on
//                     that finger (quick throw 0.28 s). A click (the button let go before the pin is out) throws it as
//                     soon as the pin is out; a weapon key up to the release puts it away with the pin back in.
//   Hold              the left button held: overarm, the hand back beside the shoulder and the other arm out at the
//                     target; the right button held: the CQB underarm lob, the hand low by the hip. The spoon is held
//                     down - nothing is burning yet, however long he waits.
//   Release   0.18 s  let go: the whip of the forearm; the grenade leaves the hand at 0.45 of it, the spoon flies off
//                     with its ping and the fuze is lit THEN (TC 3-23.30: the delay starts when the spoon goes)
//   Follow    0.10 s  the arm through
//   ReGrip    0.30 s  back to the gun (or the next grenade into the hand, if he has one and was not quick-throwing)
//
// The grenade leaves from where the throwing hand really is - in third person the hand bone, in first person beside
// and above the eye on the throwing side (or low by the hip, underarm) - never from the middle of the camera, and if
// that point or the first metre and a half of the flight is behind cover the release is lifted over the cover's top
// edge (a hand reaching up over a barrier) or the throw lobbed higher. Kept out of the throw: ThrowFrag/ThrowCarried
// (TacticalMechanics) still throw at once for the scripted callers and the tests.
public class GrenadeThrow : MonoBehaviour
{
    public enum Phase { None, Draw, Ready, Pin, Hold, Release, Follow, ReGrip }
    public static GrenadeThrow Me;
    public Phase phase = Phase.None;
    public float phaseT;                    // seconds into the phase
    public int kind;                        // 0 frag (M67), 1 stun (M84), 2 smoke (M18)
    public bool under, quick, pinOut, gone; // underarm; the quick throw (6 7 8); the ring off; the grenade out of the hand
    public bool WantBack;                   // the throw is over: back to the gun (WeaponController reads and clears it)
    public static float DrawT = 0.25f, PinT = 0.32f, RelT = 0.18f, FollowT = 0.10f, ReGripT = 0.30f, ReleaseAt = 0.45f, PinOutAt = 0.62f;
    public static float QuickDrawT = 0.12f, QuickPinT = 0.28f, QuickRelT = 0.16f;
    public static float OverSpeed = 20f, OverUp = 3.5f, UnderSpeed = 9.5f, UnderUp = 3.6f;
    public static bool ShowArc = true;
    // for the probes: where the last one left from, how it went, what moved it
    public static Vector3 LastFrom, LastVel, LastHand; public static string LastWhy = "", LastSrc = ""; public static int Thrown, Lifted, Spoons;
    public static float LastHoldToRelease, LastPinAt;
    // the hand that throws, in the world, posed this frame (third person: PlayerBodyPose sets it)
    public static Vector3 TpsHand; public static int TpsHandFrame = -1;

    TacticalMechanics tm; PlayerController pc; CharacterController cc; ThirdPersonCamera rig; WeaponController wc;
    LineRenderer arc; float pinSoundAt = -1; bool thrownThis, letGo;

    public float Len(Phase p) => p switch
    {
        Phase.Draw => quick ? QuickDrawT : DrawT,
        Phase.Pin => quick ? QuickPinT : PinT,
        Phase.Release => quick ? QuickRelT : RelT,
        Phase.Follow => quick ? 0.05f : FollowT,
        Phase.ReGrip => ReGripT,
        _ => 0f
    };
    /// <summary>0..1 through the phase (1 for the open-ended ones).</summary>
    public float U { get { float l = Len(phase); return l > 0f ? Mathf.Clamp01(phaseT / l) : 1f; } }
    /// <summary>Busy from the pin to the gun back in the hands: no weapon change, no fire.</summary>
    public bool Busy => phase == Phase.Pin || phase == Phase.Release || phase == Phase.Follow || quick && phase != Phase.None;
    /// <summary>A grenade is in his hand (shown in first and third person).</summary>
    public bool InHand => phase != Phase.None && !gone && phase != Phase.ReGrip;

    void Awake()
    {
        Me = this; tm = GetComponent<TacticalMechanics>(); pc = GetComponent<PlayerController>(); cc = GetComponent<CharacterController>();
        wc = GetComponent<WeaponController>();
    }
    void Set(Phase p)
    {
        phase = p; phaseT = 0f;
        // (lying down the arm comes over by GrenadeBody's own pose: up on the other elbow, the hand cocked above the shoulder)
    }
    /// <summary>The top of the cover in front of him, if it is above his throwing hand's line (crouched behind a wall): the
    /// hand comes up over it. -1: none.</summary>
    public float CoverTop(Vector3 hand, Vector3 fwd)
    {
        var mask = Physics.DefaultRaycastLayers; var q = QueryTriggerInteraction.Ignore;
        RaycastHit face = default; float best = 9f;
        foreach (var h in Physics.SphereCastAll(hand - fwd * 0.3f, 0.05f, fwd, 1.6f, mask, q)) if (!Mine(h.collider) && h.distance > 0f && h.distance < best) { best = h.distance; face = h; }      // (his own capsule is behind the start: skipped)
        if (best > 8f) return -1f;
        if (!Physics.Raycast(face.point + fwd * 0.1f + Vector3.up * 1.2f, Vector3.down, out var top, 1.6f, mask, q) || Mine(top.collider)) return -1f;
        return top.point.y > hand.y - 0.12f && top.point.y - transform.position.y < 1.7f ? top.point.y : -1f;
    }

    public void BeginDraw(int k) { kind = Mathf.Clamp(k, 0, 2); quick = false; under = false; pinOut = gone = false; WantBack = false; thrownThis = false; Set(Phase.Draw); }
    public void BeginQuick(int k) { letGo = true; kind = Mathf.Clamp(k, 0, 2); quick = true; under = false; pinOut = gone = false; WantBack = false; thrownThis = false; Set(Phase.Draw); }
    /// <summary>Put away (a weapon change, or before the release): a pin still in stays in; one pulled goes back in (he never
    /// let go of the spoon, so nothing is burning). Once the arm is coming through it is thrown.</summary>
    public void Stop() { if (phase == Phase.Release && !thrownThis) ThrowNow(); Set(Phase.None); pinOut = gone = false; quick = false; HideArc(); }

    /// <summary>Each frame while the grenade is out: the left button (overarm) and the right (underarm), held.</summary>
    public void Tick(bool lmb, bool rmb, float dt)
    {
        phaseT += dt;
        bool held = lmb || rmb;
        switch (phase)
        {
            case Phase.Draw: if (phaseT >= Len(Phase.Draw)) Set(quick ? Phase.Pin : Phase.Ready); if (phase == Phase.Pin) StartPin(); break;
            case Phase.Ready:
                if (held && tm && tm.Count(kind) > 0) { under = rmb && !lmb; letGo = false; Set(Phase.Pin); StartPin(); }
                break;
            case Phase.Pin:
                if (!pinOut && phaseT >= Len(Phase.Pin) * 0.3f && pinSoundAt < 0f) { pinSoundAt = Time.time; GrenadeAudio.Pin(transform.position + Vector3.up * 1.3f); }
                if (!pinOut && phaseT >= Len(Phase.Pin) * PinOutAt) { pinOut = true; LastPinAt = Time.time; }
                if (!held) letGo = true;                  // a click: thrown as soon as the pin is out
                if (phaseT >= Len(Phase.Pin)) { if (quick || letGo) { LastHoldToRelease = 0f; Set(Phase.Release); } else Set(Phase.Hold); }
                break;
            case Phase.Hold:
                if (!under && rmb && !lmb) under = true; else if (under && lmb) under = false;          // (the other button changes the throw)
                if (!held) { LastHoldToRelease = phaseT; Set(Phase.Release); }
                break;
            case Phase.Release:
                if (!thrownThis && phaseT >= Len(Phase.Release) * ReleaseAt) ThrowNow();
                if (phaseT >= Len(Phase.Release)) Set(Phase.Follow);
                break;
            case Phase.Follow:
                if (phaseT >= Len(Phase.Follow))
                {
                    if (!quick && tm && tm.Count(kind) > 0) { pinOut = gone = false; thrownThis = false; Set(Phase.Draw); wc?.View?.GrenadeReleased(false); }
                    else { Set(Phase.ReGrip); WantBack = true; }
                }
                break;
            case Phase.ReGrip: if (phaseT >= Len(Phase.ReGrip)) { Set(Phase.None); quick = false; } break;
        }
        if (phase == Phase.Hold && ShowArc) DrawArc(); else HideArc();
        // the head goes with the body: leaning into the cocked arm, then over with the throw (first person only)
        float side = wc && wc.View && wc.View.leftShoulder ? -1f : 1f, wr = 0f, wp = 0f;
        if (phase == Phase.Hold) { wr = under ? -1.2f : 2.4f; wp = under ? 1.2f : -0.8f; }
        else if (phase == Phase.Release) { float u = U; wr = Mathf.Lerp(under ? -1.2f : 2.4f, under ? 0.6f : -3f, Mathf.SmoothStep(0, 1, u)); wp = Mathf.Lerp(under ? 1.2f : -0.8f, under ? -0.6f : 1.6f, Mathf.SmoothStep(0, 1, u)); }
        else if (phase == Phase.Follow) { wr = under ? 0.6f : -3f; wp = under ? -0.6f : 1.6f; }
        if (!Fp) wr = wp = 0f;
        float kk = 1 - Mathf.Exp(-14f * dt);
        ThirdPersonCamera.ThrowRoll = Mathf.Lerp(ThirdPersonCamera.ThrowRoll, wr * side, kk);
        ThirdPersonCamera.ThrowPitch = Mathf.Lerp(ThirdPersonCamera.ThrowPitch, wp, kk);
    }
    void LateUpdate()
    {
        // (put away or done: the head comes back level)
        if (phase == Phase.None && (Mathf.Abs(ThirdPersonCamera.ThrowRoll) > 1e-3f || Mathf.Abs(ThirdPersonCamera.ThrowPitch) > 1e-3f))
        { float kk = 1 - Mathf.Exp(-10f * Time.deltaTime); ThirdPersonCamera.ThrowRoll = Mathf.Lerp(ThirdPersonCamera.ThrowRoll, 0, kk); ThirdPersonCamera.ThrowPitch = Mathf.Lerp(ThirdPersonCamera.ThrowPitch, 0, kk); }
    }
    void StartPin()
    {
        pinSoundAt = -1f;
        // (prone: GrenadeBody rolls him onto the other elbow and brings the arm over)
    }

    // ---- the throw itself ----
    Camera Cam => Camera.main;
    bool Fp => rig ? rig.firstPerson : (rig = FindFirstObjectByType<ThirdPersonCamera>()) && rig.firstPerson;
    Vector3 Eye()
    {
        var c = Cam; if (Fp && c) return c.transform.position;
        float h = pc && pc.prone ? 0.35f : pc && pc.crouch ? 1.05f : 1.6f;
        return transform.position + Vector3.up * h;
    }
    /// <summary>Where it leaves the hand and how fast, before the cover check.</summary>
    public void Release(out Vector3 from, out Vector3 vel)
    {
        var c = Cam; var f = c ? c.transform.forward : transform.forward; var r = c ? c.transform.right : transform.right;
        var fh = Vector3.ProjectOnPlane(f, Vector3.up); if (fh.sqrMagnitude < 1e-4f) fh = transform.forward; fh.Normalize();
        bool fromHand = !Fp && TpsHandFrame >= Time.frameCount - 1;
        LastSrc = fromHand ? "hand" : $"eye (fp {Fp}, hand frame {TpsHandFrame} now {Time.frameCount})";
        if (fromHand) from = TpsHand;
        else from = Eye() + r * 0.2f + (under ? -Vector3.up * 0.55f + fh * 0.35f : Vector3.up * 0.06f + fh * 0.12f);
        if (under) vel = fh * UnderSpeed + Vector3.up * (UnderUp + Mathf.Clamp(f.y, -0.2f, 0.5f) * 6f);
        else vel = f * OverSpeed + Vector3.up * OverUp;
        if (cc) vel += Vector3.ProjectOnPlane(cc.velocity, Vector3.up) * 0.6f;
        LastHand = from;
    }
    bool Mine(Collider c) => c && c.transform.root == transform.root;
    /// <summary>Not into the wall in front of his face: the release point clear of anything between it and the eye, and
    /// the first 1.5 m of the flight clear - else the hand comes up over the cover's edge, or the throw goes higher.</summary>
    public void Clear(ref Vector3 from, ref Vector3 vel)
    {
        LastWhy = "clear";
        var mask = Physics.DefaultRaycastLayers; var q = QueryTriggerInteraction.Ignore; var eye = Eye();
        var toHand = from - eye;
        foreach (var h in Physics.SphereCastAll(eye, 0.04f, toHand.normalized, toHand.magnitude, mask, q))
            if (!Mine(h.collider)) { from = eye + toHand.normalized * Mathf.Max(0.05f, h.distance - 0.06f); LastWhy = "the hand short of the wall"; break; }
        for (int i = 0; i < 4; i++)
        {
            bool hit = false; RaycastHit first = default; float best = 9f;
            foreach (var h in Physics.SphereCastAll(from, 0.05f, vel.normalized, 1.5f, mask, q)) if (!Mine(h.collider) && h.distance < best) { best = h.distance; first = h; hit = true; }
            if (!hit) return;
            var fh = Vector3.ProjectOnPlane(vel, Vector3.up).normalized;
            // the top of what is in front: down from over it
            if (Physics.Raycast(first.point + fh * 0.12f + Vector3.up * 1.3f, Vector3.down, out var top, 1.6f, mask, q) && !Mine(top.collider) && top.point.y - eye.y < 0.45f && top.point.y > from.y - 0.05f)
            {
                from = new Vector3(from.x, top.point.y + 0.16f, from.z) + fh * Mathf.Min(0.25f, Mathf.Max(0f, best - 0.05f));
                if (vel.y < 1.5f) vel.y = 1.5f + vel.y * 0.3f;          // (and a little up, over the edge)
                Lifted++; LastWhy = $"lifted over the cover's edge at {top.point.y - transform.position.y:F2} m";
            }
            else { vel += Vector3.up * 2.5f; LastWhy = "lobbed higher"; }
        }
    }
    void ThrowNow()
    {
        thrownThis = true;
        if (!tm || tm.Count(kind) <= 0) { gone = true; return; }
        Release(out var from, out var vel);
        float handY = from.y - transform.position.y;
        Clear(ref from, ref vel);
        LastSrc += $", the hand {handY:F2} m up";
        var go = tm.ThrowAt(kind, from, vel);
        gone = true; Thrown++; LastFrom = from; LastVel = vel;
        wc?.View?.GrenadeReleased(true);
        if (!go) return;
        GrenadeAudio.Whoosh(from); GrenadeAudio.Ping(from);
        Spoon(go.transform.position, vel, kind);
        Striker(go.transform);
    }

    // the spoon: off the side of the grenade as it leaves the hand, spinning away; it rings as it lands
    void Spoon(Vector3 at, Vector3 vel, int k)
    {
        var tmp = new GameObject("spoon source").transform;
        var g = GunFactory.Grenade(tmp, k); var sp = g.Find("Spoon");
        if (!sp) { Destroy(tmp.gameObject); return; }
        sp.SetParent(null, true); Destroy(tmp.gameObject);
        sp.name = "Spoon (flying)"; sp.gameObject.layer = 2; sp.position = at + Vector3.up * 0.03f;
        foreach (var r in sp.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        var bc = sp.gameObject.AddComponent<BoxCollider>();
        bc.size = Vector3.Max(bc.size, new Vector3(0.012f, 0.012f, 0.012f));
        if (cc) Physics.IgnoreCollision(bc, cc, true);
        var rb = sp.gameObject.AddComponent<Rigidbody>(); rb.mass = 0.02f; rb.linearDamping = 0.6f; rb.angularDamping = 0.2f;
        var side = Vector3.Cross(Vector3.up, vel).normalized;
        rb.linearVelocity = vel * 0.3f + side * Random.Range(1.6f, 2.6f) + Vector3.up * Random.Range(1.2f, 2.2f);
        rb.angularVelocity = Random.onUnitSphere * 30f;
        sp.gameObject.AddComponent<SpoonTink>();
        Destroy(sp.gameObject, 12f); Spoons++;
    }
    // the striker's little puff from the fuze as it lights
    void Striker(Transform g)
    {
        var o = new GameObject("fuze puff"); o.transform.SetParent(g, false); o.transform.localPosition = Vector3.zero;
        var ps = o.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main; m.duration = 0.5f; m.loop = false; m.startLifetime = 0.9f; m.startSpeed = 0.25f; m.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
        m.startColor = new Color(0.78f, 0.78f, 0.76f, 0.45f); m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 24; m.gravityModifier = -0.05f;
        var em = ps.emission; em.rateOverTime = 36f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.01f;
        var pr = o.GetComponent<ParticleSystemRenderer>(); pr.sharedMaterial = PuffMat();
        ps.Play(); Destroy(o, 2f);
    }
    static Material puffMat;
    static Material PuffMat()
    {
        if (puffMat) return puffMat;
        var t = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++) { float dx = (x + 0.5f) / 16f - 1, dy = (y + 0.5f) / 16f - 1, a = Mathf.Clamp01(1 - Mathf.Sqrt(dx * dx + dy * dy)); t.SetPixel(x, y, new Color(1, 1, 1, a * a)); }
        t.Apply(); puffMat = new Material(Rp.Fx) { mainTexture = t }; return puffMat;
    }

    // ---- the faint arc while he holds it: where it will go, to its first bounce ----
    void DrawArc()
    {
        if (!arc)
        {
            var o = new GameObject("grenade arc"); arc = o.AddComponent<LineRenderer>();
            arc.useWorldSpace = true; arc.widthMultiplier = 0.018f; arc.numCapVertices = 2; arc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; arc.receiveShadows = false;
            arc.material = new Material(Rp.Fx); arc.startColor = new Color(1f, 1f, 0.92f, 0.32f); arc.endColor = new Color(1f, 1f, 0.92f, 0.08f);
        }
        Release(out var p, out var v); Clear(ref p, ref v);
        var pts = new System.Collections.Generic.List<Vector3> { p }; int bounces = 0;
        for (int i = 0; i < 90 && bounces < 2; i++)
        {
            var nv = v + Physics.gravity * 0.035f; var np = p + (v + nv) * 0.5f * 0.035f;
            if (Physics.Linecast(p, np, out var h, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !Mine(h.collider))
            {
                pts.Add(h.point); bounces++; v = Vector3.Reflect(nv, h.normal) * 0.3f; p = h.point + h.normal * 0.02f;
                if (v.magnitude < 0.8f) break; continue;
            }
            p = np; v = nv; pts.Add(p);
        }
        arc.enabled = true; arc.positionCount = pts.Count; arc.SetPositions(pts.ToArray());
    }
    void HideArc() { if (arc && arc.enabled) arc.enabled = false; }
    void OnDisable() { HideArc(); }
}

// the spoon ringing on the ground, once or twice
public class SpoonTink : MonoBehaviour
{
    int n; float last;
    void OnCollisionEnter(Collision c)
    {
        if (n >= 3 || Time.time - last < 0.08f) return; n++; last = Time.time;
        GrenadeAudio.Tink(transform.position, Mathf.Clamp01(c.relativeVelocity.magnitude / 5f));
    }
}

// The grenade's own small sounds, made here rather than recorded: the pin's twist and pull, the spoon's ping as it
// flies, its tink on the ground, the arm's whoosh. Steel parts ring at a few kilohertz and die in a tenth of a second.
public static class GrenadeAudio
{
    static AudioClip pin, ping, tink, whoosh; const int Rate = 44100;
    static AudioClip Make(string name, float len, System.Func<float, System.Random, float> f)
    {
        int n = Mathf.CeilToInt(len * Rate); var d = new float[n]; var rnd = new System.Random(name.GetHashCode());
        for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(f(i / (float)Rate, rnd), -1f, 1f);
        var c = AudioClip.Create(name, n, 1, Rate, false); c.SetData(d, 0); return c;
    }
    static float N(System.Random r) => (float)(r.NextDouble() * 2 - 1);
    static void Init()
    {
        if (pin) return;
        // the twist (a short grind) and the pull (a click, the pin sliding out, a second click as it clears)
        float lp = 0f;
        pin = Make("grenade pin", 0.26f, (t, r) =>
        {
            float x = 0f;
            if (t < 0.07f) { lp += (N(r) - lp) * 0.35f; x += lp * 0.35f * Mathf.Sin(t / 0.07f * Mathf.PI); }
            if (t > 0.09f && t < 0.094f) x += N(r) * 0.9f;
            if (t > 0.095f && t < 0.2f) { float k = (t - 0.095f) / 0.105f; x += Mathf.Sin(2 * Mathf.PI * (2600f + 900f * k) * t) * 0.18f * (1 - k) + N(r) * 0.08f * (1 - k); }
            if (t > 0.2f && t < 0.205f) x += N(r) * 0.7f;
            if (t > 0.2f) x += Mathf.Sin(2 * Mathf.PI * 4100f * t) * 0.25f * Mathf.Exp(-(t - 0.2f) / 0.02f);
            return x;
        });
        // the spoon: a sharp steel ping, the partials of a thin strip
        ping = Make("grenade spoon ping", 0.55f, (t, r) =>
            (t < 0.003f ? N(r) * 0.8f : 0f) + Mathf.Sin(2 * Mathf.PI * 3150f * t) * 0.55f * Mathf.Exp(-t / 0.11f)
            + Mathf.Sin(2 * Mathf.PI * 5230f * t) * 0.3f * Mathf.Exp(-t / 0.06f) + Mathf.Sin(2 * Mathf.PI * 8020f * t) * 0.18f * Mathf.Exp(-t / 0.035f));
        tink = Make("grenade spoon tink", 0.16f, (t, r) =>
            (t < 0.002f ? N(r) * 0.6f : 0f) + Mathf.Sin(2 * Mathf.PI * 2380f * t) * 0.4f * Mathf.Exp(-t / 0.03f) + Mathf.Sin(2 * Mathf.PI * 4110f * t) * 0.25f * Mathf.Exp(-t / 0.02f));
        // the arm and the sleeve through the air
        float w = 0f;
        whoosh = Make("grenade throw whoosh", 0.32f, (t, r) => { float k = t / 0.32f, a = Mathf.Sin(k * Mathf.PI); a *= a; w += (N(r) - w) * (0.08f + 0.25f * a); return w * 0.9f * a; });
    }
    static AudioSource Src()
    {
        var o = new GameObject("grenade sound"); var s = o.AddComponent<AudioSource>();
        s.spatialBlend = 0.85f; s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 1f; s.maxDistance = 30f; s.dopplerLevel = 0f;
        return s;
    }
    static void Play(AudioClip c, Vector3 at, float vol)
    {
        Init(); if (!c) return; var s = Src(); s.transform.position = at; s.clip = c; s.volume = vol; s.pitch = Random.Range(0.96f, 1.04f); s.Play();
        Object.Destroy(s.gameObject, c.length + 0.1f); Played++;
    }
    public static int Played;
    public static void Pin(Vector3 at) { Init(); Play(pin, at, 0.75f); }
    public static void Ping(Vector3 at) { Init(); Play(ping, at, 0.8f); }
    public static void Tink(Vector3 at, float k) { Init(); Play(tink, at, 0.25f + 0.45f * k); }
    public static void Whoosh(Vector3 at) { Init(); Play(whoosh, at, 0.55f); }
}

// THE THROW IN THIRD PERSON (owner, 11 Dec 2026, the grenade brief): the same moment of GrenadeThrow on his body, after the
// body pose (PlayerBodyPose, 200) and before the gear (BodyGear, 600: the gun on its sling across the chest follows the
// coiled chest). Standing: the grenade drawn to the chest, the other hand's finger into the ring and the pull; held overarm
// the trunk coils 33 deg away from the target, the throwing hand cocked behind and above the shoulder, the other arm
// pointing at the target; the release unwinds the hips first, then the chest, the arm whips over and comes through
// across the body, the other arm pulled down to the chest. Underarm: the hand low by the hip, a short coil, swung through
// forward and up. Crouched, the cocked hand comes in tight and low (the compact throw over cover). Lying down the prone
// throw clip moves the arm (PlayerController.throwUntil) and the grenade stays in the hand. From the left shoulder it is
// the mirror: the left hand throws (as through his eyes: ViewModel.NadeSide).
[DefaultExecutionOrder(300)]
public class GrenadeBody : MonoBehaviour
{
    Animator anim; WeaponController wc; PlayerController pc; GrenadeThrow gt; ThirdPersonCamera rig;
    Transform[] arm = new Transform[2], fore = new Transform[2], hand = new Transform[2]; Transform chest, head, neck; Transform[] spine;
    Transform[][][] fing = new Transform[2][][];
    Transform nade, nadeModel, ring; int builtKind = -1; bool ringOff; Vector3 ringAt; float nadeR;
    float w, coil, coverLift; Vector3 tLocal, sLocal; bool init;
    public static float CoilNow, W, CostMs, LiftNow; public static Vector3 HandNow; public static string Debug = "";
    readonly System.Diagnostics.Stopwatch watch = new();

    void Start()
    {
        anim = GetComponentInChildren<Animator>(); wc = GetComponent<WeaponController>(); pc = GetComponent<PlayerController>(); gt = GetComponent<GrenadeThrow>();
        rig = FindFirstObjectByType<ThirdPersonCamera>();
        if (!anim) { enabled = false; return; }
        Transform B(HumanBodyBones b) => anim.GetBoneTransform(b);
        arm[0] = B(HumanBodyBones.RightUpperArm); fore[0] = B(HumanBodyBones.RightLowerArm); hand[0] = B(HumanBodyBones.RightHand);
        arm[1] = B(HumanBodyBones.LeftUpperArm); fore[1] = B(HumanBodyBones.LeftLowerArm); hand[1] = B(HumanBodyBones.LeftHand);
        chest = B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Chest); head = B(HumanBodyBones.Head); neck = B(HumanBodyBones.Neck);
        var sp = new System.Collections.Generic.List<Transform>();
        foreach (var b in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest }) { var t = B(b); if (t) sp.Add(t); }
        spine = sp.ToArray();
        HumanBodyBones[][] ids = {
            new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
            new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
            new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
            new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal },
            new[] { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal } };
        for (int h = 0; h < 2; h++)
        {
            fing[h] = new Transform[5][];
            for (int i = 0; i < 5; i++) { fing[h][i] = new Transform[3]; for (int j = 0; j < 3; j++) fing[h][i][j] = B(h == 0 ? ids[i][j] : (HumanBodyBones)((int)ids[i][j] - 15)); }
        }
    }

    void LateUpdate()
    {
        watch.Restart();
        try { Pose(); } finally { watch.Stop(); CostMs = Mathf.Lerp(CostMs, (float)watch.Elapsed.TotalMilliseconds, 0.1f); }
    }
    void Pose()
    {
        if (!gt || !wc || !arm[0] || !arm[1] || !hand[0] || !hand[1] || !chest) return;
        bool on = wc.GrenadeInHand && gt.phase != GrenadeThrow.Phase.None && !pc.Swimming;
        bool prone = pc.prone;
        w = Mathf.MoveTowards(w, on ? 1f : 0f, Time.deltaTime / (gt.quick ? 0.08f : 0.15f)); W = w;
        if (w < 0.001f) { init = false; Nade(on); return; }          // (lying down: the clip's arm, the grenade in its hand)
        float s = wc.View ? wc.View.NadeSide : 1; int th = s > 0 ? 0 : 1, sh = 1 - th;
        var cam = rig ? rig.GetComponent<Camera>() : Camera.main;
        var A = cam ? cam.transform.forward : transform.forward;
        var Fa = Vector3.ProjectOnPlane(A, Vector3.up); if (Fa.sqrMagnitude < 1e-4f) Fa = transform.forward; Fa.Normalize();
        var Ra = Vector3.Cross(Vector3.up, Fa); var U = Vector3.up;
        float u = gt.U; bool under = gt.under, crouch = pc.crouch;
        var ph = gt.phase;
        // ---- the coil of the trunk: the throwing shoulder back, then unwound from the hips up ----
        float c0 = under ? 16f : 33f, c1 = under ? -6f : -20f, coilWant = 0f;
        if (ph == GrenadeThrow.Phase.Pin) coilWant = 6f;
        else if (ph == GrenadeThrow.Phase.Hold) coilWant = c0;
        else if (ph == GrenadeThrow.Phase.Follow) coilWant = c1;
        if (ph != GrenadeThrow.Phase.Release) coil = Mathf.Lerp(coil, coilWant, 1 - Mathf.Exp(-12f * Time.deltaTime));
        int n = spine.Length; float total = 0f;
        for (int i = 0; i < n; i++)
        {
            float a = coil;
            if (ph == GrenadeThrow.Phase.Release) a = Mathf.Lerp(coil, c1, Mathf.SmoothStep(0, 1, Mathf.Clamp01((u - i * 0.14f) / 0.6f)));       // the hips first
            float d = a / Mathf.Max(1, n) * s * w; total += d;
            if (prone) spine[i].rotation = Quaternion.AngleAxis(d * 0.6f, Fa) * spine[i].rotation;          // lying down: rolled onto the other elbow, the throwing shoulder up
            else spine[i].rotation = Quaternion.AngleAxis(d, U) * spine[i].rotation;
        }
        if (ph == GrenadeThrow.Phase.Release && u >= 0.999f) coil = c1;
        CoilNow = total;
        if (head && !prone) head.rotation = Quaternion.AngleAxis(-total * 0.85f, U) * head.rotation;          // the eyes stay on the target
        // ---- the throwing hand ----
        var sT = arm[th].position; var sS = arm[sh].position; var C = chest.position;
        Vector3 ready = C + Fa * 0.30f + Ra * (s * 0.03f) - U * 0.07f;
        Vector3 pouch = C + Fa * 0.16f + Ra * (s * 0.13f) - U * 0.3f;
        Vector3 pin = C + Fa * 0.32f - U * 0.05f;
        Vector3 over = crouch ? sT + U * 0.05f - Fa * 0.08f + Ra * (s * 0.12f) : sT + U * 0.1f - Fa * 0.14f + Ra * (s * 0.1f);
        Vector3 low = sT - U * 0.55f - Fa * 0.16f + Ra * (s * 0.12f);
        Vector3 relO = sT + U * (crouch ? 0.1f : 0.16f) + Fa * 0.38f, endO = sT - U * 0.38f + Fa * 0.3f - Ra * (s * 0.28f);
        Vector3 relU = sT - U * 0.36f + Fa * 0.46f, endU = sT - U * 0.08f + Fa * 0.55f;
        // crouched behind cover: the hand comes up over its top edge (the compact throw over a wall - the grenade leaves from the
        // hand, above the edge, never from inside the concrete; the other arm points over it)
        float liftWant = 0f;
        if (crouch && (ph == GrenadeThrow.Phase.Pin || ph == GrenadeThrow.Phase.Hold || ph == GrenadeThrow.Phase.Release))
        { float top = gt.CoverTop(sT, Fa); if (top > 0f) liftWant = Mathf.Clamp(top + 0.2f - (sT.y + 0.05f), 0f, 0.45f); }
        coverLift = Mathf.Lerp(coverLift, liftWant, 1 - Mathf.Exp(-10f * Time.deltaTime)); LiftNow = coverLift;
        over += U * coverLift; relO += U * coverLift; endO += U * (coverLift * 0.5f);
        if (prone)
        {
            // lying down (TC 3-23.30's prone throw): up on the other elbow, the grenade cocked above and behind the throwing
            // shoulder, thrown over the head - it leaves the hand half a metre off the ground, never along it. Overarm only.
            ready = C + Fa * 0.22f + Ra * (s * 0.05f) - U * 0.02f; pouch = ready - U * 0.08f; pin = ready - Ra * (s * 0.03f);
            over = sT + U * 0.34f - Fa * 0.1f + Ra * (s * 0.05f); low = over;
            relO = sT + U * 0.34f + Fa * 0.38f; endO = sT + U * 0.1f + Fa * 0.5f - Ra * (s * 0.15f); relU = relO; endU = endO;
            under = false;
        }
        Vector3 tW; Vector3 pole = Ra * (s * 0.6f) - U - Fa * 0.2f; Vector3 fingers = -Ra * s + Fa * 0.6f;
        switch (ph)
        {
            case GrenadeThrow.Phase.Draw: tW = Vector3.Lerp(pouch, ready, Mathf.SmoothStep(0, 1, u)); break;
            case GrenadeThrow.Phase.Pin: tW = Vector3.Lerp(ready, pin, Mathf.SmoothStep(0, 1, u / 0.3f)); break;
            case GrenadeThrow.Phase.Hold:
                tW = under ? low : over; pole = under ? Ra * (s * 0.4f) - U - Fa * 0.3f : Ra * s + U * 0.2f - Fa * 0.3f; fingers = under ? -U * 0.6f + Fa : U + Fa * 0.2f; break;
            case GrenadeThrow.Phase.Release:
                {
                    Vector3 a0 = under ? low : over, a1 = under ? relU : relO, a2 = under ? endU : endO;
                    tW = u < 0.45f ? Vector3.Lerp(a0, a1, Mathf.SmoothStep(0, 1, u / 0.45f)) : Vector3.Lerp(a1, a2, Mathf.SmoothStep(0, 1, (u - 0.45f) / 0.55f));
                    pole = under ? Ra * (s * 0.4f) - U - Fa * 0.2f : Ra * s + U * 0.1f - Fa * 0.2f; fingers = under ? Fa + U * 0.3f : Fa + U * (0.6f - u); break;
                }
            case GrenadeThrow.Phase.Follow: tW = under ? endU : endO; pole = Ra * s - U * 0.5f; fingers = Fa - U * 0.4f; break;
            default: tW = ready; break;
        }
        // (kept in the chest's frame and eased, so a change of phase or of view never jumps)
        var tL = chest.InverseTransformPoint(tW);
        float kk = !init ? 1f : 1 - Mathf.Exp(-(ph == GrenadeThrow.Phase.Release ? 60f : 22f) * Time.deltaTime);
        tLocal = Vector3.Lerp(tLocal, tL, kk);
        tW = chest.TransformPoint(tLocal);
        TwoBone(arm[th], fore[th], hand[th], Vector3.Lerp(hand[th].position, tW, w), pole);
        Turn(hand[th], fingers, w, th);
        Curl(th, gt.InHand ? 0.62f : 0.15f, w, 0.55f);
        // ---- the other hand ----
        Vector3 sW = ready - U * 0.07f - Ra * (s * 0.1f); Vector3 sPole = -Ra * (s * 0.7f) - U - Fa * 0.1f; Vector3 sFing = Ra * s + Fa * 0.4f; float sc = 0.55f, idx = 0.55f;
        if (ph == GrenadeThrow.Phase.Pin)
        {
            var rp = ring ? ring.position : pin;
            if (!gt.pinOut) { sW = rp - (rp - sS).normalized * 0.085f; idx = Mathf.Lerp(0.2f, 0.75f, Mathf.Clamp01((u - 0.25f) / 0.12f)); sFing = (rp - sS).normalized; }
            else { sW = pin - Ra * (s * 0.24f) - U * 0.02f; idx = 0.75f; }
        }
        else if (ph == GrenadeThrow.Phase.Hold || ph == GrenadeThrow.Phase.Release && u < 0.25f)
        {
            sW = prone ? sS + Fa * 0.32f - U * 0.12f - Ra * (s * 0.05f) : under ? sS - U * 0.3f + Fa * 0.25f - Ra * (s * 0.15f) : sS + A * 0.55f - U * 0.02f + U * (coverLift * 0.9f);          // (prone: the other forearm on the ground, the elbow under him)
            sFing = under ? Fa - U * 0.4f : A; idx = under ? 0.3f : 0.05f; sc = 0.75f;
            sPole = -Ra * (s * 0.5f) - U;
        }
        else if (ph == GrenadeThrow.Phase.Release || ph == GrenadeThrow.Phase.Follow) { sW = C + Fa * 0.16f - Ra * (s * 0.12f) - U * 0.14f; sFing = Ra * s + Fa * 0.3f; sc = 0.7f; idx = 0.7f; }
        var sL = chest.InverseTransformPoint(sW);
        sLocal = Vector3.Lerp(sLocal, sL, !init ? 1f : 1 - Mathf.Exp(-(ph == GrenadeThrow.Phase.Pin ? 30f : 18f) * Time.deltaTime));
        sW = chest.TransformPoint(sLocal); init = true;
        TwoBone(arm[sh], fore[sh], hand[sh], Vector3.Lerp(hand[sh].position, sW, w), sPole);
        Turn(hand[sh], sFing, w * 0.8f, sh);
        Curl(sh, sc, w, idx);
        HandNow = hand[th].position;
        Nade(on);          // (the grenade in the hand where the arm has now put it - and the release point with it)
        Debug = $"{ph} u {u:F2} coil {total:F0} hand {Vector3.Distance(hand[th].position, tW) * 100:F1} cm off";
    }
    // the grenade in his hand (fuze out of the top of the fist, the spoon to the palm, the ring to the other hand)
    void Nade(bool on)
    {
        int kind = gt.kind;
        bool rebuild = on && (kind != builtKind || !nade || ringOff && gt.phase == GrenadeThrow.Phase.Draw);
        if (rebuild)
        {
            if (nade) Destroy(nade.gameObject); if (ring && ringOff) Destroy(ring.gameObject);
            nade = new GameObject("Grenade in his hand").transform; nade.SetParent(transform, false);
            nadeModel = GunFactory.Grenade(nade, kind); ring = nadeModel.Find("PinRing"); ringAt = GunFactory.RingAt; nadeR = GunFactory.BodyR; ringOff = false; builtKind = kind;
        }
        if (!nade) return;
        bool show = on && gt.InHand;
        if (nade.gameObject.activeSelf != show) nade.gameObject.SetActive(show);
        if (ring && ringOff && !on) { Destroy(ring.gameObject); ring = null; }
        var cast = wc.BodyHidden ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
        foreach (var r in nade.GetComponentsInChildren<Renderer>()) if (r.shadowCastingMode != cast) r.shadowCastingMode = cast;
        if (ring && ringOff) foreach (var r in ring.GetComponentsInChildren<Renderer>()) if (r.shadowCastingMode != cast) r.shadowCastingMode = cast;
        if (!show) return;
        float s = wc.View ? wc.View.NadeSide : 1; int th = s > 0 ? 0 : 1, sh = 1 - th;
        var hd = hand[th]; var mid = fing[th][1][0]; var ix = fing[th][0][0]; var lt = fing[th][3][0]; if (!hd || !mid || !ix || !lt) return;
        var fd = (mid.position - hd.position); float fl = fd.magnitude; fd /= Mathf.Max(1e-4f, fl);
        var across = (ix.position - lt.position).normalized;
        var tip = fing[th][1][2] ? fing[th][1][2].position : mid.position + fd * 0.03f;
        var palm = Vector3.ProjectOnPlane(tip - mid.position, fd); palm = palm.sqrMagnitude > 1e-6f ? palm.normalized : Vector3.Cross(fd, across) * s;
        // the body in the curl of the fingers, against the palm
        var at = mid.position + palm * (nadeR + 0.01f) - fd * 0.005f + (kind0(builtKind) ? Vector3.zero : across * 0.018f);
        var q = Quaternion.LookRotation(across, -palm);
        var ringDir = q * Vector3.left; float mir = Vector3.Dot(ringDir, arm[sh].position - at) >= 0 ? 1f : -1f;
        nadeModel.SetPositionAndRotation(at, q); nadeModel.localScale = new Vector3(mir, 1, 1);
        GrenadeThrow.TpsHand = at; GrenadeThrow.TpsHandFrame = Time.frameCount;
        // the pin out: the ring on the other hand's index finger
        var f = fing[sh][0][2] ? fing[sh][0][2] : fing[sh][0][1];
        if (ring && !ringOff && gt.pinOut && f)
        {
            var rw = nadeModel.TransformPoint(ringAt); ring.SetParent(f, true); ring.position += f.position - rw; ringOff = true;
        }
    }
    static bool kind0(int k) => k == 0;
    // the hand's fingers turned toward a direction (the wrist bends)
    void Turn(Transform hd, Vector3 want, float k, int h)
    {
        var mid = fing[h][1][0]; if (!mid || want.sqrMagnitude < 1e-6f) return;
        var cur = mid.position - hd.position; var q = Quaternion.FromToRotation(cur, want.normalized);
        // (a wrist bends 70 deg at most from the forearm's line)
        var fl = hd.position - fore[h].position; float ang = Vector3.Angle(fl, q * cur);
        if (ang > 70f) q = Quaternion.Slerp(Quaternion.identity, q, Mathf.Clamp01(1f - (ang - 70f) / Mathf.Max(1f, Vector3.Angle(cur, want))));
        hd.rotation = Quaternion.Slerp(Quaternion.identity, q, k * 0.8f) * hd.rotation;
    }
    // the fingers closed (c), the index on its own (idx: 0 straight, pointing)
    void Curl(int h, float c, float k, float idx)
    {
        var hd = hand[h]; var mid = fing[h][1][0]; var ix = fing[h][0][0]; var lt = fing[h][3][0]; if (!hd || !mid || !ix || !lt || k < 0.01f) return;
        Vector3 ax = (ix.position - lt.position).normalized, f0 = (mid.position - hd.position).normalized;
        float sgn = h == 0 ? -1f : 1f;
        float[] bend = { 60f, 75f, 45f };
        for (int i = 0; i < 4; i++)
        {
            float ci = i == 0 ? idx : c;
            for (int j = 0; j < 3; j++) { var b = fing[h][i][j]; if (!b) break; b.rotation = Quaternion.AngleAxis(bend[j] * ci * k * sgn * SignFix(h), ax) * b.rotation; }
        }
        var t0 = fing[h][4][0]; var t1 = fing[h][4][1];
        if (t0 && t1) t1.rotation = Quaternion.AngleAxis(25f * c * k * sgn * SignFix(h), f0) * t1.rotation;
    }
    // which way round closes the hand: found once, on the bones themselves (the tip goes toward the palm)
    float[] signFix = { 0, 0 };
    float SignFix(int h)
    {
        if (signFix[h] != 0) return signFix[h];
        var hd = hand[h]; var p = fing[h][1][0]; var d = fing[h][1][2]; var ix = fing[h][0][0]; var lt = fing[h][3][0];
        if (!hd || !p || !d || !ix || !lt) return 1;
        Vector3 ax = (ix.position - lt.position).normalized, f0 = (p.position - hd.position).normalized;
        var palm = Vector3.Cross(f0, ax) * (h == 0 ? 1 : -1);          // the view-model arms' rule (ViewModel.Curl)
        float sgn = h == 0 ? -1f : 1f;
        var before = p.rotation; p.rotation = Quaternion.AngleAxis(30f * sgn, ax) * before; float plus = Vector3.Dot(d.position - p.position, palm);
        p.rotation = Quaternion.AngleAxis(-30f * sgn, ax) * before; float minus = Vector3.Dot(d.position - p.position, palm); p.rotation = before;
        signFix[h] = plus >= minus ? 1 : -1; return signFix[h];
    }
    static void TwoBone(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole)
    {
        Vector3 pa = a.position, pb = b.position;
        float l1 = (pb - pa).magnitude, l2 = (c.position - pb).magnitude;
        var toT = target - pa;
        float dist = Mathf.Clamp(toT.magnitude, Mathf.Abs(l1 - l2) + 1e-3f, l1 + l2 - 1e-3f);
        var dir = toT.normalized;
        float cosA = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2 * l1 * dist), -1, 1);
        var perp = pole - dir * Vector3.Dot(pole, dir); if (perp.sqrMagnitude < 1e-6f) perp = Vector3.down; perp.Normalize();
        var elbow = pa + dir * (l1 * cosA) + perp * (l1 * Mathf.Sqrt(1 - cosA * cosA));
        var hand = pa + dir * dist;
        a.rotation = Quaternion.FromToRotation(pb - pa, elbow - pa) * a.rotation;
        b.rotation = Quaternion.FromToRotation(c.position - b.position, hand - elbow) * b.rotation;
    }
}
