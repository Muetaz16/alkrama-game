using System.Collections.Generic;
using UnityEngine;

// ---- THE ARMOURY (owner's brief, 13 Dec 2026): a ring of weapons, a rail of the kinds, a radial gunsmith ----
// The page is two things: on the trailing side (the right in Arabic) a narrow glass rail of the seven kinds, the open
// one unfolded into its weapons, what he carries at its foot with the weight and the way on; the rest of the page is
// the stage - every weapon of the open kind on a ring in the air over the city (WeaponPreview.Ring: no box round it),
// the one in front whole and lit, the others round the back, and under them a thin strip of what the one in front is.
// The wheel over the stage, the arrows (or A / D), the arrows at the ring's ends, a click on a gun at the back or on a
// name in the rail bring a weapon round to the front the short way; a drag turns the one in front right round.
// MODIFY (the button, a double click on the gun, or E) sends the others away and breaks the one in front down into its
// eight parts in the middle; under it a dial of what can be changed (the optic, the stock, the muzzle, the clamp, the
// camouflage, the coat, the sight picture), the front one joined by a fine line to its part; the chosen point's choices
// on an arc under the dial, their effect on the figures shown before they are taken. Escape or DONE puts it together.
// The rule of what one man carries is unchanged (a machine gun, ONE second weapon, ONE kind of grenade, a knife).
public partial class GameStart
{
    static readonly WeaponCategory[] RailOrder = { WeaponCategory.MachineGun, WeaponCategory.Rifle, WeaponCategory.Sniper, WeaponCategory.Launcher, WeaponCategory.Smg, WeaponCategory.Pistol, WeaponCategory.Grenade };
    static readonly float[] railOpen = new float[WeaponCatalog.CategoryCount];
    static float railScroll;
    static float gsDialPos;
    static Vector2 armDownAt; static int armDownSlot = -1;
    static readonly Vector2[] groundA = new Vector2[72], groundB = new Vector2[72];
    static readonly Vector2[,] gsAnc = new Vector2[WeaponPreview.PartCount, WeaponPreview.AnchorCount];
    static readonly List<WeaponDef> ringDefs = new(); static readonly List<int> ringIdx = new(); static int[] ringArr = new int[0];
    static Texture2D softDisc;
    static GUIStyle railHead, railItem, railChip, gsNode, wrapMicro, numStyle, roundMark, weightStyle;
    static float lastWheelStep;
    static int armStepQueued;      // a step round the ring asked by the keys (Update), the wheel or the arrows
    static bool armGsToggle;       // the key E (Update)

