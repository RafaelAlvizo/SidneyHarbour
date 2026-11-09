using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>Dollhouse cut-away for whichever home the camera looks into (the cottage or a plot house), from
    /// its SidInteriorLayout: the ceiling (and anything hung from it) goes, and each wall that stands between the
    /// camera and what you are looking at turns into shadow only - it stays in the lighting, so sunlight never
    /// jumps about as you orbit, but you see through it.  Partitions work the same way (camera and focus on
    /// opposite sides = hide).  What hangs on a wall goes with it: the chore board and the light switches are wall
    /// renderers of the layout, and the pictures and other wall-mounted pieces you decorate with are hidden when the
    /// camera is behind the wall they hang on (Hides; SidRoomView keeps them hidden too).  Everything is put back when
    /// the cut-away ends or the home changes.</summary>
    public static class SidDecorCutaway
    {
        struct Saved { public Renderer r; public ShadowCastingMode mode; public bool enabled; public Bounds bounds; public Vector3 n; public bool hidden; }
        static SidHomeContext home;
        static readonly List<Saved> walls = new List<Saved>();
        static readonly List<Saved> ceilings = new List<Saved>();
        // the home's wall-mounted pieces (rescanned now and then: decorating adds, moves and stores them)
        static readonly List<SidFurniture> decor = new List<SidFurniture>();
        static readonly HashSet<SidFurniture> hiddenDecor = new HashSet<SidFurniture>();
        static readonly List<Renderer> scratch = new List<Renderer>();
        static float nextScan;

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
            if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 0.25f; Scan(); }
            var held = SidDecor.Held;
            for (int i = 0; i < decor.Count; i++)
            {
                var f = decor[i]; if (!f) continue;
                bool was = hiddenDecor.Contains(f), hide = was;
                if (f == held || f.mount != "wall") hide = false;
                else
                {
                    // the piece's own wall plane: it faces into the room (front +z), its pivot just off the wall
                    var n = f.transform.forward; n.y = 0;
                    if (n.sqrMagnitude > 0.01f)
                    {
                        n.Normalize();
                        var c = f.transform.position;
                        float a = Vector3.Dot(focus - c, n), b = Vector3.Dot(camPos - c, n);
                        if (Mathf.Abs(a) > 0.18f && Mathf.Abs(b) > 0.18f) hide = a * b < 0;
                    }
                }
                if (hide != was) Draw(f, hide);
            }
        }

        /// <summary>A wall-mounted piece the cut-away is hiding with its wall.</summary>
        public static bool Hides(SidFurniture f) => f && hiddenDecor.Contains(f);

        static void Scan()
        {
            decor.Clear();
            if (home != null && home.furnitureRoot) home.furnitureRoot.GetComponentsInChildren(true, decor);
            decor.RemoveAll(f => !f || f.home != null && f.home != home);
            // stored, moved off the wall or gone: drawn again
            foreach (var f in new List<SidFurniture>(hiddenDecor)) if (!f || f.mount != "wall" || !decor.Contains(f)) Draw(f, false);
        }

        static void Draw(SidFurniture f, bool hide)
        {
            if (hide) hiddenDecor.Add(f); else hiddenDecor.Remove(f);
            if (!f) return;
            bool off = hide || SidRoomView.Hidden(f.transform.position);     // a picture in another room stays hidden
            f.GetComponentsInChildren(true, scratch);
            foreach (var r in scratch) if (r && r.forceRenderingOff != off) r.forceRenderingOff = off;
            scratch.Clear();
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
            foreach (var f in new List<SidFurniture>(hiddenDecor)) Draw(f, false);
            ceilings.Clear(); walls.Clear(); decor.Clear(); hiddenDecor.Clear(); home = null; nextScan = 0;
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
