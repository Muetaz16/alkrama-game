using UnityEngine;

// The gunner's left fist on the cab roof (MountedGun, F): seen in first person, the soldier's own sleeve and glove (a
// copy of the first-person arms - ViewModel.CopyArms - posed here alone; the gun's view model, its IK and the gun are
// not touched). The arm comes up into the bottom left of the view, the fist is raised and driven down on the steel
// two times (the order to move) or three, harder (stop!), each blow landing on the roof just ahead of the gunner,
// the sound and the jolt of the sight on the very frame it lands (onImpact); then the arm goes down out of sight.
// Where the roof is out of the picture (the gun laid high or round to the side) the blow comes down to the bottom edge
// of the view and the hand is still seen going down to it.
// Cost: one skinned copy of the arms, made on the gun and kept inactive; posed only for the second or so of the blows.
public class CabFist
{
    GameObject go; Transform root; Transform[] arm; Quaternion[] rest; Transform[][] fing; Quaternion[][] fist;
    float t0 = -1f; int blows, landed; bool hard;
    System.Action<int, Vector3> onImpact;
    public bool Busy => t0 >= 0f;
    public static string AnatomyLine = ""; public static bool AnatomyOk;      // the fist against a hand's range (HandAnatomy.Check), for the tests
    public static int Blows, Sequences, PosedFrames, SeenFrames, NearCuts; public static float FistClosed = -1f, ShortMax;        // for the probes: blows landed, runs, frames posed and frames the fist was in the picture

    const float Rise = 0.16f, Down = 0.085f, Back = 0.17f, Away = 0.22f;
    float Period => Down + Back;
    float Length => Rise + blows * Period + Away;

    /// <summary>Makes the arm (once per mount; null if the first-person arms are not built).</summary>
    public bool Build(ViewModel vm)
    {
        if (go) return true;
        if (!vm) return false;
        go = vm.CopyArms(out arm, out rest, out fing);
        if (!go) return false;
        root = go.transform;
        // the fingers shut into a fist: each joint turned round the knuckle line, whichever way brings the tip in to the palm
        fist = new Quaternion[5][];
        var hand = arm[2];
        for (int i = 0; i < 5; i++)
        {
            fist[i] = new Quaternion[3];
            for (int j = 0; j < 3; j++) if (fing[i][j]) fist[i][j] = fing[i][j].localRotation;
        }
        // (15 Dec 2026: the fist each joint about its own hinge - knuckles 78, middle joints 88, last 72 deg, no splay - and
        //  the thumb tucked along the outside of the index finger, never across it; from the rig's rest, not from whatever pose
        //  the arms were copied in. Before: every joint turned about the knuckle row and the thumb about the fingers' line,
        //  through the index finger)
        var anAv = go.GetComponentInChildren<Animator>(true);
        var an = HandAnatomy.Of(hand, fing, true, anAv ? anAv.avatar : null);
        if (an != null)
        {
            for (int i = 0; i < 4; i++) an.Finger(i, 78f, 88f, 72f);
            an.Set(4, 0, 10f); an.Set(4, 1, 30f); an.Set(4, 2, 25f);
            an.Clamp();
            AnatomyLine = an.Check(out AnatomyOk, out _, out _);
            for (int i = 0; i < 5; i++) for (int j = 0; j < 3; j++) if (fing[i][j]) fist[i][j] = fing[i][j].localRotation;
            FistClosed = 0f; int nf2 = 0;
            for (int i = 0; i < 4; i++) if (fing[i][0]) { FistClosed += Vector3.Distance(TipOf(i), hand.position) / Mathf.Max(1e-3f, Vector3.Distance(fing[i][0].position, hand.position)); nf2++; }
            if (nf2 > 0) FistClosed /= nf2;
        }
        else if (fing[0][0] && fing[3][0] && fing[1][0])
        {
            // as the first-person arms close a hand (ViewModel.Curl): the palm from the fingers' line and the knuckle line,
            // its side fixed for the left hand; each finger's turn towards the palm tried on its root joint, then all
            // three joints bent - a fist: the fingers right in, the thumb across them
            var along = (fing[1][0].position - hand.position).normalized;
            var across = (fing[0][0].position - fing[3][0].position).normalized;
            var palm = -Vector3.Cross(along, across).normalized;
            float[] bend = { 88f, 100f, 72f };
            for (int i = 0; i < 4; i++)
            {
                var f = fing[i]; if (!f[0]) continue;
                var tip = f[2] ? f[2] : f[1] ? f[1] : f[0];
                var before = f[0].rotation; f[0].rotation = Quaternion.AngleAxis(30f, across) * before;
                float plus = Vector3.Dot(TipOf(i) - f[0].position, palm); f[0].rotation = Quaternion.AngleAxis(-30f, across) * before;
                float minus = Vector3.Dot(TipOf(i) - f[0].position, palm); f[0].rotation = before;
                float sgn = plus >= minus ? 1f : -1f;
                for (int j = 0; j < 3; j++) if (f[j]) f[j].rotation = Quaternion.AngleAxis(bend[j] * sgn, across) * f[j].rotation;
                for (int j = 0; j < 3; j++) if (f[j]) fist[i][j] = f[j].localRotation;
            }
            var th = fing[4];
            if (th[0] && th[1])
            {
                var before = th[1].rotation; th[1].rotation = Quaternion.AngleAxis(25f, along) * before;
                float plus = Vector3.Dot(TipOf(4) - th[0].position, palm); th[1].rotation = Quaternion.AngleAxis(-25f, along) * before;
                float minus = Vector3.Dot(TipOf(4) - th[0].position, palm); th[1].rotation = before;
                float sgn = plus >= minus ? 1f : -1f;
                th[1].rotation = Quaternion.AngleAxis(40f * sgn, along) * th[1].rotation;
                if (th[2]) th[2].rotation = Quaternion.AngleAxis(35f * sgn, along) * th[2].rotation;
                for (int j = 0; j < 3; j++) if (th[j]) fist[4][j] = th[j].localRotation;
            }
            FistClosed = 0f; int nf = 0;
            for (int i = 0; i < 4; i++) if (fing[i][0]) { FistClosed += Vector3.Distance(TipOf(i), hand.position) / Mathf.Max(1e-3f, Vector3.Distance(fing[i][0].position, hand.position)); nf++; }
            if (nf > 0) FistClosed /= nf;        // fingertip to wrist over knuckle to wrist: about 1 for a fist, 2 for an open hand
        }
        return true;
    }
    Vector3 TipOf(int i) { var t = fing[i][2]; return t.childCount > 0 ? t.GetChild(0).position : t.position; }

