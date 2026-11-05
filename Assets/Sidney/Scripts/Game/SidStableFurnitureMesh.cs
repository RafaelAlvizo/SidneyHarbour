using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Use one repaired mesh per affected model in the scene and in saved furniture.
    /// Appearance and interaction components remain on the original objects.</summary>
    public static class SidStableFurnitureMesh
    {
        static Mesh tall, small, floorLamp, tableLamp, beacon, birdbath, sideTable;
        static Material figLeaves;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void ReplaceSceneMeshes()
        {
            foreach (var filter in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Apply(filter);
        }

        public static void Apply(GameObject root)
        {
            if (!root) return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true)) Apply(filter);
        }

        static void Apply(MeshFilter filter)
        {
            if (!filter || !filter.sharedMesh) return;
            Mesh replacement = null;
            switch (filter.sharedMesh.name)
            {
                case "furn_plant_tall":
                    if (!tall) tall = Resources.Load<Mesh>("StableFurniture/furn_plant_tall_stable");
                    replacement = tall;
                    break;
                case "furn_plant_small":
                    if (!small) small = Resources.Load<Mesh>("StableFurniture/furn_plant_small_stable");
                    replacement = small;
                    break;
                case "furn_floor_lamp":
                    if (!floorLamp) floorLamp = Resources.Load<Mesh>("StableFurniture/furn_floor_lamp_stable");
                    replacement = floorLamp;
                    break;
                case "furn_table_lamp":
                    if (!tableLamp) tableLamp = Resources.Load<Mesh>("StableFurniture/furn_table_lamp_stable");
                    replacement = tableLamp;
                    break;
                case "beacon_light":
                    if (!beacon) beacon = Resources.Load<Mesh>("StableFurniture/beacon_light_stable");
                    replacement = beacon;
                    break;
                case "furn_birdbath":
                    if (!birdbath) birdbath = Resources.Load<Mesh>("StableFurniture/furn_birdbath_stable");
                    replacement = birdbath;
                    break;
                case "furn_side_table":
                    if (!sideTable) sideTable = Resources.Load<Mesh>("StableFurniture/furn_side_table_stable");
                    replacement = sideTable;
                    break;
            }
            if (replacement)
            {
                filter.sharedMesh = replacement;
                if (replacement == tall)
                {
                    if (!figLeaves) figLeaves = Resources.Load<Material>("StableFurniture/M_IndoorFig");
                    var renderer = filter.GetComponent<MeshRenderer>();
                    if (renderer && figLeaves)
                    {
                        var materials = renderer.sharedMaterials;
                        for (int i = 0; i < materials.Length; i++)
                            if (materials[i] && materials[i].name == "M_Leaves") materials[i] = figLeaves;
                        renderer.sharedMaterials = materials;
                    }
                }
            }
        }
    }
}
