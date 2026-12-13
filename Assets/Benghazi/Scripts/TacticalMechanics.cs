using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// Modern Call of Duty tactical player mechanics:
//   - Weapon Mounting (B or Middle Mouse near low cover/wall corner): steadies aim and cuts recoil/sway
//   - Tactical Vault / Mantle (Space facing waist-high barrier/balustrade): vaults smoothly over cover
//   - Door Kick Breach (F near a closed BuildingDoor): kicks the door wide open with breach impulse
//   - Tactical Smoke Grenade (4 key): creates dense HDRP smoke cover across Benghazi streets
//   - Tactical Flashbang (5 key): detonates with bright flash & stuns enemies inside rooms/streets
[DefaultExecutionOrder(-50)]            // before PlayerController: a Space that starts a vault is not also a jump
public class TacticalMechanics : MonoBehaviour
{
    /// <summary>Seconds from the hands going on to the wall to the feet landing (the vault clip is fitted to it).</summary>
    public const float VaultTime = 0.6f;
    public bool IsMounted { get; private set; }
    /// <summary>There is cover in front to rest the gun on (B rests it).</summary>
    public bool CanMount { get; private set; }
    public static int Mounts;
    float coverTop = -1f; bool mountCrouched;
    public int SmokeCount { get; private set; } = 2;
    public int FlashCount { get; private set; } = 2;
    public int FragCount { get; private set; } = 4;          // fragmentation grenades (key 8)

    PlayerController pc; CharacterController cc; WeaponController wc; Camera cam;
    Vector3 mountAnchor;
    bool vaulting;
    float vaultT; Vector3 vaultStart, vaultEnd;
    float lastThrow = -5f;
    static Material smokeMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() => EnsureBooted();
    public static void EnsureBooted()
    {
        var pc = FindFirstObjectByType<PlayerController>();
        if (pc && !pc.GetComponent<TacticalMechanics>()) pc.gameObject.AddComponent<TacticalMechanics>();
    }

    void Start()
    {
        pc = GetComponent<PlayerController>();
        cc = GetComponent<CharacterController>();
        wc = GetComponent<WeaponController>();
        cam = Camera.main;
        ApplyLoadoutGear();
    }

    /// <summary>At an ammunition crate: smoke, flash and fragmentation grenades made up to what he set out with.</summary>
    public void Resupply() { ApplyLoadoutGear(); }

    // One kind of grenade, four of them (HeroRoster.Grenade): fragmentation, stun or smoke. Only the test harness has all three.
    public void ApplyLoadoutGear()
    {
        if (HeroRoster.Unrestricted) { SmokeCount = 2; FlashCount = 2; FragCount = 4; return; }
        int n = HeroRoster.GrenadeCount;
        FragCount = HeroRoster.Grenade == 0 ? n : 0; FlashCount = HeroRoster.Grenade == 1 ? n : 0; SmokeCount = HeroRoster.Grenade == 2 ? n : 0;
    }

