using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -roofprobe: every building that can be entered, up its stair and on to its roof. Writes
// ../unity_shots_urp/roofprobe.log and roof_*.png:
//   the stair     the player set at its foot and walked up it by his own character controller (the step height and
//                 slope he really has): does he reach the first-floor landing, and how long it takes
//   the hatch     at the foot of the ladder, up (RoofHatch.ClimbNow, as the E key): on the roof, standing on it and
//                 still standing a second later (not fallen through); down again: back on the landing
public class RoofProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-roofprobe")) return;
        on = true; var go = new GameObject("RoofProbe"); DontDestroyOnLoad(go); go.AddComponent<RoofProbe>();
    }

    StreamWriter log; string dir; int exceptions;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    static string P(bool ok) => ok ? "PASS" : "FAIL";
    void OnLog(string msg, string st, LogType t) { if (t == LogType.Exception) { exceptions++; if (exceptions <= 5) L("EXCEPTION " + msg + " | " + st.Split('\n').FirstOrDefault()); } }
    IEnumerator Shot(string f) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, f)); yield return null; }

    void Put(PlayerController pc, Vector3 p, Vector3 face)
    {
        var cc = pc.GetComponent<CharacterController>(); cc.enabled = false;
        face.y = 0; pc.transform.SetPositionAndRotation(p + Vector3.up * 0.05f, face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : pc.transform.rotation);
        cc.enabled = true;
    }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "roof_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "roofprobe.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(1.5f);
        Loc.Set(Loc.Lang.Arabic);
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 3);
        yield return new WaitForSeconds(3f);
        var pc = FindFirstObjectByType<PlayerController>(); var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        foreach (var e in EnemyAI.All.ToList()) if (e) e.gameObject.SetActive(false);
        L($"roof hatches: {RoofHatch.Report} - {P(RoofHatch.All.Count >= 3)}");
        var root = GameObject.Find("Interiors");
        int stairsOk = 0, stairs = 0, upOk = 0, downOk = 0, n = 0;
        foreach (Transform b in root ? root.transform : transform)
        {
            var lk = b.Find("Stair link"); if (!lk) continue;
            var link = lk.GetComponent<Unity.AI.Navigation.NavMeshLink>();
            Vector3 a = lk.TransformPoint(link.startPoint), e = lk.TransformPoint(link.endPoint);
            // up the stair on his own feet
            stairs++; Put(pc, a, e - a); pc.enabled = false; var cc = pc.GetComponent<CharacterController>();
            yield return null; float t0 = Time.time, vy = 0; bool reached = false;
            while (Time.time - t0 < 9f)
            {
                var to = e - pc.transform.position; to.y = 0;
                if (to.magnitude < 0.5f && Mathf.Abs(pc.transform.position.y - e.y) < 0.4f) { reached = true; break; }
                vy = cc.isGrounded ? -1f : vy - 9.8f * Time.deltaTime;
                cc.Move(to.normalized * 2.6f * Time.deltaTime + Vector3.up * vy * Time.deltaTime);
                yield return null;
            }
            pc.enabled = true;
            if (reached) stairsOk++;
            var hatch = RoofHatch.All.FirstOrDefault(h => h && h.Building == b.name);
            string hs = "no hatch";
            if (hatch && reached)
            {
                Put(pc, hatch.Foot, hatch.HatchAt - hatch.Foot); yield return new WaitForSeconds(0.3f);
                if (n < 2) yield return Shot($"roof_{n}_ladder.png");
                hatch.ClimbNow(true); float c0 = Time.time; yield return null; while (hatch.Busy && Time.time - c0 < 8f) yield return null;
                float y1 = pc.transform.position.y; yield return new WaitForSeconds(1.0f); float y2 = pc.transform.position.y;
                bool ground = Physics.Raycast(pc.transform.position + Vector3.up * 0.5f, Vector3.down, out var gh, 1.0f, ~(1 << 2), QueryTriggerInteraction.Ignore);
                bool up = Mathf.Abs(y2 - hatch.RoofY) < 0.35f && Mathf.Abs(y2 - y1) < 0.2f;
                if (up) upOk++;
                if (n < 2) yield return Shot($"roof_{n}_on_roof.png");
                hatch.ClimbNow(false); c0 = Time.time; yield return null; while (hatch.Busy && Time.time - c0 < 8f) yield return null;
                yield return new WaitForSeconds(0.5f);
                bool down = Mathf.Abs(pc.transform.position.y - hatch.FloorY) < 0.35f;
                if (down) downOk++;
                hs = $"up {(up ? "on the roof" : "NOT on the roof")} at {y2:F2} (roof {hatch.RoofY:F2}, ground under him {(ground ? gh.point.y.ToString("F2") : "none")}), down {(down ? "on the landing" : $"NOT on the landing ({pc.transform.position.y:F2} vs {hatch.FloorY:F2})")}";
                n++;
            }
            L($"{b.name}: stair {(reached ? $"climbed in {Time.time - t0:F1} s" : $"NOT climbed (stuck at {pc.transform.position.y - a.y:F1} m up of {e.y - a.y:F1})")}; {hs}");
        }
        L($"stairs climbed {stairsOk} of {stairs} - {P(stairsOk == stairs)}; roofs reached {upOk} of {RoofHatch.All.Count} - {P(upOk == RoofHatch.All.Count && upOk > 0)}; back down {downOk} - {P(downOk == upOk)}");
        L($"climbs {RoofHatch.Climbs}, descents {RoofHatch.Descents}; exceptions {exceptions} - {P(exceptions == 0)}");
        L("done"); log.Close(); Application.Quit();
    }
}
