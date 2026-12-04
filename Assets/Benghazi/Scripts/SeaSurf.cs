using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// The sea is not still (the owner: "Sabri's sea is never still - low to medium waves on the shore, with their sound").
//   1. The surface: the scene's sea is a few big flat strips. Here the part inside the play area is cut into a 2 m
//      lattice, and the water shader lifts each vertex by the swell (SeaWaves / Water.shader Swell()). How much is the
//      vertex colour (red): 1 over the sea bed, still 1 on the wet sand just above the water line (so each crest runs up
//      the beach and draws back - the swash), falling to 0 within 10 m inland and to 0 at the edge of the play area,
//      and 0 under the town, so a crest never shows up through a street lying a few centimetres above the still line.
//   2. The sound: a surf made here (no recording to license) - each wave's crash where it breaks, the hiss of the wash
//      up the sand and the fizz of the backwash, over the low rumble of the sea - played from the two nearest points
//      of the water line to the listener, moved along the shore as he goes.
public class SeaSurf : MonoBehaviour
{
    public static SeaSurf Instance;
    public static int Vertices, ShorePoints, Lattice;
    const float Cell = 2f;
    static float x0, z0, box; static int n;           // the lattice: n x n points from (x0, z0), Cell apart
    static float[] weight;                            // per lattice point; NaN outside the sea strips

