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
    public const float FillShare = 0.60f, RimShare = 0.22f, BounceShare = 0.34f;
    Light fill, rim, bounce; Transform head; ThirdPersonCamera rig; Camera cam;
    public static string Info = "";

    void Start()
    {
        var anim = GetComponentInChildren<Animator>();
        head = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
        if (!head) { enabled = false; return; }
        int n = 0;
        foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { r.gameObject.layer = Layer; n++; }
        // (owner, Dec 2026, the documentary-look brief: "one system for every character"): the character skin lights every
        // man - the hero, his squad, the enemy - with a fill and a sky rim of its own (CharacterLook), so these three are
        // not made; they stay for "-lookbefore" and for a build without the character skin
        if (CharacterLook.Active) { Info = $"{n} renderers of his on layer {Layer}; his lamps off - CharacterLook lights every character"; enabled = false; return; }
        rig = FindFirstObjectByType<ThirdPersonCamera>();
        fill = Make("Hero fill", 1.6f); rim = Make("Hero rim", 1.2f); bounce = Make("Hero bounce", 1.5f);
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
    public static void From(Vector3 eye) { if (inst && inst.fill) { inst.fill.enabled = inst.rim.enabled = inst.bounce.enabled = true; inst.Place(eye); } }

    void LateUpdate()
    {
        if (!cam || !cam.isActiveAndEnabled) cam = Camera.main;
        bool show = cam && !(rig && rig.firstPerson);
        fill.enabled = rim.enabled = bounce.enabled = show;
        if (show) Place(cam.transform.position);
    }

    void Place(Vector3 eye)
    {
        var sun = RenderSettings.sun;
        float power = sun ? sun.intensity : 1f; Color tone = sun ? Color.Lerp(sun.color, Color.white, 0.7f) : Color.white;
        // (measured Dec 2026 at every time of day: following the sun all the way, his shaded cheek stood at 0.28 at dawn but
        // 0.75 at noon and 0.55 at sunset, with the lit side burnt white - the camera's exposure already follows the sun, so
        // these three do not need to. They follow it up to the dawn's strength and stay there)
        power = Mathf.Min(power, 0.20f);   // 0.75 while the scene occlusion still sat on his skin; without it that burnt him
        if (TimeOfDay.Name == "MIDNIGHT") power *= 0.75f;          // moonlight: the eye is already opened up 1.5 stops (0.45 left his jaw and neck at 0.10)
        Vector3 h = head.position + Vector3.up * 0.04f;            // between the eyes
        Vector3 toCam = eye - h; toCam.y = 0;
        toCam = toCam.sqrMagnitude > 1e-4f ? toCam.normalized : -transform.forward;
        // fill: from the camera's side, 30 degrees round towards his face, a little above the eyes, 0.8 m off
        Vector3 face = transform.forward; face.y = 0; face.Normalize();
        Vector3 fd = Vector3.Slerp(toCam, face, 0.3f).normalized;
        // (measured Dec 2026 on his face in the game: forehead 0.77, the shaded cheek 0.24, jaw 0.11, neck 0.07 - the fill sat
        // above his eyes on the sun's own side, so it lit what the sun already lit and left the jaw and neck black. It is
        // turned a little away from the sun and brought down to the height of his eyes)
        if (sun) { Vector3 toSun = -sun.transform.forward; toSun.y = 0; if (toSun.sqrMagnitude > 1e-4f) { fd = fd - toSun.normalized * 0.45f; fd.y = 0; fd = fd.sqrMagnitude > 1e-4f ? fd.normalized : toCam; } }
        fill.transform.position = h + fd * 0.8f + Vector3.up * 0.08f;
        fill.intensity = FillShare * power; fill.color = tone;
        // rim: behind him from the camera, high, close
        rim.transform.position = h - toCam * 0.55f + Vector3.up * 0.4f;
        // bounce: the light off the ground and his own chest, from below and in front - under the brows, the nose, the jaw and
        // down his neck to the collar, where neither the sun nor the fill reach; warm, as skin lit through skin is
        bounce.transform.position = h + Vector3.Slerp(toCam, face, 0.5f).normalized * 0.55f - Vector3.up * 0.50f;
        bounce.intensity = BounceShare * power; bounce.color = Color.Lerp(tone, new Color(1f, 0.80f, 0.68f), 0.6f);
        rim.intensity = RimShare * power; rim.color = Color.Lerp(tone, new Color(1f, 0.93f, 0.82f), 0.5f);
    }

    public string Describe() => fill ? $"{Info}; fill {fill.intensity:F2} at {(fill.transform.position - head.position).magnitude:F2} m, rim {rim.intensity:F2}, bounce {bounce.intensity:F2}, on {fill.enabled}" : "off";
}
