using System.Collections.Generic;
using UnityEngine;

// A place an enemy can come out of a building by: a real doorway (or a ground-floor window he can climb through).
// The object sits ON THE THRESHOLD at floor level; its forward (+Z) points OUT of the building into the street.
// 'inside' is a point on the floor inside the building where he stands before he comes out (out of sight from
// the street). The interiors builder puts these on the doors it makes; the enemy spawner uses them so that
// nobody appears out of thin air or walks out of the middle of a wall.
public class EnemyDoorway : MonoBehaviour
{
    public static readonly List<EnemyDoorway> All = new();
    public Vector3 inside;                 // world position, on the floor inside
    public bool window;                    // a ground-floor window: he vaults the sill instead of walking out
    public float sill;                     // height of that sill above the floor, metres (0 for a door)
    public System.Action open;             // set by whatever owns the door leaf: swings it open (may be null)

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Reset() => All.Clear();
}