    readonly List<Vector3> shore = new();
    AudioSource[] surf = new AudioSource[2];
    float nextPlace;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; weight = null; Vertices = ShorePoints = Lattice = 0; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var sea = GameObject.Find("Sea"); if (!sea || Instance) return;
        Instance = sea.AddComponent<SeaSurf>();
    }

    /// <summary>How much the swell lifts the water at this point (0..1), as the mesh has it.</summary>
    public static float Weight(float x, float z)
    {
        if (weight == null) return 1f;                // not built (no sea): the open-sea swell
        float fx = (x - x0) / Cell, fz = (z - z0) / Cell;
        if (fx < 0 || fz < 0 || fx >= n - 1 || fz >= n - 1) return 0f;
        int ix = (int)fx, iz = (int)fz; float tx = fx - ix, tz = fz - iz;
        float W(int a, int b) { float w = weight[b * n + a]; return float.IsNaN(w) ? 0f : w; }
        return Mathf.Lerp(Mathf.Lerp(W(ix, iz), W(ix + 1, iz), tx), Mathf.Lerp(W(ix, iz + 1), W(ix + 1, iz + 1), tx), tz);
    }

    void Start()
    {
        float t0 = Time.realtimeSinceStartup;
        Build();
        MakeSound();
        Debug.Log($"[sea] surf lattice {Lattice} points, {Vertices} vertices, {ShorePoints} shore points ({(Time.realtimeSinceStartup - t0) * 1000f:F0} ms)");
    }

    // ---------------------------------------------------------------- the surface
    void Build()
    {
        var mf = GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) return;
        if (transform.rotation != Quaternion.identity || (transform.lossyScale - Vector3.one).sqrMagnitude > 1e-4f) return;
        var src = mf.sharedMesh; var sv = src.vertices; var st = src.triangles;
        var mb = FindFirstObjectByType<MapBoundary>();
        box = (mb ? mb.half : 230f) + 40f;
        Vector3 o = transform.position; float y = sv.Length > 0 ? sv[0].y : 0f;
        float level = PlayerController.WaterLevel;

        // the strips (each quad of the source mesh: two triangles over four corners), in world x/z
        var rects = new List<Vector4>();
        for (int i = 0; i + 5 < st.Length; i += 6)
        {
            float a = float.MaxValue, b = float.MinValue, c = float.MaxValue, d = float.MinValue;
            for (int k = 0; k < 6; k++) { var p = sv[st[i + k]]; a = Mathf.Min(a, p.x); b = Mathf.Max(b, p.x); c = Mathf.Min(c, p.z); d = Mathf.Max(d, p.z); }
            rects.Add(new Vector4(a + o.x, b + o.x, c + o.z, d + o.z));
        }

        // the lattice over the play area: the ground under each point that lies on the sea strips
        x0 = -box; z0 = -box; n = Mathf.CeilToInt(2 * box / Cell) + 1;
        weight = new float[n * n]; var ground = new float[n * n];
        var hits = new RaycastHit[16];
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                int id = iz * n + ix; weight[id] = float.NaN;
                float x = x0 + ix * Cell, z = z0 + iz * Cell; bool on = false;
                foreach (var r in rects) if (x >= r.x - 0.01f && x <= r.y + 0.01f && z >= r.z - 0.01f && z <= r.w + 0.01f) { on = true; break; }
                if (!on) continue;
                int hn = Physics.RaycastNonAlloc(new Vector3(x, 40f, z), Vector3.down, hits, 80f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                // the highest fixed thing there (the sea floor's mesh may run on under the promenade, so the lowest would
                // call the street sea); boats, men and loose things are not ground
                float g = -100f;
                for (int h = 0; h < hn; h++)
                {
                    var col = hits[h].collider; if (col.attachedRigidbody || NoClip.IsMan(col)) continue;
                    if (hits[h].point.y > g) g = hits[h].point.y;
                }
                ground[id] = g; weight[id] = 0f; Lattice++;
            }
        // wet points: 1; dry points within 5 steps (10 m) of the water and low enough for a crest to reach: the swash
        var q = new Queue<int>(); var steps = new int[n * n];
        for (int id = 0; id < n * n; id++)
        {
            steps[id] = -1;
            if (!float.IsNaN(weight[id]) && ground[id] < level - 0.02f) { weight[id] = 1f; steps[id] = 0; q.Enqueue(id); }
        }
        while (q.Count > 0)
        {
            int id = q.Dequeue(); int ix = id % n, iz = id / n;
            if (steps[id] >= 5) continue;
            for (int k = 0; k < 4; k++)
            {
                int jx = ix + (k == 0 ? 1 : k == 1 ? -1 : 0), jz = iz + (k == 2 ? 1 : k == 3 ? -1 : 0);
                if (jx < 0 || jz < 0 || jx >= n || jz >= n) continue;
                int j = jz * n + jx; if (steps[j] >= 0 || float.IsNaN(weight[j])) continue;
                steps[j] = steps[id] + 1;
                if (ground[j] > level + 0.55f) continue;            // the promenade, the sea wall's top, a street: never
                // a thin sheet: the swash runs a few metres up the sand, not a pool lying over the beach
                weight[j] = steps[j] == 1 ? 0.45f : steps[j] == 2 ? 0.15f : 0f; q.Enqueue(j);
                if (steps[j] == 1) shore.Add(new Vector3(x0 + jx * Cell, Mathf.Max(ground[j], level), z0 + jz * Cell));
            }
        }
        // dying away over the last 30 m of the play area, so the lifted surface meets the flat open sea beyond; and
        // nothing lifted within 4 m of where the sea strips end (under the land): a raised edge there would stand
        // over the sand as a hard-edged sheet
        var edgeNear = new bool[n * n];
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                if (float.IsNaN(weight[iz * n + ix])) continue;
                for (int dz = -2; dz <= 2 && !edgeNear[iz * n + ix]; dz++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int jx = ix + dx, jz = iz + dz;
                        if (jx < 0 || jz < 0 || jx >= n || jz >= n) continue;
                        if (float.IsNaN(weight[jz * n + jx])) { edgeNear[iz * n + ix] = true; break; }
                    }
            }
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                int id = iz * n + ix; if (float.IsNaN(weight[id])) continue;
                if (edgeNear[id] && ground[id] > level - 0.6f) weight[id] = 0f;
                float edge = box - Mathf.Max(Mathf.Abs(x0 + ix * Cell), Mathf.Abs(z0 + iz * Cell));
                weight[id] *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / 30f));
            }
        // the seawall face: where the sea meets a wall (wet next to high dry) the water slaps the wall, a shore point too
        ShorePoints = shore.Count;

        // the new mesh: each strip's part inside the play area on the lattice (plus the strip's own edges), the rest flat
        var V = new List<Vector3>(); var C = new List<Color32>(); var T = new List<int>();
        foreach (var r in rects)
        {
            float ax = Mathf.Max(r.x, -box), bx = Mathf.Min(r.y, box), az = Mathf.Max(r.z, -box), bz = Mathf.Min(r.w, box);
            if (ax >= bx || az >= bz) { Flat(V, C, T, r.x, r.y, r.z, r.w, o, y); continue; }
            if (r.x < ax) Flat(V, C, T, r.x, ax, r.z, r.w, o, y);
            if (r.y > bx) Flat(V, C, T, bx, r.y, r.z, r.w, o, y);
            if (r.z < az) Flat(V, C, T, ax, bx, r.z, az, o, y);
            if (r.w > bz) Flat(V, C, T, ax, bx, bz, r.w, o, y);
            var xs = Lines(ax, bx, x0); var zs = Lines(az, bz, z0);
            int b0 = V.Count;
            foreach (var z in zs) foreach (var x in xs)
            {
                V.Add(new Vector3(x - o.x, y, z - o.z));
                C.Add(new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(Weight(x, z)) * 255f), 0, 0, 255));
            }
            int w = xs.Count;
            for (int j = 0; j + 1 < zs.Count; j++)
                for (int i = 0; i + 1 < w; i++)
                {
                    int a = b0 + j * w + i;
                    T.Add(a); T.Add(a + w); T.Add(a + 1); T.Add(a + 1); T.Add(a + w); T.Add(a + w + 1);
                }
        }
        var m = new Mesh { name = "Sea (surf lattice)", indexFormat = IndexFormat.UInt32 };
        m.SetVertices(V); m.SetColors(C); m.SetTriangles(T, 0);
        m.RecalculateNormals();
        var bnd = src.bounds; bnd.Expand(new Vector3(0, 1.2f, 0)); m.bounds = bnd;        // the crests stay inside it
        mf.sharedMesh = m; Vertices = V.Count;
    }

    static List<float> Lines(float a, float b, float origin)
    {
        var l = new List<float> { a };
        for (float v = origin + Mathf.Ceil((a - origin) / Cell + 1e-3f) * Cell; v < b - 1e-3f; v += Cell) l.Add(v);
        l.Add(b); return l;
    }

    static void Flat(List<Vector3> V, List<Color32> C, List<int> T, float ax, float bx, float az, float bz, Vector3 o, float y)
    {
        int i = V.Count;
        V.Add(new Vector3(ax - o.x, y, az - o.z)); V.Add(new Vector3(bx - o.x, y, az - o.z)); V.Add(new Vector3(bx - o.x, y, bz - o.z)); V.Add(new Vector3(ax - o.x, y, bz - o.z));
        for (int k = 0; k < 4; k++) C.Add(new Color32(0, 0, 0, 255));
        T.Add(i); T.Add(i + 2); T.Add(i + 1); T.Add(i); T.Add(i + 3); T.Add(i + 2);      // facing up
    }

    // ---------------------------------------------------------------- the sound
    void MakeSound()
    {
        if (shore.Count == 0) return;
        var clip = SurfClip(26f, 44100);
        for (int k = 0; k < 2; k++)
        {
            var go = new GameObject("surf " + k); go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.clip = clip; s.loop = true; s.spatialBlend = 1f; s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = 7f; s.maxDistance = 140f; s.dopplerLevel = 0f; s.volume = k == 0 ? 0.62f : 0.42f;
            s.spread = 120f; s.priority = 40;
            s.timeSamples = k * clip.samples / 2;              // the two never in step
            s.Play(); surf[k] = s;
        }
    }

    void Update()
    {
        if (shore.Count == 0 || Time.unscaledTime < nextPlace) return;
        nextPlace = Time.unscaledTime + 0.3f;
        var cam = Camera.main; if (!cam) return;
        var lp = cam.transform.position;
        int a = -1, b = -1; float da = float.MaxValue, db = float.MaxValue;
        for (int i = 0; i < shore.Count; i++)
        {
            float d = (shore[i] - lp).sqrMagnitude;
            if (d < da) { db = da; b = a; da = d; a = i; }
            else if (d < db && (shore[i] - shore[a]).sqrMagnitude > 25f * 25f) { db = d; b = i; }
        }
        if (a >= 0 && surf[0]) surf[0].transform.position = shore[a];
        if (b >= 0 && surf[1]) surf[1].transform.position = shore[b];
    }

    /// <summary>A loop of surf: waves breaking every 6-9 s (a crash, the wash running up, the fizz of the backwash) over
    /// the sea's low rumble. Seamless: the tail is cross-faded into the head.</summary>
    static AudioClip SurfClip(float seconds, int rate)
    {
        int L = Mathf.RoundToInt(seconds * rate), X = rate * 2, N = L + X;
        var g = new float[N]; var rnd = new System.Random(7);
        float Noise() => (float)(rnd.NextDouble() * 2 - 1);
        // the waves: start times, strengths
        var starts = new List<(float t, float a)>();
        for (float t = 0.4f; t < seconds + 2f; t += 6f + (float)rnd.NextDouble() * 3f) starts.Add((t, 0.65f + (float)rnd.NextDouble() * 0.35f));
        float lpRum = 0, lpHiss = 0, lpHiss2 = 0, lpCrash = 0, hpPrev = 0, hpOut = 0;
        for (int i = 0; i < N; i++)
        {
            float t = i / (float)rate, w = Noise();
            // rumble: brown noise, slowly swelling
            lpRum += (w - lpRum) * 0.0045f;
            float rumble = lpRum * 5.5f * (0.75f + 0.25f * Mathf.Sin(t * 0.37f));
            // each wave's envelope: crash (fast up, 0.9 s), wash (2.6 s, brightening then dulling), backwash fizz
            float crash = 0, wash = 0, fizz = 0, bright = 0;
            foreach (var (t0, a) in starts)
            {
                float u = t - t0; if (u < -0.1f || u > 8f) continue;
                if (u > 0) crash += a * (1 - Mathf.Exp(-u * 18f)) * Mathf.Exp(-u * 2.4f);
                if (u > 0.15f) { float v = u - 0.15f; wash += a * Mathf.Sin(Mathf.Clamp01(v / 2.8f) * Mathf.PI) * Mathf.Exp(-v * 0.35f); bright += a * Mathf.Exp(-v * 0.9f); }
                if (u > 2.6f) { float v = u - 2.6f; fizz += a * Mathf.Sin(Mathf.Clamp01(v / 3.6f) * Mathf.PI) * 0.6f; }
            }
            // crash: mid-weighted noise (low-passed, then the lowest part taken off)
            lpCrash += (w - lpCrash) * 0.22f;
            hpOut = 0.985f * (hpOut + lpCrash - hpPrev); hpPrev = lpCrash;
            // wash: hiss whose cut-off follows the water's speed
            float cut = 0.08f + 0.35f * Mathf.Clamp01(bright);
            lpHiss += (w - lpHiss) * cut; lpHiss2 += (lpHiss - lpHiss2) * cut;
            float hiss = (w - lpHiss2 * 0.6f) * 0.35f;
            g[i] = rumble * 0.55f + hpOut * crash * 0.75f + hiss * wash * 0.55f + (w * 0.18f) * fizz * (0.6f + 0.4f * Mathf.PerlinNoise(t * 40f, 0.3f));
        }
        var outp = new float[L];
        for (int i = 0; i < L; i++) outp[i] = i < X ? Mathf.Lerp(g[L + i], g[i], i / (float)X) : g[i];
        float peak = 0; for (int i = 0; i < L; i++) peak = Mathf.Max(peak, Mathf.Abs(outp[i]));
        float k = peak > 0 ? 0.8f / peak : 1f; for (int i = 0; i < L; i++) outp[i] *= k;
        var c = AudioClip.Create("surf", L, 1, rate, false); c.SetData(outp, 0);
        return c;
    }
}
