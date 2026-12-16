using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// AK-47, the SVD Dragunov (self-loading, PSO-1 sight) and combat knife.
// Left mouse / RT = fire (knife: slash), right mouse / LT = aim (sniper: scope; knife: heavy stab),
// R / X = reload, 1-2-3 / Y / wheel = switch weapon, F / right stick = quick knife, V = first / third person,
// Shift while scoped = hold breath.
// First person (default) shows only the gun (ViewModel); third person shows the soldier holding it.
// Shots go where the crosshair points; the sniper round is a real ballistic shot (850 m/s, gravity).
// Recoil kicks the camera and the gun, tracers, muzzle flash, cases fly out, impact dust, bullet holes,
// generated gunshot / reload / knife sounds. Anything with a Damageable gets hit.
public class WeaponController : MonoBehaviour
{
    [System.Serializable]
    public class Weapon
    {
        public string name; public bool auto, melee; public float rpm, damage, spread, aimSpread, recoil, range, muzzleVelocity;
        public int magSize, reserve; public float reloadTime, aimFov; public bool scope;
        [HideInInspector] public int mag;
    }

    public Weapon[] weapons =
    {
        new Weapon { name = "AK-47", auto = true, rpm = 600, damage = 34, spread = 1.1f, aimSpread = 0.06f, recoil = 0.9f, range = 450, muzzleVelocity = 715, magSize = 30, reserve = 240, reloadTime = 3.2f, aimFov = 50 },
        new Weapon { name = "SVD DRAGUNOV", auto = false, rpm = 110, damage = 130, spread = 4f, aimSpread = 0.012f, recoil = 3.8f, range = 1300, muzzleVelocity = 830, magSize = 10, reserve = 50, reloadTime = 2.7f, aimFov = 6.4f, scope = true },   // self-loading: a round each pull of the trigger; the PSO-1 is 4x with a 6 degree field
        new Weapon { name = "KNIFE", melee = true, rpm = 140, damage = 100, range = 1.05f },
        new Weapon { name = "PKM LMG", auto = true, rpm = 660, damage = 44, spread = 1.6f, aimSpread = 0.14f, recoil = 1.15f, range = 600, muzzleVelocity = 825, magSize = 100, reserve = 300, reloadTime = 4.2f, aimFov = 52 },
        new Weapon { name = "RPG-7", auto = false, rpm = 20, damage = 260, spread = 0.5f, aimSpread = 0.04f, recoil = 4.5f, range = 350, muzzleVelocity = 95, magSize = 1, reserve = 2, reloadTime = 3.4f, aimFov = 48 },
    };
    int VmSlot(int w) => w == 3 ? ViewModel.PKM : w == 4 ? ViewModel.Launcher : Mathf.Clamp(w, 0, 2);
    public int current;
    public bool externalInput;                       // AutoTest drives these
    [HideInInspector] public bool frozen;            // dead: no shooting
    public static int Refused;                       // times a weapon he does not carry was asked for
    public static float LastShotTime = -99;          // enemies hear this
    public static float LastShotHeard = 45f;         // how far that shot carries to them (the suppressed SVD much less)
    public static float ProbeAimT = -1f;
    [HideInInspector] public bool fireHeld, aimHeld, reloadPressed, quickKnife, toggleView, holdBreath, supportShoulder, inspectPressed; [HideInInspector] public int switchTo = -1;

    public bool Aiming { get; private set; }
    public bool Reloading => reloading;
    public bool FirstPerson => camRig && camRig.firstPerson;
    public Weapon W => weapons[current];
    public Weapon Get(int i) => weapons[i];
    public ViewModel View => vm;
    public Transform HandRifle => handGun[0];
    /// <summary>The gun in his hands in third person now (the slot of the weapon he has out).</summary>
    public Transform HandGunNow => handGun[VmSlot(current)];

    PlayerController player; ThirdPersonCamera camRig; Camera cam; Animator anim; ViewModel vm; CharacterController cc;
    Transform rifle, sniper, knife, launcher, chest;
    readonly Transform[] handGun = new Transform[5]; Transform pkm; int shownOptic = -1;
    float nextShot, reloadEnd, hitMarker, defaultFov, baseDistance; bool scopeFp;
    // through his own eyes (owner, 8 Dec 2026, beside four pictures of a modern shooter: "the same size of the men beside
    // him"): 52 degrees top to bottom - the frame of those pictures, about 81 across on a wide screen. At 68 (100 across)
    // a man 30 m off stood 4.5 % of the screen and the gun in his hands looked small and far. The sights' zoom on each gun
    // keeps its ratio to it (below); the scopes' own fields (6-7 degrees) are the optic's and stay.
    public const float FirstPersonFov = 52f;
    bool reloading, hitKill; int quickFrom = -1; float quickBack;
    // Call of Duty target-aware reticle: White (neutral) -> Red (enemy under crosshair, even behind glass!) -> Green (SWAT ally)
    enum ReticleTarget { Neutral, Enemy, Friendly }
    ReticleTarget reticleTarget = ReticleTarget.Neutral;
    string reticleAllyName = "";
    float reticleTargetDist, nextReticleScan;
    // sound is CombatAudio, flash / tracers / impacts / smoke are CombatFx
    readonly Queue<GameObject> holes = new();
    Material holeMat; Texture2D scopeTex, dotTex, holoTex; [HideInInspector] public bool cycleOptic;
    float aimT, breath;

    // the gun lives in the right hand (third person); its hold is measured once from the "idle aiming"
    // pose (pointing straight ahead, grip in the palm), so every animation carries it
    void CalibrateHold(Transform gun)
    {
        anim.SetFloat("VelX", 0); anim.SetFloat("VelZ", 0); anim.SetBool("Crouch", false);
        anim.Play("Locomotion", 0, 0f);
        anim.Update(0f);
        var mid = anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        var palm = mid ? Vector3.Lerp(rightHand.position, mid.position, 0.6f) : rightHand.position;
        var rot = Quaternion.LookRotation(transform.forward, Vector3.up);
        gun.SetPositionAndRotation(palm - rot * new Vector3(0, -0.04f, 0), rot);   // grip sits 4 cm under the gun origin
        gun.SetParent(rightHand, true);
    }
    Transform rightHand;

    void Start()
    {
        player = GetComponent<PlayerController>(); cc = GetComponent<CharacterController>();
        gt = GetComponent<GrenadeThrow>(); if (!gt) gt = gameObject.AddComponent<GrenadeThrow>();
        if (!GetComponent<GrenadeBody>()) gameObject.AddComponent<GrenadeBody>();
        camRig = FindFirstObjectByType<ThirdPersonCamera>();
        cam = camRig.GetComponent<Camera>();
        baseDistance = camRig.distance;
        anim = GetComponentInChildren<Animator>();
        rightHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        chest = anim.GetBoneTransform(HumanBodyBones.Chest) ?? anim.GetBoneTransform(HumanBodyBones.Spine);
        // Ensure the serialized scene weapon table always includes the PKM Medium MG (4) and RPG-7 (5)
        if (weapons == null || weapons.Length < 5)
        {
            var expanded = new List<Weapon>(weapons ?? new Weapon[0]);
            if (expanded.Count >= 1) expanded[0].reserve = Mathf.Max(expanded[0].reserve, 240);
            if (expanded.Count >= 2) { expanded[1].magSize = 10; expanded[1].reserve = Mathf.Max(expanded[1].reserve, 50); }
            while (expanded.Count < 3) expanded.Add(new Weapon { name = "KNIFE", melee = true, rpm = 140, damage = 100, range = 1.05f });
            if (expanded.Count == 3) expanded.Add(new Weapon { name = "PKM LMG", auto = true, rpm = 660, damage = 44, spread = 1.6f, aimSpread = 0.14f, recoil = 1.15f, range = 600, muzzleVelocity = 825, magSize = 100, reserve = 300, reloadTime = 4.2f, aimFov = 52 });
            if (expanded.Count == 4) expanded.Add(new Weapon { name = "RPG-7", auto = false, rpm = 20, damage = 260, spread = 0.5f, aimSpread = 0.04f, recoil = 4.5f, range = 350, muzzleVelocity = 95, magSize = 1, reserve = 2, reloadTime = 3.4f, aimFov = 48 });
            weapons = expanded.ToArray();
        }
        // RPG-7: one round in the tube and four in the pack; thrown out at 115 m/s, the motor takes it to 295 (the sights
        // are worked out for the average of the two)
        // SVD: the PSO-1 sees 6 degrees of the world, and the scope's round view is 94% of the screen's height - so
        // 6.4 degrees top to bottom. (The scene's table still held 11 from an early version: a 10 degree view, the
        // reticle half its true size against it.)
        if (weapons.Length > 1) weapons[1].aimFov = 6.4f;
        if (weapons.Length > 4) { var r = weapons[4]; r.reloadTime = 3.5f; /* (3.4 s empty: owner, 11 Dec 2026 - the pack, the muzzle, the lock) */ r.reserve = HeroRoster.RpgRounds - 1; r.magSize = 1; r.muzzleVelocity = 190f; r.aimFov = 44f; r.rpm = 60; r.range = 500; }
        // PKM: changing the box and laying the belt takes about twice as long as changing a rifle magazine
        if (weapons.Length > 3) weapons[3].reloadTime = 6.6f;
        foreach (var w in weapons) w.mag = w.magSize;
        startReserve = System.Array.ConvertAll(weapons, w => w.reserve);
        weapons[2].range = 1.05f;        // the weapon table is stored in the scene: contact distance for the knife, whatever is saved there

        // third-person guns in the hand: the new models replace the old block rifle
        rifle = transform.GetComponentsInChildren<Transform>(true).FirstOrDefaultByName("Rifle");
        if (rifle && rightHand)
        {
            CalibrateHold(rifle);
            foreach (Transform c in rifle) Destroy(c.gameObject);
            handGun[0] = GunFactory.AK(rifle); builtRifle = RifleKey;
            sniper = Sibling("Sniper"); builtSvd = (HeroRoster.SvdSuppressed ? 1 : 0) + 2 * GunFactory.SvdSkinKey; handGun[1] = GunFactory.Sniper(sniper);
            knife = Sibling("Knife"); handGun[2] = GunFactory.Knife(knife); handGun[2].localPosition = new Vector3(0, -0.04f, 0.0f);
            launcher = Sibling("Launcher"); handGun[3] = RpgModel.Build(launcher, false);
            pkm = Sibling("PKM"); builtMg = Mathf.Clamp(HeroRoster.MachineGun, 0, GunFactory.MgCount - 1); builtMgSkin = GunFactory.MgSkinKey; handGun[4] = GunFactory.MG(pkm, builtMg);
            BuildRocketPack();
        }

        TryGetComponent(out tm);
        // first-person gun
        vm = cam.gameObject.AddComponent<ViewModel>();
        vm.Init(player, camRig, cam);
        vm.BuildArms(anim);                              // the soldier's own arms hold the gun in first person
        vm.onSound = OnVmSound; vm.onKnifeHit = MeleeHit; vm.onEject = () => Shell(1);
        gameObject.AddComponent<RifleKitFx>().Init(this);   // the rifle's laser dot and its light (GunRifleKit)
        // what he is not holding, on him (after the arms were copied for first person, so the copy has none of it)
        gear = gameObject.AddComponent<BodyGear>(); gear.Init(this, chest);

        holeMat = new Material(Rp.Fx) { name = "Bullet hole", mainTexture = HoleTexture(64) };
        scopeTex = ScopeTexture(1024); dotTex = DotTexture(32); holoTex = HoloTexture(160);
        SetView(camRig.firstPerson);
        ApplyLoadout();
        ShowWeapon();
    }

