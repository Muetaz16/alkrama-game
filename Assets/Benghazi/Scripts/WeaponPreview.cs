using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// The picture of a weapon in the armoury screen: not a drawing but the weapon itself - the same model the player
// will hold - on a stand of its own high above the map, lit by two lamps and photographed from the side by a
// camera of its own into a texture. It turns slowly a little either way, so its shape reads.
//
// Fourteen things can be shown (the 14th: the M249 with its 4x sight): AK-47, the PKM and the M249 SAW each in three versions (iron sights, holographic sight,
// red-dot sight), the SVD Dragunov (with its flash hider), the RPG-7, the three hand grenades (frag, stun, smoke) and
// the SVD with its suppressor. The camera only runs while a menu is asking for the picture.
public static class WeaponPreview
{
    public const int Count = 38;
    /// <summary>What each entry is: the weapon's number in the game, which sight is on it, and its kind (0..4 for the 5 GPMGs).</summary>
    public static readonly (int weapon, int optic, int kind)[] Entry =
    {
        (0, 0, 0), (3, 0, 0), (3, 1, 0), (3, 2, 0), (3, 0, 1), (3, 1, 1), (3, 2, 1),
        (1, 0, 0), (4, 0, 0), (9, 0, 0), (9, 0, 1), (9, 0, 2), (1, 1, 0), (3, 3, 1),
        (0, 0, 1), (0, 0, 2), (0, 0, 3),
        (3, 3, 0),
        (3, 0, 2), (3, 1, 2), (3, 2, 2), (3, 3, 2),
        (3, 0, 3), (3, 1, 3), (3, 2, 3), (3, 3, 3),
        (3, 0, 4), (3, 1, 4), (3, 2, 4), (3, 3, 4),
        (0, 0, 4),                                         // (the AK arsenal's fourth rifle: 14 AK-74, 15 AK-12, 16 AK-103 black, 30 AK-103 green)
        (0, 0, 5), (0, 0, 6), (0, 0, 7), (0, 0, 8), (0, 0, 9), (0, 0, 10), (0, 0, 11)   // (the NATO rifles, 31-37: M4A1, HK416, HK417, SCAR-H, HK437, FAMAS, G36K)
    };

    public static int Index(int weapon, int optic, int kind = 0)
    {
        if (weapon == 9) return 9 + Mathf.Clamp(kind, 0, 2);
        if (weapon == 0) return kind == 1 ? 14 : kind == 2 ? 15 : kind == 3 ? 16 : kind == 4 ? 30 : kind >= 5 && kind <= 11 ? 26 + kind : 0;
        if (weapon == 3)
        {
            int k = Mathf.Clamp(kind, 0, GunFactory.MgCount - 1);
            int o = Mathf.Clamp(optic, 0, 3);
            if (k == 0) return o == 3 ? 17 : 1 + o;
            if (k == 1) return o == 3 ? 13 : 4 + o;
            return 18 + (k - 2) * 4 + o;
        }
        return weapon == 1 ? (optic == 1 ? 12 : 7) : 8;
    }

    static Transform root, pivot; static Camera cam; static RenderTexture rt; static Keeper keeper;
    static readonly Transform[] turn = new Transform[Count]; static Material shadowMat;
    static Light rimLamp; static float rimBasePower, snapFlashT;
    static DepthOfField weaponDof;
    static float userYaw = float.NaN, userPitch, userZoom = 1f;
    static readonly Transform[] model = new Transform[Count]; static readonly Bounds[] box = new Bounds[Count], frame = new Bounds[Count];
    static int shown = -1; static readonly int[] shownCamo = new int[Count], shownStock = new int[Count];
    static readonly Vector3 Home = new(0, 1500f, 0);

    /// <summary>True when the player has manually orbited the weapon in 360° Gunsmith inspect mode.</summary>
    public static bool UserOrbiting => !float.IsNaN(userYaw);

    /// <summary>Drag to orbit the weapon 360° in the Armoury.</summary>
    public static void Turn(float dYaw, float dPitch)
    {
        if (float.IsNaN(userYaw)) userYaw = 24f;
        userYaw = Mathf.Repeat(userYaw + dYaw, 360f);
        userPitch = Mathf.Clamp(userPitch + dPitch, -28f, 34f);
    }

    /// <summary>Scroll wheel zoom in/out in the Armoury (0.58x .. 1.25x).</summary>
    public static void ZoomBy(float delta) => userZoom = Mathf.Clamp(userZoom + delta, 0.58f, 1.25f);

    /// <summary>Resets manual orbit & zoom back to smooth auto-showcase.</summary>
    public static void ResetOrbit() { userYaw = float.NaN; userPitch = 0f; userZoom = 1f; }

    /// <summary>Brief metallic rim-light glint when equipping an optic, suppressor, camo, or barrel clamp.</summary>
    public static void TriggerSnapFlash() => snapFlashT = 1f;

    /// <summary>What the stand's own frame work took, ms (the ring laid out, the breakdown moved, the camera set) - for
    /// the armoury's cost probe (-armoryperf). The render itself is the GPU's and shows in the frame time.</summary>
    public static float KeeperMs;
    static readonly System.Diagnostics.Stopwatch keeperSw = new System.Diagnostics.Stopwatch();
    class Keeper : MonoBehaviour
    {
        public int lastAsked;
        void LateUpdate()
        {
            keeperSw.Restart();
            Work();
            KeeperMs = (float)keeperSw.Elapsed.TotalMilliseconds;
        }
        void Work()
        {
            // nobody asked for the picture this frame or the last: stop photographing
            if (cam && cam.enabled && Time.frameCount > lastAsked + 2) cam.enabled = false;
            if (ringOn && Time.frameCount > ringAsked + 2) { foreach (var k in ringEnt) if (model[k]) model[k].gameObject.SetActive(k == shown); }    // (off the armoury: the ring's other guns put away)
            // three-quarter view, muzzle towards the lens, swinging slowly a little either way, or 360° manual inspect
            if (pivot)
            {
                if (!float.IsNaN(userYaw))
                    pivot.localRotation = Quaternion.Euler(userPitch, userYaw, 0f);
                else
                {
                    float baseYaw = focusZone == FocusZone.Camo ? 30f : focusZone == FocusZone.Muzzle ? 18f : 24f;
                    float targetYaw = Mathf.Lerp(baseYaw, 6f, explodeT);
                    float swayAmp = (focusZone == FocusZone.Camo ? 12f : 9f) * (1f - explodeT * 0.78f);
                    float tiltScale = 1f - explodeT * 0.85f;
                    pivot.localRotation = Quaternion.Euler(0, targetYaw + Mathf.Sin(Time.unscaledTime * 0.5f) * swayAmp, 0) * Quaternion.Euler(-3f * tiltScale, 0, 4f * tiltScale);
                }
            }
            if (ringOn) RingLayout();
            if (snapFlashT > 0f)
            {
                snapFlashT = Mathf.MoveTowards(snapFlashT, 0f, Time.unscaledDeltaTime / 0.36f);
                if (rimLamp) rimLamp.intensity = rimBasePower * (1f + 1.85f * snapFlashT * snapFlashT);      // (rimBasePower carries StudioGain)
            }
            Animate();
        }
    }

