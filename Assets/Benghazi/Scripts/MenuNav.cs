using UnityEngine;
using UnityEngine.InputSystem;

// Phase 6: Full Gamepad & Keyboard Tactical UI Navigation Controller for Price of Dignity / ثمن الكرامة.
// Supports Xbox/PlayStation Gamepads (D-Pad, Left Stick, A/Cross Confirm, B/Circle Back, LB/RB Tabs)
// AND Keyboard (Arrow keys, Tab, Enter/Space Confirm, Esc Back) without interfering with mouse control
// or text typing (GameStart.TypingName). Automatically switches between Mouse & Console Focus modes.
public static class MenuNav
{
    public static bool Active { get; private set; }
    public static bool UsingGamepad { get; private set; }
    public static int FocusIndex { get; private set; }
    public static bool ConfirmDown { get; private set; }
    public static bool BackDown { get; private set; }
    public static int TabDelta { get; private set; }

    static int itemCount, prevCount;
    static float repeatAt;
    static Vector2 lastMousePos;
    static int lastScreenHash;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Active = UsingGamepad = false;
        FocusIndex = itemCount = prevCount = 0;
        ConfirmDown = BackDown = false;
        TabDelta = 0;
        repeatAt = 0f;
        lastMousePos = Vector2.zero;
        lastScreenHash = 0;
    }

    /// <summary>Reset focus index cleanly when changing menu screens.</summary>
    public static void OnScreenChanged(int screenHash)
    {
        if (screenHash == lastScreenHash) return;
        lastScreenHash = screenHash;
        FocusIndex = 0;
    }

    /// <summary>Polls Keyboard & Gamepad once per Update() frame while the menu is open.</summary>
    public static void Poll(bool typingText)
    {
        ConfirmDown = false;
        BackDown = false;
        TabDelta = 0;
        if (typingText) return;

        var m = Mouse.current;
        if (m != null)
        {
            var mp = m.position.ReadValue();
            if ((mp - lastMousePos).sqrMagnitude > 36f)
            {
                lastMousePos = mp;
                Active = false;
            }
        }

        var k = Keyboard.current;
        var g = Gamepad.current;
        int move = 0;
        bool fromPad = false;

        if (g != null)
        {
            if (g.buttonSouth.wasPressedThisFrame) { ConfirmDown = true; Active = true; fromPad = true; }
            if (g.buttonEast.wasPressedThisFrame) { BackDown = true; Active = true; fromPad = true; }
            if (g.leftShoulder.wasPressedThisFrame) { TabDelta = -1; Active = true; fromPad = true; }
            if (g.rightShoulder.wasPressedThisFrame) { TabDelta = 1; Active = true; fromPad = true; }

            var stick = g.leftStick.ReadValue();
            bool up = g.dpad.up.wasPressedThisFrame || (stick.y > 0.65f && Time.unscaledTime > repeatAt);
            bool dn = g.dpad.down.wasPressedThisFrame || (stick.y < -0.65f && Time.unscaledTime > repeatAt);
            bool lt = g.dpad.left.wasPressedThisFrame || (stick.x < -0.65f && Time.unscaledTime > repeatAt);
            bool rt = g.dpad.right.wasPressedThisFrame || (stick.x > 0.65f && Time.unscaledTime > repeatAt);
            if (up || lt) { move = -1; fromPad = true; repeatAt = Time.unscaledTime + 0.22f; }
            else if (dn || rt) { move = 1; fromPad = true; repeatAt = Time.unscaledTime + 0.22f; }
        }

        if (k != null && move == 0)
        {
            if (k.upArrowKey.wasPressedThisFrame || (k.tabKey.wasPressedThisFrame && k.shiftKey.isPressed)) move = -1;
            else if (k.downArrowKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame) move = 1;
            else if (k.leftArrowKey.wasPressedThisFrame) move = Loc.IsArabic ? 1 : -1;
            else if (k.rightArrowKey.wasPressedThisFrame) move = Loc.IsArabic ? -1 : 1;

            if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) { ConfirmDown = true; Active = true; }
        }

        if (move != 0)
        {
            Active = true;
            UsingGamepad = fromPad;
            int n = Mathf.Max(1, prevCount);
            FocusIndex = (FocusIndex + move + n) % n;
            MenuAudio.Hover();
        }
        else if (fromPad) UsingGamepad = true;
    }

    /// <summary>Call at the beginning of each OnGUI pass.</summary>
    public static void BeginGuiPass()
    {
        if (Event.current.type == EventType.Layout)
        {
            if (itemCount > 0) prevCount = itemCount;
            itemCount = 0;
        }
        else if (Event.current.type == EventType.Repaint)
        {
            itemCount = 0;
        }
    }

    /// <summary>Registers an interactive control rect in the current OnGUI pass.
    /// Returns true if confirmed via Gamepad A / Keyboard Enter while focused, and draws the pulsing console focus ring.</summary>
    public static bool Control(Rect r, Color accent)
    {
        int id = itemCount++;
        bool focused = Active && prevCount > 0 && (FocusIndex % prevCount) == id;
        if (focused && Event.current.type == EventType.Repaint)
        {
            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f);
            float o = 3f * UiKit.U;
            UiKit.Stroke(new Rect(r.x - o, r.y - o, r.width + o * 2f, r.height + o * 2f),
                new Color(accent.r, accent.g, accent.b, 0.90f * pulse), Mathf.Max(2f, 2.2f * UiKit.U), UiKit.Radius(r) + o);
        }
        if (focused && ConfirmDown)
        {
            ConfirmDown = false;
            MenuAudio.Click();
            return true;
        }
        return false;
    }

    /// <summary>Draws a sleek console/keyboard button-prompt legend pill when Gamepad or Keyboard navigation is active.</summary>
    public static void DrawPromptBar(float w, float h)
    {
        if (!Active || Event.current.type != EventType.Repaint) return;
        float u = UiKit.U;
        string txt = UsingGamepad
            ? UiKit.Tx("[A] تأكيد   ·   [B] رجوع   ·   [D-Pad] تنقّل   ·   [LB / RB] التبويبات", "[A] CONFIRM   ·   [B] BACK   ·   [D-PAD] NAVIGATE   ·   [LB / RB] TABS")
            : UiKit.Tx("[Enter] تأكيد   ·   [Esc] رجوع   ·   [↑ ↓ ← →] تنقّل", "[ENTER] CONFIRM   ·   [ESC] BACK   ·   [ARROWS] NAVIGATE");
        float bw = Mathf.Min(w * 0.44f, 520f * u), bh = 28f * u;
        var br = new Rect((w - bw) * 0.5f, h - bh - 10f * u, bw, bh);
        UiKit.Fill(br, new Color(0.02f, 0.026f, 0.036f, 0.84f), bh * 0.5f);
        UiKit.Stroke(br, UiKit.GoldSoft, 1f, bh * 0.5f);
        UiKit.LabelShadow(br, txt, UiKit.StMicroCenter, UiKit.Gold, 1f);
        GUI.color = Color.white;
    }
}
