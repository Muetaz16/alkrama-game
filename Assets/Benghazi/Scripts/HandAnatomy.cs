using System.Collections.Generic;
using UnityEngine;

// A hand's fingers as a man's are (owner, 15 Dec 2026: "the thumb and the index cross, the joints bend the wrong way and
// past what a hand can"). Measured on the soldier's rig (Editor/HandRigAudit): the bones are clean - every finger bone
// runs down its local +Y and bends to the palm about its local +X (2-3 deg off), the thumb about -Z (right) / +Z (left).
// The faults were in the hands' solvers: Curl, the cab-roof fist and the third-person fist turned every bone of every
// finger about ONE line (the knuckle row) and the thumb about the fingers' line - the index leant 24-37 deg out of its
// plane and the thumb went through it (0.2 and 5.9 mm between their centre lines; 21.5 is touching); the shortest-turn
// aims twisted the bones 16-25 deg about their length; nothing held a joint to what a hand can do.
// Here, for one hand: each bone's own hinge, worked out from the rig's rest pose (the Avatar's skeleton) - toward the
// palm for the four fingers, toward the palm under the ring finger for the thumb (opposition); bends about it; and the
// limits, applied last each frame in both views (ViewModel.LateUpdate, HandAnatomyLate): each joint's bend toward the
// palm, its sideways lean and its turn about its length taken out of the pose and held to a hand's range, then the thumb
// kept off the index finger. Cost: 30 bones a frame, a few quaternion sums each (well under 0.05 ms for both hands).
public sealed class HandAnatomy
{
    // [index, middle, ring, little, thumb][proximal, intermediate, distal]
    public readonly Transform hand; public readonly Transform[][] f; public readonly bool left;
    readonly Quaternion[][] rest = new Quaternion[5][];
    readonly Vector3[][] A = new Vector3[5][], H = new Vector3[5][];     // down the bone and its hinge, in the bone's rest frame
    readonly float[][] restBend = new float[5][];                         // the joint's bend at rest (deg; the rig's middle finger tip is bent back 21 deg)

    // a man's range (deg): the knuckle (MCP), the middle joint (PIP), the last (DIP); for the thumb its root (CMC), MCP, IP
    public static readonly float[] FlexMin = { -5f, 0f, 0f }, FlexMax = { 85f, 100f, 75f }, LeanMax = { 12f, 0f, 0f }, TwistMax = { 8f, 0f, 0f };
    public static readonly float[] ThumbFlexMin = { -25f, -10f, -15f }, ThumbFlexMax = { 55f, 60f, 80f }, ThumbLeanMax = { 40f, 12f, 0f }, ThumbTwistMax = { 45f, 15f, 0f };
    public const float ThumbIndexSep = 0.0205f;       // between the thumb's and the index finger's centre lines: 12 + 9.5 mm touching, 1 mm of glove and skin give

    // for the tests: what the last Clamp found and did
    public float worstOver, thumbIndexBefore, thumbIndexAfter; public int clamped;
    // (the worst joint kept as numbers and written out only when asked: a string a frame in the solvers otherwise)
    int wI = -1, wJ; float wB, wL, wT;
    public string worstAt => wI < 0 ? "" : $"{FingerName[wI]} {wJ + 1} bend {wB:F0} lean {wL:F0} twist {wT:F0}";

    static readonly Dictionary<Avatar, Dictionary<string, SkeletonBone>> skel = new Dictionary<Avatar, Dictionary<string, SkeletonBone>>();
    static readonly string[] FingerName = { "Index", "Middle", "Ring", "Little", "Thumb" };

