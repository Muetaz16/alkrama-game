using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// AAA Single-Language Modern Tactical HUD (powered by UiKit — 100% Arabic RTL OR 100% English LTR).
// Includes:
//   - Top-Left Call of Duty Rotating Tactical Minimap inside a Compass Ring (real top-down Benghazi streets/buildings/sea!)
//   - Top Tapered Compass Bar with CoD red gunfire pings
//   - Directional Hit & Near-Miss Threat Chevrons around screen center
//   - 3-Second Hold-E Radial Progress Circle for Opening/Breaching Building Doors
//   - Objective Card, Tactical Radio Comms, 7-Operator SWAT Panel, and Modern Ammo Cluster
public class TacticalHud : MonoBehaviour
{
    public static TacticalHud Instance { get; private set; }
    public static bool Active => Instance != null && !GameStart.MenuOpen;

    struct RadioMsg { public string speaker, text; public float until; }
    static readonly Queue<RadioMsg> radioQueue = new();
    static RadioMsg currentRadio;

    struct ThreatPing { public Vector3 pos; public float born, compassLife, arcLife; public bool isHit, isNear; }
    static readonly List<ThreatPing> threats = new();

    public string ObjectiveText { get; set; } = "";
    public Vector3? Waypoint { get; set; }
    public string ContextPrompt { get; set; } = "";
    public string VictoryBanner { get; set; } = "";
    public string VictorySub { get; set; } = "";

    bool hidden;
    PlayerController pc; PlayerHealth ph; WeaponController wc; TacticalMechanics tm;

    // Real top-down Benghazi Tactical Minimap Radar (true circular compass-radar with zero square overflow)
    Texture2D radarTex, radarMaskTex, arrowTex, dotTex;
    Color32[] mapPixels, radarBuf;
    Vector3 mapCenter;
    float nextRadarDraw;
    const float MapWorldSize = 440f;     // covers 440m x 440m of Benghazi Corniche & Al-Sabri
    const int MapRes = 160;
    const int RadarPix = 112;
    const float RadarRange = 64f;        // radius shown inside the circular compass-map (128 m across)

    float checkpointToastUntil;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; radioQueue.Clear(); currentRadio = default; threats.Clear(); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() => EnsureBooted();
    public static void EnsureBooted()
    {
        if (Instance || !FindFirstObjectByType<PlayerController>()) return;
        if (System.Environment.CommandLine.Contains("-autotest")) return;
        radioQueue.Clear(); currentRadio = default; threats.Clear();
        Instance = new GameObject("Tactical HUD").AddComponent<TacticalHud>();
    }

    public void ShowCheckpointToast() => checkpointToastUntil = Time.time + 3.6f;

    public static void RegisterGunfire(Vector3 shooterPos, bool isHit, bool nearMiss)
    {
        float now = Time.time;
        for (int i = 0; i < threats.Count; i++)
        {
            if (Vector3.SqrMagnitude(threats[i].pos - shooterPos) < 16f)
            {
                var p = threats[i];
                p.pos = shooterPos; p.born = now; p.compassLife = 2.8f;
                if (isHit) { p.isHit = true; p.arcLife = 1.9f; }
                else if (nearMiss && !p.isHit) { p.isNear = true; p.arcLife = Mathf.Max(p.arcLife, 1.15f); }
                threats[i] = p;
                return;
            }
        }
        if (threats.Count >= 16) threats.RemoveAt(0);
        threats.Add(new ThreatPing
        {
            pos = shooterPos, born = now, compassLife = 2.8f,
            arcLife = isHit ? 1.9f : nearMiss ? 1.15f : 0f,
            isHit = isHit, isNear = nearMiss
        });
    }

    public static void PostRadio(string speaker, string text, float pitch = 1f)
    {
        var msg = new RadioMsg { speaker = speaker, text = text, until = Time.unscaledTime + 5.2f };
        if (Time.unscaledTime > currentRadio.until) { currentRadio = msg; RadioAudio.PlayChirp(pitch); }
        else if (radioQueue.Count < 4) radioQueue.Enqueue(msg);
    }

    void Start()
    {
        pc = FindFirstObjectByType<PlayerController>();
        ph = pc ? pc.GetComponent<PlayerHealth>() : null;
        wc = pc ? pc.GetComponent<WeaponController>() : null;
        tm = pc ? pc.GetComponent<TacticalMechanics>() : null;
        BuildMinimapTextures();
        if (pc) ScanDistrictMap(pc.transform.position + pc.transform.forward * 65f);
    }

    static string Disp(string s) => UiKit.ShapeIfArabic(s);

    void Update()
    {
        if (GameStart.MenuOpen) return;
        if (!tm && pc) tm = pc.GetComponent<TacticalMechanics>();
        var k = Keyboard.current;
        if (k != null && k.hKey.wasPressedThisFrame) hidden = !hidden;
        if (Time.unscaledTime > currentRadio.until && radioQueue.Count > 0)
        {
            currentRadio = radioQueue.Dequeue();
            currentRadio.until = Time.unscaledTime + 5.2f;
            RadioAudio.PlayChirp(1f);
        }
    }

