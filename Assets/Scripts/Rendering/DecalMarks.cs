using UnityEngine;
using UnityEngine.Rendering.Universal;

// Bullet holes and blast soot as URP decals (graphics roadmap, 15 Dec 2026). The game had none: a round into a wall left
// dust and chips and nothing on the wall. A ring of pooled projectors (256 holes, 24 scorches); the oldest is reused and
// a mark fades out over its last 20 % of life (holes 90 s, scorches 180 s) so the pool never pops. A projector is a box
// 6 cm deep for a hole (12-16 cm across, a 7.62 mm round's crater and chipped ring) so it never paints round a corner.
// Cost: screen-space decals, drawn after the opaques, culled by distance (150 m, GfxRoadmapSetup).
public static class DecalMarks
{
    public const int MaxHoles = 256, MaxSoot = 24;
    const float HoleLife = 90f, SootLife = 180f;
    static Material holeMat, sootMat; static bool tried;
    static DecalProjector[] holes, soot; static float[] holeBorn, sootBorn; static int hi, si;
    static Transform root; static Runner runner;
    public static int Placed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { tried = false; holeMat = sootMat = null; holes = soot = null; root = null; runner = null; hi = si = 0; Placed = 0; }

    public static bool Ready()
    {
        if (tried) return holeMat;
        tried = true;
        if (System.Environment.CommandLine.Contains("-nodecals")) return false;
        holeMat = Resources.Load<Material>("Decals/BulletHole"); sootMat = Resources.Load<Material>("Decals/Soot");
        if (!holeMat || !sootMat || !holeMat.shader || !holeMat.shader.isSupported) { holeMat = null; return false; }
        var go = new GameObject("Decal marks"); Object.DontDestroyOnLoad(go); root = go.transform; runner = go.AddComponent<Runner>();
        holes = Pool(MaxHoles, holeMat, "hole"); soot = Pool(MaxSoot, sootMat, "soot");
        holeBorn = new float[MaxHoles]; sootBorn = new float[MaxSoot];
        return true;
    }

    static DecalProjector[] Pool(int n, Material m, string name)
    {
        var a = new DecalProjector[n];
        for (int i = 0; i < n; i++)
        {
            var go = new GameObject(name); go.transform.SetParent(root, false); go.SetActive(false);
            var d = go.AddComponent<DecalProjector>(); d.material = m; d.drawDistance = 150f; d.fadeScale = 0.9f; d.startAngleFade = 60f; d.endAngleFade = 85f;
            d.pivot = Vector3.zero; a[i] = d;
        }
        return a;
    }

    /// <summary>A bullet hole on a wall or the ground at p, facing n (out of the surface).</summary>
    public static void Hole(Vector3 p, Vector3 n, bool heavy = false)
    {
        if (!Ready()) return;
        var d = holes[hi]; holeBorn[hi] = Time.time; hi = (hi + 1) % MaxHoles;
        float size = Random.Range(0.12f, 0.16f) * (heavy ? 1.6f : 1f);
        Place(d, p, n, size, 0.06f); Placed++;
    }

    /// <summary>A blast's soot on the ground or a wall, radius ~ size/2.</summary>
    public static void Soot(Vector3 p, Vector3 n, float size)
    {
        if (!Ready()) return;
        size = Mathf.Clamp(size, 1.5f, 7f);                         // (a big blast's power must not make a scorch the size of a block)
        var d = soot[si]; sootBorn[si] = Time.time; si = (si + 1) % MaxSoot;
        Place(d, p, n, size, Mathf.Clamp(size * 0.25f, 0.3f, 1.2f)); Placed++;
    }

    static void Place(DecalProjector d, Vector3 p, Vector3 n, float size, float depth)
    {
        var t = d.transform;
        // the projector looks into the surface; spun at random about the normal
        t.SetPositionAndRotation(p + n * (depth * 0.5f), Quaternion.LookRotation(-n, Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up) * Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
        d.size = new Vector3(size, size, depth); d.fadeFactor = 1f;
        d.gameObject.SetActive(true);
    }

    class Runner : MonoBehaviour
    {
        void Update()
        {
            if ((Time.frameCount & 3) != 0) return;
            float now = Time.time;
            Fade(holes, holeBorn, HoleLife, now); Fade(soot, sootBorn, SootLife, now);
        }
        static void Fade(DecalProjector[] a, float[] born, float life, float now)
        {
            for (int i = 0; i < a.Length; i++)
            {
                var d = a[i]; if (!d.gameObject.activeSelf) continue;
                float age = (now - born[i]) / life;
                if (age >= 1f) { d.gameObject.SetActive(false); continue; }
                if (age < 0.8f) continue;                                   // (a projector re-uploads itself on every set: only the fading ones are touched)
                float f = Mathf.Round((1f - (age - 0.8f) / 0.2f) * 32f) / 32f;
                if (!Mathf.Approximately(f, d.fadeFactor)) d.fadeFactor = f;
            }
        }
    }
}
