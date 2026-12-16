using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Photo mode (graphics roadmap, 15 Dec 2026). P stops the world and hands a free camera to the player:
//   mouse      look                       W A S D / Q E   move / down, up (Shift x4, Ctrl x0.25)
//   wheel      field of view (10-90 deg)  F               depth of field on/off
//   [ ]        aperture f/1.4 - f/16      , .             focus distance (0.3 - 200 m)
//   T G        time of day +- 15 min      Z X             roll
//   Enter/F12  save the picture at twice the screen (no HUD in it), into Photos/ beside the game
//   H          hide this help               P / Esc       back to the game, where it was
// The game is held the way the pause menu holds it (time scale 0, the player's input taken, ControlGuard sees it as
// a rightful hold), and everything is put back on the way out. The picture is rendered by the photo camera into its
// own target, so no IMGUI or canvas is ever in it.
public class PhotoMode : MonoBehaviour
{
    public static bool Active { get; private set; }
    static PhotoMode inst;

    Camera cam, mainCam; Camera[] offCams; bool[] offWas;
    Volume dofVol; DepthOfField dof;
    float yaw, pitch, roll, fov = 50f, focus = 8f, aperture = 2.8f; bool dofOn, help = true;
    float timeScaleWas; bool pcWas, wcWas, rigWas; PlayerController pc; WeaponController wc; ThirdPersonCamera rig;
    Canvas[] canvases; bool[] canvasWas;
    string lastSaved = ""; float savedAt = -10f; CursorLockMode lockWas; bool cursorWas;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active = false; inst = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (inst || System.Environment.CommandLine.Contains("-batchmode")) return;
        var go = new GameObject("PhotoMode"); DontDestroyOnLoad(go); inst = go.AddComponent<PhotoMode>();
    }

    void Update()
    {
        var k = Keyboard.current; if (k == null) return;
        if (!Active)
        {
            if (k.pKey.wasPressedThisFrame && !GameStart.MenuOpen && Time.timeScale > 0.01f && Camera.main) Enter();
            return;
        }
        if (k.pKey.wasPressedThisFrame || k.escapeKey.wasPressedThisFrame) { Exit(); return; }
        Drive(k);
        if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.f12Key.wasPressedThisFrame) Save();
    }

    void Enter()
    {
        mainCam = Camera.main;
        pc = FindFirstObjectByType<PlayerController>(); wc = FindFirstObjectByType<WeaponController>(); rig = FindFirstObjectByType<ThirdPersonCamera>();
        timeScaleWas = Time.timeScale; Time.timeScale = 0f;
        if (pc) { pcWas = pc.externalInput; pc.externalInput = true; }
        if (wc) { wcWas = wc.externalInput; wc.externalInput = true; }
        if (rig) { rigWas = rig.externalInput; rig.externalInput = true; }

        var go = new GameObject("Photo camera"); cam = go.AddComponent<Camera>(); cam.CopyFrom(mainCam);
        var src = mainCam.GetUniversalAdditionalCameraData(); var cd = cam.GetUniversalAdditionalCameraData();
        cd.renderPostProcessing = true; cd.antialiasing = src.antialiasing; cd.antialiasingQuality = src.antialiasingQuality;
        cd.volumeLayerMask = src.volumeLayerMask | 1; cd.dithering = true; cd.renderShadows = true; cd.renderType = CameraRenderType.Base;
        cam.depth = 100f; cam.nearClipPlane = 0.05f; cam.farClipPlane = Mathf.Max(mainCam.farClipPlane, 2000f);
        cam.cullingMask = mainCam.cullingMask; fov = mainCam.fieldOfView; cam.fieldOfView = fov;
        go.transform.SetPositionAndRotation(mainCam.transform.position, mainCam.transform.rotation);
        var e = go.transform.eulerAngles; yaw = e.y; pitch = e.x > 180f ? e.x - 360f : e.x; roll = 0f;
        // every other camera off while the photo camera draws (the gun overlay included)
        offCams = Camera.allCameras; offWas = new bool[offCams.Length];
        for (int i = 0; i < offCams.Length; i++) { offWas[i] = offCams[i].enabled; if (offCams[i] != cam) offCams[i].enabled = false; }
        canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None); canvasWas = new bool[canvases.Length];
        for (int i = 0; i < canvases.Length; i++) { canvasWas[i] = canvases[i].enabled; canvases[i].enabled = false; }

        var vg = new GameObject("Photo DOF") { layer = 0 }; dofVol = vg.AddComponent<Volume>(); dofVol.isGlobal = true; dofVol.priority = 1000f;
        var prof = ScriptableObject.CreateInstance<VolumeProfile>(); dofVol.sharedProfile = prof;
        dof = prof.Add<DepthOfField>(true); dof.mode.Override(DepthOfFieldMode.Bokeh); dof.focalLength.Override(50f);
        dofOn = false; ApplyDof();
        lockWas = Cursor.lockState; cursorWas = Cursor.visible; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        Active = true;
    }

    void Exit()
    {
        Active = false;
        if (offCams != null) for (int i = 0; i < offCams.Length; i++) if (offCams[i]) offCams[i].enabled = offWas[i];
        if (canvases != null) for (int i = 0; i < canvases.Length; i++) if (canvases[i]) canvases[i].enabled = canvasWas[i];
        if (cam) Destroy(cam.gameObject); if (dofVol) { Destroy(dofVol.sharedProfile); Destroy(dofVol.gameObject); }
        if (pc) pc.externalInput = pcWas; if (wc) wc.externalInput = wcWas; if (rig) rig.externalInput = rigWas;
        Time.timeScale = timeScaleWas > 0.01f ? timeScaleWas : 1f;
        Cursor.lockState = lockWas; Cursor.visible = cursorWas;
    }

    void Drive(Keyboard k)
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        var m = Mouse.current;
        if (m != null)
        {
            var d = m.delta.ReadValue(); yaw += d.x * 0.08f * (fov / 50f); pitch = Mathf.Clamp(pitch - d.y * 0.08f * (fov / 50f), -89f, 89f);
            float s = m.scroll.ReadValue().y; if (Mathf.Abs(s) > 0.01f) fov = Mathf.Clamp(fov * Mathf.Pow(0.92f, Mathf.Sign(s)), 10f, 90f);
        }
        if (k.zKey.isPressed) roll += 30f * dt; if (k.xKey.isPressed) roll -= 30f * dt;
        var rot = Quaternion.Euler(pitch, yaw, roll);
        float sp = 4f * (k.leftShiftKey.isPressed ? 4f : 1f) * (k.leftCtrlKey.isPressed ? 0.25f : 1f);
        var mv = Vector3.zero;
        if (k.wKey.isPressed) mv += Vector3.forward; if (k.sKey.isPressed) mv += Vector3.back;
        if (k.dKey.isPressed) mv += Vector3.right; if (k.aKey.isPressed) mv += Vector3.left;
        var pos = cam.transform.position + rot * mv * sp * dt;
        if (k.eKey.isPressed) pos += Vector3.up * sp * dt; if (k.qKey.isPressed) pos -= Vector3.up * sp * dt;
        cam.transform.SetPositionAndRotation(pos, rot); cam.fieldOfView = fov;
        if (k.fKey.wasPressedThisFrame) dofOn = !dofOn;
        if (k.leftBracketKey.wasPressedThisFrame) aperture = Mathf.Max(1.4f, aperture / 1.41421f);
        if (k.rightBracketKey.wasPressedThisFrame) aperture = Mathf.Min(16f, aperture * 1.41421f);
        if (k.commaKey.isPressed) focus = Mathf.Max(0.3f, focus * (1f - 1.2f * dt));
        if (k.periodKey.isPressed) focus = Mathf.Min(200f, focus * (1f + 1.2f * dt));
        if (k.hKey.wasPressedThisFrame) help = !help;
        if (TimeOfDaySystem.Active)
        {
            if (k.tKey.wasPressedThisFrame) TimeOfDaySystem.Instance.hours = Mathf.Repeat(TimeOfDaySystem.Instance.hours + 0.25f, 24f);
            if (k.gKey.wasPressedThisFrame) TimeOfDaySystem.Instance.hours = Mathf.Repeat(TimeOfDaySystem.Instance.hours - 0.25f, 24f);
        }
        ApplyDof();
    }

    void ApplyDof()
    {
        if (!dof) return;
        dof.active = dofOn; dof.focusDistance.Override(focus); dof.aperture.Override(aperture);
        dof.focalLength.Override(Mathf.Clamp(24f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.5f, 12f, 300f));      // (the lens that gives this field of view on full frame)
    }

    void Save()
    {
        int W = Screen.width * 2, H = Screen.height * 2;
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
        var was = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = was;
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
        RenderTexture.active = prev; rt.Release(); Destroy(rt);
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Photos")); Directory.CreateDirectory(dir);
        lastSaved = Path.Combine(dir, $"benghazi_{System.DateTime.Now:yyyyMMdd_HHmmss}.png");
        File.WriteAllBytes(lastSaved, tex.EncodeToPNG()); Destroy(tex); savedAt = Time.unscaledTime;
    }

    void OnGUI()
    {
        if (!Active) return;
        var st = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Screen.height * 0.018f) };
        if (help)
        {
            string tod = TimeOfDaySystem.Active ? $"{TimeOfDaySystem.Clock(TimeOfDaySystem.Instance.hours)}" : "-";
            string t = $"PHOTO MODE   fov {fov:F0}°   {(dofOn ? $"DOF f/{aperture:F1} at {focus:F1} m" : "DOF off")}   time {tod}\n" +
                       "mouse look · WASD/QE move (Shift fast, Ctrl slow) · wheel fov · F dof · [ ] aperture · , . focus · T G time · Z X roll · Enter save · H hide · P back";
            GUI.color = new Color(0, 0, 0, 0.75f); GUI.Label(new Rect(22, 22, Screen.width, 80), t, st);
            GUI.color = Color.white; GUI.Label(new Rect(20, 20, Screen.width, 80), t, st);
        }
        if (Time.unscaledTime - savedAt < 3f) { GUI.color = Color.white; GUI.Label(new Rect(20, Screen.height - 50, Screen.width, 40), "saved " + lastSaved, st); }
    }

    void OnDestroy() { if (Active) Exit(); }
}