    int builtMg = -1, builtMgSkin = -1, builtSvd = -1, builtRifle = -1; int[] startReserve;
    /// <summary>
    /// What he chose in the armoury, put on him at the start of the mission: which machine gun (and so its numbers), every
    /// weapon he carries loaded with its full reserve. The strict rule (HeroRoster.Carries): a machine gun, one second
    /// weapon, one kind of grenade, a knife - nothing else can be drawn.
    /// </summary>
    public void ApplyLoadout()
    {
        if (weapons == null || weapons.Length < 5 || startReserve == null) return;
        int kind = Mathf.Clamp(HeroRoster.MachineGun, 0, GunFactory.MgCount - 1); var m = weapons[3];
        // Authentic manufacturer ballistic & reload specs for all 5 GPMGs:
        // 0 PKM (7.62x54R), 1 M249 SAW (5.56x45), 2 HK MG5 (7.62x51), 3 M240B (7.62x51), 4 PKP Pecheneg (7.62x54R)
        switch (kind)
        {
            case 1: m.name = "M249 SAW";      m.rpm = 800; m.damage = 31; m.spread = 1.35f; m.aimSpread = 0.110f; m.recoil = 0.78f; m.range = 520; m.muzzleVelocity = 915; m.reloadTime = 5.6f; break;
            case 2: m.name = "HK MG5";        m.rpm = 720; m.damage = 43; m.spread = 1.25f; m.aimSpread = 0.095f; m.recoil = 0.96f; m.range = 700; m.muzzleVelocity = 840; m.reloadTime = 5.8f; break;
            case 3: m.name = "M240B FN MAG";  m.rpm = 650; m.damage = 46; m.spread = 1.45f; m.aimSpread = 0.115f; m.recoil = 1.04f; m.range = 750; m.muzzleVelocity = 853; m.reloadTime = 6.2f; break;
            case 4: m.name = "PKP PECHENEG";  m.rpm = 650; m.damage = 46; m.spread = 1.38f; m.aimSpread = 0.105f; m.recoil = 1.02f; m.range = 700; m.muzzleVelocity = 825; m.reloadTime = 6.2f; break;
            default: m.name = "PKM";          m.rpm = 650; m.damage = 45; m.spread = 1.55f; m.aimSpread = 0.130f; m.recoil = 1.12f; m.range = 650; m.muzzleVelocity = 825; m.reloadTime = 6.4f; break;
        }
        if (kind != builtMg || GunFactory.MgSkinKey != builtMgSkin)          // the other gun, or the same in another finish
        {
            builtMg = kind; builtMgSkin = GunFactory.MgSkinKey;
            if (pkm) { for (int i = pkm.childCount - 1; i >= 0; i--) { var c = pkm.GetChild(i); c.SetParent(null); Destroy(c.gameObject); } handGun[4] = GunFactory.MG(pkm, kind); if (gear) gear.Rebuilt(pkm); }
            if (vm) vm.RebuildMg(kind);
            shownOptic = -1;
            // the new gun in the body's hand is drawn like the rest of the body: only its shadow in first person
            // (left fully drawn it showed as a second barrel beside the right hand when firing)
            if (camRig && vm) SetView(camRig.firstPerson);
        }
        // the SVD he chose: with its flash hider or with the suppressor - the same rifle, the other muzzle
        int svd = (HeroRoster.SvdSuppressed ? 1 : 0) + 2 * GunFactory.SvdSkinKey;
        if (svd != builtSvd)
        {
            builtSvd = svd;
            if (sniper) { for (int i = sniper.childCount - 1; i >= 0; i--) { var c = sniper.GetChild(i); c.SetParent(null); Destroy(c.gameObject); } handGun[1] = GunFactory.Sniper(sniper); if (gear) gear.Rebuilt(sniper); }
            if (vm) vm.RebuildSniper();
            if (camRig && vm) SetView(camRig.firstPerson);
        }
        weapons[1].name = HeroRoster.SvdSuppressed ? "SVD DRAGUNOV (SUPPRESSED)" : "SVD DRAGUNOV";
        // the rifle he chose (the AK arsenal, the owner's figures of 13 Dec 2026). AK-74, 5.45x39, 650 rpm, 880 m/s: a
        // faster, lighter round - a little less hit, less kick, a flatter path and a brake that holds the muzzle down.
        // AK-12, 5.45x39, 700 rpm, 900 m/s: the same round, a little quicker and steadier. AK-103, 7.62x39, 600 rpm,
        // 715 m/s: the AK-47's round and hit in a modern rifle - a little less kick and spread than the old one.
        // All 30 rounds. (The stock chosen changes the weight carried, not these.)
        // The NATO rifles (13 Dec 2026, the owner's table): M4A1 5.56 30/240, fast to handle; HK416 5.56 30/240; HK417
        // 7.62x51 20/160, heavy, a marksman's rifle - more hit and reach, slower and harder kicking; SCAR-H 7.62x51 20/160;
        // HK437 .300 BLK 30/240, short and quick, its heavy slow round hitting harder near and falling off sooner; G36K
        // 5.56 30/240; FAMAS 5.56 25/225, a bullpup at a very high rate (the F1: 900-1100 rpm). Velocities as their
        // barrels give them (M4 14.5" 880, HK416 14.5" 890, HK417 16" 790, SCAR-H 16" 800, HK437 690, G36K 12.5" 870, FAMAS
        // 19" 925 m/s).
        int ak = GunFactory.Rifle; var a = weapons[0]; int rifleReserve = 240;
        if (ak == GunFactory.RifleM4a1) { a.name = "M4A1"; a.rpm = 800; a.damage = 30; a.spread = 0.95f; a.aimSpread = 0.050f; a.recoil = 0.66f; a.range = 500; a.muzzleVelocity = 880; a.magSize = 30; a.reloadTime = 2.8f; }
        else if (ak == GunFactory.RifleHk416) { a.name = "HK416"; a.rpm = 850; a.damage = 30; a.spread = 0.92f; a.aimSpread = 0.048f; a.recoil = 0.64f; a.range = 520; a.muzzleVelocity = 890; a.magSize = 30; a.reloadTime = 3.0f; }
        else if (ak == GunFactory.RifleHk417) { a.name = "HK417"; a.rpm = 600; a.damage = 42; a.spread = 0.85f; a.aimSpread = 0.035f; a.recoil = 1.00f; a.range = 800; a.muzzleVelocity = 790; a.magSize = 20; a.reloadTime = 3.3f; rifleReserve = 160; }
        else if (ak == GunFactory.RifleScarH) { a.name = "SCAR-H"; a.rpm = 600; a.damage = 42; a.spread = 0.90f; a.aimSpread = 0.040f; a.recoil = 0.98f; a.range = 750; a.muzzleVelocity = 800; a.magSize = 20; a.reloadTime = 3.2f; rifleReserve = 160; }
        else if (ak == GunFactory.RifleHk437) { a.name = "HK437"; a.rpm = 700; a.damage = 36; a.spread = 0.95f; a.aimSpread = 0.055f; a.recoil = 0.70f; a.range = 300; a.muzzleVelocity = 690; a.magSize = 30; a.reloadTime = 3.0f; }
        else if (ak == GunFactory.RifleG36k) { a.name = "G36K"; a.rpm = 750; a.damage = 30; a.spread = 0.95f; a.aimSpread = 0.050f; a.recoil = 0.66f; a.range = 480; a.muzzleVelocity = 870; a.magSize = 30; a.reloadTime = 3.0f; }
        else if (ak == GunFactory.RifleFamas) { a.name = "FAMAS"; a.rpm = 1000; a.damage = 29; a.spread = 1.05f; a.aimSpread = 0.052f; a.recoil = 0.70f; a.range = 450; a.muzzleVelocity = 925; a.magSize = 25; a.reloadTime = 3.4f; rifleReserve = 225; }
        else if (ak == GunFactory.RifleAk74) { a.name = "AK-74"; a.rpm = 650; a.damage = 30; a.spread = 1.0f; a.aimSpread = 0.055f; a.recoil = 0.72f; a.range = 500; a.muzzleVelocity = 880; a.magSize = 30; a.reloadTime = 3.2f; }
        else if (ak == GunFactory.RifleAk12) { a.name = "AK-12"; a.rpm = 700; a.damage = 30; a.spread = 0.95f; a.aimSpread = 0.05f; a.recoil = 0.68f; a.range = 520; a.muzzleVelocity = 900; a.magSize = 30; a.reloadTime = 3.1f; }
        else if (ak == GunFactory.RifleAk103B || ak == GunFactory.RifleAk103G) { a.name = "AK-103"; a.rpm = 600; a.damage = 34; a.spread = 1.05f; a.aimSpread = 0.058f; a.recoil = 0.86f; a.range = 470; a.muzzleVelocity = 715; a.magSize = 30; a.reloadTime = 3.2f; }
        else { a.name = "AK-47"; a.rpm = 600; a.damage = 34; a.spread = 1.1f; a.aimSpread = 0.06f; a.recoil = 0.9f; a.range = 450; a.muzzleVelocity = 715; a.magSize = 30; a.reloadTime = 3.2f; }
        // its accessories (GunRifleKit): the suppressor's weight at the muzzle and its gas held back take a little off
        // the kick; the laser's dot puts the rounds fired from the hip closer to where it lies
        if (GunFactory.RifleQuiet) a.recoil *= 0.9f;
        if (GunFactory.RifleSideOn == 1) a.spread *= 0.75f;
        if (RifleKey != builtRifle)                  // a new rifle, or the same one in its other finish
        {
            builtRifle = RifleKey;
            if (rifle) { for (int i = rifle.childCount - 1; i >= 0; i--) { var c = rifle.GetChild(i); c.SetParent(null); Destroy(c.gameObject); } handGun[0] = GunFactory.AK(rifle); if (gear) gear.Rebuilt(rifle); }
            if (vm) vm.RebuildRifle();
            if (camRig && vm) SetView(camRig.firstPerson);
        }
        for (int i = 0; i < weapons.Length; i++) { weapons[i].mag = weapons[i].magSize; weapons[i].reserve = startReserve[i]; }
        weapons[0].reserve = rifleReserve;                                        // (the rifle's own: 240, the 7.62x51s' 160, the FAMAS's 225)
        reloading = false;
        if (pack) pack.gameObject.SetActive(HeroRoster.Carries(4));
        if (!HeroRoster.Carries(current)) { switchTo = HeroRoster.StartWeapon; if (GameStart.MenuOpen) HoldForTest(HeroRoster.StartWeapon); }
    }
    public bool IsM249 => builtMg == 1;
    // the gun in his hands fires through a suppressor: the SVD with its can, or the rifle with its own
    bool Quiet => (W.scope && HeroRoster.SvdSuppressed) || (current == 0 && GunFactory.RifleQuiet) || (current == 3 && GunFactory.MgQuiet);
    // the rifle as built: which one, its finish, the full coat, its optic - any change builds it anew
    static int RifleKey => GunFactory.Rifle * 1000 + GunFactory.RifleSkin * 100 + (GunFactory.RifleCamoFull ? 10 : 0) + GunFactory.RifleOpt + (GunFactory.RifleQuiet ? 10000 : 0) + GunFactory.RifleSideOn * 100000 + GunFactory.RifleStockOn * 1000000;
    // for BodyGear: the guns on the body, which one is in his hand, and whether the RPG pack is on his back
    BodyGear gear;
    public BodyGear Gear => gear;
    public int HeldSlot => VmSlot(current);
    /// <summary>The gun on his left shoulder (X, or the lean to the left): the view in his hands and his body both follow it.</summary>
    public bool LeftShoulderNow => vm && vm.leftShoulder;
    /// <summary>The rocket pack on his back (the camera fades it when it comes in close on the sights).</summary>
    public Transform RocketPack => pack;
    public Transform GunFor(int slot) => slot == 0 ? rifle : slot == 1 ? sniper : slot == 2 ? knife : slot == 3 ? launcher : pkm;
    public bool PackShown => pack && pack.gameObject.activeSelf;
    public bool FirstPersonBody => camRig && camRig.firstPerson;
    /// <summary>His body is not drawn to the camera: through his own eyes, or the third-person camera pushed in to his head (a wall behind him) and his body faded.</summary>
    public bool BodyHidden => camRig && (camRig.firstPerson || camRig.Faded);
    // The order of the slots, for the number keys and the wheel: rifle, machine gun, sniper rifle, RPG-7, grenades.
    // (The knife is on F, not in the round.)
    public const int Nade = -2;
    static readonly int[] Order = { 0, 3, 1, 4, Nade };
    bool Has(int slot) => slot == Nade ? (tm && tm.CarriedLeft > 0) : HeroRoster.Carries(slot);
    int NextCarried(int dir)
    {
        int at = System.Array.IndexOf(Order, nadeOut ? Nade : current); if (at < 0) at = 0;
        for (int k = 1; k <= Order.Length; k++) { int s = Order[((at + dir * k) % Order.Length + Order.Length) % Order.Length]; if (Has(s)) return s; }
        return nadeOut ? Nade : current;
    }
    /// <summary>For the probes in the menu (where Update does nothing): this weapon in his hands at once.</summary>
    public void HoldForTest(int w) { if (w < 0 || w >= weapons.Length) return; current = w; ShowWeapon(); }
    /// <summary>Take a slot in hand: a weapon index, or Nade for a grenade of the kind he carries.</summary>
    public void SelectSlot(int slot)
    {
        if (slot == Nade)
        {
            if (nadeOut || !tm || tm.CarriedLeft <= 0) { if (!nadeOut) Refused++; return; }
            nadeOut = true; nadeBackAt = 0; nadeFrom = current == 2 ? (quickFrom >= 0 ? quickFrom : HeroRoster.StartWeapon) : current;
            quickFrom = -1; int kind = HeroRoster.Unrestricted ? 0 : HeroRoster.Grenade; vm.GrenadeInHand(kind);
            if (gt) gt.BeginDraw(kind);
            if (current != 2) switchTo = 2;
            return;
        }
        if (gt && gt.Busy) { Refused++; return; }          // the pin is coming out, or the arm is coming through: not now
        if (nadeOut) EndNade();
        switchTo = slot;
    }
    /// <summary>The quick throw (6 7 8, TacticalMechanics): the gun dropped on its sling, the pin, the throw, the gun back.</summary>
    public bool QuickNade(int kind)
    {
        if (!gt || nadeOut || gt.phase != GrenadeThrow.Phase.None || !tm || tm.Count(kind) <= 0 || reloading || player.Swimming) return false;
        nadeOut = true; nadeBackAt = 0; nadeFrom = current == 2 ? HeroRoster.StartWeapon : current; quickNade = true;
        quickFrom = -1; vm.GrenadeInHand(kind); gt.BeginQuick(kind);
        if (current != 2) switchTo = 2;
        return true;
    }
    /// <summary>The gun he let go of for the grenade, hanging on its sling across his chest (BodyGear); -1 none.</summary>
    public int SlungForNade => nadeOut && nadeFrom >= 0 && nadeFrom != 2 ? VmSlot(nadeFrom) : -1;          // (in BodyGear's slots)
    public GrenadeThrow Throw => gt;
    GrenadeThrow gt; bool quickNade, quickBackNade;
    [HideInInspector] public bool nadeL, nadeR;          // the buttons HELD with the grenade out (left overarm, right underarm)
    // the grenade in the hand: the knife's hand holds it, a click throws it (overarm), the right button puts it away
    bool nadeOut; int nadeFrom = -1; float nadeBackAt, nadeNextAt; TacticalMechanics tm;
    public bool GrenadeInHand => nadeOut;
    void EndNade() { if (!nadeOut) return; nadeOut = false; nadeBackAt = 0; nadeNextAt = 0; quickNade = false; if (gt) gt.Stop(); if (vm) vm.GrenadeInHand(-1); }

