using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Destroys a mesh that was built at runtime together with its object (a house's path and
    /// skirt), so moving house or reloading never leaks meshes.</summary>
    public class SidHousingMeshOwner : MonoBehaviour
    {
        void OnDestroy()
        {
            var f = GetComponent<MeshFilter>();
            if (f && f.sharedMesh) Destroy(f.sharedMesh);
        }
    }
}
