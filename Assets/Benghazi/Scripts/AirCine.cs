using UnityEngine;

// The air cinematics' camera operator and look (the owner: "a documentary-cinematic look for the flying - depth between
// the aircraft, the sky and the ground, the strikes, the helicopter's run and its gun - clean, never cartoonish").
//
//   the operator   a man with a long lens, not a script: the view follows its subject a little late (a critically
//                  damped turn, never more than a third of the frame behind it), a slow drift of the hands, a jolt when
//                  something big goes off near him that dies away - all capped well below what makes a viewer sick; a
//                  sudden jump of the camera is a cut and is taken at once, never swept across
//   the horizon    level unless the shot is mounted on the aircraft, and then it takes only part of the aircraft's bank
//   the air        the haze is set for the subject: never more than ~30 % of it over the aircraft the shot is about, so
//                  it is not a flat grey shape on the sky; everything further back still goes into the haze, which is
//                  what gives the depth (the density is put back as it was when the shot ends)
//   the rim        a light from behind the subject, a little above it, the colour of the sun mixed with the sky's: it
//                  catches the far edges of the fuselage, the wings and the rotor - the bright line round an aircraft
//                  against the sky in the photographs - and almost nothing that faces the camera (no shadows, one light)
//   the sight      the gunner's stabilised sight: a round field, dark outside it, the illuminated ring and cross
public sealed class CineOpts
{
    public float lag = 0.14f;            // how late the view turns after its subject (seconds)
    public float posLag = 0f;            // how late the camera itself follows its place (a chase: the subject draws ahead)
    public float hand = 0.2f;            // the drift of the hands (degrees)
    public float maxKick = 0.3f;         // the most the gun / a blast may move the view (degrees) - the aim stays readable
    public bool air = true, sight = false;
    public string name = "";
    public System.Func<Vector3> up;      // the horizon the camera keeps (null: level)
    public System.Func<float> kick;      // a steady vibration while it lasts (degrees): the gun firing, the rotor
}

public class AirCine : MonoBehaviour
{
    static AirCine inst;
    Camera cam; CineOpts o; Light rim;
    Vector3 sp, dir, dirVel, upNow; float fov, fovVel, jolt, fog0, fog, t; bool first, fogOn;
    static Texture2D sightTex;

    public static AirCine Begin(Camera cam, CineOpts o)
    {
        if (inst) inst.End();
        var go = new GameObject("air cine operator"); var a = go.AddComponent<AirCine>();
        a.cam = cam; a.o = o; a.first = true; inst = a;
        if (o.air)
        {
            a.fog0 = RenderSettings.fogDensity; a.fog = a.fog0; a.fogOn = RenderSettings.fog;
            var lg = new GameObject("air rim light"); lg.transform.SetParent(go.transform, false);
            a.rim = lg.AddComponent<Light>(); a.rim.type = LightType.Directional; a.rim.shadows = LightShadows.None;
            a.rim.renderMode = LightRenderMode.ForcePixel; a.rim.intensity = 0;
        }
        return a;
    }

    /// <summary>A blast or the boom near the camera: the view jolts and settles (capped).</summary>
    public static void Jolt(float degrees) { if (inst) inst.jolt = Mathf.Max(inst.jolt, Mathf.Min(degrees, 1.2f)); }
    public static bool Running => inst;

    // the frame time while the air shots run (the probe reports it)
    public static int Frames; public static float FrameMs, WorstMs, MaxSubjectFog; public static string WorstAt = "";
    int shotFrame;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStats() { Frames = 0; FrameMs = WorstMs = MaxSubjectFog = 0; WorstAt = ""; inst = null; }