    // The rounds he carries (owner, 11 Dec 2026: "حقيبة الRBG.glb" - two at most): a tactical pack on his carrier with the two
    // PG-7V rounds standing nose-up in a pouch on its LEFT side, behind his left shoulder, plus the one in the tube - "1 / 2".
    // Resources/Gear/rpg_pack_2 (Tools/blender/prep_rpg_pack.py, Assets/Editor/RpgPackAsset.cs): PackBody, RocketSlot_0
    // (the outer round, drawn first) and RocketSlot_1, EmptyPocket_0/1 (the cloth at each pocket's mouth, seen once its
    // round is gone) and the anchors GrabPoint_i (the neck under the warhead, where his fist closes), RocketTop_i /
    // RocketBottom_i (its axis), BackCenter / BackUp / Front / Right (how the pack lies on a back). Each round drawn for a
    // reload is gone from its pocket; an empty pack stays on him with its two pockets empty until a crate fills them.
    public const int RpgSpare = 2;
    public static string RpgSndLog = "";          // (the probe's: each loading sound, at what u, in which view)
    readonly Transform[] packRounds = new Transform[RpgSpare], packGrab = new Transform[RpgSpare], packTop = new Transform[RpgSpare], packBottom = new Transform[RpgSpare];
    Transform pack, tpsRocket; float rpgSndU;
    /// <summary>How far the pack stands out behind his carrier (BodyGear hangs a slung gun over it, not in it).</summary>
    public float PackDepth { get; private set; } = 0.12f;
    /// <summary>The probe's: how the pack was laid on him (the gap to his back at the nearest point, the depth, mirrored or not).</summary>
    public static string PackFitInfo = "";
    /// <summary>The pack's rounds and the points of them a hand takes, for PlayerBodyPose and the probe.</summary>
    public Transform PackRound(int i) => i >= 0 && i < RpgSpare ? packRounds[i] : null;
    public Transform PackGrab(int i) => i >= 0 && i < RpgSpare ? packGrab[i] : null;
    public Transform PackTop(int i) => i >= 0 && i < RpgSpare ? packTop[i] : null;
    public Transform PackBottom(int i) => i >= 0 && i < RpgSpare ? packBottom[i] : null;
    /// <summary>The slot the next reload takes (-1: none left).</summary>
    public int PackSlotNext { get; private set; } = -1;
    // (owner, 11 Dec 2026, his picture of it in the game: "the pack must suit the back of the carrier - on the shoulders and
    //  smaller than the back"; at the Meshy model's own size it was 58 x 43 cm, wider than his back and hanging below it)
    public static float PackGap = 0.003f, PackUnderNeck = 0.06f, PackOfBackW = 0.85f, PackOfBackH = 0.90f;
    public static float PackScaleNow = 1f, PackUnderShoulder = 0.075f,          /* (owner, the fourth picture: "down 5-10 cm, the same size") */ PackRoundScale = 0.8f, PackShoulderTop, PackScaleMax = 0.52f;          // (owner, the third picture: "smaller again, its top up to the top of the carrier")
    // (owner, 11 Dec 2026, the second picture: "the same size or a little less, higher, to cover the back of the carrier; the
    //  rounds' heads smaller for the man and the screen" - its top now under the top of his shoulders on his own skin, not
    //  under the neck bone, which sits lower than his shoulders; the rounds 0.8 of a real PG-7)
    void BuildRocketPack()
    {
        if (!chest || !anim) return;
        var src = Resources.Load<GameObject>("Gear/rpg_pack_2");
        if (!src) { Debug.LogError("[rpg pack] Resources/Gear/rpg_pack_2 missing - run RpgPackAsset.Build"); return; }
        pack = new GameObject("RPG pack").transform;
        var model = Instantiate(src).transform; model.name = "rpg_pack_2";
        // (the renderers straight under "RPG pack", as the probe and the view model know it: the model's own root dissolved)
        var kids = new List<Transform>(); foreach (Transform t in model) kids.Add(t);
        foreach (var t in kids) t.SetParent(pack, true);
        Destroy(model.gameObject);
        Vector3 A(string n) { var t = pack.Find(n); return t ? t.localPosition : Vector3.zero; }
        Vector3 bc = A("BackCenter"), outL = (A("Front") - bc).normalized, upL = (A("BackUp") - bc).normalized, rightL = (A("Right") - bc).normalized;
        Vector3 U = transform.up, Bk = -transform.forward, Rt = transform.right;
        var rot = Quaternion.LookRotation(Bk, U) * Quaternion.Inverse(Quaternion.LookRotation(outL, upL));
        bool mirrored = Vector3.Dot(rot * rightL, Rt) < 0f;
        if (mirrored)
        {
            // (the import turned it over: its rounds would be on his right - mirrored across its own right axis)
            foreach (Transform t in pack) { var lp = t.localPosition; t.localPosition = Vector3.Reflect(lp - bc, rightL) + bc; }
            foreach (Transform t in pack) t.localScale = Vector3.Scale(t.localScale, new Vector3(Mathf.Abs(rightL.x) > 0.5f ? -1 : 1, Mathf.Abs(rightL.y) > 0.5f ? -1 : 1, Mathf.Abs(rightL.z) > 0.5f ? -1 : 1));
        }
        pack.SetParent(chest, false); pack.localPosition = Vector3.zero; pack.localScale = Vector3.one * 0.01f;          // (out of sight till it is fitted)
        packFitAt = Time.frameCount + 4; packFitted = false;
        Debug.Log($"[rpg pack] built, mirrored {mirrored}; fitted on his back in 4 frames, once he is in his own pose");
    }
    // THE PACK HANGS FROM ITS STRAPS (the crouch put its foot 1.4 cm into the small of his back: the spine bends, the pack on
    // his chest did not): as his hips swing back under his chest - crouching, leaning in - the pack turns out about its top
    // edge by as much, its foot clear of him; standing it lies on him as fitted. Called by PlayerBodyPose after the last of
    // the spine's bends.
    public static float PackHangNow;
    public void PackHang()
    {
        if (!pack || !packFitted || !chest || !anim) return;
        // (how far his hips and the small of his back have come back toward the pack since it was fitted, each for the
        //  length below its top edge it is: the angle that takes the pack's foot out by as much, and 6 mm more)
        float ang = 0f;
        for (int i = 0; i < 2; i++)
        {
            var b = anim.GetBoneTransform(i == 0 ? HumanBodyBones.Hips : HumanBodyBones.Spine); if (!b) continue;
            var p = chest.InverseTransformPoint(b.position) - packPivotL; float down = Mathf.Max(0.2f, -Vector3.Dot(p, packUL));
            float back = Vector3.Dot(p, packBkL) - (i == 0 ? packHip0.x : packHip0.y);
            if (back > 0.02f) ang = Mathf.Max(ang, Mathf.Atan2(back - 0.02f + 0.006f, down) * Mathf.Rad2Deg);          // (2 cm of play: the reload's turn of his trunk is not a crouch)
        }
        ang = Mathf.Min(ang, 25f); PackHangNow = Mathf.Lerp(PackHangNow, ang, 0.5f);
        var q = Quaternion.AngleAxis(PackHangNow, packRtL); if (Vector3.Dot(q * (-packUL), packBkL) < 0f) q = Quaternion.AngleAxis(-PackHangNow, packRtL);
        pack.localPosition = packPivotL + q * (packRestPos - packPivotL); pack.localRotation = q * packRestRot;
    }
    Vector3 packRestPos, packPivotL, packRtL, packBkL, packUL, packHip0; Quaternion packRestRot = Quaternion.identity;
    int packFitAt; bool packFitted; [System.NonSerialized] public Vector3 cheekShift; [System.NonSerialized] public int cheekFrame = -1; [System.NonSerialized] public float cheekIn;
    // (owner, 11 Dec 2026: "on the shoulders and smaller than the back"; fitted on him as he stands, not in his rest pose at
    //  Start - there the skeleton is still the import's and the pack came out low and off to his left once he moved)
    void FitRocketPack()
    {
        packFitted = true;
        Vector3 A(string n) { var t = pack.Find(n); return t ? t.localPosition : Vector3.zero; }
        Vector3 bc = A("BackCenter"), outL = (A("Front") - bc).normalized, upL = (A("BackUp") - bc).normalized;
        // his own axes: across his collarbones, up his spine to his neck, out of his back
        var neck = anim.GetBoneTransform(HumanBodyBones.Neck); var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
        var clL = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm); var clR = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Vector3 Rt = clL && clR ? Vector3.ProjectOnPlane(clR.position - clL.position, transform.up).normalized : transform.right;
        Vector3 U = neck && hips ? Vector3.ProjectOnPlane(neck.position - hips.position, Rt).normalized : transform.up;
        Vector3 Bk = -Vector3.Cross(Rt, U).normalized;
        if (Vector3.Dot(Bk, transform.forward) > 0f) Bk = -Bk;
        pack.SetParent(null, false); pack.localScale = Vector3.one;
        var rot = Quaternion.LookRotation(Bk, U) * Quaternion.Inverse(Quaternion.LookRotation(outL, upL));
        pack.SetPositionAndRotation(Vector3.zero, rot);
        // his back's skin in 2.5 cm cells across it, from his chest (the arms and hands left out: they hang beside it)
        var back = new Dictionary<(int, int), float>(); var mesh = new Mesh(); var o = chest.position;
        var topAt = new Dictionary<(int, int), float>(); var trunk = new HashSet<(int, int)>(); var frontAt = new Dictionary<(int, int), float>();          // (his top across x and depth, his front across x and height: the straps)
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!r.sharedMesh || r.name.StartsWith("Head ") || r.name.StartsWith("Sling") || r.transform.IsChildOf(pack)) continue;
            r.BakeMesh(mesh, true); var m = r.transform.localToWorldMatrix; var vs = mesh.vertices; var bw = r.sharedMesh.boneWeights; var bn = r.bones;
            for (int i = 0; i < vs.Length; i++)
            {
                bool headish = false;
                if (bw.Length == vs.Length && bn.Length > bw[i].boneIndex0 && bn[bw[i].boneIndex0])
                { var nm = bn[bw[i].boneIndex0].name; if (nm.Contains("Arm") || nm.Contains("Hand")) continue; headish = nm.Contains("Head") || nm.Contains("Neck"); }
                var w = m.MultiplyPoint3x4(vs[i]) - o;
                var key = (Mathf.FloorToInt(Vector3.Dot(w, Rt) / 0.025f), Mathf.FloorToInt(Vector3.Dot(w, U) / 0.025f));
                float d = Vector3.Dot(w, Bk); if (!back.TryGetValue(key, out var was) || d > was) back[key] = d;
                if (!headish) trunk.Add(key);
                if (!frontAt.TryGetValue(key, out var fw) || d < fw) frontAt[key] = d;
                float yy = Vector3.Dot(w, U); if (!headish) { var tk = (key.Item1, Mathf.FloorToInt(d / 0.02f)); if (!topAt.TryGetValue(tk, out var tw) || yy > tw) topAt[tk] = yy; }
            }
        }
        Destroy(mesh);
        // the size: no wider than PackOfBackW of his back across the shoulder blades, no taller than PackOfBackH of it from the
        // shoulders to the belt - smaller than the back it sits on
        float neckY = neck ? Vector3.Dot(neck.position - o, U) : 0.25f, hipY = hips ? Vector3.Dot(hips.position - o, U) : -0.35f;
        int bLo = Mathf.FloorToInt((neckY - 0.30f) / 0.025f), bHi = Mathf.FloorToInt((neckY - 0.10f) / 0.025f), xMin = 999, xMax = -999;
        foreach (var kv in back) if (kv.Key.Item2 >= bLo && kv.Key.Item2 <= bHi) { xMin = Mathf.Min(xMin, kv.Key.Item1); xMax = Mathf.Max(xMax, kv.Key.Item1); }
        float backW = xMax >= xMin ? (xMax - xMin + 1) * 0.025f : 0.36f, backH = (neckY - PackUnderNeck) - (hipY + 0.05f);
        float midX = xMax >= xMin ? (xMax + xMin + 1) * 0.5f * 0.025f : 0f;          // (the middle of his back across, from the chest bone)
        // the top of his shoulders beside his neck (9-16 cm out from his spine): where the pack's straps go over
        float shTop = -9f;
        foreach (var c in trunk) { float x = Mathf.Abs((c.Item1 + 0.5f) * 0.025f - midX); if (x >= 0.09f && x <= 0.16f) shTop = Mathf.Max(shTop, (c.Item2 + 1) * 0.025f); }          // (his trunk and carrier only: no head, no neck)
        if (shTop < -8f) shTop = neckY - 0.02f;
        PackShoulderTop = shTop; backH = (shTop - PackUnderShoulder) - (hipY + 0.05f);
        var body = pack.Find("PackBody"); var bodyMesh = body ? body.GetComponent<MeshFilter>()?.sharedMesh : null;
        var raw = new List<Vector3>();
        if (bodyMesh && bodyMesh.isReadable) { var vs = bodyMesh.vertices; for (int i = 0; i < vs.Length; i += 3) raw.Add(body.TransformPoint(vs[i])); }
        float pxMin = 9f, pxMax = -9f, pyMin = 9f, pyMax = -9f;
        foreach (var p in raw) { float x = Vector3.Dot(p, Rt), y = Vector3.Dot(p, U); pxMin = Mathf.Min(pxMin, x); pxMax = Mathf.Max(pxMax, x); pyMin = Mathf.Min(pyMin, y); pyMax = Mathf.Max(pyMax, y); }
        float packW = pxMax - pxMin, packH = pyMax - pyMin;
        PackScaleNow = Mathf.Min(PackScaleMax, PackOfBackW * backW / Mathf.Max(0.05f, packW), PackOfBackH * backH / Mathf.Max(0.05f, packH));
        pack.localScale = Vector3.one * PackScaleNow;
        // the rounds keep their own size (an 85 mm warhead - the round that comes out in his hand is that size), grown back
        // about the bottom of each pocket, their grip, top and bottom marks with them
        if (Mathf.Abs(PackScaleNow - PackRoundScale) > 0.001f)
            for (int i = 0; i < RpgSpare; i++)
            {
                var slotT = pack.Find("RocketSlot_" + i); var bt = pack.Find("RocketBottom_" + i); if (!slotT || !bt) continue;
                float k = PackRoundScale / PackScaleNow; var bl = bt.localPosition;
                slotT.localPosition = bl + (slotT.localPosition - bl) * k; slotT.localScale *= k;
                foreach (var nm in new[] { "RocketTop_" + i, "GrabPoint_" + i }) { var t = pack.Find(nm); if (t) t.localPosition = bl + (t.localPosition - bl) * k; }
            }
        // where: its top PackUnderNeck under the base of his neck (on the shoulders), its body centred on his back, then pushed
        // back until no point of its back face is in his back or his carrier (PackGap from the nearest), then laid along his
        // back - turned about its top until its foot is as near him as its top (no pack hanging off him at the bottom)
        var packPts = new List<Vector3>(); foreach (var p in raw) packPts.Add(p * PackScaleNow);
        float cx = (pxMin + pxMax) * 0.5f * PackScaleNow, top = pyMax * PackScaleNow, dmin = 9f;
        foreach (var p in packPts) dmin = Mathf.Min(dmin, Vector3.Dot(p, Bk));
        var to = o + Rt * (midX - cx) + U * (shTop - PackUnderShoulder - top) - Bk * dmin;
        pack.position += to; for (int i = 0; i < packPts.Count; i++) packPts[i] += to;
        float need = -9f, lean = 0f; int cells = 0;
        for (int pass = 0; pass < 3; pass++)
        {
            var front = new Dictionary<(int, int), float>();
            foreach (var p in packPts)
            {
                var w = p - o; var key = (Mathf.FloorToInt(Vector3.Dot(w, Rt) / 0.025f), Mathf.FloorToInt(Vector3.Dot(w, U) / 0.025f));
                float d = Vector3.Dot(w, Bk); if (!front.TryGetValue(key, out var was) || d < was) front[key] = d;
            }
            need = -9f; cells = 0; int yTop = -999, yBot = 999;
            foreach (var kv in front) if (back.ContainsKey(kv.Key)) { yTop = Mathf.Max(yTop, kv.Key.Item2); yBot = Mathf.Min(yBot, kv.Key.Item2); }
            float gTop = 9f, gBot = 9f; int yMid = (yTop + yBot) / 2;
            foreach (var kv in front) if (back.TryGetValue(kv.Key, out var b)) { float g = kv.Value - b; need = Mathf.Max(need, -g); cells++; if (kv.Key.Item2 > yMid) gTop = Mathf.Min(gTop, g); else gBot = Mathf.Min(gBot, g); }
            if (cells == 0) break;
            var shift = Bk * (need + PackGap); pack.position += shift; for (int i = 0; i < packPts.Count; i++) packPts[i] += shift;
            if (pass == 2 || gBot - gTop < 0.004f || yTop <= yBot) break;
            // turn it about its top edge, its foot in toward him by the difference (the half-heights apart)
            float arm = Mathf.Max(0.1f, (yTop - yBot) * 0.025f * 0.5f), ang = Mathf.Atan2(gBot - gTop, arm) * Mathf.Rad2Deg;
            ang = Mathf.Min(ang, 20f - lean); if (ang < 0.2f) break; lean += ang;
            var pivot = o + U * (shTop - PackUnderShoulder) + Bk * Vector3.Dot(pack.position - o, Bk);
            var q = Quaternion.AngleAxis(ang, Rt); if (Vector3.Dot(q * (-U), Bk) > 0f) q = Quaternion.AngleAxis(-ang, Rt);          // (the foot toward him, not out)
            pack.SetPositionAndRotation(pivot + q * (pack.position - pivot), q * pack.rotation);
            for (int i = 0; i < packPts.Count; i++) packPts[i] = pivot + q * (packPts[i] - pivot);
        }
        StrapInfo = ""; BuildStraps(o, Rt, U, Bk, midX, shTop - PackUnderShoulder, topAt, frontAt, packPts);
        pack.SetParent(chest, true);
        PackDepth = Vector3.Dot(pack.TransformPoint(A("Front")) - pack.TransformPoint(bc), Bk) + 0.02f;
        for (int i = 0; i < RpgSpare; i++)
        {
            packRounds[i] = pack.Find("RocketSlot_" + i); packGrab[i] = pack.Find("GrabPoint_" + i);
            packTop[i] = pack.Find("RocketTop_" + i); packBottom[i] = pack.Find("RocketBottom_" + i);
        }
        var g0 = packGrab[0] ? packGrab[0].position : o;
        PackFitInfo = $"scaled {PackScaleNow:F2} to {packW * PackScaleNow * 100f:F0} x {packH * PackScaleNow * 100f:F0} cm on a back {backW * 100f:F0} cm across and {backH * 100f:F0} from the shoulders to the belt; laid {lean:F1} deg along it; pushed back {need * 100f:F1} cm onto {cells} cells of his back (gap {PackGap * 1000f:F0} mm at the nearest), depth {PackDepth * 100f:F1} cm, " +
                      $"top {PackUnderShoulder * 100f:F1} cm under the top of his shoulders ({(neckY - shTop) * 100f:F0} cm under the neck bone), the rounds {PackRoundScale:F2} of a PG-7, centred {(midX) * 100f:F1} cm right of the chest bone; the first round's neck {Vector3.Dot(g0 - chest.position, Rt) * 100f:F0} cm right (left is -), " +
                      $"{Vector3.Dot(g0 - chest.position, U) * 100f:F0} up, {Vector3.Dot(g0 - chest.position, Bk) * 100f:F0} behind his chest";
        PackFitInfo += "; " + StrapInfo;
        // (for the hang: where the pack, its top edge and his hips were, in his chest's frame, as he stood)
        packRestPos = pack.localPosition; packRestRot = pack.localRotation;
        packPivotL = chest.InverseTransformPoint(o + U * (shTop - PackUnderShoulder) + Bk * Vector3.Dot(pack.position - o, Bk));
        packRtL = chest.InverseTransformDirection(Rt); packBkL = chest.InverseTransformDirection(Bk); packUL = chest.InverseTransformDirection(U);
        { var sp = anim.GetBoneTransform(HumanBodyBones.Spine);
          packHip0 = new Vector3(hips ? Vector3.Dot(chest.InverseTransformPoint(hips.position) - packPivotL, packBkL) : 0f, sp ? Vector3.Dot(chest.InverseTransformPoint(sp.position) - packPivotL, packBkL) : 0f, 0f); }          // (their depth toward the pack as he stood)
        Debug.Log("[rpg pack] " + PackFitInfo);
    }
    // THE SHOULDER STRAPS (owner, 11 Dec 2026, his third picture: "show that it is held on the carrier's shoulders one way or
    // another"): two webbing straps from the pack's face under its top, up over each shoulder 11 cm out from his spine,
    // 1 cm over the highest of his shoulder and carrier there, and down the front of the carrier 13 cm - laid on his skin
    // as it stands when the pack is fitted, in segments of 2 cm along his back's depth, the pack's own fabric colour
    void BuildStraps(Vector3 o, Vector3 Rt, Vector3 U, Vector3 Bk, float midX, float yTop, Dictionary<(int, int), float> topAt, Dictionary<(int, int), float> frontAt, List<Vector3> packPts)
    {
        var bodyR = pack.Find("PackBody") ? pack.Find("PackBody").GetComponent<Renderer>() : null;
        if (!strapMat)
        {
            var sh = bodyR && bodyR.sharedMaterial ? bodyR.sharedMaterial.shader : Shader.Find("Universal Render Pipeline/Lit");
            strapMat = new Material(sh) { name = "RPG pack strap" };
            strapMat.SetColor("_BaseColor", new Color(0.30f, 0.27f, 0.19f)); strapMat.SetFloat("_Smoothness", 0.15f); strapMat.SetFloat("_Metallic", 0f);
        }
        Vector3 W(float x, float y, float d) => o + Rt * x + U * y + Bk * d;
        for (int s = -1; s <= 1; s += 2)
        {
            float x = midX + s * 0.11f; int xi = Mathf.FloorToInt(x / 0.025f);
            // the pack's face at the strap: its nearest point to him within 4 cm across, under its top
            float pd = 9f; foreach (var p in packPts) { var w = p - o; if (Mathf.Abs(Vector3.Dot(w, Rt) - x) < 0.04f && Vector3.Dot(w, U) > yTop - 0.08f) pd = Mathf.Min(pd, Vector3.Dot(w, Bk)); }
            if (pd > 8f) continue;
            var pts = new List<Vector3> { W(x, yTop - 0.04f, pd + 0.004f) };
            // over the shoulder, from the pack's face toward his front, 2 cm at a time
            float yFront = yTop - 0.13f; int yfi = Mathf.FloorToInt(yFront / 0.025f);
            float df = 9f; for (int dx = -1; dx <= 1; dx++) if (frontAt.TryGetValue((xi + dx, yfi), out var f)) df = Mathf.Min(df, f);
            if (df > 8f) continue;
            for (float d = pd - 0.01f; d > df + 0.02f; d -= 0.02f)
            {
                int zi = Mathf.FloorToInt(d / 0.02f); float y = -9f;
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (topAt.TryGetValue((xi + dx, zi + dz), out var t)) y = Mathf.Max(y, t);
                if (y < -8f) continue;
                pts.Add(W(x, Mathf.Min(y + 0.01f, yTop + 0.03f), d));
            }
            // down the front of the carrier
            for (float y = yTop - 0.05f; y >= yFront; y -= 0.04f)
            {
                int yi = Mathf.FloorToInt(y / 0.025f); float f2 = 9f;
                for (int dx = -1; dx <= 1; dx++) if (frontAt.TryGetValue((xi + dx, yi), out var f)) f2 = Mathf.Min(f2, f);
                if (f2 < 8f && (pts.Count == 0 || Vector3.Dot(pts[pts.Count - 1] - o, U) > y)) pts.Add(W(x, y, f2 - 0.008f));
            }
            var core = W(x, yTop - 0.12f, (pd + df) * 0.5f);
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var a = pts[i]; var b = pts[i + 1]; var dir = b - a; float len = dir.magnitude; if (len < 0.005f) continue;
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube); seg.name = "Strap " + (s < 0 ? "L" : "R") + i;
                Destroy(seg.GetComponent<Collider>()); seg.layer = pack.gameObject.layer;
                var nrm = Vector3.Cross(dir, Rt).normalized; if (Vector3.Dot(nrm, (a + b) * 0.5f - core) < 0f) nrm = -nrm;          // (its face out from the shoulder)
                seg.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.LookRotation(dir, nrm));
                seg.transform.localScale = new Vector3(0.045f, 0.007f, len + 0.012f);
                var segR = seg.GetComponent<Renderer>(); segR.sharedMaterial = strapMat;
                if (camRig && camRig.firstPerson) segR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;      // (fitted after SetView hid his body: they hung before the swimmer's eyes - 16 Dec 2026)
                seg.transform.SetParent(pack, true);
            }
            StrapInfo += $"{(s < 0 ? "left" : "right")} strap {pts.Count - 1} segments; ";
        }
    }
    Material strapMat; public static string StrapInfo = "";

    void LateRocketPack()
    {
        if (weapons.Length <= 4) return;
        if (pack && !packFitted && Time.frameCount >= packFitAt) FitRocketPack();
        var w = weapons[4]; if (w.reserve > RpgSpare) w.reserve = RpgSpare;
        // a round being loaded has already left the pack - taken from the side of the hand that takes it: the left hand (the
        // launcher on the right shoulder, and in first person) the leftmost, the right hand the rightmost (owner, 11 Dec 2026:
        // "one round gone from his back, in step with the reserve")
        bool roundOut = reloading && current == 4 && ReloadU >= ViewModel.RpgTakeAt;
        int had = Mathf.Clamp(w.reserve, 0, RpgSpare), inPack = Mathf.Clamp(w.reserve - (roundOut ? 1 : 0), 0, RpgSpare);
        // (the outer round first, then the inner: slot i is in its pocket while i >= RpgSpare - inPack; the left hand takes
        //  them from either shoulder - they are on the pack's left side)
        for (int i = 0; i < RpgSpare; i++)
        {
            bool on = i >= RpgSpare - inPack;
            if (packRounds[i] && packRounds[i].gameObject.activeSelf != on) packRounds[i].gameObject.SetActive(on);
        }
        PackSlotNext = had > 0 ? RpgSpare - had : -1;
        PackRoundNext = PackSlotNext >= 0 ? packRounds[PackSlotNext] : null;
        // the round in the tube (third person): there while loaded, and from the moment it is seated
        if (handGun[3])
        {
            if (!tpsRocket) tpsRocket = GunFactory.Find(handGun[3], "Rocket");
            bool loadedNow = w.mag > 0 && !(reloading && current == 4) || reloading && current == 4 && ReloadU >= ViewModel.RpgSeatAt;
            if (tpsRocket && tpsRocket.gameObject.activeSelf != loadedNow) tpsRocket.gameObject.SetActive(loadedNow);
        }
        // the sounds of the loading, in step with the hands (first and third person): the round drawn out of the pack, the
        // booster down the bore and the lock as the warhead seats, the hammer drawn back
        if (reloading && current == 4)
        {
            float u = ReloadU;
            if (rpgSndU < ViewModel.RpgTakeAt && u >= ViewModel.RpgTakeAt) { CombatAudio.Reload("swish"); RpgSndLog += $"swish u {u:F2} ({(camRig.firstPerson ? "first" : "third")} person, the tube's round {(tpsRocket && tpsRocket.gameObject.activeInHierarchy ? "in" : "out")}); "; }
            if (rpgSndU < ViewModel.RpgSeatAt - 0.1f && u >= ViewModel.RpgSeatAt - 0.1f) { CombatAudio.Reload("magout"); RpgSndLog += $"magout u {u:F2} ({(camRig.firstPerson ? "first" : "third")} person, the tube's round {(tpsRocket && tpsRocket.gameObject.activeInHierarchy ? "in" : "out")}); "; }
            if (rpgSndU < ViewModel.RpgSeatAt && u >= ViewModel.RpgSeatAt) { CombatAudio.Reload("magin"); RpgSndLog += $"magin u {u:F2} ({(camRig.firstPerson ? "first" : "third")} person, the tube's round {(tpsRocket && tpsRocket.gameObject.activeInHierarchy ? "in" : "out")}); "; }
            if (rpgSndU < ViewModel.RpgCockAt && u >= ViewModel.RpgCockAt) { CombatAudio.Reload("boltback"); RpgSndLog += $"boltback u {u:F2} ({(camRig.firstPerson ? "first" : "third")} person, the tube's round {(tpsRocket && tpsRocket.gameObject.activeInHierarchy ? "in" : "out")}); "; }
            rpgSndU = u;
        }
        else rpgSndU = 0f;
        PoseLauncher();
    }

    // On the shoulder (third person and the shadow): the tube lies on the right shoulder with the heat guard against
    // the cheek, grips under it in front of the chest, the warhead out ahead - not held out in the hands like a rifle.
    // Run here and again by PlayerBodyPose after it has posed his arms and back (the tube is the right hand's child: laid
    // here alone, the back's bend for the pitch carried it 14-21 deg off the aim looking up or down; owner, Dec 2026).
    public bool LauncherPosed { get; private set; }
    // (11 Dec 2026, measured on the baked body - TpsAimProbe close-ups: with the arm up on the grip his shoulder and the strap
    //  of the carrier stand 21-23 cm over the upper arm's joint, not 11.5-13; at 13 the heat guard was 3.7 cm into it. The
    //  bore's height is now found each frame by PlayerBodyPose.RpgShelf from his own skinned shoulder, the guard's underside
    //  RpgGap over its highest point; RpgLift is only where it starts)
    public static float RpgLift = 0.20f, RpgIn = -0.02f,          /* (2 cm out from the joint: the head 1.8-2.3 cm off it at 0) */ RpgEar = 0.035f, RpgHeadHalf = 0.125f,          /* (half his head at the ear with the ear, measured: at 8.5 the tube was 2-3.5 cm into it) */ RpgGap = 0.003f;
    [System.NonSerialized] public float rpgLiftNow = -1f, rpgOutNow;          // (both found each frame by PlayerBodyPose: the shoulder under it, the head beside it)
    /// <summary>How far the reload under way has gone, 0..1 (0 when there is none).</summary>
    public float ReloadU => reloading ? Mathf.Clamp01(1f - (reloadEnd - Time.time) / Mathf.Max(0.01f, ReloadDuration)) : 0f;
    /// <summary>The launcher's reload is the body's own (PlayerBodyPose.RpgReload), not the rifle's clip: standing or crouched.</summary>
    public bool LauncherReloading => reloading && current == 4 && !player.prone && !player.Swimming;
    /// <summary>The next round to come out of the pack (the outer one first).</summary>
    public Transform PackRoundNext { get; private set; }
    /// <summary>The launcher over the left shoulder (X, or leaning left) - third person only: in first person it stays right.</summary>
    // A SHOULDER-FIRED LAUNCHER FROM THE RIGHT SHOULDER ONLY - A STANDING RULE (owner, 11 Dec 2026: "for general safety: the
    // rocket's back-blast falls by the rounds carried on his back and could set them off - any shoulder-fired rocket is fired
    // from the right hand and the right shoulder only"). The rounds ride on the pack's left; from the left shoulder the
    // venturi sat over them. X and leaning left keep the launcher on the right shoulder; the rifles still change shoulder.
    public static bool ShoulderLauncher(int slot) => slot == 4;
    public bool LauncherLeft => false;
    public void PoseLauncher()
    {
        LauncherPosed = false;
        if (launcher && launcher.gameObject.activeSelf && !slung && anim && VmSlot(current) == 3 && !(gear && gear.hang))
        {
            LauncherPosed = true;
            // OVER THE SHOULDER, CLEAR OF IT (owner's picture, 11 Dec 2026: the tube went through his shoulder and the strap of
            // his carrier - laid 8.5 cm over the joint, then 3.5 cm under that, its 3.95 cm heat guard sank into the deltoid).
            // Now the bore's line runs RpgLift over the upper arm's joint - the guard's underside just clear of the top of the
            // shoulder and the strap, measured on the baked body (TpsAimProbe: RpgClearance) - and out from the middle of his
            // head far enough that the tube passes his ear by RpgEar. From either shoulder (X): the left one in third person.
            bool lsh = LauncherLeft;
            var sh = anim.GetBoneTransform(lsh ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var head = anim.GetBoneTransform(HumanBodyBones.Head);
            if (sh)
            {
                var aim = Quaternion.Euler(camRig.pitch * 0.6f, transform.eulerAngles.y, 0);
                var outw = transform.right * (lsh ? -1f : 1f);
                var top = sh.position + Vector3.up * (rpgLiftNow > 0f ? rpgLiftNow : RpgLift) - outw * RpgIn;
                if (head)
                {
                    float lat = Vector3.Dot(top - (cheekFrame == Time.frameCount ? head.position - cheekShift : head.position), outw), want = RpgHeadHalf + RpgModel.GuardR + RpgEar;
                    if (lat < want) top += outw * (want - lat);
                }
                top += outw * (rpgOutNow - cheekIn);          // (on the sights the tube comes in to his cheek: PlayerBodyPose)
                // over the shoulder the tube is laid on the shared aim point (owner, Dec 2026, the TPS-aim brief: it took 60 % of the
                // camera's pitch along his feet, not his eyes - the rocket left the tube on a line of its own); twice, the
                // muzzle moves as the tube turns about the shoulder
                if (!camRig.firstPerson && TpsAimRay(out var ro, out var rd, out var rdist))
                {
                    var at = ro + rd * rdist; var mzL = new Vector3(0, 0, RpgModel.MuzzleZ + 0.02f - RpgModel.Shoulder.z);
                    for (int it = 0; it < 3; it++)
                    {
                        var d = at - (top + aim * mzL);
                        if (d.sqrMagnitude > 1e-4f) aim = Quaternion.LookRotation(d.normalized, Vector3.up);
                    }
                }
                launcher.SetPositionAndRotation(top - aim * new Vector3(0, 0, RpgModel.Shoulder.z), aim);          // (the bore's line through the point over his shoulder)
            }
        }
    }

    Transform Sibling(string name)
    {
        var t = new GameObject(name).transform; t.SetParent(rifle.parent, false);
        t.SetLocalPositionAndRotation(rifle.localPosition, rifle.localRotation); t.localScale = rifle.localScale;
        return t;
    }

    // first person: hide the body (it still casts its shadow); third person: show it
    public void SetView(bool fp)
    {
        camRig.firstPerson = fp;
        defaultFov = fp ? FirstPersonFov : camRig.exploreFov;
        foreach (var r in GetComponentsInChildren<Renderer>(true))
            r.shadowCastingMode = fp ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
        vm.visible = fp;
    }

    void Update()
    {
        if (GameStart.MenuOpen || Time.timeScale <= 0.0001f)
        {
            fireHeld = aimHeld = reloadPressed = quickKnife = toggleView = false;
            switchTo = -1;
            return;
        }
        if (!externalInput) ReadInput();
        if (cycleOptic) { cycleOptic = false; if (current == 3 && !reloading && !vm.Busy) { HeroRoster.PkmOptic = (HeroRoster.PkmOptic + 1) % 4; nextShot = Mathf.Max(nextShot, Time.time + 0.35f); CombatAudio.Reload("magin"); } }
        int mgShowKey = HeroRoster.PkmOptic + (GunFactory.MgQuiet ? 10 : 0);          // its optic and its can (V2 brief)
        if (shownOptic != mgShowKey && !reloading)
        {
            shownOptic = mgShowKey; vm.SetPkmOptic(HeroRoster.PkmOptic);
            if (handGun[4]) { GunFactory.PkmSetOptic(handGun[4], HeroRoster.PkmOptic); GunFactory.MgSetCan(handGun[4], GunFactory.MgQuiet); }
        }
        if (Time.unscaledTime - GameStart.MenuClosedUnscaledAt < 0.22f) fireHeld = false;
        if (frozen || player.Swimming) { fireHeld = aimHeld = reloadPressed = quickKnife = false; switchTo = -1; }      // both hands are busy in the water
        player.combatHold = (aimHeld || fireHeld) && current != 2 || nadeOut && gt && gt.phase >= GrenadeThrow.Phase.Pin;      // (a grenade on its way: square to the target)        // (the body squares up to the aim: PlayerController)
        if (toggleView) { if (scopeFp) scopeFp = false; else SetView(!camRig.firstPerson); toggleView = false; }
        // I: look the rifle over (first person, the rifle, nothing going on); anything that needs the rifle stops it
        if (inspectPressed && current == 0 && camRig.firstPerson && !reloading && !vm.Busy && !player.Sprinting && !aimHeld && !fireHeld) vm.Inspect();
        else if (vm.Inspecting && (fireHeld || aimHeld || reloadPressed || switchTo >= 0 || quickKnife || player.Sprinting || current != 0)) vm.StopInspect();
        inspectPressed = false;
        // quick knife: out, one slash, back to the gun
        if (quickKnife && nadeOut) { int back = nadeFrom; EndNade(); quickFrom = back; switchTo = 2; quickBack = Time.time + 0.75f; if (current == 2) { nextShot = Time.time + 0.12f; pendingSlash = true; } }
        else if (quickKnife && !W.melee && !vm.Busy) { quickFrom = current; switchTo = 2; quickBack = Time.time + 0.75f; }
        quickKnife = false;
        if (switchTo >= 0 && switchTo < weapons.Length && !HeroRoster.Carries(switchTo)) { Refused++; switchTo = -1; }      // not on him: the strict rule
        if (switchTo >= 0 && switchTo != current && switchTo < weapons.Length)
        {
            current = switchTo; reloading = false; burstCount = 0; vm.SwitchTo(VmSlot(current), quickFrom >= 0 || quickNade); ShowWeapon();
            if (quickFrom >= 0 && current == 2) { nextShot = Time.time + 0.12f; pendingSlash = true; }
        }
        switchTo = -1; if (quickBackNade) { quickBackNade = false; quickNade = false; }
        if (pendingSlash && Time.time >= nextShot) { pendingSlash = false; Knife(false); }
        if (quickFrom >= 0 && current == 2 && Time.time > quickBack && !vm.KnifeBusy) { switchTo = quickFrom; quickFrom = -1; }

        // which shoulder: a corner on the left is taken from the left shoulder, so only the muzzle and one
        // eye show round it; leaning sets it, X keeps it there (or brings it back) when you are not leaning
        vm.leftShoulder = !W.melee && !ShoulderLauncher(current) && (player.leanInput < -0.5f || (player.leanInput < 0.5f && supportShoulder));          // (the launcher too, from the left shoulder in third person: PoseLauncher)
        Aiming = aimHeld && !reloading && !player.Sprinting && !W.melee;
        player.aiming = Aiming;
        // zoom in/out smoothly; while it runs the weapon owns the field of view
        aimT = Mathf.MoveTowards(aimT, Aiming ? 1f : 0f, Time.deltaTime / (W.scope ? 0.22f : 0.20f));      // (owner, 14 Dec 2026: the move to the sights 0.18-0.22 s, on an S-curve - ViewModel SmoothStep)
        if (ProbeAimT >= 0f) aimT = ProbeAimT;      // (FPFramingCheck -fpcodstates: the move to the sights held at a given point of its way)
        vm.aimT = aimT;
        camRig.baseFov = defaultFov;
        camRig.aimingFov = aimT > 0.001f;
        float zoom = W.scope ? (aimT > 0.88f ? 1 : aimT * 0.25f) : Mathf.SmoothStep(0, 1, aimT);
        float aimFov = AimFov; if (camRig.firstPerson && aimFov > 20f) aimFov *= FirstPersonFov / 68f;          // (the open sights' zoom as it was against 68)
        else if (!camRig.firstPerson && !W.scope && !W.melee) aimFov = camRig.aimFov;                       // over the shoulder: in close, 45 deg
        if (camRig.aimingFov) cam.fieldOfView = Mathf.Lerp(defaultFov, W.melee ? defaultFov : aimFov, zoom);
        // over the shoulder the camera rig eases its own states (ThirdPersonCamera); it is told how far on the sights he is,
        // whether through a scope, and on which shoulder the gun is
        camRig.tpAim = aimT; camRig.tpScope = W.scope && !W.melee; camRig.tpLeft = vm.leftShoulder;
        // The SVD's PSO-1 from over the shoulder: the camera has gone in to his eye (ThirdPersonCamera); as the scope comes
        // to the eye the view is handed to first person, where the glass and its reticle are drawn, and back when he lets go
        if (!camRig.firstPerson && Aiming && W.scope && aimT > 0.97f) { SetView(true); scopeFp = true; }
        else if (scopeFp && !(Aiming && W.scope)) { scopeFp = false; SetView(false); }

        // scope sway; Shift holds the breath
        if (Aiming && W.scope && aimT > 0.88f)
        {
            float amp = (holdBreath ? 0.03f : 0.32f) * (1f + fatigue * 1.5f) * player.Unsteady; float t0 = breath, t1 = breath + Time.deltaTime; breath = t1;
            camRig.lookDelta += new Vector2((Mathf.Sin(t1 * 0.9f) - Mathf.Sin(t0 * 0.9f)) * amp, (Mathf.Sin(t1 * 1.4f + 1) - Mathf.Sin(t0 * 1.4f + 1)) * amp * 0.8f);
        }

        vm.launcherLoaded = weapons.Length > 4 && weapons[4].mag > 0;
        // the launcher takes one round: it is loaded again as soon as it has been fired, and only when it is empty
        if (current == 4 && W.mag == 0 && W.reserve > 0 && !reloading && !vm.Busy && Time.time > nextShot) reloadPressed = true;
        if (reloadPressed && !W.melee && !reloading && !vm.Busy && W.mag <= W.magSize && W.reserve > 0 && (current != 4 || W.mag == 0)) StartReload();
        reloadPressed = false;
        if (reloading && Time.time >= reloadEnd)
        {
            if (tacticalReload)
            {
                // one stays in the chamber, the part-used mag goes back in the pouch
                int keep = Mathf.Max(0, W.mag - 1); W.reserve += keep;
                int take = Mathf.Min(W.magSize, W.reserve); W.reserve -= take; W.mag = take + 1;
            }
            else { int take = Mathf.Min(W.magSize, W.reserve); W.reserve -= take; W.mag = take; }
            reloading = false;
        }
        Fatigue();
        RecoilRecovery();
        AimSway();
        if (Aiming || fireHeld || Time.time - LastShotTime < 0.2f || reloading || EnemyAI.All.Exists(e => e && e.SeesPlayer)) vm.combatAt = Time.time;

        bool ready = !reloading && !vm.Busy && Time.time >= nextShot && !player.Sprinting && player.SprintLock <= 0 && player.StanceBusy <= 0 && !player.Vaulting;      // not while getting down, getting up or vaulting
        if (nadeOut)
        {
            // the grenade in the hand (GrenadeThrow: the draw, the pin, held, the release, back to the gun). The left button
            // held: overarm; the right: the underarm lob; let go and it is thrown (a click throws it at once, the pin and all).
            // A weapon key or the wheel before the release puts it away, the pin back in.
            if (current != 2 && switchTo < 0 && !vm.Busy && !gt.Busy) EndNade();                     // put away by a weapon change
            else if (current == 2 || gt.quick)
            {
                gt.Tick(nadeL || fireHeld, nadeR, Time.deltaTime);
                if (gt.Busy || gt.phase == GrenadeThrow.Phase.Hold) nextShot = Mathf.Max(nextShot, Time.time + 0.1f);
                if (gt.WantBack) { gt.WantBack = false; int back = nadeFrom; bool q = quickNade; EndNade(); quickNade = q; switchTo = back; quickBackNade = q; }
            }
            fireHeld = false;
        }        else if (W.melee)
        {
            if ((fireHeld || aimHeld) && !vm.KnifeBusy && Time.time >= nextShot && quickFrom < 0) Knife(aimHeld && !fireHeld);
            fireHeld = false;
        }
        // (over the shoulder the first round waits the one frame the barrel takes to come off the low ready's dip onto the aim
        //  point - fired at once it left the muzzle 2.2 deg off the bore; owner, Dec 2026, the TPS-aim brief)
        else if (fireHeld && ready && !(PlayerBodyPose.ShoulderChanging && !camRig.firstPerson) && !(!camRig.firstPerson && PlayerBodyPose.DroopNow > 0.3f && W.mag > 0))      // (no shot while the rifle is between the shoulders)
        {
            if (W.mag <= 0) { CombatAudio.DryFire(); nextShot = Time.time + 0.3f; if (W.reserve > 0) StartReload(); }
            else { Fire(); nextShot = Time.time + 60f / W.rpm; }
            if (!W.auto) fireHeld = false;
        }

        AimFocus();
        if (Time.time >= nextReticleScan) { nextReticleScan = Time.time + 0.04f; ScanReticleTarget(); }
        hitMarker -= Time.deltaTime;
    }
    bool pendingSlash;

    void ScanReticleTarget()
    {
        reticleTarget = ReticleTarget.Neutral;
        reticleAllyName = "";
        reticleTargetDist = 0f;
        if (!cam || frozen || GameStart.MenuOpen) return;
        var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f));
        float maxR = Mathf.Max(W.range, 160f);
        var hitsAll = Physics.RaycastAll(ray, maxR, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        System.Array.Sort(hitsAll, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hitsAll.Length; i++)
        {
            var h = hitsAll[i];
            if (!h.collider || h.collider.transform.IsChildOf(transform)) continue;
            var enemy = h.collider.GetComponentInParent<EnemyAI>();
            if (enemy)
            {
                if (enemy.IsDead) continue;
                reticleTarget = ReticleTarget.Enemy;
                reticleTargetDist = h.distance;
                return;
            }
            var ally = h.collider.GetComponentInParent<SquadMateAI>();
            if (ally)
            {
                if (ally.IsDown) continue;
                reticleTarget = ReticleTarget.Friendly;
                reticleAllyName = ally.DisplayName;
                reticleTargetDist = h.distance;
                return;
            }
            if (h.collider.isTrigger) continue;
            // Allow crosshair detection through car/building glass so enemies behind windows still highlight red!
            string nm = h.collider.name.ToLowerInvariant();
            if (nm.StartsWith("pane ") || nm.Contains("glass") || nm.Contains("window") || nm.Contains("windshield") || CarDamage.Classify(h) == CarDamage.Glass) continue;
            return; // solid opaque cover/wall blocks line of sight
        }
    }

    // aiming down the sights: focus on what the cross-hair is on, the gun right in front of your eye goes soft
    DepthOfField dof; float focusDist = 30f; bool dofSearched;
    void AimFocus()
    {
        if (!dofSearched)
        {
            // its own small global volume: the scene's profile asset is never written to at run time
            dofSearched = true;
            var vg = new GameObject("Aim focus volume"); vg.transform.SetParent(transform, false);
            var vol = vg.AddComponent<Volume>(); vol.isGlobal = true; vol.priority = 30;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>(); dof = prof.Add<DepthOfField>(true); vol.profile = prof;
            dof.mode.Override(DepthOfFieldMode.Off);
        }
        if (dof == null) return;
        bool on = GraphicsQuality.AdsDofEnabled && camRig.firstPerson && aimT > 0.5f && !W.melee && !(W.scope && aimT > 0.88f);
        if (on)
        {
            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            float target = RayNotSelf(ray.origin, ray.direction, 300f, out var h) ? h.distance : 300f;
            focusDist = Mathf.Lerp(focusDist, target, 1 - Mathf.Exp(-8 * Time.deltaTime));
            dof.mode.Override(DepthOfFieldMode.Bokeh);
            dof.focalLength.Override(22f); dof.aperture.Override(20f);      // (22 mm, from 32: with the rear sight brought to a hand from the eye - 9 Dec 2026 - it had gone to a smear; now a little sharper than it was at the old distance)
            dof.focusDistance.Override(Mathf.Max(1f, focusDist));
        }
        else if (dof.mode.value != DepthOfFieldMode.Off) dof.mode.Override(DepthOfFieldMode.Off);
    }

    // the PKM's three sights: iron sights give no magnification and the widest view; the holographic window a
    // little closer; the red-dot tube is the one for longer shots
    float AimFov => current == 3 ? (Acog ? 7f : HeroRoster.PkmOptic == 0 ? 54f : HeroRoster.PkmOptic == 1 ? 50f : 45f)
                  : current == 0 && GunFactory.RifleOpt > 0 ? (GunFactory.RifleOpt == 3 ? 7f : GunFactory.RifleOpt == 1 ? 50f : 45f) : W.aimFov;     // the rifle's optics: the same as on the machine gun
    /// <summary>The sight in use on the gun in the hands: the machine gun's or the rifle's (0 its own sights).</summary>
    int OpticNow => current == 3 ? HeroRoster.PkmOptic : current == 0 ? GunFactory.RifleOpt : 0;
    bool RifleAcog => current == 0 && GunFactory.RifleOpt == 3;     // the 4x sight: a 7 degree field
    /// <summary>Any of the 5 GPMGs with its 4x prismatic sight mounted.</summary>
    bool Acog => current == 3 && HeroRoster.PkmOptic == 3;
    bool tacticalReload;
    public bool LastReloadTactical => tacticalReload;
    // timed from the AK video the owner gave: about 3.5 s with the magazine empty (racking included), nearer
    // 4.5 s when the part-used magazine is kept and stowed
    /// <summary>How long the reload under way takes (the body's reload clip is fitted to it).</summary>
    public float ReloadDuration { get; private set; } = 3f;
    public float ReloadLen(bool tactical) => W.reloadTime * (tactical ? 1.3f : 0.97f);
    void StartReload()
    {
        tacticalReload = W.mag > 0 && current != 3;                 // rounds left: tactical; empty: emergency (a belt gun's box is simply changed)
        float t = ReloadLen(tacticalReload);
        reloading = true; reloadEnd = Time.time + t; ReloadDuration = t; vm.Reload(VmSlot(current), t, tacticalReload);
    }

    // ---------- the shooter's body ----------
    // fatigue builds while sprinting and fades when you stop: a racing heart shakes the sights
    float fatigue, swayT;
    public float FatigueLevel => fatigue;
    // and it never sits below what the run has taken out of him (PlayerController.Stamina)
    void Fatigue() => fatigue = Mathf.Max(Mathf.Clamp01(fatigue + (player.Sprinting ? Time.deltaTime / 6f : -Time.deltaTime / 9f)), (1f - player.Stamina) * 0.8f);

    // sights drift with breathing and heartbeat when aiming (scope sway is handled separately)
    void AimSway()
    {
        if (!Aiming || W.melee || W.scope || aimT < 0.5f) return;
        float moving = Mathf.Clamp01(player.Speed / PlayerController.JogSpeed);
        float amp = (0.05f + fatigue * 0.3f + moving * 0.12f) * player.Unsteady * ((TryGetComponent<TacticalMechanics>(out var tmSw) && tmSw.IsMounted) ? 0.15f : 1f);     // rested on cover: hardly any drift
        float t0 = swayT, t1 = swayT + Time.deltaTime; swayT = t1;
        float beat(float t) => Mathf.Pow(Mathf.Max(0, Mathf.Sin(t * (5f + fatigue * 5f))), 8) * fatigue * 0.6f;
        float nx(float t) => Mathf.Sin(t * 0.7f) * 0.6f + Mathf.Sin(t * 1.9f + 1.3f) * 0.4f;
        float ny(float t) => Mathf.Sin(t * 1.1f + 0.4f) * 0.7f + beat(t);
        camRig.lookDelta += new Vector2(nx(t1) - nx(t0), ny(t1) - ny(t0)) * amp;
    }

    // ---------- recoil: the AK climbs, pulls right and wanders; the shooter brings it back down ----------
    int burstCount; float lastShotT; Vector2 recoilDebt;
    void Kick()
    {
        if (Time.time - lastShotT > 0.35f) burstCount = 0;
        burstCount++; lastShotT = Time.time;
        float mountMul = (TryGetComponent<TacticalMechanics>(out var tmRec) && tmRec.IsMounted) ? 0.38f : 1f;
        float mult = (Aiming ? 0.6f : 1f) * mountMul * Mathf.Lerp(1f, player.Unsteady, 0.8f) * (1f + fatigue * 0.25f);
        Vector2 k;
        if (W.scope) k = new Vector2(Random.Range(-0.3f, 0.3f), 2.4f);
        else
        {
            float v = burstCount == 1 ? 0.32f : 0.5f + Mathf.Min(burstCount, 8) * 0.03f;
            float h = burstCount < 5 ? 0.12f : Mathf.Sin(burstCount * 0.9f) * 0.35f;
            k = new Vector2(h + Random.Range(-0.1f, 0.1f), v);
        }
        // PKM: from the shoulder a long burst walks off the target - short bursts of three to five; lying behind it
        // on the bipod it hardly moves
        if (current == 3) k *= player.prone && !player.Urban ? 0.35f : 0.8f + Mathf.Clamp(burstCount - 5, 0, 20) * 0.045f;
        // Authentic per-GPMG recoil scaling (5.56 M249 softest; HK MG5 & heavy-barrel PKP/M240B tighter than PKM)
        if (current == 3) k *= builtMg == 1 ? 0.55f : builtMg == 2 ? 0.80f : builtMg == 4 ? 0.86f : builtMg == 3 ? 0.90f : 1.0f;
        k *= mult;
        camRig.lookDelta += k; recoilDebt += k * 0.7f;               // 70% of it is pulled back down
    }
    void RecoilRecovery()
    {
        if (Time.time - lastShotT < 0.09f || recoilDebt.sqrMagnitude < 1e-5f) return;
        var rec = recoilDebt * (1 - Mathf.Exp(-9f * Time.deltaTime));
        camRig.lookDelta -= rec; recoilDebt -= rec;
    }

    void ReadInput()
    {
        var m = Mouse.current; var k = Keyboard.current; var g = Gamepad.current;
        bool locked = Cursor.lockState == CursorLockMode.Locked;
        bool autoFire = W.auto;
        fireHeld = (m != null && locked && (autoFire ? m.leftButton.isPressed : m.leftButton.wasPressedThisFrame)) || (g != null && (autoFire ? g.rightTrigger.isPressed : g.rightTrigger.wasPressedThisFrame));
        aimHeld = W.melee ? (m != null && locked && m.rightButton.wasPressedThisFrame) || (g != null && g.leftTrigger.wasPressedThisFrame)
                          : (m != null && m.rightButton.isPressed) || (g != null && g.leftTrigger.isPressed);
        reloadPressed = (k != null && k.rKey.wasPressedThisFrame) || (g != null && g.buttonWest.wasPressedThisFrame);
        nadeL = (m != null && locked && m.leftButton.isPressed) || (g != null && g.rightTrigger.isPressed);         // the grenade: held, not clicked
        nadeR = (m != null && locked && m.rightButton.isPressed) || (g != null && g.leftTrigger.isPressed);
        inspectPressed = (k != null && k.iKey.wasPressedThisFrame) || (g != null && g.dpad.up.wasPressedThisFrame);      // I: look the rifle over
        // 1 the rifle, 2 the machine gun (2 again: the sniper rifle, if that is what he carries), 3 the RPG-7,
        // 4 the grenades; F the knife; B the next sight on the machine gun. The wheel goes round the same order.
        if (k != null && k.digit1Key.wasPressedThisFrame) SelectSlot(0);
        if (k != null && k.digit2Key.wasPressedThisFrame) SelectSlot(current == 3 && !nadeOut && HeroRoster.Carries(1) ? 1 : 3);
        if (k != null && k.digit3Key.wasPressedThisFrame) SelectSlot(4);
        if (k != null && k.digit4Key.wasPressedThisFrame) SelectSlot(Nade);
        // B at cover rests the gun on it (TacticalMechanics); the sight changes with B only away from cover
        if (k != null && k.bKey.wasPressedThisFrame && current == 3 && !(TryGetComponent<TacticalMechanics>(out var tmB) && (tmB.CanMount || tmB.IsMounted))) cycleOptic = true;
        if (g != null && g.buttonNorth.wasPressedThisFrame) SelectSlot(NextCarried(1));
        if (m != null && Mathf.Abs(m.scroll.ReadValue().y) > 0.1f) SelectSlot(NextCarried(m.scroll.ReadValue().y < 0 ? 1 : -1));
        bool atClosedDoor = BuildingDoor.Nearest(transform.position, 2.2f) is { IsOpen: false };
        quickKnife = (!atClosedDoor && k != null && k.fKey.wasPressedThisFrame) || (g != null && g.rightStickButton.wasPressedThisFrame);
        toggleView = k != null && k.vKey.wasPressedThisFrame;
        holdBreath = k != null && k.leftShiftKey.isPressed;
        if (k != null && k.xKey.wasPressedThisFrame) supportShoulder = !supportShoulder;
    }

    public static Vector3 ShotFrom, ShotLine; public static int ShotAt = -1;
    // The one aim point over the shoulder (owner, Dec 2026, the TPS-aim brief): what the middle of the screen is on, him left
    // out, never nearer than 3 m from the camera nor than 0.3 m past the muzzle (0.75 left a long rifle 1.9 deg off looking down at the ground 4 m off). PlayerBodyPose lays the barrel on it and
    // Fire sends the round there from the muzzle, so the tracer leaves the gun and ends under the crosshair.
    public const float MinAimDist = 3f;
    public bool TpsAimRay(out Vector3 origin, out Vector3 dir, out float dist)
    {
        origin = dir = default; dist = 0f;
        if (!cam || !camRig || camRig.firstPerson) return false;
        var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f)); origin = ray.origin; dir = ray.direction;
        float range = Mathf.Max(50f, W.range);
        dist = RayNotSelf(origin, dir, range, out var h) ? h.distance : range;
        var g = handGun[VmSlot(current)]; var m = g ? GunFactory.Find(g, "Muzzle") : null;
        float past = m ? Vector3.Dot(m.position - origin, dir) + 0.3f : 0f;
        dist = Mathf.Max(dist, MinAimDist, past);
        return true;
    }
    // where the crosshair points, from the camera
    Vector3 AimPoint(out bool hitSomething)
    {
        var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f));
        hitSomething = RayNotSelf(ray.origin, ray.direction, W.range, out var h);
        return hitSomething ? h.point : ray.origin + ray.direction * W.range;
    }

    void Fire()
    {
        W.mag--; LastShotTime = Time.time; StageStats.Shot(); LastShotHeard = Quiet ? 14f : 45f;
        var origin = cam.transform.position; var ct = cam.transform;
        var aimDir = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f)).direction;
        // the bore is 6.5 cm under the sight line and the rifle is zeroed (AK 100 m, sniper 200 m): close up the
        // round hits a little low, at the zero right on, beyond it drops
        float v = W.muzzleVelocity > 0 ? W.muzzleVelocity : 715f, zero = W.scope ? 200f : 100f;
        var start = origin - ct.up * 0.065f;
        var dir = ((origin + aimDir * zero) - start).normalized;
        // over the shoulder the round leaves the muzzle, not the camera a metre behind him (that camera saw over an edge the
        // rifle was still behind), and meets the reticle's line where it hits, never nearer than 3.5 m past the muzzle
        if (!camRig.firstPerson)
        {
            var mz = Muzzle(); var body = transform.position + Vector3.up * 1.35f;
            // (to the shared aim point: it was 3.5 m past the muzzle at the nearest, and looking down at the ground 4 m off the
            // round went 5-7 deg past the crosshair)
            if (!TpsAimRay(out _, out _, out var conv)) conv = Mathf.Max(zero, Vector3.Dot(mz - origin, aimDir) + 3.5f);
            start = mz; dir = ((origin + aimDir * conv) - mz).normalized;
            // the muzzle through a wall he stands against: the round meets the wall
            if (RayNotSelf(body, mz - body, Vector3.Distance(body, mz), out var wh)) start = wh.point - (mz - body).normalized * 0.03f;
        }
        ShotFrom = start; ShotLine = dir; ShotAt = Time.frameCount;      // (for the aim probe: the round's own line, before the zero's lift and the spread)
        float tz = zero / v; float lift = Mathf.Atan2(0.5f * 9.81f * tz * tz, zero) * Mathf.Rad2Deg;
        dir = Quaternion.AngleAxis(-lift, ct.right) * dir;
        // spread: a still, aimed first round goes where the sights are; moving, firing long bursts, a racing
        // heart and hip firing open it up
        if (Time.time - lastShotT > 0.35f) burstCount = 0;          // a new burst: the last one's spread is gone
        float moving = Mathf.Clamp(player.Speed / PlayerController.JogSpeed, 0, 2);
        float spread = Aiming ? W.aimSpread * (1 + moving * 3f) : W.spread * (1 + moving * 0.6f);
        spread *= (1 + fatigue * 0.8f) * player.Unsteady * ((TryGetComponent<TacticalMechanics>(out var tmSpr) && tmSpr.IsMounted) ? 0.4f : 1f);
        spread += Mathf.Min(1.2f, Mathf.Max(0, burstCount) * (Aiming ? 0.05f : 0.12f));
        if (current == 3 && player.prone && !player.Urban) spread *= 0.45f;          // on the bipod (not rolled on his side)
        if (burstCount == 0 && moving < 0.1f) spread *= 0.4f;
        dir = Quaternion.AngleAxis(Random.Range(-spread, spread), ct.up) * Quaternion.AngleAxis(Random.Range(-spread, spread), ct.right) * dir;

        // RPG-7 Rocket Launcher (slot 4): fires an explosive rocket projectile with smoke trail & 9.5 m blast radius
        if (current == 4)
        {
            var muzzleR = Muzzle();
            CombatFx.Muzzle(muzzleR, dir, true, true);
            WarAudio.RpgLaunch(muzzleR, true);           // the booster, the backblast, the sustainer (there was a grenade blast at the muzzle here)
            Kick();
            vm.Fire(VmSlot(current), Aiming);
            Backblast(dir);
            SpawnRocket(muzzleR + dir * 0.45f, dir);
            RocketsFired++;
            lastShot = "RPG-7";
            return;
        }

        bool heavyRound = W.scope || (current == 3 && builtMg != 1); // Sniper & 7.62 GPMGs (PKM/PKP/HK MG5/M240B) punch harder through glass & vehicles
        var muzzle = Muzzle();
        if (camRig.firstPerson && vm) muzzle = vm.AsWorldSees(muzzle);      // (the gun is drawn by its own camera: the tracer and the flame start where the muzzle is SEEN)
        bool hit = Ballistic(start, dir * v, out var h);

        if (!(W.scope && Aiming)) CombatFx.Tracer(muzzle, hit ? h.point : origin + dir * 200, true, heavyRound);
        bool quiet = Quiet;                                                  // the SVD or the rifle with its suppressor: no flame at the muzzle, a muffled report
        if (!quiet) CombatFx.Muzzle(muzzle, dir, heavyRound, true);
        CombatAudio.Shot(current == 3 ? (quiet ? CombatAudio.RifleQuiet : builtMg == 1 ? CombatAudio.Saw : CombatAudio.Pkm) : W.scope ? (quiet ? CombatAudio.SvdQuiet : CombatAudio.Svd) : heavyRound ? CombatAudio.Heavy : current == 0 && quiet ? CombatAudio.RifleQuiet : CombatAudio.Ak, muzzle, true);
        Kick();
        vm.Fire(VmSlot(current), Aiming);
        if (current == 0) Shell(0); else if (current == 3) Shell(ViewModel.PKM);

        // Multi-pass hit resolution: bullets penetrate car glass & building windows to strike car interiors (seats/dashboard/wheel) AND enemies standing behind the glass!
        if (hit)
        {
            float dmg = W.damage;
            Collider skipCarBody = null;
            RaycastHit curH = h;
            for (int pass = 0; pass < 3; pass++)
            {
                var d = curH.collider.GetComponentInParent<Damageable>();
                int car = CarDamage.None;
                if (d)
                {
                    float prevHp = d.health;
                    d.Hit(dmg, curH.point, dir);
                    hitKill = prevHp > 0f && d.health <= 0f;
                    hitMarker = hitKill ? 0.34f : 0.22f;
                    hits++;
                    break;
                }
                car = CarDamage.Hit(curH, dir, heavyRound);
                if (car == CarDamage.None) Hole(curH);
                if (car != CarDamage.Glass && car != CarDamage.Lamp) CombatFx.Impact(curH, dir, heavyRound);

                // Penetrate glass (car or building window) or thin interior upholstery to hit what lies behind!
                if (car == CarDamage.Glass || car == CarDamage.Interior)
                {
                    if (car == CarDamage.Glass) skipCarBody = curH.collider;
                    dmg *= 0.85f;
                    Vector3 nextO = curH.point + dir * (car == CarDamage.Glass ? 0.08f : 0.20f);
                    if (!RayNotSelfSkip(nextO, dir, 140f, skipCarBody, out curH)) break;
                    continue;
                }
                break;
            }
        }
        lastShot = hit ? $"{(h.collider.GetComponentInParent<Damageable>() ? "TARGET " : "")}{h.distance:F0} m" : "miss";
    }
    string lastShot = "";

    bool RayNotSelfSkip(Vector3 o, Vector3 d, float range, Collider skip, out RaycastHit best)
    {
        best = default; float bd = float.MaxValue; bool any = false;
        foreach (var h in Physics.RaycastAll(o, d, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (h.distance < bd && h.collider != skip && !h.collider.transform.IsChildOf(transform)) { bd = h.distance; best = h; any = true; }
        return any;
    }

    public static int RocketsFired;
    void SpawnRocket(Vector3 at, Vector3 dir)
    {
        var go = new GameObject("RPG_Rocket"); go.layer = 2;
        go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir));
        RpgModel.Round(go.transform, false);
        var lt = go.AddComponent<Light>(); lt.type = LightType.Point; lt.color = new Color(1f, 0.65f, 0.25f); lt.range = 10f; lt.intensity = Rp.Light(3500f, 4f);
        go.AddComponent<RpgRocket>().Init(dir, transform);
    }

    // What comes out of the back of the tube: a jet of flame and gas thirty metres long. Anyone close behind the
    // firer is hit by it; fired with a wall right behind him, it comes back off the wall on to the firer himself.
    void Backblast(Vector3 dir)
    {
        var rear = cam.transform.position - dir * 0.75f - cam.transform.up * 0.1f;
        CombatFx.Muzzle(rear, -dir, true, true); CombatFx.Muzzle(rear - dir * 1.2f, -dir, true, true);
        CombatFx.Shake(1.4f, 0.35f);
        for (int i = EnemyAI.All.Count - 1; i >= 0; i--)
        {
            var e = EnemyAI.All[i]; if (!e || e.IsDead) continue;
            var to = e.transform.position + Vector3.up - rear; float d = to.magnitude;
            if (d < 10f && Vector3.Dot(to / Mathf.Max(d, 0.01f), -dir) > 0.82f) e.Hit(Mathf.Lerp(160f, 30f, d / 10f), e.transform.position + Vector3.up, -dir);
        }
        if (RayNotSelf(rear, -dir, 2.6f, out var wall))
        {
            var ph = GetComponent<PlayerHealth>(); if (ph) ph.Damage(Mathf.Lerp(28f, 8f, wall.distance / 2.6f), wall.point);
            CombatFx.Impact(wall, -dir, true);
            TacticalHud.PostRadio(Loc.T("الفرقة", "SQUAD"), Loc.T("لا ترمِ القاذف وظهرك إلى جدار! اللهب يرتدّ عليك!", "Never fire the launcher with a wall behind you! The backblast comes back!"), 1f);
        }
    }

    // ---------- knife ----------
    // Which attack: decided by what is in front and where the eyes are, with chance in it so two attacks in
    // a row are not the same. Quick (fire): cuts. Committed (aim button): thrusts and reverse-grip stabs.
    //   a man standing close in front       cut across, or a downward diagonal cut; committed: straight thrust
    //   looking down / a man kneeling, low  downward cut; committed: reverse grip, overhand stab down
    //   someone at the side of the view     backhand rip in the reverse grip
    int lastKnife = -1;
    void Knife(bool heavy)
    {
        var ct = cam.transform; bool low = camRig.pitch > 18f, side = false;
        EnemyAI near = null; float nd = 3f;
        foreach (var e in EnemyAI.All)
        {
            if (!e || e.IsDead) continue;
            var to = e.transform.position + Vector3.up - ct.position; float d = to.magnitude;
            if (d < nd && Vector3.Dot(to / d, ct.forward) > 0.2f) { nd = d; near = e; }
        }
        if (near)
        {
            low |= near.Crouched;
            var to = Vector3.ProjectOnPlane(near.transform.position - ct.position, Vector3.up).normalized;
            side = Vector3.Dot(to, ct.right) < -0.45f;                  // off to the support side: the backhand reaches him
        }
        float r = Random.value; int kind; float kSide = 0, kSize = 1;
        if (heavy)
        {
            // committed: reverse-grip stab down on a low target, a backhand rip to the side, otherwise a driven thrust
            kind = low ? (r < 0.8f ? ViewModel.StabDown : ViewModel.Thrust) : side ? (r < 0.6f ? ViewModel.RipBack : ViewModel.Thrust) : (r < 0.6f ? ViewModel.Thrust : r < 0.85f ? ViewModel.StabDown : ViewModel.RipBack);
            if (kind == lastKnife && Random.value < 0.6f) kind = kind == ViewModel.Thrust ? ViewModel.StabDown : ViewModel.Thrust;
            combo = 3;
        }
        else
        {
            // Quick attacks run as the two basic combinations (Kali): angle 1, angle 2, forehand thrust - or
            // angle 2, angle 1, backhand thrust. The cuts come large (full chamber) or short, mixed, so the
            // rhythm is never the same twice; the thrust is a jab, straight in and out. Leave it a moment and
            // the next attack starts a new combination.
            if (combo >= 3 || Time.time - lastKnifeAt > 0.95f) { combo = 0; comboBack = Random.value < 0.5f; }
            float first = comboBack ? -1 : 1;
            if (combo == 0) { kind = ViewModel.CutDown; kSide = first; }
            else if (combo == 1) { kind = ViewModel.CutDown; kSide = -first; }
            else { kind = ViewModel.Thrust; kSide = first; }
            kSize = combo < 2 ? (Random.value < 0.5f ? 1f : 0.6f) : 0.85f;
            combo++;
        }
        // what he knows (owner, 10 Dec 2026): the reverse-grip stab down and the backhand rip are the main hero's; the other
        // heroes slash, cut down and stab (CharacterRoster.KnowsKnife) - the stab in place of the one, the slash of the other
        if (!CharacterRoster.KnowsKnife(kind)) { kind = kind == ViewModel.StabDown ? ViewModel.Thrust : ViewModel.CutAcross; if (kSide == 0) kSide = 1; }
        KnifeGated = !CharacterRoster.HasFullClips;
        if (forceKnife >= 0) { kind = forceKnife; forceKnife = -1; kSide = 0; kSize = 1; }
        lastKnife = kind; lastKnifeAt = Time.time; LastKnifeSide = kSide; LastKnifeSize = kSize;
        vm.KnifeAttack(kind, kSide, kSize);
        nextShot = Time.time + ViewModel.KnifeTime(kind, kSize) + 0.03f;
    }
    int combo = 3; bool comboBack; float lastKnifeAt = -9;
    /// <summary>For the tests: the last knife attack was chosen from the three a hero other than the main one knows.</summary>
    public bool KnifeGated { get; private set; }
    public int LastKnifeKind => lastKnife;
    public float LastKnifeSide { get; private set; }
    public float LastKnifeSize { get; private set; } = 1;
    [HideInInspector] public int forceKnife = -1;          // the test asks for one attack by name

    void MeleeHit(bool heavy)
    {
        var o = cam.transform.position; var f = cam.transform.forward;
        RaycastHit best = default; float bd = float.MaxValue; bool any = false;
        foreach (var h in Physics.SphereCastAll(o, 0.28f, f, weapons[2].range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform) || h.distance <= 0) continue;
            if (h.distance < bd) { bd = h.distance; best = h; any = true; }
        }
        if (!any) { lastShot = "knife: miss"; return; }
        var d = best.collider.GetComponentInParent<Damageable>();
        if (d) { d.Hit(weapons[2].damage * (heavy ? 1.5f : 1f), best.point, f); hitMarker = 0.3f; hits++; knifeHits++; CombatAudio.KnifeHit(d is EnemyAI, best.point); lastShot = "knife: TARGET"; }
        else { CombatAudio.KnifeHit(false, best.point); CombatFx.Impact(best, f, false, true); lastShot = "knife: wall"; }
        camRig.lookDelta += new Vector2(heavy ? 0 : 0.6f * (Random.value - 0.5f), 0.5f);
    }
    public int knifeHits;

    void OnVmSound(string s) => CombatAudio.Reload(s);     // "magout", "magin", "boltback", "boltfwd", "swish"

    // a spent case flies out of the ejection port — a collider-free kinematic arc (SpentCase) so it NEVER collides with the
    // CharacterController. (15 Dec 2026, owner's casing brief, corrected) each gun its own calibre's case, rifles and machine
    // guns alike (all threw the same 39 mm case); the MG5's cases go DOWN (they went right) and the M249's down and to the
    // right, as the guns throw them; the M249, MG5 and M240B throw a belt link to the right with every round
    void Shell(int w)
    {
        bool mg = w == ViewModel.PKM;
        int cal = mg ? GunFactory.MgCalibre(builtMg) : w == ViewModel.Sniper ? GunFactory.Cal762x54R : GunFactory.RifleCalibre(GunFactory.Rifle);
        var ct = cam.transform;
        var port = camRig.firstPerson ? vm.EjectPos(w) : (handGun[w] ? (GunFactory.Find(handGun[w], "Eject")?.position ?? Muzzle()) : Muzzle());
        var at = port;
        // (8 Dec 2026) in first person the port is a hand's breadth from the eye: a case seen there fills a quarter of the
        // screen. It is let out where it has already flown clear of the port - out to the side and a little ahead (at 2-3 m/s
        // that is the first 60 ms of its flight, which a real eye does not catch either)
        // the ejection: PKM / PKP to the LEFT; M249 down and right; MG5 and M240B DOWN; the rifles to the right
        int ejSide = mg ? (builtMg == 2 ? 0 : GunFactory.GpmgInfo(builtMg).ejectSide) : 1;
        float down = mg && builtMg == 1 ? 0.75f : 0f;
        Vector3 ejOut = ejSide == 0 ? (-ct.up * 0.85f + ct.right * 0.25f) : (ct.right * ejSide - ct.up * down).normalized;
        if (camRig.firstPerson) at = vm.AsWorldSees(at) + ejOut * 0.13f + ct.forward * 0.12f - ct.up * 0.02f;
        Vector3 ejVel = ejSide == 0
            ? (cc.velocity - ct.up * Random.Range(1.4f, 2.2f) + ct.right * Random.Range(-0.35f, 0.55f) + ct.forward * Random.Range(0.2f, 0.5f))
            : (cc.velocity + ct.right * Random.Range(1.6f, 2.6f) * ejSide * (1f - down * 0.4f) + ct.up * (Random.Range(0.7f, 1.2f) - down * 2.2f) + ct.forward * Random.Range(0.25f, 0.6f));
        var sh = SpentCase.Throw(cal, false, at, ct.rotation * Quaternion.Euler(0, 90 + Random.Range(-20, 20), 0), ejVel, Random.insideUnitSphere * 720f, transform);
        CombatFx.ShellSmoke(sh.transform);
        if (mg && GunFactory.MgThrowsLinks(builtMg))
        {
            // the link: out of the chute on the right of the feed tray, a little ahead of and over the case port
            var la = port + ct.right * 0.045f + ct.up * 0.035f;
            if (camRig.firstPerson) la = vm.AsWorldSees(la) + ct.right * 0.12f + ct.forward * 0.12f;
            var lv = cc.velocity + ct.right * Random.Range(1.0f, 1.7f) + ct.up * Random.Range(0.15f, 0.45f) + ct.forward * Random.Range(0.1f, 0.3f);
            SpentCase.Throw(cal, true, la, ct.rotation * Quaternion.Euler(Random.Range(-15, 15), 90, 0), lv, Random.insideUnitSphere * 540f, transform);
        }
    }

    // sniper round: step through the flight with gravity
    bool Ballistic(Vector3 pos, Vector3 vel, out RaycastHit hit)
    {
        const float dt = 0.01f; float travelled = 0;
        while (travelled < W.range)
        {
            var next = pos + vel * dt; vel += Physics.gravity * dt;
            var seg = next - pos;
            if (RayNotSelf(pos, seg.normalized, seg.magnitude, out hit))
            { hit.distance += travelled; return true; }
            travelled += seg.magnitude; pos = next;
        }
        hit = default; return false;
    }

    // first hit that isn't the soldier himself
    bool RayNotSelf(Vector3 o, Vector3 d, float range, out RaycastHit best)
    {
        best = default; float bd = float.MaxValue; bool any = false;
        foreach (var h in Physics.RaycastAll(o, d, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (h.distance < bd && !h.collider.transform.IsChildOf(transform)) { bd = h.distance; best = h; any = true; }
        return any;
    }

    public int hits;

    void Hole(RaycastHit h)
    {
        GameObject q;
        if (holes.Count >= 120) q = holes.Dequeue();
        else
        {
            q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "Bullet hole"; q.layer = 2;
            Destroy(q.GetComponent<Collider>());
            var r = q.GetComponent<Renderer>(); r.sharedMaterial = holeMat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        }
        q.transform.SetPositionAndRotation(h.point + h.normal * 0.01f, Quaternion.LookRotation(-h.normal) * Quaternion.Euler(0, 0, Random.Range(0, 360)));
        q.transform.localScale = Vector3.one * Random.Range(0.06f, 0.11f) * (W.scope ? 1.6f : 1f);
        q.transform.SetParent(h.collider.transform, true);
        holes.Enqueue(q);
    }

    public Vector3 Muzzle()
    {
        if (camRig.firstPerson) return vm.MuzzlePos;
        var g = handGun[VmSlot(current)]; var m = g ? GunFactory.Find(g, "Muzzle") : null;
        return m ? m.position : transform.position + Vector3.up * 1.4f;
    }

    // third person: lean the chest with the camera pitch
    // Swimming: the rifle is swung round onto his back on its sling, muzzle up over the left shoulder, and
    // comes back into his hands when he finds his feet.
    bool slung; Transform slingParent; Vector3 slingPos; Quaternion slingRot;
    public bool RifleSlung => slung;
    void Sling(bool on)
    {
        int s = VmSlot(current);
        var g = s == 0 ? rifle : s == 1 ? sniper : s == 3 ? launcher : s == 4 ? pkm : knife;
        if (on == slung || !g || !chest) return;
        if (on)
        {
            slingParent = g.parent; slingPos = g.localPosition; slingRot = g.localRotation; slingGun = g;
            var up = transform.up * 0.92f - transform.right * 0.38f;
            g.SetPositionAndRotation(chest.position - transform.forward * 0.155f + transform.up * 0.02f + transform.right * 0.06f - up.normalized * 0.28f, Quaternion.LookRotation(up, -transform.forward));
            g.SetParent(chest, true);
        }
        else if (slingGun) { slingGun.SetParent(slingParent, false); slingGun.localPosition = slingPos; slingGun.localRotation = slingRot; }
        slung = on;
    }
    Transform slingGun;

    void LateUpdate()
    {
        if (player.Swimming != slung) Sling(player.Swimming);
        if (vm) vm.SetMagRounds(weapons[0].mag);              // (15 Dec 2026) the rounds left, seen in the rifle's magazine
        if (vm && weapons.Length > 3) vm.SetBeltRounds(weapons[3].mag);      // ... and on the machine gun's belt (MgBelt)
        LateRocketPack();
        if (chest && !camRig.firstPerson)
        {
            chest.rotation = Quaternion.AngleAxis(camRig.pitch * 0.55f, transform.right) * chest.rotation;
            chest.rotation = Quaternion.AngleAxis(-player.Lean * 18f, transform.forward) * chest.rotation;
        }
    }

    void ShowWeapon()
    {
        int s = VmSlot(current);
        // the ones he carries and is not holding stay on him (BodyGear puts them on his back and his vest)
        if (rifle) rifle.gameObject.SetActive(s == 0 || BodyGear.OnHim(0));
        if (sniper) sniper.gameObject.SetActive(s == 1 || BodyGear.OnHim(1));
        if (knife) knife.gameObject.SetActive(true);
        if (launcher) launcher.gameObject.SetActive(s == 3 || BodyGear.OnHim(3));
        if (pkm) pkm.gameObject.SetActive(s == 4 || BodyGear.OnHim(4));
    }

    // (sounds: CombatAudio.cs; dust, tracers, flash: CombatFx.cs)

    // scope picture: clear circle, black outside with a soft dark rim
    // The M249's 4x sight (a generic prismatic 4x32): a lit red chevron at the point of aim (brighter over an enemy);
    // under it a post with the drop marks for 400 to 800 m, each as wide as a man's shoulders at that range; thin
    // black lines out to the edge left, right and above. m: pixels per mil.
    void Sight4x(float cx, float cy, float h, float m)
    {
        float th = Mathf.Max(1.4f, h * 0.0019f);
        var ink = new Color(0.02f, 0.02f, 0.02f, 0.95f);
        void Line(Vector2 a, Vector2 b, float t)
        {
            var d = b - a; float len = d.magnitude; if (len < 0.5f) return;
            var keep = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            GUI.DrawTexture(new Rect(a.x, a.y - t * 0.5f, len, t), Texture2D.whiteTexture);
            GUI.matrix = keep;
        }
        Vector2 P(float x, float y) => new Vector2(cx + x * m, cy + y * m);
        bool on = reticleTarget == ReticleTarget.Enemy;
        GUI.color = on ? new Color(1f, 0.16f, 0.10f, 1f) : new Color(0.92f, 0.20f, 0.14f, 0.95f);
        Line(P(-1.0f, 1.25f), P(0, 0), th * 1.7f); Line(P(0, 0), P(1.0f, 1.25f), th * 1.7f);
        GUI.color = ink;
        Line(P(0, 1.9f), P(0, 15.5f), th);
        float[] at = { 3.3f, 5.2f, 7.4f, 10.0f, 13.2f }, half = { 1.20f, 0.96f, 0.80f, 0.69f, 0.60f };
        for (int k = 0; k < at.Length; k++) Line(P(-half[k], at[k]), P(half[k], at[k]), th);
        Line(P(-60f, 0), P(-3.5f, 0), th * 0.8f); Line(P(3.5f, 0), P(60f, 0), th * 0.8f); Line(P(0, -60f), P(0, -3.5f), th * 0.8f);
        GUI.color = Color.white;
    }

    // The PSO-1 reticle as the owner's reference draws it (thousandths of 1/6000 of a turn, m pixels each; +y down):
    //   the aiming chevron at the point of aim; two smaller chevrons under it at 2.9 and 5.9 and the post, its
    //     arrow head at 8.6 and its shaft down to 20 - the holds for 1100, 1200 and 1300 m;
    //   the windage scale level with the point: open 2.5 either side of it, fine ticks UP every thousandth from
    //     3 to 9, tall ones at the inner end and at 10, "10" UNDER the line; then the line runs on to 22 with ticks
    //     DOWN at 16 and at its end;
    //   the range-finder at the lower left: its base 13 under the line from -17.8 to -5.5; the dashed curve over it at
    //     1.7 m / range (a man of 1.7 standing on the line: the top of his head touches the curve at his range), 1000 m
    //     at the left where it is lowest, 200 m at the right where it is highest, with a hook; the figures 10 8 6 4 2
    //     sitting on the curve, "1.7" by its top.
    // Black etching by day; at night (the lamp on) red. The main chevron turns red over an enemy (the game's aid).
    static GUIStyle psoNum;
    void Pso1(float cx, float cy, float h, float m)
    {
        float th = Mathf.Max(1.6f, h * 0.0022f);
        bool lamp = TimeOfDay.Current == TimeOfDay.Night || TimeOfDay.Current == TimeOfDay.Fajr;
        var ink = lamp ? new Color(0.93f, 0.14f, 0.09f, 0.95f) : new Color(0.02f, 0.02f, 0.02f, 0.96f);
        void Line(Vector2 a, Vector2 b, float t)
        {
            var d = b - a; float len = d.magnitude; if (len < 0.5f) return;
            var keep = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            GUI.DrawTexture(new Rect(a.x, a.y - t * 0.5f, len, t), Texture2D.whiteTexture);
            GUI.matrix = keep;
        }
        Vector2 P(float x, float y) => new Vector2(cx + x * m, cy + y * m);
        void Chevron(float y, float half, float tall, float t) { Line(P(-half, y + tall), P(0, y), t); Line(P(0, y), P(half, y + tall), t); }
        void Label(float x, float y, string txt, float size)
        {
            int fs = Mathf.RoundToInt(Mathf.Max(9f, m * size));
            if (psoNum == null) psoNum = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, padding = new RectOffset(0, 0, 0, 0) };
            psoNum.fontSize = fs; psoNum.normal.textColor = ink;
            GUI.Label(new Rect(cx + x * m - m * 3f, cy + y * m - m * 1.5f, m * 6f, m * 3f), txt, psoNum);
        }
        // the chevrons and the post
        GUI.color = reticleTarget == ReticleTarget.Enemy ? new Color(0.95f, 0.12f, 0.08f, 1f) : ink;
        Chevron(0f, 0.7f, 1.4f, th * 1.25f);
        GUI.color = ink;
        foreach (float y in new[] { 2.9f, 5.9f }) Chevron(y, 0.6f, 1.2f, th);
        Chevron(8.6f, 0.6f, 1.2f, th); Line(P(0, 8.6f), P(0, 20f), th);
        // the windage scale
        foreach (int sg in new[] { -1, 1 })
        {
            Line(P(sg * 2.5f, 0), P(sg * 22f, 0), th);
            for (int k = 3; k <= 9; k++) Line(P(sg * k, 0), P(sg * k, -0.55f), th * 0.85f);
            foreach (float k in new[] { 2.5f, 10f }) Line(P(sg * k, 0), P(sg * k, -1.1f), th * 0.85f);
            foreach (float k in new[] { 16f, 22f }) Line(P(sg * k, 0), P(sg * k, 0.9f), th * 0.85f);
            Label(sg * 10f, 3.2f, "10", 1.7f);
        }
        // the range-finder
        const float bx0 = -17.8f, bx1 = -5.5f, by = 13f;
        Line(P(bx0, by), P(bx1, by), th);
        float CurveX(float range) => Mathf.Lerp(bx0, bx1, (1000f - range) / 800f);
        float CurveY(float range) => by - 1.7f / range * 1000f / 1.0472f;                  // 1.7 m in thousandths of 1/6000
        Vector2 prev = P(CurveX(1000f), CurveY(1000f));
        for (int i = 1; i <= 40; i++)
        {
            float range = Mathf.Lerp(1000f, 200f, i / 40f); var q = P(CurveX(range), CurveY(range));
            bool nearFigure = false; for (int k = 1; k <= 5; k++) if (Mathf.Abs(range - k * 200f) < 45f) nearFigure = true;
            if (i % 2 == 1 && !nearFigure) Line(prev, q, th * 0.9f);                              // dashed, open where a figure sits
            prev = q;
        }
        var top = P(CurveX(200f), CurveY(200f)); Line(top, top + new Vector2(0.7f * m, 0), th * 0.9f); Line(top, top + new Vector2(0, 0.6f * m), th * 0.9f);
        for (int k = 1; k <= 5; k++) Label(CurveX(k * 200f) - (k == 1 ? 0.9f : 0f), CurveY(k * 200f) - (k == 1 ? -0.4f : 0.2f), (k * 2).ToString(), 1.2f);   // "2" clear of the hook
        Label(-2.9f, 6.1f, "1.7", 1.15f);
        GUI.color = Color.white;
    }

    static Texture2D ScopeTexture(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).magnitude / (n / 2f);
            float a = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.86f, 0.995f, d));   // rim darkening
            px[y * n + x] = new Color(0, 0, 0, Mathf.Max(a, d > 0.995f ? 1 : 0));
        }
        t.SetPixels(px); t.Apply(); return t;
    }

    // a round's hole: a dark pit with a chipped, paler rim, clear outside it (used as an HDRP decal)
    static Texture2D HoleTexture(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "BulletHole" };
        var rnd = new System.Random(4); var ph = new float[6]; for (int i = 0; i < ph.Length; i++) ph[i] = (float)rnd.NextDouble() * 6.2832f;
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy), a = Mathf.Atan2(dy, dx);
            float edge = 0.6f; for (int i = 0; i < ph.Length; i++) edge += Mathf.Sin(a * (i + 3) + ph[i]) * 0.045f;
            float pit = Mathf.Clamp01((edge * 0.55f - r) / 0.1f), rim = Mathf.Clamp01((edge - r) / 0.16f);
            var c = Color.Lerp(new Color(0.42f, 0.4f, 0.37f), new Color(0.03f, 0.028f, 0.025f), pit);
            px[y * n + x] = new Color(c.r, c.g, c.b, Mathf.Max(pit, rim * 0.75f));
        }
        t.SetPixels32(px); t.Apply(true); return t;
    }

    // The holographic sight's reticle: a ring (65 minutes of angle across) with four ticks and a dot (1 minute) in
    // its middle. It is a hologram lit by a laser, so it is grainy - made of sparkling points - not a clean line.
    static Texture2D HoloTexture(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color[n * n]; var rnd = new System.Random(65); float c = (n - 1) * 0.5f, R = n * 0.36f, th = n * 0.022f;
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float dx = x - c, dy = y - c, d = Mathf.Sqrt(dx * dx + dy * dy);
            float ring = Mathf.Clamp01(1 - Mathf.Abs(d - R) / th);
            float tick = (Mathf.Abs(dx) < th * 0.9f || Mathf.Abs(dy) < th * 0.9f) && d > R && d < R + n * 0.085f ? 1 : 0;
            float dotA = Mathf.Clamp01(1.6f - d / (n * 0.016f));
            float a = Mathf.Max(ring, tick, dotA);
            float grain = dotA > 0.3f ? 1f : 0.45f + 0.55f * (float)rnd.NextDouble();
            float glow = Mathf.Clamp01(1 - Mathf.Abs(d - R) / (th * 4f)) * 0.13f;
            px[y * n + x] = new Color(1f, 0.16f + 0.3f * a, 0.1f + 0.12f * a, Mathf.Clamp01(a * grain + glow));
        }
        t.SetPixels(px); t.Apply(); return t;
    }

    static Texture2D DotTexture(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).magnitude / (n / 2f); t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01((1 - d) * 3))); }
        t.Apply(); return t;
    }

    void OnGUI()
    {
        if (PhotoMode.Active) return;      // (photo mode: the HUD off the screen)
        if (GameStart.MenuOpen || DiverIntro.AnyCine) return;
        float w = Screen.width, h = Screen.height, cx = w / 2, cy = h / 2;
        var white = Texture2D.whiteTexture;
        // a getting-up refused for want of room over him (under a table, a car): say why he is still down
        if (player && Time.time - player.StandBlockedAt < 1.8f && UiKit.StHudCenter != null)
            UiKit.LabelShadow(new Rect(cx - 400, h * 0.64f, 800, 36), UiKit.ShapeIfArabic(Loc.T("لا مجال للنهوض هنا: ازحف خارجاً أولاً", "No room to get up here: crawl out first")), UiKit.StHudCenter, UiKit.TextMain);
        if (Aiming && (W.scope || (Acog || RifleAcog) && !reloading) && aimT > 0.88f)
        {
            // the PSO-1: a round view, black around it, and its reticle to true scale (1 "thousandth" = 0.06 degree)
            float r = h * 0.47f;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, cx - r + 1, h), white); GUI.DrawTexture(new Rect(cx + r - 1, 0, w - cx - r + 1, h), white);
            GUI.color = Color.white; GUI.DrawTexture(new Rect(cx - r, cy - r, 2 * r, 2 * r), scopeTex);
            if (Acog || RifleAcog) Sight4x(cx, cy, h, h / Mathf.Max(1f, cam.fieldOfView) * 0.06f); else Pso1(cx, cy, h, h / Mathf.Max(1f, cam.fieldOfView) * 0.06f);
            GUI.color = Color.black; GUI.DrawTexture(new Rect(0, 0, w, cy - r + 2), white); GUI.DrawTexture(new Rect(0, cy + r - 2, w, h - cy - r + 2), white);
        }
        else if (Aiming && (current == 3 || current == 0 && GunFactory.RifleOpt == 1) && camRig.firstPerson && aimT > 0.85f && OpticNow != 2)
        {
            if (OpticNow == 1 && !reloading)
            {
                // the holographic reticle, lying on the target: ring and dot. The ring is 65 minutes of angle across -
                // a man's height at about 90 m - so it also tells the range
                float deg = cam.fieldOfView, sz = h * (65f / 60f) / deg / 0.72f * 1.35f;      // the ring is 72% of the picture
                bool on = reticleTarget == ReticleTarget.Enemy;
                GUI.color = on ? new Color(1f, 0.85f, 0.8f, 1f) : new Color(1f, 1f, 1f, 0.92f);
                GUI.DrawTexture(new Rect(cx - sz * 0.5f, cy - sz * 0.5f, sz, sz), holoTex);
                GUI.color = new Color(1f, 0.2f, 0.14f, 1f); GUI.DrawTexture(new Rect(cx - 1.5f, cy - 1.5f, 3f, 3f), dotTex);
            }
            else if (OpticNow == 0 && reticleTarget == ReticleTarget.Enemy)
            {
                GUI.color = new Color(1f, 0.16f, 0.14f, 0.85f);
                GUI.DrawTexture(new Rect(cx - 2f, cy - 2f, 4f, 4f), dotTex);
            }
        }
        else if (Aiming && !W.melee && camRig.firstPerson && aimT > 0.85f && !(current == 0 && GunFactory.RealAK && !GunFactory.G36 && GunFactory.RifleOpt == 0))
        {
            // the red dot, projected at infinity in the middle of the sight (brightens & locks when on an enemy)
            // (of the imported rifles only the G36 has one: the others aim over iron sights)
            Color dotCol = reticleTarget == ReticleTarget.Enemy ? new Color(1f, 0.12f, 0.10f, 1f)
                         : reticleTarget == ReticleTarget.Friendly ? new Color(0.28f, 0.95f, 0.45f, 1f)
                         : new Color(1f, 0.28f, 0.20f, 1f);
            float halo = reticleTarget == ReticleTarget.Enemy ? 12f : 8f;
            GUI.color = new Color(dotCol.r, dotCol.g, dotCol.b, 0.42f); GUI.DrawTexture(new Rect(cx - halo * 0.5f, cy - halo * 0.5f, halo, halo), dotTex);
            GUI.color = dotCol; GUI.DrawTexture(new Rect(cx - 2.5f, cy - 2.5f, 5, 5), dotTex);
            // (the G36 drew a dark round frame here, the tube of its closed optic seen from the eye: it shut the picture
            //  in. Its sights are now open ones on the rifle itself - the thin ring, the reflex window and the post)
        }
        else if (!(Aiming && !W.melee && camRig.firstPerson))
        {
            // Call of Duty Target-Aware Crosshair: Crisp White -> Vivid Red on Enemy -> Emerald Green on Friendly SWAT
            bool onEnemy = reticleTarget == ReticleTarget.Enemy;
            bool onAlly = reticleTarget == ReticleTarget.Friendly;
            float gap = W.melee ? 3 : (Aiming ? 4 : (onEnemy ? 6.5f : 9.5f)) + (player ? player.moveInput.magnitude * 10 : 0);
            float tick = onEnemy ? 10f : 8.5f;
            Color col = onEnemy ? new Color(1f, 0.17f, 0.14f, 0.98f)
                      : onAlly ? new Color(0.28f, 0.94f, 0.46f, 0.95f)
                      : new Color(0.97f, 0.98f, 1f, 0.92f);

            void Bar(float x, float y, float bw, float bh)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.72f);
                GUI.DrawTexture(new Rect(x - 1f, y - 1f, bw + 2f, bh + 2f), white);
                GUI.color = col;
                GUI.DrawTexture(new Rect(x, y, bw, bh), white);
            }

            if (W.melee) Bar(cx - 2, cy - 2, 4, 4);
            else
            {
                Bar(cx - 1f, cy - gap - tick, 2f, tick);
                Bar(cx - 1f, cy + gap, 2f, tick);
                Bar(cx - gap - tick, cy - 1f, tick, 2f);
                Bar(cx + gap, cy - 1f, tick, 2f);
                // Center precision pip (always bright red on enemy lock, subtle dot otherwise)
                Bar(cx - (onEnemy ? 1.5f : 1f), cy - (onEnemy ? 1.5f : 1f), onEnemy ? 3f : 2f, onEnemy ? 3f : 2f);
            }
        }
        else if (Aiming && current == 0 && GunFactory.RealAK && GunFactory.RifleOpt == 0 && reticleTarget == ReticleTarget.Enemy)
        {
            // Subtle Call of Duty red target-lock indicator pip when iron-sighting directly onto an enemy
            GUI.color = new Color(1f, 0.16f, 0.14f, 0.85f);
            GUI.DrawTexture(new Rect(cx - 2f, cy - 2f, 4f, 4f), dotTex);
        }

        // Subtle CoD target readout beneath crosshair: friendly hero name in green, or red range lock on enemy
        if (reticleTarget == ReticleTarget.Friendly && !string.IsNullOrEmpty(reticleAllyName))
        {
            UiKit.Ensure(h);
            UiKit.LabelShadow(new Rect(cx - 140f, cy + 28f, 280f, 24f), UiKit.ShapeIfArabic(reticleAllyName), UiKit.StMicroCenter, new Color(0.36f, 0.96f, 0.52f, 0.95f));
        }
        else if (reticleTarget == ReticleTarget.Enemy && reticleTargetDist > 1f)
        {
            UiKit.Ensure(h);
            string tag = Loc.T($"هدف معادٍ · {Mathf.RoundToInt(reticleTargetDist)} م", $"HOSTILE · {Mathf.RoundToInt(reticleTargetDist)}m");
            UiKit.LabelShadow(new Rect(cx - 120f, cy + 28f, 240f, 22f), UiKit.ShapeIfArabic(tag), UiKit.StMicroCenter, new Color(1f, 0.26f, 0.22f, 0.92f));
        }

        if (hitMarker > 0)
        {
            float a = Mathf.Clamp01(hitMarker * 4.5f);
            Color hmCol = hitKill ? new Color(1f, 0.14f, 0.12f, a) : new Color(1f, 0.96f, 0.92f, a);
            float len = hitKill ? 15f : 11f, gapH = 5f, thickH = hitKill ? 2.6f : 2f;
            var m = GUI.matrix; GUIUtility.RotateAroundPivot(45, new Vector2(cx, cy));
            GUI.color = hmCol;
            GUI.DrawTexture(new Rect(cx - gapH - len, cy - thickH * 0.5f, len, thickH), white);
            GUI.DrawTexture(new Rect(cx + gapH, cy - thickH * 0.5f, len, thickH), white);
            GUI.DrawTexture(new Rect(cx - thickH * 0.5f, cy - gapH - len, thickH, len), white);
            GUI.DrawTexture(new Rect(cx - thickH * 0.5f, cy + gapH, thickH, len), white);
            GUI.matrix = m;
        }
        GUI.color = Color.white;
        if (TacticalHud.Active) return;
        var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(h * 0.032f), alignment = TextAnchor.LowerRight, fontStyle = FontStyle.Bold };
        var small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(h * 0.021f) };
        string ammo = W.melee ? "" : reloading ? "RELOADING" : $"{W.mag} / {W.reserve}";
        Shadowed(new Rect(w - 420, h - 110, 400, 90), $"{W.name}\n{ammo}", style);
        // (graphics roadmap, 15 Dec 2026) the key help across the bottom cut every frame of play: shown for the first two
        // minutes, faded out over two seconds, and back for 12 s on F1 (and while the game is paused it never counts down)
        if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame && Event.current.type == EventType.Repaint) helpUntil = Time.unscaledTime + 12f;
        float helpA = Mathf.Max(Mathf.Clamp01((HelpSeconds - Time.timeSinceLevelLoad) / 2f), Mathf.Clamp01((helpUntil - Time.unscaledTime) / 2f));
        if (helpA > 0.001f)
            Shadowed(new Rect(20, h - 70, 1500, 60), "LMB fire · RMB aim · R reload · Q/E lean · X shoulder · 1 rifle 2 MG 3 RPG 4 grenade (hold LMB overarm / RMB underarm, let go to throw) · 6 7 8 quick throw · B sight · F knife · V view · Shift sprint / hold breath · C crouch · Z prone · Space jump · T time of day · F11 window" + (lastShot != "" ? $"   last: {lastShot}" : ""), small, helpA);
    }

    const float HelpSeconds = 120f; static float helpUntil = -1f;

    // white text with a dark shadow so it reads on bright stone and sky
    static void Shadowed(Rect r, string text, GUIStyle style, float alpha = 1f)
    {
        GUI.color = new Color(0, 0, 0, 0.8f * alpha); GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, style);
        GUI.color = new Color(1f, 1f, 1f, alpha); GUI.Label(r, text, style); GUI.color = Color.white;
    }
}

