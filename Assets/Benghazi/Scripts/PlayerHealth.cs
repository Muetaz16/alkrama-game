using UnityEngine;

// The player's life: enemy fire hurts, staying out of fire heals (after 5 s), 0 = dead and back to the start
// after a few seconds. The sea drowns you: chest-deep water starts a breath bar (8 s), then health drains.
// Also keeps the score: kills this life, and the best run ever (saved on the PC between sessions).
public class PlayerHealth : MonoBehaviour
{
    public float maxHealth = 100, regenDelay = 5f, regenRate = 14f;
    public float waterLevel = -0.22f, breathSeconds = 8f, drownDamage = 22f;
    public bool invulnerable;                       // the automatic test turns enemy damage off

    public float Health { get; private set; }
    public bool Dead { get; private set; }
    public float Breath { get; private set; }      // 1 = full .. 0 = drowning
    public bool InWater { get; private set; }
    public int Kills { get; private set; }
    public int Best { get; private set; }
    public int Deaths { get; private set; }
    public string LastDeath { get; private set; } = "";

    PlayerController pc; WeaponController wc; CharacterController cc; Camera cam;
    Vector3 spawnPos; Quaternion spawnRot;
    float lastHurt = -99, hurtFlash, respawnAt, feedUntil; string feed = ""; Vector3 hurtFrom;
    Texture2D vignette;

    void Start()
    {
        pc = GetComponent<PlayerController>(); wc = GetComponent<WeaponController>(); cc = GetComponent<CharacterController>();
        cam = Camera.main;
        Health = maxHealth; Breath = 1;
        spawnPos = transform.position; spawnRot = transform.rotation;
        try { Best = PlayerPrefs.GetInt("benghazi_best_kills", 0); } catch { Best = 0; }
        vignette = Vignette(256);
    }

    /// <summary>Back from the last autosave: for these few seconds nothing of the enemy's hurts him (the sea still does).</summary>
    public void Grace(float seconds) { graceUntil = Time.time + seconds; }
    public bool InGrace => Time.time < graceUntil;
    float graceUntil = -1;

