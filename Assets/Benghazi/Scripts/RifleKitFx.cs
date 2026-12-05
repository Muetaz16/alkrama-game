using UnityEngine;
using UnityEngine.InputSystem;

// What the rifle's barrel accessories do in the field (GunRifleKit builds them; the armoury fits them):
//   the laser  a red dot where the bore points - on whatever it falls on, out to 150 m - while the rifle is in his
//              hands and he is not on the sights (the eye is then on the optic: the dot would only be in the way)
//   the light  a white beam from its lens, switched with L (the gamepad's d-pad left); a press makes it lit or dark,
//              and it stays so through the mission until pressed again
// Both from the gun he is seen to hold: the one in the first-person view, or the one in his hands in the third person.
// The cost: one ray a frame for the dot; one spot light without shadows while the light is lit; the point on the gun
// is looked up again only when the gun in the hands has changed (half a second apart at most).
public class RifleKitFx : MonoBehaviour
{
    WeaponController gun;
    Transform beam; float nextLook;
    Light lamp; Transform dot; Material dotMat;
    Renderer lens; Material lensOff, lensOn;
    readonly RaycastHit[] hits = new RaycastHit[8];
    public static bool LightOn;                           // (the tests read it and set it)
    public bool DotShown => dot && dot.gameObject.activeSelf;
    public Vector3 DotAt => dot ? dot.position : Vector3.zero;
    public bool LampLit => lamp && lamp.enabled;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { LightOn = false; }

    public void Init(WeaponController g) { gun = g; }

    void Start()
    {
        var lg = new GameObject("weapon light"); lamp = lg.AddComponent<Light>();
        lamp.type = LightType.Spot; lamp.range = 42f; lamp.spotAngle = 34f; lamp.innerSpotAngle = 12f;
        lamp.intensity = 9f; lamp.color = new Color(1f, 0.96f, 0.88f); lamp.shadows = LightShadows.None; lamp.enabled = false;
        // the dot: a small red glow facing the eye, its size kept to a few pixels at any distance
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "laser dot"; q.layer = 2;
        Destroy(q.GetComponent<Collider>());
        dotMat = new Material(Rp.Fx) { name = "LaserDot", mainTexture = DotTexture(32), color = new Color(1f, 0.12f, 0.08f, 0.95f) };
        var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = dotMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        dot = q.transform; dot.gameObject.SetActive(false);
    }

    void OnDestroy() { if (lamp) Destroy(lamp.gameObject); if (dot) Destroy(dot.gameObject); }

    void LateUpdate()
    {
        if (!gun) return;
        int side = GunFactory.RifleSideOn;
        bool rifleUp = gun.current == 0 && side > 0 && !GameStart.MenuOpen;
        // the switch: L or the d-pad's left, only with the light fitted
        if (side == 2)
        {
            var k = Keyboard.current; var g = Gamepad.current;
            if ((k != null && k.lKey.wasPressedThisFrame) || (g != null && g.dpad.left.wasPressedThisFrame)) LightOn = !LightOn;
        }
        if (!rifleUp) { Show(false, false); return; }
        if ((!beam || !beam.gameObject.activeInHierarchy) && Time.unscaledTime >= nextLook) { Look(); nextLook = Time.unscaledTime + 0.5f; }
        if (!beam || !beam.gameObject.activeInHierarchy) { Show(false, false); return; }
        bool isLight = beam.parent && beam.parent.name == "rifle light";
        if (isLight)
        {
            Show(false, LightOn);
            if (LightOn) { lamp.transform.SetPositionAndRotation(beam.position, beam.rotation); }
            return;
        }
        // the laser
        var cam = Camera.main;
        if (gun.Aiming || !cam) { Show(false, false); return; }
        var o = beam.position; var d = beam.forward; float best = 150f; bool any = false; Vector3 at = default, n = default;
        int c = Physics.RaycastNonAlloc(o, d, hits, 150f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < c; i++)
            if (hits[i].distance < best && !hits[i].collider.transform.IsChildOf(gun.transform)) { best = hits[i].distance; at = hits[i].point; n = hits[i].normal; any = true; }
        if (!any) { Show(false, false); return; }
        float dist = Vector3.Distance(cam.transform.position, at);
        float size = Mathf.Max(0.012f, dist * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * 0.5f) * 2f / Mathf.Max(1, Screen.height) * 5f);
        dot.position = at + n * 0.004f + (cam.transform.position - at).normalized * 0.01f;
        dot.rotation = Quaternion.LookRotation(dot.position - cam.transform.position);
        dot.localScale = Vector3.one * size;
        Show(true, false);
    }

    void Show(bool dotOn, bool lampOn)
    {
        if (dot && dot.gameObject.activeSelf != dotOn) dot.gameObject.SetActive(dotOn);
        if (lamp && lamp.enabled != lampOn) lamp.enabled = lampOn;
        // the lens glows while lit
        if (lens && lensOn && lensOff) { var want = lampOn ? lensOn : lensOff; if (lens.sharedMaterial != want) lens.sharedMaterial = want; }
    }

    // the beam point on the gun he is seen to hold
    void Look()
    {
        beam = null; lens = null;
        Transform root = gun.FirstPerson && gun.View ? gun.View.transform : gun.HandRifle;
        if (!root) return;
        foreach (var t in root.GetComponentsInChildren<Transform>(false)) if (t.name == "kit beam") { beam = t; break; }
        if (!beam || !beam.parent) return;
        var lt = GunFactory.Find(beam.parent, "rifle light lens"); lens = lt ? lt.GetComponent<Renderer>() : null;
        if (lens)
        {
            if (!lensOff || (lens.sharedMaterial != lensOn && lens.sharedMaterial != lensOff)) lensOff = lens.sharedMaterial;
            if (!lensOn && lensOff) { lensOn = new Material(lensOff) { name = "WeaponLightLensOn" }; lensOn.EnableKeyword("_EMISSION"); lensOn.SetColor("_EmissionColor", new Color(1f, 0.96f, 0.88f) * 6f); }
        }
    }

    static Texture2D DotTexture(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(1f - r); a = a * a * (0.6f + 0.4f * (r < 0.25f ? 1f : 0f));
            px[y * n + x] = new Color32(255, (byte)(r < 0.2f ? 220 : 255), (byte)(r < 0.2f ? 200 : 255), (byte)(a * 255));
        }
        t.SetPixels32(px); t.Apply(false, true); return t;
    }
}
