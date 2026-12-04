using UnityEngine;

// STRICT RULE 1 (README): the player is never left unable to move. Every cinematic, the pause menu and the truck's
// gun take the controls away and give them back by restoring what they found - and when two of them overlap (a pause
// during a cinematic, the landing shot during the BTR's), the one that ends last restores "frozen" and leaves him held
// for good, the camera stuck where the shot left it (the owner's picture: his own back, unable to move).
// The guard: when nothing that may hold him is running, whatever still holds him is let go - the feet, the gun, the
// camera, the first-person rifle - half a second after the last holder ended.
[DefaultExecutionOrder(900)]
public class ControlGuard : MonoBehaviour
{
    public static int Released;
    public static string Last = "";
    PlayerController pc; WeaponController wc; PlayerHealth ph; CharacterController cc; ThirdPersonCamera rig;
    float heldFor;
    static readonly bool Probing = System.Environment.CommandLine.Contains("probe") || System.Environment.CommandLine.Contains("-autotest") || System.Environment.CommandLine.Contains("-fullplaytest");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Released = 0; Last = ""; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var p = FindFirstObjectByType<PlayerController>();
        if (p && !p.GetComponent<ControlGuard>()) p.gameObject.AddComponent<ControlGuard>();
    }

    void Awake() { pc = GetComponent<PlayerController>(); wc = GetComponent<WeaponController>(); ph = GetComponent<PlayerHealth>(); cc = GetComponent<CharacterController>(); }

    /// <summary>Something that may rightly hold the player is running.</summary>
    static bool Busy(PlayerHealth ph) =>
        GameStart.MenuOpen || Time.timeScale < 0.01f || (ph && ph.Dead)
        || BattleSupport.Cine || MissionDirector.CineCam || MountedGun.On || MountedGun.Cine || DiverIntro.Running;

    void LateUpdate()
    {
        if (!pc) return;
        if (!rig) rig = FindFirstObjectByType<ThirdPersonCamera>();
        bool held = pc.frozen || (wc && wc.frozen) || ThirdPersonCamera.Hold || !pc.enabled || (cc && !cc.enabled)
                 || (!Probing && (pc.externalInput || (wc && wc.externalInput) || (rig && rig.externalInput)));
        if (!held || Busy(ph)) { heldFor = 0; return; }
        heldFor += Time.unscaledDeltaTime;
        if (heldFor < 0.5f) return;
        heldFor = 0; Released++;
        Last = $"frozen {pc.frozen}, gun {(wc && wc.frozen)}, camera held {ThirdPersonCamera.Hold}, feet off {!pc.enabled}, input taken {pc.externalInput}";
        Debug.Log("[guard] the player was left held with nothing holding him (" + Last + "): control given back");
        pc.frozen = false; if (!pc.enabled) pc.enabled = true; if (cc && !cc.enabled) cc.enabled = true;
        if (wc) { wc.frozen = false; if (wc.View) wc.View.visible = wc.FirstPersonBody; }
        ThirdPersonCamera.Hold = false;
        if (!Probing) { pc.externalInput = false; if (wc) wc.externalInput = false; if (rig) rig.externalInput = false; }
    }
}
