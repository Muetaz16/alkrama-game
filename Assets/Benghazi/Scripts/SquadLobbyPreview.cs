using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Live 3D Squad Staging Lobby (Phases 3 + 4 — Verified Bright Cinema Render) for StorySetup.
// Renders an isolated live 3D diorama high above the scene (-60, 1500, 0) showing:
//   - All 4 commando operators (Player Hero front-center + 3 chosen comrades), wearing their real heads,
//     matching uniform & sleeves, standing erect with real weapons slung across their chests.
//   - Real sculpted Libyan Air Force Mi-24 Hind (GunFactory.Mi24) patrolling overhead with spinning rotors.
//   - Real Benghazi Lighthouse cloned cleanly from the scene + Corniche seawall + Mediterranean sea.
//   - Dedicated lobby-only directional key light (enabled exclusively during cam render, zero gameplay impact).
public static class SquadLobbyPreview
{
    public const float Aspect = 1280f / 420f;
    static readonly Vector3 Home = new(-60f, 1500f, 0f);

    static Transform root, lighthouseGlow;
    static GunFactory.HeliBuilt helo;
    static Camera cam;
    static RenderTexture rt;
    static Keeper keeper;
    static Light dirLight, rimLight, fillLight;
    static Material skyMat, seaMat;
    static bool renderedOnce;

    static readonly GameObject[] slotMan = new GameObject[4];
    static readonly Transform[] slotPivot = new Transform[4];
    static readonly Transform[] slotGun = new Transform[4];
    static readonly Transform[,] slotBones = new Transform[4, 7]; // 0 Spine, 1 Chest, 2 UpperChest, 3 ShL, 4 ShR, 5 Neck, 6 Head
    static readonly string[] slotHead = new string[4];
    static readonly int[] slotWeaponKind = new int[4];
    static int lastBreathFrame = -1;
    static readonly Vector3 LobbyGunRestPos = new(0.06f, -0.02f, 0.19f);
    static readonly Quaternion LobbyGunRestRot = Quaternion.Euler(38f, -72f, 12f);
    static readonly Vector3[] SlotPos =
    {
        new(0.24f, 0f,  0.55f),   // 0: Player Lead (front-center)
        new(-0.76f, 0f, -0.05f),  // 1: Commando #2 (inner left)
        new(1.22f, 0f, -0.10f),   // 2: Commando #3 (outer right)
        new(-1.70f, 0f, -0.45f),  // 3: Commando #4 (outer left)
    };
    static readonly float[] SlotYaw = { -4f, 14f, -16f, 20f };

    static int dressedUni = -1, dressedSlv = -1, appliedTod = -1;
    static int focusSlot = -1;
    static Vector2 mouseNorm;
    static Vector3 curCamPos = new(-0.18f, 1.54f, 5.55f), curCamLook = new(-0.12f, 1.44f, -0.10f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        root = lighthouseGlow = null;
        helo = null;
        cam = null; rt = null; keeper = null;
        dirLight = rimLight = fillLight = null;
        skyMat = seaMat = null;
        renderedOnce = false;
        for (int i = 0; i < 4; i++)
        {
            slotMan[i] = null; slotPivot[i] = null; slotGun[i] = null; slotHead[i] = null; slotWeaponKind[i] = -99;
            for (int b = 0; b < 7; b++) slotBones[i, b] = null;
        }
        lastBreathFrame = -1;
        dressedUni = dressedSlv = appliedTod = -1;
        focusSlot = -1;
        mouseNorm = Vector2.zero;
        curCamPos = new Vector3(-0.18f, 1.54f, 5.55f);
        curCamLook = new Vector3(-0.12f, 1.44f, -0.10f);
    }

    public static void SetFocusSlot(int slot) => focusSlot = Mathf.Clamp(slot, -1, 3);

