using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// The entrance door of a building that can be stormed (made by the Interiors generator, Assets/Editor/Interiors.cs).
// This object is the HINGE: it stands on the door jamb and turns about its own Y axis; the leaf mesh and its box
// collider hang on it. E opens or closes the door when the player is within reach and looking at the doorway.
// The leaf always swings AWAY from whoever opens it, so it never sweeps through the man who pushed it.
// Enemies open it too: through EnemyDoorway.open (the spawner sends a man out of the building) and by themselves
// when one walks up to the closed door (the walkable map runs through the doorway, the leaf is not part of it).
public class BuildingDoor : MonoBehaviour
{
    public static readonly List<BuildingDoor> All = new();
    public float inwardSign = 1f;          // +1 / -1: the turn about Y that swings the free edge INTO the building
    public float openAngle = 96f;          // degrees
    public float swingTime = 0.5f;         // seconds
    public float reach = 2.0f;             // metres from the middle of the doorway
    public Vector3 centre;                 // middle of the doorway at floor level, in this object's space (leaf closed)
    public Vector3 outward = Vector3.forward;   // world direction out of the building into the street
    public EnemyDoorway doorway;           // the threshold marker the enemy spawner uses (may be null)

    public bool IsOpen => target != 0f;
    public bool Moving => t < 1f;
    public Vector3 Centre => centreW;

    // 3-second Hold-E tactical door opening progress (read by TacticalHud to draw the radial progress circle)
    public const float HoldSeconds = 3.0f;
    public static float HoldProgress { get; private set; }
    public static BuildingDoor HoldingDoor { get; private set; }

    Quaternion closed; Vector3 centreW;
    float angle, from, target, t = 1f, activeSwing = 0.5f, nextLook, holdTimer;
    bool holdLatched;
    AudioSource src;
    static AudioClip creak, thud;
    static PlayerController player; static float nextFind;
    static readonly Collider[] near = new Collider[12];

