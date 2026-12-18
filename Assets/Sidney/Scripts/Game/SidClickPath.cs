using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>Finds the way for point and click walking (SidClickMove), wherever the player is:
    ///  1. straight there, when a sweep of the player's capsule along the ground finds nothing in the way (most clicks);
    ///  2. round what is in the way, with a search over a fine grid of the real colliders (walls, fences, furniture the
    ///     player placed, doorways inside a home), which works in rooms that have no navmesh and across the roads the
    ///     townsfolk's navmesh leaves out;
    ///  3. along the town navmesh for the long trips the grid does not reach.
    /// Nothing here moves anyone: it only answers "which way", as a short list of points on the ground.</summary>
    public static class SidClickPath
    {
        /// <summary>What walking tests against: everything but Ignore Raycast, the water surface and the shore walls
        /// that only keep townsfolk out of the sea.</summary>
        public const int Mask = ~((1 << 2) | (1 << 4) | (1 << 8));

        /// <summary>Who is walking: the capsule the checks sweep, and what it may pass.</summary>
        public struct Body
        {
            public Transform root; public Collider self; public int layer;
            public float radius, height, step;
            /// <summary>The sea is out there: deep water is not for walking through (unless <see cref="wet"/>).</summary>
            public bool outdoors; public float sea;
            /// <summary>Swimming, or heading for a spot in the water: go straight, floor or no floor.</summary>
            public bool wet;
            /// <summary>People standing in the way count as walls too (planning again after being stopped by one).</summary>
            public bool strict;
            /// <summary>Something low the walk goes straight over with a hop (the tutorial's log), not round.</summary>
            public Collider hop;
            /// <summary>Keep to the pavements and crossings (the town navmesh) even where the road is open: the way
            /// Summer's tour draws with its arrows (SidRoute plans the same navmesh path).</summary>
            public bool pavement;
        }

        static readonly RaycastHit[] hits = new RaycastHit[48];
        static readonly Collider[] overlaps = new Collider[48];
        static readonly Dictionary<Collider, bool> people = new Dictionary<Collider, bool>();
        static readonly List<Vector3> gridPath = new List<Vector3>(), navPoints = new List<Vector3>(), cellPoints = new List<Vector3>();
        static NavMeshPath navPath;

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        /// <summary>Somebody (a neighbour, a passer-by, another player): they move, so a route is not planned round them.</summary>
        public static bool Person(Collider c)
        {
            if (!c) return false;
            if (people.TryGetValue(c, out bool known)) return known;
            if (people.Count > 4096) people.Clear();
            known = c is CharacterController || c.GetComponentInParent<NavMeshAgent>() || c.GetComponentInParent<SidNetPlayer>();
            people[c] = known;
            return known;
        }

        static bool Blocks(Collider c, in Body b) => c && c != b.self && c != b.hop && !c.transform.IsChildOf(b.root)
            && !Physics.GetIgnoreLayerCollision(b.layer, c.gameObject.layer) && (b.strict || !Person(c));

        /// <summary>The floor under a spot: the nearest level surface from a little above <paramref name="refY"/> down.</summary>
        public static bool Floor(Vector3 at, float refY, in Body b, out Vector3 floor, float up = 0.9f, float down = 1.4f)
        {
            floor = at;
            int n = Physics.RaycastNonAlloc(new Vector3(at.x, refY + up, at.z), Vector3.down, hits, up + down, Mask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; bool found = false;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (h.distance >= best || h.normal.y < 0.6f || !Blocks(h.collider, b)) continue;
                best = h.distance; floor = h.point; found = true;
            }
            return found;
        }

        static void Capsule(in Body b, out float radius, out float low, out float high)
        {
            radius = Mathf.Max(0.05f, b.radius - 0.02f);
            // from just above what the player steps over (kerbs outdoors, rugs indoors) up to head height
            low = b.step + radius + 0.04f; high = Mathf.Max(low + 0.02f, b.height - radius);
        }

        /// <summary>Can the player walk in a straight line from a to b?  The line is followed along the ground half a
        /// metre at a time (so slopes and steps are walked, ledges and drops are not), sweeping the capsule as it goes.</summary>
        public static bool Clear(Vector3 a, Vector3 b, in Body body)
        {
            var flat = Flat(b - a); float dist = flat.magnitude;
            if (dist < 0.06f) return true;
            int n = Mathf.Max(1, Mathf.CeilToInt(dist / 0.5f));
            float seg = dist / n, maxRise = Mathf.Max(body.step + 0.06f, seg * 0.8f);
            if (!Floor(a, a.y, body, out var prev)) prev = a;
            Capsule(body, out float r, out float low, out float high);
            for (int i = 1; i <= n; i++)
            {
                var p = a + flat * ((float)i / n);
                if (!Floor(p, prev.y, body, out var f, 0.9f, 1.6f))
                {
                    if (!body.wet) return false;                    // nothing to stand on: a drop, or the sea
                    f = new Vector3(p.x, prev.y, p.z);
                }
                float rise = f.y - prev.y;
                if (rise > maxRise || rise < -1.25f) return false;
                if (body.outdoors && !body.wet && f.y < body.sea - 1.0f) return false;
                var d = f - prev; float len = d.magnitude;
                if (len > 0.001f)
                {
                    int c = Physics.CapsuleCastNonAlloc(prev + Vector3.up * low, prev + Vector3.up * high, r, d / len, hits, len, Mask, QueryTriggerInteraction.Ignore);
                    // (distance 0 = already touching at the start: the walk itself slides off those)
                    for (int k = 0; k < c; k++) if (hits[k].distance > 0 && Blocks(hits[k].collider, body)) return false;
                }
                prev = f;
            }
            return true;
        }

        /// <summary>Plan the walk from <paramref name="from"/> to <paramref name="to"/> into <paramref name="path"/>
        /// (the points to walk through, the last one where the walk ends: the spot asked for, or as near as one can get).</summary>
        public static void Plan(Vector3 from, Vector3 to, in Body body, List<Vector3> path)
        {
            path.Clear();
            if (body.pavement && !body.wet && Nav(from, to, navPoints, out _) > 0)
            {
                // (held up by somebody: round them on the grid to a spot a few metres along, then on along the pavements)
                if (body.strict && Along(from, navPoints, 5f, out int next, out var ahead) && Grid(from, ahead, body, gridPath, out _) == 2)
                {
                    path.AddRange(gridPath);
                    for (int i = next; i < navPoints.Count; i++) path.Add(navPoints[i]);
                    return;
                }
                path.AddRange(navPoints); return;
            }
            if (body.wet || Clear(from, to, body)) { path.Add(to); return; }
            int grid = 0; float gridMiss = float.MaxValue;
            if (Flat(to - from).magnitude < (Reach - 4) * CellSize)
            {
                grid = Grid(from, to, body, gridPath, out gridMiss);
                if (grid == 2) { path.AddRange(gridPath); return; }
            }
            int nav = Nav(from, to, navPoints, out float navMiss);
            if (nav == 2) { path.AddRange(navPoints); return; }
            if (grid == 1 && (nav == 0 || gridMiss <= navMiss + 0.5f)) { path.AddRange(gridPath); return; }
            if (nav == 1) { path.AddRange(navPoints); return; }
            path.Add(to);                                           // no way found: walk towards it as far as it goes
        }

        /// <summary>The spot <paramref name="metres"/> along a path that starts at <paramref name="from"/>, and the first
        /// corner after it.  False when the path is shorter.</summary>
        static bool Along(Vector3 from, List<Vector3> pts, float metres, out int next, out Vector3 at)
        {
            var prev = from; next = 0; at = from;
            for (int i = 0; i < pts.Count; i++)
            {
                float l = Flat(pts[i] - prev).magnitude;
                if (l >= metres) { at = Vector3.Lerp(prev, pts[i], metres / l); next = i; return true; }
                metres -= l; prev = pts[i];
            }
            return false;
        }

        // ------------------------------------------------------------ the town navmesh (long trips)
        /// <returns>2 = all the way, 1 = part of the way, 0 = no use.</returns>
        static int Nav(Vector3 from, Vector3 to, List<Vector3> result, out float miss)
        {
            result.Clear(); miss = float.MaxValue;
            SidNavMesh.Ensure();
            if (!NavMesh.SamplePosition(from, out var a, 8f, NavMesh.AllAreas) || Mathf.Abs(a.position.y - from.y) > 3f) return 0;
            if (!NavMesh.SamplePosition(to, out var b, 8f, NavMesh.AllAreas)) return 0;
            if (navPath == null) navPath = new NavMeshPath();
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, navPath) || navPath.status == NavMeshPathStatus.PathInvalid) return 0;
            var corners = navPath.corners;
            if (corners.Length == 0) return 0;
            for (int i = 0; i < corners.Length; i++)
                if (i > 0 || Flat(corners[i] - from).sqrMagnitude > 0.16f) result.Add(corners[i]);
            miss = Flat(corners[corners.Length - 1] - to).magnitude;
            bool whole = navPath.status == NavMeshPathStatus.PathComplete;
            // the navmesh keeps to the pavements: the last steps to a spot on the road are walked straight
            if (whole && miss > 0.3f) result.Add(to);
            if (result.Count == 0) result.Add(to);
            return whole ? 2 : 1;
        }

        // ------------------------------------------------------------ the grid search (round walls and furniture)
        const float CellSize = 0.3f;
        const int Reach = 96, Width = 2 * Reach + 1, MaxExpand = 2200;      // 28.8 m each way from the player
        // per cell: stamp == generation when looked at in this search; state 1 walkable, 2 blocked, +4 closed, +8 has a cost
        static readonly int[] stamp = new int[Width * Width], parent = new int[Width * Width];
        static readonly float[] floorY = new float[Width * Width], cost = new float[Width * Width];
        static readonly byte[] state = new byte[Width * Width];
        static int generation;
        static (float f, int i)[] heap = new (float, int)[2048];
        static int heapCount;
        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 }, DZ = { 0, 0, 1, -1, 1, -1, 1, -1 };
        static readonly int[] SideA = { 0, 0, 1, 1 }, SideB = { 2, 3, 2, 3 };       // the two straight steps beside each diagonal

        static int Index(int x, int z) => (z + Reach) * Width + (x + Reach);
        static float Estimate(int x, int z, int gx, int gz)
        {
            int dx = Mathf.Abs(gx - x), dz = Mathf.Abs(gz - z);
            return (dx + dz) + (1.4142f - 2f) * Mathf.Min(dx, dz);
        }
        static void Push(float f, int i)
        {
            if (heapCount == heap.Length) System.Array.Resize(ref heap, heap.Length * 2);
            int k = heapCount++;
            while (k > 0) { int p = (k - 1) / 2; if (heap[p].f <= f) break; heap[k] = heap[p]; k = p; }
            heap[k] = (f, i);
        }
        static int Pop()
        {
            int top = heap[0].i; var last = heap[--heapCount]; int k = 0;
            while (true)
            {
                int c = k * 2 + 1; if (c >= heapCount) break;
                if (c + 1 < heapCount && heap[c + 1].f < heap[c].f) c++;
                if (last.f <= heap[c].f) break;
                heap[k] = heap[c]; k = c;
            }
            if (heapCount > 0) heap[k] = last;
            return top;
        }

        /// <summary>Can the player stand in this cell, coming from a neighbour whose floor is at <paramref name="fromY"/>?</summary>
        static bool Walkable(int i, int x, int z, float fromY, Vector3 origin, in Body body)
        {
            float maxRise = body.step + 0.06f;
            if (stamp[i] != generation)
            {
                stamp[i] = generation; state[i] = 2;
                var p = new Vector3(origin.x + x * CellSize, 0, origin.z + z * CellSize);
                if (!Floor(p, fromY, body, out var f)) return false;
                if (body.outdoors && !body.wet && f.y < body.sea - 1.0f) return false;
                Capsule(body, out float r, out float low, out float high);
                int n = Physics.OverlapCapsuleNonAlloc(f + Vector3.up * low, f + Vector3.up * high, r, overlaps, Mask, QueryTriggerInteraction.Ignore);
                for (int k = 0; k < n; k++) if (Blocks(overlaps[k], body)) return false;
                floorY[i] = f.y; state[i] = 1;
            }
            if ((state[i] & 1) == 0) return false;
            float rise = floorY[i] - fromY;
            return rise <= maxRise && rise >= -1.25f;
        }

        /// <returns>2 = a way to the spot, 1 = a way to the nearest spot one can reach, 0 = nothing.</returns>
        static int Grid(Vector3 from, Vector3 to, in Body body, List<Vector3> result, out float miss)
        {
            result.Clear(); miss = float.MaxValue;
            var d = to - from;
            int gx = Mathf.RoundToInt(d.x / CellSize), gz = Mathf.RoundToInt(d.z / CellSize);
            if (Mathf.Abs(gx) > Reach - 2 || Mathf.Abs(gz) > Reach - 2) return 0;
            generation++; heapCount = 0;
            int start = Index(0, 0), goal = Index(gx, gz);
            stamp[start] = generation; state[start] = 1 | 8; floorY[start] = from.y; cost[start] = 0; parent[start] = -1;
            float startH = Estimate(0, 0, gx, gz);
            Push(startH, start);
            int best = start; float bestH = startH; int expanded = 0; bool reached = false;
            while (heapCount > 0 && expanded < MaxExpand)
            {
                int cur = Pop();
                if ((state[cur] & 4) != 0) continue;
                state[cur] |= 4; expanded++;
                int cx = cur % Width - Reach, cz = cur / Width - Reach;
                float h = Estimate(cx, cz, gx, gz);
                if (h < bestH) { bestH = h; best = cur; }
                if (cur == goal) { reached = true; break; }
                float y = floorY[cur];
                int open = 0;
                for (int k = 0; k < 8; k++)
                {
                    int nx = cx + DX[k], nz = cz + DZ[k];
                    if (Mathf.Abs(nx) > Reach || Mathf.Abs(nz) > Reach) continue;
                    // no cutting corners: a diagonal step needs both straight steps beside it to be open
                    if (k >= 4 && ((open & (1 << SideA[k - 4])) == 0 || (open & (1 << SideB[k - 4])) == 0)) continue;
                    int ni = Index(nx, nz);
                    if (!Walkable(ni, nx, nz, y, from, body)) continue;
                    if (k < 4) open |= 1 << k;
                    if ((state[ni] & 4) != 0) continue;
                    float g = cost[cur] + (k < 4 ? 1f : 1.4142f);
                    if ((state[ni] & 8) != 0 && g >= cost[ni]) continue;
                    state[ni] |= 8; cost[ni] = g; parent[ni] = cur;
                    // (the estimate weighs a little more than the steps taken: straight for the goal first)
                    Push(g + Estimate(nx, nz, gx, gz) * 1.25f, ni);
                }
            }
            int end = reached ? goal : best;
            if (end == start) return 0;
            miss = bestH * CellSize;
            if (!reached && bestH >= startH - 3) return 0;                    // no nearer than a step or two: not worth the detour
            cellPoints.Clear();
            for (int i = end; i >= 0 && i != start; i = parent[i])
                cellPoints.Add(new Vector3(from.x + (i % Width - Reach) * CellSize, floorY[i], from.z + (i / Width - Reach) * CellSize));
            cellPoints.Reverse();
            // keep only the corners: from each one, the furthest cell that can be walked to in a straight line
            var anchor = from; int a = -1;
            while (a < cellPoints.Count - 1)
            {
                int next = a + 1;
                for (int j = cellPoints.Count - 1; j > a + 1; j -= Mathf.Max(1, (j - a) / 6))
                    if (Clear(anchor, cellPoints[j], body)) { next = j; break; }
                result.Add(cellPoints[next]); anchor = cellPoints[next]; a = next;
            }
            if (reached && result.Count > 0)
            {
                var last = result[result.Count - 1];
                result[result.Count - 1] = new Vector3(to.x, last.y, to.z);  // the spot itself, not the middle of its cell
            }
            return reached ? 2 : 1;
        }
    }
}
