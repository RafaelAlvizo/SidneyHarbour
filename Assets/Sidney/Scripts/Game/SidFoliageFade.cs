using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Only foliage immediately touching the lens is clipped by its shader.
    /// Walking beside a crown never disables the whole tree, its trunk, or its shadows.</summary>
    [DefaultExecutionOrder(1000)]
    public class SidFoliageFade : MonoBehaviour
    {
        static readonly int Clip = Shader.PropertyToID("_SidneyFoliageClip");
        readonly HashSet<Renderer> scanned = new HashSet<Renderer>();
        readonly List<Renderer> stale = new List<Renderer>();
        MaterialPropertyBlock block;
        float rescan;
        static SidFoliageFade inst;
        public static IReadOnlyCollection<Renderer> Hidden => System.Array.Empty<Renderer>();
        public static int Candidates => inst ? inst.scanned.Count : 0;
        public static bool UsingMarkers { get; private set; }
        public static bool IsCandidate(Renderer r) => inst && r && inst.scanned.Contains(r);
        public static void Rescan() { if (inst) inst.rescan = 0; }

        void OnEnable() { inst = this; block = new MaterialPropertyBlock(); rescan = 0; }
        void Flag(Renderer r, float value)
        {
            if (!r) return;
            r.GetPropertyBlock(block); block.SetFloat(Clip, value); r.SetPropertyBlock(block);
        }
        void OnDisable() => ClearPlants();
        /// <summary>Clear per-renderer lens clipping when this camera is disabled.</summary>
        public void ClearPlants()
        {
            foreach (var r in scanned) Flag(r, 0);
            scanned.Clear();
            if (inst == this) { inst = null; UsingMarkers = false; }
        }
        /// <summary>Refresh marked plants on the main thread, also used by the editor preview.</summary>
        public void RefreshPlants()
        {
            inst = this;
            if (block == null) block = new MaterialPropertyBlock();
            rescan = 120; Scan();
        }
        void Scan()
        {
            var next = new HashSet<Renderer>();
            void Add(Renderer r)
            {
                if (!r || !r.gameObject.activeInHierarchy || !SidFoliage.Qualifies(r)) return;
                if (r.bounds.size.x >= 30 || r.bounds.size.z >= 30) return;
                if (next.Add(r)) Flag(r, 1);
            }
            var markers = FindObjectsByType<SidFoliage>(FindObjectsSortMode.None);
            UsingMarkers = markers.Length > 0;
            if (UsingMarkers) foreach (var m in markers) foreach (var r in m.Renderers) Add(r);
            else foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) Add(r);
            stale.Clear();
            foreach (var r in scanned) if (!next.Contains(r)) stale.Add(r);
            foreach (var r in stale) Flag(r, 0);
            scanned.Clear(); foreach (var r in next) scanned.Add(r);
        }
        void LateUpdate()
        {
            if ((rescan -= Time.unscaledDeltaTime) <= 0) RefreshPlants();
        }
    }
}
