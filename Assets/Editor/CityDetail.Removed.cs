// Buildings the owner wants gone, marked in the game with the M key (MarkerTool -> markers.txt, "unity x,y,z").
// For each mark the nearest building footprint within 3 m is taken out like the cleared ones in CityDetail.Hero.cs:
// its walls and roof are cut out of the web city (cutPolys), and no kit facade, balcony or war damage is built on it.
// To bring one back, delete its line. Called from HeroBuildings() before the city is cut.
using UnityEngine;

public static partial class CityDetail
{
    static readonly (Vector3 at, string why)[] OwnerRemoved =
    {
        (new Vector3(181.4f, 0f, 19.8f), "small block beside the shops (owner, 3 Dec 2026)"),
        (new Vector3(192.6f, 0f, 29.2f), "two-storey row of shops (owner, 3 Dec 2026)"),
        // the tall burning tower block in the open ground (not the lighthouse, which is at 28, -85): it stands on more
        // than one footprint: a 7 m2 low part, the 16 m tower itself and a 12.8 m slanted wing beside it
        (new Vector3(-8.7f, 0f, -34.0f), "tall burning tower block, its low part (owner, 3 Dec 2026)"),
        (new Vector3(-4.8f, 0f, -34.5f), "tall burning tower block, the tower (owner, 3 Dec 2026)"),
        (new Vector3(-1.4f, 0f, -36.4f), "tall burning tower block, its slanted wing (owner, 3 Dec 2026)"),
    };

    // Loose pieces of the web city the owner marked, cut out by a box in the air (not a footprint), so the
    // building under them stays: every city-mesh triangle whose middle is inside the box goes (CutCity).
    static readonly (Bounds box, string why)[] OwnerRemovedPieces =
    {
        // a dark arrow-shaped piece floating 4 m over a roof (roof at 11.8 m, piece 15.5-17 m: 14 triangles)
        (new Bounds(new Vector3(63.9f, 16.3f, -8.3f), new Vector3(5f, 3.4f, 3.5f)), "piece floating over a roof (owner, 3 Dec 2026)"),
    };
    static bool InRemovedPiece(Vector3 c) { foreach (var p in OwnerRemovedPieces) if (p.box.Contains(c)) return true; return false; }

    static void RemoveOwnerMarked()
    {
        for (int i = 0; i < OwnerRemoved.Length; i++)
        {
            var (at, why) = OwnerRemoved[i];
            Bld best = null; float bestD = 3f;
            foreach (var b in blds) { float d = PolyDist(b.poly, at); if (d < bestD) { bestD = d; best = b; } }
            if (best == null) { Debug.LogWarning($"[removed] no building within 3 m of ({at.x:F1}, {at.z:F1}) - {why}"); continue; }
            cutPolys.Add(best.poly); blds.Remove(best);
            Debug.Log($"[removed] building at ({best.c.x:F1}, {best.c.z:F1}), {best.area:F0} m2, {best.h:F1} m high, {bestD:F1} m from the mark - {why}");
            // a review shot of the empty lot from 25 m off, like the cleared ones (../unity_shots/removed_N.png)
            ReviewViews.Add((new Vector3(best.c.x - 20f, 1.7f, best.c.z - 15f), new Vector3(best.c.x, 4f, best.c.z), $"removed_{i + 1}.png"));
        }
        for (int i = 0; i < OwnerRemovedPieces.Length; i++)
        {
            var c = OwnerRemovedPieces[i].box.center;
            ReviewViews.Add((new Vector3(c.x - 14f, 1.7f, c.z - 14f), c, $"removed_piece_{i + 1}.png"));
        }
    }
}
