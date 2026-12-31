using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>The outside of a house in colours of your own (SH-099): the walls, the roof, the trim, the front door, the
    /// shutters, the garage door and the stonework.  They are kept with the home's other paints (SidHomePaint, parts from Outside
    /// on), under the design's number instead of a room, so every house design remembers its own outside and a newly bought one
    /// looks like its picture; saving, Undo, the host's check and housemates all work as for the rooms.
    /// A house model is one mesh: a part is known by its material and the colour it was built in.  Painting lays a second set of
    /// vertex colours over it (MeshRenderer.additionalVertexStreams) and marks them with an alpha over 1, which Sidney/Lit takes as
    /// the finished colour; the shared model is never changed, so a neighbour's house of the same design keeps its own look.</summary>
    public static class SidHouseFront
    {
        /// <summary>The designs, in the order their colours are saved by (add new ones at the end), and their models.</summary>
        static readonly string[] Designs = { "primrose", "sagebrook", "rosehip", "house1", "house2", "house3" };
        /// <summary>The models that are painted, which the importer keeps readable (SidneyAssets).</summary>
        public static readonly string[] Kits = { "cozy_cottage_3", "cozy_cottage_9", "cozy_cottage_5", "cozy_house_12", "cozy_house_13", "cozy_house_14" };
        const int Out = SidHomePaint.Outside, Wall = SidHomePaint.OutWall, Roof = SidHomePaint.OutRoof, Trim = SidHomePaint.OutTrim, Door = SidHomePaint.OutDoor, Shutter = SidHomePaint.OutShutter, Garage = SidHomePaint.OutGarage, Stone = SidHomePaint.OutStone, All = SidHomePaint.All;
        const int Nothing = 255;
        static Color H(string h) => SidUI.Hex(h);

        // ------------------------------------------------------------ colours to choose from
        public static readonly Color[] RoofPaints = { Color.white, H("#505A72"), H("#2F3F5E"), H("#454B55"), H("#6E7780"), H("#8FA6B5"), H("#5F7F8C"), H("#4F7F78"), H("#6F8F6B"), H("#4E6A4A"),
            H("#A4553F"), H("#C96F5A"), H("#7D3F38"), H("#7A5C46"), H("#5E4636"), H("#B98A62"), H("#C9A05E"), H("#7D4A5E"), H("#B0708A"), H("#7D6A9C"), H("#5A4F78"), H("#C9C5BE") };
        /// <summary>A ready-made set of colours for the outside.</summary>
        public class Look { public string name; public Color[] c; public Color this[int part] => c[part - Out]; }
        //                                                            walls      roof       trim       front door shutters   garage     stonework
        public static readonly Look[] Looks =
        {
            L("Original",    "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF"),
            L("Seaside",     "#CFE3EE", "#4E6E88", "#FBF8F2", "#F0CE7A", "#34557A", "#FBF8F2", "#D9D5CC"),
            L("Sunny",       "#FBE3A2", "#7A5C46", "#FBF8F2", "#C96F5A", "#5F7F8C", "#FBF8F2", "#D8C8AE"),
            L("Rose garden", "#F3CDD4", "#7D4A5E", "#FBF8F2", "#6F8F6B", "#7D4A5E", "#FBF8F2", "#D9CFC8"),
            L("Lavender",    "#DCCFEC", "#5A4F78", "#FBF8F2", "#F0CE7A", "#7D6A9C", "#FBF8F2", "#CFCAD6"),
            L("Mint",        "#CDE9DD", "#4F7F78", "#FBF8F2", "#E5A48F", "#4F7F78", "#FBF8F2", "#D5D6CC"),
            L("Red barn",    "#B5533F", "#454B55", "#FBF3E4", "#FBF3E4", "#454B55", "#FBF3E4", "#A79E92"),
            L("Forest",      "#8FA888", "#4E4238", "#F3E7CE", "#A4553F", "#4E6A4A", "#F3E7CE", "#A59C8C"),
            L("Cabin",       "#A97B55", "#4E6A4A", "#5E4636", "#A4553F", "#4E6A4A", "#5E4636", "#94897B"),
            L("Modern",      "#F6F4EF", "#3E444E", "#3E444E", "#D9A441", "#3E444E", "#6E7780", "#8B8E92"),
        };
        static Look L(string name, params string[] hex) => new Look { name = name, c = Array.ConvertAll(hex, H) };

        // ------------------------------------------------------------ which house
        /// <summary>The number a home's outside colours are saved under (its design), or -1: this home has no outside to paint.</summary>
        public static int Slot(SidHomeContext ctx) => ctx == null || ctx.garden || ctx.design == null || ctx.getPaints == null ? -1 : Array.IndexOf(Designs, ctx.design());
        /// <summary>The house as it stands on its street (null: it doesn't).</summary>
        public static Transform Model(SidHomeContext ctx) { if (Slot(ctx) < 0 || ctx.front == null) return null; var m = ctx.front(); return m && m.gameObject.activeInHierarchy ? m : null; }

        // ------------------------------------------------------------ what is what on a model
        class Shape { public Vector3[] v; public int[] t; public Color[] c; public byte[] part; public float[] shade; public int parts; public Color[] own = new Color[All]; public float[] much = new float[All]; public bool plain; }
        class Laid { public Mesh mesh, layer; public int key; }
        static readonly Dictionary<(Mesh, string), Shape> shapes = new Dictionary<(Mesh, string), Shape>();
        static readonly Dictionary<Renderer, Laid> laid = new Dictionary<Renderer, Laid>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { shapes.Clear(); laid.Clear(); }

        static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
        /// <summary>The same paint, in any light or shade.</summary>
        static bool Near(Color c, Color of)
        {
            float a = Mathf.Max(0.05f, c.r + c.g + c.b), b = Mathf.Max(0.05f, of.r + of.g + of.b), k = Lum(c) / Lum(of);
            return k > 0.7f && k < 1.45f && Mathf.Abs(c.r / a - of.r / b) < 0.0125f && Mathf.Abs(c.g / a - of.g / b) < 0.0125f && Mathf.Abs(c.b / a - of.b / b) < 0.0125f;
        }
        // the colours the models were made in (Tools/art_scripts/art/make_buildings.py): shutters, House 3's navy window frames
        // and front door last; the cottages' timber, and House 3's posts and gable (painted along with its white trim)
        static readonly Color[] shutters = { H("#6F9A86"), H("#4E7DB5"), H("#5F7350"), H("#2A2D33"), H("#2F4A70") };
        static Color Timber(string design) => design == "sagebrook" ? H("#CFA78D") : design == "house3" ? H("#FFE9A1") : H("#FFE0AD");
        /// <summary>Roughly how a material shows a white vertex, for the "Original" swatch.</summary>
        static Color Shown(string mat) => mat.StartsWith("M_Plaster") ? H("#FFF9EE") : mat.StartsWith("M_Siding") ? H("#FFFBF3") : mat.StartsWith("M_Stone") ? H("#DAD5CB") : mat.StartsWith("M_RedBrick") ? H("#C98672") : mat.StartsWith("M_Wood") ? H("#DDB48C") : Color.white;

        /// <summary>Half as wide as the front door (House 3's is a double one).</summary>
        static float DoorHalf(string design) => design == "house3" ? 0.8f : 0.62f;
        /// <summary>The part a corner of the model belongs to; kind: which of that part's own colours it has (its shade is told from
        /// the average of those).</summary>
        static int Find(string mat, Color c, Vector3 p, SidHouseType type, bool garage, out int kind)
        {
            kind = 0;
            if (garage) return mat.StartsWith("M_Paint") && !mat.StartsWith("M_PaintedMetal") ? Garage : Nothing;
            if (mat.StartsWith("M_Plaster") || mat.StartsWith("M_Siding")) return Wall;
            if (mat.StartsWith("M_Trim")) return Trim;
            if (mat.StartsWith("M_RedBrick")) { kind = 1; return Stone; }
            if (mat.StartsWith("M_Stone")) return c.b > c.r + 0.03f ? Nothing : Stone;             // (the bluish slab is a garage's floor)
            bool wood = mat.StartsWith("M_Wood"), paint = mat.StartsWith("M_Paint") && !mat.StartsWith("M_PaintedMetal"); if (!wood && !paint) return Nothing;
            bool door = Mathf.Abs(p.x - type.doorLocal.x) < DoorHalf(type.id) && Mathf.Abs(p.z - type.doorLocal.y) < 0.3f && p.y > type.deckTop - 0.05f && p.y < type.deckTop + 2.5f;
            if (wood && type.id == "house3" && Near(c, Timber(type.id))) { kind = 1; return Trim; }
            if (wood) return !type.id.StartsWith("house") && Near(c, Timber(type.id)) ? Trim : door && Lum(c) < 0.9f ? Door : Nothing;
            if (paint && door) return Door;                                                          // (all of it: its panels and bars are lighter and darker)
            for (int i = 0; i < shutters.Length; i++) if (Near(c, shutters[i])) { kind = i; return Shutter; }
            return p.y > 2.85f && Lum(c) < 0.52f && c.b >= c.r ? Roof : Nothing;                    // (what is left low down: flower pots)
        }
        static Shape ShapeOf(MeshRenderer r, Transform model, string design)
        {
            var mf = r.GetComponent<MeshFilter>(); var m = mf ? mf.sharedMesh : null; var type = SidHousing.I ? SidHousing.I.Type(design) : null; if (!m || type == null) return null;
            if (shapes.TryGetValue((m, design), out var s)) return s;
            shapes[(m, design)] = null; if (!m.isReadable) return null;
            int n = m.vertexCount; bool support = r.name == SidHouseGrounding.SupportName, garage = r.name.StartsWith(SidGarageDoor.DoorName, StringComparison.Ordinal);
            s = new Shape { v = m.vertices, t = m.triangles, c = m.colors, part = new byte[n], shade = new float[n], plain = support };
            if (s.c.Length != n) { s.c = new Color[n]; for (int i = 0; i < n; i++) s.c[i] = Color.white; }
            for (int i = 0; i < n; i++) { s.part[i] = Nothing; s.shade[i] = 1; }
            var mats = r.sharedMaterials; var kinds = new byte[n]; var done = new bool[n]; var lum = new Dictionary<int, Vector2>(); var own = new Vector4[All];
            var to = model.worldToLocalMatrix * r.transform.localToWorldMatrix;
            for (int sub = 0; sub < m.subMeshCount && sub < mats.Length; sub++)
            {
                var mat = mats[sub]; if (!mat || !support && (!mat.shader || mat.shader.name != "Sidney/Lit")) continue; var shown = Shown(mat.name);
                foreach (int i in m.GetIndices(sub))
                {
                    if (done[i]) continue; done[i] = true; int kind = 0;
                    int p = support ? Stone : Find(mat.name, s.c[i], to.MultiplyPoint3x4(s.v[i]), type, garage, out kind); if (p == Nothing) continue;
                    s.part[i] = (byte)p; kinds[i] = (byte)kind; s.parts |= 1 << p; int key = p * 8 + kind; lum.TryGetValue(key, out var l); lum[key] = l + new Vector2(Lum(s.c[i]), 1);
                    if (!support && kind == 0 || p == Shutter) { own[p] += new Vector4(s.c[i].r * shown.r, s.c[i].g * shown.g, s.c[i].b * shown.b, 1); s.much[p]++; }
                }
            }
            for (int i = 0; i < n; i++) if (s.part[i] != Nothing) { var l = lum[s.part[i] * 8 + kinds[i]]; s.shade[i] = Mathf.Clamp(Lum(s.c[i]) / Mathf.Max(0.02f, l.x / l.y), 0.6f, 1.3f); }
            for (int p = Out; p < All; p++) if (own[p].w > 0) s.own[p] = new Color(own[p].x / own[p].w, own[p].y / own[p].w, own[p].z / own[p].w, 1);
            return shapes[(m, design)] = s;
        }

        static readonly List<MeshRenderer> found = new List<MeshRenderer>();
        static List<MeshRenderer> Collect(Transform model) { found.Clear(); if (model) foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true)) if (r.sharedMaterial) found.Add(r); return found; }

        /// <summary>The parts this house has outside (bits), and each one's own colour.</summary>
        public static int PartsOf(SidHomeContext ctx, Color[] own = null)
        {
            var model = Model(ctx); if (!model) return 0; string design = ctx.design(); int parts = 0; var most = new float[All];
            foreach (var r in Collect(model))
            {
                var s = ShapeOf(r, model, design); if (s == null || s.plain) continue; parts |= s.parts;
                if (own != null) for (int p = Out; p < All; p++) if (s.much[p] > most[p]) { most[p] = s.much[p]; own[p] = s.own[p]; }
            }
            return parts;
        }

        // ------------------------------------------------------------ painting
        [StructLayout(LayoutKind.Sequential)] struct Corner { public Vector3 at; public Color c; }
        static readonly VertexAttributeDescriptor[] format = { new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4) };
        static MaterialPropertyBlock alone; static readonly int Wetness = Shader.PropertyToID("_Wetness");

        /// <summary>Show the outside colours of a home on its house on the street.  Only what changed is painted again.</summary>
        public static void Apply(SidHomeContext ctx)
        {
            Forget(); var model = ctx != null && Slot(ctx) >= 0 && ctx.front != null ? ctx.front() : null; if (!model) return;
            string design = ctx.design(); foreach (var r in Collect(model)) Lay(ctx, r, model, design);
        }
        static void Lay(SidHomeContext ctx, MeshRenderer r, Transform model, string design)
        {
            var s = ShapeOf(r, model, design); if (s == null || s.parts == 0) return;
            int slot = Slot(ctx), key = 17; bool any = false; var to = new Color[All]; var on = new bool[All];
            for (int p = Out; p < All; p++)
            {
                if ((s.parts & (1 << p)) == 0) continue; var c = SidHomePaint.Now(ctx, p, slot); on[p] = c != Color.white; if (!on[p]) continue;
                to[p] = c; any = true; key = unchecked((key * 31 + p) * 31 + c.GetHashCode());
            }
            laid.TryGetValue(r, out var l);
            if (!any)
            {
                if (l == null) return;
                r.additionalVertexStreams = null; r.SetPropertyBlock(null); if (l.layer) UnityEngine.Object.Destroy(l.layer); laid.Remove(r); return;
            }
            var mesh = r.GetComponent<MeshFilter>().sharedMesh; int n = s.v.Length;
            if (l != null && l.key == key && l.mesh == mesh && l.layer) return;
            if (l == null || l.mesh != mesh || !l.layer)
            {
                if (l != null && l.layer) UnityEngine.Object.Destroy(l.layer);
                l = new Laid { mesh = mesh, layer = new Mesh { name = mesh.name + " (painted)", hideFlags = HideFlags.DontSave } }; l.layer.SetVertexBufferParams(n, format); laid[r] = l;
            }
            l.key = key; var data = new Corner[n];
            for (int i = 0; i < n; i++)
            {
                int p = s.part[i]; var c = s.c[i];
                if (p != Nothing && on[p]) { float k = s.shade[i]; c = new Color(Mathf.Min(1, to[p].r * k), Mathf.Min(1, to[p].g * k), Mathf.Min(1, to[p].b * k), s.plain ? c.a : c.a + 2); }
                data[i] = new Corner { at = s.v[i], c = c };
            }
            l.layer.SetVertexBufferData(data, 0, 0, n); l.layer.bounds = mesh.bounds; r.additionalVertexStreams = l.layer;
            // (never drawn in one go with another house of the same model, which would take its colours)
            alone ??= new MaterialPropertyBlock(); alone.SetFloat(Wetness, 0); r.SetPropertyBlock(alone);
        }
        static readonly List<Renderer> dead = new List<Renderer>();
        static void Forget()
        {
            dead.Clear(); foreach (var kv in laid) if (!kv.Key) dead.Add(kv.Key);
            foreach (var r in dead) { if (laid[r].layer) UnityEngine.Object.Destroy(laid[r].layer); laid.Remove(r); }
            if (shapes.Count > 60) { var gone = new List<(Mesh, string)>(); foreach (var k in shapes.Keys) if (!k.Item1) gone.Add(k); foreach (var k in gone) shapes.Remove(k); }
        }

        // ------------------------------------------------------------ pointing at it
        /// <summary>The part of the house under a ray: exactly what is drawn there (-1: the house is not there, or it is something that
        /// can't be painted, like a window).</summary>
        public static int Pick(SidHomeContext ctx, Ray world, out Vector3 at)
        {
            at = default; int hit = -1; float distance = float.MaxValue; var model = Model(ctx); if (!model) return -1; string design = ctx.design();
            foreach (var r in Collect(model))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || !r.bounds.IntersectRay(world, out float near) || near > distance) continue;
                var s = ShapeOf(r, model, design); if (s == null) continue;
                var o = r.transform.InverseTransformPoint(world.origin); var d = r.transform.InverseTransformDirection(world.direction);
                for (int k = 0; k + 2 < s.t.Length; k += 3)
                {
                    int a = s.t[k]; if (!SidHomePaint.Hit(o, d, s.v[a], s.v[s.t[k + 1]], s.v[s.t[k + 2]], out float t) || t >= distance) continue;
                    distance = t; hit = s.part[a] == Nothing ? -1 : s.part[a];
                }
            }
            if (distance < float.MaxValue) at = world.GetPoint(distance);
            return hit;
        }
        /// <summary>The house in its own space (its foundation and garden left out).</summary>
        public static Bounds Box(Transform model)
        {
            var box = new Bounds(); bool any = false;
            foreach (var r in Collect(model))
            {
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || r.name == SidHouseGrounding.SupportName) continue;
                var b = mf.sharedMesh.bounds; var m = model.worldToLocalMatrix * r.transform.localToWorldMatrix;
                for (int k = 0; k < 8; k++) { var p = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1))); if (any) box.Encapsulate(p); else { box = new Bounds(p, Vector3.zero); any = true; } }
            }
            return box;
        }

        // ------------------------------------------------------------ automated checks
        /// <summary>The colour a part is drawn in on the street now (its average; clear: this house hasn't got it).</summary>
        internal static Color TestDrawn(Transform model, string design, int part)
        {
            var sum = Vector4.zero;
            foreach (var r in Collect(model))
            {
                var s = ShapeOf(r, model, design); if (s == null || s.plain || (s.parts & (1 << part)) == 0) continue; var cs = r.additionalVertexStreams ? r.additionalVertexStreams.colors : s.c;
                for (int i = 0; i < cs.Length && i < s.part.Length; i++) if (s.part[i] == part) sum += new Vector4(cs[i].r, cs[i].g, cs[i].b, 1);
            }
            return sum.w > 0 ? new Color(sum.x / sum.w, sum.y / sum.w, sum.z / sum.w, 1) : Color.clear;
        }
        /// <summary>How much of the front door, straight ahead of its middle and out to its edges, is painted as the door (0-1).</summary>
        internal static float TestDoorWhole(SidHomeContext ctx)
        {
            var model = Model(ctx); var type = SidHousing.I.Type(ctx.design()); int all = 0, door = 0; float w = type.id == "house3" ? 0.66f : 0.36f;
            for (int x = -6; x <= 6; x++) for (int y = 0; y < 5; y++)
            {   // (the lower half: above it is the glass)
                var p = new Vector3(type.doorLocal.x + w * x / 6f, type.deckTop + 0.15f + y * 0.17f, type.doorLocal.y + 0.35f); all++;
                if (Pick(ctx, new Ray(model.TransformPoint(p), model.TransformDirection(Vector3.back)), out _) == Door) door++;
            }
            return door / (float)all;
        }
        /// <summary>A spot of the screen where a part of the house can be clicked (z -1: none).</summary>
        internal static Vector3 TestSpot(SidHomeContext ctx, Camera cam, Rect view, int part)
        {
            const int N = 26; var best = new Vector3(0, 0, -1); float off = float.MaxValue; var hit = new bool[N * N];
            Vector3 P(int x, int y) => new Vector3(Mathf.Lerp(view.xMin, view.xMax, (x + 0.5f) / N) * Screen.width, Mathf.Lerp(view.yMin, view.yMax, (y + 0.5f) / N) * Screen.height, 0);
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) hit[y * N + x] = Pick(ctx, cam.ScreenPointToRay(P(x, y)), out _) == part;
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                if (!hit[y * N + x]) continue; float d = (new Vector2(x, y) - Vector2.one * N / 2f).magnitude;
                if (x > 0 && hit[y * N + x - 1]) d -= 9; if (x < N - 1 && hit[y * N + x + 1]) d -= 9;      // (well inside it rather than at its edge)
                if (d < off) { off = d; best = P(x, y); best.z = 1; }
            }
            if (best.z > 0) return best;
            // something small (a door seen from across the street) falls between those spots: try the middle of its own faces
            var model = Model(ctx); string design = ctx.design();
            foreach (var r in Collect(model).ToArray())
            {
                var s = ShapeOf(r, model, design); if (s == null || (s.parts & (1 << part)) == 0) continue; int faces = 0; foreach (int i in s.t) if (s.part[i] == part) faces++;
                int step = Mathf.Max(1, faces / 3 / 250), seen = 0;
                for (int k = 0; k + 2 < s.t.Length; k += 3)
                {
                    if (s.part[s.t[k]] != part || seen++ % step != 0) continue; var sp = cam.WorldToScreenPoint(r.transform.TransformPoint((s.v[s.t[k]] + s.v[s.t[k + 1]] + s.v[s.t[k + 2]]) / 3));
                    if (sp.z > 0 && view.Contains(new Vector2(sp.x / Screen.width, sp.y / Screen.height)) && Pick(ctx, cam.ScreenPointToRay(sp), out _) == part) return new Vector3(sp.x, sp.y, 1);
                }
            }
            return best;
        }
    }
}