    void Update()
    {
        if (vaulting && pc && (pc.frozen || pc.externalInput)) { vaulting = false; pc.EndVault(Vector3.zero); }    // killed half way over
        if (GameStart.MenuOpen || !pc || pc.frozen || pc.externalInput) return;
        if (!cam) cam = Camera.main;
        var k = Keyboard.current; var m = Mouse.current;

        // 1. Vaulting arc in progress
        if (vaulting)
        {
            // the clip lifts the body over (its hips rise 0.6 m), so the capsule only needs a little arc to clear the top
            vaultT += Time.deltaTime / VaultTime;
            float e = Mathf.SmoothStep(0, 1, Mathf.Clamp01(vaultT));
            Vector3 p = Vector3.Lerp(vaultStart, vaultEnd, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 0.12f;
            if (cc && cc.enabled) cc.Move(p - transform.position);
            else transform.position = p;
            if (vaultT >= 1f) { vaulting = false; var carry = vaultEnd - vaultStart; carry.y = 0; pc.EndVault(carry.normalized * 3.2f); }
            return;
        }

        // 2. Context prompt & checks
        string prompt = "";
        bool canMount = !IsMounted && CheckMountSurface(); CanMount = canMount;
        BuildingDoor nearDoor = BuildingDoor.Nearest(transform.position, 2.2f);
        if (nearDoor && !nearDoor.IsOpen)
            prompt = BuildingDoor.HoldProgress > 0.01f
                ? Loc.T("جاري فتح الباب لاقتحام المبنى...", "OPENING DOOR TO BREACH BUILDING...")
                : Loc.T("[اضغط مطولاً E لمدة 3 ثوانٍ] فتح الباب واقتحام المبنى  ·  [F] ركل سريع", "[HOLD E (3s)] OPEN & BREACH BUILDING  ·  [F] KICK BREACH");
        else if (IsMounted) prompt = Loc.T("السلاح مثبّت على الساتر [B للإلغاء]", "Weapon Mounted [B to Release]");
        else if (canMount) prompt = Loc.T("[B] تثبيت السلاح على الساتر", "[B] Mount Weapon on Cover");
        if (TacticalHud.Instance) TacticalHud.Instance.ContextPrompt = prompt;

        // 3. Weapon Mount toggle
        bool mountPressed = (k != null && k.bKey.wasPressedThisFrame) || (m != null && m.middleButton.wasPressedThisFrame);
        if (mountPressed)
        {
            if (IsMounted) Release();
            else if (canMount) Rest();
        }
        // stepping off, sprinting, lying down or jumping lifts the gun off the cover
        if (IsMounted && (Vector3.Distance(transform.position, mountAnchor) > 0.3f || pc.moveInput.sqrMagnitude > 0.25f || pc.Sprinting || pc.prone || pc.jumpPressed || pc.Swimming))
            Release();

        // 4. Tactical Vault over low cover (Space while pressing forward into waist-high barrier)
        if (k != null && k.spaceKey.wasPressedThisFrame && pc.moveInput.y > 0.35f && !pc.prone && TryFindVault(out Vector3 land))
        {
            IsMounted = false; vaulting = true; vaultT = 0f; vaultStart = transform.position; vaultEnd = land; pc.BeginVault();
            CombatFx.Shake(0.14f, 0.16f);
            return;
        }

        // 5. Door Kick Breach (F while facing closed door)
        if (k != null && k.fKey.wasPressedThisFrame && nearDoor && !nearDoor.IsOpen)
        {
            nearDoor.KickOpen(transform.position);
            CombatFx.Shake(0.28f, 0.22f);
            TacticalHud.PostRadio(Loc.T("أنت", "YOU"), Loc.T("اقتحام! الباب مفتوح، خشّوا!", "Breach! Door open, move in!"), 1f);
        }

        // 6. Quick throw without taking the grenade in hand: 6, 7, 8 (keys 1-4 are rifle, machine gun, RPG-7, grenade in hand)
        if (k != null && Time.time - lastThrow > 1.2f)
        {
            // he has one kind on him: 6, 7 and 8 all throw it (the test harness has all three, one on each key)
            bool k6 = k.digit6Key.wasPressedThisFrame, k7 = k.digit7Key.wasPressedThisFrame, k8 = k.digit8Key.wasPressedThisFrame;
            if (!HeroRoster.Unrestricted && (k6 || k7 || k8)) { k6 = HeroRoster.Grenade == 2; k7 = HeroRoster.Grenade == 1; k8 = HeroRoster.Grenade == 0; }
            // the gun let go on its sling, the pin, the throw from the hand, the gun back (GrenadeThrow, about 0.8 s in all)
            var wq = GetComponent<WeaponController>();
            int qk = k6 && SmokeCount > 0 ? 2 : k7 && FlashCount > 0 ? 1 : k8 && FragCount > 0 ? 0 : -1;
            if (qk >= 0 && wq && wq.QuickNade(qk)) lastThrow = Time.time;
            else if (qk >= 0 && !wq) { if (qk == 0) ThrowFrag(); else { if (qk == 1) FlashCount--; else SmokeCount--; lastThrow = Time.time; ThrowGrenade(isFlash: qk == 1); } }
        }
    }

    // the gun rested: on top of a wall, a wreck, sandbags - the eyes come to just over its edge (kneeling behind it if
    // it is low), the sights barely drift and the recoil is held; on a corner, at the height he stands at
    void Rest()
    {
        IsMounted = true; Mounts++; mountAnchor = transform.position; CombatFx.Shake(0.06f, 0.1f);
        mountCrouched = false;
        if (coverTop > 0f)
        {
            float eye = Mathf.Clamp(coverTop - transform.position.y + 0.12f, 0.8f, 1.62f);
            if (eye < 1.3f && !pc.crouch) { pc.crouch = true; mountCrouched = true; }
            ThirdPersonCamera.EyeOverride = eye;
        }
        else ThirdPersonCamera.EyeOverride = -1f;
    }
    void Release()
    {
        IsMounted = false; ThirdPersonCamera.EyeOverride = -1f;
        if (mountCrouched && pc) pc.crouch = false; mountCrouched = false;
    }
    void OnDisable() { if (IsMounted) Release(); }

    bool CheckMountSurface()
    {
        coverTop = -1f;
        if (!cam || pc.prone || pc.Swimming || vaulting) return false;
        Vector3 fwd = new Vector3(cam.transform.forward.x, 0, cam.transform.forward.z).normalized;
        if (fwd.sqrMagnitude < 0.01f) return false;
        var mask = Physics.DefaultRaycastLayers; var q = QueryTriggerInteraction.Ignore;
        // cover ahead whose top is between knee and chest height, with a clear line over it: its top found from above
        // (where the gun will lie), and the space over it free for the barrel
        if (Physics.Raycast(transform.position + Vector3.up * 0.5f, fwd, out var face, 1.1f, mask, q) && !face.collider.transform.IsChildOf(transform))
        {
            var over = transform.position + fwd * (face.distance + 0.12f) + Vector3.up * 1.75f;
            if (Physics.Raycast(over, Vector3.down, out var top, 1.5f, mask, q) && !top.collider.transform.IsChildOf(transform))
            {
                float h = top.point.y - transform.position.y;
                if (h > 0.55f && h < 1.45f && top.normal.y > 0.5f
                    && !Physics.Raycast(new Vector3(transform.position.x, top.point.y + 0.14f, transform.position.z), fwd, 1.6f, mask, q))
                { coverTop = top.point.y; return true; }
            }
        }
        Vector3 side = Vector3.Cross(Vector3.up, fwd);
        bool leftCorner = Physics.Raycast(transform.position + Vector3.up * 1.35f - side * 0.25f, fwd, 0.95f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                       && !Physics.Raycast(transform.position + Vector3.up * 1.35f + side * 0.35f, fwd, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        bool rightCorner = Physics.Raycast(transform.position + Vector3.up * 1.35f + side * 0.25f, fwd, 0.95f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        && !Physics.Raycast(transform.position + Vector3.up * 1.35f - side * 0.35f, fwd, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        return leftCorner || rightCorner;
    }

    bool TryFindVault(out Vector3 landing)
    {
        landing = default;
        if (!cam || pc.Swimming) return false;
        Vector3 fwd = new Vector3(cam.transform.forward.x, 0, cam.transform.forward.z).normalized;
        if (fwd.sqrMagnitude < 0.01f) return false;
        // Obstacle between 0.45m and 1.25m high within 1.1m ahead, clear above 1.45m, solid ground 1.55m ahead
        if (!Physics.Raycast(transform.position + Vector3.up * 0.65f, fwd, out var lowHit, 1.15f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
        if (Physics.Raycast(transform.position + Vector3.up * 1.45f, fwd, 1.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
        Vector3 over = transform.position + fwd * 1.65f + Vector3.up * 1.6f;
        if (!Physics.Raycast(over, Vector3.down, out var groundHit, 2.8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
        if (Mathf.Abs(groundHit.point.y - transform.position.y) > 0.9f) return false;
        landing = groundHit.point + Vector3.up * 0.05f;
        return true;
    }

    /// <summary>How many of the kind he carries are left (HeroRoster.Grenade; the test harness: fragmentation).</summary>
    public int CarriedLeft => HeroRoster.Unrestricted || HeroRoster.Grenade == 0 ? FragCount : HeroRoster.Grenade == 1 ? FlashCount : SmokeCount;
    /// <summary>Throw one of the kind he carries (the grenade in the hand, key 4). False if none left or too soon.</summary>
    public bool ThrowCarried()
    {
        if (!cam || Time.time - lastThrow < 1.2f) return false;
        int kind = HeroRoster.Unrestricted ? 0 : HeroRoster.Grenade;
        if (kind == 0) return ThrowFrag();
        if (kind == 1) { if (FlashCount <= 0) return false; FlashCount--; lastThrow = Time.time; ThrowGrenade(isFlash: true); return true; }
        if (SmokeCount <= 0) return false; SmokeCount--; lastThrow = Time.time; ThrowGrenade(isFlash: false); return true;
    }

    // a fragmentation grenade: what kills the gunner of a technical when no rocket is left
    public bool ThrowFrag()
    {
        if (!cam || FragCount <= 0 || Time.time - lastThrow < 1.2f) return false;
        FragCount--; lastThrow = Time.time; ArmOver();
        FragGrenade.Throw(cam, transform, cc);
        TacticalHud.PostRadio(Loc.T("أنت", "YOU"), Loc.T("رمانة يدوية! احتموا!", "Frag out! Take cover!"), 1f);
        return true;
    }

    /// <summary>How many of the kind are left (0 frag, 1 stun, 2 smoke).</summary>
    public int Count(int kind) => kind == 0 ? FragCount : kind == 1 ? FlashCount : SmokeCount;
    /// <summary>The grenade let go from the hand (GrenadeThrow): from where the hand is, at the speed it left it.</summary>
    public GameObject ThrowAt(int kind, Vector3 from, Vector3 vel)
    {
        if (Count(kind) <= 0) return null;
        lastThrow = Time.time;
        if (kind == 0)
        {
            FragCount--;
            var f = FragGrenade.Launch(from, vel, transform, cc);
            TacticalHud.PostRadio(Loc.T("أنت", "YOU"), Loc.T("رمانة يدوية! احتموا!", "Frag out! Take cover!"), 1f);
            return f ? f.gameObject : null;
        }
        if (kind == 1) FlashCount--; else SmokeCount--;
        return ThrowGrenade(kind == 1, from, vel);
    }

    // lying down, the throw is seen: he comes up on an elbow and the arm comes over (the prone throw clip)
    void ArmOver() { if (pc && pc.prone) pc.throwUntil = Time.time + 1.2f; }

    void ThrowGrenade(bool isFlash)
    {
        if (!cam) return;
        ArmOver();
        ThrowGrenade(isFlash, cam.transform.position + cam.transform.forward * 0.65f - cam.transform.up * 0.1f, cam.transform.forward * 17f + Vector3.up * 3.8f);
    }
    GameObject ThrowGrenade(bool isFlash, Vector3 from, Vector3 vel)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        go.name = isFlash ? "Flashbang" : "SmokeGrenade";
        go.layer = 2;
        if (cc && go.TryGetComponent<Collider>(out var gCol)) Physics.IgnoreCollision(gCol, cc, true);
        go.transform.position = from;
        go.transform.localScale = new Vector3(0.065f, 0.09f, 0.065f);
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = Rp.Lit(go.name, isFlash ? new Color(0.2f, 0.22f, 0.25f) : new Color(0.25f, 0.34f, 0.22f), 0.3f, 0.4f);
        GunFactory.DressGrenade(go, isFlash ? 1 : 2);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.45f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.linearVelocity = vel;
        rb.angularVelocity = Random.insideUnitSphere * 8f;
        // a steel can: it lands with a clank and rolls a little on its side, never bounces high
        if (go.TryGetComponent<Collider>(out var cCol)) cCol.material = new PhysicsMaterial { bounciness = 0.12f, dynamicFriction = 0.55f, staticFriction = 0.7f, bounceCombine = PhysicsMaterialCombine.Minimum };
        StartCoroutine(Detonate(go, isFlash));
        TacticalHud.PostRadio(Loc.T("أنت", "YOU"),
            isFlash ? Loc.T("فلاش بانغ! غطّوا عيونكم!", "Flashbang out! Cover eyes!")
                    : Loc.T("دخان تكتيكي! تحرّكوا تحت الغطاء!", "Smoke out! Move under cover!"), 1f);
        return go;
    }

    IEnumerator Detonate(GameObject go, bool isFlash)
    {
        yield return new WaitForSeconds(isFlash ? 1.35f : 1.55f);
        if (!go) yield break;
        Vector3 pos = go.transform.position;
        if (isFlash)
        {
            // Bright HDRP flash light + shockwave + stun nearby enemies
            var lightGo = new GameObject("FlashBurst"); lightGo.transform.position = pos + Vector3.up * 0.4f;
            var lt = lightGo.AddComponent<Light>(); lt.type = LightType.Point; lt.color = new Color(1f, 0.98f, 0.92f); lt.range = 24f; lt.intensity = Rp.Light(28000f, 40f);
            CombatFx.Explosion(pos);
            CombatAudio.Blast(pos, BlastKind.Grenade, false);   // a flashbang: the bang, no casing to fly
            CombatFx.Shake(0.45f, 0.32f);
            for (int i = EnemyAI.All.Count - 1; i >= 0; i--)
            {
                var e = EnemyAI.All[i];
                if (e && !e.IsDead && Vector3.Distance(e.transform.position, pos) < 13f)
                    e.Hit(15f, e.transform.position + Vector3.up * 1.4f, (e.transform.position - pos).normalized);
            }
            Destroy(go);
            yield return new WaitForSeconds(0.14f);
            Destroy(lightGo);
        }
        else
        {
            // Dense tactical smoke plume lasting 16s
            var smokeGo = new GameObject("TacticalSmoke"); smokeGo.transform.position = pos;
            var ps = smokeGo.AddComponent<ParticleSystem>();
            var main = ps.main; main.duration = 14f; main.loop = false; main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 6.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.1f); main.startSize = new ParticleSystem.MinMaxCurve(2.2f, 4.4f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.74f, 0.74f, 0.72f, 0.75f), new Color(0.86f, 0.85f, 0.82f, 0.85f));
            main.maxParticles = 140; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 18f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.8f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(0.85f, 0.85f, 0.83f), 1) },
                         new[] { new GradientAlphaKey(0f, 0), new GradientAlphaKey(0.85f, 0.15f), new GradientAlphaKey(0.75f, 0.7f), new GradientAlphaKey(0f, 1) });
            col.color = grad;
            var pr = smokeGo.GetComponent<ParticleSystemRenderer>();
            if (!smokeMat) smokeMat = new Material(Rp.Fx) { mainTexture = MakeSoftDisc(64) };
            pr.sharedMaterial = smokeMat;
            ps.Play();
            Destroy(go, 16f);
            Destroy(smokeGo, 21f);
        }
    }

    static Texture2D MakeSoftDisc(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true);
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(1f - r); a = a * a * (3f - 2f * a);
            px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
        }
        t.SetPixels32(px); t.Apply(true, true); return t;
    }
}
