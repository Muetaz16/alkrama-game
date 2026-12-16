using UnityEngine;
using UnityEngine.Rendering;

// Reflection probes for each time of day (graphics roadmap, 15 Dec 2026). The city had none: glass, wet stone and the
// guns' metal reflected the sky alone, and the shade under a balcony had nothing to fill it. A 3 x 3 field of box-projected
// probes, 48 m apart at 2.5 m over the street, follows the player on a snapped grid; each probe is rendered only when it
// moves or when the light changes (the sun turned more than 3 degrees, or its light or the ambient changed by more than
// 8 %), one probe at a time and one face a frame, so a frame never pays for more than a sixth of one 128 px probe.
// Characters, the first-person gun and arms, and particles are not in the probes. -noprobes turns it off.
public class ReflectionProbeRig : MonoBehaviour
{
    public const int N = 3; public const float Spacing = 48f, Height = 2.5f; public const int Res = 128;
    public static ReflectionProbeRig Instance { get; private set; }
    public static int Renders;                 // probes rendered since the start (for the probes)
    ReflectionProbe[] probes; Vector2Int[] cellOf; bool[] dirty;
    int renderId = -1, rendering = -1; Vector2Int centre = new Vector2Int(int.MinValue, 0);
    Vector3 sunDir; float sunLum, ambLum; float nextCheck;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; Renders = 0; SkyObjects = 0; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Instance || System.Environment.CommandLine.Contains("-noprobes")) return;
        if (!FindFirstObjectByType<PlayerController>()) return;           // menus and preview scenes: none
        Instance = new GameObject("Reflection probes (time of day)").AddComponent<ReflectionProbeRig>();
    }

    void Awake()
    {
        probes = new ReflectionProbe[N * N]; cellOf = new Vector2Int[N * N]; dirty = new bool[N * N];
        int mask = ~0;
        foreach (var name in new[] { "UI", "TransparentFX", "Ignore Raycast", "Water" }) { int l = LayerMask.NameToLayer(name); if (l >= 0 && name != "Water") mask &= ~(1 << l); }
        mask &= ~(1 << ViewModel.GunLayer) & ~(1 << ViewModel.ArmsLayer) & ~(1 << 27);
        for (int i = 0; i < probes.Length; i++)
        {
            var go = new GameObject("probe " + i); go.transform.SetParent(transform, false);
            var p = go.AddComponent<ReflectionProbe>();
            p.mode = ReflectionProbeMode.Realtime; p.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            p.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            p.resolution = Res; p.hdr = true; p.boxProjection = true; p.blendDistance = 6f; p.importance = 1;
            p.size = new Vector3(Spacing + 8f, 30f, Spacing + 8f); p.center = new Vector3(0, 30f * 0.5f - Height, 0);
            p.nearClipPlane = 0.3f; p.farClipPlane = 400f; p.shadowDistance = 0f;      // (no shadow pass in the probes: at 128 px a rough reflection does not show it, and it halves their cost) p.cullingMask = mask;
            p.clearFlags = ReflectionProbeClearFlags.Skybox;
            probes[i] = p;
        }
    }

    static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

    // Per-object probe choice: an object takes the probe its bounds fall in. The sky dome, the cloud and fog layers and
    // the smoke are huge or hang in the air: given a street probe with box projection they showed a disc of the street
    // in the sky round the probe (first build of the rig). Those keep the sky's reflection.
    float nextScan = 3f; int scans;
    void ScanSkyObjects()
    {
        int n = 0;
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r.reflectionProbeUsage == ReflectionProbeUsage.Off) continue;
            bool air = r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer || r is BillboardRenderer || r.bounds.extents.magnitude > 150f;
            if (!air) foreach (var m in r.sharedMaterials) if (m && m.renderQueue >= (int)RenderQueue.Transparent) { air = true; break; }   // (every slot, not the first only)
            if (!air) continue;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off; n++;
        }
        SkyObjects += n;
    }
    public static int SkyObjects; float nextRescan;

    void Update()
    {
        if (scans < 3 && Time.timeSinceLevelLoad > nextScan) { ScanSkyObjects(); scans++; nextScan = Time.timeSinceLevelLoad + (scans == 1 ? 20f : 60f); }
        var cam = Camera.main; if (!cam) return;
        var at = cam.transform.position;
        var c = new Vector2Int(Mathf.RoundToInt(at.x / Spacing), Mathf.RoundToInt(at.z / Spacing));
        if (c != centre)
        {
            centre = c;
            for (int i = 0; i < probes.Length; i++)
            {
                var cell = new Vector2Int(c.x + i % N - N / 2, c.y + i / N - N / 2);
                if (cell == cellOf[i] && probes[i].texture) continue;
                // keep a probe that already sits in a cell of the new field: give it the cell it has
                cellOf[i] = cell; dirty[i] = true;
                float y = at.y - 1.6f + Height;      // (street level under the eye: a ray from above would land on the roofs)
                probes[i].transform.position = new Vector3(cell.x * Spacing, y, cell.y * Spacing);
            }
        }
        if (Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + 0.5f;
            var sun = RenderSettings.sun;
            Vector3 d = sun ? sun.transform.forward : Vector3.down; float sl = sun ? Lum(sun.color) * sun.intensity : 0f;
            float al = Lum(RenderSettings.ambientSkyColor) + Lum(RenderSettings.ambientEquatorColor);
            bool changed = Vector3.Angle(d, sunDir) > 3f || Mathf.Abs(sl - sunLum) > 0.08f * Mathf.Max(sunLum, 0.05f) || Mathf.Abs(al - ambLum) > 0.08f * Mathf.Max(ambLum, 0.05f);
            if (changed) { sunDir = d; sunLum = sl; ambLum = al; for (int i = 0; i < dirty.Length; i++) dirty[i] = true;
                           if (Time.timeSinceLevelLoad > nextRescan) { ScanSkyObjects(); nextRescan = Time.timeSinceLevelLoad + 15f; } }   // (a new hour can bring its own air - the night's mist - made after the first scans)
        }
        // one probe at a time, the nearest dirty first
        if (rendering >= 0 && renderId >= 0 && !probes[rendering].IsFinishedRendering(renderId)) return;
        rendering = -1; float best = float.MaxValue;
        for (int i = 0; i < probes.Length; i++) if (dirty[i]) { float dd = (probes[i].transform.position - at).sqrMagnitude; if (dd < best) { best = dd; rendering = i; } }
        if (rendering < 0) return;
        dirty[rendering] = false; renderId = probes[rendering].RenderProbe(); Renders++;
    }

    public string Line()
    {
        int ready = 0; foreach (var p in probes) if (p && p.texture) ready++;
        return $"reflection probes {ready}/{probes.Length} ready, {Renders} renders, {Res} px, box-projected, blend 6 m, {SkyObjects} sky/air objects kept on the sky";
    }
}
