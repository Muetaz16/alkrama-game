using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// What the drivers of our own vehicles share (the BTR's crew, the commando at the wheel of a taken technical):
//   ManAhead   a man in the way - the player, one of the squad, one of the BTR's men, lying or standing - within a
//              few metres of the bow (of the tail, backing): brake and wait for him
//   Ram        the low wall round the lighthouse field (LowWall) across the way: the walk map goes round it, so the
//              run through it is driven straight - the agent off, the hull swung on to the line, gathering speed to
//              break it (VehicleCrush breaks it in its sweep), set on the ground step by step (no flying, no climbing
//              on to the rubble), braking for the end; then back on the walk map where it stopped
public static class VehicleDrive
{
    public static int Rams, RamBrakes; public static float RamTop, RamMaxLift;
    static PlayerController player;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Rams = RamBrakes = 0; RamTop = RamMaxLift = 0; player = null; }

    public static bool ManAhead(Transform t, float halfLen, float halfWidth, float reach, bool reverse, Transform ignore = null)
    {
        bool In(Transform m)
        {
            if (!m || m == ignore || !m.gameObject.activeInHierarchy || m.GetComponent<SeatedCrew>()) return false;
            var l = t.InverseTransformPoint(m.position); float z = reverse ? -l.z : l.z;
            return z > halfLen - 0.3f && z < halfLen + reach && Mathf.Abs(l.x) < halfWidth + 0.7f && Mathf.Abs(l.y) < 3f;
        }
        if (!player) player = Object.FindFirstObjectByType<PlayerController>();
        if (player && player.enabled && In(player.transform)) return true;
        foreach (var m in SquadManager.Mates) if (m && In(m.transform)) { Yield(t, m.transform, halfWidth, reverse); return true; }
        foreach (var m in SquadManager.Troopers) if (m && In(m.transform)) { Yield(t, m.transform, halfWidth, reverse); return true; }
        return false;
    }

    // (13 Dec 2026, defect 246: the squad followed the gunner and stood in front of the truck their own mate was driving -
    //  it braked for them 139 frames and moved 2 m in 8 s. A man of ours a friendly vehicle brakes for steps off its path,
    //  to the nearer side, 2.6 m clear of its flank, for a second and a half: SquadMateAI asks YieldFor every frame)
    static readonly System.Collections.Generic.Dictionary<Transform, (float until, Vector3 to)> yields = new System.Collections.Generic.Dictionary<Transform, (float, Vector3)>();
    public static int Yields;
    static void Yield(Transform t, Transform m, float halfWidth, bool reverse)
    {
        if (yields.TryGetValue(m, out var y) && Time.time < y.until) return;
        var l = t.InverseTransformPoint(m.position); float sx = l.x >= 0f ? 1f : -1f;
        var to = t.TransformPoint(new Vector3(sx * (halfWidth + 2.6f), 0f, l.z + (reverse ? 1f : -1f)));
        if (UnityEngine.AI.NavMesh.SamplePosition(to, out var hit, 2.5f, UnityEngine.AI.NavMesh.AllAreas)) to = hit.position;
        yields[m] = (Time.time + 1.6f, to); Yields++;
    }
    public static bool YieldFor(Transform m, out Vector3 to)
    {
        to = default;
        if (!yields.TryGetValue(m, out var y)) return false;
        if (Time.time >= y.until) { yields.Remove(m); return false; }
        to = y.to; return true;
    }

    /// <summary>Straight to 'to' through the low wall at up to 'top' m/s; 'abort' stops it where it is.</summary>
    public static IEnumerator Ram(Transform t, NavMeshAgent agent, Vector3 to, float top, float halfLen, float halfWidth, System.Func<bool> abort)
    {
        Rams++;
        var vc = t.GetComponent<VehicleCrush>();
        if (agent && agent.enabled) { agent.isStopped = true; agent.enabled = false; }
        var obs = t.GetComponent<NavMeshObstacle>(); bool obsWas = obs && obs.enabled; if (obs) obs.enabled = false;
        float g0 = LowWall.Ground(t.position, t), ride = float.IsNaN(g0) ? 0f : t.position.y - g0;
        float speed = 0f, t0 = Time.time, limit = Vector3.Distance(t.position, to) / (top * 0.45f) + 6f;
        while (Time.time - t0 < limit && !(abort != null && abort()))
        {
            float dt = Time.deltaTime;
            var d = to - t.position; d.y = 0; float left = d.magnitude; if (left < 0.7f) break; d /= left;
            t.rotation = Quaternion.RotateTowards(t.rotation, Quaternion.LookRotation(d), 28f * dt);
            float align = Mathf.Clamp01(Vector3.Dot(t.forward, d));
            float want = (left < 5f ? Mathf.Max(0.8f, left * 0.7f) : top) * align * align;
            if (ManAhead(t, halfLen, halfWidth, 3.5f, false)) { want = 0f; RamBrakes++; }
            speed = Mathf.MoveTowards(speed, want, (want < speed ? 3.5f : 2.2f) * dt);
            var np = t.position + t.forward * speed * dt;
            float g = LowWall.Ground(np, t);
            if (!float.IsNaN(g)) { np.y = Mathf.Lerp(t.position.y, g + ride, Mathf.Clamp01(dt * 12f)); RamMaxLift = Mathf.Max(RamMaxLift, np.y - (g + ride)); }
            t.position = np;
            if (vc) vc.RamSpeed = speed;
            RamTop = Mathf.Max(RamTop, speed);
            yield return null;
        }
        if (vc) vc.RamSpeed = 0f;
        if (agent)
        {
            agent.enabled = true;
            if (NavMesh.SamplePosition(t.position, out var nh, 3f, NavMesh.AllAreas)) agent.Warp(nh.position);
            if (agent.isOnNavMesh) agent.isStopped = true;
        }
        if (obs) obs.enabled = obsWas;
    }
}
