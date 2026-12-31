using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>One room per view in the kit cottages too (SH-053).  Houses 1, 2 and 3 are shown room by room
    /// (SidRoomView): only the room you are in is drawn.  The kit cottages (Primrose, Sagebrook, Rosehip) share the
    /// older "cottage" plan, which was built as one floor and drawn whole: the living room, the kitchen and the bedroom
    /// in the same picture, with the garden round them.  This gives that plan the same view, when a house of that kind
    /// is put up, without rebuilding the town:
    /// <list type="bullet">
    /// <item>each piece of the plan (floor, ceiling, every wall and its trim) is cut along the edges of the rooms and
    /// sorted by room, as SidneyHousing does for House 1 in the editor (a piece's part in the middle of a partition
    /// belongs to both sides);</item>
    /// <item>the garden round the walls is not drawn; each room stands on a cream plinth over a soft ground of its own
    /// colour, as in House 1;</item>
    /// <item>the plan's lights go with their rooms.</item>
    /// </list>
    /// SidRoomView does the rest, as in the other houses: the room shown is the one you stand in, the camera frames
    /// that room, furniture, wall pieces and visitors in the other rooms are not drawn, and nothing in a room you
    /// cannot see can be used or decorated.  The cottage's rooms have open doorways, so walking through one is all it
    /// takes to change rooms; the walls, the collision and everything saved stay exactly as they were.</summary>
    public static class SidCottageRooms
    {
        internal struct V { public Vector3 p, n; public Color c; public Vector2 uv; }

        // a plan's meshes are shared by every lot: each is cut once
        static readonly Dictionary<(Mesh, int), List<(int mask, Mesh mesh)>> cut = new Dictionary<(Mesh, int), List<(int, Mesh)>>();
        static readonly Dictionary<(int, int), Mesh> grounds = new Dictionary<(int, int), Mesh>(), plinths = new Dictionary<(int, int), Mesh>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { cut.Clear(); grounds.Clear(); plinths.Clear(); }

        const float PlinthH = 0.34f, FloorSlab = 0.12f, OuterWall = 0.15f, Partition = 0.12f;
        static readonly Color Plinth = Hex(0xF1E4D2);
        // each room's ground: lightest under the room, deeper further out (House 1's: sage, sky blue, lavender)
        static readonly (Color inner, Color outer)[] Grounds =
        {
            (Hex(0xC9DDBE), Hex(0x8FAE92)), (Hex(0xC4DDEC), Hex(0x86A8C2)), (Hex(0xD6CDEA), Hex(0x9890C0)),
        };
        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);

        /// <summary>The room-by-room view of an interior frame: the one it has, or for a cottage plan that has none
        /// yet the one made here.  Null for anything else (a frame with one room, another kind of plan).</summary>
        public static SidRoomView Ensure(Transform frame)
        {
            if (!frame) return null;
            var view = frame.GetComponent<SidRoomView>();
            if (view) return view;
            var layout = frame.GetComponent<SidInteriorLayout>();
            if (!layout || layout.rooms == null || layout.rooms.Count < 2 || layout.rooms.Count > 30) return null;
            if (SidPlotInterior.Kind(layout.houseType) != SidPlotInterior.Cottage) return null;

            int sign = Signature(layout);
            // what is made here is written down, so the plan can be put back and cut again in another shape (SidCottageShape)
            var made = frame.GetComponent<SidCottagePlanState>();
            if (!made) made = frame.gameObject.AddComponent<SidCottagePlanState>();
            var pieces = new List<MeshRenderer>();
            foreach (Transform c in frame)
            {
                var mr = c.GetComponent<MeshRenderer>(); var mf = c.GetComponent<MeshFilter>();
                if (mr && mf && mf.sharedMesh && !c.GetComponent<SidFurniture>() && !c.GetComponent<SidRoomFixture>()) pieces.Add(mr);
            }
            if (pieces.Count == 0) return null;

            var renderers = new List<Renderer>(); var masks = new List<int>();
            Material toy = null;
            foreach (var mr in pieces)
            {
                if (mr.name == "Garden")
                {
                    // the lawn round the walls belongs to no room: never drawn in this view
                    toy = mr.sharedMaterial;
                    renderers.Add(mr); masks.Add(0);
                    continue;
                }
                var mf = mr.GetComponent<MeshFilter>();
                var parts = Cut(mf.sharedMesh, layout, sign);
                if (parts.Count <= 1) { renderers.Add(mr); masks.Add(parts.Count == 1 ? parts[0].mask : Nearest(layout, frame.InverseTransformPoint(mr.bounds.center))); continue; }
                int ceiling = layout.ceilingRenderers.IndexOf(mr), wall = layout.wallRenderers.IndexOf(mr);
                var inward = wall >= 0 && wall < layout.wallRendererInward.Count ? layout.wallRendererInward[wall] : Vector3.zero;
                for (int i = 0; i < parts.Count; i++)
                {
                    var r = mr;
                    if (i == 0) { made.viewFilters.Add(mf); made.viewMeshes.Add(mf.sharedMesh); mf.sharedMesh = parts[0].mesh; }       // the piece itself keeps its first part (and its place in the layout's lists)
                    else
                    {
                        var go = new GameObject(mr.name + " (" + Names(layout, parts[i].mask) + ")") { layer = mr.gameObject.layer };
                        go.transform.SetParent(frame, false);
                        made.viewObjects.Add(go);
                        go.transform.localPosition = mr.transform.localPosition; go.transform.localRotation = mr.transform.localRotation; go.transform.localScale = mr.transform.localScale;
                        go.AddComponent<MeshFilter>().sharedMesh = parts[i].mesh;
                        r = go.AddComponent<MeshRenderer>();
                        r.sharedMaterials = mr.sharedMaterials;
                        r.shadowCastingMode = mr.shadowCastingMode; r.receiveShadows = mr.receiveShadows;
                        r.reflectionProbeUsage = mr.reflectionProbeUsage; r.lightProbeUsage = mr.lightProbeUsage;
                        r.enabled = mr.enabled;
                        // the dollhouse cut-away treats every part as it treats the piece: a ceiling, or a wall facing the same way
                        if (ceiling >= 0) { layout.ceilingRenderers.Add(r); made.viewCeilings.Add(r); }
                        if (wall >= 0) made.viewWalls.Add(r);
                        if (wall >= 0) { while (layout.wallRendererInward.Count < layout.wallRenderers.Count) layout.wallRendererInward.Add(Vector3.zero); layout.wallRenderers.Add(r); layout.wallRendererInward.Add(inward); }
                    }
                    renderers.Add(r); masks.Add(parts[i].mask);
                }
            }
            if (!toy) toy = pieces[0].sharedMaterial;

            // what each room stands on: a plinth, and its own ground far round it
            for (int i = 0; i < layout.rooms.Count; i++)
            {
                var cell = Cell(layout, layout.rooms[i]);
                string room = i < layout.roomNames.Count ? layout.roomNames[i] : "Room " + (i + 1);
                renderers.Add(Extra(frame, "Plinth " + room, PlinthMesh(sign, i, cell), toy)); masks.Add(1 << i);
                renderers.Add(Extra(frame, "Backdrop " + room, GroundMesh(sign, i, cell), toy)); masks.Add(1 << i);
                made.viewObjects.Add(renderers[renderers.Count - 2].gameObject); made.viewObjects.Add(renderers[renderers.Count - 1].gameObject);
            }

            view = frame.gameObject.AddComponent<SidRoomView>();
            view.layout = layout;
            view.renderers = renderers; view.masks = masks;
            foreach (Transform c in frame)
            {
                var light = c.GetComponent<Light>(); if (!light) continue;
                view.lights.Add(light); view.lightMasks.Add(Nearest(layout, c.localPosition));
            }
            if (view.isActiveAndEnabled) view.Refresh();
            return view;
        }

        /// <summary>Take the room-by-room view made here off a frame again: the plan's pieces get their whole meshes back, the
        /// parts, plinths and backdrops go, and everything is drawn and lit as before.  The next Ensure makes it afresh (from
        /// the plan as it is then: SidCottageShape changes the living room for one house type).  Nothing to do on a frame
        /// without one, or whose view the installer built (Houses 1-3).</summary>
        internal static void Undo(Transform frame)
        {
            if (!frame) return;
            var made = frame.GetComponent<SidCottagePlanState>();
            var view = frame.GetComponent<SidRoomView>();
            var layout = frame.GetComponent<SidInteriorLayout>();
            if (!made || !layout || SidPlotInterior.Kind(layout.houseType) != SidPlotInterior.Cottage) return;
            if (view)
            {
                foreach (var r in view.renderers) if (r) r.forceRenderingOff = false;
                foreach (var l in view.lights) if (l) l.enabled = true;
                view.enabled = false;
                Object.DestroyImmediate(view);           // (at once: the next Ensure must not find it)
            }
            SidHomePaint.Strip(frame);
            for (int i = 0; i < made.viewFilters.Count && i < made.viewMeshes.Count; i++) if (made.viewFilters[i]) made.viewFilters[i].sharedMesh = made.viewMeshes[i];
            foreach (var r in made.viewCeilings) layout.ceilingRenderers.Remove(r);
            foreach (var r in made.viewWalls)
            {
                int at = layout.wallRenderers.IndexOf(r); if (at < 0) continue;
                layout.wallRenderers.RemoveAt(at);
                if (at < layout.wallRendererInward.Count) layout.wallRendererInward.RemoveAt(at);
            }
            // (out of the frame at once, so nothing takes them for pieces of the plan; destroyed at the end of the frame)
            foreach (var go in made.viewObjects) if (go) { go.SetActive(false); go.transform.SetParent(null, false); Object.Destroy(go); }
            made.viewFilters.Clear(); made.viewMeshes.Clear(); made.viewCeilings.Clear(); made.viewWalls.Clear(); made.viewObjects.Clear();
        }

        static Renderer Extra(Transform frame, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name) { layer = frame.gameObject.layer };
            go.transform.SetParent(frame, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return r;
        }

        // ------------------------------------------------------------ rooms
        static int Signature(SidInteriorLayout l)
        {
            unchecked
            {
                int h = l.rooms.Count * 397 ^ Mathf.RoundToInt(l.size.x * 100) * 31 ^ Mathf.RoundToInt(l.size.y * 100);
                foreach (var r in l.rooms) h = h * 31 + Mathf.RoundToInt(r.xMin * 100) * 7 + Mathf.RoundToInt(r.yMin * 100) * 13 + Mathf.RoundToInt(r.xMax * 100) * 17 + Mathf.RoundToInt(r.yMax * 100) * 19;
                return h;
            }
        }
        static float Dist(Rect r, float x, float z)
        {
            float dx = Mathf.Max(0, Mathf.Max(r.xMin - x, x - r.xMax)), dz = Mathf.Max(0, Mathf.Max(r.yMin - z, z - r.yMax));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
        /// <summary>The rooms a triangle belongs to (it lies between the rooms' edges: Cut slices along them first): the
        /// room it is in or nearest to, and any other room as near (within 3 cm: what lies in the thickness of a partition,
        /// its top, its ends, the floor under it, belongs to both sides).  Nearness is that of the triangle's furthest
        /// corner, so the two halves of a strip always go the same way.</summary>
        static int Rooms(SidInteriorLayout l, Vector3 a, Vector3 b, Vector3 c)
        {
            float min = float.MaxValue;
            for (int i = 0; i < l.rooms.Count; i++) min = Mathf.Min(min, Far(l.rooms[i], a, b, c));
            int mask = 0;
            for (int i = 0; i < l.rooms.Count; i++) if (Far(l.rooms[i], a, b, c) <= min + 0.03f) mask |= 1 << i;
            return mask;
        }
        static float Far(Rect r, Vector3 a, Vector3 b, Vector3 c) => Mathf.Max(Dist(r, a.x, a.z), Mathf.Max(Dist(r, b.x, b.z), Dist(r, c.x, c.z)));
        static int Nearest(SidInteriorLayout l, Vector3 local)
        {
            int best = 0; float bestD = float.MaxValue;
            for (int i = 0; i < l.rooms.Count; i++) { float d = Dist(l.rooms[i], local.x, local.z); if (d < bestD) { bestD = d; best = i; } }
            return 1 << best;
        }
        static string Names(SidInteriorLayout l, int mask)
        {
            var names = new List<string>();
            for (int i = 0; i < l.rooms.Count; i++) if ((mask & (1 << i)) != 0) names.Add(i < l.roomNames.Count ? l.roomNames[i] : "room " + (i + 1));
            return string.Join(", ", names);
        }
        /// <summary>A room's slab: its rectangle out under the outer walls and to the middle of each partition.</summary>
        static Rect Cell(SidInteriorLayout l, Rect r)
        {
            var o = Outer(l);
            float E(float edge, float outer, float way) => Mathf.Abs(edge - outer) < 0.01f ? edge + way * OuterWall : edge + way * Partition / 2;
            return Rect.MinMaxRect(E(r.xMin, o.xMin, -1), E(r.yMin, o.yMin, -1), E(r.xMax, o.xMax, 1), E(r.yMax, o.yMax, 1));
        }
        /// <summary>The rooms taken together: the inside of the outer walls (as wide and deep as the plan's footprint in the
        /// installed plan; a house type with a shallower living room, SidCottageShape, has its front wall further in).</summary>
        static Rect Outer(SidInteriorLayout l)
        {
            var o = l.rooms[0];
            foreach (var r in l.rooms) o = Rect.MinMaxRect(Mathf.Min(o.xMin, r.xMin), Mathf.Min(o.yMin, r.yMin), Mathf.Max(o.xMax, r.xMax), Mathf.Max(o.yMax, r.yMax));
            return o;
        }

        // ------------------------------------------------------------ cutting a piece along the rooms' edges
        static List<(int mask, Mesh mesh)> Cut(Mesh m, SidInteriorLayout l, int sign)
        {
            if (cut.TryGetValue((m, sign), out var have) && have.TrueForAll(p => p.mesh)) return have;
            var result = new List<(int, Mesh)>();
            cut[(m, sign)] = result;
            if (!m.isReadable || m.subMeshCount != 1 || m.GetTopology(0) != MeshTopology.Triangles) return result;       // (drawn whole, with the room its middle is in)
            var vs = m.vertices; var ns = m.normals; var cs = m.colors; var us = m.uv; var ts = m.triangles;
            bool hasN = ns.Length == vs.Length, hasC = cs.Length == vs.Length, hasU = us.Length == vs.Length;
            var tris = new List<V>(ts.Length);
            for (int i = 0; i < ts.Length; i++)
            {
                int k = ts[i];
                tris.Add(new V { p = vs[k], n = hasN ? ns[k] : Vector3.up, c = hasC ? cs[k] : Color.white, uv = hasU ? us[k] : Vector2.zero });
            }
            // the rooms' inner edges (an edge on the outside of the house cuts nothing)
            var xs = new List<float>(); var zs = new List<float>();
            var outer = Outer(l);
            void Edge(List<float> list, float v, float lo, float hi)
            {
                if (Mathf.Abs(v - lo) < 0.01f || Mathf.Abs(v - hi) < 0.01f) return;
                foreach (float have2 in list) if (Mathf.Abs(have2 - v) < 0.001f) return;
                list.Add(v);
            }
            foreach (var r in l.rooms) { Edge(xs, r.xMin, outer.xMin, outer.xMax); Edge(xs, r.xMax, outer.xMin, outer.xMax); Edge(zs, r.yMin, outer.yMin, outer.yMax); Edge(zs, r.yMax, outer.yMin, outer.yMax); }
            foreach (float x in xs) tris = Slice(tris, 0, x);
            foreach (float z in zs) tris = Slice(tris, 2, z);

            var groups = new Dictionary<int, List<V>>();
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                int mask = Rooms(l, tris[i].p, tris[i + 1].p, tris[i + 2].p);
                if (!groups.TryGetValue(mask, out var list)) groups[mask] = list = new List<V>();
                list.Add(tris[i]); list.Add(tris[i + 1]); list.Add(tris[i + 2]);
            }
            if (groups.Count == 1) { foreach (var g in groups) result.Add((g.Key, m)); return result; }       // wholly one room's: as it is
            var keys = new List<int>(groups.Keys); keys.Sort();
            foreach (int mask in keys)
            {
                var list = groups[mask];
                var p = new List<Vector3>(list.Count); var n = new List<Vector3>(list.Count); var c = new List<Color>(list.Count); var uv = new List<Vector2>(list.Count); var t = new List<int>(list.Count);
                for (int i = 0; i < list.Count; i++) { p.Add(list[i].p); n.Add(list[i].n); c.Add(list[i].c); uv.Add(list[i].uv); t.Add(i); }
                var part = new Mesh { name = m.name + " (" + Names(l, mask) + ")", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
                part.SetVertices(p); if (hasN) part.SetNormals(n); if (hasC) part.SetColors(c); if (hasU) part.SetUVs(0, uv);
                part.SetTriangles(t, 0); part.RecalculateBounds();
                if (!hasN) part.RecalculateNormals();
                result.Add((mask, part));
            }
            return result;
        }

        /// <summary>Every triangle that crosses the plane (axis 0: x = at, axis 2: z = at) cut in two or three along it.</summary>
        internal static List<V> Slice(List<V> tris, int axis, float at)
        {
            var result = new List<V>(tris.Count + 16);
            var side = new float[3];
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                bool below = false, above = false;
                for (int k = 0; k < 3; k++)
                {
                    side[k] = tris[i + k].p[axis] - at;
                    if (Mathf.Abs(side[k]) < 1e-4f) side[k] = 0;
                    below |= side[k] < 0; above |= side[k] > 0;
                }
                if (!below || !above) { result.Add(tris[i]); result.Add(tris[i + 1]); result.Add(tris[i + 2]); continue; }
                // walk the triangle's edges, keeping each side's outline (three or four corners), then fan each outline
                var neg = new List<V>(4); var pos = new List<V>(4);
                for (int k = 0; k < 3; k++)
                {
                    var a = tris[i + k]; var b = tris[i + (k + 1) % 3];
                    float sa = side[k], sb = side[(k + 1) % 3];
                    if (sa <= 0) neg.Add(a);
                    if (sa >= 0) pos.Add(a);
                    if ((sa < 0 && sb > 0) || (sa > 0 && sb < 0))
                    {
                        float f = sa / (sa - sb);
                        var x = new V { p = Vector3.Lerp(a.p, b.p, f), n = Vector3.Lerp(a.n, b.n, f), c = Color.Lerp(a.c, b.c, f), uv = Vector2.Lerp(a.uv, b.uv, f) };
                        neg.Add(x); pos.Add(x);
                    }
                }
                Fan(result, neg); Fan(result, pos);
            }
            return result;
        }
        static void Fan(List<V> to, List<V> outline)
        {
            for (int k = 1; k + 1 < outline.Count; k++) { to.Add(outline[0]); to.Add(outline[k]); to.Add(outline[k + 1]); }
        }

        // ------------------------------------------------------------ the plinth and the ground (as House 1's)
        static Mesh PlinthMesh(int sign, int room, Rect c)
        {
            if (plinths.TryGetValue((sign, room), out var have) && have) return have;
            var p = new List<Vector3>(); var col = new List<Color>(); var n = new List<Vector3>(); var t = new List<int>();
            Box(p, n, col, t, new Vector3(c.center.x, -FloorSlab - PlinthH / 2, c.center.y), new Vector3(c.width, PlinthH, c.height), Plinth);
            Box(p, n, col, t, new Vector3(c.center.x, -FloorSlab - PlinthH + 0.03f, c.center.y), new Vector3(c.width + 0.04f, 0.06f, c.height + 0.04f), Plinth * 0.86f);
            var m = new Mesh { name = "Plinth " + room, hideFlags = HideFlags.DontSave };
            m.SetVertices(p); m.SetNormals(n); m.SetColors(col); m.SetUVs(0, p.ConvertAll(v => new Vector2(v.x, v.z))); m.SetTriangles(t, 0); m.RecalculateBounds();
            return plinths[(sign, room)] = m;
        }

        static void Box(List<Vector3> p, List<Vector3> n, List<Color> col, List<int> t, Vector3 centre, Vector3 size, Color c)
        {
            c.a = 1;
            var h = size / 2;
            for (int axis = 0; axis < 3; axis++)
                for (int way = -1; way <= 1; way += 2)
                {
                    var normal = Vector3.zero; normal[axis] = way;
                    int u = (axis + 1) % 3, v = (axis + 2) % 3;
                    var du = Vector3.zero; du[u] = h[u]; var dv = Vector3.zero; dv[v] = h[v];
                    var mid = centre + normal * h[axis];
                    int o = p.Count;
                    p.Add(mid - du - dv); p.Add(mid + du - dv); p.Add(mid + du + dv); p.Add(mid - du + dv);
                    for (int k = 0; k < 4; k++) { n.Add(normal); col.Add(c); }
                    // (counter-clockwise seen from outside for one way along the axis, clockwise for the other)
                    if (way > 0) { t.Add(o); t.Add(o + 1); t.Add(o + 2); t.Add(o); t.Add(o + 2); t.Add(o + 3); }
                    else { t.Add(o); t.Add(o + 2); t.Add(o + 1); t.Add(o); t.Add(o + 3); t.Add(o + 2); }
                }
        }

        /// <summary>A room's ground below its plinth: a big disc round the room's middle shading from inner to outer,
        /// and a soft shadow (three steps) just round the plinth's foot.</summary>
        static Mesh GroundMesh(int sign, int room, Rect cell)
        {
            if (grounds.TryGetValue((sign, room), out var have) && have) return have;
            var (inner, outer) = Grounds[room % Grounds.Length];
            var v = new List<Vector3>(); var col = new List<Color>(); var tri = new List<int>();
            float y = -FloorSlab - PlinthH - 0.005f; var c = cell.center;
            float[] radii = { 0, 2.5f, 5, 8, 12, 17, 24, 45 };
            const int seg = 48;
            Color At(float r) => Color.Lerp(inner, outer, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(Mathf.Max(cell.width, cell.height) * 0.4f, 17, r)));
            for (int k = 0; k < radii.Length; k++)
                for (int s = 0; s < seg; s++)
                {
                    float a = s * Mathf.PI * 2 / seg;
                    v.Add(new Vector3(c.x + Mathf.Cos(a) * radii[k], y, c.y + Mathf.Sin(a) * radii[k])); col.Add(At(radii[k]));
                }
            for (int k = 0; k + 1 < radii.Length; k++)
                for (int s = 0; s < seg; s++)
                {
                    int a = k * seg + s, b = k * seg + (s + 1) % seg, a2 = a + seg, b2 = b + seg;
                    tri.Add(a); tri.Add(b); tri.Add(a2); tri.Add(b); tri.Add(b2); tri.Add(a2);      // clockwise seen from above
                }
            // the shadow: rectangles a little larger than the plinth, darker towards it
            var shade = At(0);
            foreach (var (grow, dark, lift) in new[] { (0.55f, 0.95f, 0.002f), (0.32f, 0.9f, 0.004f), (0.12f, 0.84f, 0.006f) })
            {
                int o = v.Count; var cc = shade * dark; cc.a = 1;
                v.Add(new Vector3(cell.xMin - grow, y + lift, cell.yMin - grow)); v.Add(new Vector3(cell.xMax + grow, y + lift, cell.yMin - grow));
                v.Add(new Vector3(cell.xMax + grow, y + lift, cell.yMax + grow)); v.Add(new Vector3(cell.xMin - grow, y + lift, cell.yMax + grow));
                for (int k = 0; k < 4; k++) col.Add(cc);
                tri.Add(o); tri.Add(o + 2); tri.Add(o + 1); tri.Add(o); tri.Add(o + 3); tri.Add(o + 2);
            }
            var m = new Mesh { name = "Backdrop " + room, indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
            m.SetVertices(v); m.SetColors(col); m.SetNormals(v.ConvertAll(_ => Vector3.up)); m.SetUVs(0, v.ConvertAll(q => new Vector2(q.x, q.z)));
            m.SetTriangles(tri, 0); m.RecalculateBounds();
            return grounds[(sign, room)] = m;
        }
    }
}
