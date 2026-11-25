using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The garden behind a house's back door: a room of its own (a SidRoom, loaded only while you're in it) high above
    /// the house's lot, open to the town's sky, sun and rain.  The back of the very house you stepped out of stands along the
    /// front edge, its French doors in the middle; from there an empty, freshly mown lawn runs out to tall clipped hedges, with
    /// a wood of the town's trees beyond.  Nothing else is set out: the player lays the garden out in decorate mode (planters,
    /// seating, fountains, trees in pots...).  It grows outwards (sides and back) when the garden is expanded; nothing in the
    /// town moves.  Frame: x across (right looking out of the door), z away from the house, the house's back wall at z = 0.</summary>
    public class SidGardenSpace : MonoBehaviour
    {
        [System.NonSerialized] public SidHomeGarden.Garden rec;
        public Transform frame, statics, decorRoot, arrive;
        public SidInteractable door;
        public Light lamp, moon;
        int builtLevel = -1;
        public int BuiltLevel => builtLevel;
        /// <summary>The landing at the back door: kept clear when decorating.</summary>
        public static readonly Rect Landing = Rect.MinMaxRect(-1.3f, 0, 1.3f, 1.9f);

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
            space.arrive = new GameObject("Into the garden").transform; space.arrive.SetParent(space.frame, false);
            space.arrive.localPosition = new Vector3(0, 0.05f, 1.35f); space.arrive.localRotation = Quaternion.identity;
            var dg = new GameObject("Go inside"); dg.transform.SetParent(space.frame, false);
            dg.transform.localPosition = new Vector3(0, 1.0f, 0.55f);
            var door = dg.AddComponent<SidInteractable>(); door.kind = SidKind.Door; door.id = "garden_back_door"; door.verb = "Go inside"; door.label = ""; door.key = "E"; door.radius = 1.6f; door.interior = true;
            door.available = () => !SidDecor.Active && door.target != null;
            space.door = door;
            return space;
        }

        public SidInteriorLayout Layout => frame ? frame.GetComponent<SidInteriorLayout>() : null;

        /// <summary>(Re)build what depends on the garden's size: ground, hedges, house, colliders, the plan decorating uses.</summary>
        public void Build()
        {
            int level = Mathf.Clamp(rec.data.level, 0, SidGardenRules.MaxLevel);
            if (statics && level == builtLevel) return;
            if (statics) { statics.gameObject.SetActive(false); Destroy(statics.gameObject); }
            builtLevel = level;
            statics = new GameObject("Garden grounds").transform; statics.SetParent(frame, false);
            var L = SidGardenRules.At(level);
            float W = L.w, D = L.d;
            var art = SidGardenArt.I;
            int seed = Seed(rec.key);
            cut.Clear();

            // ---- ground: a mown lawn (lighter and darker stripes), and a meadow out to the horizon under the trees
            Lawn(W, D, art ? art.grass : null);
            Skirt(art ? art.grass : null);
            var floor = statics.gameObject.AddComponent<BoxCollider>();
            floor.center = new Vector3(0, -0.15f, D / 2); floor.size = new Vector3(W + 4, 0.3f, D + 4);

            // ---- the house's back wall along the front edge (the house you came out of), its back door in the middle
            float hx0 = -4, hx1 = 4;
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
                Cut(model, Vector3.forward);            // decorating from the house's side looks through it
            }

            // ---- tall clipped hedges round the other three sides (and either side of the house where the garden is wider)
            float inset = 0.32f;
            Hedge(new Vector3(-W / 2 + inset, 0, 0), new Vector3(-W / 2 + inset, 0, D), art, ref seed, Vector3.right);
            Hedge(new Vector3(W / 2 - inset, 0, 0), new Vector3(W / 2 - inset, 0, D), art, ref seed, Vector3.left);
            Hedge(new Vector3(-W / 2, 0, D - inset), new Vector3(W / 2, 0, D - inset), art, ref seed, Vector3.back);
            if (hx0 > -W / 2 + 0.5f) Hedge(new Vector3(-W / 2, 0, inset), new Vector3(hx0, 0, inset), art, ref seed, Vector3.forward);
            if (hx1 < W / 2 - 0.5f) Hedge(new Vector3(hx1, 0, inset), new Vector3(W / 2, 0, inset), art, ref seed, Vector3.forward);
            Wall(new Vector3(-W / 2 + 0.3f, 1.5f, D / 2), new Vector3(0.6f, 3, D + 1));
            Wall(new Vector3(W / 2 - 0.3f, 1.5f, D / 2), new Vector3(0.6f, 3, D + 1));
            Wall(new Vector3(0, 1.5f, D - 0.3f), new Vector3(W + 1, 3, 0.6f));
            Wall(new Vector3(0, 1.5f, -0.35f), new Vector3(W + 1, 3, 0.7f));

            var rng = new System.Random(seed);
            // ---- a wood all round, so the garden sits in its own green world
            if (art && art.trees != null && art.trees.Length > 0)
            {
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
                        var tree = Prop(prefab, statics, at, (float)rng.NextDouble() * 360, Vector3.one * s, ring == 0);
                        if (ring < 2 && tree) { var n = mid - at; n.y = 0; Cut(tree, n.normalized); }     // (out of the decorating camera's way)
                    }
                }
            }
            // ---- a few wildflowers tucked in at the foot of the hedges (in the strip decorating leaves alone)
            if (art && art.flowers != null && art.flowers.Length > 0)
            {
                for (float x = -W / 2 + 1.6f; x < W / 2 - 1.2f; x += 3.4f)
                    Prop(art.flowers[rng.Next(art.flowers.Length)], statics, new Vector3(x + (float)rng.NextDouble() * 0.6f, 0, D - 0.72f), (float)rng.NextDouble() * 360, Vector3.one * 0.7f, false);
                for (float z = 2.5f; z < D - 1.4f; z += 3.6f)
                {
                    Prop(art.flowers[rng.Next(art.flowers.Length)], statics, new Vector3(-W / 2 + 0.7f, 0, z), (float)rng.NextDouble() * 360, Vector3.one * 0.65f, false);
                    Prop(art.flowers[rng.Next(art.flowers.Length)], statics, new Vector3(W / 2 - 0.7f, 0, z + 1.5f), (float)rng.NextDouble() * 360, Vector3.one * 0.65f, false);
                }
            }

            // ---- a stone landing at the back door, and a warm lamp over it for the evenings
            var k = new SidGardenMesh();
            var prng = new System.Random(seed + 3);
            for (float x = -1.2f; x < 1.21f; x += 0.6f)
                for (float z = 0.08f; z < 1.5f; z += 0.6f)
                    k.Box(new Vector3(x, 0.018f, z + 0.27f), new Vector3(0.57f, 0.036f, 0.57f), Color.Lerp(new Color(0.88f, 0.83f, 0.75f), new Color(0.8f, 0.75f, 0.67f), (float)prng.NextDouble()));
            SidGardenMesh.Show(statics, "Back door landing", k.Build("Garden landing"), SidGardenMesh.Toy, false);
            var lg = new GameObject("Garden lamp"); lg.transform.SetParent(statics, false); lg.transform.localPosition = new Vector3(0, 2.7f, 0.9f);
            lamp = lg.AddComponent<Light>(); lamp.type = LightType.Point; lamp.color = new Color(1f, 0.82f, 0.6f); lamp.range = 10; lamp.intensity = 1.3f; lamp.shadows = LightShadows.None; lamp.enabled = false;
            lamp.renderMode = LightRenderMode.ForcePixel;
            // a soft moonlight over the whole lawn at night, so the far corners read as a garden, not a black hole
            var mg = new GameObject("Garden moonlight"); mg.transform.SetParent(statics, false); mg.transform.localPosition = new Vector3(0, 9f, D * 0.55f);
            moon = mg.AddComponent<Light>(); moon.type = LightType.Point; moon.color = new Color(0.66f, 0.74f, 1f);
            moon.range = Mathf.Sqrt(W * W / 4 + D * D / 4 + 81) * 1.45f; moon.intensity = 0; moon.shadows = LightShadows.None; moon.enabled = false;
            moon.renderMode = LightRenderMode.ForcePixel;

            // ---- the plan decorating works to: one lawn inside the hedges; the landing and the strip along the house stay clear
            var lay = Layout;
            lay.size = new Vector2(W, D); lay.ceiling = 12;
            lay.rooms.Clear(); lay.rooms.Add(Rect.MinMaxRect(-W / 2 + 0.62f, 0.12f, W / 2 - 0.62f, D - 0.62f));
            lay.roomNames.Clear(); lay.roomNames.Add("Garden");
            lay.walls.Clear(); lay.overhead.Clear(); lay.ceilingRenderers.Clear(); lay.wallRenderers.Clear(); lay.wallRendererInward.Clear();
            lay.keepClear.Clear();
            lay.keepClear.Add(Landing);
            lay.keepClear.Add(Rect.MinMaxRect(-W / 2, 0, W / 2, 0.6f));              // the house's back steps and deck
            lay.arrive = arrive; lay.exitDoor = door ? door.transform : null;
            // the house, the hedges and the nearest trees cut away like a room's walls while you decorate
            foreach (var (r, n) in cut) { lay.wallRenderers.Add(r); lay.wallRendererInward.Add(n); }
        }

        readonly List<(Renderer r, Vector3 n)> cut = new List<(Renderer, Vector3)>();
        /// <summary>Let the decorating camera see past this (its renderers hide when the camera is beyond them, inward = n).</summary>
        void Cut(GameObject go, Vector3 inward)
        {
            if (!go) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) cut.Add((r, inward));
        }

        static int Seed(string key) { int s = 17; foreach (var ch in key ?? "") s = s * 31 + ch; return s & 0x7fffffff; }

        /// <summary>A mown lawn: stripes a mower's width across the garden, every other one a shade lighter.</summary>
        void Lawn(float W, float D, Material mat)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var t = new List<int>();
            float x0 = -W / 2 - 1, x1 = W / 2 + 1, z0 = -1, z1 = D + 1, stripe = 1.4f;
            int n = 0;
            for (float x = x0; x < x1 - 0.001f; x += stripe, n++)
            {
                float xa = x, xb = Mathf.Min(x + stripe, x1);
                var c = mat ? (n % 2 == 0 ? Color.white : new Color(0.9f, 0.96f, 0.86f)) : (n % 2 == 0 ? new Color(0.5f, 0.74f, 0.36f) : new Color(0.46f, 0.7f, 0.33f));
                int i = v.Count;
                foreach (var p in new[] { new Vector3(xa, 0, z0), new Vector3(xa, 0, z1), new Vector3(xb, 0, z1), new Vector3(xb, 0, z0) }) { v.Add(p); uv.Add(new Vector2(p.x, p.z) / 3); col.Add(c); }
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
            var mesh = new Mesh { name = "Lawn" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetColors(col); mesh.SetTriangles(t, 0);
            var nn = new Vector3[v.Count]; for (int i = 0; i < nn.Length; i++) nn[i] = Vector3.up; mesh.normals = nn;
            mesh.RecalculateBounds();
            var go = SidGardenMesh.Show(statics, "Lawn", mesh, mat ? mat : SidGardenMesh.Toy, false);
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

        void Wall(Vector3 center, Vector3 size) { var c = statics.gameObject.AddComponent<BoxCollider>(); c.center = center; c.size = size; }

        /// <summary>A hedge from a to b (garden frame, on the ground): the town's hedge tiled along the line, 1.9 m tall.
        /// Without the art: rounded toy blocks.</summary>
        void Hedge(Vector3 a, Vector3 b, SidGardenArt art, ref int seed, Vector3 inward)
        {
            float len = Vector3.Distance(a, b); if (len < 0.3f) return;
            var dir = (b - a) / len; float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            seed++;
            const float height = 1.9f, depth = 0.64f;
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
                    Cut(Prop(art.hedge, statics, at, yaw + (alongX ? 90 : 0), scale, true), inward);
                }
                return;
            }
            var m = new SidGardenMesh();
            int n = Mathf.Max(1, Mathf.CeilToInt(len / 1.2f)); float sg = len / n;
            for (int i = 0; i < n; i++)
            {
                var at = a + dir * (sg * (i + 0.5f));
                m.Box(at + new Vector3(0, height / 2 - 0.1f, 0), new Vector3(depth, height - 0.2f, sg * 1.02f), SidGardenMesh.Hedge, Quaternion.Euler(0, yaw, 0));
                m.Blob(at + new Vector3(0, height - 0.15f, 0), new Vector3(depth * 0.6f, 0.2f, sg * 0.6f), Color.Lerp(SidGardenMesh.Hedge, Color.white, 0.08f), Quaternion.Euler(0, yaw, 0));
            }
            Cut(SidGardenMesh.Show(statics, "Hedge", m.Build("Hedge"), SidGardenMesh.Toy), inward);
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

        void Update()
        {
            if (!lamp) return;
            float night = Shader.GetGlobalFloat("_SidneyNight");
            bool on = night > 0.35f;
            if (lamp.enabled != on) lamp.enabled = on;
            if (moon)
            {
                float m = 0.75f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.25f, 0.8f, night));
                bool mOn = m > 0.01f;
                if (moon.enabled != mOn) moon.enabled = mOn;
                if (mOn) moon.intensity = m;
            }
        }
    }
}
