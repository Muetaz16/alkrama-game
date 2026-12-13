using System.Collections.Generic;
using UnityEngine;

// What he carries and is not holding, on him where a soldier of a special unit carries it:
//   - the long gun not in his hands (the machine gun, or the rifle / SVD / RPG-7 he took as his second weapon) on his
//     back on its sling, diagonally, muzzle up over the right shoulder; a second one, when both are put away (knife or
//     grenade in his hand), crosses it over the left shoulder;
//   - on the front of the carrier, as in the owner's picture of the uniform (Dec 2026: "the knife and the pistol on the
//     chest"): the pistol in its holster high on his left breast, lying across, its grip up toward his left shoulder
//     and its muzzle down toward the middle; the knife upright in its sheath on his right breast, handle up, beside
//     three rifle magazines in their pouches across the front. (Not on the thigh: that sheath and
//     its straps are gone.) The pistol is the holster's own, a sidearm he wears, not one of the guns he can draw;
//   - the grenades of the kind he chose in their pouches on the front of the carrier, one fewer
//     for each one thrown;
//   - while his hands are busy (the opening scene: taking off the mask and the rebreather) the gun in hand hangs on its
//     sling across his chest, muzzle down to the left, and comes back up into his hands after.
// The guns stay under the hand bone; they are only placed here, last in the frame, after the body has been posed
// (so the arm IK never drags them), and go back to their place in the hand when he draws them.
[DefaultExecutionOrder(600)]
public class BodyGear : MonoBehaviour
{
    /// <summary>The opening scene sets this: the gun in hand hangs on its sling in front of him.</summary>
    public bool hang;
    public static int Stowed { get; private set; }          // for the probes: how many guns are on him and not in hand
    /// <summary>Where each long gun is this frame, for its sling (Slings): by third-person slot.</summary>
    public readonly int[] Where = new int[5];
    public const int NotOn = 0, InHand = 1, Hung = 2, BackFirst = 3, BackSecond = 4;
    // a gun on his back: the butt this far below his hip joint (his seat) and this far across the middle; the muzzle this far out the other way
    public const float SeatBelowHips = 0.24f, ButtAcross = 0.12f, MuzzleOut = 0.30f;

    WeaponController wc; TacticalMechanics tm; Transform chest, hips;
    // Critically-damped secondary-motion inertia per weapon slot (organic chest-ride & metallic settle on slings)
    readonly float[] slotPitch = new float[5], slotPitchV = new float[5];
    readonly float[] slotRoll = new float[5], slotRollV = new float[5];
    readonly float[] slotLift = new float[5], slotLiftV = new float[5];
    Vector3 prevChestPos; bool hasPrevChest;
    public const bool BeltGrenades = false;
    public const float BeltUp = 0.045f, BeltHalfWidth = 0.172f, BeltHalfDepth = 0.128f, BeltNear = 32f, BeltFar = 62f;      // the belt line over the hip joint, his pelvis as an ellipse, the pouches' places round it from straight ahead
    Quaternion hipsRest = Quaternion.identity; float scale = 1f;
    class Home { public Vector3 lp; public Quaternion lr; public Vector3 centre, size; public bool away; }
    readonly Dictionary<Transform, Home> home = new();
    Transform kit; readonly List<Transform> nades = new(); int nadeKind = -1; Transform holster, sheath, mags; bool meshyCarrier;
    public bool MeshyCarrier => meshyCarrier;          // (the hero: his carrier, its holster and pouches are his body's own mesh)

    /// <summary>Slot of the third-person guns (0 rifle, 1 SVD, 2 knife, 3 launcher, 4 machine gun) to the weapon number.</summary>
    public static int WeaponOf(int slot) => slot == 3 ? 4 : slot == 4 ? 3 : slot;
    /// <summary>He carries it (the armoury's strict rule): it is on him, in his hands or put away.</summary>
    public const float ChestOut = 0.16f;          // the front of the carrier, out from the chest bone
    public static bool OnHim(int slot) => !HeroRoster.Unrestricted && HeroRoster.Carries(WeaponOf(slot));

