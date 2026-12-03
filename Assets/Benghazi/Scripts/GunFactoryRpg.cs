using UnityEngine;

// The RPG-7's firing group, sculpted (rounded edges, bevels) instead of plain boxes: the trigger housing, the
// pistol grip with its finger swells, the trigger guard as one bent strap, the hammer, and behind them the clamp and
// the second grip. Laid out as Ordnance.Build had them: the tube along +z, the warhead forward, y up.
public static partial class GunFactory
{
    static MeshPlan rpgGrip, rpgSteel;

    public static void RpgFiringGroup(Transform root, Material grip, Material steel)
    {
        Init(); InitPbr();
        if (rpgGrip == null)
        {
            rpgGrip = One(0.09f, 0.09f, 1, false); rpgGrip.mats[0] = grip;
            rpgSteel = One(0.12f, 0.12f, 2, true); rpgSteel.mats[0] = steel;
        }
        // a pistol grip whose top is at y0 and whose front edge starts at z0: raked back, swelling under the fingers
        Vector2[] GripShape(float z0, float y0) => Fillet(P(
            z0, y0, z0 - 0.006f, y0 - 0.026f, z0 - 0.004f, y0 - 0.046f, z0 - 0.012f, y0 - 0.066f, z0 - 0.014f, y0 - 0.092f,
            z0 - 0.020f, y0 - 0.104f, z0 - 0.058f, y0 - 0.106f, z0 - 0.060f, y0 - 0.094f, z0 - 0.050f, y0 - 0.050f, z0 - 0.044f, y0), 0.006f);

        Emit(root, "rpg housing", rpgSteel, s =>
        {
            s.Box(new Vector3(0, -0.048f, 0.0f), new Vector3(0.026f, 0.042f, 0.105f), 0.004f);                 // trigger housing
            s.Box(new Vector3(0, -0.040f, -0.125f), new Vector3(0.024f, 0.026f, 0.040f), 0.003f);              // the clamp of the second grip
            // the trigger guard: one strap bent from the front of the housing round under the trigger to the grip
            s.Slab(Band(P(0.058f, -0.068f, 0.060f, -0.088f, 0.050f, -0.100f, 0.012f, -0.100f, -0.006f, -0.088f), 0.0035f), 0.014f, 0.0008f, 2);
            s.BoxAt(new Vector3(0, -0.040f, -0.058f), new Vector3(20f, 0, 0), new Vector3(0.010f, 0.024f, 0.012f), 0.002f);   // hammer
            foreach (int sx in new[] { -1, 1 })                                                                  // pins through the housing
                foreach (float z in new[] { -0.030f, 0.032f }) s.Dome(new Vector3(sx * 0.0132f, -0.052f, z), new Vector3(sx, 0, 0), 0.0028f, 0.0010f);
        });
        Emit(root, "rpg trigger", rpgSteel, s => s.Slab(Band(P(0.036f, -0.068f, 0.034f, -0.080f, 0.028f, -0.090f), 0.0042f), 0.0065f, 0.0012f, 2));
        Emit(root, "rpg grips", rpgGrip, s =>
        {
            s.Slab(GripShape(-0.008f, -0.066f), 0.029f, 0.005f, 3);                                            // the pistol grip, behind the trigger
            s.Slab(GripShape(-0.106f, -0.050f), 0.028f, 0.005f, 3);                                            // the second grip
            // the chequered panels: a few shallow ribs across each side of both grips
            foreach (float z0 in new[] { -0.008f, -0.106f }) foreach (int sx in new[] { -1, 1 })
                for (int k = 0; k < 5; k++)
                    s.BoxAt(new Vector3(sx * 0.0148f, (z0 > -0.05f ? -0.066f : -0.050f) - 0.030f - k * 0.012f, z0 - 0.030f - k * 0.0025f), new Vector3(-12f, 0, 0), new Vector3(0.0012f, 0.0028f, 0.026f), 0.0004f);
        });
    }
}
