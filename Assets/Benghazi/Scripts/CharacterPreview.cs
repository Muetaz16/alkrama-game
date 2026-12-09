using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// The man on show on the "character and uniform" screen (owner, Dec 2026): ONE MAN, six roles and the uniforms that
// change on him - so the player sees what he is putting on before the stage, not a line of text.
// A copy of the player's own body (the same mesh, rig and weights - nothing of his is touched) stands on a turntable
// far above the map, like the weapons in the armoury (WeaponPreview), and is photographed into a texture only while
// the screen asks for it. The copy carries no script of the player's: it only plays the animator's standing state.
// What it wears comes through SoldierUniform.Dress, the same call that dresses the body and the first-person arms.
public static class CharacterPreview
{
    static Transform root, pivot; static Camera cam; static RenderTexture rt; static Keeper keeper; static GameObject man; static Animator anim;
    static int kindOn = -1, rolledOn = -1;
    static readonly Vector3 Home = new(60f, 1500f, 0);
    const float Fov = 15f;
    /// <summary>For the tests: what the copy is made of, and the sheets it has on.</summary>
    public static string Info = "", Worn = "";

    // He stands as the player stands: every joint and every piece of kit of the copy is put, each frame it is on show,
    // where the player's own is (after his body has been posed: PlayerBodyPose 200, HeroLight 250, DiverIntro 500) -
    // so the hands close on the weapon exactly as they do in the stage, and the weapon in them is the one he holds.
    static Transform[] from, to; static Renderer[] rFrom, rTo;
    public static bool Mirrors => from != null && to != null && from.Length == to.Length && from.Length > 0;

    // AT EASE (owner, Dec 2026: "fix the hands"). In the menu the game is stopped and the player's body has not taken
    // the rifle up - its hands stood open about a rifle they did not hold. On show he stands at ease instead: arms down
    // at his sides, wrists straight, fingers softly curled, nothing in his hands. Only the copy's arm joints are turned,
    // from the rest pose the mesh was skinned in (its bind poses); what hangs from an arm bone but is no bone (the slung
    // weapons) is put back where it was.
    static WeaponController srcWc; static readonly System.Collections.Generic.Dictionary<Transform, Transform> map = new();
    static readonly Transform[][] arm = { new Transform[4], new Transform[4] };              // shoulder, upper arm, forearm, hand; left then right
    static readonly Transform[][,] finger = { new Transform[5, 3], new Transform[5, 3] };
    static readonly System.Collections.Generic.List<(Transform t, Quaternion rest)> chain = new(), trunk = new();
    static readonly System.Collections.Generic.List<Transform> loose = new(); static Vector3[] loosePos; static Quaternion[] looseRot;
    public static string EaseInfo = "";