    public void Init(WeaponController w, Transform chestBone)
    {
        wc = w; chest = chestBone; TryGetComponent(out tm);
        var anim = GetComponentInChildren<Animator>(); hips = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Hips) : null; if (hips) { hipsRest = Quaternion.Inverse(hips.rotation) * transform.rotation; scale = Mathf.Max(0.5f, anim.transform.lossyScale.y); }
        if (!chest) return;
        kit = new GameObject("Vest kit").transform; kit.SetParent(chest, false);
        kit.localScale = Vector3.one / Mathf.Max(0.01f, chest.lossyScale.x);
        // the Meshy hero's carrier has all of it in the sculpt - the holster with its pistol, the knife, the magazine
        // pouches: the boxes below stood over them (owner, 9 Dec 2026: four pale rectangles and two black boxes on his
        // chest). On him only the guns on his back and the grenades are added; the stowed knife is not drawn.
        foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (smr.sharedMesh && smr.sharedMesh.name.StartsWith(HeroOutfit.MeshName)) meshyCarrier = true;
        if (meshyCarrier) { MeshySheath(); gameObject.AddComponent<Slings>().Init(this, w, chest); return; }
        // the pistol's holster: an open-topped shell of dark nylon with the pistol in it, its grip and the back of its
        // slide standing out (local: +z out of the carrier, +y along the pistol from muzzle to grip)
        var nylon = Rp.Lit("Vest nylon", new Color(0.13f, 0.14f, 0.12f), 0f, 0.12f);
        var polymer = Rp.Lit("Pistol polymer", new Color(0.055f, 0.055f, 0.055f), 0f, 0.35f);
        var steel = Rp.Lit("Pistol slide", new Color(0.07f, 0.07f, 0.075f), 0.6f, 0.45f);
        holster = new GameObject("chest holster").transform; holster.SetParent(kit, false);
        Shapes.Prim(PrimitiveType.Cube, "holster", holster, nylon, new Vector3(0, -0.02f, 0.016f), new Vector3(0.05f, 0.15f, 0.034f));
        Shapes.Prim(PrimitiveType.Cube, "slide back", holster, steel, new Vector3(0, 0.07f, 0.024f), new Vector3(0.026f, 0.04f, 0.026f));
        Shapes.Prim(PrimitiveType.Cube, "frame", holster, polymer, new Vector3(0, 0.07f, 0.005f), new Vector3(0.024f, 0.04f, 0.014f));
        var grip = Shapes.Prim(PrimitiveType.Cube, "grip", holster, polymer, new Vector3(0, 0.1f, -0.022f), new Vector3(0.028f, 0.03f, 0.07f));
        grip.localRotation = Quaternion.Euler(-18f, 0, 0);
        // the knife's sheath: upright, the knife's handle out of its top
        sheath = Shapes.Prim(PrimitiveType.Cube, "chest knife sheath", kit, nylon, Vector3.zero, new Vector3(0.045f, 0.17f, 0.026f));
        // three magazine pouches side by side on the front, open at the top: each magazine's top stands out of it
        var pouchCloth = Rp.Lit("Mag pouch", new Color(0.56f, 0.50f, 0.40f), 0f, 0.1f);          // (the carrier's print, as one colour)
        var magMat = Rp.Lit("Pouch magazine", new Color(0.09f, 0.075f, 0.06f), 0.1f, 0.35f);
        mags = new GameObject("chest mag pouches").transform; mags.SetParent(kit, false);
        for (int i = -1; i <= 1; i++)
        {
            Shapes.Prim(PrimitiveType.Cube, "mag pouch " + (i + 1), mags, pouchCloth, new Vector3(i * 0.068f, 0, 0.018f), new Vector3(0.062f, 0.12f, 0.036f));
            Shapes.Prim(PrimitiveType.Cube, "pouch magazine " + (i + 1), mags, magMat, new Vector3(i * 0.068f, 0.072f, 0.02f), new Vector3(0.026f, 0.03f, 0.02f), new Vector3(-8f, 0, 0));
        }
        gameObject.AddComponent<Slings>().Init(this, w, chest);
    }

    void Nades(int kind)
    {
        foreach (var n in nades) if (n) Destroy(n.gameObject);
        nades.Clear(); nadeKind = kind;
        var pouchMat = Rp.Lit("Grenade pouch", new Color(0.2f, 0.22f, 0.15f), 0f, 0.1f);
        bool fp = wc && wc.FirstPersonBody;
        for (int i = 0; i < 4; i++)
        {
            var h = new GameObject("Vest grenade " + i).transform; h.SetParent(kit, false);
            // the pouch holds the lower half; the fuze, spoon and ring stand out of it
            Shapes.Prim(PrimitiveType.Cube, "pouch", h, pouchMat, new Vector3(0, -0.012f, 0), new Vector3(0.068f, kind == 0 ? 0.05f : 0.075f, 0.05f));
            var g = GunFactory.Grenade(h, kind); g.localPosition = new Vector3(0, kind == 0 ? 0.0f : -0.01f, 0);
            foreach (var r in h.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = fp ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
            nades.Add(h);
        }
    }

    void LateUpdate()
    {
        if (!wc || !chest) return;
        var F = transform.forward; var R = transform.right; var U = transform.up;
        float dt = Mathf.Clamp(Time.deltaTime, 1e-4f, 0.05f);
        Vector3 chestVelW = hasPrevChest ? (chest.position - prevChestPos) / dt : Vector3.zero;
        prevChestPos = chest.position; hasPrevChest = true;
        float fwdSpeed = Vector3.Dot(chestVelW, F), sideSpeed = Vector3.Dot(chestVelW, R), upSpeed = Vector3.Dot(chestVelW, U);
        var bSample = PlayerBodyPose.BreathSampleNow;
        int held = wc.HeldSlot;
        Stowed = 0;

        // ---- the long guns ----
        int n = 0;
        // With a long gun in his hands the one on his back goes over the OTHER shoulder (owner, Dec 2026, the TPS-aim brief: the
        // M249 in his hands, the rifle on his back went over his right shoulder - the firing shoulder, where the butt goes - and
        // its strap stood up beside his neck and ear as a thin wire when the arm came up). Nothing in his hands (the knife), the
        // first one goes over the right shoulder as before.
        var heldGun = held != 2 ? wc.GunFor(held) : null;
        int sideFrom = heldGun && heldGun.gameObject.activeSelf && !hang && !wc.RifleSlung ? 1 : 0;
        float backOut = wc.PackShown ? wc.PackDepth : 0f;        // over the RPG pack, when he has it on (its own measured depth: the two-round pack stands 30 cm off his back, the old box 12)
        foreach (int s in new[] { 4, 0, 1, 3 })           // the machine gun first, then the second weapon
        {
            var g = wc.GunFor(s); Where[s] = NotOn; if (!g) continue;
            // STRICT SELECTED-WEAPON RULE: NEVER show an unselected weapon on the fighter's torso or back!
            if (!HeroRoster.Unrestricted && !HeroRoster.Carries(WeaponOf(s)))
            {
                Back(g);
                if (g.gameObject.activeSelf) g.gameObject.SetActive(false);
                continue;
            }
            bool inHand = s == held, slungNade = s == wc.SlungForNade;
            if (inHand && wc.RifleSlung) continue;          // swimming: on his back on the sling (WeaponController.Sling)
            // the grenade in his hands: the gun he let go of hangs on its sling across his chest, where his hands can find it
            // again - never put away on his back, never gone (owner, 11 Dec 2026, the grenade brief: sling retention)
            if (slungNade) inHand = true;
            bool away = inHand ? hang || slungNade : OnHim(s);
            if (!away) { Back(g); if (!inHand && g.gameObject.activeSelf) g.gameObject.SetActive(false); if (inHand) Where[s] = InHand; continue; }
            if (!g.gameObject.activeSelf) g.gameObject.SetActive(true);
            var k = Keep(g);
            float thick = Mathf.Clamp(k.size.x, 0.03f, 0.14f) * 0.5f;
            if (inHand)
            {
                // hanging on the two-point sling across his chest, muzzle down to his left (for a grenade throw: at 45 deg, the
                // muzzle well down and to the side, out of the throwing arm's way)
                StepGearSpring(s, dt, 0.85f, bSample.gearLagPitch * 0.95f - fwdSpeed * 0.8f, bSample.gearLagRoll * 1.1f - sideSpeed * 0.9f, bSample.gearLagLift * 0.85f - upSpeed * 0.004f);
                var along = slungNade ? (-U * 0.7f - R * 0.68f + F * 0.12f).normalized : (-U * 0.78f - R * 0.5f + F * 0.18f).normalized;
                var swayQ = Quaternion.AngleAxis(slotPitch[s], R) * Quaternion.AngleAxis(slotRoll[s], F);
                along = (swayQ * along).normalized;
                Lay(g, k, chest.position + F * (0.17f + thick) - U * (0.2f - slotLift[s]) + R * (0.02f + slotRoll[s] * 0.002f), along);
                Where[s] = Hung;
            }
            else
            {
                // Placed from the bottom up (owner, Dec 2026: the machine gun's stock hung down to the back of his knee):
                // its butt on his seat, a hand's width across from the middle, and its muzzle up over the shoulder,
                // 28 cm out from the middle, beside his head and clear of it. The lean is what the gun's length needs
                // between those two (the 1.2 m machine gun stands steeper and its muzzle a little above his head, as a
                // PKM's does on a man's back; the shorter rifle leans more and ends at his shoulder), the grip and the
                // stock lie on the seat, the belt box on the small of his back.
                int si = n + sideFrom; float side = si % 2 == 0 ? 1f : -1f, len = Mathf.Max(0.2f, k.size.z);
                float sin = Mathf.Clamp((ButtAcross + MuzzleOut) / len, 0.2f, 0.6f);
                // Along his spine, not the world's up (owner, Dec 2026: "the arc floating behind his shoulder"). Stood
                // upright behind a man who leans into his walk, the gun hung in the air a hand's width off his back and
                // its strap bridged the gap as a loop. Up is now from his hips to his chest, so it lies on his back
                // however he leans; standing straight it is where it was.
                Vector3 Us = U, Fs = F;
                if (hips)
                {
                    var sp = chest.position - hips.position; sp -= R * Vector3.Dot(sp, R);          // (a sway to the side does not tip it)
                    if (sp.sqrMagnitude > 1e-4f && Vector3.Dot(sp.normalized, U) > 0.3f) { Us = sp.normalized; Fs = Vector3.Cross(R, Us).normalized; }
                }
                // Heavy steel weapons (PKM/M249/RPG) settle with slightly slower, weightier damped inertia on their sling
                float massFactor = (s == 4 || s == 3) ? 1.25f : 0.90f;
                float tgtPitch = Mathf.Clamp(bSample.gearLagPitch * 0.70f * massFactor + fwdSpeed * 0.18f, -1.35f, 1.35f);
                float tgtRoll  = Mathf.Clamp(bSample.gearLagRoll * 0.85f * massFactor - sideSpeed * 0.45f, -1.6f, 1.6f);
                float tgtLift  = Mathf.Clamp(bSample.gearLagLift * 0.75f - upSpeed * 0.0022f, -0.006f, 0.006f);
                StepGearSpring(s, dt, massFactor, tgtPitch, tgtRoll, tgtLift);
                var along = Us * Mathf.Sqrt(1 - sin * sin) + R * (side * sin);
                // Tangential micro-sway strictly along the back plane (zero forward penetration into torso!)
                along = (Quaternion.AngleAxis(slotRoll[s], Fs) * Quaternion.AngleAxis(Mathf.Max(0f, slotPitch[s]) * 0.45f, R) * along).normalized;
                Vector3 back = chest.position - Fs * (0.16f + backOut + thick + n * 0.075f);
                float seat = hips ? Vector3.Dot(chest.position - hips.position, Us) + SeatBelowHips : 0.12f + len * 0.5f * along.y;
                Vector3 butt = back - Us * (seat - slotLift[s]) - R * (side * ButtAcross - slotRoll[s] * 0.0018f);
                Lay(g, k, butt + along * (len * 0.5f), along);
                Where[s] = si % 2 == 0 ? BackFirst : BackSecond;
                n++;
            }
            Stowed++;
        }

        // ---- the pistol and the knife on the front of the carrier ----
        // (through his own eyes they would stand in front of the lens when he looks down: there they only cast shadows)
        // (and in third person with the camera pushed in to his head, his body faded by the camera: the gear on him goes with
        //  it - it was set back to drawn every frame here, and the sheath stood alone in front of the lens; owner, 10 Dec 2026)
        bool fpv = wc.FirstPersonBody; var cast = wc.BodyHidden ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
        if (holster)
        {
            var along = (U * 0.62f - R * 0.78f).normalized;          // from the muzzle (low, toward the middle) up to the grip (toward his left shoulder)
            holster.SetPositionAndRotation(chest.position + F * ChestOut + U * 0.19f - R * 0.10f, Quaternion.LookRotation(F, along));
            foreach (var r in holster.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = cast;
        }
        var knife = wc.GunFor(2);
        bool knifeAway = knife && (held != 2 || wc.GrenadeInHand);          // (the grenade in the knife's hand: the knife in its sheath)
        if (mags) { mags.SetPositionAndRotation(chest.position + F * ChestOut + U * 0.045f, Quaternion.LookRotation(F, U)); foreach (var r in mags.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = cast; }
        Vector3 sheathAt = chest.position + F * ChestOut + R * 0.105f + U * 0.15f;
        Vector3 kF = F, kU = U, kR = R;
        if (meshyCarrier && sheath)
        {
            // (on the bone under it: placed once, it bends with him)
            kF = sheath.forward; kU = sheath.up; kR = sheath.right; sheathAt = sheath.position;
            foreach (var r in sheathRs) if (r && r.shadowCastingMode != cast) r.shadowCastingMode = cast;
        }
        else if (sheath) { sheath.SetPositionAndRotation(sheathAt + F * 0.013f, Quaternion.LookRotation(F, U)); var sr = sheath.GetComponent<Renderer>(); if (sr) sr.shadowCastingMode = cast; }
        if (knife)
        {
            if (knifeAway && !fpv && (!meshyCarrier || sheath))
            {
                if (!knife.gameObject.activeSelf) knife.gameObject.SetActive(true);
                var k = Keep(knife);          // the blade in the sheath, the handle standing out of its top
                if (meshyCarrier) SeatKnife(knife, sheath);
                else Lay(knife, k, sheathAt + F * 0.014f + U * 0.05f, -U, k.size.x <= k.size.y ? R : F);
            }
            else { Back(knife); if (knifeAway && knife.gameObject.activeSelf) knife.gameObject.SetActive(false); }
        }

        // ---- the grenades ----
        if (tm && kit)
        {
            int kind = HeroRoster.Unrestricted ? 0 : Mathf.Clamp(HeroRoster.Grenade, 0, 2);
            if (kind != nadeKind) Nades(kind);
            // (owner, 8 Dec 2026, beside his picture in the desert shirt: "remove the grenade belt and everything on his
            //  waist" - his waist is clean in it, the shirt hanging over the trousers. The grenades he carries are still
            //  counted and thrown; they are no longer drawn on him. BeltGrenades brings them back on the belt.)
            int show = BeltGrenades ? Mathf.Clamp(tm.CarriedLeft - (wc.GrenadeInHand ? 1 : 0), 0, nades.Count) : 0;
            for (int i = 0; i < nades.Count; i++)
            {
                if (!nades[i]) continue;
                if (nades[i].gameObject.activeSelf != (i < show)) nades[i].gameObject.SetActive(i < show);
                {
                    // owner, Dec 2026: on a belt round his hips, not across the front of the carrier (there they stood under
                    // the tucked elbows and the support forearm). Two each side of the buckle, on the front quarter of the
                    // pelvis: clear of the thighs when he kneels (the thigh folds below the belt line), of the elbows above
                    // and of the gun on his back. They ride the hip bone itself, so they tip and turn with the pelvis
                    if (hips)
                    {
                        var hq = hips.rotation * hipsRest; Vector3 hR = hq * Vector3.right, hU = hq * Vector3.up, hF = hq * Vector3.forward;
                        float ang = (i < 2 ? -1f : 1f) * (i % 2 == 0 ? BeltNear : BeltFar) * Mathf.Deg2Rad, sn = Mathf.Sin(ang), cs = Mathf.Cos(ang);
                        var outw = (hR * (sn / BeltHalfWidth) + hF * (cs / BeltHalfDepth)).normalized;         // the ellipse's own normal there
                        var at = hips.position + hU * BeltUp + (hR * (sn * BeltHalfWidth) + hF * (cs * BeltHalfDepth)) * scale + outw * 0.022f;
                        nades[i].SetPositionAndRotation(at, Quaternion.LookRotation(outw, hU));
                    }
                    else nades[i].SetPositionAndRotation(chest.position + F * 0.165f - U * 0.2f + R * (0.0f + i * 0.07f), Quaternion.LookRotation(F, U));
                }
            }
        }
    }

    /// <summary>For the probes: where each thing on him is and whether it is drawn.</summary>
    public string Describe()
    {
        if (!wc || !chest) return "no gear";
        var sb = new System.Text.StringBuilder($"unrestricted {HeroRoster.Unrestricted}, first person {wc.FirstPersonBody}, held slot {wc.HeldSlot}, pack {wc.PackShown}; ");
        string One(string name, Transform t)
        {
            if (!t) return name + " none; ";
            var rs = t.GetComponentsInChildren<Renderer>(true); var d = transform.InverseTransformPoint(t.position) - transform.InverseTransformPoint(chest.position);
            int en = 0, vis = 0; foreach (var r in rs) { if (r.enabled) en++; if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) vis++; }
            return $"{name} active {t.gameObject.activeInHierarchy} renderers {rs.Length} enabled {en} drawn {vis} layer {t.gameObject.layer} at chest+({d.x:F2},{d.y:F2},{d.z:F2}); ";
        }
        for (int s = 0; s < 5; s++) sb.Append(One("slot" + s, wc.GunFor(s)));
        // on his back: the butt and the muzzle, height off his feet and across from his middle (+ right), and the hip joint and the top of his head
        var head = GetComponentInChildren<Animator>() ? GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head) : null;
        for (int s = 0; s < 5; s++)
        {
            var g = wc.GunFor(s); if (!g || (Where[s] != BackFirst && Where[s] != BackSecond) || !home.TryGetValue(g, out var k)) continue;
            float half = k.size.z * 0.5f; var c = g.TransformPoint(k.centre);
            Vector3 lo = transform.InverseTransformPoint(c - g.forward * half), hi = transform.InverseTransformPoint(c + g.forward * half);
            sb.Append($"slot{s} on the back: butt at {lo.y:F2} m ({lo.x:+0.00;-0.00} across), muzzle at {hi.y:F2} m ({hi.x:+0.00;-0.00}), {g.forward.y:F2} up; ");
        }
        if (hips) sb.Append($"hip joint at {transform.InverseTransformPoint(hips.position).y:F2} m, head bone at {(head ? transform.InverseTransformPoint(head.position).y : 0):F2} m; ");
        sb.Append(One("holster", holster)); sb.Append(One("sheath", sheath)); if (nades.Count > 0) sb.Append(One("nade0", nades[0]));
        sb.Append($"nades shown {nades.FindAll(n => n && n.gameObject.activeSelf).Count}, carried {(tm ? tm.CarriedLeft : -1)}");
        return sb.ToString();
    }

    void StepGearSpring(int s, float dt, float massFactor, float tgtPitch, float tgtRoll, float tgtLift)
    {
        if (s < 0 || s >= 5) return;
        float omega = 9.5f / Mathf.Max(0.6f, massFactor);
        float damp = 2f * omega * 0.88f; // lightly underdamped for realistic steel-on-webbing feel
        slotPitchV[s] += ((tgtPitch - slotPitch[s]) * omega * omega - slotPitchV[s] * damp) * dt;
        slotPitch[s]  += slotPitchV[s] * dt;
        slotRollV[s]  += ((tgtRoll - slotRoll[s]) * omega * omega - slotRollV[s] * damp) * dt;
        slotRoll[s]   += slotRollV[s] * dt;
        slotLiftV[s]  += ((tgtLift - slotLift[s]) * omega * omega - slotLiftV[s] * damp) * dt;
        slotLift[s]   += slotLiftV[s] * dt;
    }

    Home Keep(Transform g)
    {
        if (!home.TryGetValue(g, out var k)) { k = new Home(); home[g] = k; }
        if (!k.away) { k.lp = g.localPosition; k.lr = g.localRotation; Measure(g, k); k.away = true; }
        return k;
    }

    void Back(Transform g)
    {
        if (!g || !home.TryGetValue(g, out var k) || !k.away) return;
        g.SetLocalPositionAndRotation(k.lp, k.lr); k.away = false;
    }

    /// <summary>The model under the gun was rebuilt (another machine gun, the other SVD muzzle): measure it again.</summary>
    public void Rebuilt(Transform g) { if (g && home.TryGetValue(g, out var k) && k.away) Measure(g, k); }

    /// <summary>The gun's middle (its own frame) and its size (metres), from its meshes.</summary>
    // THE KNIFE ON THE HERO'S CARRIER (owner, 10 Dec 2026, his picture with the red ring: "the real knife, in its sheath,
    // on the upper right of the chest beside the holster"). The Meshy sculpt has a knife moulded into the carrier there,
    // a flat grey lump 2-3 cm proud of the plate. Measured in the mesh (Unity mesh space: x his right, y up, z forward):
    // across 0.11-0.15, up 1.21-1.44, its face 13-14 cm forward where the carrier's is 11. A sheath of dark nylon is laid
    // over it, its back on the carrier's face, and the knife he draws stands in it, handle up, out of its top. The
    // sheath hangs on the bone the carrier there is skinned to, put there once from that bone's bind pose - it moves as
    // the carrier under it does, at no cost a frame.
    /// <summary>The knife in the sheath on the hero's carrier: the blade down inside it, the handle out of its top.</summary>
    public static void SeatKnife(Transform knife, Transform sh)
    {
        if (!knife || !sh) return;
        MeasureLocal(knife, out var c, out var size);
        Vector3 kF = sh.forward, kU = sh.up, kR = sh.right;
        float hl = Mathf.Max(0.08f, size.z - SheathLen + 0.012f);
        var at = sh.position + kF * SheathDepth * 0.5f + kU * (SheathLen * 0.5f + hl - size.z * 0.5f);
        var rot = Quaternion.LookRotation(-kU, size.x <= size.y ? kR : kF);
        knife.rotation = rot; knife.position = at - knife.TransformVector(c);
    }
    public static readonly Vector3 KnifeOnCarrier = new(0.13f, 1.315f, 0.110f);
    public const float SheathLen = 0.235f, SheathWide = 0.062f, SheathDepth = 0.042f;
    Renderer[] sheathRs = new Renderer[0];
    public static string SheathInfo = "none";
    void MeshySheath()
    {
        SkinnedMeshRenderer smr = null;
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.sharedMesh && r.sharedMesh.name.StartsWith(HeroOutfit.MeshName)) { smr = r; break; }
        if (!smr) return;
        var m = smr.sharedMesh; var bones = smr.bones; var bind = m.bindposes; int bi = -1;
        if (m.isReadable)
        {
            // the bone the carrier there is skinned to: the heaviest on the vertex nearest the spot
            var vs = m.vertices; var bw = m.boneWeights; float best = 1e9f; int vi = -1;
            for (int i = 0; i < vs.Length; i++) { float d = (vs[i] - KnifeOnCarrier).sqrMagnitude; if (d < best) { best = d; vi = i; } }
            if (vi >= 0 && vi < bw.Length) bi = bw[vi].boneIndex0;
        }
        if (bi < 0 || bi >= bones.Length || !bones[bi]) bi = System.Array.IndexOf(bones, chest);
        if (bi < 0 || bi >= bind.Length || !bones[bi]) return;
        var bone = bones[bi]; var bp = bind[bi];
        sheath = new GameObject("chest knife sheath").transform; sheath.SetParent(bone, false);
        // (the bind pose takes the mesh's point into the bone's own frame; the sheath's +z out of the carrier, +y up)
        sheath.localPosition = bp.MultiplyPoint3x4(KnifeOnCarrier);
        sheath.localRotation = bp.rotation;
        var ls = bone.lossyScale; sheath.localScale = new Vector3(1f / Mathf.Max(1e-4f, ls.x), 1f / Mathf.Max(1e-4f, ls.y), 1f / Mathf.Max(1e-4f, ls.z));
        var nylon = Rp.Lit("Sheath nylon", new Color(0.33f, 0.285f, 0.21f), 0f, 0.12f);          // (coyote, the carrier's own; black, it read as a hole in him)
        var strap = Rp.Lit("Sheath strap", new Color(0.21f, 0.185f, 0.14f), 0f, 0.16f);
        // the body of the sheath (owner, 10 Dec 2026: "the sheath is plain boxes"): moulded nylon over a hard liner - flat at
        // the back where it lies on the carrier, rounded in front, the blade's shape: full width for the upper third,
        // then narrowing and thinning to a rounded tip with its drain eyelet; a rolled welt round the throat
        Part("sheath body", Loft(SheathLen - 0.004f, y => Mathf.Lerp(0.30f, 1f, Mathf.Sqrt(Mathf.Clamp01(y / 0.62f))), y => Mathf.Lerp(0.45f, 1f, Mathf.Sqrt(Mathf.Clamp01(y / 0.55f))), 1f, 18, true), nylon, new Vector3(0, -0.002f, 0));
        Part("sheath throat", Loft(0.013f, y => 1f, y => 1f, 1.09f, 2, false), strap, new Vector3(0, SheathLen * 0.5f - 0.0065f, -0.0015f));
        Shapes.Prim(PrimitiveType.Cylinder, "sheath eyelet", sheath, Rp.Lit("Sheath snap", new Color(0.05f, 0.05f, 0.05f), 0.7f, 0.45f), new Vector3(0, -SheathLen * 0.5f + 0.016f, SheathDepth * 0.55f), new Vector3(0.006f, 0.0015f, 0.006f)).localRotation = Quaternion.Euler(90, 0, 0);
        Shapes.Prim(PrimitiveType.Cube, "sheath keeper", sheath, strap, new Vector3(0, SheathLen * 0.5f + 0.014f, SheathDepth + 0.004f), new Vector3(SheathWide * 0.55f, 0.034f, 0.006f));
        Shapes.Prim(PrimitiveType.Cube, "sheath snap", sheath, Rp.Lit("Sheath snap", new Color(0.05f, 0.05f, 0.05f), 0.7f, 0.45f), new Vector3(0, SheathLen * 0.5f + 0.004f, SheathDepth + 0.008f), new Vector3(0.012f, 0.012f, 0.004f));
        // two MOLLE straps across, as it is worn on the panel
        for (int i = 0; i < 2; i++) Shapes.Prim(PrimitiveType.Cube, "sheath molle " + i, sheath, strap, new Vector3(0, -0.02f - i * 0.05f, SheathDepth + 0.002f), new Vector3(SheathWide + 0.006f, 0.022f, 0.004f));
        sheathRs = sheath.GetComponentsInChildren<Renderer>(true);
        SheathInfo = $"on bone {bone.name} (mesh readable {m.isReadable}), at chest+{transform.InverseTransformPoint(sheath.position) - transform.InverseTransformPoint(chest.position)}";
    }

    void Part(string name, Mesh mesh, Material mat, Vector3 at)
    {
        var go = new GameObject(name); go.transform.SetParent(sheath, false); go.transform.localPosition = at;
        go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = mat;
    }
    // a sheath's shell: rings down its length (y, +up), each a section flat at the back (z 0, on the carrier) and round in
    // front (a superellipse), its width and depth from the profiles (0 at the tip, 1 at the throat); closed at the tip
    static Mesh Loft(float len, System.Func<float, float> wide, System.Func<float, float> deep, float grow, int rings, bool tip)
    {
        const int Ring = 20; var v = new List<Vector3>(); var t = new List<int>(); var uv = new List<Vector2>();
        for (int r = 0; r <= rings; r++)
        {
            float u = r / (float)rings, y = -len * 0.5f + len * u;
            float w = SheathWide * 0.5f * wide(u) * grow, d = SheathDepth * deep(u) * grow;
            for (int k = 0; k < Ring; k++)
            {
                float a = k / (float)Ring * Mathf.PI * 2f, c = Mathf.Cos(a), sn = Mathf.Sin(a);
                float x = w * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.5f);
                float z = sn >= 0 ? d * 0.5f + d * 0.5f * Mathf.Pow(sn, 0.6f) : d * 0.5f * (1f - Mathf.Pow(-sn, 3f));      // round in front, near flat behind
                v.Add(new Vector3(x, y, z)); uv.Add(new Vector2(k / (float)Ring, u));
            }
        }
        for (int r = 0; r < rings; r++) for (int k = 0; k < Ring; k++)
        {
            int a = r * Ring + k, b = r * Ring + (k + 1) % Ring, c = a + Ring, e = b + Ring;
            t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(e);
        }
        // the ends: the tip a rounded point, the throat open (the guard sits in it) - closed flat under the welt
        int bot = v.Count; v.Add(new Vector3(0, -len * 0.5f - (tip ? SheathWide * 0.08f : 0f), SheathDepth * 0.3f)); uv.Add(new Vector2(0.5f, 0));
        int top = v.Count; v.Add(new Vector3(0, len * 0.5f, SheathDepth * 0.5f * grow)); uv.Add(new Vector2(0.5f, 1));
        for (int k = 0; k < Ring; k++) { int a = k, b = (k + 1) % Ring; t.Add(bot); t.Add(a); t.Add(b); int c = rings * Ring + k, e = rings * Ring + (k + 1) % Ring; t.Add(top); t.Add(e); t.Add(c); }
        var m = new Mesh { name = "Sheath shell" }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    public static void MeasureLocal(Transform g, out Vector3 centre, out Vector3 size) { var k = new Home(); Measure(g, k); centre = k.centre; size = k.size; }

    // its middle and its size in its own frame, from the meshes
    static void Measure(Transform g, Home k)
    {
        var inv = g.worldToLocalMatrix; Vector3 mn = Vector3.one * 1e9f, mx = -mn; bool any = false;
        foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh) continue; var b = mf.sharedMesh.bounds; var m = inv * mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = m.MultiplyPoint3x4(c); mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); any = true;
            }
        }
        if (!any) { k.centre = Vector3.zero; k.size = Vector3.one * 0.1f; return; }
        var sc = g.lossyScale;
        k.centre = (mn + mx) * 0.5f; k.size = Vector3.Scale(mx - mn, sc);
    }

    // its middle at 'at', the muzzle (+z) along 'along', lying flat against him (its thin side, x, against the body)
    void Lay(Transform g, Home k, Vector3 at, Vector3 along, Vector3 up = default)
    {
        if (up == default) up = Vector3.Cross(transform.forward, along);
        var rot = Quaternion.LookRotation(along, up);
        g.rotation = rot; g.position = at - g.TransformVector(k.centre);
    }
}
