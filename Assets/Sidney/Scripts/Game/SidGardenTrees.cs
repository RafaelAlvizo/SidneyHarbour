using UnityEngine;

namespace SidneyHarbor.Game
{
    public sealed class SidGardenTrees : ScriptableObject
    {
        public GameObject[] species;
        public GameObject hedge;
        static SidGardenTrees library;

        internal static void Boundary(Transform owner, Vector3 start, Vector3 end)
        {
            if (!library) library=Resources.Load<SidGardenTrees>("SidneyGardenTrees");
            var hedge=library ? library.hedge : null;
            var source=hedge ? hedge.GetComponentInChildren<MeshFilter>() : null;
            if (!source || !source.sharedMesh || (end-start).sqrMagnitude < .8f) return;
            var mesh=source.sharedMesh; var box=mesh.bounds;
            var p=new GameObject("Garden hedge").transform;
            p.SetParent(owner,false);
            var direction=end-start;
            p.SetPositionAndRotation((start+end)*.5f,Quaternion.LookRotation(Vector3.Cross(direction,Vector3.up)));
            var shape=new GameObject("Clipped foliage").transform;
            shape.SetParent(p,false);
            shape.localScale=new Vector3(direction.magnitude/Mathf.Max(.01f,box.size.x),.91f/Mathf.Max(.01f,box.size.y),.61f/Mathf.Max(.01f,box.size.z));
            shape.localPosition=-Vector3.Scale(new Vector3(box.center.x,box.min.y,box.center.z),shape.localScale);
            shape.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            shape.gameObject.AddComponent<MeshRenderer>().sharedMaterials=source.GetComponent<MeshRenderer>().sharedMaterials;
            var wall=p.gameObject.AddComponent<BoxCollider>();wall.center=Vector3.up*.42f;
            wall.size=new Vector3(direction.magnitude,.84f,.55f);
        }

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
