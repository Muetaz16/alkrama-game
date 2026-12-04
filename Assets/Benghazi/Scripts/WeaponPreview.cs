using UnityEngine;

// The picture of a weapon in the armoury screen: not a drawing but the weapon itself - the same model the player
// will hold - on a stand of its own high above the map, lit by two lamps and photographed from the side by a
// camera of its own into a texture. It turns slowly a little either way, so its shape reads.
//
// Fourteen things can be shown (the 14th: the M249 with its 4x sight): AK-47, the PKM and the M249 SAW each in three versions (iron sights, holographic sight,
// red-dot sight), the SVD Dragunov (with its flash hider), the RPG-7, the three hand grenades (frag, stun, smoke) and
// the SVD with its suppressor. The camera only runs while a menu is asking for the picture.
public static class WeaponPreview
{
    public const int Count = 14;
    /// <summary>What each entry is: the weapon's number in the game and, for the PKM, which sight is on it.</summary>
    public static readonly (int weapon, int optic, int kind)[] Entry = { (0, 0, 0), (3, 0, 0), (3, 1, 0), (3, 2, 0), (3, 0, 1), (3, 1, 1), (3, 2, 1), (1, 0, 0), (4, 0, 0), (9, 0, 0), (9, 0, 1), (9, 0, 2), (1, 1, 0), (3, 3, 1) };

    public static int Index(int weapon, int optic, int kind = 0) => weapon == 9 ? 9 + Mathf.Clamp(kind, 0, 2) : weapon == 0 ? 0 : weapon == 3 ? (kind == 1 && optic == 3 ? 13 : 1 + (kind == 1 ? 3 : 0) + Mathf.Clamp(optic, 0, 2)) : weapon == 1 ? (optic == 1 ? 12 : 7) : 8;

    static Transform root, pivot; static Camera cam; static RenderTexture rt; static Keeper keeper;
    static readonly Transform[] model = new Transform[Count]; static readonly Bounds[] box = new Bounds[Count];
    static int shown = -1;
    static readonly Vector3 Home = new(0, 1500f, 0);

    class Keeper : MonoBehaviour
    {
        public int lastAsked;
        void LateUpdate()
        {
            // nobody asked for the picture this frame or the last: stop photographing
            if (cam && cam.enabled && Time.frameCount > lastAsked + 2) cam.enabled = false;
            // three-quarter view, muzzle towards the lens, swinging slowly a little either way
            if (pivot) pivot.localRotation = Quaternion.Euler(0, 24f + Mathf.Sin(Time.unscaledTime * 0.5f) * 9f, 0) * Quaternion.Euler(-3f, 0, 4f);
        }
    }

    static void Ensure()
    {
        if (root) return;
        root = new GameObject("Weapon preview stand").transform; root.position = Home;
        keeper = root.gameObject.AddComponent<Keeper>();
        pivot = new GameObject("Turntable").transform; pivot.SetParent(root, false);
        for (int i = 0; i < Count; i++)
        {
            var holder = new GameObject("Preview " + i).transform; holder.SetParent(pivot, false);
            var (w, optic, kind) = Entry[i];
            Transform m = w == 0 ? GunFactory.AK(holder) : w == 3 ? GunFactory.MG(holder, kind) : w == 1 ? GunFactory.Svd(holder, optic == 1) : w == 9 ? GunFactory.Grenade(holder, kind) : RpgModel.Build(holder, false);
            if (w == 3) GunFactory.PkmSetOptic(m, optic);
            // its middle on the turntable's axis
            bool any = false; var b = new Bounds();
            foreach (var r in holder.GetComponentsInChildren<Renderer>(false))
            {
                var lb = new Bounds(holder.InverseTransformPoint(r.bounds.center), r.bounds.size);
                if (!any) { b = lb; any = true; } else b.Encapsulate(lb);
            }
            holder.localPosition = -b.center; box[i] = b; model[i] = holder;
            holder.gameObject.SetActive(false);
        }
        var cg = new GameObject("Preview camera"); cg.transform.SetParent(root, false);
        cam = cg.AddComponent<Camera>();
        // a long lens from a little above: the proportions stay true and the gun has depth
        cam.orthographic = false; cam.fieldOfView = Fov; cam.nearClipPlane = 0.1f; cam.farClipPlane = 12f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.022f, 0.026f, 0.032f, 1f);
        cam.allowHDR = false; cam.depth = -50; cam.enabled = false;
        cg.transform.localPosition = ViewDir * 3f; cg.transform.LookAt(root.position);
        rt = new RenderTexture(1920, 800, 24, RenderTextureFormat.ARGB32) { name = "Weapon preview", antiAliasing = 8 };
        cam.targetTexture = rt;
        // studio backdrop: a pool of light behind the gun fading to black, and a soft shadow on the table under it
        backdrop = Sheet("Preview backdrop", Glow(new Color(0.20f, 0.22f, 0.25f), 1f), new Vector3(-1.6f, 0.1f, 0), Quaternion.LookRotation(Vector3.left), new Vector3(5.5f, 2.6f, 1));
        shadow = Sheet("Preview shadow", Glow(Color.black, 0.62f), Vector3.zero, Quaternion.LookRotation(Vector3.down, Vector3.forward), new Vector3(0.5f, 1.7f, 1));
        shadow.SetParent(pivot, false);
        // three lamps: a warm key over the lens, a strong cold rim from behind that draws the edges of the steel, a low fill
        Lamp(new Vector3(2.4f, 1.9f, 1.3f), new Color(1f, 0.95f, 0.88f), 3.6f);
        Lamp(new Vector3(-1.3f, 1.5f, -1.6f), new Color(0.70f, 0.82f, 1f), 4.2f);
        Lamp(new Vector3(1.4f, -0.8f, -1.5f), new Color(0.8f, 0.84f, 0.95f), 0.9f);
        Lamp(new Vector3(0.6f, 2.4f, 0.2f), new Color(1f, 0.98f, 0.95f), 1.4f);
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

    static void Lamp(Vector3 at, Color c, float power)
    {
        var g = new GameObject("Preview lamp"); g.transform.SetParent(root, false); g.transform.localPosition = at;
        var l = g.AddComponent<Light>(); l.type = LightType.Point; l.range = 7f; l.color = c; l.intensity = power; l.shadows = LightShadows.None;
    }

    /// <summary>The picture of entry i (see Entry). Call it every frame the picture is on the screen.</summary>
    public static Texture Picture(int i)
    {
        Ensure();
        i = Mathf.Clamp(i, 0, Count - 1);
        if (i != shown)
        {
            for (int k = 0; k < Count; k++) model[k].gameObject.SetActive(k == i);
            shown = i;
            // the frame fits the longest weapon a little loosely, so they keep their sizes against each other
            bool small = Entry[i].weapon == 9;
            float len = Mathf.Max(box[i].size.z, small ? 0.30f : 0.9f), tall = Mathf.Max(box[i].size.y, small ? 0.13f : 0.2f);
            float half = Mathf.Max(len * 0.54f / cam.aspect, tall * 0.70f), dist = half / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
            cam.transform.localPosition = ViewDir * dist; cam.transform.LookAt(root.position);
            if (shadow) { shadow.localPosition = new Vector3(0, -box[i].size.y * 0.5f - 0.03f, 0); shadow.localScale = small ? new Vector3(0.16f, 0.16f, 1) : new Vector3(0.55f, len * 1.25f, 1); }
        }
        keeper.lastAsked = Time.frameCount;
        if (!cam.enabled) cam.enabled = true;
        return rt;
    }
}