    static void BuildEase(Animator src)
    {
        chain.Clear(); trunk.Clear(); loose.Clear(); EaseInfo = "not built";
        var smr = man.GetComponentInChildren<SkinnedMeshRenderer>(true); if (!smr || !smr.sharedMesh) return;
        var bones = smr.bones; var bind = smr.sharedMesh.bindposes; if (bones.Length != bind.Length) return;
        var idx = new System.Collections.Generic.Dictionary<Transform, int>(); for (int i = 0; i < bones.Length; i++) if (bones[i]) idx[bones[i]] = i;
        Transform B(HumanBodyBones b) { var t = src.GetBoneTransform(b); return t && map.TryGetValue(t, out var c) ? c : null; }
        for (int s = 0; s < 2; s++)
        {
            arm[s][0] = B(s == 0 ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder); arm[s][1] = B(s == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            arm[s][2] = B(s == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm); arm[s][3] = B(s == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            int f0 = (int)(s == 0 ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal);
            for (int f = 0; f < 5; f++) for (int j = 0; j < 3; j++) finger[s][f, j] = B((HumanBodyBones)(f0 + f * 3 + j));
            if (!arm[s][1] || !arm[s][2] || !arm[s][3]) { chain.Clear(); trunk.Clear(); loose.Clear(); return; }
            // (owner, 9 Dec 2026: "shrunk, the shoulders pressed in, the arms stuck to the trunk" - the copy took the player's
            // collarbones and chest as he holds a rifle in the stage, rolled forward, and only the arm below was stood at
            // ease. The collarbones and the chest go back to the rest pose too, and are then squared: see AtEase)
            if (arm[s][0] && idx.TryGetValue(arm[s][0], out int ci) && arm[s][0].parent && idx.TryGetValue(arm[s][0].parent, out int cpi)) trunk.Add((arm[s][0], (bind[cpi] * bind[ci].inverse).rotation));
            if (s == 0) foreach (var hb in new[] { HumanBodyBones.Chest, HumanBodyBones.UpperChest })
            { var tb = B(hb); if (tb && idx.TryGetValue(tb, out int ti) && tb.parent && idx.TryGetValue(tb.parent, out int tpi)) trunk.Add((tb, (bind[tpi] * bind[ti].inverse).rotation)); }
            foreach (var t in arm[s][1].GetComponentsInChildren<Transform>(true))
            {
                if (idx.TryGetValue(t, out int bi)) { if (t.parent && idx.TryGetValue(t.parent, out int pi)) chain.Add((t, (bind[pi] * bind[bi].inverse).rotation)); }
                else if (t.parent && idx.ContainsKey(t.parent)) loose.Add(t);
            }
        }
        loosePos = new Vector3[loose.Count]; looseRot = new Quaternion[loose.Count];
        EaseInfo = $"{chain.Count} arm joints and {trunk.Count} of the chest and collarbones from their rest pose, {loose.Count} things hanging from them kept in place";
    }

    static void Aim(Transform bone, Transform child, Vector3 dir) { if (bone && child) bone.rotation = Quaternion.FromToRotation(child.position - bone.position, dir) * bone.rotation; }

    static void AtEase()
    {
        if (chain.Count == 0) return;
        for (int i = 0; i < loose.Count; i++) if (loose[i]) loose[i].GetPositionAndRotation(out loosePos[i], out looseRot[i]);
        foreach (var (t, rest) in trunk) if (t) t.localRotation = rest;
        foreach (var (t, rest) in chain) if (t) t.localRotation = rest;
        Vector3 R = man.transform.right, U = man.transform.up, F = man.transform.forward;
        for (int s = 0; s < 2; s++)
        {
            float side = s == 0 ? -1f : 1f; var a = arm[s];
            // THE STANCE (owner, 9 Dec 2026, his picture: a fighter standing easy - shoulders broad and a little back, the
            // arms hanging clear of the trunk, the elbow a touch bent, the hand by the trouser seam with its palm to the
            // thigh and the thumb forward). The collarbone squared: up 8 deg and back 6 from its rest, so the shoulder
            // does not slope and the chest opens. The upper arm 15 deg out from the vertical - air between the arm and
            // the carrier's side - and a shade back; the forearm back in toward the thigh and forward, the elbow bent.
            if (a[0]) { var cd = (a[1].position - a[0].position).normalized; Aim(a[0], a[1], (cd + U * 0.14f - F * 0.10f).normalized); }
            Aim(a[1], a[2], -U + R * side * 0.26f - F * 0.04f);
            Aim(a[2], a[3], -U + R * side * 0.06f + F * 0.15f);
            var fg = finger[s]; var hand = a[3]; var idxK = fg[1, 0]; var litK = fg[4, 0]; var midK = fg[2, 0];
            if (!idxK || !litK || !midK) continue;
            Vector3 axis = (idxK.position - litK.position).normalized, along = (midK.position - hand.position).normalized;
            var palm = Vector3.Cross(along, axis).normalized;
            // (which of the two it is: the thumb's root is on the palm's side of the hand's plane or level with it; at his side the palm faces his thigh)
            if (Vector3.Dot(palm, -R * side) < 0) palm = -palm;
            // the wrist's turn set outright (it was left to fall where the arm's turns put it, and the back of the hand came
            // round to the lens, the fingers behind the glove): the palm to the thigh and a little forward, the turn shared
            // between the forearm and the hand so neither twists like a wrung cloth
            Vector3 fa = (a[3].position - a[2].position).normalized, want = (-R * side + F * 0.35f).normalized;
            float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(palm, fa), Vector3.ProjectOnPlane(want, fa), fa); roll = Mathf.Clamp(roll, -40f, 40f);
            a[2].rotation = Quaternion.AngleAxis(roll * 0.5f, fa) * a[2].rotation; a[3].rotation = Quaternion.AngleAxis(roll * 0.5f, fa) * a[3].rotation;
            axis = (idxK.position - litK.position).normalized; along = (midK.position - hand.position).normalized; palm = Vector3.Cross(along, axis).normalized;
            if (Vector3.Dot(palm, -R * side) < 0) palm = -palm;
            // the fingers all but straight - a hand at rest, each finger whole out of the glove (owner, 9 Dec 2026, his close
            // pictures of the glove): the thumb as it is, the others curled 10, 14 and 7 degrees, the little finger most
            for (int f = 1; f < 5; f++)
            {
                var p0 = fg[f, 0]; if (!p0) continue; var tip = fg[f, 2] ? fg[f, 2] : fg[f, 1] ? fg[f, 1] : p0; if (tip == p0) continue;
                float c = 0.85f + 0.08f * f;
                var before = p0.rotation; p0.rotation = Quaternion.AngleAxis(30f, axis) * before;
                float plus = Vector3.Dot(tip.position - p0.position, palm); p0.rotation = Quaternion.AngleAxis(-30f, axis) * before;
                float minus = Vector3.Dot(tip.position - p0.position, palm); p0.rotation = before;
                float sgn = plus >= minus ? 1f : -1f;
                for (int j = 0; j < 3; j++) if (fg[f, j]) fg[f, j].rotation = Quaternion.AngleAxis((j == 0 ? 10f : j == 1 ? 14f : 7f) * c * sgn, axis) * fg[f, j].rotation;
            }
        }
        for (int i = 0; i < loose.Count; i++) if (loose[i]) loose[i].SetPositionAndRotation(loosePos[i], looseRot[i]);
    }

    [DefaultExecutionOrder(600)]
    class Keeper : MonoBehaviour
    {
        public int lastAsked;
        void LateUpdate()
        {
            // nobody asked for the picture this frame or the last: stop photographing
            if (cam && cam.enabled && Time.frameCount > lastAsked + 2) cam.enabled = false;
            // facing the lens, turning slowly a little either way: the front, and each side of the kit in turn
            // standing on his feet at rest: the animator's own parameters, which the player's scripts would have set
            if (Mirrors && cam && cam.enabled)
            {
                // the weapon in his hands is left out: at ease his hands are empty, the others stay slung on his back
                Transform heldNow = null; int cur = srcWc ? srcWc.current : -1;
                var hf = srcWc ? srcWc.GunFor(cur == 3 ? 4 : cur == 4 ? 3 : cur) : null; if (hf) map.TryGetValue(hf, out heldNow);
                for (int i = 1; i < from.Length; i++)
                {
                    var f = from[i]; var t = to[i]; if (!f || !t) continue;
                    if (t == heldNow) { if (t.gameObject.activeSelf) t.gameObject.SetActive(false); continue; }
                    f.GetLocalPositionAndRotation(out var lp, out var lr); t.SetLocalPositionAndRotation(lp, lr);
                    if (t.localScale != f.localScale) t.localScale = f.localScale;
                    if (t.gameObject.activeSelf != f.gameObject.activeSelf && !(t.GetComponent<ParticleSystem>())) t.gameObject.SetActive(f.gameObject.activeSelf);
                }
                for (int i = 0; i < rFrom.Length; i++) if (rFrom[i] && rTo[i] && rTo[i].enabled != rFrom[i].enabled) rTo[i].enabled = rFrom[i].enabled;
                AtEase();
            }
            if (pending.Count > 0) MakeThumb();
            else if (anim && anim.enabled) { anim.SetBool("Grounded", true); anim.SetBool("Crouch", false); anim.SetBool("Prone", false); anim.SetFloat("VelX", 0f); anim.SetFloat("VelZ", 0f); anim.SetFloat("AnimSpeed", 1f); }
            curYaw = !float.IsNaN(HoldYaw) ? HoldYaw : !float.IsNaN(userYaw) ? userYaw : 14f + Mathf.Sin(Time.unscaledTime * 0.45f) * 36f;
            if (pivot) pivot.localRotation = Quaternion.Euler(0, curYaw, 0);
            if (cam && cam.enabled && !aimed) PlaceLens(Time.unscaledDeltaTime);
        }
    }

    static void Stand()
    {
        root = new GameObject("Character preview stand").transform; root.position = Home;
        keeper = root.gameObject.AddComponent<Keeper>();
        pivot = new GameObject("Turntable").transform; pivot.SetParent(root, false);
        var cg = new GameObject("Character preview camera"); cg.transform.SetParent(root, false);
        cam = cg.AddComponent<Camera>();
        // a long lens at chest height: a standing man head to boot, proportions true
        cam.fieldOfView = Fov; cam.nearClipPlane = 0.5f; cam.farClipPlane = 16f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.030f, 0.034f, 0.040f, 1f);
        cam.allowHDR = false; cam.depth = -51; cam.enabled = false;
        float half = WholeHalf, dist = half / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
        cg.transform.localPosition = new Vector3(0, WholeHeight + 0.06f, dist); cg.transform.LookAt(root.position + Vector3.up * WholeHeight);
        if (rt) rt.Release();
        rt = new RenderTexture(800, 1280, 24, RenderTextureFormat.ARGB32) { name = "Character preview", antiAliasing = 4 };
        cam.targetTexture = rt;
        // drawn without the stage's ambient occlusion (owner, 9 Dec 2026: the sides of his jaw dark whatever the lamps): its
        // reach (0.9 m, made for streets and rooms) is four heads wide, so on a man seen this close everything that turns
        // away from the lens - his cheeks, his jaw - went dark in hard wedges. The pipeline's second renderer is the
        // first without it (Settings/URP_Renderer_Preview); the stage keeps its own
        cam.GetUniversalAdditionalCameraData().SetRenderer(1);
        // the stage's sun stays out of his light (owner, 9 Dec 2026: the sides of his jaw dark however the lamps were set):
        // the stand hangs over the city in full sun, and the sun - from in front and above, far stronger than the lamps -
        // lit the middle of his face and left its sides in its own terminator. Off for this camera's frame only, on again after.
        if (!sunHooked) { sunHooked = true; RenderPipelineManager.beginCameraRendering += SunOff; RenderPipelineManager.endCameraRendering += SunOn; }
        // a warm key over the lens, a cold rim from behind that draws his outline, a low fill on the far side
        // (owner, 9 Dec 2026: "light his face better, take the black off his skin": the key came from far to the side with a
        // hard shadow and the fills were held down, so half his face went near black. The key now more in front, its
        // shadow softer, and a broad warm fill from the lens's side)
        Lamp(new Vector3(1.2f, 2.3f, 3.0f), new Color(1f, 0.955f, 0.90f), 4.6f, true);          // (owner, 7 Dec 2026: lit as a film would light a fighter's face - the key warmer and more from the side, the fills held down so his face has a lit side and a shaded one)
        Lamp(new Vector3(-1.6f, 2.1f, -2.3f), new Color(0.70f, 0.82f, 1f), 5.0f);
        // (owner, 9 Dec 2026: the sides of his cheeks and jaw stayed dark - the fills were in the middle, in front, and
        // URP lights a body with 4 lamps besides the sun, so of the five here the weakest was dropped anyway. Now two
        // fills from either side in front, at his jaw's height and a little under it - each lights its own side of the
        // jaw, together they fill the front and under the chin; the side away from the key a little stronger)
        // (the dark wedges on his jaw were the stage's ambient occlusion, not the lamps - see Stand: with it gone, the lamps
        // that had been pushed up against it washed him out flat; all back down, the key over the fills as a film lights a face)
        Lamp(new Vector3(-1.8f, 1.4f, 1.9f), new Color(1f, 0.95f, 0.88f), 2.4f);
        Lamp(new Vector3(1.8f, 1.4f, 1.9f), new Color(1f, 0.94f, 0.87f), 1.4f);
    }

