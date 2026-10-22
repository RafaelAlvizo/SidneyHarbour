using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A picture or fitting that came with a house: nothing else can hang over it (wall-local metres).</summary>
    public struct SidFixedDecor { public int wall; public float from, to, bottom, top; }

    /// <summary>The starter cottage as a SidHomeContext (Update 2.0), built once at runtime from the hand-measured
    /// Resources/sidney_cottage.json and SidWorld's home frame: rooms, walls with their doors and windows,
    /// keep-clear walkways, the starter layout and the renderers the cut-away hides.  The cottage is a walk-in
    /// house in the town (no SidRoom), so its interior walls - which the chunk merges into Home_Interior (both
    /// partitions) and Home_Floor (the porch posts) - are split into separate renderers once, and the fittings
    /// SidneyPolish hung by raycast are tidied: pendants meet the real ceiling, pictures that landed on a window
    /// come down, and the kitchen gets a pendant over the table.</summary>
    public static class SidDecorCottage
    {
        public class Starter { public string item, mount; public Vector3 pos; public float yaw; public bool hasWas; public Vector3 was; }
        public static readonly List<Starter> Starters = new List<Starter>();
        public static readonly List<SidFixedDecor> Fixed = new List<SidFixedDecor>();
        /// <summary>Every cottage renderer that may carry the M_Interior / M_Floor paint slots.</summary>
        public static readonly List<Renderer> Paintable = new List<Renderer>();
        static Dictionary<string, object> data; static bool loaded;
        static float yawOffset = 180;
        static SidHomeContext ctx;
        static readonly List<string> wallIds = new List<string>();

        /// <summary>Read Resources/sidney_cottage.json once (fills <see cref="Starters"/>).</summary>
        public static bool Load()
        {
            if (loaded) return data != null;
            loaded = true;
            var ta = Resources.Load<TextAsset>("sidney_cottage");
            if (!ta) { Debug.LogError("decor: Resources/sidney_cottage.json is missing - the cottage can't be decorated"); return false; }
            data = (Dictionary<string, object>)SidneyJson.Parse(ta.text);
            yawOffset = data.F("yawOffset", 180);
            Starters.Clear();
            foreach (var o in data.L("starter"))
            {
                var d = (Dictionary<string, object>)o; var it = SidCatalog.Get(d.S("item"));
                var st = new Starter { item = d.S("item"), pos = d.V3("pos"), yaw = d.F("yaw") };
                st.mount = d.S("mount", it != null && (it.mount == "rug" || it.mount == "wall") ? it.mount : "floor");
                var was = d.L("was");
                if (was != null && was.Count == 3) { st.hasWas = true; st.was = new Vector3((float)(double)was[0], (float)(double)was[1], (float)(double)was[2]); }
                Starters.Add(st);
            }
            return true;
        }

        /// <summary>The cottage interior frame in the world (origin on the floor at the middle, yaw).</summary>
        public static bool Frame(out Vector3 origin, out float yaw)
        {
            origin = Vector3.zero; yaw = 0;
            var w = SidWorld.I; if (!w || !Load()) return false;
            origin = new Vector3(w.homeCenter.x, w.homeFloor, w.homeCenter.z);
            yaw = w.homeYaw + yawOffset;
            return true;
        }
        public static Vector3 ToLocal(Vector3 world, Vector3 origin, float yaw) => Quaternion.Euler(0, -yaw, 0) * (world - origin);
        public static Vector3 ToWorld(Vector3 local, Vector3 origin, float yaw) => origin + Quaternion.Euler(0, yaw, 0) * local;

        /// <summary>The cottage's home context (built the first time; the save list and paint are attached by SidHome).</summary>
        public static SidHomeContext Context(Transform parent)
        {
            if (ctx != null && ctx.frame) return ctx;
            if (!Frame(out var origin, out var yaw)) return null;
            var w = SidWorld.I;
            var exp = data.D("expect");
            if (exp != null)
            {
                var c = SidneyJson.ToV2(exp.L("center"));
                if (Vector2.Distance(c, new Vector2(w.homeCenter.x, w.homeCenter.z)) > 0.05f || Mathf.Abs(exp.F("floor") - w.homeFloor) > 0.05f)
                    Debug.LogWarning("decor: the cottage moved in sidney_layout.json; re-measure Resources/sidney_cottage.json (walls, doors, starter layout)");
            }
            var frame = new GameObject("Cottage interior").transform;
            frame.SetParent(parent, false);
            frame.SetPositionAndRotation(origin, Quaternion.Euler(0, yaw, 0));
            var L = frame.gameObject.AddComponent<SidInteriorLayout>();
            L.houseType = "cottage";
            var size = data.L("size"); if (size != null) L.size = SidneyJson.ToV2(size);
            L.ceiling = data.F("ceiling", 2.89f);
            foreach (var o in data.L("rooms"))
            {
                var d = (Dictionary<string, object>)o; var r = d.L("rect");
                L.rooms.Add(Rect.MinMaxRect(F(r[0]), F(r[1]), F(r[2]), F(r[3]))); L.roomNames.Add(d.S("name"));
            }
            wallIds.Clear();
            foreach (var o in data.L("walls"))
            {
                var d = (Dictionary<string, object>)o;
                var seg = new SidWallSeg { a = SidneyJson.ToV2(d.L("a")), b = SidneyJson.ToV2(d.L("b")), inward = SidneyJson.ToV2(d.L("inward")).normalized, height = d.F("height", L.ceiling), openings = new List<SidOpening>() };
                foreach (var oo in d.L("openings") ?? new List<object>())
                {
                    var od = (Dictionary<string, object>)oo;
                    seg.openings.Add(new SidOpening { from = od.F("from"), to = od.F("to"), bottom = od.F("bottom"), top = od.F("top"), door = od.B("door") });
                }
                L.walls.Add(seg); wallIds.Add(d.S("id"));
            }
            foreach (var o in data.L("keepClear"))
            {
                var r = ((Dictionary<string, object>)o).L("rect");
                L.keepClear.Add(Rect.MinMaxRect(F(r[0]), F(r[1]), F(r[2]), F(r[3])));
            }
            var arrive = data.D("arrive"); var outside = data.D("outside");
            var at = new GameObject("Arrive").transform; at.SetParent(frame, false);
            at.localPosition = arrive.V3("pos"); at.localRotation = Quaternion.Euler(0, arrive.F("yaw"), 0);
            L.arrive = at;
            var furniture = new GameObject("Furniture").transform; furniture.SetParent(frame, false);
            ctx = new SidHomeContext
            {
                id = "cottage", label = "Your cottage", frame = frame, layout = L, furnitureRoot = furniture, room = null,
                items = SidSave.State.home,
                getWallTint = () => SidSave.State.wallTint, getFloorTint = () => SidSave.State.floorTint,
                setWallTint = c => SidSave.State.wallTint = c, setFloorTint = c => SidSave.State.floorTint = c,
            };
            ctx.entrance = new SidSpawn { pos = at.position + Vector3.up * 0.05f, yaw = at.eulerAngles.y };
            var op = ctx.ToWorld(outside.V3("pos")); op.y = SidCozyData.Ground(op, w.homeDoor.y) + 0.05f;
            ctx.outside = new SidSpawn { pos = op, yaw = ctx.YawToWorld(outside.F("yaw")) };
            Renderers(L);
            Fittings(L);
            Debug.Log("decor: cottage context - " + L.rooms.Count + " rooms, " + L.walls.Count + " wall faces, " + L.wallRenderers.Count + " cut-away renderers, " + Fixed.Count + " fixed pictures");
            return ctx;
        }
        static float F(object o) => o is double d ? (float)d : 0f;

        static Vector3 NormalOf(SidInteriorLayout L, string id)
        {
            int i = wallIds.IndexOf(id);
            return i < 0 ? Vector3.zero : new Vector3(L.walls[i].inward.x, 0, L.walls[i].inward.y);
        }

        static MeshRenderer Find(string name)
        {
            var chunk = GameObject.Find("Sidney_Home");
            var t = chunk ? chunk.transform.Find(name) : null;
            var go = t ? t.gameObject : GameObject.Find(name);
            return go ? go.GetComponent<MeshRenderer>() : null;
        }

        // ------------------------------------------------------------ cut-away renderers
        static void Renderers(SidInteriorLayout L)
        {
            Paintable.Clear();
            foreach (var o in data.L("renderers"))
            {
                var d = (Dictionary<string, object>)o;
                var src = Find(d.S("source"));
                if (!src) { Debug.LogWarning("decor: cottage renderer " + d.S("source") + " not found"); continue; }
                Paintable.Add(src);
                if (d.S("role") == "ceiling") { L.ceilingRenderers.Add(src); continue; }
                if (d.Has("wall")) { L.wallRenderers.Add(src); L.wallRendererInward.Add(NormalOf(L, d.S("wall"))); continue; }
                var parts = d.L("parts"); if (parts == null) continue;
                var spec = new List<(string wall, Rect box, float above)>();
                foreach (var p in parts)
                {
                    var pd = (Dictionary<string, object>)p; var b = pd.L("box");
                    spec.Add((pd.S("wall"), Rect.MinMaxRect(F(b[0]), F(b[1]), F(b[2]), F(b[3])), pd.F("aboveY", -99f)));
                }
                var made = Split(src, L.transform, spec);
                for (int i = 0; i < made.Count; i++)
                {
                    if (!made[i]) continue;
                    L.wallRenderers.Add(made[i]); L.wallRendererInward.Add(NormalOf(L, spec[i].wall)); Paintable.Add(made[i]);
                }
            }
        }

        /// <summary>Cut a merged mesh into one renderer per part (triangles whose corners all lie in the part's
        /// frame-local box, optionally reaching above a height) plus the remainder, keeping materials, UVs and
        /// vertex colours.  Done once; the source keeps whatever is left.</summary>
        static List<MeshRenderer> Split(MeshRenderer src, Transform frame, List<(string wall, Rect box, float above)> parts)
        {
            var made = new List<MeshRenderer>();
            for (int i = 0; i < parts.Count; i++) made.Add(null);
            var mf = src.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
            if (!mesh) return made;
            if (!mesh.isReadable)
            {
                // can't cut it: the whole renderer goes with the first part, so it still hides with that wall
                Debug.LogWarning("decor: " + src.name + " is not readable; it hides as one piece");
                made[0] = src; return made;
            }
            var verts = mesh.vertices;
            var m = frame.worldToLocalMatrix * src.transform.localToWorldMatrix;
            var lv = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) lv[i] = m.MultiplyPoint3x4(verts[i]);
            int subs = mesh.subMeshCount, n = parts.Count;
            var buckets = new List<int>[n + 1, subs];
            for (int b = 0; b <= n; b++) for (int s = 0; s < subs; s++) buckets[b, s] = new List<int>();
            const float tol = 0.015f;
            for (int s = 0; s < subs; s++)
            {
                var tris = mesh.GetTriangles(s);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int dest = n;
                    for (int p = 0; p < n && dest == n; p++)
                    {
                        var box = parts[p].box; bool inside = true; float top = float.MinValue;
                        for (int k = 0; k < 3; k++)
                        {
                            var v = lv[tris[t + k]]; top = Mathf.Max(top, v.y);
                            if (v.x < box.xMin - tol || v.x > box.xMax + tol || v.z < box.yMin - tol || v.z > box.yMax + tol) { inside = false; break; }
                        }
                        if (inside && top > parts[p].above) dest = p;
                    }
                    var list = buckets[dest, s]; list.Add(tris[t]); list.Add(tris[t + 1]); list.Add(tris[t + 2]);
                }
            }
            var mats = src.sharedMaterials;
            Mesh Build(int b, string name, out Material[] used)
            {
                var keep = new List<int>();
                for (int s = 0; s < subs; s++) if (buckets[b, s].Count > 0) keep.Add(s);
                used = new Material[keep.Count];
                if (keep.Count == 0) return null;
                var o = new Mesh { name = name, indexFormat = mesh.indexFormat };
                o.vertices = verts;
                int vc = verts.Length;
                var nrm = mesh.normals; if (nrm.Length == vc) o.normals = nrm;
                var tan = mesh.tangents; if (tan.Length == vc) o.tangents = tan;
                var col = mesh.colors32; if (col.Length == vc) o.colors32 = col;
                var uv = mesh.uv; if (uv.Length == vc) o.uv = uv;
                var uv2 = mesh.uv2; if (uv2.Length == vc) o.uv2 = uv2;
                o.subMeshCount = keep.Count;
                for (int k = 0; k < keep.Count; k++) { o.SetTriangles(buckets[b, keep[k]], k, false); used[k] = keep[k] < mats.Length ? mats[keep[k]] : mats[mats.Length - 1]; }
                o.RecalculateBounds();
                return o;
            }
            for (int p = 0; p < n; p++)
            {
                var pm = Build(p, src.name + "_" + parts[p].wall, out var used);
                if (!pm) continue;
                var go = new GameObject(src.name + "_" + parts[p].wall);
                go.transform.SetParent(src.transform.parent, false);
                go.transform.localPosition = src.transform.localPosition; go.transform.localRotation = src.transform.localRotation; go.transform.localScale = src.transform.localScale;
                go.layer = src.gameObject.layer;
                go.AddComponent<MeshFilter>().sharedMesh = pm;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = used; r.shadowCastingMode = src.shadowCastingMode; r.receiveShadows = src.receiveShadows;
                r.lightProbeUsage = src.lightProbeUsage; r.reflectionProbeUsage = src.reflectionProbeUsage;
                made[p] = r;
            }
            var rest = Build(n, src.name + "_rest", out var restMats);
            if (rest) { mf.sharedMesh = rest; src.sharedMaterials = restMats; }
            else src.enabled = false;
            return made;
        }

        // ------------------------------------------------------------ fittings from SidneyPolish.Home
        static void Fittings(SidInteriorLayout L)
        {
            Fixed.Clear();
            var spec = data.D("fixedDecor"); if (spec == null) return;
            var root = GameObject.Find(spec.S("root", "Cottage polish"));
            if (!root) return;
            float ceilingY = L.transform.position.y + L.ceiling;
            string picture = spec.S("pictures", "Picture");
            var lamps = new List<Transform>();
            foreach (Transform t in root.transform)
            {
                if (t.name == picture) Picture(L, t);
                else if (t.name == "Pendant" || t.name == "Pendant bulb" || t.name == "Room light") lamps.Add(t);
            }
            // pendants: SidneyPolish hung them from a guessed 2.7 m (its ceiling raycast found no collider) and they
            // are static-batched, so they can't be moved: hide them and hang our own from the real ceiling (2.89 m,
            // Home_Roof's inner face), with the room lights moved to match.
            var groups = new List<List<Transform>>();
            foreach (var t in lamps)
            {
                var g = groups.Find(x => Vector2.Distance(new Vector2(x[0].position.x, x[0].position.z), new Vector2(t.position.x, t.position.z)) < 0.25f);
                if (g == null) groups.Add(g = new List<Transform>());
                g.Add(t);
            }
            Material shade = null, glow = null; Light lightTemplate = null;
            foreach (var g in groups)
                foreach (var t in g)
                {
                    var r = t.GetComponent<Renderer>();
                    if (t.name == "Pendant" && r && !shade) shade = r.sharedMaterial;
                    if (t.name == "Pendant bulb" && r && !glow) glow = r.sharedMaterial;
                    if (t.name == "Room light" && !lightTemplate) lightTemplate = t.GetComponent<Light>();
                }
            if (!shade) return;
            var spots = new List<Vector3>();
            foreach (var g in groups)
            {
                if (!g.Exists(t => t.name == "Pendant")) continue;
                var at = new Vector3(g[0].position.x, ceilingY, g[0].position.z);
                foreach (var t in g)
                {
                    var r = t.GetComponent<Renderer>(); if (r) r.enabled = false;
                    if (t.name == "Room light") t.position = at + Vector3.down * PendantLight;
                }
                spots.Add(at);
                Pendant(L, root.transform, at, shade, glow, null);
            }
            // and one over the dining table (the kitchen had none)
            var extra = spec.L("extraPendant");
            if (extra != null)
            {
                var at = L.transform.TransformPoint(new Vector3(F(extra[0]), 0, F(extra[1]))); at.y = ceilingY;
                if (!spots.Exists(s => Vector2.Distance(new Vector2(s.x, s.z), new Vector2(at.x, at.z)) < 1.2f)) Pendant(L, root.transform, at, shade, glow, lightTemplate);
            }
        }

        const float PendantDrop = 0.62f, PendantLight = 0.95f;
        /// <summary>A pendant lamp hanging from a ceiling point: canopy, cord, a cream shade (inside and out) and a
        /// glowing bulb; hidden with the ceiling by the cut-away.</summary>
        static void Pendant(SidInteriorLayout L, Transform parent, Vector3 ceiling, Material shade, Material glow, Light light)
        {
            var go = new GameObject("Pendant (cottage)"); go.transform.SetParent(parent, false); go.transform.position = ceiling;
            // decorate mode keeps tall pieces from standing through the shade
            var lc = L.transform.InverseTransformPoint(ceiling); float drop = PendantDrop + 0.24f;
            L.overhead.Add(new Bounds(lc + Vector3.down * drop / 2, new Vector3(0.56f, drop, 0.56f)));
            var m = new SidDecorMesh();
            var iron = SidUI.Hex("#3B3B44"); var cream = SidUI.Hex("#E8D9BE");
            m.Tube(0, -0.035f, 0.065f, 0.065f, 12, iron, true, true);                       // ceiling canopy
            m.Tube(-0.035f, -PendantDrop, 0.008f, 0.008f, 6, iron, false, false);           // cord
            m.Tube(-PendantDrop, -PendantDrop - 0.03f, 0.03f, 0.05f, 10, iron, true, false);  // socket
            m.Tube(-PendantDrop - 0.01f, -PendantDrop - 0.23f, 0.09f, 0.26f, 18, cream, false, false);
            m.Tube(-PendantDrop - 0.23f, -PendantDrop - 0.01f, 0.255f, 0.085f, 18, cream * 0.82f, false, false);   // inside of the shade
            var body = go.AddComponent<MeshFilter>(); body.sharedMesh = m.Build("Pendant (cottage)");
            var br = go.AddComponent<MeshRenderer>(); br.sharedMaterial = shade; br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            L.ceilingRenderers.Add(br);
            if (glow)
            {
                var bulb = new GameObject("Bulb"); bulb.transform.SetParent(go.transform, false);
                var bm = new SidDecorMesh(); bm.Ball(new Vector3(0, -PendantDrop - 0.12f, 0), 0.065f, Color.white);
                bulb.AddComponent<MeshFilter>().sharedMesh = bm.Build("Pendant bulb (cottage)");
                var rr = bulb.AddComponent<MeshRenderer>(); rr.sharedMaterial = glow; rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                L.ceilingRenderers.Add(rr);
            }
            if (light)
            {
                var lg = new GameObject("Room light (cottage)"); lg.transform.SetParent(parent, false); lg.transform.position = ceiling + Vector3.down * PendantLight;
                var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = light.range; l.intensity = light.intensity; l.color = light.color; l.shadows = LightShadows.None; l.renderMode = light.renderMode;
            }
        }

        static void Picture(SidInteriorLayout L, Transform t)
        {
            var r = t.GetComponent<Renderer>(); if (!r) return;
            var b = r.bounds;
            var c = L.transform.InverseTransformPoint(b.center); var c2 = new Vector2(c.x, c.z);
            int best = -1; float bestD = 0.15f;
            for (int i = 0; i < L.walls.Count; i++)
            {
                var w = L.walls[i]; var u = (w.b - w.a).normalized;
                float s = Vector2.Dot(c2 - w.a, u); if (s < -0.05f || s > w.Length + 0.05f) continue;
                float d = Mathf.Abs(Vector2.Dot(c2 - w.a, w.inward));
                if (d < bestD) { bestD = d; best = i; }
            }
            if (best < 0) return;
            var wall = L.walls[best]; var dir = (wall.b - wall.a).normalized;
            var e = L.transform.InverseTransformVector(b.extents);
            float half = Mathf.Abs(dir.x * e.x) + Mathf.Abs(dir.y * e.z), sc = Vector2.Dot(c2 - wall.a, dir);
            var fd = new SidFixedDecor { wall = best, from = sc - Mathf.Abs(half), to = sc + Mathf.Abs(half), bottom = c.y - Mathf.Abs(e.y), top = c.y + Mathf.Abs(e.y) };
            // SidneyPolish found walls by raycasting the (solid) colliders, so some pictures landed on a window
            foreach (var op in wall.openings)
                if (fd.to > op.from && fd.from < op.to && fd.top > op.bottom && fd.bottom < op.top) { t.gameObject.SetActive(false); return; }
            Fixed.Add(fd);
            L.wallRenderers.Add(r); L.wallRendererInward.Add(new Vector3(wall.inward.x, 0, wall.inward.y));
        }
    }
}