// The PG-7V in flight. The booster charge throws it out of the tube at 115 m/s; eleven metres out - far enough not
// to burn the firer - the rocket motor lights and drives it to 295 m/s. The fuze is not armed for the first five
// metres: a round that hits something closer than that does not go off. If it meets nothing it destroys itself
// after four and a half seconds, about 900 m out.
public class RpgRocket : MonoBehaviour
{
    Vector3 vel; Transform owner; float life = 4.5f, flown; bool motor;
    public static int Hits, Duds; public static string LastHit = "";
    public void Init(Vector3 dir, Transform shooter) { vel = dir.normalized * 115f; owner = shooter; }

    void Update()
    {
        float dt = Time.deltaTime; life -= dt;
        if (!motor && flown > 11f) { motor = true; CombatFx.Muzzle(transform.position - vel.normalized * 0.4f, -vel.normalized, true, true); WarAudio.Rocket(transform, false); }   // its pop is in the launch recording; its roar now goes with it
        if (motor && vel.magnitude < 295f) vel += vel.normalized * 330f * dt;
        vel += Vector3.down * 9.81f * dt;
        Vector3 step = vel * dt;
        if (Physics.Raycast(transform.position, vel.normalized, out var h, step.magnitude + 0.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && (!owner || !h.collider.transform.IsChildOf(owner)))
        {
            if (flown + h.distance < 5f) { Duds++; CombatFx.Impact(h, vel.normalized, true); Destroy(gameObject); return; }
            Hits++; LastHit = $"{h.collider.name}<{h.collider.transform.root.name}> after {flown + h.distance:F0} m";
            // on a vehicle it is the hollow charge that does the work: whatever it lands on takes it all
            var dm = h.collider.GetComponentInParent<Damageable>(); if (dm && !(dm is EnemyAI)) dm.Hit(900f, h.point, vel.normalized);
            PlayerOrdnance.Explode(h.point + h.normal * 0.15f, 9.5f, 280f, 700f, 110f, owner);
            Destroy(gameObject); return;
        }
        transform.position += step; flown += step.magnitude;
        transform.rotation = Quaternion.LookRotation(vel);
        CombatFx.Tracer(transform.position - vel.normalized * 1.6f, transform.position - vel.normalized * 0.2f, true, true);
        if (life <= 0f) { PlayerOrdnance.Explode(transform.position, 9.5f, 280f, 700f, 110f, owner); Destroy(gameObject); }
    }
}

static class TransformFind
{
    public static Transform FirstOrDefaultByName(this Transform[] list, string name)
    { foreach (var t in list) if (t.name == name) return t; return null; }
}
