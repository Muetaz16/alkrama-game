using System.Collections.Generic;
using UnityEngine;

// The slings of his long guns, a strap of coyote webbing for each, drawn as a thin ribbon rebuilt every frame (a few
// dozen vertices each, no physics):
//   - in his hands    the sling hangs slack under the gun's left side, from the butt swivel to the front one
//   - on his back     it goes round him: from the front swivel up over the shoulder, across the plate carrier to the
//                     other hip, round his side and back to the butt (the machine gun over the right shoulder, a second
//                     gun over the left, its strap laid on top of the first where they cross)
//   - hung in front   (the opening scene) both swivels go up to his shoulders and round the back of his neck
// Where the strap lies on him is measured once from his own skinned mesh (the plate carrier, the pouches, his shoulders),
// his arms left out, plus a margin; each point is then kept on the bone under it (the chest, the hips), so it bends with
// him. BodyGear says where each gun is; this runs right after it.
[DefaultExecutionOrder(610)]
public class Slings : MonoBehaviour
{
    public const float Width = 0.036f, Margin = 0.009f;          // snug 9 mm webbing clearance on carrier & shoulders
    /// <summary>For the probes: the strap's section and its hardware.</summary>
    public static string LookInfo = "";
    public static int Shown { get; private set; }               // for the probes: straps drawn this frame
    public static bool Measured { get; private set; }
    public static string BakeReport { get; private set; } = "not yet";

    BodyGear gear; WeaponController wc; Transform chest, hips, shoulderL, shoulderR; Animator anim;
    // THE SAME STRAPS ON THE MAN ON SHOW (owner, 10 Dec 2026: "the slings on the man on show are off"): a mirror is this
    // laid on another copy of him - CharacterPreview's - with the measure of the source (his front, back and shoulders,
    // in his bones' frames, are the same body) and every bone and gun of the source swapped for the copy's, so each
    // strap is laid on the copy as it stands, at ease or at the ready, not on the player as the stage poses him.
    Slings src; System.Func<Transform, Transform> map; bool mirrored;
    Transform GunFor(int s) => src ? map(src.wc.GunFor(s)) : wc.GunFor(s);
    int WhereOf(int s) => src && src.gear ? src.gear.Where[s] : gear ? gear.Where[s] : BodyGear.InHand;
    bool IsMeasured => src ? mirrored : Measured;
    public static Slings Mirror(Slings source, GameObject on, System.Func<Transform, Transform> mapTo)
    {
        if (!source || !on) return null;
        var m = on.AddComponent<Slings>(); m.src = source; m.map = t => t ? mapTo(t) : null;
        m.anim = on.GetComponentInChildren<Animator>();
        m.chest = m.map(source.chest); m.hips = m.map(source.hips); m.shoulderL = m.map(source.shoulderL); m.shoulderR = m.map(source.shoulderR);
        m.mat = source.mat;
        for (int s = 0; s < 5; s++)
        {
            if (s == 2) continue;
            var go = new GameObject("Sling " + s); go.transform.SetParent(on.transform, false); go.layer = on.layer;
            var st = new Strap { mf = go.AddComponent<MeshFilter>(), mr = go.AddComponent<MeshRenderer>(), mesh = new Mesh { name = "Sling " + s + " (on show)" } };
            st.mesh.MarkDynamic(); st.mf.sharedMesh = st.mesh; st.mr.sharedMaterial = m.mat; st.mr.enabled = false;
            st.mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes; st.mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            m.straps[s] = st;
        }
        return m;
    }
    void TakeMeasure()
    {
        gFront = src.gFront; gBack = src.gBack; gTop = src.gTop; gLeft = src.gLeft; gRight = src.gRight;
        bodyRot = src.bodyRot; chestRest = src.chestRest; hipsRest = src.hipsRest; shRestL = src.shRestL; shRestR = src.shRestR;
        origin = src.origin; hipsOrigin = src.hipsOrigin; shOriginL = src.shOriginL; shOriginR = src.shOriginR;
        OnHim[] M(OnHim[] a) { if (a == null) return null; var o = new OnHim[a.Length]; for (int i = 0; i < a.Length; i++) o[i] = new OnHim { bone = map(a[i].bone), local = a[i].local }; return o; }
        backRight = M(src.backRight); backLeft = M(src.backLeft); hung = M(src.hung);
        ready = M(src.ReadyRoute());          // (laid out in the player's own frame and bones, then put on the copy's - made in the copy's frame from the player's measure it hung 1.5 m off)
        mirrored = true;
    }
    /// <summary>A mirror's straps drawn this frame (for the probe).</summary>
    public int ShownHere { get; private set; }
    /// <summary>A mirror: how its straps are drawn (layer, shadows, which slot to leave out - the gun posed apart).</summary>
    public int Skip = -1; public UnityEngine.Rendering.ShadowCastingMode MirrorShadows = UnityEngine.Rendering.ShadowCastingMode.On;
    Material mat; int bakeAt;

    // one strap
    class Strap { public Transform gun; public MeshFilter mf; public MeshRenderer mr; public Mesh mesh; public int key = int.MinValue; public Vector3 c, half; public float len; public readonly List<Vector3> pts = new(); public List<Vector3> path = new(); }
    readonly Strap[] straps = new Strap[5];

    // points on him for each way of carrying: (bone, offset in the bone's frame)
    struct OnHim { public Transform bone; public Vector3 local; public Vector3 At => bone.TransformPoint(local); }
    OnHim[] backRight, backLeft, hung, ready;