    static Texture2D SoftDisc()
    {
        if (softDisc) return softDisc;
        const int n = 128; softDisc = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).magnitude / (n / 2f), a = Mathf.Clamp01(1 - d); a = a * a * (3 - 2 * a);
            px[y * n + x] = new Color(1, 1, 1, a);
        }
        softDisc.SetPixels(px); softDisc.Apply(); return softDisc;
    }
    static Vector2 ToScr(Rect r, Vector2 vp) => new Vector2(r.x + vp.x * r.width, r.y + (1f - vp.y) * r.height);
    static Color GoldA(float a) => new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, a);
    static readonly Color Smoke = new Color(10 / 255f, 12 / 255f, 16 / 255f, 0.55f);

    void OpenGunsmith(WeaponDef d) { if (armModify || !d) return; MenuAudio.Disassemble(); armAdsPreview = false; armModify = true; Take(d); WeaponPreview.Explode(true); }
    void CloseGunsmith(bool sound = true) { if (!armModify) return; if (sound) MenuAudio.Disassemble(); armModify = false; armAdsPreview = false; WeaponPreview.Explode(false); WeaponPreview.ResetOrbit(); }

    // the keys of the armoury, read in Update: the ring round (right / D the next, left / A the one before), E the modification
    void ArmoryKeys(UnityEngine.InputSystem.Keyboard k)
    {
        if (k == null || TypingName) return;
        if (!armModify)
        {
            if (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame) armStepQueued += 1;
            if (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame) armStepQueued -= 1;
        }
        if (k.eKey.wasPressedThisFrame) armGsToggle = true;
    }

    void ArmStyles()
    {
        if (railHead != null && railHead.fontSize == UiKit.StSmallLead.fontSize && railHead.font == UiKit.StSmallLead.font) return;
        railHead = new GUIStyle(UiKit.StSmallLead) { fontStyle = FontStyle.Bold, clipping = TextClipping.Clip };
        railItem = new GUIStyle(UiKit.StMicroLead) { fontSize = Mathf.RoundToInt(UiKit.StSmallLead.fontSize * 0.86f), clipping = TextClipping.Clip };
        railChip = new GUIStyle(UiKit.StMicroCenter) { fontSize = Mathf.RoundToInt(UiKit.StMicroCenter.fontSize * 0.86f), clipping = TextClipping.Clip };
        gsNode = new GUIStyle(UiKit.StMicroCenter) { clipping = TextClipping.Clip };
        wrapMicro = new GUIStyle(UiKit.StMicroLead) { wordWrap = true, clipping = TextClipping.Clip };
        numStyle = new GUIStyle(UiKit.StBtnLead) { font = UiKit.EnFont, fontStyle = FontStyle.Bold };
        roundMark = new GUIStyle(UiKit.StBtnLead) { alignment = TextAnchor.MiddleCenter, font = UiKit.EnFont, fontSize = Mathf.RoundToInt(UiKit.StBtnLead.fontSize * 1.5f) };
        weightStyle = new GUIStyle(railChip) { alignment = Loc.IsArabic ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight };
    }

    void DrawArmory(float w, float h)
    {
        float u = UiKit.U;
        float pw = Mathf.Min(w * 0.90f, h * 1.56f), px = (w - pw) * 0.5f;
        DrawTopBar(px, h * 0.028f, pw, h * 0.078f, Tx("مستودع السلاح  —  عتاد المقاتل", "THE ARMOURY  —  WHAT YOU CARRY"), backTarget: BackOf(MissionLoadout.Weapons));
        DrawSteps(w, h, MissionLoadout.Weapons);
        var cat = WeaponCatalog.Get();
        if (armFocus != lastArmFocus) { lastArmFocus = armFocus; armCat = armFocus == 2 ? WeaponCategory.Grenade : armFocus == 1 ? CategoryOfSecond : WeaponCategory.MachineGun; }
        if (chipStyle == null || chipStyle.fontSize != UiKit.StSmallLead.fontSize || chipStyle.font != UiKit.StSmallLead.font) chipStyle = new GUIStyle(UiKit.StSmallLead) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
        ArmStyles();
        weightStyle.alignment = Loc.IsArabic ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;

        float mx = w * 0.022f, top = h * 0.118f, bottom = h * 0.952f;
        float railW = Mathf.Round(w * 0.22f), gap = w * 0.010f;
        var rail = new Rect(Loc.IsArabic ? w - mx - railW : mx, top, railW, bottom - top);
        var stage = new Rect(Loc.IsArabic ? mx : mx + railW + gap, top, w - mx * 2 - railW - gap, bottom - top);

        // ---- the kind open, the weapon in front, the ring's entries ----
        var list = new List<WeaponDef>(cat.In(armCat));
        if (!armViewed.TryGetValue(armCat, out var viewed) || !list.Contains(viewed)) viewed = list.Find(Carried) ?? (list.Count > 0 ? list[0] : null);
        ringDefs.Clear(); ringIdx.Clear();
        foreach (var d in list) { int e = EntryOf(d); if (e >= 0) { ringDefs.Add(d); ringIdx.Add(e); } }
        bool sameRing = ringArr.Length == ringIdx.Count;
        if (sameRing) for (int j = 0; j < ringArr.Length; j++) if (ringArr[j] != ringIdx[j]) { sameRing = false; break; }
        if (!sameRing) ringArr = ringIdx.ToArray();
        if (armStepQueued != 0 && Event.current.type == EventType.Repaint)
        {
            if (!armModify && ringDefs.Count > 1)
            {
                int at = Mathf.Max(0, ringDefs.IndexOf(viewed));
                viewed = ringDefs[((at + armStepQueued) % ringDefs.Count + ringDefs.Count) % ringDefs.Count];
                MenuAudio.RingTick(); WeaponPreview.ResetOrbit();
            }
            armStepQueued = 0;
        }
        bool canMod = viewed && viewed.Issued && (viewed.camo || viewed.optics || viewed.muzzle || viewed.stocks) && armCat != WeaponCategory.Grenade;
        if (!canMod && armModify) CloseGunsmith(false);
        if (armGsToggle) { armGsToggle = false; if (armModify) CloseGunsmith(); else if (canMod) OpenGunsmith(viewed); }
        if (armModify && viewed && !Carried(viewed)) Take(viewed);

        viewed = DrawArmoryRail(rail, cat, viewed, u);
        armViewed[armCat] = viewed;
        int front = viewed ? ringDefs.IndexOf(viewed) : -1;
        DrawArmoryStage(stage, viewed, front, canMod, u);
    }

    // ---------------------------------------------------------------------------------------------------------
    WeaponDef DrawArmoryRail(Rect rail, WeaponCatalog cat, WeaponDef viewed, float u)
    {
        var ev = Event.current;
        // the glass: smoky, the city still seen through it; a fine gold edge on the stage's side
        UiKit.Fill(rail, new Color(11 / 255f, 13 / 255f, 17 / 255f, 0.58f), 10f * u);
        float ew = Mathf.Max(1f, 1.5f * u);
        UiKit.Fill(new Rect(Loc.IsArabic ? rail.x : rail.xMax - ew, rail.y + rail.height * 0.04f, ew, rail.height * 0.92f), GoldA(0.35f), 0f);

        float pad = 14 * u, footH = 200 * u;
        var listR = new Rect(rail.x + pad, rail.y + pad, rail.width - pad * 2, rail.height - footH - pad * 2);
        var foot = new Rect(rail.x + pad, rail.yMax - footH, rail.width - pad * 2, footH - pad);
        float headH = 40 * u, rowH = 34 * u, dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);

        if (ev.type == EventType.Repaint)
            for (int c = 0; c < WeaponCatalog.CategoryCount; c++) railOpen[c] = Mathf.MoveTowards(railOpen[c], (WeaponCategory)c == armCat ? 1f : 0f, dt / 0.22f);
        float content = 0f;
        foreach (var c in RailOrder) { int n = 0; foreach (var _ in cat.In(c)) n++; content += headH + 4 * u + n * rowH * Mathf.SmoothStep(0, 1, railOpen[(int)c]); }
        float maxScroll = Mathf.Max(0f, content - listR.height);
        if (ev.type == EventType.ScrollWheel && listR.Contains(ev.mousePosition)) { railScroll = Mathf.Clamp(railScroll + ev.delta.y * 14f * u, 0f, maxScroll); ev.Use(); }
        railScroll = Mathf.Clamp(railScroll, 0f, maxScroll);

        GUI.BeginClip(listR);
        float y = -railScroll, lw = listR.width;
        foreach (var c in RailOrder)
        {
            var defs = new List<WeaponDef>(cat.In(c)); int n = defs.Count; bool open = c == armCat;
            bool carriedHere = false; foreach (var d in defs) if (Carried(d)) carriedHere = true;
            var hr = new Rect(0, y, lw, headH); bool hov = hr.Contains(ev.mousePosition);
            UiKit.Fill(hr, open ? GoldA(0.16f) : new Color(1, 1, 1, hov ? 0.09f : 0.04f), 6f * u);
            if (open) UiKit.Fill(new Rect(Loc.IsArabic ? hr.xMax - 3 * u : hr.x, hr.y + headH * 0.2f, 3 * u, headH * 0.6f), UiKit.Gold, 1.5f * u);
            Color hc = n == 0 ? new Color(1, 1, 1, 0.42f) : open ? UiKit.Gold : hov ? Color.white : UiKit.TextMain;
            float cw = n == 0 ? 64 * u : 30 * u;
            var cr = new Rect(Loc.IsArabic ? hr.x + 10 * u : hr.xMax - 10 * u - cw, hr.y + (headH - 22 * u) * 0.5f, cw, 22 * u);
            var nameR = Loc.IsArabic ? new Rect(cr.xMax + 26 * u, hr.y, hr.xMax - cr.xMax - 40 * u, hr.height) : new Rect(hr.x + 14 * u, hr.y, cr.x - hr.x - 40 * u, hr.height);
            UiKit.LabelShadow(nameR, CatName(c), railHead, hc, 1f);
            UiKit.Fill(cr, n == 0 ? GoldA(0.10f) : new Color(1, 1, 1, 0.08f), 11 * u);
            UiKit.LabelShadow(cr, n == 0 ? Tx("قريباً", "SOON") : $"{n}", railChip, n == 0 ? GoldA(0.6f) : UiKit.TextMuted, 1f);
            if (carriedHere) UiKit.Fill(new Rect(Loc.IsArabic ? cr.xMax + 8 * u : cr.x - 14 * u, hr.y + headH * 0.5f - 3 * u, 6 * u, 6 * u), UiKit.Emerald, 3 * u);
            GUI.color = Color.white;
            if (GUI.Button(hr, GUIContent.none, GUIStyle.none) && !open)
            {
                MenuAudio.Tab(); armCat = c; CloseGunsmith(false); WeaponPreview.ResetOrbit();
                armFocus = lastArmFocus = c == WeaponCategory.Grenade ? 2 : c == WeaponCategory.MachineGun ? 0 : 1;
            }
            y += headH + 4 * u;
            float o = Mathf.SmoothStep(0, 1, railOpen[(int)c]);
            if (o > 0.01f && n > 0)
            {
                float blockH = n * rowH * o;
                GUI.BeginClip(new Rect(0, y, lw, blockH));
                float ry = 0;
                foreach (var d in defs)
                {
                    var r = new Rect(0, ry, lw, rowH - 2 * u); bool rh = r.Contains(Event.current.mousePosition);
                    bool isFront = open && d == viewed, carried = Carried(d), issued = d.Issued;
                    if (isFront) UiKit.Fill(r, GoldA(0.12f), 5 * u); else if (rh) UiKit.Fill(r, new Color(1, 1, 1, 0.06f), 5 * u);
                    // the gold mark by the one on show, breathing; a quiet dot by the others
                    float dot = 7 * u, dcx = Loc.IsArabic ? r.xMax - 18 * u : r.x + 18 * u, dcy = r.y + r.height * 0.5f;
                    if (isFront)
                    {
                        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.2f), hs = dot * (1f + pulse);
                        UiKit.Fill(new Rect(dcx - hs * 0.5f, dcy - hs * 0.5f, hs, hs), GoldA(0.28f), hs * 0.5f);
                        UiKit.Fill(new Rect(dcx - dot * 0.5f, dcy - dot * 0.5f, dot, dot), UiKit.Gold, dot * 0.5f);
                    }
                    else UiKit.Fill(new Rect(dcx - dot * 0.25f, dcy - dot * 0.25f, dot * 0.5f, dot * 0.5f), new Color(1, 1, 1, issued ? 0.30f : 0.15f), dot * 0.25f);
                    float chipW = carried ? 62 * u : 0f;
                    var tr = Loc.IsArabic ? new Rect(r.x + 8 * u + chipW, r.y, r.width - 40 * u - chipW, r.height) : new Rect(r.x + 32 * u, r.y, r.width - 40 * u - chipW, r.height);
                    UiKit.LabelShadow(tr, Tx(d.nameAr, d.nameEn), railItem, !issued ? new Color(1, 1, 1, 0.4f) : isFront || rh ? Color.white : UiKit.TextMain, 1f);
                    if (carried)
                    {
                        var ch = new Rect(Loc.IsArabic ? r.x + 4 * u : r.xMax - chipW, r.y + (r.height - 20 * u) * 0.5f, chipW - 4 * u, 20 * u);
                        UiKit.Fill(ch, new Color(UiKit.Emerald.r, UiKit.Emerald.g, UiKit.Emerald.b, 0.22f), 10 * u);
                        UiKit.Stroke(ch, new Color(UiKit.Emerald.r, UiKit.Emerald.g, UiKit.Emerald.b, 0.75f), Mathf.Max(1f, u), 10 * u);
                        UiKit.LabelShadow(ch, Tx("معك ✓", "✓ CARRIED"), railChip, UiKit.Emerald, 1f);
                    }
                    GUI.color = Color.white;
                    if (GUI.Button(r, GUIContent.none, GUIStyle.none) && d != viewed) { MenuAudio.Weapon(); if (armModify) CloseGunsmith(false); WeaponPreview.ResetOrbit(); viewed = d; }
                    ry += rowH;
                }
                GUI.EndClip();
                y += blockH;
            }
        }
        GUI.EndClip();
        if (maxScroll > 1f)
        {
            float th = listR.height * listR.height / (listR.height + maxScroll), ty = listR.y + (listR.height - th) * railScroll / maxScroll;
            UiKit.Fill(new Rect(Loc.IsArabic ? rail.x + 4 * u : rail.xMax - 7 * u, ty, 3 * u, th), GoldA(0.45f), 1.5f * u);
        }

        // ---- the foot: what he carries, its weight, the way on ----
        UiKit.Fill(new Rect(foot.x, foot.y, foot.width, Mathf.Max(1f, u)), GoldA(0.30f), 0f);
        float fy = foot.y + 10 * u, wgt = LoadWeight();
        var titleR = new Rect(Loc.IsArabic ? foot.x + foot.width * 0.35f : foot.x, fy, foot.width * 0.65f, 24 * u);
        var wR = new Rect(Loc.IsArabic ? foot.x : foot.x + foot.width * 0.65f, fy, foot.width * 0.35f, 24 * u);
        UiKit.LabelShadow(titleR, Tx("عتادك الحالي", "YOUR LOADOUT"), railHead, UiKit.Gold, 1f);
        UiKit.LabelShadow(wR, Tx($"≈ {wgt:F0} كغ", $"≈ {wgt:F0} kg"), weightStyle, wgt > 34f ? new Color(1f, 0.55f, 0.35f) : UiKit.Gold, 1f);
        fy += 30 * u;
        var mine = new[] { (WeaponCategory.MachineGun, cat.Find(WeaponBinding.MachineGun, HeroRoster.MachineGun)),
                           (CategoryOfSecond, HeroRoster.SecondWeapon == 1 ? cat.Find(WeaponBinding.Rpg, 0) : HeroRoster.SecondWeapon == 2 ? cat.Find(WeaponBinding.Svd, 0) : cat.Find(WeaponBinding.Rifle, GunFactory.Rifle)),
                           (WeaponCategory.Grenade, cat.Find(WeaponBinding.Grenade, HeroRoster.Grenade)) };
        foreach (var (c, d) in mine)
        {
            var r = new Rect(foot.x, fy, foot.width, 24 * u); bool hov = r.Contains(ev.mousePosition);
            string fit = d ? CarryFit(d) : "";
            UiKit.LabelShadow(r, (d ? Tx(d.nameAr, d.nameEn) : "—") + (fit.Length > 0 ? "  ·  " + fit : ""), railItem, hov ? Color.white : UiKit.TextMain, 1f);
            GUI.color = Color.white;
            if (GUI.Button(r, GUIContent.none, GUIStyle.none) && armCat != c) { MenuAudio.Tab(); armCat = c; CloseGunsmith(false); armFocus = lastArmFocus = c == WeaponCategory.Grenade ? 2 : c == WeaponCategory.MachineGun ? 0 : 1; }
            fy += 25 * u;
        }
        float ctaH = 46 * u;
        if (CtaBtn(new Rect(foot.x, foot.yMax - ctaH, foot.width, ctaH), StepLabel(MissionLoadout.Weapons, Tx("تأكيد العتاد والعودة", "CONFIRM LOADOUT")), UiKit.Crimson, UiKit.CrimsonHover))
        { CloseGunsmith(false); StepDone(MissionLoadout.Weapons); }
        return viewed;
    }

    // ---------------------------------------------------------------------------------------------------------
    void DrawArmoryStage(Rect stage, WeaponDef viewed, int front, bool canMod, float u)
    {
        var ev = Event.current;
        float gs = WeaponPreview.RingGunsmith;
        float stripH = stage.height * 0.25f;
        var strip = new Rect(stage.x + stage.width * 0.04f, stage.yMax - stripH, stage.width * 0.92f, stripH);
        if (ringArr.Length == 0 || front < 0)
        {
            var er = new Rect(stage.x + stage.width * 0.2f, stage.y + stage.height * 0.38f, stage.width * 0.6f, stage.height * 0.16f);
            UiKit.Fill(er, Smoke, 10 * u);
            UiKit.LabelShadow(new Rect(er.x, er.y + er.height * 0.12f, er.width, er.height * 0.42f), Tx("لم يُصرف سلاح من هذه الفئة للسرية بعد.", "No weapon of this kind has been issued to the company yet."), UiKit.StMicroCenter, UiKit.TextMain);
            UiKit.LabelShadow(new Rect(er.x, er.y + er.height * 0.54f, er.width, er.height * 0.34f), Tx("تظهر هنا تلقائياً فور إضافتها في كتالوج الأسلحة.", "They show here as soon as they are added to the weapon catalogue."), UiKit.StMicroCenter, UiKit.TextMuted);
            return;
        }
        var view = new Rect(stage.x, stage.y, stage.width, stage.height - stripH * 0.55f);
        // the smoky glass the stage stands on: the street behind still there, quiet enough for dark steel to read
        if (ev.type == EventType.Repaint)
        {
            UiKit.Fill(stage, new Color(0.035f, 0.04f, 0.05f, 0.50f), 12 * u);
        }
        var tex = WeaponPreview.Ring(ringArr, front, view.width / view.height, armModify);
        int lead = ringArr[front];
        WeaponPreview.Explode(armModify && WeaponPreview.Shown == lead);     // (a new gun in front comes whole: break it again)

        // behind the gun in front: a smoky pool and a warm light at its heart, so dark steel stands off the street
        var fr = WeaponPreview.ViewRect(lead);
        if (fr.width > 0 && ev.type == EventType.Repaint)
        {
            var c = ToScr(view, fr.center); float gw = fr.width * stage.width * 1.45f, gh = Mathf.Max(fr.height * stage.height * 2.3f, gw * 0.45f);
            UiKit.Fill(new Rect(c.x - gw * 0.5f, c.y - gh * 0.5f, gw, gh), new Color(0.02f, 0.025f, 0.03f, 0.50f), 0f, SoftDisc());
            UiKit.Fill(new Rect(c.x - gw * 0.42f, c.y - gh * 0.40f, gw * 0.84f, gh * 0.80f), new Color(0.92f, 0.82f, 0.64f, 0.20f), 0f, SoftDisc());
            UiKit.Fill(new Rect(c.x - gw * 0.24f, c.y - gh * 0.22f, gw * 0.48f, gh * 0.44f), new Color(1f, 0.93f, 0.80f, 0.10f), 0f, SoftDisc());
        }
        // the dial on the ground under it: a fine gold ring and its degrees, turning with the ring
        float ga = 1f - gs;
        if (ga > 0.02f && ev.type == EventType.Repaint)
        {
            float turnDeg = -WeaponPreview.RingPos * 360f / Mathf.Max(1, ringArr.Length);
            WeaponPreview.RingGround(groundA, 0.62f, turnDeg); WeaponPreview.RingGround(groundB, 0.67f, turnDeg);
            var gold = GoldA(0.40f * ga);
            var cc = Vector2.zero;
            for (int i = 0; i < groundA.Length; i++)
            {
                var a = ToScr(view, groundA[i]); var b = ToScr(view, groundA[(i + 1) % groundA.Length]); cc += a;
                UiLine(a, b, gold, Mathf.Max(1f, 1.2f * u));
                if (i % 2 == 0)
                {
                    bool major = i % 18 == 0; var t0 = ToScr(view, groundB[i]);
                    UiLine(a, Vector2.LerpUnclamped(a, t0, major ? 1.7f : 0.8f), GoldA(gold.a * (major ? 1f : 0.55f)), Mathf.Max(1f, u));
                }
            }
            cc /= groundA.Length;
            float rw = Mathf.Abs(ToScr(view, groundA[0]).x - ToScr(view, groundA[36]).x), rh = Mathf.Abs(ToScr(view, groundA[18]).y - ToScr(view, groundA[54]).y);
            UiKit.Fill(new Rect(cc.x - rw * 0.42f, cc.y - rh * 0.42f, rw * 0.84f, rh * 0.84f), new Color(0, 0, 0, 0.30f * ga), 0f, SoftDisc());
            UiKit.Fill(new Rect(cc.x - rw * 0.5f, cc.y - rh * 0.5f, rw, rh), GoldA(0.06f * ga), 0f, SoftDisc());
        }
        // the ring itself, over the street: no box
        if (tex) UiKit.Fill(view, Color.white, 0f, tex);
        // dust in the light
        if (ev.type == EventType.Repaint)
            for (int i = 0; i < 16; i++)
            {
                float t = Time.unscaledTime * (0.012f + 0.004f * (i % 5)) + i * 0.137f, x = Mathf.Repeat(i * 0.618f + t * 0.35f, 1f), y = Mathf.Repeat(0.9f - t + i * 0.29f, 1f);
                float s = (1.4f + (i % 3)) * u, a = 0.18f * Mathf.Sin(y * Mathf.PI);
                UiKit.Fill(new Rect(stage.x + x * stage.width, stage.y + y * stage.height * 0.72f, s, s), new Color(0.95f, 0.85f, 0.62f, a), s * 0.5f);
            }

        // ---- the mouse on the stage: the wheel round (the lens in the modification), a click on a gun at the back brings
        //      it round, a drag turns the one in front, a double click on it opens the modification ----
        var ringArea = new Rect(stage.x, stage.y, stage.width, stage.height - (armModify ? 70f * u : stripH));
        Vector2 Vp(Vector2 m) => new Vector2((m.x - view.x) / view.width, 1f - (m.y - view.y) / view.height);
        if (!armAdsPreview)
        {
            if (ev.type == EventType.ScrollWheel && ringArea.Contains(ev.mousePosition))
            {
                if (armModify) WeaponPreview.ZoomBy(ev.delta.y * 0.04f);
                else if (Mathf.Abs(ev.delta.y) > 0.01f && Time.unscaledTime - lastWheelStep > 0.12f)      // (a trackpad sends a burst: one place a notch)
                { armStepQueued += ev.delta.y > 0 ? 1 : -1; lastWheelStep = Time.unscaledTime; }
                ev.Use();
            }
            else if (ev.type == EventType.MouseDown && ev.button == 0 && ringArea.Contains(ev.mousePosition) && !OverHot(ev.mousePosition))
            {
                int slot = armModify ? -1 : WeaponPreview.RingPick(Vp(ev.mousePosition));
                armDownAt = ev.mousePosition; armDownSlot = slot;
                bool onFront = slot == front;
                if (onFront && ev.clickCount == 2 && canMod) { OpenGunsmith(viewed); armDownSlot = -1; ev.Use(); }
                else if (onFront || armModify) { armDragging = true; ev.Use(); }
                else if (slot >= 0) ev.Use();
            }
            else if (ev.type == EventType.MouseDrag && armDragging) { WeaponPreview.Turn(ev.delta.x * 0.55f, ev.delta.y * 0.35f); ev.Use(); }
            else if (ev.type == EventType.MouseUp && ev.button == 0 && (armDragging || armDownSlot >= 0))
            {
                bool click = (ev.mousePosition - armDownAt).magnitude < 6f * u;
                if (click && !armModify && armDownSlot >= 0 && armDownSlot != front && armDownSlot < ringDefs.Count)
                { MenuAudio.Weapon(); WeaponPreview.ResetOrbit(); armViewed[armCat] = ringDefs[armDownSlot]; }
                armDragging = false; armDownSlot = -1; ev.Use();
            }
        }

        if (!armModify) DrawRingControls(stage, strip, viewed, front, canMod, u);
        else DrawGunsmith(stage, view, viewed, u);
        if (armAdsPreview && viewed)
        {
            bool isSniper = viewed.binding == WeaponBinding.Svd;
            int opKind = viewed.binding == WeaponBinding.MachineGun ? Mathf.Clamp(HeroRoster.PkmOptic, 0, 3) : viewed.binding == WeaponBinding.Rifle ? GunFactory.RifleOpt : isSniper ? 3 : 0;
            var ar = new Rect(stage.center.x - stage.height * 0.40f, stage.y + stage.height * 0.06f, stage.height * 0.80f, stage.height * 0.56f);
            WeaponPreview.DrawAdsReticleOverlay(ar, opKind, isSniper);
            if (SimpleBtn(new Rect(ar.center.x - 95 * u, ar.yMax + 10 * u, 190 * u, 34 * u), Tx("إغلاق المنظار  ✕", "CLOSE SIGHT  ✕"), true, UiKit.Gold)) { MenuAudio.Optic(); armAdsPreview = false; }
        }
    }

    // a round glass button with a mark (the ring's ends)
    // the buttons laid over the stage (the ring's arrows and reset, the modification's nodes, choices and close): the stage's
    // own mouse (a press there starts a turn of the gun and is used up) leaves a press on one of them alone - found by a
    // real mouse on 13 Dec 2026: no choice of the modification could be clicked. Filled by the last GUI pass, read by this one.
    static readonly System.Collections.Generic.List<Rect> armHot = new System.Collections.Generic.List<Rect>();
    static Rect Hot(Rect r) { armHot.Add(r); return r; }
    static bool OverHot(Vector2 m) { foreach (var r in armHot) if (r.Contains(m)) return true; return false; }
    bool RoundBtn(Vector2 c, float r, string mark, float u)
    {
        var rr = new Rect(c.x - r, c.y - r, r * 2, r * 2); bool hov = rr.Contains(Event.current.mousePosition);
        UiKit.Fill(rr, new Color(10 / 255f, 12 / 255f, 16 / 255f, hov ? 0.72f : 0.45f), r);
        UiKit.Stroke(rr, GoldA(hov ? 0.9f : 0.45f), Mathf.Max(1f, 1.4f * u), r);
        UiKit.LabelShadow(new Rect(rr.x, rr.y - 2 * u, rr.width, rr.height), mark, roundMark, hov ? UiKit.Gold : Color.white, 1f);
        GUI.color = Color.white;
        return GUI.Button(Hot(rr), GUIContent.none, GUIStyle.none);
    }

    void DrawRingControls(Rect stage, Rect strip, WeaponDef viewed, int front, bool canMod, float u)
    {
        armHot.Clear();
        if (ringArr.Length > 1)
        {
            float ay = stage.y + (stage.height - strip.height) * 0.50f, ar = 24 * u;
            if (RoundBtn(new Vector2(stage.x + 34 * u, ay), ar, "‹", u)) armStepQueued -= 1;
            if (RoundBtn(new Vector2(stage.xMax - 34 * u, ay), ar, "›", u)) armStepQueued += 1;
            // where it is in its kind: a row of short marks over the strip
            float dw = 14 * u, dg = 8 * u, tw = ringArr.Length * dw + (ringArr.Length - 1) * dg, dx = stage.center.x - tw * 0.5f, dy = strip.y - 16 * u;
            for (int j = 0; j < ringArr.Length; j++)
                UiKit.Fill(new Rect(dx + j * (dw + dg), dy, dw, 4 * u), j == front ? UiKit.Gold : new Color(1, 1, 1, 0.25f), 2 * u);
        }
        if (WeaponPreview.UserOrbiting)
        {
            var rb = new Rect(stage.center.x - 80 * u, stage.y + 8 * u, 160 * u, 32 * u);
            if (SimpleBtn(Hot(rb), Tx("إعادة الدوران ↺", "RESET TURN ↺"), false, UiKit.Gold)) WeaponPreview.ResetOrbit();
        }

        // ---- the strip: what the one in front is, its figures, three buttons ----
        UiKit.Fill(strip, Smoke, 10 * u);
        UiKit.Fill(new Rect(strip.x + strip.width * 0.03f, strip.y, strip.width * 0.94f, Mathf.Max(1f, u)), GoldA(0.40f), 0f);
        if (!viewed) return;
        int sel = ringArr[front];
        var info = Arm(sel); if (WeaponCatalog.Get().ByEntry(sel).def != viewed) info = Arm(viewed, viewed.variants.Length > 0 ? viewed.variants[0] : null);
        float sp = 22 * u, ix = strip.x + sp, iw = strip.width - sp * 2, y = strip.y + 12 * u, sh = strip.height;
        float colW = iw * 0.42f, tX = Loc.IsArabic ? ix + iw - colW : ix;
        UiKit.LabelShadow(new Rect(tX, y, colW, sh * 0.22f), info.name, UiKit.StCardTitle, Color.white);
        UiKit.LabelShadow(new Rect(tX, y + sh * 0.23f, colW, sh * 0.15f), info.sub, UiKit.StMicroLead, UiKit.Gold);
        UiKit.LabelShadow(new Rect(tX, y + sh * 0.39f, colW, sh * 0.46f), info.line1 + (string.IsNullOrEmpty(info.line2) ? "" : "  " + info.line2), wrapMicro, UiKit.TextMain);
        // the figures, beside it
        bool nade = armCat == WeaponCategory.Grenade;
        string[] names = nade ? new[] { Tx("القوة القاتلة", "LETHALITY"), Tx("مدى الرمي", "THROW"), Tx("—", "—"), Tx("العدد", "CARRIED"), Tx("الصاعق (ث)", "FUZE (S)") }
            : new[] { Tx("الضرر", "DAMAGE"), Tx("المدى", "RANGE"), Tx("معدل النيران", "FIRE RATE"), Tx("المخزن / الاحتياط", "LOADED / RESERVE"), Tx("زمن التلقيم (ث)", "RELOAD (S)") };
        float fX = Loc.IsArabic ? ix : ix + colW + iw * 0.04f, fW = iw - colW - iw * 0.04f, cg = 14 * u, cw = (fW - cg * 4) / 5f, fy = y + 4 * u;
        for (int i = 0; i < 5; i++)
        {
            float sx = Loc.IsArabic ? fX + fW - cw - i * (cw + cg) : fX + i * (cw + cg);
            UiKit.LabelShadow(new Rect(sx, fy, cw, 22 * u), names[i], UiKit.StMicroLead, new Color(UiKit.TextMain.r, UiKit.TextMain.g, UiKit.TextMain.b, 0.82f));
            if (i < 3) { if (!nade || i < 2) UiKit.Meter(new Rect(sx, fy + 32 * u, cw, Mathf.Max(6f, 8f * u)), info.stats[i], UiKit.Gold); }
            else UiKit.LabelShadow(new Rect(sx, fy + 22 * u, cw, 30 * u), i == 3 ? info.mag : info.reload, numStyle, Color.white);
        }
        // three buttons along the strip's foot
        float bh = 38 * u, by = strip.yMax - bh - 14 * u, bg = 12 * u, bw = Mathf.Min(240 * u, (fW - bg * 2) / 3f);
        bool carried = Carried(viewed), adsOk = viewed.binding == WeaponBinding.MachineGun || viewed.binding == WeaponBinding.Rifle || viewed.binding == WeaponBinding.Svd;
        for (int b = 0; b < 3; b++)
        {
            float bx = Loc.IsArabic ? fX + fW - bw - b * (bw + bg) : fX + b * (bw + bg);
            var r = new Rect(bx, by, bw, bh);
            if (b == 0)
            {
                if (carried) { UiKit.Fill(r, new Color(UiKit.Emerald.r, UiKit.Emerald.g, UiKit.Emerald.b, 0.18f), 8 * u); UiKit.Stroke(r, UiKit.Emerald, Mathf.Max(1f, 1.4f * u), 8 * u); UiKit.LabelShadow(r, Tx("معك  ✓", "CARRIED  ✓"), chipStyle, UiKit.Emerald); }
                else if (!viewed.Issued) { UiKit.Fill(r, new Color(1, 1, 1, 0.05f), 8 * u); UiKit.LabelShadow(r, Tx("غير متاح بعد", "NOT ISSUED"), chipStyle, UiKit.TextMuted); }
                else if (SimpleBtn(r, Tx("تجهيز السلاح", "EQUIP"), false, UiKit.Gold)) { MenuAudio.Gear(); Take(viewed); WeaponPreview.TriggerSnapFlash(); }
            }
            else if (b == 1) { if (canMod && SimpleBtn(r, Tx("تعديل السلاح", "MODIFY"), false, UiKit.Gold)) OpenGunsmith(viewed); }
            else if (adsOk && SimpleBtn(r, Tx("معاينة المنظار  ⊕", "SIGHT PICTURE  ⊕"), armAdsPreview, UiKit.Gold)) { MenuAudio.Optic(); armAdsPreview = !armAdsPreview; }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // the radial gunsmith: the dial of points under the broken-down gun, the front one joined to its part
    enum GsNode { Optic, Stock, Muzzle, Side, Camo, Coat, Sight }
    static readonly List<GsNode> gsNodes = new();
    static readonly List<int> gsOrder = new();
    static ModPoint PointOf(GsNode g) => g switch { GsNode.Optic => ModPoint.Optic, GsNode.Stock => ModPoint.Stock, GsNode.Muzzle => ModPoint.Muzzle, GsNode.Side => ModPoint.Side, GsNode.Coat => ModPoint.Coat, _ => ModPoint.Camo };

    void DrawGunsmith(Rect stage, Rect view, WeaponDef viewed, float u)
    {
        armHot.Clear();
        if (!viewed) return;
        var ev = Event.current; float a = Mathf.Max(0.05f, WeaponPreview.RingGunsmith), e = WeaponPreview.ExplodeT;
        bool mgW = viewed.binding == WeaponBinding.MachineGun, rifleW = viewed.binding == WeaponBinding.Rifle, svdW = viewed.binding == WeaponBinding.Svd;
        gsNodes.Clear();
        if (viewed.optics && !svdW) gsNodes.Add(GsNode.Optic);
        if (viewed.stocks) gsNodes.Add(GsNode.Stock);
        if (viewed.muzzle) gsNodes.Add(GsNode.Muzzle);
        if (viewed.side) gsNodes.Add(GsNode.Side);
        if (viewed.camo) gsNodes.Add(GsNode.Camo);
        if (viewed.camo && viewed.fullCoat) gsNodes.Add(GsNode.Coat);
        if (mgW || rifleW || svdW) gsNodes.Add(GsNode.Sight);
        if (gsNodes.Count == 0) return;
        int cur = gsNodes.FindIndex(g => g != GsNode.Sight && PointOf(g) == (ModPoint)armPoint);
        if (cur < 0) { cur = 0; armPoint = (int)PointOf(gsNodes[0]); }
        int n = gsNodes.Count;
        if (ev.type == EventType.Repaint)
        {
            float d = Mathf.Repeat(cur - gsDialPos + n * 0.5f, n) - n * 0.5f;
            gsDialPos += d * (1f - Mathf.Exp(-Mathf.Min(0.05f, Time.unscaledDeltaTime) * 10f));
        }
        var node = gsNodes[cur];
        WeaponPreview.SetFocus(node == GsNode.Optic ? WeaponPreview.FocusZone.Optic : node == GsNode.Muzzle ? WeaponPreview.FocusZone.Muzzle : node == GsNode.Side ? WeaponPreview.FocusZone.Fore : WeaponPreview.FocusZone.Camo);

        // the title and the way out
        var title = new Rect(Loc.IsArabic ? stage.xMax - stage.width * 0.55f - 20 * u : stage.x + 20 * u, stage.y + 10 * u, stage.width * 0.55f, 32 * u);
        UiKit.LabelShadow(title, Tx("تعديل السلاح", "MODIFY"), UiKit.StSubLead, GoldA(a));
        UiKit.LabelShadow(new Rect(title.x, title.yMax, title.width, 26 * u), Tx(viewed.nameAr, viewed.nameEn), railItem, new Color(1, 1, 1, a));
        var close = new Rect(Loc.IsArabic ? stage.x + 20 * u : stage.xMax - 20 * u - 210 * u, stage.y + 8 * u, 210 * u, 38 * u);
        if (SimpleBtn(Hot(close), Tx("إغلاق التعديل  ✓", "DONE  ✓"), true, UiKit.Gold)) { CloseGunsmith(); return; }

        // the dial: a dashed ellipse on the ground under the gun, the chosen point at its front
        float cx = stage.center.x, cy = stage.y + stage.height * 0.615f, rx = stage.width * 0.33f, ry = stage.height * 0.072f;
        if (ev.type == EventType.Repaint)
        {
            var gold = GoldA(0.50f * a);
            for (int i = 0; i < 96; i++)
            {
                if (i % 4 == 3) continue;
                float t0 = i * Mathf.PI * 2f / 96f, t1 = (i + 1) * Mathf.PI * 2f / 96f;
                UiLine(new Vector2(cx + rx * Mathf.Cos(t0), cy + ry * Mathf.Sin(t0)), new Vector2(cx + rx * Mathf.Cos(t1), cy + ry * Mathf.Sin(t1)), gold, Mathf.Max(1f, 1.2f * u));
            }
        }
        string[] nAr = { "المنظار", "الأخمص", "الفوهة", "على السبطانة", "التمويه", "الطلاء", "معاينة التصويب ⊕" }, nEn = { "OPTIC", "STOCK", "MUZZLE", "BARREL CLAMP", "CAMO", "COAT", "SIGHT PICTURE ⊕" };
        float dirSign = Loc.IsArabic ? -1f : 1f;
        float Ang(int j) => Mathf.PI * 0.5f + (j - gsDialPos) * Mathf.PI * 2f / n * dirSign;
        gsOrder.Clear(); for (int j = 0; j < n; j++) gsOrder.Add(j);
        gsOrder.Sort((p, q) => Mathf.Sin(Ang(p)).CompareTo(Mathf.Sin(Ang(q))));      // the back ones drawn first
        Vector2 frontAt = new Vector2(cx, cy + ry);
        foreach (int j in gsOrder)
        {
            float th = Ang(j), depth = (Mathf.Sin(th) + 1f) * 0.5f;
            var p = new Vector2(cx + rx * Mathf.Cos(th), cy + ry * Mathf.Sin(th));
            bool on = j == cur; float s = Mathf.Lerp(0.76f, 1f, depth);
            string label = Tx(nAr[(int)gsNodes[j]], nEn[(int)gsNodes[j]]);
            float nw = Mathf.Max(124 * u, gsNode.CalcSize(new GUIContent(label)).x + 30 * u) * s, nh = 34 * u * s;
            var r = new Rect(p.x - nw * 0.5f, p.y - nh * 0.5f, nw, nh); bool hov = r.Contains(ev.mousePosition);
            float al = Mathf.Lerp(0.55f, 1f, depth) * a;
            UiKit.Fill(r, on ? new Color(0.20f, 0.16f, 0.07f, 0.90f * a) : new Color(10 / 255f, 12 / 255f, 16 / 255f, 0.66f * al), nh * 0.5f);
            UiKit.Stroke(r, GoldA((on || hov ? 1f : 0.45f) * al), Mathf.Max(1f, (on ? 1.8f : 1.1f) * u), nh * 0.5f);
            UiKit.LabelShadow(r, label, gsNode, on ? UiKit.Gold : new Color(1, 1, 1, al), 1f);
            GUI.color = Color.white;
            if (on) frontAt = new Vector2(p.x, r.y);
            if (GUI.Button(Hot(r), GUIContent.none, GUIStyle.none))
            {
                if (gsNodes[j] == GsNode.Sight) { MenuAudio.Optic(); armAdsPreview = !armAdsPreview; }
                else if (j != cur) { MenuAudio.Tab(); armPoint = (int)PointOf(gsNodes[j]); }
            }
        }
        // the fine line from the chosen point up to its part
        if (e > 0.6f && ev.type == EventType.Repaint)
        {
            WeaponPreview.PartAnchors(gsAnc);
            var part = node == GsNode.Optic || node == GsNode.Sight ? WeaponPreview.Part.Optic : node == GsNode.Stock ? WeaponPreview.Part.Stock : node == GsNode.Muzzle ? WeaponPreview.Part.Muzzle
                     : node == GsNode.Side ? WeaponPreview.Part.GasTube : node == GsNode.Coat ? WeaponPreview.Part.Barrel : WeaponPreview.Part.Receiver;
            var at = gsAnc[(int)part, 0];
            if (float.IsNaN(at.x)) at = gsAnc[(int)WeaponPreview.Part.Receiver, 0];
            if (!float.IsNaN(at.x))
            {
                var tp = ToScr(view, at); float la = Mathf.InverseLerp(0.6f, 1f, e) * a;
                var lc = GoldA(0.9f * la);
                var knee = new Vector2(frontAt.x, Mathf.Lerp(frontAt.y, tp.y, 0.40f));
                UiLine(frontAt, knee, lc, Mathf.Max(1f, 1.4f * u)); UiLine(knee, tp, lc, Mathf.Max(1f, 1.4f * u));
                float pr = 7 * u * (1f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f));
                UiKit.Stroke(new Rect(tp.x - pr, tp.y - pr, pr * 2, pr * 2), lc, Mathf.Max(1f, 1.4f * u), pr);
                UiKit.Fill(new Rect(tp.x - 3 * u, tp.y - 3 * u, 6 * u, 6 * u), lc, 3 * u);
            }
        }
        if (node == GsNode.Sight) return;

        // ---- the outer arc: the chosen point's choices, under the dial ----
        ModChoices((ModPoint)armPoint, viewed, out var labels, out int active, out System.Action<int> set);
        int m = labels.Length, hovered = -1;
        float arcCy = cy, arcRy = ry + stage.height * 0.125f, arcRx = rx * 1.55f, span = Mathf.Min(0.52f, 0.13f * (m - 1));
        for (int i = 0; i < m; i++)
        {
            int ii = Loc.IsArabic ? m - 1 - i : i;
            float th = Mathf.PI * 0.5f + (m > 1 ? Mathf.Lerp(span, -span, i / (float)(m - 1)) : 0f);
            var p = new Vector2(cx + arcRx * Mathf.Cos(th), arcCy + arcRy * Mathf.Sin(th));
            float cw = Mathf.Max(112 * u, chipStyle.CalcSize(new GUIContent(labels[ii])).x + 24 * u), chh = 34 * u;
            var r = new Rect(p.x - cw * 0.5f, p.y - chh * 0.5f, cw, chh); bool on = active == ii, hov = r.Contains(ev.mousePosition);
            if (hov) hovered = ii;
            UiKit.DrawGlassPanel(r, on ? UiKit.ActiveFill : new Color(10 / 255f, 12 / 255f, 16 / 255f, hov ? 0.84f : 0.68f), on || hov ? UiKit.Gold : GoldA(0.35f), null, brackets: on, borderThick: on ? 2f : 1f);
            UiKit.LabelShadow(r, labels[ii], chipStyle, on ? UiKit.Gold : hov ? Color.white : UiKit.TextMain);
            GUI.color = Color.white;
            if (GUI.Button(Hot(r), GUIContent.none, GUIStyle.none) && !on)
            {
                var pp = (ModPoint)armPoint;
                if (pp == ModPoint.Optic || pp == ModPoint.Side || pp == ModPoint.Muzzle || pp == ModPoint.Stock) MenuAudio.Attach(); else MenuAudio.Weapon();
                WeaponPreview.TriggerSnapFlash(); set(ii);
            }
        }
        // ---- what it is now, and what the choice under the mouse would do to the figures ----
        float bh = 64 * u, by = stage.yMax - bh, bw = stage.width * 0.90f, bx = stage.x + (stage.width - bw) * 0.5f;
        UiKit.Fill(new Rect(bx, by, bw, bh - 4 * u), Smoke, 8 * u);
        var hintR = new Rect(Loc.IsArabic ? bx + bw * 0.50f : bx + 14 * u, by + 4 * u, bw * 0.48f - 14 * u, bh - 12 * u);
        UiKit.LabelShadow(hintR, ModHint((ModPoint)armPoint, viewed), wrapMicro, UiKit.TextMain);
        var baseSt = Arm(viewed, viewed.variants.Length > 0 ? viewed.variants[0] : null).stats;
        int sel = WeaponPreview.Shown; if (sel >= 0 && WeaponCatalog.Get().ByEntry(sel).def == viewed) baseSt = Arm(sel).stats;
        var prevSt = PreviewStats((ModPoint)armPoint, baseSt, active, hovered);
        string[] dNames = { Tx("الضرر", "DAMAGE"), Tx("المدى والدقة", "RANGE"), Tx("التحكم", "HANDLING") };
        float sx0 = Loc.IsArabic ? bx + 14 * u : bx + bw * 0.52f, sw = bw * 0.46f, dg = 14 * u, dw = (sw - dg * 2) / 3f;
        for (int s = 0; s < 3; s++)
        {
            float sx = Loc.IsArabic ? sx0 + sw - dw - s * (dw + dg) : sx0 + s * (dw + dg);
            float diff = prevSt[s] - baseSt[s];
            string dtx = Mathf.Abs(diff) > 0.005f ? (diff > 0 ? $" +{Mathf.RoundToInt(diff * 100)}%" : $" {Mathf.RoundToInt(diff * 100)}%") : "";
            Color dc = diff > 0.005f ? UiKit.Emerald : diff < -0.005f ? new Color(0.95f, 0.34f, 0.28f) : new Color(UiKit.TextMain.r, UiKit.TextMain.g, UiKit.TextMain.b, 0.82f);
            UiKit.LabelShadow(new Rect(sx, by + 6 * u, dw, 22 * u), dNames[s] + dtx, UiKit.StMicroLead, dc);
            UiKit.MeterDelta(new Rect(sx, by + 34 * u, dw, Mathf.Max(6f, 8f * u)), baseSt[s], prevSt[s], UiKit.Gold);
        }
    }

    // the choices of a modification point: their names, the one taken, and how to take one (the same state the picture,
    // the list of what he carries and the summary line read)
    void ModChoices(ModPoint pnt, WeaponDef viewed, out string[] labels, out int active, out System.Action<int> set)
    {
        bool mgW = viewed.binding == WeaponBinding.MachineGun, rifleW = viewed.binding == WeaponBinding.Rifle, svdW = viewed.binding == WeaponBinding.Svd;
        if (pnt == ModPoint.Optic && mgW)
        { labels = new[] { Tx("بدون ناظور", "IRON"), Tx("هولوغرافي", "HOLO"), Tx("نقطة حمراء", "RED DOT"), Tx("ناظور 4×", "4x") }; active = HeroRoster.PkmOptic; set = k => HeroRoster.PkmOptic = k; }
        else if (pnt == ModPoint.Optic)
        { labels = new[] { viewed.bindingKey == GunFactory.RifleAk12 ? Tx("فتحة وشعيرة", "APERTURE") : Tx("بدون ناظور", "IRON"), Tx("هولوغرافي", "HOLO"), Tx("نقطة حمراء", "RED DOT"), Tx("مكبّر 4x", "4x SCOPE") }; active = GunFactory.RifleOpt; set = k => HeroRoster.RifleOptic = k; }
        else if (pnt == ModPoint.Camo)
        {
            labels = CamoLabels(mgW ? (viewed.bindingKey == 0 ? Tx("أصلي", "ORIGINAL") : Tx("مصنعي", "FACTORY")) : svdW ? Tx("خشب", "WOOD") : Tx("بوليمر أسود", "BLACK"));
            active = mgW ? GunFactory.MgSkin : svdW ? GunFactory.SvdSkin : GunFactory.RifleSkin;
            set = k => { if (mgW) HeroRoster.MgCamo = k; else if (svdW) HeroRoster.SvdCamo = k; else HeroRoster.RifleCamo = k; };
        }
        else if (pnt == ModPoint.Coat)
        {
            labels = new[] { Tx("على الأخمص والواقي", "FURNITURE"), Tx("طلاء كامل", "FULL COAT") };
            active = (mgW ? HeroRoster.MgCamoFull : svdW ? HeroRoster.SvdCamoFull : HeroRoster.RifleCamoFull) ? 1 : 0;
            set = k =>
            {
                bool f = k == 1;
                if (mgW) { HeroRoster.MgCamoFull = f; if (f && HeroRoster.MgCamo == 0) HeroRoster.MgCamo = 1; }
                else if (svdW) { HeroRoster.SvdCamoFull = f; if (f && HeroRoster.SvdCamo == 0) HeroRoster.SvdCamo = 1; }
                else { HeroRoster.RifleCamoFull = f; if (f && HeroRoster.RifleCamo == 0) HeroRoster.RifleCamo = 1; }
            };
        }
        else if (pnt == ModPoint.Side) { labels = new[] { Tx("لا شيء", "NOTHING"), Tx("ليزر مرئي", "LASER"), Tx("كشاف السلاح", "LIGHT") }; active = GunFactory.RifleSideOn; set = k => HeroRoster.RifleSide = k; }
        else if (pnt == ModPoint.Stock)
        { labels = new[] { Tx("مصنعي", "FACTORY"), Tx("حديث EVO", "EVO"), Tx("تكتيكي", "TACTICAL"), Tx("سلكي مطوي", "WIRE FOLDER"), Tx("مثلث مطوي", "TRIANGLE") }; active = Mathf.Clamp(HeroRoster.RifleStock, 0, GunFactory.AkStockCount - 1); set = k => HeroRoster.RifleStock = k; }
        else if (mgW)
        {
            // (V2 brief: the heat-proof can only on the M249, the HK MG5 and the PKP; the PKM and the M240B keep their flash hiders)
            if (GunFactory.MgCanFits(viewed.bindingKey)) { labels = new[] { Tx("مخمد اللهب", "FLASH HIDER"), Tx("كاتم حراري ثقيل", "HEAT-PROOF CAN") }; active = HeroRoster.MgSuppressed ? 1 : 0; set = k => HeroRoster.MgSuppressed = k == 1; }
            else { labels = new[] { Tx("مخمد اللهب فقط", "FLASH HIDER ONLY") }; active = 0; set = k => { }; }
        }
        else if (rifleW)
        { int rk = viewed.bindingKey; labels = new[] { rk == GunFactory.RifleAk47 ? Tx("معوّض الفوهة", "COMPENSATOR") : Tx("كابح الارتداد", "MUZZLE BRAKE"), Tx("كاتم صوت", "SUPPRESSOR") }; active = HeroRoster.RifleSuppressed ? 1 : 0; set = k => HeroRoster.RifleSuppressed = k == 1; }
        else { labels = new[] { Tx("مخمد اللهب", "FLASH HIDER"), Tx("كاتم صوت", "SUPPRESSOR") }; active = HeroRoster.SvdSuppressed ? 1 : 0; set = k => HeroRoster.SvdSuppressed = k == 1; }
    }

    string ModHint(ModPoint pnt, WeaponDef viewed)
    {
        bool mgW = viewed.binding == WeaponBinding.MachineGun, svdW = viewed.binding == WeaponBinding.Svd, rifleW = viewed.binding == WeaponBinding.Rifle;
        int opNow = mgW ? Mathf.Clamp(HeroRoster.PkmOptic, 0, 3) : GunFactory.RifleOpt;
        int skNow = mgW ? GunFactory.MgSkin : svdW ? GunFactory.SvdSkin : GunFactory.RifleSkin;
        bool fullNow = mgW ? GunFactory.MgCamoFull : svdW ? GunFactory.SvdCamoFull : GunFactory.RifleCamoFull;
        return pnt switch
        {
            ModPoint.Optic => opNow == 1 ? Tx("هولوغرافي: حلقة ونقطة سريعتان في القتال القريب، على سكة بيكاتيني؛ التصويب على نقطة عينه.", "Holographic: a quick ring and dot for close fighting, on a Picatinny rail; aimed on its own eye point.")
                            : opNow == 2 ? Tx("نقطة حمراء: نقطة صغيرة دقيقة حتى 300 م، في أنبوبها على سكة بيكاتيني.", "Red dot: a small, precise dot out to 300 m, in its tube on a Picatinny rail.")
                            : opNow == 3 ? Tx("مكبّر 4x: للمسافات البعيدة؛ المجال ضيّق والتصويب أبطأ.", "4x scope: for long range; a narrow view, slower to aim.")
                            : Tx("بلا ناظور: التصويب بمنظاره الأصلي، والمجال كله أمامك.", "No optic: its own sights, the whole view open."),
            ModPoint.Camo => skNow == 0 ? Tx("لونه الأصلي: بلا تمويه.", "Its own finish: no camouflage.")
                            : Tx("تمويه " + CamoShortAr(skNow) + (fullNow ? " على السلاح كله" : " على الأخمص والواقي") + ": النقشة بالمتر، لا تتمدد على القطع الطويلة ولا تطمس الخامات.",
                                 CamoShortEn(skNow) + (fullNow ? " over the whole gun" : " on the furniture") + ": laid in metres, never stretched, the textures still read."),
            ModPoint.Coat => !fullNow ? Tx("التمويه على الأخمص والواقي فقط؛ الفولاذ بلونه الأصلي.", "The camouflage on the furniture only; the steel in its own finish.")
                           : mgW ? Tx("طلاء كامل: الجسم والغطاء والبصريات؛ السبطانة تبقى عارية لأن حرارتها تحرق الطلاء.", "Full coat: the receiver, the cover and the optic bodies; the barrel stays bare: its heat burns paint off.")
                           : svdW ? Tx("طلاء كامل: الجسم والكاتم؛ السبطانة والزجاج يبقيان كما هما.", "Full coat: the receiver and the can; the barrel and the glass stay as they are.")
                           : Tx("طلاء كامل: الفولاذ والمخزن والسكة وأجسام المناظير والكاتم والمشبك؛ الزجاج والعدسات تبقى كما هي.", "Full coat: the steel, the magazine, the rail, the optic bodies, the can and the clamp; the glass and the lenses stay as they are."),
            ModPoint.Side => GunFactory.RifleSideOn == 2 ? Tx("كشاف السلاح: على مشبك أمام الواقي، بعيداً عن يدك. يُشعل ويُطفأ بالزر L.", "Weapon light: on a clamp ahead of the handguard, clear of your hand. L switches it on and off.")
                           : GunFactory.RifleSideOn == 1 ? Tx("ليزر مرئي: نقطة حمراء حيث تشير السبطانة؛ الرمي من الورك أدقّ. تختفي حين تنظر من الناظور.", "Visible laser: a red dot where the bore points; hip fire lands closer. It goes when you look through the sights.")
                           : Tx("لا شيء على السبطانة: أخفّ وأنظف.", "Nothing on the barrel: lighter and cleaner."),
            ModPoint.Stock => HeroRoster.RifleStock == 1 ? Tx("أخمص EVO: بوليمر مطوي جانبياً بوسادة مطاطية؛ أثقل من المصنعي بقليل.", "EVO stock: a polymer side folder with a rubber pad; a little heavier than the factory one.")
                           : HeroRoster.RifleStock == 2 ? Tx("أخمص تكتيكي: سبيكة مثقّبة بمسند خد يرفع العين إلى خط المنظار؛ الأثقل (+100 غ).", "Tactical stock: slotted alloy with a cheek rest that lifts the eye to an optic's line; the heaviest (+100 g).")
                           : HeroRoster.RifleStock == 3 ? Tx("أخمص سلكي مطوي: قضيبان فولاذيان على محور في الجسم؛ الأخف (-250 غ).", "Wire folding stock: two steel struts on a pin through the receiver; the lightest (-250 g).")
                           : HeroRoster.RifleStock == 4 ? Tx("أخمص مثلث مطوي: فولاذ مفرّغ يطوى جانبياً؛ أخف من المصنعي (-100 غ).", "Triangle folding stock: skeleton steel folding to the side; lighter than the factory one (-100 g).")
                           : Tx("الأخمص المصنعي: كما خرجت البندقية من المصنع.", "The factory stock: as the rifle left the works."),
            _ => mgW ? (!GunFactory.MgCanFits(viewed.bindingKey) ? Tx("لا كاتم لهذا الرشاش في الخدمة: رشقاته الطويلة تُحمي السبطانة حتى تحرق أي كاتم عادي، فيبقى على مخمد لهبه.", "No suppressor is issued for this gun: its long bursts heat the barrel enough to burn out an ordinary can, so it keeps its flash hider.")
                        : HeroRoster.MgSuppressed ? Tx("كاتم ثقيل بحواجز من الإنكونيل يتحمل حرارة الرشقات: لا لهب، والصوت أخفض؛ أطول وأثقل بنحو كيلوغرام.", "A heavy can with Inconel baffles that takes the heat of long bursts: no flame, a lower report; longer and about a kilo heavier.")
                        : Tx("مخمد اللهب الأصلي: الوميض والصوت كاملان؛ أخفّ وأقصر.", "Its own flash hider: the full flash and report; lighter and shorter."))
                 : rifleW ? (GunFactory.RifleQuiet ? Tx(GunFactory.CanFor(HeroRoster.Rifle).ar + " فوق جهاز الفوهة: لا لهب، والعدو لا يسمع الطلقة إلا من قريب، والارتداد أخفّ قليلاً.", GunFactory.CanFor(HeroRoster.Rifle).en + " over the muzzle device: no flame, the enemy hears the shot only close by, a little less kick.")
                                                 : Tx("جهاز الفوهة الأصلي: الوميض والصوت كاملان؛ أقصر وأخفّ.", "Its own muzzle device: the full flash and report; shorter and lighter."))
                        : HeroRoster.SvdSuppressed ? Tx("كاتم صوت: يخفي اللهب ويخفض الصوت؛ فرقعة الطلقة تبقى لأنها أسرع من الصوت.", "Suppressor: hides the flash and lowers the report; the bullet's crack stays: it is supersonic.")
                        : Tx("مخمد اللهب: يخفي الوميض عن عينك، والصوت كامل.", "Flash hider: keeps the flash out of your eye; the full report.")
        };
    }

    static Vector3 PreviewStats(ModPoint pnt, Vector3 baseSt, int active, int hovered)
    {
        var p = baseSt; if (hovered < 0 || hovered == active) return p;
        if (pnt == ModPoint.Optic)
        {
            float[] rngD = { 0f, 0.06f, 0.12f, 0.22f }, ctlD = { 0f, 0.08f, 0.04f, -0.10f };
            int a = Mathf.Clamp(active, 0, 3), b = Mathf.Clamp(hovered, 0, 3);
            p.y = Mathf.Clamp01(baseSt.y + rngD[b] - rngD[a]); p.z = Mathf.Clamp01(baseSt.z + ctlD[b] - ctlD[a]);
        }
        else if (pnt == ModPoint.Muzzle) { float d = hovered == 1 ? 1f : -1f; p.x = Mathf.Clamp01(baseSt.x - 0.04f * d); p.y = Mathf.Clamp01(baseSt.y + 0.06f * d); p.z = Mathf.Clamp01(baseSt.z + 0.10f * d); }
        else if (pnt == ModPoint.Side) { float aC = active == 1 ? 0.09f : active == 2 ? 0.04f : 0f, bC = hovered == 1 ? 0.09f : hovered == 2 ? 0.04f : 0f; p.z = Mathf.Clamp01(baseSt.z + bC - aC); }
        else if (pnt == ModPoint.Stock) { float[] hd = { 0f, 0.02f, 0.05f, -0.04f, -0.01f }; int a = Mathf.Clamp(active, 0, 4), b = Mathf.Clamp(hovered, 0, 4); p.z = Mathf.Clamp01(baseSt.z + hd[b] - hd[a]); }
        return p;
    }

    // ---- the armoury's cost (-armoryperf, 13 Dec 2026): the frame on the story hub (no preview drawn) against the ring of
    //      the machine guns, the rifles' ring and the gunsmith; the GUI's own time (the rail, the strip, the dial) and the
    //      stand's frame work timed apart. With -novsync the frame waits on the GPU: the ring's render is in the frame time.
    static readonly System.Diagnostics.Stopwatch armGuiSw = new System.Diagnostics.Stopwatch();
    Coroutine armPerfRun;
    System.Collections.IEnumerator ArmoryPerf()
    {
        var log = new System.Text.StringBuilder();
        string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../../../unity_shots_urp"));
        yield return new WaitForSecondsRealtime(3f);
        Loc.Set(Loc.Lang.Arabic); BeginSetup();
        log.AppendLine($"{SystemInfo.graphicsDeviceName} {Screen.width}x{Screen.height}; vSync {QualitySettings.vSyncCount}, target {Application.targetFrameRate}");
        var cases = new (string name, System.Action show)[]
        {
            ("story hub (no preview)", () => { screen = ScreenState.StoryHub; }),
            ("ring: machine guns (5)", () => { HeroRoster.MachineGun = 1; ArmShow(WeaponCategory.MachineGun); }),
            ("ring: rifles (5)", () => { SetSecond(0); ArmShow(WeaponCategory.Rifle); }),
            ("ring: grenades (3)", () => { ArmShow(WeaponCategory.Grenade); }),
            ("gunsmith: AK-74", () => { HeroRoster.Rifle = GunFactory.RifleAk74; ArmShow(WeaponCategory.Rifle); armModify = true; armPoint = (int)ModPoint.Stock; WeaponPreview.Explode(true); }),
            ("story hub again", () => { armModify = false; WeaponPreview.Explode(false); screen = ScreenState.StoryHub; }),
        };
        foreach (var (name, show) in cases)
        {
            show(); yield return new WaitForSecondsRealtime(2.0f);
            const int N = 300; var ft = new float[N]; var gui = new float[N]; var kp = new float[N];
            for (int i = 0; i < N; i++)
            {
                armGuiSw.Reset(); yield return null;
                ft[i] = Time.unscaledDeltaTime * 1000f; gui[i] = (float)armGuiSw.Elapsed.TotalMilliseconds; kp[i] = WeaponPreview.KeeperMs;
            }
            System.Array.Sort(ft); System.Array.Sort(gui); System.Array.Sort(kp);
            log.AppendLine($"{name,-24} frame median {ft[N / 2]:F2} ms, 95th {ft[(int)(N * 0.95f)]:F2}, max {ft[N - 1]:F2}; armoury GUI median {gui[N / 2]:F3} ms (95th {gui[(int)(N * 0.95f)]:F3}); stand work median {kp[N / 2]:F3} ms (95th {kp[(int)(N * 0.95f)]:F3})");
        }
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "armory_perf.log"), log.ToString());
        Debug.Log("[armoryperf]\n" + log);
        Application.Quit();
    }
}