    static void UpdateSceneTransforms(float dt)
    {
        float t = Time.unscaledTime;

        bool doBones = (lastBreathFrame != Time.frameCount);
        if (doBones) lastBreathFrame = Time.frameCount;
        for (int i = 0; i < 4; i++)
        {
            if (!slotPivot[i]) continue;
            // Boots stay 100% planted on the Corniche concrete; living motion lives in the real ribcage, shoulders, head & weapon!
            slotPivot[i].localPosition = SlotPos[i];
            slotPivot[i].localRotation = Quaternion.Euler(0f, SlotYaw[i], 0f);
            var bs = TacticalBreath.Evaluate(t, seed: i * 1.97f + 0.35f, exertion: 0.08f, gazeScale: focusSlot == i ? 0.45f : 1.0f);
            if (doBones && slotMan[i])
            {
                TacticalBreath.ApplyToUpperBody(
                    slotMan[i].transform,
                    slotBones[i, 0], slotBones[i, 1], slotBones[i, 2],
                    slotBones[i, 3], slotBones[i, 4],
                    slotBones[i, 5], slotBones[i, 6],
                    in bs, intensity: 1.05f, shoulderWeight: 1.0f);
            }
            if (slotGun[i])
            {
                slotGun[i].localPosition = LobbyGunRestPos + new Vector3(
                    bs.weightX * 0.0020f,
                    bs.gearLagLift * 0.85f,
                    bs.chest * 0.0032f);
                slotGun[i].localRotation = LobbyGunRestRot * Quaternion.Euler(
                    bs.gearLagPitch * 0.90f,
                    bs.gearLagRoll * 0.55f,
                    bs.gearLagRoll * 0.70f);
            }
        }

        if (helo != null && helo.root)
        {
            float cycle = Mathf.Repeat(t * 0.025f + 0.34f, 1f);
            float hx = Mathf.Lerp(-14f, 14f, cycle);
            float hy = 4.3f + Mathf.Sin(t * 0.85f) * 0.20f;
            float hz = -18f + Mathf.Sin(cycle * Mathf.PI) * 2.5f;
            helo.root.localPosition = new Vector3(hx, hy, hz);
            helo.root.localRotation = Quaternion.Euler(4f, 88f, -10f + Mathf.Sin(t * 0.7f) * 2.5f);
            if (helo.rotor) helo.rotor.Rotate(Vector3.up, 920f * dt, Space.Self);
            if (helo.tailRotor) helo.tailRotor.Rotate(Vector3.right, 1500f * dt, Space.Self);
        }

        if (lighthouseGlow)
        {
            float s = 0.42f + 0.12f * Mathf.Sin(t * 2.2f);
            lighthouseGlow.localScale = new Vector3(s, s, s);
        }

        Vector3 wantPos, wantLook;
        if (focusSlot >= 0 && focusSlot < 4)
        {
            var sp = SlotPos[focusSlot];
            wantPos = new Vector3(sp.x * 0.72f, 1.56f, sp.z + 3.25f);
            wantLook = new Vector3(sp.x, 1.46f, sp.z);
        }
        else
        {
            wantPos = new Vector3(-0.18f, 1.54f, 5.55f);
            wantLook = new Vector3(-0.12f, 1.44f, -0.10f);
        }

        var drift = new Vector3(Mathf.Sin(t * 0.28f) * 0.12f - mouseNorm.x * 0.22f,
                                Mathf.Sin(t * 0.41f) * 0.025f + mouseNorm.y * 0.07f,
                                Mathf.Cos(t * 0.22f) * 0.05f);
        float rate = dt > 0f ? (1f - Mathf.Exp(-dt * 5.2f)) : 1f;
        curCamPos = Vector3.Lerp(curCamPos, wantPos + drift, rate);
        curCamLook = Vector3.Lerp(curCamLook, wantLook, rate);
        if (cam)
        {
            cam.transform.localPosition = curCamPos;
            cam.transform.LookAt(root.TransformPoint(curCamLook));
        }
    }

    class Keeper : MonoBehaviour
    {
        public int lastAsked;
        void LateUpdate()
        {
            if (cam && cam.enabled && Time.frameCount > lastAsked + 2) { cam.enabled = false; return; }
            if (!cam || !cam.enabled) return;
            UpdateSceneTransforms(Mathf.Min(0.05f, Time.unscaledDeltaTime));
        }
    }