    void OnGUI()
    {
        if (GameStart.MenuOpen || hidden || DiverIntro.Running || Event.current.type != EventType.Repaint) return;
        float w = Screen.width, h = Screen.height;
        UiKit.Ensure(h);
        GUI.depth = -100;

        // The top compass strip and the top-right objective bar are gone (they repeated the minimap's compass);
        // the objective is one quiet line under the minimap instead.
        DrawTacticalMinimap(w, h);
        DrawThreatArcs(w, h);
        DrawDoorHoldCircle(w, h);
        DrawObjectiveLine(w, h);
        if (Time.time < checkpointToastUntil)
        {
            float cw = Mathf.Clamp(w * 0.25f, 250f, 320f), ch = h * 0.044f;
            var cr = new Rect(w - cw - 18f, h * 0.115f, cw, ch);
            UiKit.DrawGlassPanel(cr, new Color(0.05f, 0.14f, 0.09f, 0.88f), UiKit.Emerald, UiKit.Emerald, brackets: true);
            UiKit.LabelShadow(new Rect(cr.x + 14f, cr.y, cr.width - 28f, cr.height), Disp(Loc.T("تم حفظ نقطة التفتيش ✓", "CHECKPOINT SAVED ✓")), UiKit.StHudCenter, Color.white);
        }
        if (Waypoint.HasValue && Camera.main) DrawWaypoint(Waypoint.Value, w, h);
        if (Time.unscaledTime < currentRadio.until && !string.IsNullOrEmpty(currentRadio.text)) DrawRadio(w, h);
        DrawSquadPanel(w, h);
        DrawWeaponPanel(w, h);
        DrawStamina(w, h);

        if (!string.IsNullOrEmpty(ContextPrompt))
        {
            var pr = new Rect(w * 0.27f, h * 0.67f, w * 0.46f, h * 0.044f);
            UiKit.DrawGlassPanel(pr, UiKit.ObsidianDeep, UiKit.GoldSoft, brackets: true);
            UiKit.LabelShadow(pr, Disp(ContextPrompt), UiKit.StHudCenter, UiKit.Gold);
        }

        if (!string.IsNullOrEmpty(VictoryBanner))
        {
            var vr = new Rect(w * 0.14f, h * 0.24f, w * 0.72f, h * 0.22f);
            UiKit.DrawGlassPanel(vr, UiKit.ObsidianDeep, UiKit.Gold, brackets: true, borderThick: 2f);
            UiKit.LabelShadow(new Rect(vr.x + 18, vr.y + vr.height * 0.12f, vr.width - 36, vr.height * 0.40f), Disp(VictoryBanner), UiKit.StHudTitle, UiKit.Gold);
            UiKit.DrawGoldDivider(vr.x + vr.width * 0.2f, vr.y + vr.height * 0.54f, vr.width * 0.6f);
            UiKit.LabelShadow(new Rect(vr.x + 18, vr.y + vr.height * 0.58f, vr.width - 36, vr.height * 0.34f), Disp(VictorySub), UiKit.StHudCenter, UiKit.TextMain);
        }
        GUI.color = Color.white;
    }

