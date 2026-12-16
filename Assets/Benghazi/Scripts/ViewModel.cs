using UnityEngine;
using UnityEngine.Rendering.Universal;

// First-person weapon view (Call of Duty style): only the gun is drawn, held in front of the camera.
// Everything is animated in code from key frames and springs:
//   idle breathing, look sway (the gun lags behind the mouse), walk / run bob in step with the feet,
//   sprint pose (gun swung across the chest), crouch cant, jump lift and landing dip, strafe tilt,
//   aim down sights (red dot / scope lined up with the screen centre), recoil kick with a spring,
//   magazine reload with the mag dropping out and a new one rocked in, charging handle / bolt cycling,
//   weapon switch (lower, swap, raise), knife slash (alternating sides) and heavy stab,
//   gun pulled back when you stand against a wall.
public class ViewModel : MonoBehaviour
{
    static readonly RaycastHit[] wallBuf = new RaycastHit[16], sunBuf = new RaycastHit[16];
    // the arms in his hands take no shadow of his own body (owner, Dec 2026: drawn only into the shadow map in first
    // person, the hidden body laid its shadow over the arms and the bare hands read as grey gloves); real shade - a
    // wall, a roof between him and the sun - is looked for toward the sun a few times a second and darkens them instead
    Material[] armM; Color[] armBase;
    float armShade = 1f, armShadeWant = 1f, armShadeSet = -1f, nextShadeCheck;
    // (8 Dec 2026, the owner's reference pictures: there the gun in the hands reads as metal - a soft key from above and
    //  ahead of it picks out the top of the receiver, the sights and the edges; ours stood as a black shape against the
    //  bright street, its lit side turned away from the eye. The guns in the hands get their own layer and their own
    //  key, as the arms do: nothing else in the world is lit by it)
    // (9 Dec 2026, the owner: two bright points on the rifle's rear sight on the sights. The probe (-fpframe -glint): not the
    //  rubbed edges and not the gun light - the sun off the small bevels of the rear sight in the rifle's own steel, glossy
    //  (0.85). At 0.7-0.5 they spread into white lines along the edges; only a matt steel has none. So the rifle in his
    //  hands - its own copy of the steel, not the asset nor anyone else's rifle - goes matt as it comes onto the sights
    //  and back as it comes off.)
    // (9 Dec 2026: the machine gun's too - two pin-points stood on the ends of its rear sight's base, a hand from the eye.
    //  Its steels, not its brass belt nor a sight's glass.)
    readonly Transform[] glossFor = new Transform[2]; readonly Material[][] glossMats = new Material[2][]; readonly float[][] glossWas = new float[2][]; readonly float[] glossSet = { -1f, -1f };
    void SightGloss() { SightGloss(AK, 0); SightGloss(PKM, 1); }
    void SightGloss(int w, int gi)
    {
        var m = model != null && model.Length > w ? model[w] : null;
        if (!m) return;
        if (glossFor[gi] != m)
        {
            glossFor[gi] = m; glossSet[gi] = -1f;
            var copies = new System.Collections.Generic.Dictionary<Material, Material>();
            foreach (var r in m.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials; bool ch = false;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (!ms[i] || !ms[i].HasProperty("_Smoothness")) continue;
                    string nm = ms[i].name;
                    if (w == AK ? !nm.StartsWith("ak_stein") : nm.Contains("Brass") || nm.Contains("Copper") || nm.Contains("Glass") || nm.Contains("paint")) continue;
                    if (!copies.TryGetValue(ms[i], out var c)) { c = new Material(ms[i]) { name = ms[i].name + " (in his hands)" }; copies[ms[i]] = c; }
                    ms[i] = c; ch = true;
                }
                if (ch) r.sharedMaterials = ms;
            }
            glossMats[gi] = new Material[copies.Count]; copies.Values.CopyTo(glossMats[gi], 0);
            glossWas[gi] = new float[copies.Count]; for (int i = 0; i < copies.Count; i++) glossWas[gi][i] = glossMats[gi][i].GetFloat("_Smoothness");
        }
        float k = Shown == w ? Mathf.SmoothStep(0f, 1f, aimT) : 0f;
        if (Mathf.Abs(k - glossSet[gi]) < 0.02f) return;
        glossSet[gi] = k;
        for (int i = 0; i < glossMats[gi].Length; i++)
        {
            float g = glossWas[gi][i] * (1f - k); var gm = glossMats[gi][i];
            gm.SetFloat("_Smoothness", g); if (gm.HasProperty("_GlossMapScale")) gm.SetFloat("_GlossMapScale", g);
        }
    }
    // THE GUN AND THE ARMS THROUGH THEIR OWN CAMERA (owner, 9 Dec 2026, his game beside a modern shooter's pictures). One
    // camera drew the world and the gun alike: at 52 deg (82 across) a gun a hand from the eye is stretched toward the
    // corners - the support forearm came up out of the bottom edge as a fat stick - and its 2 cm near plane cut the stock
    // and the rear sight open on the sights. Now the world camera keeps its field of view and the gun layers are drawn
    // after it by a second camera on its stack, with a shooter's narrower view (ViewFov: the gun seen as a 70 mm lens
    // sees it, no fish-eye) and a 1 cm near plane, its depth cleared - nothing of the world ever cuts the gun. The eye
    // and the axis are the same, so what is on the axis in one is on the axis in the other: the front post on the
    // sights is on the crosshair in both. The gun camera's field of view follows the world's in proportion (the aim's
    // zoom, the sprint's widening). -onecamera: the old way, for a comparison.
    public const int ArmsLayer = 30; public const float ViewNear = 0.01f; public static float ViewFov => HG(51, 47.5f); public static float AdsViewFov => HG(140, 41f); public static float ViewScale => HG(365, 0.84f); public static bool OneCamera;      // (Exact 20-22% CoD MW2 Remastered hero weapon framing: 47.5 deg telephoto ready lens, 41 deg crisp ADS lens)
    Camera vmCam;
    /// <summary>The camera the gun and the arms are drawn by (the world's when there is only one).</summary>
    public Camera ViewCamera => vmCam ? vmCam : cam;
    // (FPFramingCheck -fpstates: where the end of the receiver cover, the firing grip and the firing hand stand in the picture)
    // the root of the stock: 4 cm back from the end of the receiver cover toward the butt plate
    public Vector3 StockRootViewport() { int w = Shown; var vc = ViewCamera; if (w < 0 || w == Knife || !model[w] || !vc) return new Vector3(-1, -1, 0); var c0 = CoverEnd(w); return vc.WorldToViewportPoint(model[w].TransformPoint(c0 + (butt[w] - c0).normalized * 0.04f)); }
    public Vector3 CoverEndViewport() { int w = Shown; var vc = ViewCamera; if (w < 0 || w == Knife || !model[w] || !vc) return new Vector3(-1, -1, 0); return vc.WorldToViewportPoint(model[w].TransformPoint(CoverEnd(w))); }
    public Transform FiringHandBone => arm != null && arm[shoulderT >= 0 ? 0 : 1] != null ? arm[shoulderT >= 0 ? 0 : 1][2] : null;
    public Transform FiringPalmMid => midH != null ? midH[shoulderT >= 0 ? 0 : 1] : null;
    public float TrigNow => trigT;
    public string FiringHandDebug()
    {
        int w = Shown, h = shoulderT >= 0 ? 0 : 1; if (w < 0 || w == Knife || !model[w] || fing == null || fing[h] == null) return "-"; var gm = model[w];
        string P(Transform t) { if (!t) return "-"; var q = gm.InverseTransformPoint(t.position) * 1000f; return $"({q.x:F0}, {q.y:F0}, {q.z:F0})"; }
        var lt = fing[h][3] != null ? fing[h][3][2] : null; var so = seatOfs[w, 0] * 1000f;
        string tips = ""; for (int i = 0; i < 5; i++) if (fing[h][i] != null) tips += $" f{i} {P(fing[h][i][0])}>{P(fing[h][i][2])}";
        return $"gun mm:{tips}; middle knuckle {P(fing[h][1][0])}, palm {P(midH[h])}, little tip {P(lt)}, grip point {gripR[w].x * 1000:F0}, {gripR[w].y * 1000:F0}, {gripR[w].z * 1000:F0}; seat pushed ({so.x:F0}, {so.y:F0}, {so.z:F0}) in {seatTries[w, 0]} tries";
    }
    /// <summary>Its field of view now (deg, vertical).</summary>
    public float BlockNow => block; public float CloseNow => closeT;
    public float ViewFovNow => vmCam ? vmCam.fieldOfView : cam ? cam.fieldOfView : ViewFov;
    /// <summary>A point of the gun, as the eye sees it, moved to where the WORLD camera would draw it on the same spot of the
    /// screen: for what is made in the world at the muzzle (the tracer, the case) so that it starts where the muzzle is seen.</summary>
    public Vector3 AsWorldSees(Vector3 p) { if (!vmCam) return p; var sp = vmCam.WorldToScreenPoint(p); return sp.z > 0 ? cam.ScreenToWorldPoint(sp) : p; }
    public const int GunLayer = 28; Light gunKey; public static bool GunKeyOff;      const float GunKeyDist = 1.2f, GunKeyGain = 1.2f * 1.2f / (0.45f * 0.45f) * 1.0f; Light gunRim;      // (0.85 and a rim, 9 Dec 2026: the machine guns read as flat black blocks beside the modern shooter's)      // (GunKeyOff: the probe's measure of what the light costs)
    Light armFill; public const float ArmFillShare = 1.05f; /* (1.05, 9 Dec 2026: at 1.3 the fill flattened the hands chalky; the sun models them now) */ const float FillDist = 1.4f, FillGain = 1.4f * 1.4f / (0.45f * 0.45f) * 0.65f;
    int armRenderers;
    public string ArmMatInfo { get { if (!arms) return "no arms"; var sb = new System.Text.StringBuilder();
        foreach (var r in arms.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (m) sb.Append($"{r.name}:{m.name} [{m.shader.name}] sm {(m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : -1):F2} gloss-src {(m.HasProperty("_SmoothnessTextureChannel") ? m.GetFloat("_SmoothnessTextureChannel") : -1):F0} metal {(m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : -1):F2} spec-map {(m.HasProperty("_MetallicGlossMap") && m.GetTexture("_MetallicGlossMap") ? m.GetTexture("_MetallicGlossMap").name : "-")} kw {string.Join(",", m.shaderKeywords)}; ");
        return sb.ToString(); } }
    public string ArmLightInfo => $"arms shade {armShade:F2}, fill {(armFill ? armFill.intensity : -1f):F2}, arm renderers {armRenderers} ({(armM != null ? armM.Length : 0)} materials) on layer {HeroLight.Layer}";
    public float ArmShade => armShade;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    void UpdateArmShade(float dt)
    {
        if (armM == null || !cam) return;
        if (Time.unscaledTime >= nextShadeCheck)
        {
            nextShadeCheck = Time.unscaledTime + 0.25f;
            var sun = RenderSettings.sun; bool shaded = false;
            if (sun && sun.isActiveAndEnabled && sun.intensity > 0.01f)
            {
                var ct = cam.transform; var o = ct.position - ct.up * 0.25f + ct.forward * 0.3f;
                int n = Physics.RaycastNonAlloc(o, -sun.transform.forward, sunBuf, 300f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n && !shaded; i++) if (!player || !sunBuf[i].collider.transform.IsChildOf(player.transform)) shaded = true;
            }
            armShadeWant = shaded ? 0.75f : 1f;          // (0.55 left them grey: the fill is most of their light at dawn)
        }
        armShade = Mathf.MoveTowards(armShade, armShadeWant, dt * 2f);
        // the fill the hero has in third person (HeroLight, off in first person) for the arms in his hands: from above the
        // lens and a little to the support side, on their layer alone (the guns, the world and the squad are not lit by
        // it), following the sun up to the dawn's strength as HeroLight does, and dimmed with the arms in real shade
        if (armFill)
        {
            var sun = RenderSettings.sun; var ct = cam.transform;
            float power = Mathf.Min(sun ? sun.intensity : 1f, 0.20f); if (TimeOfDay.Name == "MIDNIGHT") power *= 0.75f;
            // a fixed 0.45 m from the middle of his two hands, from the eye's side and a little above: the same light on them in
            // every pose (a lamp fixed to the lens burnt the hands white when they came up near it, behind the menu, and left
            // them grey when it was set back behind them)
            Vector3 hm = arm[0][2] && arm[1][2] ? (arm[0][2].position + arm[1][2].position) * 0.5f : ct.position + ct.forward * 0.4f;
            // (owner, 8 Dec 2026: the hand on the AK's grip, a hand's span under the eye, shone like plastic - the lamp stood
            // almost on the line of sight and threw its highlight straight back into the lens. Higher and further to the
            // support side, its highlight falls off the lens and the hand is modelled, not glazed)
            // (p74/p75: still a round hot spot on the near hand - at 0.45 m from the middle of the hands the near one was a
            // hand's length from the lamp, and a point light that close falls off over the hand itself: a flash, not daylight.
            // Now 1.4 m off, above and to the support side, its strength raised by the square of the distance (less a third):
            // the near and far hand lit alike, modelled by the angle of the light and not by its distance)
            // (9 Dec 2026: from nearly over the lens the hands were lit flat, chalky - the light now comes from the support side and
            //  above, across the hands, so the fingers and the tendons are modelled)
            Vector3 toEye = ct.position + ct.up * 0.7f - ct.right * 0.8f * WorkSide + ct.forward * 0.1f - hm;
            armFill.transform.position = hm + (toEye.sqrMagnitude > 1e-4f ? toEye.normalized : -ct.forward) * FillDist;
            armFill.intensity = Rp.Over(ArmFillShare * power * armShade * FillGain, 1f / (FillDist * FillDist));
            // (off behind the menu: at 1.4 m it reached the man on show on the outfit page - the player's body copied,
            // on the same layer, standing where the player stands - and bleached him white, p78)
            armFill.enabled = !GameStart.MenuOpen;
            armFill.color = sun ? Color.Lerp(sun.color, new Color(1f, 0.89f, 0.78f), 0.7f) : new Color(1f, 0.93f, 0.86f);
        }
        SightGloss();
        if (gunKey)
        {
            var sun = RenderSettings.sun; var ct = cam.transform;
            float power = Mathf.Min(sun ? sun.intensity : 1f, 0.20f); if (TimeOfDay.Name == "MIDNIGHT") power *= 0.6f;
            // above the gun, ahead of it and out to the side the eye looks down on: the light comes back off the top and
            // the near side of the receiver toward the eye at a glancing angle - an edge, not a glare on the lens
            var gm = model[Shown] ? model[Shown].position : ct.position + ct.forward * 0.4f;
            var dir = (ct.up * 0.8f + ct.forward * 0.55f + ct.right * HG(46, -0.35f) * WorkSide).normalized;      // (from over the support side, 9 Dec 2026: from the firing side it lit the face of the gun turned away from the eye, and the side in sight stood dark)
            // (9 Dec 2026, the owner's shots on the sights beside the modern shooter's: from ahead the light never reaches the
            //  back of the receiver and the rear sight - the faces turned to the eye - and they read as a black block. On the
            //  sights it comes from above and a little behind the eye, onto those faces)
            dir = Vector3.Slerp(dir, (ct.up * 0.9f - ct.forward * 0.4f + ct.right * 0.25f * WorkSide).normalized, aimT);
            gunKey.transform.position = gm + dir * GunKeyDist;
            gunKey.intensity = Rp.Over(power * armShade * GunKeyGain * (1f - 0.15f * aimT) * ViewModelLightingRig.KeyBoost(ct), 1f / (GunKeyDist * GunKeyDist));      // (x the low sun ahead: ViewModelLightingRig)      // (on the sights the rear sight is a hand from the eye: full, it threw bright pin-points beside the aim)
            gunKey.enabled = !GameStart.MenuOpen && !GunKeyOff;
            gunKey.color = sun ? Color.Lerp(sun.color, new Color(1f, 0.95f, 0.88f), 0.6f) : Color.white;
            if (gunRim)
            {
                // a cool rim from behind and over the firing side: the edges, the rivets and the hollows of the receiver picked out against the key
                // (owner's lighting brief, 15 Dec 2026: from the sun's side of the gun, at the time of day's share, in the sun's colour -
                //  ViewModelLightingRig; without the clock, the fixed corner and the cool colour as before)
                var rdir = ViewModelLightingRig.RimDir(ct, (ct.up * 0.7f - ct.forward * 0.6f - ct.right * 0.5f * WorkSide).normalized);
                gunRim.transform.position = gm + rdir * GunKeyDist; gunRim.intensity = gunKey.intensity * (ViewModelLightingRig.On ? ViewModelLightingRig.Rim : 0.65f); gunRim.enabled = gunKey.enabled;
                gunRim.color = ViewModelLightingRig.On ? Color.Lerp(gunKey.color, ViewModelLightingRig.SunColour, 0.6f) : Color.Lerp(gunKey.color, new Color(0.85f, 0.92f, 1f), 0.5f);
            }
        }
        if (Mathf.Abs(armShade - armShadeSet) < 0.005f) return;
        armShadeSet = armShade;
        // (the arms' own material copies, made when they were dressed: a colour on the material keeps them batched,
        //  where a property block on each of the 116 renderers did not)
        for (int m = 0; m < armM.Length; m++)
            if (armM[m]) { var c = armBase[m]; armM[m].SetColor(BaseColorId, new Color(c.r * armShade, c.g * armShade, c.b * armShade, c.a)); }
    }
    public const int AK = 0, Sniper = 1, Knife = 2, Launcher = 3, PKM = 4; const int Slots = 5;

    PlayerController player; ThirdPersonCamera rig; Camera cam;
    Transform root; public Transform Root => root;      // (the first-person gun and arms under it: TacticalWeaponPBRController)
    readonly Transform[] holder = new Transform[Slots], model = new Transform[Slots], mag = new Transform[Slots], bolt = new Transform[Slots],
        handle = new Transform[Slots], muzzle = new Transform[Slots], eject = new Transform[Slots], flash = new Transform[Slots];
    readonly Vector3[] butt = new Vector3[Slots];
    float deadT; public float DeadT => deadT; PlayerHealth health; float watchT;
    readonly Vector3[] sight = new Vector3[Slots], magHome = new Vector3[Slots], boltHome = new Vector3[Slots], handleAt = new Vector3[Slots];
    Renderer[][] renderers = new Renderer[Slots][];

    // hip poses (camera space) and how far in front of the eye the sight sits when aiming
    // Shouldered ready: the fighter stands square to the threat and the stock sits in the shoulder pocket
    // under the cheek, so the rifle runs almost straight out from under the eye - not canted across the
    // body with the butt out past the shoulder.
    static readonly Vector3[] HipPos = { new(0.078f, -0.15f, 0.32f), new(0.08f, -0.158f, 0.32f), new(0.15f, -0.17f, 0.36f), new(0.08f, -0.16f, 0.3f), new(0.08f, -0.16f, 0.32f) };
    static readonly Vector3[] HipRot = { new(0.5f, -0.8f, 1f), new(0.5f, -0.8f, 1f), new(-24f, -12f, -18f), new(0.5f, -0.8f, 1f), new(0.5f, -0.8f, 1f) };
    static readonly float[] AdsDist = { 0.27f, 0.05f, 0f, 0.17f, 0.2f };
    Renderer[] asideR; string asideKey;
    float AdsDistance(int w) => w == PKM
        ? (pkmOptic == 0 ? (mgKind == 0 ? HG(44, 0.185f) : mgKind == 1 ? HG(25, 0.150f) : mgKind == 2 ? HG(44, 0.148f) : mgKind == 3 ? HG(44, 0.170f) : HG(44, 0.155f)) : pkmOptic == 1 ? 0.172f : 0.165f)
        : w == AK && rifleOptic > 0 ? (rifleOptic == 1 ? 0.172f : 0.165f)
        : w == AK && GunFactory.RealAK ? (GunFactory.RifleAperture ? HG(122, 0.150f) : HG(43, 0.225f))      // (the AK-12: its aperture stands at the back of its cover - the eye close behind it, as behind the machine guns' rings)
        : AdsDist[w];      // (CoD cheek-weld ADS calibration: M249 15 cm through drum aperture, HK MG5 14.8 cm through diopter ring, M240B 17 cm clear of rear wings, PKM/PKP 14.8 cm over open notch)
    Vector3 Hip(int w) => w == AK && GunFactory.RealAK ? new Vector3(0.076f, -0.152f, 0.34f) : HipPos[w];   // the real AK's stock is long: hold it further out

    public int Shown { get; private set; }
    public float aimT;                       // 0 hip .. 1 aiming, set by the weapon
    public bool visible = true;
    public bool Busy => switching || Playing(knifeAnim) || Playing(reloadAnim);
    public bool KnifeBusy => Playing(knifeAnim);
    public System.Action<string> onSound;    // "magout", "magin", "boltback", "boltfwd", "swish"
    public System.Action<bool> onKnifeHit;   // heavy?
    public System.Action onEject;            // the sniper's bolt throws the case out

    // springs and smoothed states
    Vector3 recP, recPV, recR, recRV, swayR, swayP;
    float sprintT, crouchT, proneT, airT, block, lastYaw, lastPitch, time, scopeHide, lowT, closeT;
    /// <summary>Urban prone: the view-model rifle's own roll about the sight line, degrees (+ top to the left).</summary>
    public float UrbanCant { get; private set; }
    [HideInInspector] public float combatAt;          // last time there was a threat / shot / aim (set by the weapon)
    bool switching, raising; float switchStart; int switchTo;

    // key-frame animation: offsets of the gun (p, r) or of a part, over u = 0..1
    struct Key { public float u; public Vector3 p, r; public int e; public Key(float u, Vector3 p, Vector3 r, int e = 0) { this.u = u; this.p = p; this.r = r; this.e = e; } }
    class Anim { public Key[] gun, part1, part2; public float start = -1, len; public int weapon; public float side = 1; public float[] events; public string[] eventNames; public int fired; }
    Anim reloadAnim = new(), knifeAnim = new(), boltAnim = new(), inspectAnim = new();

    static Key K(float u, float px, float py, float pz, float rx, float ry, float rz, int e = 0) => new(u, new Vector3(px, py, pz), new Vector3(rx, ry, rz), e);
    static readonly Key Zero0 = K(0, 0, 0, 0, 0, 0, 0), Zero1 = K(1, 0, 0, 0, 0, 0, 0);

    public void Init(PlayerController p, ThirdPersonCamera r, Camera c)
    {
        player = p; rig = r; cam = c;
        root = new GameObject("ViewModel").transform;
        root.SetParent(cam.transform, false);
        OneCamera = System.Environment.CommandLine.Contains("-onecamera");
        if (!OneCamera)
        {
            var cg = new GameObject("FP view camera"); cg.transform.SetParent(cam.transform, false);
            vmCam = cg.AddComponent<Camera>(); vmCam.CopyFrom(cam);
            cg.transform.localPosition = Vector3.zero; cg.transform.localRotation = Quaternion.identity;
            vmCam.clearFlags = CameraClearFlags.Depth; vmCam.cullingMask = (1 << GunLayer) | (1 << ArmsLayer);
            vmCam.nearClipPlane = ViewNear; vmCam.farClipPlane = 8f; vmCam.fieldOfView = ViewFov; vmCam.depth = cam.depth + 1;
            var vd = vmCam.GetUniversalAdditionalCameraData(); vd.renderType = CameraRenderType.Overlay; vd.renderShadows = true;      // (clearFlags Depth above is its clear-depth)
            var bd = cam.GetUniversalAdditionalCameraData(); if (!bd.cameraStack.Contains(vmCam)) bd.cameraStack.Add(vmCam);
            cam.cullingMask &= ~((1 << GunLayer) | (1 << ArmsLayer));
        }
        for (int i = 0; i < Slots; i++)
        {
            holder[i] = new GameObject("Hold " + i).transform; holder[i].SetParent(root, false);
            BuildSlot(i);
            holder[i].gameObject.SetActive(i == AK);
        }
        lastYaw = rig.yaw; lastPitch = rig.pitch;
        rockSign = (Quaternion.AngleAxis(10f, Vector3.right) * Vector3.down).z > 0 ? 1f : -1f;
    }

    // one weapon's model and everything measured from it
    int mgKind = Mathf.Clamp(HeroRoster.MachineGun, 0, GunFactory.MgCount - 1), rifleOptic;
    public int RifleOptic => rifleOptic;
    void BuildSlot(int i)
    {
        model[i] = i == PKM ? GunFactory.MG(holder[i], mgKind) : i == Launcher ? RpgModel.Build(holder[i], true) : i == AK ? GunFactory.AK(holder[i]) : i == Sniper ? GunFactory.Sniper(holder[i]) : GunFactory.Knife(holder[i]);
        foreach (var t in holder[i].GetComponentsInChildren<Transform>(true)) t.gameObject.layer = GunLayer;      // (its own key: see GunLayer)
        if (!gunKey && !System.Environment.CommandLine.Contains("-nogunkey"))
        {
            var lg = new GameObject("FP gun key"); lg.transform.SetParent(root, false);
            gunKey = lg.AddComponent<Light>(); gunKey.type = LightType.Point; gunKey.range = GunKeyDist + 1.0f; gunKey.shadows = LightShadows.None;
            gunKey.cullingMask = 1 << GunLayer; gunKey.renderMode = LightRenderMode.ForcePixel; gunKey.intensity = 0f;
            var lr = new GameObject("gun rim"); lr.transform.SetParent(lg.transform.parent, false); gunRim = lr.AddComponent<Light>(); gunRim.type = LightType.Point; gunRim.range = GunKeyDist + 1.0f; gunRim.shadows = LightShadows.None;
            gunRim.cullingMask = 1 << GunLayer; gunRim.renderMode = LightRenderMode.ForcePixel; gunRim.intensity = 0f;
        }
        mag[i] = GunFactory.Find(model[i], "Magazine"); bolt[i] = GunFactory.Find(model[i], "Bolt");
        handle[i] = bolt[i] ? GunFactory.Find(bolt[i], "handle") : null;
        muzzle[i] = GunFactory.Find(model[i], "Muzzle"); eject[i] = GunFactory.Find(model[i], "Eject");
        var s = GunFactory.Find(model[i], "Sight"); sight[i] = s ? s.localPosition : Vector3.zero;
        // the rifle with an optic on it: the eye goes behind the optic's own eye point
        if (i == AK) { rifleOptic = GunFactory.RifleOpticOn(model[i]); if (rifleOptic > 0) { var so = GunFactory.RifleSetOptic(model[i], rifleOptic); if (so) sight[i] = model[i].InverseTransformPoint(so.position); } }
        if (mag[i]) magHome[i] = mag[i].localPosition;
        if (bolt[i])
        {
            boltHome[i] = bolt[i].localPosition;
            var hmf = bolt[i].GetComponentInChildren<MeshFilter>();
            handleAt[i] = hmf && hmf.sharedMesh ? bolt[i].InverseTransformPoint(hmf.transform.TransformPoint(hmf.sharedMesh.bounds.center)) : Vector3.zero;
        }
        if (i == Launcher) { butt[i] = RpgModel.Shoulder; rocket = GunFactory.Find(model[i], "Rocket"); }
        if (i != Knife) flash[i] = BuildFlash(muzzle[i]);
        if (i != Knife && mag[i])
        {
            var b = MagBox(mag[i]);
            magCentre[i] = b.center; magSize[i] = b.size;
            // the butt plate: the rear end of the whole gun, on the line of the stock (a hand's breadth under the sights)
            var whole = MagBox(model[i]);
            butt[i] = new Vector3(0, sight[i].y - 0.105f, whole.min.z + 0.012f);
            magFront[i] = new Vector3(b.center.x, b.max.y, b.max.z); magRear[i] = new Vector3(b.center.x, b.max.y, b.min.z);
            if (i == AK && GunFactory.RealAK) { magFront[i] = new Vector3(0, 0.032f, 0.205f); magRear[i] = new Vector3(0, 0.032f, 0.15f); magCentre[i] = new Vector3(0, -0.07f, 0.215f); }
            // the pack rifle: its magazine is longer and sits a little further back (top front corner, top rear corner, where the hand takes it)
            // the G36: its curved 30-round polymer magazine, the top 78 mm long under the ejection port
            if (i == AK && GunFactory.SteinAK && GunFactory.G36) { magFront[i] = new Vector3(0, 0.017f, 0.200f); magRear[i] = new Vector3(0, 0.017f, 0.122f); magCentre[i] = new Vector3(0, -0.06f, 0.175f); }
            else if (i == AK && GunFactory.SteinAK && GunFactory.Fal) { magFront[i] = new Vector3(0, 0.045f, 0.197f); magRear[i] = new Vector3(0, 0.045f, 0.121f); magCentre[i] = new Vector3(0, -0.02f, 0.16f); }     // the FAL's straight 20-round box, off its model
            else if (i == AK && GunFactory.SteinAK) { magFront[i] = new Vector3(0, 0.045f, 0.255f); magRear[i] = new Vector3(0, 0.045f, 0.125f); magCentre[i] = new Vector3(0, -0.06f, 0.2f); }
            // a rifle of the arsenal: its magazine's top corners and where the hand takes it (60 mm under the trigger line, on the
            // magazine's own curve), off its model (GunFactoryAk)
            if (i == AK && GunFactory.ArsenalRifle(GunFactory.Rifle))
            {
                var am = GunFactory.AkInfo(GunFactory.Rifle); magFront[i] = am.MagFrontV; magRear[i] = am.MagRearV;
                float mt = Mathf.InverseLerp(am.MagPivotV.y, am.MagBottomV.y, -0.06f); magCentre[i] = new Vector3(0, -0.06f, Mathf.Lerp(am.MagPivotV.z, am.MagBottomV.z, mt) + 0.004f);
            }
            if (i == AK && GunFactory.RealAK && !GunFactory.SteinAK) MagTop(mag[i], magFront[i], magRear[i]);
            if (i == AK && GunFactory.ArsenalRifle(GunFactory.Rifle)) BuildRounds(i);
            spare[i] = Instantiate(mag[i].gameObject, mag[i].parent, false).transform; spare[i].name = "Spare mag";
            if (i == AK && magRounds) { spareRounds = spare[i].Find("Mag rounds")?.GetComponent<MeshFilter>(); if (spareRounds) spareRounds.sharedMesh = Instantiate(magRounds.sharedMesh); spareShown = -1; }
            spare[i].localPosition = magHome[i]; spare[i].localRotation = Quaternion.identity; spare[i].gameObject.SetActive(false);
        }
        if (i == PKM)
        {
            var gmeta = GunFactory.GpmgInfo(mgKind);
            cover = GunFactory.Find(model[i], "Cover"); coverGrip = GunFactory.Find(model[i], "CoverGrip"); belt = GunFactory.Find(model[i], "Belt");
            mgBelt = belt ? belt.GetComponent<MgBelt>() : null; if (mgBelt) mgBelt.enabled = true;       // (15 Dec 2026: the belt of whole rounds that moves, MgBelt.cs)
            bipod = GunFactory.Find(model[i], "Bipod"); legL = GunFactory.Find(model[i], "LegL"); legR = GunFactory.Find(model[i], "LegR");
            butt[i] = new Vector3(0, 0f, gmeta.buttZ);
            var pgl = GunFactory.Find(model[i], "GripL"); if (pgl) gripL[i] = model[i].InverseTransformPoint(pgl.position);
            var pgr = GunFactory.Find(model[i], "GripR"); if (pgr) gripR[i] = model[i].InverseTransformPoint(pgr.position);
            SetPkmOptic(HeroRoster.PkmOptic);
            pkmStock = System.Array.FindAll(model[i].GetComponentsInChildren<Renderer>(true), r => r.name.StartsWith("stock") || r.name.StartsWith("butt"));
        }
        renderers[i] = model[i].GetComponentsInChildren<Renderer>(true);
        BuildHandColliders(i); BuildHeldColliders(i);
        if (i != Knife && model[i]) BuildGunTris(i);
    }

    // ---- the gun's real surface for the fingers: every part of each weapon as a mesh collider, in a physics scene of
    //      its own (the game's rays never meet them), each weapon at its own place there, in the gun's own space
    static UnityEngine.SceneManagement.Scene handScene; static PhysicsScene handPhys; static int handScenes;
    readonly Transform[] handCol = new Transform[Slots];
    void BuildHandColliders(int i)
    {
        if (i == Knife || !model[i]) return;
        if (!handScene.IsValid())
        {
            handScene = UnityEngine.SceneManagement.SceneManager.CreateScene("hands on the guns " + (++handScenes), new UnityEngine.SceneManagement.CreateSceneParameters(UnityEngine.SceneManagement.LocalPhysicsMode.Physics3D));
            handPhys = handScene.GetPhysicsScene();
        }
        if (handCol[i]) Destroy(handCol[i].gameObject);
        var root = new GameObject("hand surface " + i); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, handScene);
        root.transform.position = new Vector3(i * 20f, 0, 0); handCol[i] = root.transform;
        var gm = model[i]; int n = 0;
        foreach (var mf in gm.GetComponentsInChildren<MeshFilter>(false))
        {
            var m = mf.sharedMesh; if (!m || !m.isReadable || m.vertexCount < 3) continue;
            var mr = mf.GetComponent<MeshRenderer>(); if (!mr || !mr.enabled) continue;
            var nm = mf.name.ToLowerInvariant(); if (nm.Contains("flash") || nm.Contains("belt")) continue;
            var go = new GameObject(mf.name); go.transform.SetParent(root.transform, false);
            go.transform.localPosition = gm.InverseTransformPoint(mf.transform.position);
            go.transform.localRotation = Quaternion.Inverse(gm.rotation) * mf.transform.rotation;
            var gs = gm.lossyScale; var ms = mf.transform.lossyScale; go.transform.localScale = new Vector3(ms.x / gs.x, ms.y / gs.y, ms.z / gs.z);
            go.AddComponent<MeshCollider>().sharedMesh = m; n++;
        }
        handColCount[i] = n;
    }
    readonly int[] handColCount = new int[Slots];
    // ---- what the working hand HOLDS in a reload (the magazine, the belt box, the rocket), as a surface of its own in
    //      its own space: the gun's surface above is built with the magazine seated, so a hand bringing the fresh one to
    //      the well had its fingers "inside the magazine" there and they were opened off it, joint by joint, until they
    //      stood out straight (owner, Dec 2026: stiff fingers standing off the magazine in the reload).
    Transform cutIn; Vector3 cutAt; readonly Quaternion[] l0Buf = new Quaternion[3];
    readonly Transform[] heldCol = new Transform[Slots];
    readonly System.Collections.Generic.List<(Vector3 a, Vector3 b, Vector3 c, int mesh)>[] heldTris = new System.Collections.Generic.List<(Vector3 a, Vector3 b, Vector3 c, int mesh)>[Slots];
    public static bool ReloadFingers = true;
    const float RocketNeckZ = 0.042f;          // the PG-7's neck between the nozzle block and the warhead: 42 mm through, the one place a hand closes round it
    readonly Vector3[] heldLo = new Vector3[Slots], heldHi = new Vector3[Slots]; readonly Vector2[] heldEnds = new Vector2[Slots]; readonly Vector3[,] secC = new Vector3[Slots, 2], secH = new Vector3[Slots, 2];
    public string HeldDebug() { int w = Shown; return heldTris[w] == null ? "nothing measured" : $"{(heldHi[w] - heldLo[w]) * 1000:F0} mm, taken at {secC[w, 0] * 1000:F0}, half {secH[w, 0] * 1000:F0} mm (tactical at {secC[w, 1] * 1000:F0}, half {secH[w, 1] * 1000:F0}), scale {(w == Launcher ? (rocket ? rocket.lossyScale.x : 0) : mag[w] ? mag[w].lossyScale.x : 0):F2}"; }
    void BuildHeldColliders(int i)
    {
        if (heldCol[i]) Destroy(heldCol[i].gameObject); heldTris[i] = null;
        var src = i == Launcher ? rocket : i == Knife ? null : mag[i]; if (!src || !handScene.IsValid()) return;
        var root = new GameObject("held surface " + i); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, handScene);
        root.transform.position = new Vector3(i * 20f, 40f, 0); heldCol[i] = root.transform;
        var tris = new System.Collections.Generic.List<(Vector3 a, Vector3 b, Vector3 c, int mesh)>(); int mi = 0;
        foreach (var mf in src.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh; if (!m || !m.isReadable || m.vertexCount < 3) continue;
            var go = new GameObject(mf.name); go.transform.SetParent(root.transform, false);
            go.transform.localPosition = src.InverseTransformPoint(mf.transform.position);
            go.transform.localRotation = Quaternion.Inverse(src.rotation) * mf.transform.rotation;
            var gs = src.lossyScale; var ms = mf.transform.lossyScale; go.transform.localScale = new Vector3(ms.x / gs.x, ms.y / gs.y, ms.z / gs.z);
            go.AddComponent<MeshCollider>().sharedMesh = m;
            var v = m.vertices; var ix = m.triangles; var to = src.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var pp = new Vector3[v.Length]; for (int k = 0; k < v.Length; k++) pp[k] = to.MultiplyPoint3x4(v[k]);
            for (int k = 0; k + 2 < ix.Length; k += 3) tris.Add((pp[ix[k]], pp[ix[k + 1]], pp[ix[k + 2]], mi));
            mi++;
        }
        if (mi == 0) { Destroy(root); heldCol[i] = null; return; }
        heldTris[i] = tris;
        // where the hand takes it, off its own mesh (its own space): the whole of it, and its section at the height of
        // the middle finger for the fast reload and (lower, room for a second magazine in the hand) the tactical one;
        // a rocket: its section round the back of the warhead
        Vector3 lo = Vector3.one * 9f, hi = -lo; foreach (var tr in tris) { lo = Vector3.Min(lo, Vector3.Min(tr.a, Vector3.Min(tr.b, tr.c))); hi = Vector3.Max(hi, Vector3.Max(tr.a, Vector3.Max(tr.b, tr.c))); }
        heldLo[i] = lo; heldHi[i] = hi; float sc = Mathf.Max(1e-4f, src.lossyScale.x), H = hi.y - lo.y;
        // (15 Dec 2026) its ends where a thumb lies on one: the section 0.3 of the way up, through the middle half of its depth -
        // the PKP's box is 316 mm over all, its end where the thumb goes 14 mm in from that, and the thumb laid at the outline
        // stood 22 mm off it
        {
            float yt = lo.y + H * 0.3f, zc = (lo.z + hi.z) * 0.5f, zr = (hi.z - lo.z) * 0.25f, xa = float.PositiveInfinity, xb = float.NegativeInfinity;
            foreach (var tr in tris)
            {
                void Edge(Vector3 p, Vector3 q)
                {
                    if ((p.y - yt) * (q.y - yt) >= 0) return;
                    var x = p + (q - p) * ((yt - p.y) / (q.y - p.y)); if (Mathf.Abs(x.z - zc) > zr) return;
                    xa = Mathf.Min(xa, x.x); xb = Mathf.Max(xb, x.x);
                }
                Edge(tr.a, tr.b); Edge(tr.b, tr.c); Edge(tr.c, tr.a);
            }
            heldEnds[i] = xa <= xb ? new Vector2(xa, xb) : new Vector2(lo.x, hi.x);
        }
        for (int t = 0; t < 2; t++)
        {
            float y = Mathf.Min(lo.y + H * 0.6f, Mathf.Max(lo.y + H * (t == 0 ? 0.35f : 0.22f), lo.y + 0.045f / sc)), band = Mathf.Max(H * 0.1f, 0.008f / sc);
            Vector3 a = Vector3.one * 9f, c = -a; int n = 0;
            foreach (var tr in tris) foreach (var q in new[] { tr.a, tr.b, tr.c })
            {
                bool inBand = i == Launcher ? q.z > 0.09f && q.z < 0.15f : Mathf.Abs(q.y - y) < band; if (!inBand) continue;
                a = Vector3.Min(a, q); c = Vector3.Max(c, q); n++;
            }
            if (n < 3) { a = lo; c = hi; }
            secC[i, t] = (a + c) * 0.5f; secH[i, t] = (c - a) * 0.5f; if (i != Launcher) secC[i, t].y = y;
            if (i == Launcher)
            {
                // (the widest thing in that length was a ring of fins, 43 mm out: the hand stood open round nothing) -
                // the nearest surface to its axis where the hand is
                var ax0 = new Vector3((lo.x + hi.x) * 0.5f, (lo.y + hi.y) * 0.5f, RocketNeckZ); float near = 9f;
                foreach (var tr in tris) { float d = (ClosestOnTri(ax0, tr.a, tr.b, tr.c) - ax0).magnitude; if (d < near) near = d; }       // (a triangle of no area answers NaN: never taken)
                secC[i, t] = ax0; secH[i, t] = new Vector3(near, near, 0);
            }
        }
    }
    Transform HeldOf(int w, int kind) { var t = w == Launcher ? (kind == 7 ? rocket : null) : kind == 2 ? spare[w] : kind == 3 ? mag[w] : null; return t && t.gameObject.activeInHierarchy ? t : null; }
    /// <summary>What the working hand has in it now, and how much of the hand's pose is that hold (0..1).</summary>
    Transform HeldNow(int w, out float weight)
    {
        Transform a = HeldOf(w, lhA), b = HeldOf(w, lhB); float wa = a ? 1 - lhK : 0, wb = b ? lhK : 0;
        if (a && b && a == b) { weight = 1; return a; }
        if (wb > wa) { weight = wb; return b; }
        weight = wa; return a;
    }
    static bool OnGun(int kind) => kind == 0 || kind == 4 || kind == 9 || kind == 14;
    void OnDestroy() { foreach (var c in handCol) if (c) Destroy(c.gameObject); foreach (var c in heldCol) if (c) Destroy(c.gameObject); }
    static readonly Collider[] handHits = new Collider[4];
    int settleW = -1; public static int SettleOpened, SettleClosed;
    public string SettleDebug() => $"learned on the firing middle finger {(settleW >= 0 ? $"{openAdd[settleW, 0, 1, 0]:F0}/{openAdd[settleW, 0, 1, 1]:F0}/{openAdd[settleW, 0, 1, 2]:F0} deg, tries {openTries[settleW, 0]}" : "-")}; settle on slot {settleW} (shown {Shown}), surface parts {(settleW >= 0 ? handColCount[settleW] : -1)}, opened {SettleOpened}, closed {SettleClosed}, hand lifted {SeatPushed}, support hand raised {SeatRaised}, joints opened by the exact test {FingersOpened}";

    /// <summary>A length of finger (a capsule round the bones) cuts into the gun.</summary>
    bool Cuts(Vector3 a, Vector3 b, float r)
    {
        var gm = cutIn ? cutIn : model[settleW]; var off = cutIn ? cutAt : handCol[settleW].position; float s = 1f / Mathf.Max(1e-4f, gm.lossyScale.x);
        return handPhys.OverlapCapsule(gm.InverseTransformPoint(a) + off, gm.InverseTransformPoint(b) + off, r * s, handHits, ~0, QueryTriggerInteraction.Ignore) > 0;
    }
    /// <summary>A bone from joint 'from' on crosses the gun's surface (its line, end to end): what FingerCuts misses when a
    /// knuckle rests on the gun and the bone goes in within the first third of its length - closing on, the whole bone
    /// ends up inside, where no surface is touched any more (the FAL's middle finger went 12 mm into its grip so).</summary>
    bool BoneThrough(Transform[] f, int from)
    {
        var gm = cutIn ? cutIn : model[settleW]; var off = cutIn ? cutAt : handCol[settleW].position;
        for (int j = from; j < 3; j++)
        {
            if (!f[j]) continue;
            Vector3 a = gm.InverseTransformPoint(f[j].position) + off, b = gm.InverseTransformPoint(j < 2 && f[j + 1] ? f[j + 1].position : Tip(f)) + off;
            var d = b - a; float len = d.magnitude; if (len < 1e-5f) continue;
            if (handPhys.Raycast(a, d / len, len, ~0, QueryTriggerInteraction.Ignore)) return true;
        }
        return false;
    }
    static Vector3 Tip(Transform[] f) { var last = f[2] ? f[2] : f[1] ? f[1] : f[0]; if (last.childCount > 0) return last.GetChild(0).position; var prev = last.parent; return last.position + (last.position - prev.position) * 0.8f; }
    bool FingerCuts(Transform[] f, int from, float r)
    {
        for (int j = from; j < 3; j++)
        {
            if (!f[j]) continue;
            var next = j < 2 && f[j + 1] ? f[j + 1].position : Tip(f);
            // from a third of the way along: a joint resting on the gun is not a finger through it
            if (Cuts(Vector3.Lerp(f[j].position, next, 0.33f), next, r)) return true;
        }
        return false;
    }

    bool SegCuts(Transform[] f, int j, float r)
    {
        if (!f[j]) return false; var next = j < 2 && f[j + 1] ? f[j + 1].position : Tip(f);
        return Cuts(Vector3.Lerp(f[j].position, next, 0.33f), next, r);
    }

    // ---- the hand's seat on its grip, from the gun's own triangles (exact where parts overlap): for each weapon and
    //      each hand's role, over the first frames it is held, the knuckles and the palm are tested; any sunk in the
    //      gun moves the hand out the shortest way, and the correction is kept in the gun's space from then on.
    readonly System.Collections.Generic.List<(Vector3 a, Vector3 b, Vector3 c, int mesh)>[] gunTris = new System.Collections.Generic.List<(Vector3 a, Vector3 b, Vector3 c, int mesh)>[Slots];
    float seatSide; readonly Vector3[,] seatOfs = new Vector3[Slots, 2]; readonly int[,] seatTries = new int[Slots, 2];
    static readonly Vector3[] parityDirs = { new Vector3(0.577f, 0.613f, 0.540f).normalized, new Vector3(-0.71f, 0.33f, -0.62f).normalized, new Vector3(0.21f, -0.86f, 0.46f).normalized };
    void BuildGunTris(int i)
    {
        var tris = new System.Collections.Generic.List<(Vector3 a, Vector3 b, Vector3 c, int mesh)>(); int mi = 0; var gm = model[i];
        foreach (var mf in gm.GetComponentsInChildren<MeshFilter>(false))
        {
            var m = mf.sharedMesh; if (!m || !m.isReadable) continue;
            var mr = mf.GetComponent<MeshRenderer>(); if (!mr || !mr.enabled) continue;
            var nm = mf.name.ToLowerInvariant(); if (nm.Contains("flash")) continue;
            var v = m.vertices; var ix = m.triangles; var to = gm.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var pp = new Vector3[v.Length]; for (int k = 0; k < v.Length; k++) pp[k] = to.MultiplyPoint3x4(v[k]);
            for (int k = 0; k + 2 < ix.Length; k += 3) tris.Add((pp[ix[k]], pp[ix[k + 1]], pp[ix[k + 2]], mi));
            mi++;
        }
        gunTris[i] = tris; seatOfs[i, 0] = seatOfs[i, 1] = Vector3.zero; seatTries[i, 0] = seatTries[i, 1] = 0;
        openTries[i, 0] = openTries[i, 1] = 0; inTries[i] = 0; inLast[i] = Vector3.zero; for (int r = 0; r < 2; r++) for (int f = 0; f < 5; f++) for (int j = 0; j < 3; j++) openAdd[i, r, f, j] = 0;
    }
    /// <summary>How deep a point (gun space) lies in the gun, and the nearest point of its surface (0 if it is outside).</summary>
    float SunkIn(int w, Vector3 q, out Vector3 surface)
    {
        return SunkInTris(gunTris[w], q, out surface);
    }
    sealed class TriBounds { public Vector3[] c; public float[] r; public int n; public Vector3 lo, hi; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<System.Collections.Generic.List<(Vector3 a, Vector3 b, Vector3 c, int mesh)>, TriBounds> triBounds = new System.Runtime.CompilerServices.ConditionalWeakTable<System.Collections.Generic.List<(Vector3 a, Vector3 b, Vector3 c, int mesh)>, TriBounds>();
    static TriBounds TriBoundsOf(System.Collections.Generic.List<(Vector3 a, Vector3 b, Vector3 c, int mesh)> tris)
    {
        if (triBounds.TryGetValue(tris, out var bd) && bd.n == tris.Count) return bd;
        if (bd != null) triBounds.Remove(tris);
        bd = new TriBounds { c = new Vector3[tris.Count], r = new float[tris.Count], n = tris.Count, lo = Vector3.one * 1e9f, hi = Vector3.one * -1e9f };
        for (int i = 0; i < tris.Count; i++)
        {
            var t = tris[i]; var m = (t.a + t.b + t.c) / 3f; bd.c[i] = m;
            bd.lo = Vector3.Min(bd.lo, Vector3.Min(t.a, Vector3.Min(t.b, t.c))); bd.hi = Vector3.Max(bd.hi, Vector3.Max(t.a, Vector3.Max(t.b, t.c)));
            bd.r[i] = Mathf.Sqrt(Mathf.Max((t.a - m).sqrMagnitude, Mathf.Max((t.b - m).sqrMagnitude, (t.c - m).sqrMagnitude))) + 1e-5f;
        }
        triBounds.Add(tris, bd); return bd;
    }
    static float SunkInTris(System.Collections.Generic.List<(Vector3 a, Vector3 b, Vector3 c, int mesh)> tris, Vector3 q, out Vector3 surface)
    {
        surface = q; if (tris == null) return 0f;
        // (Round 4 cost: every triangle tested exactly was 5 ms a frame while the palm learns its seat - 1.5 s after each change
        //  of gun, optic or shoulder. Each triangle now has a bounding sphere, kept with its list: a triangle whose sphere is
        //  further than the best so far, or off the ray, is passed over without the exact test. The same answers, ~5x fewer tests)
        var bd = TriBoundsOf(tris); var cs = bd.c; var rs = bd.r;
        float best = 9f, bestR = 3f;
        for (int i = 0; i < tris.Count; i++)
        {
            float far = bestR + rs[i]; if ((q - cs[i]).sqrMagnitude > far * far) continue;
            var tr = tris[i]; var c = ClosestOnTri(q, tr.a, tr.b, tr.c); float d = (c - q).sqrMagnitude; if (d < best) { best = d; bestR = Mathf.Sqrt(d); surface = c; }
        }
        best = Mathf.Sqrt(best); if (best > 0.04f) return 0f;
        // (15 Dec 2026: a point beyond the box round every triangle is outside the thing, whatever the rays say - an open mesh
        //  (the M249's belt pouch, open at its mouth) gave an odd count from under its floor: a fingertip 5 mm below it "inside")
        if (q.x < bd.lo.x || q.y < bd.lo.y || q.z < bd.lo.z || q.x > bd.hi.x || q.y > bd.hi.y || q.z > bd.hi.z) return 0f;
        var votes = new System.Collections.Generic.Dictionary<int, int>(); var cross = new System.Collections.Generic.Dictionary<int, int>();
        foreach (var dir in parityDirs)
        {
            cross.Clear();
            for (int i = 0; i < tris.Count; i++)
            {
                var wv = cs[i] - q; float t = Vector3.Dot(wv, dir), r = rs[i]; if (t < -r || wv.sqrMagnitude - t * t > r * r) continue;      // (its sphere behind the point or off the ray)
                var tr = tris[i]; if (RayTri(q, dir, tr.a, tr.b, tr.c)) cross[tr.mesh] = (cross.TryGetValue(tr.mesh, out var c) ? c : 0) + 1;
            }
            foreach (var kv in cross) if ((kv.Value & 1) == 1) votes[kv.Key] = (votes.TryGetValue(kv.Key, out var c2) ? c2 : 0) + 1;
        }
        foreach (var kv in votes) if (kv.Value >= 2) return best;
        return 0f;
    }
    /// <summary>One step of seating a hand: the knuckles (where the fingers leave the palm) and the palm cannot be bent
    /// out of the gun, so if any is sunk in it the whole hand comes off the shortest way, a finger's half thickness clear.</summary>
    void SeatStep(int h, bool support)
    {
        int w = settleW, role = support ? 1 : 0; if (w < 0 || w == Knife || gunTris[w] == null || seatTries[w, role] >= 10 || !midH[h]) return;
        if (Playing(reloadAnim) || sprintT > 0.2f) return;
        var gm = model[w]; var hand = arm[h][2];
        var pts = new System.Collections.Generic.List<Vector3>();
        for (int i = 0; i < 5; i++) if (fing[h][i][0]) pts.Add(fing[h][i][0].position);
        pts.Add(hand.position); pts.Add(Vector3.Lerp(hand.position, midH[h].position, 0.5f)); pts.Add(midH[h].position);
        float worst = 0; Vector3 way = Vector3.zero;
        foreach (var pw in pts)
        {
            var q = gm.InverseTransformPoint(pw); float d = SunkIn(w, q, out var surf);
            if (d > worst) { worst = d; way = (surf - q).normalized; }
        }
        seatTries[w, role]++;
        if (worst <= 0) { seatTries[w, role] = 10; return; }
        seatOfs[w, role] += way * (worst + 0.008f); SeatPushed++;
    }

    /// <summary>The fingers against the gun's real surface, after they have been put round the grip: a joint whose length
    /// of finger cuts into the gun opens until it lies on it; a finger that should be closed on the gun but whose tip
    /// stands off it closes until it touches. (The owner: "no finger through the body of the gun, no slack grip, no
    /// finger out of its place".)</summary>
    // a support fingertip above the top of the AK's lower handguard (gun space), where a grip round it never reaches
    bool TipHigh(Transform[] f) => settleW == AK && GunFactory.RealAK && !GunFactory.Fal && !GunFactory.G36 && model[AK]
        && (model[AK].InverseTransformPoint(Tip(f)).y > (AtSights ? HG(24, 0.078f) : HG(373, 0.060f)) || (!AtSights && f[2] && model[AK].InverseTransformPoint(f[2].position).y > HG(374, 0.064f)));
    // (owner, 16 Dec 2026: no finger standing in the eye's line beside the rear sight.) How far a support finger on the AK is
    // from lying on the far side of the handguard, in metres: its tip and last joint higher than the wood's side, or standing
    // out from it. 0: it lies on it
    // (at the ready the eye looks down the far side and the fingertips stop low on the wood, opened; on the sights the hand sits
    //  turned otherwise, and opened they stood out like sticks: there they hook in instead)
    bool AtSights => aimT > 0.5f;
    float StandsOff(Transform[] f)
    {
        if (settleW != AK || !GunFactory.RealAK || GunFactory.Fal || GunFactory.G36 || !model[AK] || !f[2]) return 0f;
        Vector3 t = model[AK].InverseTransformPoint(Tip(f)), l = model[AK].InverseTransformPoint(f[2].position);
        return Mathf.Max(0f, t.y - HG(370, 0.066f)) + Mathf.Max(0f, l.y - HG(370, 0.066f)) + Mathf.Max(0f, Mathf.Abs(t.x) - HG(371, 0.036f));
    }
    void Settle(int h, bool support, bool wrapped = false)
    {
        if (settleW < 0 || settleW == Knife || !handCol[settleW] || handColCount[settleW] == 0 || !midH[h] || !idxH[h] || !litH[h]) return;
        var hand = arm[h][2]; var fs = fing[h];
        Vector3 aF = (midH[h].position - hand.position).normalized, axis = (idxH[h].position - litH[h].position).normalized;
        var palm = Vector3.Cross(aF, axis).normalized * (h == 0 ? 1 : -1);
        const float R = 0.0065f, step = 4f; bool learning = false;
        bool work = support && ReloadFingers && (settleW != Launcher || (RocketMode & 4) != 0) && Playing(reloadAnim) && reloadAnim.weapon == settleW;
        // (15 Dec 2026, owner: joints bent past what a hand can. A finger cutting the gun was opened 4 deg at a time while its
        //  bone cut - up to 56 deg, and the learned opening up to 60 more - and a first bone whose capsule starts at a knuckle
        //  lying on the wood cuts however far it opens: the AK's firing knuckles came out of the wrap at +14 deg and left here at
        //  -24..-57, laid back. A joint now opens no further than a hand's joint opens, and closes no further than it closes
        //  (HandAnatomy's range); the thumb keeps the old way. -hg 348 0: off)
        var an = HG(348, 1f) > 0.5f && !(support && Playing(reloadAnim)) ? anat[h] : null;      // (not the reload's working hand - the launcher's too: held to range, the RPG's fingers stayed 18-20 mm in the round)
        bool Opens(int fi, int fj) => an == null || fi == 4 || an.Bend(fi, fj) - step >= HandAnatomy.FlexMin[fj];
        bool Closes(int fi, int fj) => an == null || fi == 4 || an.Bend(fi, fj) + step <= HandAnatomy.FlexMax[fj];
        // (how many steps a joint may still close, read once - not before every step: 0.33 -> 0.45 ms a frame)
        int CloseRoom(int fi, int fj) => an == null || fi == 4 ? 99 : Mathf.FloorToInt((HandAnatomy.FlexMax[fj] - an.Bend(fi, fj)) / step);
        // (V5 cost: the search below asks the physics about a thousand times a frame - 4 ms of the arms' 9. The hand holds
        //  still on the gun, so the full search runs one frame in four (the hands on different frames) and in between the
        //  steps it found are turned at once; on anything that moves the hand on the gun - a new weapon or role, the aim
        //  coming or going, learning - it runs every frame)
        int key = settleW * 2 + (support ? 1 : 0);
        bool trigNow = !support && trigT > 0.5f;      // (and on the frame the trigger finger goes onto the trigger or comes off it: searched one frame in eight, its new place came up to 0.13 s late, a 32 deg jump)
        bool full = work || setKey[h] != key || trigNow != setTrig[h] || (aimT > 0.01f && aimT < 0.99f) || openTries[settleW, support ? 1 : 0] < 30 || (HG(364, 1f) > 0.5f ? ((Time.frameCount + h * 4) & 7) == 0 : ((Time.frameCount + h * 2) & 3) == 0);      // (15 Dec 2026: one frame in eight - the steps the hands' joints are shown at are held to 180 deg a second while the hold stands (SteadyFingers), and the arms' cost back to 0.36 ms; -hg 364 0: one in four)
        settleFull[h] = full; setTrig[h] = trigNow;
        setKey[h] = key;
        float wHeld = 0, wGun = 1, w0 = 1; Transform held = null;
        if (work)
        {
            held = HeldNow(settleW, out wHeld); if (!heldCol[settleW]) held = null;
            wGun = (OnGun(lhA) ? 1 - lhK : 0) + (OnGun(lhB) ? lhK : 0); w0 = (lhA == 0 ? 1 - lhK : 0) + (lhB == 0 ? lhK : 0);
        }
        for (int i = 0; i < 5; i++)
        {
            var f = fs[i]; if (!f[0]) continue;
            bool thumb = i == 4; var ax = thumb ? aF : axis;
            // (owner, 16 Dec 2026, his eye on the sights: the firing thumb stood straight up beside the receiver, 82-97 mm from the
            //  place the wrap gave it round the back of the grip. Laid there it lies ON the grip, its whole length touching - and
            //  this search opened it while it touched, 4 deg a step up to 56 a joint, until it stood clear of the gun, up in the
            //  eye's line. A thumb wrapped round the pistol grip is the grip: it stays as the wrap lays it. -hg 368 0: as before)
            if (thumb && wrapped && !support && !work && HG(368, 1f) > 0.5f)
            {
                for (int j = 0; j < 3; j++) { setOpenN[h, i, j] = 0; setHighN[h, i, j] = 0; setCloseN[h, 0, i, j] = 0; setCloseN[h, 1, i, j] = 0; }
                continue;
            }
            bool trigger = !support && i == 0 && trigT > 0.5f;
            float r = trigger ? 0.0045f : R;
            // which way closes it (towards the palm). A finger bends about the knuckle line, turning from the way the hand
            // points towards the palm: that gives the way from the hand alone. (It was found by turning the finger and
            // watching its tip - but a finger wrapped more than half way round a grip, as the FAL's middle finger at
            // 195 deg, has its tip coming back towards the palm side: the test turned round, and every "opening" step
            // drove that finger 12 mm into the grip.) The thumb, turned about another line, keeps the old test.
            float sgn;
            if (!thumb) sgn = Vector3.Dot(Vector3.Cross(ax, aF), palm) >= 0 ? 1 : -1;
            // (owner, 15 Dec 2026: "the fingers tremble on what they hold ... the support hand on the handguard while firing". It
            //  was the support thumb: laid along the handguard its tip goes nearly as far toward the palm turned either way, the
            //  test below came out one way one frame and the other the next, and the thumb was opened up to 56 deg one way or
            //  the other - 90-150 deg flicks on half the frames, held still or firing. Its own hinge (HandAnatomy) says which way
            //  closes it, the same every frame. -hg 353 0: the old test)
            else if (anat[h] != null && HG(353, 1f) > 0.5f) { ax = anat[h].Hinge(4, 0); sgn = 1; }
            else
            {
                var before = f[0].rotation;
                f[0].rotation = Quaternion.AngleAxis(20f, ax) * before; float plus = Vector3.Dot(Tip(f) - f[0].position, palm);
                f[0].rotation = Quaternion.AngleAxis(-20f, ax) * before; float minus = Vector3.Dot(Tip(f) - f[0].position, palm);
                f[0].rotation = before; sgn = plus >= minus ? 1 : -1;
            }
            if (work)
            {
                // the working hand in a reload: against the gun only as far as its pose is a hold ON the gun (handguard,
                // charging handle, top cover), and against what it holds as far as it is a hold on that - the fingers
                // opened off the magazine where they cut it and closed onto it where they stand off, joint by joint
                var l0 = l0Buf; for (int j = 0; j < 3; j++) if (f[j]) l0[j] = f[j].localRotation;
                if (wGun > 0.01f)
                {
                    for (int j = 0; j < 3; j++) { if (!f[j]) continue; for (int k = 0; k < 14 && SegCuts(f, j, r) && Opens(i, j); k++) f[j].rotation = Quaternion.AngleAxis(-step * sgn, ax) * f[j].rotation; }
                    for (int j = 0; j < 3; j++) if (f[j]) { var la = f[j].localRotation; f[j].localRotation = Quaternion.Slerp(l0[j], la, wGun); }
                    if (w0 > 0.01f) for (int j = 0; j < 3; j++) if (f[j] && openAdd[settleW, 1, i, j] != 0) f[j].rotation = Quaternion.AngleAxis(-openAdd[settleW, 1, i, j] * w0 * sgn, ax) * f[j].rotation;
                }
                if (held && wHeld > 0.01f && !(thumb && wrapped))
                {
                    for (int j = 0; j < 3; j++) if (f[j]) l0[j] = f[j].localRotation;
                    cutIn = held; cutAt = heldCol[settleW].position;
                    for (int j = 0; j < 3; j++) { workOpen[i, j] = 0; workClose[i, j] = 0; if (!f[j]) continue; for (int k = 0; k < 14 && SegCuts(f, j, r) && Opens(i, j); k++) { f[j].rotation = Quaternion.AngleAxis(-step * sgn, ax) * f[j].rotation; workOpen[i, j]++; } }
                    for (int pass = 0; pass < 2; pass++)
                        for (int j = 0; j < 3; j++)
                        {
                            if (!f[j]) continue;
                            var st = f[j].rotation; bool met = false;
                            int kc = 0;
                            for (int k = 0; k < 9; k++)
                            {
                                if (!Closes(i, j)) break;
                                f[j].rotation = Quaternion.AngleAxis(step * sgn, ax) * f[j].rotation; kc++;
                                if (FingerCuts(f, j, R) || BoneThrough(f, j)) { f[j].rotation = Quaternion.AngleAxis(-step * sgn, ax) * f[j].rotation; kc--; met = true; break; }
                            }
                            // nothing there to close on: as it was - but a finger is never left out straight in a hold: on the second
                            // pass its middle and last joints keep 16 deg of the closing, a finger's own curl in a fist (15 Dec 2026)
                            if (!met) { f[j].rotation = pass == 1 && j >= 1 && i < 4 && HG(341, 1f) > 0.5f ? Quaternion.AngleAxis(step * sgn * 4, ax) * st : st; kc = -1; }
                            workClose[i, j] = pass == 0 ? kc : workClose[i, j] * 100 + kc;
                        }
                    cutIn = null;
                    for (int j = 0; j < 3; j++) if (f[j]) { var la = f[j].localRotation; f[j].localRotation = Quaternion.Slerp(l0[j], la, wHeld); }
                }
                continue;
            }
            // open each joint, from the knuckle out, while its own length of finger cuts into the gun (only its own: the
            // first bone lying on a handguard used to straighten the whole finger off it, the tips standing in the air)
            if (!full)
            {
                // (between the searches: the steps the last one found, each joint turned at once)
                for (int j = 0; j < 3; j++) if (f[j] && setOpenN[h, i, j] != 0) f[j].rotation = Quaternion.AngleAxis(-step * sgn * setOpenN[h, i, j], ax) * f[j].rotation;
                for (int pass = 0; pass < 2; pass++) for (int j = 0; j < 3; j++) if (f[j] && setCloseN[h, pass, i, j] != 0) f[j].rotation = Quaternion.AngleAxis(step * sgn * setCloseN[h, pass, i, j], ax) * f[j].rotation;
                for (int j = 2; j >= 0; j--) if (f[j] && setHighN[h, i, j] != 0) f[j].rotation = Quaternion.AngleAxis(-step * sgn * setHighN[h, i, j], ax) * f[j].rotation;
            }
            for (int j = 0; j < 3 && full; j++)
            {
                if (!f[j]) continue;
                // (the firing hand round its pistol grip and the trigger finger keep the old way: all beyond the joint)
                int n = 0;
                for (int k = 0; k < 14 && (support ? SegCuts(f, j, r) : FingerCuts(f, j, r)) && Opens(i, j); k++) { f[j].rotation = Quaternion.AngleAxis(-step * sgn, ax) * f[j].rotation; SettleOpened++; n++; }
                setOpenN[h, i, j] = n;
                // (a joint already as open as a hand's opens, its bone still in the wood: the joint before it opens instead -
                //  the support index fingers' tips 0-2 mm in the handguards at the sights)
                if (an != null && j > 0 && f[j - 1])
                    for (int k = 0; k < 4 && (support ? SegCuts(f, j, r) : FingerCuts(f, j, r)) && !Opens(i, j) && Opens(i, j - 1); k++) { f[j - 1].rotation = Quaternion.AngleAxis(-step * sgn, ax) * f[j - 1].rotation; SettleOpened++; setOpenN[h, i, j - 1]++; }
            }
            // a finger that belongs on the gun with its tip in the air: close it onto the surface - the knuckle until the
            // finger meets the gun, then the middle joint, then the last, each on its own (one joint touching first no
            // longer stops the rest: the fingers wrap round the handguard instead of standing off it)
            // (the support thumb too: laid on the side of the handguard, not in the air - unless the wrap has laid it there
            // already: closed again about the line the hand points along, under the handguard, it was turned up off the
            // side until it stood straight up beside the wood, its pad to the rear - the "broken" left thumb)
            bool belongs = thumb ? !wrapped : !(i == 0 && !support && !trigger);
            bool still = !Playing(reloadAnim) && sprintT <= 0.2f;
            if (full) for (int pass = 0; pass < 2; pass++) for (int j = 0; j < 3; j++) { setCloseN[h, pass, i, j] = 0; setHighN[h, i, j] = 0; }
            if (full && belongs && !trigger && still && (support || !FingerCuts(f, 1, R + 0.012f)))
            {
                for (int pass = 0; pass < 2; pass++)
                    for (int j = 0; j < 3; j++)
                    {
                        if (!f[j]) continue;
                        int n = 0, room = CloseRoom(i, j);
                        for (int k = 0; k < 9 && k < room; k++)
                        {
                            f[j].rotation = Quaternion.AngleAxis(step * sgn, ax) * f[j].rotation; SettleClosed++; n++;
                            if (FingerCuts(f, j, R) || BoneThrough(f, j) || (support && TipHigh(f))) { f[j].rotation = Quaternion.AngleAxis(-step * sgn, ax) * f[j].rotation; n--; break; }
                        }
                        setCloseN[h, pass, i, j] = n;
                    }
            }
            // (8 Dec 2026, the new framing looks down the far side of the rifle: a support finger closing round the lower
            //  handguard with nothing to meet went on up over the top, its tip standing over the receiver by the rear sight.
            //  The tips stop at the top of the lower handguard, under the gas tube, where a real grip stops)
            // (and a finger still high, or straight out from the wood - opened by the line below, the little finger stood out like a
            //  stick: it hooks in, its knuckle opening while its middle and last joints close, until it lies along the far side)
            if (full && support && still && !thumb && belongs && AtSights && HG(372, 1f) > 0.5f)
            {
                float bad = StandsOff(f);
                for (int it = 0; it < 24 && bad > 0.002f; it++)
                {
                    int bj = -1, bd = 0; float best = bad - 0.0003f;
                    for (int j = 0; j < 3; j++)
                        for (int d = -1; d <= 1; d += 2)
                        {
                            if (!f[j] || (d > 0 ? CloseRoom(i, j) < 1 : !Opens(i, j))) continue;
                            f[j].rotation = Quaternion.AngleAxis(step * sgn * d, ax) * f[j].rotation;
                            float v = StandsOff(f); if (v < best && !(d > 0 && (FingerCuts(f, j, r) || BoneThrough(f, j)))) { best = v; bj = j; bd = d; }
                            f[j].rotation = Quaternion.AngleAxis(-step * sgn * d, ax) * f[j].rotation;
                        }
                    if (bj < 0) break;
                    f[bj].rotation = Quaternion.AngleAxis(step * sgn * bd, ax) * f[bj].rotation; setCloseN[h, 1, i, bj] += bd; bad = best;
                }
            }
            if (full && support && still && !thumb)
                for (int j = 2; j >= 0; j--) { if (!f[j]) continue; int n = 0; for (int k = 0; k < 14 && TipHigh(f) && Opens(i, j); k++) { f[j].rotation = Quaternion.AngleAxis(-step * sgn, ax) * f[j].rotation; n++; } setHighN[h, i, j] = n; }
            // the exact test (the gun's own triangles: a capsule wholly inside a part touches none of its faces, so the
            // physics above never sees the deepest ones): a joint or the tip inside the gun opens the joint before it;
            // what was learned in the first moments a weapon is held is kept for it, hand by hand, from then on
            int role = support ? 1 : 0, w = settleW;
            for (int j = 0; j < 3; j++) if (f[j] && openAdd[w, role, i, j] != 0) f[j].rotation = Quaternion.AngleAxis(-openAdd[w, role, i, j] * sgn, ax) * f[j].rotation;
            if (still && gunTris[w] != null && openTries[w, role] < 30)
            {
                var gm = model[w];
                // how deep the finger lies in the gun, joints and tip together
                float Depth() { float d = 0; for (int k = 1; k <= 3; k++) { if (k < 3 && !f[k]) continue; d += SunkIn(w, gm.InverseTransformPoint(k < 3 ? f[k].position : Tip(f)), out _); } return d; }
                for (int k = 1; k <= 3; k++)
                {
                    if (k < 3 && !f[k]) continue;
                    if (SunkIn(w, gm.InverseTransformPoint(k < 3 ? f[k].position : Tip(f)), out _) <= 0) continue;
                    int pj = k - 1; while (pj > 0 && !f[pj]) pj--;
                    if (!f[pj]) break;
                    // straightening the joint before it is not always the way out (a finger round a pistol grip
                    // straightened drives its tip into the grip): the joint opened, the joint closed, or the whole
                    // finger lifted at the knuckle - whichever leaves it least in the gun
                    float now = Depth(), bestD = now; int bj = -1; float bs = 0;
                    foreach (var (cj, cs) in new[] { (pj, -step), (pj, step), (0, -step) })
                    {
                        if (!f[cj] || Mathf.Abs(openAdd[w, role, i, cj] - cs) > 60f || (cs < 0 ? !Opens(i, cj) : !Closes(i, cj))) continue;
                        var keep = f[cj].rotation; f[cj].rotation = Quaternion.AngleAxis(cs * sgn, ax) * keep;
                        float d = Depth(); f[cj].rotation = keep;
                        if (d < bestD - 1e-4f) { bestD = d; bj = cj; bs = cs; }
                    }
                    if (bj >= 0)
                    {
                        openAdd[w, role, i, bj] -= bs; f[bj].rotation = Quaternion.AngleAxis(bs * sgn, ax) * f[bj].rotation;
                        FingersOpened++; learning = true;
                    }
                    break;
                }
            }
        }
        if (settleW >= 0 && settleW != Knife && openTries[settleW, support ? 1 : 0] < 30 && !Playing(reloadAnim) && sprintT <= 0.2f)
            openTries[settleW, support ? 1 : 0] += learning ? 1 : 3;      // (ten clean frames in a row, or thirty in all, and it is settled)
    }
    readonly float[,,,] openAdd = new float[Slots, 2, 5, 3]; readonly int[,] openTries = new int[Slots, 2];
    readonly int[,] workOpen = new int[5, 3], workClose = new int[5, 3];      // (the test's: what the last reload settle did to each finger on what it holds)
    readonly int[,,] setOpenN = new int[2, 5, 3], setHighN = new int[2, 5, 3]; readonly int[,,,] setCloseN = new int[2, 2, 5, 3]; readonly int[] setKey = { -1, -1 };
    public static int FingersOpened;

    /// <summary>The other machine gun in the hands (0 PKM, 1 M249, 2 HK MG5, 3 M240B, 4 PKP): the old model goes, the new one is measured afresh.</summary>
    public void RebuildMg(int kind)
    {
        mgKind = Mathf.Clamp(kind, 0, GunFactory.MgCount - 1); if (!holder[PKM]) return;
        for (int k = holder[PKM].childCount - 1; k >= 0; k--) DestroyImmediate(holder[PKM].GetChild(k).gameObject);
        reloadAnim.start = -1; bipodT = 0;
        for (int h = 0; h < 2; h++) { openTries[PKM, h] = 0; for (int f = 0; f < 5; f++) for (int j = 0; j < 3; j++) openAdd[PKM, h, f, j] = 0; }
        BuildSlot(PKM);
    }

    /// <summary>The other Kalashnikov in the hands (AK-47 or AK-74): the old model goes, the new one is measured afresh.</summary>
    public void RebuildRifle()
    {
        if (!holder[AK]) return;
        for (int k = holder[AK].childCount - 1; k >= 0; k--) DestroyImmediate(holder[AK].GetChild(k).gameObject);
        if (reloadAnim.weapon == AK) reloadAnim.start = -1;
        for (int h = 0; h < 2; h++) { openTries[AK, h] = 0; for (int f = 0; f < 5; f++) for (int j = 0; j < 3; j++) openAdd[AK, h, f, j] = 0; }
        BuildSlot(AK);
    }

    /// <summary>The other SVD in the hands (with or without the suppressor): the old model goes, the new one is measured afresh.</summary>
    public void RebuildSniper()
    {
        if (!holder[Sniper]) return;
        for (int k = holder[Sniper].childCount - 1; k >= 0; k--) DestroyImmediate(holder[Sniper].GetChild(k).gameObject);
        if (reloadAnim.weapon == Sniper) reloadAnim.start = -1;
        BuildSlot(Sniper);
        var gl = GunFactory.Find(model[Sniper], "GripL"); if (gl) gripL[Sniper] = model[Sniper].InverseTransformPoint(gl.position);
        svdWrap = gl && GunFactory.Find(model[Sniper], "svd handguard");
    }

    // ---------- the PKM: which sight is on it, its top cover, its belt and its bipod ----------
    float coverShut;
    Transform cover, coverGrip, belt, bipod, legL, legR; int pkmOptic, pkmEv; float bipodT; Renderer[] pkmStock;
    // (15 Dec 2026, owner: "the belt is only a picture - it must move when firing"; then: "it must move as the body moves, as the gun
    //  changes hands and as the box is changed") the belt is MgBelt's now: whole rounds in their links, drawn one link in by each
    //  round, swinging with the gun, shortening as it runs out; here only what it is doing - at rest, or in the reload (PkmReload)
    MgBelt mgBelt; float beltLayK, beltSeatK;
    public static int BeltSteps { get => MgBelt.Steps; set => MgBelt.Steps = value; }
    public static float BeltMaxShift { get => MgBelt.MaxShift; set => MgBelt.MaxShift = value; }
    /// <summary>The rounds left on the machine gun's belt (WeaponController, each frame).</summary>
    public void SetBeltRounds(int n) { if (mgBelt) mgBelt.rounds = n; }
    void BeltFeed()
    {
        if (!mgBelt) return;
        if (!(Playing(reloadAnim) && reloadAnim.weapon == PKM)) { mgBelt.mode = MgBelt.Mode.Rest; mgBelt.box = null; }
    }
    // in the reload: with the old box while it is there and the cover is up; two rounds out of the new box's mouth; from "go"
    // the hand's: lifted out of the mouth and over onto the tray by "up", pressed home against the stop by "seat"
    void BeltReload(float T, float open, float go, float up, float seat)
    {
        if (!mgBelt) return;
        bool oldThere = mag[PKM] && mag[PKM].gameObject.activeSelf && !dropped, newThere = spare[PKM] && spare[PKM].gameObject.activeSelf;
        if (T >= go) { mgBelt.mode = MgBelt.Mode.Lay; beltLayK = Mathf.InverseLerp(go, up, T); beltSeatK = Mathf.InverseLerp(up, seat, T); }
        else
        {
            beltLayK = beltSeatK = 0f;
            if (oldThere && open > 0.5f) { mgBelt.mode = MgBelt.Mode.Carry; mgBelt.box = mag[PKM]; }
            else if (oldThere) mgBelt.mode = MgBelt.Mode.Rest;
            else if (newThere) { mgBelt.mode = MgBelt.Mode.FromBox; mgBelt.box = spare[PKM]; }
            else mgBelt.mode = MgBelt.Mode.Gone;
        }
        mgBelt.layK = beltLayK; mgBelt.seatK = beltSeatK;
    }
    public int PkmOptic => pkmOptic;
    public void SetPkmOptic(int k)
    {
        if (!model[PKM]) return;
        pkmOptic = Mathf.Clamp(k, 0, 3);
        if (cover) cover.localEulerAngles = Vector3.zero;
        var sn = GunFactory.PkmSetOptic(model[PKM], pkmOptic);
        GunFactory.MgSetCan(model[PKM], GunFactory.MgQuiet);          // its heat-proof can, where it takes one (V2 brief)
        if (sn) sight[PKM] = model[PKM].InverseTransformPoint(sn.position);
    }
    // Authentic manufacturer belt-fed reload drills for all 5 GPMGs:
    //  - PKM & PKP Pecheneg (pk_right):   lift cover -> swap under-receiver box -> lay belt from RIGHT -> slap cover -> rack right handle
    //  - M249 SAW & HK MG5 (left-fed):    lift cover -> swap pouch/box -> lay belt from LEFT -> slap cover -> rack right handle
    //  - M240B / FN MAG (m240_cock_first, per TM 9-1005-313-10):
    //      COCK RIGHT CHARGING HANDLE FIRST to lock bolt to rear -> lift cover -> swap box -> lay belt from LEFT -> slap cover (ready!)
    const float PkA = 0.13f, PkB = 0.50f, PkC = 0.76f, PkU = RSeated + 0.02f;
    // (15 Dec 2026, owner: "the hand seen putting the belt in its tray before the cover is shut") the belt laid by the hand: from
    // the seated box to the belt's end (B..Go), its first round lifted out of the mouth and over onto the tray (Go..Up), pressed
    // home against the cartridge stop and held (Up..Seat), the hand to the cover (Seat..Off) and the cover shut (Off..C).
    // Cover first (PKM, PKP); then the handle drawn
    const float LayGo = 0.54f, LayUp = 0.64f, LaySeat = 0.67f, LayOff = 0.71f;
    // handle first (M249, MG5, M240B: bolt locked back, cover up): the boxes 0.28..CkB, the belt laid, the cover slapped shut at 0.80..0.87
    const float CkBox = 0.28f, CkB = 0.58f, CkGo = 0.62f, CkUp = 0.72f, CkSeat = 0.75f, CkOff = 0.80f;
    // (15 Dec 2026: the NATO open-bolt guns' drill - the M249's, the MG5's and the M240B's: the handle drawn back and the bolt
    //  locked to the rear FIRST, then the cover; the PKM and PKP keep theirs - cover, belt, cover shut, then the handle)
    bool IsM240CockFirst { get { var st = GunFactory.GpmgInfo(mgKind).reloadStyle; return st == "m240_cock_first" || !OldMgDrill && (st == "m249_left" || st == "mg5_left"); } }
    static readonly bool OldMgDrill = System.Environment.CommandLine.Contains("-mgolddrill");      // (the test's before: the M249 and MG5 on the cover-first drill)
    float PkmWarp(float T)
    {
        if (IsM240CockFirst)
        {
            // 0..0.18 cock bolt first; 0.18..0.28 open cover; 0.28..0.58 the boxes changed; 0.58..0.80 the belt laid; 0.80..1.00 slap cover & return hand
            if (T < CkBox) return 0f;
            if (T < CkB) return Mathf.Lerp(0f, PkU, (T - CkBox) / (CkB - CkBox));
            return PkU;
        }
        return T < PkA ? 0 : T < PkB ? Mathf.Lerp(0, PkU, (T - PkA) / (PkB - PkA)) : T < PkC ? PkU : Mathf.Lerp(PkU, 1, (T - PkC) / (1 - PkC));
    }
    public const float PkmCoverOpenAt = 0.34f, PkmBeltAt = 0.66f, PkmRackAt = 0.9f;        // for the test's pictures
    void PkmReload(float T, float a, ref Vector3 pos, ref Vector3 rot)
    {
        var gmeta = GunFactory.GpmgInfo(mgKind);
        float feedTilt = gmeta.feedSide * 7.5f;   // subtle roll exposing authentic RIGHT (PKM/PKP) or LEFT (M249/MG5/M240B) feedway
        if (IsM240CockFirst)
        {
            // M240B (FN MAG) — Step 1 (0..0.18): pull right charging handle back to lock bolt to rear BEFORE lifting cover!
            float cockPose = Sm(T, 0.00f, 0.05f) * (1f - Sm(T, 0.15f, 0.20f));
            pos += new Vector3(-0.008f, -0.025f, 0.015f) * cockPose;
            rot += new Vector3(4f, 0f, -14f) * cockPose;
            float down = Sm(T, 0.16f, 0.24f) * (1f - Sm(T, 0.88f, 0.99f));
            pos += new Vector3(0.012f, -0.05f, 0.02f) * down;
            rot += new Vector3(9f, 0f, feedTilt) * down;

            ReloadPose(PKM, PkmWarp(T), a, ref pos, ref rot);

            // Animate right charging handle pull-and-release during 0.06..0.17 (bolt locked back, handle returns forward)
            float pull = Sm(T, 0.06f, 0.115f) * (1f - Sm(T, 0.135f, 0.175f));
            if (bolt[PKM]) bolt[PKM].localPosition = boltHome[PKM] + new Vector3(0, 0, -0.090f) * pull;
            pos += new Vector3(0, 0, -0.014f) * pull;

            // Step 2 & 4: lift cover at 0.20..0.28, slap cover shut at 0.80..0.87 (bolt stays locked open — ready to fire!)
            float open = Sm(T, 0.20f, 0.28f) * (1f - Sm(T, 0.80f, 0.87f));
            if (cover) cover.localEulerAngles = new Vector3(58f * open, 0, 0);
            BeltReload(T, open, CkGo, CkUp, CkSeat);
            coverShut = Sm(T, CkSeat, CkOff) * (1f - Sm(T, 0.87f, 0.95f));
            // (the cock-first guns: the gun turned on its side to the hand and dropped from the eye while the belt is laid and the
            //  cover is shut - the hand works low beside the gun, the forearm out of the middle of the picture)
            float lookC = Sm(T, CkB, CkGo + 0.02f) * (1f - Sm(T, CkOff, CkOff + 0.06f));
            pos += new Vector3(-0.03f, -0.05f, 0.03f) * lookC; rot += new Vector3(0f, 0f, 24f * gmeta.feedSide) * lookC;

            // Hand choreography: 0..0.18 charging handle (4) -> 0.18..0.28 cover (9) -> 0.28..0.58 the boxes -> 0.58..0.75 the belt's
            // first round (14) out of the box onto the tray -> 0.75..0.80 to the cover (9), slapped shut 0.80..0.87 -> 0.88..1.00 handguard (0)
            if (T < 0.06f) { lhA = 0; lhB = 4; lhK = Sm(T, 0.00f, 0.06f); }
            else if (T < 0.17f) { lhA = lhB = 4; lhK = 0f; }
            else if (T < 0.28f) { lhA = 4; lhB = 9; lhK = Sm(T, 0.17f, 0.23f); }
            else if (T < CkB) { if (lhA == 0) lhA = 9; }
            else if (T < CkGo) { lhA = 2; lhB = 14; lhK = Sm(T, CkB, CkGo); }
            else if (T < CkSeat) { lhA = lhB = 14; lhK = 0f; }
            else if (T < CkOff) { lhA = 14; lhB = 9; lhK = Sm(T, CkSeat, CkOff - 0.01f); }
            else if (T < 0.88f) { lhA = lhB = 9; lhK = 0f; }
            else { lhA = 9; lhB = 0; lhK = Sm(T, 0.88f, 0.98f); }
            return;
        }

        // Standard open-cover-first drill (PKM, PKP Pecheneg, M249 SAW, HK MG5)
        float down2 = Sm(T, 0f, 0.1f) * (1 - Sm(T, 0.84f, 0.98f));
        pos += new Vector3(0.012f, -0.05f, 0.02f) * down2; rot += new Vector3(9f, 0, feedTilt) * down2;
        ReloadPose(PKM, PkmWarp(T), a, ref pos, ref rot);
        float open2 = Sm(T, 0.07f, 0.15f) * (1 - Sm(T, LayOff, PkC - 0.01f));
        // (15 Dec 2026, owner: "the viewer must see the hand set the belt in its way before the cover is shut") the PKM's
        // cover goes up and over to stand on its hinge (its manual: opened fully), not 68 degrees back toward the eye - so
        // tilted it stood between the eye and the tray, its underside filling the picture (the probe's 0.42-0.66); and while
        // the belt goes in, the gun comes up 40 mm and 26 degrees of its roll given back (its top turned up to the eye): the eye
        // looks down into the feedway, the tray, the round and the fingers on it. (Its muzzle tipped down as well brought the
        // butt up into the picture: the probe's bp3.)
        if (cover) cover.localEulerAngles = new Vector3(96f * open2, 0, 0);
        float look = Sm(T, PkB - 0.08f, PkB + 0.02f) * (1 - Sm(T, LaySeat, LayOff + 0.02f));      // (down again before the cover is shut: the hand on it stays under the eye)
        coverShut = Sm(T, LaySeat, LayOff) * (1 - Sm(T, PkC + 0.02f, PkC + 0.08f));
        pos += new Vector3(0f, -0.03f, 0.07f) * coverShut;          // (the gun out and down while the cover is shut: the arm reaches out long and low, not up past the eye)
        pos += new Vector3(0f, 0.04f, 0.02f) * look; rot += new Vector3(0f, 0f, 26f * gmeta.feedSide) * look;
        BeltReload(T, open2, LayGo, LayUp, LaySeat);
        if (T < PkA) { lhA = 0; lhB = 9; lhK = Sm(T, 0.01f, 0.075f); }
        else if (T < PkB) { if (lhA == 0) lhA = 9; }
        else if (T < LayGo) { lhA = 2; lhB = 14; lhK = Sm(T, PkB, LayGo); }
        else if (T < LaySeat) { lhA = lhB = 14; lhK = 0f; }
        else if (T < LayOff) { lhA = 14; lhB = 9; lhK = Sm(T, LaySeat, LayOff - 0.005f); }
        else if (T < PkC) { lhA = lhB = 9; lhK = 0f; }
        else if (lhA == 2) lhA = 9;
    }

    public Vector3 MuzzlePos => muzzle[Shown] ? muzzle[Shown].position : cam.transform.position;
    public Vector3 EjectPos(int w) => eject[w] ? eject[w].position : cam.transform.position;

    // ---------- triggers from the weapon ----------
    public void Fire(int w, bool aiming)
    {
        lastFireT = Time.time;
        float s = aiming ? 0.55f : 1f, rs = aiming ? 0.35f : 1f;
        // the launcher is recoilless: what the firer feels is the blast, a shove and a jump of the muzzle
        if (w == Launcher) { recPV += new Vector3(0, 0.3f, -1.1f); recRV += new Vector3(-150f, Random.Range(-30f, 30f), Random.Range(-40f, 40f)); }
        // the machine gun weighs three rifles: each round moves it less, but it never stops hammering
        else if (w == PKM) { recPV += new Vector3(Random.Range(-0.06f, 0.06f), 0.07f, -0.95f) * s; recRV += new Vector3(-62f, Random.Range(-26f, 26f), Random.Range(-34f, 34f)) * rs; if (mgBelt) mgBelt.Shot(); }
        else if (w == AK) { recPV += new Vector3(Random.Range(-0.08f, 0.08f), 0.12f, -1.25f) * s; recRV += new Vector3(-95f, Random.Range(-35f, 35f), Random.Range(-45f, 45f)) * rs; }
        else { recPV += new Vector3(0, 0.35f, -3.2f) * s; recRV += new Vector3(-320f, Random.Range(-40f, 40f), Random.Range(-60f, 90f)) * rs; }
        if (flash[w] && !(w == Sniper && HeroRoster.SvdSuppressed) && !(w == PKM && GunFactory.MgQuiet))          // the suppressor swallows the flame
        {
            flash[w].gameObject.SetActive(true); flashOff = Time.time + 0.035f;
            flash[w].localRotation = Quaternion.Euler(0, 0, Random.Range(0, 360f)); flash[w].localScale = Vector3.one * Random.Range(0.8f, 1.25f) * (w == Sniper ? 1.6f : 1f);
        }
        if (w == Sniper) onEject?.Invoke();          // the SVD loads itself: the gas throws the case out, no hand goes to the bolt
    }
    float flashOff;

    // ---------- magazine changes, the way special forces do them on an AK ----------
    // Both: rifle into the "workspace" (high, close, rolled so the magwell faces the support hand; eyes
    // stay up on the threat). The support hand brings the fresh mag from the pouch and uses it to push the
    // paddle release, stripping the old mag out; the fresh mag goes in front lug first and is rocked back.
    //   emergency (empty): the old mag drops to the ground; rifle rolled left, support hand racks the handle
    //   tactical (rounds left): a round stays chambered; the old mag is kept in the hand and stowed
    readonly Transform[] spare = new Transform[Slots];
    readonly Vector3[] magFront = new Vector3[Slots], magRear = new Vector3[Slots], magCentre = new Vector3[Slots], magSize = new Vector3[Slots];
    bool tacReload, dropped, rackJolt; int lhA, lhB; float lhK, rackLag, slapT;
    // (V2 brief, 14 Dec 2026: no rifle's reload copied onto another) The NATO rifles' magazines but the G36K's go STRAIGHT
    // up into the well - no front lug to rock on - and the empty one falls free the moment the button is pressed. The
    // M4A1, the HK416, the HK417, the SCAR-H and the HK437 hold the bolt open on the empty magazine: the support hand
    // slaps the catch on the receiver's left (the AR's bolt catch, the SCAR's and the HK437's bolt release) and the bolt
    // runs home - the charging handle is not touched. The FAMAS (no hold-open) is charged from its top handle, the G36K
    // keeps its paddle, its rocked-in magazine and its folding lever (G36Lever).
    bool StraightMag(int w) => w == AK && GunFactory.NatoRifle(GunFactory.Rifle) && GunFactory.Rifle != GunFactory.RifleG36k;
    bool BoltCatch(int w) => StraightMag(w) && GunFactory.Rifle != GunFactory.RifleFamas;
    Vector3 spOff, oldOff; float spAng, oldAng;
    // the magazine pouches on the chest rig, in camera space: low on the support side, out of sight - you
    // watch the hand go down for the magazine and come back up with it. s = +1 the left hand is the working hand
    static Vector3 Pouch(float s) => new(-0.13f * s, -0.44f, 0.13f);
    float WorkSide => shoulderT >= 0 ? 1 : -1;
    static float rockSign;
    public bool TacticalReload => tacReload;
    // reload timeline (fractions of the whole reload); the sounds in Update() use the same numbers
    const float RHandOff = 0.02f, RAtPouch = 0.13f, RMagOut = 0.15f, RBehind = 0.32f, RStrip = 0.38f, RLug = 0.45f, RSeated = 0.52f,
        RUnder = 0.6f, ROnHandle = 0.67f, RPull = 0.69f, RBack = 0.755f, RHome = 0.78f, RHandBack = 0.8f, RUnderBack = 0.88f;
    public float BoltBack(int w) => bolt[w] ? (boltHome[w] - bolt[w].localPosition).z : 0;          // how far the charging handle is drawn, metres
    // the shape of the rifle where the hands go, measured off its own mesh (gun space, mm): the pistol grip in
    // slices down its length, the handguard in slices along it - what the grip below is fitted to
    public string GripGeometry()
    {
        var gm = model[AK]; if (!gm) return "no AK";
        var pts = new System.Collections.Generic.List<Vector3>();
        var parts = new System.Text.StringBuilder();
        foreach (var mf in gm.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh)
            {
                var b = mf.sharedMesh.bounds; var lo = gm.InverseTransformPoint(mf.transform.TransformPoint(b.min)); var hi = gm.InverseTransformPoint(mf.transform.TransformPoint(b.max));
                parts.Append($"[{mf.name}/{mf.sharedMesh.name} r{(mf.sharedMesh.isReadable ? 1 : 0)} {Vector3.Min(lo, hi) * 1000:F0}..{Vector3.Max(lo, hi) * 1000:F0}] ");
            }
            if (!mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
            if (mag[AK] && mf.transform.IsChildOf(mag[AK])) continue;
            foreach (var v in mf.sharedMesh.vertices) pts.Add(gm.InverseTransformPoint(mf.transform.TransformPoint(v)));
        }
        var sb = new System.Text.StringBuilder($"AK mesh {pts.Count} vertices. grip (gripR {gripR[AK] * 1000:F0}):");
        for (float y = -0.02f; y > -0.16f; y -= 0.01f)
        {
            float zmin = 9, zmax = -9, xmin = 9, xmax = -9; int n = 0;
            foreach (var p in pts) if (p.y <= y && p.y > y - 0.01f && p.z > -0.2f && p.z < 0.1f) { n++; zmin = Mathf.Min(zmin, p.z); zmax = Mathf.Max(zmax, p.z); xmin = Mathf.Min(xmin, p.x); xmax = Mathf.Max(xmax, p.x); }
            if (n > 0) sb.Append($" y{y * 1000:F0}: z {zmin * 1000:F0}..{zmax * 1000:F0} x {xmin * 1000:F0}..{xmax * 1000:F0};");
        }
        sb.Append(" grip vertices (z,y,x):");
        var seen = new System.Collections.Generic.HashSet<Vector3Int>();
        foreach (var p in pts) if (p.z > -0.07f && p.z < 0.07f && p.y < 0.03f && p.y > -0.056f && p.x >= 0)
            { var q = Vector3Int.RoundToInt(new Vector3(p.z, p.y, p.x) * 1000); if (seen.Add(q)) sb.Append($" {q.x},{q.y},{q.z}"); }
        sb.Append(" handguard vertices z 290..340 (y,x):");
        var seen2 = new System.Collections.Generic.HashSet<Vector2Int>();
        foreach (var p in pts) if (p.z > 0.29f && p.z < 0.34f && p.x >= 0 && p.y > -0.06f && p.y < 0.12f)
            { var q = Vector2Int.RoundToInt(new Vector2(p.y, p.x) * 1000); if (seen2.Add(q)) sb.Append($" {q.x},{q.y}"); }
        sb.Append($" handguard (gripL {gripL[AK] * 1000:F0}):");
        for (float z = 0.18f; z < 0.46f; z += 0.03f)
        {
            float ymin = 9, ymax = -9, xmin = 9, xmax = -9; int n = 0;
            foreach (var p in pts) if (p.z >= z && p.z < z + 0.01f && p.y < 0.1f && p.y > -0.08f) { n++; ymin = Mathf.Min(ymin, p.y); ymax = Mathf.Max(ymax, p.y); xmin = Mathf.Min(xmin, p.x); xmax = Mathf.Max(xmax, p.x); }
            if (n > 0) sb.Append($" z{z * 1000:F0}: y {ymin * 1000:F0}..{ymax * 1000:F0} x {xmin * 1000:F0}..{xmax * 1000:F0};");
        }
        return sb.Append(" parts: ").Append(parts).ToString();
    }

    // Where every joint of the hands is against the AK's real shape, in gun space: for the support hand the section of
    // the lower handguard (46 x 34 mm, centre 53 mm up, z 240..370 mm), for the firing hand the pistol grip's oval
    // (24 x 38 mm, raked 24 deg). 'e' is the joint's place in the oval grown by a finger's half thickness: 1.0 is a
    // finger lying on the wood, under 0.8 is a joint inside it, over 1.6 a joint standing well off it.
    public string GripContact()
    {
        var gm = model[AK]; if (!gm || !arms) return "-";
        var sb = new System.Text.StringBuilder();
        string[] nm = { "index", "middle", "ring", "little", "thumb" };
        for (int h = 0; h < 2; h++)
        {
            bool sup = (h == 1) == (shoulderT >= 0);
            sb.Append(sup ? "SUPPORT hand on the handguard: " : "FIRING hand on the pistol grip: ");
            string E(Vector3 w)
            {
                var p = gm.InverseTransformPoint(w);
                if (sup) { float ex = p.x / (0.023f + 0.0072f), ey = (p.y - 0.053f) / (0.017f + 0.0072f); return $"e {Mathf.Sqrt(ex * ex + ey * ey):F2} at z {p.z * 1000:F0} ({Mathf.Atan2(ey, ex) * Mathf.Rad2Deg:F0} deg)"; }
                var q = p - new Vector3(0, -0.06f, 0); float along = q.y * 0.914f + q.z * 0.407f, dd = q.z * 0.914f - q.y * 0.407f;
                float a1 = dd / (0.019f + 0.0072f), b1 = q.x / (0.012f + 0.0072f);
                return $"e {Mathf.Sqrt(a1 * a1 + b1 * b1):F2} {along * 1000:F0} mm up the grip ({Mathf.Atan2(b1, a1) * Mathf.Rad2Deg:F0} deg)";
            }
            sb.Append($"wrist {E(arm[h][2].position)}; ");
            for (int i = 0; i < 5; i++)
            {
                sb.Append(nm[i]).Append(": ");
                for (int j = 0; j < 3; j++) if (fing[h][i][j]) sb.Append($"[{E(fing[h][i][j].position)}] ");
                var last = fing[h][i][2]; if (last && last.childCount > 0) sb.Append($"tip [{E(last.GetChild(0).position)}]");
                sb.Append("; ");
            }
            sb.Append(" || ");
        }
        return sb.ToString();
    }

    // ---- the hands against the gun's real surface, for every weapon: no joint of a finger inside the gun, none left
    //      hanging off it. The gun's meshes in its own space; a joint is inside when rays from it cross the mesh an odd
    //      number of times (two of three rays agreeing); 'gap' is the distance from the joint to the nearest surface
    //      (a finger is about 16 mm thick: a joint lying on the gun is 6-10 mm off it; over 22 mm the finger is not on it).
    public struct HandCheck { public int inside, loose, joints; public float worst; public string detail; }
    public HandCheck CheckHands()
    {
        var r = new HandCheck { detail = "" }; int w = Shown; var gm = model[w]; if (!gm || !arms || w == Knife) { r.detail = "-"; return r; }
        var tris = new System.Collections.Generic.List<(Vector3 a, Vector3 b, Vector3 c, int mesh)>(); int mi = 0; var meshNames = new System.Collections.Generic.List<string>();
        foreach (var mf in gm.GetComponentsInChildren<MeshFilter>(false))
        {
            var m = mf.sharedMesh; if (!m || !m.isReadable || !mf.gameObject.activeInHierarchy) continue;
            var mr = mf.GetComponent<MeshRenderer>(); if (mr && !mr.enabled) continue;
            var v = m.vertices; var ix = m.triangles; var to = gm.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var p = new Vector3[v.Length]; for (int i = 0; i < v.Length; i++) p[i] = to.MultiplyPoint3x4(v[i]);
            for (int i = 0; i + 2 < ix.Length; i += 3) tris.Add((p[ix[i]], p[ix[i + 1]], p[ix[i + 2]], mi));
            meshNames.Add(mf.name);
            mi++;
        }
        if (tris.Count == 0) { r.detail = "the gun is not drawn (behind the scope)"; return r; }
        var dirs = new[] { new Vector3(0.577f, 0.613f, 0.540f).normalized, new Vector3(-0.71f, 0.33f, -0.62f).normalized, new Vector3(0.21f, -0.86f, 0.46f).normalized };
        string[] nm = { "index", "middle", "ring", "little", "thumb" };
        var sb = new System.Text.StringBuilder();
        for (int h = 0; h < 2; h++)
        {
            bool sup = (h == 1) == (shoulderT >= 0);
            for (int i = 0; i < 5; i++)
            {
                var pts = new System.Collections.Generic.List<(Vector3 p, string n)>();
                for (int j = 0; j < 3; j++) if (fing[h][i][j]) pts.Add((fing[h][i][j].position, $"{j + 1}"));
                var last = fing[h][i][2]; if (last && last.childCount > 0) pts.Add((last.GetChild(0).position, "tip"));
                float tipGap = 0;
                foreach (var (pw, jn) in pts)
                {
                    var q = gm.InverseTransformPoint(pw); r.joints++;
                    float best = 9f; var odd = new System.Collections.Generic.Dictionary<int, int>();
                    foreach (var tr in tris)
                    {
                        float d = (ClosestOnTri(q, tr.a, tr.b, tr.c) - q).magnitude; if (d < best) best = d;
                    }
                    bool inside = false; string inMesh = "";
                    if (best < 0.03f)
                    {
                        var votes = new System.Collections.Generic.Dictionary<int, int>();
                        foreach (var dir in dirs)
                        {
                            var cross = new System.Collections.Generic.Dictionary<int, int>();
                            foreach (var tr in tris) if (RayTri(q, dir, tr.a, tr.b, tr.c)) cross[tr.mesh] = (cross.TryGetValue(tr.mesh, out var c) ? c : 0) + 1;
                            foreach (var kv in cross) if ((kv.Value & 1) == 1) votes[kv.Key] = (votes.TryGetValue(kv.Key, out var c2) ? c2 : 0) + 1;
                        }
                        foreach (var kv in votes) if (kv.Value >= 2) { inside = true; inMesh = meshNames[kv.Key]; }
                    }
                    if (jn == "tip") tipGap = best;
                    if (inside) { r.inside++; r.worst = Mathf.Max(r.worst, best); sb.Append($"{(sup ? "support" : "firing")} {nm[i]} {jn} INSIDE by {best * 1000:F0} mm ({inMesh}) at ({q.x * 1000:F0}, {q.y * 1000:F0}, {q.z * 1000:F0}) mm; "); }
                }
                // a finger that should be closed on the gun with its tip standing off it: loose
                bool shouldClose = sup ? i != 4 || w != Launcher : i != 0 || trigT < 0.5f;
                if (shouldClose && tipGap > 0.022f) { r.loose++; sb.Append($"{(sup ? "support" : "firing")} {nm[i]} tip {tipGap * 1000:F0} mm off; "); }
            }
        }
        r.detail = sb.Length > 0 ? sb.ToString() : "every finger on the gun, none inside it";
        return r;
    }
    /// <summary>The working hand in a reload, now: how much of its pose is a hold on the magazine (box, rocket), its joints
    /// inside that, its fingertips standing off it, its fingers out straight, and how far its wrist is bent.</summary>
    public struct ReloadHand { public float held, wrist, deep, u; public int inside, loose, stiff, kindA, kindB; public string detail; }
    public ReloadHand CheckReload()
    {
        var r = new ReloadHand { detail = "", u = Playing(reloadAnim) ? U(reloadAnim) : -1, kindA = lhA, kindB = lhB }; int w = Shown; if (!arms || w == Knife || !Playing(reloadAnim)) return r;
        int h = shoulderT >= 0 ? 1 : 0; if (!midH[h] || !arm[h][0]) return r;
        r.wrist = Vector3.Angle(arm[h][2].position - arm[h][1].position, midH[h].position - arm[h][2].position);
        var held = HeldNow(w, out r.held); var tris = heldTris[w]; if (!held || tris == null) { r.held = 0; return r; }
        string[] nm = { "index", "middle", "ring", "little", "thumb" }; float sc = held.lossyScale.x; var sb = new System.Text.StringBuilder();
        for (int i = 0; i < 5; i++)
        {
            var f = fing[h][i]; if (!f[0]) continue; var tip = Tip(f);
            for (int k = 1; k <= 3; k++)
            {
                if (k < 3 && !f[k]) continue;
                float d = SunkInTris(tris, held.InverseTransformPoint(k < 3 ? f[k].position : tip), out _) * sc;
                if (d > 0.002f) { r.inside++; r.deep = Mathf.Max(r.deep, d); sb.Append($"{nm[i]} {(k < 3 ? (k + 1).ToString() : "tip")} in {d * 1000:F0} mm; "); }
            }
            var q = held.InverseTransformPoint(tip); float gap = 9f;
            foreach (var tr in tris) { float d = (ClosestOnTri(q, tr.a, tr.b, tr.c) - q).magnitude; if (d < gap) gap = d; }
            gap *= sc;
            if (gap > 0.022f) { r.loose++; sb.Append($"{nm[i]} tip {gap * 1000:F0} mm off; "); }
            if (i < 4 && gap > 0.012f && f[1] && f[2] && Vector3.Angle(f[1].position - f[0].position, tip - f[2].position) < 20f) { r.stiff++; sb.Append($"{nm[i]} straight; "); }
        }
        if (r.loose > 0 || r.stiff > 0 || r.inside > 0)
        {
            Vector3 L(Vector3 p) => held.InverseTransformPoint(p) * 1000f;
            sb.Append($"[hold {lhA}>{lhB} k {lhK:F2}, knuckle {knuckleMiss[h] * 1000:F0} mm off its place, wrist {wristMiss[h] * 1000:F0} mm; held lo {heldLo[w] * 1000:F0} hi {heldHi[w] * 1000:F0}; mid knuckle {L(midH[h].position):F0} asked {(wrapAt[h] != Vector3.zero ? L(wrapAt[h]) : Vector3.zero):F0}; wrist {L(arm[h][2].position):F0}; tips");
            for (int i = 0; i < 5; i++) if (fing[h][i][0]) sb.Append($" {nm[i][0]}{L(Tip(fing[h][i])):F0}");
            var ct = cam.transform; Vector3 C(Vector3 p) => ct.InverseTransformPoint(p) * 100f;
            float reach = Vector3.Distance(arm[h][0].position, arm[h][1].position) + Vector3.Distance(arm[h][1].position, arm[h][2].position) + Vector3.Distance(arm[h][2].position, midH[h].position);
            sb.Append("; settle on it (opened/closed a joint, -1 met nothing):"); for (int i = 0; i < 5; i++) sb.Append($" {nm[i][0]} {workOpen[i, 0]}/{workOpen[i, 1]}/{workOpen[i, 2]} {workClose[i, 0]}/{workClose[i, 1]}/{workClose[i, 2]}");
            sb.Append($"; cm from the eye: shoulder {C(arm[h][0].position):F0} elbow {C(arm[h][1].position):F0} knuckle {C(midH[h].position):F0} asked {(wrapAt[h] != Vector3.zero ? C(wrapAt[h]) : Vector3.zero):F0} held {C(held.position):F0}; reach {reach * 100:F0} cm, to the asked {(wrapAt[h] != Vector3.zero ? Vector3.Distance(arm[h][0].position, wrapAt[h]) * 100 : 0):F0}; joint bends");
            for (int i = 0; i < 4; i++) { var f = fing[h][i]; if (!f[0] || !f[1] || !f[2]) continue; var tp = Tip(f); sb.Append($" {nm[i][0]} {Vector3.Angle(f[0].position - arm[h][2].position, f[1].position - f[0].position):F0}/{Vector3.Angle(f[1].position - f[0].position, f[2].position - f[1].position):F0}/{Vector3.Angle(f[2].position - f[1].position, tp - f[2].position):F0}"); }
            sb.Append("] ");
        }
        r.detail = sb.ToString(); return r;
    }
    public static float RocketBrought; public static int RocketMode = 7;       // 1 the hand round its neck, 2 the round comes to the hand, 4 the fingers settled on it
    public string RocketDebug() { if (!rocket) return "-"; var ct = cam.transform; int h = shoulderT >= 0 ? 1 : 0; Vector3 C(Vector3 p) => ct.InverseTransformPoint(p) * 100; return $"u {(Playing(reloadAnim) ? U(reloadAnim) : -1):F2} hold {lhA}>{lhB} rocket {C(rocket.position):F0} active {rocket.gameObject.activeSelf} hand {C(arm[h][2].position):F0} shoulder {C(arm[h][0].position):F0} miss {wristMissV[h].magnitude * 100:F0} cm (cm from the eye)"; }
    public Vector3 WorkHandCam() { int h = shoulderT >= 0 ? 1 : 0; return cam.transform.InverseTransformPoint(arm[h][2].position); }
    static Vector3 ClosestOnTri(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a; float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0) return a;
        Vector3 bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp); if (d3 >= 0 && d4 <= d3) return b;
        float vc = d1 * d4 - d3 * d2; if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
        Vector3 cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp); if (d6 >= 0 && d5 <= d6) return c;
        float vb = d5 * d2 - d1 * d6; if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
        float va = d3 * d6 - d5 * d4; if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
        float den = 1f / (va + vb + vc); return a + ab * (vb * den) + ac * (vc * den);
    }
    static bool RayTri(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 e1 = b - a, e2 = c - a, pv = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, pv); if (Mathf.Abs(det) < 1e-12f) return false;
        float inv = 1f / det; var tv = o - a; float u = Vector3.Dot(tv, pv) * inv; if (u < 0 || u > 1) return false;
        var qv = Vector3.Cross(tv, e1); float v = Vector3.Dot(d, qv) * inv; if (v < 0 || u + v > 1) return false;
        return Vector3.Dot(e2, qv) * inv > 0;
    }
    /// <summary>Where the hands hold the gun in hand now, in the camera's space (for the test's close-ups).</summary>
    public Vector3 HandCam(bool support) { int w = Shown; var gm = model[w]; return gm ? cam.transform.InverseTransformPoint(gm.TransformPoint(support ? gripL[w] : gripR[w])) : Vector3.zero; }

    // where the hands hold the AK, in the camera's space (for the test's close-ups)
    public Vector3 SupportGripCamSpace() => cam.transform.InverseTransformPoint(model[AK].TransformPoint(new Vector3(0, 0.053f, gripL[AK].z)));
    public Vector3 FiringGripCamSpace() => cam.transform.InverseTransformPoint(model[AK].TransformPoint(new Vector3(0, -0.06f, 0)));

    public string HandleDebug() { int w = Shown; return bolt[w] ? $"charging handle in gun space {model[w].InverseTransformPoint(bolt[w].TransformPoint(handleAt[w])):F3}, grip {gripR[w]:F3}" : "no bolt"; }
    public string ReloadDebug()
    {
        int w = Shown; var ct = cam.transform;
        string P(Transform t) => t ? $"{t.name} on {t.gameObject.activeInHierarchy} cam-local {ct.InverseTransformPoint(t.position):F2} centre {ct.InverseTransformPoint(t.TransformPoint(magCentre[w] - magHome[w])):F2} parent {(t.parent ? t.parent.name : "-")}" : "none";
        return $"u {(Playing(reloadAnim) ? U(reloadAnim) : -1):F2} home {magHome[w]:F3} centre {magCentre[w]:F3} front {magFront[w]:F3} size {magSize[w]:F3} | mag {P(mag[w])} | spare {P(spare[w])}";
    }
    public void Reload(int w, float seconds, bool tactical)
    {
        tacReload = tactical && w != PKM; pkmEv = 0; dropped = false; rackJolt = false; rackLag = 0; Play(reloadAnim, w, seconds);
        // the magazine coming out shows its top round only if it still has rounds in it; the fresh one is full
        if (mag[w]) { var r = mag[w].Find("Top round"); if (r) r.gameObject.SetActive(tactical); }
        if (spare[w]) { var r = spare[w].Find("Top round"); if (r) r.gameObject.SetActive(true); }
    }

    // The magazine of the rifle model is an empty shell, open at the top and drawn from the outside only: fine
    // while it is in the rifle, but out in the hand you look straight down into it and see through its far wall -
    // it reads as a broken thing. It is closed here: the walls are drawn from both sides, the mouth gets its
    // follower and feed lips, and the top round lies between them, brass case and copper bullet, as in a loaded
    // magazine. Made once, before the spare is copied from it, so both have it.
    static Material brassMat, copperMat, lipMat;
    static void MagTop(Transform magT, Vector3 front, Vector3 rear)
    {
        foreach (var r in magT.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (m && m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        if (!brassMat)
        {
            brassMat = Rp.Lit("BrassCase", new Color(0.62f, 0.47f, 0.2f), 0.9f, 0.55f);
            copperMat = Rp.Lit("CopperBullet", new Color(0.55f, 0.3f, 0.2f), 0.9f, 0.5f);
            lipMat = Rp.Lit("MagLip", new Color(0.085f, 0.085f, 0.09f), 0.8f, 0.35f);
        }
        var par = magT.parent; float k = 1f / Mathf.Max(1e-4f, magT.lossyScale.x);
        Transform Piece(PrimitiveType type, string name, Material mat, Vector3 at, Vector3 size, Vector3 euler, Transform under)
        {
            var go = GameObject.CreatePrimitive(type); go.name = name; Destroy(go.GetComponent<Collider>());
            var t = go.transform; t.SetParent(under, false);
            t.position = par.TransformPoint(at); t.rotation = par.rotation * Quaternion.Euler(euler);
            var up = under.lossyScale.x; t.localScale = size / Mathf.Max(1e-4f, up) * par.lossyScale.x;
            var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.layer = magT.gameObject.layer;
            return t;
        }
        float len = Mathf.Abs(front.z - rear.z), z0 = Mathf.Min(front.z, rear.z), top = front.y;
        Vector3 mid = new(front.x, top, z0 + len * 0.5f);
        // the mouth: follower plate filling it, a feed lip folded in along each side, the back wall standing a little proud
        Piece(PrimitiveType.Cube, "Mag follower", lipMat, mid + new Vector3(0, -0.009f, 0), new Vector3(0.0215f, 0.004f, len * 0.94f), Vector3.zero, magT);
        foreach (int sx in new[] { -1, 1 })
            Piece(PrimitiveType.Cube, "Feed lip", lipMat, mid + new Vector3(sx * 0.0095f, -0.0015f, -len * 0.14f), new Vector3(0.0045f, 0.0025f, len * 0.6f), new Vector3(0, 0, sx * 28f), magT);
        Piece(PrimitiveType.Cube, "Mag back", lipMat, new Vector3(front.x, top - 0.004f, z0 + 0.002f), new Vector3(0.022f, 0.011f, 0.003f), Vector3.zero, magT);
        // the top round: 7.62 x 39, case to the rear, bullet forward, lying under the lips
        var round = new GameObject("Top round").transform; round.SetParent(magT, false); round.position = par.TransformPoint(mid); round.rotation = par.rotation;
        float y = top - 0.0035f, zc = z0 + 0.005f;
        Piece(PrimitiveType.Cylinder, "Case", brassMat, new Vector3(front.x, y, zc + 0.016f), new Vector3(0.0112f, 0.016f, 0.0112f), new Vector3(90, 0, 0), round);
        Piece(PrimitiveType.Cylinder, "Neck", brassMat, new Vector3(front.x, y, zc + 0.0345f), new Vector3(0.0086f, 0.0028f, 0.0086f), new Vector3(90, 0, 0), round);
        Piece(PrimitiveType.Cylinder, "Bullet", copperMat, new Vector3(front.x, y, zc + 0.042f), new Vector3(0.0078f, 0.006f, 0.0078f), new Vector3(90, 0, 0), round);
        Piece(PrimitiveType.Sphere, "Bullet tip", copperMat, new Vector3(front.x, y, zc + 0.0485f), new Vector3(0.0076f, 0.0076f, 0.013f), Vector3.zero, round);
    }

    static Bounds MagBox(Transform m)
    {
        var par = m.parent; bool any = false; var b = new Bounds();
        foreach (var mf in m.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh) continue;
            var mb = mf.sharedMesh.bounds; var M = par.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            for (int c = 0; c < 8; c++)
            {
                var p = M.MultiplyPoint3x4(new Vector3((c & 1) != 0 ? mb.max.x : mb.min.x, (c & 2) != 0 ? mb.max.y : mb.min.y, (c & 4) != 0 ? mb.max.z : mb.min.z));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        return b;
    }

    // ---------- the rounds in a rifle's magazine (15 Dec 2026, owner) ----------
    // "Every magazine change but the AK-47's looks a joke: each gun's magazine is shown empty of rounds" - the arsenal's
    // magazines were empty shells. Their rounds now: a double column of the rifle's own cartridge (GunFactory.RoundMesh),
    // the top one under the feed lips, each next half a case lower and to the other side, following the magazine's curve
    // (an arc from the mouth, falling straight down, through the magazine's bottom), bullets forward and their bases at the
    // back wall. One mesh, the rounds ordered top first, so that showing n rounds is two index counts - no renderer per
    // round, nothing built while firing. "Clear plastic magazines must show empty on the reload and the rounds must go down
    // with every shot": the HK417's and the G36's smoked translucent magazines are see-through (a transparent copy of the
    // gun's material on the magazine only) with the whole column inside; the others, opaque, carry only the top two, the
    // ones the mouth shows. The magazine in the gun shows what the gun has left; the fresh one in the hand is full.
    MeshFilter magRounds, spareRounds; int roundCap, roundsBuilt, roundsShown = -1, spareShown = -1, perCase, perBullet;
    public static int ClearMagCap(int rifle) { var k = rifle > 0 && rifle < GunFactory.AkKeys.Length ? GunFactory.AkKeys[rifle] : null; return k == "hk417" || k == "scarh" ? 20 : 30; }
    public static bool ClearMag(int rifle) { var k = rifle > 0 && rifle < GunFactory.AkKeys.Length ? GunFactory.AkKeys[rifle] : null; return k == "hk417" || k == "g36k"; }
    public int RoundsShown => roundsShown;
    public int RoundsDrawn => magRounds ? (int)magRounds.sharedMesh.GetSubMesh(0).indexCount / Mathf.Max(perCase, 1) : -1;
    public int SpareRoundsDrawn => spareRounds ? (int)spareRounds.sharedMesh.GetSubMesh(0).indexCount / Mathf.Max(perCase, 1) : -1;
    void BuildRounds(int i)
    {
        int rifle = GunFactory.Rifle, cal = GunFactory.RifleCalibre(rifle); var c = GunFactory.Calibres[cal];
        var am = GunFactory.AkInfo(rifle); bool clear = ClearMag(rifle);
        var rm = GunFactory.RoundMesh(cal, out var caseMat, out var bulletMat);
        roundCap = ClearMagCap(rifle);
        int n = clear ? roundCap : 2;
        float d = c.rad * 2f, oal = GunFactory.RoundLength(cal);
        Vector3 front = magFront[i], rear = magRear[i], p0 = am.MagPivotV, bot = am.MagBottomV;
        // (16 Dec 2026) the magazine's neck has its own mouth now, up in the well (Tools/gun_finish.py): the rounds lie under its lips
        if (am.magMouth != null && am.magMouth.Length >= 3) { front = new Vector3(front.x, am.magMouth[0], am.magMouth[2]); rear = new Vector3(rear.x, am.magMouth[0], am.magMouth[1]); }
        float side = am.magMouth != null && am.magMouth.Length >= 4 ? Mathf.Min(d * 0.43f, am.magMouth[3] - d * 0.5f) : d * 0.43f;      // (the two columns no wider than the neck)
        float topY = Mathf.Max(front.y, rear.y) - d * 0.62f, midZ = (front.z + rear.z) * 0.5f;
        float dz = bot.z - midZ, dy = bot.y - topY;                                          // the arc: straight down at the mouth, through the bottom
        float rc = Mathf.Abs(dz) > 1e-3f ? (dz * dz + dy * dy) / (2f * dz) : 0f;
        float back = Mathf.Min(front.z, rear.z) + 0.0025f + oal * 0.5f - midZ;               // the bases at the back wall
        var par = mag[i].parent; var mt = mag[i];
        var src = rm.vertices; var srcN = rm.normals; var s0 = rm.GetTriangles(0); var s1 = rm.GetTriangles(1);
        var v = new System.Collections.Generic.List<Vector3>(); var nn = new System.Collections.Generic.List<Vector3>(); var t0 = new System.Collections.Generic.List<int>(); var t1 = new System.Collections.Generic.List<int>();
        for (int r = 0; r < n; r++)
        {
            float s = r * d * 0.5f, phi = rc != 0f ? s / Mathf.Abs(rc) : 0f;
            float z = rc != 0f ? rc * (1f - Mathf.Cos(phi)) : 0f, y = rc != 0f ? -Mathf.Abs(rc) * Mathf.Sin(phi) : -s;
            var rot = Quaternion.AngleAxis(-phi * Mathf.Rad2Deg * Mathf.Sign(rc == 0f ? 1f : rc), Vector3.right);
            var at = new Vector3(front.x + ((r & 1) == 0 ? 1f : -1f) * side, topY + y, midZ + z) + rot * new Vector3(0, 0, back);
            // gun space -> the magazine's own
            var M = mt.worldToLocalMatrix * par.localToWorldMatrix * Matrix4x4.TRS(at, rot, Vector3.one);
            int b = v.Count;
            for (int k = 0; k < src.Length; k++) { v.Add(M.MultiplyPoint3x4(src[k])); nn.Add(M.MultiplyVector(srcN[k]).normalized); }
            foreach (var q in s0) t0.Add(b + q); foreach (var q in s1) t1.Add(b + q);
        }
        perCase = s0.Length; perBullet = s1.Length; roundsBuilt = n;
        var mesh = new Mesh { name = "mag rounds", subMeshCount = 2 };
        if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(v); mesh.SetNormals(nn); mesh.SetTriangles(t0, 0); mesh.SetTriangles(t1, 1); mesh.RecalculateBounds();
        var go = new GameObject("Mag rounds"); go.layer = mt.gameObject.layer; go.transform.SetParent(mt, false);
        magRounds = go.AddComponent<MeshFilter>(); magRounds.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = new[] { caseMat, bulletMat }; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        roundsShown = -1;
        if (clear)
            foreach (var rr in mt.GetComponentsInChildren<Renderer>(true))
            {
                if (rr == mr) continue;
                var mats = rr.sharedMaterials;
                for (int k = 0; k < mats.Length; k++)
                {
                    if (!mats[k]) continue;
                    var m = new Material(mats[k]) { name = mats[k].name + " (smoked clear)" };
                    m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetOverrideTag("RenderType", "Transparent");
                    m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    if (m.HasProperty("_SrcBlendAlpha")) { m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); }
                    m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000;
                    var col = m.GetColor("_BaseColor"); col.a = 0.58f; m.SetColor("_BaseColor", col);
                    mats[k] = m;
                }
                rr.sharedMaterials = mats;
                // (16 Dec 2026) its thick walls drew over each other in the mesh's own order - a mess of bright shards. Now the
                // outermost faces first, writing depth: one skin of smoke over the rounds, whatever the order behind it
                foreach (var m in mats) if (m) { m.SetFloat("_ZWrite", 1f); m.SetFloat("_Cull", 2f); }
                var mf = rr.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh && mf.sharedMesh.isReadable) mf.sharedMesh = OuterFirst(mf.sharedMesh);
            }
    }
    static readonly System.Collections.Generic.Dictionary<Mesh, Mesh> outerFirst = new System.Collections.Generic.Dictionary<Mesh, Mesh>();
    static Mesh OuterFirst(Mesh m)
    {
        if (outerFirst.TryGetValue(m, out var o) && o) return o; if (outerFirst.ContainsValue(m)) return m;
        o = Instantiate(m); o.name = m.name + " (outer first)"; var v = m.vertices; var c = m.bounds.center;
        for (int s = 0; s < m.subMeshCount; s++)
        {
            var t = m.GetTriangles(s); int n = t.Length / 3; var key = new float[n]; var idx = new int[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 a = v[t[i * 3]], b = v[t[i * 3 + 1]], d = v[t[i * 3 + 2]]; var fn = Vector3.Cross(b - a, d - a).normalized;
                idx[i] = i; key[i] = -Vector3.Dot((a + b + d) / 3f - c, fn);
            }
            System.Array.Sort(key, idx); var t2 = new int[t.Length];
            for (int i = 0; i < n; i++) for (int k = 0; k < 3; k++) t2[i * 3 + k] = t[idx[i] * 3 + k];
            o.SetTriangles(t2, s);
        }
        outerFirst[m] = o; return o;
    }
    void ShowRounds(MeshFilter f, int n)
    {
        var m = f.sharedMesh; n = Mathf.Clamp(n, 0, roundsBuilt);
        const UnityEngine.Rendering.MeshUpdateFlags fl = UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds | UnityEngine.Rendering.MeshUpdateFlags.DontValidateIndices | UnityEngine.Rendering.MeshUpdateFlags.DontNotifyMeshUsers;
        m.SetSubMesh(0, new UnityEngine.Rendering.SubMeshDescriptor(0, n * perCase), fl);
        m.SetSubMesh(1, new UnityEngine.Rendering.SubMeshDescriptor(roundsBuilt * perCase, n * perBullet), fl);
    }
    /// <summary>The rifle's magazine holds "inMag" (the spare in the hand is always full): called each frame by the
    /// WeaponController; only a change touches the meshes.</summary>
    public void SetMagRounds(int inMag)
    {
        if (magRounds && inMag != roundsShown) { roundsShown = inMag; ShowRounds(magRounds, inMag); }
        if (spareRounds && spareShown != roundCap) { spareShown = roundCap; ShowRounds(spareRounds, roundCap); }
    }

    // a mag's pose: rotated about the magwell's front lug by ang (bottom swinging forward), then offset
    void PoseMag(Transform t, int w, float ang, Vector3 off)
    {
        var R = Quaternion.AngleAxis(ang * rockSign, Vector3.right);
        var P = magFront[w];
        t.localRotation = R; t.localPosition = P + R * (magHome[w] - P) + off;
    }

    static readonly Vector3 ShowPosTac = new(0.02f, 0.03f, 0.03f), ShowRotTac = new(-24f, -3f, -34f),
        ShowPosEmpty = new(0.02f, 0.02f, 0.03f), ShowRotEmpty = new(0f, -4f, -30f);
    // The G36's charging lever (gun space: 10 mm wide, from z 0.077 to its front end at 0.234, at the height 0.09).
    // Its front end swings out sideways about a point 115 mm behind it, 38 deg at most - not the AK's handle fixed to
    // the carrier on the right of the receiver. The hand's mark ("handle") goes round with it.
    Transform leverT; Vector3 leverMark; int leverOf = -1;
    void G36Lever(int w, float k)
    {
        if (!bolt[w]) return;
        if (leverOf != w || !leverT) { leverT = GunFactory.Find(bolt[w], "charging handle"); leverOf = w; if (handle[w]) leverMark = handle[w].localPosition; }
        if (!leverT) return;
        var piv = new Vector3(0, 0.09f, 0.12f) - model[w].InverseTransformPoint(bolt[w].parent.TransformPoint(boltHome[w]));
        var R = Quaternion.Euler(0, 38f * k, 0);
        leverT.localRotation = R; leverT.localPosition = piv - R * piv;
        if (handle[w]) handle[w].localPosition = piv + R * (leverMark - piv);
    }
    public float SelectorDeg() => GunFactory.SelectorDeg(model[AK]);
    /// <summary>The rifle in the hands has a fire selector of its own to turn (the arsenal's rifles have theirs in the body's one mesh).</summary>
    public bool HasSelector => model[AK] && GunFactory.Find(model[AK], "Selector");
    public string LeverDebug()
    {
        int w = Shown; if (!leverT || !handle[w]) return "no lever";
        var tip = model[w].InverseTransformPoint(handle[w].position);
        return $"lever swung {Mathf.DeltaAngle(0, leverT.localEulerAngles.y):F0} deg, its front end in gun space {tip:F3}, the working hand {(arm[1] != null && arm[1][2] ? Vector3.Distance(handle[w].position, arm[1][2].position) * 1000 : -1):F0} mm from it (wrist)";
    }
    public Vector3 LeverCam() { int w = Shown; return handle[w] ? cam.transform.InverseTransformPoint(handle[w].position) : HandCam(true); }
    static float Sm(float x, float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));
    // a hand never moves in a straight line: out of the pouch and round to the rifle on an arc
    static Vector3 Arc(Vector3 a, Vector3 c, Vector3 b, float t) => (1 - t) * (1 - t) * a + 2 * t * (1 - t) * c + t * t * b;

    // The tube holds ONE round; the others (four at most) ride nose-up in the pack on his back.
    // RPG-7, loaded from the muzzle (as in the owner's video): the launcher comes off the shoulder and is stood
    // muzzle-up in front of the firer; the left hand reaches back over the shoulder and draws a round out of the pack - its booster charge already screwed
    // on -, feeds booster and motor tube down the bore until the warhead meets the muzzle, and turns the round until
    // its stud drops into the notch; the launcher goes back on to the shoulder and the thumb draws the hammer back.
    Transform rocket; [HideInInspector] public bool launcherLoaded;
    public bool LauncherRoundOut => Playing(reloadAnim) && reloadAnim.weapon == Launcher && U(reloadAnim) >= RpgTakeAt;
    // (11 Dec 2026, one timeline for first and third person - PlayerBodyPose.RpgReload: the round taken from the pack at 0.36,
    //  seated with the lock at 0.80, the hammer drawn back at 0.93; was 0.30 / 0.64)
    public const float RpgTakeAt = 0.36f, RpgSeatAt = 0.80f, RpgCockAt = 0.93f;
    void LauncherReload(float u, ref Vector3 pos, ref Vector3 rot)
    {
        float down = Sm(u, 0f, 0.16f) * (1 - Sm(u, 0.84f, 0.95f));
        pos += new Vector3(-0.13f, -0.2f, -0.13f) * down; rot += new Vector3(-44f, -13f, 14f) * down;
        float cock = Mathf.Sin(Sm(u, 0.93f, 0.995f) * Mathf.PI); rot += new Vector3(2.5f, 0, -2.5f) * cock; pos += new Vector3(0, -0.004f, 0) * cock;
        if (rocket)
        {
            var seated = new Vector3(0, 0, RpgModel.MuzzleZ); bool inHand = u >= RpgTakeAt;
            rocket.gameObject.SetActive(inHand);
            if (inHand)
            {
                // from the pack to the mouth of the tube, half a metre out along the bore; then down the bore; then the turn
                var fromPack = model[Launcher].InverseTransformPoint(cam.transform.TransformPoint(new Vector3(-0.2f, 0.05f, -0.12f)));       // behind the left shoulder, where the pack is
                var atMouth = seated + new Vector3(0, 0, 0.52f);
                float bring = Sm(u, RpgTakeAt, 0.6f), push = Sm(u, 0.62f, RpgSeatAt);
                var p = Arc(fromPack, model[Launcher].InverseTransformPoint(cam.transform.TransformPoint(new Vector3(-0.24f, 0.2f, 0.25f))), atMouth, bring);     // drawn up out of the pack and over the shoulder
                rocket.localPosition = Vector3.Lerp(p, seated, push);
                float roll = 40f * (1 - Sm(u, 0.74f, RpgSeatAt));
                rocket.localRotation = Quaternion.Slerp(Quaternion.Euler(-55f, -20f, 0), Quaternion.identity, Sm(u, 0.42f, 0.58f)) * Quaternion.Euler(0, 0, roll);
            }
        }
        if (u < RpgTakeAt) { lhA = 0; lhB = 8; lhK = Sm(u, 0.16f, 0.33f); }
        else if (u < 0.84f) { lhA = lhB = 7; lhK = 0; }
        else { lhA = 7; lhB = 0; lhK = Sm(u, 0.84f, 0.96f); }
    }

    void ReloadPose(int w, float u, float a, ref Vector3 pos, ref Vector3 rot)
    {
        bool tac = tacReload; float side = WorkSide;
        // The firing hand never leaves the grip and the rifle stays in the shoulder, on the target: only a
        // small lift and roll of the magwell towards the working hand while the magazines change.
        float work = Sm(u, 0f, 0.1f) * (1 - Sm(u, tac ? 0.66f : RSeated + 0.02f, tac ? 0.86f : RUnder + 0.04f));
        pos += new Vector3(-0.012f, 0.012f, -0.03f) * work * (1 - a * 0.5f); rot += new Vector3(-3f, 2.5f, -9f) * work;
        // The player has to SEE the magazines change. Seen from behind, a level rifle hides its own magazine
        // and the hand on it, so while the hand works the rifle comes up a little and is canted hard: the
        // magazine well swings out to the working side, into the picture, with the hand on the magazine.
        float show = Sm(u, 0.04f, 0.16f) * (1 - Sm(u, tac ? 0.66f : RSeated + 0.02f, tac ? 0.86f : RUnder + 0.04f));
        pos += (tac ? ShowPosTac : ShowPosEmpty) * show; rot += (tac ? ShowRotTac : ShowRotEmpty) * show;
        // Empty magazine, as the video from the owner shows it: the rifle does not stay level. The muzzle goes up
        // 45 degrees or so, the stock slides off the shoulder down against the chest, and the rifle rolls so
        // the magazine faces the working hand; the receiver is in front of the face and the eyes stay on the
        // target over it. It comes back down onto the target as the hand returns to the handguard.
        if (!tac && w == AK)
        {
            float up = Sm(u, 0.02f, 0.14f) * (1 - Sm(u, RHandBack + 0.02f, 0.97f));
            rot += new Vector3(-42f, 3f, -9f) * up; pos += new Vector3(-0.02f, -0.035f, -0.06f) * up;
        }
        float back = 0;
        if (!tac)
        {
            // Then the working hand goes UNDER the rifle to the charging handle on the far side, while the
            // rifle is canted about twenty degrees outboard (top away from the working hand) so the handle
            // comes down to meet it; one full pull to the rear and let it go (never ride it forward), and
            // the hand goes back the way it came, under the rifle, to the handguard. The rifle rocks with the pull.
            float rk = Sm(u, RSeated + 0.02f, ROnHandle) * (1 - Sm(u, RHandBack, RUnderBack + 0.04f)) * Mathf.Clamp01(shoulderT * 2f);
            if (BoltCatch(w)) rk = -0.35f * Sm(u, RSeated + 0.02f, ROnHandle) * (1 - Sm(u, RHandBack, RUnderBack));      // the catch side turned a little to the hand, no big cant
            rot += new Vector3(-1.5f, 1.5f, -20f) * rk; pos += new Vector3(-0.006f, 0.008f, -0.006f) * rk;
            float pull = Mathf.InverseLerp(RPull, RBack, u); pull = pull * pull * (3 - 2 * pull);
            back = BoltCatch(w) ? 0 : pull * (1 - Mathf.InverseLerp(RBack, RHome, u));
            slapT = BoltCatch(w) ? Sm(u, RPull - 0.02f, RPull + 0.03f) * (1 - Sm(u, RBack, RHandBack)) : 0;      // the palm in against the catch and off it
            pos += new Vector3(0, 0, -0.014f) * back; rot += new Vector3(-1.5f, 0, 0) * back;
            rackLag = Sm(u, RBack, RHome);                                   // the hand lets go: it stays back while the bolt flies home
            if (BoltCatch(w) && u >= RPull + 0.03f && !rackJolt) { rackJolt = true; recPV += new Vector3(0, -0.012f, 0.08f); recRV += new Vector3(8f, 0, 0); }     // the bolt runs home off the catch
            if (u >= RHome && !rackJolt) { rackJolt = true; recPV += new Vector3(0, -0.02f, 0.14f); recRV += new Vector3(14f, 0, 0); }   // bolt slams home cleanly without violent kick
        }
        if (!mag[w] || !spare[w]) return;
        var pouchL = mag[w].parent.InverseTransformPoint(cam.transform.TransformPoint(Pouch(side)));
        Vector3 pouchOff = pouchL - magCentre[w];
        // Two magazines are never in the same place: the fresh one comes up BEHIND the one in the rifle (clear of
        // it), its top front corner goes against the paddle, and the old one is rocked forward and gone before the
        // fresh one moves into the well. (They used to pass through each other, and two ribbed magazines run
        // together look like one broken one.)
        Vector3 behind = new(0, -0.06f, -0.085f), onPaddle = new(0, -0.05f, -0.066f), lugIn = new(0, -0.012f, 0);
        var round = (pouchOff + behind) * 0.5f + new Vector3(-0.09f * side, -0.05f, -0.05f);      // out on the working side, under the rifle
        // fresh mag: out of the pouch -> round behind the old one -> sweep forward on the paddle -> front lug in -> rocked home
        spare[w].gameObject.SetActive(u >= RMagOut);
        // tactical: it comes up BESIDE the one in the rifle instead, the hand takes hold of both, the thumb
        // presses the paddle and the old one rocks out still in the hand; the hand shifts across and the fresh one goes in
        Vector3 rel = new(-0.036f * side, -0.03f, -0.004f), beside = new(0.036f * side, -0.04f, 0f);          // beside the seated one and wholly below the receiver
        bool straight = StraightMag(w);
        if (straight && !tac) { behind = new Vector3(0, -0.095f, 0); onPaddle = new Vector3(0, -0.05f, 0); }      // under the empty well, then straight up
        if (tac) { behind = beside; onPaddle = beside; }
        float lugAng = straight ? 0f : 24f;
        if (u < RBehind) { float t = Sm(u, RMagOut, RBehind); spOff = Arc(pouchOff, round, behind, t); spAng = Mathf.Lerp(-22f, 0, t); }
        else if (u < RStrip) { float t = Sm(u, RBehind, RStrip); spOff = Vector3.Lerp(behind, onPaddle, t); spAng = 0; }
        else if (u < RLug) { float t = Sm(u, RStrip, RLug); spOff = Vector3.Lerp(onPaddle, lugIn, t); spAng = lugAng * t; }
        else if (u < RSeated) { float t = Sm(u, RLug, RSeated); spOff = Vector3.Lerp(lugIn, Vector3.zero, t); spAng = lugAng * (1 - t); }
        else { spOff = Vector3.zero; spAng = 0; }
        PoseMag(spare[w], w, spAng, spOff);
        // old mag: stripped out by the fresh one; dropped (empty) or kept in the hand and stowed (tactical)
        if (straight && !tac)
        {
            // the button pressed: the empty one drops straight out of the well and is gone before the fresh one comes up
            if (u < RHandOff + 0.02f) { oldOff = Vector3.zero; oldAng = 0; }
            else if (u < RAtPouch) { float t = Mathf.InverseLerp(RHandOff + 0.02f, RAtPouch, u); oldOff = new Vector3(0, -0.09f, 0) * t * t; oldAng = 0; }
            else { if (!dropped) { dropped = true; DropMag(w); } mag[w].gameObject.SetActive(false); }
        }
        else if (u < RBehind) { oldOff = Vector3.zero; oldAng = 0; }
        else if (u < RStrip) { float t = Sm(u, RBehind, RStrip); oldOff = (tac ? (straight ? new Vector3(0, -0.045f, 0) : new Vector3(0, -0.03f, 0.01f)) : new Vector3(0, -0.05f, 0.04f)) * t; oldAng = (tac ? (straight ? 0f : 24f) : 40f) * t; }      // (15 Dec 2026: a straight magazine comes straight down out of the well, never rocked)
        else if (!tac)
        {
            if (!dropped) { dropped = true; DropMag(w); }
            mag[w].gameObject.SetActive(false);
        }
        // tactical: the two magazines side by side in the one hand while the full one is rocked in, then the
        // fingers slide the part-used one away and it goes back into the pouch
        else if (u < RLug) { float t = Sm(u, RStrip, RLug); oldOff = Vector3.Lerp(straight ? new Vector3(0, -0.045f, 0) : new Vector3(0, -0.03f, 0.01f), spOff + rel, t); oldAng = Mathf.Lerp(straight ? 0f : 24f, spAng, t); }
        else if (u < RSeated) { oldOff = spOff + rel; oldAng = spAng; }
        else if (u < 0.72f) { float t = Sm(u, RSeated, 0.72f); oldOff = Arc(rel, round, pouchOff, t); oldAng = -22f * t; }
        else mag[w].gameObject.SetActive(false);
        if (mag[w].gameObject.activeSelf) PoseMag(mag[w], w, oldAng, oldOff);
        if (bolt[w]) bolt[w].localPosition = boltHome[w] + new Vector3(0, 0, -0.085f) * back;
        // the G36's lever lies flat along the receiver top under the carry handle: the hand swings its front end out to
        // the working side, pulls it right back, lets go - and its spring folds it flat again once the carrier is home
        if (w == AK && GunFactory.G36) G36Lever(w, tac ? 0 : Sm(u, RUnder + 0.03f, ROnHandle + 0.005f) * (1 - Sm(u, RHome + 0.01f, RHandBack + 0.03f)));
        // what the working hand is doing (see Support): 0 handguard, 1 pouch, 2 fresh mag, 3 old mag, 4 charging handle
        if (u < RAtPouch) { lhA = 0; lhB = 1; lhK = Sm(u, RHandOff, RAtPouch); }
        else if (u < 0.2f) { lhA = 1; lhB = 2; lhK = Sm(u, RMagOut, 0.2f); }
        else if (u < RSeated) { lhA = lhB = 2; lhK = 0; }
        else if (tac)
        {
            if (u < 0.72f) { lhA = lhB = 3; lhK = 0; }
            else { lhA = 1; lhB = 0; lhK = Sm(u, 0.72f, 0.86f); }
        }
        else if (BoltCatch(w) ? side > 0 : side < 0)
        {
            // (the NATO rifles' bolt catch is on the receiver's LEFT: the support hand of a right-shoulder shooter goes straight
            //  to it from the seated magazine, and slaps it; from the left shoulder it is the far side, the way under the rifle)
            // Rifle in the left shoulder: the working hand is the right one and the charging handle is on its
            // own side of the rifle. No going underneath - the hand that seated the magazine goes straight up
            // to the handle, racks it and returns to the handguard. An AK does not hold its bolt open on an
            // empty magazine, so it will not fire until this is done.
            if (u < ROnHandle) { lhA = 2; lhB = 4; lhK = Sm(u, RSeated, ROnHandle - 0.03f); }
            else if (u < RHandBack) { lhA = lhB = 4; lhK = 0; }
            else { lhA = 4; lhB = 0; lhK = Sm(u, RHandBack, 0.95f); }
        }
        else
        {
            if (u < RUnder) { lhA = 2; lhB = 5; lhK = Sm(u, RSeated, RUnder); }                 // lets go of the seated mag, drops under the rifle
            else if (u < ROnHandle) { lhA = 5; lhB = 4; lhK = Sm(u, RUnder, ROnHandle); }        // up the far side onto the handle
            else if (u < RHandBack) { lhA = lhB = 4; lhK = 0; }
            else if (u < RUnderBack) { lhA = 4; lhB = 5; lhK = Sm(u, RHandBack, RUnderBack); }   // back the way it came
            else { lhA = 5; lhB = 0; lhK = Sm(u, RUnderBack, 0.97f); }
        }
    }

    // the empty mag falls to the ground and stays there a while — ZERO colliders, ZERO Rigidbody:
    // uses lightweight raycast floor bounce so it is 100% physically impossible to push or depenetrate the player.
    void DropMag(int w)
    {
        var m = mag[w]; if (!m) return;
        var go = Instantiate(m.gameObject); go.name = "Dropped mag";
        // (its rounds: a copy of what it held then, not the magazine's mesh, which the fresh one goes on to fill)
        var dr = go.transform.Find("Mag rounds"); if (dr && magRounds) { var f = dr.GetComponent<MeshFilter>(); f.sharedMesh = Instantiate(magRounds.sharedMesh); }
        foreach (var oldC in go.GetComponentsInChildren<Collider>(true)) DestroyImmediate(oldC);
        foreach (var oldRb in go.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(oldRb);
        go.transform.SetPositionAndRotation(m.position - cam.transform.up * 0.14f + cam.transform.forward * 0.22f, m.rotation);
        go.transform.localScale = m.lossyScale;
        go.layer = 2; // Ignore Raycast
        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

        var cc = player ? player.GetComponent<CharacterController>() : null;
        var drop = go.AddComponent<KinematicDropProp>();
        drop.Init((cc ? cc.velocity * 0.45f : Vector3.zero) - cam.transform.up * 0.9f + cam.transform.forward * 0.35f,
                  Random.insideUnitSphere * 180f, 18f, player ? player.transform : null);
    }

    // ---------- looking the rifle over (key I), owner, Dec 2026 ----------
    // What a soldier does with a quiet moment: the rifle comes in off the shoulder and is rolled over to show its right
    // side (the ejection port, the selector), then flipped to show its left; the support hand rocks the magazine out,
    // lifts it up to the eyes to see the round on top and turns it once, rocks it back in with a slap; then a press check
    // - the charging handle drawn back a few centimetres to see brass in the chamber, and let go - and the rifle goes back
    // up to the ready. Every move eases in and out, the big ones go a little past and settle (the rifle has weight), and
    // the support hand starts each of its moves a beat after the rifle. The firing hand never leaves the pistol grip.
    // Fire, aim, reload, sprint or a weapon change stops it: the rifle comes straight back to the ready (0.2 s).
    public const float InspectTime = 4.2f;
    public bool Inspecting => Playing(inspectAnim);
    /// <summary>For the probe: what of each arm is drawn, and where the gun stands on the screen.</summary>
    // the ready pose: where the rear sight stands in front of the eye (camera space, m) and how the gun is turned
    // (Euler: x + muzzle down, y - muzzle to the left, z + top to the left)
    static readonly Vector3[] ReadySight = { new(0.095f, 0.010f, 0.06f), new(0.13f, -0.075f, 0.20f), Vector3.zero, new(0.10f, -0.018f, 0.05f), new(0.11f, 0.004f, 0.08f) };          // (p fp01: the rifle's rear sight came 80 % across and 32 % up; his pictures have it at 73 and 45)
    static readonly Vector3[] ReadyTurn = { new(-2f, -8f, 3f), new(-1.5f, -8f, 3f), Vector3.zero, new(-1.5f, -6f, 2f), new(-1.5f, -7f, 2.5f) };
    // (owner, 8 Dec 2026, his picture of the machine gun at the ready: "the rear sight, the front sight and the whole
    //  receiver cover, with a little of the start of the stock" - and that angle for every gun.) In it the rear sight
    //  stands 81 % across and 53 % up, the front sight 55 % across at the same height, the cover running level between
    //  them and the first of the stock in the bottom right corner. So the rear sight (the gun's aim point) is put where
    //  it is there, a set distance before the eye, and the gun is turned in about it until its front end comes to the
    //  front sight's place - worked out from each gun's own length from rear sight to muzzle, so a long PKM and a short
    //  AK show the same picture. (The launcher keeps its table pose: its sight is on the tube, the owner passed it.)
    // (on an AK or a PKM the rear sight is at the FRONT of the receiver, not at its back as on his machine gun, and held
    //  out at a set distance the stock lay in front of the eye and filled the corner - the PKM's and the SVD's above all.
    //  In his picture the gun is in the shoulder: the stock runs back under the eye and out of sight, only its start in
    //  the corner. So the butt plate is put just behind the eye (ReadyButtZ), and how far out the rear sight comes follows
    //  from each gun's own length; across, the rear sight and the front end go where they are in his picture.)
    static readonly bool[] ReadyNew = { true, true, false, false, true };
    // across (-1 left .. 1 right): the AK's rear sight is a hand ahead of its cover, so it stands further in than his machine
    // gun's (fp13: at 0.50 the AK's cover ran off the edge and no stock showed; at 0.26 the whole cover and the start of the
    // stock); the PKM's at 0.50 is his picture. Butt: m before the eye (the SVD's cheek piece is tall: its butt a little further back)
    static readonly float[] ReadyRearXs = { 0.45f, 0.45f, 0f, 0f, 0.45f }, ReadyButtZs = { -0.11f, 0f, 0f, 0f, -0.18f };      // (9 Dec 2026, with the set turn: drawn back - the trigger groups below the edge; the SVD less, its scope already near the eye; the M249, whose rear sight is at the back of its receiver as on his gun, 0.65 across)
    public static float ReadyRearY = -0.05f, ReadyFrontX = 0.10f;
    // (9 Dec 2026, the owner beside the machine gun of the modern shooter: the gun drawn back and down until the trigger group
    //  is out of the picture and no more than 3 % of the stock shows, the end of the receiver cover at a height that does not
    //  block the view, and the gun turned only 5-7 deg off the line of sight - the butt really between the ball of the
    //  shoulder and the cheek, so the muzzle is at the level of the eyes. So the turn is set (ReadyYaw, deg; 0 = solved from
    //  ReadyFrontX as before) and the pitch puts the muzzle's end at ReadyMuzzleY on the screen (-1 bottom .. 1 top))
    // (owner, 14 Dec 2026, from play: "the gun too high and too close, the cover's end, the stock's start and the pistol grip cut
    //  off the right edge". Measured on the AK-47: the cover end stood at x 1.05 of the screen, the grip at y -0.14 - the firing
    //  hand wholly out of the picture - because the butt was held no more than 1 cm before the eye and the fit then pushed the
    //  gun out. Now the muzzle is held just UNDER the horizon (-0.22: a low ready, not +0.01 over it, which pitched the rear down
    //  out of the frame), the butt may stand 10 cm out (ReadyButtZMax), the cover end goes a little lower and in: cover end at
    //  (0.91, 0.47), grip at the bottom edge, palm at y 0.08, top 0.54 -> 0.48, 17 % of the screen. A narrower gun lens was tried
    //  (34-40 deg): the fit took the gun nearer and the grip went out again)
    public static float ReadyYaw = 6.8f, ReadyMuzzleY = -0.22f, ReadyRoll = 1.2f, LiftOptic = 0.20f, LiftIron = 0.06f, LiftMg = 0.12f;      // (lifts measured 14 Dec 2026 on the AK-74, M4A1, HK416, PKM, M240B: 0.10/0.03/0.06 gave 15.4-18.8 %, these 16.2-19.8 %)
    Vector3 readyRot;      // (CoD MW2 Remastered calibration: 6.8 deg natural shoulder-pocket toe-in toward center crosshair, 1.2 deg crisp upright rail, +0.01 muzzle aimed on threat horizon instead of asphalt!)
    // (9 Dec 2026, the owner, his game beside the shooter's machine gun: "the eye over the place where the receiver cover meets
    //  the stock, the whole cover in the bottom right, from its front to its end, and of the stock only about 1 % where it meets
    //  the receiver at the very bottom edge - not pushed back until the cover is cut off (the AK), not a long stock (the PKM)".
    //  So the pose is anchored on the END OF THE RECEIVER COVER, not on the butt plate: that point goes to its place in the
    //  bottom right (ReadyCoverAt), the gun is turned the set 6 deg off the line of sight, its muzzle at the eye's height, and
    //  how far out the cover end stands is what puts the muzzle near the crosshair (ReadyFrontX).
    //  Where the cover ends, off each gun's own top line (the probe's profile, 2 cm steps behind the rear sight): the AK's
    //  dust cover runs 23 cm back from its rear sight at 9 mm under it, then the top drops to the stock; on the PKM and the
    //  M249 the rear sight stands at the back of the cover and the top drops 2-4 cm behind it; the SVD's receiver ends under the
    //  scope's eye end and its cheek-rest stock is tall: with the others' numbers a quarter of the screen was stock, or the
    //  scope came to the eye - so its cover end goes out to the right edge and lower, its muzzle further right (the gun
    //  farther off), and the stock falls below the frame.)
    public static float ReadyOpticOut = 0.025f, ReadyOpticFrontX = 0.04f; public static float ReadyButtZMax = 0.10f; public static bool ReadyOnCover = true; public static Vector2 ReadyCoverAt = new Vector2(0.68f, -0.08f); public static float ReadyCoverFrontX = 0.14f;
    // (9 Dec 2026, the owner: the other rifles of the armory too - the AK-74, the FAL, the G36 have their own receivers.) So
    // the cover end is found on each gun as it is built, off its own top line: going back from the iron rear sight in 1 cm
    // steps, until the top has dropped to the stock (below). The SVD: its sight is the scope's eye end, the top
    // under it is the scope; its receiver end is set (65 mm under it, 2 cm back). An unreadable mesh: the AK-47's numbers.
    readonly Vector3[] coverEnd = new Vector3[Slots]; readonly Transform[] coverFor = new Transform[Slots];
    public string CoverEndDebug(int w) => model[w] ? $"cover end {CoverEnd(w):F3} (rear sight {sight[w]:F3})" : "-";
    Vector3 CoverEnd(int w)
    {
        var m = model[w];
        if (!m) return sight[w];
        if (coverFor[w] == m) return coverEnd[w];
        coverFor[w] = m;
        if (w == Sniper) return coverEnd[w] = sight[w] + new Vector3(0, -0.067f, -0.02f);
        if (w == PKM)
        {
            var gmeta = GunFactory.GpmgInfo(mgKind);
            return coverEnd[w] = new Vector3(0f, gmeta.railTopY, gmeta.CoverHingeV.z + gmeta.CoverGripV.z - 0.030f);
        }
        // (a rifle of the arsenal: the end of its cover is where its receiver ends - set off its model, whatever stock is on it:
        //  a stock running on at the height of the cover would be taken for more cover, and the picture at the ready would
        //  change with the stock)
        // (the FAMAS, a bullpup: its "stock" is the butt pad 30 cm behind the receiver's top - the cheek lies 14 cm ahead of it,
        //  on the comb: taken from the pad, the rifle stood 12 cm out in front of the eye and filled 13-16 % of the screen)
        if (w == AK && GunFactory.ArsenalRifle(GunFactory.Rifle)) { var am = GunFactory.AkInfo(GunFactory.Rifle); return coverEnd[w] = new Vector3(0, am.coverTopY, am.StockMountV.z + (GunFactory.Rifle == GunFactory.RifleFamas ? 0.14f : HG(123, 0.02f))); }
        if (w == AK && GunFactory.G36) return coverEnd[w] = IronRear(w) + new Vector3(0, -HG(117, 0.01f), -HG(116, 0.17f));      // (Round 4: off its iron rear sight - with an optic on, sight[] is the optic's eye point, and the cover end went back with it: the G36 9 %)      // (the G36: its sight is in the carry handle, whose top runs back level 16 cm from it and then falls to the stock)
        var sn = GunFactory.Find(m, "Sight"); Vector3 rs = w == AK && rifleOptic > 0 && sn ? m.InverseTransformPoint(sn.position) : sight[w];      // (the iron rear sight: with an optic on, sight[] is the optic's eye point)
        const int n = 70; var top = new float[n]; for (int k = 0; k < n; k++) top[k] = float.NegativeInfinity; bool any = false;
        foreach (var mf in m.GetComponentsInChildren<MeshFilter>(false))
        {
            var mesh = mf.sharedMesh; var r = mf.GetComponent<Renderer>(); if (!mesh || !r || !r.enabled || !mesh.isReadable) continue;
            if (r.gameObject.layer != GunLayer && r.gameObject.layer != m.gameObject.layer) continue;
            if (OpticPart(mf.transform, m)) continue;      // (Round 4: the receiver's own top - not an optic or its mount, which would set it by whichever was on first)
            var tm = m.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            foreach (var v in mesh.vertices)
            {
                var p = tm.MultiplyPoint3x4(v); if (Mathf.Abs(p.x) > 0.06f) continue;      // the gun's own body, not a sling or a bipod leg out to the side
                int k = Mathf.FloorToInt((rs.z - p.z) / 0.01f); if (k < 0 || k >= n) continue;
                if (p.y > top[k]) { top[k] = p.y; any = true; }
            }
        }
        if (!any) return coverEnd[w] = rs + (w == AK ? new Vector3(0, -0.012f, -0.235f) : new Vector3(0, -0.005f, -0.03f));
        // the cover's own height: the middle of the top line in the first 5 cm behind the rear sight; the cover goes on while
        // the top stays within 20 mm of it - over a dip (the FAL's) or a single gap in the mesh - and ends where it has been
        // lower for more than 8 cm (the stock). (By hand, 1 cm steps: AK-47 25, AK-74 26, FAL 35 - its rear sight is at
        // the back - G36 17 under its carry handle, PKM and M249 3.)
        var near = new System.Collections.Generic.List<float>(); for (int k = 0; k < 5; k++) if (!float.IsNegativeInfinity(top[k])) near.Add(top[k]);
        near.Sort(); float level = near.Count > 0 ? near[near.Count / 2] : rs.y - 0.01f, thr = level - 0.02f;
        int last = 0, gap = 0;
        for (int k = 0; k < 46; k++)
        {
            if (float.IsNegativeInfinity(top[k])) continue;
            if (top[k] >= thr) { last = k; gap = 0; } else if (++gap > 8) break;
        }
        float back = (last + 1) * 0.01f;
        // two whose top line does not drop at the end of the receiver: the FAL's stock runs straight on in line with it (its
        // rear sight, at the back of the receiver, 28-29 cm), the G36's under its carry handle (17 cm) - put on what the line
        // gave, the whole stock showed
        bool set = w == AK && (GunFactory.Fal || GunFactory.G36);
        if (w == AK && GunFactory.Fal) back = 0.29f; else if (w == AK && GunFactory.G36) back = 0.17f;
        return coverEnd[w] = new Vector3(0, set || last == 0 ? level : Mathf.Min(level, top[last]), rs.z - back);
    }
    // the arsenal's rifles at the ready: how much lower than the AK-47's line, [AK-12 / AK-74 / AK-103][irons, holographic, red dot, 4x][right, left shoulder]
    static readonly float[,,] ArsenalLow =
    {
        { { 0.02f, 0.00f }, { 0.05f, 0.02f }, { 0.15f, 0.08f }, { 0.22f, 0.14f } },
        { { -0.055f, -0.08f }, { 0.01f, -0.03f }, { 0.05f, 0.01f }, { 0.18f, 0.10f } },
        { { -0.02f, -0.09f }, { 0.07f, -0.02f }, { 0.12f, 0.02f }, { 0.22f, 0.18f } },
    };
    // (the same 24, after the fit: the drop before it is taken up by the fit - a step of the fit less for every step of drop,
    //  and the picture moved by fits of a step: measured 13 Dec 2026, 0.03 more drop changed the 24 by -1.1 to +0.6 % of the
    //  screen, neither way in order. What is added after the fit is not taken up: lower shrinks the picture ~15 % of the
    //  screen for each half-height, and can only take the gun further from the middle box and the top line; the few that
    //  are raised (the slim rifles on their irons, small in the picture) are checked on the screen by the framing check)
    static readonly float[,,] MgTrim =       // [PKM, M249, MG5, M240B, PKP][irons, holo, red dot, 4x][R, L]
    {
        { { -0.131f, -0.005f }, { 0.034f, -0.085f }, { 0.034f, -0.058f }, { 0.027f, -0.107f } },          // PKM: on the right its optics' window met the middle box (26-36 px)
        { { -0.021f, -0.050f }, { 0.070f, 0.044f }, { 0.083f, 0.071f }, { 0.098f, 0.048f } },       // M249: on its irons 15.5-15.7 % (now 17.3); the holo on the right 0-5 px from the box
        { { 0.017f, -0.104f }, { 0.014f, -0.057f }, { 0.048f, -0.054f }, { -0.025f, -0.010f } },  // MG5: holo, red dot and 4x 21.9-22.7 % and in the box (held off the 22 % edge: the idle sway moves a frame's area 1-1.5 %)
        { { -0.153f, -0.012f }, { -0.005f, 0.000f }, { -0.050f, -0.025f }, { -0.018f, -0.019f } },
        { { -0.069f, -0.121f }, { -0.032f, -0.065f }, { -0.024f, -0.056f }, { -0.018f, -0.041f } },
    };
    // (and a turn out for the one the fit clears by its outline and the picture still touches: the M249's front sight, 4 px)
    public static bool ProbeStill;
    public static bool ProbeSprint;
    public static bool SprintHandOff;     // (the old sprint: the support hand off the rifle, pumping - off since 14 Dec 2026)       // (measuring: the sprint pose held without running - FPFramingCheck -fpstates)        // (measuring: no breath and no look sway in the pose - FPFramingCheck)
    static readonly float[,] MgTurn = { { 0f, 0f, 0f, 0f }, { 1.5f, 0f, 0f, 0f }, { 0f, 0f, 0f, 0f }, { 0f, 0f, 0f, 0f }, { 0f, 0f, 0f, 0f } };
    static readonly float[,,] ArsenalTrim =
    {
        { { -0.052f, -0.058f }, { 0.030f, 0.000f }, { 0.002f, 0.017f }, { -0.014f, 0.018f } },       // AK-12  [irons, holo, red dot, 4x][R, L]
        { { -0.040f, -0.081f }, { -0.017f, -0.017f }, { -0.023f, -0.018f }, { 0.000f, 0.008f } },     // AK-74 (red dot, left: 0.10 took it from 19.48 to 16.76 %)
        { { -0.045f, -0.054f }, { -0.031f, 0.003f }, { 0.000f, 0.019f }, { 0.022f, 0.002f } },        // AK-103
    };
    // (the NATO rifles, 13 Dec 2026: the same drop after the fit, each set from the framing check towards 18 % of the screen -
    //  M4A1, HK416, HK417, SCAR-H, HK437, FAMAS, G36K x [irons, holo, red dot, 4x] x [right shoulder, left])
    // (the AK-47, 14 Dec 2026, V2 brief's 17-19 %: from the left its optics stood at 16.5-16.8 % - raised a little after the fit)
    static readonly float[,] Ak47Trim = { { 0f, 0f }, { 0f, -0.025f }, { 0f, -0.025f }, { 0f, -0.02f } };
    static readonly float[,,] NatoTrim =
    {
        { { -0.015f, 0.015f }, { 0.018f, 0.009f }, { 0.030f, 0.042f }, { 0.060f, 0.090f } },      // M4A1   (17.5/17.3, 20.2/20.0, 20.2/20.8, 19.6/20.4 % untrimmed; irons from the left -0.02 put 6 px in the middle box once its magazine was filled out, 0 still 2)
        { { 0.000f, -0.045f }, { 0.051f, -0.002f }, { 0.044f, 0.066f }, { 0.014f, 0.023f } },      // HK416  (17.9/17.6, 20.4/20.2, 20.5/21.1, 19.4/20.3)
        { { 0.007f, -0.010f }, { 0.080f, 0.063f }, { 0.100f, 0.078f }, { 0.063f, 0.100f } },      // HK417  (18.2/17.7, 20.2/19.7, 20.7/21.5, 19.7/20.7)
        { { 0.000f, 0.000f }, { 0.033f, 0.069f }, { 0.118f, 0.126f }, { 0.140f, 0.155f } },       // SCAR-H (18.0/17.8, 18.9/18.7, 21.2/21.4, 21.8/22.2)
        { { 0.080f, 0.043f }, { 0.153f, 0.137f }, { 0.126f, 0.150f }, { 0.100f, 0.133f } },       // HK437  (20.5 irons R, 20.8/20.5, 21.4/22.1, 20.7/21.6)
        { { -0.025f, -0.028f }, { 0.047f, 0.044f }, { 0.020f, 0.040f }, { 0.047f, 0.089f } },    // FAMAS  (its cheek on the comb - see CoverEnd - then 16.1/15.5, 18.8/18.3, 18.2/18.6, 17.9/18.6, the last two in the middle box from the left; its irons go no
        //  higher than about 16.5 %: the carrying handle stands tall, and at -0.035/-0.05 it reached the 0.60 line and the middle box)
        { { 0.034f, -0.003f }, { 0.074f, 0.074f }, { 0.100f, 0.111f }, { 0.078f, 0.116f } },       // G36K   (19.6/19.1, 20.0/20.2, 20.9/21.3, 20.7/21.3)
    };
    (Vector3, Vector3) CoverReady(int w, float tv, float th, Vector3 mz)
    {
        Vector3 ce = CoverEnd(w), dm = mz - ce;
        bool sv = w == Sniper;      // (the SVD: its receiver end out at the right edge and lower, its muzzle further right - farther from the eye, its scope smaller, the tall stock below the frame)
        // (the FAL and the G36: their stocks run straight on at the height of the receiver and do not fall away below the
        //  frame - their cover end goes out to the right edge, as the SVD's)
        bool inline = w == AK && (GunFactory.Fal || GunFactory.G36);
        float cx = (sv ? HG(32, 0.92f) : inline ? HG(35, 0.92f) : HG(28, ReadyCoverAt.x)) * th, cy = (sv ? HG(33, -0.7f) : HG(29, ReadyCoverAt.y)) * tv, fx = (sv ? HG(34, 0.085f) : w == AK && GunFactory.G36 ? HG(114, ReadyCoverFrontX) : HG(30, ReadyCoverFrontX)) * th, fy = HG(27, ReadyMuzzleY) * tv;
        // (V4, 9 Dec 2026: the middle of the picture and everything above it left open. The whole gun a little lower, and the three
        //  that carry something tall on top lower still: the SVD's scope, the G36's carry handle, the M249's feed cover and sight)
        // (owner, 9 Dec 2026: "no more than 22 %; the guns look huge in play" - all of them lower again, 0.07 -> 0.20 of the
        //  half-height: 13-22 % of the screen from either shoulder, their top under the middle. Pushed deeper instead they hardly
        //  shrank - the support arm reached on after them. The SVD and the G36, already small, keep the drop they had)
        float low = HG(91, 0.00f) + (sv ? HG(92, 0.08f) : w == AK && GunFactory.G36 ? HG(93, -0.02f) : w == PKM ? (mgKind == 0 || mgKind == 4 ? HG(150, -0.08f) : HG(94, -0.04f)) : 0f);      // (Exact 20-22% CoD MW2 Remastered hero footprint: whole receiver, belt & support hand inside lower-right quadrant, center crosshair 100% clear!)
        low += Mathf.SmoothStep(0, 1, (1 - shoulderT) * 0.5f) * HG(136, 0.04f);
        // (14 Dec 2026: with the muzzle under the horizon and the butt out 10 cm every gun stands lower and further - the optics'
        //  tops 0.43-0.51 under their 0.63 line, 13-16 % of the screen. Each class lifted back, BEFORE the fit, which still keeps
        //  the middle box clear and the top under its line)
        if (w == AK) low -= HasOptic(w) ? HG(307, LiftOptic) : HG(308, LiftIron); else if (w == PKM) low -= HG(309, LiftMg);
        if (w == AK && GunFactory.Rifle == GunFactory.RifleAk47) { cx += HG(137, 0.00f) * th; cy += 0.04f * tv; fy += 0.02f * tv; }
        // (the AK arsenal, 13 Dec 2026: each held to the AK-47's picture - the middle box clear from either shoulder, its top
        //  no higher than the AK-47's, 17-19 % of the screen. The AK-12 stands tall over its cover (the rail, the sights'
        //  towers) and its brake is long: lower and its muzzle further out; the AK-74's long brake a little out)
        if (w == AK && GunFactory.ArsenalRifle(GunFactory.Rifle))
        {
            // (measured, 13 Dec 2026: the fit takes the muzzle out of the middle box by itself; what is left is how much of the
            //  screen each fills, and that differs by rifle, by what stands on it and by shoulder - the sleeve of the other arm
            //  shows from the left. One drop for each of the 24, set from the framing check towards 18 % of the screen)
            // (the NATO rifles: their optics on their own top rails as the AK-12's - its drop before the fit; each its own trim after)
            int ag = GunFactory.Rifle == GunFactory.RifleAk12 || GunFactory.NatoRifle(GunFactory.Rifle) ? 0 : GunFactory.Rifle == GunFactory.RifleAk74 ? 1 : 2, ao = HasOptic(w) ? Mathf.Clamp(rifleOptic, 1, 3) : 0;
            low += Mathf.Lerp(HG(170 + ag * 8 + ao * 2, ArsenalLow[ag, ao, 0]), HG(171 + ag * 8 + ao * 2, ArsenalLow[ag, ao, 1]), Mathf.SmoothStep(0, 1, (1 - shoulderT) * 0.5f));
        }
        if (w == PKM)
        {
            cx -= (mgKind == 0 || mgKind == 4 ? 0.08f : 0.02f) * th;
            fx += (mgKind == 1 ? 0.10f : HasOptic(w) ? HG(153, 0.04f) : HG(151, 0.02f)) * th;
        }
        cy -= low * tv; fy -= low * tv;
        float yaw = HG(26, ReadyYaw), roll = HG(23, ReadyRoll);
        if (SideMountOptic(w)) fx += HG(147, ReadyOpticFrontX) * th;
        // AT THE READY, LOW IN THE SHOULDER (owner, 14 Dec 2026, beside his pictures of a modern shooter at the ready): one
        // equation for every gun, from its own points, no number set for any one of them. The gun is held at fixed angles -
        // turned in toward the middle CodYaw, its muzzle CodPitch under the level, canted CodRoll - with the end of its
        // receiver cover at CodCoverX across the screen and CodZ (times its ReadyNear) in front of the eye. Only the height
        // of the cover end is solved, from the gun's own silhouette: the highest it may stand (0.06-0.34 of the screen)
        // with the top of the gun - rail, sights, optic - no higher than CodTopMax and the whole magazine under the bottom
        // edge. How much of the picture each gun fills is its distance alone (ReadyNear, measured by the framing check).
        if (HG(310, CodMagHide ? 1f : 0f) > 0.5f && w != Sniper && w != Launcher)
        {
            var (Cc, Rc) = CodSolve(w, tv, th, ce);
            readyRot = Rc;
            return (Cc - Quaternion.Euler(Rc) * ce, Rc);
        }
        var adj = FitFor(w, cx, cy, fx, fy, yaw, roll, ce, dm, tv, th);
        cx += adj.x * th; fx += adj.x * th; cy -= adj.y * tv; fy -= adj.y * tv; yaw -= fitTurn[w];
        if (w == PKM)
        {
            // (13 Dec 2026: each machine gun with each optic from each shoulder brought into the class's band, 16-22 % of the
            //  screen, after the fit - lower shrinks the picture and only takes it further from the middle box and the top line)
            int mk = Mathf.Clamp(mgKind, 0, 4), mo = Mathf.Clamp(pkmOptic, 0, 3);
            float trim = Mathf.Lerp(HG(230 + mk * 8 + mo * 2, MgTrim[mk, mo, 0]), HG(231 + mk * 8 + mo * 2, MgTrim[mk, mo, 1]), Mathf.SmoothStep(0, 1, (1 - shoulderT) * 0.5f));
            cy -= trim * tv; fy -= trim * tv; yaw -= HG(270 + mk * 4 + mo, MgTurn[mk, mo]);
        }
        if (w == AK && GunFactory.Rifle == GunFactory.RifleAk47)
        {
            int ao = HasOptic(w) ? Mathf.Clamp(rifleOptic, 1, 3) : 0; float t47 = Mathf.Lerp(Ak47Trim[ao, 0], Ak47Trim[ao, 1], Mathf.SmoothStep(0, 1, (1 - shoulderT) * 0.5f));
            cy -= t47 * tv; fy -= t47 * tv;
        }
        if (w == AK && GunFactory.ArsenalRifle(GunFactory.Rifle))
        {
            int ag = GunFactory.Rifle == GunFactory.RifleAk12 ? 0 : GunFactory.Rifle == GunFactory.RifleAk74 ? 1 : 2, ao = HasOptic(w) ? Mathf.Clamp(rifleOptic, 1, 3) : 0;
            int nr = GunFactory.Rifle - GunFactory.RifleNato0; float sl = Mathf.SmoothStep(0, 1, (1 - shoulderT) * 0.5f);
            float trim = GunFactory.NatoRifle(GunFactory.Rifle) ? Mathf.Lerp(NatoTrim[nr, ao, 0], NatoTrim[nr, ao, 1], sl)
                : Mathf.Lerp(HG(200 + ag * 8 + ao * 2, ArsenalTrim[ag, ao, 0]), HG(201 + ag * 8 + ao * 2, ArsenalTrim[ag, ao, 1]), sl);
            cy -= trim * tv; fy -= trim * tv;
        }
        solved:
        var (C, rot) = SolveCover(w, cx, cy, fx, fy, yaw, roll, ce, dm);
        readyRot = rot;
        return (C - Quaternion.Euler(rot) * ce, rot);
    }
    // (the AK-47's and the AK-74's optics on the side mount, over the receiver a hand from the eye; the FAL's and the G36's
    //  stand on the top cover and the handle, further forward: theirs keep the irons' depth - out with them, the G36 was 9 %)
    bool SideMountOptic(int w) => w == AK && rifleOptic > 0 && GunFactory.Rifle != GunFactory.RifleAk12 && !GunFactory.NatoRifle(GunFactory.Rifle);      // (the NATO rifles' too: on their own top rails)      // (the AK-12's stands on its own top rail, ahead of its rear sight: it keeps the irons' depth)
    (Vector3, Vector3) SolveCover(int w, float cx, float cy, float fx, float fy, float yaw, float roll, Vector3 ce, Vector3 dm)
    {
        Vector3 rot = Vector3.zero, C = Vector3.zero;
        float zlo = 0.07f, zhi = 0.9f, bmax = w == AK && GunFactory.G36 ? HG(115, ReadyButtZMax) : HG(52, ReadyButtZMax);
        if (SideMountOptic(w)) bmax += HG(146, ReadyOpticOut);
        if (w == PKM) bmax += HG(149, mgKind == 0 || mgKind == 4 ? -0.14f : mgKind == 2 ? -0.12f : mgKind == 3 ? -0.10f : -0.06f);      // keep backZ cleanly 9-14 cm (never clipped behind camera!) for full 20-22% CoD LMG silhouette!
        for (int it = 0; it < 22; it++)
        {
            float zc = (zlo + zhi) * 0.5f; C = new Vector3(cx * zc, cy * zc, zc);
            float plo = -30f, phi = 30f;
            for (int k = 0; k < 22; k++)
            {
                float pm = (plo + phi) * 0.5f; var M = C + Quaternion.Euler(pm, -yaw, roll) * dm;
                if (M.y / M.z > fy) plo = pm; else phi = pm;      // pitch + = muzzle down
            }
            rot = new Vector3((plo + phi) * 0.5f, -yaw, roll);
            var Mz = C + Quaternion.Euler(rot) * dm;
            // (9 Dec 2026: the muzzle's place across the screen pushed a long gun away until its butt stood 30 cm IN FRONT of the eye
            //  and the support hand 90 cm off - no arm reaches that. The butt plate stays by the shoulder: a gun whose butt would
            //  go further forward than ReadyButtZMax comes nearer instead, and its muzzle goes on out past the edge, as the modern
            //  shooter's machine gun does)
            var Bz = C + Quaternion.Euler(rot) * (butt[w] - ce);
            if (Mz.x / Mz.z > fx || Bz.z > bmax) zhi = zc; else zlo = zc;          // the further out the cover end, the further right the muzzle
        }
        // (14 Dec 2026: each gun, optic and shoulder at its own distance along the eye's ray to the cover end - the cover end
        //  stays where it is on the screen - so that it fills its share of the picture: ReadyTune, measured by the framing check)
        C *= ReadyNear(w);
        return (C, rot);
    }
    // ---- the gun's outline for the fit: its points (gun space) - every few vertices and the middles and edges of its
    //      triangles, so a long barrel side is not missed - and which of them are the optic or its mount ----
    // THE DISTANCE OF EACH GUN AT THE READY (14 Dec 2026): a scale on the cover end's distance for each gun ("r" and the
    // rifle's number, "m" and the machine gun's), optic (o0 irons .. o3) and shoulder (R, L) - Resources/Weapons/ready_tune
    // ("key value" lines), or the file after -readytune (the tuner's runs, without a build). 1 = as solved.
    static System.Collections.Generic.Dictionary<string, float> readyTune;
    public string ReadyTuneKey(int w) => (w == AK ? "r" + GunFactory.Rifle : w == PKM ? "m" + mgKind : "w" + w) + "o" + (w == AK ? rifleOptic : w == PKM ? pkmOptic : 0) + (shoulderT >= 0 ? "R" : "L");
    public string TuneKeyNow => Shown >= 0 && Shown < Slots ? ReadyTuneKey(Shown) : "-";
    public float TuneScaleNow => Shown >= 0 && Shown < Slots ? ReadyNear(Shown) : 1f;
    // (the framing check's tuner: this gun's distance set, and its pose found again)
    public void TuneScaleSet(float v) { int w = Shown; if (w < 0 || w >= Slots) return; ReadyNear(w); readyTune[ReadyTuneKey(w)] = Mathf.Clamp(v, HG(321, CodNearMin), 2.5f); magFor[w] = null; }
    public static string ReadyTuneText()
    {
        var sb = new System.Text.StringBuilder("# the distance of each gun at the ready (ViewModel.ReadyNear): key value; written by the framing check's -fptune\n");
        if (readyTune != null) { var keys = new System.Collections.Generic.List<string>(readyTune.Keys); keys.Sort(System.StringComparer.Ordinal); foreach (var k in keys) sb.Append(k).Append(' ').Append(readyTune[k].ToString("F4", System.Globalization.CultureInfo.InvariantCulture)).Append('\n'); }
        return sb.ToString();
    }
    public string MagDropNow => Shown >= 0 && Shown < Slots ? MagDropDebug(Shown) : "-";
    float ReadyNear(int w)
    {
        if (readyTune == null)
        {
            readyTune = new System.Collections.Generic.Dictionary<string, float>();
            string text = null; var a = System.Environment.GetCommandLineArgs();
            for (int k = 0; k < a.Length - 1; k++) if (a[k] == "-readytune" && System.IO.File.Exists(a[k + 1])) text = System.IO.File.ReadAllText(a[k + 1]);
            if (text == null) { var ta = Resources.Load<TextAsset>("Weapons/ready_tune"); if (ta) text = ta.text; }
            if (text != null)
                foreach (var line in text.Split('\n'))
                {
                    var p = line.Trim().Split(' '); if (p.Length < 2 || p[0].StartsWith("#")) continue;
                    if (float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) readyTune[p[0]] = Mathf.Clamp(v, 0.1f, 2.5f);
                }
        }
        if (w == Sniper || w == Launcher || w == Knife) return 1f;
        return readyTune.TryGetValue(ReadyTuneKey(w), out float s) ? s : HG(310, CodMagHide ? 1f : 0f) > 0.5f ? HG(320, CodNear) : 1f;
    }
    // the ready's solver (see CoverReady): the cover end's height on the screen, found once for each gun, optic, shoulder and view
    (Vector3, Vector3) CodSolve(int w, float tv, float th, Vector3 ce)
    {
        float side = shoulderT >= 0 ? 1 : -1;
        int key = (OpticKey(w) * 4 + (side > 0 ? 1 : 2) + GunFactory.Rifle * 1000 + mgKind * 100000) * 7 + Mathf.RoundToInt(tv * 1000);
        float z = HG(331, CodZ) * ReadyNear(w), cxT = (HG(315, CodCoverX) - 0.5f) * 2f * th;
        var rot = new Vector3(codPx[w] > 0f ? codPx[w] : HG(330, CodPitch), -HG(26, CodYaw), HG(23, CodRoll));
        float zz = codZe[w] > 0f ? codZe[w] : z;
        Vector3 At(float vy) => new Vector3(cxT * zz, (vy - 0.5f) * 2f * tv * zz, zz);
        if (magFor[w] != model[w] || magKey[w] != key || codZ[w] != z)
        {
            codZe[w] = 0f; rot.x = HG(330, CodPitch);
            silFor[w] = null; Silhouette(w);
            // (a new pose: the support palm finds its seat on the handguard again)
            for (int k = 0; k < palmTries.GetLength(0); k++) { palmTries[k, 0] = palmTries[k, 1] = 0; palmTriesAds[k, 0] = palmTriesAds[k, 1] = 0; palmSeat[k, 0] = palmSeat[k, 1] = palmSeatAds[k, 0] = palmSeatAds[k, 1] = Vector3.zero; }
            float topMax = HG(332, CodTopMax), lo = HG(333, CodCoverYMin), hi = HG(334, CodCoverYMax);
            bool TopOk(float vy) => Look(w, At(vy), rot, ce, tv, th, side).top <= topMax;
            bool Ok(float vy) { var f = Look(w, At(vy), rot, ce, tv, th, side); return f.top <= topMax && (HG(339, 1f) > 0.5f ? lookMagBot <= -0.02f : lookMagTop <= 0f); }      // (owner, 14 Dec 2026: the AK-47's height for all - its magazine's bottom under the edge, as the AK-47's is; -hg 339=0 the whole magazine under it)
            // (the top line is the hard one: where even the lowest cover end leaves the sights over it - a tall front sight near the
            //  eye stands over the horizon - the gun goes further out along the same line of sight, 6 % at a time, until it is not)
            // (owner, 14 Dec 2026: the ready's pitch allowed up to 6 deg. First the muzzle goes down - the least of it that brings the top
            //  under the line with the cover end at its lowest, about the cover end; past CodPitchMax the gun goes further out. Measured
            //  the same day: at 6 deg M4A1 13.4 -> 12.0 %, HK416 13.7 -> 12.5 %, MG5 15.5 -> 14.4 % - the muzzle half goes under the edge
            //  faster than the closer gun grows - so CodPitchMax stays at 2, the pitch the gun had; -hg 338=6 brings it back)
            zz = z;
            if (!TopOk(lo))
            {
                float pA = rot.x, pB = HG(338, CodPitchMax); rot.x = pB;
                if (TopOk(lo)) { for (int b = 0; b < 12; b++) { rot.x = (pA + pB) * 0.5f; if (TopOk(lo)) pB = rot.x; else pA = rot.x; } rot.x = pB; }
            }
            for (int t = 0; t < 30 && !TopOk(lo); t++) zz *= 1.06f;
            float vy0 = hi; bool met = true;
            if (!Ok(hi))
            {
                if (Ok(lo)) { for (int b = 0; b < 12; b++) { float mid = (lo + hi) * 0.5f; if (Ok(mid)) lo = mid; else hi = mid; } vy0 = lo; }
                else
                {
                    // (the whole magazine cannot go under the edge with the cover end on the screen - the AK's, long and curved forward:
                    //  its bottom goes under the edge, the rest of it is cut by it; the cover end as high as the top line lets it)
                    //  (and its bottom under the edge: the M249's box, low under the receiver, would hang in the picture with the cover end higher)
                    met = false; float h2 = HG(334, CodCoverYMax), l2 = lo;
                    bool CutOk(float vy) { var f = Look(w, At(vy), rot, ce, tv, th, side); return f.top <= topMax && lookMagBot <= -0.02f; }      // (2 % under: the silhouette is sampled from the vertices, the drawn edge of the box lies a little lower than its lowest sample
                    if (CutOk(h2)) vy0 = h2; else { for (int b = 0; b < 12; b++) { float mid = (l2 + h2) * 0.5f; if (CutOk(mid)) l2 = mid; else h2 = mid; } vy0 = l2; }
                }
            }
            var f0 = Look(w, At(vy0), rot, ce, tv, th, side);
            // the point-shooting lift: turned up about the butt in the shoulder, and canted in, until the top of the gun stands at
            // CodPointTop - under the chin, the eyes over the rail (owner's first picture, right)
            var Cb = At(vy0) + Quaternion.Euler(rot) * (butt[w] - ce); float pLo = 0f, pHi = 20f;
            for (int b = 0; b < 14; b++)
            {
                float mid = (pLo + pHi) * 0.5f; var r2 = rot + new Vector3(-mid, 0f, HG(335, CodPointCant));
                var C2 = Cb - Quaternion.Euler(r2) * (butt[w] - ce);
                if (Look(w, C2, r2, ce, tv, th, side).top < HG(336, CodPointTop)) pLo = mid; else pHi = mid;
            }
            magFor[w] = model[w]; magKey[w] = key; codZ[w] = z; codZe[w] = zz; codPx[w] = rot.x; codVy[w] = vy0; codMet[w] = met; codPoint[w] = pLo;
            codDbg[w] = $"cover end at {vy0:F3} of the height ({(met ? "magazine wholly under the edge" : "magazine cut by the edge")}), top {f0.top:F3}, magazine top {lookMagTop:F3}, depth {zz:F3} m (asked {z:F3}), pitch {rot.x:F2} deg; point-shooting lift {pLo:F1} deg";
        }
        return (At(codVy[w]), rot);
    }
    public static bool ProbePoint; float pointT;
    readonly float[] codZ = new float[Slots], codZe = new float[Slots], codPx = new float[Slots], codVy = new float[Slots], codPoint = new float[Slots]; readonly bool[] codMet = new bool[Slots];
    public float PointLiftNow => Shown >= 0 && Shown < Slots ? codPoint[Shown] : 0f;
    // (owner, 14 Dec 2026, later: "every gun - rifles, machine guns - shown at the AK-47's size and height". The top line is
    //  gone (CodTopMax 9; -hg 332=0.515 brings it back): it put a gun whose sights or optic stand tall - the NATO rifles' irons,
    //  every optic - lower and further out than the AK-47 (its cover end at 0.07 of the height, not 0.335; 13-15 % of the
    //  picture, not 18.4). Now every gun's cover end stands where the AK-47's does, lower only where its magazine would hang
    //  in the picture, and its share of the picture is the AK-47's (ready_tune, the framing check's -fptune: 18.4 %); what
    //  stands over the receiver - the sights, the optic - stands over it as it does on the gun)
    // the ready's fixed angles and places (owner, 14 Dec 2026: yaw 5-8, pitch 2-6 (was 0-2), roll 0-3; the cover end 0.76-0.94 across and
    // 0.06-0.34 up; the top of the gun under 0.48; the point-shooting top at 0.42-0.47, canted 6-9 deg)
    public static float CodYaw = 6.5f, CodPitch = 2.0f, CodPitchMax = 2.0f, CodRoll = 1.5f, CodCoverX = 0.85f, CodZ = 0.17f, CodTopMax = 9f, CodCoverYMin = 0.065f, CodCoverYMax = 0.335f, CodPointTop = 0.455f, CodPointCant = 7.5f;
    public static bool CodMagHide = true; readonly Transform[] magFor = new Transform[Slots]; readonly int[] magKey = new int[Slots]; readonly string[] codDbg = new string[Slots]; readonly float[] codFy = new float[Slots], codDrop = new float[Slots], codMagTop = new float[Slots], codTurn = new float[Slots];
    // the end of the receiver cover at the ready, in half-screens from the middle (right, up), and the machine guns' offset from it
    public static Vector2 CodCoverAt = new Vector2(0.80f, -0.25f); public static float CodNear = 1f, CodNearMin = 0.45f; public static float CodMgCoverDX = 0f, CodMgCoverDY = 0f, CodMuzzleTop = 0f, CodMuzzleLow = -1.3f, CodCoverDropMax = 0.70f, CodTurnMax = 10f;
    public string MagDropDebug(int w) => w >= 0 && w < Slots ? $"{codDbg[w]}" : "-";
    public static float FitTopIron = 0.585f, FitTopOptic = 0.630f, FitOpticX = 0.585f, FitCross = 0.095f, FitStep = 0.015f;
    readonly Vector3[][] silP = new Vector3[Slots][]; readonly bool[][] silOpt = new bool[Slots][], silMag = new bool[Slots][]; float lookMagTop, lookMagBot; readonly Transform[] silFor = new Transform[Slots]; readonly int[] silKey = new int[Slots];
    readonly Transform[] fitFor = new Transform[Slots]; readonly int[] fitKey = new int[Slots]; readonly Vector2[] fitAdj = new Vector2[Slots]; readonly float[] fitTurn = new float[Slots];
    readonly string[] fitDbg = new string[Slots]; static readonly System.Diagnostics.Stopwatch fitWatch = new System.Diagnostics.Stopwatch(); public static float FitMs; public static int FitRuns;
    public string FitDebug => Shown >= 0 && Shown < Slots ? fitDbg[Shown] : "-";
    int OpticKey(int w) => w == AK ? rifleOptic + 10 * GunFactory.Rifle : w == PKM ? pkmOptic + 10 * mgKind : w == Sniper ? 1 : 0;
    bool HasOptic(int w) => w == Sniper || (w == AK && rifleOptic > 0) || (w == PKM && pkmOptic > 0);
    // the magazine, or the machine gun's ammo box (FPFramingCheck.IsMag reads the same names)
    static bool MagPart(Transform t, Transform m)
    {
        for (; t && t != m; t = t.parent)
        {
            string n = t.name.ToLowerInvariant();
            if (n == "mag" || n.EndsWith(" mag") || n.EndsWith("_mag") || n.StartsWith("mag ") || n.Contains("magazine") || n.Contains("ammo box")) return !n.Contains("pouch") && !n.Contains("vest");
        }
        return false;
    }
    static bool OpticPart(Transform t, Transform m)
    {
        for (; t && t != m; t = t.parent)
        {
            string n = t.name;
            if (n == "rifle optics" || n == "rifle mount" || n == "Optic1" || n == "Optic2" || n == "Optic3" || n.Contains("pso") || n.Contains("eyecup") || n.Contains("scope")) return true;
        }
        return false;
    }
    void Silhouette(int w)
    {
        var m = model[w]; int key = OpticKey(w);
        if (silFor[w] == m && silKey[w] == key && silP[w] != null) return;
        silFor[w] = m; silKey[w] = key;
        var pts = new System.Collections.Generic.List<Vector3>(8000); var opt = new System.Collections.Generic.List<bool>(8000); var mgs = new System.Collections.Generic.List<bool>(8000);
        foreach (var r in m.GetComponentsInChildren<Renderer>(false))
        {
            if (!r.enabled || !(r is MeshRenderer)) continue;
            if (muzzle[w] && r.transform.IsChildOf(muzzle[w])) continue;          // (the flash)
            bool o = OpticPart(r.transform, m), mp = MagPart(r.transform, m); int n0 = pts.Count;
            var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
            var tm = m.worldToLocalMatrix * r.transform.localToWorldMatrix;
            if (mesh && mesh.isReadable)
            {
                var vs = mesh.vertices; var ts = mesh.triangles;
                int vstep = Mathf.Max(1, vs.Length / 1200), tstep = Mathf.Max(1, ts.Length / 3 / 1200);
                for (int i = 0; i < vs.Length; i += vstep) { pts.Add(tm.MultiplyPoint3x4(vs[i])); opt.Add(o); }
                for (int i = 0; i + 2 < ts.Length; i += 3 * tstep)
                {
                    Vector3 a = vs[ts[i]], b = vs[ts[i + 1]], c = vs[ts[i + 2]];
                    pts.Add(tm.MultiplyPoint3x4((a + b + c) / 3f)); pts.Add(tm.MultiplyPoint3x4((a + b) * 0.5f)); pts.Add(tm.MultiplyPoint3x4((b + c) * 0.5f)); pts.Add(tm.MultiplyPoint3x4((a + c) * 0.5f));
                    opt.Add(o); opt.Add(o); opt.Add(o); opt.Add(o);
                }
            }
            else if (mesh)
            {
                var b = mesh.bounds; for (int k = 0; k < 8; k++) { pts.Add(tm.MultiplyPoint3x4(new Vector3((k & 1) != 0 ? b.max.x : b.min.x, (k & 2) != 0 ? b.max.y : b.min.y, (k & 4) != 0 ? b.max.z : b.min.z))); opt.Add(o); }
            }
            for (int k = n0; k < pts.Count; k++) mgs.Add(mp);
        }
        // (at most 9000 points: the M249 gave 100 000, and the fit looks at them all up to 40 times - a hitch on taking it up)
        int stride = Mathf.Max(1, Mathf.CeilToInt(pts.Count / 9000f)), nKeep = (pts.Count + stride - 1) / stride;
        // (the AK arsenal's rifles are one dense mesh, 35 000 triangles: one vertex in thirty was looked at, and the tip of
        //  the muzzle brake - the part nearest the crosshair's box - fell between them, 1-11 px of it in the box in the
        //  picture. Every vertex of the front 14 cm and of the sights' towers is looked at, after the thinning)
        var tipPts = new System.Collections.Generic.List<Vector3>();
        if (w == AK && GunFactory.ArsenalRifle(GunFactory.Rifle) && muzzle[w])
        {
            float zTip = m.InverseTransformPoint(muzzle[w].position).z - 0.14f;
            foreach (var mf in m.GetComponentsInChildren<MeshFilter>(false))
            {
                var mesh = mf.sharedMesh; var r = mf.GetComponent<MeshRenderer>();
                if (!mesh || !mesh.isReadable || !r || !r.enabled || mesh.vertexCount < 4000) continue;
                var tm = m.worldToLocalMatrix * mf.transform.localToWorldMatrix; var vs = mesh.vertices;
                for (int i = 0; i < vs.Length; i++) { var p = tm.MultiplyPoint3x4(vs[i]); if (p.z > zTip) tipPts.Add(p); }
            }
        }
        silP[w] = new Vector3[nKeep + tipPts.Count]; silOpt[w] = new bool[nKeep + tipPts.Count]; silMag[w] = new bool[nKeep + tipPts.Count];
        for (int i = 0, j = 0; i < pts.Count; i += stride, j++) { silP[w][j] = pts[i]; silOpt[w][j] = opt[i]; silMag[w][j] = mgs[i]; }
        for (int i = 0; i < tipPts.Count; i++) silP[w][nKeep + i] = tipPts[i];
    }
    /// <summary>The pose's own check on the screen (viewport, right shoulder; the left's outline mirrored, since the gun is
    /// placed as a mirror but is not itself one - the AK's side mount is on its left): the top of the gun, the optic's edge
    /// nearest the middle and its top, and whether any of it is in the crosshair's box.</summary>
    (float top, float optX, float optTop, bool cross) Look(int w, Vector3 C, Vector3 rot, Vector3 ce, float tv, float th, float side)
    {
        var q = Quaternion.Euler(rot); float top = 0, optX = 2, optTop = 0, fc = HG(144, FitCross); bool cross = false; var P = silP[w]; var O = silOpt[w]; var Mg = silMag[w]; lookMagTop = -1f; lookMagBot = 2f;
        for (int i = 0; i < P.Length; i++)
        {
            var g = P[i]; g.x *= side;
            var c = C + q * (g - ce); if (c.z < 0.02f) continue;
            float vx = 0.5f + 0.5f * c.x / (c.z * th), vy = 0.5f + 0.5f * c.y / (c.z * tv);
            if (Mg != null && Mg[i] && vx >= 0 && vx <= 1) { if (vy > lookMagTop) lookMagTop = vy; if (vy < lookMagBot) lookMagBot = vy; }
            if (vx < 0 || vx > 1 || vy < 0) continue;
            if (vy > top) top = vy;
            if (Mathf.Abs(vx - 0.5f) < fc && Mathf.Abs(vy - 0.5f) < fc) cross = true;
            if (O[i]) { if (vx < optX) optX = vx; if (vy > optTop) optTop = vy; }
        }
        return (top, optX, optTop, cross);
    }
    Vector3 FitTable(int w, Vector3 pos, Vector3 rot, float tv, float th)
    {
        float side = shoulderT >= 0 ? 1 : -1;
        int key = (OpticKey(w) * 31 + (side > 0 ? 1 : 2)) * 1009 + Mathf.RoundToInt(tv * 1000) * 7 + Mathf.RoundToInt(th * 1000);
        if (fitFor[w] == model[w] && fitKey[w] == key) return new Vector3(fitAdj[w].y * 0.8f, -fitAdj[w].y, -HG(148, 0.03f));
        fitFor[w] = model[w]; fitKey[w] = key; fitWatch.Restart(); FitRuns++; Silhouette(w);
        float topMax = HG(141, FitTopIron), d = 0; int it = 0; (float top, float optX, float optTop, bool cross) f = default;
        for (; it < 40; it++)
        {
            f = Look(w, pos + new Vector3(d * 0.8f, -d, -HG(148, 0.03f)), rot, Vector3.zero, tv, th, side);
            if (!(f.top > topMax || f.cross)) break;
            d += 0.003f;
        }
        fitWatch.Stop(); FitMs = (float)fitWatch.Elapsed.TotalMilliseconds;
        fitDbg[w] = $"fit (table pose): {FitMs:F1} ms, {silP[w].Length} points, {it} steps, lowered {d * 100:F1} cm, out {d * 80:F1} cm, nearer {HG(148, 0.03f) * 100:F0} cm; top {f.top:F3} crosshair {(f.cross ? "TOUCHED" : "clear")}";
        fitAdj[w] = new Vector2(0, d); return new Vector3(d * 0.8f, -d, -HG(148, 0.03f));
    }
    Vector2 FitFor(int w, float cx, float cy, float fx, float fy, float yaw, float roll, Vector3 ce, Vector3 dm, float tv, float th)
    {
        float side = shoulderT >= 0 ? 1 : -1;
        int key = (OpticKey(w) * 31 + (side > 0 ? 1 : 2)) * 1009 + Mathf.RoundToInt(tv * 1000) * 7 + Mathf.RoundToInt(th * 1000) + Mathf.RoundToInt(yaw * 10) * 13 + Mathf.RoundToInt(roll * 10) * 17;
        if (fitFor[w] == model[w] && fitKey[w] == key) return fitAdj[w];
        fitFor[w] = model[w]; fitKey[w] = key; fitWatch.Restart(); FitRuns++;
        // (a new pose - another optic, the other shoulder: the support palm finds its seat on the handguard again. Its 90 frames
        //  of learning were spent on the first pose of each hold, and with an optic on the palm stood 7-13 mm off the wood)
        for (int k = 0; k < palmTries.GetLength(0); k++) { palmTries[k, 0] = palmTries[k, 1] = 0; palmTriesAds[k, 0] = palmTriesAds[k, 1] = 0; palmSeat[k, 0] = palmSeat[k, 1] = palmSeatAds[k, 0] = palmSeatAds[k, 1] = Vector3.zero; }      // (and from nothing: a seat learned on another gun's pose ran on to 55 mm off on the M249's)
        Silhouette(w);
        bool hasOpt = HasOptic(w); float topMax = hasOpt ? HG(142, FitTopOptic) : HG(141, FitTopIron), optXMin = HG(143, FitOpticX), step = HG(145, FitStep);
        Vector2 adj = Vector2.zero; int it = 0; (float top, float optX, float optTop, bool cross) f = default;
        for (; it < 40; it++)
        {
            var (C, rot) = SolveCover(w, cx + adj.x * th, cy - adj.y * tv, fx + adj.x * th, fy - adj.y * tv, yaw, roll, ce, dm);
            f = Look(w, C, rot, ce, tv, th, side);
            bool overTop = f.top > topMax, hitCross = f.cross, right = hasOpt && f.optX < optXMin;
            if (!overTop && !hitCross && !right) break;
            if (overTop) adj.y += step;
            if (hitCross) { adj.x += step * 1.1f; adj.y += step * 0.25f; }
            if (right) adj.x += step;
        }
        // (13 Dec 2026: the long machine guns - PKM, PKP, M240B and the MG5 under its 4x - ran out the 40 steps with the barrel
        //  still across the middle box (150-600 px of it): their butt is held at the shoulder (ReadyButtZMax), so moving the
        //  cover end out barely moves a muzzle a metre away. What clears it is the toe-in: the muzzle turned out, half a degree
        //  a step, as far as 15. Only a fit that failed comes here - every gun that cleared before is drawn as it was)
        float turnOut = 0f;
        if (f.cross)
            for (int k = 0; k < 30 && (f.cross || f.top > topMax || (hasOpt && f.optX < optXMin)); k++, it++)
            {
                if (f.cross) turnOut += HG(229, 0.5f);
                if (f.top > topMax) adj.y += step;
                if (hasOpt && f.optX < optXMin) adj.x += step;
                var (C, rot) = SolveCover(w, cx + adj.x * th, cy - adj.y * tv, fx + adj.x * th, fy - adj.y * tv, yaw - turnOut, roll, ce, dm);
                f = Look(w, C, rot, ce, tv, th, side);
            }
        fitTurn[w] = turnOut;
        fitWatch.Stop(); FitMs = (float)fitWatch.Elapsed.TotalMilliseconds;
        fitDbg[w] = $"fit: {FitMs:F1} ms, {silP[w].Length} points, {it} steps, lower {adj.y:F3} out {adj.x:F3} (half-screen); top {f.top:F3} optic x {(hasOpt ? f.optX : -1):F3} turned out {turnOut:F1} deg top {(hasOpt ? f.optTop : -1):F3} crosshair {(f.cross ? "TOUCHED" : "clear")}";
        return fitAdj[w] = adj;
    }
    (Vector3, Vector3) CodReady(int w)
    {
        if (!ReadyNew[w])
        {
            var at = ReadySight[w]; at.z += AdsDistance(w); var turn = ReadyTurn[w];
            if (w == Launcher) { at += new Vector3(HG(154, 0f), HG(155, 0f), HG(156, 0f)); turn += new Vector3(HG(157, 0f), HG(158, 0f), HG(159, 0f)); }
            var tp = at - Quaternion.Euler(turn) * sight[w];
            // (Round 4: the launcher's table pose too is checked on the screen - its warhead stood in the crosshair's box: the
            //  tube let down until the box is clear and its top under the line)
            float tv0 = Mathf.Tan((vmCam ? ViewFov : WeaponController.FirstPersonFov) * 0.5f * Mathf.Deg2Rad), th0 = tv0 * (cam ? cam.aspect : 16f / 9f);
            tp += FitTable(w, tp, turn, tv0, th0);
            readyRot = turn;
            return (tp, turn);
        }
        float tv = Mathf.Tan((vmCam ? ViewFov : WeaponController.FirstPersonFov) * 0.5f * Mathf.Deg2Rad), th = tv * (cam ? cam.aspect : 16f / 9f);      // (the gun camera's own view: the places on the screen are places in ITS picture)
        float rx = HG(20, w == PKM && mgKind == 1 ? 0.65f : ReadyRearXs[w]) * th, ry = HG(21, ReadyRearY) * tv, fx = HG(22, ReadyFrontX) * th, bz = HG(19, ReadyButtZs[w]);
        Vector3 mz = muzzle[w] && model[w] ? model[w].InverseTransformPoint(muzzle[w].position) : sight[w] + Vector3.forward * 0.4f;
        if (HG(31, ReadyOnCover ? 1f : 0f) > 0.5f) return CoverReady(w, tv, th, mz);
        float L = Mathf.Max(0.15f, mz.z - sight[w].z);
        Vector3 bv = butt[w] - sight[w];
        float yawFix = HG(26, ReadyYaw), fyT = HG(27, ReadyMuzzleY) * tv;
        float zr = 0.35f; Vector3 rot = Vector3.zero, R = Vector3.zero;
        for (int it = 0; it < 6; it++)
        {
            R = new Vector3(rx * zr, ry * zr, zr);
            float lo = 0f, hi = 60f;
            if (yawFix > 0f) lo = hi = yawFix;
            else
            {
                // the turn that brings the front end to its place across the screen (more turn, further left)
                for (int k = 0; k < 24; k++)
                {
                    float m = (lo + hi) * 0.5f, a = m * Mathf.Deg2Rad;
                    if ((R.x - L * Mathf.Sin(a)) / (R.z + L * Mathf.Cos(a)) > fx) lo = m; else hi = m;
                }
            }
            float a2 = (lo + hi) * 0.5f * Mathf.Deg2Rad, pitch;
            if (yawFix > 0f)
            {
                // the muzzle at the height of the eye: its end where it is on the screen (pitch + = muzzle down)
                float plo = -25f, phi = 25f;
                for (int k = 0; k < 24; k++)
                {
                    float m = (plo + phi) * 0.5f, p = m * Mathf.Deg2Rad;
                    if ((R.y - L * Mathf.Sin(p)) / (R.z + L * Mathf.Cos(p) * Mathf.Cos(a2)) > fyT) plo = m; else phi = m;
                }
                pitch = (plo + phi) * 0.5f;
            }
            else
            {
                // level: the front end as high on the screen as the rear sight - the muzzle a little up, by the depth it gains
                float fz = R.z + L * Mathf.Cos(a2);
                pitch = -Mathf.Atan2(R.y * (fz / R.z - 1f), L) * Mathf.Rad2Deg;
            }
            rot = new Vector3(pitch, -(lo + hi) * 0.5f, HG(23, ReadyRoll));
            zr = Mathf.Clamp(bz - (Quaternion.Euler(rot) * bv).z, 0.2f, 0.7f);      // the butt plate just behind the eye
        }
        R = new Vector3(rx * zr, ry * zr, zr); readyRot = rot;
        return (R - Quaternion.Euler(rot) * sight[w], rot);
    }
    // the top line of a gun from its rear sight back to the butt (gun space): the highest point every 2 cm, for the probe
    public string ProfileDebug(int w)
    {
        var m = model[w]; if (!m) return "-";
        var top = new float[60]; for (int k = 0; k < top.Length; k++) top[k] = float.NegativeInfinity; int unread = 0;
        foreach (var mf in m.GetComponentsInChildren<MeshFilter>(false))
        {
            var mesh = mf.sharedMesh; if (!mesh) continue; var r = mf.GetComponent<Renderer>(); if (!r || !r.enabled) continue;
            if (!mesh.isReadable) { unread++; continue; }
            foreach (var v in mesh.vertices)
            {
                var p = m.InverseTransformPoint(mf.transform.TransformPoint(v)); if (Mathf.Abs(p.x) > 0.06f) continue; int k = Mathf.FloorToInt((sight[w].z + 0.06f - p.z) / 0.01f);
                if (k >= 0 && k < top.Length && p.y > top[k]) top[k] = p.y;
            }
        }
        var sb = new System.Text.StringBuilder($"sight {sight[w]:F3} butt {butt[w]:F3} unreadable {unread}; top behind the sight (dz cm: y-sight.y mm):");
        for (int k = 0; k < top.Length; k++) if (!float.IsNegativeInfinity(top[k])) sb.Append($" {k - 6}:{(top[k] - sight[w].y) * 1000:F0}");
        return sb.ToString();
    }
    // ---------- the open sights: where the front post's tip is, and whether the eye sees it (the probe's check) ----------
    // The tip of the front post in gun space: the node "FrontSight" where the gun was built with one, otherwise the
    // highest point on the gun's centre line (2.5 mm each side) ahead of the rear sight - on these rifles the post stands
    // between two ears, open above. Found once for each model.
    readonly Vector3[] frontTip = new Vector3[Slots]; readonly Transform[] frontFor = new Transform[Slots];
    readonly Vector3[] ironRear = new Vector3[Slots]; readonly Transform[] ironFor = new Transform[Slots];
    Vector3 IronRear(int w)
    {
        var m = model[w]; if (!m) return sight[w];
        if (ironFor[w] != m) { ironFor[w] = m; var sn = GunFactory.Find(m, w == PKM ? "Sight0" : "Sight"); ironRear[w] = sn ? m.InverseTransformPoint(sn.position) : sight[w]; }
        return ironRear[w];
    }
    // THE LINE OF THE OPEN SIGHTS (owner, 9 Dec 2026: on the sights the front post could not be seen - on the AK-47 the eye
    // line ran through the rear leaf 1 mm under its notch, on the M249 under the rail). The gun used to be put with its
    // "Sight" point on the eye's axis and its barrel along it, whatever stood between that point and the front post. Now
    // the line is found on each gun, once, off its own shape: from the tip of the front post back to the rear sight -
    // level with the shoulders of an open notch (the tip of the post flush with them, in the middle of the notch: the
    // sight picture as it is taught), through the middle of an aperture - and on the sights that line is laid on the
    // eye's axis, the rifle tilted the fraction of a degree it takes.
    readonly Vector3[] lineRear = new Vector3[Slots], lineSight = new Vector3[Slots]; readonly float[] linePitch = new float[Slots], lineDist = new float[Slots]; readonly Transform[] lineFor = new Transform[Slots];
    readonly string[] lineDebug = new string[Slots];
    void SightLine(int w, out Vector3 rear, out float pitch)
    {
        var m = model[w]; rear = sight[w]; pitch = 0;
        if (w == Knife || w == Sniper || !m) return;
        float D = AdsDistance(w);
        if (lineFor[w] == m && lineSight[w] == sight[w] && lineDist[w] == D) { rear = lineRear[w]; pitch = linePitch[w]; return; }
        lineFor[w] = m; lineSight[w] = sight[w]; lineDist[w] = D; lineRear[w] = sight[w]; linePitch[w] = 0;
        bool irons = sight[w] == IronRear(w);
        SightDab(w, irons && w != Launcher && !(w == AK && GunFactory.G36));
        if (!irons) return;                                                                  // an optic on it: the eye is on the optic's own point
        Vector3 rs = sight[w], tip = FrontTip(w);
        // the triangles of the gun about the line
        var tris = new System.Collections.Generic.List<Vector3>(); float ylo = Mathf.Min(rs.y, tip.y) - 0.012f, yhi = Mathf.Max(rs.y, tip.y) + 0.016f, zlo = rs.z - D - 0.01f, zhi = tip.z + 0.02f;
        foreach (var mf in m.GetComponentsInChildren<MeshFilter>(false))
        {
            var mesh = mf.sharedMesh; var r = mf.GetComponent<Renderer>(); if (!mesh || !r || !r.enabled || !mesh.isReadable) continue;
            var tm = m.worldToLocalMatrix * mf.transform.localToWorldMatrix; var vs = mesh.vertices; var ts = mesh.triangles;
            for (int i = 0; i < vs.Length; i++) vs[i] = tm.MultiplyPoint3x4(vs[i]);
            for (int i = 0; i < ts.Length; i += 3)
            {
                Vector3 a = vs[ts[i]], b = vs[ts[i + 1]], c = vs[ts[i + 2]];
                if (Mathf.Min(Mathf.Abs(a.x), Mathf.Abs(b.x), Mathf.Abs(c.x)) > 0.012f && a.x * b.x > 0 && a.x * c.x > 0) continue;
                if (Mathf.Max(a.y, b.y, c.y) < ylo || Mathf.Min(a.y, b.y, c.y) > yhi || Mathf.Max(a.z, b.z, c.z) < zlo || Mathf.Min(a.z, b.z, c.z) > zhi) continue;
                tris.Add(a); tris.Add(b); tris.Add(c);
            }
        }
        const int n = 65, i0 = 32; const float step = 0.00025f;                              // the rear point from 8 mm under the "Sight" point to 8 mm over it
        var cl = new bool[n]; var sd = new bool[n];
        for (int i = 0; i < n; i++)
        {
            Vector3 P = rs + Vector3.up * ((i - i0) * step), dir = (tip - P).normalized, eye = P - dir * D; float len = (tip - eye).magnitude;
            cl[i] = RayTris(tris, eye, tip + Vector3.down * 0.0005f) * len > len - 0.012f && RayTris(tris, eye, eye + (tip + Vector3.up * 0.001f - eye) * 1.3f) >= 1f;
            sd[i] = true; for (int sx = -1; sx <= 1; sx += 2) { var a = eye + Vector3.right * (sx * 0.005f); if (RayTris(tris, a, a + dir * (D + 0.06f)) < 1f) sd[i] = false; }
        }
        int at = -1; for (int k = 0; k < n && at < 0; k++) { if (i0 - k >= 0 && cl[i0 - k]) at = i0 - k; else if (i0 + k < n && cl[i0 + k]) at = i0 + k; }
        int pick = i0, lo = -1, hi = -1, sh = -1;
        if (at >= 0)
        {
            lo = at; while (lo > 0 && cl[lo - 1]) lo--; hi = at; while (hi < n - 1 && cl[hi + 1]) hi++;
            for (int i = lo; i < n; i++) if (sd[i]) { sh = i; break; }
            bool closedAperture = w == PKM && (mgKind == 1 || mgKind == 2) || w == AK && GunFactory.RifleAperture; // M249 drum & HK MG5 diopter, the AK-12's ring: ALWAYS sight through the ring center!
            if (closedAperture) pick = cl[i0] ? i0 : (lo + hi) / 2;
            else if (sh > lo && sh - lo <= 24) pick = Mathf.Min(sh, hi);                            // an open notch (the line clear in it before it is clear beside it): up to its shoulders
            else pick = cl[i0] ? i0 : (lo + hi) / 2;                                                // an aperture, a ring or no rear sight before the eye: the point the gun was given, or the middle of the opening
        }
        float pk = HG(42, float.NaN); if (!float.IsNaN(pk)) pick = i0 + Mathf.RoundToInt(pk / 0.25f);
        Vector3 R = rs + Vector3.up * ((pick - i0) * step), ax = tip - R;
        lineRear[w] = rear = R; linePitch[w] = pitch = Mathf.Atan2(ax.y, ax.z) * Mathf.Rad2Deg;
        lineDebug[w] = $"line: {tris.Count / 3} triangles, clear {(lo - i0) * 0.25f:F2}..{(hi - i0) * 0.25f:F2} mm, shoulders {(sh < 0 ? "none" : $"{(sh - i0) * 0.25f:F2}")}, rear point {(pick - i0) * 0.25f:F2} mm up, tilt {pitch:F2} deg";
    }
    // a dab of dull white paint on the back of the front post's tip, as soldiers put on: black, the post was lost against
    // dark ground at dusk (owner, 9 Dec 2026). Off with an optic on.
    static Material dabMat; readonly Transform[] dab = new Transform[Slots];
    void SightDab(int w, bool on)
    {
        var m = model[w]; if (!m) return;
        if (dab[w] && dab[w].parent != m) dab[w] = null;
        if (!dab[w])
        {
            if (!on) return;
            var src = m.GetComponentInChildren<Renderer>(); if (!src || !src.sharedMaterial) return;
            Vector3 tip = FrontTip(w);
            if (!dabMat)
            {
                dabMat = new Material(src.sharedMaterial.shader) { name = "sight paint" };
                if (dabMat.HasProperty("_BaseColor")) dabMat.SetColor("_BaseColor", new Color(0.86f, 0.86f, 0.80f)); dabMat.color = new Color(0.86f, 0.86f, 0.80f);
                if (dabMat.HasProperty("_Smoothness")) dabMat.SetFloat("_Smoothness", 0.05f); if (dabMat.HasProperty("_Metallic")) dabMat.SetFloat("_Metallic", 0f);
                if (dabMat.HasProperty("_EmissionColor")) { dabMat.EnableKeyword("_EMISSION"); dabMat.SetColor("_EmissionColor", new Color(0.16f, 0.16f, 0.14f)); }
            }
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = "sight paint"; var col = go.GetComponent<Collider>(); if (col) Destroy(col);
            go.layer = GunLayer; go.GetComponent<Renderer>().sharedMaterial = dabMat; go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dab[w] = go.transform; dab[w].SetParent(m, false); dab[w].localPosition = tip + new Vector3(0, -0.0008f, -0.0016f); dab[w].localRotation = Quaternion.identity;
            dab[w].localScale = new Vector3(0.0014f, 0.0018f, 0.0005f);
        }
        if (dab[w].gameObject.activeSelf != on) dab[w].gameObject.SetActive(on);
    }
    static float RayTris(System.Collections.Generic.List<Vector3> t, Vector3 a, Vector3 b)
    {
        float tmin = 1f; Vector3 d = b - a;
        for (int i = 0; i < t.Count; i += 3)
        {
            Vector3 p0 = t[i], e1 = t[i + 1] - p0, e2 = t[i + 2] - p0, h = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, h);
            if (det > -1e-12f && det < 1e-12f) continue;
            float f = 1f / det; Vector3 s = a - p0; float u = f * Vector3.Dot(s, h); if (u < 0 || u > 1) continue;
            Vector3 q = Vector3.Cross(s, e1); float vv = f * Vector3.Dot(d, q); if (vv < 0 || u + vv > 1) continue;
            float x = f * Vector3.Dot(e2, q); if (x > 1e-4f && x < tmin) tmin = x;
        }
        return tmin;
    }
    Vector3 FrontTip(int w)
    {
        var m = model[w]; if (!m) return sight[w] + Vector3.forward * 0.4f;
        if (frontFor[w] == m) return frontTip[w];
        frontFor[w] = m;
        var fn = GunFactory.Find(m, "FrontSight"); if (fn) return frontTip[w] = m.InverseTransformPoint(fn.position);
        Vector3 rs = IronRear(w), best = rs + Vector3.forward * 0.4f; float by = float.NegativeInfinity;
        float zmax = muzzle[w] ? m.InverseTransformPoint(muzzle[w].position).z : rs.z + 1f;
        foreach (var mf in m.GetComponentsInChildren<MeshFilter>(false))
        {
            var mesh = mf.sharedMesh; var r = mf.GetComponent<Renderer>(); if (!mesh || !r || !r.enabled || !mesh.isReadable) continue;
            var tm = m.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            foreach (var v in mesh.vertices)
            {
                var p = tm.MultiplyPoint3x4(v); if (Mathf.Abs(p.x) > 0.0025f || p.z < rs.z + 0.2f || p.z > zmax) continue;
                if (p.y > by) { by = p.y; best = p; }
            }
        }
        best.x = 0; return frontTip[w] = best;
    }
    // the first thing of the gun on the line from a to b (gun space); returns how far along it (1 = nothing in the way)
    float GunRay(int w, Vector3 a, Vector3 b)
    {
        var m = model[w]; float tmin = 1f; Vector3 d = b - a;
        foreach (var mf in m.GetComponentsInChildren<MeshFilter>(false))
        {
            var mesh = mf.sharedMesh; var r = mf.GetComponent<Renderer>(); if (!mesh || !r || !r.enabled || !mesh.isReadable) continue;
            var tm = m.worldToLocalMatrix * mf.transform.localToWorldMatrix; var vs = mesh.vertices; var ts = mesh.triangles;
            for (int i = 0; i < vs.Length; i++) vs[i] = tm.MultiplyPoint3x4(vs[i]);
            for (int i = 0; i < ts.Length; i += 3)
            {
                Vector3 p0 = vs[ts[i]], e1 = vs[ts[i + 1]] - p0, e2 = vs[ts[i + 2]] - p0, h = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, h);
                if (det > -1e-12f && det < 1e-12f) continue;
                float f = 1f / det; Vector3 s = a - p0; float u = f * Vector3.Dot(s, h); if (u < 0 || u > 1) continue;
                Vector3 q = Vector3.Cross(s, e1); float vv = f * Vector3.Dot(d, q); if (vv < 0 || u + vv > 1) continue;
                float t = f * Vector3.Dot(e2, q); if (t > 1e-4f && t < tmin) tmin = t;
            }
        }
        return tmin;
    }
    /// <summary>The open sights of the gun in hand, on the sights: where the tip of the front post falls on the screen
    /// (0.5, 0.5 is the middle), whether the eye sees it (nothing of the gun on the line to a point 1 mm under the tip), and
    /// whether the line to the target just over the tip is clear. For the probe.</summary>
    public string SightCheck(int w, float fovDeg, float aspect, out bool ok)
    {
        ok = true; var m = model[w]; if (!m) return "-";
        if (sight[w] != IronRear(w) || w == Sniper) return "optic on: the eye is on the optic's own point";
        SightLine(w, out Vector3 rs, out float lp); Vector3 tip = FrontTip(w), axis = Quaternion.Euler(-lp, 0, 0) * Vector3.forward, eye = rs - axis * AdsDistance(w), d = tip - eye;
        var q = Quaternion.Euler(lp, 0, 0); Vector3 dl = q * d;
        float tv = Mathf.Tan(fovDeg * 0.5f * Mathf.Deg2Rad), sx = 0.5f + dl.x / dl.z / (2 * tv * aspect), sy = 0.5f + dl.y / dl.z / (2 * tv);
        float seen = GunRay(w, eye, tip + Vector3.down * 0.001f), over = GunRay(w, eye, eye + (tip + Vector3.up * 0.0015f - eye) * 1.5f);
        bool centred = Mathf.Abs(sx - 0.5f) <= 0.005f && Mathf.Abs(sy - 0.5f) <= 0.005f, vis = seen * d.z > d.z - 0.02f, clear = over >= 1f;
        // nothing of the gun cut open by the camera's near plane (the gun camera's 1 cm): a grid of lines from the eye to that plane
        float near = vmCam ? ViewNear : 0.02f; var nt = new System.Collections.Generic.List<Vector3>(); int cut = 0;
        foreach (var mf in m.GetComponentsInChildren<MeshFilter>(false))
        {
            var mesh = mf.sharedMesh; var r = mf.GetComponent<Renderer>(); if (!mesh || !r || !r.enabled || !mesh.isReadable) continue;
            var tm = m.worldToLocalMatrix * mf.transform.localToWorldMatrix; var vs = mesh.vertices; var ts = mesh.triangles;
            for (int i = 0; i < vs.Length; i++) vs[i] = tm.MultiplyPoint3x4(vs[i]);
            for (int i = 0; i < ts.Length; i += 3)
            {
                Vector3 a = vs[ts[i]], b = vs[ts[i + 1]], c = vs[ts[i + 2]]; Vector3 mn = Vector3.Min(a, Vector3.Min(b, c)) - eye, mx = Vector3.Max(a, Vector3.Max(b, c)) - eye;
                if (mn.x > 0.06f || mx.x < -0.06f || mn.y > 0.06f || mx.y < -0.06f || mn.z > 0.06f || mx.z < -0.06f) continue;
                nt.Add(a); nt.Add(b); nt.Add(c);
            }
        }
        Vector3 upv = Quaternion.Euler(-lp, 0, 0) * Vector3.up;
        for (int ix = -6; ix <= 6; ix++) for (int iy = -6; iy <= 6; iy++)
            if (RayTris(nt, eye, eye + axis * near + Vector3.right * (ix / 6f * near * tv * aspect) + upv * (iy / 6f * near * tv)) < 1f) cut++;
        ok = centred && vis && clear && cut == 0;
        var sb = new System.Text.StringBuilder($"rear {rs:F4} tip {tip:F4} eye {AdsDistance(w):F3} behind; {lineDebug[w]}; tip on screen ({sx:F4}, {sy:F4}) {(centred ? "centred" : "OFF CENTRE")}; post {(vis ? "seen" : $"HIDDEN at {seen * d.z:F3} m of {d.z:F3}")}; over the tip {(clear ? "clear" : $"BLOCKED at {over * 1.5f * d.z:F3} m")}; near plane {(cut == 0 ? "clear" : $"CUTS the gun on {cut} of 169 lines")}");
        // the rear sight as the eye has it: the top of the gun 1 mm at a time across, within 1.5 cm of the rear sight (mm over the eye line)
        sb.Append("; rear top mm:"); AppendTop(sb, w, rs, 12);
        sb.Append("; front top mm:"); AppendTop(sb, w, new Vector3(0, rs.y, tip.z), 14);
        return sb.ToString();
    }
    /// <summary>Any fingertip in the sight picture: the tips of all ten fingers as the gun camera sees them, and whether one
    /// stands in the middle of the screen above the line of the sights (within 12 % of the width of the centre and higher
    /// than 3 % under it). For the test: with the arms never hidden, this is what keeps the sight picture clean.</summary>
    /// <summary>Any part of either hand that the eye sees in the middle of the sight picture (x 0.32..0.68, y 0.22..0.68 of the
    /// gun camera's view): every joint and tip of every finger, the wrist and the knuckles. A part behind the gun - the ray from
    /// the eye to it stopped by the gun's own surface - is not seen and not counted. (Owner, 9 Dec 2026: the first check looked
    /// only above the rear sight and let a thumb stand beside it.)</summary>
    public string FingersOverSights(out bool clean)
    {
        clean = true; var vc = ViewCamera; if (!vc || fing[0] == null || fing[1] == null) return "-";
        int w = Shown; float worst = -1; string who = "none"; int seen = 0; bool ok = true;
        bool Hidden(Vector3 p)
        {
            if (w < 0 || w == Knife || !handCol[w] || handColCount[w] == 0 || !model[w]) return false;
            var gm = model[w]; var off = handCol[w].position;
            Vector3 a = gm.InverseTransformPoint(vc.transform.position) + off, b = gm.InverseTransformPoint(p) + off; var d = b - a; float len = d.magnitude;
            return len > 1e-4f && handPhys.Raycast(a, d / len, out var hit, len - 0.004f, ~0, QueryTriggerInteraction.Ignore);
        }
        void Look(int h, string n, Vector3 p)
        {
            var vp = vc.WorldToViewportPoint(p); if (vp.z <= 0) return;
            bool over = vp.x > 0.32f && vp.x < 0.68f && vp.y > 0.22f && vp.y < 0.68f; if (!over || Hidden(p)) return;
            seen++; ok = false; if (vp.y > worst) { worst = vp.y; who = $"{(h == 0 ? "right" : "left")} {n} at ({vp.x:F2}, {vp.y:F2})"; }
        }
        for (int h = 0; h < 2; h++)
        {
            if (arm[h][2] == null || arm[h][0].localScale.x < 0.01f) continue;
            Look(h, "wrist", arm[h][2].position);
            for (int i = 0; i < 5; i++)
            {
                var f = fing[h][i]; if (f == null || !f[0] || !f[1] || !f[2]) continue;
                Look(h, $"finger {i} root", f[0].position); Look(h, $"finger {i} joint", f[1].position); Look(h, $"finger {i} last joint", f[2].position);
                Look(h, $"finger {i} tip", f[2].position + (f[2].position - f[1].position).normalized * (Vector3.Distance(f[1].position, f[2].position) * 0.78f));
            }
        }
        clean = ok;
        return clean ? "hand parts seen in the sight picture: none" : $"hand parts seen in the sight picture: {seen}, highest {who}";
    }
    /// <summary>Where each part of both hands is in the gun camera's picture (viewport x,y and depth cm) - the parts in the
    /// picture only - so a lump at the bottom of a shot can be named.</summary>
    /// <summary>Where the firing hand's grip is, in the world (for a close look at it from the side).</summary>
    public Vector3 FiringGripWorld() { int w = Shown; if (w < 0 || !model[w]) return cam.transform.position + cam.transform.forward * 0.3f; return w == Sniper ? model[w].TransformPoint(new Vector3(0, -0.04f, -0.1185f)) : model[w].TransformPoint(gripR[w]); }
    public Vector3 SupportGripWorld() { int w = Shown; if (w < 0 || !model[w]) return cam.transform.position + cam.transform.forward * 0.4f; return model[w].TransformPoint(gripL[w]); }
    public string HandPointsDebug()
    {
        var vc = ViewCamera; if (!vc) return "-"; var sb = new System.Text.StringBuilder();
        for (int h = 0; h < 2; h++)
        {
            if (arm[h][0] == null || arm[h][2] == null) continue;
            sb.Append(h == 0 ? "right:" : " | left:");
            void P(string n, Vector3 p) { var vp = vc.WorldToViewportPoint(p); if (vp.z > 0 && vp.x > -0.05f && vp.x < 1.05f && vp.y > -0.05f && vp.y < 1.05f) sb.Append($" {n} ({vp.x:F2},{vp.y:F2}) {vp.z * 100:F0}cm"); }
            P("shoulder", arm[h][0].position); P("elbow", arm[h][1].position); P("wrist", arm[h][2].position);
            if (fing[h] != null) for (int i = 0; i < 5; i++)
            {
                var f = fing[h][i]; if (f == null || !f[0] || !f[2]) continue;
                P($"f{i}root", f[0].position); P($"f{i}tip", f[2].position + (f[2].position - f[1].position).normalized * (Vector3.Distance(f[1].position, f[2].position) * 0.78f));
            }
        }
        return sb.ToString();
    }
    void AppendTop(System.Text.StringBuilder sb, int w, Vector3 at, int half)
    {
        var m = model[w]; var top = new float[half * 2 + 1]; for (int k = 0; k < top.Length; k++) top[k] = float.NegativeInfinity;
        foreach (var mf in m.GetComponentsInChildren<MeshFilter>(false))
        {
            var mesh = mf.sharedMesh; var r = mf.GetComponent<Renderer>(); if (!mesh || !r || !r.enabled || !mesh.isReadable) continue;
            var tm = m.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            foreach (var v in mesh.vertices)
            {
                var p = tm.MultiplyPoint3x4(v); if (Mathf.Abs(p.z - at.z) > 0.015f) continue;
                int k = Mathf.RoundToInt(p.x / 0.001f) + half; if (k < 0 || k >= top.Length) continue;
                if (p.y > top[k]) top[k] = p.y;
            }
        }
        for (int k = 0; k < top.Length; k++) sb.Append(float.IsNegativeInfinity(top[k]) ? " ." : $" {(top[k] - at.y) * 1000:F0}");
    }
    // ---- FPFramingCheck (Round 4, Dec 2026): the facts the framing gate reads, read-only ----
    /// <summary>The gun in hand now (null for none).</summary>
    public Transform ShownModel => Shown >= 0 && Shown < Slots ? model[Shown] : null;
    /// <summary>The ready turn the solver last gave (pitch, yaw, roll in degrees).</summary>
    public Vector3 ReadyTurnNow => readyRot;
    /// <summary>How far in front of the eye the back of the receiver cover is (cm, the camera's own z).</summary>
    public float BackZcm { get { int w = Shown; if (w < 0 || w == Knife || !model[w]) return 0; return cam.transform.InverseTransformPoint(model[w].TransformPoint(CoverEnd(w))).z * 100f; } }
    /// <summary>Where the sight in use points on the gun camera's picture (0.5, 0.5 is the middle): the front post's tip on
    /// open sights, a point 40 cm ahead of the eye point along the bore on an optic (its dot or reticle).</summary>
    public Vector3 AimPointViewport()
    {
        int w = Shown; var m = w >= 0 ? model[w] : null; var vc = ViewCamera; if (!m || !vc || w == Knife) return new Vector3(-1, -1, 0);
        bool irons = w != Sniper && sight[w] == IronRear(w);
        Vector3 p = irons ? m.TransformPoint(FrontTip(w)) : m.TransformPoint(sight[w]) + m.forward * 0.4f;
        return vc.WorldToViewportPoint(p);
    }
    /// <summary>On an optic: the middle of its window at the front glass and at the back of it (optics_meta.json), in the view
    /// (0..1); x -1 with none on. The optic's zero: both on the screen's middle - the eye on the window's axis.</summary>
    public (Vector3 front, Vector3 rear) OpticWindowViewport()
    {
        var none = (new Vector3(-1, -1, 0), new Vector3(-1, -1, 0));
        var m = ShownModel; var vc = ViewCamera; if (!m || !vc) return none;
        foreach (var t in m.GetComponentsInChildren<Transform>(false))
        {
            if (!t.name.StartsWith("optic_")) continue;
            var mt = GunFactory.OpticInfo(t.name);
            return (vc.WorldToViewportPoint(t.TransformPoint(new Vector3(0, mt.opticCenterY, mt.lensFrontZ))), vc.WorldToViewportPoint(t.TransformPoint(new Vector3(0, mt.opticCenterY, mt.lensRearZ))));
        }
        return none;
    }
    /// <summary>On the irons: the rear sight's point the eye looks through - the line SightLine found off the sights' own shape
    /// (the middle of an aperture, the shoulders of a notch) - in the view (0..1); -1 off them. (Not the "Sight" node: on a
    /// notch that stands at its bottom, 1-21 px under the line.)</summary>
    public Vector3 RearPointViewport()
    {
        int w = Shown; var m = w >= 0 ? model[w] : null; var vc = ViewCamera; if (!m || !vc || w == Knife || w == Sniper || sight[w] != IronRear(w)) return new Vector3(-1, -1, 0);
        SightLine(w, out var rear, out _);
        return vc.WorldToViewportPoint(m.TransformPoint(rear));
    }
    /// <summary>The support hand's palm to the gun (mm; below 0 sunk into it).</summary>
    public int PalmTriesNow(bool ads) { int h = shoulderT >= 0 ? 1 : 0, k = holdKey[h]; return k < 0 ? 999 : ads ? palmTriesAds[k, h] : palmTries[k, h]; }
    public string PalmDebug() { int h = shoulderT >= 0 ? 1 : 0, k = holdKey[h]; return k < 0 ? $"palm: no hold key (fitArm {fitArm})" : $"palm: key {k} hand {h} fitArm {fitArm} tries {palmTries[k, h]}/{palmTriesAds[k, h]} seat {palmSeat[k, h] * 1000:F0}/{palmSeatAds[k, h] * 1000:F0} mm, wrist miss {wristMiss[h] * 1000:F0} mm, stretch {SupportStretch:F2}, fits so far {FitRuns}"; }
    public float SupportPalmMm() { int h = shoulderT >= 0 ? 1 : 0; palmGap = float.NaN; MeasurePalm(h); return palmGap * 1000f; }
    /// <summary>The muzzle as the gun camera draws it against where AsWorldSees puts it for the world camera (px apart).</summary>
    public float AsWorldSeesErrorPx() { int w = Shown; if (w < 0 || !muzzle[w] || !vmCam) return 0; var p = muzzle[w].position; var a = vmCam.WorldToScreenPoint(p); var b = cam.WorldToScreenPoint(AsWorldSees(p)); return new Vector2(a.x - b.x, a.y - b.y).magnitude; }
    public string FramingDebug()
    {
        if (!cam || model == null) return "-";
        int w = Shown; var m = model[w]; string at = "-";
        if (m) { var sp = ViewCamera.WorldToViewportPoint(m.position); at = $"gun at {sp.x * 100:F0}% across, {sp.y * 100:F0}% up"; }
        string Arm(int i) => arm[i] != null && arm[i][0] ? (arm[i][0].localScale.x < 0.01f ? "hidden" : "shown") : "none";
        return $"{at}; right arm {Arm(0)}, left arm {Arm(1)}, shoulder side {shoulderT:F2}; ready turn {readyRot:F1}";
    }
    public string InspectDebug() => $"hand {lhA}/{lhB} k {lhK:F2}, top round {(topRound ? (topRound.gameObject.activeInHierarchy ? "shown" : "hidden") : "none")}, pad left {padMiss[1]:F3} right {padMiss[0]:F3}, wrist off its mark left {wristMiss[1] * 1000:F0} mm, stretch {SupportStretch:F2}, knuckle off {knuckleMiss[1] * 1000:F0} mm, left hand cam-local {(arm[1][2] ? cam.transform.InverseTransformPoint(arm[1][2].position) : Vector3.zero):F3} elbow {(arm[1][1] ? cam.transform.InverseTransformPoint(arm[1][1].position) : Vector3.zero):F3}";
    float inspFade, inspStopU; int inspHand;
    static readonly float[] InspEv = { 0.19f, 0.58f, 0.705f, 0.74f };
    static readonly string[] InspNm = { "magout", "magin", "boltback", "boltfwd" };
    // (owner, Dec 2026, a second video: "do it as simple as this". No turning the rifle over: it is tipped up and rolled
    //  a little so the magazine well comes to the support hand, and stays so; the magazine comes out, is looked at low
    //  beside the rifle and goes back; then the charging handle is pulled, and up to the ready)
    static readonly Key[] InspectGun = { Zero0,
        // (the video: the rifle is brought right in to the face and fills the picture - everything happens big, in the middle)
        K(0.12f, -0.035f, 0.03f, -0.11f, -14, -18, -40, 1),         // in close, tipped up and rolled: the magazine well turned to the support hand
        K(0.34f, -0.038f, 0.034f, -0.115f, -12, -20, -42),          // never quite still: drifting while the magazine is looked at
        K(0.56f, -0.036f, 0.031f, -0.112f, -13, -18, -41),
        K(0.585f, -0.034f, 0.038f, -0.108f, -18, -18, -38, 1),      // the magazine slapped home: the rifle jumps
        K(0.66f, -0.03f, 0.02f, -0.09f, -8, -8, -22),               // the handle turned up to the hand
        K(0.80f, -0.032f, 0.018f, -0.094f, -7, -9, -20),
        K(0.93f, 0.004f, -0.004f, 0.003f, 1.5f, -0.5f, 1.5f, 1),    // up to the ready, a touch past
        Zero1 };
    public void Inspect()
    {
        if (Shown != AK || Busy || Playing(inspectAnim) || !mag[AK]) return;
        Play(inspectAnim, AK, InspectTime); inspFade = 0;
        var r = mag[AK].Find("Top round"); if (r) r.gameObject.SetActive(true);
        // the round in the chamber, seen through the port when the handle is drawn back: the magazine's top round, copied
        if (!chamberRound && r && eject[AK])
        {
            chamberRound = Instantiate(r.gameObject, model[AK]).transform; chamberRound.name = "Chamber round";
            chamberRound.rotation = r.rotation; var e = model[AK].InverseTransformPoint(eject[AK].position);
            chamberRound.localPosition = new Vector3(0.004f, e.y, e.z); chamberRound.gameObject.SetActive(false);
        }
    }
    public void StopInspect()
    {
        if (!Playing(inspectAnim)) return;
        inspStopU = U(inspectAnim); inspFade = 1; inspectAnim.start = -1;
        inspHand = lhK < 0.5f ? lhA : lhB;
    }
    // a magazine pose (as PoseMag) without moving it
    void MagPose(int w, float ang, Vector3 off, out Vector3 lp, out Quaternion lr)
    {
        lr = Quaternion.AngleAxis(ang * rockSign, Vector3.right); var P = magFront[w];
        lp = P + lr * (magHome[w] - P) + off;
    }
    void InspectPose(int w, float dt, ref Vector3 pos, ref Vector3 rot)
    {
        var m = mag[w];
        if (!Playing(inspectAnim))
        {
            // stopped part way: straight back to the ready, the magazine home, the hand back on the handguard
            inspFade = Mathf.MoveTowards(inspFade, 0, dt / 0.2f); float k = Mathf.SmoothStep(0, 1, inspFade);
            Eval(InspectGun, inspStopU, out var p0, out var r0); pos += p0 * k; rot += r0 * k;
            if (m) { m.localPosition = magHome[w]; m.localRotation = Quaternion.identity; }
            if (bolt[w]) bolt[w].localPosition = boltHome[w];
            if (handle[w]) handle[w].localEulerAngles = Vector3.zero;
            if (GunFactory.G36) G36Lever(w, 0);
            if (chamberRound) chamberRound.gameObject.SetActive(false);
            if (topRound) topRound.localPosition = topRoundHome;
            lhA = inspHand; lhB = 0; lhK = 1 - k; return;
        }
        float u = U(inspectAnim);
        Eval(InspectGun, u, out var p, out var r); pos += p; rot += r;
        // the magazine: rocked out, held up low beside the rifle (upright, its side to the eyes, the rounds on top showing),
        // a small turn in the hand, back in front lug first and rocked home. The hand never lets go of it.
        if (m)
        {
            MagPose(w, 0, Vector3.zero, out var homeP, out var homeR);
            MagPose(w, 30f, new Vector3(0, -0.045f, 0.02f), out var outP, out var outR);
            MagPose(w, 24f, new Vector3(0, -0.012f, 0), out var lugP, out var lugR);
            var ct = cam.transform; var par = m.parent;
            var look = Quaternion.LookRotation(ct.forward * 0.95f + ct.right * 0.25f * WorkSide, ct.up * 0.8f - ct.forward * 0.6f);   // (owner's picture) its narrow back edge to the eyes, upright, the top tipped back: the rounds stand up in sight       // its front to the rifle: the hand BEHIND it, palm to the face, the body and the rounds in sight
            float turn = 14f * Mathf.Sin(Sm(u, 0.31f, 0.45f) * Mathf.PI);
            var lookR = Quaternion.Inverse(par.rotation) * Quaternion.AngleAxis(turn, look * Vector3.up) * look;
            var lookP = par.InverseTransformPoint(ct.TransformPoint(new Vector3(-0.13f * WorkSide, -0.11f, 0.42f))) - lookR * (magCentre[w] - magHome[w]);
            Vector3 lp; Quaternion lr;
            if (u < 0.17f) { lp = homeP; lr = homeR; }
            else if (u < 0.21f) { float t = Sm(u, 0.17f, 0.21f); MagPose(w, 30f * t, new Vector3(0, -0.045f, 0.02f) * t * t, out lp, out lr); }
            else if (u < 0.29f) { float t = Sm(u, 0.21f, 0.29f); lp = Arc(outP, (outP + lookP) * 0.5f + par.InverseTransformVector(-ct.up * 0.03f), lookP, t); lr = Quaternion.Slerp(outR, lookR, t); }
            else if (u < 0.47f) { lp = lookP; lr = lookR; }
            else if (u < 0.55f) { float t = Sm(u, 0.47f, 0.55f); lp = Arc(lookP, (lookP + lugP) * 0.5f + par.InverseTransformVector(-ct.up * 0.03f), lugP, t); lr = Quaternion.Slerp(lookR, lugR, t); }
            else if (u < 0.58f) { float t = Sm(u, 0.55f, 0.58f); MagPose(w, 24f * (1 - t), new Vector3(0, -0.012f, 0) * (1 - t), out lp, out lr); }
            else { lp = homeP; lr = homeR; }
            m.localPosition = lp; m.localRotation = lr;
            if (!m.gameObject.activeSelf) m.gameObject.SetActive(true);
        }
        thumbPress = 0;
        // the charging handle: the hand goes up onto it, draws it right back and lets it go - the carrier flies home
        // on its own and the rifle jumps with it (the same pull as the reload's)
        float pull = Sm(u, 0.69f, 0.72f), home = Sm(u, 0.735f, 0.745f), back = pull * (1 - home);
        if (bolt[w]) bolt[w].localPosition = boltHome[w] + new Vector3(0, 0, -0.085f) * back;
        if (GunFactory.G36) G36Lever(w, Sm(u, 0.66f, 0.69f) * (1 - Sm(u, 0.745f, 0.765f)));
        pos += new Vector3(0, 0, -0.014f) * back; rot += new Vector3(-1.5f, 0, 0) * back;
        rackLag = home * (1 - Sm(u, 0.755f, 0.77f));
        if (u >= 0.735f && !rackJolt) { rackJolt = true; recPV += new Vector3(0, -0.02f, 0.14f); recRV += new Vector3(14f, 0, 0); }
        if (u < 0.5f) rackJolt = false;
        if (chamberRound) chamberRound.gameObject.SetActive(false);
        // the support hand (see Support): 0 handguard, 10 the magazine in the hand (fingers laid round it), 5 under the
        // rifle, 4 the charging handle
        if (u < 0.03f) { lhA = lhB = 0; lhK = 0; }
        else if (u < 0.12f) { lhA = 0; lhB = 10; lhK = Sm(u, 0.03f, 0.12f); }
        else if (u < 0.21f) { lhA = lhB = 10; lhK = 0; }
        else if (u < 0.29f) { lhA = 10; lhB = 12; lhK = Sm(u, 0.21f, 0.29f); }          // down the magazine's body: its top and the rounds in sight
        else if (u < 0.47f) { lhA = lhB = 12; lhK = 0; }
        else if (u < 0.55f) { lhA = 12; lhB = 10; lhK = Sm(u, 0.47f, 0.55f); }
        else if (u < 0.60f) { lhA = lhB = 10; lhK = 0; }
        else if (WorkSide < 0) { lhA = 10; lhB = 0; lhK = Sm(u, 0.60f, 0.70f); }        // left shoulder: no pull from the wrong side
        else if (u < 0.63f) { lhA = 10; lhB = 5; lhK = Sm(u, 0.60f, 0.63f); }
        else if (u < 0.68f) { lhA = 5; lhB = 4; lhK = Sm(u, 0.63f, 0.68f); }
        else if (u < 0.80f) { lhA = lhB = 4; lhK = 0; }
        else if (u < 0.83f) { lhA = 4; lhB = 5; lhK = Sm(u, 0.80f, 0.83f); }
        else { lhA = 5; lhB = 0; lhK = Sm(u, 0.83f, 0.90f); }
    }
    float thumbPress; Transform chamberRound, topRound; Vector3 topRoundHome;

    // Knife work. Two grips:
    //   forward (hammer) grip - blade out of the thumb side: horizontal cuts, a downward diagonal cut, a straight thrust
    //   reverse (ice-pick) grip - blade out of the little-finger side, edge out: the overhand stab downwards
    //   and a backhand rip. The knife is turned in the hand during the wind-up and turned back afterwards.
    // The weapon picks the attack from what is in front (see WeaponController.Knife).
    public const int CutAcross = 0, CutDown = 1, Thrust = 2, StabDown = 3, RipBack = 4;
    static readonly float[] KnifeLen = { 0.42f, 0.5f, 0.4f, 0.72f, 0.6f }, KnifeHitAt = { 0.4f, 0.46f, 0.46f, 0.52f, 0.5f };      // the thrust is a jab: in and out
    static bool ReverseGrip(int kind) => kind >= StabDown;
    public static bool Heavy(int kind) => kind >= Thrust;
    public static float KnifeTime(int kind) => KnifeLen[kind];
    public int LastKnife => knifeKind;
    int knifeKind; float reverseT;
    // side: +1 forehand (from the knife side: an "angle 1" cut, a forehand thrust), -1 backhand ("angle 2", backhand thrust).
    // size: 1 a full cut from a full chamber, about 0.6 a short one - quicker, less of an opening.
    float knifeSize = 1;
    public static float KnifeTime(int kind, float size) => KnifeLen[kind] * Mathf.Lerp(0.62f, 1f, Mathf.InverseLerp(0.5f, 1f, size));
    public void KnifeAttack(int kind, float side = 0, float size = 1)
    {
        knifeKind = Mathf.Clamp(kind, 0, 4); knifeSize = Mathf.Clamp(size, 0.5f, 1f);
        knifeAnim.side = side != 0 ? Mathf.Sign(side) : knifeKind == CutAcross ? -knifeAnim.side : 1;
        if (knifeAnim.side == 0) knifeAnim.side = 1;
        heavyKnife = Heavy(knifeKind);
        Play(knifeAnim, Knife, KnifeTime(knifeKind, knifeSize));
        onSound?.Invoke("swish");
    }
    bool heavyKnife;

    // A grenade in the knife hand instead of the knife (kind 0 frag, 1 stun, 2 smoke; -1 the knife again)
    Transform nadeShown; int nadeKind = -1;
    // THE GRENADE IN THE HAND, THROUGH HIS OWN EYES (owner, 11 Dec 2026, the grenade brief). GrenadeThrow keeps the time
    // (draw, pin, held, release, follow-through); here the throwing hand is put where that moment has it and closed round
    // the grenade - the M67 in the four fingers with the thumb down on the spoon, the M84 and M18 cans gripped like a can
    // with the top third and the fuze standing out of the fist above the index finger, the thumb on the spoon. The pull
    // ring is turned to the other hand; that hand's index finger goes into it, twists and pulls, and the ring stays on the
    // finger. Held overarm the other arm points at the target; underarm the hand is low by the hip. From the left shoulder
    // it is the mirror: the left hand throws.
    Transform nadeModel, nadeRing; bool nadeRingOff; Vector3 nadeRingAt; int nadeSide = 1; float nadeR, nadeLow, nadeTop;
    Vector3 supLocal = new Vector3(-0.12f, -0.42f, 0.22f); Quaternion supRotLocal = Quaternion.identity; float supInit;
    public static string NadeDebug = "";
    public int NadeSide => nadeKind >= 0 ? nadeSide : (leftShoulder ? -1 : 1);
    public Transform NadeModel => nadeModel; public Transform NadeRing => nadeRing; public bool NadeRingOnFinger => nadeRingOff;
    struct NK { public float u; public Vector3 p, r; public NK(float u, Vector3 p, Vector3 r) { this.u = u; this.p = p; this.r = r; } }
    static void NEval(NK[] k, float u, out Vector3 p, out Vector3 r)
    {
        p = k[0].p; r = k[0].r; if (u <= k[0].u) return;
        for (int i = 0; i < k.Length - 1; i++)
            if (u <= k[i + 1].u) { float t = Mathf.SmoothStep(0, 1, (u - k[i].u) / Mathf.Max(1e-4f, k[i + 1].u - k[i].u)); p = Vector3.Lerp(k[i].p, k[i + 1].p, t); r = Vector3.Lerp(k[i].r, k[i + 1].r, t); return; }
        p = k[k.Length - 1].p; r = k[k.Length - 1].r;
    }
    // the throwing hand (camera space, right-handed; mirrored from the left shoulder): where the grenade is at each moment
    static readonly Vector3 NReadyP = new(0.12f, -0.17f, 0.34f), NReadyR = new(-18f, -10f, -14f);
    static readonly NK[] NDraw = { new(0, new(0.17f, -0.44f, 0.2f), new(15f, -10f, -32f)), new(1, NReadyP, NReadyR) };
    static readonly NK[] NPin = { new(0, NReadyP, NReadyR), new(0.3f, new(0.075f, -0.16f, 0.33f), new(-8f, -30f, -8f)), new(0.75f, new(0.08f, -0.16f, 0.33f), new(-8f, -34f, -8f)), new(1, new(0.1f, -0.15f, 0.32f), new(-12f, -22f, -10f)) };
    static readonly Vector3 NOverP = new(0.25f, -0.01f, 0.13f), NOverR = new(-72f, -6f, 12f), NUnderP = new(0.17f, -0.205f, 0.31f), NUnderR = new(26f, -12f, -24f);          // (low by the hip, but its top and the fuze in the bottom of the picture)
    static readonly NK[] NRelOver = { new(0, NOverP, NOverR), new(0.45f, new(0.12f, -0.04f, 0.5f), new(8f, -10f, -8f)), new(1, new(0.0f, -0.24f, 0.46f), new(42f, -10f, -20f)) };
    static readonly NK[] NRelUnder = { new(0, NUnderP, NUnderR), new(0.45f, new(0.1f, -0.2f, 0.52f), new(-38f, -10f, -10f)), new(1, new(0.06f, -0.03f, 0.56f), new(-68f, -10f, -10f)) };
    float holdBlend; Vector3 lastNadeP, lastNadeR;
    void NadeHold(ref Vector3 pos, ref Vector3 rot, float dt)
    {
        var gt = GrenadeThrow.Me; if (!gt) return;
        Vector3 p = NReadyP, r = NReadyR; bool under = gt.under;
        switch (gt.phase)
        {
            case GrenadeThrow.Phase.Draw: NEval(NDraw, gt.U, out p, out r); holdBlend = 0; break;
            case GrenadeThrow.Phase.Pin: NEval(NPin, gt.U, out p, out r); holdBlend = 0; break;
            case GrenadeThrow.Phase.Hold:
                holdBlend = Mathf.MoveTowards(holdBlend, 1, dt / 0.2f); float hb = Mathf.SmoothStep(0, 1, holdBlend);
                NEval(NPin, 1, out var p0, out var r0);
                p = Vector3.Lerp(p0, under ? NUnderP : NOverP, hb); r = Vector3.Lerp(r0, under ? NUnderR : NOverR, hb);
                // (held a while: the arm breathes a little, cocked)
                p.y += Mathf.Sin(Time.time * 1.7f) * 0.004f * hb; break;
            case GrenadeThrow.Phase.Release:
                {
                    // from wherever the hold had got to (a click: straight from the pin) through the release point
                    var k = under ? NRelUnder : NRelOver; NEval(k, gt.U, out p, out r);
                    if (holdBlend < 0.99f) { NEval(NPin, 1, out var p1, out var r1); float w0 = (1 - holdBlend) * (1 - Mathf.SmoothStep(0, 1, gt.U / 0.45f)); p = Vector3.Lerp(p, p1, w0 * 0.6f); r = Vector3.Lerp(r, r1, w0 * 0.6f); }
                    break;
                }
            case GrenadeThrow.Phase.Follow: case GrenadeThrow.Phase.ReGrip:
                { var k = under ? NRelUnder : NRelOver; NEval(k, 1, out p, out r); float f = gt.U; p = Vector3.Lerp(p, new Vector3(0.05f, -0.46f, 0.34f), f * 0.7f); break; }
        }
        lastNadeP = p; lastNadeR = r;
        var hp = HipPos[Knife]; var hr = HipRot[Knife]; float s = nadeSide;
        pos += new Vector3(p.x * s - hp.x, p.y - hp.y, p.z - hp.z); rot += new Vector3(r.x - hr.x, r.y * s - hr.y, r.z * s - hr.z);
    }
    bool NadeArms(Transform ct, float dt)
    {
        var gt = GrenadeThrow.Me; if (!gt || !arms) return false;
        int th = nadeSide > 0 ? 0 : 1, sh = 1 - th; float s = nadeSide;
        arm[0][0].localScale = arm[1][0].localScale = Vector3.one;
        var hf = holder[Knife]; Vector3 hfF = hf.forward, hfU = hf.up, hfR = hf.right * s;
        // (fingers across to the other side, the index on top: the back of the hand to the eye, the fingers round the far side
        //  of the grenade and its fuze standing above the index finger - as a man sees his own hand holding one)
        Vector3 kf = -hfR * 0.9f + hfF * 0.25f, ka = hfU * 0.95f - hfF * 0.1f;
        // the throwing hand, closed round the grenade (a can: as a handle across the fist; the M67: the four fingers round
        // a ball, a little open). The thumb half way to the cap: down the side of the fuze, on the spoon.
        float sc = nadeShown ? nadeShown.localScale.x : 1f, R = nadeR * sc * (nadeKind == 0 ? 0.92f : 1f);
        bool release = gt.phase == GrenadeThrow.Phase.Release && gt.U >= GrenadeThrow.ReleaseAt || gt.phase == GrenadeThrow.Phase.Follow || gt.phase == GrenadeThrow.Phase.ReGrip;
        float open = release ? Mathf.Clamp01(0.5f + (gt.phase == GrenadeThrow.Phase.Release ? (gt.U - GrenadeThrow.ReleaseAt) * 2f : 0.6f)) : nadeKind == 0 ? 0.12f : 0f;
        Place(th, new Grip { wrist = hf.position - kf.normalized * 0.07f, rot = Basis(kf, ka), pole = -ct.up + ct.right * (0.7f * s) - ct.forward * 0.2f });
        if (midH[th] && idxH[th] && litH[th] && KnifeFist(th, Mathf.Max(0.012f, R - 0.006f), open, 0.55f, out var axisAt, out var toIndex, out var knuckles))
        {
            // the grenade's frame: the fuze along the fist out of the index side, the spoon to the palm, the ring to the other hand
            var toPalm = Vector3.ProjectOnPlane(midH[th].position - axisAt, toIndex); if (toPalm.sqrMagnitude < 1e-8f) toPalm = -knuckles;
            var q = Quaternion.LookRotation(toIndex, toPalm.normalized);
            var ringDir = q * Vector3.left; var toSup = arm[sh][0].position - axisAt;
            float mir = Vector3.Dot(ringDir, toSup) >= 0 ? 1f : -1f;
            // a can stands its top third out of the fist above the index finger; the ball sits in the middle of it
            float along = nadeKind == 0 ? 0.004f : 0.036f - (nadeTop - 0.006f - (nadeTop - 0.023f - nadeLow) / 3f) * sc;
            if (!release || gt.phase == GrenadeThrow.Phase.Release)
            {
                nadeModel.SetPositionAndRotation(axisAt + toIndex * along, q);
                nadeModel.localScale = new Vector3(mir, 1, 1);
            }
        }
        // the other hand: rest at the chest, into the ring, the twist and the pull, the arm out at the target, back in
        var lp = new Vector3(-0.12f * s, -0.42f, 0.22f); var fingersL = new Vector3(0.6f * s, 0.1f, 1f); float ci = 0.5f, cm = 0.6f, cr = 0.65f, cl = 0.7f, ct0 = 0.4f;
        Vector3 ringW = nadeRing ? nadeRing.position : hf.position;
        if (gt.phase == GrenadeThrow.Phase.Pin && nadeRing && !nadeRingOff)
        {
            float u = gt.U;
            var ringL = ct.InverseTransformPoint(ringW);
            var reach = ringL - Vector3.Normalize(new Vector3(0.75f * s, 0.15f, 0.5f)) * 0.085f;          // the wrist, the index finger's length back from the ring
            lp = Vector3.Lerp(new Vector3(-0.1f * s, -0.3f, 0.28f), reach, Mathf.SmoothStep(0, 1, u / 0.3f));
            fingersL = new Vector3(0.75f * s, 0.15f, 0.5f); ci = Mathf.Lerp(0.1f, 0.75f, Mathf.SmoothStep(0, 1, (u - 0.25f) / 0.12f)); cm = 0.8f; cr = 0.85f; cl = 0.9f; ct0 = 0.6f;
        }
        else if (gt.phase == GrenadeThrow.Phase.Pin || gt.phase == GrenadeThrow.Phase.Hold || gt.phase == GrenadeThrow.Phase.Release && gt.U < 0.3f)
        {
            // the pull carried on away from the grenade, the ring on the finger; then the arm out at the target (overarm),
            // or out a little to the side for balance (underarm)
            bool hold = gt.phase != GrenadeThrow.Phase.Pin; float hb = hold ? Mathf.SmoothStep(0, 1, Mathf.Min(1f, holdBlend)) : 0f;
            var pulled = new Vector3(-0.05f * s, -0.2f, 0.3f);
            var point = gt.under ? new Vector3(-0.24f * s, -0.26f, 0.36f) : new Vector3(-0.1f * s, -0.1f, 0.48f);
            lp = Vector3.Lerp(pulled, point, hb);
            fingersL = Vector3.Lerp(new Vector3(-0.4f * s, 0f, 1f), gt.under ? new Vector3(-0.3f * s, -0.3f, 1f) : new Vector3(0.05f * s, 0.05f, 1f), hb);
            ci = Mathf.Lerp(0.75f, gt.under ? 0.25f : 0.12f, hb); cm = Mathf.Lerp(0.8f, 0.85f, hb); cr = 0.88f; cl = 0.9f; ct0 = 0.55f;
        }
        else if (gt.phase == GrenadeThrow.Phase.Release || gt.phase == GrenadeThrow.Phase.Follow)
        {
            // the arm pulled back down to the chest as the throwing arm comes over: the two arms are a lever
            lp = new Vector3(-0.1f * s, -0.4f, 0.2f); fingersL = new Vector3(0.3f * s, -0.2f, 1f); ci = 0.7f; cm = 0.8f; cr = 0.85f; cl = 0.9f; ct0 = 0.5f;
        }
        float kS = supInit < 0.5f ? 1f : 1 - Mathf.Exp(-(gt.phase == GrenadeThrow.Phase.Pin ? 26f : 16f) * dt); supInit = 1;
        supLocal = Vector3.Lerp(supLocal, lp, kS);
        var fW = ct.TransformDirection(fingersL.normalized);
        var acrossW = ct.TransformDirection(new Vector3(0f, 1f, -0.25f).normalized);
        if (gt.phase == GrenadeThrow.Phase.Pin && !nadeRingOff) acrossW = Quaternion.AngleAxis(-80f * s * Mathf.SmoothStep(0, 1, (gt.U - 0.34f) / 0.18f), fW) * acrossW;      // the quarter-turn twist of the ring
        Place(sh, new Grip { wrist = ct.TransformPoint(supLocal), rot = Basis(fW, acrossW), pole = -ct.up - ct.right * (0.6f * s) - ct.forward * 0.1f, i = ci, m = cm, r = cr, l = cl, t = ct0, support = true });
        // the twist (a quarter turn of the ring) and the pull: once it is out the ring goes with the finger
        var fingerTip = fing[sh][0][2] ? fing[sh][0][2] : fing[sh][0][1];
        if (nadeRing && !nadeRingOff && gt.pinOut && fingerTip)
        {
            var at = nadeModel.TransformPoint(nadeRingAt);
            nadeRing.SetParent(fingerTip, true); nadeRingOff = true;
            nadeRing.position += fingerTip.position - at;          // the ring round the finger, the pin hanging from it
        }
        NadeDebug = $"phase {gt.phase} u {gt.U:F2} under {gt.under} side {s} ring {(nadeRingOff ? "on the finger" : "on the grenade")} ring-to-index {(nadeRing && fingerTip ? Vector3.Distance(nadeRing.position, fingerTip.position) * 1000f : -1):F0} mm";
        return true;
    }
    /// <summary>The grenade has left the hand (thrown): hide it until the next one is taken out.</summary>
    public void GrenadeReleased(bool gone)
    {
        // the next one out of the pouch: a whole grenade again (the last one's ring is still on the other hand's finger)
        if (!gone && nadeKind >= 0 && (nadeRingOff || !nadeShown)) { int k = nadeKind; nadeKind = -1; GrenadeInHand(k); return; }
        if (nadeShown) nadeShown.gameObject.SetActive(!gone);
    }
    public void GrenadeInHand(int kind)
    {
        if (!holder[Knife] || kind == nadeKind) return;
        nadeKind = kind;
        if (nadeShown) { Destroy(nadeShown.gameObject); nadeShown = null; }
        if (nadeRing) { Destroy(nadeRing.gameObject); nadeRing = null; } nadeRingOff = false; nadeModel = null;
        nadeSide = leftShoulder ? -1 : 1;           // (from the left shoulder the left hand throws: the whole of it in the mirror)
        if (model[Knife]) model[Knife].gameObject.SetActive(kind < 0);
        if (kind < 0) return;
        nadeShown = new GameObject("Grenade in hand").transform; nadeShown.SetParent(holder[Knife], false);
        // seen this close, at the real size it read as a table-tennis ball in the fist: the frag is drawn the size of
        // the palm or a little more; the stun and smoke cans are long and stand a quarter out above the fingers
        nadeShown.localPosition = kind == 0 ? new Vector3(0f, 0.016f, 0.020f) : new Vector3(0f, 0.034f, 0.018f);
        nadeShown.localScale = Vector3.one * (kind == 0 ? 1.22f : 1.12f);          // (11 Dec 2026: 1.5 hid the whole hand behind a melon)
        nadeModel = GunFactory.Grenade(nadeShown, kind);
        nadeRing = nadeModel.Find("PinRing"); nadeRingAt = GunFactory.RingAt; nadeR = GunFactory.BodyR; nadeLow = GunFactory.BodyLow; nadeTop = GunFactory.FuzeTop;
        int layer = holder[Knife].gameObject.layer;
        foreach (var t in nadeShown.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        foreach (var r in nadeShown.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    public void SwitchTo(int w, bool fast = false)
    {
        if (w == Shown && !switching) return;
        switchTo = w; switching = true; raising = false; switchStart = Time.time; fastSwitch = fast;
        reloadAnim.start = -1; boltAnim.start = boltAnim.start >= 0 && boltAnim.weapon == w ? boltAnim.start : -1;
    }
    bool fastSwitch;

    void Play(Anim a, int w, float len, float delay = 0) { a.start = Time.time + delay; a.len = len; a.weapon = w; a.fired = 0; }
    static bool Playing(Anim a) => a.start >= 0 && Time.time < a.start + a.len;
    static float U(Anim a) => Mathf.Clamp01((Time.time - a.start) / a.len);

    // ---------- key frames ----------
    static void Eval(Key[] k, float u, out Vector3 p, out Vector3 r)
    {
        p = k[0].p; r = k[0].r;
        if (u <= k[0].u) return;
        for (int i = 0; i < k.Length - 1; i++)
        {
            if (u > k[i + 1].u) continue;
            float s = (u - k[i].u) / Mathf.Max(1e-4f, k[i + 1].u - k[i].u);
            int e = k[i + 1].e;
            s = e == 1 ? 1 - (1 - s) * (1 - s) : e == 2 ? s * s : e == 3 ? s : s * s * (3 - 2 * s);
            p = Vector3.LerpUnclamped(k[i].p, k[i + 1].p, s); r = Vector3.LerpUnclamped(k[i].r, k[i + 1].r, s);
            return;
        }
        p = k[^1].p; r = k[^1].r;
    }

    // rifle reload: tilt the gun, drop the mag, rock a new one in, rack the charging handle
    static readonly Key[] AkReloadGun = { Zero0, K(0.13f, -0.03f, -0.03f, -0.02f, -6, 12, 30), K(0.3f, -0.032f, -0.032f, -0.02f, -7, 13, 31),
        K(0.58f, -0.035f, -0.036f, -0.02f, -6, 14, 32), K(0.63f, -0.03f, -0.026f, -0.02f, -10, 12, 29, 1), K(0.74f, -0.012f, -0.02f, -0.01f, 0, 6, -14),
        K(0.82f, -0.006f, -0.022f, -0.028f, 3, 7, -16, 1), K(0.88f, -0.012f, -0.02f, -0.01f, -2, 6, -13), Zero1 };
    static readonly Key[] AkReloadMag = { Zero0, K(0.18f, 0, 0, 0, 0, 0, 0), K(0.24f, 0, -0.02f, 0.008f, -8, 0, 0, 1), K(0.36f, 0, -0.42f, 0.05f, -40, 0, 0, 2),
        K(0.44f, 0, -0.42f, -0.06f, 25, 0, 0), K(0.56f, 0, -0.035f, 0.014f, 16, 0, 0, 1), K(0.63f, 0, 0, 0, 0, 0, 0, 1), Zero1 };
    static readonly Key[] AkReloadBolt = { Zero0, K(0.78f, 0, 0, 0, 0, 0, 0), K(0.83f, 0, 0, -0.085f, 0, 0, 0, 1), K(0.87f, 0, 0, 0, 0, 0, 0, 2), Zero1 };
    // sniper reload: open the bolt, swap the box mag, close the bolt
    static readonly Key[] SnReloadGun = { Zero0, K(0.1f, -0.02f, -0.02f, -0.02f, -4, 10, 22), K(0.68f, -0.024f, -0.026f, -0.02f, -5, 12, 24), K(0.72f, -0.02f, -0.02f, -0.02f, -8, 10, 21, 1), K(0.9f, -0.01f, -0.01f, -0.01f, -2, 6, 8), Zero1 };
    static readonly Key[] SnReloadMag = { Zero0, K(0.24f, 0, 0, 0, 0, 0, 0), K(0.38f, 0, -0.42f, 0.02f, -25, 0, 0, 2), K(0.48f, 0, -0.42f, -0.02f, 15, 0, 0), K(0.62f, 0, -0.02f, 0, 6, 0, 0, 1), K(0.68f, 0, 0, 0, 0, 0, 0, 1), Zero1 };
    static readonly Key[] SnReloadBolt = { Zero0, K(0.08f, 0, 0, 0, 0, 0, 0), K(0.14f, 0, 0, 0, 0, 0, 0), K(0.2f, 0, 0, -0.075f, 0, 0, 0, 1), K(0.78f, 0, 0, -0.075f, 0, 0, 0), K(0.84f, 0, 0, 0, 0, 0, 0, 2), Zero1 };
    static readonly Key[] SnReloadHandle = { Zero0, K(0.08f, 0, 0, 0, 0, 0, 0), K(0.14f, 0, 0, 0, 0, 0, -70, 1), K(0.84f, 0, 0, 0, 0, 0, -70), K(0.9f, 0, 0, 0, 0, 0, 0, 2), Zero1 };
    // a bolt cycle by hand (the SVD loads itself; kept for a bolt-action rifle)
    static readonly Key[] BoltGun = { Zero0, K(0.15f, -0.01f, 0.004f, -0.012f, -2, 5, 14), K(0.72f, -0.01f, 0.004f, -0.012f, -2, 5, 14), Zero1 };
    static readonly Key[] BoltSlide = { Zero0, K(0.2f, 0, 0, 0, 0, 0, 0), K(0.42f, 0, 0, -0.075f, 0, 0, 0, 1), K(0.62f, 0, 0, 0, 0, 0, 0, 2), Zero1 };
    static readonly Key[] BoltHandle = { Zero0, K(0.18f, 0, 0, 0, 0, 0, -70, 1), K(0.64f, 0, 0, 0, 0, 0, -70), K(0.8f, 0, 0, 0, 0, 0, 0, 2), Zero1 };
    // knife
    static readonly Key[] Slash = { Zero0, K(0.28f, 0.05f, 0.07f, -0.04f, -30, 22, 48, 1), K(0.52f, -0.17f, -0.07f, 0.08f, 22, -58, -38, 3), K(0.64f, -0.18f, -0.08f, 0.06f, 26, -62, -42, 1), Zero1 };
    static readonly Key[] Stab = { Zero0, K(0.35f, 0.0f, 0.03f, -0.09f, -6, 8, -75, 1), K(0.5f, -0.07f, 0.035f, 0.23f, -2, 12, -80, 3), K(0.64f, -0.07f, 0.035f, 0.22f, -2, 12, -80), Zero1 };
    // downward diagonal cut: up by the shoulder, down across the body
    static readonly Key[] SlashDown = { Zero0, K(0.3f, 0.03f, 0.13f, -0.06f, -42, 14, 34, 1), K(0.5f, -0.13f, -0.1f, 0.09f, 34, -38, -30, 3), K(0.63f, -0.14f, -0.11f, 0.07f, 37, -41, -33, 1), Zero1 };
    // reverse grip, overhand: fist up beside the head, driven down and in
    static readonly Key[] StabDownKeys = { Zero0, K(0.36f, -0.03f, 0.19f, -0.1f, -58, -4, 12, 1), K(0.52f, -0.07f, -0.08f, 0.17f, 46, 6, 4, 3), K(0.66f, -0.07f, -0.09f, 0.16f, 48, 6, 4), Zero1 };
    // reverse grip, backhand rip: across from the support side
    static readonly Key[] RipBackKeys = { Zero0, K(0.34f, -0.2f, 0.06f, -0.03f, -10, -46, 20, 1), K(0.5f, 0.05f, 0.02f, 0.12f, 4, 34, -18, 3), K(0.63f, 0.06f, 0.02f, 0.11f, 5, 37, -20, 1), Zero1 };
    static Key[] KnifeKeys(int kind) => kind == CutDown ? SlashDown : kind == Thrust ? Stab : kind == StabDown ? StabDownKeys : kind == RipBack ? RipBackKeys : Slash;
    static readonly Key[] Lower = { Zero0, K(1, 0, -0.22f, -0.05f, 40, 0, -10, 2) };
    static readonly Key[] Raise = { K(0, 0, -0.22f, -0.05f, 40, 0, -10), K(0.75f, 0, 0.005f, 0.002f, -3, 0, 1, 1), Zero1 };

    void Update()
    {
        if (!root) return;
        BeltFeed();
        // events in the animations (sounds, the knife hit, a case thrown out by a hand on the bolt)
        if (Playing(reloadAnim) && reloadAnim.weapon == Launcher)
        {
            float u = U(reloadAnim);
            if (reloadAnim.fired == 0 && u > 0.635f) { reloadAnim.fired = 1; onSound?.Invoke("magin"); }          // the round home against the muzzle
            if (reloadAnim.fired == 1 && u > 0.93f) { reloadAnim.fired = 2; onSound?.Invoke("boltback"); }        // the hammer drawn back
        }
        else if (Playing(reloadAnim))
        {
            float u = U(reloadAnim);
            if (reloadAnim.weapon == PKM)
            {
                if (IsM240CockFirst)
                {
                    if (pkmEv == 0 && u > 0.09f) { pkmEv = 1; onSound?.Invoke("boltback"); }       // M240B: cock bolt back FIRST
                    if (pkmEv == 1 && u > 0.16f) { pkmEv = 2; onSound?.Invoke("boltfwd"); }        // charging handle forward
                    if (pkmEv == 2 && u > 0.20f) { pkmEv = 3; onSound?.Invoke("coveropen"); }      // lift feed cover (opens 0.20-0.28)
                    if (pkmEv == 3 && u > CkUp) { pkmEv = 4; onSound?.Invoke("beltlay"); }         // the links laid on the tray
                    if (pkmEv == 4 && u > 0.86f) { pkmEv = 5; onSound?.Invoke("coverslam"); }      // slap cover shut (closes 0.80-0.87)
                }
                else
                {
                    if (pkmEv == 0 && u > 0.09f) { pkmEv = 1; onSound?.Invoke("coveropen"); }      // cover latch & lift (opens 0.07-0.15)
                    if (pkmEv == 1 && u > LayUp) { pkmEv = 2; onSound?.Invoke("beltlay"); }         // the links laid on the tray
                    if (pkmEv == 2 && u > PkC - 0.015f) { pkmEv = 3; onSound?.Invoke("coverslam"); } // cover slapped shut (closes 0.71-0.75)
                    float w = PkmWarp(u);                                                            // then the right-side handle racked, on the hand's own times
                    if (pkmEv == 3 && w > RPull + 0.03f) { pkmEv = 4; onSound?.Invoke("boltback"); }
                    if (pkmEv == 4 && w > RHome) { pkmEv = 5; onSound?.Invoke("boltfwd"); }
                }
                u = PkmWarp(u);
            }
            bool catchR = !tacReload && reloadAnim.weapon == AK && BoltCatch(AK);
            var ev = tacReload ? EvTac : catchR ? EvCatch : EvEmpty;
            var nm = tacReload ? NmTac : catchR ? NmCatch : NmEmpty;
            while (reloadAnim.fired < ev.Length && u >= ev[reloadAnim.fired]) onSound?.Invoke(nm[reloadAnim.fired++]);
        }
        if (Playing(boltAnim))
        {
            float u = U(boltAnim);
            if (boltAnim.fired == 0 && u > 0.18f) { boltAnim.fired = 1; onSound?.Invoke("boltback"); }
            if (boltAnim.fired == 1 && u > 0.42f) { boltAnim.fired = 2; onEject?.Invoke(); }
            if (boltAnim.fired == 2 && u > 0.62f) { boltAnim.fired = 3; onSound?.Invoke("boltfwd"); }
        }
        if (Playing(inspectAnim))
        {
            float u = U(inspectAnim);
            while (inspectAnim.fired < InspEv.Length && u >= InspEv[inspectAnim.fired]) onSound?.Invoke(InspNm[inspectAnim.fired++]);
        }
        if (Playing(knifeAnim) && knifeAnim.fired == 0 && U(knifeAnim) > KnifeHitAt[knifeKind]) { knifeAnim.fired = 1; onKnifeHit?.Invoke(heavyKnife); }
        // weapon switch: lower, swap, raise
        if (switching)
        {
            float lowerT = fastSwitch ? 0.08f : 0.17f, raiseT = fastSwitch ? 0.14f : 0.3f;
            if (!raising && Time.time > switchStart + lowerT)
            {
                holder[Shown].gameObject.SetActive(false); Shown = switchTo; holder[Shown].gameObject.SetActive(visible);
                raising = true; switchStart = Time.time;
            }
            else if (raising && Time.time > switchStart + raiseT) switching = false;
        }
        if (flash[Shown] && Time.time > flashOff) flash[Shown].gameObject.SetActive(false);
    }

    // (15 Dec 2026: each sound where its motion is - a tactical reload has a round in the chamber and nothing is charged, so no
    //  bolt sound; the AR's empty reload slaps the catch at RPull + 0.03, where the bolt runs home - no "bolt back" before it)
    static readonly float[] EvTac = { RBehind + 0.02f, RSeated - 0.01f }, EvEmpty = { RBehind + 0.02f, RSeated - 0.01f, RPull + 0.01f, RHome }, EvCatch = { RBehind + 0.02f, RSeated - 0.01f, RPull + 0.03f };
    public const float ReloadRackAt = RBack - 0.01f, ReloadUnderAt = RUnder, ReloadStripAt = RStrip - 0.01f;      // for the test's screenshots
    static readonly string[] NmTac = { "magout", "magin" }, NmEmpty = { "magout", "magin", "boltback", "boltfwd" }, NmCatch = { "magout", "magin", "boltcatch" };

    // (V5: what the arms and the gun cost a frame - the solver now fits the support shoulder inside each pass)
    public static float CostMs; static readonly System.Diagnostics.Stopwatch costWatch = new System.Diagnostics.Stopwatch();
    // (each frame's own time, for the test's median: the machine's stalls - another program, the collector - fall in a few
    // frames and a running mean carried them, 0.49 to 3.35 ms on one build)
    public static bool CostCount; public static readonly float[] CostSamples = new float[512]; public static int CostN;
    // (-fpprof: where the arms-and-gun time goes, section by section, summed over the frames the test counts)
    public static bool Profiling; public static readonly System.Collections.Generic.Dictionary<string, double> Prof = new System.Collections.Generic.Dictionary<string, double>();
    static readonly System.Diagnostics.Stopwatch profW = System.Diagnostics.Stopwatch.StartNew();
    static double PT() => Profiling ? profW.Elapsed.TotalMilliseconds : 0;
    static void PA(string k, double t0) { if (!Profiling) return; Prof[k] = (Prof.TryGetValue(k, out var v) ? v : 0) + profW.Elapsed.TotalMilliseconds - t0; }
    void LateUpdate()
    {
        costWatch.Restart(); for (int h = 0; h < 2; h++) anat[h]?.ResetCounts();
        double tL = PT(); LateUpdateInner(); PA("inner (all)", tL); tL = PT(); ClampHands(); PA("clamp hands", tL); tL = PT(); SteadyFingers(); PA("steady fingers", tL); costWatch.Stop();
        CostMs = Mathf.Lerp(CostMs, (float)costWatch.Elapsed.TotalMilliseconds, 0.05f);
        if (CostCount && CostN < CostSamples.Length) CostSamples[CostN++] = (float)costWatch.Elapsed.TotalMilliseconds;
    }
    // every joint of both hands held to a hand's range after all that posed them this frame (curl, wrap, settle, pad, seat)
    // ---------- fingers that do not tremble ----------
    // (owner, 15 Dec 2026: "the fingers tremble on whatever they hold - most of all on the pistol grip and the trigger, and the
    //  support hand on the foregrip or the gas tube while firing". The fingers are laid on the wood again every frame, and the
    //  settling that keeps them out of it searches in 4-degree steps one frame in four and replays its last answer in between:
    //  with the gun shaking under the shots the answers changed frame to frame and the joints flicked a step or two back and
    //  forth.) Each joint now follows where the solvers put it at a rate (1 - e^(-16 dt) a frame): a flick of a few degrees is
    //  smoothed away, while a real move - more than 10 deg in a frame, the finger to the trigger, a new hold - is taken at once.
    //  Not on the reload's working hand, which moves with what it carries. -hg 351 0: off; 352: the rate.
    readonly Quaternion[,] fingPrev = new Quaternion[2, 15]; readonly int[] fingPrevFrame = { -9, -9 }; readonly bool[] placedSupport = new bool[2]; int fingPrevShown = -2;
    public static float JitterRaw, JitterOut, JitterRawMax, JitterOutMax; public static int JitterFrames;
    public static int JitterJumps, jwH = -1, jwI, jwJ;
    static readonly string[] JitterFinger = { "index", "middle", "ring", "little", "thumb" };
    public static string JitterWorst => jwH < 0 ? "-" : $"{(jwH == 0 ? "right" : "left")} {JitterFinger[jwI]} {jwJ + 1}";
    readonly bool[] settleFull = new bool[2], setTrig = new bool[2]; public static bool JitterTraceOn;
    public static readonly System.Text.StringBuilder JitterTrace = new System.Text.StringBuilder();
    public static void JitterReset() { JitterTrace.Clear(); JitterRaw = JitterOut = JitterRawMax = JitterOutMax = 0f; JitterFrames = 0; JitterJumps = 0; jwH = -1; }
    readonly Quaternion[,] rawPrev = new Quaternion[2, 15]; readonly int[] steadyKey = { -9, -9 };
    void SteadyFingers()
    {
        bool on = HG(351, 1f) > 0.5f;
        if (!visible) { fingPrevFrame[0] = fingPrevFrame[1] = -9; return; }
        bool same = fingPrevShown == Shown; fingPrevShown = Shown;
        float t = 1f - Mathf.Exp(-Time.deltaTime * HG(352, 16f));
        float raw = 0f, outv = 0f, rawMax = 0f, outMax = 0f; int n = 0; bool jump = false;
        for (int h = 0; h < 2; h++)
        {
            bool live = same && fingPrevFrame[h] == Time.frameCount - 1; fingPrevFrame[h] = Time.frameCount;
            bool skip = !on || (placedSupport[h] && Playing(reloadAnim));
            // (15 Dec 2026, what was left of the trembling once the thumb's own causes were gone: the settling's full search runs
            //  one frame in four in steps of 4 deg, and with the gun moving in the hands as it fires it came out a few steps
            //  different each time - a support little finger or the firing thumb went 20-80 deg one way and back in a frame or two.
            //  While the hold itself stands - the same gun and hold, the aim not on its way, no reload, no sprint - a joint turns
            //  no faster than a hand's own fingers settle on a grip (-hg 357: 180 deg a second); the trigger finger is never held
            //  back. -hg 357 0: off)
            bool steady = on && live && !Playing(reloadAnim) && sprintT <= 0.2f && (aimT < 0.01f || aimT > 0.99f) && holdKey[h] == steadyKey[h];
            steadyKey[h] = holdKey[h];
            float maxTurn = HG(357, 180f) * Time.deltaTime;
            // (for the tests: frame by frame, each hand - F a full settling search, r a replay of it - and every joint that turned over 10 deg)
            bool trace = JitterTraceOn && live && JitterTrace.Length < 1400; if (trace) JitterTrace.Append(h == 0 ? " |" : ",").Append(h == 0 ? 'R' : 'L').Append(settleFull[h] ? 'F' : 'r');
            for (int i = 0; i < 5; i++)
                for (int j = 0; j < 3; j++)
                {
                    var b = fing[h][i][j]; if (!b) continue; int k = i * 3 + j;
                    var now = b.localRotation; var rawNow = now;
                    if (live)
                    {
                        float ar = Quaternion.Angle(rawPrev[h, k], rawNow); raw += ar; if (ar > 10f) jump = true;
                        if (trace && ar > 10f) JitterTrace.Append(' ').Append("imrlt"[i]).Append(j + 1).Append('=').Append(ar.ToString("F0"));
                        if (ar > rawMax) { rawMax = ar; if (ar > JitterRawMax) { jwH = h; jwI = i; jwJ = j; } }
                        // (written back only where it differs from what the solvers left: a write dirties the hand's transforms)
                        if (!skip && Quaternion.Angle(fingPrev[h, k], now) < 10f) { now = Quaternion.Slerp(fingPrev[h, k], now, t); if (Quaternion.Dot(now, rawNow) < 0.9999999f) b.localRotation = now; }
                        else if (!skip && steady && maxTurn > 0f && !(h == 0 && i == 0)) { now = Quaternion.RotateTowards(fingPrev[h, k], now, maxTurn); if (Quaternion.Dot(now, rawNow) < 0.9999999f) b.localRotation = now; }
                        float ao = Quaternion.Angle(fingPrev[h, k], now); outv += ao; outMax = Mathf.Max(outMax, ao); n++;
                    }
                    fingPrev[h, k] = now; rawPrev[h, k] = rawNow;
                }
        }
        if (n > 0) { if (jump) JitterJumps++; JitterRaw += raw / n; JitterOut += outv / n; JitterRawMax = Mathf.Max(JitterRawMax, rawMax); JitterOutMax = Mathf.Max(JitterOutMax, outMax); JitterFrames++; }
    }

    void ClampHands()
    {
        AnatomyClamped = 0; AnatomyWorst = 0f;
        // (what the solvers held to range this frame is counted from here: the counts start again each frame)
        for (int h = 0; h < 2; h++) if (anat[h] != null) { AnatomyClamped += anat[h].clamped; AnatomyWorst = Mathf.Max(AnatomyWorst, anat[h].worstOver); }
        // (-hg 343: 0 off; 1 the whole range; 2 lean, twist and thumb only; 3 - the default - the four fingers to the whole range
        //  and the thumb only kept off the index finger. 15 Dec 2026: the knuckles laid back 24-99 deg were the settling's - it
        //  opened a finger cutting the gun without end (Settle, now held to a hand's range); the thumb's own range held here took
        //  its tip 24-35 mm off the magazine in every reload, and the thumb's joints are left to the holds)
        //  (but held over everything at the end of the frame even the fingers left the wood: 17 reloads and 31 holds off it -
        //  the range is kept inside the solvers instead (Settle, the knuckle turn in Place), and this stays off: -hg 343 3)
        float mode = HG(343, 0f); if (!visible || mode < 0.5f) return;
        for (int h = 0; h < 2; h++)
        {
            var an = anat[h]; if (an == null) continue;
            an.Clamp(mode < 1.5f || mode > 2.5f, mode < 2.5f); AnatomyClamped += an.clamped; AnatomyWorst = Mathf.Max(AnatomyWorst, an.worstOver);
        }
    }
    /// <summary>For the tests: both hands' joints against a hand's range, and the thumb against the index finger.</summary>
    public string AnatomyCheck(out bool ok, out float worst, out float thumbMm)
    {
        ok = true; worst = 0f; thumbMm = 999f; var sb = new System.Text.StringBuilder();
        for (int h = 0; h < 2; h++)
        {
            sb.Append(h == 0 ? "right: " : " | left: ");
            var an = anat[h]; if (an == null) { sb.Append("-"); continue; }
            sb.Append(an.Check(out bool o, out float wv, out float tm)); ok &= o; worst = Mathf.Max(worst, wv); thumbMm = Mathf.Min(thumbMm, tm);
            if (an.clamped > 0) sb.Append($" (held to range: {an.clamped} joints, most {an.worstOver:F0} deg: {an.worstAt}; thumb {an.thumbIndexBefore * 1000:F0} -> {an.thumbIndexAfter * 1000:F0} mm)");
        }
        return sb.ToString();
    }
    void LateUpdateInner()
    {
        if (!root) return;
        root.gameObject.SetActive(visible);
        if (vmCam)
        {
            vmCam.enabled = visible; float ga = Mathf.SmoothStep(0, 1, aimT);
            vmCam.ResetProjectionMatrix();
            vmCam.fieldOfView = Mathf.Clamp(Mathf.Lerp(ViewFov * cam.fieldOfView / WeaponController.FirstPersonFov, AdsViewFov, ga), 2f, 120f);      // (in step with the world's: the aim's zoom, the sprint's widening)
            // (15 Dec 2026, owner: "the gun is big for the screen and, with the optics on it, blocks the view - the angle, the grip and
            //  what shows of it are right; only a fitting scale") the gun's and the arms' picture drawn smaller by one number
            //  (ViewScale) about the screen's bottom-right corner, where the gun leaves it: the same picture - its angle, its
            //  perspective, the cover and the bit of the stock - only smaller, nothing below or right of the edges brought in.
            //  Back to 1 on the way to the sights, so the sight comes to the middle as it did. (The fit above places the gun in
            //  the unscaled picture; AsWorldSees goes through this camera's matrix, so the shot still leaves the muzzle)
            float vs = Mathf.Lerp(ViewScale, 1f, ga);
            // (15 Dec 2026) the corner the gun leaves by is the shoulder's: bottom-right on the right, bottom-left on the left - about
            //  the right corner on both, the left shoulder's cover end stood at 0.29 of the width and failed the framing on every gun;
            //  shoulderT runs -1..1 through the switch, so the corner slides with it and nothing jumps
            if (vs < 0.999f) { var P = vmCam.projectionMatrix; Vector4 r3 = P.GetRow(3); P.SetRow(0, P.GetRow(0) * vs + r3 * ((1f - vs) * Mathf.Clamp(shoulderT, -1f, 1f))); P.SetRow(1, P.GetRow(1) * vs - r3 * (1f - vs)); vmCam.projectionMatrix = P; }
        }
        if (!visible) { lastYaw = rig.yaw + rig.WatchYaw; lastPitch = rig.pitch + rig.WatchPitch; return; }
        // in the menus the game is stopped (time scale 0) but the soldier behind them still breathes and keeps watch
        float dt = Mathf.Max(GameStart.MenuOpen ? Mathf.Min(Time.unscaledDeltaTime, 0.1f) : Time.deltaTime, 1e-4f); time += dt;
        int w = Shown;
        float a = Mathf.SmoothStep(0, 1, aimT);
        float free = 1 - a;

        // hip <-> aim down sights
        double tSL = PT(); SightLine(w, out Vector3 lineAt, out float lineTilt); PA("sight line", tSL);      // (the open sights' own line laid on the eye's axis: see SightLine)
        var adsRot = new Vector3(lineTilt, 0, 0);
        var adsPos = w == Knife ? HipPos[w] : new Vector3(0, 0, AdsDistance(w)) - Quaternion.Euler(adsRot) * lineAt;
        // Shouldered ready, as the eye really sees it with the cheek on the stock (owner's reference photos):
        // the rifle runs straight away from just under the eye, a little to the firing side, its comb and the
        // back of the receiver cover coming up into the bottom of the picture, the sights a few centimetres
        // under the line of sight. Aiming is then only a small drop of the head onto them - not a swing in
        // from the side. The firing hand is under the stock, almost out of sight.
        // the machine gun is carried lower and further to the side than a rifle, its butt in the shoulder: you see its
        // top cover, the sight on it and the belt going in
        var ready = w == Knife ? HipPos[w] : w == PKM ? new Vector3(0.074f, -0.172f, 0.5f) : adsPos + (w == Launcher ? new Vector3(0.014f, -0.032f, 0.04f) : new Vector3(0.055f, -0.068f, 0.335f));
        var readyRot = w == Knife ? HipRot[w] : w == PKM ? new Vector3(1.5f, -3.2f, 3f) : w == Launcher ? new Vector3(0.4f, -0.6f, 1.2f) : new Vector3(0.8f, -2.4f, 2.2f);
        // AT THE READY AS IN A MODERN SHOOTER (owner, 8 Dec 2026, beside four pictures of one: "the same camera"): the gun
        // big and near, coming in from the bottom right corner, its rear sight about 72 % across and 42 % up the screen
        // and its muzzle turned in toward the middle; only the support hand under the handguard in sight, the hand on
        // the grip and trigger out of the picture (see Arms). The rear sight is put at that place on the screen and the
        // gun turned about it, so each gun - whatever its length - is framed alike. Mirrored from the left shoulder below.
        if (w != Knife) { var (rp, rr) = CodReady(w); ready = rp; readyRot = rr; }   // owner, Dec 2026: a little to the firing side and out in front, the rifle lying forward on the threat (pulled in low and close it stood up on the screen like a stick in the fist)        // far enough out to see the whole receiver cover and the first of the wooden stock behind it       // the eye a hand's breadth behind the receiver cover: its back end and the comb of the stock fill the bottom of the view
        // on his side (urban prone) the stock stays in the shoulder at the ready too: the sights a few centimetres under the eye, not
        // out in front - held out there, rolled with him, the support arm and his chest came round in front of the eye (the shoulder
        // 23 cm out in front of it, a fifth of the picture sleeve)
        float urbanReadyK = w != Knife && w != Launcher ? Mathf.SmoothStep(0, 1, player.UrbanT) : 0f;
        if (urbanReadyK > 0f) { ready = Vector3.Lerp(ready, adsPos + new Vector3(0f, -0.035f, 0.02f), urbanReadyK); readyRot = Vector3.Lerp(readyRot, adsRot + new Vector3(2f, 0f, 0f), urbanReadyK); }
        var pos = Vector3.Lerp(ready, adsPos, a);
        var rot = Vector3.Lerp(readyRot, adsRot, a);
        // (up to the sights in an arc, not along a ruler: the butt seats and the cheek comes down on it - a little lift and
        //  3.5 deg of cant in the middle of the move, nothing of either at its two ends)
        if (w != Knife) { float arc = Mathf.Sin(a * Mathf.PI); rot.z += 3.5f * arc; pos.y += 0.004f * arc; }
        // (owner, 9 Dec 2026: the gun's living movement - breathing, the sway after the eyes, the step, the recoil - is to turn
        //  it about the butt in the shoulder and the cheek on the comb, not about a point in the air at the receiver: the
        //  muzzle swings, the butt stays. Those turns are summed here and the gun is moved at the end so the butt plate stays
        //  where the pose alone put it)
        Vector3 dyn = Vector3.zero;

        // physiological breathing synchronized with third-person body & exertion recovery (asymmetric inhale/exhale + subtle cant settle)
        var bs = GameStart.MenuOpen
            ? TacticalBreath.Evaluate(time, 0f, 0.08f, 0.5f)
            : PlayerBodyPose.BreathSampleNow;
        float steadyK = (player.crouch ? 0.72f : player.prone ? 0.45f : 1.0f);
        // (FPFramingCheck, 13 Dec 2026: the check measures the pose the fit laid, not one moment of the breath - one picture
        //  read 1-1.5 % of area and up to 12 px of the box apart from the next with nothing changed)
        float stillK = ProbeStill ? 0f : 1f;
        float brPosK = (free + 0.16f) * steadyK * stillK;
        float brRotK = (free + 0.14f) * steadyK * stillK;
        pos += new Vector3(
            bs.weightX * 0.0011f,
            bs.chest * 0.0022f + bs.gearLagLift * 0.35f,
            bs.chest * 0.0007f) * brPosK;
        {
            var br = new Vector3(
                -bs.chest * 0.48f + bs.gearLagPitch * 0.22f,
                bs.weightX * 0.26f,
                bs.gearLagRoll * 0.36f) * brRotK;
            rot += br; dyn += br;
        }

        // look sway: the gun trails the mouse a little
        float viewYaw = rig.yaw + rig.WatchYaw, viewPitch = rig.pitch + rig.WatchPitch;
        float yawRate = Mathf.DeltaAngle(lastYaw, viewYaw) / dt, pitchRate = (viewPitch - lastPitch) / dt;
        lastYaw = viewYaw; lastPitch = viewPitch;
        float swayK = Mathf.Lerp(1f, 0.25f, a);
        // eyes, muzzle and target move together: the muzzle leads a fast turn a touch and the rifle rolls
        // into it with the body, instead of dragging behind like a loose prop
        var swayTarget = new Vector3(Mathf.Clamp(-pitchRate * 0.008f, -4, 4), Mathf.Clamp(yawRate * 0.005f, -3.5f, 3.5f), Mathf.Clamp(yawRate * 0.014f, -7, 7)) * swayK;
        swayR = Vector3.Lerp(swayR, swayTarget, 1 - Mathf.Exp(-9 * dt));
        swayP = Vector3.Lerp(swayP, new Vector3(Mathf.Clamp(-yawRate * 0.00012f, -0.012f, 0.012f), Mathf.Clamp(pitchRate * 0.0001f, -0.01f, 0.01f), 0) * swayK, 1 - Mathf.Exp(-9 * dt));
        if (ProbeStill) { swayR = Vector3.zero; swayP = Vector3.zero; }
        rot += swayR; pos += swayP; dyn += swayR;

        // walk / run bob, in step with the animation
        float speed = player.Speed, k = Mathf.Clamp01(speed / PlayerController.JogSpeed);
        bool sprint = (player.Sprinting || ProbeSprint) && !switching;
        sprintT = Mathf.MoveTowards(sprintT, sprint ? 1 : 0, dt / (sprint ? 0.2f : 0.16f));
        float sp = Mathf.SmoothStep(0, 1, sprintT);
        float ph = player.StepPhase, bobK = k * Mathf.Lerp(1f, 0.18f, a) * (1 + sp * 1.4f);
        pos += new Vector3(Mathf.Sin(ph) * 0.008f, Mathf.Sin(ph * 2) * 0.0055f - 0.004f * k, -0.006f * k) * bobK;
        { var bb = new Vector3(Mathf.Sin(ph * 2) * 0.7f, Mathf.Sin(ph) * 0.55f, Mathf.Sin(ph) * 1.2f) * bobK; rot += bb; dyn += bb; }
        // Sprint across open ground: the rifle is carried by the firing hand alone, muzzle up, the stock
        // against the side of the face with its heel on the shoulder; the other hand is off the rifle, down
        // by the body where the spare magazines are, pumping with the stride. (Knife: pumped low.)
        if (w == Knife) { pos += new Vector3(-0.01f, -0.03f, -0.02f) * sp; rot += new Vector3(22, 0, 8) * sp; }
        // (owner, 14 Dec 2026, from play: "the sprint turns the rifle across the view like a wall and the firing hand lets go".
        //  It was carried at high port - muzzle up 20 deg, turned 30 and rolled 28: the rifle stood upright at the right edge, 4-6 %
        //  of the screen, the support hand off it. Now a sprint is a LOW READY: both hands on, the muzzle dipped well under the
        //  line of sight and a little in towards the middle, the top canted in a few degrees - the gun comes down and forward,
        //  never up across the eyes)
        // (owner, 14 Dec 2026, his first picture, left: the 45-deg LOW READY - the butt stays in the pocket of the shoulder and the
        //  muzzle goes down about it, never across the chest. Summed into dyn: turned about the butt plate, not the receiver)
        //  (measured 14 Dec 2026: about the butt behind the eye, 25-35 deg take the whole gun under the edge - 0 % of the screen; 15 leaves its top in sight)
        else { var lr = new Vector3(HG(303, 15f), -HG(304, 4f), HG(305, 6f)) * sp; rot += lr; dyn += lr;       // from the lower-right ready (Dec 2026): the rifle comes up across the chest with the firing hand and forearm in sight, not floating off the edge of the screen
                rot += new Vector3(Mathf.Sin(ph * 2) * 2.5f, 0, Mathf.Sin(ph) * 3f) * sp; }

        // POINT SHOOTING (owner, 14 Dec 2026, his first picture, right): fired from the ready without the sights, the gun comes up
        // about the butt in the shoulder in 0.12 s - its top to under the chin (CodSolve's lift for this gun: the top at 0.455),
        // canted in 7.5 deg, the eyes over the rail - and goes back down 0.25 s after the shooting stops
        {
            bool pointNow = w != Knife && w != Sniper && w != Launcher && !sprint && aimT < 0.99f && (Time.time - lastFireT < 0.6f || Time.time - WeaponController.LastShotTime < 0.6f || ProbePoint);
            pointT = Mathf.MoveTowards(pointT, pointNow ? 1f : 0f, dt / (pointNow ? HG(337, 0.12f) : 0.25f));
            float pk = Mathf.SmoothStep(0, 1, pointT) * (1 - a);
            if (pk > 0f && w >= 0 && w < Slots) { var pr = new Vector3(-codPoint[w], 0f, HG(335, CodPointCant)) * pk; rot += pr; dyn += pr; }
        }
        // ready posture: low ready when nothing is happening (muzzle just under the line of sight), straight
        // up to the shoulder the moment there is a threat, a shot or the aim button
        bool calm = Time.time - combatAt > 2.5f && !sprint && w != Knife && !Playing(reloadAnim) && !Inspecting;
        lowT = Mathf.MoveTowards(lowT, calm ? 1 : 0, dt / (calm ? 0.7f : 0.12f));
        float low = Mathf.SmoothStep(0, 1, lowT) * free;
        pos += new Vector3(0.003f, -0.008f, -0.003f) * low; rot += new Vector3(1.6f, -0.6f, 1f) * low;
        // on watch behind the menus: the stock stays in the shoulder and both hands keep their grip, the muzzle comes
        // down a few degrees so the eyes see over the sights and the ground in front - it follows the eyes round
        watchT = Mathf.MoveTowards(watchT, rig.Watching && w != Knife ? 1 : 0, dt / 0.6f);
        float wt = Mathf.SmoothStep(0, 1, watchT) * free;
        pos += new Vector3(0.002f, -0.014f, -0.01f) * wt; rot += new Vector3(4.2f, -0.8f, 1.6f) * wt;

        // strafe tilt, crouch cant, jump lift, landing dip
        rot.z += player.Strafe * 6f * free;
        crouchT = Mathf.Lerp(crouchT, player.crouch && !player.prone ? 1 : 0, 1 - Mathf.Exp(-8 * dt));
        // prone: elbows on the ground, the rifle level and close under the eye, hardly any movement in it
        proneT = Mathf.Lerp(proneT, player.prone ? 1 : 0, 1 - Mathf.Exp(-5 * dt));
        pos += new Vector3(-0.02f, 0.03f, -0.02f) * proneT * free; rot += new Vector3(-1f, 1.5f, -2f) * proneT * free;
        // crouched, the rifle is canted a few degrees in - the top of it toward the body's middle, to the left for a
        // right-handed man - and drawn in with it, the elbow tucked. (Euler z here: + rolls the top to the LEFT.
        // It was -7, which rolled it 7 degrees OUT, to the right: about 5 out in all, with the ready pose's +2.)
        // Gone at the sights (free = 0): the aim is straight.
        pos += new Vector3(-0.012f, 0.012f, 0) * crouchT * free; rot.z += 2.5f * crouchT * free;
        bool air = !player.GetComponent<CharacterController>().isGrounded;
        airT = Mathf.Lerp(airT, air ? 1 : 0, 1 - Mathf.Exp(-(air ? 6 : 14) * dt));
        pos.y += 0.012f * airT; rot.x -= 4f * airT;
        pos.y += player.LandDip * 0.07f; rot.x -= player.LandDip * 9f;

        // recoil springs
        Spring(ref recP, ref recPV, 420f, 0.62f, dt); Spring(ref recR, ref recRV, 380f, 0.6f, dt);
        pos += recP; rot += recR; dyn += recR;

        // key-frame animations
        Vector3 p, r;
        bool reloadingW = Playing(reloadAnim) && reloadAnim.weapon == w;
        if (!reloadingW) { if (spare[w]) spare[w].gameObject.SetActive(false); if (mag[w] && !mag[w].gameObject.activeSelf) mag[w].gameObject.SetActive(true); }
        if (w == Launcher && rocket && !reloadingW) { rocket.gameObject.SetActive(launcherLoaded); rocket.localPosition = new Vector3(0, 0, RpgModel.MuzzleZ); rocket.localRotation = Quaternion.identity; }
        if (w == PKM)
        {
            if (!reloadingW) { if (cover) cover.localEulerAngles = Vector3.zero; if (belt && !belt.gameObject.activeSelf) belt.gameObject.SetActive(true); }
            // lying behind it, the bipod is down and spread
            bipodT = Mathf.MoveTowards(bipodT, player.prone && player.UrbanT <= 0f ? 1 : 0, dt / 0.3f);      // (rolled on his side: no bipod under it)
            if (bipod) bipod.localEulerAngles = new Vector3(-82f * bipodT, 0, 0);
            if (legL) legL.localEulerAngles = new Vector3(0, 15f * bipodT, 0);
            if (legR) legR.localEulerAngles = new Vector3(0, -15f * bipodT, 0);
        }
        if (reloadingW || w != AK) { if (Playing(inspectAnim)) inspectAnim.start = -1; inspFade = 0; }     // a reload or another weapon ends a look at the rifle at once
        if (reloadingW && w == Launcher) LauncherReload(U(reloadAnim), ref pos, ref rot);
        else if (reloadingW && w == PKM) PkmReload(U(reloadAnim), a, ref pos, ref rot);
        else if (reloadingW) ReloadPose(w, U(reloadAnim), a, ref pos, ref rot);
        else if (Playing(boltAnim) && boltAnim.weapon == w)
        {
            float u = U(boltAnim);
            Eval(BoltGun, u, out p, out r); pos += p * free; rot += r * free;
            Eval(BoltSlide, u, out p, out r); bolt[w].localPosition = boltHome[w] + p;
            Eval(BoltHandle, u, out p, out r); handle[w].localEulerAngles = r;
        }
        else if (w == AK && (Playing(inspectAnim) || inspFade > 0)) InspectPose(w, dt, ref pos, ref rot);
        else
        {
            if (mag[w]) { mag[w].localPosition = magHome[w]; mag[w].localEulerAngles = Vector3.zero; }
            if (bolt[w]) bolt[w].localPosition = boltHome[w];
            if (handle[w]) handle[w].localEulerAngles = Vector3.zero;
            if (w == AK && GunFactory.G36) G36Lever(w, 0);
        }
        if (Playing(knifeAnim) && w == Knife)
        {
            Eval(KnifeKeys(knifeKind), U(knifeAnim), out p, out r);
            float s = knifeAnim.side, z = knifeSize;
            pos += new Vector3(p.x * s, p.y, p.z) * z; rot += new Vector3(r.x, r.y * s, r.z * s) * z;
        }
        if (w == Knife && nadeKind >= 0 && nadeModel) NadeHold(ref pos, ref rot, dt);
        if (switching)
        {
            float t = (Time.time - switchStart) / (raising ? (fastSwitch ? 0.14f : 0.3f) : (fastSwitch ? 0.08f : 0.17f));
            Eval(raising ? Raise : Lower, Mathf.Clamp01(t), out p, out r); pos += p; rot += r;
        }

        // close quarters: near a wall, a doorway or an enemy close in front, the rifle is pulled back into a
        // compressed ready (stock high in the shoulder, muzzle still level on the threat); only right against
        // the wall does the muzzle come up to high port
        float reach = w == Sniper ? 1.05f : w == PKM ? 1f : w == AK ? 0.9f : w == Launcher ? 0.8f : 0.45f, d = reach;
        int nWall = Physics.SphereCastNonAlloc(cam.transform.position, 0.07f, cam.transform.forward, wallBuf, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);      // (every frame: no new array each time - Dec 2026, the defects log)
        for (int i = 0; i < nWall; i++)
        {
            var h = wallBuf[i];
            if (!h.collider.transform.IsChildOf(player.transform) && h.distance < d) d = h.distance;
        }
        double tAS = PT(); UpdateArmShade(dt); PA("arm shade", tAS);
        float near = 0;
        foreach (var e in EnemyAI.All)
        {
            if (!e || e.IsDead) continue;
            var to = e.transform.position - player.transform.position; float dd = to.magnitude;
            if (dd < 6f && dd > 0.1f && Vector3.Dot(to / dd, cam.transform.forward) > 0.3f) near = Mathf.Max(near, 1 - dd / 6f);
        }
        closeT = Mathf.Lerp(closeT, near, 1 - Mathf.Exp(-8 * dt));
        block = Mathf.Lerp(block, Mathf.Max(Mathf.Clamp01((reach - d) / (reach * 0.55f)), closeT * 0.55f), 1 - Mathf.Exp(-12 * dt));
        // (owner, 9 Dec 2026, from play beside rocks: the gun huge and the support hand turned. It was pulled 17 cm straight
        //  back into the face, and right against the wall stood up at high port across the picture - 45 % of the screen.
        //  Now the gun keeps its ready size: half a centimetre back and turned a few degrees in, no more. A muzzle dipped about the butt
        //  was tried - 7 deg took the gun out of the bottom of the picture, 18 % -> 7 %)
        pos += new Vector3(0, -HG(119, 0f), -HG(120, 0.005f)) * block;
        rot += new Vector3(HG(121, 0f), -4f, 4f) * block * free;

        // shoulder transition: the rifle crosses to the other shoulder (support-side corner). Everything above
        // is mirrored, so the stance, the reload and the ready postures all work from either side; on the
        // way across the muzzle dips under the line of sight and the hands change jobs (see Arms)
        shoulderT = Mathf.MoveTowards(shoulderT, leftShoulder && w != Knife ? -1 : 1, dt / 0.15f);
        if (w != Knife && shoulderT < 0.999f)
        {
            float mir = Mathf.SmoothStep(0, 1, (1 - shoulderT) * 0.5f), across = Mathf.Sin(mir * Mathf.PI);
            // (14 Dec 2026: mirrored about the sights' own line, not about x 0 - the guns are not mirrored, so a sight line that lies
            //  a few mm off the gun's middle (the machine guns') stood twice that off the eye from the left shoulder: 1.3-29 px)
            pos = Vector3.Lerp(pos, new Vector3(-pos.x + 2f * adsPos.x, pos.y, pos.z), mir) + new Vector3(0, -0.03f, -0.035f) * across * free;
            rot = Vector3.Lerp(rot, new Vector3(rot.x, -rot.y, -rot.z), mir) + new Vector3(8f, 0, 0) * across * free;
            dyn = Vector3.Lerp(dyn, new Vector3(dyn.x, -dyn.y, -dyn.z), mir);
        }

        // Killed: first the support hand slips off the handguard and the muzzle, held by one hand now, sags;
        // a second later the firing hand loses its grip and the rifle falls away from it.
        // (dead, not merely frozen: the menus and the cinematics freeze him too, and there the rifle stays in his hands)
        if (!health) health = player.GetComponent<PlayerHealth>();
        deadT = health && health.Dead ? deadT + dt : 0;
        if (deadT > 0 && w != Knife)
        {
            float side = shoulderT >= 0 ? 1 : -1;
            float sag = Sm(deadT, 0.05f, 0.6f), fall = Sm(deadT, 1.05f, 1.75f); fall *= fall;
            pos += new Vector3(0.01f * side, -0.035f, -0.01f) * sag + new Vector3(0.05f * side, -0.75f, 0.06f) * fall;
            rot += new Vector3(19f, -4f * side, 7f * side) * sag + new Vector3(38f, 10f * side, 70f * side) * fall;
        }

        // the living turns about the butt plate (see dyn): the gun moved so the butt is where the pose alone had it
        // (on the sights the cheek is on the comb and the eye behind the rear sight: there the turns are about the rear sight -
        //  about the butt, a shot's 4 deg lifted the rear sight 2 cm into the eye and the sight picture was gone)
        if (w != Knife && dyn.sqrMagnitude > 1e-8f) { var piv = Vector3.Lerp(butt[w], sight[w], a); pos += Quaternion.Euler(rot - dyn) * piv - Quaternion.Euler(rot) * piv; }
        // urban prone (on his side, PlayerController): the rifle rolls with him - 78 deg in all, the view already tilted 14 of them,
        // so 64 more here - about the line through the rear sight parallel to the view's axis. On the sights that line IS the
        // view's axis: the sight picture turns but stays on the reticle (the zero does not move); at the ready the rifle turns
        // about its own sights. (Euler z: + rolls the top to the left, as above; his left side down, Q, the top goes left and
        // the ejection port comes up off the ground.)
        // (the roll itself is put on after the arms, below: the rifle AND the man's arms and shoulders turn together, as his body does)
        var holdRot = Quaternion.Euler(rot);
        float urbanK = w != Knife && w != Launcher ? Mathf.SmoothStep(0, 1, player.UrbanT) : 0f;
        UrbanCant = 0f;
        // on his side the cheek is not down on the stock as on his front: the rifle sits further out along the line of sight (along
        // it, so the sights stay on the reticle) - and the support hand on the handguard with it, out of the middle of the picture
        // (16 cm from the eye, the hand and the forearm's first span covered a quarter of the picture whichever way the elbow went)
        if (urbanK > 0f) pos += Vector3.forward * (UrbanReach * urbanK);
        var urbanPivot = pos + holdRot * sight[w];
        if (urbanK > 0f) UrbanCant = -player.UrbanSide * (PlayerController.UrbanBodyRoll - PlayerController.UrbanCamRoll) * urbanK;
        // the arms are laid for the rifle as if he lay on his front, then turned with it. Rolled 64 deg, what was kept just under the
        // bottom edge of the picture comes round to the side - and the side edge is twice as far out (16:9): the support shoulder is
        // kept under an edge twice as far down, so that turned it is still outside the picture
        urbanEdge = Mathf.Lerp(1f, 1.95f, urbanK);
        holder[w].localPosition = pos;
        holder[w].localRotation = holdRot;

        // looking through the scope: the overlay takes over, hide the rifle
        bool scoped = w == Sniper && aimT > 0.88f && !Playing(boltAnim)
                   || (w == PKM && pkmOptic == 3 || w == AK && rifleOptic == 3) && aimT > 0.88f && !Playing(reloadAnim);        // the 4x sight (the M249's, the rifle's): its picture takes over too
        foreach (var rr in renderers[w]) rr.enabled = !scoped && player.SwimBlend < 0.5f;       // in the water the rifle is on his back
        // (the PKM's stock used to be switched off on the sights; owner, 9 Dec 2026: no part of a gun is hidden to make a
        //  pose work. With the eye 10 cm behind its rear sight the comb runs back under the cheek, behind the gun camera's
        //  near plane, and goes out of the picture by itself)
        // what sits a few centimetres from the eye is put aside once the rifle is up: the FAL's carrying handle, folded
        // beside the receiver top; the G36's rear ring, 4 cm in front of the eye (the real one is out of focus there and
        // vanishes - drawn sharp it was a dark ring round the whole picture). Found again when the rifle is built anew.
        string aside = w != AK || rifleOptic > 0 ? null : GunFactory.Fal ? "carry" : GunFactory.G36 ? "g36 rear sight" : null;      // (with an optic they are off the rifle)
        if (aside != null)
        {
            if (asideR == null || asideKey != aside || asideR.Length > 0 && !asideR[0])
            { asideKey = aside; asideR = System.Array.FindAll(model[w].GetComponentsInChildren<Renderer>(true), r => r.name.StartsWith(aside)); }
            foreach (var rr in asideR) if (rr) rr.enabled = rr.enabled && aimT < 0.6f;
        }
        scopeHide = scoped ? 1 : 0;
        double tAr = PT(); Arms(w, scoped); PA("arms (all)", tAr);
        // urban prone: the rifle and the arms holding it roll together about the line through the rear sight along the view (on the
        // sights that line IS the view's axis: the picture turns but stays on the reticle). Rolled after the arms were laid, the hands
        // stay on the grips and the stock in the shoulder; the support arm comes in from the upper side, as it does lying on the side
        // (laid in the turned picture, the support shoulder was held under the bottom edge: the elbow came up by the eye and the forearm
        // filled the right third of the sight picture)
        if (UrbanCant != 0f)
        {
            var par = holder[w].parent; var wp = par.TransformPoint(urbanPivot); var wax = par.TransformDirection(Vector3.forward);
            holder[w].RotateAround(wp, wax, UrbanCant);
            if (arms && arms.gameObject.activeSelf) { arms.RotateAround(wp, wax, UrbanCant); if (player.SwimBlend < 0.5f) UrbanArms(w, urbanK); }
        }
        // (for the probes' pixel count: the arms not drawn for a frame - their renderers off, the bones and the fingers' learnt seats
        //  left alone; scaled away, the hands came back with their fingers settled anew)
        if (arms && (DebugHideArm >= 0) != debugHid)
        {
            debugHid = DebugHideArm >= 0;
            foreach (var ar in arms.GetComponentsInChildren<Renderer>(true)) ar.forceRenderingOff = debugHid;
        }
    }

    /// <summary>On his side, the arms as they lie: turned with the rifle, the arms of the man on his front came round into the picture -
    /// the support elbow by the eye and the forearm over a third of the sight picture (30 % of the picture against 11 on his front).
    /// The support arm comes over the top from the upper shoulder, which is beside his head and a little behind the eye (40 cm out to
    /// that side): the elbow out past the side edge, and only the forearm crosses to the hand on the handguard. The firing elbow
    /// goes down to the ground under the grip. The hands stay where they are on the rifle.</summary>
    void UrbanArms(int w, float uk)
    {
        if (uk <= 0f) return;
        var ct = cam.transform;
        int sa = WorkSide > 0 ? 1 : 0, fa = 1 - sa; float side = sa == 1 ? -1f : 1f;       // [0 right, 1 left]: the support shoulder's side of the picture
        if (!arm[sa][0] || !arm[sa][1] || !arm[sa][2] || !arm[fa][0] || !arm[fa][1] || !arm[fa][2] || arm[sa][0].localScale.x < 0.01f) return;
        Transform sUp = arm[sa][0], sEl = arm[sa][1], sHand = arm[sa][2], fUp = arm[fa][0], fEl = arm[fa][1], fHand = arm[fa][2];
        Vector3 sp = sHand.position, fp = fHand.position; Quaternion sr = sHand.rotation, fr = fHand.rotation;
        // the support hand goes round the handguard towards the ground (about the bore): from under the rifle - which, rolled, is its
        // side towards the upper shoulder - the forearm ran out across the picture to the side edge, a span from the eye; from the
        // side nearer the ground it goes down under the rifle and out under the bottom edge, the nearest. The fingers go round with it.
        var mz = muzzle[w];
        if (mz && UrbanWrap != 0f)
        {
            var ax = holder[w].forward; var p0 = mz.position;
            var q1 = Quaternion.AngleAxis(UrbanWrap * uk, ax); var q2 = Quaternion.AngleAxis(-UrbanWrap * uk, ax);
            var q = Vector3.Dot(q1 * (sp - p0) - q2 * (sp - p0), ct.up) < 0 ? q1 : q2;
            sp = p0 + q * (sp - p0); sr = q * sr;
        }
        // the support shoulder low and back, behind the eye (the elbow then comes down behind the plane of the eye, out of the picture):
        // the whole body copy goes, both shoulders and the chest between them - the collar bone moved alone stretched the sleeve's
        // seam and its flag patch into a ribbon across the picture
        float reach = (Vector3.Distance(sUp.position, sEl.position) + Vector3.Distance(sEl.position, sHand.position)) * 0.96f;
        var want = ct.TransformPoint(new Vector3(side * UrbanShoulder.x, UrbanShoulder.y, UrbanShoulder.z));
        var v = want - sp; if (v.magnitude > reach) want = sp + v.normalized * reach;
        var move = (want - sUp.position) * uk;
        // ... the firing shoulder must still reach the grip after it
        float fReach = (Vector3.Distance(fUp.position, fEl.position) + Vector3.Distance(fEl.position, fHand.position)) * 0.97f;
        for (int it = 0; it < 6 && Vector3.Distance(fUp.position + move, fp) > fReach; it++) move *= 0.8f;
        arms.position += move;
        var cur = sEl.position - (sUp.position + sp) * 0.5f;
        TwoBone(sUp, sEl, sHand, sp, Vector3.Slerp(cur.normalized, ct.TransformDirection(new Vector3(side * UrbanPole.x, UrbanPole.y, UrbanPole.z).normalized), uk));
        sHand.rotation = sr;
        // the firing elbow down to the ground under the grip; the hand back on the grip
        cur = fEl.position - (fUp.position + fp) * 0.5f;
        TwoBone(fUp, fEl, fHand, fp, Vector3.Slerp(cur.normalized, Vector3.down, uk));
        fHand.rotation = fr;
        UrbanArmsMoved = move.magnitude; UrbanHandsOff = Mathf.Max(Vector3.Distance(sHand.position, sp), Vector3.Distance(fHand.position, fp));
    }
    public static float UrbanArmsMoved, UrbanHandsOff;
    // (camera space, x to the support side; found by sweeps in PostureProbe, Dec 2026: the least of the picture covered - the support
    //  shoulder low and 15 cm behind the eye, the elbow down, the hand 70 deg round the handguard, the rifle 4 cm further out)
    public static Vector3 UrbanShoulder = new Vector3(0.08f, -0.12f, -0.15f), UrbanPole = new Vector3(0.3f, -1f, -0.3f);
    public static float UrbanReach = 0.04f, UrbanWrap = 70f;


    float urbanEdge = 1f;
    /// <summary>How much of the picture the arms cover (0..1): a 64 x 36 grid of rays from the gun camera against the two arms as
    /// capsules (upper arm, forearm, hand) - what the owner sees as "the forearm over the sight picture". For the probes.</summary>
    public float ArmCover()
    {
        var c = vmCam ? vmCam : cam; if (!c || !arms || !arms.gameObject.activeInHierarchy) return 0f;
        float sc = arms.lossyScale.x; int hit = 0, n = 0;
        var seg = new System.Collections.Generic.List<(Vector3 a, Vector3 b, float r)>();
        for (int h = 0; h < 2; h++)
        {
            if (!arm[h][0] || arm[h][0].localScale.x < 0.01f) continue;
            seg.Add((arm[h][0].position, arm[h][1].position, 0.05f * sc)); seg.Add((arm[h][1].position, arm[h][2].position, 0.042f * sc));
            if (midH[h]) seg.Add((arm[h][2].position, midH[h].position, 0.035f * sc));
        }
        for (int j = 0; j < 36; j++) for (int i = 0; i < 64; i++)
        {
            var ray = c.ViewportPointToRay(new Vector3((i + 0.5f) / 64f, (j + 0.5f) / 36f, 0)); n++;
            foreach (var s in seg) if (RaySeg(ray.origin, ray.direction, s.a, s.b, c.nearClipPlane, out float dd) && dd < s.r) { hit++; break; }
        }
        return n > 0 ? hit / (float)n : 0f;
    }
    /// <summary>For the probes: each arm's joints in the view's space (cm: x right, y up, z ahead) and what each piece covers.</summary>
    public string ArmParts()
    {
        var c = vmCam ? vmCam : cam; if (!c || !arms) return "-"; var ct = cam.transform; float sc = arms.lossyScale.x;
        var sb = new System.Text.StringBuilder(); string[] nm = { "upper", "fore", "hand" };
        int sa = WorkSide > 0 ? 1 : 0;
        for (int h = 0; h < 2; h++)
        {
            sb.Append(h == sa ? " SUPPORT" : " FIRING").Append(h == 0 ? "(R)" : "(L)");
            for (int i = 0; i < 3; i++) { var p = ct.InverseTransformPoint(arm[h][i].position) * 100f; sb.Append($" {(i == 0 ? "sh" : i == 1 ? "el" : "wr")}({p.x:F0},{p.y:F0},{p.z:F0})"); }
            for (int i = 0; i < 3; i++)
            {
                Vector3 a = arm[h][i].position, b = i < 2 ? arm[h][i + 1].position : midH[h] ? midH[h].position : a; float r = (i == 0 ? 0.05f : i == 1 ? 0.042f : 0.035f) * sc; int hit = 0;
                for (int j = 0; j < 36; j++) for (int k = 0; k < 64; k++) { var ray = c.ViewportPointToRay(new Vector3((k + 0.5f) / 64f, (j + 0.5f) / 36f, 0)); if (RaySeg(ray.origin, ray.direction, a, b, c.nearClipPlane, out float dd) && dd < r) hit++; }
                sb.Append($" {nm[i]} {hit * 100f / 2304f:F1}%");
            }
        }
        return sb.ToString();
    }
    public static int DebugHideArm = -1; bool debugHid;
    /// <summary>For the probes: which bones the arms' vertices in the picture hang on (the mesh baked as drawn), most first,
    /// with where their middle is in the view's space (cm).</summary>
    public string VisibleBones()
    {
        var c = vmCam ? vmCam : cam; if (!c || !arms) return "-"; var ct = cam.transform;
        var cnt = new System.Collections.Generic.Dictionary<string, (int n, Vector3 sum)>(); var m = new Mesh(); int all = 0;
        foreach (var smr in arms.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!smr.enabled || !smr.gameObject.activeInHierarchy || !smr.sharedMesh) continue;
            smr.BakeMesh(m, true); var v = m.vertices; var bw = smr.sharedMesh.boneWeights; var bones = smr.bones; var t = smr.transform;
            var mx = Matrix4x4.TRS(t.position, t.rotation, Vector3.one);
            for (int i = 0; i < v.Length; i++)
            {
                var wp = mx.MultiplyPoint3x4(v[i]); var vp = c.WorldToViewportPoint(wp);
                if (vp.z < c.nearClipPlane || vp.x < 0 || vp.x > 1 || vp.y < 0 || vp.y > 1) continue;
                string bn = i < bw.Length && bw[i].boneIndex0 < bones.Length && bones[bw[i].boneIndex0] ? smr.name + ":" + bones[bw[i].boneIndex0].name : smr.name;
                cnt.TryGetValue(bn, out var e0); cnt[bn] = (e0.n + 1, e0.sum + ct.InverseTransformPoint(wp)); all++;
            }
        }
        Object.Destroy(m);
        var sb = new System.Text.StringBuilder($" {all} vertices:");
        foreach (var kv in System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(cnt, k => k.Value.n), 8)) { var p = kv.Value.sum / kv.Value.n * 100f; sb.Append($" {kv.Key} {kv.Value.n} ({p.x:F0},{p.y:F0},{p.z:F0})"); }
        return sb.ToString();
    }
    static bool RaySeg(Vector3 o, Vector3 d, Vector3 a, Vector3 b, float tMin, out float dist)
    {
        // closest approach between the ray o + d t (t >= tMin, up to 4 m) and the segment a-b (Ericson, segment-segment)
        Vector3 p2 = o + d * 4f, d1 = d * 4f, d2 = b - a, r = o - a; float A = Vector3.Dot(d1, d1), Ee = Vector3.Dot(d2, d2), F = Vector3.Dot(d2, r);
        float s, t; float C = Vector3.Dot(d1, r), B = Vector3.Dot(d1, d2), den = A * Ee - B * B;
        s = den > 1e-9f ? Mathf.Clamp01((B * F - C * Ee) / den) : 0f;
        t = Ee > 1e-9f ? (B * s + F) / Ee : 0f;
        if (t < 0f) { t = 0f; s = Mathf.Clamp01(-C / A); } else if (t > 1f) { t = 1f; s = Mathf.Clamp01((B - C) / A); }
        var c1 = o + d1 * s; var c2 = a + d2 * t; dist = Vector3.Distance(c1, c2);
        return s * 4f >= tMin;
    }

    // ---------- arms: the soldier's own sleeves and gloves, holding the gun ----------
    // A copy of the player's body sits just under the camera, turned with it; head and legs are folded away,
    // the torso stays below the view. Each frame both arms are bent (two-bone IK) onto the weapon and every
    // finger is curled for what that hand is doing:
    //   firing hand   high on the pistol grip, three fingers and the thumb wrapped round it, the index
    //                 finger straight along the receiver until the rifle is on a target (trigger discipline)
    //   support hand  wrapped round the handguard from underneath, thumb forward along its side; during a
    //                 reload it is the working hand: open at the pouch, closed round a magazine, hooked
    //                 over the charging handle
    // Either hand can do either job: on the support-side shoulder (left corner) the roles swap.
    Transform arms;
    readonly Transform[][] arm = { new Transform[3], new Transform[3] };          // [0 right, 1 left][upper, lower, hand]
    readonly Quaternion[][] armRest = { new Quaternion[3], new Quaternion[3] };
    readonly Vector3[][] armRestPos = { new Vector3[3], new Vector3[3] };      // where the elbow and the wrist sit on their bones (a reach may stretch them)
    public static float SupportStretch, SupportReachFwd, SupportDrop, SupportShoulderBack, SupportBend = 20f, SupportWristAlign = 0f, SupportWristBack = 0f; readonly float[] supFrac = new float[2];      /* (0, 9 Dec 2026: at 0.5 the measured wrist bend ROSE 26-39 -> 41-47: the fingers stay on the wood, the hand turns away from them) */ readonly Vector3[] supFore = new Vector3[2];      // (SupportBend: the elbow's bend on the handguard, deg from straight)                                         // the last stretch of the support arm (1 = none), for the test
    readonly Transform[] midH = new Transform[2], idxH = new Transform[2], litH = new Transform[2];
    readonly Transform[][][] fing = new Transform[2][][];                          // [hand][index, middle, ring, little, thumb][3 joints]
    readonly Quaternion[][][] fingRest = new Quaternion[2][][];
    // each hand's fingers as a man's are: their own hinges and a hand's range (HandAnatomy; owner, 15 Dec 2026: the thumb
    // through the index finger, joints bent past what a hand can). Curl bends about the hinges (-hg 344 0: the old way);
    // the range held last each frame (ClampHands) is off until the holds lay the palm on the wood
    readonly HandAnatomy[] anat = new HandAnatomy[2];
    public static int AnatomyClamped; public static float AnatomyWorst;
    readonly Vector3[] gripR = new Vector3[Slots], gripL = new Vector3[Slots];
    const float ArmScale = 1.0f, HandScale = 1.0f, ArmSmooth = 0.1f;      // (9 Dec 2026, the owner: the arms and hands life size, in proportion - the 1.26 arm was a thick stick of sleeve at the bottom edge; what reach is short is found by the support shoulder's place)       // (8 Dec 2026: 0.93 made up for the glove's padding; with the hand drawn in to a hand's size (SoldierUniform.SlimHands) and seen a span from the eye it read 17 % too big)       // viewmodel arms a little long, as in every shooter; the bare hands kept to the forearm (Dec 2026, the defects log: 1.34 and 0.88 gave heavy forearms and small fists)
    [HideInInspector] public bool leftShoulder;            // rifle on the support-side shoulder (set by the weapon: left lean / X)
    float shoulderT = 1, trigT, lastFireT = -9;            // +1 strong side .. -1 support side
    public float ShoulderSide => shoulderT;

    struct Grip
    {
        public Vector3 wrist, pole; public Quaternion rot; public float i, m, r, l, t;
        public Vector3 pad; public float padW;          // where the pad of the index finger goes (trigger / along the frame), and how much
        public float bare;                              // a hand with nothing in it: fingers side by side, lightly cupped, the thumb along them (HandAnatomy.Together)
        public float ease;                              // a hand holding nothing (at the pouch, on its way): turned towards the line of its forearm past 45 deg of wrist
        public Wrap wrap; public float wrapW;           // the fingers laid round the real section of the grip / handguard, and how much
        public bool support;                            // the support hand's hold (the firing hand's when false)
        public Vector3 armLine;                         // the line the support arm comes in on, shoulder -> hand (zero: the hand's own line)
        public static Grip Mix(Grip a, Grip b, float k)
        {
            var g = new Grip
            {
                wrist = Vector3.Lerp(a.wrist, b.wrist, k), pole = Vector3.Lerp(a.pole, b.pole, k), rot = Quaternion.Slerp(a.rot, b.rot, k),
                bare = Mathf.Lerp(a.bare, b.bare, k), i = Mathf.Lerp(a.i, b.i, k), m = Mathf.Lerp(a.m, b.m, k), r = Mathf.Lerp(a.r, b.r, k), l = Mathf.Lerp(a.l, b.l, k), t = Mathf.Lerp(a.t, b.t, k),
                pad = a.padW > 0 && b.padW > 0 ? Vector3.Lerp(a.pad, b.pad, k) : a.padW > 0 ? a.pad : b.pad, padW = Mathf.Lerp(a.padW, b.padW, k),
                support = k < 0.5f ? a.support : b.support, ease = Mathf.Lerp(a.ease, b.ease, k)
            };
            // two different holds on one hand (changing shoulders): the fingers open on the way from one to the other
            if (a.wrapW > 0 && b.wrapW > 0) { g.wrap = k < 0.5f ? a.wrap : b.wrap; g.wrapW = Mathf.Lerp(a.wrapW, b.wrapW, k) * Mathf.Abs(1 - 2 * k); }
            else { g.wrap = a.wrapW > 0 ? a.wrap : b.wrap; g.wrapW = a.wrapW > 0 ? a.wrapW * (1 - k) : b.wrapW * k; }
            return g;
        }
    }

    // ---------- the hand closed round the real shape of what it holds ----------
    // A pistol grip or a handguard is not round: the AK's grip is an oval 24 mm across and 38 mm front to back,
    // raked back 24 degrees; its lower handguard is 44 x 38 mm. Each finger is laid round that oval - the oval
    // grown by half the thickness of a gloved finger - in its own plane square to the grip, bone after bone, each
    // bone reaching as far round the outline as its own length takes it, from its knuckle onward. The hand is first
    // put where the knuckle of its middle finger belongs (beside the grip, a finger's half-thickness off it), so
    // the palm lies against the grip and the fingers close on it instead of standing off it or going through it.
    struct Wrap
    {
        public Vector3 c, axis, ex;          // a point on the grip's centre line, its direction (towards the index finger), the first axis of its section
        public float ax, ey;                 // half the section along ex and along axis x ex (the finger's half thickness included)
        public Vector3 knuckle;              // where the middle finger's knuckle goes
        public int first;                    // the first finger wrapped (1: the index finger is on the trigger)
        public float stop;                   // how far round (radians, from the knuckle) a finger may go before it meets the palm / the gas tube
        public Vector3 thumbJoint, thumbTip; // the thumb's last joint and where its tip points
        public float press;                  // a finger that meets the stop presses in this far (fraction of the radius; 0 = 0.55; < 0: goes on straight)
        public Vector3 indexDir;             // with first = 1: where the index finger lies, straight (zero: left to its curl)
        public Vector3 line;                 // the grip's true centre line when 'axis' (the knuckle row) lies oblique to it (zero: the axis is the centre line)
    }

    public static string WrapDebug = "";
    // (for the tests, owner 16 Dec 2026: the firing thumb seen from his eye) where the thumb's joints are in the gun, how far its last
    // joint is from its place, how near it comes to the index finger, and whether the eye sees it past the gun and the hand
    readonly Vector3[] thumbAim = new Vector3[2];
    public string ThumbDebug(out Vector3 grip)
    {
        grip = Vector3.zero; int w = Shown; var gm = w >= 0 ? model[w] : null; if (!gm || fing[0] == null || fing[1] == null) return "-";
        grip = gm.TransformPoint(gripR[w]); var g0 = grip;
        int h = fing[1][4][2] && fing[0][4][2] && Vector3.Distance(fing[1][4][2].position, g0) < Vector3.Distance(fing[0][4][2].position, g0) ? 1 : 0;      // (the firing hand: the one on the grip)
        var th = fing[h][4]; if (!th[2]) return "-"; var tip = th[2].childCount > 0 ? th[2].GetChild(0).position : th[2].position + (th[2].position - th[1].position) * 0.9f;
        Vector3 L(Vector3 p) => gm.InverseTransformPoint(p) * 1000f;
        var sb = new System.Text.StringBuilder($"thumb in the gun (mm, x right, y up, z fwd): root {L(th[0].position):F0}, joint {L(th[1].position):F0}, last {L(th[2].position):F0}, tip {L(tip):F0}; last joint {Vector3.Distance(th[2].position, thumbAim[0]) * 1000f:F0} mm from its place {L(thumbAim[0]):F0}");
        if (anat[h] != null) sb.Append($"; to the index {anat[h].ThumbToIndex(out _, out _) * 1000f:F0} mm (touching 20.5); bends {anat[h].Bend(4, 0):F0}/{anat[h].Bend(4, 1):F0}/{anat[h].Bend(4, 2):F0}");
        sb.Append($"; hand {h}, settle opened it {setOpenN[h, 4, 0]}/{setOpenN[h, 4, 1]}/{setOpenN[h, 4, 2]} steps, learned {openAdd[Mathf.Max(0, w), 0, 4, 0]:F0}/{openAdd[Mathf.Max(0, w), 0, 4, 1]:F0}/{openAdd[Mathf.Max(0, w), 0, 4, 2]:F0} deg; wrap: {WrapDebug.Substring(Mathf.Max(0, WrapDebug.IndexOf("thumb joint")), Mathf.Min(40, WrapDebug.Length - Mathf.Max(0, WrapDebug.IndexOf("thumb joint"))))}");
        var vc = ViewCamera; if (vc)
        {
            int seen = 0; string at = "";
            foreach (var p in new[] { th[1].position, th[2].position, tip, (th[2].position + tip) * 0.5f })
            {
                var vp = vc.WorldToViewportPoint(p); if (vp.z <= 0 || vp.x < 0 || vp.x > 1 || vp.y < 0 || vp.y > 1) continue;
                var off = handCol[w] ? handCol[w].position : Vector3.zero; Vector3 a = gm.InverseTransformPoint(vc.transform.position) + off, b = gm.InverseTransformPoint(p) + off; var d = b - a; float len = d.magnitude;
                bool hid = handCol[w] && handColCount[w] > 0 && len > 1e-4f && handPhys.Raycast(a, d / len, len - 0.004f, ~0, QueryTriggerInteraction.Ignore);
                if (!hid) { seen++; at += $" ({vp.x:F2},{vp.y:F2})"; }
            }
            sb.Append($"; points of it the eye sees past the gun: {seen} of 4{at}");
            // every finger's tip and joints the eye sees in the upper part of the picture (over the bottom 35 %), past the gun
            string[] fn = { "index", "middle", "ring", "little", "thumb" }; var vis = new System.Text.StringBuilder();
            for (int hh = 0; hh < 2; hh++) for (int i = 0; i < 5; i++)
            {
                var f = fing[hh][i]; if (f == null || !f[2]) continue; var tp = f[2].childCount > 0 ? f[2].GetChild(0).position : f[2].position + (f[2].position - f[1].position) * 0.9f;
                foreach (var p in new[] { f[1].position, f[2].position, tp })
                {
                    var vp = vc.WorldToViewportPoint(p); if (vp.z <= 0 || vp.x < 0 || vp.x > 1 || vp.y < 0.35f || vp.y > 1) continue;
                    var off = handCol[w] ? handCol[w].position : Vector3.zero; Vector3 a = gm.InverseTransformPoint(vc.transform.position) + off, b = gm.InverseTransformPoint(p) + off; var d = b - a; float len = d.magnitude;
                    if (handCol[w] && handColCount[w] > 0 && len > 1e-4f && handPhys.Raycast(a, d / len, len - 0.004f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    vis.Append($" {(hh == h ? "firing" : "support")} {fn[i]} ({vp.x:F2},{vp.y:F2}) {L(p):F0}");
                }
            }
            sb.Append($"; fingers seen high in the picture:{(vis.Length > 0 ? vis.ToString() : " none")}");
        }
        return sb.ToString();
    }
    // (14 Dec 2026: the words above were written every frame - an interpolated line of eight numbers a finger, 0.05 ms of the
    //  0.56; only the tests read them, and they ask for them)
    public static bool WrapDebugOn;
    static readonly Quaternion[] keepBuf = new Quaternion[3];
    readonly Vector3[] twistBuf = new Vector3[3]; readonly float[] twistSum = new float[2]; readonly int[] twistN = new int[2];
    // lay the fingers (and the thumb) of hand h round the section; the result is blended with the plain curl by w
    void WrapFingers(int h, Wrap g, float w)
    {
        var fs = fing[h]; var hand = arm[h][2];
        Vector3 a = g.axis.normalized, ex = (g.ex - a * Vector3.Dot(g.ex, a)).normalized, ey = Vector3.Cross(a, ex);
        Vector3 aF = (midH[h].position - hand.position).normalized;
        void Aim(Transform bone, Vector3 from, Vector3 to) { if (from.sqrMagnitude > 1e-9f && to.sqrMagnitude > 1e-9f) bone.rotation = Quaternion.FromToRotation(from, to) * bone.rotation; }
        var dbg = WrapDebugOn ? new System.Text.StringBuilder() : null;
        if (g.first >= 1 && g.indexDir.sqrMagnitude > 0.5f && fs[0][0] && fs[0][1] && fs[0][2])
        {
            // the index finger laid straight along a line of the gun (the G36: forward along the handguard above the foregrip)
            var f0 = fs[0]; var keep0 = keepBuf; for (int j = 0; j < 3; j++) keep0[j] = f0[j].localRotation;
            for (int j = 0; j < 3; j++) f0[j].localRotation = fingRest[h][0][j];
            var d = g.indexDir.normalized;
            Aim(f0[0], f0[1].position - f0[0].position, d); Aim(f0[1], f0[2].position - f0[1].position, d);
            Aim(f0[2], f0[2].childCount > 0 ? f0[2].GetChild(0).position - f0[2].position : f0[2].position - f0[1].position, d);
            if (w < 0.999f) for (int j = 0; j < 3; j++) f0[j].localRotation = Quaternion.Slerp(keep0[j], f0[j].localRotation, w);
        }
        // (owner, 9 Dec 2026, from play, the left shoulder: "the thumb and the fist turned over" with the right hand on the
        //  handguard. The joints sat where the left hand's sit, mirrored, within a centimetre - but each finger was swung onto
        //  its place by the shortest turn from its rest, and the two hands are not modelled alike at rest: the right hand's
        //  fingers came round twisted about their own length, knuckles and nails turned, the fist read as upside down. Each
        //  finger bone now bends about the grip's own axis, the way a finger closing round a bar does)
        Vector3 across0 = (idxH[h].position - litH[h].position).normalized;
        var hinge = twistBuf;
        void Untwist(Transform b, Vector3 toChild, Vector3 hl)
        {
            var d = toChild.normalized; var hn = b.TransformDirection(hl);
            Vector3 h1 = hn - d * Vector3.Dot(hn, d), w1 = a - d * Vector3.Dot(a, d);
            if (h1.sqrMagnitude < 1e-4f || w1.sqrMagnitude < 1e-4f) return;
            if (Vector3.Dot(h1, w1) < 0) w1 = -w1;
            float ang = Vector3.SignedAngle(h1, w1, d); twistSum[h] += Mathf.Abs(ang); twistN[h]++;
            b.rotation = Quaternion.AngleAxis(ang, d) * b.rotation;
        }
        twistSum[h] = 0; twistN[h] = 0;
        // (15 Dec 2026: which way round was asked of each finger by the way it pointed out of its knuckle - with the fingers
        //  pointing straight at the handguard that came out differently finger to finger: on the AK the support hand's index
        //  and middle fingers went round one way and its ring and little fingers the other, knuckles -99 and +88. A hand's
        //  fingers all close toward its palm: the way is asked once, of the middle finger, by where it points AND where the
        //  palm faces. -hg 346 0: finger by finger as before)
        int handSgn = 0;
        if (HG(346, 1f) > 0.5f && (wrapLimit || settleW != Launcher))      // (not on the RPG's round in a reload: gripped round its warhead one way, fingers 20 mm in it; the AK's magazine wants it - its index tip 24 mm off a frame or two without)
        {
            var M = midH[h].position; var Cp = g.c + a * Vector3.Dot(M - g.c, a);
            if (g.line.sqrMagnitude > 0.5f) { float la = Vector3.Dot(g.line, a); if (Mathf.Abs(la) > 0.05f) Cp = g.c + g.line * (Vector3.Dot(M - g.c, a) / la); }
            var v = M - Cp; float t = Mathf.Atan2(Vector3.Dot(v, ey) / g.ey, Vector3.Dot(v, ex) / g.ax);
            var T = (ex * (-Mathf.Sin(t) * g.ax) + ey * (Mathf.Cos(t) * g.ey));
            var palmOut = Vector3.Cross(aF, across0).normalized * (h == 0 ? 1 : -1);
            handSgn = Vector3.Dot(T, aF + palmOut) >= 0 ? 1 : -1;
        }
        for (int i = g.first; i < 4; i++)
        {
            var f = fs[i]; if (!f[0] || !f[1] || !f[2]) continue;
            var keep = keepBuf; for (int j = 0; j < 3; j++) keep[j] = f[j].localRotation;
            for (int j = 0; j < 3; j++) f[j].localRotation = fingRest[h][i][j];
            for (int j = 0; j < 3; j++) hinge[j] = f[j].InverseTransformDirection(across0);
            Vector3 M = f[0].position, Cp = g.c + a * Vector3.Dot(M - g.c, a);
            // (an oblique section: the finger's plane is square to the knuckle row, its centre is where that plane cuts the grip's own centre line)
            if (g.line.sqrMagnitude > 0.5f) { float la = Vector3.Dot(g.line, a); if (Mathf.Abs(la) > 0.05f) Cp = g.c + g.line * (Vector3.Dot(M - g.c, a) / la); }
            Vector3 P(float t) => Cp + ex * (Mathf.Cos(t) * g.ax) + ey * (Mathf.Sin(t) * g.ey);
            var v = M - Cp; float t0 = Mathf.Atan2(Vector3.Dot(v, ey) / g.ey, Vector3.Dot(v, ex) / g.ax);
            // which way round: the way the finger points out of the knuckle
            float sgn = handSgn != 0 ? handSgn : Vector3.Dot(P(t0 + 0.2f) - P(t0 - 0.2f), aF) >= 0 ? 1 : -1;
            float L1 = Vector3.Distance(f[0].position, f[1].position), L2 = Vector3.Distance(f[1].position, f[2].position);
            float L3 = f[2].childCount > 0 ? Vector3.Distance(f[2].position, f[2].GetChild(0).position) : L2 * 0.9f;
            // walk round the outline until the chord from 'from' is as long as the bone
            // (14 Dec 2026: in steps of 0.04 rad and then halved four times, not 400 steps of 0.01 - the same place to 0.0025 rad,
            //  up to 2,400 points of the outline a frame before)
            float Walk(Vector3 from, float t, float len)
            {
                float lim = t0 + sgn * g.stop, l2 = len * len;
                for (int s = 0; s < 100; s++)
                {
                    float tn = t + sgn * 0.04f;
                    if ((tn - lim) * sgn > 0) { if ((P(lim) - from).sqrMagnitude < l2) return lim; tn = lim; }
                    if ((P(tn) - from).sqrMagnitude >= l2)
                    {
                        float lo = t, hi = tn;
                        for (int b = 0; b < 4; b++) { float mid = (lo + hi) * 0.5f; if ((P(mid) - from).sqrMagnitude >= l2) hi = mid; else lo = mid; }
                        return hi;
                    }
                    t = tn;
                }
                return t;
            }
            float lim = t0 + sgn * g.stop;
            float t1 = Walk(M, t0, L1), t2 = Walk(P(t1), t1, L2 * 1.04f), t3 = Walk(P(t2), t2, L3 * 1.08f);     // a hard grip: the glove's padding squeezed flat
            // a finger longer than the room it has round the outline (it would reach past the gas tube, or into the
            // palm) does not go on straight: what is left of it curls in and presses on the wood
            // (press < 0: it goes on straight from the stop instead, along the line the outline had there - off the
            // lower handguard and onto the side of the upper one, never into the wood)
            float press = g.press > 0 ? g.press : 0.55f; bool straightOn = g.press < 0, foldBack = g.press < -1.5f;      // (-2: what is left of the finger past the stop folds back under, toward the palm - a loose fist under the wood, nothing out to the side)
            Vector3 Tan() => (P(lim + sgn * 0.01f) - P(lim)).normalized;
            bool past = false;          // the first bone to meet the stop is aimed AT it (its chord leaves the wood there); the ones after it go on straight
            Vector3 Q(Vector3 from, float t, float len)
            {
                if (Mathf.Abs(t - lim) >= 1e-4f) return P(t);
                if (!straightOn) return Cp + (P(t) - Cp) * press;
                if (!past) { past = true; return P(lim); }
                if (foldBack) return from - Tan() * len;      // (back the way the outline was going at the stop: from the far-bottom corner that is down and toward the near side, under the wood)
                return from + Tan() * len;
            }
            bool untw = HG(118, 0f) > 0.5f;      // (off: with it on the settle below never came clean and ran in full every frame, 0.5 -> 1.9 ms; the turned hand in play was the close-quarters pull-back, see Pose)
            Aim(f[0], f[1].position - f[0].position, Q(M, t1, L1) - M); if (untw) Untwist(f[0], f[1].position - f[0].position, hinge[0]);
            Aim(f[1], f[2].position - f[1].position, Q(f[1].position, t2, L2) - f[1].position); if (untw) Untwist(f[1], f[2].position - f[1].position, hinge[1]);
            var tipNow = f[2].childCount > 0 ? f[2].GetChild(0).position - f[2].position : f[2].position - f[1].position;
            Aim(f[2], tipNow, Q(f[2].position, t3, L3) - f[2].position);
            if (untw) Untwist(f[2], f[2].childCount > 0 ? f[2].GetChild(0).position - f[2].position : f[2].position - f[1].position, hinge[2]);
            // (15 Dec 2026: each finger to a hand's range as it is laid round - where the room round the wood ran out the last
            //  bones folded back the way they came, the M4's support little finger 170/124/111 deg. Settle then finds the wood
            //  within the range. -hg 349 0: off)
            if (wrapLimit && anat[h] != null && HG(349, 1f) > 0.5f) anat[h].ClampFinger(i);
            if (w < 0.999f) for (int j = 0; j < 3; j++) f[j].localRotation = Quaternion.Slerp(keep[j], f[j].localRotation, w);
            if (dbg == null) continue;
            var j2 = model[Shown] ? model[Shown].InverseTransformPoint(f[1].position) * 1000 : Vector3.zero;
            dbg.Append($"f{i} joint 2 at ({j2.x:F0}, {j2.y:F0}, {j2.z:F0}) mm, {(t3 - t0) * sgn * Mathf.Rad2Deg:F0} deg round, bones {L1 * 1000:F0}/{L2 * 1000:F0}/{L3 * 1000:F0} mm (knuckle {(v.magnitude - Mathf.Sqrt(Mathf.Pow(Mathf.Cos(t0) * g.ax, 2) + Mathf.Pow(Mathf.Sin(t0) * g.ey, 2))) * 1000:F0} mm off); ");
        }
        // the thumb: its last joint to its place, the tip on the line given; never further than it reaches
        var th = fs[4];
        if (th[0] && th[1] && th[2])
        {
            var keep = keepBuf; for (int j = 0; j < 3; j++) keep[j] = th[j].localRotation;
            for (int j = 0; j < 3; j++) th[j].localRotation = fingRest[h][4][j];
            Vector3 joint = g.thumbJoint, tip = g.thumbTip;
            float reach = (Vector3.Distance(th[0].position, th[1].position) + Vector3.Distance(th[1].position, th[2].position)) * 0.97f;
            var tj = joint - th[0].position;
            if (tj.magnitude > reach && g.line.sqrMagnitude > 0.5f)
            {
                // (owner, 9 Dec 2026, the left shoulder: "the support hand shows turned over". The thumb's place lay out of
                //  its reach, and pulled straight at it the thumb stood up beside the wood - a thumb up and the back of the hand
                //  to the eye read as a hand upside down, on both shoulders. Its place now slides back along the bore until the
                //  thumb reaches it: the thumb lies forward along the near side, as the hold asks, only shorter)
                Vector3 L = g.line.normalized, r0 = joint - th[0].position;
                float bq = Vector3.Dot(r0, L), cq = r0.sqrMagnitude - reach * reach, disc = bq * bq - cq;
                // (15 Dec 2026, the trembling thumb: where the bore never came within reach the place was not slid at all, and
                //  where it just did it was slid all the way to it - centimetres apart, the least sway of the hand choosing between
                //  them frame by frame. Out of reach it now slides to the point of the line nearest the thumb's root, which is where
                //  the slide comes to as the line comes within reach: one place, moving smoothly. -hg 355 0: as before)
                bool smooth = HG(355, 1f) > 0.5f;
                if (disc >= 0f || smooth) { float back = disc >= 0f ? bq - Mathf.Sqrt(disc) : bq; if (back > 0f) { joint -= L * back; tip -= L * back; } }
                tj = joint - th[0].position;
            }
            float overTh = tj.magnitude - reach;
            if (overTh > 0f) joint = th[0].position + tj.normalized * reach;
            // ... but outside the grip
            // (15 Dec 2026, the trembling thumb, found frame by frame: slid back along the bore the place comes to exactly the
            //  thumb's reach, and whether it was "out of reach" was the last digit of the sum - one frame it was, and was then
            //  pushed out of the wood onto its side; the next it was not, and stayed inside it: the thumb snapped between the two,
            //  90-150 deg, on a frame in two. Pushed out always, the support thumb stood 28 mm off the handguard. The push now
            //  grows from nothing at the edge of the thumb's reach to all of it a centimetre beyond. -hg 356 0: all or nothing as before)
            float pushTh = HG(356, 1f) > 0.5f ? Mathf.Clamp01(overTh / 0.01f) : overTh > 0f ? 1f : 0f;
            if (pushTh > 0f)
            {
                var ax0 = g.c + a * Vector3.Dot(joint - g.c, a); var off = joint - ax0;
                float ox = Vector3.Dot(off, ex) / g.ax, oy = Vector3.Dot(off, ey) / g.ey, e = Mathf.Sqrt(ox * ox + oy * oy);
                if (e < 1f && e > 1e-4f) joint = Vector3.Lerp(joint, ax0 + off / e, pushTh);
            }
            var palm = Vector3.Cross(aF, (idxH[h].position - litH[h].position).normalized) * (h == 0 ? 1 : -1);
            // (owner, 15 Dec 2026: "the fingers tremble on what they hold - the support hand on the handguard while firing". It was
            //  the support thumb: the way its middle joint is to bend (off the palm, a little along the grip) lay nearly along the
            //  line from its root to its place, what was left of it square to that line was a few hundredths long and turned over
            //  with the least sway of the hand - the whole thumb flicked 90-150 deg between two shapes on a frame in two, held
            //  still or firing. Where that is weak the side the joint went last time is kept - in the hand's own frame, so it
            //  turns with the hand. -hg 354 0: as before)
            var pole = -palm + a * 0.3f;
            // (owner, 15 Dec 2026, his shots: "the thumb, right and left, must never point up nor go into the stock or the grip -
            //  it closes the grip with the last three fingers". The thumb's middle joint was bent where the palm's general facing
            //  sent it, and on the pistol grip that was the wrong side: bent BACK 70-87 deg, leaning 50-59, the thumb standing up
            //  off the grip. It now bends the way its own joint bends (HandAnatomy's hinge): the joint stands out on the back of
            //  the thumb and the thumb closes toward the palm, in its own plane. -hg 358 0: as before)
            if (anat[h] != null && HG(358, 1f) > 0.5f)
            {
                var dors = -Vector3.Cross(anat[h].Hinge(4, 1), (th[2].position - th[1].position).normalized);
                if (dors.sqrMagnitude > 1e-6f) pole = dors.normalized;
            }
            if (HG(354, 1f) > 0.5f)
            {
                var dir = (joint - th[0].position).normalized; var perp = pole - dir * Vector3.Dot(pole, dir);
                float strength = perp.magnitude / Mathf.Max(1e-4f, pole.magnitude);
                if (thumbSideSet[h])
                {
                    var was = hand.TransformDirection(thumbSide[h]); was -= dir * Vector3.Dot(was, dir);
                    // weak: the last side; between 0.25 and 0.5 a blend to the asked one; strong: as asked
                    float k = Mathf.Clamp01((strength - 0.25f) / 0.25f);
                    if (was.sqrMagnitude > 1e-6f) perp = Vector3.Slerp(was.normalized, perp.sqrMagnitude > 1e-8f ? perp.normalized : was.normalized, k);
                }
                if (perp.sqrMagnitude > 1e-8f) { thumbSide[h] = hand.InverseTransformDirection(perp.normalized); thumbSideSet[h] = true; pole = perp.normalized; }
            }
            TwoBone(th[0], th[1], th[2], joint, pole);
            ThumbPlane(h, th, joint);
            var tdir = th[2].childCount > 0 ? th[2].GetChild(0).position - th[2].position : th[2].position - th[1].position;
            Aim(th[2], tdir, tip - th[2].position);
            if (w < 0.999f) for (int j = 0; j < 3; j++) th[j].localRotation = Quaternion.Slerp(keep[j], th[j].localRotation, w);
            dbg?.Append($"thumb joint {Vector3.Distance(th[2].position, g.thumbJoint) * 1000:F0} mm from its place; fingers untwisted {(twistN[h] > 0 ? twistSum[h] / twistN[h] : 0):F0} deg a bone");
        }
        if (dbg == null) return;
        if (h == 0 || WrapDebug.Length > 600) WrapDebug = "";
        WrapDebug += (h == 0 ? "firing hand: " : " | support hand: ") + dbg;
    }
    // a hand's attitude from two things you can see on it: where the fingers point and the knuckle line (little -> index)
    static Quaternion Basis(Vector3 fingers, Vector3 across) { var f = fingers.normalized; return Quaternion.LookRotation(f, Vector3.Cross(f, across.normalized)); }

    /// <summary>A copy of the first-person arms as built here (the soldier's own sleeves and gloves), for a hand posed
    /// by someone else - MountedGun's fist on the cab roof. Inactive; the right arm folded away. 'left': upper arm,
    /// forearm, hand, with their rest rotations; 'fingers': the left hand's [index, middle, ring, little, thumb][3 joints].
    /// The arms here are not touched.</summary>
    public GameObject CopyArms(out Transform[] left, out Quaternion[] leftRest, out Transform[][] fingers)
    {
        left = null; leftRest = null; fingers = null;
        if (!arms || !arm[1][0] || !arm[1][2]) return null;
        var go = Instantiate(arms.gameObject); go.SetActive(false); go.name = "Cab fist arms";
        go.transform.localScale = arms.lossyScale;
        foreach (var rr in go.GetComponentsInChildren<Renderer>(true)) rr.gameObject.layer = HeroLight.Layer;      // (a hand on a cab roof is in the world: the world camera draws it, not the gun's)
        Transform Map(Transform t)
        {
            if (!t) return null;
            var path = t.name; for (var p = t.parent; p && p != arms; p = p.parent) path = p.name + "/" + path;
            return go.transform.Find(path);
        }
        left = new[] { Map(arm[1][0]), Map(arm[1][1]), Map(arm[1][2]) };
        if (!left[0] || !left[1] || !left[2]) { Destroy(go); left = null; return null; }
        leftRest = (Quaternion[])armRest[1].Clone();
        fingers = new Transform[5][];
        for (int i = 0; i < 5; i++)
        {
            fingers[i] = fing[1] != null && fing[1][i] != null ? System.Array.ConvertAll(fing[1][i], Map) : new Transform[3];
            for (int j = 0; j < 3; j++) if (fingers[i][j] && fingRest[1] != null && fingRest[1][i] != null) fingers[i][j].localRotation = fingRest[1][i][j];     // the hand open as modelled, not round the handguard
        }
        var ru = Map(arm[0][0]); if (ru) ru.localScale = Vector3.one * 0.001f;
        return go;
    }

    /// <summary>The first-person arms put into the uniform he has on now (SoldierUniform.DressPlayer).</summary>
    public void Redress() { if (!arms) return; FirstPersonBody.Dress(arms.gameObject); ArmsWear = SoldierUniform.Worn(arms.gameObject); ToneArms(); }
    // his forearms and fingers in first person in his face's tone (CharacterHeads; the arms are a copy of the body)
    void ToneArms() { if (arms) foreach (var r in arms.GetComponentsInChildren<SkinnedMeshRenderer>(true)) CharacterHeads.ToneOn(r, CharacterRoster.Current.head); }

    public void BuildArms(Animator src)
    {
        if (!src || !root) return;
        // the arms seen here are a copy of the soldier's own body (bare hands, as on him)
        var go = Instantiate(src.gameObject, root, true); go.name = "FP Arms";
        // the sleeves and gloves in his hands are his body's (owner, Dec 2026: the copy was made before the body was
        // dressed, so first person showed the model's urban-grey sleeves and black gloves on a man in desert camouflage)
        // (the hero in his Meshy body: these arms wear the old body, whose hands can hold a gun - FirstPersonBody)
        FirstPersonBody.Apply(go);
        FirstPersonBody.Dress(go); ArmsWear = SoldierUniform.Worn(go);
        foreach (var hr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (hr.name.StartsWith("Head ")) Destroy(hr.gameObject); else CharacterHeads.ToneOn(hr, CharacterRoster.Current.head);          // (a head worn on the body is not in front of the lens; the arms in his face's tone)
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
            if (t && (t.name == "Rifle" || t.name == "Sniper" || t.name == "Knife" || t.name == "Launcher" || t.name == "PKM" || t.name == "RPG pack" || t.name == "Vest kit" || t.name == "Collar")) { t.gameObject.SetActive(false); Destroy(t.gameObject); }
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
        var a = go.GetComponent<Animator>(); if (!a) { Destroy(go); return; }
        Transform B(HumanBodyBones b) => a.GetBoneTransform(b);
        arm[0][0] = B(HumanBodyBones.RightUpperArm); arm[0][1] = B(HumanBodyBones.RightLowerArm); arm[0][2] = B(HumanBodyBones.RightHand);
        arm[1][0] = B(HumanBodyBones.LeftUpperArm); arm[1][1] = B(HumanBodyBones.LeftLowerArm); arm[1][2] = B(HumanBodyBones.LeftHand);
        midH[0] = B(HumanBodyBones.RightMiddleProximal); idxH[0] = B(HumanBodyBones.RightIndexProximal); litH[0] = B(HumanBodyBones.RightLittleProximal);
        midH[1] = B(HumanBodyBones.LeftMiddleProximal); idxH[1] = B(HumanBodyBones.LeftIndexProximal); litH[1] = B(HumanBodyBones.LeftLittleProximal);
        if (!arm[0][0] || !arm[0][2] || !arm[1][0] || !arm[1][2]) { Destroy(go); return; }
        // fold away what the camera must not see
        foreach (var b in new[] { HumanBodyBones.Neck, HumanBodyBones.Head, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg })
        { var t = B(b); if (t) t.localScale = Vector3.one * 0.001f; }
        TorsoCutTris = CutTorso(go, arm[0][0], arm[1][0]);
        var fb = new[] {
            new[] { new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
                    new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
                    new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
                    new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal },
                    new[] { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal } },
            new[] { new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal },
                    new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
                    new[] { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal },
                    new[] { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal },
                    new[] { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal } } };
        for (int h = 0; h < 2; h++)
        {
            fing[h] = new Transform[5][]; fingRest[h] = new Quaternion[5][];
            for (int i = 0; i < 5; i++)
            {
                fing[h][i] = System.Array.ConvertAll(fb[h][i], B); fingRest[h][i] = new Quaternion[3];
                for (int j = 0; j < 3; j++) if (fing[h][i][j]) fingRest[h][i][j] = fing[h][i][j].localRotation;
            }
        }
        for (int h = 0; h < 2; h++) anat[h] = arm[h][2] ? HandAnatomy.Of(arm[h][2], fing[h], h == 1, a.avatar) : null;
        a.enabled = false;
        for (int h = 0; h < 2; h++) for (int i = 0; i < 3; i++) { armRest[h][i] = arm[h][i].localRotation; armRestPos[h][i] = arm[h][i].localPosition; }
        var ml = new System.Collections.Generic.List<Material>(); var bl = new System.Collections.Generic.List<Color>(); int nr = 0;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            if (r is SkinnedMeshRenderer sk) sk.updateWhenOffscreen = true;
            r.gameObject.layer = ArmsLayer; nr++;      // (their own layer, drawn by the gun's camera - see ViewFov; the body's lights do not reach them)
            foreach (var m in r.materials)                    // (the copy's own: the body's are not touched)
            {
                if (m && m.HasProperty(BaseColorId) && !ml.Contains(m)) { ml.Add(m); bl.Add(m.GetColor(BaseColorId)); }
                // (a span from the eye with the fill close by, skin and sleeve at 0.2 still threw a wet highlight down the
                // back of the hand - the 'plastic sausage' fingers; dry skin and cotton up close sit near 0.1)
                if (m && m.HasProperty("_Smoothness") && m.GetFloat("_Smoothness") > ArmSmooth) m.SetFloat("_Smoothness", ArmSmooth);
            }
        }
        armM = ml.ToArray(); armBase = bl.ToArray(); armShadeSet = -1f; armRenderers = nr;
        if (!armFill && !System.Environment.CommandLine.Contains("-noarmfill"))      // (the switch: to time a frame without it)
        {
            var lg = new GameObject("FP arms fill"); lg.transform.SetParent(root, false);
            armFill = lg.AddComponent<Light>(); armFill.type = LightType.Point; armFill.range = FillDist + 1.2f; armFill.shadows = LightShadows.None;
            armFill.cullingMask = 1 << ArmsLayer; armFill.renderMode = LightRenderMode.ForcePixel; armFill.intensity = 0f;
        }
        go.transform.localScale *= ArmScale;
        arm[0][2].localScale = arm[1][2].localScale = Vector3.one * HandScale;
        arms = go.transform;
        // where the hands go on each weapon (gun space)
        bool realAK = GunFactory.RealAK, realSn = GunFactory.Find(model[Sniper], "steel") != null;
        gripR[AK] = realAK ? new Vector3(0, -0.045f, -0.01f) : new Vector3(0, -0.05f, -0.09f);
        gripL[AK] = realAK ? new Vector3(0, 0.035f, 0.31f) : new Vector3(0, 0.01f, 0.3f);
        gripR[Sniper] = realSn ? new Vector3(0, -0.05f, 0.0f) : new Vector3(0, -0.055f, -0.104f);     // the SVD's grip: thinner and raked back (GunFactorySvd)
        var gl = GunFactory.Find(model[Sniper], "GripL");
        gripL[Sniper] = gl ? model[Sniper].InverseTransformPoint(gl.position) : new Vector3(0, -0.01f, 0.25f);
        svdWrap = gl && GunFactory.Find(model[Sniper], "svd handguard");          // our own SVD: its round handguard is known
        gripR[Knife] = new Vector3(0, 0, -0.005f);
        gripR[Launcher] = RpgModel.GripR; gripL[Launcher] = RpgModel.GripL;
        var pgr = GunFactory.Find(model[PKM], "GripR");                     // the M249's grip sits further forward than the PKM's
        gripR[PKM] = pgr ? model[PKM].InverseTransformPoint(pgr.position) : new Vector3(0, -0.05f, -0.09f);
        var pgl = GunFactory.Find(model[PKM], "GripL");
        gripL[PKM] = pgl ? model[PKM].InverseTransformPoint(pgl.position) : new Vector3(0, 0f, 0.31f);
    }

    // a hand with nothing left in it: fallen to the side, fingers half open, swinging to rest (side +1 = the right arm)
    Grip Limp(float side, float since)
    {
        var ct = cam.transform; float sw = Mathf.Exp(-Mathf.Max(0, since) * 2.2f) * Mathf.Sin(Mathf.Max(0, since) * 7f) * 0.05f;
        return new Grip
        {
            wrist = ct.TransformPoint(new Vector3(0.3f * side, -0.6f, 0.16f + sw)), pole = -ct.forward * 0.6f + ct.right * side * 0.5f - ct.up * 0.3f,
            rot = Basis(-ct.up * 0.95f + ct.forward * 0.25f, ct.forward * 0.6f - ct.right * side * 0.6f), i = 0.34f, m = 0.40f, r = 0.46f, l = 0.52f, t = 0.12f, bare = 1f
        };
    }

    // the firing hand: s = +1 it is the right hand (rifle in the right shoulder), -1 the left
    Grip Firing(int w, float s)
    {
        var gm = model[w]; var ct = cam.transform; Vector3 f = gm.forward, u = gm.up, rs = gm.right * s;
        Vector3 fingers = f * 0.85f - rs * 0.35f, across = u * 0.9f + f * 0.25f;
        // Trigger finger. Off the trigger it lies straight along the frame above the trigger guard. On it,
        // only the pad of the first joint (the fingertip pad, between the tip and the first crease) touches
        // the trigger - never the middle of the finger: that is what lets the trigger come straight back
        // without pushing the muzzle sideways. Both are points on the rifle the fingertip is taken to.
        var g0 = gm.TransformPoint(gripR[w]);
        var onFrame = g0 + f * 0.088f + u * 0.076f + rs * 0.019f;         // on the receiver, above the trigger guard
        var onTrigger = g0 + f * 0.07f + u * 0.06f - rs * 0.003f;         // the face of the trigger blade, inside the guard
        // (owner, 9 Dec 2026: the two points measured on each gun's own trigger and receiver, not one offset from the grip for
        //  all - on the M249 the grip's offset put the pad 3 cm over the blade. Off the factories: the SVD's blade z -30..-34,
        //  y -4..-25; the PKM's z -14..-17.5, y -8..-31; the M249's the same 55 mm forward. The frame point: on the receiver
        //  side a finger's width over the guard, the finger lying straight along it - the register of trigger discipline)
        // the finger's way from the frame to the blade goes round the OUTSIDE of the guard, not through its metal: at 0.45 of the way it
        // is at guardClear, a finger's width out to the side and a little under the frame point (owner, 9 Dec 2026)
        int fa = s > 0 ? 0 : 1; Vector3 foreRaw = arm[fa][1] && arm[fa][2] ? (arm[fa][2].position - arm[fa][1].position).normalized : Vector3.zero;
        if (foreRaw.sqrMagnitude > 0.5f) fireFore[fa] = fireFore[fa].sqrMagnitude > 0.5f ? Vector3.Slerp(fireFore[fa], foreRaw, 0.25f) : foreRaw;      // (damped: the hand's line moves the wrist, the wrist the forearm)
        Vector3 foreNow = fireFore[fa];
        Vector3 Arc(Vector3 a0, Vector3 a1) { float t = Mathf.SmoothStep(0, 1, trigT); var gc = Vector3.Lerp(a0, a1, 0.45f) + rs * 0.014f - u * 0.006f; var c = (gc - a0 * (0.55f * 0.55f) - a1 * (0.45f * 0.45f)) / (2 * 0.45f * 0.55f); return Vector3.Lerp(Vector3.Lerp(a0, c, t), Vector3.Lerp(c, a1, t), t); }
        // (owner, 9 Dec 2026: "the wrist on the grip broken 90 deg: the metacarpals square to the grip while the forearm comes up from
        //  below". The hand's line is turned toward the forearm's - FireWristAlign of the way - about the grip; the knuckles stay round
        //  the grip, laid by the wrap, and the wrist straightens)
        Vector3 AlongArm(Vector3 mc0) { if (foreNow.sqrMagnitude < 0.5f || Vector3.Dot(mc0.normalized, foreNow) < -0.2f) return mc0; return Vector3.Slerp(mc0.normalized, foreNow, HG(306, FireWristAlign)); }
        if (w == Sniper) { onTrigger = gm.TransformPoint(new Vector3(0, -0.015f, -0.0315f)); onFrame = gm.TransformPoint(new Vector3(0, 0.014f, -0.018f)) + rs * 0.0235f; }
        else if (w == PKM)
        {
            var gr = GunFactory.GpmgInfo(mgKind).GripRV;
            onTrigger = gm.TransformPoint(new Vector3(0f, gr.y + 0.050f, gr.z + 0.060f));
            onFrame = gm.TransformPoint(new Vector3(0f, gr.y + 0.082f, gr.z + 0.072f)) + rs * 0.027f;
        }
        if (w == Sniper)
        {
            // THE SVD'S THUMBHOLE STOCK (GunFactorySvd, traced off the owner's photographs): the grip is the front post of
            // the skeleton stock - 36 mm across, from its front edge at (y 0, z -66) down to the heel at (-80, -100), its
            // back edge the front of the thumbhole (z -137 at the top, -156 at y -40): about 72 mm front to back, raked back
            // 23 deg. The hole behind it is 46 mm tall (y -47..+13) and 120 mm long. The hand as on a thumbhole stock: high,
            // the web under the tang, the knuckle of the middle finger under the trigger guard, three fingers round the front
            // of the post and up its far side; the THUMB goes through the hole - over the post's back edge at the height of
            // the hole's middle and down the far side of the post, its tip pointing back and down. Nothing of it crosses the
            // wood: the hole is 46 mm tall and the thumb 20 mm thick, laid through its middle. Settle lays the fingers on
            // the wood's own surface after this.
            Vector3 ga = u * 0.920f + f * 0.391f, gd = f * 0.920f - u * 0.391f;
            Vector3 A(float k) => gm.TransformPoint(new Vector3(0, -0.040f, -0.1185f)) + ga * k;
            var wr = new Wrap
            {
                c = A(0), axis = ga, ex = gd, ax = 0.036f + 0.0072f, ey = 0.018f + 0.0072f,
                knuckle = A(0.012f) + rs * (0.018f + 0.0085f) + gd * 0.012f, first = 1, stop = 4.1f,
                thumbJoint = gm.TransformPoint(new Vector3(0, -0.014f, -0.186f)) - rs * 0.013f,     // through the hole, on the far side behind the post
            };
            wr.thumbTip = wr.thumbJoint - gd * 0.020f - ga * 0.012f - rs * 0.004f;                    // lying down the far side, pointing back and down
            Vector3 mc = AlongArm(gd * 0.95f - rs * 0.18f);
            return new Grip
            {
                wrist = wr.knuckle - mc.normalized * 0.08f, rot = Basis(mc, ga), pole = -ct.up + ct.right * 0.7f * s - ct.forward * 0.2f,
                i = 0.05f, pad = Arc(onFrame, onTrigger), padW = 1, wrap = wr, wrapW = 1
            };
        }
        if (w == PKM)
        {
            // Unified firing-hand wrap for ALL 5 real Meshy GPMGs (PKM, M249 SAW, HK MG5, M240B, PKP) on both Right & Left shoulders:
            // anchored directly to each gun's measured GripR center (z = -0.075, measured gripR.y).
            var gr = GunFactory.GpmgInfo(mgKind).GripRV;
            Vector3 ga = u * 0.975f + f * 0.222f, gd = f * 0.975f - u * 0.222f;
            Vector3 PA(float k) => gm.TransformPoint(new Vector3(0f, gr.y + 0.014f, gr.z - 0.008f)) + ga * k;
            var wr = new Wrap
            {
                c = PA(0), axis = ga, ex = gd, ax = 0.030f + 0.0072f, ey = 0.017f + 0.0072f,
                knuckle = PA(0.016f) + rs * (0.017f + 0.0085f) + gd * 0.010f, first = 1, stop = 4.1f,
                thumbJoint = PA(0.038f) - rs * (0.017f + 0.0085f) + gd * 0.002f,
            };
            wr.thumbTip = wr.thumbJoint + gd * 0.022f - ga * 0.014f + rs * 0.003f;
            Vector3 mc = AlongArm(gd * 0.95f - rs * 0.18f);
            return new Grip
            {
                wrist = wr.knuckle - mc.normalized * 0.08f, rot = Basis(mc, ga), pole = -ct.up + ct.right * 0.7f * s - ct.forward * 0.2f,
                i = 0.05f, pad = Arc(onFrame, onTrigger), padW = 1, wrap = wr, wrapW = 1
            };
        }
        if (w == AK && GunFactory.RealAK)
        {
            // The AK's pistol grip, as measured off the rifle: centre line through (0, -60, 0) mm raked back 24 deg,
            // 38 mm front to back and 24 mm across. The hand high on it, the web of the hand up under the tang and
            // the knuckle of the middle finger just under the trigger guard on the firing side; middle, ring and
            // little fingers round the front and up the far side; the thumb round the back of the grip and down its
            // far side towards the middle finger - a full, hard grip (owner's photo); the index finger on its own,
            // along the frame or with its pad on the trigger.
            // The AK-74's grip, measured off its model the same way: centre line through (0, -60, 1.5) mm raked back
            // 16 deg, 40 mm front to back and 26 mm across - deeper and less raked than the AK-47's.
            // The FAL's: short, fat and steeply raked - centre line through (0, -35, -11) mm raked back 37 deg, 45 mm
            // front to back and 38 mm across; the hand higher on it (the knuckle just under its trigger guard, 11 mm down).
            // (Its rake is 41 deg at the back but only 30 at the front, and its lower half swells forward: where the
            // middle and ring fingers lie, from 20 to 60 mm down, the centre line runs 33 deg through (0, -40, -14.5)
            // and it is 52 mm deep - the wrap is fitted to that, or those fingers went 11-16 mm into its front.)
            // The G36's: centre line through (0, -40, 1.5) mm raked back 28 deg, 44 mm front to back and 49 mm across
            // (a fat polymer grip, widening downwards); the knuckle under the guard as on the AK.
            // The arsenal's (AK-74, AK-12, AK-103): each grip's rake, depth, width and middle measured on its own model
            // by the build (GunFactory.AkInfo: 16-19 deg, 42-48 mm deep, 23-27 mm across); held as the AK-74's was.
            bool a74 = GunFactory.Ak74, fal = GunFactory.Fal, g36 = GunFactory.G36;
            var akm = a74 ? GunFactory.AkInfo(GunFactory.Rifle) : null; float rkC = a74 ? Mathf.Cos(akm.GripRake * Mathf.Deg2Rad) : 0, rkS = a74 ? Mathf.Sin(akm.GripRake * Mathf.Deg2Rad) : 0;
            Vector3 ga = g36 ? u * 0.883f + f * 0.469f : fal ? u * 0.84f + f * 0.545f : a74 ? u * rkC + f * rkS : u * 0.914f + f * 0.407f;
            Vector3 gd = g36 ? f * 0.883f - u * 0.469f : fal ? f * 0.84f - u * 0.545f : a74 ? f * rkC - u * rkS : f * 0.914f - u * 0.407f;
            float gx = g36 ? 0.022f : fal ? 0.0255f : a74 ? akm.GripHalfDepth : 0.019f, gy = g36 ? 0.0245f : fal ? 0.0195f : a74 ? akm.GripHalfWidth : 0.012f;
            var gc = g36 ? new Vector3(0, -0.040f, 0.0015f) : fal ? new Vector3(0, -0.040f, -0.0145f) : new Vector3(0, -0.060f, a74 ? akm.GripZ : 0);
            float kn = g36 ? 0.008f : fal ? 0.023f : 0.030f, th = g36 ? 0.030f : fal ? 0.035f : 0.047f;
            // (owner, 15 Dec 2026, his shots and the photograph beside them: "the thumb never up - it closes the grip with the
            //  last three fingers". Its last joint was put 12-22 mm up the grip from the knuckles, and from the heel of the hand
            //  the thumb climbed the back of the grip and stood up behind the receiver. It now goes round the back of the grip
            //  a few millimetres over the knuckle line, as in the photograph, its tip on along the far side toward the middle
            //  finger. -hg 363: how far over the knuckles; negative: as before)
            if (HG(363, 0.004f) >= 0f) th = kn + HG(363, 0.004f);
            // (owner, 16 Dec 2026, from his own eye on the sights beside his photograph: "the thumb must not show here - it wraps
            //  round the grip". Its last joint was put at the middle of the grip's far side, level with the knuckles: there it
            //  came within a finger's width of the index finger's root, and the thumb, put out of it, stood up behind the
            //  receiver. As on his body since 16 Dec (PlayerBodyPose.GripSection, matched to the photograph): the joint at the
            //  BACK corner of the far side, 18 mm over the knuckle line, the tip on forward and a little down over the middle
            //  finger - round the back of the grip, under the tang, out of the eye's line. -hg 366 0: as before)
            bool backCorner = HG(366, 1f) > 0.5f; if (backCorner) th = kn + HG(367, 0.018f);
            Vector3 A(float s) => gm.TransformPoint(gc) + ga * s;
            var wr = new Wrap
            {
                c = A(0), axis = ga, ex = gd, ax = gx + 0.0072f, ey = gy + 0.0072f,
                knuckle = A(kn) + rs * (gy + 0.0085f) + gd * 0.008f, first = 1, stop = 4.1f,
                thumbJoint = backCorner ? A(th) - rs * Mathf.Lerp(0.004f, gy + 0.0090f, HG(369, 0.35f)) - gd * Mathf.Lerp(gx + 0.0085f, gx - 0.002f, HG(369, 0.35f)) : A(th) - rs * (gy + 0.0085f) + gd * 0.004f,
            };
            // (the tip on round the far side, as far as the joint is from it)
            wr.thumbTip = backCorner ? Vector3.Lerp(wr.thumbJoint - rs * 0.024f + gd * 0.010f - ga * 0.008f, wr.thumbJoint + gd * 0.026f - ga * 0.010f, HG(369, 0.35f)) : wr.thumbJoint + gd * 0.022f - ga * 0.014f + rs * 0.003f;
            thumbAim[0] = wr.thumbJoint;
            Vector3 mc = AlongArm(gd * 0.95f - rs * 0.18f);
            return new Grip
            {
                wrist = wr.knuckle - mc.normalized * 0.08f, rot = Basis(mc, ga), pole = -ct.up + ct.right * 0.7f * s - ct.forward * 0.2f,
                i = 0.05f, pad = Arc(onFrame, onTrigger), padW = 1, wrap = wr, wrapW = 1
            };
        }
        // (All 5 GPMGs are handled uniformly above using each gun's real measured GripR anchor)
        return new Grip
        {
            // a high grip: the web of the hand up under the receiver, far enough back that the index finger
            // reaches the trigger with its pad instead of wrapping past it
            wrist = g0 - fingers.normalized * 0.062f + rs * 0.028f + u * 0.032f - f * 0.022f, rot = Basis(fingers, across),
            pole = -ct.up + ct.right * 0.7f * s - ct.forward * 0.2f,
            i = 0.05f, m = 1.2f, r = 1.26f, l = 1.3f, t = 0.98f,          // a hard fist on the pistol grip: three fingers shut right round it, the thumb clamped across
            pad = Arc(onFrame, onTrigger), padW = 1
        };
    }

    // the support hand, and during a reload the working hand (kind: 0 handguard, 1 pouch, 2 fresh mag, 3 old mag, 4 charging handle, 5 passing under the rifle)
    bool svdWrap;
    static bool FwdHold => HG(57, 1f) > 0.5f;
    // (V5, 9 Dec 2026: where round the handguard each gun's support knuckles go, from the 325 deg the hold starts at - per gun
    //  [AK-47, AK-74, FAL, SVD, PKM, M249] and hand [right, left], measured so the palm lies 0-3 mm off the near-bottom corner)
    static readonly float[,] KnuckleAt = new float[10, 2];
    readonly Vector3[,] palmSeat = new Vector3[10, 2]; readonly int[] holdKey = { -1, -1 };
    readonly Vector3[,] palmSeatAds = new Vector3[10, 2]; readonly int[,] palmTriesAds = new int[10, 2];
    Vector3 Seat(int key, int h) => Vector3.Lerp(palmSeat[key, h], palmSeatAds[key, h], Mathf.SmoothStep(0, 1, aimT));
    // THE SUPPORT HAND ALONG THE WOOD, ITS WRIST STRAIGHT (owner, 9 Dec 2026, third look: on the FAL, the SVD, the PKM and the
    // M249 the hand lay ACROSS the gun - 85 parts to the side, 12 forward - while the forearm came at it from behind: the wrist
    // was broken round at the cuff of the glove). One hold for every gun without a foregrip:
    //  - the hand's line (wrist -> middle knuckle) is the FOREARM's line, as last frame's arm had it, kept inside what a hand
    //    under a handguard can do: 22..42 deg in from the bore toward the far side, 0..16 deg up;
    //  - the knuckle row lies square to that line, so the fingers fold in a plane that cuts the handguard obliquely: an
    //    ellipse (hx / sin of the angle) long, its centre on the gun's own centre line (Wrap.line). They go from the
    //    near-bottom corner under the wood to the far-bottom corner and up the far side - nothing of them over the top;
    //  - the thumb forward along the near side, parallel to the bore: at ten o'clock at the ready, at nine (below the top
    //    edge of the wood, under the sight line) on the sights;
    //  - the elbow down and out, the shoulder on the hand's line (the shoulder block): forearm, wrist and hand one line.
    void ForwardHold(ref Grip g, Transform gm, float s, Vector3 hc, float hx, float hy, int key)
    {
        var ct = cam.transform; Vector3 f = gm.forward, u = gm.up, rs = gm.right * s; int ha = s > 0 ? 1 : 0;
        // (third look, the first try: with the hand 22-32 deg off the bore the fingers lay straight along under the wood - an
        //  open hand. A hand takes a bar with its knuckle row nearer the bar's line: 38..50 deg off the bore, 8 deg more across
        //  than the forearm (inside what a wrist gives sideways), the palm rolled up onto the near-bottom corner)
        float th = HG(53, 32f), el = HG(54, 14f), thF = 0, elF = 0;
        var fr = supFore[ha];
        if (fr.sqrMagnitude > 0.5f && HG(58, 1f) > 0.5f)
        {
            thF = Mathf.Atan2(Vector3.Dot(fr, rs), Vector3.Dot(fr, f)) * Mathf.Rad2Deg; elF = Mathf.Asin(Mathf.Clamp(Vector3.Dot(fr, u), -1f, 1f)) * Mathf.Rad2Deg;
            // (fourth look: the palm stood 10-21 mm off the wood. It is the hand's own slope that takes the palm off: 4 cm behind
            //  the knuckles the palm hangs sin(slope) x 4 cm under the handguard. The hand lies nearly flat under the wood, 2..8 deg,
            //  and the ARM comes in low to it - on a line 6 deg up, the elbow down and out - so the wrist is not bent back to do it)
            th = Mathf.Clamp(thF + HG(80, 8f), HG(59, 28f), HG(60, 50f)); el = Mathf.Clamp(elF - HG(61, 8f), HG(62, 6f), HG(63, 34f));
        }
        float rd = 1f - Mathf.SmoothStep(0, 1, Mathf.Clamp01(aimT * 2.2f));
        // (V5: on the sights the eye is behind the wood, 12 cm from the rear sight - a hand pointing up and fingers up the far
        //  side to 2 o'clock showed beside the rear sight on the AK-74 and the FAL. There the hand lies flat under the wood,
        //  its knuckles under the bottom, the fingers ending under the far side's middle - as the old hold on the sights did)
        el = Mathf.Lerp(HG(113, 0f), el, rd);
        // (Round 4, the owner's critique: on the sights the fingers stood up past the far side of the wood, spread one behind
        //  the other along the bore - from the eye an open hand beside the receiver. On the sights the hand points more along the
        //  wood: its fingers lie under it, seen end-on behind the handguard)
        th = Mathf.Lerp(HG(160, 12f), th, rd);      // (12 deg: tried 20 (two fingers still up past the FAL's wood) and the old 28-50)
        float cT = Mathf.Cos(th * Mathf.Deg2Rad), sT = Mathf.Sin(th * Mathf.Deg2Rad), cE = Mathf.Cos(el * Mathf.Deg2Rad), sE = Mathf.Sin(el * Mathf.Deg2Rad);
        float ro = HG(78, 12f) * Mathf.Deg2Rad * rd;
        Vector3 mcH = f * cT + rs * sT, row0 = f * sT - rs * cT, mc = mcH * cE + u * sE;
        var rowUp = Vector3.Cross(mc, row0).normalized; if (Vector3.Dot(rowUp, u) < 0) rowUp = -rowUp;
        var row = (row0 * Mathf.Cos(ro) + rowUp * Mathf.Sin(ro)).normalized;      // the index side a little up: the thenar onto the near-bottom corner
        float ax = (hx + 0.0072f) / sT, ey = hy + 0.0072f, ka = (Mathf.Lerp(HG(112, 260f), HG(70, 280f), rd) + (key < 7 ? HG(96 + key * 2 + ha, KnuckleAt[key, ha]) : KnuckleAt[key, ha])) * Mathf.Deg2Rad;
        var wr = new Wrap { c = hc, axis = row0, line = f, ex = mcH, ax = ax, ey = ey, first = 0, stop = (360f + Mathf.Lerp(HG(111, -50f), HG(75, 63f), rd)) * Mathf.Deg2Rad - ka, press = HG(95, -2f) };      // (the fingers up the far side to 2 o'clock, what is left of them straight on up it)
        // (the knuckles under the wood a little past its middle: the palm then lies on the bottom from the near corner on)
        wr.knuckle = hc + mcH * (Mathf.Cos(ka) * (ax + 0.001f)) + u * (Mathf.Sin(ka) * (ey + 0.001f));
        float kf = Vector3.Dot(wr.knuckle - hc, f), tu = Mathf.Lerp(HG(66, 0.0f), HG(65, 0.2f), rd);      // (owner, 15 Dec 2026, his shots: the thumb never up. At the ready its last joint was 0.55 of the way up the near side and the thumb rose to the top edge beside the rear sight - 0.2: along the side, pointing forward)
        wr.thumbJoint = hc - rs * (hx + 0.008f) + u * (hy * tu) + f * (kf + HG(64, 0.02f));
        wr.thumbTip = wr.thumbJoint + f * 0.032f + rs * 0.002f - u * 0.002f;
        var seat = gm.TransformVector(Seat(key, ha)); wr.knuckle += seat; wr.thumbJoint += seat; wr.thumbTip += seat; holdKey[ha] = key;
        g.wrist = wr.knuckle - mc * 0.085f; g.rot = Basis(mc, row * (HG(55, 0f) > 0.5f ? s : 1f)); g.wrap = wr; g.wrapW = 1;
        // (the elbow down, 35 deg out - the brief's own figure)
        // (V5, owner, 9 Dec 2026, the poster: "the elbow down and in". Coming in on a line 34 deg across and 6 deg up, the
        //  shoulder was put far to the left and the forearm crossed the picture from the bottom left corner - with the cover,
        //  an upside-down V. The arm now comes from below and in front: 24 deg across, 18 deg up (at 28 up only the glove showed, at the bottom edge); the elbow down, 15 deg out)
        float po = HG(67, 15f) * Mathf.Deg2Rad;
        g.pole = -ct.up * Mathf.Cos(po) - ct.right * (Mathf.Sin(po) * s) - ct.forward * HG(69, 0.25f);
        float aT = HG(76, 26f) * Mathf.Deg2Rad, aE = HG(77, 15f) * Mathf.Deg2Rad;
        g.armLine = (f * Mathf.Cos(aT) + rs * Mathf.Sin(aT)) * Mathf.Cos(aE) + u * Mathf.Sin(aE);
        holdDbg = $"forearm {thF:F0} deg in from the bore and {elF:F0} up, hand {th:F0} in and {el:F0} up";
    }
    Grip Support(int w, float s, int kind)
    {
        var gm = model[w]; var ct = cam.transform; Vector3 f = gm.forward, u = gm.up, rs = gm.right * s;
        // the support elbow on a machine gun or the SVD (kind 0, on the handguard) hangs straight down under the gun,
        // not out to the side: out to the side it was the last piece of sleeve in the bottom left of the picture
        bool under = (w == PKM || w == Sniper) && kind == 0;
        var g = new Grip { pole = under ? -ct.up * 0.8f - ct.right * 0.55f * s - ct.forward * 0.25f : -ct.up - ct.right * 0.6f * s - ct.forward * 0.2f, support = true };      // (9 Dec 2026: the machine gun's elbow out to the side as well - straight under, the forearm stood on end in the picture)
        var held = kind == 2 ? spare[w] : kind == 3 ? mag[w] : null;
        if (w == Launcher && kind == 8)
        {
            // reaching back over the shoulder for a round: the hand goes up past the ear to the noses standing out of the pack
            g.wrist = ct.TransformPoint(new Vector3(-0.2f * s, 0.0f, -0.06f)); g.pole = -ct.up * 0.4f - ct.right * s + ct.forward * 0.5f;
            g.rot = Basis(-ct.forward * 0.75f + ct.up * 0.55f, ct.right * s + ct.up * 0.3f);
            g.i = g.m = g.r = g.l = 0.4f; g.t = 0.2f; return g;
        }
        if (w == Launcher && kind == 7 && rocket)
        {
            // the round in the hand: held round the back of the warhead, where it is thickest, nose away from the palm
            Vector3 rf = rocket.forward, ru = rocket.up, rr = rocket.right * s;
            var c = rocket.TransformPoint(new Vector3(0, 0, 0.12f)); Vector3 fingers = rr * 0.72f + ru * 0.5f;
            g.wrist = c - fingers.normalized * 0.05f - ru * 0.05f; g.rot = Basis(fingers, rf);
            g.i = 0.8f; g.m = 0.88f; g.r = 0.88f; g.l = 0.84f; g.t = 0.35f;
            if (ReloadFingers && (RocketMode & 1) != 0 && heldTris[w] != null)
            {
                // Round its neck, just behind the warhead (the warhead is 85 mm through: no hand closes on that - laid round
                // it the hand stood open and splayed): the palm under the neck, the fingers up its far side and over, the
                // thumb up the near side - a fist the warhead cannot slip through
                float R = Mathf.Clamp(secH[w, 0].x * rocket.lossyScale.x, 0.019f, 0.03f) + 0.004f; c = rocket.TransformPoint(new Vector3(0, 0, RocketNeckZ));
                var wr = new Wrap { c = c, axis = rf, ex = ru, ax = R + 0.0072f, ey = R + 0.0072f, knuckle = c + (-ru * 0.85f - rr * 0.5f).normalized * (R + 0.0085f), first = 0, stop = 4.0f,
                    thumbJoint = c - rr * (R + 0.0075f) + ru * (R * 0.3f) + rf * 0.022f };
                wr.thumbTip = wr.thumbJoint + ru * 0.02f + rr * 0.008f + rf * 0.008f;
                g.wrist = wr.knuckle - fingers.normalized * 0.08f; g.wrap = wr; g.wrapW = 1;
            }
            return g;
        }
        if (w == Launcher && kind == 0 && HG(161, 1f) > 0.5f)
        {
            // Round 4 (Dec 2026): the support hand forward, under the tube just behind the front sight - the way the RPG-7
            // is carried at the shoulder in the picture (the second grip sits 0.1 m under the bore right under the eye, out
            // of a 54 deg picture: the launcher looked held by no one). The palm cradles the tube from the support side, the
            // fingers round under it and up its far side, the thumb along the near side.
            const float R = 0.0262f;                                                  // the tube's radius ahead of the rear sight
            float z = HG(162, 0.27f);      // (0.30-0.325: the thumb up on the warhead; 0.235: only fingertips at the picture's edge)
            Vector3 P = (u * 0.82f - rs * 0.42f).normalized;                          // the way the palm faces: up, into the tube
            Vector3 F = (-rs * 0.62f + u * 0.38f + f * 0.42f).normalized;            // the fingers: across under it, up the far side
            var palm = gm.TransformPoint(new Vector3(0, -R, z)) - P * (0.012f + HG(163, -0.012f)) + rs * HG(164, 0.006f);
            g.rot = Basis(F, Vector3.Cross(F, P) * s * HG(165, -1f));
            g.wrist = palm - F * 0.052f - P * 0.016f;
            g.pole = -ct.up * 0.9f - ct.right * 0.45f * s - ct.forward * 0.1f;
            g.i = 0.95f; g.m = 1.0f; g.r = 1.05f; g.l = 1.08f; g.t = 0.55f; return g;
        }
        if (w == Launcher && kind == 0)
        {
            // the second grip, behind the trigger group: a fist round it, as the firing hand has the first
            var g0 = gm.TransformPoint(gripL[w]); Vector3 fingers = f * 0.85f + rs * 0.35f;
            g.wrist = g0 - fingers.normalized * 0.062f - rs * 0.028f + u * 0.032f - f * 0.022f; g.rot = Basis(fingers, u * 0.9f + f * 0.25f);
            g.i = 1.15f; g.m = 1.2f; g.r = 1.26f; g.l = 1.3f; g.t = 0.98f; return g;
        }
        if (w == AK && kind >= 10 && kind <= 13)
        {
            // the holds of the look over the rifle (owner's video, Dec 2026). P: the way the palm faces, F: the fingers
            Grip H(Vector3 palm, Vector3 F, Vector3 P, float back, float ci, float cm, float cr, float cl, float ct_)
            {
                F = F.normalized; P = P.normalized;
                g.rot = Basis(F, Vector3.Cross(F, P) * s);
                g.wrist = palm - F * back - P * 0.018f;
                g.i = ci; g.m = cm; g.r = cr; g.l = cl; g.t = ct_; return g;
            }
            var mg = mag[w]; Vector3 hf = mg ? mg.forward : f, hu = mg ? mg.up : u;
            Vector3 mc = mg ? mg.TransformPoint(magCentre[w] - magHome[w]) : gm.TransformPoint(magCentre[w]);
            // The magazine in the hand, held for real (owner, Dec 2026: "the fingers don't look real"). A fixed curl closed
            // the fingers on air or into a lump; here every finger is laid round the magazine's own shape, as on the
            // handguard: the palm flat on one side of it, the knuckles there, the fingers forward round its rounded
            // front spine and back along the far side; the thumb along the near side behind the knuckles.
            // side: the side the palm is on; y: the height (magazine space) of the knuckle line.
            Grip MagHold(Vector3 side, float y, float ci) { g = MagFist(g, w, mg, side, y, s, 0.6f, 0.7f); g.i = ci; return g; }
            if (kind == 10 && mg)
                return MagHold(-(mg.right * s), magCentre[w].y + 0.01f, 1f);
            if (kind == 10)
            {
                var ms = (mg ? mg.right : gm.right) * s;      // the magazine's own side: the hand stays on it when it comes out
                // the palm on its side, back from the middle, so the fingers reach its curved front and close round it (too far
                // forward they went past the front and closed on nothing - an open hand in the air)
                return H(mc + hu * 0.03f - hf * 0.035f - ms * 0.022f, hf * 0.85f - hu * 0.12f + ms * 0.2f, ms, 0.05f, 1.1f, 1.15f, 1.15f, 1.1f, 0.5f);
            }
            if (kind == 11)
                // over the top while it is flipped: palm flat on the top cover, the fingers down over the far side
                return H(gm.TransformPoint(new Vector3(0, 0.11f, 0.24f)) - rs * 0.012f, rs * 0.7f - u * 0.45f + f * 0.25f, -u * 0.85f + rs * 0.3f, 0.055f, 0.75f, 0.8f, 0.8f, 0.75f, 0.25f);      // forward, over the front of the top cover: further from the eye
            if (kind == 12)
            {
                // the magazine up at the eyes (the owner's video): the palm against its back, the last three fingers
                // round its side and front, the thumb round the other side; the index finger reaches up to the top and
                // its pad lies on the top round - pressing it down into the magazine and letting the spring push it back
                var mr = mg ? mg.right : gm.right;          // held up at the eyes the magazine's right side faces them: the hand is on its LEFT, behind it
                Grip g12;
                if (mg)
                {
                    // held by its top rear corner (owner's picture, Dec 2026): the hand on the side of it towards the eyes,
                    // the knuckles at its rear edge just under the top, the fingers laid flat forward across the upper part
                    // of its side, the tips a little down; the thumb round the rear edge onto the far side. The body of the
                    // magazine and the rounds on top stay in sight - not a fist under its bottom like holding a cup.
                    var near = mg.right; if (Vector3.Dot(near, cam.transform.position - mc) < 0) near = -near;
                    float hx = magSize[w].x * 0.5f;
                    var kn = mg.TransformPoint(new Vector3(magCentre[w].x, magRear[w].y - 0.06f, magRear[w].z + 0.004f) - magHome[w]) - near * (hx + 0.009f);         // behind it: the back of the hand away from the eyes
                    var F = (hu * 0.8f + hf * 0.25f - near * 0.15f).normalized; var P = near;   // the fingers UP its rear edge and hooked over the top rear corner; the front of the top, the rounds, left clear
                    // (owner: "he does not hold the magazine well" - fingers hooked over the top stood up in the air) a
                    // real grip: the palm behind its upper part, every finger laid round its front edge onto the near
                    // side, the thumb along the back. The top with the rounds and the body stay in sight.
                    var leftFace = mg.right; if (Vector3.Dot(leftFace, cam.transform.right) * WorkSide > 0) leftFace = -leftFace;
                    g12 = MagHold(leftFace, magCentre[w].y - 0.02f, 1f);       // palm flat on its left face, fingers round its front edge
                }
                else g12 = H(mc - mr * 0.022f, hu * 0.6f + hf * 0.45f, mr, 0.05f, 0.4f, 1.0f, 1.05f, 1.05f, 0.7f);
                // (the round of the procedural magazine moves itself; the model AK's rounds are part of its magazine, so there
                //  the pad goes to the middle of the mouth and it is the finger that goes down and comes back up)
                if (!mg)
                {
                    var mouth = new Vector3(magFront[w].x, magFront[w].y, (magFront[w].z + magRear[w].z) * 0.5f) - magHome[w];
                    bool own = topRound && topRound.gameObject.activeInHierarchy;
                    g12.pad = (own ? topRound.position : mg.TransformPoint(mouth)) + hu * (own ? 0.007f : 0.006f - 0.005f * thumbPress); g12.padW = 1f;
                }
                return g12;
            }
            // 13: the press check, an AK's way: the rifle swung so its right side faces the eyes, the hand comes UNDER it
            // and up the far side, palm to the receiver below the handle, the first two fingers hooked round the handle
            // from in front; it draws it back - the port above the hand stays open to the eyes, the brass showing in it
            var hd = handle[w] ? handle[w].position : bolt[w] ? bolt[w].TransformPoint(handleAt[w]) : gm.TransformPoint(new Vector3(0, 0.08f, 0.1f));
            return H(hd - u * 0.03f + gm.right * 0.026f + f * 0.035f, u * 0.75f - f * 0.45f, -gm.right, 0.05f, 1.1f, 1.1f, 1.0f, 1.0f, 0.3f);
        }
        if (kind == 14 && w == PKM && mgBelt)
        {
            // (15 Dec 2026) the belt's first round in the hand: lifted out of the box's mouth, laid on the tray, held there.
            // From below on the feed side, the palm against the round's case from outside, the fingers up and over it onto the
            // link, the thumb under it - the forearm down the gun's side and out of sight under it. (Over the top of the gun,
            // as first made, the forearm lay between the eye and the tray and filled the picture: the probe's 0.56-0.74.)
            var tip = gm.TransformPoint(mgBelt.TipGun(beltLayK, beltSeatK));
            var fr = gm.right * GunFactory.GpmgInfo(mgKind).feedSide;
            Vector3 F14 = (u * 0.80f - fr * 0.40f + f * 0.08f).normalized, P14 = -fr;
            g.rot = Basis(F14, Vector3.Cross(F14, P14) * s); g.wrist = tip + fr * 0.016f - u * 0.006f - F14 * 0.05f - P14 * 0.018f;
            g.i = 0.78f; g.m = 0.82f; g.r = 0.85f; g.l = 0.86f; g.t = 0.5f; return g;
        }
        if (kind == 9 && coverGrip)
        {
            // on the PKM's top cover: the hand over it from the working side, palm down, lifting it or pressing it shut
            Vector3 fingers = rs * 0.8f - u * 0.3f;
            // (15 Dec 2026) the PKM's cover stood up on its hinge: the hand on the middle of its back, not at its top 23 cm up
            // (the arm up there crossed the whole picture), lower as it rises; and shut with the palm on the front half of its
            // back (the rear end, nearly shut, is 30 cm from the eye: the forearm over it filled the picture, the probe's 0.74)
            var cg = coverGrip.position; if (cover && w == PKM) cg = Vector3.Lerp(cg, cover.position, Mathf.Max(0.65f * Mathf.Clamp01(cover.localEulerAngles.x / 96f), 0.6f * coverShut));
            g.wrist = cg - fingers.normalized * 0.075f + u * 0.03f; g.rot = Basis(fingers, -f);
            g.i = g.m = g.r = g.l = 0.5f; g.t = 0.3f; return g;
        }
        if (kind == 1)
        {
            // reaching into the mag pouch on the chest rig: hand turned to take the magazine, fingers opening
            g.wrist = ct.TransformPoint(Pouch(s)) - ct.forward * 0.05f - ct.right * 0.03f * s + ct.up * 0.02f;
            g.rot = Basis(ct.forward * 0.7f - ct.up * 0.6f + ct.right * 0.25f * s, ct.up + ct.forward * 0.5f);
            // an empty hand is never flat (owner, Dec 2026: the open hand in the air): relaxed, the fingers half closed, more towards the little one
            g.i = 0.5f; g.m = 0.6f; g.r = 0.68f; g.l = 0.76f; g.t = 0.35f;
            if (ReloadFingers) { g.i = 0.28f; g.m = 0.38f; g.r = 0.48f; g.l = 0.56f; g.t = 0.25f; g.ease = 1; g.bare = 1f; }       // an open hand at rest: each finger a little more closed than the one before it
        }
        else if (held && held.gameObject.activeSelf)
        {
            // a magazine in the fist: gripped low on its body from the support side, index finger up its front
            // fast reload: a full grip round the body of the magazine. Tactical reload: gripped lower, so there
            // is room in the same hand for the part-used magazine beside it
            var c = held.TransformPoint(magCentre[w] - magHome[w] + new Vector3(0, tacReload ? -0.082f : -0.06f, 0));
            Vector3 hf = held.forward, hu = held.up;
            g.wrist = c - hf * 0.055f - rs * 0.03f - hu * 0.01f; g.rot = Basis(hf * 0.95f + rs * 0.15f, hu);
            // the index finger lies straight up the front of the magazine: it finds the magazine well and guides the
            // front lug in; the thumb is free on its own side (it is what works the magazine catch)
            // (owner, Dec 2026: the index finger straight up the front and the thumb standing off read as a stiff, open hand -
            // all four fingers go round the magazine and the thumb closes on its near side; Settle lays each on its surface)
            if (ReloadFingers) { g.i = 0.6f; g.m = 0.8f; g.r = 0.9f; g.l = 0.95f; g.t = 0.6f; }
            else { g.i = 0.12f; g.m = 0.95f; g.r = 1f; g.l = 1f; g.t = 0.35f; }
            if (ReloadFingers && heldTris[w] != null)
            {
                // Taken where THIS magazine is, off its own mesh (the one place 60 mm under a point in the rifle was behind
                // the curve of an AK magazine and beside a G36's: the hand closed on air next to it, 6-12 cm off).
                int t = tacReload ? 1 : 0; float sc = held.lossyScale.x; var cw = held.TransformPoint(secC[w, t]); float hx = secH[w, t].x * sc, hz = secH[w, t].z * sc;
                if (hx <= 0.028f)
                {
                    // a magazine: the palm on its near side, the four fingers round its front onto the far side, the thumb up the near side
                    var wr = new Wrap { c = cw, axis = hu, ex = hf, ax = hz + 0.0072f, ey = hx + 0.0072f, knuckle = cw - rs * (hx + 0.0085f) + hf * (hz * 0.55f), first = 0, stop = 3.4f,
                        thumbJoint = cw - rs * (hx + 0.0075f) - hf * (hz * 0.15f) + hu * 0.03f };
                    wr.thumbTip = wr.thumbJoint + hu * 0.02f + hf * 0.018f;
                    Vector3 mc = hf * 0.95f + rs * 0.12f - hu * 0.1f;
                    g.wrist = wr.knuckle - mc.normalized * 0.08f; g.rot = Basis(mc, hu); g.wrap = wr; g.wrapW = 1;
                }
                else
                {
                    // a belt box: too wide for a hand to go round - carried from underneath, the palm under its floor, the
                    // fingers across under it and lying on it, the thumb up the near side. (Hooked under its near edge
                    // with the palm on its wall the wrist was wrung 175 deg: tried and taken out.)
                    Vector3 bc = held.TransformPoint((heldLo[w] + heldHi[w]) * 0.5f), bh = (heldHi[w] - heldLo[w]) * (0.5f * sc);
                    // (15 Dec 2026: on a long box - the PKP's, 316 mm - a quarter of its length in from the end left the thumb 47 mm from
                    //  its place up the end, past its reach, the tip 22-25 mm off: the knuckles there are never more than 35 mm in from the end)
                    var wr = new Wrap { c = bc, axis = hf, ex = rs, ax = bh.x * 1.2f + 0.0072f, ey = bh.y * 1.2f + 0.0072f, knuckle = bc - rs * Mathf.Max(bh.x * 0.75f, bh.x - 0.035f) - hu * (bh.y + 0.0085f), first = 0, stop = 2.6f,
                        thumbJoint = bc - rs * (bh.x + 0.0075f) - hu * (bh.y * 0.45f) + hf * 0.025f };
                    { var en = heldEnds[w]; float cxl = (heldLo[w].x + heldHi[w].x) * 0.5f, endHalf = (Vector3.Dot(rs, held.right) > 0 ? cxl - en.x : en.y - cxl) * sc;
                      if (endHalf > 0.01f && endHalf < bh.x) wr.thumbJoint += rs * (bh.x - endHalf); }      // (on its real end, not the outline's)
                    wr.thumbTip = wr.thumbJoint + hu * 0.022f + hf * 0.008f;
                    Vector3 mc = rs * 0.95f + hu * 0.15f;
                    g.wrist = wr.knuckle - mc.normalized * 0.08f; g.rot = Basis(mc, hf); g.wrap = wr; g.wrapW = 1;
                }
            }
            if (w == AK && !GunFactory.G36)
            {
                // (owner, Dec 2026: "what we did for the look over the rifle does not apply here") the same real hold as
                // there: every finger laid round the magazine's own shape - the palm on its outer side, the fingers round
                // its curved front - instead of a fixed curl with the index finger standing straight up in the air
                g = MagFist(g, w, held, -(held.right * s), magCentre[w].y + (tacReload ? -0.045f : -0.02f), s, 0.8f, 0.5f);      // (the hand points more forward here: the magazine goes in tipped, and the wrist stays straight - 10 deg against 30)
            }
        }
        else if (kind == 4 && BoltCatch(w) && eject[w])
        {
            // (V2 brief) the NATO rifle's bolt catch on the receiver's left: a little under and behind the middle of the
            // ejection port on the right (the port's own point on each model, mirrored across). The hand flat beside it,
            // fingers forward and up, the palm to the receiver; it comes in against the catch and back out (slapT)
            var ej = gm.InverseTransformPoint(eject[w].position);
            var bc = gm.TransformPoint(new Vector3(-Mathf.Abs(ej.x), ej.y - 0.018f, ej.z - 0.012f));
            Vector3 outL = -gm.right, fingers = (f * 0.75f + u * 0.45f).normalized;
            var contact = bc + outL * (0.008f + 0.024f * (1 - slapT));
            g.wrist = contact - fingers * 0.05f + outL * 0.015f; g.rot = Basis(fingers, -f * s);
            g.i = g.m = g.r = 0.18f; g.l = 0.22f; g.t = 0.12f;
        }
        else if (kind == 4)
        {
            // come up from under the rifle on the handle's side: hand upright beside the receiver, palm to
            // the rifle, the first two fingers hooked over the charging handle from in front
            // (the FAL's handle is on the LEFT of its receiver: the hand comes up on that side)
            Vector3 side = gm.right * (w == AK && GunFactory.Fal ? -1f : 1f);
            // (15 Dec 2026) the FAMAS's handle sits under its carrying handle, on top: the hand comes over the top from the
            // left, palm down, and reaches in under the carrying handle - the beside-the-receiver approach turned 90 deg about
            // the bore (its "side" is up, its "up" is the gun's right), not up the right side the AK way
            bool famTop = w == AK && GunFactory.Rifle == GunFactory.RifleFamas && !System.Environment.CommandLine.Contains("-famasold");
            Vector3 uK = famTop ? gm.right : u; if (famTop) side = gm.up;
            var hd = (handle[w] ? handle[w].position : bolt[w] ? bolt[w].TransformPoint(handleAt[w]) : gm.position) + side * 0.012f - f * 0.085f * rackLag - uK * 0.03f * rackLag;
            Vector3 fingers = uK * 0.9f - side * 0.25f + f * 0.1f;
            g.wrist = hd - fingers.normalized * 0.08f + side * 0.03f + f * 0.012f; g.rot = Basis(fingers, f * s);
            g.i = 0.75f; g.m = 0.75f; g.r = 0.6f; g.l = 0.55f; g.t = 0.25f;
            if (w == AK && !GunFactory.G36 && !GunFactory.Fal)
            {
                // looking the rifle over (owner, Dec 2026: "the fingers don't look real"): a real hook on the handle - the
                // knuckles under it and a little in front, the fingers laid up round the front of the knob and over its
                // top, the palm to the rear; the thumb under it. It draws the knob straight back.
                const float kr = 0.008f;
                var wr = new Wrap
                {
                    c = hd - side * 0.012f + side * 0.014f, axis = -side, ex = f, ax = kr + 0.0072f, ey = kr + 0.0072f,
                    first = 0, stop = 3.4f, press = -1f,
                };
                wr.knuckle = wr.c - uK * (kr + 0.0085f) + f * 0.004f + side * 0.006f;
                wr.thumbJoint = wr.c - uK * 0.022f - f * 0.012f;
                wr.thumbTip = wr.thumbJoint - side * 0.016f + uK * 0.004f;
                var F = (uK * 0.92f + f * 0.25f).normalized; var P = -f;
                g.rot = Basis(F, Vector3.Cross(F, P) * s);
                g.wrist = wr.knuckle - F * 0.085f + f * 0.012f;
                g.wrap = wr; g.wrapW = 1; g.i = g.m = g.r = g.l = 1f; g.t = 0.5f;
            }
            if (w == AK && GunFactory.G36)
            {
                // The G36's lever, swung out beside the receiver top: the hand stays OUTSIDE it, level with it, palm to
                // the rear; the first two fingers reach in across the front of its end and hook round it, the other two
                // folded into the palm out of the way, the thumb under. (A fist round it hid it and read as a grip on
                // the carrying handle.)
                fingers = -side * 0.9f - f * 0.12f + u * 0.12f;
                var kn = hd + side * 0.004f + f * 0.014f + u * 0.004f;
                g.wrist = kn - fingers.normalized * 0.085f; g.rot = Basis(fingers, -u * s);
                g.i = 0.8f; g.m = 0.8f; g.r = 1f; g.l = 1f; g.t = 0.35f;
                if (ReloadFingers)
                {
                    // (owner, Dec 2026: there the fingers pointed back at the arm they came on - the wrist folded 137 deg.)
                    // The hand comes up from under the rifle and goes on up: fingers upright in front of the lever's end, palm
                    // to the rear, the first two hooked back over it, the other two folded, the thumb beside them
                    fingers = u * 0.82f - side * 0.4f - f * 0.06f;
                    kn = hd + f * 0.013f - u * 0.034f + side * 0.002f;
                    g.wrist = kn - fingers.normalized * 0.085f; g.rot = Basis(fingers, -side * s + f * 0.15f);
                    g.i = 0.5f; g.m = 0.55f; g.r = 0.95f; g.l = 1f; g.t = 0.35f;
                }
            }
        }
        else if (kind == 6)
        {
            // sprinting: off the rifle, down beside the body at the spare magazines, swinging with the stride
            float sw = Mathf.Sin(player.StepPhase);
            g.wrist = ct.TransformPoint(Pouch(s) + new Vector3(-0.05f * s, 0.03f, 0.05f)) + ct.forward * sw * 0.08f + ct.up * Mathf.Abs(sw) * 0.02f;
            g.rot = Basis(ct.forward * 0.8f - ct.up * 0.55f + ct.right * 0.1f * s, ct.up * 0.9f + ct.forward * 0.4f);
            g.i = g.m = g.r = g.l = 0.55f; g.t = 0.3f;
        }
        else if (kind == 5)
        {
            // on the way under the rifle: below the magazine, hand open, turning palm-up
            Vector3 fingers = gm.right * 0.75f * s + f * 0.35f + u * 0.2f;
            g.wrist = gm.TransformPoint(magCentre[w]) - u * 0.2f - rs * 0.05f + f * 0.02f; g.rot = Basis(fingers, f * 0.8f - u * 0.3f);
            g.i = 0.45f; g.m = 0.55f; g.r = 0.62f; g.l = 0.7f; g.t = 0.3f;              // relaxed, never flat
            if (ReloadFingers) { g.i = 0.25f; g.m = 0.35f; g.r = 0.45f; g.l = 0.52f; g.t = 0.25f; g.ease = 1; }
        }
        else if (w == AK && GunFactory.RealAK && GunFactory.G36)
        {
            // The G36's vertical foregrip, off the model: 32 mm across, 34 mm front to back, from just under the
            // handguard down 80 mm, its centre 355 mm forward. Held like a pistol grip in the other hand: the
            // index finger high under the handguard, all four fingers round its front and up its far side, the knuckles
            // on the near side, the thumb round its back onto the far side; the palm behind it, the wrist under it.
            var gc = new Vector3(0, -0.021f, 0.355f); const float vx = 0.017f, vy = 0.016f;      // (at the top of the grip, 9 Dec 2026: the hand in the picture, the index finger high)
            Vector3 A(float h) => gm.TransformPoint(gc) + u * h;
            var wr = new Wrap
            {
                c = A(0), axis = u, ex = f, ax = vx + 0.0072f, ey = vy + 0.0072f,
                knuckle = A(0.003f) - rs * (vy + HG(109, 0.0085f)) + f * (FwdHold ? HG(108, 0.03f) : 0.006f), first = 1, stop = 4.1f,
                thumbJoint = A(0.030f) - rs * (vy + 0.0085f) - f * 0.002f,
            };
            wr.thumbTip = wr.thumbJoint + f * 0.030f + u * 0.008f + rs * 0.004f;      // (the thumb up the near side of the grip and forward along the handguard: the thumb-break hold)
            g.i = 0.12f;                                                                 // (the index finger nearly straight, high along the handguard beside the grip)
            // the hand pitched knuckles-up 25 deg, as on a real vertical grip: the wrist lower and behind it, so the
            // forearm runs down and back to the elbow in one line (held level, the forearm ran out flat beside the
            // handguard and the wrist bent to meet it)
            Vector3 mc = f * 0.86f + rs * 0.18f + u * 0.42f;
            if (FwdHold)
            {
                // (third look: the index finger stood straight up beside the handguard, and the wrist was bent back 13-16 deg. The
                //  index lies forward along the handguard above the grip; the hand's line follows the forearm's - 5..25 deg in, 8..30 up)
                int hg = s > 0 ? 1 : 0; float thG = 12f, elG = 22f; var frG = supFore[hg];
                if (frG.sqrMagnitude > 0.5f)
                {
                    thG = Mathf.Clamp(Mathf.Atan2(Vector3.Dot(frG, rs), Vector3.Dot(frG, f)) * Mathf.Rad2Deg, 5f, 25f);
                    elG = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(Vector3.Dot(frG, u), -1f, 1f)) * Mathf.Rad2Deg - HG(61, 8f), 8f, 30f);
                }
                float thG0 = thG, elG0 = elG;
                if (frG.sqrMagnitude > 0.5f) { thG0 = Mathf.Atan2(Vector3.Dot(frG, rs), Vector3.Dot(frG, f)) * Mathf.Rad2Deg; elG0 = Mathf.Asin(Mathf.Clamp(Vector3.Dot(frG, u), -1f, 1f)) * Mathf.Rad2Deg; thG = Mathf.Clamp(thG0, HG(85, 0f), HG(86, 12f)); elG = Mathf.Clamp(elG0 - HG(87, 3f), HG(88, 5f), HG(89, 35f)); }
                holdDbg = $"forearm {thG0:F0} deg in from the bore and {elG0:F0} up, hand {thG:F0} in and {elG:F0} up";
                mc = (f * Mathf.Cos(thG * Mathf.Deg2Rad) + rs * Mathf.Sin(thG * Mathf.Deg2Rad)) * Mathf.Cos(elG * Mathf.Deg2Rad) + u * Mathf.Sin(elG * Mathf.Deg2Rad);
                wr.indexDir = f + rs * HG(83, 0.10f) + u * HG(84, 0.03f);
                float gT = HG(81, 8f) * Mathf.Deg2Rad, gE = HG(82, 24f) * Mathf.Deg2Rad;
                g.armLine = (f * Mathf.Cos(gT) + rs * Mathf.Sin(gT)) * Mathf.Cos(gE) + u * Mathf.Sin(gE);
                float poG = HG(90, 35f) * Mathf.Deg2Rad;
                g.pole = -ct.up * Mathf.Cos(poG) - ct.right * (Mathf.Sin(poG) * s) - ct.forward * HG(69, 0.1f);
            }
            if (FwdHold) { int hg2 = s > 0 ? 1 : 0; var seatG = gm.TransformVector(Seat(6, hg2)); wr.knuckle += seatG; wr.thumbJoint += seatG; wr.thumbTip += seatG; holdKey[hg2] = 6; }
            g.wrist = wr.knuckle - mc.normalized * 0.08f; g.rot = Basis(mc, u); g.wrap = wr; g.wrapW = 1;      // (the index finger uppermost on the grip, for either hand)
        }
        else if (w == AK && GunFactory.RealAK)
        {
            // The AK's lower handguard, as measured: 44 mm across, 38 mm high, its centre line 55 mm up. It lies in
            // the palm at the roots of the fingers; the fingers go under it and up its far side and stop on the wood,
            // under the gas tube; the thumb lies forward along the near side. A firm hold that pulls the rifle back
            // into the shoulder - never an open hand under it.
            // (the AK-74's, off its model: 30 mm across and 39 mm high round the same centre line - slimmer)
            // (the FAL's, off its model: 47 mm across and 55 mm high, all round the barrel, its centre 71 mm up)
            // (the arsenal's, off each model by the build: 38-45 mm across 53 mm up, the bottom 32-39 mm up - GunFactory.AkInfo)
            var akh = GunFactory.Ak74 ? GunFactory.AkInfo(GunFactory.Rifle) : null;
            float hx = GunFactory.Fal ? 0.0235f : akh != null ? akh.HandHalf + HG(124, 0f) : 0.023f, hy = GunFactory.Fal ? 0.0275f : akh != null ? 0.053f - akh.HandBottomY + HG(125, 0f) : 0.017f;
            // (8 Dec 2026, the owner's game shot beside the reference pictures: at the ready the support forearm came straight
            //  up out of the bottom edge at the eye, seen end-on - a bare lump filling the bottom right. In the references the
            //  hand is further out along the handguard and the forearm runs in from the lower left, seen from its side. rd: how
            //  much of the ready there is (none on the sights, where the hold stays as the owner set it)
            float rd = GunFactory.Fal ? 0f : 1f - Mathf.SmoothStep(0, 1, Mathf.Clamp01(aimT * 2.2f));      // (the sights hold is taken in the first half of the move up: the arc shot at 0.5 has it)
            var hc = gm.TransformPoint(new Vector3(0, GunFactory.Fal ? 0.0715f : 0.053f, gripL[w].z + (GunFactory.Fal ? 0f : HG(9, 0.01f) + HG(14, 0f) * rd)));      // (a little back toward the magazine: the elbow bends and the forearm comes up from below, the picture)
            var wr = new Wrap
            {
                c = hc, axis = f, ex = rs, ax = hx + 0.0072f, ey = hy + 0.0072f,
                // A fist round it, the way it is taught: the handguard sits IN the hand, not on the fingertips.
                // The knuckles under it, just to the near side of the bottom (100 deg round from the far side); the
                // palm and the heel of the hand pressed on its near-bottom corner; every finger laid round the bottom
                // and right up the far side to just under the gas tube (163 deg from knuckles that now sit under it,
                // instead of 158 from low on the near side; and the ends of the fingers were pulled deep into the
                // wood, so from behind the hand looked open and loose).
                knuckle = hc - rs * (0.174f * (hx + 0.0072f + 0.001f)) - u * (0.985f * (hy + 0.0072f + 0.001f)), first = 0, stop = 2.85f, press = -1f,
                // the thumb laid forward along the near side at its widest, nearly level: its last joint 45 mm ahead
                // of the hand's middle, the tip on along the wood - not climbing the side from a palm under it, tip
                // hooked forward (up from 10 mm over the centre line, 30 mm ahead)
                thumbJoint = hc - rs * (hx + 0.0075f) + u * (hy * 0.75f) + f * 0.028f,
            };
            // (owner, Dec 2026: laid forward along the side the thumb stood out straight and the hand read as open under the
            // rifle - the thumb goes up the near side and closes over the top edge of the wood towards the gas tube: a fist)
            wr.thumbTip = wr.thumbJoint + u * 0.024f + rs * 0.014f + f * 0.010f;
            if (GunFactory.Fal) { wr.thumbJoint = wr.knuckle - rs * HG(49, 0.02f) + u * HG(48, 0.015f) + f * HG(47, 0f); wr.thumbTip = wr.thumbJoint + f * 0.01f + rs * 0.02f; }      // (measured from the knuckles, not from the wood: the FAL's handguard is high over the hand, a place on it was past the thumb's reach and the thumb stood out at full stretch toward it whatever the place)      // (the FAL: folded across the top edge as on the AK, below - it stood up over the barrel)
            // the back of the hand along the bottom of the handguard, the wrist under its near side
            Vector3 mc = rs * 0.85f + u * 0.3f + f * 0.42f;      // (the hand a little oblique across the wood, as a hand lies there: square across it - forward 0.12 - the wrist was bent 42 deg to meet a forearm that comes up from behind)
            // (9 Dec 2026: the FAL on its sights - its hand across the wood showed the eye the whole back of the hand beside the
            //  receiver, a bare lump. On the sights it takes the low hold below with the others, blended in with the aim; at the
            //  ready it keeps the hold the owner set)
            var wrFal = wr; var mcFal = mc; var poleFal = g.pole; float amFal = GunFactory.Fal ? Mathf.SmoothStep(0, 1, Mathf.Clamp01(aimT * 2.2f)) : 1f;
            if (!GunFactory.Fal || aimT > 0.001f)
            {
                // (owner, Dec 2026: "the palm must be stuck to the rifle", "the thumb over the top", "a real grip") The
                // handguard lies IN the palm, the way a real hand takes it: the heel of the palm pressed on its near side,
                // the palm running down that side to the roots of the fingers just under it; the fingers round the bottom
                // and up the far side; the thumb up the near side and over the top. The hand points along the wood (not
                // up at it - pointed up, only the knuckles touched and the palm stood off the rifle), the wrist out to the
                // near side at the height of the bottom of the handguard, the elbow down under the rifle.
                float axr = hx + 0.0072f + 0.001f, eyr = hy + 0.0072f + 0.001f;
                float ka = HG(0, 355f) * Mathf.Deg2Rad;                                         // where round the wood the knuckles are (deg, 0 = far side, 90 = top)
                wr.knuckle = hc + rs * (Mathf.Cos(ka) * axr) + u * (Mathf.Sin(ka) * eyr); wr.stop = HG(4, 1.7f);      // the fingers up the far side to just under the top - not over it
                wr.thumbJoint = hc + u * (hy + 0.0065f) - rs * (hx * 0.5f) + f * 0.03f;
                wr.thumbTip = wr.thumbJoint + rs * 0.022f + f * 0.012f - u * 0.004f;
                mc = rs * HG(1, 0.5f) + u * HG(2, 0.5f) + f * HG(3, 0.8f);
                // On the sights the eye is right behind the rifle: fingers pointing up and forward rise over the receiver
                // into the sight picture (owner, Dec 2026). So with the aim the hand lies flatter, along under the wood.
                {
                    // (8 Dec 2026, the new first-person framing: the rifle comes in big from the bottom right and the eye looks
                    //  down along its right side - fingers up the far side and the thumb over the top showed over the receiver
                    //  at the ready too. The owner's pictures: the hand under the wood, only the thumb and part of the palm in
                    //  sight. So the low hold is the one at the ready as well as on the sights.)
                    float am = 1f;
                    var mcAim = rs * HG(11, 0.6f) + u * HG(12, 0.2f) + f * HG(13, 0.75f);
                    mc = Vector3.Lerp(mc.normalized, mcAim.normalized, am);
                    // (9 Dec 2026, the hand-point log on the sights: the fingers' ends stood 9 cm out to the far side at the bottom of the
                    //  picture - pressed into the wood past the stop, Settle opened them out again. A hand round an AK handguard as it
                    //  is: the first bone of each finger spans the bottom from the near corner, the second goes up the far side, the
                    //  last lies at the far-top edge. So on the sights the knuckles are at the near-bottom corner and the fingers go
                    //  round to the far side's middle, then straight on up it; their ends reach the top of the wood and no further -
                    //  4 cm under the sight line. Slimmer wood, further round the near side first. At the ready the owner's hold stays)
                    // (9 Dec 2026, the owner's second look: up the far side the fingers stood beside the receiver as a row of bare fingers,
                    //  7 cm from the bore. On the sights nothing of the hand is to be seen beside the gun: the fingers go under the wood
                    //  from the near-bottom corner to the far-bottom corner and what is left of them folds back under toward the palm -
                    //  a loose fist under the handguard, all of it in the shadow of the wood from where the eye is)
                    float kaSight = GunFactory.Fal ? 250f : GunFactory.Ak74 ? 215f : 250f;
                    float kaA = Mathf.Lerp(HG(45, kaSight), HG(10, 290f), rd) * Mathf.Deg2Rad;
                    var kAim = hc + rs * (Mathf.Cos(kaA) * axr) + u * (Mathf.Sin(kaA) * eyr);
                    wr.knuckle = Vector3.Lerp(wr.knuckle, kAim, am);
                    // the thumb along the near side, below the top edge of the wood, pointing forward: not over the top
                    // (owner, 9 Dec 2026, beside the modern shooter's picture: laid forward along the side the thumb stood straight
                    //  up the screen beside the wood, clear of it. It is folded across: its last joint at the top edge of the near
                    //  side, level with the middle of the hand, the tip lying in over the top of the wood)
                    var tjA = hc - rs * (hx + HG(36, -0.01f)) + u * (hy * HG(37, 0.9f)) + f * HG(38, -0.01f);
                    wr.thumbJoint = Vector3.Lerp(wr.thumbJoint, tjA, am);
                    wr.thumbTip = Vector3.Lerp(wr.thumbTip, tjA + f * HG(39, 0.008f) + u * HG(40, -0.002f) + rs * HG(41, 0.02f), am);
                }      // the hand straight on from the forearm, pointing forward along the wood, the palm up under it (owner's two photos, Dec 2026: "straight, not tilted" - wrist bent 4/2 deg, palm 1 mm on the wood; across it bent 57/60 deg)
                // (9 Dec 2026, the owner's shot beside the modern shooter's: the forearm run in slant from the lower left bent the
                //  wrist round (his red mark). As in those pictures the elbow is down under the rifle and a little back, the
                //  forearm comes up from the bottom edge with the sleeve, the wrist straight; the hand 6 cm further out along
                //  the wood, on the sights as well - there smaller, and more of it behind the receiver)
                // (owner, 9 Dec 2026, his shots beside the modern shooter's: with the elbow straight down and back the forearm
                //  was seen end-on, a stick standing up out of the bottom edge. In the pictures the elbow is out to the support
                //  side and down, and the forearm runs in on a slant from the lower corner, seen from its side, the arm nearly
                //  straight. So the elbow goes out: three quarters to the side at the ready, under the gun a little less on the
                //  sights, where the eye looks straight down the bore)
                g.pole = -ct.up * 0.8f - ct.right * Mathf.Lerp(HG(7, 0.45f), HG(15, 0.75f), rd) * s + ct.forward * Mathf.Lerp(HG(8, -0.35f), HG(16, -0.3f), rd);
                // (the hand turned across the wood as well was tried: its fingers went up the far side and over the top of
                //  the receiver again. It stays pointing along the wood; only the elbow goes out)
                // the fingers curl only half way up the far side, at the ready AND on the sights (9 Dec 2026: on the sights they
                // went on to the top of the wood - 97 deg from the far bottom corner - and the arm was hidden to keep them out
                // of the sight picture; now they stop under the line and the arm stays)
                float stopSight = GunFactory.Fal ? 0.9f : GunFactory.Ak74 ? 1.5f : 0.9f;      // (round to the far-bottom corner, 300 deg)
                wr.stop = Mathf.Lerp(HG(44, stopSight), HG(17, 1.15f), rd); wr.press = rd > 0.5f ? -1f : -2f;
                // (and on the sights the thumb does not fold over the top of the wood - there, 20 cm from the eye, it stood beside
                //  the rear sight as a big bare lump: it lies low along the near side, pointing forward, as the fingers' ends stop
                //  low on the far side. The owner's fold over the top stays at the ready)
                var tjLow = hc - rs * (hx + 0.004f) + u * (hy * (GunFactory.Fal ? -0.35f : 0.25f)) - f * 0.01f; var ttLow = tjLow + f * 0.032f + u * 0.003f;      // (the FAL's fat handguard reaches to a centimetre under its sight line: its thumb lies below the middle)
                wr.thumbJoint = Vector3.Lerp(tjLow, wr.thumbJoint, rd); wr.thumbTip = Vector3.Lerp(ttLow, wr.thumbTip, rd);
            }
            if (GunFactory.Fal && amFal < 0.999f)
            {
                wr.knuckle = Vector3.Lerp(wrFal.knuckle, wr.knuckle, amFal); wr.thumbJoint = Vector3.Lerp(wrFal.thumbJoint, wr.thumbJoint, amFal); wr.thumbTip = Vector3.Lerp(wrFal.thumbTip, wr.thumbTip, amFal);
                wr.stop = Mathf.Lerp(wrFal.stop, wr.stop, amFal); if (amFal < 0.5f) wr.press = wrFal.press;
                mc = Vector3.Slerp(mcFal.normalized, mc.normalized, amFal); g.pole = Vector3.Lerp(poleFal, g.pole, amFal);
            }
            if (FwdHold) ForwardHold(ref g, gm, s, hc, hx, hy, GunFactory.Fal ? 2 : GunFactory.Ak74 ? 1 : 0);
            else
            {
                g.wrist = wr.knuckle - mc.normalized * 0.085f; g.rot = Basis(mc, f * s); g.wrap = wr; g.wrapW = 1;
                if (!GunFactory.Fal) g.wrist += u * HG(5, 0f) - rs * HG(6, 0f);
            }
        }
        else if (w == PKM && kind == 0)
        {
            // All 5 real Meshy GPMGs have NO vertical foregrip -> support hand grips cleanly UNDER the gas tube / handguard
            // ahead of the ammo box on BOTH Right shoulder (left hand supports) and Left shoulder (right hand supports).
            var gmeta = GunFactory.GpmgInfo(mgKind);
            int mgHoldKey = mgKind == 0 ? 4 : mgKind == 1 ? 5 : 5 + mgKind; // 4 PKM, 5 M249, 7 HK MG5, 8 M240B, 9 PKP
            float hx = mgKind == 0 || mgKind == 4 ? 0.028f : 0.032f;
            float hy = mgKind == 0 || mgKind == 4 ? 0.018f : 0.024f;
            float gripZ = Mathf.Clamp(gripL[w].z - HG(74, 0.03f), 0.24f, 0.34f); // within anatomical arm reach on both shoulders
            var hc = gm.TransformPoint(new Vector3(0f, gmeta.GripLV.y + hy * 0.7f, gripZ));
            var wr = new Wrap
            {
                c = hc, axis = f, ex = rs, ax = hx + 0.0072f, ey = hy + 0.0072f,
                knuckle = hc - rs * (0.174f * (hx + 0.0072f + 0.001f)) - u * (0.985f * (hy + 0.0072f + 0.001f)), first = 0, stop = 2.6f, press = -1f,
            };
            wr.thumbJoint = hc - rs * (hx - 0.008f) + u * (hy * 0.9f) - f * 0.01f; wr.thumbTip = wr.thumbJoint + f * 0.008f - u * 0.002f + rs * 0.02f;
            Vector3 mc = rs * 0.85f + u * 0.3f + f * 0.12f;
            if (FwdHold) ForwardHold(ref g, gm, s, hc, hx, hy, mgHoldKey);
            else { g.wrist = wr.knuckle - mc.normalized * 0.085f; g.rot = Basis(mc, f * s); g.wrap = wr; g.wrapW = 1; }
        }
        else if (w == Sniper && svdWrap)
        {
            const float hr = 0.0247f;
            var hc = gm.TransformPoint(new Vector3(0, 0.043f, gripL[w].z - HG(73, 0.0f)));
            var wr = new Wrap
            {
                c = hc, axis = f, ex = rs, ax = hr + 0.0072f, ey = hr + 0.0072f,
                knuckle = hc - rs * (0.819f * (hr + 0.0072f + 0.001f)) - u * (0.574f * (hr + 0.0072f + 0.001f)), first = 0, stop = 3.3f, press = -1f,
                thumbJoint = hc - rs * (hr + 0.0075f) - u * 0.004f + f * 0.045f,
            };
            wr.thumbJoint = hc - rs * (hr - 0.01f) + u * (hr * 0.9f) - f * 0.01f; wr.thumbTip = wr.thumbJoint + f * 0.008f - u * 0.002f + rs * 0.02f;
            Vector3 mc = rs * 0.85f + u * 0.3f + f * 0.12f;
            if (FwdHold) ForwardHold(ref g, gm, s, hc, hr, hr, 3);
            else { g.wrist = wr.knuckle - mc.normalized * 0.085f; g.rot = Basis(mc, f * s); g.wrap = wr; g.wrapW = 1; }
        }
        else
        {
            // wrapped round the handguard from underneath, thumb forward along its side
            Vector3 fingers = rs * 0.72f + u * 0.5f;
            g.wrist = gm.TransformPoint(gripL[w]) - fingers.normalized * 0.05f - u * 0.02f - rs * 0.006f; g.rot = Basis(fingers, f);
            // as in the video from the owner: the lower handguard lies in the palm, the fingers wrap up its far side
            // and stop on the wood - not over the gas tube - and the thumb lies forward along the near side
            g.i = 0.98f; g.m = 1.04f; g.r = 1.04f; g.l = 1f; g.t = 0.4f;
        }
        return g;
    }

    void Arms(int w, bool scoped)
    {
        settleW = w == Knife ? -1 : w;
        if (!arms) return;
        arms.gameObject.SetActive(!scoped);
        if (scoped) return;
        var ct = cam.transform; float dt = Mathf.Max(GameStart.MenuOpen ? Mathf.Min(Time.unscaledDeltaTime, 0.1f) : Time.deltaTime, 1e-4f);
        for (int h = 0; h < 2; h++)
        {
            for (int i = 0; i < 3; i++) arm[h][i].localRotation = armRest[h][i];
            arm[h][0].localPosition = armRestPos[h][0]; arm[h][1].localPosition = armRestPos[h][1]; arm[h][2].localPosition = armRestPos[h][2];
            for (int i = 0; i < 5; i++) for (int j = 0; j < 3; j++) if (fing[h][i][j]) fing[h][i][j].localRotation = fingRest[h][i][j];
        }
        // shoulders just under and in front of the eye, turned with the view. The body copy stands bladed the
        // way a right-handed shooter does (support shoulder forward); on the support-side shoulder the
        // stance is the mirror of that, or the new support arm could not reach the handguard
        float k = Mathf.SmoothStep(0, 1, (shoulderT + 1) * 0.5f);       // 1 the right hand fires, 0 the left one does
        arms.rotation = ct.rotation;
        var line = ct.InverseTransformVector(arm[1][0].position - arm[0][0].position);
        float blade = Mathf.Atan2(line.z, -line.x) * Mathf.Rad2Deg;
        // the mocap pose is bladed (support shoulder forward): turn the body so both shoulders are square to
        // the target, the same from either shoulder
        arms.rotation = ct.rotation * Quaternion.Euler(0, -blade, 0);
        var mid = (arm[0][0].position + arm[1][0].position) * 0.5f;
        arms.position += ct.position + ct.rotation * new Vector3(0, -0.34f, 0.105f) - mid;  // body well under the view
        // The stock is IN the shoulder: the body is brought to the rifle so that the pocket of the firing
        // shoulder (just inside the joint, below the collar bone) sits on the butt plate, and stays on it
        // through recoil, sway and the ready postures. Without this the arms held the rifle out in front like
        // a pistol, with air between the butt and the man.
        if (w != Knife && player.SwimBlend < 0.5f)
        {
            int fa = k >= 0.5f ? 0 : 1; float fs = fa == 0 ? 1 : -1;
            var pocket = arm[fa][0].position - ct.right * (0.05f * fs) + ct.up * 0.03f + ct.forward * 0.055f;
            var plate = holder[w].TransformPoint(butt[w]);
            float seat = (1 - 0.45f * Mathf.SmoothStep(0, 1, sprintT)) * (1 - Mathf.Abs(Mathf.Sin(k * Mathf.PI)) * 0.6f) * (deadT > 1.05f ? 1 - Sm(deadT, 1.05f, 1.4f) : 1);
            // (15 Dec 2026: the launcher off the shoulder to be loaded, stood muzzle-up in front of him - the shoulder does not go
            //  down with its butt: the body followed it 13 cm down and the working hand could not reach the round at the muzzle)
            if (w == Launcher && Playing(reloadAnim) && reloadAnim.weapon == Launcher) { float ru = U(reloadAnim); seat *= 1 - Sm(ru, 0f, 0.16f) * (1 - Sm(ru, 0.84f, 0.95f)); }
            // ... but never so far up that his own chest rig fills the bottom of the picture: the shoulder comes
            // back and across to the stock in full, and up only a little (the rest of the rise is the shrug of
            // the shoulder into the stock, which the eye behind the sights never sees)
            var local = ct.InverseTransformVector(plate - pocket);
            local.y = Mathf.Min(local.y, 0.1f);
            var shift = ct.TransformVector(Vector3.ClampMagnitude(local, 0.3f)) * seat;
            arms.position += shift;
            shoulderGap = Vector3.Distance(plate, pocket + shift);
        }

        if (player.SwimBlend > 0.5f) { arm[0][0].localScale = arm[1][0].localScale = Vector3.one; SwimArms(); return; }
        // finger on the trigger only when he fires (owner, 14 Dec 2026: "straight along the frame, outside the guard, at the
        // ready, walking, standing and running - and on the sights - until the moment he decides to fire; then only the pad of
        // its last joint goes in to the blade, and 0.45 s after the last shot it comes out again". It went in on the sights before)
        bool onTarget = Time.time - lastFireT < 0.45f || Time.time - WeaponController.LastShotTime < 0.45f;
        if (seatSide != WorkSide) { seatSide = WorkSide; for (int i = 0; i < Slots; i++) { seatOfs[i, 0] = seatOfs[i, 1] = Vector3.zero; seatTries[i, 0] = seatTries[i, 1] = 0; } }      // (each shoulder finds its own seats: the right's were carried over to the left)
        trigT = TrigForce >= 0 ? TrigForce : Mathf.MoveTowards(trigT, onTarget && !Playing(reloadAnim) && !switching ? 1 : 0, dt / 0.06f);

        var gm = model[w];
        arm[1][0].localScale = w == Knife ? Vector3.one * 0.001f : Vector3.one;      // the knife is a one-hand job
        arm[0][0].localScale = Vector3.one;
        // (owner, 9 Dec 2026: NO hand is ever put out of the picture by scaling it away. The firing hand was hidden at the
        //  ready and on the sights, and the support arm on the rifle's sights, to keep fingers out of the sight picture. Both
        //  are in the world now, all the time: with the butt in the shoulder and the gun seen through its own camera the
        //  hand on the grip is under the receiver, and on the sights the support fingers stop on the far side of the wood,
        //  under the line - FingersOverSights measures it, the test reads it)
        if (w == Knife && nadeKind >= 0 && nadeModel && NadeArms(ct, dt)) return;
        if (w == Knife)
        {
            // the knife: a closed fist placed where the knife animation puts the knife; then the knife is put
            // into the fist (handle through it, blade out of the index side)
            var hf = holder[w]; Vector3 hfF = hf.forward, hfU = hf.up, hfR = hf.right;
            Vector3 kf = hfF * 0.85f - hfR * 0.35f, ka = hfU * 0.9f + hfF * 0.25f;
            // which grip: the knife is turned in the hand during the wind-up of a reverse-grip attack and
            // turned back as the arm recovers
            bool attacking = Playing(knifeAnim); float ku = attacking ? U(knifeAnim) : 1;
            float wantRev = attacking && ReverseGrip(knifeKind) && ku < 0.8f ? 1 : 0;
            reverseT = Mathf.MoveTowards(reverseT, wantRev, dt / 0.13f);
            float rv = Mathf.SmoothStep(0, 1, reverseT), turning = Mathf.Sin(rv * Mathf.PI);
            // The fist is BUILT ROUND THE HANDLE (see KnifeFist): the hand is put where the knife animation wants it
            // with the fingers left alone, the handle's line through the fist is worked out from the hand, each
            // finger is wrapped round that line joint by joint, and the knife is then laid on the same line.
            // While the knife turns in the hand (forward grip <-> reverse grip) the fist opens just enough.
            float open = turning * 0.9f;
            Place(0, new Grip { wrist = hf.position - kf.normalized * 0.07f, rot = Basis(kf, ka), pole = -ct.up + ct.right * 0.7f - ct.forward * 0.2f });
            if (midH[0] && idxH[0] && litH[0] && KnifeFist(0, KnifeHandleR, open, rv, out var axisAt, out var toIndex, out var knuckles))
            {
                // blade out of the thumb side, edge towards the knuckles (forward grip); half a turn about the
                // knuckle direction puts the blade out of the little-finger side with the edge still outwards
                var kr = Quaternion.AngleAxis(180f * rv, knuckles) * Quaternion.LookRotation(toIndex, -knuckles);
                gm.SetPositionAndRotation(axisAt + (kr * Vector3.forward) * KnifeSeat, kr);
            }
            return;
        }
        // The rifle is held well out in front: the body comes forward with it far enough for the support hand to
        // close on the handguard (an arm that cannot reach leaves an open hand hanging short of it).
        fitArm = -1;
        if (!Playing(reloadAnim) && sprintT < 0.01f && deadT <= 0)
        {
            int sa = k >= 0.5f ? 1 : 0; float ss = sa == 1 ? 1 : -1;
            var sgrip = Support(w, ss, 0); var sh = arm[sa][0].position; var handLine = (sgrip.rot * Vector3.forward).normalized;
            // (9 Dec 2026: the grip's wrist is set 8 cm behind the knuckle, but Place moves the wrist on until the middle knuckle
            //  is on its mark - by the hand's own metacarpal, which is not 8 cm. The shoulder is placed for the wrist as it will be)
            float metaLen = midH[sa] && arm[sa][2] ? Vector3.Distance(midH[sa].position, arm[sa][2].position) : 0.08f;
            var want = sgrip.wrapW > 0.01f ? sgrip.wrap.knuckle - handLine * metaLen : sgrip.wrist;
            float reach = (Vector3.Distance(arm[sa][0].position, arm[sa][1].position) + Vector3.Distance(arm[sa][1].position, arm[sa][2].position)) * 0.95f;
            float over = Vector3.Distance(sh, want) - reach;
            SupportStretch = 1; SupportReachFwd = 0; SupportDrop = 0;
            if (over > 0 && (w == PKM || w == Sniper) && !FwdHold)
            {
                // A machine gun's or the SVD's handguard is further out and higher than a rifle's. Bringing the whole
                // body up and across to it put the support shoulder right under the eye: the upper arm, 1.34 times life
                // size, filled the bottom left of the picture as a big lump of sleeve. Here the body comes only
                // FORWARD (the shoulders square behind the gun, nothing raised into the view), and what reach is still
                // missing is taken up in the arm itself - elbow and wrist slid a little along their bones, as every
                // shooter's viewmodel arms do (at most a quarter longer). The hand's place on the gun is unchanged.
                float fw = Mathf.Max(0, Vector3.Dot((want - sh).normalized, ct.forward));
                arms.position += ct.forward * (Mathf.Min(over, 0.25f) * fw);
                sh = arm[sa][0].position;
                // ... and the support shoulder alone goes on forward (a gunner leans his weight into a heavy gun and
                // reaches with that shoulder) until the hand is at 74 per cent of the arm's length (85 left the elbow and a piece of sleeve in the bottom left with the PKM): the arm bends, and
                // the elbow drops under the gun, out of the picture. A straight arm ran from the shoulder by the eye to
                // the hand in one line of sleeve across the bottom left. The firing shoulder stays on the butt plate.
                // Forward, but never into the picture: the shoulder is kept under the bottom edge of the view, with
                // room (30 cm) for the round of the shoulder and the sleeve over it (forward alone, 22 cm, brought the round of the
                // shoulder itself into the bottom left). Kept under, it is further from the hand; the reach is worked
                // out again from there (a few rounds, as each move changes the other).
                {
                    float tanH = Mathf.Tan(ViewFovNow * 0.5f * Mathf.Deg2Rad) * urbanEdge, bend = reach / 0.95f * 0.74f, fwd = 0, down = 0;
                    var sh0 = sh;
                    for (int it = 0; it < 3; it++)
                    {
                        var v = want - sh; float b = Vector3.Dot(v, ct.forward);
                        float disc = b * b - (v.sqrMagnitude - bend * bend);
                        float t = Mathf.Clamp(disc >= 0 ? b - Mathf.Sqrt(disc) : b, 0, 0.22f - fwd);
                        sh += ct.forward * t; fwd += t;
                        var lc = ct.InverseTransformPoint(sh); float yMax = -(Mathf.Max(lc.z, 0) * tanH + 0.3f);
                        if (lc.y > yMax) { float dy = Mathf.Min(lc.y - yMax, 0.45f - down); lc.y -= dy; down += dy; sh = ct.TransformPoint(lc); }
                    }
                    arm[sa][0].position = sh; SupportReachFwd = fwd; SupportDrop = down;
                }
                float d = Vector3.Distance(sh, want);
                if (d > reach)
                {
                    float st = Mathf.Min(d / reach, 1.12f); SupportStretch = st;      // (1.12, 9 Dec 2026: life-size arms, the reach found by the shoulder's place, not a stretched arm)
                    arm[sa][1].localPosition = armRestPos[sa][1] * st; arm[sa][2].localPosition = armRestPos[sa][2] * st;
                }
            }
            // (the whole body used to come forward here when the hand was short of the handguard - and took the firing shoulder off
            //  the butt plate with it, 24 cm at the aim. Now the support shoulder alone goes to its distance, below)
            // THE SUPPORT ARM NEARLY STRAIGHT (owner, 9 Dec 2026, beside the modern shooter's pictures: the arm reaches out to the
            // handguard on a slant from the lower corner, extended - not folded 50-80 deg at the elbow with the forearm standing
            // up out of the bottom edge). The shoulders sit 34 cm under the eye and these arms are 1.26 life size: from there the
            // hand on the wood is reached with the elbow bent 50-80 deg. So the support shoulder alone goes away from the hand,
            // back and down along the line of the arm, until the elbow is bent only SupportBend deg - the shoulder itself kept
            // under the bottom edge of the picture, as the machine gun's is above. Only this one bone is moved, behind the camera.
            {
                var shN = arm[sa][0].position; float a1 = Vector3.Distance(arm[sa][0].position, arm[sa][1].position), b1 = Vector3.Distance(arm[sa][1].position, arm[sa][2].position);
                float bendWant = HG(50, SupportBend) * Mathf.Deg2Rad, dWant = Mathf.Sqrt(a1 * a1 + b1 * b1 + 2 * a1 * b1 * Mathf.Cos(bendWant)), d0 = Vector3.Distance(shN, want);
                SupportShoulderBack = 0;
                if (Mathf.Abs(d0 - dWant) > 0.005f || true)
                {
                    // (9 Dec 2026, the owner's second look: the wrist still bent 31-36 deg, the forearm coming at the hand from the side.
                    //  The shoulder goes behind the hand ON THE HAND'S OWN LINE - the metacarpals' direction, back through the wrist -
                    //  so the forearm runs on into the hand. Only the elbow's small bend (SupportBend) takes it off the line, and the
                    //  shoulder is kept to the support side (12 cm at least) and under the bottom edge, as before)
                    // (9 Dec 2026, third look: pushed down and out by the clamps and pulled back in to its distance turn about, the
                    //  shoulder ended one frame further than the arm is long and the next nearer - the elbow 8 deg, then 39. Now the
                    //  shoulder is always EXACTLY the reach from the hand, on the arm's line; where that puts it in the picture the line
                    //  is turned - steeper until it is under the bottom edge, further out until it is 12 cm to the support side)
                    // (fourth look: the reach steered frame by frame from the measured elbow swung between 8 and 52 deg - the wrap's
                    //  passes move the wrist after the shoulder was set. The shoulder is now set again inside Place, for the wrist
                    //  as each pass has it: the elbow is SupportBend exactly, with nothing carried from one frame to the next)
                    var armDir = sgrip.armLine.sqrMagnitude > 0.5f ? sgrip.armLine.normalized : handLine; if (armDir.sqrMagnitude < 1e-6f) armDir = ct.forward;
                    fitArm = sa; fitReach = dWant; fitDir = armDir;
                    var sh2 = SupportShoulderAt(want, armDir, ss, dWant);
                    arm[sa][0].position = sh2; SupportShoulderBack = Vector3.Distance(shN, sh2);
                    // (feedback: the arm as it stood last frame - the wrap's passes leave the wrist short of its target; the shortfall goes on the reach, within 8 cm)

                }
            }
        }
        // which hand does what: k = 1 the right hand fires, 0 the left one does (support-side shoulder)
        bool reloading = Playing(reloadAnim) && reloadAnim.weapon == w || w == AK && (Playing(inspectAnim) || inspFade > 0);
        float free = Mathf.SmoothStep(0, 1, sprintT);
        // dying: the support hand goes first, the firing hand a second after it (whichever hand that is)
        float drop = deadT > 0 ? Sm(deadT, 0.05f, 0.6f) : 0, release = deadT > 0 ? Sm(deadT, 1.05f, 1.5f) : 0;
        // (14 Dec 2026: the sprint is a low ready with both hands on - the support hand no longer drops to pump by the pouches)
        Grip SupLive(float s) => reloading ? Grip.Mix(Support(w, s, lhA), Support(w, s, lhB), lhK) : free > 0.001f && SprintHandOff ? Grip.Mix(Support(w, s, 0), Support(w, s, 6), free) : Support(w, s, 0);
        Grip Sup(float s)
        {
            var g0 = drop > 0.001f ? Grip.Mix(SupLive(s), Limp(-s, deadT), drop) : SupLive(s);
            // (the support forearm's line as the arm stood last frame, damped: the hand's own line is laid on it - ForwardHold)
            // (fifth look: it was read HERE, before the arm is solved - the body's own animated arm, the same 22 deg in and
            //  10 down for every gun. It is read at the end of Place now, from the arm as it was really laid)
            return g0;
        }
        Grip Fir(float s) => release > 0.001f ? Grip.Mix(Firing(w, s), Limp(s, deadT - 1f), release) : Firing(w, s);
        // The firing shoulder where a man's is behind a shouldered rifle (owner, Dec 2026, measured at the ready: seated on the
        // butt plate it stood 4 cm in FRONT of his eye and 18 cm from the wrist it serves - an arm of two bones folded 147 deg
        // on itself: with the elbow let up beside his head the wrist was straight and a block of sleeve filled the right of
        // the picture, with the elbow down at his ribs the forearm stood on end under the grip and the wrist broke 116 deg).
        // The shoulder goes back behind the eye and a little up and out, 80 per cent of the arm's length from the wrist: the
        // elbow hangs under that line by his ribs, out of the picture, and the forearm comes up to the grip from below and
        // behind at about 40 deg. Only this one bone is moved, behind the camera; the support arm and the gun are as they were.
        FiringShoulderBack = 0;
        if (w != Knife && deadT <= 0 && FiringShoulderW > 0 && (k > 0.999f || k < 0.001f))
        {
            int fa2 = k > 0.5f ? 0 : 1; float fs2 = fa2 == 0 ? 1 : -1; var gF = Fir(fs2);
            float len = Vector3.Distance(arm[fa2][1].position, arm[fa2][0].position) + Vector3.Distance(arm[fa2][2].position, arm[fa2][1].position);
            // (9 Dec 2026: on the sights as well - left where the butt seating put it, 20 cm from the wrist, the arm of two long bones
            //  was folded on itself to 30 deg inside and the wrist wrung 50-100 deg. There the shoulder goes down and back from the
            //  grip, two thirds of the arm's length off: the elbow hangs under, the forearm comes up to the grip at 45 deg)
            // (9 Dec 2026: tried on the sights too, the shoulder down and back from the grip - the forearm then came UP to a hand
            //  that points forward and down off the grip, and the wrist broke 100 deg. Not on the sights: there the butt is back
            //  in his shoulder, the elbow 139 deg open and the wrist 52 deg - the pistol-grip hold with the elbow let down)
            float aA = Mathf.SmoothStep(0, 1, aimT);
            var want2 = gF.wrist + (-ct.forward + ct.up * Mathf.Lerp(0.22f, 0.08f, aA) + ct.right * (0.10f * fs2)).normalized * (0.80f * len);      // (up 0.22, 9 Dec 2026: the forearm nearer the line of the hand; on the sights the shoulder a little below the hand)
            float wS = FiringShoulderW * (1 - Mathf.SmoothStep(0, 1, sprintT));
            var p0 = arm[fa2][0].position; arm[fa2][0].position = Vector3.Lerp(p0, want2, wS); FiringShoulderBack = Vector3.Distance(p0, arm[fa2][0].position);
        }
        double tH = PT(); var gr0 = k > 0.999f ? Fir(1) : k < 0.001f ? Sup(-1) : Grip.Mix(Sup(-1), Fir(1), k);
        var gr1 = k > 0.999f ? Sup(1) : k < 0.001f ? Fir(-1) : Grip.Mix(Fir(-1), Sup(1), k); PA("holds (Sup/Fir)", tH);
        double tPl = PT(); Place(0, gr0); Place(1, gr1); PA("place (both)", tPl);
        if (ReloadFingers && (RocketMode & 2) != 0 && reloading && w == Launcher && rocket && rocket.gameObject.activeSelf && lhA == 7 && lhB == 7 && (k > 0.999f || k < 0.001f))
        {
            // The round is in his HAND: where the arm cannot reach the place the round was drawn at (coming over the
            // shoulder out of the pack it was up to an arm's length from the hand, which closed on air beside it), the
            // round comes to the hand - all of the way until it is at the mouth of the tube, none once it is going down the bore
            int wh = k > 0.5f ? 1 : 0; float keepOn = 1 - Sm(U(reloadAnim), 0.6f, RpgSeatAt);
            rocket.position += wristMissV[wh] * keepOn; RocketBrought = Mathf.Max(RocketBrought, wristMissV[wh].magnitude * keepOn);
            // ... and the hand is laid on it again where it now is (its fingers had been aimed at the round where it was drawn,
            // half a metre off: they stood out straight)
            if (wristMissV[wh].magnitude * keepOn > 0.004f && fingRest[wh] != null)
            {
                for (int i = 0; i < 5; i++) if (fingRest[wh][i] != null) for (int j = 0; j < 3; j++) if (fing[wh][i][j]) fing[wh][i][j].localRotation = fingRest[wh][i][j];
                Place(wh, wh == 1 ? Sup(1) : Sup(-1));
            }
        }
    }

    // Breaststroke, seen from the swimmer's own eyes (owner, 10 Dec 2026, a picture from the harbour: "the fingers and a
    // piece of the uniform - a glitch?"). It was a front crawl: its recovery swung each hand round from the hip, over the
    // water and in past the camera - a hand a few centimetres from the lens, a pink lump in the bottom corner, the other
    // hand palm up out in front. Now both hands stay ahead of him the whole way, as a swimmer sees his own stroke: together
    // out in front, sweep out and down, round and in under the chin (never nearer than 28 cm to the eye), together, and
    // shoot forward again; palms down, turned out on the sweep. The rifle is on his back, as before.
    static readonly Vector3[] BreastKeys =
    {
        new Vector3(0.06f, -0.22f, 0.60f),   // 0.00 together, full reach
        new Vector3(0.20f, -0.24f, 0.56f),   // the catch: out
        new Vector3(0.32f, -0.29f, 0.46f),   // the sweep, widest
        new Vector3(0.22f, -0.35f, 0.33f),   // in and down
        new Vector3(0.09f, -0.34f, 0.29f),   // together under the chin
        new Vector3(0.07f, -0.29f, 0.38f),   // shooting forward
        new Vector3(0.06f, -0.23f, 0.54f),   // gliding
    };
    static readonly float[] BreastAt = { 0f, 0.14f, 0.32f, 0.47f, 0.58f, 0.70f, 0.86f };
    public static Vector3 BreastHand(float t)
    {
        t = Mathf.Repeat(t, 1f); int n = BreastAt.Length, i = n - 1;
        for (int k = 0; k < n - 1; k++) if (t < BreastAt[k + 1]) { i = k; break; }
        float a = BreastAt[i], b = i + 1 < n ? BreastAt[i + 1] : 1f, u = (t - a) / (b - a);
        Vector3 P(int k) => BreastKeys[(k % n + n) % n];
        Vector3 p0 = P(i - 1), p1 = P(i), p2 = P(i + 1), p3 = P(i + 2);
        // (Catmull-Rom through the keys: no corner anywhere on the way round)
        return 0.5f * (2f * p1 + (-p0 + p2) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u * u + (-p0 + 3f * p1 - 3f * p2 + p3) * u * u * u);
    }
    public static float SwimNearest = 9f;      // for the test: the nearest a hand came to the eye (m), since it was last read
    void SwimArms()
    {
        settleW = -1;
        var ct = cam.transform; float moving = Mathf.Clamp01(player.Speed / PlayerController.SwimSpeed);
        float t = player.SwimPhase / (2 * Mathf.PI);
        float sweep = Mathf.Sin(Mathf.Clamp01((Mathf.Repeat(t, 1f) - 0.08f) / 0.45f) * Mathf.PI);     // the palms turned out on the sweep
        for (int h = 0; h < 2; h++)
        {
            float s = h == 0 ? 1 : -1;
            var k = BreastHand(t); var p = new Vector3(s * k.x, k.y, k.z);
            // treading water when he is not going anywhere: small sculling circles out in front
            var tread = new Vector3(s * (0.24f + Mathf.Cos(player.SwimPhase * 1.5f + h * Mathf.PI) * 0.07f), -0.29f + Mathf.Sin(player.SwimPhase * 1.5f) * 0.03f, 0.40f + Mathf.Sin(player.SwimPhase * 1.5f + h * Mathf.PI) * 0.05f);
            p = Vector3.Lerp(tread, p, moving);
            if (p.magnitude < 0.28f) p = p.normalized * 0.28f;
            SwimNearest = Mathf.Min(SwimNearest, p.magnitude);
            var fingers = ct.forward + ct.right * s * Mathf.Lerp(0.15f, 0.55f, sweep * moving) + ct.up * 0.24f;      // (the hand's back to the eye over the forearm, not hidden behind the cuff)
            var across = -ct.right * s * Mathf.Lerp(1f, 0.6f, sweep * moving) + ct.up * Mathf.Lerp(0.12f, 0.75f, sweep * moving);     // knuckle line: palm down, turned out on the sweep
            Place(h, new Grip { wrist = ct.TransformPoint(p), rot = Basis(fingers, across), pole = -ct.up * 1.0f + ct.right * s * 0.45f - ct.forward * 0.3f, bare = 1f });
        }
    }

    float shoulderGap = -1;
    /// <summary>For the test: the support arm's shoulder and elbow in the camera's viewport (x, y from 0 to 1 on the screen; off it below 0 or above 1).</summary>
    public (Vector3 shoulder, Vector3 elbow) SupportArmViewport()
    {
        if (!arms || !cam) return (Vector3.zero, Vector3.zero);
        int sa = Mathf.SmoothStep(0, 1, (shoulderT + 1) * 0.5f) >= 0.5f ? 1 : 0;
        return (cam.WorldToViewportPoint(arm[sa][0].position), cam.WorldToViewportPoint(arm[sa][1].position));
    }
    public string PoseDebug()
    {
        var ctp = cam.transform; string V(Vector3 p) { var l = ctp.InverseTransformPoint(p); return $"({l.x * 100:F0},{l.y * 100:F0},{l.z * 100:F0})"; }
        int w = Shown; var sb = new System.Text.StringBuilder();
        if (holder[w]) sb.Append($"gun {V(holder[w].position)} turned {Quaternion.Angle(ctp.rotation, holder[w].rotation):F0} deg, butt plate {V(holder[w].TransformPoint(butt[w]))}; ");
        for (int h = 0; h < 2; h++) if (arm[h][0]) sb.Append($"{(h == 0 ? "right" : "left")} shoulder {V(arm[h][0].position)} elbow {V(arm[h][1].position)} wrist {V(arm[h][2].position)}; ");
        return sb.ToString() + "cm from the eye (right, up, forward)";
    }
    public static float FiringShoulderW = 1f, FiringShoulderBack, FireWristAlign = 0.75f, TrigForce = -1f; readonly Vector3[] fireFore = new Vector3[2];      // (TrigForce >= 0: the trigger finger held at that point of its way, for the hand shots)
    public string ShoulderDebug() => $"butt plate to the shoulder pocket {(shoulderGap < 0 ? "-" : (shoulderGap * 100).ToString("F1") + " cm")}";

    // how far each wrist ended up from where its grip wants it (0 = the arm reached)
    /// <summary>How the rifle is rolled as the eye sees it (degrees; + its top to the left, in toward the body).</summary>
    public float CantDeg()
    {
        int w = Shown; if (!holder[w]) return 0;
        var up = cam.transform.InverseTransformDirection(holder[w].up);
        return Mathf.Atan2(-up.x, up.y) * Mathf.Rad2Deg;
    }
    /// <summary>How far each wrist is bent, right then left: the angle between the forearm and the line from the wrist to the
    /// middle knuckle (0 = the hand straight on the arm), and how far each elbow is bent.</summary>
    public string WristDebug()
    {
        var sb = new System.Text.StringBuilder();
        for (int h = 0; h < 2; h++)
        {
            if (!arm[h][0] || !midH[h]) continue;
            Vector3 fore = arm[h][2].position - arm[h][1].position, hand = midH[h].position - arm[h][2].position, up = arm[h][1].position - arm[h][0].position;
            WristBend[h] = Vector3.Angle(fore, hand); ElbowBend[h] = Vector3.Angle(up, fore);
            var across = idxH[h] && litH[h] ? (idxH[h].position - litH[h].position).normalized : Vector3.zero;
            WristSide[h] = across.sqrMagnitude > 0.5f ? Mathf.Abs(Mathf.Asin(Mathf.Clamp(Vector3.Dot(fore.normalized, across), -1f, 1f)) * Mathf.Rad2Deg) : 0;      // (the forearm's lean toward the index or the little finger's side)
            sb.Append($"{(h == 0 ? "right" : "left")} wrist bent {WristBend[h]:F0} deg (side {WristSide[h]:F0}), elbow {ElbowBend[h]:F0} deg; ");
        }
        return sb.ToString();
    }
    public static readonly float[] WristBend = new float[2], ElbowBend = new float[2], WristSide = new float[2];
    public string ArmsDebug() => $"wrist miss right {wristMiss[0] * 100:F1} cm, left {wristMiss[1] * 100:F1} cm, middle knuckle off its place right {knuckleMiss[0] * 1000:F0} mm, left {knuckleMiss[1] * 1000:F0} mm; {WrapDebug}";
    readonly float[] wristMiss = new float[2], knuckleMiss = new float[2]; readonly Vector3[] wristMissV = new Vector3[2], wrapAt = new Vector3[2]; readonly int[] reachFrame = new int[2]; readonly float[] reachUsed = new float[2]; public static float ReloadReach;

    // put a hand on its grip: arm bent onto the wrist point, hand turned, fingers curled
    readonly Vector3[] poleSoft = new Vector3[2]; readonly bool[] poleLive = new bool[2];
    readonly Quaternion[] wristRot = new Quaternion[2]; readonly Vector3[] wristPrev = new Vector3[2], wristVel = new Vector3[2]; readonly bool[] wristLive = new bool[2];
    int fitArm = -1; float fitReach; Vector3 fitDir; string holdDbg = "";
    /// <summary>Where the support shoulder goes for a wrist at 'want': exactly 'reach' from it, back along the arm's line -
    /// the line turned steeper until the shoulder is under the bottom edge of the picture, and further out until it is
    /// to the support side. The distance is never changed, so the elbow's bend is exactly the one asked for.</summary>
    Vector3 SupportShoulderAt(Vector3 want, Vector3 armDir, float ss, float reach)
    {
        var ct = cam.transform; float tanH2 = Mathf.Tan(ViewFovNow * 0.5f * Mathf.Deg2Rad) * urbanEdge;
        var ll = ct.InverseTransformDirection(armDir); float el = Mathf.Asin(Mathf.Clamp(ll.y, -1f, 1f)), az = Mathf.Atan2(ll.x * ss, ll.z);
        float margin = HG(56, 0.12f), side = HG(79, 0.05f);
        Vector3 Sh(float e, float a) => want - ct.TransformDirection(new Vector3(Mathf.Sin(a) * Mathf.Cos(e) * ss, Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e))) * reach;
        bool OkY(Vector3 S) { var lc = ct.InverseTransformPoint(S); return lc.y <= -(Mathf.Max(lc.z, 0) * tanH2 + margin); }
        bool OkX(Vector3 S) { var lc = ct.InverseTransformPoint(S); return lc.x * ss <= -side; }
        for (int it = 0; it < 3; it++)
        {
            if (!OkY(Sh(el, az))) { float lo = el, hi = 65f * Mathf.Deg2Rad; for (int q = 0; q < 14; q++) { float md = (lo + hi) * 0.5f; if (OkY(Sh(md, az))) hi = md; else lo = md; } el = hi; }
            if (!OkX(Sh(el, az))) { float lo = az, hi = 85f * Mathf.Deg2Rad; for (int q = 0; q < 14; q++) { float md = (lo + hi) * 0.5f; if (OkX(Sh(el, md))) hi = md; else lo = md; } az = hi; }
        }
        return Sh(el, az);
    }
    void Place(int h, Grip g) => Place(h, g, 0);
    void Place(int h, Grip g, int depth)
    {
        if (settleW >= 0 && settleW != Knife && model[settleW])
        {
            var so = model[settleW].TransformVector(seatOfs[settleW, g.support ? 1 : 0]);
            g.wrist += so; if (g.wrapW > 0.01f) g.wrap.knuckle += so;
        }
        var a = arm[h];
        var hand = a[2]; placedSupport[h] = g.support;
        bool wrap = g.wrapW > 0.01f && midH[h] && idxH[h] && litH[h];
        var wrist = g.wrist;
        // A loose wrist (owner, Dec 2026: "the wrist does not move freely"). With the hand exactly on its mark and the
        // elbow put straight where it belongs, forearm and hand moved as one stiff piece. While the rifle is looked
        // over, the elbow comes a moment after the hand (a soft spring on where it points): as the hand moves, the
        // wrist bends, and straightens again as the forearm catches up. The hand itself never leaves its mark.
        var pole = g.pole;
        if (g.support && (Playing(inspectAnim) || inspFade > 0 || Playing(reloadAnim)))
        {
            // ... and the wrist itself is never frozen (owner: "his wrist looks frozen, I want it a little supple"):
            // the hand turns about its knuckles (the fingers stay laid round what they hold) - it trails a little behind
            // where it is going and swings back into place as it stops, and while it holds still it breathes, a
            // couple of degrees of flex and turn that never repeat exactly.
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            var piv = g.wrapW > 0.01f ? g.wrap.knuckle : g.wrist + (g.rot * Vector3.forward) * 0.08f;
            if (!wristLive[h]) { wristRot[h] = g.rot; wristPrev[h] = piv; wristVel[h] = Vector3.zero; wristLive[h] = true; }
            var vel = (piv - wristPrev[h]) / dt; wristPrev[h] = piv;
            wristVel[h] = Vector3.Lerp(wristVel[h], vel, 1 - Mathf.Exp(-dt * 12f));
            wristRot[h] = Quaternion.Slerp(wristRot[h], g.rot, 1 - Mathf.Exp(-dt * 9f));           // turns come a moment late
            var lag = wristRot[h] * Quaternion.Inverse(g.rot);
            lag.ToAngleAxis(out float la, out var lx); if (la > 180) la -= 360;
            if (Mathf.Abs(la) > 18f) lag = Quaternion.AngleAxis(Mathf.Sign(la) * 18f, lx);          // never more than a loose wrist gives
            var F = g.rot * Vector3.forward; var v = wristVel[h];
            float drag = Mathf.Min(v.magnitude * 22f, 14f);                                             // the fingers trail the move
            var dragQ = drag > 0.01f ? Quaternion.AngleAxis(drag, Vector3.Cross(F, -v).normalized) : Quaternion.identity;
            float t = Time.time;
            var across = g.rot * Vector3.right;
            var breathe = Quaternion.AngleAxis(2.2f * Mathf.Sin(t * 1.7f) + 1.2f * Mathf.Sin(t * 2.9f + 1f), across)
                        * Quaternion.AngleAxis(1.6f * Mathf.Sin(t * 1.3f + 2f), F);
            var dq = breathe * dragQ * lag;
            // (15 Dec 2026: ... but what the hand CARRIES - a magazine, a belt box, a round - moves with it: a fist does not trail
            //  behind what is in it. Turned up to 32 deg about its knuckles off the hold, the knuckle row slid along the round
            //  onto the warhead and along the magazine past its front - the index finger 18 mm into the warhead, the little
            //  finger opened straight off the magazine. In a hold only the breathing is left)
            if (Playing(reloadAnim) && settleW >= 0 && heldCol[settleW]) { HeldNow(settleW, out float carry); if (carry > 0.01f) dq = Quaternion.Slerp(dq, breathe, carry); }
            g.rot = dq * g.rot; g.wrist = piv + dq * (g.wrist - piv); wrist = g.wrist;
            if (!poleLive[h]) { poleSoft[h] = pole; poleLive[h] = true; }
            poleSoft[h] = Vector3.Slerp(poleSoft[h], pole, 1 - Mathf.Exp(-Time.deltaTime * 5f));
            pole = poleSoft[h];
            // the elbow also hangs a little lower than the line asks (the forearm's weight), so the wrist is never dead straight
            pole = (pole.normalized - Vector3.up * 0.35f).normalized;
        }
        else if (g.support) { poleLive[h] = false; wristLive[h] = false; }
        // THE WORKING SHOULDER REACHES IN A RELOAD (15 Dec 2026): out of a reload the support shoulder goes forward to a machine
        // gun's handguard (a gunner leans into a heavy gun, up to 22 cm, above); in one it stayed where the ready left it, and
        // the belt box at a machine gun's feed, the AK-47's magazine rocked into its well and the round at the launcher's
        // mouth were 4-15 cm past the arm's length - the hand stopped short and its fingers closed on air in front of it. The
        // shoulder goes towards the hand (never up into the picture) until the arm reaches, by 16 cm at most.
        if (g.support && Playing(reloadAnim) && reloadAnim.weapon == settleW)
        {
            if (reachFrame[h] != Time.frameCount) { reachFrame[h] = Time.frameCount; reachUsed[h] = 0; }
            float la = Vector3.Distance(a[0].position, a[1].position) + Vector3.Distance(a[1].position, a[2].position);
            float meta = wrap ? Vector3.Distance(midH[h].position, hand.position) : 0f;
            var want = wrap ? g.wrap.knuckle - (g.rot * Vector3.forward) * meta : wrist;
            var dv = want - a[0].position; float over = dv.magnitude - la * 0.96f, mv = Mathf.Min(over, 0.16f - reachUsed[h]);
            if (mv > 0.001f)
            {
                var ctr = cam.transform; var lc = ctr.InverseTransformPoint(a[0].position + dv.normalized * mv);
                lc.y = Mathf.Min(lc.y, -0.2f); a[0].position = ctr.TransformPoint(lc); reachUsed[h] += mv; ReloadReach = Mathf.Max(ReloadReach, reachUsed[h]);
            }
        }
        double tP = PT();
        var lastPole = pole;
        for (int pass = 0; pass < (wrap ? 3 : 1); pass++)
        {
            // the firing elbow behind the wrist on the line of the hand, so the forearm runs on in to the hand (owner, Dec 2026:
            // the wrist was bent 111 deg at the ready - the forearm came at the hand from the side and the wrist wrung thin)
            var poleP = pole;
            if (wrap && !g.support) { var ew = wrist - (g.rot * Vector3.forward) * Vector3.Distance(a[2].position, a[1].position); var pe = (ew - a[0].position).normalized; var ctp = cam.transform; float upc = Vector3.Dot(pe, ctp.up); if (upc > -0.55f) pe += ctp.up * (-0.55f - upc);       // (owner, Dec 2026: on that line alone the elbow stood up at the right of the picture, level with his eye, a dark block of sleeve and pad over a fifth of the view - the elbow stays down by his ribs, and the line of the hand only turns it there)
                poleP = pe.normalized * 0.6f + g.pole.normalized * 0.8f; }
            if (g.support && h == fitArm && g.armLine.sqrMagnitude > 0.5f) a[0].position = SupportShoulderAt(wrist, fitDir, h == 1 ? 1 : -1, fitReach);
            TwoBone(a[0], a[1], a[2], wrist, poleP); lastPole = poleP;
            if (!midH[h] || !idxH[h] || !litH[h]) { wristMiss[h] = Vector3.Distance(a[2].position, g.wrist); return; }
            Vector3 cF = (midH[h].position - hand.position).normalized, cA = (idxH[h].position - litH[h].position).normalized;
            var gr = g.rot;
            if (g.ease > 0.01f)
            {
                // (owner, Dec 2026: the working wrist was bent 118 deg reaching the pouch - the hand was turned to a fixed
                // attitude whatever line the forearm came down on)
                Vector3 fore = (a[2].position - a[1].position).normalized, hfw = gr * Vector3.forward; float ang = Vector3.Angle(fore, hfw);
                if (ang > 45f) gr = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(hfw, fore), (ang - 45f) / ang * g.ease) * gr;
            }
            hand.rotation = gr * Quaternion.Inverse(Quaternion.LookRotation(cF, Vector3.Cross(cF, cA))) * hand.rotation;
            if (pass == (wrap ? 2 : 0)) PlayerBodyPose.SpreadTwist(a[1], hand);
            // wrapped: bring the middle finger's knuckle to its place beside the grip (the wrist follows)
            if (wrap) wrist += (g.wrap.knuckle - midH[h].position) * g.wrapW;
        }
        // The forearm turns with the hand (owner, Dec 2026: "his arm here is very thin"). A hand turned about the line
        // of the forearm while the forearm itself stays put wrings the skin between them like a towel: the wrist went
        // thin as a stick. In a real arm the two bones of the forearm roll over each other and the whole forearm turns:
        // so most of the hand's twist (60%) is given to the forearm, about its own length - the wrist stays where it
        // is, the hand keeps its exact place and turn, and only the rest of the twist is left at the wrist.
        void ForearmTurn()
        {
            var fa = a[1]; var axisL = hand.localPosition.normalized;
            if (axisL.sqrMagnitude > 0.5f)
            {
                var q = hand.localRotation * Quaternion.Inverse(armRest[h][2]);             // the hand's turn from rest, in the forearm's frame
                float ang = 2f * Mathf.Atan2(Vector3.Dot(new Vector3(q.x, q.y, q.z), axisL), q.w) * Mathf.Rad2Deg;
                ang = Mathf.DeltaAngle(0, ang);
                var handWorld = hand.rotation;
                fa.rotation = Quaternion.AngleAxis(ang * 0.88f, fa.TransformDirection(axisL)) * fa.rotation;      // a wrist does not twist: the forearm turns (owner: "it looks twisted")
                hand.rotation = handWorld;
                wristTwist[h] = ang;
            }
        }
        ForearmTurn();
        if (g.support && h == fitArm && g.armLine.sqrMagnitude > 0.5f)
        {
            var frn = (a[2].position - a[1].position).normalized;
            supFore[h] = supFore[h].sqrMagnitude > 0.5f ? Vector3.Slerp(supFore[h], frn, 0.25f) : frn;
        }
        wristMiss[h] = Vector3.Distance(a[2].position, wrist); wristMissV[h] = a[2].position - wrist;
        if (wrap) knuckleMiss[h] = Vector3.Distance(midH[h].position, g.wrap.knuckle);
        wrapAt[h] = wrap ? g.wrap.knuckle : Vector3.zero;
        // (how far the hand is from where it was asked to be: by its knuckle when it is laid round something - 'wrist' has
        // then been moved on three times by what the arm could not reach, and read 2 m for a hand 40 cm short)
        if (wrap) wristMissV[h] = (midH[h].position - g.wrap.knuckle) * g.wrapW;
        PA("place: arm passes", tP); double tC = PT();
        Curl(h, g.i, g.m, g.r, g.l, g.t);
        if (g.bare > 0.01f && g.wrapW < 0.5f && anat[h] != null) anat[h].Together(g.bare * (1f - g.wrapW * 2f));
        // (the reload's working hand keeps the old way - contact first: held to range in the wrap and turned at the knuckles the
        //  AK's magazine lost its index finger's tip by 30 mm, the PKP's belt a straight little finger and the RPG's round had
        //  fingers 20 mm in it. As in Settle, the hand's range is kept in the holds on the gun)
        wrapLimit = !(g.support && Playing(reloadAnim));
        if (wrap) WrapFingers(h, g.wrap, g.wrapW);
        PA("place: curl+wrap", tC); double tG = PT();
        if (g.support && Shown >= 0 && model[Shown] && gunTris[Shown] != null && midH[h] && idxH[h] && litH[h])
        {
            // how far the skin of the palm (half way to the roots of the fingers) is from the rifle
            Vector3 aFp = (midH[h].position - hand.position).normalized, axp = (idxH[h].position - litH[h].position).normalized;
            var palmN = Vector3.Cross(aFp, axp).normalized * (h == 0 ? 1 : -1);
            palmH = h;
            int pk0 = holdKey[h];
            bool calm = FwdHold && pk0 >= 0 && h == fitArm && sprintT < 0.01f && !Playing(reloadAnim) && !Playing(inspectAnim) && inspFade <= 0;
            bool learnAds = calm && aimT > 0.98f && palmTriesAds[pk0, h] < 90;
            bool learnPalm = calm && aimT < 0.02f && palmTries[pk0, h] < 90 || learnAds;
            // (V5 cost: the gap is the gun's every triangle searched twice - 8 ms of the arms' 9 when it ran each frame. It is
            //  measured now only while the palm is still finding its seat (90 frames a gun and hand), and for the test on asking)
            if (learnPalm) MeasurePalm(h, false);
            // how the wrist is bent (owner, Dec 2026, two photos: "the hand is tilted - I want it straight"): the hand
            // against the line of the forearm - sideways (in the plane of the palm) and up/down (towards the palm)
            var fd = (hand.position - a[1].position).normalized;
            wristSide = Vector3.SignedAngle(Vector3.ProjectOnPlane(fd, palmN), Vector3.ProjectOnPlane(aFp, palmN), palmN);
            wristFlex = Vector3.SignedAngle(Vector3.ProjectOnPlane(fd, axp), Vector3.ProjectOnPlane(aFp, axp), axp);
            int pk = pk0;
            if (learnPalm)
            {
                // (V5: the palm seats itself on the wood - 1.5 mm off it - at the ready; within 15 mm of where the hold put it.
                //  Round 4: within 30 mm - the guns now held further out and lower, the 15 left the palm 4-12 mm off; and on the
                //  sights its own seat, started from the ready's. Then within 60 mm: on the left shoulder with an optic the AK-74's
                //  and the M249's palms stood at the 30 (and the M249's at 45) and still 6-13 mm off the handguard)
                if (learnAds && palmTriesAds[pk, h] == 0) palmSeatAds[pk, h] = palmSeat[pk, h];
                if (learnAds) palmTriesAds[pk, h]++; else palmTries[pk, h]++;
                var v = (learnAds ? palmSeatAds[pk, h] : palmSeat[pk, h]) + Vector3.ClampMagnitude(palmPush * 0.35f, 0.004f);
                v = Vector3.ClampMagnitude(v, HG(110, 0.06f));
                if (learnAds) palmSeatAds[pk, h] = v; else palmSeat[pk, h] = v;
            }
        }
        PA("place: palm gap", tG); double tI = PT();
        padMiss[h] = -1;
        // (the trigger finger is laid once, after the hand's turn below, where that turn runs and does not read it: it was laid
        //  twice a frame, before the turn and again after it - 0.03 ms of the 0.36 the arms have)
        bool turnStep = wrap && wrapLimit && !g.support && anat[h] != null && HG(345, 1f) > 0.5f, idxLate = turnStep && HG(359, 1f) > 0.5f;
        if (g.padW > 0.01f && !idxLate) IndexPad(h, g.pad, g.padW);
        // THE BACK OF THE HAND ON THE LINE OF THE FINGERS (owner, 15 Dec 2026: joints bent past what a hand can). Measured
        // from the points alone, the holds stood the hand up off the wood - the AK's firing hand's knuckles laid BACK 24-56 deg,
        // so its fingers could follow the outline at all. A hand round a bar has the back of the hand running on from the
        // first bones of the fingers, the knuckles bent forward. Laid round the wood the fingers' places are fixed; turning the
        // hand back about its own knuckle row leaves every knuckle where it is and every finger where it lies, and bends every
        // knuckle that much more - so the hand is turned until the knuckles read 15 deg on the average (never more than 60),
        // the arm solved to where the wrist then is, and the forearm turned with it again. -hg 345 0: off; 347: the bend.
        if (turnStep)      // (the firing hand: the support hand turned took its thumb 30 mm off the HK416's handguard)
        {
            // (and the trigger finger with them: laid on the trigger, its knuckle read -17..-30 - the trigger above the line of
            //  the back of the hand. The hand turns back until its least knuckle reads 0, or its most 85 - whichever comes first)
            var an = anat[h]; float sum = 0f, lo = 999f, hi = -999f; int n = 0;
            // (15 Dec 2026, the owner: the trigger finger alone moves when he fires - so it is not counted here: with it in, the
            //  hand turned for it, and turned again each time it went to the trigger and came off. -hg 359 0: counted as before)
            bool idxIn = g.padW > 0.01f && HG(359, 1f) < 0.5f;
            for (int i = idxIn ? 0 : Mathf.Max(1, g.wrap.first); i < 4; i++) if (fing[h][i][0]) { float b = an.Bend(i, 0); sum += b; lo = Mathf.Min(lo, b); hi = Mathf.Max(hi, b); n++; }
            // (the trigger finger, put on its trigger again after the turn, comes back ~8 deg short of where the turn left it: aimed 8 past 0)
            // (with the trigger finger out the hand is turned by the three fingers round the grip alone: their knuckles to 45 deg
            //  on average before they are laid on the wood - the turn the trigger finger's old reading gave, 38-45 deg, that put
            //  the palm on the grip and the middle and ring knuckles at 24-28; at 15 they came out laid back, -2)
            float want = idxIn || Shown == Sniper ? HG(347, 15f) : HG(360, 45f);      // (not the SVD's: its thumb goes through the stock's hole, and the hand turned that far broke it, 139/-149 deg)
            float need = n > 0 ? Mathf.Min(Mathf.Max(want - sum / n, (idxIn ? HG(350, 8f) : 0f) - lo), HandAnatomy.FlexMax[0] - 3f - hi) : 0f;
            if (WrapDebugOn) PalmWrapDebug[h] = $" knuckles {lo:F0}..{hi:F0} deg ({sum / Mathf.Max(1, n):F0} on average), hand turned back {Mathf.Clamp(need, 0f, 45f) * g.wrapW:F0}";
            if (need > 0.5f)
            {
                need = Mathf.Min(need, 45f) * g.wrapW;
                var Rq = Quaternion.AngleAxis(-need, an.Hinge(1, 0)); var M0 = midH[h].position;
                var fs = fing[h];
                for (int i = 0; i < 5; i++) if (fs[i][0]) knuckleKeep[i] = fs[i][0].rotation;      // (the roots only: the bones beyond them go with them)
                var th = fs[4]; bool th3 = th[0] && th[1] && th[2];
                Vector3 thJ = th3 ? th[1].position : Vector3.zero, thE = th3 ? th[2].position : Vector3.zero, thT = th3 ? Tip(th) : Vector3.zero;
                var hr = Rq * hand.rotation;
                TwoBone(a[0], a[1], a[2], M0 + Rq * (hand.position - M0), lastPole);
                hand.rotation = hr;
                ForearmTurn();
                for (int i = 0; i < 5; i++) if (fs[i][0]) fs[i][0].rotation = knuckleKeep[i];
                // (the thumb's root is far from the knuckle row and went 31 mm with the turn: it is laid back where it was, and
                //  the trigger finger put on its trigger again)
                if (th3)
                {
                    TwoBone(th[0], th[1], th[2], thE, thJ - (th[0].position + thE) * 0.5f);      // (the pole is a direction: toward where the middle joint was)
                    ThumbPlane(h, th, thE);
                    var tn = Tip(th) - th[2].position; if (tn.sqrMagnitude > 1e-9f) th[2].rotation = Quaternion.FromToRotation(tn, thT - th[2].position) * th[2].rotation;
                    // (its lean left as the hold lays it: taken out, with the thumb kept off the index finger, the thumb's tip left
                    //  the magazine and the wood - 11 reloads and 31 holds off it)
                }
                if (g.padW > 0.01f && !idxLate) IndexPad(h, g.pad, g.padW);
            }
            if (g.padW > 0.01f && idxLate) IndexPad(h, g.pad, g.padW);
        }
        PA("place: index pad", tI); double tS = PT();
        // the support hand learns its seat on the handguard - not while it is off it looking the rifle over
        bool looking = g.support && settleW == AK && (Playing(inspectAnim) || inspFade > 0);
        if (settleW >= 0 && !looking) Settle(h, g.support, wrap);
        PA("place: settle", tS); tS = PT();
        if (settleW >= 0 && !looking) SeatStep(h, g.support);
        if (settleW >= 0 && g.support && !looking) SeatIn(h);
        PA("place: seat step/in", tS);
    }

    // ---- the support hand brought up to the handguard: low under it, the fingers curl into a fist beneath the wood
    //      instead of round its side (the owner: "no slack grip"). While two or more of its fingertips stand off the
    //      gun, the hand moves up the shortest way until its palm, at the roots of the fingers, lies on the gun - never
    //      so far that a knuckle goes into it. Learned in the first moments the weapon is held, kept from then on.
    readonly int[] inTries = new int[Slots]; readonly Vector3[] inLast = new Vector3[Slots];
    public static int SeatRaised;
    void SeatIn(int h)
    {
        int w = settleW; if (w < 0 || w == Knife || gunTris[w] == null || seatTries[w, 1] < 10 || inTries[w] >= 14 || !midH[h] || !idxH[h] || !litH[h]) return;
        if (Playing(reloadAnim) || sprintT > 0.2f) return;
        var gm = model[w]; var hand = arm[h][2]; inTries[w]++;
        // a knuckle in the gun: the last step was too far - back half of it, and the hand stays there
        for (int i = 0; i < 4; i++)
            if (fing[h][i][0] && SunkIn(w, gm.InverseTransformPoint(fing[h][i][0].position), out _) > 0)
            { seatOfs[w, 1] -= inLast[w] * 0.5f; inLast[w] = Vector3.zero; inTries[w] = 14; return; }
        int loose = 0;
        for (int i = 0; i < 4; i++)
        {
            if (!fing[h][i][0]) continue; var q = gm.InverseTransformPoint(Tip(fing[h][i]));
            if (SunkIn(w, q, out var sf) > 0) continue; if ((sf - q).magnitude > 0.022f) loose++;
        }
        if (loose < 2) { inTries[w] = 14; return; }
        Vector3 aF = (midH[h].position - hand.position).normalized, axis = (idxH[h].position - litH[h].position).normalized;
        var palm = Vector3.Cross(aF, axis).normalized * (h == 0 ? 1 : -1);
        var p = Vector3.Lerp(hand.position, midH[h].position, 0.8f) + palm * 0.012f;          // the skin of the palm at the roots of the fingers
        var pq = gm.InverseTransformPoint(p);
        if (SunkIn(w, pq, out var surf) > 0) { inTries[w] = 14; return; }
        var toS = gm.TransformVector(surf - pq); float d = toS.magnitude;
        if (d < 0.006f || d > 0.09f || Vector3.Dot(toS, palm) < 0f) { inTries[w] = 14; return; }
        inLast[w] = gm.InverseTransformVector(toS.normalized * Mathf.Min(0.012f, d - 0.003f));
        seatOfs[w, 1] += inLast[w]; SeatRaised++;
        openTries[w, 1] = 0;                                                                   // the fingers learn their place again
    }
    public static int SeatPushed;

    // Take the pad of the index finger to a point: the finger is a two-bone chain (first and second
    // phalanx) bent the way a finger bends - middle knuckle out towards the back of the hand - with the
    // last phalanx left almost straight so it is the flat of the pad that arrives, not the tip or a crease.
    readonly float[] padMiss = { -1, -1 };
    readonly float[] wristTwist = { 0, 0 };
    float palmGap, backGap, wristSide, wristFlex; Vector3 palmAt, palmDirG; int palmH = -1; readonly int[,] palmTries = new int[10, 2];
    /// <summary>How far the skin of the palm (half way to the roots of the fingers) is from the gun, and the back of the hand.</summary>
    void MeasurePalm(int h, bool back = true)
    {
        if (h < 0 || Shown < 0 || !model[Shown] || gunTris[Shown] == null || !midH[h] || !idxH[h] || !litH[h]) return;
        var hand = arm[h][2];
        Vector3 aFp = (midH[h].position - hand.position).normalized, axp = (idxH[h].position - litH[h].position).normalized;
        var palmN = Vector3.Cross(aFp, axp).normalized * (h == 0 ? 1 : -1);
        float Gap(Vector3 pp) { var pq = model[Shown].InverseTransformPoint(pp); float dep = SunkIn(Shown, pq, out var sf); return dep > 0 ? -dep : model[Shown].TransformVector(sf - pq).magnitude; }
        var mid = Vector3.Lerp(hand.position, midH[h].position, 0.55f);
        var pp = mid + palmN * 0.012f; var pq = model[Shown].InverseTransformPoint(pp); float dep = SunkIn(Shown, pq, out var sf);      // (once: the gap and the way to the wood from the same search)
        palmGap = dep > 0 ? -dep : model[Shown].TransformVector(sf - pq).magnitude; if (back) backGap = Gap(mid - palmN * 0.012f);      // (the back of the hand only when asked: learning needs the palm's side alone - half the search)
        palmAt = model[Shown].InverseTransformPoint(mid); palmDirG = model[Shown].InverseTransformDirection(palmN);
        // (Round 4: the way to the wood - from the palm's point to the nearest point of the gun's surface, ending 1.5 mm off it
        //  (in the gun's own space). Pushed along the palm's normal, as before, the seat ran to its clamp on the sights and
        //  the gap stayed 15-25 mm: there the nearest wood is not where the palm faces)
        { var toS = model[Shown].TransformPoint(sf) - pp; float lw = toS.magnitude;
          palmPush = lw > 1e-5f ? model[Shown].InverseTransformVector(toS / lw * (dep > 0 ? lw + 0.0015f : lw - 0.0015f)) : Vector3.zero; }
    }
    Vector3 palmPush;
    // handguard grip numbers, overridable for testing: -hg a,b,c,... on the command line
    static float[] hgArgs;
    // The magazine in a fist (owner, Dec 2026, two photos with a bottle: "now it looks like the first, I want the
    // second"). Before, the hand stood beside the magazine with the fingertips round its front and the wrist bent, the
    // magazine upright across the line of the forearm. Now it is gripped the way a hand really closes on it: the body
    // deep in the palm, every finger closed round its front edge, the thumb over the near side closing the ring; the
    // forearm comes up from under and behind, straight into the hand, and the top with the rounds stands out of the
    // fist above the thumb and index finger. side: the side the palm is on; y: the height (magazine space) asked for.
    Grip MagFist(Grip g, int w, Transform m, Vector3 side, float y, float s, float fwd, float up)
    {
        Vector3 hf = m.forward, hu = m.up;
        y += HG(20, 0.02f);                                                             // round the lower middle: the top third stands out of the fist
        float hx = magSize[w].x * 0.5f, fz = magFront[w].z + (magFront[w].y - y) * 0.09f;
        const float rf = 0.03f;                                                         // the front of the section: a rounded spine
        Vector3 L(float yy, float z) => m.TransformPoint(new Vector3(magCentre[w].x, yy, z) - magHome[w]);
        var c = L(y, fz - rf);
        var wr = new Wrap { c = c, axis = hu, ex = hf, ax = rf + 0.0072f, ey = hx + 0.0072f, first = 0, stop = HG(24, 3.4f), press = -1f };
        wr.knuckle = c + side * (hx + 0.0080f) - hf * HG(23, 0.012f);                  // the knuckles a little back: the fingers close further round
        wr.thumbJoint = L(y + HG(25, 0.012f), fz - 0.085f) + side * (hx + 0.009f);     // the thumb above the index finger, across the near side
        wr.thumbTip = wr.thumbJoint + hf * 0.024f + hu * 0.004f;
        var F = (hf * HG(21, fwd) + hu * HG(22, up)).normalized; var P = -side;    // the hand points up along it: the wrist under and behind, in line with the forearm
        g.rot = Basis(F, Vector3.Cross(F, P) * s);
        g.wrist = wr.knuckle - F * 0.085f + side * 0.010f;
        g.wrap = wr; g.wrapW = 1; g.i = g.m = g.r = g.l = 1f; g.t = 0.6f;
        return g;
    }
    static float HG(int i, float def)
    {
        if (hgArgs == null)
        {
            hgArgs = new float[0]; var a = System.Environment.GetCommandLineArgs();
            for (int k = 0; k < a.Length - 1; k++) if (a[k] == "-hg") { var parts = a[k + 1].Split(','); hgArgs = new float[parts.Length]; for (int j = 0; j < parts.Length; j++) hgArgs[j] = parts[j] == "" ? float.NaN : float.Parse(parts[j], System.Globalization.CultureInfo.InvariantCulture); }
        }
        return i < hgArgs.Length && !float.IsNaN(hgArgs[i]) ? hgArgs[i] : def;
    }
    /// <summary>How much of the picture the gun, and the gun with the arms, fill (per cent of the screen), drawn alone by a copy of the gun's camera. Call at the end of a frame.</summary>
    public string CoverDebug()
    {
        var src = ViewCamera; if (!src) return "";
        float Part(int mask)
        {
            var go = new GameObject("cover probe"); var c = go.AddComponent<Camera>(); c.CopyFrom(src); c.projectionMatrix = src.projectionMatrix; c.enabled = false;      // (the gun camera's scaled picture too)
            c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(1, 0, 1, 1); c.cullingMask = mask; c.allowHDR = false; c.allowMSAA = false;
            var rt = new RenderTexture(320, 180, 24, RenderTextureFormat.ARGB32); c.targetTexture = rt; c.Render();
            RenderTexture.active = rt; var tex = new Texture2D(320, 180, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 320, 180), 0, 0); tex.Apply(); RenderTexture.active = null;
            var px = tex.GetPixels32(); int n = 0, top = 0, hi = 0, xmin = 320, xmax = -1;
            for (int i = 0; i < px.Length; i++) { var q = px[i]; if (!(q.r > 200 && q.g < 60 && q.b > 200)) { n++; int y = i / 320, x = i % 320; if (y > top) top = y; if (y >= 60) hi++; if (x < xmin) xmin = x; if (x > xmax) xmax = x; } }
            c.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go); coverTop = top / 180f; coverHigh = hi * 100f / (320 * 120); coverMinX = xmin / 320f; coverMaxX = (xmax + 1) / 320f;
            return n * 100f / px.Length;
        }
        float armsOnly = Part(1 << ArmsLayer); float aMin = coverMinX, aMax = coverMaxX;
        float gunOnly = Part(1 << GunLayer), both = Part((1 << GunLayer) | (1 << ArmsLayer));
        // (V5: the support forearm's edge across the screen - ArmMinX on the right shoulder, ArmMaxX on the left; and the share
        //  of the upper two thirds that gun and arms take)
        return $"screen cover: gun {gunOnly:F1} %, gun and arms {both:F1} %, their top at {coverTop * 100f:F0} % of the height, upper two thirds taken {coverHigh:F1} %, arms from x {aMin:F2} to {aMax:F2}";
    }
    float coverTop, coverHigh, coverMinX, coverMaxX;
    /// <summary>Each hand's bones as the rig names them: the index side of the knuckle row should be the thumb's side, and
    /// the fingers' roots in order index, middle, ring, little across the hand (a mislabelled rig turns a hand over).</summary>
    /// <summary>What Settle last did to each finger of a hand, in 4 deg steps: opened / closed (two passes) / lowered.</summary>
    public string SettleStepsDebug(int h)
    {
        var sb = new System.Text.StringBuilder($"{(h == 0 ? "right" : "left")} hand settle:");
        string[] nm = { "index", "middle", "ring", "little", "thumb" };
        for (int i = 0; i < 5; i++) sb.Append($" {nm[i]} open {setOpenN[h, i, 0]}/{setOpenN[h, i, 1]}/{setOpenN[h, i, 2]} close {setCloseN[h, 0, i, 0] + setCloseN[h, 1, i, 0]}/{setCloseN[h, 0, i, 1] + setCloseN[h, 1, i, 1]}/{setCloseN[h, 0, i, 2] + setCloseN[h, 1, i, 2]};");
        // every joint in the gun's own space, mm, x given as on the right shoulder (the left shoulder's mirrored back)
        var gm = Shown >= 0 ? model[Shown] : null;
        if (gm)
        {
            float mx = shoulderT >= 0 ? 1 : -1;
            string P(Vector3 w) { var q = gm.InverseTransformPoint(w) * 1000f; return $"({q.x * mx:F0},{q.y:F0},{q.z:F0})"; }
            sb.Append($" JOINTS hand {P(arm[h][2].position)}");
            for (int i = 0; i < 5; i++) { var f = fing[h][i]; if (f == null) continue; sb.Append($" {nm[i]}"); for (int j = 0; j < 3; j++) if (f[j]) sb.Append(P(f[j].position)); if (f[2]) sb.Append(P(Tip(f))); }
        }
        return sb.ToString();
    }
    public string HandBonesDebug()
    {
        var sb = new System.Text.StringBuilder();
        for (int h = 0; h < 2; h++)
        {
            if (!midH[h] || !idxH[h] || !litH[h] || fing[h] == null || !fing[h][4][0]) { sb.Append(h == 0 ? "right: -; " : "left: -"); continue; }
            var hand = arm[h][2]; Vector3 row = (idxH[h].position - litH[h].position).normalized, th = (fing[h][4][0].position - midH[h].position).normalized;
            sb.Append($"{(h == 0 ? "right" : "left")} hand: thumb on the index side {Vector3.Dot(row, th):F2}, roots along the row (mm from the middle):");
            for (int i = 0; i < 4; i++) if (fing[h][i][0]) sb.Append($" {fing[h][i][0].name} {Vector3.Dot(fing[h][i][0].position - midH[h].position, row) * 1000:F0}");
            sb.Append($", thumb {fing[h][4][0].name}, index root {idxH[h].name}, little root {litH[h].name}; ");
        }
        return sb.ToString();
    }
    public string TwistDebug() { MeasurePalm(palmH); return $"{holdDbg}; wrist twist from rest: right {wristTwist[0]:F0} deg, left {wristTwist[1]:F0} deg (88% of it carried by the forearm), palm off the gun {palmGap * 1000:F0} mm (back of hand {backGap * 1000:F0} mm), hand middle in gun space {palmAt * 1000:F0} mm, palm faces {palmDirG:F2}, wrist bent sideways {wristSide:F0} deg, up/down {wristFlex:F0} deg"; }
    public string TriggerDebug() => $"index pad to its point: right {(padMiss[0] < 0 ? "-" : (padMiss[0] * 1000).ToString("F0") + " mm")}, left {(padMiss[1] < 0 ? "-" : (padMiss[1] * 1000).ToString("F0") + " mm")}, on trigger {trigT:F2}";
    void IndexPad(int h, Vector3 target, float weight)
    {
        var f = fing[h][0]; if (!f[0] || !f[1] || !f[2]) return;
        var hand = arm[h][2];
        Vector3 aF = (midH[h].position - hand.position).normalized, axis = (idxH[h].position - litH[h].position).normalized;
        var palm = Vector3.Cross(aF, axis).normalized * (h == 0 ? 1 : -1);
        float l3 = (f[2].position - f[1].position).magnitude * 0.78f;                       // last phalanx is a little shorter than the one before it
        // the last joint sits behind the pad: half the last phalanx back along the finger, a little off the surface
        var toward = (target - f[0].position).normalized;
        var joint = target - toward * (l3 * 0.5f) - palm * 0.004f;
        joint = Vector3.Lerp(f[2].position, joint, weight);
        TwoBone(f[0], f[1], f[2], joint, -palm);
        // last phalanx: laid along the line to the pad, with the slight natural curl
        var want = (target - f[2].position); var cur = f[2].position - f[1].position;
        if (want.sqrMagnitude > 1e-8f) f[2].rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, want), 0.6f * weight) * f[2].rotation;
        // (its last joint was swung onto the pad by the shortest turn: leaning 22-34 deg and turned 28-38 about itself - the bend
        //  is kept, the lean and the turn taken out)
        if (anat[h] != null && HG(349, 1f) > 0.5f) anat[h].ClampFinger(0, false);
        // (owner, 15 Dec 2026: "the index finger straight, outside the trigger, still; into the trigger only as he fires, and
        //  straight outside it again when he stops". Taken to its point on the frame by the same two-bone reach as to the
        //  trigger, it lay there with its last joint curled 48-62 deg. Off the trigger it is now straight - its two outer
        //  joints at a finger's own few degrees - and laid from its knuckle along the line to the point on the frame; going to
        //  the trigger it bends into the reach above as the trigger time comes in. -hg 359 0: as before)
        float sw = 1f - Mathf.SmoothStep(0f, 1f, trigT);
        if (anat[h] != null && sw > 0.001f && weight > 0.5f && HG(359, 1f) > 0.5f)
        {
            var an = anat[h]; var keep = padKeep; for (int j = 0; j < 3; j++) keep[j] = f[j].localRotation;
            an.Set(0, 1, 4f); an.Set(0, 2, 4f);
            var tipNow = Tip(f) - f[0].position; var wantDir = target - f[0].position;
            // (along the side of the receiver, not in across it: laid on the line to the point, the straight finger ran on past
            //  it into the M4's and HK416's receivers, 0-1 mm)
            int gw = Shown; if (gw >= 0 && model[gw]) { var side = model[gw].right * (h == 0 ? 1f : -1f); float inw = Vector3.Dot(wantDir, side); if (inw < 0f) wantDir -= side * inw; var upG = model[gw].up; float dn = Vector3.Dot(wantDir, upG); if (dn < 0f) wantDir -= upG * dn; }      // (and level or up along the frame, not down into the M4's magazine well)
            if (tipNow.sqrMagnitude > 1e-8f && wantDir.sqrMagnitude > 1e-8f) f[0].rotation = Quaternion.FromToRotation(tipNow, wantDir) * f[0].rotation;
            an.ClampFinger(0);
            if (sw < 0.999f) for (int j = 0; j < 3; j++) f[j].localRotation = Quaternion.Slerp(keep[j], f[j].localRotation, sw);
        }
        padMiss[h] = Vector3.Distance(f[2].position + (f[2].position - f[1].position).normalized * (l3 * 0.5f), target);
    }

    public static readonly string[] PalmWrapDebug = { "", "" };
    readonly Quaternion[] padKeep = new Quaternion[3];
    // (15 Dec 2026, the thumbs: reached by two bones, the thumb's first bone was swung by the shortest turn and its middle joint
    //  then bent across its own hinge - leaning 56-70 deg, the thumb standing off the grip. The first bone is turned about its
    //  own length (its middle joint stays where it is) until that joint's hinge lies square to the bend, and the joint is bent
    //  again onto the same place: a thumb bending as a thumb bends. -hg 361 0: off)
    void ThumbPlane(int h, Transform[] th, Vector3 target)
    {
        if (anat[h] == null || HG(361, 1f) < 0.5f || !th[0] || !th[1] || !th[2]) return;
        Vector3 p0 = th[0].position, p1 = th[1].position, d0 = p1 - p0, a1 = target - p1;
        if (d0.sqrMagnitude < 1e-8f || a1.sqrMagnitude < 1e-8f) return;
        var nrm = Vector3.Cross(d0, a1); if (nrm.sqrMagnitude < 1e-10f) return;      // (straight: any plane will do)
        var d = d0.normalized; var h1 = anat[h].Hinge(4, 1);
        Vector3 hp = h1 - d * Vector3.Dot(h1, d), np = nrm - d * Vector3.Dot(nrm, d);
        if (hp.sqrMagnitude < 1e-8f || np.sqrMagnitude < 1e-8f) return;
        // (no more than a thumb's own turn about its length, 45 deg: turned all the way the AK's and M4's read 64-67)
        th[0].rotation = Quaternion.AngleAxis(Mathf.Clamp(Vector3.SignedAngle(hp, np, d), -HG(362, 45f), HG(362, 45f)), d) * th[0].rotation;
        var cur = th[2].position - th[1].position; if (cur.sqrMagnitude > 1e-9f) th[1].rotation = Quaternion.FromToRotation(cur, target - th[1].position) * th[1].rotation;
    }
    readonly Vector3[] thumbSide = new Vector3[2]; readonly bool[] thumbSideSet = new bool[2];
    bool wrapLimit = true;
    readonly Quaternion[] knuckleKeep = new Quaternion[15];

    // curl the fingers of a hand towards its palm (0 open .. 1 a closed fist); the thumb folds across them
    static readonly float[] Bend = { 62f, 78f, 55f };
    // ---------- the fist on the knife ----------
    // A hand holds a knife like a hammer: the handle lies across the palm at the roots of the fingers, all four
    // fingers go round it side by side - each in its own plane square to the handle, the knuckles in a row - and
    // the thumb comes round from the other side and locks down over the index finger. Bending every finger by
    // the same fixed angles cannot give that (the fingers are different lengths, and the handle is where it is):
    // fingers end up through the handle or standing off it. So each finger is laid on a circle round the handle's
    // line - the handle's radius plus half the thickness of a gloved finger - one joint after another, each bone
    // as far round the circle as its own length takes it.
    public static string KnifeFistDebug = "";
    public static int TorsoCutTris, TorsoGearHidden; public static string ArmsWear = "";

    // The arms alone. The copy keeps the chest, the back and the tops of the shoulders, and the body is brought up to
    // the stock: behind a machine gun or the SVD (their butt sits higher and nearer the eye than a rifle's) the chest
    // and the shoulder of the broad scanned body came up into the bottom of the picture - a big lump of camouflage
    // over the view. Here, on this copy only (the third-person body is untouched), every triangle whose corners are
    // all held less than half by the bones of an arm (upper arm down to the finger tips) is taken out. No bone is
    // moved or removed: the IK, the grip points and the glove's cut are as they were; the sleeve keeps its join at
    // the shoulder, where the arm bones hold it.
    static int CutTorso(GameObject go, Transform upperR, Transform upperL)
    {
        int cut = 0;
        foreach (var sk in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mesh = sk.sharedMesh; var bones = sk.bones;
            if (!mesh || bones == null || bones.Length == 0 || !mesh.isReadable) continue;
            var isArm = new bool[bones.Length]; bool any = false;
            for (int i = 0; i < bones.Length; i++) if (bones[i] && (bones[i].IsChildOf(upperR) || bones[i].IsChildOf(upperL))) { isArm[i] = true; any = true; }
            if (!any) continue;
            var bw = mesh.boneWeights; if (bw.Length != mesh.vertexCount) continue;
            var armW = new float[bw.Length];
            for (int v = 0; v < bw.Length; v++)
            {
                var w = bw[v]; float s = 0;
                if (w.boneIndex0 < isArm.Length && isArm[w.boneIndex0]) s += w.weight0;
                if (w.boneIndex1 < isArm.Length && isArm[w.boneIndex1]) s += w.weight1;
                if (w.boneIndex2 < isArm.Length && isArm[w.boneIndex2]) s += w.weight2;
                if (w.boneIndex3 < isArm.Length && isArm[w.boneIndex3]) s += w.weight3;
                armW[v] = s;
            }
            var copy = Object.Instantiate(mesh); copy.name = mesh.name + " (arms only)"; int took = 0;
            var keep = new System.Collections.Generic.List<int>();
            for (int sm = 0; sm < copy.subMeshCount; sm++)
            {
                var tri = copy.GetTriangles(sm); keep.Clear();
                for (int t = 0; t + 2 < tri.Length; t += 3)
                {
                    // a triangle stays only if all its corners go with the arm (90 per cent and more): the band where arm and
                    // collar bone share the skin stretched into pale spikes once the support shoulder reaches forward and down
                    if (armW[tri[t]] < 0.9f || armW[tri[t + 1]] < 0.9f || armW[tri[t + 2]] < 0.9f) { took++; continue; }
                    keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]);
                }
                copy.SetTriangles(keep, sm, false);
            }
            if (took == 0) { Object.Destroy(copy); continue; }
            copy.RecalculateBounds(); sk.sharedMesh = copy; cut += took;
        }
        // the kit worn on the chest and the belt (pouches, the radio, grenades on the vest) goes the same way; what an
        // arm or a hand carries stays
        TorsoGearHidden = 0;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            if (!(r is SkinnedMeshRenderer) && !(r is ParticleSystemRenderer) && !r.transform.IsChildOf(upperR) && !r.transform.IsChildOf(upperL)) { r.enabled = false; TorsoGearHidden++; }
        return cut;
    }
    const float KnifeHandleR = 0.0155f, FingerHalf = 0.006f, KnifeSeat = 0.006f;          // a hard grip crushes the glove padding: the fingers lie close on the handle
    bool KnifeFist(int h, float handleR, float open, float reverse, out Vector3 axisAt, out Vector3 toIndex, out Vector3 knuckles)
    {
        var hand = arm[h][2]; var fs = fing[h];
        Vector3 aF = (midH[h].position - hand.position).normalized;
        toIndex = (idxH[h].position - litH[h].position).normalized;                               // along the roots of the fingers, towards the index finger
        var palm = Vector3.Cross(aF, toIndex).normalized * (h == 0 ? 1 : -1);                      // out of the palm
        var e1 = (aF - toIndex * Vector3.Dot(aF, toIndex)).normalized;                             // the way the fingers point, square to the handle
        var e2 = (palm - toIndex * Vector3.Dot(palm, toIndex) - e1 * Vector3.Dot(palm, e1)).normalized;
        knuckles = e1; axisAt = Vector3.zero;
        if (e1.sqrMagnitude < 0.5f || e2.sqrMagnitude < 0.5f) return false;
        float R = handleR + FingerHalf + open * 0.014f;
        // the handle's line: in front of the palm by that radius, just forward of the roots of the fingers
        Vector3 C = midH[h].position + e2 * (R * 0.54f) - e1 * 0.007f;          // deep in the palm, back against its heel: a fist shut as if to punch, with the handle inside it          // sunk a little into the padding of the palm, so the fingertips come round to meet it
        float Step(float len) => 2f * Mathf.Asin(Mathf.Clamp01(len / (2f * R)));
        void Aim(Transform bone, Vector3 from, Vector3 to) { if (from.sqrMagnitude > 1e-9f && to.sqrMagnitude > 1e-9f) bone.rotation = Quaternion.FromToRotation(from, to) * bone.rotation; }
        var onFinger = new Vector3[4]; var outOf = new Vector3[4]; var dbg = new System.Text.StringBuilder();
        for (int i = 0; i < 4; i++)
        {
            var f = fs[i]; if (!f[0] || !f[1]) continue;
            Vector3 M = f[0].position, Cp = C + toIndex * Vector3.Dot(M - C, toIndex), v = M - Cp;
            float x = Vector3.Dot(v, e1), y = Vector3.Dot(v, e2), d = Mathf.Max(1e-4f, Mathf.Sqrt(x * x + y * y)), th0 = Mathf.Atan2(y, x);
            float L1 = Vector3.Distance(f[0].position, f[1].position), L2 = f[2] ? Vector3.Distance(f[1].position, f[2].position) : L1 * 0.6f, L3 = L2 * 1.05f;          // the last bone right round, its tip driven into the palm
            // the first joint: where a bone of that length from the knuckle meets the circle, going forward over the handle
            float th1 = th0 + Mathf.Acos(Mathf.Clamp((d * d + R * R - L1 * L1) / (2f * d * R), -1f, 1f));
            // each bone goes a little further round than its own length strictly allows: a hard grip squeezes the
            // padding of the glove flat against the handle, and the fingertips come right round into the palm
            // - but never past the point where the tip meets the palm (about four fifths of the way round)
            float s2 = Step(L2) * 1.25f, s3 = Step(L3) * 1.6f, room = Mathf.Max(0.3f, 5.55f - (th1 - th0));          // right round: the tips are driven into the palm at the roots of the fingers
            if (s2 + s3 > room) { float sc = room / (s2 + s3); s2 *= sc; s3 *= sc; }
            float th2 = th1 + s2, th3 = th2 + s3 * (1f - open * 0.5f);
            Vector3 P(float t) => Cp + (e1 * Mathf.Cos(t) + e2 * Mathf.Sin(t)) * R;
            Aim(f[0], f[1].position - f[0].position, P(th1) - M);
            if (f[2])
            {
                Aim(f[1], f[2].position - f[1].position, P(th2) - f[1].position);
                var tipNow = f[2].childCount > 0 ? f[2].GetChild(0).position - f[2].position : f[2].position - f[1].position;
                Aim(f[2], tipNow, P(th3) - f[2].position);
            }
            // (15 Dec 2026: driven round past the handle the middle joints read 107-109 deg and the last 101-105 - more than a
            //  hand bends; each finger is held to a hand's range before the thumb is laid over them. -hg 349 0: off)
            if (anat[h] != null && HG(349, 1f) > 0.5f) anat[h].ClampFinger(i);
            { float tm = th1 + (th2 - th1) * 0.75f; outOf[i] = e1 * Mathf.Cos(tm) + e2 * Mathf.Sin(tm); onFinger[i] = Cp + outOf[i] * (R + FingerHalf + 0.009f); }          // the outside of its middle bone, towards the far knuckle          // the outside of its last bone
            dbg.Append($"f{i} wraps {(th3 - th0) * Mathf.Rad2Deg:F0} deg (knuckle {d * 1000:F0} mm out, bones {L1 * 1000:F0}/{L2 * 1000:F0}); ");
        }
        // the thumb: round the other side and down over the index finger's middle bone, its tip towards the middle
        // finger. In the reverse grip it comes up and caps the end of the handle instead.
        // The thumb CLOSES THE FIST. It comes round the handle the other way and lies across the OUTSIDE of the
        // curled fingers where they come round to the palm: its last joint on the last bone of the index finger,
        // its tip pressed down on the last bone of the middle finger - the lock of a hammer grip. (In the reverse grip it caps the end of the handle instead.)
        // The soldier's hand may have two thumb bones or three: both are dealt with.
        var th = fs[4]; int last = th[2] ? 2 : th[1] ? 1 : -1;
        if (th[0] && last > 0 && outOf[0] != Vector3.zero)
        {
            Vector3 joint = onFinger[0] + toIndex * 0.002f, tip = outOf[1] != Vector3.zero ? onFinger[1] : onFinger[0] - toIndex * 0.022f;
            Vector3 cap = C + toIndex * (Vector3.Dot(idxH[h].position - C, toIndex) + 0.034f) + e2 * 0.004f;
            joint = Vector3.Lerp(joint, cap, reverse); tip = Vector3.Lerp(tip, cap - e2 * 0.02f - toIndex * 0.012f, reverse);
            // a thumb cannot stretch: when its place on the index finger is out of reach it goes as far as it can
            // towards it, wrapped down round the handle (never into it) - the fist still shut, the thumb locked on it
            if (last == 2)
            {
                float reach = (Vector3.Distance(th[0].position, th[1].position) + Vector3.Distance(th[1].position, th[2].position)) * 0.97f;
                var tj = joint - th[0].position;
                if (tj.magnitude > reach)
                {
                    joint = th[0].position + tj.normalized * reach;
                    var ax = C + toIndex * Vector3.Dot(joint - C, toIndex); var off = joint - ax;
                    float minR = R + FingerHalf; if (off.magnitude < minR) joint = ax + (off.sqrMagnitude > 1e-8f ? off.normalized : e2) * minR;
                    tip = joint + (onFinger[0] - joint).normalized * 0.028f;
                }
            }
            float k = 1f - open * 0.6f;
            Vector3 TipDir(Transform bone, Transform prev) => bone.childCount > 0 ? bone.GetChild(0).position - bone.position : bone.position - prev.position;
            if (last == 2) TwoBone(th[0], th[1], th[2], Vector3.Lerp(th[2].position, joint, k), toIndex + e2 * 0.6f - e1 * 0.3f);
            else Aim(th[0], th[1].position - th[0].position, Vector3.Lerp(th[1].position, joint, k) - th[0].position);
            Aim(th[last], TipDir(th[last], th[last - 1]), tip - th[last].position);
            dbg.Append($"thumb {last + 1} bones, last joint {Vector3.Distance(th[last].position, joint) * 1000:F0} mm from its place on the index finger, {Vector3.Distance(th[0].position, joint) * 1000:F0} mm reach wanted, bones {Vector3.Distance(th[0].position, th[1].position) * 1000:F0}{(last == 2 ? "/" + (Vector3.Distance(th[1].position, th[2].position) * 1000).ToString("F0") : "")} mm");
        }
        else dbg.Append($"thumb NOT placed: bones {(th[0] ? 1 : 0)}{(th[1] ? 1 : 0)}{(th[2] ? 1 : 0)}");
        KnifeFistDebug = dbg.ToString();
        // the middle of the fist along the handle
        float a0 = Vector3.Dot(idxH[h].position - C, toIndex), a1 = Vector3.Dot(litH[h].position - C, toIndex);
        axisAt = C + toIndex * ((a0 + a1) * 0.5f);
        return true;
    }

    void Curl(int h, float ci, float cm, float cr, float cl, float thumb)
    {
        var an = anat[h];
        if (an != null && HG(344, 1f) > 0.5f)
        {
            // each joint about its own hinge (the old way turned all of them about the knuckle row and the thumb about the
            // fingers' line: the index leant out 24-37 deg and the thumb went through it)
            for (int i = 0; i < 4; i++)
            {
                float c = i == 0 ? ci : i == 1 ? cm : i == 2 ? cr : cl; if (c < 0.01f) continue;
                for (int j = 0; j < 3; j++) an.Flex(i, j, Bend[j] * c);
            }
            if (thumb > 0.01f) { an.Flex(4, 1, 35f * thumb); an.Flex(4, 2, 30f * thumb); }
            return;
        }
        var hand = arm[h][2]; var fs = fing[h];
        Vector3 aF = (midH[h].position - hand.position).normalized, axis = (idxH[h].position - litH[h].position).normalized;
        var palm = Vector3.Cross(aF, axis).normalized * (h == 0 ? 1 : -1);          // from the back of the hand to the palm
        for (int i = 0; i < 4; i++)
        {
            float c = i == 0 ? ci : i == 1 ? cm : i == 2 ? cr : cl;
            var f = fs[i]; if (!f[0] || c < 0.01f) continue;
            var tipT = f[2] ? f[2] : f[1] ? f[1] : f[0];
            // which way round bends towards the palm
            var before = f[0].rotation; f[0].rotation = Quaternion.AngleAxis(30f, axis) * before;
            float plus = Vector3.Dot(tipT.position - f[0].position, palm); f[0].rotation = Quaternion.AngleAxis(-30f, axis) * before;
            float minus = Vector3.Dot(tipT.position - f[0].position, palm); f[0].rotation = before;
            float sgn = plus >= minus ? 1 : -1;
            for (int j = 0; j < 3; j++) if (f[j]) f[j].rotation = Quaternion.AngleAxis(Bend[j] * c * sgn, axis) * f[j].rotation;
        }
        var th = fs[4];
        if (th[0] && th[1] && thumb > 0.01f)
        {
            var tip = th[2] ? th[2] : th[1];
            var before = th[1].rotation; th[1].rotation = Quaternion.AngleAxis(25f, aF) * before;
            float plus = Vector3.Dot(tip.position - th[0].position, palm); th[1].rotation = Quaternion.AngleAxis(-25f, aF) * before;
            float minus = Vector3.Dot(tip.position - th[0].position, palm); th[1].rotation = before;
            float sgn = plus >= minus ? 1 : -1;
            th[1].rotation = Quaternion.AngleAxis(35f * thumb * sgn, aF) * th[1].rotation;
            if (th[2]) th[2].rotation = Quaternion.AngleAxis(30f * thumb * sgn, aF) * th[2].rotation;
        }
    }

    static void TwoBone(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole)
    {
        Vector3 pa = a.position, pb = b.position, pc = c.position;
        float l1 = (pb - pa).magnitude, l2 = (pc - pb).magnitude;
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
    public bool Scoped => scopeHide > 0.5f;

    static void Spring(ref Vector3 x, ref Vector3 v, float k, float damp, float dt)
    {
        float c = 2 * Mathf.Sqrt(k) * damp;
        // a few small steps so it stays stable at low frame rates
        int n = Mathf.CeilToInt(dt / 0.005f); float h = dt / n;
        for (int i = 0; i < n; i++) { v += (-k * x - c * v) * h; x += v * h; }
    }

    // muzzle flash: a burst of crossed star quads
    Transform BuildFlash(Transform at)
    {
        var g = new GameObject("Flash").transform; g.SetParent(at, false);
        var mat = new Material(Rp.Fx) { mainTexture = FlashTex(128) };
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad); var qm = quad.GetComponent<MeshFilter>().sharedMesh; Destroy(quad);
        void Q(Vector3 p, Vector3 e, Vector3 s)
        {
            var q = new GameObject("q"); q.transform.SetParent(g, false); q.transform.localPosition = p; q.transform.localEulerAngles = e; q.transform.localScale = s;
            q.AddComponent<MeshFilter>().sharedMesh = qm; var r = q.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Q(new Vector3(0, 0, 0.01f), Vector3.zero, Vector3.one * 0.11f);
        Q(new Vector3(0, 0, 0.06f), new Vector3(0, 90, 0), new Vector3(0.16f, 0.07f, 1));
        Q(new Vector3(0, 0, 0.06f), new Vector3(0, 90, 90), new Vector3(0.16f, 0.07f, 1));
        g.gameObject.SetActive(false);
        return g;
    }

    static Texture2D FlashTex(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var rnd = new System.Random(4); var spikes = new float[7]; for (int i = 0; i < 7; i++) spikes[i] = (float)rnd.NextDouble() * 6.28f;
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            var d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f) / (n / 2f); float rr = d.magnitude, ang = Mathf.Atan2(d.y, d.x);
            float star = 0; foreach (var s in spikes) star = Mathf.Max(star, Mathf.Pow(Mathf.Max(0, Mathf.Cos(ang - s)), 40));
            float a = Mathf.Clamp01(1 - rr * 1.6f) + star * Mathf.Clamp01(1 - rr);
            var c = Color.Lerp(new Color(1f, 0.55f, 0.15f), new Color(1f, 0.95f, 0.75f), Mathf.Clamp01(1 - rr * 2.2f));
            c.a = Mathf.Clamp01(a); t.SetPixel(x, y, c);
        }
        t.Apply(); return t;
    }
}

// Collider-free falling prop for dropped magazines & spent brass casings:
// bounces realistically on street/floor via raycast without EVER touching or pushing CharacterController.
public class KinematicDropProp : MonoBehaviour
{
    Vector3 vel, angVel;
    Transform ignoreRoot;
    float destroyAt;
    bool settled;

    public void Init(Vector3 initialVel, Vector3 initialAngVel, float lifetime, Transform ignore)
    {
        vel = initialVel; angVel = initialAngVel; ignoreRoot = ignore; settled = false;
        destroyAt = lifetime > 0f ? Time.time + lifetime : -1f;
    }

    void Update()
    {
        if (destroyAt > 0f && Time.time >= destroyAt) { Destroy(gameObject); return; }
        if (settled) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        vel += Physics.gravity * dt;
        Vector3 step = vel * dt;
        float dist = step.magnitude;
        if (dist > 1e-4f && Physics.Raycast(transform.position, step / dist, out var h, dist + 0.03f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && (!ignoreRoot || !h.collider.transform.IsChildOf(ignoreRoot)))
        {
            transform.position = h.point + h.normal * 0.025f;
            vel = Vector3.Reflect(vel, h.normal) * 0.32f;
            angVel *= 0.45f;
            if (vel.sqrMagnitude < 0.12f) { vel = Vector3.zero; angVel = Vector3.zero; settled = true; return; }
        }
        else transform.position += step;
        transform.Rotate(angVel * dt, Space.World);
    }
}
