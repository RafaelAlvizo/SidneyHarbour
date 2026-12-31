using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>Teleporting lands you in front of a place, and that place lights up for a few seconds, so it is clear where
    /// you are: a building gets a gold line round its outline, a faint wash and a band of light climbing it; an outdoor
    /// spot (the roundabout, the park lawn, a fishing spot) gets a ring of light on the ground.
    /// <para>Every way of teleporting uses it: the Map screen (SidMapScreen.Travel), Town Overview's "Go there" and
    /// "Teleport to front door" (SidTownOverview.GoTo) and the taxi's quick fade (SidTravel.PlaceAtStand).</para>
    /// It is light only: no collider, nothing on the HUD, the camera and the controls are left alone, and what stands in
    /// front of the place (you included) is never tinted.  Only the player who teleported sees it.  It leaves by itself, or at
    /// once when you go inside, walk well away or another view takes over.  Reduce motion: a still outline, no moving light.
    /// The drawing is Resources/Fx/SidArrivalGlow.shader.</summary>
    public sealed class SidArrivalHighlight : MonoBehaviour
    {
        /// <summary>Seconds it shows, the fades included; how long after play is back it starts (the screen is still fading in).</summary>
        public const float Life = 6f, Delay = 0.25f;
        const float FadeIn = 0.35f, FadeOut = 1f, SweepTime = 1.5f, SweepGap = 0.7f, LeaveAt = 45f;

        /// <summary>What lights up: a box round a building, or a round patch of ground.</summary>
        public struct Area
        {
            public bool building;
            public Vector3 origin;               // building: the middle of its front, on the ground; spot: its centre
            public Quaternion facing;            // building: z out to the street
            public float halfWidth, height, depth, radius;
            public float wall;                   // building: its front wall, metres behind the front of the box (awnings and planters are before it)
            public string source;                // how it was found (the log and the audit)
            public Vector3 Centre => building ? origin + facing * new Vector3(0, height / 2, -depth / 2) : origin;
        }

        public static SidArrivalHighlight Current { get; private set; }
        public Area Place { get; private set; }
        public string PlaceName { get; private set; }
        /// <summary>How strongly it shows now (0 while the screen is still fading in).</summary>
        public float Strength { get; private set; }

        static Shader shader;
        Material mat, curtain; readonly List<Mesh> meshes = new List<Mesh>();
        float started = -1, waitUntil; Vector3 from;
        static readonly int FadeId = Shader.PropertyToID("_Fade"), PulseId = Shader.PropertyToID("_Pulse"), SweepId = Shader.PropertyToID("_Sweep");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Current = null; shader = null; }

        // ------------------------------------------------------------ showing a place
        /// <summary>You have just been put down in front of a shop, a lobby, a home or a counter.</summary>
        internal static void ShowDoorstep(SidTownOverview.Pick step, string name)
        {
            if (step == null || !step.outside) return;
            var door = step.outside.position;
            var to = Flat(step.faces - door);
            if (to.sqrMagnitude < 0.01f) to = -Flat(step.outside.forward);
            to.Normalize();
            var mine = step.kind == SidTownOverview.PickKind.YourHome && SidHousing.I ? SidHousing.I.Mine : null;
            Area area;
            var estate = step.store ? step.store.GetComponent<SidGraceHouse>() : null;
            if (mine != null && mine.model && FromRenderers(mine.model, mine.plot.Rotation, out area)) { area.source = "house"; area.wall = Wall(area); }
            else if (estate && estate.building && Estate(estate.building, out area)) { }
            else if (!FindBuilding(door, to, step.store ? step.store.id : null, out area)) area = Doorway(door, to);
            Show(area, name);
        }

        /// <summary>You have just been put down at an outdoor sight of the town's layout.</summary>
        internal static void ShowLandmark(string id, Vector3 at, float yaw, string name)
        {
            var ahead = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            // the Wharf Cafe's window is in the wall of a building; the other sights are out in the open
            if (id == "wharfcafe" && FindBuilding(at, ahead, null, out var cafe)) { Show(cafe, name); return; }
            if (id == BandshellId && Bandshell(at, out var stage)) { Show(stage, name); return; }
            float radius = 2.4f;
            if (id == "roundabout") { SidCozyData.Load(); radius = SidCozyData.RoundaboutR + 0.6f; }
            else if (id == "park_lawn") radius = 5f;
            Show(Spot(at, radius, "sight"), name);
        }

        /// <summary>The taxi's quick fade put you down at one of its stops: the building the stop looks at, else the stop.</summary>
        internal static void ShowTaxiStop(SidCozyData.Place stop, Vector3 stand)
        {
            var to = Flat(stop.look - stand); float far = to.magnitude;
            if (far > 0.5f && far < 30f)
            {
                to /= far;
                if (FindBuilding(stand + to * Mathf.Max(0, far - 6f), to, null, out var b)) { Show(b, stop.label); return; }
            }
            Show(Spot(stand, 2.4f, "stop"), stop.label);
        }

        static void Show(Area area, string name)
        {
            Clear();
            if (!shader) shader = Resources.Load<Shader>("Fx/SidArrivalGlow");
            if (!shader || !shader.isSupported) { Debug.LogWarning("arrival: Resources/Fx/SidArrivalGlow is missing or not supported"); return; }
            var h = new GameObject("Arrival highlight").AddComponent<SidArrivalHighlight>();
            Current = h; h.Place = area; h.PlaceName = name;
            h.waitUntil = Time.unscaledTime + 6f;
            h.from = SidPlayer.I ? SidPlayer.I.transform.position : area.origin;
            h.Build();
            Debug.Log("ARRIVAL: " + name + " lights up (" + area.source + ", " + (area.building
                ? (area.halfWidth * 2).ToString("F1") + " x " + area.depth.ToString("F1") + " x " + area.height.ToString("F1") + " m" : "radius " + area.radius.ToString("F1") + " m") + ") at " + area.origin.ToString("F1"));
        }

        /// <summary>Put it out now.</summary>
        public static void Clear()
        {
            if (!Current) return;
            var old = Current; Current = null;
            old.gameObject.SetActive(false); Destroy(old.gameObject);
        }

        // ------------------------------------------------------------ finding the building
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        static Area Spot(Vector3 at, float radius, string source)
        {
            return new Area { origin = Ground(at), facing = Quaternion.identity, radius = radius, source = source };
        }
        /// <summary>No building was found behind the door: the front of it, about a shop's size.</summary>
        static Area Doorway(Vector3 door, Vector3 to) => new Area { building = true, origin = Ground(door + to * 2f), facing = Quaternion.LookRotation(-to), halfWidth = 4.5f, height = 7f, depth = 9f, source = "doorway" };
        /// <summary>Your own feet say how high the ground is there (a ray from above finds awnings, benches and people first).</summary>
        static Vector3 Ground(Vector3 p) { if (SidPlayer.I) p.y = SidPlayer.I.transform.position.y; return p; }

        /// <summary>The building in front of someone standing at <paramref name="door"/> and looking <paramref name="to"/>.</summary>
        static bool FindBuilding(Vector3 door, Vector3 to, string shop, out Area area)
        {
            // one of the town's own buildings: the kit storefronts, venues, flats and houses each stand on their own
            foreach (var root in Roots())
            {
                Transform best = null; float size = float.MaxValue;
                foreach (Transform b in root)
                {
                    if (!b.gameObject.activeInHierarchy || Flat(b.position - door).sqrMagnitude > 60 * 60) continue;
                    if (!WorldBounds(b, out var w)) continue;
                    if (!Covers(w, door + to * 4.5f) && !Covers(w, door + to * 6.5f)) continue;
                    float s = w.size.x * w.size.z;
                    if (s < size) { size = s; best = b; }
                }
                if (best && FromRenderers(best, Snap(best.eulerAngles.y, -to), out area)) 
                {
                    area.source = "building " + best.name;
                    // (a kit building's own origin is on its front wall)
                    bool square = Vector3.Dot(best.forward, area.facing * Vector3.forward) > 0.9f;
                    area.wall = square ? Mathf.Clamp(Vector3.Dot(best.position - area.origin, area.facing * Vector3.forward), -area.depth / 2, 0) : Wall(area);
                    return true;
                }
            }
            // a shop in one of the merged blocks: the layout says how wide and deep its part is
            var poi = shop != null && SidWorld.I ? SidWorld.I.Poi("shop", shop) : null;
            var sz = poi?.L("size");
            if (sz != null && sz.Count >= 2 && poi.Has("inside"))
            {
                float w = Number(sz[0]), d = Number(sz[1]); var facing = Snap(poi.F("yaw") + 180f, -to);
                area = Block(poi.V3("inside"), facing, w + 0.6f, d, door, "layout"); return true;      // (its side walls stand just outside its size)
            }
            // a solid block of the old town (the Wharf Cafe)
            foreach (var c in Physics.OverlapSphere(door + to * 4.5f + Vector3.up * 1.5f, 0.3f, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore))
            {
                if (!(c is BoxCollider box)) continue;
                var s = Vector3.Scale(box.size, box.transform.lossyScale);
                if (Mathf.Abs(s.y) < 2.4f || Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)) > 45 || Mathf.Min(Mathf.Abs(s.x), Mathf.Abs(s.z)) < 3) continue;
                var facing = Snap(box.transform.eulerAngles.y, -to);
                bool turned = Mathf.Abs(Vector3.Dot(facing * Vector3.forward, box.transform.right)) > 0.7f;
                area = Block(box.bounds.center, facing, Mathf.Abs(turned ? s.z : s.x), Mathf.Abs(turned ? s.x : s.z), door, "block"); return true;
            }
            area = default; return false;
        }

        static IEnumerable<Transform> Roots()
        {
            var town = GameObject.Find("Sidney (town)");
            if (!town) yield break;
            foreach (var path in new[] { "Cozy town/Cozy buildings", "Storybook buildings", "Meshy town expansion" })
            {
                var t = town.transform.Find(path);
                if (t) yield return t;
            }
        }
        static float Number(object o) => Convert.ToSingle(o);
        static bool Covers(Bounds b, Vector3 p) => p.x > b.min.x && p.x < b.max.x && p.z > b.min.z && p.z < b.max.z;
        /// <summary>The side of something turned to <paramref name="yaw"/> that looks most nearly <paramref name="towards"/>.</summary>
        static Quaternion Snap(float yaw, Vector3 towards)
        {
            float want = Quaternion.LookRotation(towards).eulerAngles.y;
            return Quaternion.Euler(0, yaw + Mathf.Round(Mathf.DeltaAngle(yaw, want) / 90f) * 90f, 0);
        }

        /// <summary>The parts of a building that count: what stands up, above the town's ground (rooms are far below it).</summary>
        static IEnumerable<Bounds> Parts(Transform root)
        {
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled) continue;
                var b = r.bounds;
                if (b.size.y < 0.4f || b.max.y < 0.5f) continue;
                yield return b;
            }
        }
        static bool WorldBounds(Transform root, out Bounds all)
        {
            all = default; bool any = false;
            foreach (var b in Parts(root)) { if (any) all.Encapsulate(b); else { all = b; any = true; } }
            return any;
        }

        /// <summary>The box round a building's own pieces.</summary>
        static bool FromRenderers(Transform root, Quaternion facing, out Area area)
        {
            area = default;
            var turn = Quaternion.Inverse(facing); Vector3 lo = Vector3.one * float.MaxValue, hi = -lo; bool any = false;
            bool grid = Mathf.Abs(Mathf.DeltaAngle(facing.eulerAngles.y, Mathf.Round(facing.eulerAngles.y / 90f) * 90f)) < 1f;
            void Add(Vector3 p) { p = turn * p; lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); any = true; }
            if (grid) foreach (var b in Parts(root)) { Add(b.min); Add(b.max); }
            else
                // turned off the town's grid: a world-aligned box would be too big, so each mesh's own corners count
                foreach (var f in root.GetComponentsInChildren<MeshFilter>())
                {
                    var r = f.GetComponent<MeshRenderer>();
                    if (!f.sharedMesh || !r || !r.enabled || r.bounds.size.y < 0.4f || r.bounds.max.y < 0.5f) continue;
                    var b = r.localBounds;
                    for (int i = 0; i < 8; i++) Add(f.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))));
                }
            if (!any) return false;
            var size = hi - lo;
            if (size.x < 2 || size.x > 60 || size.z < 2 || size.z > 60 || size.y < 2) return false;
            var front = facing * new Vector3((lo.x + hi.x) / 2, 0, hi.z);
            front = Ground(front);
            area = new Area { building = true, origin = front, facing = facing, halfWidth = size.x / 2 + 0.1f, height = hi.y - front.y + 0.2f, depth = size.z + 0.1f };
            return true;
        }

        /// <summary>The front wall of a box, felt out from the street: how far behind the front of the box it stands.</summary>
        static float Wall(Area a)
        {
            var hits = new List<float>();
            for (int i = -2; i <= 2; i++)
            {
                var p = a.origin + a.facing * new Vector3(i * 0.33f * a.halfWidth, 1.3f, 0.2f);
                if (Physics.Raycast(p, a.facing * Vector3.back, out var hit, 8f, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore)) hits.Add(0.2f - hit.distance);
            }
            hits.Sort();
            return hits.Count == 0 ? 0 : Mathf.Min(0, hits[hits.Count / 2]);
        }

        /// <summary>Grace's House: its model includes the whole garden, so the house itself comes from the kit's measures.</summary>
        static bool Estate(Transform building, out Area area)
        {
            area = default;
            var file = Resources.Load<TextAsset>("sidney_buildings_meta");
            var all = file ? SidneyJson.Parse(file.text) as Dictionary<string, object> : null;
            if (all == null || !all.TryGetValue(SidGraceHouse.Kit, out var o) || !(o is Dictionary<string, object> kit)) return false;
            float porch = kit.F("porch"); var facing = Quaternion.Euler(0, building.eulerAngles.y, 0);
            var front = Ground(building.position + facing * Vector3.forward * porch);
            area = new Area { building = true, origin = front, facing = facing, halfWidth = kit.F("w") / 2 + 0.6f, height = kit.F("h") + 0.8f, depth = kit.F("d") + porch + 0.6f, wall = -1.2f, source = "estate" };
            return true;
        }

        internal const string BandshellId = "bandshell";
        /// <summary>The bandshell beside its lookout spot in the park: a ring round the whole stage of the town's layout (its front is
        /// a curve, so a straight line at its foot would be under the boards).</summary>
        internal static bool Bandshell(Vector3 at, out Area area)
        {
            area = default;
            var solids = SidWorld.I && SidWorld.I.layout != null ? SidWorld.I.layout.L("colliders") : null;
            if (solids == null) return false;
            foreach (var o in solids)
            {
                if (!(o is Dictionary<string, object> c) || c.S("kind") != "solid" || !c.Has("c")) continue;
                var centre = c.V3("c"); var s = c.V3("s"); var to = Flat(centre - at);
                if (to.magnitude > 12 || s.x < 8 || s.y > 2) continue;
                area = Spot(centre, 7f, "stage"); return true;
            }
            return false;
        }

        /// <summary>A known footprint whose height is felt out from above.</summary>
        static Area Block(Vector3 centre, Quaternion facing, float width, float depth, Vector3 door, string source)
        {
            float ground = Ground(door).y, top = ground + 4f;
            for (int x = -1; x <= 1; x++) for (int z = -2; z <= 2; z++)
            {
                var p = centre + facing * new Vector3(x * width * 0.35f, 0, z * depth * 0.2f); p.y = ground + 32f;
                if (Physics.Raycast(p, Vector3.down, out var hit, 32f, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore)) top = Mathf.Max(top, hit.point.y);
            }
            var front = centre + facing * Vector3.forward * (depth / 2 + 0.3f); front.y = ground;
            return new Area { building = true, origin = front, facing = facing, halfWidth = width / 2 + 0.3f, height = top - ground + 1f, depth = depth + 0.6f, wall = -0.3f, source = source };
        }

        // ------------------------------------------------------------ drawing it
        void Build()
        {
            var a = Place;
            transform.SetPositionAndRotation(a.origin, a.facing);
            mat = new Material(shader) { name = "Arrival glow", hideFlags = HideFlags.DontSave };
            mat.SetMatrix("_ToPlace", Matrix4x4.TRS(a.origin, a.facing, Vector3.one).inverse);
            mat.SetFloat(FadeId, 0);
            if (a.building)
            {
                mat.SetFloat("_Mode", 0);
                mat.SetVector("_Half", new Vector4(a.halfWidth, a.height, a.depth, 0));
                mat.SetFloat("_Wall", a.wall);
                Add("Volume", Box(new Vector3(0, a.height / 2, -a.depth / 2), new Vector3(a.halfWidth * 2 + 3, a.height + 3, a.depth + 6)), mat);
            }
            else
            {
                mat.SetFloat("_Mode", 1); mat.SetFloat("_Radius", a.radius);
                Add("Ring", Box(Vector3.zero, new Vector3(a.radius * 2 + 1, 2.4f, a.radius * 2 + 1)), mat);
                curtain = new Material(shader) { name = "Arrival curtain", hideFlags = HideFlags.DontSave };
                curtain.SetFloat("_Mode", 2); curtain.SetFloat(FadeId, 0);
                curtain.SetFloat("_Cull", (float)CullMode.Front);     // only its far side: nothing in front of you
                curtain.SetFloat("_ZTest", (float)CompareFunction.LessEqual);
                Add("Curtain", Band(a.radius - 0.12f, 0.9f), curtain);
            }
        }

        void Add(string name, Mesh mesh, Material m)
        {
            var go = new GameObject(name) { layer = 2 };             // Ignore Raycast: it is light, nothing to click or bump into
            go.transform.SetParent(transform, false);
            meshes.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        static Mesh Box(Vector3 centre, Vector3 size)
        {
            var v = new Vector3[8];
            for (int i = 0; i < 8; i++) v[i] = centre + Vector3.Scale(size / 2, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            var m = new Mesh { name = "Arrival box", vertices = v, triangles = new[] {
                0, 2, 1, 1, 2, 3,  4, 5, 6, 5, 7, 6,  0, 1, 4, 1, 5, 4,  2, 6, 3, 3, 6, 7,  0, 4, 2, 2, 4, 6,  1, 3, 5, 3, 7, 5 } };
            m.RecalculateBounds(); return m;
        }
        /// <summary>An upright band round the ring, uv.y 0 at the ground.</summary>
        static Mesh Band(float radius, float high)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(radius * 14), 40, 120); var v = new Vector3[(n + 1) * 2]; var uv = new Vector2[v.Length]; var t = new int[n * 6];
            for (int i = 0; i <= n; i++)
            {
                float a = i * Mathf.PI * 2 / n; var p = new Vector3(Mathf.Cos(a) * radius, 0.02f, Mathf.Sin(a) * radius);
                v[i * 2] = p; v[i * 2 + 1] = p + Vector3.up * high; uv[i * 2] = Vector2.zero; uv[i * 2 + 1] = Vector2.up;
                if (i == n) break;
                int k = i * 6, b = i * 2; t[k] = b; t[k + 1] = b + 1; t[k + 2] = b + 2; t[k + 3] = b + 2; t[k + 4] = b + 1; t[k + 5] = b + 3;
            }
            var m = new Mesh { name = "Arrival band", vertices = v, uv = uv, triangles = t }; m.RecalculateBounds(); return m;
        }

        // ------------------------------------------------------------ its few seconds
        void Update()
        {
            var g = SidGame.I; var pl = SidPlayer.I;
            if (started < 0)
            {
                // the teleport's own fade first
                if (g && g.Mode == SidGame.GameMode.Play) started = Time.unscaledTime + Delay;
                else { if (!g || Time.unscaledTime > waitUntil) Clear(); return; }
            }
            float t = Time.unscaledTime - started;
            bool gone = !g || !pl || pl.InInterior || Flat(pl.transform.position - from).sqrMagnitude > LeaveAt * LeaveAt
                || g.Mode == SidGame.GameMode.Overview || g.Mode == SidGame.GameMode.Photo || g.Mode == SidGame.GameMode.Decorate || g.Mode == SidGame.GameMode.Menu || g.Mode == SidGame.GameMode.Minigame;
            if (gone || t >= Life) { if (Current == this) Clear(); else Destroy(gameObject); return; }
            Pose(t, SidSave.Settings != null && SidSave.Settings.reduceMotion);
        }

        void Pose(float t, bool still)
        {
            Strength = t <= 0 ? 0 : Mathf.SmoothStep(0, 1, t / FadeIn) * Mathf.SmoothStep(0, 1, (Life - t) / FadeOut);
            // a slow breath, and the light climbs twice
            float pulse = still ? 0.5f : 0.5f + 0.5f * Mathf.Sin(t * 3f), sweep = -10f;
            float round = t % (SweepTime + SweepGap) / SweepTime;
            if (!still && t > 0 && t < 2 * (SweepTime + SweepGap) && round < 1)
                sweep = Place.building ? Mathf.Lerp(-1f, Place.height + 2.5f, Mathf.SmoothStep(0, 1, round)) : Mathf.Max(0.01f, round);
            if (SidPlayer.I) mat.SetVector("_You", Quaternion.Inverse(Place.facing) * (SidPlayer.I.transform.position - Place.origin));
            Apply(mat, pulse, sweep); Apply(curtain, pulse, sweep);
        }
        void Apply(Material m, float pulse, float sweep)
        {
            if (!m) return;
            m.SetFloat(FadeId, Strength); m.SetFloat(PulseId, pulse); m.SetFloat(SweepId, sweep);
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            if (mat) Destroy(mat);
            if (curtain) Destroy(curtain);
            foreach (var m in meshes) if (m) Destroy(m);
        }
    }
}