    public void Init(BodyGear g, WeaponController w, Transform chestBone)
    {
        gear = g; wc = w; chest = chestBone;
        anim = GetComponentInChildren<Animator>();
        hips = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Hips) : null;
        shoulderL = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.LeftShoulder) : null;
        shoulderR = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightShoulder) : null;
        mat = Rp.Lit("Sling webbing", new Color(0.30f, 0.245f, 0.17f), 0f, 0.12f);
        for (int s = 0; s < 5; s++)
        {
            if (s == 2) continue;      // the knife has none
            var go = new GameObject("Sling " + s); go.transform.SetParent(transform, false);
            var st = new Strap { mf = go.AddComponent<MeshFilter>(), mr = go.AddComponent<MeshRenderer>(), mesh = new Mesh { name = "Sling " + s } };
            st.mesh.MarkDynamic(); st.mf.sharedMesh = st.mesh; st.mr.sharedMaterial = mat; st.mr.enabled = false;
            st.mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes; st.mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            straps[s] = st;
        }
        bakeAt = Time.frameCount + 12;     // after his stature and his first poses
    }

    void LateUpdate() { if (!src) Tick(); }          // (a mirror is ticked by whoever poses its copy, after the pose)
    public void Tick()
    {
        if (src)
        {
            ShownHere = 0;
            src.Camo();          // keep mirrored preview slings synced immediately when uniform camo changes
            if (!mirrored && Measured && src.backRight != null) TakeMeasure();
            if (!mirrored || !chest) { foreach (var st in straps) if (st != null && st.mr.enabled) st.mr.enabled = false; return; }
        }
        else
        {
            Shown = 0;
            if (!gear || !wc || !chest) return;
            if (!Measured && Time.frameCount >= bakeAt) Measure();
            if (!Measured) { foreach (var st in straps) if (st != null && st.mr.enabled) st.mr.enabled = false; return; }
            Camo();
        }
        Renderer body = null;
        if (anim) foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>()) { body = r; break; }
        for (int s = 0; s < 5; s++)
        {
            var st = straps[s]; if (st == null) continue;
            var g = GunFor(s); int where = WhereOf(s);
            // Show BOTH primary front rifle sling AND secondary back-weapon sling cleanly in Preview & Gameplay!
            bool show = IsMeasured && s != Skip && g && g.gameObject.activeInHierarchy && where != BodyGear.NotOn && Path(st, g, where);
            if (show)
            {
                Ribbon(st, where);
                if (src) { st.mr.shadowCastingMode = MirrorShadows; if (st.mr.gameObject.layer != gameObject.layer) st.mr.gameObject.layer = gameObject.layer; ShownHere++; }
                else { if (body) { st.mr.shadowCastingMode = wc.BodyHidden ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : body.shadowCastingMode;      /* (16 Dec 2026: swimming in first person, the straps of the rifle on his back stood in front of his eyes) */ if (st.mr.gameObject.layer != body.gameObject.layer) st.mr.gameObject.layer = body.gameObject.layer; } Shown++; }
            }
            if (st.mr.enabled != show) st.mr.enabled = show;
        }
    }

    // ---- the path of one strap, in world space ----
    bool Path(Strap st, Transform g, int where)
    {
        int key = g.childCount > 0 ? g.GetChild(0).GetHashCode() ^ g.childCount : 0;
        if (key != st.key) { st.key = key; BodyGear.MeasureLocal(g, out st.c, out var size); var sc = g.lossyScale; st.len = size.z; st.half = new Vector3(size.x / Mathf.Max(1e-4f, sc.x), size.y / Mathf.Max(1e-4f, sc.y), size.z / Mathf.Max(1e-4f, sc.z)) * 0.5f; }
        if (st.len < 0.1f) return false;
        // the swivels on the gun's left (-x) side: the front one a third of the way up from the middle, the rear one near the butt
        float side = st.half.x + 0.006f / Mathf.Max(0.01f, g.lossyScale.x);
        // in his hands the front swivel is well forward (it hangs under the handguard); on him it is the upper one, at
        // the middle of the gun, so the strap goes from it straight over his shoulder and not up past his head
        Vector3 front = g.TransformPoint(st.c + new Vector3(-side, -st.half.y * 0.25f, st.half.z * (where == BodyGear.InHand ? 0.62f : 0.22f)));
        Vector3 rear = g.TransformPoint(st.c + new Vector3(-side, -st.half.y * 0.30f, -st.half.z * 0.84f));
        var p = st.pts; p.Clear();
        if (where == BodyGear.InHand && src && ReadyStrapOnly && ready != null && ready.Length > 0 && ready[0].bone)
        {
            front = g.TransformPoint(st.c + new Vector3(-side, -st.half.y * 0.25f, st.half.z * 0.30f));          // (the swivel half way up the handguard, behind his support hand)
            p.Add(front); foreach (var q in ready) { if (!q.bone) return false; p.Add(q.At); } p.Add(rear);
            st.path = CatmullRom(p, 5); Clear(st.path, 1, false); HugSurface(st.path); return true;
        }
        if (where == BodyGear.InHand)
        {
            // cinched up along the gun's left side, as it is carried in a fight (Dec 2026: it hung slack under the gun as a
            // 16 cm arc - down past his thigh when he ran and swinging under the muzzle when he aimed). It lies high
            // on the left side, above where the support hand takes the handguard, with only a centimetre of give.
            var a = g.TransformPoint(st.c + new Vector3(-side, st.half.y * 0.12f, -st.half.z * 0.62f));    // the rear swivel ahead of the butt plate, which is in his shoulder
            var b = g.TransformPoint(st.c + new Vector3(-side, st.half.y * 0.12f, st.half.z * 0.55f));
            var outw = -g.right;
            for (int i = 0; i <= 12; i++) { float t = i / 12f; p.Add(Vector3.Lerp(a, b, t) + Vector3.down * 0.01f * 4f * t * (1 - t) + outw * 0.004f * 4f * t * (1 - t)); }
            Clear(p, 1); st.path = p; return true;
        }
        OnHim[] body = where == BodyGear.BackFirst ? backRight : where == BodyGear.BackSecond ? backLeft : hung;
        if (body == null) return false;
        p.Add(front);
        for (int k = 0; k < body.Length; k++)
        {
            if (!body[k].bone) return false;
            var at = body[k].At;
            // on his back: a swivel higher than the point on his upper back goes straight to his shoulder
            // (Dec 2026: the gun carried higher put it level with his head, and down to that point and up again over
            // his shoulder the strap stood up behind him as a loop)
            // (blended in over the first 5 cm, so it never jumps)
            if (k == 0 && where != BodyGear.Hung && body.Length > 1 && body[1].bone)
            {
                float above = Mathf.Clamp01(Vector3.Dot(front - at, chest.rotation * chestRest * Vector3.up) / 0.05f);
                at = Vector3.Lerp(at, Vector3.Lerp(front, body[1].At, 0.5f), above);
            }
            p.Add(at);
        }
        p.Add(rear);
        // every point but the two swivels on the gun is kept out of him (Dec 2026: the first and last five, the stretch
        // from each swivel, were left alone - with the gun carried higher the one from the front swivel dipped 5 cm into
        // his upper back and kinked out again, and stood up behind his shoulder as a loop)
        // On preview in ready pose, keep back-weapon sling hugging the carrier/shoulders snugly UNDER crossed forearms
        st.path = CatmullRom(p, 5); Clear(st.path, 1, !(src && ReadyStrapOnly)); if (src) HugSurface(st.path); return true;
    }

    // the strap kept off his front and back as he moves: each point (but the ends on the gun) in the frame of the bone
    // under it as it was measured, pushed out to the surface measured there plus the margin (Dec 2026: half of it
    // left the strap 0.7 cm into the carrier where his shoulders roll forward of the pose it was measured in)
    string ThighInfo(Vector3 p)
    {
        var ul = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg); var ll = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg); if (!ul || !ll) return "";
        Vector3 a = ul.position, ab = ll.position - a; float t = Vector3.Dot(p - a, ab) / ab.sqrMagnitude; var d = p - (a + ab * t); var hp = transform.InverseTransformPoint(a); var kp = transform.InverseTransformPoint(ll.position);
        return $"; left thigh: {t:F2} of the way down it, {d.magnitude * 100f:F1} cm from its bone, hip ({hp.x:F2},{hp.y:F2},{hp.z:F2}) knee ({kp.x:F2},{kp.y:F2},{kp.z:F2})";
    }
    void Clear(List<Vector3> path, int ends, bool armsToo = true)
    {
        if (gFront == null) return;
        // his upper arms are not in the measure (they move): each is a tapered capsule from the shoulder joint to the
        // elbow - 7.5 cm round the deltoid, 5 at the elbow - and a strap inside one is lifted out of it along his chest's
        // up (Dec 2026: straight up in the world, it drove the strap into his chest when he leaned forward to run), and
        // that before the strap is laid on his front and back, so those have the last word (pushed out sideways, it was driven in against his neck)
        Vector3 up = (chest.rotation * chestRest) * Vector3.up; Vector3 back = (chest.rotation * chestRest) * Vector3.back;
        if (armsToo && anim && anim.isHuman)          // (not for the strap across his chest at the ready: his arms are in front of it, and lifted out round them it stood off him)
            for (int sd = 0; sd < 2; sd++)
            {
                var ua = anim.GetBoneTransform(sd == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var la = anim.GetBoneTransform(sd == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                if (!ua || !la) continue;
                Vector3 a = ua.position, b = la.position; var ab = b - a; float l2 = Mathf.Max(1e-4f, ab.sqrMagnitude);
                for (int i = ends; i < path.Count - ends; i++)
                {
                    float t = Mathf.Clamp01(Vector3.Dot(path[i] - a, ab) / l2); var c = a + ab * t;
                    float r = Mathf.Lerp(0.092f, 0.05f, t) + Margin * 0.5f; var d = path[i] - c;      // (9 cm at the shoulder: the pad on it; at 7.5 the strap was 2 cm inside it when the firing elbow is drawn back to his ribs)
                    if (d.sqrMagnitude < r * r)
                    {
                        // (a point behind the arm goes out backwards, not up over it: lifted, the strap stood up behind his shoulder as an arc)
                        var dir = Vector3.Dot(d, back) > 0.02f ? back : up;
                        float du = Vector3.Dot(d, dir); path[i] += dir * (-du + Mathf.Sqrt(Mathf.Max(0, du * du - d.sqrMagnitude + r * r)));
                    }
                }
            }
        // his thighs swing forward of where they were measured when he steps and runs: the top half of each, from the hip
        // joint down (9 cm round, 8 half way to the knee), pushes the strap round his hip straight out from the bone
        // (Dec 2026: 1.3-1.9 cm into the left thigh in a stride)
        void Thighs()
        {
        if (anim && anim.isHuman)
            for (int sd = 0; sd < 2; sd++)
            {
                var ul = anim.GetBoneTransform(sd == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg); var ll = anim.GetBoneTransform(sd == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                if (!ul || !ll) continue;
                Vector3 a = ul.position, ab = (ll.position - a) * 0.68f /* (two thirds of it, Dec 2026: at half, the strap points 17 cm under the hip joint on a stride were past its end and not pushed at all) */; float l2 = Mathf.Max(1e-4f, ab.sqrMagnitude);
                for (int i = ends; i < path.Count - ends; i++)
                {
                    // and round the ball of the hip joint above it (Dec 2026: with the knife out and his feet apart the
                    // strap round his right hip, above where the thigh began, was 1.6 cm into it)
                    float t = Vector3.Dot(path[i] - a, ab) / l2; if (t < -0.4f || t > 1f) continue;
                    t = Mathf.Max(0f, t);
                    var d = path[i] - (a + ab * t); float fb = Mathf.SmoothStep(0, 1, (Mathf.Abs(Vector3.Dot(d.normalized, transform.forward)) - 0.4f) / 0.4f); /* measured Dec 2026: just under the hip joint his buttock and the front of his thigh stand 14.1-14.3 cm from the bone, the side of his hip 12 - a round 12.6 left the back gun's strap 2-10 mm into them on every stride */ float r = Mathf.Lerp(Mathf.Lerp(0.126f, 0.110f, t), Mathf.Lerp(0.158f, 0.112f, t), fb) + Margin * 0.5f;        // (+8 mm, Dec 2026: on the stride and the sprint one strap point was still 1-6 mm into his left hip and thigh)      // (owner, Dec 2026: walking, 1.4 cm into the pocket on his left thigh - the trouser and its pocket stand 2 cm off the leg)
                    if (d.sqrMagnitude < r * r && d.sqrMagnitude > 1e-6f) path[i] = a + ab * t + d.normalized * r;
                }
            }
        }
        Thighs();
        var cr = chest.rotation * chestRest; Quaternion hr = hips ? hips.rotation * hipsRest : cr;
        Vector3 ho = hips ? hips.TransformPoint(hipsOrigin) : chest.position;
        for (int i = ends; i < path.Count - ends; i++)
        {
            var q = Quaternion.Inverse(cr) * (path[i] - chest.position);
            bool low = q.y < -0.16f && hips;
            var p = path[i];
            if (low) Lay(ref p, hr, ho, true); else Lay(ref p, cr, chest.position, false);
            // the band just above his belt: the bottom of the carrier and the pouches on the belt hang on his hips, and
            // when he leans to run they come forward of the chest's frame (Dec 2026: 1.4 cm into him) - laid on them
            // in the hips' frame too
            if (!low && hips && q.y < 0.02f) Lay(ref p, hr, ho, true);
            // over his shoulders: the carrier's shoulder pads hang half on the collarbone, and roll forward and up with
            // it (Dec 2026: 3.3 cm into the left pad with the knife drawn) - laid on them in the collarbone's frame too
            var sh = q.x > 0 ? shoulderR : shoulderL;
            if (!low && sh && q.y > 0.05f && Mathf.Abs(q.x) > 0.09f)
            {
                var rest = q.x > 0 ? shRestR : shRestL; var at = q.x > 0 ? shOriginR : shOriginL;
                // round the back of his neck never let down below where it lies on the chest's measure (Dec 2026: with the collarbones a little
                // down and forward the strap round the back of his neck sank 1 mm into the collar)
                var before = p; Lay(ref p, sh.rotation * rest, sh.TransformPoint(at), false);
                float drop = Vector3.Dot(before - p, cr * Vector3.up); if (drop > 0f && Mathf.Abs(q.x) < 0.15f) p += cr * Vector3.up * drop;    // on the collar only: out on the pads the collarbone's frame has the last word
            }
            path[i] = p;
        }
        // and once more after the strap is laid on his hips: that measure is of him standing, and on a stride it laid the
        // strap back 4-6 mm into the pocket of the thigh that had swung out of it (Dec 2026) - the moving thigh has the last word
        Thighs();
    }

    // one point laid on him as measured, in the frame (rot, o) of a bone that moves with that part of him
    void Lay(ref Vector3 p, Quaternion rot, Vector3 o, bool low)
    {
        var q = Quaternion.Inverse(rot) * (p - o);
        // on top of a shoulder: laid on it, never pushed off it to the front or back - lifted out of it, and brought down
        // onto it from up to 8 cm above (Dec 2026: rounding the back of his shoulder from the swivel the strap stood
        // 5 cm off it; a sling under the gun's weight lies on the shoulder)
        if (!low && Mathf.Abs(q.x) > 0.09f && q.y > -0.05f)
        {
            float top = gTop.Out(q.x, q.z, float.MinValue, 0.02f);
            if (top != float.MinValue)
            {
                bool onTop = Mathf.Abs(q.z) < 0.06f && q.y > top - 0.035f, above = Mathf.Abs(q.z) < 0.12f && q.y > top + Margin && q.y < top + 0.08f;
                if (onTop || above) { if (Mathf.Abs(q.y - (top + Margin)) > 1e-4f && (q.y < top + Margin || above)) { q.y = top + Margin; p = o + rot * q; } return; }
            }
        }
        if (Mathf.Abs(q.x) > 0.235f) return;               // his sides: the measured points hold there (the shoulder pads reach 23 cm out)
        if (OnSurface(ref q)) p = o + rot * q;
    }

    // a point in the body frame of the measure pushed out onto his front or back, plus the margin; false if it was clear
    bool OnSurface(ref Vector3 q)
    {
        if (q.z > 0) { float f = gFront.At(q.x, q.y, 0.17f, 0.02f) + Margin; if (q.z >= f) return false; q.z = f; }
        else { float b = gBack.At(q.x, q.y, 0.15f, 0.02f) + Margin; if (-q.z >= b) return false; q.z = -b; }
        return true;
    }

    static List<Vector3> CatmullRom(List<Vector3> c, int per)
    {
        var o = new List<Vector3>(c.Count * per);
        for (int i = 0; i < c.Count - 1; i++)
        {
            Vector3 p0 = c[Mathf.Max(0, i - 1)], p1 = c[i], p2 = c[i + 1], p3 = c[Mathf.Min(c.Count - 1, i + 2)];
            for (int k = 0; k < per; k++)
            {
                float t = k / (float)per, t2 = t * t, t3 = t2 * t;
                o.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
            }
        }
        o.Add(c[c.Count - 1]);
        return o;
    }

    // ---- the ribbon: flat webbing, both faces ----
    readonly List<Vector3> v = new(), nrm = new(); readonly List<int> tri = new(); readonly List<Vector2> uv = new();
    // THE STRAP IN HIS UNIFORM'S CAMOUFLAGE (owner, 10 Dec 2026: "the sling in the camo of the uniform he wears - desert,
    // M81, forest - and it changes with it"). Each is a strip cut from that uniform's own sheet, woven, its edges bound and
    // stitched (Resources/HeroOutfits/sling_*.png, 64 x 384: 3.4 cm across, 20.4 cm along before it repeats). The other
    // uniforms keep the plain coyote webbing.
    public const float CamoRepeat = 0.204f;
    int camoKind = -99; public static string CamoOn = "plain";
    void Camo()
    {
        int k = HeroRoster.Uniform; if (k == camoKind || !mat) return; camoKind = k;
        string n = k == SoldierUniform.Hero ? "sling_desert" : k == SoldierUniform.Woodland ? "sling_m81" : k == SoldierUniform.Forest ? "sling_forest" : null;
        var t = n != null ? Resources.Load<Texture2D>("HeroOutfits/" + n) : null;
        var c = t ? Color.white : new Color(0.30f, 0.245f, 0.17f);
        mat.SetTexture("_BaseMap", t); mat.mainTexture = t; mat.SetColor("_BaseColor", c); mat.SetColor("_Color", c);
        CamoOn = t ? n : "plain";
    }
    void Ribbon(Strap st, int where)
    {
        var path = st.path; int n = path.Count; v.Clear(); nrm.Clear(); tri.Clear(); uv.Clear(); float run = 0f; fW.Clear(); fN.Clear(); fT.Clear(); fRun.Clear();
        var g = st.gun = GunFor(System.Array.IndexOf(straps, st));
        Vector3 axisA = hips ? hips.position : chest.position - transform.up * 0.4f, axisB = chest.position + transform.up * 0.25f;
        // the webbing lies flat on what it goes round: its face looks away from the middle of its own loop (Dec 2026: it
        // looked away from his spine, so over the corner of his shoulder it stood on edge - a slab 3 cm proud of his back
        // that folded over itself at the top, the 'arc' behind his right shoulder)
        Vector3 mid = chest.position; if (where != BodyGear.InHand && st.pts.Count > 2) { mid = Vector3.zero; for (int k = 1; k < st.pts.Count - 1; k++) mid += st.pts[k]; mid /= st.pts.Count - 2; }
        Vector3 prevW = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            var tan = (path[Mathf.Min(n - 1, i + 1)] - path[Mathf.Max(0, i - 1)]).normalized;
            Vector3 outw;
            if (where == BodyGear.InHand) outw = -g.right;
            else { var q = Vector3.Lerp(ClosestOnSegment(axisA, axisB, path[i]), mid, 0.85f); outw = path[i] - q; if (outw.sqrMagnitude < 1e-6f) outw = transform.forward; }
            // the width across the strap carried on from the point before: where the strap turns round his hip and runs
            // almost straight out from the middle of its loop, the cross of the two swung over and the webbing folded
            // into a point standing off his left hip (owner, 8 Dec 2026). Kept on the same side as the last one, and
            // where the cross is short (the two nearly in line) the last one is carried on, turned square to the strap
            var c = Vector3.Cross(tan, outw); float cl = c.magnitude;
            Vector3 w = cl > 1e-4f ? c / cl : Vector3.Cross(tan, Vector3.up).normalized;
            if (i > 0)
            {
                if (Vector3.Dot(w, prevW) < 0) w = -w;
                var carried = (prevW - tan * Vector3.Dot(prevW, tan)).normalized;
                float trust = Mathf.Clamp01((cl / Mathf.Max(1e-4f, outw.magnitude) - 0.2f) / 0.5f);   // sine of the angle between them: below 0.2 all carried, above 0.7 all its own
                if (carried.sqrMagnitude > 0.5f) w = Vector3.Slerp(carried, w, trust).normalized;
            }
            if (w.sqrMagnitude < 0.5f) w = Vector3.Cross(tan, Vector3.up).normalized;
            prevW = w;
            var nn = Vector3.Cross(w, tan).normalized;
            if (Vector3.Dot(nn, outw) < 0) nn = -nn;
            // (the heads-and-sling brief, 11 Dec 2026: "no twist" - the across direction turns at most 9 degrees from one point
            //  to the next, carried along the strap as a frame is transported; the strap lies flat where it can, never spins)
            if (i > 0 && fW.Count > 0)
            {
                var pw = (fW[i - 1] - tan * Vector3.Dot(fW[i - 1], tan)).normalized;
                if (pw.sqrMagnitude > 0.5f) { float ang = Vector3.Angle(pw, w); if (ang > MaxTwist) { w = Vector3.Slerp(pw, w, MaxTwist / ang).normalized; nn = Vector3.Cross(w, tan).normalized; if (Vector3.Dot(nn, outw) < 0) nn = -nn; } }
            }
            prevW = w; fW.Add(w); fN.Add(nn); fT.Add(tan);
            if (i > 0) run += Vector3.Distance(path[i], path[i - 1]);
            fRun.Add(run);
        }
        // THE STRAP AS WEBBING, NOT A LINE (owner, 11 Dec 2026, the heads-and-sling brief: "a padded two-point tactical sling, 3.6 cm
        // wide, a 4.8 cm pad over the shoulder, 4 mm thick with soft bevelled edges, QD swivels at the gun's two points and a
        // tri-glide"). It was a ribbon 1.5 mm thick: seen edge on over the shoulder it was a thread. Now a section of webbing
        // 3.6 cm x 4 mm with its four edges bevelled 1 mm, drawn whole along the strap; on him (not in his hands) the 16 cm over
        // his shoulder - the strap's highest stretch - widens to a 4.8 cm pad, 6 mm thick, eased in and out over 4 cm. At each
        // end, on the gun, a QD swivel (a dark steel loop round the strap and the cup it turns in); a quarter of the way along,
        // the tri-glide that sets its length. The strap in the uniform's own camo sheet; the steel a second, dark material.
        int hiAt = 0; for (int i = 1; i < n; i++) if (path[i].y > path[hiAt].y) hiAt = i;
        bool padded = where != BodyGear.InHand && n > 6;
        var sec = new List<(Vector2 p, Vector2 nrm, float u)>();
        for (int i = 0; i < n; i++)
        {
            float d = padded ? Mathf.Abs(fRun[i] - fRun[hiAt]) : 99f; float pad = 1f - Mathf.Clamp01((d - 0.08f) / 0.04f); pad = pad * pad * (3 - 2 * pad);
            float hw = Mathf.Lerp(Width, PadWidth, pad) * 0.5f, ht = Mathf.Lerp(Thick, PadThick, pad) * 0.5f, ch = Bevel;
            Section(sec, hw, ht, ch);
            var o = path[i] + fN[i] * (ht - Thick * 0.5f + 0.0008f);          // (it lies on what it goes round: the pad stands off by its own thickness)
            foreach (var (sp, sn, su) in sec)
            {
                v.Add(transform.InverseTransformPoint(o + fW[i] * sp.x + fN[i] * sp.y));
                nrm.Add(transform.InverseTransformDirection((fW[i] * sn.x + fN[i] * sn.y).normalized));
                uv.Add(new Vector2(su, fRun[i] / CamoRepeat));
            }
        }
        int S = sec.Count;
        for (int i = 0; i < n - 1; i++)
            for (int k = 0; k < S; k += 2)
            {
                int a = i * S + k, b = a + 1, c = a + S, d = b + S;
                tri.Add(a); tri.Add(c); tri.Add(b); tri.Add(b); tri.Add(c); tri.Add(d);
            }
        // the two ends closed
        foreach (int i in new[] { 0, n - 1 })
        {
            int b0 = v.Count; var cap = (i == 0 ? -fT[i] : fT[i]);
            float hw = Width * 0.5f, ht = Thick * 0.5f;
            foreach (var q in new[] { new Vector2(-hw, -ht), new Vector2(hw, -ht), new Vector2(hw, ht), new Vector2(-hw, ht) })
            { v.Add(transform.InverseTransformPoint(path[i] + fN[i] * 0.0008f + fW[i] * q.x + fN[i] * q.y)); nrm.Add(transform.InverseTransformDirection(cap)); uv.Add(new Vector2(0.5f, fRun[i] / CamoRepeat)); }
            bool flip = Vector3.Dot(Vector3.Cross(fW[i], fN[i]), cap) < 0;
            if (!flip) { tri.Add(b0); tri.Add(b0 + 1); tri.Add(b0 + 2); tri.Add(b0); tri.Add(b0 + 2); tri.Add(b0 + 3); }
            else { tri.Add(b0); tri.Add(b0 + 2); tri.Add(b0 + 1); tri.Add(b0); tri.Add(b0 + 3); tri.Add(b0 + 2); }
        }
        // the steel: a QD swivel at each end, the tri-glide a quarter along
        hw0.Clear(); htri.Clear(); hNrm.Clear();
        for (int e = 0; e < 2; e++)
        {
            int i = e == 0 ? 0 : n - 1, j = e == 0 ? Mathf.Min(n - 1, 1) : Mathf.Max(0, n - 2);
            var at = path[i] + (path[j] - path[i]).normalized * 0.012f;
            Box(at, fW[i], fT[i], fN[i], new Vector3(Width * 0.5f + 0.003f, 0.006f, Thick * 0.5f + 0.0025f), true);      // the loop round the webbing
            Box(path[i] + fN[i] * 0.001f, fW[i], fT[i], fN[i], new Vector3(0.006f, 0.006f, 0.007f), false);                 // the cup it turns in
        }
        if (n > 8)
        {
            int gi = Mathf.Clamp(Mathf.RoundToInt(n * 0.25f), 2, n - 3);
            Box(path[gi] + fN[gi] * (Thick * 0.5f + 0.0008f), fW[gi], fT[gi], fN[gi], new Vector3(Width * 0.5f + 0.0035f, 0.0065f, Thick * 0.5f + 0.0018f), true);
        }
        var m = st.mesh; m.Clear(); m.subMeshCount = 2;
        int strapVerts = v.Count; v.AddRange(hw0); nrm.AddRange(hNrm); for (int k = 0; k < hw0.Count; k++) uv.Add(Vector2.zero);
        for (int k = 0; k < htri.Count; k++) htri[k] += strapVerts;
        if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(v); m.SetNormals(nrm); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.SetTriangles(htri, 1); m.RecalculateBounds();
        if (st.mr.sharedMaterials.Length != 2 || st.mr.sharedMaterials[0] != mat) st.mr.sharedMaterials = new[] { mat, Steel };
        LookInfo = $"webbing {Width * 1000:F0} x {Thick * 1000:F0} mm bevelled {Bevel * 1000:F0} mm, pad {PadWidth * 1000:F0} x {PadThick * 1000:F0} mm ({(padded ? "over the shoulder" : "none in his hands")}), twist at most {MaxTwist:F0} deg a point, 2 QD swivels{(n > 8 ? " and a tri-glide" : "")}, {v.Count} points";
    }
    public const float Thick = 0.004f, PadWidth = 0.048f, PadThick = 0.006f, Bevel = 0.001f, MaxTwist = 9f;
    readonly List<Vector3> fW = new(), fN = new(), fT = new(), hw0 = new(), hNrm = new(); readonly List<float> fRun = new(); readonly List<int> htri = new();
    static Material steel;
    static Material Steel => steel ? steel : steel = Rp.Lit("Sling steel", new Color(0.06f, 0.06f, 0.065f), 0.35f, 0.32f);
    // the section, round from the outer face: (position across and through, its normal, u across the sheet); pairs of points, each pair one flat face
    static void Section(List<(Vector2 p, Vector2 nrm, float u)> o, float hw, float ht, float ch)
    {
        o.Clear();
        void F(Vector2 a, Vector2 b, float ua, float ub) { var e = b - a; var nm = new Vector2(e.y, -e.x).normalized; o.Add((a, nm, ua)); o.Add((b, nm, ub)); }
        Vector2 P(float x, float y) => new Vector2(x, y);
        F(P(-hw + ch, ht), P(hw - ch, ht), 0.02f, 0.98f);            // the outer face
        F(P(hw - ch, ht), P(hw, ht - ch), 0.98f, 1f);
        F(P(hw, ht - ch), P(hw, -ht + ch), 1f, 1f);                  // the edge (its binding)
        F(P(hw, -ht + ch), P(hw - ch, -ht), 1f, 0.98f);
        F(P(hw - ch, -ht), P(-hw + ch, -ht), 0.98f, 0.02f);          // the inner face
        F(P(-hw + ch, -ht), P(-hw, -ht + ch), 0.02f, 0f);
        F(P(-hw, -ht + ch), P(-hw, ht - ch), 0f, 0f);
        F(P(-hw, ht - ch), P(-hw + ch, ht), 0f, 0.02f);
    }
    // a steel box (a loop round the strap when 'open': its four sides, its two ends - where the webbing runs through - left open)
    void Box(Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, Vector3 h, bool open)
    {
        var faces = new[] { (ax, h.x, ay, h.y, az, h.z), (-ax, h.x, ay, h.y, az, h.z), (az, h.z, ax, h.x, ay, h.y), (-az, h.z, ax, h.x, ay, h.y), (ay, h.y, az, h.z, ax, h.x), (-ay, h.y, az, h.z, ax, h.x) };
        for (int f = 0; f < 6; f++)
        {
            if (open && f >= 4) continue;
            var (nA, dn, uA, du, vA, dv) = faces[f];
            var fc = c + nA * dn; int b0 = hw0.Count;
            var u = uA * du; var w2 = vA * dv;
            hw0.Add(transform.InverseTransformPoint(fc - u - w2)); hw0.Add(transform.InverseTransformPoint(fc + u - w2)); hw0.Add(transform.InverseTransformPoint(fc + u + w2)); hw0.Add(transform.InverseTransformPoint(fc - u + w2));
            var ln = transform.InverseTransformDirection(nA); for (int k = 0; k < 4; k++) hNrm.Add(ln);
            // wound so the face looks along nA (Unity: clockwise seen from the front)
            bool ccw = Vector3.Dot(Vector3.Cross(u, w2), nA) > 0;
            if (ccw) { htri.Add(b0); htri.Add(b0 + 2); htri.Add(b0 + 1); htri.Add(b0); htri.Add(b0 + 3); htri.Add(b0 + 2); }
            else { htri.Add(b0); htri.Add(b0 + 1); htri.Add(b0 + 2); htri.Add(b0); htri.Add(b0 + 2); htri.Add(b0 + 3); }
        }
    }

    static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
    {
        var ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)); return a + ab * t;
    }

    // ---- where the strap lies on him, measured once from his skinned mesh ----
    const float Cell = 0.02f;
    class Grid
    {
        readonly Dictionary<long, float> max = new();
        static long K(float a, float b) => ((long)Mathf.FloorToInt(a / Cell) << 32) ^ (uint)Mathf.FloorToInt(b / Cell);
        public void Add(float a, float b, float d) { var k = K(a, b); if (!max.TryGetValue(k, out var m) || d > m) max[k] = d; }
        public int Count => max.Count;
        // the highest surface within 'r' of (a,b), or the fallback when nothing of him is there
        public float At(float a, float b, float fallback, float r = 0.04f)
        {
            float best = float.MinValue; int c = Mathf.CeilToInt(r / Cell);
            int ia = Mathf.FloorToInt(a / Cell), ib = Mathf.FloorToInt(b / Cell);
            for (int i = -c; i <= c; i++) for (int j = -c; j <= c; j++) if (max.TryGetValue(((long)(ia + i) << 32) ^ (uint)(ib + j), out var m) && m > best) best = m;
            return best == float.MinValue ? fallback : best;
        }
        // the same, but only from the middle outwards (a is across him): over a shoulder, the highest of the pad under it and
        // beyond, never the carrier's collar a few centimetres in from it (Dec 2026: the cells either side took in the
        // collar's edge, 4-6 cm higher than the pad, and on his left - where the cells fall the other way - the strap
        // stood up off the pad beside his head)
        public float Out(float a, float b, float fallback, float r = 0.02f)
        {
            float best = float.MinValue; int c = Mathf.CeilToInt(r / Cell);
            int ia = Mathf.FloorToInt(a / Cell), ib = Mathf.FloorToInt(b / Cell);
            for (int i = -c; i <= c; i++)
            {
                if (Mathf.Abs(a) > 0.15f && Mathf.Abs((ia + i + 0.5f) * Cell) < Mathf.Abs(a) - Cell * 0.5f) continue;    // out past the collar (to 17 cm) only: round the back of his neck it is the collar that is under the strap
                for (int j = -c; j <= c; j++) if (max.TryGetValue(((long)(ia + i) << 32) ^ (uint)(ib + j), out var m) && m > best) best = m;
            }
            return best == float.MinValue ? fallback : best;
        }
    }
    Grid gFront, gBack, gTop, gLeft, gRight;
    Quaternion bodyRot, chestRest, hipsRest, shRestL, shRestR; Vector3 origin, hipsOrigin, shOriginL, shOriginR;

    int bakeTries;
    void Measure()
    {
        gFront = new Grid(); gBack = new Grid(); gTop = new Grid(); gLeft = new Grid(); gRight = new Grid();
        bodyRot = transform.rotation; origin = chest.position; var inv = Quaternion.Inverse(bodyRot);
        chestRest = Quaternion.Inverse(chest.rotation) * bodyRot;
        if (hips) { hipsRest = Quaternion.Inverse(hips.rotation) * bodyRot; hipsOrigin = hips.InverseTransformPoint(origin); }
        if (shoulderL) { shRestL = Quaternion.Inverse(shoulderL.rotation) * bodyRot; shOriginL = shoulderL.InverseTransformPoint(origin); }
        if (shoulderR) { shRestR = Quaternion.Inverse(shoulderR.rotation) * bodyRot; shOriginR = shoulderR.InverseTransformPoint(origin); }
        var arms = new HashSet<Transform>(); var neck = new HashSet<Transform>();
        if (anim && anim.isHuman)
        {
            foreach (var hb in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm })
            { var t = anim.GetBoneTransform(hb); if (t) foreach (var c in t.GetComponentsInChildren<Transform>(true)) arms.Add(c); }
            var nb = anim.GetBoneTransform(HumanBodyBones.Neck); if (!nb) nb = anim.GetBoneTransform(HumanBodyBones.Head);
            if (nb) foreach (var c in nb.GetComponentsInChildren<Transform>(true)) neck.Add(c);
        }
        float tallR = float.MinValue, tallL = float.MinValue;
        int used = 0, skipped = 0, hidden = 0; var baked = new Mesh();
        if (anim)
            foreach (var smr in anim.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var sm = smr.sharedMesh; if (!sm || smr.name.StartsWith("Head ")) continue;          // (not the worn head: its bust's shoulders and T-shirt lie inside his shirt, 12 Dec 2026)
                smr.BakeMesh(baked, true); var vs = baked.vertices; var ns = baked.normals;
                BoneWeight[] bw = sm.isReadable ? sm.boneWeights : null; var bones = smr.bones;
                var drawn = Drawn(sm); var folded = Folded(smr);
                var toWorld = smr.transform.localToWorldMatrix;
                for (int i = 0; i < vs.Length; i++)
                {
                    if (drawn != null && i < drawn.Length && !drawn[i]) { hidden++; continue; }
                    if (folded != null && i < folded.Length && folded[i]) { hidden++; continue; }
                    bool ofNeck = false;
                    if (bw != null && bw.Length == vs.Length)
                    {
                        int bi = bw[i].boneIndex0;
                        if (bi >= 0 && bi < bones.Length && bones[bi] && arms.Contains(bones[bi])) { skipped++; continue; }
                        ofNeck = bi >= 0 && bi < bones.Length && bones[bi] && neck.Contains(bones[bi]);
                    }
                    var q = inv * (toWorld.MultiplyPoint3x4(vs[i]) - origin);    // x right, y up, z forward, from the chest
                    gFront.Add(q.x, q.y, q.z); gBack.Add(q.x, q.y, -q.z);
                    // his shoulders, with the carrier's collar and shoulder pads on them: everything above the chest but
                    // his neck and head (by the bone they hang on). Dec 2026: this was cut off 26 cm above the chest,
                    // under the top of the collar and the pads, and the strap over the shoulder went 4-7 cm into them.
                    // (and only a surface that faces up: the inside of a shell over his shoulder, drawn one-sided and so
                    // never seen, lay 6-9 cm above the pad and held the strap up off it - Dec 2026)
                    bool facesUp = ns.Length != vs.Length || (inv * toWorld.MultiplyVector(ns[i])).y > 0f;
                    if (q.y > -0.05f && q.y < 0.45f && Mathf.Abs(q.x) > 0.09f && !ofNeck && facesUp)
                    {
                        gTop.Add(q.x, q.z, q.y);
                        if (Mathf.Abs(q.z) < 0.06f && Mathf.Abs(q.x) < 0.2f) { if (q.x > 0) tallR = Mathf.Max(tallR, q.y); else tallL = Mathf.Max(tallL, q.y); }
                    }
                    gRight.Add(q.y, q.z, q.x); gLeft.Add(q.y, q.z, -q.x);
                    used++;
                }
            }
        Destroy(baked);
        // measured in whatever pose he is in at the time: a shrug, a reach or a lean then stays in it for good (Dec 2026:
        // baked as his left arm came round, the left shoulder measured 17 cm low and the strap over it was lost in the
        // air beside him) - taken only when both shoulders stand as high as each other, else again a few frames on
        bakeTries++;
        // and only standing: his chest at its height over his feet, not bent over (a crouch or a stoop tips the measure too)
        // (a forward lean of the stance with the rifle up, 7 deg over the spine, he holds all the time: allowed)
        bool upright = origin.y - transform.position.y > 0.6f * PlayerBodyPose.Height && Vector3.Angle(chest.position - (hips ? hips.position : transform.position), transform.up) < 15f;
        if ((tallR < 0.3f || tallL < 0.3f || Mathf.Abs(tallR - tallL) > 0.03f || !upright) && bakeTries < 60) { bakeAt = Time.frameCount + 10; BakeReport = $"try {bakeTries}: shoulders +{tallR:F2} right, +{tallL:F2} left"; return; }
        Measured = true;
        BakeReport = $"{used} vertices of him, {skipped} of his arms left out, {hidden} in no triangle, try {bakeTries}; front {gFront.Count} cells, top {gTop.Count}; chest at {origin.y:F2} m, shoulders up to +{tallR:F2} right, +{tallL:F2} left";
        backRight = Around(+1, 0f); backLeft = Around(-1, 0.012f); hung = Hung();
    }

    // the vertices his mesh draws: the player's body keeps the soldier's whole vertex list, but the helmet, the mask and
    // the sci-fi shoulder armour are taken off it by their triangles alone (PlayerBody) - measured, those unseen pads
    // laid the strap 10 cm above his shoulder (Dec 2026)
    static readonly Dictionary<Mesh, bool[]> drawnOf = new();
    // (12 Dec 2026: the body's own head, folded by HeadOff into a thin line up the neck's axis to the crown when a hero's head
    //  is worn, is no surface of his: measured and laid on as one, the straps hugged a line in the air over his shoulder and the
    //  probe called a strap 9 cm off him "1 cm")
    static readonly Dictionary<Mesh, bool[]> foldedOf = new();
    static bool[] Folded(SkinnedMeshRenderer smr)
    {
        var sm = smr.sharedMesh; int off = sm ? sm.GetBlendShapeIndex("HeadOff") : -1; if (off < 0 || smr.GetBlendShapeWeight(off) < 50f || !sm.isReadable) return null;
        if (!foldedOf.TryGetValue(sm, out var f))
        {
            var d = new Vector3[sm.vertexCount]; sm.GetBlendShapeFrameVertices(off, sm.GetBlendShapeFrameCount(off) - 1, d, null, null);
            f = new bool[d.Length]; for (int i = 0; i < d.Length; i++) f[i] = d[i].sqrMagnitude > 0.02f * 0.02f; foldedOf[sm] = f;
        }
        return f;
    }
    // (12 Dec 2026, THE FRAME: SkinnedMeshRenderer.BakeMesh(m, true) gives the points in the renderer's own scaled space - they
    //  go to the world by its localToWorldMatrix, scale and all. They were taken there by its position and rotation alone, and
    //  with the hero's body at 0.936 every surface measured was 7% larger about his feet: his shoulders 10 cm over themselves,
    //  the straps laid over them standing in the air. What follows was written before that was found:)
    // (12 Dec 2026: on the man on show at the ready a few of the body's vertices by the left shoulder - v51783, v50313, the top of
    //  his trapezius, 1.46 m in the bind pose - are baked 17-19 cm up beside his neck, behind the strap, where nothing of him is
    //  drawn; the strap was laid on them and stood up behind his ear. Nothing of his body or carrier is more than 4 cm over his
    //  neck's joint and 9 cm out from it: such points are not his surface, for the strap or its measure)
    static bool Stray(Animator an, Vector3 w)
    {
        var nk = an && an.isHuman ? an.GetBoneTransform(HumanBodyBones.Neck) : null; if (!nk) return false;
        var up = an.transform.up; var q = w - nk.position; float h = Vector3.Dot(q, up);
        return h > 0.035f;          // (and his body's own neck, unfolded inside the hero's - v46766 at 1.64 m: his shoulders and the carrier's pads are no higher than 2 cm over the neck's joint)
    }
    static int SubOf(Mesh sm, int v) { if (!sm.isReadable) return -1; for (int k = 0; k < sm.subMeshCount; k++) { var d = sm.GetSubMesh(k); if (v >= d.firstVertex && v < d.firstVertex + d.vertexCount) return k; } return -1; }
    static float FoldOf(SkinnedMeshRenderer smr, int v)
    {
        var sm = smr.sharedMesh; int off = sm ? sm.GetBlendShapeIndex("HeadOff") : -1; if (off < 0 || !sm.isReadable) return -1f;
        var d = new Vector3[sm.vertexCount]; sm.GetBlendShapeFrameVertices(off, sm.GetBlendShapeFrameCount(off) - 1, d, null, null); return d[v].magnitude * smr.GetBlendShapeWeight(off) / 100f;
    }
    static bool[] Drawn(Mesh sm)
    {
        if (!sm.isReadable) return null;
        if (drawnOf.TryGetValue(sm, out var d)) return d;
        d = new bool[sm.vertexCount];
        for (int k = 0; k < sm.subMeshCount; k++) foreach (var t in sm.GetTriangles(k)) d[t] = true;
        drawnOf[sm] = d; return d;
    }

    // a point on him in the body frame of the measure -> world, then kept on the bone under it
    OnHim Pin(Vector3 q) => Pin(q, false);
    OnHim Pin(Vector3 q, bool chestOnly)
    {
        var w = origin + bodyRot * q;
        var bone = q.y < -0.16f && hips ? hips : chest;
        // over a shoulder and down to the top of the chest: on the collarbone, which the carrier's shoulder and collar
        // hang on - when he runs and pumps his arms they roll forward and up, and a strap held by the chest was left
        // 4-5 cm inside them (Dec 2026)
        var sh = q.x > 0 ? shoulderR : shoulderL;
        if (!chestOnly && sh && q.y > 0.06f && Mathf.Abs(q.x) > 0.06f) bone = sh;          // (not at the ready: his arms forward roll the shoulder bone up, and a strap held by it rose to his cheek)
        return new OnHim { bone = bone, local = bone.InverseTransformPoint(w) };
    }
    Vector3 Front(float r, float u, float extra) => new(r, u, gFront.At(r, u, 0.17f) + Margin + extra);
    Vector3 Back(float r, float u, float extra) => new(r, u, -(gBack.At(r, u, 0.15f) + Margin + extra));
    Vector3 Top(float r, float f, float extra) => new(r, gTop.Out(r, f, 0.2f, 0.02f) + Margin + extra, f);
    // half way round the front corner of his hip, from the point on his front to the one on his side: out on the arc
    // between them (owner, 8 Dec 2026: with nothing there the strap turned square round his hip, a corner standing off it)
    static Vector3 Corner(Vector3 front, Vector3 side) => new(side.x * 0.85f, (front.y + side.y) * 0.5f, front.z * 0.70f);
    Vector3 Side(float s, float u, float f, float extra) => new(s * ((s > 0 ? gRight : gLeft).At(u, f, 0.18f) + Margin + extra), u, f);

    // the gun on his back, muzzle over the shoulder on side s: the strap over that shoulder, across the carrier to the
    // other hip, round his side to the butt
    OnHim[] Around(float s, float extra)
    {
        var pts = new List<Vector3>
        {
            // over the shoulder pad, outboard of the carrier's raised collar: the collar stands 35-39 cm over his chest
            // out to 17 cm from his middle, the pad 31-33 cm from 19 to 21 (Dec 2026: at 10-14 cm out the strap went
            // into the collar's edge as his shoulders moved, at 16.5 it rode on top of the collar, 5 cm over the pad)
            Back(0.16f * s, 0.12f, extra),
            Top(0.20f * s, -0.03f, extra),
            Front(0.15f * s, 0.09f, extra),
            // across the plate carrier and round its lower edge, not across his shirt and belt (owner, 8 Dec 2026: "nothing
            // on the waist" - as in his picture, the shirt from the carrier down to the belt clear; before, the strap
            // crossed the shirt to the other hip, 15-21 cm under the chest)
            // (+2 cm off the carrier's lower edge: with the knife drawn he leans into it and that edge, on his hips, came
            // 2.1 cm through the strap laid on the chest's measure)
            Front(0.0f, -0.035f, extra + 0.02f),
            Front(-0.11f * s, -0.055f, extra + 0.02f),
            Corner(Front(-0.11f * s, -0.055f, extra + 0.02f), Side(-s, -0.075f, 0.0f, extra)),
            Side(-s, -0.075f, 0.0f, extra),
            Back(-0.13f * s, -0.30f, extra),
        };
        // the grenade pouches on his belt stood out of it: over them - only while they are drawn (owner, 8 Dec 2026: no
        // grenades on the waist; held 21.5 cm out over pouches no longer there, the strap stood off his right hip as a
        // pointed flap). (The knife that stood on the left of the carrier is now upright on his right breast, above
        // the strap's way down: nothing to go over there.)
        for (int i = 0; i < pts.Count; i++)
        {
            var q = pts[i];
            if (BodyGear.BeltGrenades && q.z > 0 && q.x > -0.05f && q.x < 0.27f && q.y < -0.13f && q.y > -0.27f) q.z = Mathf.Max(q.z, 0.215f + extra);
            pts[i] = q;
        }
        return pts.ConvertAll(Pin).ToArray();
    }

    // hung in front: up to both shoulders and round the back of his neck
    // THE STRAP LAID ON HIM (owner, 12 Dec 2026, the closing brief: "every point of the strap within 8 mm of the carrier or
    // the shoulder, from the front, the side and the back; no fin over the shoulder"). The route's points are laid out on the
    // player's measure at his sides; at the ready, the carrier's pad and his shoulder are elsewhere and the strap bowed 6-10 cm
    // off them. On the man on show each point of the strap but those by the swivels is put on the drawn surface nearest it -
    // his body and carrier as they are baked, not his arms (in front of it) nor his head - 6 mm out along its normal, then
    // smoothed and pushed out again where the smoothing took it in. The surface is baked twice a second (the screen only).
    Vector3[] hugP, hugN; Dictionary<Vector3Int, List<int>> hugHash; float hugAt = -9f; Transform hugFrame;
    const float HugOff = 0.007f, HugCell = 0.05f;
    void HugSurface(List<Vector3> path)
    {
        if (!anim || path.Count < 8) return;
        if (hugHash == null || Time.unscaledTime - hugAt > 0.5f)
        {
            hugAt = Time.unscaledTime; hugFrame = chest ? chest : anim.transform;
            var arms = new HashSet<Transform>();
            if (anim.isHuman) foreach (var hb in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm }) { var t = anim.GetBoneTransform(hb); if (t) foreach (var c in t.GetComponentsInChildren<Transform>(true)) arms.Add(c); }
            var pos = new List<Vector3>(); var nor = new List<Vector3>(); var baked = new Mesh();
            foreach (var smr in anim.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var sm = smr.sharedMesh; if (!sm || smr.name.StartsWith("Head ") || !smr.enabled) continue; smr.BakeMesh(baked, true);
                var vs = baked.vertices; var ns = baked.normals; var bw = sm.isReadable ? sm.boneWeights : null; var bones = smr.bones; var drawn = Drawn(sm); var folded = Folded(smr);
                var m = smr.transform.localToWorldMatrix;
                for (int i = 0; i < vs.Length; i += 2)
                {
                    if (drawn != null && i < drawn.Length && !drawn[i]) continue;
                    if (folded != null && i < folded.Length && folded[i]) continue;
                    if (bw != null && bw.Length == vs.Length) { int bi = bw[i].boneIndex0; if (bi >= 0 && bi < bones.Length && bones[bi] && arms.Contains(bones[bi]) && !OnShoulderTop(m.MultiplyPoint3x4(vs[i]))) continue; }
                    if (Stray(anim, m.MultiplyPoint3x4(vs[i]))) continue;
                    pos.Add(hugFrame.InverseTransformPoint(m.MultiplyPoint3x4(vs[i]))); nor.Add(hugFrame.InverseTransformDirection(ns.Length == vs.Length ? m.MultiplyVector(ns[i]) : Vector3.up).normalized);
                }
            }
            Destroy(baked);
            hugP = pos.ToArray(); hugN = nor.ToArray(); hugHash = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < hugP.Length; i++) { var k = Vector3Int.FloorToInt(hugP[i] / HugCell); if (!hugHash.TryGetValue(k, out var l)) hugHash[k] = l = new List<int>(); l.Add(i); }
        }
        bool Near(Vector3 w, out Vector3 sp, out Vector3 sn)
        {
            var q = hugFrame.InverseTransformPoint(w); var k0 = Vector3Int.FloorToInt(q / HugCell); float best = float.MaxValue; int bi = -1;
            for (int x = -3; x <= 3; x++) for (int y = -3; y <= 3; y++) for (int z = -3; z <= 3; z++)
                if (hugHash.TryGetValue(k0 + new Vector3Int(x, y, z), out var l)) foreach (var j in l) { float d = (hugP[j] - q).sqrMagnitude; if (d < best) { best = d; bi = j; } }
            if (bi < 0) { sp = sn = Vector3.zero; return false; }
            sp = hugFrame.TransformPoint(hugP[bi]); sn = hugFrame.TransformDirection(hugN[bi]); return true;
        }
        int a0 = 3, a1 = path.Count - 4;
        // Blend gently toward surface (not hard-snapping into concave pouch crevices) + 6 Laplacian smoothing passes
        for (int i = a0; i <= a1; i++) if (Near(path[i], out var sp, out var sn)) path[i] = Vector3.Lerp(path[i], sp + sn * HugOff, 0.72f);
        for (int pass = 0; pass < 6; pass++)
        {
            var sm2 = new List<Vector3>(path);
            for (int i = a0; i <= a1; i++) sm2[i] = (path[i - 1] + path[i] * 2f + path[i + 1]) * 0.25f;
            for (int i = a0; i <= a1; i++) { var p = sm2[i]; if (Near(p, out var sp, out var sn)) { float d = Vector3.Dot(p - sp, sn); if (d < HugOff * 0.65f) p += sn * (HugOff - d); } path[i] = p; }
        }
    }

    // THE GUN AT THE READY ON THE MAN ON SHOW (owner, 12 Dec 2026, with a photograph: "one strap, taut and flat, from the
    // gun up across his chest over his LEFT shoulder, behind his collar, down under his right arm to the gun's other swivel -
    // no loop round his belly or over his shoulder"). The two-point sling as it is worn across the chest at the low ready:
    // up the left of his chest to the top of the left shoulder, round behind the collar, down the right of his upper back
    // and under the right arm to the swivel by the butt, which sits high on the right of his chest.
    OnHim[] ReadyRoute()
    {
        // Reference-locked diagonal 2-point tactical sling (Reference Image 1):
        // taut flat camo strap rising diagonally across the plate carrier to the left shoulder pad,
        // neatly behind the collar, and snugly down under the right arm to the butt swivel.
        var pts = new List<Vector3> {
            Front(-0.04f, -0.02f, -0.003f),
            Front(-0.09f, 0.05f, -0.003f),
            Front(-0.13f, 0.12f, -0.003f),
            Top(-0.145f, 0.05f, -0.003f),
            Top(-0.145f, -0.01f, -0.003f),
            Top(-0.135f, -0.07f, -0.003f),
            Back(-0.09f, 0.11f, -0.003f),
            Back(0.01f, 0.095f, -0.003f),
            Back(0.105f, 0.085f, -0.003f),
            Side(1f, 0.085f, 0.025f, -0.004f),
            Front(0.130f, 0.095f, -0.004f)
        };
        return pts.ConvertAll(q => Pin(q, true)).ToArray();
    }
    /// <summary>A mirror at the ready: only the gun in his hands keeps a strap, laid across his chest (ReadyRoute); the
    /// straps of the guns on his back are not drawn (their measure is of his arms at his sides: round his arms crossed
    /// in front they stood off him as loops).</summary>
    public bool ReadyStrapOnly;

    OnHim[] Hung()
    {
        var pts = new List<Vector3> { Front(-0.12f, 0.10f, 0), Top(-0.12f, 0.0f, 0), Back(0f, 0.16f, 0), Top(0.12f, 0.0f, 0), Front(0.12f, 0.10f, 0) };
        return pts.ConvertAll(Pin).ToArray();
    }

    // ---- for the probes: how far each drawn strap is outside his skin (signed, the nearest vertex's normal) ----
    // (owner, 12 Dec 2026, the hard reset: "the strap's measure does not see the carrier's rigid pads". The pads over his
    //  shoulders are skinned to the upper arm, and every point of the arms was left out of the surface the strap is laid on
    //  and measured from - so a strap lying ON the pad measured 3.2-3.6 cm off the shirt under it. A point of the arm over the
    //  top of its shoulder joint, within 9 cm of it across, is the pad and the shoulder's top, and counts)
    bool OnShoulderTop(Vector3 w)
    {
        if (!anim || !anim.isHuman) return false;
        foreach (var hb in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm })
        {
            var t = anim.GetBoneTransform(hb); if (!t) continue; var d = w - t.position;
            if (d.y > -0.005f && new Vector2(d.x, d.z).magnitude < 0.09f) return true;
        }
        return false;
    }

    public string Clearance()
    {
        if (!anim) return "no body";
        var pos = new List<Vector3>(); var nor = new List<Vector3>(); var who = new List<string>(); var baked = new Mesh();
        var arms = new HashSet<Transform>();
        foreach (var hb in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm }) { var t = anim.GetBoneTransform(hb); if (t) foreach (var c in t.GetComponentsInChildren<Transform>(true)) arms.Add(c); }
        foreach (var smr in anim.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var sm = smr.sharedMesh; if (!sm) continue; smr.BakeMesh(baked, true);
            var vs = baked.vertices; var ns = baked.normals; var bw = sm.isReadable ? sm.boneWeights : null; var bones = smr.bones;
            var drawn = Drawn(sm); var folded = Folded(smr);
            var m = smr.transform.localToWorldMatrix;
            for (int i = 0; i < vs.Length; i++)
            {
                if (drawn != null && i < drawn.Length && !drawn[i]) continue;
                if (folded != null && i < folded.Length && folded[i]) continue;
                string bn = "?";
                if (bw != null && bw.Length == vs.Length) { int bi = bw[i].boneIndex0; if (bi >= 0 && bi < bones.Length && bones[bi] && arms.Contains(bones[bi]) && !OnShoulderTop(m.MultiplyPoint3x4(vs[i]))) continue; if (bi >= 0 && bi < bones.Length && bones[bi]) bn = bones[bi].name; }
                if (Stray(anim, m.MultiplyPoint3x4(vs[i]))) continue;
                who.Add(smr.name + ":" + bn + (smr.enabled ? "" : "(off)") + $" v{i} sub{SubOf(sm, i)} fold{FoldOf(smr, i) * 100f:F1}cm w{(bw != null && bw.Length == vs.Length ? bw[i].weight0 : -1f):F2}"); pos.Add(m.MultiplyPoint3x4(vs[i])); nor.Add(ns.Length == vs.Length ? m.MultiplyVector(ns[i]).normalized : Vector3.up);
            }
        }
        Destroy(baked);
        var hash = new Dictionary<Vector3Int, List<int>>(); const float h = 0.05f;
        for (int i = 0; i < pos.Count; i++) { var k = Vector3Int.FloorToInt(pos[i] / h); if (!hash.TryGetValue(k, out var l)) hash[k] = l = new List<int>(); l.Add(i); }
        var sb = new System.Text.StringBuilder(); float worst = float.MaxValue; int inside = 0, samples = 0;
        for (int s = 0; s < 5; s++)
        {
            var st = straps[s]; if (st == null || !st.mr.enabled) continue;
            float least = float.MaxValue, far = 0, topY = float.MinValue; string where = "", farAt = "", topAt = ""; int free = 0; const int skip = 1;    // the ends are the swivels on the gun (in his hands the rear one is at the butt, in his shoulder)
            for (int i = skip; i < st.path.Count - skip; i++)
            {
                var p = st.path[i]; var k0 = Vector3Int.FloorToInt(p / h); float best = float.MaxValue; int bi = -1;
                for (int x = -3; x <= 3; x++) for (int y = -3; y <= 3; y++) for (int z = -3; z <= 3; z++)          /* (15 cm round: a strap standing off him further was "clear of him", not far) */
                    if (hash.TryGetValue(k0 + new Vector3Int(x, y, z), out var l)) foreach (var j in l) { float d = (pos[j] - p).sqrMagnitude; if (d < best) { best = d; bi = j; } }
                if (bi < 0) { free++; continue; }
                if (best > far * far && i > 2 && i < st.path.Count - 3 && transform.InverseTransformPoint(p).y > 1.4f) { far = Mathf.Sqrt(best); var fp = transform.InverseTransformPoint(p); farAt = $" pt {i} ({fp.x:F2},{fp.y:F2},{fp.z:F2})"; }
                { var tp = transform.InverseTransformPoint(p); if (tp.y > topY) { topY = tp.y; var sp = transform.InverseTransformPoint(pos[bi]); topAt = $" top pt {i} ({tp.x:F2},{tp.y:F2},{tp.z:F2}) on {who[bi]} at ({sp.x:F2},{sp.y:F2},{sp.z:F2}) {Mathf.Sqrt(best) * 100f:F1} cm;"; } }
                float sd = Vector3.Dot(p - pos[bi], nor[bi]); samples++; if (WhereOf(s) == BodyGear.BackFirst && i <= 12) { var vq = Quaternion.Inverse(chest.rotation * chestRest) * (pos[bi] - chest.position); sb.Append($" <{i}: {Mathf.Sqrt(best) * 100f:F1} cm from {who[bi]} ({vq.x:F2},{vq.y:F2},{vq.z:F2}) signed {sd * 100f:F1}>"); }
                if (sd < 0 && best < 0.03f * 0.03f) { inside++; var ip = transform.InverseTransformPoint(p); sb.Append($" !inside slot {s} pt {i}/{st.path.Count} ({ip.x:F2},{ip.y:F2},{ip.z:F2}) {sd * 100f:F1} cm on {who[bi]}{ThighInfo(p)}!"); }
                if (sd < least) { least = sd; var lp = transform.InverseTransformPoint(p); where = $" at ({lp.x:F2},{lp.y:F2},{lp.z:F2}) on {who[bi]} pt {i}/{st.path.Count}{OnChest(p)}"; }
            }
            if (topAt != "" && anim.isHuman) { foreach (var hb in new[] { HumanBodyBones.Hips, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head, HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm }) { var bt = anim.GetBoneTransform(hb); if (bt) { var bp = transform.InverseTransformPoint(bt.position); topAt += $" {hb} ({bp.x:F2},{bp.y:F2},{bp.z:F2})"; } } topAt += $" frame {transform.name} scale {transform.lossyScale.y:F2};"; }
            sb.Append(topAt); sb.Append($"slot {s} ({(WhereOf(s) == BodyGear.InHand ? "in hand" : WhereOf(s) == BodyGear.Hung ? "hung" : "on the back")}){Highest(st)} closest {(least == float.MaxValue ? "-" : (least * 100f).ToString("F1") + " cm")}{(least < 0.003f ? where : "")}, farthest off him above 1.4 m {far * 100f:F1} cm{farAt}, {free} pts clear of him; ");
            if (least != float.MaxValue) worst = Mathf.Min(worst, least);
        }
        Worst = worst; Inside = inside; Samples = samples;
        return sb.ToString();
    }
    // for the probe, a strap on his back: the front swivel and the strap's highest point, in the chest's frame, with the
    // top of his shoulder under it and how far it is from the upper arm's bone
    string Highest(Strap st)
    {
        if (gTop == null || st.path.Count < 3) return "";
        var cr = Quaternion.Inverse(chest.rotation * chestRest);
        var sw = cr * (st.path[0] - chest.position); int hi = 1;
        for (int i = 1; i < st.path.Count - 1; i++) if ((cr * (st.path[i] - chest.position)).y > (cr * (st.path[hi] - chest.position)).y) hi = i;
        var q = cr * (st.path[hi] - chest.position); float top = gTop.Out(q.x, q.z, -9f, 0.02f);
        string arm = "";
        if (anim && anim.isHuman)
        {
            var ua = anim.GetBoneTransform(q.x > 0 ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm); var la = anim.GetBoneTransform(q.x > 0 ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
            if (ua && la) arm = $", {(ClosestOnSegment(ua.position, la.position, st.path[hi]) - st.path[hi]).magnitude * 100f:F1} cm off the upper arm (elbow {(cr * (la.position - chest.position)).y:F2} up)";
        }
        var run = new System.Text.StringBuilder();
        if (WhereOf(System.Array.IndexOf(straps, st)) == BodyGear.BackSecond)
            for (int i = 0; i < Mathf.Min(st.path.Count, 20); i += 2) { var r = cr * (st.path[i] - chest.position); run.Append($" {i}:({r.x:F2},{r.y:F2},{r.z:F2})"); }
        if (WhereOf(System.Array.IndexOf(straps, st)) == BodyGear.BackFirst)
            for (int i = 0; i < Mathf.Min(st.path.Count, 13); i++) { var r = cr * (st.path[i] - chest.position); run.Append($" {i}:({r.x:F3},{r.y:F3},{r.z:F3} back {gBack.At(r.x, r.y, -9f, 0.02f):F3}/{gBack.At(r.x, r.y, -9f):F3})"); }
        return $" [swivel ({sw.x:F2},{sw.y:F2},{sw.z:F2}), highest pt {hi}/{st.path.Count} ({q.x:F2},{q.y:F2},{q.z:F2}), shoulder top there {top:F2}{arm};{run}]";
    }
    // for the probe: a point in the chest's frame as measured, and the surface measured under it
    string OnChest(Vector3 p)
    {
        if (gFront == null) return "";
        var q = Quaternion.Inverse(chest.rotation * chestRest) * (p - chest.position);
        return $" (chest frame {q.x:F2},{q.y:F2},{q.z:F2}; front there {gFront.At(q.x, q.y, 0.17f, 0.02f):F2}, top {gTop.At(q.x, q.z, -9f, 0.02f):F2})";
    }
    public static float Worst { get; private set; }
    public static int Inside { get; private set; }
    public static int Samples { get; private set; }
}
