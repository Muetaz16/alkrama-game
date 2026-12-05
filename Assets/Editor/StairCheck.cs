using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Diagnosis only: for every enterable building, the player's capsule (1.8 m, r 0.35) walked up its stair in 10 cm
// steps on whatever ground is under it - the first collider it meets, and where; and what stands on the roof where a
// hatch would go. Unity.exe -batchmode -quit -projectPath <proj> -executeMethod StairCheck.Run  ->  ../stair_check.txt
public static class StairCheck
{
    // the interiors again after a change to their generator, and only what has to follow them: the hanging pieces and
    // the stray decals the cuts leave (they edit the cut meshes the interiors make, so they go after), then the walk
    // map. The enemies' street spots come from the data file again (the same spots).
    //   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod StairCheck.Rebake
    public static void Rebake()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        Interiors.Apply();
        FloatTidy.Apply();
        DecalTidy.Apply();
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        GameplaySetup.NavOnly();
        AssetDatabase.SaveAssets();
        Run();
    }

    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        Physics.SyncTransforms();
        var sb = new System.Text.StringBuilder(); int mask = ~(1 << 2);
        var root = GameObject.Find("Interiors");
        foreach (Transform b in root.transform)
        {
            var lk = b.Find("Stair link"); if (!lk) continue;
            var link = lk.GetComponent<Unity.AI.Navigation.NavMeshLink>();
            Vector3 a = lk.TransformPoint(link.startPoint), e = lk.TransformPoint(link.endPoint);
            var d = e - a; d.y = 0; float len = d.magnitude; d /= len;
            sb.AppendLine($"{b.name}: foot {a:F2} head {e:F2}, run {len:F2} m, rise {e.y - a.y:F2} m");
            // a real character controller of the player's size, walked up it
            {
                var go = new GameObject("stair walker"); go.transform.position = a + Vector3.up * 0.05f;
                var cc = go.AddComponent<CharacterController>(); cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0, 0.92f, 0); cc.stepOffset = 0.4f; cc.slopeLimit = 50f;
                Physics.SyncTransforms(); float vy = 0; int steps = 0; string hit = "";
                for (; steps < 400; steps++)
                {
                    var to = e - go.transform.position; to.y = 0; if (to.magnitude < 0.3f && Mathf.Abs(go.transform.position.y - e.y) < 0.4f) break;
                    vy = cc.isGrounded ? -1f : vy - 9.8f * 0.02f;
                    var before = go.transform.position;
                    var fl = cc.Move(to.normalized * 2.6f * 0.02f + Vector3.up * vy * 0.02f);
                    Physics.SyncTransforms();
                    if ((go.transform.position - before).magnitude < 0.002f && steps > 20)
                    {
                        var top = go.transform.position + Vector3.up * (1.82f - 0.35f); var bot = go.transform.position + Vector3.up * 0.75f;
                        if (Physics.CapsuleCast(bot, top, 0.34f, to.normalized, out var ch, 0.3f, mask, QueryTriggerInteraction.Ignore)) hit = $"{ch.collider.name} at {ch.point.y - go.transform.position.y:F2} m above his feet";
                        else if (Physics.SphereCast(top, 0.34f, Vector3.up, out var uh, 0.3f, mask, QueryTriggerInteraction.Ignore)) hit = $"over his head: {uh.collider.name} at {uh.point.y - go.transform.position.y:F2} m";
                        hit += $" (flags {fl})";
                        break;
                    }
                }
                sb.AppendLine($"   walker: {(hit == "" ? "REACHED the landing" : $"STUCK {go.transform.position.y - a.y:F2} m up, {Vector3.Distance(new Vector3(go.transform.position.x, 0, go.transform.position.z), new Vector3(a.x, 0, a.z)):F2} m along: {hit}")}");
                Object.DestroyImmediate(go);
            }
            string first = null;
            for (float s = 0; s <= len; s += 0.1f)
            {
                var p = a + d * s;
                if (!Physics.Raycast(new Vector3(p.x, e.y + 0.5f, p.z), Vector3.down, out var g, 6f, mask, QueryTriggerInteraction.Ignore)) continue;
                // ground: the lowest... take the first surface at or below the expected step line
                float feet = g.point.y;
                foreach (var h in Physics.RaycastAll(new Vector3(p.x, e.y + 0.5f, p.z), Vector3.down, 6f, mask, QueryTriggerInteraction.Ignore))
                    if (h.point.y <= a.y + (e.y - a.y) * Mathf.Clamp01(s / len) + 0.45f && h.normal.y > 0.5f && (feet > a.y + (e.y - a.y) * Mathf.Clamp01(s / len) + 0.45f || h.point.y > feet)) feet = h.point.y;
                var c0 = new Vector3(p.x, feet + 0.4f + 0.35f, p.z); var c1 = new Vector3(p.x, feet + 1.82f - 0.35f, p.z);
                var hits = Physics.OverlapCapsule(c0, c1, 0.33f, mask, QueryTriggerInteraction.Ignore);
                if (hits.Length > 0 && first == null)
                {
                    first = $"   blocked at {s:F1} m along, feet {feet - a.y:F2} m up: " + string.Join(", ", hits.Select(x => $"{x.name} [{x.GetType().Name}] bounds y {x.bounds.min.y - a.y:F2}..{x.bounds.max.y - a.y:F2}"));
                    // which part: test the top and the bottom half alone
                    bool top = Physics.CheckSphere(c1, 0.33f, mask, QueryTriggerInteraction.Ignore), bottom = Physics.CheckSphere(c0, 0.33f, mask, QueryTriggerInteraction.Ignore);
                    first += $" (head {(top ? "hits" : "clear")}, knees {(bottom ? "hit" : "clear")})";
                }
            }
            sb.AppendLine(first ?? "   clear the whole way");
            // over the hatch spot
            if (Physics.Raycast(e + Vector3.up * 1.2f, d, out var wall, 4f, mask, QueryTriggerInteraction.Ignore))
            {
                var col = wall.point - d * 0.5f;
                if (Physics.Raycast(new Vector3(col.x, e.y + 40f, col.z), Vector3.down, out var top, 40f, mask, QueryTriggerInteraction.Ignore))
                {
                    sb.AppendLine($"   back wall {wall.distance:F2} m on ({wall.collider.name}); from above first {top.collider.name} at {top.point.y - e.y:F2} m over the landing");
                    foreach (float inw in new[] { 0.5f, 0.9f, 1.3f })
                    {
                        var cc = wall.point - d * inw;
                        var hs = Physics.OverlapBox(new Vector3(cc.x, top.point.y + 0.75f, cc.z), new Vector3(0.5f, 0.6f, 0.45f), Quaternion.LookRotation(d), mask, QueryTriggerInteraction.Ignore);
                        sb.AppendLine($"     hatch {inw:F1} m in: " + (hs.Length == 0 ? "clear" : string.Join(", ", hs.Select(x => $"{x.name} y {x.bounds.min.y - top.point.y:F2}..{x.bounds.max.y - top.point.y:F2} size {x.bounds.size:F1}"))));
                    }
                }
            }
        }
        File.WriteAllText(Path.GetFullPath("../stair_check.txt"), sb.ToString());
    }
}