    public void Start(bool hardBlows, System.Action<int, Vector3> impact)
    {
        if (!go) return;
        hard = hardBlows; blows = hard ? 3 : 2; landed = 0; onImpact = impact; t0 = Time.time; Sequences++;
        go.SetActive(true);
    }

    public void Stop() { t0 = -1f; if (go) go.SetActive(false); }
    public void Destroy() { Stop(); if (go) Object.Destroy(go); go = null; }

    /// <summary>Poses the arm for this frame (after the camera is placed). 'body' is the truck's body (its roof at
    /// y 1.775, from z -0.66 to 0.33 in its frame).</summary>
    public void Pose(Camera cam, Transform body)
    {
        if (t0 < 0f || !go || !cam) return;
        float t = Time.time - t0;
        if (t > Length) { Stop(); return; }
        var ct = cam.transform;
        var yawRot = Quaternion.LookRotation(Vector3.ProjectOnPlane(ct.forward, Vector3.up).sqrMagnitude > 1e-4f ? Vector3.ProjectOnPlane(ct.forward, Vector3.up) : ct.up, Vector3.up);
        var left = yawRot * Vector3.left;

        // where the blow lands: on the roof just ahead of the gunner and to his left; out of the picture, at its bottom edge
        Vector3 roof;
        if (body)
        {
            var l = body.InverseTransformPoint(ct.position + left * 0.24f + yawRot * Vector3.forward * 0.35f);
            roof = body.TransformPoint(new Vector3(Mathf.Clamp(l.x, -0.68f, 0.68f), 1.78f, Mathf.Clamp(l.z, -0.62f, 0.28f)));
        }
        else roof = ct.position + yawRot * new Vector3(-0.24f, -0.6f, 0.5f);
        var lr = ct.InverseTransformPoint(roof);
        float half = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), aspect = cam.aspect;
        float z = Mathf.Clamp(lr.z, 0.40f, 0.62f);
        float yMin = -half * z * 0.66f, xMin = -half * aspect * z * 0.72f;            // the fist kept in the picture as it lands
        // the roof is out of reach (the gunner stands well back in the bed): the fist goes down on the line from the eye to
        // it, at arm's length - on the screen it lands on the roof where you see it
        var onLine = lr.z > 0.05f ? lr * (z / lr.z) : new Vector3(-0.2f, yMin, z);
        // below the sight line, never over it (the forearm would come up through the near plane and show its hollow)
        var hit = new Vector3(Mathf.Clamp(onLine.x, xMin, 0.06f), Mathf.Clamp(onLine.y, yMin, -0.12f * z), z);     // camera space
        var up = new Vector3(Mathf.Lerp(hit.x, -0.17f, 0.5f), Mathf.Min(Mathf.Max(hit.y + 0.24f, -half * 0.42f * 0.6f), -0.03f), 0.42f);   // raised, high in the bottom left, under the sight
        var away = new Vector3(-0.30f, -half * 0.45f - 0.22f, 0.30f);                                // down out of the picture