    void Awake()
    {
        closed = transform.localRotation;
        centreW = transform.TransformPoint(centre);
        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false; src.spatialBlend = 1f; src.rolloffMode = AudioRolloffMode.Linear; src.minDistance = 1.5f; src.maxDistance = 28f; src.dopplerLevel = 0f;
    }

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        if (doorway) doorway.open = OpenOutward;
    }
    void OnDisable() { All.Remove(this); if (doorway && doorway.open == OpenOutward) doorway.open = null; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { All.Clear(); player = null; nextFind = 0; HoldProgress = 0f; HoldingDoor = null; }
    public static void ClearSceneCaches() { player = null; nextFind = 0; HoldProgress = 0f; HoldingDoor = null; }

    /// <summary>The door nearest to a point (for tests and scripted moves); null when none is within maxDist.</summary>
    public static BuildingDoor Nearest(Vector3 p, float maxDist = 1e9f)
    {
        BuildingDoor best = null; float bd = maxDist * maxDist;
        foreach (var d in All) { if (!d) continue; float s = (d.centreW - p).sqrMagnitude; if (s < bd) { bd = s; best = d; } }
        return best;
    }

    /// <summary>Open, swinging away from someone standing at 'from' (world).</summary>
    public void Open(Vector3 from)
    {
        bool outside = Vector3.Dot(from - centreW, outward) > 0f;
        Swing((outside ? 1f : -1f) * inwardSign * openAngle, swingTime);
    }
    /// <summary>Violent kick-breach open: swings wide in 0.14s without mutating default swingTime.</summary>
    public void KickOpen(Vector3 from)
    {
        bool outside = Vector3.Dot(from - centreW, outward) > 0f;
        Swing((outside ? 1f : -1f) * inwardSign * openAngle, 0.14f);
    }
    /// <summary>Open into the street: what a man coming out of the building does (EnemyDoorway.open).</summary>
    public void OpenOutward() { if (!IsOpen) Swing(-inwardSign * openAngle, swingTime); }
    public void Close() => Swing(0f, swingTime);
    public void Toggle(Vector3 from) { if (IsOpen) Close(); else Open(from); }

    void Swing(float to, float duration)
    {
        if (Mathf.Approximately(to, target)) return;
        from = angle; target = to; activeSwing = Mathf.Max(0.05f, duration); t = 0f;
        Sound(to != 0f);
    }

    void Update()
    {
        if (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(0.05f, activeSwing));
            float e = t * t * (3f - 2f * t);                         // eases in and out
            angle = Mathf.Lerp(from, target, e);
            transform.localRotation = closed * Quaternion.Euler(0f, angle, 0f);
            if (t >= 1f && target == 0f) Latch();
        }

        // the player: Hold E for 3 seconds to open a closed building door (with radial circle indicator), or tap E to close an open door
        var k = Keyboard.current;
        if (k != null && !GameStart.MenuOpen && PlayerCanUse(out var pos))
        {
            if (!IsOpen)
            {
                if (k.eKey.isPressed && !holdLatched)
                {
                    holdTimer += Time.deltaTime;
                    HoldProgress = Mathf.Clamp01(holdTimer / HoldSeconds);
                    HoldingDoor = this;
                    if (holdTimer >= HoldSeconds)
                    {
                        Open(pos);
                        holdTimer = 0f; HoldProgress = 0f; HoldingDoor = null; holdLatched = true;
                    }
                }
                else
                {
                    if (!k.eKey.isPressed) holdLatched = false;
                    if (holdTimer > 0f)
                    {
                        holdTimer = Mathf.Max(0f, holdTimer - Time.deltaTime * 3f);
                        if (HoldingDoor == this) { HoldProgress = Mathf.Clamp01(holdTimer / HoldSeconds); if (holdTimer <= 0f) HoldingDoor = null; }
                    }
                }
            }
            else
            {
                if (HoldingDoor == this) { holdTimer = 0f; HoldProgress = 0f; HoldingDoor = null; }
                if (!k.eKey.isPressed) holdLatched = false;
                if (k.eKey.wasPressedThisFrame && !holdLatched) Close();
            }
        }
        else if (HoldingDoor == this)
        {
            holdTimer = 0f; HoldProgress = 0f; HoldingDoor = null; holdLatched = false;
        }

        // an enemy walking up to the closed door pushes it open
        if (!IsOpen && Time.time >= nextLook)
        {
            nextLook = Time.time + 0.3f + (All.IndexOf(this) & 7) * 0.01f;      // doors take turns
            int n = Physics.OverlapSphereNonAlloc(centreW + Vector3.up, 1.5f, near, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var a = near[i] ? near[i].GetComponentInParent<UnityEngine.AI.NavMeshAgent>() : null;
                if (a && a.enabled && a.velocity.sqrMagnitude > 0.04f) { Open(a.transform.position); break; }
            }
        }
    }

    bool PlayerCanUse(out Vector3 pos)
    {
        pos = default;
        if (!player && Time.unscaledTime >= nextFind) { player = FindFirstObjectByType<PlayerController>(); nextFind = Time.unscaledTime + 1f; }
        if (!player || player.frozen) return false;
        pos = player.transform.position;
        var to = centreW - pos; float dy = to.y; to.y = 0f;
        if (to.magnitude > reach || Mathf.Abs(dy) > 1.6f) return false;
        if (to.magnitude < 0.7f) return true;                        // standing in the doorway
        var cam = Camera.main; if (!cam) return true;
        // looking at the doorway: at the middle of it, or anywhere on the leaf where it now hangs
        var eye = cam.transform.position; var look = cam.transform.forward;
        var mid = centreW + Vector3.up * 1.1f;
        if (Vector3.Angle(look, mid - eye) < 32f) return true;
        var leafMid = transform.TransformPoint(new Vector3(centre.x, 1.1f, 0f));
        return Vector3.Angle(look, leafMid - eye) < 28f;
    }

    // ---------- sound: an old steel door on dry hinges, made here so no audio file is needed ----------
    void Sound(bool opening)
    {
        if (!creak) creak = MakeCreak();
        if (!src) return;
        src.pitch = opening ? Random.Range(0.92f, 1.05f) : Random.Range(1.02f, 1.14f);
        src.PlayOneShot(creak, Mathf.Clamp01(CombatAudio.FoleyLevel * 1.6f));
    }
    void Latch()
    {
        if (!thud) thud = MakeThud();
        if (src) { src.pitch = Random.Range(0.95f, 1.05f); src.PlayOneShot(thud, 0.8f); }
    }

    static AudioClip MakeCreak()
    {
        const int rate = 22050; int n = (int)(rate * 0.52f);
        var d = new float[n]; var r = new System.Random(5); double ph = 0; float lp = 0;
        for (int i = 0; i < n; i++)
        {
            float x = i / (float)n;
            float env = Mathf.Sin(x * Mathf.PI); env *= env;
            // the hinge: a low groan that wanders in pitch and stutters, over the rumble of the leaf moving
            float f = 150f + 70f * Mathf.Sin(x * 9f) + 240f * x;
            ph += f / rate;
            float groan = Mathf.Sign(Mathf.Sin((float)(ph * 2 * System.Math.PI))) * 0.5f + Mathf.Sin((float)(ph * 4 * System.Math.PI)) * 0.5f;
            float stutter = 0.55f + 0.45f * Mathf.Sin(x * 150f);
            lp += ((float)r.NextDouble() * 2f - 1f - lp) * 0.08f;
            d[i] = (groan * 0.16f * stutter + lp * 0.5f) * env;
        }
        var c = AudioClip.Create("DoorCreak", n, 1, rate, false); c.SetData(d, 0); return c;
    }

    static AudioClip MakeThud()
    {
        const int rate = 22050; int n = (int)(rate * 0.22f);
        var d = new float[n]; var r = new System.Random(9); float lp = 0;
        for (int i = 0; i < n; i++)
        {
            float x = i / (float)rate;
            lp += ((float)r.NextDouble() * 2f - 1f - lp) * 0.25f;
            d[i] = Mathf.Sin(x * 2 * Mathf.PI * 95f) * Mathf.Exp(-x * 28f) * 0.8f + lp * Mathf.Exp(-x * 60f) * 0.7f + Mathf.Sin(x * 2 * Mathf.PI * 1900f) * Mathf.Exp(-x * 90f) * 0.12f;
        }
        var c = AudioClip.Create("DoorLatch", n, 1, rate, false); c.SetData(d, 0); return c;
    }
}
