using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    internal static class SidStreetFrontage
    {
        static readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();
        static Material concrete, pavers, wire;
        internal static uint Hash(string text)
        {
            uint hash = 2166136261;
            unchecked { foreach (char ch in text) hash = (hash ^ ch) * 16777619; }
            return hash;
        }
        internal static GameObject Prop(string name, Transform parent, Vector3 local)
        {
            if (!models.TryGetValue(name, out var prefab)) models[name] = prefab = Resources.Load<GameObject>("SidneyStreet/" + name);
            var go = Object.Instantiate(prefab, parent, false);
            go.name = name; go.transform.localPosition = local;
            return go;
        }
        internal static Material Surface(ref Material material, Color colour)
        {
            if (!material) material = new Material(Shader.Find("Standard")) { color = colour, enableInstancing = true };
            return material;
        }
        internal static Material CableMaterial => Surface(ref wire, new Color(.13f, .15f, .16f));

        static BoxCollider Wall(Transform parent, Vector3 centre, Vector3 size)
        {
            var box = parent.gameObject.AddComponent<BoxCollider>();
            box.center = centre; box.size = size;
            return box;
        }

        static void Pave(Transform layout, Vector3 centre, Vector3 size, Material finish)
        {
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "Surface_Driveway";
            slab.transform.SetParent(layout, false);
            slab.transform.localPosition = centre;
            slab.transform.localScale = size;
            slab.GetComponent<Renderer>().sharedMaterial = finish;
        }

        internal static uint Seed(SidNeighbourHome lot) =>
            Hash(lot.street + "/" + Mathf.RoundToInt(lot.lotCenter.x * 10) + "/" + Mathf.RoundToInt(lot.lotCenter.y * 10));

        internal static float FrontageWidth(SidNeighbourHome lot, uint seed)
        {
            int block = Mathf.FloorToInt(lot.lotCenter.x / 70) + Mathf.FloorToInt(lot.lotCenter.y / 80);
            bool close = (block & 1) == 0;
            if (lot.street.Contains("Waterfront") || lot.lotSize.x < 12 || (close ? seed % 5 == 0 : seed % 3 != 0)) return 0;
            return Mathf.Min(close ? 14.2f : 11.6f, lot.lotSize.x - (close ? 1.0f : 2.4f));
        }

        internal static void Dress(SidNeighbourHome lot)
        {
            var root = lot.transform;
            uint seed = Seed(lot);
            float width = FrontageWidth(lot, seed);
            var layout = new GameObject("Residential frontage").transform;
            layout.SetParent(root, false);
            if (width > 0)
            {
                // The baked kit may carry detailed collision as well as its build-time box.
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true)) renderer.enabled = false;
                foreach (var collider in root.GetComponentsInChildren<MeshCollider>(true)) collider.enabled = false;
                float sx = width / 11.38f;
                layout.localScale = new Vector3(sx, 1, 1);
                Prop((seed & 1) == 0 ? "AmherstRanch" : "FifthCraftsman", layout, Vector3.zero);
                if (!root.TryGetComponent(out BoxCollider walls)) walls = root.gameObject.AddComponent<BoxCollider>();
                walls.center = new Vector3(-2 * sx, 1.65f, -3.82f);
                walls.size = new Vector3(7.4f * sx, 3.3f, 7.64f);
                walls.enabled = true;
                var obstacle = root.GetComponent<NavMeshObstacle>();
                if (obstacle) { obstacle.center = walls.center; obstacle.size = walls.size; }
                bool open = seed % 4 < 2;
                const float bayX = 3.56f;
                var garage = Prop(open ? "OpenGarage" : "ClosedGarage", layout, new Vector3(bayX, 0, .40f)).transform;
                garage.localScale = new Vector3(1, 1, 1.18f);
                Wall(garage, new Vector3(-1.75f, 1.2f, -2.25f), new Vector3(.14f, 2.4f, 4.5f));
                Wall(garage, new Vector3(1.75f, 1.2f, -2.25f), new Vector3(.14f, 2.4f, 4.5f));
                Wall(garage, new Vector3(0, 1.2f, -4.46f), new Vector3(3.55f, 2.4f, .14f));
                if (!open) Wall(garage, new Vector3(0, 1.2f, 0), new Vector3(3.45f, 2.4f, .14f));
                float curb = layout.InverseTransformPoint(lot.gate).z;
                float length = Mathf.Max(5, curb + 4.9f);
                // The original raised lawns stand 12 cm above the surveyed ground.
                const float slabY = .144f;
                var cement = Surface(ref concrete, new Color(.66f, .65f, .61f));
                Pave(layout, new Vector3(bayX, slabY, curb - length / 2), new Vector3(3.55f, .045f, length), cement);
                float courtyard = curb - 1.2f;
                if (seed % 3 != 1 && courtyard > .55f)
                {
                    var stone = Surface(ref pavers, new Color(.56f, .53f, .50f));
                    float apron = seed % 3 == 0 ? 4.1f : 2.5f;
                    Pave(layout, new Vector3(bayX - 1.775f - apron / 2, slabY, curb - courtyard / 2),
                        new Vector3(apron, .045f, courtyard), stone);
                }
                if (curb > 4.6f && seed % 3 != 0)
                {
                    var tree = Prop("OrnamentalPlum", layout, new Vector3(-4.25f, .13f, Mathf.Lerp(2.5f, curb, .53f)));
                    tree.transform.localScale = new Vector3(1 / sx, 1, 1);
                    tree.transform.Rotate(0, seed % 180, 0);
                    var trunk = tree.AddComponent<CapsuleCollider>();
                    trunk.radius = .14f; trunk.height = 1.9f; trunk.center = Vector3.up * .95f;
                }
                // A vehicle can cross the pavement through its own opening in the front hedge.
                var kerb = layout.TransformPoint(new Vector3(bayX, .55f, curb));
                foreach (var col in Physics.OverlapBox(kerb, new Vector3(1.78f * sx, .95f, .95f), root.rotation))
                    if (col.GetComponentInParent<SidNeighbourYard>() && col.name.StartsWith("hedge")) col.gameObject.SetActive(false);
                if (open && SidTraffic.I && SidTraffic.I.carPrefabs.Length > 0)
                {
                    ulong number = (1UL << 32) | seed;
                    if (!SidTownCar.Find(SidTownCar.TownBit | number))
                    {
                        int model = SidTownCar.ModelFor((int)(seed % 997), SidTraffic.I.carPrefabs.Length);
                        var go = Object.Instantiate(SidTownCar.Prefab(model), layout.TransformPoint(new Vector3(bayX, slabY + .024f, -2.15f)), root.rotation);
                        go.transform.SetParent(layout, true);
                        SidTownCar.Attach(go, number, model);
                    }
                }
                if (seed % 3 != 0) Prop("WheelieBin", layout, new Vector3(-5.25f, .13f, .67f));
                if (seed % 4 == 1) Prop("Parcels", layout, new Vector3(-1.65f, .04f, .54f));
            }
            else
            {
                if (seed % 3 == 0) Prop("WheelieBin", layout, new Vector3(lot.lotSize.x * .36f, .04f, .48f));
                if (seed % 5 == 0) Prop("Parcels", layout, new Vector3(-1.72f, .04f, .58f));
            }
        }
    }
}
