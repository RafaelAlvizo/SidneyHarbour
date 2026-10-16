using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>Tree crowns have no colliders (you walk under them), so the follow camera can end
    /// up inside one.  Any leafy renderer close to the camera is switched to shadows-only so the
    /// view stays clear while the tree still casts its shade.</summary>
    [DefaultExecutionOrder(1000)]
    public class SidFoliageFade : MonoBehaviour
    {
        readonly List<Renderer> leafy = new List<Renderer>();
        readonly HashSet<Renderer> hidden = new HashSet<Renderer>();
        float rescan;

        void Scan()
        {
            leafy.Clear();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                if (r is ParticleSystemRenderer || r is SkinnedMeshRenderer) continue;
                foreach (var m in r.sharedMaterials)
                    if (m && (m.name.Contains("Leaf") || m.shader.name == "Sidney/Foliage")) { leafy.Add(r); break; }
            }
        }

        void LateUpdate()
        {
            if ((rescan -= Time.unscaledDeltaTime) <= 0) { rescan = 120; Scan(); }      // a full scene scan is a hitch: rarely
            Vector3 p = transform.position;
            if (Time.frameCount % 3 != 0) return;        // three times a second at 60 fps is plenty
            foreach (var r in leafy)
            {
                if (!r) continue;
                var b = r.bounds; b.Expand(0.8f);
                bool near = b.Contains(p) && (b.size.x < 30 && b.size.z < 30);   // never the big batched hill forests
                if (near && !hidden.Contains(r)) { r.shadowCastingMode = ShadowCastingMode.ShadowsOnly; hidden.Add(r); }
                else if (!near && hidden.Remove(r)) r.shadowCastingMode = ShadowCastingMode.On;
            }
        }
    }
}
