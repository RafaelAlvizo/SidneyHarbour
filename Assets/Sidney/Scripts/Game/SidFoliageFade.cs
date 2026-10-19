using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>Tree crowns have no colliders (you walk under them), so the follow camera can end
    /// up inside one.  Any foliage renderer close to the camera is switched to shadows-only so the
    /// view stays clear while the tree still casts its shade.
    /// Update 2.0: only renderers listed by a <see cref="SidFoliage"/> marker count (or, in a scene built
    /// before the markers, ones that pass <see cref="SidFoliage.Qualifies"/>). It used to take anything with a
    /// "Leaf" material, which made every storybook building (one renderer with an M_LeafBlob flower box)
    /// disappear whenever the camera came within 0.8 m of its bounds.</summary>
    [DefaultExecutionOrder(1000)]
    public class SidFoliageFade : MonoBehaviour
    {
        struct Leafy { public Renderer r; public Bounds b; }
        readonly List<Leafy> leafy = new List<Leafy>();
        readonly Dictionary<Renderer, ShadowCastingMode> hidden = new Dictionary<Renderer, ShadowCastingMode>();   // value: the mode to restore
        readonly HashSet<Renderer> scanned = new HashSet<Renderer>();
        readonly List<Renderer> stale = new List<Renderer>();
        float rescan;
        static SidFoliageFade inst;

        /// <summary>Renderers the fade currently holds shadows-only (tests: must only ever be foliage).</summary>
        public static IReadOnlyCollection<Renderer> Hidden => inst ? (IReadOnlyCollection<Renderer>)inst.hidden.Keys : System.Array.Empty<Renderer>();
        public static int Candidates => inst ? inst.leafy.Count : 0;
        /// <summary>True when the scene carries build-time markers; false = the strict material fallback.</summary>
        public static bool UsingMarkers { get; private set; }
        /// <summary>Is this renderer one the fade may hide?</summary>
        public static bool IsCandidate(Renderer r) => inst && r && inst.scanned.Contains(r);
        /// <summary>Rescan on the next frame (after something spawned or moved foliage).</summary>
        public static void Rescan() { if (inst) inst.rescan = 0; }

        void OnEnable() { inst = this; rescan = 0; }
        void OnDisable() { RestoreAll(); if (inst == this) inst = null; }

        void Add(Renderer r)
        {
            if (!r || r is SkinnedMeshRenderer || !r.gameObject.activeInHierarchy) return;
            var b = r.bounds;
            if (b.size.x >= 30 || b.size.z >= 30) return;        // never the big batched hill forests
            if (!scanned.Add(r)) return;
            // tree crowns clear well before the lens reaches them; hedges and shrubs only once it is nearly inside, so
            // they do not blink out beside a first-person walk along a garden
            // per-side margins (Bounds.Expand grows the size, so twice the margin); a low plant still clears the near-plane
            // corners (~0.28 m out at 52 degrees) before the lens reaches its crown
            float margin = b.size.y < 2.5f ? 0.3f : 0.8f;
            b.Expand(2f * margin);
            leafy.Add(new Leafy { r = r, b = b });
        }

        void Scan()
        {
            leafy.Clear(); scanned.Clear();
            var markers = FindObjectsByType<SidFoliage>(FindObjectsSortMode.None);
            UsingMarkers = markers.Length > 0;
            if (UsingMarkers)
                foreach (var m in markers) foreach (var r in m.Renderers) Add(r);
            else
                foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) if (SidFoliage.Qualifies(r)) Add(r);
            // anything we hid that is no longer a candidate (unloaded room, destroyed, re-tagged) gets its shadows back
            stale.Clear();
            foreach (var r in hidden.Keys) if (!scanned.Contains(r)) stale.Add(r);
            foreach (var r in stale) { if (r) r.shadowCastingMode = hidden[r]; hidden.Remove(r); }
        }

        void RestoreAll()
        {
            foreach (var kv in hidden) if (kv.Key) kv.Key.shadowCastingMode = kv.Value;
            hidden.Clear();
        }

        void LateUpdate()
        {
            if ((rescan -= Time.unscaledDeltaTime) <= 0) { rescan = 120; Scan(); }      // a full scene scan is a hitch: rarely
            if (Time.frameCount % 3 != 0) return;        // three times a second at 60 fps is plenty
            Vector3 p = transform.position;
            for (int i = 0; i < leafy.Count; i++)
            {
                var r = leafy[i].r;
                if (!r) continue;
                bool near = leafy[i].b.Contains(p);
                if (near) { if (!hidden.ContainsKey(r)) { hidden.Add(r, r.shadowCastingMode); r.shadowCastingMode = ShadowCastingMode.ShadowsOnly; } }
                else if (hidden.TryGetValue(r, out var was)) { hidden.Remove(r); r.shadowCastingMode = was; }
            }
        }
    }
}
