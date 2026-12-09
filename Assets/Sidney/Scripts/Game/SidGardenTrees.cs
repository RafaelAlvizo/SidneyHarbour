using UnityEngine;

namespace SidneyHarbor.Game
{
    public sealed class SidGardenTrees : ScriptableObject
    {
        public GameObject[] species;
        static SidGardenTrees library;
        internal static void Plant(Transform yard, Vector3 at, uint seed, float clearance)
        {
            if (!library) library = Resources.Load<SidGardenTrees>("SidneyGardenTrees");
            if (!library || library.species.Length == 0 || clearance < 1.05f) return;
            var prefab = library.species[(int)(seed % (uint)library.species.Length)];
            var source = prefab ? prefab.GetComponentInChildren<MeshFilter>() : null;
            if (!source || !source.sharedMesh) return;
            var tree = new GameObject(prefab.name);
            tree.transform.SetParent(yard, false);
            tree.transform.SetPositionAndRotation(at, Quaternion.Euler(0, seed % 360, 0));
            var bounds = source.sharedMesh.bounds;
            float age = ((seed / 31) % 100) * .01f;
            float height = prefab.name.Contains("fir") ? Mathf.Lerp(11.5f, 18f, age) : Mathf.Lerp(6.6f, 12.5f, age);
            float radius = Mathf.Max(bounds.extents.x, bounds.extents.z);
            float spread = Mathf.Min(clearance, Mathf.Lerp(2.4f, 4.8f, age)) / Mathf.Max(.01f, radius);
            var crown = new GameObject("Canopy"); crown.transform.SetParent(tree.transform, false);
            crown.transform.localScale = new Vector3(spread, height / Mathf.Max(.1f, bounds.size.y), spread);
            crown.transform.localPosition = Vector3.down * bounds.min.y * crown.transform.localScale.y;
            crown.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            var renderer = crown.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
            var trunk = tree.AddComponent<CapsuleCollider>(); trunk.height = 2.6f;
            trunk.center = Vector3.up * 1.3f; trunk.radius = Mathf.Lerp(.22f, .44f, age);
            SidFoliage.Tag(tree);
        }
    }
}
