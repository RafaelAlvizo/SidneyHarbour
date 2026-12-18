using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Keeps the game light on the machine (v0.10):
    /// · townsfolk far from you are put to sleep (no animation, no pathfinding, not drawn) and wake as you approach;
    /// · small details (grass tufts, flower clumps, butterflies — layer 9) are culled beyond a short distance;
    /// · the sky reflection is refreshed every few seconds instead of every frame.
    /// The frame-rate cap and v-sync are applied by <see cref="SidGame.ApplySettings"/>.</summary>
    public class SidPerf : MonoBehaviour
    {
        public const int DetailLayer = 9;
        public float sleepBeyond = 110f, wakeWithin = 95f, detailDistance = 85f;
        readonly List<SidWalker> walkers = new List<SidWalker>();
        ReflectionProbe probe;
        float nextProbe, probeOvercast;
        int walkerCursor;
        Camera camSet;

        void Start()
        {
            walkers.AddRange(FindObjectsByType<SidWalker>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            probe = FindAnyObjectByType<ReflectionProbe>();
            if (probe && probe.mode == UnityEngine.Rendering.ReflectionProbeMode.Realtime)
            {
                probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.ViaScripting;
                probe.timeSlicingMode = UnityEngine.Rendering.ReflectionProbeTimeSlicingMode.IndividualFaces;
            }
        }

        void Update()
        {
            var cam = Camera.main;
            if (cam && cam != camSet)
            {
                camSet = cam;
                var d = cam.layerCullDistances; d[DetailLayer] = detailDistance;
                cam.layerCullDistances = d; cam.layerCullSpherical = true;
            }
            // the sky reflection (wet streets, puddles) also follows the weather's grey deck as it gathers and clears
            float overcast = SidWeather.I ? SidWeather.I.Overcast : 0;
            if (probe && (Time.unscaledTime > nextProbe || (Mathf.Abs(overcast - probeOvercast) > 0.08f && Time.unscaledTime > nextProbe - 3.5f)))
            { nextProbe = Time.unscaledTime + 4f; probeOvercast = overcast; probe.RenderProbe(); }
            var pl = SidPlayer.I;
            if (!pl || walkers.Count == 0) return;
            // in a room below town or up on a roof the street around the building still matters: measure flat distance
            var p = cam && !pl.InInterior ? cam.transform.position : pl.transform.position;
            p.y = 0;
            // Spread activation and NavMesh/Animator wake-up work over several frames.
            int changes = 0;
            int count = Mathf.Min(8, walkers.Count);
            for (int i = 0; i < count; i++)
            {
                var w = walkers[walkerCursor];
                if (++walkerCursor == walkers.Count) walkerCursor = 0;
                if (!w || !w.Booted && w.gameObject.activeSelf) continue;           // let everyone boot onto the navmesh first
                var q = w.transform.position; q.y = 0;
                float d2 = (q - p).sqrMagnitude;
                bool awake = w.gameObject.activeSelf;
                if (changes >= 2) continue;
                // Let the walker reach the pavement before suspending its agent.
                if (awake && d2 > sleepBeyond * sleepBeyond && !SidSignal.OnCrosswalk(w.transform.position))
                { w.gameObject.SetActive(false); changes++; }
                else if (!awake && d2 < wakeWithin * wakeWithin) { w.gameObject.SetActive(true); changes++; }
            }
        }
    }
}
