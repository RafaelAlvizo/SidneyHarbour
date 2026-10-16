using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Marks a tree, shrub or hedge as foliage the follow camera may look through: <see cref="SidFoliageFade"/>
    /// turns its renderers shadows-only while the camera is inside them. Added at build time (SidneyTownBuilder.Configure
    /// and SidneyScenePolish.TagFoliage, which also covers the garden dressing and roof gardens).
    /// Update 2.0: the old fade picked anything with a "Leaf" material, and every storybook building has an M_LeafBlob
    /// flower box, so whole buildings vanished when the camera brushed them. Scenes built before the markers existed fall
    /// back to <see cref="Qualifies"/>, which is strict enough never to match a building.</summary>
    [DisallowMultipleComponent]
    public class SidFoliage : MonoBehaviour
    {
        [SerializeField] MeshRenderer[] renderers;          // the plant renderers at or below this object (set by Tag)
        public MeshRenderer[] Renderers => renderers != null && renderers.Length > 0 ? renderers : (renderers = PlantRenderers(gameObject).ToArray());

        // the parents that hold architecture: nothing under them is ever foliage
        static readonly string[] BuildingRoots = { "Storybook buildings", "Cozy buildings", "Town chunks", "Meshy town expansion" };

        /// <summary>Leaves: the leaf atlas / blob crowns and the alpha-tested foliage shader (flags share that
        /// shader but are cloth, not crowns).</summary>
        public static bool IsLeaf(Material m) => Kind(m) == 2;

        /// <summary>A material a plant is made of: leaves, or the bark of its trunk.</summary>
        public static bool IsPlantMaterial(Material m) => Kind(m) != 0;

        // 0 not a plant, 1 bark, 2 leaves; cached per material (names and shader names allocate on every read)
        static readonly Dictionary<Material, int> kinds = new Dictionary<Material, int>();
        static int Kind(Material m)
        {
            if (!m) return 0;
            if (kinds.TryGetValue(m, out int k)) return k;
            string n = m.name;
            bool leaf = n.StartsWith("M_Leaf", System.StringComparison.Ordinal)
                || (m.shader && m.shader.name == "Sidney/Foliage" && !n.StartsWith("M_Flag", System.StringComparison.Ordinal));
            k = leaf ? 2 : n.Contains("Bark") ? 1 : 0;
            kinds[m] = k;
            return k;
        }

        /// <summary>Every material belongs to a plant and at least one is leaves (trees: bark + crown; shrubs and hedges:
        /// crown). Kit buildings (walls + one flower box), lamp baskets, planters, flower beds and cars fail this.</summary>
        public static bool IsPlantRenderer(Renderer r)
        {
            if (!(r is MeshRenderer)) return false;            // never skinned characters, particles, lines
            r.GetSharedMaterials(mats);                         // the fallback scan visits every renderer: no array per call
            if (mats.Count == 0) return false;
            bool leaf = false;
            for (int i = 0; i < mats.Count; i++)
            {
                if (!IsPlantMaterial(mats[i])) return false;
                leaf |= IsLeaf(mats[i]);
            }
            return leaf;
        }
        static readonly List<Material> mats = new List<Material>(8);

        /// <summary>The runtime fallback for scenes without markers: a plant renderer that is not part of a building.</summary>
        public static bool Qualifies(Renderer r) => r && IsPlantRenderer(r) && !UnderBuilding(r.transform);

        public static bool UnderBuilding(Transform t)
        {
            for (; t; t = t.parent)
            {
                string n = t.name;
                if (n.StartsWith("cozy_", System.StringComparison.Ordinal) || n.StartsWith("Buildings_", System.StringComparison.Ordinal)) return true;
                foreach (var b in BuildingRoots) if (n == b) return true;
            }
            return false;
        }

        static List<MeshRenderer> PlantRenderers(GameObject root)
        {
            var list = new List<MeshRenderer>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) if (IsPlantRenderer(r)) list.Add(r);
            return list;
        }

        /// <summary>Marks a tree / shrub / hedge root (build time). Only its plant renderers are listed, so a planter or
        /// a pot under the same root never fades. Returns null (and removes a stale marker) when it holds no foliage.</summary>
        public static SidFoliage Tag(GameObject root)
        {
            if (!root || UnderBuilding(root.transform)) return null;
            var list = PlantRenderers(root);
            var f = root.GetComponent<SidFoliage>();
            if (list.Count == 0)
            {
                if (f) { if (Application.isPlaying) Destroy(f); else DestroyImmediate(f); }
                return null;
            }
            if (!f) f = root.AddComponent<SidFoliage>();
            f.renderers = list.ToArray();
            return f;
        }
    }
}