    public static HandAnatomy Of(Animator an, bool left)
    {
        if (!an || !an.isHuman) return null;
        var hand = an.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        var f = new Transform[5][];
        for (int i = 0; i < 5; i++)
        {
            f[i] = new Transform[3];
            for (int j = 0; j < 3; j++)
                f[i][j] = an.GetBoneTransform((HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), (left ? "Left" : "Right") + FingerName[i] + (j == 0 ? "Proximal" : j == 1 ? "Intermediate" : "Distal")));
        }
        return Of(hand, f, left, an.avatar);
    }

    /// <summary>For a copy of the arms (the first-person arms, the cab-roof fist): its hand and fingers [index..little, thumb][3], and the Avatar it was made with.</summary>
    public static HandAnatomy Of(Transform hand, Transform[][] fingers, bool left, Avatar avatar)
    {
        if (!hand || fingers == null || fingers.Length < 5) return null;
        for (int i = 0; i < 5; i++) if (fingers[i] == null || !fingers[i][0] || !fingers[i][1] || !fingers[i][2]) return null;
        var a = new HandAnatomy(hand, fingers, left, avatar);
        return a.ok ? a : null;
    }

    bool ok;
    HandAnatomy(Transform hand, Transform[][] fingers, bool left, Avatar avatar)
    {
        this.hand = hand; f = fingers; this.left = left;
        Dictionary<string, SkeletonBone> sk = null;
        if (avatar && avatar.isHuman && !skel.TryGetValue(avatar, out sk))
        {
            sk = new Dictionary<string, SkeletonBone>();
            foreach (var b in avatar.humanDescription.skeleton) sk[b.name] = b;
            skel[avatar] = sk;
        }
        // the rest pose in the hand's own frame: each bone's rest turn and place, walked down from the hand
        Quaternion RestLocal(Transform t) => sk != null && sk.TryGetValue(t.name, out var b) ? b.rotation : t.localRotation;
        Vector3 RestPos(Transform t) => sk != null && sk.TryGetValue(t.name, out var b) ? b.position : t.localPosition;
        void InHand(Transform t, out Quaternion r, out Vector3 p)
        {
            if (t == hand || !t) { r = Quaternion.identity; p = Vector3.zero; return; }
            InHand(t.parent, out var pr, out var pp);
            r = pr * RestLocal(t); p = pp + pr * RestPos(t);      // (directions only are used: a uniform scale on the way changes none)
        }
        var rot = new Quaternion[5][]; var pos = new Vector3[5][]; var tip = new Vector3[5];
        for (int i = 0; i < 5; i++)
        {
            rot[i] = new Quaternion[3]; pos[i] = new Vector3[3]; rest[i] = new Quaternion[3]; A[i] = new Vector3[3]; H[i] = new Vector3[3]; restBend[i] = new float[3];
            for (int j = 0; j < 3; j++) { InHand(f[i][j], out rot[i][j], out pos[i][j]); rest[i][j] = RestLocal(f[i][j]); }
            var d = f[i][2];
            if (d.childCount > 0) tip[i] = pos[i][2] + rot[i][2] * RestPos(d.GetChild(0));
            else tip[i] = pos[i][2] + (pos[i][2] - pos[i][1]) * 0.9f;
        }
        Vector3 Pt(int i, int j) => j < 3 ? pos[i][j] : tip[i];
        var aF = pos[1][0].normalized; var across = (pos[0][0] - pos[3][0]).normalized;
        if (aF.sqrMagnitude < 0.5f || across.sqrMagnitude < 0.5f) return;
        var palm = Vector3.Cross(aF, across).normalized * (left ? -1f : 1f);
        var opp = Vector3.Lerp(Vector3.zero, pos[2][0], 0.75f) + palm * 0.02f;          // where the thumb's pad goes in opposition: the palm under the ring finger
        for (int i = 0; i < 5; i++)
            for (int j = 0; j < 3; j++)
            {
                var d = (Pt(i, j + 1) - Pt(i, j)).normalized;
                var to = i < 4 ? palm : Vector3.ProjectOnPlane(opp - Pt(i, j), d).normalized;
                var hw = Vector3.Cross(d, to).normalized; if (hw.sqrMagnitude < 0.5f) return;
                var inv = Quaternion.Inverse(rot[i][j]);
                A[i][j] = (inv * d).normalized; H[i][j] = (inv * hw).normalized;
                var parentDir = j > 0 ? (Pt(i, j) - Pt(i, j - 1)).normalized : i < 4 ? aF : d;
                restBend[i][j] = Vector3.SignedAngle(Vector3.ProjectOnPlane(parentDir, hw), Vector3.ProjectOnPlane(d, hw), hw);
            }
        ok = true;
    }

    // the bone's hinge in the world now: fixed in its parent, where it is at rest
    public Vector3 Hinge(int i, int j) { var b = f[i][j]; return (b.parent.rotation * rest[i][j]) * H[i][j]; }

    /// <summary>Bend one joint about its own hinge (deg, + toward the palm; for the thumb toward the palm under the ring finger).</summary>
    public void Flex(int i, int j, float deg) { if (Mathf.Abs(deg) > 1e-3f) { var b = f[i][j]; b.rotation = Quaternion.AngleAxis(deg, Hinge(i, j)) * b.rotation; } }

    /// <summary>Set a joint to a bend (deg, as a hand's joint reads: 0 straight), no lean, no twist; blended from where it is by w.</summary>
    public void Set(int i, int j, float deg, float w = 1f)
    {
        var a = A[i][j]; var p = Vector3.Cross(H[i][j], a); float r = (deg - restBend[i][j]) * Mathf.Deg2Rad;
        var q = rest[i][j] * Quaternion.FromToRotation(a, a * Mathf.Cos(r) + p * Mathf.Sin(r));
        f[i][j].localRotation = w >= 0.999f ? q : Quaternion.Slerp(f[i][j].localRotation, q, w);
    }

    /// <summary>A finger to a hand's shape: the three joints' bends (deg).</summary>
    public void Finger(int i, float mcp, float pip, float dip, float w = 1f) { Set(i, 0, mcp, w); Set(i, 1, pip, w); Set(i, 2, dip, w); }

    /// <summary>A joint's bend as a hand's joint reads (deg, + toward the palm).</summary>
    public float Bend(int i, int j) { Read(i, j, out float b, out _, out _, out _); return b; }

    // the three readings of a joint against its rest: bend toward the palm (as a hand's joint reads), lean out of its plane, turn about its length
    void Read(int i, int j, out float bend, out float lean, out float twist, out Quaternion tw)
    {
        var d = Quaternion.Inverse(rest[i][j]) * f[i][j].localRotation;
        Vector3 a = A[i][j], h = H[i][j], p = Vector3.Cross(h, a);
        var r = new Vector3(d.x, d.y, d.z); float ra = Vector3.Dot(r, a);
        tw = new Quaternion(a.x * ra, a.y * ra, a.z * ra, d.w); float m = Mathf.Sqrt(ra * ra + d.w * d.w);
        if (m < 1e-6f) { tw = Quaternion.identity; twist = 180f; } else { tw = new Quaternion(tw.x / m, tw.y / m, tw.z / m, tw.w / m); twist = 2f * Mathf.Atan2(ra, d.w) * Mathf.Rad2Deg; }
        if (twist > 180f) twist -= 360f; else if (twist < -180f) twist += 360f;
        var a1 = (d * Quaternion.Inverse(tw)) * a;
        lean = Mathf.Asin(Mathf.Clamp(Vector3.Dot(a1, h), -1f, 1f)) * Mathf.Rad2Deg;
        var ap = a1 - h * Vector3.Dot(a1, h);
        bend = restBend[i][j] + Mathf.Atan2(Vector3.Dot(ap, p), Vector3.Dot(ap, a)) * Mathf.Rad2Deg;
    }

    /// <summary>Every joint held to a hand's range, then the thumb kept off the index finger. Call after everything else that poses the hand.</summary>
    /// <param name="bends">false: only the lean, the twist and the thumb (the bends left as they are)</param>
    /// <param name="thumbJoints">false: the thumb's joints left as they are - only kept off the index finger</param>
    public void Clamp(bool bends = true, bool thumbJoints = true)
    {
        worstOver = 0f; clamped = 0; wI = -1; keepBend = !bends;
        for (int i = 0; i < (thumbJoints ? 5 : 4); i++)
            for (int j = 0; j < 3; j++) ClampJoint(i, j);
        ThumbOffIndex(thumbJoints);
    }

    /// <summary>The thumb kept off the index finger: its root turned away from where they meet, a little at a time.</summary>
    public void ThumbOffIndex(bool clampRoot = true)
    {
        bool thumbJoints = clampRoot;
        thumbIndexBefore = thumbIndexAfter = ThumbToIndex(out var pt, out var pi);
        for (int k = 0; k < 8 && thumbIndexAfter < ThumbIndexSep; k++)
        {
            var away = pt - pi; if (away.sqrMagnitude < 1e-10f) away = -Vector3.Cross(Hinge(4, 0), (f[4][1].position - f[4][0].position)); away.Normalize();
            var lever = pt - f[4][0].position; var axis = Vector3.Cross(lever, away); if (axis.sqrMagnitude < 1e-10f || lever.magnitude < 0.01f) break;
            float deg = Mathf.Min(8f, (ThumbIndexSep - thumbIndexAfter + 0.001f) / lever.magnitude * Mathf.Rad2Deg);
            f[4][0].rotation = Quaternion.AngleAxis(deg, axis.normalized) * f[4][0].rotation;
            if (thumbJoints) ClampJoint(4, 0);
            thumbIndexAfter = ThumbToIndex(out pt, out pi);
        }
    }

    /// <summary>One finger held to a hand's range (bends false: only its lean and twist), inside a solver - before what it touches is settled.</summary>
    public void ResetCounts() { worstOver = 0f; clamped = 0; wI = -1; }
    public void ClampFinger(int i, bool bends = true) { keepBend = !bends; for (int j = 0; j < 3; j++) ClampJoint(i, j); keepBend = false; }

    bool keepBend;
    void ClampJoint(int i, int j)
    {
        bool th = i == 4;
        Read(i, j, out float bend, out float lean, out float twist, out _);
        float bC = keepBend ? bend : Mathf.Clamp(bend, th ? ThumbFlexMin[j] : FlexMin[j], th ? ThumbFlexMax[j] : FlexMax[j]);
        float lm = th ? ThumbLeanMax[j] : LeanMax[j], tm = th ? ThumbTwistMax[j] : TwistMax[j];
        float lC = Mathf.Clamp(lean, -lm, lm), tC = Mathf.Clamp(twist, -tm, tm);
        float over = Mathf.Max(Mathf.Abs(bend - bC), Mathf.Max(Mathf.Abs(lean - lC), Mathf.Abs(twist - tC)));
        if (over < 0.5f) return;      // (within the check's own half degree: not written - a dozen joints a frame otherwise)
        clamped++;
        if (over > worstOver) { worstOver = over; wI = i; wJ = j; wB = bend; wL = lean; wT = twist; }
        Vector3 a = A[i][j], h = H[i][j], p = Vector3.Cross(h, a);
        float br = (bC - restBend[i][j]) * Mathf.Deg2Rad, lr = lC * Mathf.Deg2Rad;
        var a2 = (a * Mathf.Cos(br) + p * Mathf.Sin(br)) * Mathf.Cos(lr) + h * Mathf.Sin(lr);
        f[i][j].localRotation = rest[i][j] * (Quaternion.FromToRotation(a, a2) * Quaternion.AngleAxis(tC, a));
    }

    Vector3 Tip(int i) { var d = f[i][2]; return d.childCount > 0 ? d.GetChild(0).position : d.position + (d.position - f[i][1].position) * 0.9f; }
    Vector3 P(int i, int j) => j < 3 ? f[i][j].position : Tip(i);

    /// <summary>The nearest the thumb's centre line comes to the index finger's (m), and the two points.</summary>
    public float ThumbToIndex(out Vector3 onThumb, out Vector3 onIndex)
    {
        float best = 1e9f; onThumb = onIndex = Vector3.zero;
        for (int a = 0; a < 3; a++)
            for (int c = 0; c < 3; c++)
            {
                float d = SegDist(P(4, a), P(4, a + 1), P(0, c), P(0, c + 1), out var x, out var y);
                if (d < best) { best = d; onThumb = x; onIndex = y; }
            }
        return best;
    }

    static float SegDist(Vector3 p0, Vector3 p1, Vector3 q0, Vector3 q1, out Vector3 x, out Vector3 y)
    {
        Vector3 d1 = p1 - p0, d2 = q1 - q0, r = p0 - q0; float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        float c = Vector3.Dot(d1, r), b = Vector3.Dot(d1, d2), den = a * e - b * b;
        float s = den > 1e-12f ? Mathf.Clamp01((b * f - c * e) / den) : 0f, t = e > 1e-12f ? (b * s + f) / e : 0f;
        if (t < 0f) { t = 0f; s = a > 1e-12f ? Mathf.Clamp01(-c / a) : 0f; } else if (t > 1f) { t = 1f; s = a > 1e-12f ? Mathf.Clamp01((b - c) / a) : 0f; }
        x = p0 + d1 * s; y = q0 + d2 * t; return Vector3.Distance(x, y);
    }

    /// <summary>For the tests: every joint as it reads now, and whether any is out of a hand's range (0.5 deg leeway) or the thumb is in the index finger.</summary>
    public string Check(out bool inRange, out float worst, out float thumbMm)
    {
        var sb = new System.Text.StringBuilder(); worst = 0f; string at = "";
        for (int i = 0; i < 5; i++)
            for (int j = 0; j < 3; j++)
            {
                bool th = i == 4;
                Read(i, j, out float bend, out float lean, out float twist, out _);
                float o = Mathf.Max(Mathf.Max((th ? ThumbFlexMin[j] : FlexMin[j]) - bend, bend - (th ? ThumbFlexMax[j] : FlexMax[j])),
                                    Mathf.Max(Mathf.Abs(lean) - (th ? ThumbLeanMax[j] : LeanMax[j]), Mathf.Abs(twist) - (th ? ThumbTwistMax[j] : TwistMax[j])));
                if (o > worst) { worst = o; at = $"{FingerName[i]} {j + 1} bend {bend:F0} lean {lean:F0} twist {twist:F0}"; }
                if (j == 0) sb.Append(i == 0 ? "" : "; ").Append(FingerName[i]).Append(' ');
                sb.Append($"{bend:F0}{(j < 2 ? "/" : "")}");
            }
        thumbMm = ThumbToIndex(out _, out _) * 1000f;
        // the knuckles read from the points alone (no rest pose): the turn from the back of the hand (wrist -> knuckle) to the
        // finger's first bone, + toward the palm as the hand lies now - a check on the readings above
        Vector3 aFn = (f[1][0].position - hand.position).normalized, acn = (f[0][0].position - f[3][0].position).normalized;
        var palmN = Vector3.Cross(aFn, acn).normalized * (left ? -1f : 1f);
        sb.Append("; knuckles by the points");
        for (int i = 0; i < 4; i++)
        {
            var meta = (f[i][0].position - hand.position).normalized; var prox = (f[i][1].position - f[i][0].position).normalized;
            float g = Vector3.Angle(meta, prox) * (Vector3.Dot(prox - meta, palmN) >= 0f ? 1f : -1f);
            sb.Append(' ').Append(g.ToString("F0"));
        }
        inRange = worst <= 0.5f && thumbMm >= ThumbIndexSep * 1000f - 0.5f;
        return $"bends {sb}; worst {(worst > 0.5f ? $"{worst:F1} deg out ({at})" : "in range")}; thumb {thumbMm:F1} mm from the index (touching {ThumbIndexSep * 1000f:F1})";
    }
}

/// <summary>The third-person body's hands held to a hand's range after everything else has posed them (the Animator,
/// PlayerBodyPose 200, GrenadeThrow 300, CharacterPreview 600, TechnicalCrew 2000).</summary>
[DefaultExecutionOrder(2100)]
public class HandAnatomyLate : MonoBehaviour
{
    public HandAnatomy left, right; Animator an;
    public static int Clamped; public static float WorstOver;
    void LateUpdate()
    {
        if (!an) { var bp = GetComponent<PlayerBodyPose>(); an = bp ? bp.BodyAnimator : null; if (!an) return; }      // (his body's, not the first-person arms')
        if (left == null || right == null) { left = HandAnatomy.Of(an, true); right = HandAnatomy.Of(an, false); if (left == null || right == null) { enabled = false; return; } }
        left.Clamp(); right.Clamp();
        Clamped = left.clamped + right.clamped; WorstOver = Mathf.Max(left.worstOver, right.worstOver);
    }
}
