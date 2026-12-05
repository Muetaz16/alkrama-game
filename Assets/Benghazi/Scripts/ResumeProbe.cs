using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -resumeprobe -phase N: the story taken up again from the autosave of stage N (2..6), the way it is
// after he falls, and writes ../unity_shots_urp/resumeprobe_N.log and resume_N.png. The owner: back from the last
// autosave he must be somewhere SAFE, not in the middle of the fight. He stands still for 15 s, as a man who has
// just come back would, and the probe looks at:
//   where          how far short of the sector he is (it wakes at 60 m) and whether it woke
//   the enemy      the nearest of them standing, how many within 50 m, how many with a clear line to him within 90 m
//   harm           the health he lost in those 15 s (nothing protects him but the first seconds' grace)
public class ResumeProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-resumeprobe")) return;
        on = true; var go = new GameObject("ResumeProbe"); DontDestroyOnLoad(go); go.AddComponent<ResumeProbe>();
    }

    StreamWriter log; string dir;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    static string P(bool ok) => ok ? "PASS" : "FAIL";
    IEnumerator Shot(string f) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, f)); yield return null; }

    IEnumerator Start()
    {
        int phase = 3; var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-phase") int.TryParse(args[i + 1], out phase);
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        log = new StreamWriter(Path.Combine(dir, $"resumeprobe_{phase}.log"));
        yield return new WaitForSecondsRealtime(1.5f);
        Loc.Set(Loc.Lang.Arabic);
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, phase);
        var pc = FindFirstObjectByType<PlayerController>(); var ph = pc ? pc.GetComponent<PlayerHealth>() : null;
        var md = FindFirstObjectByType<MissionDirector>();
        float t = 0; while (MissionDirector.ResumeLog == "" && t < 20f) { t += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(0.5f);
        L($"resume: {(MissionDirector.ResumeLog == "" ? "NO RESUME LOG" : MissionDirector.ResumeLog)}");
        if (!pc || !ph) { L("no player - FAIL"); yield break; }
        var at = pc.transform.position;
        L($"the player {Vector3.Distance(at, MissionDirector.ResumeAt):F1} m from the resume point, in grace {ph.InGrace}, stage {(md ? md.Current.ToString() : "?")}");
        float h0 = ph.Health; int seenMax = 0, nearMax = 0; float nearest = float.MaxValue; bool died = false;
        for (int k = 0; k < 30; k++)
        {
            var eye = pc.transform.position + Vector3.up * 1.5f;
            var live = EnemyAI.All.Where(e => e && !e.IsDead && e.gameObject.activeInHierarchy).ToList();
            foreach (var e in live)
            {
                float d = Vector3.Distance(e.transform.position, pc.transform.position);
                nearest = Mathf.Min(nearest, d);
            }
            int near = live.Count(e => Vector3.Distance(e.transform.position, pc.transform.position) < 50f);
            int seen = live.Count(e => Vector3.Distance(e.transform.position, pc.transform.position) < 90f
                && !Physics.Linecast(e.transform.position + Vector3.up * 1.5f, eye, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore));
            nearMax = Mathf.Max(nearMax, near); seenMax = Mathf.Max(seenMax, seen);
            if (ph.Dead) { died = true; break; }
            if (k == 2) yield return Shot($"resume_{phase}.png");
            yield return new WaitForSeconds(0.5f);
        }
        {
            var eye = pc.transform.position + Vector3.up * 1.5f;
            var who = EnemyAI.All.Where(e => e && !e.IsDead && Vector3.Distance(e.transform.position, pc.transform.position) < 110f)
                .OrderBy(e => Vector3.Distance(e.transform.position, pc.transform.position)).Take(8)
                .Select(e => $"{e.name} {Vector3.Distance(e.transform.position, pc.transform.position):F0} m{(StreetGarrison.IsGarrison(e) ? " (street)" : "")}{(Physics.Linecast(e.transform.position + Vector3.up * 1.5f, eye, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? "" : " IN SIGHT")}");
            L($"theirs within 110 m now: {string.Join(", ", who)}; cleared off the taken ground at the return {MissionDirector.ResumeCleared}");
        }
        float lost = h0 - ph.Health;
        string woke = md ? md.Current.ToString() : "?";
        L($"15 s standing still: the nearest enemy {(nearest == float.MaxValue ? "none" : nearest.ToString("F0") + " m")}, within 50 m at most {nearMax}, with a clear line to him within 90 m at most {seenMax}; health lost {lost:F0} of {h0:F0}{(died ? " (KILLED)" : "")}; stage now {woke}");
        L($"safe return: well short of the sector {P(Vector3.Distance(new Vector3(MissionDirector.ResumeAt.x, 0, MissionDirector.ResumeAt.z), new Vector3(MissionDirector.ResumeSector.x, 0, MissionDirector.ResumeSector.z)) >= 72f || phase == 2)}; nobody within 50 m {P(nearMax == 0)}; nobody with a line on him {P(seenMax == 0)}; unhurt {P(lost < 1f && !died)}");
        L("done");
        log.Close();
        Application.Quit();
    }
}
