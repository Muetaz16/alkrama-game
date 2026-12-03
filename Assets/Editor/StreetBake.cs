using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// The streets of the map, for the game itself: Assets/Resources/streets.txt, one street to a line
//   kind|width|name|x,z x,z x,z ...
// taken from the OpenStreetMap extract the scene is built from (footpaths and steps left out, each street cut to the
// part that lies on the map). StreetGarrison reads it and mans every street. Menu: Benghazi > Bake streets.
public static class StreetBake
{
    const float Edge = 222f;

    [MenuItem("Benghazi/Bake streets")]
    public static void Run()
    {
        var map = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText("Assets/Benghazi/Data/benghazi_corniche.json"));
        var sb = new StringBuilder(); int n = 0; var inv = CultureInfo.InvariantCulture;
        foreach (Dictionary<string, object> r in (List<object>)map["roads"])
        {
            string kind = (string)r["kind"];
            if (kind == "footway" || kind == "steps") continue;
            float w = System.Convert.ToSingle(r["w"]);
            string name = r.TryGetValue("name", out var rn) ? (rn as string ?? "") : "";
            var pts = new List<Vector2>();
            foreach (List<object> q in (List<object>)r["pts"]) pts.Add(new Vector2(-System.Convert.ToSingle(q[0]), System.Convert.ToSingle(q[1])));      // web x -> Unity -x
            // the runs of it that are on the map (a street that leaves and comes back is two)
            var run = new List<Vector2>();
            void Flush()
            {
                if (run.Count >= 2)
                {
                    sb.Append(kind).Append('|').Append(w.ToString("F1", inv)).Append('|').Append(name.Replace('|', ' ').Trim()).Append('|');
                    for (int i = 0; i < run.Count; i++) sb.Append(i > 0 ? " " : "").Append(run[i].x.ToString("F1", inv)).Append(',').Append(run[i].y.ToString("F1", inv));
                    sb.Append('\n'); n++;
                }
                run = new List<Vector2>();
            }
            bool In(Vector2 p) => Mathf.Abs(p.x) <= Edge && Mathf.Abs(p.y) <= Edge;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector2 a = pts[i], b = pts[i + 1]; int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 4f));
                for (int k = 0; k <= steps; k++)
                {
                    if (k == 0 && i > 0) continue;
                    var p = Vector2.Lerp(a, b, k / (float)steps);
                    if (In(p)) run.Add(p); else Flush();
                }
            }
            Flush();
        }
        Directory.CreateDirectory("Assets/Resources");
        File.WriteAllText("Assets/Resources/streets.txt", sb.ToString(), new UTF8Encoding(false));
        AssetDatabase.ImportAsset("Assets/Resources/streets.txt");
        Debug.Log($"[streets] {n} street runs written to Assets/Resources/streets.txt");
    }
}