    public void SetCheckpointSpawn(Vector3 pos, Quaternion rot)
    {
        spawnPos = pos;
        spawnRot = rot;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (Dead)
        {
            if (Time.time >= respawnAt)
            {
                // the owner: he does not come back in seconds where he fell - the game goes back to the last save point
                // (the stage it was saved at, with what he had then); the test harness keeps the quick redeploy
                if (!ReturnsToSave) Respawn();
                else if (!reloading)
                {
                    reloading = true;
                    bool story = HeroRoster.Mode == HeroRoster.MissionMode.VerticalSlice && CheckpointSystem.HasActiveCheckpoint;
                    Debug.Log($"[health] killed ({LastDeath}): back to the last save point ({(story ? "stage " + CheckpointSystem.Data.phaseIndex + "/6" : "the mission's start")})");
                    if (story) GameLifecycle.ResumeFromCheckpoint(); else GameLifecycle.RestartCurrentMission();
                }
            }
            return;
        }
        // the sea: water up to the chest (or deeper) uses up your breath, then you drown
        float depth = waterLevel - transform.position.y;
        InWater = depth > 0.95f;
        // he swims: breath is only used with the head under (pulled down, or dead weight); on the surface it comes back
        bool under = InWater && Camera.main && Camera.main.transform.position.y < waterLevel - 0.02f && !(pc && pc.Swimming);
        if (under) Breath = Mathf.Max(0, Breath - dt / breathSeconds);
        else Breath = Mathf.Min(1, Breath + dt / 3f);
        if (InWater && Breath <= 0) Hurt(drownDamage * dt, transform.position, "drowned", true);

        if (Time.time - lastHurt > regenDelay && Health < maxHealth) Health = Mathf.Min(maxHealth, Health + regenRate * dt);
        hurtFlash = Mathf.Max(0, hurtFlash - dt * 1.6f);
    }

    public void Damage(float amount, Vector3 from) => Hurt(amount, from, "shot", false);
    /// <summary>Health back (a side task done): up to the full amount, never past it.</summary>
    public void Heal(float amount) { if (!Dead) Health = Mathf.Min(maxHealth, Health + Mathf.Max(0f, amount)); }

    void Hurt(float amount, Vector3 from, string cause, bool always)
    {
        if (Dead || ((invulnerable || InGrace) && !always)) return;
        Health -= amount; lastHurt = Time.time; hurtFrom = from; StageStats.Hurt(amount);
        if (cause != "drowned") hurtFlash = Mathf.Min(1, hurtFlash + 0.45f);
        if (Health <= 0) Die(cause);
    }

    void Die(string cause)
    {
        Dead = true; Health = 0; Deaths++; LastDeath = cause; StageStats.Died();
        // he lies where he fell while the shahada is said over him (HitFeedback), then he is back in the fight
        respawnAt = Time.time + (HitFeedback.ShahadaLength > 0f ? 1.35f + HitFeedback.ShahadaLength + 1.2f : 4f);
        if (Kills > Best)
        {
            Best = Kills;
            try { PlayerPrefs.SetInt("benghazi_best_kills", Best); PlayerPrefs.Save(); } catch { }
        }
        if (pc) pc.frozen = true; if (wc) wc.frozen = true;
    }

    bool reloading;
    static readonly bool ReturnsToSave = !(System.Environment.CommandLine.Contains("probe") || System.Environment.CommandLine.Contains("-autotest") || System.Environment.CommandLine.Contains("-fullplaytest"));
    void Respawn()
    {
        if (cc) cc.enabled = false;
        transform.SetPositionAndRotation(spawnPos, spawnRot);
        if (cc) cc.enabled = true;
        Health = maxHealth; Breath = 1; Dead = false; hurtFlash = 0; lastHurt = -99;
        // In Free Assault reset run kill streak; in Story Mode preserve mission kill counter & checkpoint progress!
        if (HeroRoster.Mode != HeroRoster.MissionMode.VerticalSlice) Kills = 0;
        if (pc) pc.frozen = false; if (wc) wc.frozen = false;
    }

    public void AddKill(bool headshot)
    {
        Kills++;
        feed = headshot ? Loc.T("إصابة رأس قاتلة  +1", "HEADSHOT  +1") : Loc.T("تحييد هدف معادٍ  +1", "HOSTILE ELIMINATED  +1");
        feedUntil = Time.time + 2.2f;
        if (Kills > Best)
        {
            Best = Kills;
            try { PlayerPrefs.SetInt("benghazi_best_kills", Best); PlayerPrefs.Save(); } catch { }
            feed += Loc.T("   ·   رقم قياسي جديد", "   ·   NEW RECORD");
        }
    }

    static Texture2D Vignette(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).magnitude / (n / 2f);
            t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01((d - 0.62f) * 1.6f), 1.6f)));   // edges and corners only
        }
        t.Apply(); return t;
    }

    void OnGUI()
    {
        if (PhotoMode.Active) return;      // (photo mode: the HUD off the screen)
        if (GameStart.MenuOpen) return;
        float w = Screen.width, h = Screen.height; var white = Texture2D.whiteTexture;
        // under water: blue wash
        if (cam && cam.transform.position.y < waterLevel + SeaWaves.Surface(cam.transform.position.x, cam.transform.position.z)) { GUI.color = new Color(0.05f, 0.3f, 0.42f, 0.55f); GUI.DrawTexture(new Rect(0, 0, w, h), white); }
        // hurt: red edges, stronger when badly wounded
        float low = Mathf.Clamp01(1 - Health / (maxHealth * 0.5f)) * 0.7f;
        float red = Mathf.Max(hurtFlash * 0.8f, Dead ? 0.9f : low);
        if (red > 0.01f) { GUI.color = new Color(0.7f, 0.02f, 0.02f, red); GUI.DrawTexture(new Rect(0, 0, w, h), vignette); }

        // where the shots come from: drawn here only when TacticalHud's directional chevrons are inactive
        if (!TacticalHud.Active && hurtFlash > 0.05f && !Dead && cam && (hurtFrom - transform.position).sqrMagnitude > 1f)
        {
            var to = hurtFrom - cam.transform.position; to.y = 0; var fw = cam.transform.forward; fw.y = 0;
            float ang = Vector3.SignedAngle(fw, to, Vector3.up);
            var mtx = GUI.matrix; GUIUtility.RotateAroundPivot(ang, new Vector2(w / 2, h / 2));
            GUI.color = new Color(1f, 0.15f, 0.1f, Mathf.Clamp01(hurtFlash * 1.6f));
            GUI.DrawTexture(new Rect(w / 2 - 45, h / 2 - h * 0.2f, 90, 9), white);
            GUI.DrawTexture(new Rect(w / 2 - 22, h / 2 - h * 0.2f - 7, 44, 7), white);
            GUI.matrix = mtx;
        }
        var big = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(h * 0.03f), fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperRight };
        var mid = new GUIStyle(big) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(h * 0.034f) };
        var small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(h * 0.02f), fontStyle = FontStyle.Bold };
        // score & health bar: hidden when the modern TacticalHud is drawing them
        if (!TacticalHud.Active)
        {
            Label(new Rect(w - 520, 16, 500, 50), $"KILLS  {Kills}      BEST  {Best}", big, Color.white);
            // health bar, bottom left
            float bw = w * 0.2f, bx = 22, by = h - 110;
            GUI.color = new Color(0, 0, 0, 0.55f); GUI.DrawTexture(new Rect(bx - 2, by - 2, bw + 4, 18), white);
            GUI.color = Color.Lerp(new Color(0.85f, 0.12f, 0.1f), new Color(0.3f, 0.8f, 0.3f), Health / maxHealth);
            GUI.DrawTexture(new Rect(bx, by, bw * Mathf.Clamp01(Health / maxHealth), 14), white);
            Label(new Rect(bx + bw + 10, by - 6, 200, 30), $"{Mathf.CeilToInt(Health)}", small, Color.white);
        }
        // breath bar while in the water
        UiKit.Ensure(h);
        if (Breath < 0.999f)
        {
            float cw = w * 0.24f, cx = (w - cw) / 2, cy = h * 0.74f;
            GUI.color = new Color(0, 0, 0, 0.55f); GUI.DrawTexture(new Rect(cx - 2, cy - 2, cw + 4, 16), white);
            GUI.color = Breath > 0.3f ? new Color(0.35f, 0.7f, 1f) : new Color(1f, 0.35f, 0.25f);
            GUI.DrawTexture(new Rect(cx, cy, cw * Breath, 12), white);
            UiKit.LabelShadow(new Rect(cx, cy - 32, cw, 28), UiKit.ShapeIfArabic(Breath > 0 ? Loc.T("النفس", "BREATH") : Loc.T("خطر الغرق", "DROWNING")), UiKit.StHudCenter, UiKit.TextMain);
        }
        if (Dead)
        {
            string deadTitle = LastDeath == "drowned" ? Loc.T("سقطت غرقاً", "YOU DROWNED") : Loc.T("سقطت في الميدان", "KILLED IN ACTION");
            string deadSub = ReturnsToSave
                ? Loc.T($"أفضل سجل: {Best}   ·   العودة إلى آخر تخزين تلقائي خلال {Mathf.Max(0, respawnAt - Time.time):F0} ث", $"BEST RUN: {Best} KILLS   ·   BACK TO THE LAST AUTOSAVE IN {Mathf.Max(0, respawnAt - Time.time):F0}s")
                : Loc.T($"أفضل سجل: {Best}   ·   العودة للمعركة خلال {Mathf.Max(0, respawnAt - Time.time):F0} ث", $"BEST RUN: {Best} KILLS   ·   REDEPLOYING IN {Mathf.Max(0, respawnAt - Time.time):F0}s");
            // the last moments go to black before the save point is loaded
            float fade = ReturnsToSave ? Mathf.Clamp01(1f - (respawnAt - Time.time) / 1.2f) : 0f;
            if (fade > 0f) { GUI.color = new Color(0, 0, 0, fade); GUI.DrawTexture(new Rect(0, 0, w, h), white); GUI.color = Color.white; }
            UiKit.LabelShadow(new Rect(0, h * 0.38f, w, 64), UiKit.ShapeIfArabic(deadTitle), UiKit.StHero, new Color(1f, 0.26f, 0.22f));
            UiKit.LabelShadow(new Rect(0, h * 0.47f, w, 44), UiKit.ShapeIfArabic(deadSub), UiKit.StHudTitle, UiKit.TextMain);
        }
        GUI.color = Color.white;
    }

    static void Label(Rect r, string text, GUIStyle style, Color c)
    {
        GUI.color = new Color(0, 0, 0, 0.8f); GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, style);
        GUI.color = c; GUI.Label(r, text, style);
    }
}
