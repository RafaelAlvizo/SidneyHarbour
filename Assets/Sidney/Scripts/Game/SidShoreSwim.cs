using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>"Go to Shore" (SH-053): the HUD's button while you swim.  It finds the nearest place you can climb out,
    /// swims you there and climbs out, with the swimming the game already has (SidPlayer.Swim moves the body, so the
    /// stroke, the speed, the sounds and what friends see online are the same as swimming there yourself).
    ///
    /// Nearest means nearest by water: the sea round the swimmer is searched outwards, a step at a time, over the
    /// water the swimmer can really be in (SidPlayer.WaterAccessible, and room for the body: no hull, no quay wall),
    /// so the way never leads through a pier, a moored boat or a spit of land.  Where that water meets something, the
    /// game's own climbing rule says whether it is a ledge you can get onto (SidPlayer.ClimbSpot: a level place just
    /// above the water, inside the town, with a way on from it), and it has to be land: a boat's deck does not count.
    /// The first such place the search reaches is the nearest; the way back to the swimmer is the route.  The search is spread over a few frames, so a swimmer far
    /// out never stalls the game.
    ///
    /// A moved key, a click somewhere else or the button again gives the controls back at once.  If the way is shut
    /// after all (a boat came in), it looks again from where the swimmer is, a few times, and then says so.</summary>
    public sealed class SidShoreSwim
    {
        readonly SidPlayer pl;
        public SidShoreSwim(SidPlayer player) { pl = player; }

        /// <summary>Looking for the shore, or on the way there.</summary>
        public bool Active { get; private set; }
        /// <summary>The route being swum (tests): the points still ahead end at the ledge's foot.</summary>
        public IReadOnlyList<Vector3> Path => path;
        /// <summary>Where the swimmer will stand once out (tests).</summary>
        public Vector3 Landing { get; private set; }
        public bool Searching => Active && !found;

        const float Cell = 1.1f;                 // the search's step, metres
        const int MaxCells = 90000;              // (about 330 m of open water each way: more than the harbour has)
        const float FrameBudget = 0.004f;        // seconds of searching a frame

        static readonly Vector2Int[] Dirs =
        {
            new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
            new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1),
        };

        // the search (Dijkstra over a grid centred on where it began)
        Vector3 origin; float sea;
        readonly Dictionary<Vector2Int, float> cost = new Dictionary<Vector2Int, float>();
        readonly Dictionary<Vector2Int, Vector2Int> from = new Dictionary<Vector2Int, Vector2Int>();
        readonly Dictionary<Vector2Int, bool> wet = new Dictionary<Vector2Int, bool>();
        readonly List<(float cost, Vector2Int cell)> heap = new List<(float, Vector2Int)>();
        readonly HashSet<Vector2Int> done = new HashSet<Vector2Int>();
        // ledges that turned out not to work this time (the climb kept failing): not tried again
        readonly List<Vector3> refused = new List<Vector3>();
        // the route
        readonly List<Vector3> path = new List<Vector3>();
        bool found; int index; Vector3 ledgeDir;
        float stallAt, climbSince; Vector3 stallFrom; int retries;

        /// <summary>Start (the button).  False when there is nothing to do (not swimming).</summary>
        public bool Begin()
        {
            if (!pl || !pl.Swimming) return false;
            retries = 0; refused.Clear();
            Search();
            pl.Click.Stop();
            return true;
        }

        /// <summary>Give the controls back (a key, a click, out of the water).</summary>
        public void Cancel()
        {
            Active = found = false;
            path.Clear(); heap.Clear(); cost.Clear(); from.Clear(); wet.Clear(); done.Clear();
        }

        void Search()
        {
            Cancel();
            Active = true;
            sea = SidWorld.I ? SidWorld.I.seaY : -1.7f;
            origin = pl.transform.position; origin.y = sea - SidPlayer.SwimDepth;
            cost[Vector2Int.zero] = 0; wet[Vector2Int.zero] = true;
            Push(0, Vector2Int.zero);
        }

        Vector3 At(Vector2Int c) => new Vector3(origin.x + c.x * Cell, origin.y, origin.z + c.y * Cell);

        bool Wet(Vector2Int c)
        {
            if (wet.TryGetValue(c, out bool w)) return w;
            var p = At(c);
            w = pl.WaterAccessible(p, sea) && pl.Navigation.Clear(p);
            wet[c] = w;
            return w;
        }

        // ------------------------------------------------------------ a small binary heap
        void Push(float c, Vector2Int cell)
        {
            heap.Add((c, cell));
            int i = heap.Count - 1;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (heap[parent].cost <= heap[i].cost) break;
                (heap[parent], heap[i]) = (heap[i], heap[parent]); i = parent;
            }
        }
        (float cost, Vector2Int cell) Pop()
        {
            var top = heap[0];
            int last = heap.Count - 1;
            heap[0] = heap[last]; heap.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int a = 2 * i + 1, b = a + 1, best = i;
                if (a < heap.Count && heap[a].cost < heap[best].cost) best = a;
                if (b < heap.Count && heap[b].cost < heap[best].cost) best = b;
                if (best == i) break;
                (heap[best], heap[i]) = (heap[i], heap[best]); i = best;
            }
            return top;
        }

        /// <summary>A stretch of searching (a few milliseconds).  True once it is over: found, or nowhere to go.</summary>
        bool SearchStep()
        {
            float until = Time.realtimeSinceStartup + FrameBudget;
            while (heap.Count > 0)
            {
                var (c, cell) = Pop();
                if (!done.Add(cell)) continue;
                var here = At(cell);
                for (int d = 0; d < Dirs.Length; d++)
                {
                    var next = cell + Dirs[d];
                    float step = d < 4 ? Cell : Cell * 1.41421f;
                    if (Wet(next))
                    {
                        // (never cutting a corner between two things that are not water)
                        if (d >= 4 && (!Wet(new Vector2Int(next.x, cell.y)) || !Wet(new Vector2Int(cell.x, next.y)))) continue;
                        float nc = c + step;
                        if (cost.TryGetValue(next, out float old) && old <= nc) continue;
                        cost[next] = nc; from[next] = cell; Push(nc, next);
                    }
                    else if (Ledge(here, new Vector3(Dirs[d].x, 0, Dirs[d].y).normalized, step, out var foot, out var feet))
                    {
                        Route(cell, foot, feet);
                        return true;
                    }
                }
                if (done.Count > MaxCells) { heap.Clear(); break; }
                if (Time.realtimeSinceStartup > until) return false;
            }
            return true;
        }

        /// <summary>Something that is not water lies this way: is it a ledge?  Tried from here and from each short
        /// step towards it, as a swimmer would come up to it.</summary>
        bool Ledge(Vector3 here, Vector3 dir, float reach, out Vector3 foot, out Vector3 feet)
        {
            foot = here; feet = here;
            for (float along = 0; along <= reach; along += 0.3f)
            {
                var p = here + dir * along;
                if (along > 0 && !(pl.WaterAccessible(p, sea) && pl.Navigation.Clear(p))) break;
                if (!pl.ClimbSpot(p, dir, sea, out feet)) continue;
                // the shore, not a deck: a boat can be climbed onto as well, but it bobs, sails off, and is not land
                if (pl.Navigation.BoatBelow(feet) || !pl.Navigation.DryLandAbove(feet, sea)) continue;
                bool bad = false;
                foreach (var r in refused) if ((r - feet).sqrMagnitude < 1f) { bad = true; break; }
                if (bad) continue;
                foot = p; ledgeDir = dir;
                return true;
            }
            return false;
        }

        /// <summary>The way from the swimmer to the foot of the ledge: the search's steps, straightened wherever the
        /// water between two of them is open.</summary>
        void Route(Vector2Int last, Vector3 foot, Vector3 feet)
        {
            var cells = new List<Vector3>();
            for (var c = last; ; c = from[c]) { cells.Add(At(c)); if (!from.ContainsKey(c)) break; }
            cells.Reverse();
            if ((foot - cells[cells.Count - 1]).sqrMagnitude > 0.01f) cells.Add(foot);
            path.Clear();
            int i = 0;
            while (i < cells.Count - 1)
            {
                int next = i + 1;
                for (int k = Mathf.Min(cells.Count - 1, i + 40); k > i + 1; k--) if (Open(cells[i], cells[k])) { next = k; break; }
                path.Add(cells[next]); i = next;
            }
            if (path.Count == 0) path.Add(foot);
            Landing = feet; found = true; index = 0;
            stallAt = Time.time + 1.5f; stallFrom = pl.transform.position; climbSince = -1;
            heap.Clear(); cost.Clear(); from.Clear(); wet.Clear(); done.Clear();
        }

        bool Open(Vector3 a, Vector3 b)
        {
            float length = Vector3.Distance(a, b);
            int n = Mathf.Max(1, Mathf.CeilToInt(length / 0.4f));
            for (int i = 1; i < n; i++)
            {
                var p = Vector3.Lerp(a, b, i / (float)n);
                if (!pl.WaterAccessible(p, sea) || !pl.Navigation.Clear(p)) return false;
            }
            return true;
        }

        /// <summary>Each frame while swimming: which way to swim, and whether to climb out now (onto
        /// <paramref name="climbAt"/>, the place the search found).  Zero while the search is still on.</summary>
        public Vector3 Steer(out bool climb, out Vector3 climbAt)
        {
            climb = false; climbAt = Landing;
            if (!Active) return Vector3.zero;
            if (!found)
            {
                if (!SearchStep()) return Vector3.zero;
                if (!found) { Fail("No shore to climb onto near here."); return Vector3.zero; }
            }
            var at = pl.transform.position;
            // getting nowhere (something came between us and the way): look again from here
            if (Time.time > stallAt)
            {
                bool stuck = Vector3.ProjectOnPlane(at - stallFrom, Vector3.up).sqrMagnitude < 0.09f && climbSince < 0;
                stallAt = Time.time + 1.5f; stallFrom = at;
                if (stuck) { Again(false); return Vector3.zero; }
            }
            while (index < path.Count - 1 && Flat(path[index] - at).sqrMagnitude < 0.3f) index++;
            var to = Flat(path[index] - at);
            bool there = index == path.Count - 1 && to.sqrMagnitude <= 0.25f;
            if (!there) return to.normalized;
            // at the foot of the ledge: out we get (a moment's grace for the turn, the bob of the water)
            if (climbSince < 0) climbSince = Time.time;
            else if (Time.time - climbSince > 1.2f) { Again(true); return Vector3.zero; }
            climb = true;
            return (to.sqrMagnitude > 0.01f ? to.normalized : ledgeDir) * 0.35f;       // (closing the last of the way to the foot meanwhile)
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        void Again(bool refuse)
        {
            if (refuse) refused.Add(Landing);
            if (++retries > 4) { Fail("Couldn't reach the shore from here."); return; }
            Search();
        }

        void Fail(string why)
        {
            Cancel();
            SidHUD.I?.Toast(why, SidUI.Sea, 3f);
        }
    }
}