    public void Step(Vector3 pos, Vector3 look, float wantFov, float dt)
    {
        dt = Mathf.Max(dt, 1e-4f); t += dt;
        if (!first)
        {
            float ms = Time.unscaledDeltaTime * 1000f; Frames++; FrameMs += ms; shotFrame++;
            if (ms > WorstMs) { WorstMs = ms; WorstAt = $"{o.name} frame {shotFrame}"; }
        }
        // a cut: the camera's place jumps further than anything it follows could move in a frame
        bool cut = first || (pos - sp).magnitude > Mathf.Max(40f, 400f * dt);
        sp = cut || o.posLag <= 0 ? pos : Vector3.Lerp(sp, pos, 1f - Mathf.Exp(-dt / o.posLag));
        var want = look - sp; if (want.sqrMagnitude < 1e-4f) want = cam.transform.forward; want.Normalize();
        if (cut) { dir = want; dirVel = Vector3.zero; fov = wantFov; fovVel = 0; }
        else
        {
            dir = Vector3.SmoothDamp(dir, want, ref dirVel, o.lag, Mathf.Infinity, dt).normalized;
            // never more than a third of the frame behind the subject
            float maxBehind = wantFov * 0.33f, behind = Vector3.Angle(dir, want);
            if (behind > maxBehind) dir = Vector3.Slerp(want, dir, maxBehind / behind).normalized;
            fov = Mathf.SmoothDamp(fov, wantFov, ref fovVel, 0.35f, Mathf.Infinity, dt);
        }
        var upWant = o.up != null ? o.up() : Vector3.up;
        upNow = cut ? upWant : Vector3.Slerp(upNow, upWant, 1f - Mathf.Exp(-dt * 3f));
        var rot = Quaternion.LookRotation(dir, upNow);

        // the hands: a slow drift and a faint tremor; the jolt of a blast; the gun's vibration - capped
        float hy = (Mathf.PerlinNoise(t * 0.33f, 1.7f) - 0.5f) * 2f * o.hand + (Mathf.PerlinNoise(t * 2.1f, 5.3f) - 0.5f) * 0.15f * o.hand;
        float hp = (Mathf.PerlinNoise(4.1f, t * 0.29f) - 0.5f) * 2f * o.hand * 0.7f + (Mathf.PerlinNoise(8.2f, t * 2.3f) - 0.5f) * 0.15f * o.hand;
        float k = Mathf.Min(o.maxKick, (o.kick != null ? o.kick() : 0f) + jolt);
        float ky = (Mathf.PerlinNoise(t * 23f, 11.1f) - 0.5f) * 2f * k, kp = (Mathf.PerlinNoise(13.4f, t * 27f) - 0.5f) * 2f * k - k * 0.35f;
        jolt = Mathf.MoveTowards(jolt, 0, dt * Mathf.Max(0.6f, jolt * 1.6f));
        rot = rot * Quaternion.Euler(hp + kp, hy + ky, 0);
        cam.transform.SetPositionAndRotation(sp, rot); cam.fieldOfView = fov;

        if (o.air)
        {
            // the haze set for the subject (exponential squared: f = 1 - exp(-(d D)^2); 0.6 / d keeps it under ~30 %)
            float ds = Mathf.Max(1f, Vector3.Distance(sp, look));
            float fw = Mathf.Min(fog0, 0.6f / ds);          // a jet a kilometre off up against the sky: the sky behind it takes no fog anyway; the town 3 km off still goes into the air
            fog = cut || fw < fog ? fw : Mathf.Lerp(fog, fw, 1f - Mathf.Exp(-dt * 2.5f));      // thinner at once (a subject going away), thicker slowly
            RenderSettings.fogDensity = fog;
            MaxSubjectFog = Mathf.Max(MaxSubjectFog, 1f - Mathf.Exp(-(ds * fog) * (ds * fog)));
            // the rim: from behind the subject, a little above the line of sight
            var sun = RenderSettings.sun;
            if (rim && sun)
            {
                rim.transform.rotation = Quaternion.LookRotation(-dir + Vector3.down * 0.18f);      // it travels toward the camera, a little downward
                rim.color = Color.Lerp(sun.color, RenderSettings.fogColor, 0.45f);
                rim.intensity = sun.intensity * 0.5f;
            }
        }
        first = false;
    }

    public void End()
    {
        if (o != null && o.air) { RenderSettings.fogDensity = fog0; RenderSettings.fog = fogOn; }
        if (inst == this) inst = null;
        Destroy(gameObject);
    }

    void OnGUI()
    {
        if (o == null || !o.sight || Event.current.type != EventType.Repaint) return;
        if (!sightTex) sightTex = SightTexture(512);
        float h = Screen.height, w = Screen.width, s = h * 1.02f;
        var r = new Rect((w - s) * 0.5f, (h - s) * 0.5f, s, s);
        GUI.DrawTexture(r, sightTex);
        if (!solidBlack) { solidBlack = new Texture2D(1, 1, TextureFormat.RGBA32, false); solidBlack.SetPixel(0, 0, Color.black); solidBlack.Apply(); }     // (Texture2D.blackTexture is clear)
        GUI.DrawTexture(new Rect(0, 0, r.x + 1, h), solidBlack); GUI.DrawTexture(new Rect(r.xMax - 1, 0, w - r.xMax + 1, h), solidBlack);
    }
    static Texture2D solidBlack;

    /// <summary>Make the sight now, while the level loads, not in the middle of a shot (it took a frame of 180 ms).</summary>
    public static void Prewarm() { if (!sightTex) sightTex = SightTexture(512); }

    // the sight: the round field (dark beyond it, a soft edge), the ring, the cross with its gap, the range ticks
    static Texture2D SightTexture(int n)
    {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "gun sight", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n]; var ink = new Color(1f, 0.52f, 0.16f);
        float half = n * 0.5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f - half) / half, dy = (y + 0.5f - half) / half, r = Mathf.Sqrt(dx * dx + dy * dy);
                float dark = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.86f, 0.97f, r)) * 0.96f + Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.55f, 0.86f, r)) * 0.12f;
                float a = 0;
                float px1 = 1.6f / half;
                a = Mathf.Max(a, 1f - Mathf.Abs(r - 0.30f) / px1);                                              // the ring
                if (Mathf.Abs(dy) < px1 && Mathf.Abs(dx) > 0.06f && Mathf.Abs(dx) < 0.62f) a = Mathf.Max(a, 1f - Mathf.Abs(dy) / px1);   // the cross, its gap
                if (Mathf.Abs(dx) < px1 && dy < -0.06f && dy > -0.62f) a = Mathf.Max(a, 1f - Mathf.Abs(dx) / px1);
                if (Mathf.Abs(dx) < px1 && dy > 0.06f && dy < 0.16f) a = Mathf.Max(a, 1f - Mathf.Abs(dx) / px1);
                for (int i = 1; i <= 4; i++)                                                                     // range ticks under the centre
                {
                    float ty = -0.30f - i * 0.075f;
                    if (Mathf.Abs(dy - ty) < px1 && Mathf.Abs(dx) < 0.025f + i * 0.012f) a = Mathf.Max(a, 1f - Mathf.Abs(dy - ty) / px1);
                }
                if (r < 0.012f) a = 1f;                                                                          // the centre dot
                a = Mathf.Clamp01(a) * 0.9f;
                var c = Color.Lerp(new Color(0, 0, 0, dark), new Color(ink.r, ink.g, ink.b, 1), a);
                c.a = Mathf.Max(dark, a);
                px[y * n + x] = c;
            }
        tex.SetPixels32(px); tex.Apply(false, true); return tex;
    }
}