    static bool sunHooked; static Light sunHeld;
    static void BeginCam(ScriptableRenderContext ctx, Camera c)
    {
        if (c != cam) return;
        var sun = RenderSettings.sun;
        if (!sun) foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l && l != dirLight && l.type == LightType.Directional && l.isActiveAndEnabled) { sun = l; break; }
        if (sun && sun.enabled) { sun.enabled = false; sunHeld = sun; }
        if (dirLight) dirLight.enabled = true;
    }
    static void EndCam(ScriptableRenderContext ctx, Camera c)
    {
        if (c != cam) return;
        if (dirLight) dirLight.enabled = false;
        if (sunHeld) { sunHeld.enabled = true; sunHeld = null; }
    }

    static void BuildStage()
    {
        root = new GameObject("Squad Lobby Diorama").transform;
        root.position = Home;
        keeper = root.gameObject.AddComponent<Keeper>();

        var cg = new GameObject("Lobby Camera");
        cg.transform.SetParent(root, false);
        cam = cg.AddComponent<Camera>();
        cam.fieldOfView = 26f;
        cam.nearClipPlane = 0.15f;
        cam.farClipPlane = 110f;
        cam.cullingMask = ~0;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.11f, 0.14f, 0.19f, 1f);
        cam.allowHDR = false; // Crisp predictable LDR brightness without dark unexposed HDR clipping
        cam.depth = -54;
        cam.enabled = false;
        cam.GetUniversalAdditionalCameraData().SetRenderer(1);
        rt = new RenderTexture(1920, 630, 24, RenderTextureFormat.ARGB32) { name = "Squad Lobby RT", antiAliasing = 4 };
        cam.targetTexture = rt;
        if (!sunHooked) { sunHooked = true; RenderPipelineManager.beginCameraRendering += BeginCam; RenderPipelineManager.endCameraRendering += EndCam; }

        // Dedicated lobby-only directional sun (toggled strictly inside BeginCam/EndCam — zero stage impact!)
        var dg = new GameObject("Lobby Sun"); dg.transform.SetParent(root, false);
        dg.transform.localRotation = Quaternion.Euler(26f, 152f, 0f);
        dirLight = dg.AddComponent<Light>();
        dirLight.type = LightType.Directional; dirLight.color = new Color(1f, 0.92f, 0.80f); dirLight.intensity = 2.0f;
        dirLight.shadows = LightShadows.None; dirLight.enabled = false;

        // Warm Mediterranean rim + cool sea-sky front fill close to the 4 operators
        rimLight = MakeLight("Lobby Rim", new Vector3(-2.6f, 2.5f, -2.2f), new Color(1f, 0.78f, 0.48f), 14f, 16f);
        fillLight = MakeLight("Lobby Fill", new Vector3(1.8f, 1.9f, 3.2f), new Color(0.75f, 0.86f, 1f), 7.5f, 14f);

        // Corniche staging ground, seawall & concrete blast barriers
        Prim(PrimitiveType.Cube, "Corniche Ground", new Vector3(0f, -0.25f, -1.5f), Vector3.zero, new Vector3(20f, 0.5f, 12f),
            Rp.Lit("LobbyGround", new Color(0.32f, 0.29f, 0.25f), 0.02f, 0.18f));
        Prim(PrimitiveType.Cube, "Seawall", new Vector3(0f, 0.26f, -4.4f), Vector3.zero, new Vector3(20f, 0.58f, 0.45f),
            Rp.Lit("LobbyWall", new Color(0.46f, 0.42f, 0.36f), 0.02f, 0.16f));

        var barMat = Rp.Lit("LobbyBarrier", new Color(0.50f, 0.46f, 0.40f), 0.02f, 0.15f);
        var bagMat = Rp.Lit("LobbySandbag", new Color(0.56f, 0.49f, 0.37f), 0.0f, 0.10f);
        Prim(PrimitiveType.Cube, "BarrierL", new Vector3(-3.15f, 0.42f, -1.2f), new Vector3(0f, 18f, 0f), new Vector3(1.55f, 0.85f, 0.42f), barMat);
        Prim(PrimitiveType.Cube, "BarrierR", new Vector3(3.05f, 0.42f, -1.5f), new Vector3(0f, -22f, 0f), new Vector3(1.65f, 0.85f, 0.42f), barMat);
        for (int b = 0; b < 3; b++)
            Prim(PrimitiveType.Capsule, "Bag" + b, new Vector3(-2.35f + b * 0.22f, 0.14f + (b == 1 ? 0.16f : 0f), -2.2f), new Vector3(0f, 12f * b, 90f), new Vector3(0.24f, 0.34f, 0.24f), bagMat);

        // Mediterranean Sea plane
        seaMat = Rp.Lit("LobbySea", new Color(0.08f, 0.22f, 0.34f), 0.15f, 0.72f);
        Prim(PrimitiveType.Quad, "Sea", new Vector3(0f, -0.30f, -26f), new Vector3(90f, 0f, 0f), new Vector3(95f, 48f, 1f), seaMat);

        // Atmospheric horizon sky card — ROTATED 180 deg on Y so its front normal faces +Z toward the camera!
        skyMat = new Material(Rp.Fx) { name = "LobbySky", mainTexture = BuildSkyGradient() };
        var sky = Prim(PrimitiveType.Quad, "SkyBackdrop", new Vector3(0f, 8.5f, -44f), new Vector3(0f, 180f, 0f), new Vector3(110f, 34f, 1f), skyMat);
        sky.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

        BuildRealOrFallbackLighthouse();

        // Real sculpted Libyan Air Force Mi-24 Hind
        try
        {
            helo = GunFactory.Mi24(root);
            if (helo != null && helo.root)
            {
                helo.root.localScale = Vector3.one * 0.28f;
                foreach (var c in helo.root.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
                foreach (var r in helo.root.GetComponentsInChildren<Renderer>(true)) { r.gameObject.layer = 0; r.shadowCastingMode = ShadowCastingMode.Off; }
            }
        }
        catch { helo = null; }

        // Real Volumetric Battle Smoke plumes
        SpawnLobbySmoke(new Vector3(-6.5f, 0.4f, -14f), 2.5f);
        SpawnLobbySmoke(new Vector3(8.5f, 0.6f, -17f), 3.0f);

        for (int i = 0; i < 4; i++)
        {
            slotPivot[i] = new GameObject($"Squad Slot {i}").transform;
            slotPivot[i].SetParent(root, false);
            slotPivot[i].localPosition = SlotPos[i];
            slotPivot[i].localRotation = Quaternion.Euler(0f, SlotYaw[i], 0f);
        }
        UpdateSceneTransforms(0f);
    }

    static void BuildRealOrFallbackLighthouse()
    {
        var lhHolder = new GameObject("Benghazi Lighthouse").transform;
        lhHolder.SetParent(root, false);
        lhHolder.localPosition = new Vector3(5.6f, -0.25f, -21f);

        GameObject srcLh = null;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (t && t.name.ToLowerInvariant().Contains("lighthouse") && t.GetComponentInChildren<MeshRenderer>())
            { srcLh = t.gameObject; break; }
        }

        if (srcLh)
        {
            var hold = new GameObject("LH Hold"); hold.SetActive(false);
            var clone = Object.Instantiate(srcLh, hold.transform, false);
            foreach (var b in clone.GetComponentsInChildren<MonoBehaviour>(true)) if (b) Object.DestroyImmediate(b);
            foreach (var c in clone.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var r in clone.GetComponentsInChildren<Renderer>(true)) { r.gameObject.layer = 0; r.shadowCastingMode = ShadowCastingMode.Off; }
            clone.transform.SetParent(lhHolder, false);
            clone.transform.localPosition = Vector3.zero;
            clone.transform.localRotation = Quaternion.Euler(0f, -25f, 0f);
            var bounds = new Bounds(clone.transform.position, Vector3.zero);
            bool any = false;
            foreach (var r in clone.GetComponentsInChildren<Renderer>(true)) { if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds); }
            if (any && bounds.size.y > 0.5f)
            {
                float s = 8.2f / bounds.size.y;
                clone.transform.localScale *= s;
                clone.transform.localPosition = new Vector3(0f, (lhHolder.position.y - bounds.min.y) * s, 0f);
            }
            Object.Destroy(hold);
        }
        else
        {
            var lhMat = Rp.Lit("LighthouseStone", new Color(0.84f, 0.80f, 0.72f), 0.02f, 0.22f);
            var lhDark = Rp.Lit("LighthouseCap", new Color(0.22f, 0.24f, 0.26f), 0.25f, 0.35f);
            Prim(PrimitiveType.Cube, "LH Base", new Vector3(0f, 0.9f, 0f), Vector3.zero, new Vector3(2.8f, 1.8f, 2.2f), lhMat, lhHolder);
            Prim(PrimitiveType.Cylinder, "LH Tower", new Vector3(0f, 4.1f, 0f), Vector3.zero, new Vector3(1.15f, 3.0f, 1.15f), lhMat, lhHolder);
            Prim(PrimitiveType.Cylinder, "LH Gallery", new Vector3(0f, 7.1f, 0f), Vector3.zero, new Vector3(1.45f, 0.18f, 1.45f), lhDark, lhHolder);
            Prim(PrimitiveType.Sphere, "LH Dome", new Vector3(0f, 7.95f, 0f), Vector3.zero, new Vector3(0.95f, 0.75f, 0.95f), lhDark, lhHolder);
        }

        var glowMat = Rp.Lit("LighthouseLantern", new Color(1f, 0.90f, 0.60f), 0f, 0.9f);
        if (glowMat.HasProperty("_EmissionColor")) { glowMat.EnableKeyword("_EMISSION"); glowMat.SetColor("_EmissionColor", new Color(2.4f, 1.8f, 0.9f)); }
        lighthouseGlow = Prim(PrimitiveType.Sphere, "LH Lantern", new Vector3(0f, 6.8f, 0f), Vector3.zero, new Vector3(0.42f, 0.42f, 0.42f), glowMat, lhHolder).transform;
    }

    static void SpawnLobbySmoke(Vector3 localPos, float scale)
    {
        if (!VolumetricFx.Ready) return;
        var g = new GameObject("Lobby Volumetric Smoke");
        g.transform.SetParent(root, false);
        g.transform.localPosition = localPos;
        var ps = g.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.useUnscaledTime = true;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(6.5f, 9.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(scale * 0.75f, scale * 1.30f);
        main.startColor = new Color(0.24f, 0.22f, 0.20f, 0.58f);
        main.maxParticles = 18;
        var em = ps.emission; em.rateOverTime = 2.0f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 14f; sh.radius = 0.6f; sh.rotation = new Vector3(-90f, 0f, 0f);
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.x = 0.35f; vel.y = 0.55f;
        var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.55f, 1f, 1.85f));
        var col = ps.colorOverLifetime; col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(0.26f, 0.24f, 0.22f), 0f), new GradientColorKey(new Color(0.14f, 0.14f, 0.15f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.65f, 0.2f), new GradientAlphaKey(0.45f, 0.75f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;

        var mat = VolumetricFx.Smoke(new Color(0.22f, 0.20f, 0.18f, 0.85f), ember: 0.35f, density: 0.85f, softFade: 1.2f);
        VolumetricFx.Setup(ps, mat, VolumetricFx.EmberFade(0.45f, 0.32f), maxScreen: 0.9f);
        ps.Play();
    }

    static Texture2D BuildSkyGradient()
    {
        var t = new Texture2D(2, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 64; y++)
        {
            float v = y / 63f;
            Color c = v < 0.36f
                ? Color.Lerp(new Color(0.95f, 0.68f, 0.42f, 1f), new Color(0.38f, 0.48f, 0.62f, 1f), v / 0.36f)
                : Color.Lerp(new Color(0.38f, 0.48f, 0.62f, 1f), new Color(0.10f, 0.16f, 0.26f, 1f), (v - 0.36f) / 0.64f);
            t.SetPixel(0, y, c); t.SetPixel(1, y, c);
        }
        t.Apply();
        return t;
    }

    static Light MakeLight(string name, Vector3 pos, Color col, float intensity, float range)
    {
        var g = new GameObject(name); g.transform.SetParent(root, false); g.transform.localPosition = pos;
        var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = col; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
        return l;
    }

    static GameObject Prim(PrimitiveType type, string name, Vector3 pos, Vector3 euler, Vector3 scale, Material mat, Transform parent = null)
    {
        var g = GameObject.CreatePrimitive(type); g.name = name; g.layer = 0;
        Object.Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent ? parent : root, false);
        g.transform.localPosition = pos; g.transform.localEulerAngles = euler; g.transform.localScale = scale;
        var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
        return g;
    }

    static void ApplyTimeOfDay(int tod)
    {
        if (tod == appliedTod || !dirLight) return;
        appliedTod = tod;
        Color keyC, rimC, fillC, skyTint, seaC, bgC;
        float kPow, rPow;
        switch (tod)
        {
            case 1:
                keyC = new(1f, 0.96f, 0.88f); rimC = new(0.85f, 0.92f, 1f); fillC = new(0.75f, 0.85f, 1f);
                skyTint = new(1.05f, 1.06f, 1.10f, 1f); seaC = new(0.09f, 0.26f, 0.40f); bgC = new(0.16f, 0.24f, 0.34f, 1f);
                kPow = 2.2f; rPow = 12f; break;
            case 2:
                keyC = new(1f, 0.98f, 0.94f); rimC = new(0.90f, 0.94f, 1f); fillC = new(0.80f, 0.88f, 1f);
                skyTint = new(1.12f, 1.14f, 1.16f, 1f); seaC = new(0.08f, 0.30f, 0.48f); bgC = new(0.20f, 0.30f, 0.42f, 1f);
                kPow = 2.5f; rPow = 11f; break;
            case 3:
                keyC = new(1f, 0.76f, 0.46f); rimC = new(1f, 0.62f, 0.32f); fillC = new(0.62f, 0.68f, 0.90f);
                skyTint = new(1.18f, 0.80f, 0.56f, 1f); seaC = new(0.14f, 0.18f, 0.26f); bgC = new(0.18f, 0.12f, 0.10f, 1f);
                kPow = 2.1f; rPow = 16f; break;
            case 4:
                keyC = new(0.68f, 0.80f, 1f); rimC = new(0.92f, 0.72f, 0.46f); fillC = new(0.40f, 0.54f, 0.76f);
                skyTint = new(0.36f, 0.46f, 0.64f, 1f); seaC = new(0.04f, 0.09f, 0.16f); bgC = new(0.05f, 0.08f, 0.13f, 1f);
                kPow = 1.55f; rPow = 12f; break;
            case 5:
                keyC = new(0.86f, 0.80f, 0.88f); rimC = new(1f, 0.66f, 0.46f); fillC = new(0.50f, 0.60f, 0.82f);
                skyTint = new(0.62f, 0.66f, 0.84f, 1f); seaC = new(0.06f, 0.13f, 0.22f); bgC = new(0.08f, 0.11f, 0.17f, 1f);
                kPow = 1.7f; rPow = 13f; break;
            default:
                keyC = new(1f, 0.91f, 0.76f); rimC = new(1f, 0.78f, 0.48f); fillC = new(0.72f, 0.82f, 0.98f);
                skyTint = new(1.05f, 0.90f, 0.76f, 1f); seaC = new(0.08f, 0.22f, 0.35f); bgC = new(0.12f, 0.16f, 0.22f, 1f);
                kPow = 2.0f; rPow = 14f; break;
        }
        dirLight.color = keyC; dirLight.intensity = kPow;
        rimLight.color = rimC; rimLight.intensity = rPow;
        fillLight.color = fillC;
        if (skyMat) skyMat.color = skyTint;
        if (seaMat && seaMat.HasProperty("_BaseColor")) seaMat.SetColor("_BaseColor", seaC);
        if (cam) cam.backgroundColor = bgC;
    }

    static bool EnsureOperators()
    {
        if (!root) BuildStage();
        if (slotMan[0]) return true;

        var pc = Object.FindFirstObjectByType<PlayerController>();
        var an = pc ? pc.GetComponentInChildren<Animator>() : null;
        if (!an) return false;

        for (int i = 0; i < 4; i++)
        {
            var hold = new GameObject($"Lobby Hold {i}"); hold.SetActive(false);
            var copy = Object.Instantiate(an.gameObject, hold.transform, false);
            copy.name = $"Lobby Operator {i}";
            for (int pass = 0; pass < 3; pass++)
                foreach (var b in copy.GetComponentsInChildren<MonoBehaviour>(true)) if (b) Object.DestroyImmediate(b);
            foreach (var b in copy.GetComponentsInChildren<Behaviour>(true)) if (b && !(b is Animator)) b.enabled = false;
            foreach (var rb in copy.GetComponentsInChildren<Rigidbody>(true)) { rb.isKinematic = true; rb.detectCollisions = false; }
            foreach (var c in copy.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var ps in copy.GetComponentsInChildren<ParticleSystem>(true)) ps.gameObject.SetActive(false);
            // STRICT SELECTED-WEAPON RULE: strip all cloned player guns/slings so ONLY each operator's chosen weapon appears!
            foreach (var t in copy.GetComponentsInChildren<Transform>(true))
            {
                if (!t) continue;
                string n = t.name;
                if (n == "Rifle" || n == "Sniper" || n == "PKM" || n == "Launcher" || n == "RPG" || n == "Knife" || n.StartsWith("Sling ") || n.StartsWith("RPG pack"))
                    t.gameObject.SetActive(false);
            }
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) { r.enabled = false; continue; }
                r.gameObject.layer = 0;
                r.enabled = true;
                r.forceRenderingOff = false;
                r.shadowCastingMode = ShadowCastingMode.On;
                if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;
            }
            copy.transform.SetParent(slotPivot[i], false);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            Object.Destroy(hold);

            var ca = copy.GetComponent<Animator>();
            if (ca)
            {
                ca.applyRootMotion = false;
                ca.updateMode = AnimatorUpdateMode.UnscaledTime;
                ca.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                ca.SetBool("Grounded", true);
                ca.Play("Locomotion", 0, (i * 0.23f) % 1f);
                ca.Update(0.01f); // Force immediate skeletal evaluation so frame 1 is posed cleanly
                slotBones[i, 0] = ca.GetBoneTransform(HumanBodyBones.Spine);
                slotBones[i, 1] = ca.GetBoneTransform(HumanBodyBones.Chest);
                slotBones[i, 2] = ca.GetBoneTransform(HumanBodyBones.UpperChest);
                slotBones[i, 3] = ca.GetBoneTransform(HumanBodyBones.LeftShoulder);
                slotBones[i, 4] = ca.GetBoneTransform(HumanBodyBones.RightShoulder);
                slotBones[i, 5] = ca.GetBoneTransform(HumanBodyBones.Neck);
                slotBones[i, 6] = ca.GetBoneTransform(HumanBodyBones.Head);
            }
            slotMan[i] = copy;
            slotHead[i] = null;
            slotWeaponKind[i] = -99;
        }
        dressedUni = dressedSlv = -1;
        return true;
    }

    static void EquipChestWeapon(int slot, int wKind)
    {
        if (slotWeaponKind[slot] == wKind && slotGun[slot]) return;
        slotWeaponKind[slot] = wKind;
        if (slotGun[slot]) { Object.Destroy(slotGun[slot].gameObject); slotGun[slot] = null; }
        var an = slotMan[slot] ? slotMan[slot].GetComponent<Animator>() : null;
        var chest = an ? (an.GetBoneTransform(HumanBodyBones.UpperChest) ?? an.GetBoneTransform(HumanBodyBones.Chest)) : null;
        if (!chest) return;

        var mount = new GameObject($"LobbyWeapon_{slot}").transform;
        mount.SetParent(chest, false);
        mount.localPosition = new Vector3(0.06f, -0.02f, 0.19f);
        mount.localRotation = Quaternion.Euler(38f, -72f, 12f);

        int baseW = wKind / 100;
        Transform gun = baseW == 3 ? GunFactory.MG(mount, HeroRoster.MachineGun)
                      : baseW == 1 ? GunFactory.Svd(mount, false)
                      : GunFactory.AK(mount, true, slot == 0 ? HeroRoster.Rifle : 0);
        if (gun)
        {
            if (baseW == 3)
            {
                GunFactory.PkmSetOptic(gun, HeroRoster.PkmOptic); GunFactory.MgSetCan(gun, GunFactory.MgQuiet);
                GunFactory.SetSkin(gun, GunFactory.MgSkin, HeroRoster.MgCamoFull);
            }
            else if (baseW == 0 && slot == 0)
            {
                GunFactory.RifleSetOptic(gun, GunFactory.RifleOpt);
                GunFactory.RifleSetKit(gun, GunFactory.RifleQuiet, GunFactory.RifleSideOn);
                GunFactory.SetSkin(gun, GunFactory.RifleSkin, HeroRoster.RifleCamoFull);
            }
            foreach (var c in gun.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            foreach (var r in gun.GetComponentsInChildren<Renderer>(true)) { r.gameObject.layer = 0; r.shadowCastingMode = ShadowCastingMode.On; }
        }
        slotGun[slot] = mount;
    }

    static void SyncSquadAppearance()
    {
        int uni = HeroRoster.Uniform;
        int slv = HeroRoster.Sleeves == 1 && SoldierUniform.CanRoll(uni) ? 1 : 0;
        bool redressed = (uni != dressedUni || slv != dressedSlv);
        if (redressed) { dressedUni = uni; dressedSlv = slv; }

        var chosen = HeroRoster.GetSelectedProfiles();
        for (int i = 0; i < 4; i++)
        {
            if (!slotMan[i]) continue;
            string wantHead = i == 0
                ? CharacterRoster.Current.head
                : (i - 1 < chosen.Count ? chosen[i - 1].headKey : "");
            wantHead = CharacterHeads.HeadFor(wantHead);

            if (redressed)
                SoldierUniform.Dress(slotMan[i], uni, slv == 1);

            if (wantHead != slotHead[i] || redressed)
            {
                slotHead[i] = wantHead;
                {
                    var hr = CharacterHeads.Wear(slotMan[i], wantHead);
                    if (hr) { hr.gameObject.layer = 0; hr.enabled = true; hr.forceRenderingOff = false; hr.shadowCastingMode = ShadowCastingMode.On; }
                }
            }

            int baseW = i == 0 ? HeroRoster.StartWeapon
                      : (i - 1 < chosen.Count && chosen[i - 1].role == HeroRoster.Role.Sniper ? 1 : 0);
            int key = baseW * 100 + (i == 0 ? HeroRoster.MachineGun * 10 + HeroRoster.PkmOptic + HeroRoster.Rifle * 17 + HeroRoster.RifleOptic * 5 + GunFactory.MgSkin * 3 : 0);
            EquipChestWeapon(i, key);
        }
    }

    public static Texture Picture(Vector2 mouseNormalized)
    {
        if (!EnsureOperators()) return null;
        mouseNorm = Vector2.Lerp(mouseNorm, mouseNormalized, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 4f));
        SyncSquadAppearance();
        ApplyTimeOfDay(HeroRoster.StartTimeOfDay);
        keeper.lastAsked = Time.frameCount;
        if (cam)
        {
            if (!cam.enabled) cam.enabled = true;
            if (!renderedOnce)
            {
                renderedOnce = true;
                UpdateSceneTransforms(0f);
                cam.Render(); // Ensure frame 1 (and screenshots!) are immediately populated
            }
        }
        return rt;
    }
}
