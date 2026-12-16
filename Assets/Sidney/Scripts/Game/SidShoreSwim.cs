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
    /// The first such place the search reaches is the nearest; the way back to the swimmer is the route.
    ///
    /// The button answers at once.  What costs time is asking the world about each stretch of water and each edge
    /// (rays and overlaps), so that is done ahead: while you swim the sea round you is looked over a little every
    /// frame (Tick), and what it learns is remembered for half a minute.  When the button is pressed the search runs
    /// over what is already known, which takes a few thousandths of a second, and the swimmer sets off in the same
    /// frame.  Pressed the very moment you land in water nobody has looked at yet (out of a boat, far out), the
    /// swimmer still sets off at once, towards the nearest land in a straight line, and takes up the route the moment
    /// it is found.
    ///
    /// A moved key, a click somewhere else or the button again gives the controls back at once.  If the way is shut
    /// after all (a boat came in), it looks again from where the swimmer is, a few times, and then says so.</summary>
    public sealed class SidShoreSwim
    {
        readonly SidPlayer pl;
        public SidShoreSwim(SidPlayer player) { pl = player; }

        /// <summary>The button is on: looking for the shore, or on the way there.</summary>
        public bool Active { get; private set; }
        /// <summary>The route being swum (tests): the points still ahead end at the ledge's foot.</summary>
        public IReadOnlyList<Vector3> Path => path;
        /// <summary>Where the swimmer will stand once out (tests).</summary>
        public Vector3 Landing { get; private set; }
        public bool Searching => Active && !found;
        /// <summary>How the last route came about (tests): frames between the button and the route (0 = the same
        /// frame), the thousandths of a second its search took, the water it looked over, and how much of the sea is
        /// remembered.</summary>
        public int FramesToRoute { get; private set; }
        public float SearchMs { get; private set; }
        public int SearchCells { get; private set; }
        public int Remembered => wet.Count;
        /// <summary>The look-ahead has an answer for where the swimmer is (tests).</summary>
        public bool Ready => settled && !searching;

        const float Cell = 1.1f;                 // the search's step, metres (a grid fixed to the world, so what is learnt keeps)
        const int MaxCells = 90000;              // (about 330 m of open water each way: more than the harbour has)
        const float AheadBudget = 0.0015f;       // seconds a frame of looking ahead while you swim
        const float FrameBudget = 0.012f;        // seconds a frame once the button is on
        const float ClickBudget = 0.03f;         // seconds in the frame of the click itself
        const float Memory = 30f;                // seconds the sea is remembered (boats move)
        const float AnswerLife = 6f;             // seconds an answer found ahead of time stays good

        static readonly Vector2Int[] Dirs =
        {
            new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
            new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1),
        };

        // what is remembered of the sea: water a swimmer can be in, and what each edge of it is
        struct Edge { public bool ledge; public Vector3 foot, feet; }
        readonly Dictionary<Vector2Int, bool> wet = new Dictionary<Vector2Int, bool>();
        readonly Dictionary<long, Edge> edges = new Dictionary<long, Edge>();
        float rememberedAt = -999, sea;
        // the search (Dijkstra over the grid, from the swimmer's cell)
        readonly Dictionary<Vector2Int, float> cost = new Dictionary<Vector2Int, float>();
        readonly Dictionary<Vector2Int, Vector2Int> from = new Dictionary<Vector2Int, Vector2Int>();
        readonly List<(float cost, Vector2Int cell)> heap = new List<(float, Vector2Int)>();
        readonly HashSet<Vector2Int> done = new HashSet<Vector2Int>();
        bool searching; Vector2Int startCell; Vector3 searchFrom; float searchMs;
        // its answer: the cells from the swimmer to the ledge's foot, or that there is no shore
        bool settled, hasShore; Vector3 answerFrom; float answerAt;
        readonly List<Vector3> answer = new List<Vector3>();
        Vector3 answerFoot, answerFeet, answerDir;
        // ledges that turned out not to work this time (the climb kept failing): not tried again
        readonly List<Vector3> refused = new List<Vector3>();
        // the route
        readonly List<Vector3> path = new List<Vector3>();
        bool found; int index, waited; Vector3 ledgeDir, heading;
        float stallAt, climbSince; Vector3 stallFrom; int retries;

        /// <summary>Start (the button).  False when there is nothing to do (not swimming).</summary>
        public bool Begin()
        {
            if (!pl || !pl.Swimming) return false;
            retries = 0; refused.Clear();
            Go();
            pl.Click.Stop();
            return true;
        }

        void Go()
        {
            Active = true; found = false; path.Clear(); waited = 0; heading = Vector3.zero;
            var at = pl.transform.position;
            // an answer found a few strokes back still serves: the route is laid from where the swimmer is now (Adopt
            // joins it wherever the water between is open), so someone who presses the button while swimming waits for nothing
            bool good = settled && !searching && Time.realtimeSinceStartup - answerAt < AnswerLife && Flat(at - answerFrom).sqrMagnitude < 36f;
            if (!good)
            {
                if (!searching || Flat(at - searchFrom).sqrMagnitude > 2.25f) StartSearch();
                Step(ClickBudget);
            }
            if (!searching && hasShore) Adopt();
            else if (searching) heading = TowardsLand(at);       // (not known yet: off towards the nearest land meanwhile)
        }

        /// <summary>Give the controls back (a key, a click, the button again).  The looking ahead goes on, and what
        /// was learnt of the sea is kept.</summary>
        public void Cancel()
        {
            Active = found = false; heading = Vector3.zero;
            path.Clear();
        }

        /// <summary>Out of the water: nothing is on its way and nothing is being looked for.</summary>
        public void Leave()
        {
            Cancel();
            searching = settled = hasShore = false;
            answer.Clear(); heap.Clear(); cost.Clear(); from.Clear(); done.Clear();
        }

        /// <summary>Each frame in the water while the button is off: look the sea over a little, so the button answers at once.</summary>
        public void Tick()
        {
            if (Active || !pl || !pl.Swimming) return;
            var at = pl.transform.position;
            if (!searching && (!settled || Time.realtimeSinceStartup - answerAt > AnswerLife || Flat(at - answerFrom).sqrMagnitude > 4f)) StartSearch();
            if (searching) Step(AheadBudget);
        }

        void StartSearch()
        {
            float now = Time.realtimeSinceStartup;
            if (now - rememberedAt > Memory) { wet.Clear(); edges.Clear(); rememberedAt = now; }
            sea = SidWorld.I ? SidWorld.I.seaY : -1.7f;
            searchFrom = pl.transform.position;
            startCell = new Vector2Int(Mathf.RoundToInt(searchFrom.x / Cell), Mathf.RoundToInt(searchFrom.z / Cell));
            heap.Clear(); cost.Clear(); from.Clear(); done.Clear(); answer.Clear();
            cost[startCell] = 0; Push(0, startCell);
            searching = true; settled = hasShore = false; searchMs = 0;
        }

        Vector3 At(Vector2Int c) => new Vector3(c.x * Cell, sea - SidPlayer.SwimDepth, c.y * Cell);

        bool Wet(Vector2Int c)
        {
            if (c == startCell) return true;                  // (the swimmer is in it)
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

        /// <summary>A stretch of searching (<paramref name="budget"/> seconds at most).  It ends by itself: with an
        /// answer (the way to a ledge), or with none (no shore to be had).</summary>
        void Step(float budget)
        {
            float began = Time.realtimeSinceStartup, until = began + budget;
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
                    else if (Ledge(cell, d, here, step, out var foot, out var feet))
                    {
                        answer.Clear();
                        for (var k = cell; ; k = from[k]) { answer.Add(At(k)); if (!from.ContainsKey(k)) break; }
                        answer.Reverse();
                        answerFoot = foot; answerFeet = feet; answerDir = new Vector3(Dirs[d].x, 0, Dirs[d].y).normalized;
                        Settle(true, began);
                        return;
                    }
                }
                if (done.Count > MaxCells) break;
                if (Time.realtimeSinceStartup > until) { searchMs += (Time.realtimeSinceStartup - began) * 1000f; return; }
            }
            Settle(false, began);
        }

        void Settle(bool shore, float began)
        {
            searchMs += (Time.realtimeSinceStartup - began) * 1000f;
            SearchMs = searchMs; SearchCells = done.Count;
            searching = false; settled = true; hasShore = shore;
            answerFrom = searchFrom; answerAt = Time.realtimeSinceStartup;
            heap.Clear(); cost.Clear(); from.Clear(); done.Clear();
        }

        /// <summary>Something that is not water lies this way: is it a ledge?  Tried from here and from each short
        /// step towards it, as a swimmer would come up to it.  (Asked of the world once, then remembered.)</summary>
        bool Ledge(Vector2Int cell, int d, Vector3 here, float reach, out Vector3 foot, out Vector3 feet)
        {
            long key = ((long)cell.x * 1000003L + cell.y) * 8 + d;
            if (!edges.TryGetValue(key, out var e))
            {
                e = new Edge { foot = here, feet = here };
                var dir = new Vector3(Dirs[d].x, 0, Dirs[d].y).normalized;
                for (float along = 0; along <= reach; along += 0.3f)
                {
                    var p = here + dir * along;
                    if (along > 0 && !(pl.WaterAccessible(p, sea) && pl.Navigation.Clear(p))) break;
                    if (!pl.ClimbSpot(p, dir, sea, out var spot)) continue;
                    // the shore, not a deck: a boat can be climbed onto as well, but it bobs, sails off, and is not land
                    if (pl.Navigation.BoatBelow(spot) || !pl.Navigation.DryLandAbove(spot, sea)) continue;
                    e.ledge = true; e.foot = p; e.feet = spot;
                    break;
                }
                edges[key] = e;
            }
            foot = e.foot; feet = e.feet;
            if (!e.ledge) return false;
            foreach (var r in refused) if ((r - feet).sqrMagnitude < 1f) return false;
            return true;
        }

        /// <summary>The answer becomes the route: from where the swimmer is now, along the search's steps,
        /// straightened wherever the water between two of them is open, to the foot of the ledge.</summary>
        void Adopt()
        {
            var at = pl.transform.position; at.y = sea - SidPlayer.SwimDepth;
            var cells = new List<Vector3>(answer.Count + 2) { at };
            for (int i = 1; i < answer.Count; i++) cells.Add(answer[i]);
            if ((answerFoot - cells[cells.Count - 1]).sqrMagnitude > 0.01f) cells.Add(answerFoot);
            path.Clear();
            int c = 0;
            while (c < cells.Count - 1)
            {
                int next = c + 1;
                for (int k = Mathf.Min(cells.Count - 1, c + (c == 0 ? 80 : 40)); k > c + 1; k--) if (Open(cells[c], cells[k])) { next = k; break; }
                path.Add(cells[next]); c = next;
            }
            if (path.Count == 0) path.Add(answerFoot);
            Landing = answerFeet; ledgeDir = answerDir; found = true; index = 0;
            FramesToRoute = waited;
            stallAt = Time.time + 1.5f; stallFrom = pl.transform.position; climbSince = -1;
            settled = false;                                  // (used: the next look starts afresh)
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

        /// <summary>Which way the nearest land lies in a straight line (for the first moments, while the way round
        /// things is still being worked out): looked for outwards in a ring of directions, a step at a time.</summary>
        Vector3 TowardsLand(Vector3 from)
        {
            var area = SidWorld.I ? SidWorld.I.NavigationArea : null;
            if (area == null) return Vector3.zero;
            const int rays = 16; const float stride = 3f;
            float margin = SidPlayerNavigation.ClearanceRadius + .5f;
            bool any = true;
            for (int ring = 1; ring <= 130 && any; ring++)
            {
                any = false;
                for (int k = 0; k < rays; k++)
                {
                    float a = k * Mathf.PI * 2 / rays;
                    var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    var p = from + dir * (ring * stride);
                    if (!area.Contains(p, margin)) continue;      // (the edge of the map is not land)
                    any = true;
                    if (pl.Navigation.DryLandAbove(p, sea)) return dir;
                }
            }
            return Vector3.zero;
        }

        /// <summary>Each frame while swimming with the button on: which way to swim, and whether to climb out now
        /// (onto <paramref name="climbAt"/>, the place the search found).</summary>
        public Vector3 Steer(out bool climb, out Vector3 climbAt)
        {
            climb = false; climbAt = Landing;
            if (!Active) return Vector3.zero;
            if (!found)
            {
                waited++;
                if (searching) Step(FrameBudget);
                if (searching) return heading;
                if (!hasShore) { Fail("No shore to climb onto near here."); return Vector3.zero; }
                Adopt();
                climbAt = Landing;
            }
            var at = pl.transform.position;
            // getting nowhere (something came between us and the way): look again from here
            if (Time.time > stallAt)
            {
                bool stuck = Vector3.ProjectOnPlane(at - stallFrom, Vector3.up).sqrMagnitude < 0.09f && climbSince < 0;
                stallAt = Time.time + 1.5f; stallFrom = at;
                if (stuck) { Again(false); return heading; }
            }
            while (index < path.Count - 1 && Flat(path[index] - at).sqrMagnitude < 0.3f) index++;
            var to = Flat(path[index] - at);
            bool there = index == path.Count - 1 && to.sqrMagnitude <= 0.25f;
            if (!there) return to.normalized;
            // at the foot of the ledge: out we get (a moment's grace for the turn, the bob of the water)
            if (climbSince < 0) climbSince = Time.time;
            else if (Time.time - climbSince > 1.2f) { Again(true); return heading; }
            climb = true;
            return (to.sqrMagnitude > 0.01f ? to.normalized : ledgeDir) * 0.35f;       // (closing the last of the way to the foot meanwhile)
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        /// <summary>The way was shut: forget what was thought of the sea (something moved) and look again from here.</summary>
        void Again(bool refuse)
        {
            if (refuse) refused.Add(Landing);
            if (++retries > 4) { Fail("Couldn't reach the shore from here."); return; }
            wet.Clear(); edges.Clear(); rememberedAt = Time.realtimeSinceStartup;
            searching = settled = false;
            Go();
        }

        void Fail(string why)
        {
            Cancel();
            SidHUD.I?.Toast(why, SidUI.Sea, 3f);
        }
    }
}
