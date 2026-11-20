using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The full garden behind a house's garden door: a room of its own (a SidRoom, loaded only while you're in it)
    /// high above the house's lot, open to the town's sky, sun and rain.  The back of the very house you came out of stands
    /// along the front edge; a lawn grows out from its back wall, ringed by tall hedges and a wood of the town's trees, with
    /// the raised beds on the left of the path, fruit tree spots on the right, a patio, a garden plan sign and (from the
    /// Kitchen garden) a rain barrel.  It grows outwards (sides and back) when the garden is expanded; nothing in the town
    /// moves.  Frame: x across (right looking out of the door), z away from the house, the house's back wall at z = 0.</summary>
    public class SidGardenSpace : MonoBehaviour
    {
        [System.NonSerialized] public SidHomeGarden.Garden rec;
        public Transform frame, statics, spotRoot, decorRoot, arrive;
        public SidInteractable door, sign;
        public Light lamp;
        int builtLevel = -1; bool builtShaggy;
        readonly Dictionary<int, (GameObject go, SidInteractable use, BoxCollider col)> spots = new Dictionary<int, (GameObject, SidInteractable, BoxCollider)>();
        public int BuiltLevel => builtLevel;
        public IEnumerable<SidInteractable> SpotUses { get { foreach (var s in spots.Values) if (s.use) yield return s.use; } }
        public SidInteractable SpotUse(int id) => spots.TryGetValue(id, out var s) ? s.use : null;

        public static SidGardenSpace Create(SidHomeGarden.Garden g, Vector3 origin, Quaternion rotation, string name)
        {
            var root = new GameObject(name);
            root.SetActive(false);                       // a room: switched on only while someone is in it
            root.transform.SetPositionAndRotation(origin, rotation);
            root.AddComponent<SidRoom>();
            var space = root.AddComponent<SidGardenSpace>();
            space.rec = g;
            space.frame = new GameObject("Garden frame").transform; space.frame.SetParent(root.transform, false);
            space.frame.gameObject.AddComponent<SidInteriorLayout>().houseType = "garden";
            space.decorRoot = new GameObject("Garden decor").transform; space.decorRoot.SetParent(space.frame, false);
            space.spotRoot = new GameObject("Beds").transform; space.spotRoot.SetParent(space.frame, false);
            space.arrive = new GameObject("Into the garden").transform; space.arrive.SetParent(space.frame, false);
            space.arrive.localPosition = new Vector3(0, 0.05f, 1.5f); space.arrive.localRotation = Quaternion.identity;
            return space;
        }

        public SidInteriorLayout Layout => frame ? frame.GetComponent<SidInteriorLayout>() : null;

        /// <summary>(Re)build what depends on the garden's size and the hedges' state: ground, hedges, house, paths, colliders,
        /// layout; then the beds.</summary>
        public void Build()
        {
            var g = rec.data;
            int level = Mathf.Clamp(g.level, 0, SidGardenRules.MaxLevel);
            bool shaggy = SidGardenRules.HedgesOvergrown(g);
            if (statics && level == builtLevel && shaggy == builtShaggy) { RefreshSpots(); return; }
            if (statics) { statics.gameObject.SetActive(false); Destroy(statics.gameObject); }
            builtLevel = level; builtShaggy = shaggy;
            statics = new GameObject("Garden grounds").transform; statics.SetParent(frame, false);
            var L = SidGardenRules.At(level);
            float W = L.w, D = L.d;
            var art = SidGardenArt.I;
            var seed = Seed(rec.key);

            // ---- ground: the lawn, and a meadow running out to the horizon under the trees
            Ground("Lawn", new Rect(-W / 2 - 1, -1, W + 2, D + 2), 0, art ? art.grass : null, new Color(0.5f, 0.74f, 0.36f), true);
            Skirt(art ? art.grass : null);
            var floor = statics.gameObject.AddComponent<BoxCollider>();
            floor.center = new Vector3(0, -0.15f, D / 2); floor.size = new Vector3(W + 4, 0.3f, D + 4);

            // ---- the house's back wall along the front edge (the house you came out of)
            float hx0 = -1.5f, hx1 = 1.5f;
            var type = rec.type;
            if (type != null && type.prefab)
            {
                float doorX = type.hasBackDoor ? type.backDoor.x : type.BodyCentreX;
                var model = Instantiate(type.prefab, statics, false);
                model.name = "House (" + type.label + ")";
                foreach (var c in model.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                model.transform.localRotation = Quaternion.Euler(0, 180, 0);
                model.transform.localPosition = new Vector3(doorX, 0, type.bodyMin.z);
                hx0 = -(type.bodyMax.x - doorX); hx1 = -(type.bodyMin.x - doorX);
                // a plain toy door where the house has no back door of its own (cottages, House 1)
                if (!type.hasBackDoor)
                {
                    var dg = new GameObject("Garden door (outside)"); dg.transform.SetParent(statics, false);
                    dg.transform.localPosition = new Vector3(0, 0, 0.004f); dg.transform.localRotation = Quaternion.Euler(0, 180, 0);
                    SidGardenMesh.Show(dg.transform, "Door", SidGardenDoor.DoorMesh(), SidGardenMesh.Toy);
                }
            }
            else
            {
                var m = new SidGardenMesh();
                m.Box(new Vector3(0, 1.6f, -2), new Vector3(8, 3.2f, 4), new Color(0.95f, 0.9f, 0.82f));
                SidGardenMesh.Show(statics, "House wall", m.Build("House wall"), SidGardenMesh.Toy);
                var dg = new GameObject("Garden door (outside)"); dg.transform.SetParent(statics, false);
                dg.transform.localPosition = new Vector3(0, 0, 0.004f); dg.transform.localRotation = Quaternion.Euler(0, 180, 0);
                SidGardenMesh.Show(dg.transform, "Door", SidGardenDoor.DoorMesh(), SidGardenMesh.Toy);
                hx0 = -4; hx1 = 4;
            }

            // ---- hedges round the other three sides (and either side of the house where the garden is wider than it)
            float inset = 0.32f;
            Hedge(new Vector3(-W / 2 + inset, 0, 0), new Vector3(-W / 2 + inset, 0, D), shaggy, art, ref seed);
            Hedge(new Vector3(W / 2 - inset, 0, 0), new Vector3(W / 2 - inset, 0, D), shaggy, art, ref seed);
            Hedge(new Vector3(-W / 2, 0, D - inset), new Vector3(W / 2, 0, D - inset), shaggy, art, ref seed);
            if (hx0 > -W / 2 + 0.5f) Hedge(new Vector3(-W / 2, 0, inset), new Vector3(hx0, 0, inset), shaggy, art, ref seed);
            if (hx1 < W / 2 - 0.5f) Hedge(new Vector3(hx1, 0, inset), new Vector3(W / 2, 0, inset), shaggy, art, ref seed);
            // invisible walls on the hedge lines and along the house
            Wall(new Vector3(-W / 2 + 0.3f, 1.5f, D / 2), new Vector3(0.6f, 3, D + 1));
            Wall(new Vector3(W / 2 - 0.3f, 1.5f, D / 2), new Vector3(0.6f, 3, D + 1));
            Wall(new Vector3(0, 1.5f, D - 0.3f), new Vector3(W + 1, 3, 0.6f));
            Wall(new Vector3(0, 1.5f, -0.35f), new Vector3(W + 1, 3, 0.7f));

            // ---- a wood all round, so the garden sits in its own green world
            if (art && art.trees != null && art.trees.Length > 0)
            {
                var rng = new System.Random(seed);
                var mid = new Vector3(0, 0, D / 2);
                float baseR = Mathf.Max(W, D) / 2 + 4.5f;
                for (int ring = 0; ring < 3; ring++)
                {
                    int count = 18 + ring * 10; float rad = baseR + ring * 8;
                    for (int i = 0; i < count; i++)
                    {
                        float a = (i + (float)rng.NextDouble() * 0.6f) * Mathf.PI * 2 / count;
                        var at = mid + new Vector3(Mathf.Cos(a) * rad * 1.1f, 0, Mathf.Sin(a) * rad) + new Vector3((float)rng.NextDouble() - 0.5f, 0, (float)rng.NextDouble() - 0.5f) * 4;
                        if (at.z < 1.5f && at.x > hx0 - 3.5f && at.x < hx1 + 3.5f) continue;     // not through the house
                        var prefab = art.trees[rng.Next(art.trees.Length)];
                        float s = 1.1f + (float)rng.NextDouble() * 0.7f + ring * 0.2f;
                        Prop(prefab, statics, at, (float)rng.NextDouble() * 360, Vector3.one * s, ring == 0);
                    }
                }
                // shrubs and flower clumps tucked in at the foot of the hedges (outside the lawn decorating uses)
                if (art.flowers != null && art.flowers.Length > 0)
                {
                    for (float x = -W / 2 + 1.2f; x < W / 2 - 1; x += 2.6f)
                        Prop(art.flowers[rng.Next(art.flowers.Length)], statics, new Vector3(x, 0, D - 0.75f), (float)rng.NextDouble() * 360, Vector3.one * 0.8f, false);
                    for (float z = 1.5f; z < D - 1; z += 3.1f)
                    {
                        Prop(art.flowers[rng.Next(art.flowers.Length)], statics, new Vector3(-W / 2 + 0.72f, 0, z), (float)rng.NextDouble() * 360, Vector3.one * 0.75f, false);
                        Prop(art.flowers[rng.Next(art.flowers.Length)], statics, new Vector3(W / 2 - 0.72f, 0, z + 1.2f), (float)rng.NextDouble() * 360, Vector3.one * 0.75f, false);
                    }
                }
            }

            // ---- patio by the door, stepping stones out to the lawn, the garden sign, the rain barrel, a lamp for the evenings
            var k = new SidGardenMesh();
            var prng = new System.Random(seed + 3);
            for (float x = -1.75f; x < 1.8f; x += 0.7f)
                for (float z = 0.05f; z < 2.2f; z += 0.7f)
                    k.Box(new Vector3(x + 0.35f, 0.02f, z + 0.35f), new Vector3(0.66f, 0.04f, 0.66f), Color.Lerp(new Color(0.86f, 0.8f, 0.71f), new Color(0.77f, 0.71f, 0.62f), (float)prng.NextDouble()));
            for (float z = 2.6f; z < Mathf.Min(D - 1.2f, 3.4f + SidGardenRules.BedPitch * 6); z += 0.68f)
                k.Box(new Vector3(((float)prng.NextDouble() - 0.5f) * 0.12f, 0.015f, z), new Vector3(0.62f, 0.03f, 0.44f), Color.Lerp(new Color(0.84f, 0.79f, 0.71f), new Color(0.76f, 0.71f, 0.63f), (float)prng.NextDouble()), Quaternion.Euler(0, ((float)prng.NextDouble() - 0.5f) * 14, 0));
            // the sign: a post with a little board (a flower painted on it)
            var signAt = new Vector3(1.55f, 0, 2.7f);
            k.Box(signAt + new Vector3(0, 0.55f, 0), new Vector3(0.09f, 1.1f, 0.09f), SidGardenMesh.WoodDark);
            k.Box(signAt + new Vector3(0, 1.08f, 0), new Vector3(0.7f, 0.42f, 0.06f), SidGardenMesh.Wood);
            k.Box(signAt + new Vector3(0, 1.08f, -0.035f), new Vector3(0.6f, 0.32f, 0.01f), new Color(0.97f, 0.93f, 0.84f));
            for (int i = 0; i < 5; i++) { float a = i * Mathf.PI * 2 / 5; k.Blob(signAt + new Vector3(Mathf.Cos(a) * 0.06f - 0.12f, 1.1f + Mathf.Sin(a) * 0.06f, -0.045f), 0.035f, new Color(0.93f, 0.5f, 0.55f)); }
            k.Blob(signAt + new Vector3(-0.12f, 1.1f, -0.05f), 0.03f, new Color(0.98f, 0.82f, 0.3f));
            k.Box(signAt + new Vector3(0.12f, 1.13f, -0.042f), new Vector3(0.2f, 0.025f, 0.006f), new Color(0.5f, 0.42f, 0.38f));
            k.Box(signAt + new Vector3(0.1f, 1.06f, -0.042f), new Vector3(0.16f, 0.025f, 0.006f), new Color(0.5f, 0.42f, 0.38f));
            if (level >= SidGardenRules.RainBarrelLevel)
            {
                var bar = new Vector3(-1.45f, 0, 0.55f);
                k.Blob(bar + new Vector3(0, 0.48f, 0), new Vector3(0.36f, 0.5f, 0.36f), new Color(0.58f, 0.42f, 0.28f));
                k.Disc(bar + new Vector3(0, 0.93f, 0), 0.3f, new Color(0.35f, 0.48f, 0.6f));
                foreach (var y in new[] { 0.22f, 0.72f }) k.Box(bar + new Vector3(0, y, 0), new Vector3(0.74f, 0.05f, 0.74f), new Color(0.35f, 0.33f, 0.32f));
            }
            SidGardenMesh.Show(statics, "Patio, path and sign", k.Build("Garden patio"), SidGardenMesh.Toy);
            var signCol = statics.gameObject.AddComponent<BoxCollider>(); signCol.center = signAt + new Vector3(0, 0.7f, 0); signCol.size = new Vector3(0.75f, 1.4f, 0.2f);
            var sg = new GameObject("Garden plan"); sg.transform.SetParent(statics, false); sg.transform.localPosition = signAt + new Vector3(0, 1.0f, -0.4f);
            sign = sg.AddComponent<SidInteractable>(); sign.kind = SidKind.HomeGarden; sign.id = rec.key + "|sign"; sign.verb = "Read"; sign.label = "Garden plan"; sign.radius = 1.6f;
            sign.available = () => !SidDecor.Active;
            var lg = new GameObject("Garden lamp"); lg.transform.SetParent(statics, false); lg.transform.localPosition = new Vector3(0, 2.7f, 0.9f);
            lamp = lg.AddComponent<Light>(); lamp.type = LightType.Point; lamp.color = new Color(1f, 0.82f, 0.6f); lamp.range = 10; lamp.intensity = 1.3f; lamp.shadows = LightShadows.None; lamp.enabled = false;

            // ---- the way back in
            if (!door)
            {
                var dg = new GameObject("Go inside"); dg.transform.SetParent(frame, false);
                dg.transform.localPosition = new Vector3(0, 1.0f, 0.65f);
                door = dg.AddComponent<SidInteractable>(); door.kind = SidKind.Door; door.id = "garden_back_door"; door.verb = "Go inside"; door.label = ""; door.key = "E"; door.radius = 1.7f; door.interior = true;
                door.available = () => !SidDecor.Active && door.target != null;
            }

            // ---- the plan decorating works to: one lawn (inside the hedges), and what must stay clear
            var lay = Layout;
            lay.size = new Vector2(W, D); lay.ceiling = 12;
            lay.rooms.Clear(); lay.rooms.Add(Rect.MinMaxRect(-W / 2 + 0.62f, 0.12f, W / 2 - 0.62f, D - 0.62f));
            lay.roomNames.Clear(); lay.roomNames.Add("Garden");
            lay.walls.Clear(); lay.overhead.Clear(); lay.ceilingRenderers.Clear(); lay.wallRenderers.Clear(); lay.wallRendererInward.Clear();
            lay.keepClear.Clear();
            lay.keepClear.Add(Rect.MinMaxRect(-1.8f, 0, 1.8f, 2.3f));                         // the patio by the door
            lay.keepClear.Add(Rect.MinMaxRect(-0.5f, 2.3f, 0.5f, Mathf.Min(D - 1.2f, 3.4f + SidGardenRules.BedPitch * 6)));   // the path
            lay.keepClear.Add(Rect.MinMaxRect(signAt.x - 0.5f, signAt.z - 0.35f, signAt.x + 0.5f, signAt.z + 0.65f));
            foreach (var s in SidGardenRules.Spots(level))
            {
                float h = s.tree ? SidGardenRules.TreeRadius + 0.25f : SidGardenRules.BedSize / 2 + 0.3f;
                lay.keepClear.Add(Rect.MinMaxRect(s.pos.x - h, s.pos.y - h, s.pos.x + h, s.pos.y + h));
            }
            lay.arrive = arrive; lay.exitDoor = door ? door.transform : null;

            // the beds of the new size (existing beds keep their places)
            foreach (var kv in spots) if (kv.Value.go) Destroy(kv.Value.go);
            spots.Clear();
            RefreshSpots();
        }

        static int Seed(string key) { int s = 17; foreach (var ch in key ?? "") s = s * 31 + ch; return s & 0x7fffffff; }

        void Ground(string name, Rect r, float y, Material mat, Color fallback, bool shadows)
        {
            var mesh = new Mesh { name = name };
            var v = new[] { new Vector3(r.xMin, y, r.yMin), new Vector3(r.xMin, y, r.yMax), new Vector3(r.xMax, y, r.yMax), new Vector3(r.xMax, y, r.yMin) };
            mesh.vertices = v; mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.uv = new[] { new Vector2(v[0].x, v[0].z) / 3, new Vector2(v[1].x, v[1].z) / 3, new Vector2(v[2].x, v[2].z) / 3, new Vector2(v[3].x, v[3].z) / 3 };
            var col = mat ? Color.white : fallback; col.a = 1;
            mesh.colors = new[] { col, col, col, col };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            var go = SidGardenMesh.Show(statics, name, mesh, mat ? mat : SidGardenMesh.Toy, false);
            go.GetComponent<MeshRenderer>().receiveShadows = true;
        }

        void Skirt(Material mat)
        {
            // a ring from just under the lawn out to the horizon (the far edge melts into the haze)
            const int n = 32; const float R = 1500;
            var mesh = new Mesh { name = "Meadow" };
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var cols = new List<Color>(); var tris = new List<int>();
            var col = mat ? new Color(0.92f, 0.95f, 0.88f) : new Color(0.46f, 0.68f, 0.34f); col.a = 1;
            v.Add(new Vector3(0, -0.03f, 0)); uv.Add(Vector2.zero); cols.Add(col);
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n; var p = new Vector3(Mathf.Cos(a) * R, -0.03f, Mathf.Sin(a) * R);
                v.Add(p); uv.Add(new Vector2(p.x, p.z) / 3); cols.Add(col);
            }
            for (int i = 0; i < n; i++) { tris.Add(0); tris.Add(1 + (i + 1) % n); tris.Add(1 + i); }
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            var nn = new Vector3[v.Count]; for (int i = 0; i < nn.Length; i++) nn[i] = Vector3.up; mesh.normals = nn;
            mesh.RecalculateBounds();
            SidGardenMesh.Show(statics, "Meadow", mesh, mat ? mat : SidGardenMesh.Toy, false);
        }

        void Wall(Vector3 center, Vector3 size)
        {
            var c = statics.gameObject.AddComponent<BoxCollider>(); c.center = center; c.size = size;
        }

        /// <summary>A hedge from a to b (garden frame, on the ground): the town's hedge tiled along the line, 1.9 m tall; a
        /// shaggy hedge stands taller and sprouts sprigs.  Without the art: rounded toy blocks.</summary>
        void Hedge(Vector3 a, Vector3 b, bool shaggy, SidGardenArt art, ref int seed)
        {
            float len = Vector3.Distance(a, b); if (len < 0.3f) return;
            var dir = (b - a) / len; float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            var rng = new System.Random(seed++);
            float height = shaggy ? 2.15f : 1.9f, depth = shaggy ? 0.78f : 0.64f;
            if (art && art.hedge)
            {
                var bnd = PropBounds(art.hedge);
                bool alongX = bnd.size.x >= bnd.size.z;
                float plen = Mathf.Max(0.2f, alongX ? bnd.size.x : bnd.size.z), pdep = Mathf.Max(0.1f, alongX ? bnd.size.z : bnd.size.x);
                int count = Mathf.Max(1, Mathf.CeilToInt(len / Mathf.Max(1.2f, plen)));
                float seg = len / count;
                for (int i = 0; i < count; i++)
                {
                    var at = a + dir * (seg * (i + 0.5f));
                    float sAlong = seg / plen * 1.06f, sUp = height / Mathf.Max(0.1f, bnd.size.y), sDeep = depth / pdep;
                    var scale = alongX ? new Vector3(sAlong, sUp, sDeep) : new Vector3(sDeep, sUp, sAlong);
                    Prop(art.hedge, statics, at, yaw + (alongX ? 90 : 0), scale, true);
                }
            }
            else
            {
                var m = new SidGardenMesh();
                int count = Mathf.Max(1, Mathf.CeilToInt(len / 1.2f)); float seg = len / count;
                for (int i = 0; i < count; i++)
                {
                    var at = a + dir * (seg * (i + 0.5f));
                    m.Box(at + new Vector3(0, height / 2 - 0.1f, 0), new Vector3(depth, height - 0.2f, seg * 1.02f), SidGardenMesh.Hedge, Quaternion.Euler(0, yaw, 0));
                    m.Blob(at + new Vector3(0, height - 0.15f, 0), new Vector3(depth * 0.6f, 0.2f, seg * 0.6f), Color.Lerp(SidGardenMesh.Hedge, Color.white, 0.08f), Quaternion.Euler(0, yaw, 0));
                }
                SidGardenMesh.Show(statics, "Hedge", m.Build("Hedge"), SidGardenMesh.Toy);
            }
            if (shaggy)
            {
                var m = new SidGardenMesh();
                for (float d = 0.4f; d < len; d += 0.55f)
                {
                    var at = a + dir * d + new Vector3(0, height - 0.05f, 0);
                    var side = Vector3.Cross(dir, Vector3.up) * (((float)rng.NextDouble() - 0.5f) * depth);
                    m.Cone(at + side, at + side + new Vector3(((float)rng.NextDouble() - 0.5f) * 0.3f, 0.25f + (float)rng.NextDouble() * 0.25f, ((float)rng.NextDouble() - 0.5f) * 0.3f), 0.06f, new Color(0.36f, 0.56f, 0.28f), 4);
                }
                SidGardenMesh.Show(statics, "Hedge sprigs", m.Build("Hedge sprigs"), SidGardenMesh.Toy, false);
            }
        }

        // ------------------------------------------------------------ props
        static readonly Dictionary<GameObject, Bounds> propBounds = new Dictionary<GameObject, Bounds>();
        /// <summary>A prefab's mesh bounds in its own space.</summary>
        public static Bounds PropBounds(GameObject prefab)
        {
            if (!prefab) return new Bounds(Vector3.up * 0.5f, Vector3.one);
            if (propBounds.TryGetValue(prefab, out var b)) return b;
            bool any = false; var root = prefab.transform.worldToLocalMatrix;
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue;
                var m = root * mf.transform.localToWorldMatrix; var mb = mf.sharedMesh.bounds;
                for (int k = 0; k < 8; k++)
                {
                    var p = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            if (!any) b = new Bounds(Vector3.up * 0.5f, Vector3.one);
            propBounds[prefab] = b;
            return b;
        }
        /// <summary>A copy of a prop standing with the middle of its base at <paramref name="bottom"/> (parent space), turned and
        /// scaled; no colliders.</summary>
        public static GameObject Prop(GameObject prefab, Transform parent, Vector3 bottom, float yaw, Vector3 scale, bool shadows)
        {
            if (!prefab) return null;
            var b = PropBounds(prefab);
            var go = Instantiate(prefab, parent, false);
            go.name = prefab.name;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
            var rot = Quaternion.Euler(0, yaw, 0);
            go.transform.localRotation = rot; go.transform.localScale = scale;
            go.transform.localPosition = bottom - rot * Vector3.Scale(new Vector3(b.center.x, b.min.y, b.center.z), scale);
            return go;
        }

        // ------------------------------------------------------------ beds and what grows in them
        /// <summary>Redraw every bed and tree spot from the record (and each one's prompt).</summary>
        public void RefreshSpots()
        {
            var g = rec.data;
            bool raining = SidHomeGarden.Raining;
            var seen = new HashSet<int>();
            foreach (var s in SidGardenRules.Spots(builtLevel))
            {
                seen.Add(s.id);
                var p = SidGardenRules.Plant(g, s.id);
                if (!spots.TryGetValue(s.id, out var view) || !view.go)
                {
                    var go = new GameObject((s.tree ? "Tree spot " : "Bed ") + s.id); go.transform.SetParent(spotRoot, false);
                    go.transform.localPosition = new Vector3(s.pos.x, 0, s.pos.y);
                    var col = go.AddComponent<BoxCollider>();
                    var ug = new GameObject("Tend"); ug.transform.SetParent(go.transform, false); ug.transform.localPosition = new Vector3(0, 0.5f, 0);
                    var use = ug.AddComponent<SidInteractable>(); use.kind = SidKind.HomeGarden; use.id = rec.key + "|" + s.id; use.radius = s.tree ? 1.7f : 1.3f;
                    use.available = () => !SidDecor.Active;
                    view = (go, use, col);
                    spots[s.id] = view;
                }
                // the mesh
                for (int i = view.go.transform.childCount - 1; i >= 0; i--) { var c = view.go.transform.GetChild(i); if (c.name == "Plants") { c.gameObject.SetActive(false); Destroy(c.gameObject); } }
                var m = new SidGardenMesh();
                bool wet = p != null && (p.watered || raining) && !string.IsNullOrEmpty(p.crop);
                float top;
                if (s.tree) { m.TreeSpot(Vector3.zero, SidGardenRules.TreeRadius * 0.75f, wet); top = 0.04f; }
                else { m.Bed(Vector3.zero, SidGardenRules.BedSize, wet); top = SidGardenMesh.BedTop(); }
                if (p != null)
                {
                    if (p.weeds > 0) m.Weeds(Vector3.zero, s.tree ? 1.4f : SidGardenRules.BedSize, p.weeds, top, s.id + g.nights);
                    m.Plant(Vector3.zero, s.tree ? 1.2f : SidGardenRules.BedSize, p, Seed(rec.key), top);
                }
                SidGardenMesh.Show(view.go.transform, "Plants", m.Build("Garden spot " + s.id), SidGardenMesh.Toy);
                // solid: a bed's frame, a tree's trunk
                bool grownTree = s.tree && p != null && SidGardenRules.Get(p.crop) != null;
                view.col.enabled = !s.tree || grownTree;
                view.col.center = s.tree ? new Vector3(0, 1, 0) : new Vector3(0, 0.13f, 0);
                view.col.size = s.tree ? new Vector3(0.3f, 2, 0.3f) : new Vector3(SidGardenRules.BedSize - 0.05f, 0.26f, SidGardenRules.BedSize - 0.05f);
                Prompt(view.use, s, p, raining);
            }
            foreach (var id in new List<int>(spots.Keys)) if (!seen.Contains(id)) { if (spots[id].go) Destroy(spots[id].go); spots.Remove(id); }
        }

        /// <summary>The prompt says what E does next: pick, pull weeds, trim, plant, water, or just look.</summary>
        public static void Prompt(SidInteractable use, SidGardenRules.Spot s, SidGardenPlant p, bool raining)
        {
            if (!use) return;
            var c = p != null ? SidGardenRules.Get(p.crop) : null;
            if (c == null)
            {
                use.label = s.tree ? "Tree spot" : "Empty bed";
                use.verb = p != null && p.weeds > 0 ? "Pull weeds" : "Plant";
                if (p != null && p.weeds > 0) use.label += " (weedy)";
                return;
            }
            string state = SidGardenRules.Ready(p) ? "ready!" : SidGardenRules.NeedsTrim(p) ? "needs trimming"
                : p.growth >= c.nights ? "growing more" : "night " + p.growth + "/" + c.nights;
            if (!SidGardenRules.Ready(p) && SidGardenRules.Wilting(p)) state += " · wilting";
            else if (!SidGardenRules.Ready(p)) state += p.watered ? " · watered" : raining ? " · rain-watered" : " · thirsty";
            if (p.weeds > 0) state += " · weeds";
            use.label = c.name + " (" + state + ")";
            use.verb = SidGardenRules.Ready(p) ? "Harvest" : p.weeds > 0 ? "Pull weeds" : SidGardenRules.NeedsTrim(p) ? "Trim"
                : SidGardenRules.Thirsty(p, raining) ? "Water" : c.Perennial || c.Tree ? "Tend" : "Check";
        }

        void Update()
        {
            if (!lamp) return;
            bool on = Shader.GetGlobalFloat("_SidneyNight") > 0.35f;
            if (lamp.enabled != on) lamp.enabled = on;
        }
    }
}