    static bool sunHooked; static Light sunHeld;
    static void SunOff(ScriptableRenderContext ctx, Camera c)
    {
        if (c != cam) return;
        var sun = RenderSettings.sun;
        if (!sun) foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional && l.isActiveAndEnabled) { sun = l; break; }
        if (sun && sun.enabled) { sun.enabled = false; sunHeld = sun; }
    }
    static void SunOn(ScriptableRenderContext ctx, Camera c)
    {
        if (c != cam || !sunHeld) return;
        sunHeld.enabled = true; sunHeld = null;
    }

    static void Lamp(Vector3 at, Color c, float power, bool key = false)
    {
        var g = new GameObject("Character preview lamp"); g.transform.SetParent(root, false); g.transform.localPosition = at;
        var l = g.AddComponent<Light>(); l.type = LightType.Point; l.range = 7f; l.color = c; l.intensity = power; l.shadows = LightShadows.None;
        // the key throws a shadow (owner, Dec 2026: "flat"): with none, his brow, nose and chin shaded nothing below them and
        // the face had no depth whatever the lamps' strengths. A cone on his head and chest, soft, not full black.
        if (key) { l.type = LightType.Spot; l.spotAngle = 46f; l.innerSpotAngle = 30f; g.transform.LookAt(root.TransformPoint(new Vector3(0, 1.35f, 0))); l.shadows = LightShadows.Soft; l.shadowStrength = 0.45f; l.shadowBias = 0.02f; l.shadowNormalBias = 0.25f; l.shadowNearPlane = 0.3f; }
    }

    static bool Ensure()
    {
        if (man) return true;
        var pc = Object.FindFirstObjectByType<PlayerController>(); var an = pc ? pc.GetComponentInChildren<Animator>() : null;
        if (!an) return false;
        if (!root) Stand();
        // copied under a switched-off holder, so none of the player's scripts wakes on the copy before it is taken off
        var hold = new GameObject("Character preview hold"); hold.SetActive(false);
        man = Object.Instantiate(an.gameObject, hold.transform, false); man.name = "Preview man";
        // the copy's transforms and renderers, one for one with the player's (same tree, same order)
        from = an.GetComponentsInChildren<Transform>(true); to = man.GetComponentsInChildren<Transform>(true);
        var rf = new System.Collections.Generic.List<Renderer>(); var rt2 = new System.Collections.Generic.List<Renderer>();
        var ra = an.GetComponentsInChildren<Renderer>(true); var rb2 = man.GetComponentsInChildren<Renderer>(true);
        if (ra.Length == rb2.Length) for (int i = 0; i < ra.Length; i++) if (!(ra[i] is ParticleSystemRenderer || ra[i] is TrailRenderer || ra[i] is LineRenderer)) { rf.Add(ra[i]); rt2.Add(rb2[i]); }
        rFrom = rf.ToArray(); rTo = rt2.ToArray();
        map.Clear(); if (from.Length == to.Length) for (int i = 0; i < from.Length; i++) map[from[i]] = to[i];
        srcWc = pc.GetComponent<WeaponController>();
        for (int pass = 0; pass < 3; pass++)
            foreach (var b in man.GetComponentsInChildren<MonoBehaviour>(true)) if (b) Object.DestroyImmediate(b);
        foreach (var b in man.GetComponentsInChildren<Behaviour>(true)) if (b && !(b is Animator)) b.enabled = false;
        foreach (var rb in man.GetComponentsInChildren<Rigidbody>(true)) { rb.isKinematic = true; rb.detectCollisions = false; }
        foreach (var c in man.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (var ps in man.GetComponentsInChildren<ParticleSystem>(true)) ps.gameObject.SetActive(false);
        int skinned = 0, rigid = 0; var names = new System.Text.StringBuilder();
        foreach (var r in man.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) { r.enabled = false; continue; }
            // in first person the player's body only casts its shadow: the copy is always seen
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (r is SkinnedMeshRenderer s) { s.updateWhenOffscreen = true; skinned++; }
            else { rigid++; if (r.enabled && r.gameObject.activeSelf && names.Length < 300) names.Append(r.name).Append(' '); }
        }
        man.transform.SetParent(pivot, false); man.transform.localPosition = Vector3.zero; man.transform.localRotation = Quaternion.identity;
        Object.Destroy(hold);
        anim = man.GetComponent<Animator>();
        if (anim) { anim.applyRootMotion = false; anim.updateMode = AnimatorUpdateMode.UnscaledTime; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; anim.SetBool("Grounded", true); anim.Play("Locomotion", 0, 0f); if (Mirrors) anim.enabled = false; }
        kindOn = rolledOn = -1;
        if (Mirrors) BuildEase(an);
        Info = $"copy of {an.name}: follows the player's pose {Mirrors} ({to.Length} of {from.Length} transforms), at ease: {EaseInfo}, {skinned} skinned, {rigid} rigid ({names.ToString().Trim()})";
        return true;
    }

    // THE VIEWPORT (owner, 8 Dec 2026: "a large preview, turned all the way round by hand, zoom, the face"): the player
    // drags him round (any angle), tilts the lens a little up or down, and brings it in from head to boot to his face.
    // The lens moves on an orbit about the point it looks at; the lamps stay where they are, as a studio's would.
    public const float Aspect = 0.625f;                                   // the picture: 800 x 1280
    const float FaceHeight = 1.62f, FaceHalf = 0.19f, WholeHeight = 0.965f, WholeHalf = 1.0f;          // (owner, 9 Dec 2026: "the fighter bigger": head to boot with a hand's room, no more)
    static float userYaw = float.NaN, pitch, zoom, curYaw; static bool aimed;
    /// <summary>Where the lens is going: 0 the whole man, 1 his face.</summary>
    public static float ZoomTarget { get; private set; }
    /// <summary>Turning by itself (nobody has taken the turntable).</summary>
    public static bool Spinning => float.IsNaN(userYaw);
    public static float Pitch => pitch;
    public static float Yaw => curYaw;
    public static float ZoomNow => zoom;
    /// <summary>The player's drag: this much round him, this much up or down.</summary>
    public static void Turn(float dYaw, float dPitch)
    {
        if (float.IsNaN(userYaw)) userYaw = curYaw;
        userYaw = Mathf.Repeat(userYaw + dYaw, 360f); pitch = Mathf.Clamp(pitch + dPitch, -12f, 28f);
    }
    public static void ZoomBy(float d) => ZoomTarget = Mathf.Clamp01(ZoomTarget + d);
    /// <summary>The lens on his face; if he was turning by himself he stops, facing it.</summary>
    public static void FocusFace() { ZoomTarget = 1f; if (Spinning) userYaw = 8f; pitch = Mathf.Clamp(pitch, -6f, 10f); }
    public static void FocusWhole() => ZoomTarget = 0f;
    public static void ResetView() { userYaw = float.NaN; pitch = 0f; ZoomTarget = 0f; }

    static void PlaceLens(float dt)
    {
        zoom = Mathf.Lerp(zoom, ZoomTarget, 1f - Mathf.Exp(-Mathf.Max(0f, dt) * 6f));
        if (Mathf.Abs(zoom - ZoomTarget) < 0.0005f) zoom = ZoomTarget;
        // in evenly: each step of the wheel takes the same share off what is in the frame
        float half = WholeHalf * Mathf.Pow(FaceHalf / WholeHalf, zoom), height = Mathf.Lerp(WholeHeight, FaceHeight, zoom);
        float dist = half / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad), lift = Mathf.Lerp(0.06f, 0.02f, zoom);
        var at = Vector3.up * height;
        var off = Quaternion.AngleAxis(-pitch, Vector3.right) * new Vector3(0, lift, dist);
        cam.transform.localPosition = at + off; cam.transform.LookAt(root.TransformPoint(at));
    }

    /// <summary>For the probes: the turntable held at this angle (NaN: it turns as it does on the screen).</summary>
    public static float HoldYaw = float.NaN;
    /// <summary>For the probes: the man in the picture.</summary>
    public static GameObject Man => man;
    /// <summary>For the probes: the lens on a part of him - its middle this high off his feet, this much of him above and below it (0: the whole man again).</summary>
    public static void Aim(float height, float half, float across = 0f)
    {
        if (!cam) return; bool whole = half <= 0f; aimed = !whole; if (whole) { half = WholeHalf; height = WholeHeight; across = 0f; }
        float dist = half / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
        cam.transform.localPosition = new Vector3(across, height + (whole ? 0.06f : half * 0.25f), dist); cam.transform.LookAt(root.position + Vector3.up * height + root.right * across);
    }
    /// <summary>For the probes: the picture as it is now, written to a file.</summary>
    public static void Save(string path)
    {
        if (!cam || !rt) return; cam.Render();
        var was = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply(); RenderTexture.active = was;
        System.IO.File.WriteAllBytes(path, t.EncodeToPNG()); Object.Destroy(t);
    }
    // EVERY OUTFIT AT ONCE (owner, 9 Dec 2026: "the page shows all the suits"): a small picture of him in each, made once
    // with the same lens and lamps, then the man put back in what is chosen.
    static readonly System.Collections.Generic.Dictionary<int, RenderTexture> thumbs = new();
    public static Texture Thumb(int kind, bool rolled)
    {
        int key = kind * 2 + (rolled ? 1 : 0);
        if (thumbs.TryGetValue(key, out var t) && t) return t;
        if (!Ensure() || !cam) return null;
        if (!pending.Contains(key)) pending.Add(key);
        if (keeper) keeper.lastAsked = Time.frameCount;
        return null;
    }
    static readonly System.Collections.Generic.List<int> pending = new();
    // (in LateUpdate, after his pose: one picture a frame)
    static void MakeThumb()
    {
        if (pending.Count == 0 || !cam || !man) return;
        int key = pending[0]; pending.RemoveAt(0); int kind = key / 2; bool rolled = (key & 1) == 1;
        var t = new RenderTexture(320, 512, 24, RenderTextureFormat.ARGB32) { name = "Outfit " + key, antiAliasing = 4 };
        SoldierUniform.Dress(man, kind, rolled); kindOn = -1;
        if (Mirrors) AtEase();
        var keepPos = cam.transform.localPosition; var keepRot = cam.transform.localRotation; var keepYaw = pivot ? pivot.localRotation : Quaternion.identity;
        if (pivot) pivot.localRotation = Quaternion.Euler(0, 12f, 0);
        float dist = WholeHalf / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
        cam.transform.localPosition = new Vector3(0, WholeHeight + 0.06f, dist); cam.transform.LookAt(root.position + Vector3.up * WholeHeight);
        cam.targetTexture = t; cam.Render(); cam.targetTexture = rt;
        cam.transform.localPosition = keepPos; cam.transform.localRotation = keepRot; if (pivot) pivot.localRotation = keepYaw;
        thumbs[key] = t;
    }

    /// <summary>The picture of the man in uniform 'kind', sleeves rolled or down. Call it every frame the picture is on
    /// the screen; null when there is no player to copy.</summary>
    public static Texture Picture(int kind, bool rolled)
    {
        if (!Ensure()) return null;
        int r = rolled ? 1 : 0;
        if (kind != kindOn || r != rolledOn) { SoldierUniform.Dress(man, kind, rolled); kindOn = kind; rolledOn = r; Worn = SoldierUniform.Worn(man); }
        keeper.lastAsked = Time.frameCount; cam.enabled = true;
        return rt;
    }
}
