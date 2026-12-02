// The web city's green barrels (plain cylinders, 0.7 m x 0.95 m) are replaced by the street props made in Blender
// from the owner's photos (Tools/blender/street_props.py -> Models/Props/street_props.glb): wheeled municipal
// dumpsters (mostly overflowing), orange steel skips, and rubbish spilled round them. Each prop is turned to fit
// its spot (no wall or car in the way), gets a box collider so it is still cover, and the same weathering as the city.
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static partial class CityDetail
{
    const string PropsPath = Root + "/Models/Props/street_props.glb";

    static void StreetProps(Transform root)
    {
        var city = GameObject.Find("Benghazi Corniche");
        AssetDatabase.ImportAsset(PropsPath, ImportAssetOptions.ForceUpdate);
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PropsPath);
        if (!city || !asset) { Debug.LogWarning("[props] no city or no " + PropsPath); return; }
        var src = asset.GetComponentsInChildren<MeshFilter>(true).ToDictionary(f => f.gameObject.name.Split('.')[0], f => f);
        // the owner's Tripo models (coloured by Tools/blender/colour_tripo_props.py) take over where they exist
        const string TripoPath = Root + "/Models/Props/tripo_props.glb";
        AssetDatabase.ImportAsset(TripoPath, ImportAssetOptions.ForceUpdate);
        var tripo = AssetDatabase.LoadAssetAtPath<GameObject>(TripoPath);
        if (tripo) foreach (var f in tripo.GetComponentsInChildren<MeshFilter>(true)) { var nm = f.gameObject.name.Split('.')[0]; if (nm.StartsWith("tripo_")) src[nm.Substring(6)] = f; }

        // URP materials for the Prop_* names, weathered
        var colours = new Dictionary<string, (Color c, float s, float m)>
        {
            ["Prop_Green"] = (new Color(0.2f, 0.36f, 0.22f), 0.25f, 0.3f), ["Prop_Yellow"] = (new Color(0.82f, 0.68f, 0.18f), 0.25f, 0.2f),
            ["Prop_Orange"] = (new Color(0.88f, 0.38f, 0.1f), 0.3f, 0.3f), ["Prop_Rust"] = (new Color(0.36f, 0.19f, 0.1f), 0.1f, 0.2f),
            ["Prop_Rubber"] = (new Color(0.04f, 0.04f, 0.04f), 0.2f, 0f), ["Prop_SteelDark"] = (new Color(0.16f, 0.16f, 0.16f), 0.35f, 0.6f),
            ["Prop_BagBlack"] = (new Color(0.04f, 0.04f, 0.045f), 0.55f, 0f), ["Prop_BagWhite"] = (new Color(0.78f, 0.78f, 0.75f), 0.45f, 0f),
            ["Prop_BagBlue"] = (new Color(0.22f, 0.36f, 0.62f), 0.45f, 0f), ["Prop_Rubbish"] = (new Color(0.5f, 0.45f, 0.36f), 0.1f, 0f),
            ["Prop_Inside"] = (new Color(0.06f, 0.06f, 0.05f), 0.1f, 0.2f),
        };
        var urp = new Dictionary<string, Material>();
        Material U(Material gm)
        {
            var key = gm ? gm.name.Replace(" (Instance)", "") : "Prop_Rubbish";
            if (urp.TryGetValue(key, out var m)) return m;
            var (c, s, mt) = colours.TryGetValue(key, out var v) ? v : (Color.gray, 0.2f, 0f);
            bool paint = key == "Prop_Green" || key == "Prop_Orange" || key == "Prop_Yellow";
            m = paint ? Mat2(key, "painted_plaster_wall", c * 1.1f, s * 0.2f, 1.5f) : Mat(key, c: c, smooth: s, metal: mt);
            if (paint) { m.SetFloat("_Metallic", mt); EditorUtility.SetDirty(m); }
            Weather(m, 0.6f, 1.2f);
            FarVisible.Add(m.name);
            return urp[key] = m;
        }

        // the barrels: small upright cylinders standing on the ground, dark olive
        var barrels = new List<(Vector3 at, MeshRenderer r)>();
        foreach (var r in city.GetComponentsInChildren<MeshRenderer>(true))   // includes the barrels ClearToyProps switched off
        {
            var b = r.bounds;                                                    // hidden by an earlier run too: the barrels are found by size
            // the web barrel is exactly 0.70 x 0.95 x 0.70 m (its glTF material has no URP colour to test)
            if (Mathf.Abs(b.size.x - 0.7f) > 0.04f || Mathf.Abs(b.size.z - 0.7f) > 0.04f || Mathf.Abs(b.size.y - 0.95f) > 0.04f || b.min.y > 0.4f) continue;
            barrels.Add((new Vector3(b.center.x, b.min.y, b.center.z), r));
        }
        foreach (var (_, r) in barrels) { r.enabled = false; if (r.TryGetComponent<Collider>(out var c)) c.enabled = false; }
        Physics.SyncTransforms();

        var holder = new GameObject("Street props").transform; holder.SetParent(root, false);
        int green = 0, empty = 0, skips = 0, piles = 0;
        var done = new List<Vector3>();
        GameObject Put(string name, Vector3 at, Quaternion rot)
        {
            var mf = src[name];
            var go = new GameObject(name); go.transform.SetParent(holder, false);
            go.transform.SetPositionAndRotation(at, rot * mf.transform.rotation);
            go.transform.localScale = mf.transform.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = mf.GetComponent<MeshRenderer>().sharedMaterials.Select(U).ToArray();
            go.isStatic = true; go.layer = 20;
            return go;
        }
        // is there room for a footprint (half sizes hx, hz) here, turned by yaw?
        bool Room(Vector3 at, float yaw, float hx, float hz) =>
            !Physics.CheckBox(at + Vector3.up * 0.8f, new Vector3(hx + 0.1f, 0.6f, hz + 0.1f), Quaternion.Euler(0, yaw, 0), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        foreach (var (at0, _) in barrels.OrderBy(_ => R()))
        {
            if (done.Any(d => Vector3.Distance(d, at0) < 2.5f)) continue;             // barrels stood in groups: one prop per group
            if (!Down(at0 + Vector3.up * 0.5f, out var gh, out _)) continue;
            var at = new Vector3(at0.x, gh.point.y, at0.z);
            // face the nearest street: long side along it
            StreetEdge(at, null, out var road);
            float yaw = R(0, 360);
            if (road != null && road.pts.Count > 1)
            {
                int k = 0; float best = float.MaxValue;
                for (int i = 0; i < road.pts.Count - 1; i++) { float d = SegDist(at, road.pts[i], road.pts[i + 1]); if (d < best) { best = d; k = i; } }
                var dir = road.pts[k + 1] - road.pts[k]; yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg + 90f + R(-8, 8);
            }
            float roll = R();
            string kind = roll < 0.72f ? "dumpster_green" : "skip_orange";
            (float hx, float hz) size = kind == "skip_orange" ? (1.7f, 1.0f) : (0.9f, 0.5f);
            // try the spot, then nudged and turned a little, then fall back to a dumpster
            bool ok = false;
            foreach (var turn in new[] { 0f, 90f, 180f, 270f })
                foreach (var nudge in new[] { Vector3.zero, Vector3.left * 0.6f, Vector3.right * 0.6f, Vector3.forward * 0.6f, Vector3.back * 0.6f })
                {
                    if (ok) break;
                    var p = at + Quaternion.Euler(0, yaw, 0) * nudge;
                    if (Room(p, yaw + turn, size.hx, size.hz)) { at = p; yaw += turn; ok = true; }
                }
            if (!ok && kind == "skip_orange") { kind = "dumpster_green"; size = (0.9f, 0.5f); ok = Room(at, yaw, 0.9f, 0.5f); }
            if (!ok) continue;
            var rot = Quaternion.Euler(0, yaw, 0);
            var go = Put(kind, at, rot);
            var bc = go.AddComponent<BoxCollider>();                                    // still cover
            if (kind == "skip_orange") { green += 0; skips++; } else if (kind == "dumpster_green") green++; else empty++;
            done.Add(at0);
            // rubbish spilled round it, mostly in front (the street side)
            int n = kind == "dumpster_green_empty" ? 0 : 1 + (R() < 0.5f ? 1 : 0);
            for (int i = 0; i < n; i++)
            {
                var p = at + rot * new Vector3(R(-1.2f, 1.2f), 0, -(size.hz + R(0.4f, 1.3f)));
                if (!Down(p + Vector3.up * 0.5f, out var ph, out _) || Mathf.Abs(ph.point.y - at.y) > 0.3f) continue;
                Put("trash_pile", new Vector3(p.x, ph.point.y + 0.01f, p.z), Quaternion.Euler(0, R(0, 360), 0)).transform.localScale *= R(0.7f, 1.1f);
                piles++;
            }
            if (green + empty + skips <= 3) ReviewViews.Add((at + rot * new Vector3(1.5f, 1.7f, -5.5f), at + Vector3.up * 0.8f, $"props_{green + empty + skips}.png"));
        }
        Debug.Log($"[props] {barrels.Count} web barrels replaced: {green} full dumpsters, {empty} empty ones, {skips} orange skips, {piles} rubbish piles");
    }
}
