using System.Collections.Generic;
using UnityEngine;

// Sounds of metal struck by hand, generated at load (no files - nothing to download or license):
//   FistKnock   a fist on the pickup's cab roof: the dull thump of the hand on thin pressed steel, the roof panel
//               ringing in its own uneven modes (a plate, not a bell: the partials are not harmonics) and a short
//               rattle of the loose trim - "move!"
//   FistHard    the same struck hard: a heavier thump, the panel driven harder (more of its high modes), a longer
//               ring - "stop!"
//   Rung        a boot on a steel ladder rung: a short bright tick
//   Hatch       a steel roof hatch thrown open: a creak of the hinge, then the lid's clang on its frame
public static class MetalKnock
{
    public const int FistKnock = 0, FistHard = 1, Rung = 2, Hatch = 3;
    const int Rate = 44100;
    static AudioClip[] clips;
    static readonly List<AudioSource> pool = new();

    static AudioClip Clip(int id)
    {
        if (clips == null || clips[0] == null)
        {
            clips = new AudioClip[4];
            clips[FistKnock] = Make("fist on cab roof", Fist(0.62f, 11));
            clips[FistHard] = Make("fist on cab roof, hard", Fist(1f, 23));
            clips[Rung] = Make("ladder rung", Tick(31));
            clips[Hatch] = Make("roof hatch", HatchOpen(47));
        }
        return clips[id];
    }

    static AudioClip Make(string name, float[] d)
    {
        float peak = 1e-4f; foreach (var x in d) peak = Mathf.Max(peak, Mathf.Abs(x));
        for (int i = 0; i < d.Length; i++) d[i] *= 0.9f / peak;
        var c = AudioClip.Create(name, d.Length, 1, Rate, false); c.SetData(d, 0); return c;
    }

    /// <summary>Plays one at 'p' (spatialBlend: 1 in the world, lower for what happens right at the player).</summary>
    public static void Play(int id, Vector3 p, float vol = 1f, float spatial = 1f, float pitch = 1f)
    {
        AudioSource s = null;
        foreach (var a in pool) if (a && !a.isPlaying) { s = a; break; }
        if (!s)
        {
            var go = new GameObject("metal sound"); Object.DontDestroyOnLoad(go);
            s = go.AddComponent<AudioSource>(); s.playOnAwake = false; s.rolloffMode = AudioRolloffMode.Logarithmic; s.dopplerLevel = 0f; s.minDistance = 2f; s.maxDistance = 120f;
            pool.Add(s);
        }
        s.transform.position = p; s.clip = Clip(id); s.volume = vol; s.pitch = pitch * Random.Range(0.97f, 1.03f); s.spatialBlend = spatial; s.Play();
    }

    // a thin steel plate: modes spread unevenly (roughly as the square of the mode numbers of a rectangle), the low
    // ones long, the high ones quick
    static readonly float[] PlateHz = { 162f, 241f, 318f, 409f, 523f, 618f, 771f, 905f, 1104f, 1342f, 1630f, 2015f, 2480f, 3110f };

