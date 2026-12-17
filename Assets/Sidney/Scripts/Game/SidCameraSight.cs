using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>What hides the player from the follow camera that physics does not know about.
    ///
    /// The camera used to judge its view with physics casts alone, and the town's colliders are made for walking, not
    /// for looking: a house is one box 3.3-3.6 m high (no roof, no porch, no eaves) and a tree is the capsule of its
    /// trunk (no crown).  So the camera settled above a roof, against a wall under the eaves or inside a crown and
    /// thought its view was clear.
    ///
    /// This keeps a list of the tall things the town is drawn with — the box each building part is drawn in and the
    /// crown of each tree — and answers the same question a sphere cast does (<see cref="Cast"/>), so SidCamera can
    /// choose an angle, a heading and a distance that really see the player.  It only reads renderer bounds: nothing
    /// in the town is changed, hidden, faded or given a collider.</summary>
    public static class SidCameraSight
    {
        /// <summary>Off: the camera judges its view with physics alone, as it did before (the audit's baseline).</summary>
        public static bool Enabled = true;

        sealed class Volume
        {
            public Renderer renderer;
            public bool crown;              // an ellipsoid (a tree's crown) rather than a box
            public bool slight;             // a trunk, a post, a signal: too thin to hide anybody for long
            public Matrix4x4 toLocal;       // world to the frame the box is measured in (identity for a crown)
            public Vector3 centre, half;    // in that frame
            public Vector3 perMetre;        // that frame's units per world metre, along each of its axes
            public Bounds world;
            public int stamp;
        }

        const float Cell = 16f;
        /// <summary>Starting inside a building's outline, a ray that runs further than this through it is going through
        /// the building, not out from under its eaves.</summary>
        const float Through = 2.4f;
        static Dictionary<long, List<Volume>> grid = new Dictionary<long, List<Volume>>();
        static List<Volume> volumes = new List<Volume>();
        static MeshRenderer[] pending; static int cursor, scans, stamp;
        static List<Volume> building;
        static float nextScan;

        /// <summary>How many building parts and tree crowns the camera knows of (tests).</summary>
        public static int Boxes { get; private set; }
        public static int Crowns { get; private set; }
        public static int Trunks { get; private set; }
        /// <summary>The town has been looked over at least once.</summary>
        public static bool Ready => scans > 0;
        public static int Scans => scans;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Enabled = true; grid = new Dictionary<long, List<Volume>>(); volumes = new List<Volume>();
            pending = null; building = null; cursor = scans = stamp = 0; nextScan = 0; Boxes = Crowns = Trunks = 0;
        }

        /// <summary>Look the town over again soon (a house was built, a street was dressed).</summary>
        public static void Invalidate() { nextScan = Mathf.Min(nextScan, Time.unscaledTime + 0.5f); }

        /// <summary>Keeps the list current, a slice a frame: the town is dressed at run time (house fronts, garden trees),
        /// so it is looked over again a few times after the game starts and now and then afterwards.</summary>
        internal static void Tick()
        {
            if (!Enabled) return;
            if (pending == null)
            {
                if (Time.unscaledTime < nextScan) return;
                pending = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
                building = new List<Volume>(Mathf.Max(256, volumes.Count));
                cursor = 0;
            }
            // (the first look is taken in one go: the camera needs it for its very first frame outdoors)
            int end = scans == 0 ? pending.Length : Mathf.Min(pending.Length, cursor + 1500);
            for (; cursor < end; cursor++) Consider(pending[cursor]);
            if (cursor < pending.Length) return;
            Publish();
            pending = null; building = null; scans++;
            nextScan = Time.unscaledTime + (scans < 3 ? 4f : scans < 6 ? 12f : 60f);
        }

        static void Consider(MeshRenderer r)
        {
            if (!r || !r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly || !r.gameObject.activeInHierarchy) return;
            var b = r.bounds; var s = b.size;
            float wide = Mathf.Max(s.x, s.z), narrow = Mathf.Min(s.x, s.z);
            if (s.y < 2.3f || wide < 0.25f || wide > 45f) return;
            bool plant = SidFoliage.IsPlantRenderer(r);
            if (plant)
            {
                // a tree: its crown, rounded off, and its trunk.  Hedges and shrubs are too low to hide anybody from above.
                if (s.y < 2.4f || wide < 1.8f || wide > 30f || Mover(r)) return;
                Bounds crown = b, bark = b; bool trunk = false, measured = false;
                r.GetSharedMaterials(mats);
                // where the leaves really are: the mesh says how far each of its materials reaches (no need to read
                // its vertices), so a tall tree's high crown and a low, spreading one are each known as they are
                var mesh = !r.isPartOfStaticBatch && r.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                if (mesh && mats.Count > 1 && mesh.subMeshCount == mats.Count)
                {
                    var toWorld = r.transform.localToWorldMatrix;
                    for (int i = 0; i < mats.Count; i++)
                    {
                        var part = World(toWorld, mesh.GetSubMesh(i).bounds);
                        if (SidFoliage.IsLeaf(mats[i])) { if (measured) crown.Encapsulate(part); else { crown = part; measured = true; } }
                        else if (trunk) bark.Encapsulate(part); else { bark = part; trunk = true; }
                    }
                    if (!measured) { crown = b; trunk = false; }
                }
                if (!measured)
                {
                    for (int i = 0; i < mats.Count; i++) trunk |= mats[i] && mats[i].name.Contains("Bark");
                    if (trunk) { float bottom = b.min.y + Mathf.Clamp(s.y * 0.3f, 1f, 3f); crown.SetMinMax(new Vector3(b.min.x, bottom, b.min.z), b.max); bark = b; }
                }
                if (crown.size.y > 0.6f)
                {
                    var half = new Vector3(crown.extents.x * 0.92f, crown.extents.y, crown.extents.z * 0.92f);
                    building.Add(new Volume { renderer = r, crown = true, toLocal = Matrix4x4.identity, centre = crown.center, half = half, perMetre = Vector3.one, world = crown });
                }
                if (trunk) Trunk(r, bark, Mathf.Min(bark.max.y, crown.center.y), s.y);
                return;
            }
            // a trunk and its boughs, the crown a renderer of its own beneath it: the crown is what hides; a bare bough
            // does not (its bounds would wall off the whole tree, the open air under the leaves included)
            foreach (Transform child in r.transform)
                if (child.TryGetComponent<MeshRenderer>(out var leaves) && SidFoliage.IsPlantRenderer(leaves))
                {
                    if (s.y >= 2.4f && !Mover(r)) Trunk(r, b, b.min.y + s.y * 0.6f, s.y);
                    return;
                }
            // What is left is either a building part — something broad and tall; the ground is not in the way, nothing
            // lower than a car's roof is (cars, boulders, flower beds, garden walls), and what carries a mesh collider of
            // its own is known to physics exactly — or a post, a lamp, a traffic signal and its arm: tall and thin.
            // Those are slight, like a trunk: nothing to turn the view for in passing, but in the way when one stays in
            // the line of sight or hangs right in front of the lens.
            bool slim = wide < 2.6f || narrow < 0.8f;
            if (slim && (s.y < 2.4f || wide > 8f)) return;
            if (!slim && s.y < 0.2f * narrow) return;
            if (!slim && r.TryGetComponent<MeshCollider>(out var exact) && exact.enabled) return;
            Volume v;
            if (r.isPartOfStaticBatch)
                v = new Volume { toLocal = Matrix4x4.identity, centre = b.center, half = b.extents, perMetre = Vector3.one };
            else
            {
                var lb = r.localBounds; var scale = r.transform.lossyScale;
                scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                var size = Vector3.Scale(lb.size, scale);
                if (!slim && Mathf.Min(size.x, Mathf.Min(size.y, size.z)) < 0.5f) return;        // a sheet: an awning, a banner, a sign
                if (scale.x < 1e-4f || scale.y < 1e-4f || scale.z < 1e-4f) return;
                v = new Volume { toLocal = r.transform.worldToLocalMatrix, centre = lb.center, half = lb.extents, perMetre = new Vector3(1 / scale.x, 1 / scale.y, 1 / scale.z) };
            }
            if (Mover(r)) return;
            v.renderer = r; v.world = b; v.slight = slim;
            building.Add(v);
        }

        /// <summary>What moves about is never part of the list: its place here would be a moment old.</summary>
        static bool Mover(Renderer r) =>
            r.GetComponentInParent<SidVehicle>() || r.GetComponentInParent<SidTrafficCar>() || r.GetComponentInParent<SidBoat>() || r.GetComponentInParent<SidPlayerBoat>()
            || r.GetComponentInParent<Rigidbody>() || r.GetComponentInParent<SidCharacter>();

        /// <summary>A tree's trunk: an upright post where the tree stands, up to where its crown takes over.  Slight
        /// (see <see cref="Cast"/>): it hides the player only while it stays right in the line of sight.</summary>
        static void Trunk(Renderer r, Bounds bark, float top, float treeHeight)
        {
            var foot = r.transform.position;
            if (foot.x < bark.min.x || foot.x > bark.max.x || foot.z < bark.min.z || foot.z > bark.max.z) foot = bark.center;
            float radius = Mathf.Clamp(treeHeight * 0.035f, 0.25f, 0.55f), height = top - bark.min.y;
            if (height < 1.5f) return;
            var centre = new Vector3(foot.x, bark.min.y + height * 0.5f, foot.z); var half = new Vector3(radius, height * 0.5f, radius);
            building.Add(new Volume { renderer = r, slight = true, toLocal = Matrix4x4.identity, centre = centre, half = half, perMetre = Vector3.one, world = new Bounds(centre, half * 2) });
        }

        static Bounds World(Matrix4x4 toWorld, Bounds local)
        {
            var c = toWorld.MultiplyPoint3x4(local.center); var e = local.extents;
            var x = toWorld.MultiplyVector(new Vector3(e.x, 0, 0)); var y = toWorld.MultiplyVector(new Vector3(0, e.y, 0)); var z = toWorld.MultiplyVector(new Vector3(0, 0, e.z));
            var half = new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
            return new Bounds(c, half * 2);
        }
        static readonly List<Material> mats = new List<Material>(8);

        static void Publish()
        {
            var next = new Dictionary<long, List<Volume>>();
            int boxes = 0, crowns = 0, trunks = 0;
            foreach (var v in building)
            {
                if (v.crown) crowns++; else if (v.slight) trunks++; else boxes++;
                int x0 = Mathf.FloorToInt(v.world.min.x / Cell), x1 = Mathf.FloorToInt(v.world.max.x / Cell);
                int z0 = Mathf.FloorToInt(v.world.min.z / Cell), z1 = Mathf.FloorToInt(v.world.max.z / Cell);
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                    {
                        long key = Key(x, z);
                        if (!next.TryGetValue(key, out var list)) next[key] = list = new List<Volume>(8);
                        list.Add(v);
                    }
            }
            grid = next; volumes = building; Boxes = boxes; Crowns = crowns; Trunks = trunks;
        }
        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>Where a ray starting at <paramref name="origin"/> first meets one of the volumes, as a sphere cast of
        /// this <paramref name="radius"/> would.  A volume that does not rise above <paramref name="minTop"/> (too low
        /// to hide anybody) or that belongs to <paramref name="own"/> is passed over.
        /// A house or a crown the ray starts inside the outline of still counts when the ray goes on through the bulk of
        /// it rather than straight out of its edge (the player on a porch, against a wall or under a low tree, the
        /// camera beyond the roof or up among the leaves).
        /// <paramref name="trunks"/>: the slight things instead (tree trunks, posts, lamps, signals) — too thin to hide the
        /// player as it walks past, but one that stays right in the line of sight does (the camera steps aside for
        /// it), and so does one hanging just in front of the lens.</summary>
        public static bool Cast(Vector3 origin, Vector3 dir, float range, float radius, float minTop, Transform own, out float distance, bool trunks = false)
        {
            distance = float.MaxValue;
            if (!Enabled || volumes.Count == 0 || range <= 0) return false;
            var end = origin + dir * range;
            int x0 = Mathf.FloorToInt((Mathf.Min(origin.x, end.x) - radius) / Cell), x1 = Mathf.FloorToInt((Mathf.Max(origin.x, end.x) + radius) / Cell);
            int z0 = Mathf.FloorToInt((Mathf.Min(origin.z, end.z) - radius) / Cell), z1 = Mathf.FloorToInt((Mathf.Max(origin.z, end.z) + radius) / Cell);
            float lowest = Mathf.Min(origin.y, end.y) - radius, highest = Mathf.Max(origin.y, end.y) + radius;
            int mark = ++stamp;
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (!grid.TryGetValue(Key(x, z), out var list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var v = list[i];
                        if (v.stamp == mark) continue;
                        v.stamp = mark;
                        if (v.slight != trunks) continue;
                        if (v.world.max.y < minTop || v.world.min.y > highest || v.world.max.y < lowest) continue;
                        if (!Meets(v, origin, dir, radius, range, out float t) || t > range || t >= distance) continue;
                        var r = v.renderer;
                        if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                        if (own && r.transform.IsChildOf(own)) continue;
                        distance = t;
                    }
                }
            return distance < float.MaxValue;
        }

        /// <summary>Is this point inside one of the volumes (the lens in a crown, or under a roof)?  Tests.</summary>
        public static bool Inside(Vector3 point, Transform own = null)
        {
            if (!grid.TryGetValue(Key(Mathf.FloorToInt(point.x / Cell), Mathf.FloorToInt(point.z / Cell)), out var list)) return false;
            foreach (var v in list)
            {
                if (v.slight || !v.world.Contains(point)) continue;
                var r = v.renderer;
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy || (own && r.transform.IsChildOf(own))) continue;
                var o = v.toLocal.MultiplyPoint3x4(point) - v.centre;
                if (v.crown ? Vector3.Scale(o, new Vector3(1 / v.half.x, 1 / v.half.y, 1 / v.half.z)).sqrMagnitude < 1
                    : Mathf.Abs(o.x) < v.half.x && Mathf.Abs(o.y) < v.half.y && Mathf.Abs(o.z) < v.half.z) return true;
            }
            return false;
        }

        // the ray against one volume, grown by the cast's radius; t in world metres.  False when it misses, or starts inside.
        static bool Meets(Volume v, Vector3 origin, Vector3 dir, float radius, float range, out float t)
        {
            t = 0;
            var o = v.toLocal.MultiplyPoint3x4(origin) - v.centre;
            var d = v.toLocal.MultiplyVector(dir);
            var h = v.half + v.perMetre * radius;
            if (v.crown)
            {
                o = new Vector3(o.x / h.x, o.y / h.y, o.z / h.z); d = new Vector3(d.x / h.x, d.y / h.y, d.z / h.z);
                float a = d.sqrMagnitude, half = Vector3.Dot(o, d), c = o.sqrMagnitude - 1;
                if (a < 1e-9f) return false;
                float disc = half * half - a * c;
                if (disc < 0) return false;
                if (c <= 0)
                {
                    // It starts inside the crown's outline (under a low, spreading tree).  Straight out of its edge is
                    // free; on up through the leaves is not: the camera stays close under them, or looks in from lower.
                    float leaves = (-half + Mathf.Sqrt(disc)) / a;
                    if (leaves < 1.2f + radius) return false;
                    t = Mathf.Clamp(leaves - 0.5f, 0.8f, Through);
                    return true;
                }
                if (half >= 0) return false;
                t = (-half - Mathf.Sqrt(disc)) / a;
                return t > 0;
            }
            float near = float.NegativeInfinity, far = float.PositiveInfinity;
            for (int axis = 0; axis < 3; axis++)
            {
                float oa = o[axis], da = d[axis], ha = h[axis];
                if (Mathf.Abs(da) < 1e-7f) { if (Mathf.Abs(oa) > ha) return false; continue; }
                float t0 = (-ha - oa) / da, t1 = (ha - oa) / da;
                if (t0 > t1) { float swap = t0; t0 = t1; t1 = swap; }
                if (t0 > near) near = t0;
                if (t1 < far) far = t1;
                if (near > far) return false;
            }
            if (near > 0) { t = near; return true; }
            // It starts inside the outline (or the box lies behind).  A box says nothing about the room inside it — a
            // porch, an arcade, a bandstand — so a ray that leaves by the nearest edge is free.  One that goes on
            // through the bulk of a building and comes out beyond it (the camera past the roof or the far wall) is not.
            if (far <= 0 || v.slight || far > range || far < Through + radius) return false;
            t = Mathf.Max(0.8f, Mathf.Min(far - 0.5f, Through));
            return true;
        }

        /// <summary>The list in words, biggest first (the audit's report).</summary>
        public static List<string> Describe(int most = 40)
        {
            var lines = new List<string> { "camera sight: " + Boxes + " building parts, " + Crowns + " tree crowns, " + Trunks + " trunks and posts, " + scans + " looks over the town" };
            var sorted = new List<Volume>(volumes);
            sorted.Sort((a, b) => (b.world.size.x * b.world.size.z).CompareTo(a.world.size.x * a.world.size.z));
            for (int i = 0; i < sorted.Count && i < most; i++)
            {
                var v = sorted[i]; if (!v.renderer) continue;
                var t = v.renderer.transform; string path = t.name;
                for (var p = t.parent; p; p = p.parent) path = p.name + "/" + path;
                lines.Add((v.crown ? "crown " : v.slight ? "trunk " : "box ") + v.world.size.ToString("F1") + " at " + v.world.center.ToString("F0") + "  " + path);
            }
            return lines;
        }
    }
}
