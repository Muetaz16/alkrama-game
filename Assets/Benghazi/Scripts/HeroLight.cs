using UnityEngine;

// The hero's portrait light (owner, Dec 2026: his face, beard, eyes and chestnut hair to read in the game's light
// without black shadows or a flat wash). The scene's own light - sun, sky, the warm bounce off the sand (TimeOfDay) -
// is the owner's and stays as it is; this adds two small lights that touch nothing but him:
//   fill  from the camera's side, a little above his eyes: lifts the shaded side of his face to about a third of the
//         sun, so the sockets, the nose and the jaw keep their shape and never go black (a key-to-fill of ~3:1)
//   rim   from behind and above, on the far side from the camera: a thin edge of light along his hair and shoulders,
//         so the cut and the colour of his hair show against a dark wall or smoke
// Both are unshadowed point lights of a metre or so, and their culling mask is a layer only his own body is on (his
// skinned meshes: body, uniform, slings), so walls, cars, the squad and the gun in his hands are not lit by them.
// They follow the sun's strength and colour, so they never glow at night or out of a shadowed doorway; in first
// person (where his body draws only its shadow) they are off. Cost: two per-object lights on one renderer.
[DefaultExecutionOrder(250)]                       // after PlayerBodyPose (200) has posed his head
public class HeroLight : MonoBehaviour
{
    public const int Layer = 29;                    // unused by anything else (TechProbe borrows 31)
    public const float FillShare = 0.30f, RimShare = 0.22f;
    Light fill, rim; Transform head; ThirdPersonCamera rig; Camera cam;
    public static string Info = "";

    void Start()
    {
        var anim = GetComponentInChildren<Animator>();
        head = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
        if (!head) { enabled = false; return; }
        int n = 0;
        foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { r.gameObject.layer = Layer; n++; }
        rig = FindFirstObjectByType<ThirdPersonCamera>();
        fill = Make("Hero fill", 1.6f); rim = Make("Hero rim", 1.2f);
        Info = $"{n} renderers of his on layer {Layer}";
    }

    Light Make(string name, float range)
    {
        var go = new GameObject(name); go.transform.SetParent(transform, false);
        var l = go.AddComponent<Light>();
        l.type = LightType.Point; l.range = range; l.shadows = LightShadows.None; l.cullingMask = 1 << Layer;
        l.renderMode = LightRenderMode.ForcePixel;
        return l;
    }

    static HeroLight inst;
    void OnEnable() => inst = this;
    // a camera of its own (HeroProbe's pictures) places the lights for where it stands, for that one render
    public static void From(Vector3 eye) { if (inst && inst.fill) { inst.fill.enabled = inst.rim.enabled = true; inst.Place(eye); } }

    void LateUpdate()
    {
        if (!cam || !cam.isActiveAndEnabled) cam = Camera.main;
        bool show = cam && !(rig && rig.firstPerson);
        fill.enabled = rim.enabled = show;
        if (show) Place(cam.transform.position);
    }

    void Place(Vector3 eye)
    {
        var sun = RenderSettings.sun;
        float power = sun ? sun.intensity : 1f; Color tone = sun ? Color.Lerp(sun.color, Color.white, 0.5f) : Color.white;
        if (TimeOfDay.Name == "MIDNIGHT") power *= 0.45f;          // moonlight: the eye is already opened up 1.5 stops
        Vector3 h = head.position + Vector3.up * 0.04f;            // between the eyes
        Vector3 toCam = eye - h; toCam.y = 0;
        toCam = toCam.sqrMagnitude > 1e-4f ? toCam.normalized : -transform.forward;
        // fill: from the camera's side, 30 degrees round towards his face, a little above the eyes, 0.8 m off
        Vector3 face = transform.forward; face.y = 0; face.Normalize();
        Vector3 fd = Vector3.Slerp(toCam, face, 0.3f).normalized;
        fill.transform.position = h + fd * 0.8f + Vector3.up * 0.25f;
        fill.intensity = FillShare * power; fill.color = tone;
        // rim: behind him from the camera, high, close
        rim.transform.position = h - toCam * 0.55f + Vector3.up * 0.4f;
        rim.intensity = RimShare * power; rim.color = Color.Lerp(tone, new Color(1f, 0.93f, 0.82f), 0.5f);
    }

    public string Describe() => fill ? $"{Info}; fill {fill.intensity:F2} at {(fill.transform.position - head.position).magnitude:F2} m, rim {rim.intensity:F2}, on {fill.enabled}" : "off";
}