        // the timeline: up, then the blows (down fast, back up), then away
        Vector3 w; float drive = 0f;
        if (t < Rise) w = Vector3.Lerp(away, up, Smooth(t / Rise));
        else if (t < Rise + blows * Period)
        {
            float u = t - Rise; int k = Mathf.Min(blows - 1, (int)(u / Period)); float v = u - k * Period;
            var top = up + new Vector3(0, -0.03f * k, 0);
            if (v < Down) { float s = v / Down; drive = s; w = Vector3.Lerp(top, hit, s * s); }        // accelerating into the steel
            else
            {
                if (landed <= k) { landed = k + 1; Blows++; onImpact?.Invoke(k, roof); }
                float s = (v - Down) / Back; w = Vector3.Lerp(hit + new Vector3(0, 0.015f, 0), top, Smooth(s));
            }
        }
        else
        {
            if (landed < blows) { for (int k = landed; k < blows; k++) { Blows++; onImpact?.Invoke(k, roof); } landed = blows; }
            w = Vector3.Lerp(up, away, Smooth((t - Rise - blows * Period) / Away));
        }
        var wrist = ct.TransformPoint(w);

        // the body copy turned with the view (level), its left shoulder under and a little behind the eye
        for (int i = 0; i < 3; i++) arm[i].localRotation = rest[i];
        for (int i = 0; i < 5; i++) for (int j = 0; j < 3; j++) if (fing[i][j]) fing[i][j].localRotation = fist[i][j];
        root.rotation = yawRot;
        var shoulder = ct.TransformPoint(new Vector3(-0.30f, -0.53f, -0.06f));        // low and behind the eye: where the arm passes the near plane (0.2 m) is below the picture, so its hollow is never seen
        root.position += shoulder - arm[0].position;

        // two bones onto the wrist, the elbow out to the left and down
        var s0 = arm[0].position; float l1 = Vector3.Distance(arm[0].position, arm[1].position), l2 = Vector3.Distance(arm[1].position, arm[2].position);
        // (13 Dec 2026, defect 246: the arms are the hero's own now and shorter than the copy this was laid out on - from the
        //  shoulder low behind the eye the raised fist was out of reach, the arm stopped straight with the glove on the bottom
        //  edge of the picture: 0 of 15-22 frames seen. The shoulder comes up the line to the wrist by what the arm lacks,
        //  up to 40 cm (32 measured: 18 of 23 frames seen when held to 16) - still below and behind the picture, so the near plane meets the sleeve outside it)
        {
            var to0 = wrist - s0; float lack = to0.magnitude - (l1 + l2) * 0.97f;
            if (lack > 0f) { var mv = to0.normalized * Mathf.Min(lack, 0.40f); root.position += mv; s0 = arm[0].position; if (lack > ShortMax) ShortMax = lack; }
        }
        var to = wrist - s0; float d = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + 1e-3f, l1 + l2 - 1e-3f); var dir = to.normalized;
        float a = Mathf.Acos(Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f));
        var pole = Vector3.ProjectOnPlane(left * 0.6f + Vector3.down * 0.5f + yawRot * Vector3.back * 0.2f, dir).normalized;
        var elbow = s0 + (dir * Mathf.Cos(a) + pole * Mathf.Sin(a)) * l1;
        arm[0].rotation = Quaternion.FromToRotation(arm[1].position - s0, elbow - s0) * arm[0].rotation;
        arm[1].rotation = Quaternion.FromToRotation(arm[2].position - arm[1].position, s0 + dir * d - arm[1].position) * arm[1].rotation;
        // the fist's knuckles lead the blow; a hard blow comes down a little more on its edge
        arm[2].localRotation = rest[2] * Quaternion.Euler(0, 0, hard ? 18f * drive : 0f);

        // the arm where it passes the near plane: it must be outside the picture there (with a sleeve's thickness), or its
        // hollow would show (counted for the probe)
        {
            float n = cam.nearClipPlane, hh = half * n + 0.07f, hw = half * aspect * n + 0.07f;
            var pts = new[] { ct.InverseTransformPoint(arm[0].position), ct.InverseTransformPoint(arm[1].position), ct.InverseTransformPoint(arm[2].position) };
            for (int k = 0; k < 2; k++)
            {
                var a0 = pts[k]; var a1 = pts[k + 1];
                if ((a0.z - n) * (a1.z - n) >= 0f) continue;
                var q = Vector3.Lerp(a0, a1, (n - a0.z) / (a1.z - a0.z));
                if (Mathf.Abs(q.y) < hh && Mathf.Abs(q.x) < hw) { NearCuts++; break; }
            }
        }
        var vp = cam.WorldToViewportPoint(arm[2].position);
        if (t >= Rise && t < Rise + blows * Period) { PosedFrames++; if (vp.z > 0 && vp.x > 0.02f && vp.x < 0.98f && vp.y > 0.02f && vp.y < 0.98f) SeenFrames++; }      // over the blows
    }

    static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
}