    static float[] Fist(float force, int seed)
    {
        var rnd = new System.Random(seed); float R() => (float)rnd.NextDouble();
        int n = (int)(Rate * (0.55f + 0.35f * force)); var d = new float[n];
        float lp = 0, lp2 = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, x = 0;
            // the hand: a soft thud whose pitch falls as the panel gives
            float thudHz = Mathf.Lerp(70f, 105f, force) * (1f + 0.6f * Mathf.Exp(-t * 60f));
            x += Mathf.Sin(2f * Mathf.PI * thudHz * t) * Mathf.Exp(-t * (26f - 8f * force)) * (0.9f + 0.6f * force);
            // the contact: a dull burst of noise, low-passed (skin on painted steel, not a hammer)
            float nz = (R() * 2f - 1f) * Mathf.Exp(-t * 140f);
            lp += (nz - lp) * (0.18f + 0.1f * force); x += lp * (1.2f + force);
            // the roof panel ringing
            for (int k = 0; k < PlateHz.Length; k++)
            {
                float f = PlateHz[k] * (1f + 0.004f * Mathf.Sin(t * 9f + k));                     // the panel flexing: a faint wobble
                float amp = (k < 4 ? 0.5f : 0.32f) * Mathf.Lerp(1f, 0.35f + force * 0.65f, k / (float)PlateHz.Length) / (1f + k * 0.18f);
                float dec = Mathf.Lerp(7f, 30f, k / (float)PlateHz.Length) / (0.75f + force * 0.4f);
                x += amp * Mathf.Sin(2f * Mathf.PI * f * t + k * 1.7f) * Mathf.Exp(-t * dec) * (1f - Mathf.Exp(-t * 900f));
            }
            // a loose strip of trim rattling a moment after
            if (t > 0.018f && t < 0.12f + 0.06f * force)
            {
                float rz = (R() * 2f - 1f) * (Mathf.Sin(2f * Mathf.PI * 38f * t) > 0.6f ? 1f : 0.1f);
                lp2 += (rz - lp2) * 0.35f; x += lp2 * 0.22f * force * Mathf.Exp(-(t - 0.018f) * 25f);
            }
            d[i] = x;
        }
        return d;
    }

    static float[] Tick(int seed)
    {
        var rnd = new System.Random(seed); float R() => (float)rnd.NextDouble();
        int n = (int)(Rate * 0.22f); var d = new float[n]; float lp = 0;
        float[] hz = { 1180f, 1930f, 2770f, 3640f, 4820f };
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, x = 0;
            for (int k = 0; k < hz.Length; k++) x += Mathf.Sin(2f * Mathf.PI * hz[k] * t + k) * Mathf.Exp(-t * (22f + k * 9f)) / (1 + k * 0.5f);
            float nz = (R() * 2f - 1f) * Mathf.Exp(-t * 300f); lp += (nz - lp) * 0.3f; x += lp * 0.8f;
            x += Mathf.Sin(2f * Mathf.PI * 140f * t) * Mathf.Exp(-t * 45f) * 0.5f;             // the boot's weight
            d[i] = x;
        }
        return d;
    }

    static float[] HatchOpen(int seed)
    {
        var rnd = new System.Random(seed); float R() => (float)rnd.NextDouble();
        int n = (int)(Rate * 1.6f); var d = new float[n]; float bp1 = 0, bp2 = 0, lp = 0;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, x = 0;
            if (t < 0.55f)
            {
                // the hinge: a dry stick-slip creak, its pitch rising and falling as the lid swings
                float f = 420f + 260f * Mathf.Sin(t * 7f) + 120f * Mathf.Sin(t * 23f);
                float saw = ((t * f) % 1f) * 2f - 1f; float stick = Mathf.Sin(2f * Mathf.PI * 31f * t) > 0.2f ? 1f : 0.25f;
                bp1 += (saw * stick - bp1) * 0.25f; bp2 += (bp1 - bp2) * 0.25f; x += (bp1 - bp2) * 1.4f * Mathf.Sin(Mathf.PI * t / 0.55f);
            }
            float c = t - 0.6f;
            if (c > 0)
            {
                // the lid down on its frame: a heavy clang and its ring
                float[] hz = { 118f, 197f, 286f, 431f, 604f, 812f, 1093f, 1517f, 2120f };
                for (int k = 0; k < hz.Length; k++) x += Mathf.Sin(2f * Mathf.PI * hz[k] * c + k * 2.1f) * Mathf.Exp(-c * (3.5f + k * 2.6f)) * (k < 3 ? 0.9f : 0.5f) / (1 + k * 0.15f);
                float nz = (R() * 2f - 1f) * Mathf.Exp(-c * 90f); lp += (nz - lp) * 0.4f; x += lp * 1.5f;
            }
            d[i] = x;
        }
        return d;
    }
}