    static void Ensure()
    {
        if (root) return;
        root = new GameObject("Weapon preview stand").transform; root.position = Home;
        for (int k = 0; k < Count; k++) shownCamo[k] = -1;          // (the machine guns are built in the player's finish: always set it once)
        keeper = root.gameObject.AddComponent<Keeper>();
        for (int i = 0; i < Count; i++)
        {
            // each on a turntable of its own: alone in the middle for one picture, or on the ring with its kind (Ring)
            turn[i] = new GameObject("Turntable " + i).transform; turn[i].SetParent(root, false);
            var holder = new GameObject("Preview " + i).transform; holder.SetParent(turn[i], false);
            var (w, optic, kind) = Entry[i];
            Transform m = w == 0 ? GunFactory.AK(holder, true, kind) : w == 3 ? GunFactory.MG(holder, kind) : w == 1 ? GunFactory.Svd(holder, optic == 1) : w == 9 ? GunFactory.Grenade(holder, kind) : RpgModel.Build(holder, false);
            if (w == 3) GunFactory.PkmSetOptic(m, optic);
            // the PKM and the M249 on show stand on their bipods, legs down and spread, as in the photographs
            if (w == 3)
            {
                var bp = GunFactory.Find(m, "Bipod"); if (bp) bp.localEulerAngles = new Vector3(-100f, 0, 0);       // a little forward of straight down
                var ll = GunFactory.Find(m, "LegL"); if (ll) ll.localEulerAngles = new Vector3(0, 24f, 0);
                var lr = GunFactory.Find(m, "LegR"); if (lr) lr.localEulerAngles = new Vector3(0, -24f, 0);
            }
            // its middle on the turntable's axis. A rifle is framed with its suppressor on (13 cm past the muzzle), so the
            // can is never cut off at the picture's edge; its parts are cut along the bare rifle (box)
            Bounds Measure()
            {
                bool any = false; var b = new Bounds();
                foreach (var r in holder.GetComponentsInChildren<Renderer>(false))
                {
                    var lb = new Bounds(holder.InverseTransformPoint(r.bounds.center), r.bounds.size);
                    if (!any) { b = lb; any = true; } else b.Encapsulate(lb);
                }
                return b;
            }
            var bare = Measure(); var fr = bare;
            if (w == 0) { GunFactory.RifleSetKit(m, true, 0); fr = Measure(); GunFactory.RifleSetKit(m, false, 0); }
            holder.localPosition = -fr.center; box[i] = bare; frame[i] = fr; model[i] = holder;
            holder.gameObject.SetActive(false);
        }
        pivot = turn[0];
        var cg = new GameObject("Preview camera"); cg.transform.SetParent(root, false);
        cam = cg.AddComponent<Camera>();
        // a long lens from a little above: the proportions stay true and the gun has depth
        cam.orthographic = false; cam.fieldOfView = Fov; cam.nearClipPlane = 0.1f; cam.farClipPlane = 12f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.036f, 0.040f, 0.046f, 1f);
        cam.allowHDR = true; cam.depth = -50; cam.enabled = false;
        HookStudio();
        SetupWeaponGrade();
        cg.transform.localPosition = ViewDir * 3f; cg.transform.LookAt(root.position);
        rt = new RenderTexture(1920, 800, 24, RenderTextureFormat.ARGB32) { name = "Weapon preview", antiAliasing = 8 };
        cam.targetTexture = rt;
        // studio backdrop: a warm-neutral gunsmith pool of light behind the gun so dark parkerized steel separates crisply!
        backdrop = Sheet("Preview backdrop", Glow(new Color(0.28f, 0.29f, 0.30f), 1f), new Vector3(-1.6f, 0.1f, 0), Quaternion.LookRotation(Vector3.left), new Vector3(5.8f, 2.8f, 1));
        shadow = Sheet("Preview shadow", Glow(Color.black, 0.62f), Vector3.zero, Quaternion.LookRotation(Vector3.down, Vector3.forward), new Vector3(0.5f, 1.7f, 1));
        shadow.SetParent(pivot, false); shadowMat = shadow.GetComponent<MeshRenderer>().sharedMaterial;
        // balanced AAA gunsmith studio lighting: warm key, broad camera-side soft fill (reveals flat steel receiver & dust!),
        // controlled cool back-rim (no harsh chrome outline), low bounce fill, and top Mediterranean rim
        Lamp(new Vector3(2.4f, 1.8f, 1.2f), new Color(1f, 0.975f, 0.945f), 3.3f);
        Lamp(new Vector3(2.7f, 0.45f, -0.85f), new Color(1f, 0.975f, 0.95f), 2.05f);
        Lamp(new Vector3(-1.3f, 1.5f, -1.6f), new Color(0.76f, 0.85f, 1f), 2.5f);
        Lamp(new Vector3(1.6f, -0.85f, -1.2f), new Color(0.86f, 0.88f, 0.94f), 1.15f);
        rimBasePower = 1.40f * StudioGain;
        rimLamp = Lamp(new Vector3(0.6f, 2.4f, 0.2f), new Color(1f, 0.97f, 0.92f), 1.40f);      // (Lamp applies StudioGain: rimBasePower is the lamp as lit)
    }

    const int WeaponGradeLayer = 27;
    static void SetupWeaponGrade()
    {
        var cd = cam.GetUniversalAdditionalCameraData();
        cd.SetRenderer(1);
        cd.renderPostProcessing = true;
        cd.volumeLayerMask = 1 << WeaponGradeLayer;
        var vg = new GameObject("Weapon preview grade") { layer = WeaponGradeLayer };
        vg.transform.SetParent(root, false);
        var bc = vg.AddComponent<BoxCollider>(); bc.isTrigger = true; bc.size = new Vector3(18f, 18f, 18f);
        var vol = vg.AddComponent<Volume>(); vol.isGlobal = false; vol.blendDistance = 0f; vol.priority = 100;
        var prof = ScriptableObject.CreateInstance<VolumeProfile>(); vol.sharedProfile = prof;
        var tm = prof.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
        // (15 Dec 2026: URP's ACES pushes a saturated hue further - the RAL8000 coat of 129/107/69, its blue 0.53 of its red, came out at
        //  0.46: a yellow, not the reference photograph's olive-tan. Saturation -12 gives back the paint's own hue)
        var ca = prof.Add<ColorAdjustments>(true); ca.saturation.Override(-12f);
        var bl = prof.Add<Bloom>(true); bl.intensity.Override(0.14f); bl.threshold.Override(1.05f); bl.scatter.Override(0.55f);
        weaponDof = prof.Add<DepthOfField>(true); weaponDof.mode.Override(DepthOfFieldMode.Bokeh);
        weaponDof.focusDistance.Override(3.0f); weaponDof.focalLength.Override(90f); weaponDof.aperture.Override(4.0f);
    }

    const float Fov = 15f; static readonly Vector3 ViewDir = new Vector3(1f, 0.17f, 0.06f).normalized;
    static Transform backdrop, shadow;
    static Transform Sheet(string name, Texture2D tex, Vector3 at, Quaternion rot, Vector3 scale)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Quad); g.name = name; Object.Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(root, false); g.transform.localPosition = at; g.transform.localRotation = rot; g.transform.localScale = scale;
        var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = new Material(Rp.Fx) { name = name, mainTexture = tex }; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return g.transform;
    }
    // a soft round patch of one colour, fading out to nothing at the edge
    static Texture2D Glow(Color c, float strength)
    {
        const int n = 128; var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).magnitude / (n / 2f), a = Mathf.Clamp01(1 - d); a = a * a * (3 - 2 * a);
            px[y * n + x] = new Color(c.r, c.g, c.b, a * strength);
        }
        t.SetPixels(px); t.Apply(); return t;
    }

    static Light Lamp(Vector3 at, Color c, float power)
    {
        var g = new GameObject("Preview lamp"); g.transform.SetParent(root, false); g.transform.localPosition = at;
        var l = g.AddComponent<Light>(); l.type = LightType.Point; l.range = 7f; l.color = c; l.intensity = power * StudioGain; l.shadows = LightShadows.None;
        return l;
    }

    // (15 Dec 2026, owner: the HK416 and the MG5 "flat yellow, like clay" in the armoury, with two screenshots) The stand is in
    // the game's scene: the time of day's sun and sky lit the gun on top of its own lamps - about two thirds of its light -
    // so a tan coat of 129/107/69 came out at ~240/200/140, washed flat, its engravings and edges burnt out, and the
    // picture changed with the hour (orange at sunset, dim at night). While the preview camera draws, the sun is off and
    // the ambient is a neutral studio grey (0.21 all round, 0.10 more from above), and the lamps carry the light alone,
    // 1.4x what they were; the game's camera gets its sun, sky and fog back the moment the picture is drawn.
    // (1.4 took the tan to 1.48x its albedo through the ACES curve - 191/161/102 - and the black only to 1.13x; 1.0 with the
    //  warm lamps, 164/131/76: a saturated yellow against the reference photograph's 141/118/78) 0.9, and the key, fill and
    //  top lamps near white (they were 1/0.95/0.88 and 1/0.94/0.82: ACES pushed their warmth into the tan)
    const float StudioGain = 0.9f;
    static bool studioHooked; static float studioScan;
    static Light[] studioSuns = new Light[0]; static float[] studioSunI = new float[0];
    static SphericalHarmonicsL2 studioSavedProbe; static bool studioSavedFog, studioActive;
    static SphericalHarmonicsL2 StudioProbe()
    {
        var sh = new SphericalHarmonicsL2(); sh.AddAmbientLight(new Color(0.205f, 0.208f, 0.212f));
        sh.AddDirectionalLight(Vector3.up, new Color(0.10f, 0.10f, 0.10f), 1f); return sh;
    }
    static void HookStudio()
    {
        if (studioHooked) return; studioHooked = true;
        RenderPipelineManager.beginCameraRendering += StudioBegin; RenderPipelineManager.endCameraRendering += StudioEnd;
    }
    static void StudioBegin(ScriptableRenderContext ctx, Camera c)
    {
        if (!cam || c != cam || studioActive) return;
        if (Time.unscaledTime > studioScan)
        {
            studioScan = Time.unscaledTime + 2f; var l = new List<Light>();
            foreach (var x in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (x && x.type == LightType.Directional) l.Add(x);
            studioSuns = l.ToArray(); studioSunI = new float[studioSuns.Length];
        }
        for (int i = 0; i < studioSuns.Length; i++) if (studioSuns[i]) { studioSunI[i] = studioSuns[i].intensity; studioSuns[i].intensity = 0f; }
        studioSavedProbe = RenderSettings.ambientProbe; RenderSettings.ambientProbe = StudioProbe();
        studioSavedFog = RenderSettings.fog; RenderSettings.fog = false; studioActive = true;
    }
    static void StudioEnd(ScriptableRenderContext ctx, Camera c)
    {
        if (c != cam || !studioActive) return;
        for (int i = 0; i < studioSuns.Length; i++) if (studioSuns[i]) studioSuns[i].intensity = studioSunI[i];
        RenderSettings.ambientProbe = studioSavedProbe; RenderSettings.fog = studioSavedFog; studioActive = false;
    }

    /// <summary>The picture of entry i (see Entry). Call it every frame the picture is on the screen.</summary>
    public static Texture Picture(int i)
    {
        Ensure();
        i = Mathf.Clamp(i, 0, Count - 1);
        if (ringOn) LeaveRing();
        if (i != shown)
        {
            for (int k = 0; k < Count; k++) model[k].gameObject.SetActive(k == i);
            shown = i; Front(i);
            // the frame fits the longest weapon a little loosely, so they keep their sizes against each other
            bool small = Entry[i].weapon == 9;
            float len = Mathf.Max(frame[i].size.z, small ? 0.30f : 0.9f), tall = Mathf.Max(frame[i].size.y, small ? 0.13f : 0.2f);
            float half = Mathf.Max(len * 0.54f / cam.aspect, tall * 0.70f), dist = half / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
            baseDist = dist; cam.transform.localPosition = ViewDir * dist * (1f + 0.62f * explodeT); cam.transform.LookAt(root.position);
            if (shadow) { shadow.localPosition = new Vector3(0, -box[i].size.y * 0.5f - 0.03f, 0); shadow.localScale = small ? new Vector3(0.16f, 0.16f, 1) : new Vector3(0.55f, len * 1.25f, 1); }
        }
        Finish(i);
        keeper.lastAsked = Time.frameCount;
        if (!cam.enabled) cam.enabled = true;
        return rt;
    }

    // each on show in the finish chosen for it (the material only: built once, swapped here) - the AK-74, FAL and
    // G36, the SVD, the PKM and the M249; the AK-47, the RPG and the grenades have none
    static void Finish(int i)
    {
        var (ew, _, ek) = Entry[i];
        int camo = ew == 0 ? (ek > 0 ? Mathf.Clamp(HeroRoster.RifleCamo, 0, GunFactory.CamoCount - 1) : 0) : ew == 1 ? GunFactory.SvdSkin : ew == 3 ? GunFactory.MgSkin : 0;
        bool full = camo > 0 && (ew == 0 ? ek > 0 && HeroRoster.RifleCamoFull : ew == 1 ? HeroRoster.SvdCamoFull : ew == 3 && HeroRoster.MgCamoFull);
        // the rifles with the optic chosen for them (GunRifleOptics), and the full coat
        // and its accessories (GunRifleKit): the suppressor, the laser or the light
        bool mgCan = ew == 3 && HeroRoster.MgSuppressed && GunFactory.MgCanFits(ek);          // the machine gun's can (V2 brief)
        int opt = ew == 0 ? GunFactory.RifleOpt : 0, kit = ew == 0 ? (GunFactory.RifleQuiet ? 1 : 0) + GunFactory.RifleSideOn * 2 : mgCan ? 1 : 0, key = camo * 10 + (full ? 100 : 0) + opt + kit * 1000;
        // a rifle of the arsenal with the stock chosen for it: the one stock changed on this picture's own copy. It was
        // broken down with its old stock: put together first, and broken down again if the breakdown is on show
        int stk = ew == 0 && GunFactory.RifleTakesStocks(ek) ? Mathf.Clamp(HeroRoster.RifleStock, 0, GunFactory.AkStockCount - 1) : 0;
        if (stk != shownStock[i]) { shownStock[i] = stk; Unbreak(i); GunFactory.AkSetStock(model[i], stk); shownCamo[i] = -1; if (explode && i == shown) broken[i] = Break(i); }
        if (key != shownCamo[i]) { shownCamo[i] = key; if (ew == 0) { GunFactory.RifleSetOptic(model[i], opt); GunFactory.RifleSetKit(model[i], GunFactory.RifleQuiet, GunFactory.RifleSideOn); } if (ew == 3) GunFactory.MgSetCan(model[i], mgCan); GunFactory.SetSkin(model[i], camo, full); }
    }
    // the turntable in front: the one the camera, the breakdown and the contact shadow follow
    static void Front(int i) { pivot = turn[i]; if (shadow) { shadow.SetParent(pivot, false); shadow.localPosition = new Vector3(0, -box[i].size.y * 0.5f - 0.03f, 0); } }

    // ---------------------------------------------------------------------------------------------------------
    // The modification view: the weapon broken down into its parts, drawn apart along it - the stock back, the
    // fore-end and barrel forward, the muzzle device further, the magazine down, the optic up - and back together
    // again, eased over a third of a second. Only this picture's own copy of the gun is touched: never the guns in
    // the hands, their prefabs, their animation or their IK. The real rifles' meshes are single pieces (all their
    // steel in one, all their black in another): those are cut in this copy at the planes along the gun where the
    // real one comes apart (WeaponDef.explodeCuts), each triangle to the side its middle is on. Once per gun.
    public enum Part { Stock, Grip, Receiver, GasTube, Barrel, Magazine, Optic, Muzzle }
    public enum FocusZone { Whole, Optic, Muzzle, Fore, Camo }
    public const int PartCount = 8;
    static float explodeT, baseDist; static bool explode;
    static FocusZone focusZone = FocusZone.Whole;
    static Vector3 curLookOff; static float curZoomMul = 1f;
    sealed class Mover { public Transform t; public Vector3 home, off; public Part part; }
    sealed class Breakdown { public readonly List<Mover> movers = new(); public readonly List<Renderer>[] parts = new List<Renderer>[PartCount]; }
    static readonly Breakdown[] broken = new Breakdown[Count];
    public static int Shown => shown;
    public static float ExplodeT => explodeT;

    /// <summary>Break the weapon on show down (true) or put it together (false).</summary>
    public static void Explode(bool on) { explode = on; if (!on) focusZone = FocusZone.Whole; if (on && shown >= 0 && broken[shown] == null) broken[shown] = Break(shown); }

    /// <summary>Smoothly directs the Gunsmith camera toward the active modification zone (Optic, Muzzle, Fore, Camo, or Whole).</summary>
    public static void SetFocus(FocusZone zone) => focusZone = zone;

    static void Animate()
    {
        float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
        explodeT = Mathf.MoveTowards(explodeT, explode ? 1f : 0f, dt / 0.35f);
        float e = Mathf.SmoothStep(0, 1, explodeT);
        for (int i = 0; i < Count; i++)
        {
            var b = broken[i]; if (b == null) continue;
            float k = i == shown ? e : 0f;
            foreach (var m in b.movers) if (m.t) m.t.localPosition = m.home + m.off * k;
        }
        if (ringOn && cam && shown >= 0) { RingCamera(dt); return; }
        if (cam && shown >= 0 && baseDist > 0)
        {
            float len = Mathf.Max(0.4f, box[shown].size.z);
            Vector3 wantOff = Vector3.zero;
            float wantZoom = 1f;
            if (explode)
            {
                // Keep all 8 exploded ordnance assemblies 100% framed inside the viewport between top & bottom callout rows!
                // Never zoom in or pan up in exploded mode (which previously pushed Magazine/Grip off bottom and Muzzle off right).
                wantOff = new Vector3(0f, -0.010f * len, +0.028f * len);
                wantZoom = 1.0f;
            }
            float rate = 1f - Mathf.Exp(-dt * 7f);
            curLookOff = Vector3.Lerp(curLookOff, wantOff, rate);
            curZoomMul = Mathf.Lerp(curZoomMul, wantZoom * userZoom, rate);
            Vector3 lookAtWorld = root.position + (pivot ? pivot.TransformDirection(curLookOff) : curLookOff);
            cam.transform.localPosition = (pivot ? pivot.localRotation * curLookOff : curLookOff) + ViewDir * baseDist * (1f + 0.62f * e) * curZoomMul;
            cam.transform.LookAt(lookAtWorld);
            if (weaponDof) weaponDof.focusDistance.value = Vector3.Distance(cam.transform.position, lookAtWorld);
        }
    }

    /// <summary>Draws an authentic illuminated ADS Reticle Sight Picture overlay inside the Armoury viewport (Phase 4).
    /// opticKind: 0 = Iron Sights, 1 = Holographic (65-MOA ring + dot), 2 = Red Dot (2-MOA tube), 3 = 4x / PSO Scope.</summary>
    public static void DrawAdsReticleOverlay(Rect r, int opticKind, bool isSniper = false)
    {
        float u = UiKit.U;
        var c = r.center;
        float rad = Mathf.Min(r.width, r.height) * 0.42f;
        // Darkened optical peripheral tube / housing vignette
        UiKit.Fill(r, new Color(0.01f, 0.015f, 0.022f, 0.78f), 12f * u);
        // Subtle green/blue anti-reflective lens tint circle
        var lensR = new Rect(c.x - rad, c.y - rad, rad * 2f, rad * 2f);
        UiKit.Fill(lensR, new Color(0.06f, 0.14f, 0.16f, 0.45f), rad);
        UiKit.Stroke(lensR, new Color(0.08f, 0.09f, 0.10f, 0.96f), Mathf.Max(6f, 9f * u), rad);
        UiKit.Stroke(new Rect(lensR.x - 2f, lensR.y - 2f, lensR.width + 4f, lensR.height + 4f), new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.35f), Mathf.Max(1f, 1.5f * u), rad + 2f);

        Color glowRed = new(1f, 0.16f, 0.12f, 0.96f);
        Color glowHalo = new(1f, 0.22f, 0.14f, 0.30f);

        if (isSniper || opticKind == 3)
        {
            // 4x / PSO Precision Illuminated BDC Reticle
            Color wire = new(0.04f, 0.05f, 0.06f, 0.92f);
            float t = Mathf.Max(1.5f, 2f * u);
            UiKit.Fill(new Rect(c.x - rad * 0.88f, c.y - t * 0.5f, rad * 0.72f, t), wire, 0f);
            UiKit.Fill(new Rect(c.x + rad * 0.16f, c.y - t * 0.5f, rad * 0.72f, t), wire, 0f);
            UiKit.Fill(new Rect(c.x - t * 0.5f, c.y + rad * 0.16f, t, rad * 0.72f), wire, 0f);
            // Illuminated red center chevron & range ticks
            UiKit.Chevron(new Vector2(c.x, c.y + 4f * u), 14f * u, glowRed, pointRight: true, thick: 2.2f * u);
            for (int k = 1; k <= 3; k++)
            {
                float yk = c.y + k * (rad * 0.18f), wk = (18f - k * 3f) * u;
                UiKit.Fill(new Rect(c.x - wk * 0.5f, yk, wk, t), glowRed, 0f);
            }
            UiKit.LabelShadow(new Rect(r.x + 18f * u, r.yMax - 30f * u, r.width - 36f * u, 22f * u),
                UiKit.Tx("معاينة المنظار البصري 4×  ·  شعيرات تقدير المدى", "4x OPTICAL RETICLE PREVIEW  ·  BDC RANGEFINDER"), UiKit.StMicroCenter, UiKit.Gold);
        }
        else if (opticKind == 1)
        {
            // Holographic EOTech 65-MOA Ring + 4 Cardinal Ticks + 1-MOA Center Dot
            float rr = rad * 0.44f;
            UiKit.Stroke(new Rect(c.x - rr, c.y - rr, rr * 2f, rr * 2f), glowHalo, 5f * u, rr);
            UiKit.Stroke(new Rect(c.x - rr, c.y - rr, rr * 2f, rr * 2f), glowRed, Mathf.Max(2f, 2.4f * u), rr);
            float tk = 10f * u, tw = Mathf.Max(2f, 2.4f * u);
            UiKit.Fill(new Rect(c.x - tw * 0.5f, c.y - rr - tk * 0.6f, tw, tk), glowRed, 1f);
            UiKit.Fill(new Rect(c.x - tw * 0.5f, c.y + rr - tk * 0.4f, tw, tk), glowRed, 1f);
            UiKit.Fill(new Rect(c.x - rr - tk * 0.6f, c.y - tw * 0.5f, tk, tw), glowRed, 1f);
            UiKit.Fill(new Rect(c.x + rr - tk * 0.4f, c.y - tw * 0.5f, tk, tw), glowRed, 1f);
            UiKit.Fill(new Rect(c.x - 5f * u, c.y - 5f * u, 10f * u, 10f * u), glowHalo, 5f * u);
            UiKit.Fill(new Rect(c.x - 2.5f * u, c.y - 2.5f * u, 5f * u, 5f * u), glowRed, 2.5f * u);
            UiKit.LabelShadow(new Rect(r.x + 18f * u, r.yMax - 30f * u, r.width - 36f * u, 22f * u),
                UiKit.Tx("معاينة المنظار الهولوغرافي  ·  حلقة 65 MOA ونقطة مركزية", "HOLOGRAPHIC RETICLE PREVIEW  ·  65-MOA RING & DOT"), UiKit.StMicroCenter, UiKit.Gold);
        }
        else if (opticKind == 2)
        {
            // Red Dot Reflex (Crisp 2-MOA ruby dot)
            UiKit.Fill(new Rect(c.x - 9f * u, c.y - 9f * u, 18f * u, 18f * u), glowHalo, 9f * u);
            UiKit.Fill(new Rect(c.x - 4f * u, c.y - 4f * u, 8f * u, 8f * u), glowRed, 4f * u);
            UiKit.LabelShadow(new Rect(r.x + 18f * u, r.yMax - 30f * u, r.width - 36f * u, 22f * u),
                UiKit.Tx("معاينة منظار النقطة الحمراء  ·  نقطة دقيقة 2 MOA", "RED DOT RETICLE PREVIEW  ·  2-MOA REFLEX DOT"), UiKit.StMicroCenter, UiKit.Gold);
        }
        else
        {
            // Crisp Steel Iron Sights (Rear notch + hooded front post)
            Color steel = new(0.10f, 0.11f, 0.13f, 0.96f);
            float postW = 7f * u, postH = rad * 0.62f;
            UiKit.Fill(new Rect(c.x - postW * 0.5f, c.y, postW, postH), steel, 2f * u);
            UiKit.Fill(new Rect(c.x - 2.2f * u, c.y + 3f * u, 4.4f * u, 4.4f * u), new Color(0.95f, 0.92f, 0.78f, 0.95f), 2.2f * u); // Tritium front dot
            float notchW = rad * 0.52f, notchH = rad * 0.24f;
            UiKit.Fill(new Rect(c.x - rad * 0.72f, c.y + 8f * u, notchW, notchH), steel, 2f * u);
            UiKit.Fill(new Rect(c.x + rad * 0.20f, c.y + 8f * u, notchW, notchH), steel, 2f * u);
            UiKit.LabelShadow(new Rect(r.x + 18f * u, r.yMax - 30f * u, r.width - 36f * u, 22f * u),
                UiKit.Tx("معاينة النيشان الحديدي الأصلي  ·  شعيرة أمامية مضيئة", "IRON SIGHTS PREVIEW  ·  TRITIUM FRONT POST"), UiKit.StMicroCenter, UiKit.Gold);
        }
        GUI.color = Color.white;
    }

    // a part known by its name, else Receiver (the rest is separated by 2D military-ordnance sub-assembly planes):
    // whole optics, whole magazines/ammo boxes/belts, whole suppressors, and whole rail accessories NEVER get sliced!
    static Part NameKind(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.StartsWith("magazine") || n.EndsWith("_mag") || n.Contains("ammo box") || n.Contains("pouch")) return Part.Magazine;
        if (n.StartsWith("optic") || n.Contains("rifle optics") || n.Contains("rifle mount") || n.Contains("scope") || n.Contains("pso") || n.Contains("g36 sights") || n.Contains("holo") || n.Contains("reddot") || n.Contains("4x")) return Part.Optic;
        if (n == "rifle suppressor" || n.Contains("suppressor")) return Part.Muzzle;
        if (n == "rifle side clamp" || n.Contains("laser") || n.Contains("light")) return Part.GasTube;
        return Part.Receiver;
    }
    static Part ByName(Transform t, Transform holder)
    {
        for (var x = t; x && x != holder; x = x.parent) { var k = NameKind(x.name); if (k != Part.Receiver) return k; }
        return Part.Receiver;
    }
    // the outermost node of that kind: it moves, and all in it with it
    static Transform NamedNode(Transform t, Transform holder, Part p)
    {
        Transform best = null;
        for (var x = t; x && x != holder; x = x.parent) if (NameKind(x.name) == p) best = x;
        return best ? best : t;
    }

    // a weapon put together again as it was before Break: the cut pieces gone, its own renderers back on
    static void Unbreak(int i)
    {
        var b = broken[i]; if (b == null || !model[i]) { broken[i] = null; return; }
        foreach (var m in b.movers) if (m.t) m.t.localPosition = m.home;
        foreach (var mf in model[i].GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.name.StartsWith("part ") || !mf.transform.parent) continue;
            var pr = mf.transform.parent.GetComponent<MeshRenderer>(); if (pr) pr.enabled = true;
            if (mf.sharedMesh) Object.Destroy(mf.sharedMesh);
            mf.transform.SetParent(null, false); mf.gameObject.SetActive(false); Object.Destroy(mf.gameObject);
        }
        broken[i] = null;
    }

    static Breakdown Break(int i)
    {
        var holder = model[i]; var b = new Breakdown(); for (int k = 0; k < PartCount; k++) b.parts[k] = new List<Renderer>();
        var (def, _) = WeaponCatalog.Get().ByEntry(i);
        var bx = box[i]; float L = Mathf.Max(0.2f, bx.size.z), z0 = bx.min.z;

        // Measure true mechanical landmarks (bore axis Y from Muzzle, pistol-grip center Z from GripR)
        // so the pistol grip, stock, gas tube/handguard, barrel, and muzzle break apart on REAL ordnance joints — ZERO chopped grips!
        var mNode = GunFactory.Find(holder, "Muzzle");
        var gRNode = GunFactory.Find(holder, "GripR");
        bool isMg = def && def.binding == WeaponBinding.MachineGun;
        float boreY = mNode ? holder.InverseTransformPoint(mNode.position).y : (bx.center.y + bx.size.y * 0.14f);
        float gripZ = gRNode ? holder.InverseTransformPoint(gRNode.position).z : (z0 + L * 0.285f);
        // Place Stock cut cleanly behind the angled pistol-grip heel (stock hinge) so ZERO heel tip ever splits into Stock!
        float zStockCut = isMg
            ? Mathf.Clamp(gripZ - 0.088f, z0 + L * 0.17f, z0 + L * 0.235f)
            : Mathf.Clamp(gripZ - 0.054f, z0 + L * 0.17f, z0 + L * 0.27f);
        float zGripFront = Mathf.Min(gripZ + 0.068f, z0 + L * 0.39f);
        float yGripTop = boreY - (isMg ? 0.050f : 0.042f);
        float zGasStart = z0 + L * (isMg ? 0.52f : 0.51f);
        float zBarrelStart = z0 + L * (isMg ? 0.77f : 0.75f);
        float zMuzzleCut = z0 + L * (def && def.explodeCuts.z > 0.80f ? def.explodeCuts.z : 0.905f);

        Part Region2D(float cz, float cy)
        {
            if (cz < zStockCut) return Part.Stock;
            if (cz >= zStockCut && cz <= zGripFront && cy < yGripTop) return Part.Grip;
            if (cz > zMuzzleCut) return Part.Muzzle;
            if (cz > zBarrelStart) return Part.Barrel;
            if (cz > zGasStart) return Part.GasTube;
            return Part.Receiver;
        }
        Vector3 Off(Part p) => p switch
        {
            Part.Stock    => new Vector3(0f, 0f, -0.130f * L),
            Part.Grip     => new Vector3(0f, -0.078f * L, -0.015f * L),
            Part.GasTube  => new Vector3(0f, +0.042f * L, +0.065f * L),
            Part.Barrel   => new Vector3(0f, -0.010f * L, +0.132f * L),
            Part.Muzzle   => new Vector3(0f, -0.010f * L, +0.195f * L),
            Part.Magazine => new Vector3(0f, -0.086f * L, +0.014f * L),
            Part.Optic    => new Vector3(0f, +0.082f * L, 0f),
            _             => Vector3.zero
        };
        var moverOf = new Dictionary<Transform, Part>();
        var toHolder = holder.worldToLocalMatrix;
        foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(true))
        {
            var named = ByName(r.transform, holder);
            if (named != Part.Receiver) { var node = NamedNode(r.transform, holder, named); moverOf[node] = named; b.parts[(int)named].Add(r); continue; }
            var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
            if (!mesh) continue;
            // where its pieces lie along the gun (2D longitudinal Z & vertical Y!)
            var M = toHolder * r.transform.localToWorldMatrix;
            if (!mesh.isReadable)
            {
                var c = holder.InverseTransformPoint(r.bounds.center); var p = Region2D(c.z, c.y);
                if (p != Part.Receiver) moverOf[r.transform] = p; b.parts[(int)p].Add(r); continue;
            }
            var v = mesh.vertices; var zs = new float[v.Length]; var ys = new float[v.Length];
            for (int k = 0; k < v.Length; k++) { var q = M.MultiplyPoint3x4(v[k]); zs[k] = q.z; ys[k] = q.y; }
            var lists = new List<int>[PartCount, mesh.subMeshCount]; var used = new bool[PartCount];
            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                var tri = mesh.GetTriangles(sm);
                for (int k = 0; k + 2 < tri.Length; k += 3)
                {
                    int i0 = tri[k], i1 = tri[k + 1], i2 = tri[k + 2];
                    var p = Region2D((zs[i0] + zs[i1] + zs[i2]) / 3f, (ys[i0] + ys[i1] + ys[i2]) / 3f);
                    (lists[(int)p, sm] ??= new List<int>()).AddRange(new[] { i0, i1, i2 }); used[(int)p] = true;
                }
            }
            int nUsed = 0; for (int k = 0; k < PartCount; k++) if (used[k]) nUsed++;
            if (nUsed <= 1)
            {
                Part only = Part.Receiver; for (int k = 0; k < PartCount; k++) if (used[k]) only = (Part)k;
                if (only != Part.Receiver) moverOf[r.transform] = only; b.parts[(int)only].Add(r); continue;
            }
            // cut: a copy of the mesh for each part with only that part's triangles, the original hidden
            for (int k = 0; k < PartCount; k++)
            {
                if (!used[k]) continue;
                var pm = Object.Instantiate(mesh); pm.name = mesh.name + " (" + (Part)k + ")";
                for (int sm = 0; sm < mesh.subMeshCount; sm++) pm.SetTriangles(lists[k, sm] ?? new List<int>(), sm, false);
                // its own bounds, from its own triangles: the label falls on this piece, not on the whole gun's middle
                Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                for (int sm = 0; sm < mesh.subMeshCount; sm++) if (lists[k, sm] != null) foreach (var ix in lists[k, sm]) { lo = Vector3.Min(lo, v[ix]); hi = Vector3.Max(hi, v[ix]); }
                pm.bounds = new Bounds((lo + hi) * 0.5f, hi - lo);
                var g = new GameObject("part " + (Part)k); g.transform.SetParent(r.transform, false);
                g.AddComponent<MeshFilter>().sharedMesh = pm;
                var nr = g.AddComponent<MeshRenderer>(); nr.sharedMaterials = r.sharedMaterials; nr.shadowCastingMode = r.shadowCastingMode;
                b.parts[k].Add(nr);
                if (k != (int)Part.Receiver) moverOf[g.transform] = (Part)k;
            }
            r.enabled = false;
        }
        // a node inside another that moves goes with it: moved once
        foreach (var kv in moverOf)
        {
            bool inner = false;
            for (var x = kv.Key.parent; x && x != holder; x = x.parent) if (moverOf.ContainsKey(x)) { inner = true; break; }
            if (inner) continue;
            var t = kv.Key; var off = Off(kv.Value);
            var local = t.parent ? t.parent.InverseTransformVector(holder.TransformVector(off)) : off;
            b.movers.Add(new Mover { t = t, home = t.localPosition, off = local, part = kv.Value });
        }
        return b;
    }

    // ---- where each label points: a point ON the part's own surface, not the middle of its pieces' boxes (the middle
    // of a fore-end and its bipod was a point in the air beside the legs). For the long parts - stock, receiver,
    // fore-end, muzzle - the vertex nearest to the bore line at three places along the part (its middle, a third
    // in from each end), on the side the camera sees; for the magazine and the optic the same at their own middle
    // height. Each kept as a vertex of a mesh on its own transform, so it rides the part when it is drawn apart.
    // Worked out again only when the part's shown pieces change (another optic, the suppressor put on).
    public const int AnchorCount = 3;
    static readonly Transform[,] anchorT = new Transform[PartCount, AnchorCount];
    static readonly Vector3[,] anchorP = new Vector3[PartCount, AnchorCount];
    static readonly int[] anchorKey = new int[PartCount]; static int anchorShown = -1; static Transform anchorMuzzle;
    static readonly List<Vector3> av = new List<Vector3>(); static readonly List<int> ai = new List<int>();
    static readonly float[] anchorF = { 0.5f, 0.3f, 0.7f };
    // the stock: toward its butt and at its own middle height (a buffer tube at the bore is the receiver's end to the eye)
    static readonly float[] anchorStockF = { 0.35f, 0.2f, 0.5f };

    static void Anchors()
    {
        var b = broken[shown]; var holder = model[shown];
        if (anchorShown != shown) { anchorShown = shown; for (int k = 0; k < PartCount; k++) anchorKey[k] = 0; anchorMuzzle = GunFactory.Find(holder, "Muzzle"); }
        var toHolder = holder.worldToLocalMatrix;
        float boreY = anchorMuzzle ? holder.InverseTransformPoint(anchorMuzzle.position).y : 0f;
        for (int k = 0; k < PartCount; k++)
        {
            int key = 17;
            foreach (var r in b.parts[k]) if (r && r.enabled && r.gameObject.activeInHierarchy) key = key * 31 + r.GetHashCode();
            if (key == anchorKey[k]) continue;
            anchorKey[k] = key;
            for (int c = 0; c < AnchorCount; c++) anchorT[k, c] = null;
            // the part's extent from the vertices of its triangles (a cut piece keeps all the mesh's vertices)
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity; Renderer biggest = null; float bigV = -1;
            foreach (var r in b.parts[k])
            {
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
                float vol = r.bounds.size.x * r.bounds.size.y * r.bounds.size.z; if (vol > bigV) { bigV = vol; biggest = r; }
                if (!mesh || !mesh.isReadable) continue;
                var M = toHolder * r.transform.localToWorldMatrix; mesh.GetVertices(av);
                for (int sm = 0; sm < mesh.subMeshCount; sm++) { mesh.GetIndices(ai, sm); foreach (int i in ai) { var q = M.MultiplyPoint3x4(av[i]); lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q); } }
            }
            if (!biggest) continue;
            if (lo.x > hi.x) { for (int c = 0; c < AnchorCount; c++) { anchorT[k, c] = biggest.transform; anchorP[k, c] = biggest.transform.InverseTransformPoint(biggest.bounds.center); } continue; }
            bool lengthwise = k != (int)Part.Magazine && k != (int)Part.Optic && k != (int)Part.Grip;
            var ideal = new Vector3[AnchorCount]; var best = new float[AnchorCount];
            for (int c = 0; c < AnchorCount; c++)
            {
                bool stock = k == (int)Part.Stock;
                float y = lengthwise && !stock ? Mathf.Clamp(boreY, lo.y, hi.y) : (lo.y + hi.y) * 0.5f;
                ideal[c] = new Vector3(hi.x, y, Mathf.Lerp(lo.z, hi.z, stock ? anchorStockF[c] : anchorF[c])); best[c] = float.MaxValue;
            }
            foreach (var r in b.parts[k])
            {
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
                if (!mesh || !mesh.isReadable) continue;
                var M = toHolder * r.transform.localToWorldMatrix; mesh.GetVertices(av);
                for (int sm = 0; sm < mesh.subMeshCount; sm++)
                {
                    mesh.GetIndices(ai, sm);
                    foreach (int i in ai)
                    {
                        var q = M.MultiplyPoint3x4(av[i]);
                        for (int c = 0; c < AnchorCount; c++)
                        {
                            float dx = (q.x - ideal[c].x) * 0.35f, dy = q.y - ideal[c].y, dz = q.z - ideal[c].z, d = dx * dx + dy * dy + dz * dz;
                            if (d < best[c]) { best[c] = d; anchorT[k, c] = r.transform; anchorP[k, c] = av[i]; }
                        }
                    }
                }
            }
        }
    }

    /// <summary>Where each part's label points in its picture (0..1 across and up): AnchorCount places on the part's own
    /// surface, the first the preferred; NaN for a part the weapon on show has not (or not now).</summary>
    public static void PartAnchors(Vector2[,] res)
    {
        for (int k = 0; k < PartCount; k++) for (int c = 0; c < AnchorCount; c++) res[k, c] = new Vector2(float.NaN, float.NaN);
        if (!cam || shown < 0 || broken[shown] == null) return;
        Anchors();
        for (int k = 0; k < PartCount; k++)
            for (int c = 0; c < AnchorCount; c++)
            {
                var t = anchorT[k, c]; if (!t || !t.gameObject.activeInHierarchy) continue;
                var v = cam.WorldToViewportPoint(t.TransformPoint(anchorP[k, c])); res[k, c] = new Vector2(v.x, v.y);
            }
    }

    /// <summary>The box each part covers in the picture (0..1, y up): for keeping the leader lines off the other parts.
    /// Empty (zero size) for a part not shown.</summary>
    public static void PartRects(Rect[] res)
    {
        for (int k = 0; k < PartCount; k++) res[k] = Rect.zero;
        if (!cam || shown < 0 || broken[shown] == null) return;
        for (int k = 0; k < PartCount; k++)
        {
            float x0 = 2, y0 = 2, x1 = -1, y1 = -1;
            foreach (var r in broken[shown].parts[k])
            {
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var bb = r.bounds;
                for (int c = 0; c < 8; c++)
                {
                    var w = new Vector3((c & 1) == 0 ? bb.min.x : bb.max.x, (c & 2) == 0 ? bb.min.y : bb.max.y, (c & 4) == 0 ? bb.min.z : bb.max.z);
                    var v = cam.WorldToViewportPoint(w); x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
                }
            }
            if (x1 > x0) res[k] = Rect.MinMaxRect(x0, y0, x1, y1);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // The armoury's ring (13 Dec 2026): all the weapons of one kind at once on a level ellipse round a point behind
    // the one in front - that one whole and lit, the others round the back of it smaller, higher and further from
    // the lamps, each turning slowly. A wheel step, an arrow or a click brings the next round the shortest way,
    // eased (a spring). Each is shown at a length of its own kind's (grenades are not drawn at a machine gun's
    // length, nor a machine gun at a grenade's), so none covers the next. Only the kind on show is in the ring, and
    // the camera only runs while the armoury asks. The picture's ground is clear (alpha 0): the screen behind shows
    // through it - no box. The modification: the others shrink away behind in 0.28 s, the one in front comes to the
    // middle and breaks down into its parts there.
    static bool ringOn; static int ringAsked = -10, ringFront; static int[] ringEnt = new int[0];
    static float ringPos, ringVel, ringGs, ringGsTo, ringLen = 1f, ringAspect = 1.7f;
    static RenderTexture ringRt;
    static readonly float[] ringScale = new float[Count];
    static Quaternion frontRot = Quaternion.identity;
    const float RingFov = 26f;
    static readonly Vector3 RingDir = new Vector3(1f, 0.17f, 0.02f).normalized, RingDirGs = new Vector3(1f, 0.34f, 0.02f).normalized;
    /// <summary>Where the ring stands (in steps; the front is the whole number nearest).</summary>
    public static float RingPos => ringPos;
    /// <summary>0 the ring, 1 the modification (the others gone, the one in front in the middle).</summary>
    public static float RingGunsmith => Mathf.SmoothStep(0, 1, ringGs);
    public static bool RingSettled => Mathf.Abs(Mathf.Repeat(ringFront - ringPos + ringEnt.Length * 0.5f, Mathf.Max(1, ringEnt.Length)) - ringEnt.Length * 0.5f) < 0.02f;

    /// <summary>The ring of one kind (entries in their order), 'front' the one brought round to the front; the picture's
    /// width over its height; 'gunsmith' the modification. Call it every frame the ring is on the screen.</summary>
    public static Texture Ring(int[] entries, int front, float aspect, bool gunsmith)
    {
        Ensure();
        if (entries == null || entries.Length == 0) return null;
        bool same = entries.Length == ringEnt.Length;
        if (same) for (int j = 0; j < entries.Length; j++) if (entries[j] != ringEnt[j]) { same = false; break; }
        front = Mathf.Clamp(front, 0, entries.Length - 1);
        if (!same || !ringOn)
        {
            foreach (var k in ringEnt) if (model[k]) model[k].gameObject.SetActive(false);
            if (shown >= 0 && model[shown]) model[shown].gameObject.SetActive(false);
            ringEnt = (int[])entries.Clone(); ringPos = front; ringVel = 0f;
            // one length for the kind (its longest, a grenade's kept small), each scaled to it within limits
            float longest = 0f; bool nades = true;
            foreach (var k in ringEnt) { longest = Mathf.Max(longest, frame[k].size.z); if (Entry[k].weapon != 9) nades = false; }
            ringLen = nades ? 0.42f : Mathf.Clamp(longest, 0.9f, 1.25f);
            // (a grenade is taller than it is long: by its largest size, or the M67 filled the stage)
            foreach (var k in ringEnt) ringScale[k] = nades ? Mathf.Clamp(ringLen * 0.50f / Mathf.Max(0.03f, Mathf.Max(frame[k].size.x, Mathf.Max(frame[k].size.y, frame[k].size.z))), 0.75f, 4.5f)
                                                            : Mathf.Clamp(ringLen * 0.94f / Mathf.Max(0.05f, frame[k].size.z), 0.75f, 4.5f);
            foreach (var k in ringEnt) { model[k].gameObject.SetActive(true); turn[k].localScale = Vector3.one * ringScale[k]; }
            ringOn = true; ringFront = front; shown = -1;
        }
        ringFront = front; ringGsTo = gunsmith ? 1f : 0f; ringAsked = Time.frameCount;
        int lead = ringEnt[ringFront];
        if (lead != shown) { if (explode && shown >= 0) { explode = false; } shown = lead; Front(lead); shadow.localScale = new Vector3(0.5f, frame[lead].size.z * 1.15f, 1); }
        foreach (var k in ringEnt) { if (!model[k].gameObject.activeSelf) model[k].gameObject.SetActive(true); Finish(k); }
        // the picture in the shape it is drawn in, its ground clear
        if (!ringRt || Mathf.Abs(ringRt.width / (float)ringRt.height - aspect) > 0.02f)
        {
            if (ringRt) { if (cam.targetTexture == ringRt) cam.targetTexture = null; ringRt.Release(); Object.Destroy(ringRt); }
            ringAspect = Mathf.Clamp(aspect, 1.0f, 2.6f);
            ringRt = new RenderTexture(1680, Mathf.RoundToInt(1680 / ringAspect), 24, RenderTextureFormat.ARGB32) { name = "Weapon ring", antiAliasing = 4 };
        }
        if (cam.targetTexture != ringRt)
        {
            cam.targetTexture = ringRt; cam.fieldOfView = RingFov; cam.allowHDR = false; cam.farClipPlane = 30f;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            if (backdrop) backdrop.gameObject.SetActive(false);
        }
        keeper.lastAsked = Time.frameCount;
        if (!cam.enabled) cam.enabled = true;
        return ringRt;
    }

    /// <summary>Bring the slot 'j' of the ring to the front (the shortest way round).</summary>
    public static void RingTo(int j) { if (ringEnt.Length > 0) ringFront = ((j % ringEnt.Length) + ringEnt.Length) % ringEnt.Length; }

    static void LeaveRing()
    {
        ringOn = false;
        foreach (var k in ringEnt) if (turn[k]) { turn[k].localPosition = Vector3.zero; turn[k].localScale = Vector3.one; if (model[k]) model[k].gameObject.SetActive(false); }
        ringEnt = new int[0]; shown = -1; ringGs = 0f;
        cam.targetTexture = rt; cam.fieldOfView = Fov; cam.allowHDR = true; cam.farClipPlane = 12f;
        cam.backgroundColor = new Color(0.036f, 0.040f, 0.046f, 1f);
        if (backdrop) backdrop.gameObject.SetActive(true);
    }

    static float Ease(float x) => x * x * (3f - 2f * x);
    static void RingLayout()
    {
        float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
        int n = ringEnt.Length; if (n == 0) return;
        if (pivot) frontRot = pivot.localRotation;          // (the front one's own turn, set just before: the slow swing or the user's)
        float d = Mathf.Repeat(ringFront - ringPos + n * 0.5f, n) - n * 0.5f;
        ringPos = Mathf.SmoothDamp(ringPos, ringPos + d, ref ringVel, 0.20f, Mathf.Infinity, dt);
        if (Mathf.Abs(ringPos) > 1000f) ringPos = Mathf.Repeat(ringPos, n);
        ringGs = Mathf.MoveTowards(ringGs, ringGsTo, dt / 0.28f);
        float g = Ease(ringGs), L = ringLen, rx = 0.86f * L, rz = 0.92f * L, lift = 0.58f * L;
        float t = Time.unscaledTime;
        // (13 Dec 2026, the twelve rifles: a ring of more than seven keeps seven places round it - the front one and three
        //  each side, as the five machine guns stand - and the rest wait hidden behind, coming round as it turns)
        int places = Mathf.Min(n, 7);
        for (int j = 0; j < n; j++)
        {
            int k = ringEnt[j];
            float dj = n > 7 ? Mathf.Repeat(j - ringPos + n * 0.5f, n) - n * 0.5f : j - ringPos;
            float th = n > 1 ? dj * Mathf.PI * 2f / places : 0f;
            float back = (1f - Mathf.Cos(th)) * 0.5f;
            if (n > 7 && k != shown && Mathf.Abs(dj) > 3.45f) { turn[k].gameObject.SetActive(false); continue; }
            var p = new Vector3(-rz + rz * Mathf.Cos(th), lift * back, rx * Mathf.Sin(th));
            float s = ringScale[k] * Mathf.Lerp(1f, 0.52f, back);
            float near = Mathf.Clamp01(1f - back * 3.2f);             // how much of the front one's turn it has
            if (k != shown)
            {
                // the modification: the others shrink away behind
                s *= 1f - g; p += new Vector3(-0.8f * L * g, 0.15f * L * g, 0f);
                turn[k].gameObject.SetActive(s > 0.01f);
            }
            else turn[k].gameObject.SetActive(true);
            turn[k].localPosition = p; turn[k].localScale = Vector3.one * Mathf.Max(0.001f, s);
            var own = Quaternion.Euler(0, 28f + 12f * Mathf.Sin(t * 0.21f + j * 1.7f) + j * 9f, 0) * Quaternion.Euler(-2f, 0, 3f);
            turn[k].localRotation = Quaternion.Slerp(own, frontRot, near);
        }
        if (shadowMat) shadowMat.color = new Color(1, 1, 1, Mathf.Clamp01(1f - Mathf.Abs(ringFront - ringPos) * 2f));
    }

    static Vector3 frontC; static int frontCOf = -1; static readonly List<Renderer> frontRs = new();
    static void RingCamera(float dt)
    {
        // where the gun in front really is (its parts' box, broken down or whole), not where its model's origin is:
        // an AK's origin sits back by the grip and put it a hand left of the middle
        if (shown >= 0 && model[shown])
        {
            model[shown].GetComponentsInChildren(false, frontRs);
            var bb = new Bounds(); bool any = false;
            foreach (var r in frontRs) { if (!r.enabled) continue; if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds); }
            if (any) { var lc = root.InverseTransformPoint(bb.center); frontC = frontCOf == shown ? Vector3.Lerp(frontC, lc, 1f - Mathf.Exp(-dt * 8f)) : lc; frontCOf = shown; }
        }
        float g = Ease(ringGs), L = ringLen, rz = 0.92f * L;
        float tanH = Mathf.Tan(RingFov * 0.5f * Mathf.Deg2Rad) * ringAspect;
        // the ring: the front one in the middle, a little under half the width, the ring's back over it, smaller; the
        // modification: the broken-down gun on about 60 % of the width in the upper part, the dial of points under it
        var lookRing = new Vector3(-0.12f * L, 0.03f * L, frontC.z);
        var lookGs = new Vector3(0f, -0.12f * L, frontC.z);
        float distRing = 1.02f * L / tanH, distGs = 0.80f * L / tanH;
        float rate = 1f - Mathf.Exp(-dt * 7f);
        curZoomMul = Mathf.Lerp(curZoomMul, g > 0.5f ? userZoom : 1f, rate);
        var look = Vector3.Lerp(lookRing, lookGs, g);
        float dist = Mathf.Lerp(distRing, distGs, g) * curZoomMul;
        cam.transform.localPosition = look + Vector3.Slerp(RingDir, RingDirGs, g) * dist;
        cam.transform.LookAt(root.TransformPoint(look));
        // only as deep as the ring itself: a longer reach saw the street the stand is parked over (a pale bar across the top)
        cam.farClipPlane = Mathf.Max(3f, dist + 2.4f * L);
        if (weaponDof) { weaponDof.focusDistance.value = Vector3.Distance(cam.transform.position, pivot ? pivot.position : root.position); weaponDof.aperture.value = Mathf.Lerp(3.2f, 8f, g); }
    }

    /// <summary>The ring slot whose gun is under a point of the ring's picture (0..1 across and up), the nearest first; -1 none.</summary>
    public static int RingPick(Vector2 vp)
    {
        if (!ringOn || !cam) return -1;
        int best = -1; float bestD = float.MaxValue;
        for (int j = 0; j < ringEnt.Length; j++)
        {
            int k = ringEnt[j]; if (!turn[k].gameObject.activeInHierarchy) continue;
            var r = ViewRect(k); if (!r.Contains(vp)) continue;
            float dd = Vector3.Distance(cam.transform.position, turn[k].position);
            if (dd < bestD) { bestD = dd; best = j; }
        }
        return best;
    }
    /// <summary>The box a gun of the ring covers in its picture (0..1, y up).</summary>
    public static Rect ViewRect(int k)
    {
        if (!cam || k < 0 || !model[k]) return Rect.zero;
        float x0 = 2, y0 = 2, x1 = -1, y1 = -1;
        foreach (var r in model[k].GetComponentsInChildren<Renderer>(false))
        {
            if (!r.enabled) continue; var bb = r.bounds;
            for (int c = 0; c < 8; c++)
            {
                var w = new Vector3((c & 1) == 0 ? bb.min.x : bb.max.x, (c & 2) == 0 ? bb.min.y : bb.max.y, (c & 4) == 0 ? bb.min.z : bb.max.z);
                var v = cam.WorldToViewportPoint(w); x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
            }
        }
        return x1 > x0 ? Rect.MinMaxRect(x0, y0, x1, y1) : Rect.zero;
    }
    /// <summary>A level circle on the ground under the gun in front (radius in its lengths), as points of the ring's
    /// picture (0..1, y up), 'turn' degrees round from its start - the dial under the ring.</summary>
    public static void RingGround(Vector2[] pts, float radius, float turnDeg)
    {
        if (!cam || shown < 0) return;
        float y = -box[shown].size.y * 0.5f * ringScale[shown] - 0.03f;
        var c = root.TransformPoint(new Vector3(-0.92f * ringLen * 0.62f * (1f - Ease(ringGs)), y, 0f));
        for (int i = 0; i < pts.Length; i++)
        {
            float a = (turnDeg + i * 360f / pts.Length) * Mathf.Deg2Rad;
            var v = cam.WorldToViewportPoint(c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius * ringLen);
            pts[i] = new Vector2(v.x, v.y);
        }
    }

    /// <summary>For probes: renders entry i directly from the Armoury studio camera and writes a PNG file.</summary>
    public static void Save(int entryIndex, string path) => Save(entryIndex, path, 18f, -3f, 3f);
    /// <summary>The same with the turntable at a given turn, tilt and roll (degrees) - the MG5 probe's sides (15 Dec 2026).</summary>
    public static void Save(int entryIndex, string path, float yaw, float pitch, float roll)
    {
        Picture(entryIndex);
        if (!cam || !rt) return;
        if (pivot) pivot.localRotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, roll);
        cam.Render();
        var was = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = was;
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.Destroy(tex);
    }
}
