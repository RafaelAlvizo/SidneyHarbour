using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>Dollhouse cut-away for whichever home the camera looks into (the cottage or a plot house), from
    /// its SidInteriorLayout: the ceiling (and anything hung from it) goes, and each wall that stands between the
    /// camera and what you are looking at turns into shadow only - it stays in the lighting, so sunlight never
    /// jumps about as you orbit, but you see through it.  Partitions work the same way (camera and focus on
    /// opposite sides = hide).  Everything is put back when the cut-away ends or the home changes.</summary>
    public static class SidDecorCutaway
    {
        struct Saved { public Renderer r; public ShadowCastingMode mode; public bool enabled; public Bounds bounds; public Vector3 n; public bool hidden; }
        static SidHomeContext home;
        static readonly List<Saved> walls = new List<Saved>();
        static readonly List<Saved> ceilings = new List<Saved>();

        public static SidHomeContext Current => home;

        /// <summary>Cut away `h` for a camera at camPos looking at focus (both world); null puts everything back.</summary>
        public static void Apply(SidHomeContext h, Vector3 camPos, Vector3 focus)
        {
            if (h != null && (!h.layout || !h.frame)) h = null;
            if (h != home) { Restore(); if (h != null) Capture(h); home = h; }
            if (home == null) return;
            for (int i = 0; i < ceilings.Count; i++) { var s = ceilings[i]; if (s.r && s.r.enabled) s.r.enabled = false; }
            for (int i = 0; i < walls.Count; i++)
            {
                var s = walls[i]; if (!s.r) continue;
                // Use a fixed wall plane. ClosestPoint moves with the focus and can make its
                // measured side jump to zero while the camera crosses the wall bounds.
                var c = s.bounds.center;
                float a = Vector3.Dot(focus - c, s.n), b = Vector3.Dot(camPos - c, s.n);
                bool hide = s.hidden;
                if (Mathf.Abs(a) > 0.18f && Mathf.Abs(b) > 0.18f) hide = a * b < 0;
                if (hide == s.hidden) continue;
                s.hidden = hide; walls[i] = s;
                if (s.mode == ShadowCastingMode.Off) s.r.enabled = !hide && s.enabled;
                else s.r.shadowCastingMode = hide ? ShadowCastingMode.ShadowsOnly : s.mode;
            }
        }

        /// <summary>A point on a wall or ceiling the cut-away has made see-through (SidPlayerNames: a name behind
        /// a wall you can see through stays up).</summary>
        public static bool SeesThrough(Vector3 point)
        {
            if (home == null) return false;
            for (int i = 0; i < ceilings.Count; i++) if (ceilings[i].r && ceilings[i].bounds.SqrDistance(point) < .01f) return true;
            for (int i = 0; i < walls.Count; i++) if (walls[i].r && walls[i].hidden && walls[i].bounds.SqrDistance(point) < .01f) return true;
            return false;
        }

        public static void Restore()
        {
            foreach (var s in ceilings) if (s.r) s.r.enabled = s.enabled;
            foreach (var s in walls) if (s.r) { s.r.enabled = s.enabled; s.r.shadowCastingMode = s.mode; }
            ceilings.Clear(); walls.Clear(); home = null;
        }

        static void Capture(SidHomeContext h)
        {
            var L = h.layout;
            foreach (var r in L.ceilingRenderers) if (r) ceilings.Add(new Saved { r = r, enabled = r.enabled, mode = r.shadowCastingMode, bounds = r.bounds });
            for (int i = 0; i < L.wallRenderers.Count; i++)
            {
                var r = L.wallRenderers[i]; if (!r) continue;
                var n = i < L.wallRendererInward.Count ? h.frame.TransformDirection(L.wallRendererInward[i]) : Vector3.zero;
                if (n.sqrMagnitude < 0.01f) continue;
                walls.Add(new Saved { r = r, enabled = r.enabled, mode = r.shadowCastingMode, bounds = r.bounds, n = n.normalized });
            }
        }
    }
}
