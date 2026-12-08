using UnityEngine;

// The combat pictures behind the menus (owner, 8 Dec 2026: "the combat images as random, changing backgrounds"):
// the pictures in Resources/MenuBg (each at most 2048 across, no mip chain) are shown one after another in a random
// order that never shows the same one twice running, each held a random 5-12 s, crossfaded into the next. While one
// is up it drifts and closes in very slowly (a camera move over a still, the "Ken Burns" move), and leans a little
// away from the pointer, as a near layer would. Drawn in the IMGUI pass the menus are drawn in: one or two textured
// quads, nothing allocated per frame. The menus' dark glass and tint go over it, so the text keeps its contrast.
public static class MenuBackdrop
{
    /// <summary>How long each picture is held, at random between these (seconds of real time).</summary>
    public static float MinHold = 5f, MaxHold = 12f;
    /// <summary>The crossfade, and how far in the slow move closes (a fraction of the picture), and how far the pointer leans it.</summary>
    public static float Fade = 1.6f, Zoom = 0.08f, Lean = 0.014f;

    static Texture2D[] pics; static bool tried;
    static int cur = -1, prev = -1; static float curAt, prevAt, holdFor;
    static Vector2 look; static int lookFrame = -1;
    /// <summary>For the tests: how many pictures there are, how many times one has given way to the next, and whether one ever followed itself.</summary>
    public static int Count => pics?.Length ?? 0;
    public static int Changes, Repeats;
    public static int Current => cur;

    static void Load()
    {
        tried = true; pics = Resources.LoadAll<Texture2D>("MenuBg");
        // the same order on every machine, whatever order the build packed them in
        System.Array.Sort(pics, (a, b) => string.CompareOrdinal(a.name, b.name));
    }

    static int Pick()
    {
        if (pics.Length < 2) return 0;
        int n = Random.Range(0, pics.Length - 1);
        return n >= cur ? n + 1 : n;                // every picture but the one up now, each as likely
    }

    /// <summary>Draws the picture(s) over the whole screen; false when there are none (the live scene shows instead).</summary>
    public static bool Draw(float w, float h)
    {
        if (!tried) Load();
        if (pics == null || pics.Length == 0) return false;
        if (Event.current.type != EventType.Repaint) return true;
        float t = Time.unscaledTime;
        if (cur < 0) { cur = Random.Range(0, pics.Length); curAt = t - Fade; holdFor = Random.Range(MinHold, MaxHold); }
        else if (t - curAt > holdFor)
        {
            int next = Pick(); if (next == cur) Repeats++;
            prev = cur; prevAt = curAt; cur = next; curAt = t; holdFor = Random.Range(MinHold, MaxHold); Changes++;
        }
        // the pointer, eased (once a frame: IMGUI repaints once, but be sure)
        if (lookFrame != Time.frameCount)
        {
            lookFrame = Time.frameCount;
            var m = Event.current.mousePosition;
            var want = new Vector2(Mathf.Clamp(m.x / Mathf.Max(1f, w) - 0.5f, -0.5f, 0.5f), Mathf.Clamp(m.y / Mathf.Max(1f, h) - 0.5f, -0.5f, 0.5f));
            look = Vector2.Lerp(look, want, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 2.5f));
        }
        float k = Mathf.Clamp01((t - curAt) / Fade); k = k * k * (3f - 2f * k);
        var was = GUI.color;
        if (prev >= 0 && k < 1f) Show(prev, w, h, t - prevAt, 1f);
        Show(cur, w, h, t - curAt, prev >= 0 ? k : 1f);
        GUI.color = was;
        return true;
    }

    static void Show(int i, float w, float h, float age, float alpha)
    {
        var tex = pics[i]; if (!tex) return;
        // cover the screen: the part of the picture with the screen's shape
        float sa = w / Mathf.Max(1f, h), ta = tex.width / (float)Mathf.Max(1, tex.height);
        float uw = 1f, vh = 1f; if (ta > sa) uw = sa / ta; else vh = ta / sa;
        // closing in through the hold and the fade either side of it
        float run = Mathf.Clamp01(age / (MaxHold + Fade * 2f));
        float z = 1f + Zoom * (0.35f + run); uw /= z; vh /= z;
        // drifting each its own way (from its number: no state to keep), and leaning off the pointer
        float a = i * 2.39996f; var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        float cx = 0.5f + dir.x * (1f - uw) * 0.45f * (run * 2f - 1f) + look.x * Lean;
        float cy = 0.5f + dir.y * (1f - vh) * 0.45f * (run * 2f - 1f) - look.y * Lean;
        cx = Mathf.Clamp(cx, uw * 0.5f, 1f - uw * 0.5f); cy = Mathf.Clamp(cy, vh * 0.5f, 1f - vh * 0.5f);
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTextureWithTexCoords(new Rect(0, 0, w, h), tex, new Rect(cx - uw * 0.5f, cy - vh * 0.5f, uw, vh), true);
    }

    /// <summary>For the tests: the next picture now, as if its time were up.</summary>
    public static void Next() { if (cur >= 0) holdFor = 0f; }
}
