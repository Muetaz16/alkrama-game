using UnityEngine;

// The sea's swell, the same four waves the water shader (Benghazi/Water, Swell()) draws: so a boat on it rises,
// pitches and rolls with the waves you see, and a swimmer rides them. The owner asked for "low to medium" surf on the
// shore, as on Benghazi's Corniche on an ordinary day (Sabri's sea is never still): the four together make crests of
// 0.25-0.45 m over the still line, 0.5-0.8 m from trough to crest, 4-18 m long, rolling in from the north-west.
// The water surface itself is lifted by them only where it is the sea (SeaSurf.Weight): never up through a street.
public static class SeaWaves
{
    static readonly Vector2[] dirs = { new(-0.86f, 0.52f), new(-0.51f, 0.86f), new(-0.98f, 0.20f), new(-0.02f, 1.0f) };
    static readonly Vector3[] lw = { new(18.0f, 0.21f, 0f), new(11.5f, 0.12f, 1.3f), new(7.0f, 0.065f, 2.9f), new(4.3f, 0.032f, 4.1f) };

    /// <summary>Time as the shader sees it (_Time.y is the time since the level loaded).</summary>
    public static float Now => Time.timeSinceLevelLoad;

    /// <summary>The swell's height (m, about the still water line) at a point of the open sea.</summary>
    public static float Height(float x, float z, float t)
    {
        float h = 0;
        for (int i = 0; i < 4; i++)
        {
            float k = 2 * Mathf.PI / lw[i].x, w = Mathf.Sqrt(9.81f * k);
            float s = Mathf.Sin(k * (dirs[i].x * x + dirs[i].y * z) - w * t + lw[i].z);
            h += lw[i].y * s * (1 + 0.35f * s);
        }
        return h;
    }

    /// <summary>Where the water surface really is at a point (m over the still line): the swell as the shader lifts the
    /// mesh there (none under the land, dying away at the edge of the play area).</summary>
    public static float Surface(float x, float z) => Height(x, z, Now) * SeaSurf.Weight(x, z);

    /// <summary>How a hull of the given length and beam sits on the swell: the rise of its middle and its pitch and
    /// roll (degrees, bow up / starboard down positive), from the water under the bow, the stern and both sides.</summary>
    public static void Ride(Transform hull, float length, float beam, out float rise, out float pitch, out float roll)
    {
        float t = Now; var p = hull.position; var f = hull.forward; f.y = 0; f.Normalize(); var r = new Vector3(f.z, 0, -f.x);
        float H(Vector3 o) => Height(p.x + o.x, p.z + o.z, t);
        float bow = H(f * length * 0.4f), stern = H(-f * length * 0.4f), stb = H(r * beam * 0.45f), port = H(-r * beam * 0.45f);
        rise = (bow + stern + stb + port) * 0.25f * 0.85f;
        pitch = Mathf.Atan2(bow - stern, length * 0.8f) * Mathf.Rad2Deg;
        roll = Mathf.Atan2(port - stb, beam * 0.9f) * Mathf.Rad2Deg;
    }
}
