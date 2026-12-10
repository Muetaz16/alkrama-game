using UnityEngine;

// Each enemy wears one of the enemy characters (owner, Dec 2026): the bodies Editor/EnemyBodies.cs skinned to the
// soldier's skeleton (Resources/EnemyBodies). One is put on him at random when he comes in, in place of the soldier's
// body, his head and the jalabiya; his rifle and gear in his hands stay. With no bodies there he keeps the old look.
public static class EnemyLook
{
    static Mesh[] bodies; static Material[] mats;
    static int next;

    static void Load()
    {
        if (bodies != null) return;
        bodies = Resources.LoadAll<Mesh>("EnemyBodies");
        mats = new Material[bodies.Length];
        for (int i = 0; i < bodies.Length; i++) mats[i] = Resources.Load<Material>("EnemyBodies/" + bodies[i].name);
    }

    public static int Count { get { Load(); return bodies.Length; } }
    /// <summary>The next man put on gets character k (a probe's lineup: one of each).</summary>
    public static void ForceNext(int k) { Load(); if (bodies.Length > 0) next = k % bodies.Length + bodies.Length * 100; }
    public static string NameOf(int k) { Load(); return bodies.Length > 0 ? bodies[k % bodies.Length].name : ""; }

    /// <summary>Puts a character on him; returns his body's renderer (null: none to put on, he keeps the old look).</summary>
    public static SkinnedMeshRenderer Apply(GameObject man)
    {
        Load();
        if (bodies.Length == 0) return null;
        var robe = man.GetComponent<EnemyRobe>();
        SkinnedMeshRenderer body = robe ? robe.body : null;
        if (robe) robe.Remove();                                                     // the jalabiya and the head cloth off
        var anim = man.GetComponentInChildren<Animator>(); if (!anim) return null;
        if (!body)
            foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (r.name == "Ch15" || !body || r.sharedMesh && body.sharedMesh && r.sharedMesh.vertexCount > body.sharedMesh.vertexCount) body = r;
        if (!body) return null;
        // the characters in turn (not at random: five men side by side are five different men), from a random start
        if (next == 0) next = Random.Range(0, 1000);
        int k = next++ % bodies.Length;
        var mesh = bodies[k];
        if (body.bones.Length != mesh.bindposes.Length) { Debug.LogWarning($"[enemy look] {mesh.name}: {mesh.bindposes.Length} bones, his body has {body.bones.Length}"); return null; }
        body.sharedMesh = mesh;
        body.sharedMaterials = new[] { mats[k] };
        body.enabled = true; body.gameObject.SetActive(true);
        // everything else the soldier's model wears is off: his other body parts, Adam's head, the helmet and kit on him
        // (what is in his hands - the rifle - is not under the model's skin and is left alone)
        foreach (var r in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r != body) r.enabled = false;
        return body;
    }
}
