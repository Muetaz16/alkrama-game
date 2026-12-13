using System.Linq;
using UnityEditor;
using UnityEngine;
// (temporary, 12 Dec 2026: the hero body's own shirt collar, measured per 15 degrees round his neck)
public static class CollarMap
{
    public static void Run()
    {
        var sb = new System.Text.StringBuilder();
        var b = HeroHeads.MeasureForMap(out var cloth, out var hw, out var nw);
        sb.AppendLine($"neckY {b.y:F3} neckC ({b.x:F3},{b.z:F3}) collarTop(old) {HeroHeads.MapCollarTop:F3} cutY {HeroHeads.MapCutY:F3} neckW {HeroHeads.MapNeckW:F3}");
        var v = HeroHeads.MapV;
        for (int s = 0; s < 24; s++)
        {
            float a0 = s * 15f, a1 = a0 + 15f; float topC = -9, topS = -9, rimR = 9, rimY = 0; int nc = 0, ns = 0;
            for (int i = 0; i < v.Length; i++)
            {
                var q = new Vector2(v[i].x - b.x, v[i].z - b.z); float r = q.magnitude; if (r > 0.13f || v[i].y < b.y - 0.15f || v[i].y > b.y + 0.06f) continue;
                float a = Mathf.Repeat(Mathf.Atan2(q.x, q.y) * Mathf.Rad2Deg, 360f); if (a < a0 || a >= a1) continue;
                if (cloth[i]) { nc++; if (v[i].y > topC) topC = v[i].y; if (r < rimR) { rimR = r; rimY = v[i].y; } }
                else { ns++; if (v[i].y > topS) topS = v[i].y; }
            }
            sb.AppendLine($"sector {s,2} ({a0,3:F0}deg): cloth {nc,5} top {topC:F3} innermost r {rimR * 100:F1}cm at y {rimY:F3} | skin {ns,5} top {topS:F3}");
        }
        System.IO.File.WriteAllText("D:/Alkarama/unity_shots_urp/collarmap.log", sb.ToString());
    }
}