    // ---- STAMINA: a thin bar under the sights, there only while he is short of breath ----
    float staminaShow;
    void DrawStamina(float w, float h)
    {
        if (!pc) return;
        staminaShow = Mathf.MoveTowards(staminaShow, pc.Stamina < 0.98f ? 1f : 0f, Time.unscaledDeltaTime / (pc.Stamina < 0.98f ? 0.15f : 0.8f));
        if (staminaShow < 0.01f) return;
        float bw = Mathf.Clamp(w * 0.12f, 140f, 240f), bh = Mathf.Max(3f, h * 0.005f);
        var r = new Rect((w - bw) * 0.5f, h * 0.62f, bw, bh);
        var c = GUI.color;
        GUI.color = UiKit.A(UiKit.ObsidianDeep, 0.7f * staminaShow); GUI.DrawTexture(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), Texture2D.whiteTexture);
        // spent: red until he has a third back and can sprint again
        var fill = pc.Exhausted ? UiKit.Crimson : Color.Lerp(UiKit.Gold, UiKit.TextMain, Mathf.InverseLerp(0.3f, 0.8f, pc.Stamina));
        float fw = r.width * pc.Stamina;
        GUI.color = UiKit.A(fill, 0.85f * staminaShow);
        // shrinks to the middle, so it reads the same in Arabic and English
        GUI.DrawTexture(new Rect(r.x + (r.width - fw) * 0.5f, r.y, fw, r.height), Texture2D.whiteTexture);
        GUI.color = c;
    }

    // ---- CALL OF DUTY CIRCULAR TACTICAL MINIMAP INSIDE COMPASS RING (Top-Left) ----
    void DrawTacticalMinimap(float w, float h)
    {
        if (!pc || !Camera.main || mapPixels == null || !radarTex) return;
        float size = Mathf.Clamp(h * 0.24f, 154f, 232f);
        float mx = 18f, my = 16f;
        var box = new Rect(mx, my, size, size);
        var center = box.center;
        float radius = size * 0.44f;
        float yaw = Camera.main.transform.eulerAngles.y;

        // Refresh the crisp 112x112 circular rotated radar bitmap at ~20 Hz (zero square overflow!)
        if (Time.unscaledTime >= nextRadarDraw)
        {
            nextRadarDraw = Time.unscaledTime + 0.05f;
            UpdateCircularRadar(pc.transform.position, yaw);
        }

        // Draw circular obsidian map with built-in anti-aliased compass bezel
        GUI.color = Color.white;
        GUI.DrawTexture(box, radarTex);

        // Subtle radar crosshairs & inner range ring
        GUI.color = new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.16f);
        GUI.DrawTexture(new Rect(center.x - 0.5f, center.y - radius * 0.88f, 1f, radius * 1.76f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(center.x - radius * 0.88f, center.y - 0.5f, radius * 1.76f, 1f), Texture2D.whiteTexture);
        if (radarMaskTex)
        {
            GUI.color = new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.22f);
            GUI.DrawTexture(new Rect(center.x - radius * 0.55f, center.y - radius * 0.55f, radius * 1.10f, radius * 1.10f), radarMaskTex);
        }

        // Map world coordinates cleanly into the circular radar disc
        float radRad = yaw * Mathf.Deg2Rad;
        float cosY = Mathf.Cos(radRad), sinY = Mathf.Sin(radRad);
        Vector2 WorldToMini(Vector3 wp, out bool clamped)
        {
            Vector3 d = wp - pc.transform.position;
            float rx = d.x * cosY - d.z * sinY;
            float rz = d.x * sinY + d.z * cosY;
            float pxPerM = (radius * 0.90f) / RadarRange;
            Vector2 p = new Vector2(rx * pxPerM, -rz * pxPerM);
            float maxR = radius * 0.86f;
            clamped = p.magnitude > maxR;
            if (clamped) p = p.normalized * maxR;
            return center + p;
        }

        // 1. Stormable building doors (subtle cyan pips)
        GUI.color = new Color(0.45f, 0.86f, 1f, 0.70f);
        foreach (var door in BuildingDoor.All)
        {
            if (!door) continue;
            Vector2 p = WorldToMini(door.Centre, out bool cl);
            if (cl) continue;
            GUI.DrawTexture(new Rect(p.x - 2f, p.y - 2f, 4f, 4f), Texture2D.whiteTexture);
        }

        // 2. All 7 Friendly SWAT Squadmates (emerald dots)
        foreach (var m in SquadManager.Mates)
        {
            if (!m) continue;
            Vector2 p = WorldToMini(m.transform.position, out _);
            GUI.color = m.IsDown ? new Color(1f, 0.4f, 0.2f, 0.95f) : UiKit.Emerald;
            GUI.DrawTexture(new Rect(p.x - 3.5f, p.y - 3.5f, 7f, 7f), dotTex ? dotTex : Texture2D.whiteTexture);
        }

        // 3. Active Hostiles (live firing pings + spotted visible hostiles in bright crimson)
        float now = Time.time;
        for (int i = 0; i < threats.Count; i++)
        {
            var th = threats[i];
            float age = now - th.born;
            if (age > th.compassLife) continue;
            Vector2 p = WorldToMini(th.pos, out _);
            float a = Mathf.Clamp01(1f - age / th.compassLife);
            GUI.color = new Color(1f, 0.16f, 0.14f, a);
            GUI.DrawTexture(new Rect(p.x - 4.5f, p.y - 4.5f, 9f, 9f), dotTex ? dotTex : Texture2D.whiteTexture);
        }
        for (int i = 0; i < EnemyAI.All.Count; i++)
        {
            var e = EnemyAI.All[i];
            if (!e || e.IsDead || !e.SeesPlayer) continue;
            Vector2 p = WorldToMini(e.transform.position, out _);
            GUI.color = new Color(1f, 0.24f, 0.18f, 0.92f);
            GUI.DrawTexture(new Rect(p.x - 3.5f, p.y - 3.5f, 7f, 7f), dotTex ? dotTex : Texture2D.whiteTexture);
        }

        // 4. Gold Mission Objective Diamond
        if (Waypoint.HasValue)
        {
            Vector2 p = WorldToMini(Waypoint.Value, out _);
            var pm = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, p);
            GUI.color = UiKit.Gold;
            GUI.DrawTexture(new Rect(p.x - 4.5f, p.y - 4.5f, 9f, 9f), Texture2D.whiteTexture);
            GUI.matrix = pm;
        }

        // 4b. The side tasks (SideTasks): a square for each one still open - green the captives, orange the stores
        foreach (var (at, col) in SideTasks.Marks)
        {
            Vector2 p = WorldToMini(at, out _);
            GUI.color = col;
            GUI.DrawTexture(new Rect(p.x - 4f, p.y - 4f, 8f, 8f), Texture2D.whiteTexture);
        }

        // 5. Player Center Directional Arrow (always pointing UP)
        GUI.color = Color.white;
        if (arrowTex) GUI.DrawTexture(new Rect(center.x - 7f, center.y - 8f, 14f, 16f), arrowTex);

        // Rotating Compass Cardinal Letters cleanly seated on the outer golden ring (N / E / S / W)
        string[] cardAr = { "ش", "ق", "ج", "غ" };
        string[] cardEn = { "N", "E", "S", "W" };
        for (int i = 0; i < 4; i++)
        {
            float angRad = (i * 90f - yaw) * Mathf.Deg2Rad;
            Vector2 pos = center + new Vector2(Mathf.Sin(angRad), -Mathf.Cos(angRad)) * (size * 0.45f);
            string lbl = Loc.IsArabic ? Disp(cardAr[i]) : cardEn[i];
            UiKit.LabelShadow(new Rect(pos.x - 10f, pos.y - 9f, 20f, 18f), lbl, UiKit.StMicroCenter, i == 0 ? UiKit.Gold : UiKit.TextMain, 1f);
        }

        UiKit.LabelShadow(new Rect(mx, my + size + 2f, size, 18f),
            Disp(Loc.T($"رادار التمشيط · {Mathf.RoundToInt(yaw):000}°", $"TACTICAL RADAR · {Mathf.RoundToInt(yaw):000}°")),
            UiKit.StMicroCenter, UiKit.Gold);
    }

    void UpdateCircularRadar(Vector3 playerPos, float yawDeg)
    {
        float rad = yawDeg * Mathf.Deg2Rad;
        float cosY = Mathf.Cos(rad), sinY = Mathf.Sin(rad);
        float halfPix = RadarPix * 0.5f;
        float invMap = MapRes / MapWorldSize;
        float pxOriginX = (playerPos.x - mapCenter.x + MapWorldSize * 0.5f) * invMap;
        float pxOriginZ = (playerPos.z - mapCenter.z + MapWorldSize * 0.5f) * invMap;
        float scale = (RadarRange / (halfPix * 0.86f)) * invMap;

        Color32 clear = new(0, 0, 0, 0);
        Color32 rimCol = new(226, 192, 108, 220);
        Color32 bezelBg = new(10, 14, 20, 232);
        Color32 fallbackSea = new(16, 42, 68, 235);

        for (int py = 0; py < RadarPix; py++)
        {
            float ny = (py + 0.5f - halfPix) / halfPix; // -1 bottom .. +1 top (forward = +ny)
            for (int px = 0; px < RadarPix; px++)
            {
                float nx = (px + 0.5f - halfPix) / halfPix;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                int idx = py * RadarPix + px;
                if (r > 0.99f) { radarBuf[idx] = clear; continue; }
                if (r > 0.955f) { radarBuf[idx] = rimCol; continue; }
                if (r > 0.855f) { radarBuf[idx] = bezelBg; continue; }
                if (r > 0.835f) { radarBuf[idx] = new Color32(195, 165, 92, 165); continue; }

                // Rotate screen radar offset (nx right, ny up/forward) into world map pixel space
                float dx = nx * halfPix * scale, dz = ny * halfPix * scale;
                int mx = Mathf.RoundToInt(pxOriginX + dx * cosY + dz * sinY);
                int mz = Mathf.RoundToInt(pxOriginZ - dx * sinY + dz * cosY);
                if (mx < 0 || mx >= MapRes || mz < 0 || mz >= MapRes)
                {
                    radarBuf[idx] = fallbackSea;
                }
                else
                {
                    var c = mapPixels[mz * MapRes + mx];
                    c.a = 228;
                    radarBuf[idx] = c;
                }
            }
        }
        radarTex.SetPixels32(radarBuf);
        radarTex.Apply(false, false);
    }

    // ---- 3-SECOND HOLD-E RADIAL PROGRESS CIRCLE FOR OPENING BUILDING DOORS ----
    void DrawDoorHoldCircle(float w, float h)
    {
        float p = BuildingDoor.HoldProgress;
        if (p <= 0.005f) return;
        float cx = w * 0.5f, cy = h * 0.5f;
        float rOuter = Mathf.Clamp(h * 0.056f, 34f, 52f);

        // Dark translucent disc backdrop
        GUI.color = new Color(0.03f, 0.04f, 0.055f, 0.80f);
        if (dotTex) GUI.DrawTexture(new Rect(cx - rOuter, cy - rOuter, rOuter * 2f, rOuter * 2f), dotTex);

        // Background track ring
        GUI.color = new Color(1f, 1f, 1f, 0.22f);
        if (radarMaskTex) GUI.DrawTexture(new Rect(cx - rOuter, cy - rOuter, rOuter * 2f, rOuter * 2f), radarMaskTex);

        // Filled radial gold progress segments (48 crisp steps around 360 degrees)
        int steps = 48;
        int lit = Mathf.CeilToInt(p * steps);
        var prev = GUI.matrix;
        for (int i = 0; i < lit; i++)
        {
            float ang = (i / (float)steps) * 360f;
            GUIUtility.RotateAroundPivot(ang, new Vector2(cx, cy));
            GUI.color = UiKit.Gold;
            GUI.DrawTexture(new Rect(cx - 2.5f, cy - rOuter + 2f, 5f, 8f), Texture2D.whiteTexture);
            GUI.matrix = prev;
        }

        // Center [E] badge + remaining seconds countdown
        UiKit.LabelShadow(new Rect(cx - 24f, cy - 18f, 48f, 24f), "E", UiKit.StBtn, Color.white);
        float rem = Mathf.Max(0f, BuildingDoor.HoldSeconds * (1f - p));
        UiKit.LabelShadow(new Rect(cx - 32f, cy + 4f, 64f, 20f), Disp(Loc.T($"{rem:F1} ث", $"{rem:F1}s")), UiKit.StMicroCenter, UiKit.Gold);
    }

    void DrawCompass(float w, float h)
    {
        var cam = Camera.main; if (!cam) return;
        float cw = w * 0.26f, ch = h * 0.036f, cx = (w - cw) * 0.5f, cy = h * 0.016f;
        GUI.color = new Color(0.03f, 0.04f, 0.055f, 0.72f);
        GUI.DrawTexture(new Rect(cx, cy, cw, ch), UiKit.TexGradFadeBoth ? UiKit.TexGradFadeBoth : Texture2D.whiteTexture);
        GUI.color = new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.35f);
        GUI.DrawTexture(new Rect(cx, cy + ch, cw, 1f), UiKit.TexGradFadeBoth ? UiKit.TexGradFadeBoth : Texture2D.whiteTexture);
        GUI.color = UiKit.Gold;
        GUI.DrawTexture(new Rect(cx + cw * 0.5f - 1f, cy - 3f, 2f, 6f), Texture2D.whiteTexture);

        float yaw = cam.transform.eulerAngles.y;
        string[] dirsAr = { "ش", "شق", "ق", "جق", "ج", "جغ", "غ", "شغ" };
        string[] dirsEn = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        for (int i = 0; i < 8; i++)
        {
            float d = Mathf.DeltaAngle(yaw, i * 45f);
            if (Mathf.Abs(d) > 62f) continue;
            float px = cx + cw * (0.5f + d / 130f);
            float edgeA = Mathf.Clamp01(1f - Mathf.InverseLerp(44f, 62f, Mathf.Abs(d)));
            string lbl = Loc.IsArabic ? Disp(dirsAr[i]) : dirsEn[i];
            Color c = i == 0 ? UiKit.Gold : UiKit.TextMain; c.a = edgeA;
            UiKit.LabelShadow(new Rect(px - 22, cy, 44, ch), lbl, UiKit.StHudCenter, c);
        }
        if (Waypoint.HasValue && pc)
        {
            Vector3 to = Waypoint.Value - pc.transform.position; to.y = 0;
            float ang = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float d = Mathf.Clamp(Mathf.DeltaAngle(yaw, ang), -62f, 62f);
            UiKit.LabelShadow(new Rect(cx + cw * (0.5f + d / 130f) - 10, cy - 2, 20, ch), "◆", UiKit.StHudCenter, UiKit.Gold);
        }
        float now = Time.time;
        for (int i = threats.Count - 1; i >= 0; i--)
        {
            var th = threats[i];
            float age = now - th.born;
            if (age > Mathf.Max(th.compassLife, th.arcLife)) { threats.RemoveAt(i); continue; }
            if (age > th.compassLife) continue;
            Vector3 to = th.pos - cam.transform.position; float dist = to.magnitude;
            if (dist > 115f || dist < 1f) continue;
            to.y = 0;
            float ang = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float d = Mathf.DeltaAngle(yaw, ang);
            if (Mathf.Abs(d) > 66f) continue;
            float alpha = Mathf.Clamp01(1f - age / th.compassLife) * Mathf.Lerp(1f, 0.45f, dist / 115f);
            float px = cx + cw * (0.5f + Mathf.Clamp(d, -62f, 62f) / 130f);
            float sz = th.isHit ? 9f : 7f;
            var prev = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, new Vector2(px, cy + ch * 0.5f));
            GUI.color = new Color(1f, 0.16f, 0.12f, alpha);
            GUI.DrawTexture(new Rect(px - sz * 0.5f, cy + (ch - sz) * 0.5f, sz, sz), Texture2D.whiteTexture);
            GUI.matrix = prev;
        }
        UiKit.LabelShadow(new Rect(cx + cw * 0.5f - 28, cy + ch + 2f, 56, h * 0.022f), $"{Mathf.RoundToInt(yaw):000}°", UiKit.StHudCenter, UiKit.Gold);
    }

    void DrawThreatArcs(float w, float h)
    {
        var cam = Camera.main; if (!cam || !UiKit.TexChevron || (ph && ph.Dead)) return;
        float now = Time.time, radius = h * 0.21f;
        Vector3 fwd = cam.transform.forward; fwd.y = 0; if (fwd.sqrMagnitude < 1e-4f) return;
        var prevMat = GUI.matrix;
        for (int i = 0; i < threats.Count; i++)
        {
            var th = threats[i];
            if (th.arcLife <= 0f) continue;
            float age = now - th.born;
            if (age > th.arcLife) continue;
            Vector3 to = th.pos - cam.transform.position; to.y = 0;
            if (to.sqrMagnitude < 0.5f) continue;
            float ang = Vector3.SignedAngle(fwd, to, Vector3.up);
            float alpha = Mathf.Pow(Mathf.Clamp01(1f - age / th.arcLife), 0.7f);
            GUIUtility.RotateAroundPivot(ang, new Vector2(w * 0.5f, h * 0.5f));
            float aw = th.isHit ? h * 0.18f : h * 0.14f;
            float ah = th.isHit ? h * 0.052f : h * 0.036f;
            GUI.color = th.isHit ? new Color(1f, 0.14f, 0.10f, alpha * 0.94f) : new Color(1f, 0.86f, 0.58f, alpha * 0.74f);
            GUI.DrawTexture(new Rect(w * 0.5f - aw * 0.5f, h * 0.5f - radius - ah * 0.5f, aw, ah), UiKit.TexChevron);
            GUI.matrix = prevMat;
        }
    }

    string lastObjective; float objectiveFreshUntil;

    /// <summary>The current objective as one small line under the minimap: bright for a few seconds when it changes,
    /// then dim, so it is there when looked for and out of the way the rest of the time.</summary>
    void DrawObjectiveLine(float w, float h)
    {
        string obj = string.IsNullOrEmpty(ObjectiveText) ? Loc.T("تأمين محور كورنيش بنغازي والصابري", "SECURE BENGHAZI CORNICHE & AL-SABRI") : ObjectiveText;
        if (obj != lastObjective) { lastObjective = obj; objectiveFreshUntil = Time.unscaledTime + 7f; }
        if (Waypoint.HasValue && pc)
            obj += Loc.T($"  {Mathf.RoundToInt(Vector3.Distance(pc.transform.position, Waypoint.Value))} م", $"  {Mathf.RoundToInt(Vector3.Distance(pc.transform.position, Waypoint.Value))}m");
        float size = Mathf.Clamp(h * 0.24f, 154f, 232f);
        var r = new Rect(18f, 16f + size + 24f, Mathf.Max(size * 1.9f, 300f), h * 0.03f);     // under the radar's bearing line
        bool fresh = Time.unscaledTime < objectiveFreshUntil;
        var st = new GUIStyle(UiKit.StHudSmall) { alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };
        UiKit.Fill(new Rect(r.x, r.y + r.height * 0.2f, 2f, r.height * 0.6f), new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, fresh ? 0.95f : 0.5f), 1f);
        UiKit.LabelShadow(new Rect(r.x + 8f, r.y, r.width - 8f, r.height), Disp(obj), st, new Color(1f, 1f, 1f, fresh ? 0.95f : 0.62f));
    }

    void DrawObjective(float w, float h)
    {
        float bw = Mathf.Clamp(w * 0.39f, 410f, 620f), bh = h * 0.082f, bx = w - bw - 18f, by = h * 0.016f;
        UiKit.DrawGlassPanel(new Rect(bx, by, bw, bh), new Color(0.04f, 0.052f, 0.068f, 0.74f), UiKit.BorderDim, UiKit.Gold);
        string obj = string.IsNullOrEmpty(ObjectiveText) ? Loc.T("تأمين محور كورنيش بنغازي والصابري", "SECURE BENGHAZI CORNICHE & AL-SABRI") : ObjectiveText;
        if (Waypoint.HasValue && pc)
            obj += Loc.T($" ({Mathf.RoundToInt(Vector3.Distance(pc.transform.position, Waypoint.Value))} م)", $" ({Mathf.RoundToInt(Vector3.Distance(pc.transform.position, Waypoint.Value))}m)");
        UiKit.LabelShadow(new Rect(bx + 14, by + 5, bw - 28, bh * 0.48f), Disp(obj), UiKit.StHudMed, UiKit.TextMain);
        int kills = ph ? ph.Kills : 0;
        string meta = Loc.T($"{Loc.DifficultyName(Difficulty.Current)}  ·  القتلى: {kills}  ·  [H] الواجهة",
                            $"{Loc.DifficultyName(Difficulty.Current)}  ·  KILLS: {kills}  ·  [H] HUD");
        UiKit.LabelShadow(new Rect(bx + 14, by + bh * 0.54f, bw - 28, bh * 0.38f), Disp(meta), UiKit.StHudSmall, UiKit.Gold);
    }

    void DrawWaypoint(Vector3 worldPos, float w, float h)
    {
        var cam = Camera.main;
        Vector3 vp = cam.WorldToViewportPoint(worldPos + Vector3.up * 2.2f);
        if (vp.z <= 0f) return;
        float sx = Mathf.Clamp(vp.x * w, 36, w - 36);
        float sy = Mathf.Clamp((1f - vp.y) * h, 52, h - 64);
        int dist = pc ? Mathf.RoundToInt(Vector3.Distance(pc.transform.position, worldPos)) : 0;
        UiKit.LabelShadow(new Rect(sx - 24, sy - 20, 48, 22), "◆", UiKit.StHudCenter, UiKit.Gold);
        UiKit.LabelShadow(new Rect(sx - 36, sy, 72, 20), Disp(Loc.T($"{dist} م", $"{dist}m")), UiKit.StMicroCenter, UiKit.TextMain);
    }

    void DrawRadio(float w, float h)
    {
        // as wide as what is said (within limits); a longer message is set a little smaller so that it still fits
        string said = Disp(currentRadio.text); var stSaid = UiKit.StHudSmall;
        float need = stSaid.CalcSize(new GUIContent(said)).x, room = w * 0.70f - h * 0.088f * 0.5f - 40f;
        if (need > room) { stSaid = new GUIStyle(stSaid) { fontSize = Mathf.Max(10, Mathf.FloorToInt(stSaid.fontSize * Mathf.Max(0.72f, room / need))), clipping = TextClipping.Clip }; need = room; }
        float rh = h * 0.088f, rw = Mathf.Clamp(need + rh * 0.5f + 44f, w * 0.30f, w * 0.70f), rx = 18f, ry = h * 0.34f;
        var r = new Rect(rx, ry, rw, rh);
        UiKit.DrawGlassPanel(r, new Color(0.04f, 0.055f, 0.065f, 0.78f), new Color(UiKit.Emerald.r, UiKit.Emerald.g, UiKit.Emerald.b, 0.35f), UiKit.Emerald);

        float icSz = rh * 0.50f;
        float icX = Loc.IsArabic ? r.xMax - icSz - 14f : r.x + 14f;
        if (UiKit.IcRadio)
        {
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 8f);
            GUI.color = new Color(UiKit.Emerald.r, UiKit.Emerald.g, UiKit.Emerald.b, pulse);
            GUI.DrawTexture(new Rect(icX, r.y + (rh - icSz) * 0.5f, icSz, icSz), UiKit.IcRadio, ScaleMode.ScaleToFit);
        }
        float tx = Loc.IsArabic ? r.x + 14f : icX + icSz + 10f;
        float tw = rw - icSz - 36f;
        string prefix = Loc.T("لاسلكي  ·  ", "RADIO  ·  ");
        UiKit.LabelShadow(new Rect(tx, ry + 5, tw, rh * 0.42f), Disp(prefix + currentRadio.speaker), UiKit.StHudMed, UiKit.Gold);
        UiKit.LabelShadow(new Rect(tx, ry + rh * 0.46f, tw, rh * 0.46f), said, stSaid, UiKit.TextMain);
    }

    void DrawSquadPanel(float w, float h)
    {
        float sw = w * 0.285f, lineH = h * 0.0245f;
        int count = SquadManager.Mates.Count;
        float sh = (count > 0 ? (count + 2) * lineH : 2 * lineH) + 22f;
        float sx = 18f, sy = h - sh - 18f;
        UiKit.DrawGlassPanel(new Rect(sx, sy, sw, sh), new Color(0.038f, 0.050f, 0.064f, 0.74f), UiKit.BorderDim);

        float hp = ph ? Mathf.Clamp01(ph.Health / 100f) : 1f;
        var barBg = new Rect(sx + 10f, sy + 8f, sw - 20f, 7f);
        GUI.color = new Color(0.12f, 0.14f, 0.17f, 0.92f); GUI.DrawTexture(barBg, Texture2D.whiteTexture);
        GUI.color = hp > 0.35f ? UiKit.TextMain : new Color(0.96f, 0.22f, 0.18f);
        GUI.DrawTexture(new Rect(barBg.x, barBg.y, barBg.width * hp, barBg.height), Texture2D.whiteTexture);

        float curY = sy + 20f;
        if (count > 0)
        {
            string hdr = Loc.T($"فرقة المغاوير ({count + 1} مقاتلين)  ·  انتشار تكتيكي حر", $"COMMANDO TEAM ({count + 1})  ·  AUTONOMOUS TACTICS");
            UiKit.LabelShadow(new Rect(sx + 10, curY, sw - 20, lineH), Disp(hdr), UiKit.StHudSmall, UiKit.Gold);
            curY += lineH;
            for (int i = 0; i < count; i++)
            {
                var m = SquadManager.Mates[i]; if (!m) continue;
                Color dotCol = m.IsDown ? new Color(0.95f, 0.30f, 0.25f) : UiKit.Emerald;
                float dotX = Loc.IsArabic ? sx + sw - 16f : sx + 10f;
                GUI.color = dotCol;
                GUI.DrawTexture(new Rect(dotX, curY + lineH * 0.36f, 5f, 5f), Texture2D.whiteTexture);
                Color txtCol = m.IsDown ? new Color(0.96f, 0.42f, 0.38f) : new Color(0.90f, 0.94f, 0.92f);
                UiKit.LabelShadow(new Rect(sx + 20, curY, sw - 42, lineH), Disp($"{m.DisplayName}  —  {m.StatusText}"), UiKit.StHudSmall, txtCol);
                curY += lineH;
            }
            string ordTxt = Loc.T("F1 حر  ·  F2 هجوم  ·  F3 تثبيت  ·  F4 اقتحام", "F1 AUTO  ·  F2 ASSAULT  ·  F3 HOLD  ·  F4 BREACH");
            UiKit.LabelShadow(new Rect(sx + 10, curY + 2f, sw - 20, lineH * 0.9f), Disp(ordTxt), UiKit.StHudSmall, new Color(0.66f, 0.76f, 0.72f));
        }
        else
        {
            string waiting = MissionDirector.Infiltrating
                ? Loc.T("وحدك على الشاطئ — زورق الرفاق ينتظر طلقتك الأولى", "ALONE ON THE BEACH — THE SQUAD'S BOAT WAITS FOR YOUR FIRST SHOT")
                : SquadManager.Instance && SquadManager.Instance.AssaultBoat && !SquadManager.Instance.BoatLanded
                ? Loc.T("زورق الرفاق في الطريق إلى الشاطئ", "THE SQUAD'S BOAT IS ON ITS WAY IN")
                : Loc.T("تقاتل وحدك", "FIGHTING ALONE");
            UiKit.LabelShadow(new Rect(sx + 10, curY, sw - 20, lineH), Disp(waiting), UiKit.StHudSmall, UiKit.Gold);
        }
    }

    void DrawWeaponPanel(float w, float h)
    {
        if (!wc) return;
        float ww = w * 0.27f, wh = h * 0.132f, wx = w - ww - 18f, wy = h - wh - 18f;
        UiKit.DrawGlassPanel(new Rect(wx, wy, ww, wh), new Color(0.038f, 0.050f, 0.064f, 0.76f), UiKit.BorderDim, UiKit.Gold);

        var wep = wc.W;
        bool nade = wc.GrenadeInHand;
        if (nade)
        {
            int left = tm ? tm.CarriedLeft : 0;
            UiKit.LabelShadow(new Rect(wx + 10, wy + 4, ww * 0.48f, wh * 0.46f), $"{left}", UiKit.StAmmoBig, left <= 1 ? new Color(1f, 0.30f, 0.24f) : UiKit.TextMain);
        }
        else if (wep.melee)
        {
            UiKit.LabelShadow(new Rect(wx + 14, wy + 6, ww - 28, wh * 0.44f), Disp(Loc.T("قتال قريب", "MELEE")), UiKit.StHudTitle, UiKit.TextMain);
        }
        else
        {
            Color magCol = wep.mag <= Mathf.Max(3, wep.magSize / 6) ? new Color(1f, 0.30f, 0.24f) : UiKit.TextMain;
            UiKit.LabelShadow(new Rect(wx + 10, wy + 4, ww * 0.48f, wh * 0.46f), $"{wep.mag}", UiKit.StAmmoBig, magCol);
            UiKit.LabelShadow(new Rect(wx + ww * 0.54f, wy + 12, ww * 0.40f, wh * 0.36f), $"/  {wep.reserve}", UiKit.StAmmoSub, UiKit.Gold);
        }
        string mountTag = tm && tm.IsMounted ? Loc.T("  ·  مثبّت", "  ·  MOUNTED") : "";
        UiKit.LabelShadow(new Rect(wx + 14, wy + wh * 0.49f, ww - 28, wh * 0.23f), Disp((nade ? (HeroRoster.Grenade == 1 ? Loc.T("قنبلة صوتية", "STUN GRENADE") : HeroRoster.Grenade == 2 ? Loc.T("قنبلة دخانية", "SMOKE GRENADE") : Loc.T("قنبلة يدوية", "FRAG GRENADE")) : Loc.WeaponName(wc.current, wep.name)) + mountTag), UiKit.StHudMed, UiKit.Gold);
        int sm = tm ? tm.SmokeCount : 0, fl = tm ? tm.FlashCount : 0, fr = tm ? tm.FragCount : 0;
        // the slots in the order of the keys: 1 rifle, 2 machine gun (or the sniper rifle), 3 RPG-7, 4 grenades, F knife
        string mg = HeroRoster.SecondWeapon == 2 ? Loc.T("[2] رشاش / قناصة", "[2] MG / SVD") : Loc.T("[2] رشاش", "[2] MG");
        string first = HeroRoster.SecondWeapon == 0 ? Loc.T("[1] بندقية  ·  ", "[1] AK  ·  ") : "";
        string rpg = HeroRoster.SecondWeapon == 1 ? Loc.T("  ·  [3] آر بي جي", "  ·  [3] RPG") : "";
        string nadeKey = HeroRoster.Grenade == 1 ? Loc.T($"[4] صوتية {fl}", $"[4] STUN {fl}") : HeroRoster.Grenade == 2 ? Loc.T($"[4] دخان {sm}", $"[4] SMOKE {sm}") : Loc.T($"[4] رمانة {fr}", $"[4] FRAG {fr}");
        string gear = HeroRoster.Unrestricted ? $"[6] SMOKE {sm}  ·  [7] FLASH {fl}  ·  [8] FRAG {fr}" : Loc.T($"{first}{mg}{rpg}  ·  {nadeKey}  ·  [F] سكين", $"{first}{mg}{rpg}  ·  {nadeKey}  ·  [F] KNIFE");
        UiKit.LabelShadow(new Rect(wx + 14, wy + wh * 0.74f, ww - 28, wh * 0.22f), Disp(gear), UiKit.StHudSmall, UiKit.TextMuted);
    }

    // ---- Real Top-Down Benghazi District Radar Scan (<15 ms once at Start!) ----
    void ScanDistrictMap(Vector3 center)
    {
        mapCenter = new Vector3(center.x, 0f, center.z);
        radarTex = new Texture2D(RadarPix, RadarPix, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        radarBuf = new Color32[RadarPix * RadarPix];
        var heightGrid = new float[MapRes * MapRes];
        mapPixels = new Color32[MapRes * MapRes];
        float step = MapWorldSize / MapRes;
        float half = MapWorldSize * 0.5f;

        for (int z = 0; z < MapRes; z++)
            for (int x = 0; x < MapRes; x++)
            {
                float wx = mapCenter.x - half + (x + 0.5f) * step;
                float wz = mapCenter.z - half + (z + 0.5f) * step;
                if (Physics.Raycast(new Vector3(wx, 85f, wz), Vector3.down, out var h, 105f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    heightGrid[z * MapRes + x] = h.point.y;
                else
                    heightGrid[z * MapRes + x] = -2f;
            }

        Color32 colSea = new(16, 42, 68, 255);
        Color32 colStreet = new(34, 41, 50, 255);
        Color32 colBuild = new(74, 84, 96, 255);
        Color32 colEdge = new(132, 142, 152, 255);

        for (int z = 0; z < MapRes; z++)
            for (int x = 0; x < MapRes; x++)
            {
                float y = heightGrid[z * MapRes + x];
                if (y < -0.15f) { mapPixels[z * MapRes + x] = colSea; continue; }
                if (y > 2.65f)
                {
                    bool edge = (x > 0 && heightGrid[z * MapRes + x - 1] <= 2.65f)
                             || (x < MapRes - 1 && heightGrid[z * MapRes + x + 1] <= 2.65f)
                             || (z > 0 && heightGrid[(z - 1) * MapRes + x] <= 2.65f)
                             || (z < MapRes - 1 && heightGrid[(z + 1) * MapRes + x] <= 2.65f);
                    mapPixels[z * MapRes + x] = edge ? colEdge : colBuild;
                }
                else mapPixels[z * MapRes + x] = colStreet;
            }
    }

    void BuildMinimapTextures()
    {
        // Crisp ring texture (for radar range ring & Hold-E door track)
        radarMaskTex = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
        {
            float dx = (x + 0.5f) / 64f - 1f, dy = (y + 0.5f) / 64f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(1f - Mathf.Abs(r - 0.90f) / 0.06f);
            radarMaskTex.SetPixel(x, y, new Color(1, 1, 1, a));
        }
        radarMaskTex.Apply();

        // Crisp circle dot (for SWAT, threats, and door circle backdrop)
        dotTex = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
        {
            float dx = (x + 0.5f) / 16f - 1f, dy = (y + 0.5f) / 16f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy);
            dotTex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01((1f - r) * 6f)));
        }
        dotTex.Apply();

        // Crisp player directional chevron arrow (pointing UP)
        arrowTex = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
        {
            float u = (x + 0.5f) / 16f - 1f, v = (y + 0.5f) / 32f; // v=1 top tip, v=0 bottom notch
            bool inside = Mathf.Abs(u) < (1f - v) * 0.95f && v > 0.16f + Mathf.Abs(u) * 0.25f;
            arrowTex.SetPixel(x, y, inside ? Color.white : Color.clear);
        }
        arrowTex.Apply();
    }
}
