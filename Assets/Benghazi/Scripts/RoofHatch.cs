using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// The owner: up the stair, through the upper floor, and on to the roof - in the building you storm and in others.
// The buildings that can be entered (Interiors, baked) have a stair to the first floor and a landing at its head;
// above that, nothing: in a two-storey house the stairwell ends under the roof slab. A steel roof hatch with a ladder
// is how such houses reach their roofs (the water tanks, the dish), and it needs no second flight where there is no
// room for one. At every scene load each building is read where it stands - no new bake, the walk map untouched:
//   the landing     the far end of the bake's "Stair link"; the back wall straight on from it; floor and ceiling
//   the roof        the city's roof just over the slab (within 1.6 m): a building whose roof is a storey or more
//                   higher (its next flight lies collapsed - Interiors' stub) gets no hatch
//   up top          room to stand beside the hatch on the roof, clear of the parapet and the rooftop clutter
// Then: a ladder against the back wall (rails, rungs, one collider), the hatch's frame and lid under the ceiling, and
// on the roof a concrete upstand round the opening with a steel lid on hinges. E at the foot of the ladder: up the
// rungs, the lid thrown open, out on to the roof (a moment's fade while the body passes through the slab); E by the
// hatch on the roof: down again. The sounds are generated (MetalKnock).
public class RoofHatch : MonoBehaviour
{
    public static readonly List<RoofHatch> All = new();
    public static int Climbs, Descents; public static string Report = "";
    public Vector3 Foot, OnRoof, HatchAt; public float FloorY, CeilY, RoofY; public string Building;
    public bool Busy => busy;
    Vector3 dir; Transform lid; Collider lidCol; bool open, busy; float fade;
    static PlayerController pc; static string prompt = ""; static float promptFrame;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); Climbs = Descents = 0; Report = ""; pc = null; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Hook() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; }
    static void Loaded(Scene s, LoadSceneMode m) { All.Clear(); pc = null; Build(); }

    const int Mask = ~(1 << 2);
    static bool Ray(Vector3 o, Vector3 d, float len, out RaycastHit h) => Physics.Raycast(o, d, out h, len, Mask, QueryTriggerInteraction.Ignore);

    static void Build()
    {
        var root = GameObject.Find("Interiors"); if (!root) { Report = "no interiors in this scene"; return; }
        int seen = 0; var why = new List<string>();
        foreach (Transform b in root.transform)
        {
            if (!b.name.StartsWith("Building")) continue;
            var lk = b.Find("Stair link"); if (!lk) continue;
            seen++;
            var link = lk.GetComponent<Unity.AI.Navigation.NavMeshLink>(); if (!link) continue;
            Vector3 a = lk.TransformPoint(link.startPoint), e = lk.TransformPoint(link.endPoint);
            var dir = e - a; dir.y = 0; if (dir.sqrMagnitude < 0.01f) continue; dir.Normalize();
            // the back wall, straight on from the head of the stair
            if (!Ray(e + Vector3.up * 1.2f, dir, 4f, out var wall)) { why.Add($"{b.name}: no back wall"); continue; }
            var wallAt = wall.point; wallAt.y = e.y;
            // the hatch 0.9 m in from the back wall (nearer, its square on the roof meets the roof's edge and parapet)
            var col = wallAt - dir * 0.9f;
            if (!Ray(col + Vector3.up * 1.0f, Vector3.down, 2.5f, out var fl)) { why.Add($"{b.name}: no landing floor"); continue; }
            if (!Ray(new Vector3(col.x, fl.point.y + 1.0f, col.z), Vector3.up, 3.5f, out var ce)) { why.Add($"{b.name}: no ceiling"); continue; }
            float floorY = fl.point.y, ceilY = ce.point.y;
            if (ceilY - floorY < 2.2f || ceilY - floorY > 3.6f) { why.Add($"{b.name}: ceiling {ceilY - floorY:F1} m up"); continue; }
            // the roof: the top surface just over the slab
            // (the first thing met coming down from high over it: a storey or more higher, or a tank on it, and there is no hatch)
            float roofY = float.NaN;
            if (Ray(new Vector3(col.x, ceilY + 40f, col.z), Vector3.down, 40f, out var top) && top.normal.y > 0.8f && top.point.y > ceilY + 0.02f && top.point.y < ceilY + 1.6f) roofY = top.point.y;
            if (float.IsNaN(roofY)) { why.Add($"{b.name}: the roof is not just over the slab (a storey or more above, or something on it)"); continue; }
            // somewhere to stand up there: back over the stairwell, or to either side
            var side = Vector3.Cross(Vector3.up, dir); Vector3? stand = null;
            foreach (var off in new[] { -dir * 1.35f, side * 1.3f, -side * 1.3f, -dir * 1.35f + side * 0.9f, -dir * 1.35f - side * 0.9f })
            {
                var p = col + off;
                if (!Ray(new Vector3(p.x, roofY + 2f, p.z), Vector3.down, 2.6f, out var rh) || Mathf.Abs(rh.point.y - roofY) > 0.2f || rh.normal.y < 0.85f) continue;
                var bottom = rh.point + Vector3.up * 0.45f;
                if (Physics.CheckCapsule(bottom, bottom + Vector3.up * 1.3f, 0.36f, Mask, QueryTriggerInteraction.Ignore)) continue;
                stand = rh.point; break;
            }
            if (stand == null) { why.Add($"{b.name}: no room to stand on the roof"); continue; }
            // the hatch's own square up top must be free of the rooftop clutter
            if (Physics.CheckBox(new Vector3(col.x, roofY + 0.75f, col.z), new Vector3(0.5f, 0.6f, 0.45f), Quaternion.LookRotation(dir), Mask, QueryTriggerInteraction.Ignore)) { why.Add($"{b.name}: something stands on the roof over it"); continue; }
            var go = new GameObject("Roof hatch"); go.transform.SetParent(b, true);
            go.transform.SetPositionAndRotation(new Vector3(col.x, floorY, col.z), Quaternion.LookRotation(dir));
            var rh2 = go.AddComponent<RoofHatch>();
            rh2.dir = dir; rh2.Building = b.name; rh2.FloorY = floorY; rh2.CeilY = ceilY; rh2.RoofY = roofY;
            rh2.Foot = new Vector3(col.x, floorY, col.z) - dir * 0.1f; rh2.HatchAt = new Vector3(col.x, roofY, col.z); rh2.OnRoof = stand.Value;
            rh2.Make(wallAt);
            All.Add(rh2);
        }
        Report = $"{All.Count} roof hatches of {seen} buildings with a stair" + (why.Count > 0 ? " - not: " + string.Join("; ", why) : "");
        Debug.Log("[roofhatch] " + Report);
    }

    static Material steel, concrete, dark;
    static GameObject Box(Transform parent, Vector3 localCentre, Vector3 size, Material m, bool solid)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = "hatch part"; g.transform.SetParent(parent, false);
        g.transform.localPosition = localCentre; g.transform.localScale = size; g.GetComponent<Renderer>().sharedMaterial = m;
        if (!solid) Destroy(g.GetComponent<Collider>());
        return g;
    }

    void Make(Vector3 wallAt)
    {
        if (!steel) { steel = Rp.Lit("ladder steel", new Color(0.24f, 0.25f, 0.26f), 0.55f, 0.35f); concrete = Rp.Lit("hatch upstand", new Color(0.62f, 0.6f, 0.56f), 0f, 0.1f); dark = Rp.Lit("hatch lid", new Color(0.3f, 0.31f, 0.3f), 0.4f, 0.3f); }
        var t = transform; float h = CeilY - FloorY;
        float wallZ = t.InverseTransformPoint(wallAt).z;                     // local: z toward the back wall, x across, y up from the floor
        // the ladder: two rails, rungs every 28 cm, standing free under the hatch's wall-side edge (fixed to floor and slab)
        float lz = 0.34f;
        foreach (float x in new[] { -0.22f, 0.22f }) Box(t, new Vector3(x, h / 2, lz), new Vector3(0.05f, h, 0.05f), steel, false);
        for (float y = 0.28f; y < h - 0.1f; y += 0.28f) Box(t, new Vector3(0, y, lz), new Vector3(0.44f, 0.03f, 0.03f), steel, false);
        var lc = new GameObject("ladder collider"); lc.transform.SetParent(t, false); var bc = lc.AddComponent<BoxCollider>(); bc.center = new Vector3(0, h / 2, lz); bc.size = new Vector3(0.52f, h, 0.1f);
        // under the ceiling: the hatch's frame and its lid
        float hz = 0f;
        Box(t, new Vector3(0, h - 0.03f, hz), new Vector3(0.98f, 0.05f, 0.78f), steel, false);
        Box(t, new Vector3(0, h - 0.06f, hz), new Vector3(0.86f, 0.03f, 0.66f), dark, false);
        // on the roof: the upstand and the lid on its hinges (hinged on the wall side)
        float ry = RoofY - FloorY;
        Box(t, new Vector3(0, ry + 0.15f, hz - 0.4f), new Vector3(1.04f, 0.3f, 0.08f), concrete, true);
        Box(t, new Vector3(0, ry + 0.15f, hz + 0.4f), new Vector3(1.04f, 0.3f, 0.08f), concrete, true);
        Box(t, new Vector3(-0.48f, ry + 0.15f, hz), new Vector3(0.08f, 0.3f, 0.72f), concrete, true);
        Box(t, new Vector3(0.48f, ry + 0.15f, hz), new Vector3(0.08f, 0.3f, 0.72f), concrete, true);
        Box(t, new Vector3(0, ry + 0.02f, hz), new Vector3(0.9f, 0.04f, 0.72f), Rp.Lit("hatch well", new Color(0.05f, 0.05f, 0.05f), 0f, 0.05f), false);     // the dark of the shaft
        var hinge = new GameObject("lid hinge").transform; hinge.SetParent(t, false); hinge.localPosition = new Vector3(0, ry + 0.31f, hz + 0.42f);
        var l = Box(hinge, new Vector3(0, 0.02f, -0.42f), new Vector3(1.0f, 0.04f, 0.86f), dark, true); lidCol = l.GetComponent<Collider>();
        lid = hinge;
    }

    IEnumerator Swing(bool toOpen)
    {
        if (open == toOpen) yield break; open = toOpen;
        float a0 = toOpen ? 0 : -112f, a1 = toOpen ? -112f : 0;
        for (float k = 0; k < 1f; k += Time.deltaTime / 0.45f) { lid.localRotation = Quaternion.Euler(Mathf.Lerp(a0, a1, Mathf.SmoothStep(0, 1, k)), 0, 0); yield return null; }
        lid.localRotation = Quaternion.Euler(a1, 0, 0);
    }

    void Update()
    {
        if (!pc) pc = FindFirstObjectByType<PlayerController>();
        if (!pc || busy || GameStart.MenuOpen || MountedGun.On) return;
        var p = pc.transform.position; var ph = pc.GetComponent<PlayerHealth>(); if (ph && ph.Dead) return;
        bool atFoot = Flat(p, Foot) < 1.1f && Mathf.Abs(p.y - FloorY) < 0.8f;
        bool atTop = Flat(p, HatchAt) < 1.6f && Mathf.Abs(p.y - RoofY) < 0.8f;
        if (!atFoot && !atTop) return;
        prompt = atFoot ? Loc.T("[E] اصعد السلم إلى السطح", "[E] Up the ladder to the roof") : Loc.T("[E] انزل عبر الفتحة", "[E] Down through the hatch"); promptFrame = Time.frameCount;
        var k = UnityEngine.InputSystem.Keyboard.current; var g = UnityEngine.InputSystem.Gamepad.current;
        if ((k != null && k.eKey.wasPressedThisFrame) || (g != null && g.buttonWest.wasPressedThisFrame)) StartCoroutine(Climb(atFoot));
    }

    static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }

    /// <summary>For the probes: up (or down) now, wherever the player is.</summary>
    public void ClimbNow(bool up) { if (!pc) pc = FindFirstObjectByType<PlayerController>(); if (pc && !busy) StartCoroutine(Climb(up)); }

    IEnumerator Climb(bool up)
    {
        busy = true;
        var cc = pc.GetComponent<CharacterController>(); var wc = pc.GetComponent<WeaponController>(); var t = pc.transform;
        if (cc) cc.enabled = false; pc.enabled = false; if (wc) { wc.frozen = true; wc.fireHeld = wc.aimHeld = false; }
        var face = Quaternion.LookRotation(dir); var rung = new Vector3(Foot.x, FloorY, Foot.z) + dir * 0.12f;
        if (up)
        {
            // to the ladder, up the rungs to the slab
            var from = t.position;
            for (float k = 0; k < 1f; k += Time.deltaTime / 0.35f) { t.SetPositionAndRotation(Vector3.Lerp(from, rung, k), Quaternion.Slerp(t.rotation, face, k)); yield return null; }
            float rise = Mathf.Max(0.2f, CeilY - FloorY - 1.9f), clock = 0, nextTick = 0;
            while (clock < 1.1f) { clock += Time.deltaTime; t.position = rung + Vector3.up * rise * Mathf.Clamp01(clock / 1.1f); if (clock >= nextTick) { nextTick += 0.3f; MetalKnock.Play(MetalKnock.Rung, t.position, 0.55f, 0.6f); } yield return null; }
            yield return Fade(1f, 0.22f);
            MetalKnock.Play(MetalKnock.Hatch, HatchAt + Vector3.up * 0.3f, 0.9f, 0.6f);
            StartCoroutine(Swing(true));
            var away = OnRoof - HatchAt; away.y = 0;
            t.SetPositionAndRotation(OnRoof + Vector3.up * 0.05f, away.sqrMagnitude > 0.01f ? Quaternion.LookRotation(away) : t.rotation);
            yield return new WaitForSeconds(0.25f);
            yield return Fade(0f, 0.35f);
            Climbs++;
        }
        else
        {
            yield return Fade(1f, 0.22f);
            t.SetPositionAndRotation(rung + Vector3.up * Mathf.Max(0.2f, CeilY - FloorY - 1.9f), face);
            MetalKnock.Play(MetalKnock.Hatch, HatchAt + Vector3.up * 0.3f, 0.8f, 0.6f);
            yield return new WaitForSeconds(0.2f);
            yield return Fade(0f, 0.3f);
            var top = t.position; float clock = 0, nextTick = 0;
            while (clock < 0.9f) { clock += Time.deltaTime; t.position = Vector3.Lerp(top, rung, Mathf.Clamp01(clock / 0.9f)); if (clock >= nextTick) { nextTick += 0.3f; MetalKnock.Play(MetalKnock.Rung, t.position, 0.5f, 0.6f); } yield return null; }
            var back = new Vector3(Foot.x, FloorY, Foot.z) - dir * 0.45f;
            for (float k = 0; k < 1f; k += Time.deltaTime / 0.3f) { t.position = Vector3.Lerp(rung, back, k); yield return null; }
            StartCoroutine(Swing(false));
            Descents++;
        }
        if (cc) cc.enabled = true; pc.enabled = true; if (wc) wc.frozen = false;
        busy = false;
    }

    IEnumerator Fade(float to, float secs)
    {
        float from = fade;
        for (float k = 0; k < 1f; k += Time.deltaTime / secs) { fade = Mathf.Lerp(from, to, k); yield return null; }
        fade = to;
    }

    void OnGUI()
    {
        if (fade > 0.001f) { GUI.depth = -100; var c = GUI.color; GUI.color = new Color(0, 0, 0, fade); GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = c; }
        if (busy || All.Count == 0 || All[0] != this || promptFrame < Time.frameCount - 1 || prompt.Length == 0) return;
        float w = Screen.width, h = Screen.height, u = h / 1080f; var st = UiKit.StHudSmall; if (st == null) return;
        var s = new GUIStyle(st) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(26 * u) };
        UiKit.LabelShadow(new Rect(w * 0.5f - 300 * u, h * 0.62f, 600 * u, 40 * u), UiKit.ShapeIfArabic(prompt), s, new Color(1f, 0.92f, 0.7f));
    }
}
