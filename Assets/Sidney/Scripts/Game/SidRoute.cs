using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>Directions to a place you picked on the phone map, like a maps app: on foot the path follows the
    /// town navmesh (the one the neighbours walk on), in a car or a taxi it follows the streets.  The HUD draws what's
    /// left of it on the minimap, reads out the next turn, and re-plans when you wander off or change how you travel.
    /// It ends when you arrive or when you end it on the phone map.</summary>
    public static class SidRoute
    {
        public enum Mode { Walk, Drive }

        /// <summary>A planned way from A to B (world points on the ground).</summary>
        public sealed class Plan
        {
            public List<Vector3> points = new List<Vector3>();
            public Mode mode;
            public float Length { get { float l = 0; for (int i = 1; i < points.Count; i++) l += Flat(points[i] - points[i - 1]).magnitude; return l; } }
        }

        public static Vector3? Destination { get; private set; }
        public static string Label { get; private set; }
        public static bool Active => Destination.HasValue;
        /// <summary>The current plan, trimmed to start where you are (null with no route).</summary>
        public static Plan Current { get; private set; }
        /// <summary>Counts every change to <see cref="Current"/> so the lines know when to redraw.</summary>
        public static int Version { get; private set; }
        /// <summary>What's left of the route, measured along it.</summary>
        public static float Remaining { get; private set; }

        static Plan full;
        static float checkT;

        // ------------------------------------------------------------ starting and ending
        public static void Start(Vector3 to, string label)
        {
            Destination = to; Label = string.IsNullOrEmpty(label) ? "Your marker" : label;
            full = null; Current = null; checkT = 0;
            Replan();
        }
        public static void End()
        {
            Destination = null; Label = null; full = null; Current = null; Remaining = 0; Version++;
        }

        // ------------------------------------------------------------ planning
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        /// <summary>Where a route starts: you, or the door of the shop you're inside.</summary>
        public static Vector3 From()
        {
            if (SidRoom.Current)
            {
                var st = SidStore.All.FirstOrDefault(x => x && x.room == SidRoom.Current);
                if (st) return st.DoorPosition;
            }
            return SidPlayer.I ? SidPlayer.I.transform.position : Vector3.zero;
        }
        /// <summary>How you're getting there right now.</summary>
        public static Mode HowNow() => SidVehicle.Inside || SidTaxi.Riding || SidTaxi.Coming || SidTaxi.Waiting ? Mode.Drive : Mode.Walk;

        public static Plan Make(Vector3 from, Vector3 to, Mode mode)
        {
            var plan = mode == Mode.Drive ? Streets(from, to) : Walk(from, to);
            if (plan == null || plan.points.Count < 2) plan = new Plan { mode = mode, points = { from, to } };
            return plan;
        }

        /// <summary>On foot: the navmesh path, finishing in a straight line if the place itself is off the walkable
        /// ground (the water, a roof), or along the streets if the navmesh can't join the two at all.</summary>
        static Plan Walk(Vector3 from, Vector3 to)
        {
            SidNavMesh.Ensure();
            if (!NavMesh.SamplePosition(from, out var a, 6, NavMesh.AllAreas) || !NavMesh.SamplePosition(to, out var b, 30, NavMesh.AllAreas))
                return Streets(from, to);
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) || path.status == NavMeshPathStatus.PathInvalid || path.corners.Length < 2)
                return Streets(from, to);
            var plan = new Plan { mode = Mode.Walk };
            plan.points.Add(from);
            plan.points.AddRange(path.corners);
            if (path.status == NavMeshPathStatus.PathPartial) { var tail = Streets(path.corners[path.corners.Length - 1], to); if (tail != null) plan.points.AddRange(tail.points.Skip(1)); }
            if (Flat(plan.points[plan.points.Count - 1] - to).magnitude > 1.5f) plan.points.Add(to);
            return plan;
        }

        /// <summary>Along the street network the cars use (shortest way through the junctions).</summary>
        static Plan Streets(Vector3 from, Vector3 to)
        {
            if (!SidCozyData.Load() || SidCozyData.Edges.Count == 0) return null;
            var (sa, sb, sp) = NearestEdge(from); var (ea, eb, ep) = NearestEdge(to);
            if (sa == null || ea == null) return null;
            var plan = new Plan { mode = Mode.Drive };
            plan.points.Add(from); plan.points.Add(sp);
            bool sameEdge = (sa == ea && sb == eb) || (sa == eb && sb == ea);
            if (!sameEdge)
            {
                // Dijkstra from the start projection (through either end of its street) to either end of the last street
                var dist = new Dictionary<string, float>(); var prev = new Dictionary<string, string>();
                var open = new List<string>();
                void Seed(string n, float d) { if (!dist.TryGetValue(n, out var o) || d < o) { dist[n] = d; prev[n] = null; if (!open.Contains(n)) open.Add(n); } }
                Seed(sa, Flat(SidCozyData.Nodes[sa] - sp).magnitude); Seed(sb, Flat(SidCozyData.Nodes[sb] - sp).magnitude);
                var adj = Adjacency();
                while (open.Count > 0)
                {
                    var cur = open.OrderBy(n => dist[n]).First(); open.Remove(cur);
                    if (!adj.TryGetValue(cur, out var nbs)) continue;
                    foreach (var nb in nbs)
                    {
                        float nd = dist[cur] + Flat(SidCozyData.Nodes[nb] - SidCozyData.Nodes[cur]).magnitude;
                        if (!dist.TryGetValue(nb, out var old) || nd < old) { dist[nb] = nd; prev[nb] = cur; if (!open.Contains(nb)) open.Add(nb); }
                    }
                }
                float ToEnd(string n) => dist.TryGetValue(n, out var d) ? d + Flat(SidCozyData.Nodes[n] - ep).magnitude : float.MaxValue;
                var last = ToEnd(ea) <= ToEnd(eb) ? ea : eb;
                if (!dist.ContainsKey(last)) return null;
                var chain = new List<Vector3>();
                for (var n = last; n != null; n = prev[n]) chain.Add(SidCozyData.Nodes[n]);
                chain.Reverse();
                plan.points.AddRange(chain);
            }
            plan.points.Add(ep); plan.points.Add(to);
            return plan;
        }
        static Dictionary<string, List<string>> adjacency;
        static Dictionary<string, List<string>> Adjacency()
        {
            if (adjacency != null) return adjacency;
            adjacency = new Dictionary<string, List<string>>();
            foreach (var (a, b) in SidCozyData.Edges)
            {
                if (!SidCozyData.Nodes.ContainsKey(a) || !SidCozyData.Nodes.ContainsKey(b)) continue;
                if (!adjacency.ContainsKey(a)) adjacency[a] = new List<string>();
                if (!adjacency.ContainsKey(b)) adjacency[b] = new List<string>();
                if (!adjacency[a].Contains(b)) adjacency[a].Add(b);
                if (!adjacency[b].Contains(a)) adjacency[b].Add(a);
            }
            return adjacency;
        }
        static (string a, string b, Vector3 at) NearestEdge(Vector3 p)
        {
            string ba = null, bb = null; Vector3 at = p; float best = float.MaxValue; p = Flat(p);
            foreach (var (x, y) in SidCozyData.Edges)
            {
                if (!SidCozyData.Nodes.TryGetValue(x, out var pa) || !SidCozyData.Nodes.TryGetValue(y, out var pb)) continue;
                var q = Closest(pa, pb, p); float d = (q - p).magnitude;
                if (d < best) { best = d; ba = x; bb = y; at = q; }
            }
            return (ba, bb, at);
        }
        static Vector3 Closest(Vector3 a, Vector3 b, Vector3 p)
        {
            a = Flat(a); b = Flat(b); var d = b - a; float len2 = d.sqrMagnitude;
            return len2 < 1e-4f ? a : a + d * Mathf.Clamp01(Vector3.Dot(Flat(p) - a, d) / len2);
        }

        static void Replan()
        {
            if (!Destination.HasValue) return;
            full = Make(From(), Destination.Value, HowNow());
            Trim(From());
        }

        /// <summary>Cut the part you've already done off the front of the plan.</summary>
        static void Trim(Vector3 at)
        {
            if (full == null) return;
            int seg = 0; Vector3 on = full.points[0]; float best = float.MaxValue;
            for (int i = 1; i < full.points.Count; i++)
            {
                var q = Closest(full.points[i - 1], full.points[i], at); float d = Flat(q - at).magnitude;
                if (d < best - 0.01f) { best = d; seg = i; on = q; }
            }
            var left = new Plan { mode = full.mode };
            left.points.Add(Flat(at));
            if (Flat(on - at).magnitude > 1) left.points.Add(on);
            for (int i = seg; i < full.points.Count; i++) left.points.Add(full.points[i]);
            Current = left; Remaining = left.Length; Version++;
            offRoute = best;
        }
        static float offRoute;

        // ------------------------------------------------------------ following
        /// <summary>Called by the HUD each frame: keeps the route trimmed to you, re-plans when you leave it or
        /// change how you travel, and ends it when you get there.</summary>
        public static void Tick()
        {
            if (!Active || !SidPlayer.I) return;
            if (SidRoom.Current) return;                 // inside a shop: the route waits at its door
            var at = SidPlayer.I.transform.position;
            var dest = Destination.Value;
            var end = full != null && full.points.Count > 0 ? full.points[full.points.Count - 1] : dest;
            if (Flat(at - dest).magnitude < 9 || (full != null && full.mode == Mode.Walk && Flat(at - end).magnitude < 4))
            {
                if (!SidTutorial.Active) SidHUD.I?.Toast("You've arrived at " + Label + ".", SidUI.Sage, 3);      // (on the tour Summer says so)
                End(); return;
            }
            Trim(at);
            checkT += Time.unscaledDeltaTime;
            if (checkT < 1f) return;
            checkT = 0;
            var mode = HowNow();
            if (full == null || mode != full.mode || offRoute > (mode == Mode.Drive ? 22 : 12)) Replan();
        }

        // ------------------------------------------------------------ instructions
        /// <summary>The next thing to do, maps-app style: "Turn left in 40 m onto First St", "Continue for 120 m",
        /// "Morning Tide Coffee House in 30 m, on your right".</summary>
        public static string NextStep(float facing)
        {
            var plan = Current; if (plan == null || plan.points.Count < 2) return null;
            var pts = plan.points; float along = 0;
            for (int i = 1; i < pts.Count - 1; i++)
            {
                var into = Flat(pts[i] - pts[i - 1]); var outOf = Flat(pts[i + 1] - pts[i]);
                along += into.magnitude;
                if (into.magnitude < 0.5f || outOf.magnitude < (plan.mode == Mode.Walk ? 8 : 15)) continue;
                if (i == 1 && into.magnitude < 6) continue;      // just the step back onto the route, not a turn
                float turn = Vector3.SignedAngle(into, outOf, Vector3.up);       // + = right
                if (Mathf.Abs(turn) < 40) continue;
                if (along > 70) break;                                            // nothing to do for a while
                string way = Mathf.Abs(turn) > 135 ? "Turn around" : (Mathf.Abs(turn) > 100 ? "Turn sharp " : "Turn ") + (turn > 0 ? "right" : "left");
                string onto = SidMapMarkers.StreetAt(pts[i] + outOf.normalized * Mathf.Min(14, outOf.magnitude * 0.5f));
                return (along < 6 ? way + " now" : way + " in " + SidMapMarkers.Distance(along)) + (onto != null ? " onto " + onto : "");
            }
            if (Remaining < 45)
            {
                float rel = Mathf.DeltaAngle(facing, SidMapMarkers.Bearing(pts[0], pts[pts.Count - 1]));
                string side = Mathf.Abs(rel) < 35 ? "ahead" : Mathf.Abs(rel) > 145 ? "behind you" : rel > 0 ? "on your right" : "on your left";
                return Label + " " + side + " · " + SidMapMarkers.Distance(Remaining);
            }
            var heading = SidMapMarkers.Heading(SidMapMarkers.Bearing(pts[0], pts[Mathf.Min(2, pts.Count - 1)]));
            string on = SidMapMarkers.StreetAt(pts[0]);
            return "Head " + heading + (on != null ? " on " + on : "") + " for " + SidMapMarkers.Distance(Mathf.Max(along, Mathf.Min(Remaining, 70)));
        }

        /// <summary>"350 m · about 2 min on foot".</summary>
        public static string Summary(float metres, Mode mode)
        {
            float speed = mode == Mode.Drive ? 8.5f : 3.6f;
            int min = Mathf.Max(1, Mathf.RoundToInt(metres / speed / 60f));
            return SidMapMarkers.Distance(metres) + " · about " + min + " min " + (mode == Mode.Drive ? "by car" : "on foot");
        }
    }
}
