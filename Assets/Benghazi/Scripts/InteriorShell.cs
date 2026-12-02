using System.Collections.Generic;
using UnityEngine;

// Sits on the "Interiors" root object (Assets/Editor/Interiors.cs). To open doors and windows the generator has to
// swap a few meshes of the city and of the street detail for copies with holes in them; this remembers which mesh
// each of those objects had before, so a second run can put everything back first and start from a clean city.
// It does nothing while the game runs.
public class InteriorShell : MonoBehaviour
{
    public List<MeshFilter> filters = new();     // objects whose mesh was swapped for a cut copy
    public List<Mesh> originals = new();         // the mesh each one had before
    public List<string> buildings = new();       // one line per building that was opened (the same as in the batch log)
}
