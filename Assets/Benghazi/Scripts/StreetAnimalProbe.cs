using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// The street animals checked in the built game (owner, 12 Dec 2026, the street-animals brief's zero-trust gate):
//   Benghazi.exe -animalprobe   ->  D:/Alkarama/unity_shots_urp/animalprobe.log, animal_*.png
// Each animal laid out by StreetAnimals: its size against the soldier's, its lowest point against the ground under it (no
// floating, no sinking), close pictures in the Corniche's daylight; then the quiet -> startle -> run in three frames for
// the squad's cat and for the stray (a blast set off on one side: each must run away from it), and the safety: no
// collider, Ignore Raycast, no obstacle on the walkable map, a round fired at one goes through; its cost a frame; the
// console.
public class StreetAnimalProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-animalprobe")) return;
        on = true; var go = new GameObject("StreetAnimalProbe"); DontDestroyOnLoad(go); go.AddComponent<StreetAnimalProbe>();
    }

    StreamWriter log; string dir; Camera cam; PlayerController pc; int errors, warnings, fails;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    void C(string s, bool ok) { if (!ok) fails++; L($"{s} - {(ok ? "PASS" : "FAIL")}"); }
    void OnLog(string m, string st, LogType t) { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; L("  console: " + m); } else if (t == LogType.Warning) warnings++; }

    bool forcing; Vector3 fFrom, fAt; float fFov;
    void OnEnable() { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += Force; }
    void OnDisable() { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= Force; }
    void Force(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c)
    {
        if (!forcing || c != cam) return;
        cam.transform.position = fFrom; cam.transform.LookAt(fAt); cam.fieldOfView = fFov;
        var vm = pc ? pc.GetComponent<WeaponController>().View : null; if (vm) vm.visible = false;
    }
    void Hold(Vector3 from, Vector3 at, float fov) { ThirdPersonCamera.Hold = true; fFrom = from; fAt = at; fFov = fov; forcing = true; cam.transform.position = from; cam.transform.LookAt(at); cam.fieldOfView = fov; }
    IEnumerator Snap(string file)
    {
        yield return new WaitForEndOfFrame();
        var tex = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); Destroy(tex);
    }
    IEnumerator Frame(Vector3 from, Vector3 at, string file, float fov = 40f)
    {
        Hold(from, at, fov); for (int i = 0; i < 4; i++) yield return null; yield return Snap(file);
    }

    void Put(Vector3 p, Vector3 face)
    {
        StreetAnimals.Ground(p, out var g); var cc = pc.GetComponent<CharacterController>(); if (cc) cc.enabled = false;
        face.y = 0; pc.transform.SetPositionAndRotation(g + Vector3.up * 0.05f, face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : pc.transform.rotation);
        if (cc) cc.enabled = true;
    }

    static float Lowest(StreetAnimal a, out float top)
    {
        var smr = a.GetComponentInChildren<SkinnedMeshRenderer>(); var m = new Mesh(); smr.BakeMesh(m, true);
        float lo = float.MaxValue; top = float.MinValue; var tr = smr.transform;
        foreach (var v in m.vertices) { var w = tr.TransformPoint(v); lo = Mathf.Min(lo, w.y); top = Mathf.Max(top, w.y); }
        Destroy(m); return lo;
    }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "animal_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "animalprobe.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(1.2f);
        Loc.Set(Loc.Lang.Arabic);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Advanced, "animalprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(2.0f);
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>(); var wc = pc.GetComponent<WeaponController>(); var ph = pc.GetComponent<PlayerHealth>();
        var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; if (wc) wc.externalInput = true; if (rig) rig.externalInput = true; if (ph) ph.invulnerable = true;
        foreach (var sp in FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) sp.enabled = false;
        foreach (var e in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) { e.enabled = false; var na = e.GetComponent<NavMeshAgent>(); if (na) na.enabled = false; e.transform.position += Vector3.down * 200f; }          // (out of the way, alive: switched off they cried for their coroutines)
        float t0 = Time.realtimeSinceStartup; while (StreetAnimals.Spawned == 0 && Time.realtimeSinceStartup - t0 < 12f) yield return null;
        yield return new WaitForSeconds(1.0f);
        L("laid out:\n" + StreetAnimals.Info);
        var all = StreetAnimals.All.Where(a => a).ToList();
        C($"{all.Count} animals laid out in the quiet (4 to 6 in a mission with the blast's runner; no two scenes alike)", all.Count >= 3 && all.Count <= 5);
        var cc = pc.GetComponent<CharacterController>(); float man = cc ? cc.height : 1.84f;

        // ---- size, contact, look
        int k = 0;
        foreach (var a in all)
        {
            Put(a.transform.position - a.transform.right * (a.dog ? 2.2f : 1.4f), a.transform.forward); yield return new WaitForSeconds(0.2f);
            float lo = Lowest(a, out float top); StreetAnimals.Ground(a.transform.position, out var g);
            var info = a.GetComponent<StreetAnimalInfo>(); bool dog = a.dog;
            float gap = (lo - g.y) * 1000f;
            C($"{a.name}: shoulder {info.shoulder:F3} m, nose to rump {info.length:F3} m, top of the ears {top - g.y:F2} m beside a {man:F2} m soldier ({(top - g.y) / man * 100f:F0} %)",
              dog ? info.shoulder >= 0.50f && info.shoulder <= 0.58f : info.shoulder >= 0.24f && info.shoulder <= 0.28f && info.length >= 0.42f && info.length <= 0.48f);
            C($"{a.name}: its lowest point {gap:+0;-0} mm off the ground under it (the paws on it: -15 .. +15 mm)", Mathf.Abs(gap) <= 15f);
            var s = a.transform.position; var f = a.transform.forward; float d = dog ? 1.9f : 1.05f, h = dog ? 0.55f : 0.28f;
            yield return Frame(s + Quaternion.Euler(0, 35f, 0) * f * d + Vector3.up * h * 1.8f, s + Vector3.up * h * 0.6f, $"animal_close_{k}_{a.name.Split(' ')[0]}.png");          // (from a little above: the verge's grass hid the low cat)
            k++;
        }
        // the squad's cat beside the player
        var cat = all.FirstOrDefault(a => a.name.StartsWith("cat_a"));
        if (cat)
        {
            // a man of the squad beside it (the player's own body is not drawn to his own camera)
            var mate = SquadManager.Mates.FirstOrDefault(x => x && x.isActiveAndEnabled);
            if (mate)
            {
                var ag = mate.GetComponent<NavMeshAgent>(); var spot = cat.transform.position + cat.transform.right * 0.9f;
                mate.enabled = false; if (ag && ag.isOnNavMesh) { ag.Warp(spot); ag.isStopped = true; } else mate.transform.position = spot;
                mate.transform.rotation = Quaternion.LookRotation(cat.transform.forward);
            }
            yield return new WaitForSeconds(0.4f);
            var other = mate ? mate.transform.position : pc.transform.position;
            var mid = (cat.transform.position + other) * 0.5f; var side = Vector3.Cross(Vector3.up, (cat.transform.position - other).Flat().normalized);
            yield return Frame(mid + side * 3.2f + Vector3.up * 1.1f, mid + Vector3.up * 0.6f, "animal_scale_soldier.png", 45f);
        }

        // ---- safety
        foreach (var a in all)
        {
            int cols = a.GetComponentsInChildren<Collider>(true).Length, obst = a.GetComponentsInChildren<NavMeshObstacle>(true).Length, agents = a.GetComponentsInChildren<NavMeshAgent>(true).Length;
            bool layer = a.GetComponentsInChildren<Transform>(true).All(t => t.gameObject.layer == 2);
            var at = a.transform.position + Vector3.up * (a.dog ? 0.35f : 0.16f); var from = at + a.transform.right * 3f;
            bool through = !Physics.Raycast(from, (at - from).normalized, out var hit, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || !hit.transform.IsChildOf(a.transform);
            C($"{a.name}: {cols} colliders, {obst} obstacles, {agents} agents, all on Ignore Raycast {layer}, a round fired at it goes through {through}", cols == 0 && obst == 0 && agents == 0 && layer && through);
        }

        // ---- quiet -> startle -> run
        if (cat && cat.state != StreetAnimal.State.Calm) { L($"cat_a already {cat.state} ({cat.LastWhy}): the sequence on another calm cat"); cat = StreetAnimals.All.FirstOrDefault(a => a && a.isActiveAndEnabled && !a.dog && a.state == StreetAnimal.State.Calm); }
        yield return Sequence(cat, "cat", 9f);
        var dogA = StreetAnimals.All.FirstOrDefault(a => a && a.isActiveAndEnabled && a.dog);
        yield return Sequence(dogA, "dog", 10f);
        C($"the blast's runner (scene 5): {(StreetAnimals.MomentDone == 2 ? "out from behind cover at the first blast near him" : StreetAnimals.MomentDone == 1 ? "no spot found" : "not set off")}", StreetAnimals.MomentDone == 2);
        L(StreetAnimals.Info);
        yield return new WaitForSeconds(4f);
        C($"the system's own time {StreetAnimals.CostMs:F3} ms a frame (under 0.25); startled {StreetAnimals.Startled}, ran {StreetAnimals.Fled}, gone out of sight {StreetAnimals.Gone}", StreetAnimals.CostMs < 0.25f);
        L($"console: {errors} errors or exceptions, {warnings} warnings; {fails} checks failed");
        forcing = false; log.Close(); Application.Quit();
    }

    IEnumerator Sequence(StreetAnimal a, string tag, float blastAt)
    {
        if (!a) { C($"{tag}: none to startle", false); yield break; }
        Put(a.transform.position - a.transform.forward * 9f, a.transform.forward); yield return new WaitForSeconds(0.3f);          // (the player near: an animal 55 m off him is let go at once)
        var s0 = a.transform.position; var f = a.transform.forward;
        // the camera off to its side, the blast on its other side
        var side = Vector3.Cross(Vector3.up, f).normalized; float d = a.dog ? 7f : 5f;
        // the camera on the side it can be seen from (the stray's rubble hid it from the first side tried)
        foreach (var sd in new[] { side, -side, -f, f })
            if (!Physics.Linecast(s0 + sd * d + Vector3.up * 1.4f, s0 + Vector3.up * 0.3f, ~(1 << 2), QueryTriggerInteraction.Ignore)) { side = sd; f = Vector3.Cross(side, Vector3.up).normalized; break; }
        var from = s0 + side * d + Vector3.up * (a.dog ? 1.6f : 1.2f) - f * 2f; var at = s0 + Vector3.up * 0.3f + f * 2f;
        Hold(from, at, 50f); for (int i = 0; i < 4; i++) yield return null;
        yield return Snap($"animal_seq_{tag}_1_quiet.png");
        var blast = s0 - side * blastAt + f * 1.5f; StreetAnimals.Ground(blast, out blast);
        CombatFx.Explosion(blast, 1.6f);
        yield return new WaitForSeconds(0.14f); yield return Snap($"animal_seq_{tag}_2_startle.png");
        var st = a.state;
        yield return new WaitForSeconds(0.55f); yield return Snap($"animal_seq_{tag}_3_run.png");
        yield return new WaitForSeconds(0.6f);
        var s1 = a ? a.transform.position : s0; var moved = (s1 - s0).Flat(); var away = (s0 - blast).Flat().normalized;
        float cos = moved.sqrMagnitude > 0.01f ? Vector3.Dot(moved.normalized, away) : -1f;
        C($"{tag}: blast {blastAt:F0} m off -> {st} then {(a ? a.state.ToString() : "gone")}; in 1.3 s it went {moved.magnitude:F1} m, {Mathf.Acos(Mathf.Clamp(cos, -1, 1)) * Mathf.Rad2Deg:F0} deg off straight away from the blast ({(a ? a.LastWhy : "")})",
          moved.magnitude > 2f && cos > 0.2f);
        // and its run to the end, from above
        if (a && a.isActiveAndEnabled) yield return Frame(s1 + Vector3.up * 9f - (s1 - blast).Flat().normalized * 4f, s1 + away * 4f, $"animal_seq_{tag}_4_away.png", 55f);
        forcing = false; ThirdPersonCamera.Hold = false;
    }
}
