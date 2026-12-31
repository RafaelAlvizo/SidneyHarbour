using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>One painted part of a home: which part (SidHomePaint.Ids), in which room (index into the layout's rooms, -1 =
    /// the whole house) and its colour (white = as the house was built).</summary>
    [Serializable] public class SidPaint { public string part = ""; public int room = -1; public Color color = Color.white; }

    /// <summary>The colours of a home (SH-099): the walls, the panelled lower walls, the trim round windows and doors, the
    /// curtains, the floor, the doors and the stairs, each for one room or the whole house.
    /// The plaster and the boards are meshes of their own, tinted through a property block.  Everything else a room is trimmed with
    /// is one vertex-coloured mesh per wall (SidneyHousing), so a part is known by the colour the house was built in, and painting
    /// lays a second set of vertex colours over the mesh (MeshRenderer.additionalVertexStreams): the shared meshes are never
    /// changed, and "original" simply takes the layer off.
    /// The whole house's walls and floor stay in wallTint / floorTint, where older saves have them.</summary>
    public static class SidHomePaint
    {
        public const int Wall = 0, Lower = 1, Trim = 2, Curtain = 3, Floor = 4, Door = 5, Stairs = 6, Count = 7;
        /// <summary>The outside of the house (SidHouseFront), saved under its design's number where a room's would be.</summary>
        public const int Outside = Count, OutWall = 7, OutRoof = 8, OutTrim = 9, OutDoor = 10, OutShutter = 11, OutGarage = 12, OutStone = 13, All = 14;
        const int Nothing = 255;
        public static readonly string[] Ids = { "wall", "lower", "trim", "curtain", "floor", "door", "stairs",
            "out_wall", "out_roof", "out_trim", "out_door", "out_shutter", "out_garage", "out_stone" };
        public static readonly string[] Names = { "Walls", "Lower walls", "Trim & windows", "Curtains", "Floor", "Doors", "Stairs",
            "Walls", "Roof", "Trim", "Front door", "Shutters", "Garage door", "Stonework" };
        /// <summary>More paints than a home has parts and rooms: a list longer than this is refused by the host.</summary>
        public const int MaxPaints = 160;

        static Color H(string h) => SidUI.Hex(h);
        // what the houses were built in: base colour, part, lowest and highest shade of it used (SidneyHousing, HouseTwo, HouseThree)
        struct Built { public Color c; public byte part; public float lo, hi; }
        static readonly Built[] built =
        {
            B("#A9C2A4", Lower), B("#B9C8DC", Lower),                                                       // the cottages' panelling (bedroom: blue)
            B("#EBB59F", Curtain), B("#A9C49B", Curtain), B("#F2DC9A", Curtain), B("#B9CFE6", Curtain),
            B("#FFF8EE", Trim), B("#FFF8EF", Trim), B("#F6EEDF", Trim),                                      // mouldings, frames; stair risers
            B("#9A6440", Door), B("#9A5A2E", Door), B("#7E4824", Door), B("#2F4A70", Door),
            B("#A9592A", Stairs),
            B("#B2BCA5", Wall), B("#F2C9A2", Wall), B("#F0D3AF", Wall),                                        // board joints, the stairwell's walls
        };
        static Built B(string hex, int part) => new Built { c = H(hex), part = (byte)part, lo = 0.76f, hi = 1.16f };

        // ------------------------------------------------------------ what is painted
        static List<SidPaint> List(SidHomeContext ctx) => ctx?.getPaints?.Invoke();
        /// <summary>The colour of a part in a room (white = as built): the room's own, else the whole house's.</summary>
        public static Color Get(SidHomeContext ctx, int part, int room)
        {
            var list = List(ctx); string id = Ids[part];
            if (list != null && room >= 0) foreach (var p in list) if (p.room == room && p.part == id) return p.color;
            return Whole(ctx, part);
        }
        static Color Whole(SidHomeContext ctx, int part)
        {
            if (part == Wall) return ctx.getWallTint != null ? ctx.getWallTint() : Color.white;
            if (part == Floor) return ctx.getFloorTint != null ? ctx.getFloorTint() : Color.white;
            var list = List(ctx);
            if (list != null) foreach (var p in list) if (p.room < 0 && p.part == Ids[part]) return p.color;
            return Color.white;
        }
        /// <summary>Paint a part of one room, or of the whole house (room -1: every room follows).  Shown by the next Apply.</summary>
        public static void Set(SidHomeContext ctx, int part, int room, Color c)
        {
            if (ctx == null) return;
            c.a = 1; var list = List(ctx); string id = Ids[part];
            if (room >= 0 && list == null) room = -1;
            if (room < 0)
            {
                list?.RemoveAll(p => p.part == id);
                if (part == Wall) ctx.setWallTint?.Invoke(c);
                else if (part == Floor) ctx.setFloorTint?.Invoke(c);
                else if (c != Color.white) list?.Add(new SidPaint { part = id, room = -1, color = c });
                return;
            }
            list.RemoveAll(p => p.part == id && p.room == room);
            if (c != Whole(ctx, part)) list.Add(new SidPaint { part = id, room = room, color = c });
        }
        public static List<SidPaint> Copy(List<SidPaint> from)
        {
            var l = new List<SidPaint>(); if (from != null) foreach (var p in from) if (p != null) l.Add(new SidPaint { part = p.part, room = p.room, color = p.color });
            return l;
        }
        /// <summary>Is any of this part painted (the cozy stars count painted walls and floors)?</summary>
        public static Color Any(SidHomeContext ctx, int part)
        {
            var c = Whole(ctx, part); if (c != Color.white) return c;
            var list = List(ctx); if (list != null) foreach (var p in list) if (p.part == Ids[part] && p.color != Color.white) return p.color;
            return Color.white;
        }
        /// <summary>The host's check of a list of paints sent by a player ("mat", "nomat": a doormat not yet turned into a piece of
        /// furniture, SidDoormat.Ensure).</summary>
        public static bool Valid(List<SidPaint> list, Func<Color, bool> colour)
        {
            if (list == null) return true;
            if (list.Count > MaxPaints) return false;
            foreach (var p in list) if (p == null || Array.IndexOf(Ids, p.part) < 0 && p.part != "mat" && p.part != "nomat" || p.room < -1 || p.room > 31 || !colour(p.color)) return false;
            return true;
        }

        // ------------------------------------------------------------ colours to choose from
        /// <summary>For walls, curtains, trim and doors (white = the house's own).</summary>
        public static readonly Color[] Paints = { Color.white, H("#FBE7D6"), H("#E3EFD9"), H("#DCEAF4"), H("#F6DCE4"), H("#FFF1C9"), H("#E8DFF2"), H("#D9CBB8"),
            H("#FBF8F2"), H("#A9C3A4"), H("#8FB3C9"), H("#E5A48F"), H("#C9C5BE"), H("#5F7F8C"),
            H("#F0CE7A"), H("#D9A0AE"), H("#B9A4D6"), H("#9ED3C3"), H("#C96F5A"), H("#6F8F6B"), H("#34557A"), H("#7D4A5E"), H("#7A5C46"), H("#454B55") };
        public static readonly Color[] FloorPaints = { Color.white, H("#D9B48C"), H("#B98A62"), H("#8E6A50"), H("#E6D5BE"), H("#C9A7A0"), H("#5E4636"), H("#B9B4AC"), H("#F3EEE6"),
            H("#A4553F"), H("#C99C5E"), H("#9FB09A"), H("#8FA6B5"), H("#6E7780"), H("#D8B8C0"), H("#3E3A3A") };
        public static Color[] PaletteFor(int part) => part == OutRoof ? SidHouseFront.RoofPaints : part == Floor || part == Stairs || part == OutStone ? FloorPaints : Paints;

        /// <summary>A ready-made set of colours for a room that go together.</summary>
        public class Look { public string name; public Color[] c; }
        //                                                              walls        lower        trim         curtains     floor        doors        stairs
        public static readonly Look[] Looks =
        {
            L("Original", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF"),
            L("Seaside",  "#DCEAF4", "#8FB3C9", "#FBF8F2", "#F0CE7A", "#D9B48C", "#5F7F8C", "#B98A62"),
            L("Garden",   "#E3EFD9", "#A9C3A4", "#FBF8F2", "#F2C6CF", "#B98A62", "#6F8F6B", "#8E6A50"),
            L("Sunset",   "#FBE7D6", "#E5A48F", "#FFF6EA", "#C96F5A", "#8E6A50", "#A4553F", "#5E4636"),
            L("Lavender", "#E8DFF2", "#B9A4D6", "#FBF8F2", "#8F7BB8", "#E6D5BE", "#7D6A9C", "#C9A7A0"),
            L("Lemon",    "#FFF1C9", "#F0CE7A", "#FBF8F2", "#8FB3C9", "#C99C5E", "#5F7F8C", "#B98A62"),
            L("Rose",     "#F6DCE4", "#D9A0AE", "#FBF8F2", "#A9C3A4", "#E6D5BE", "#7D4A5E", "#C9A7A0"),
            L("Mint",     "#E9F5EF", "#9ED3C3", "#FBF8F2", "#FBE7D6", "#F3EEE6", "#5F7F8C", "#B9B4AC"),
            L("Cabin",    "#E6D5BE", "#B98A62", "#7A5C46", "#A4553F", "#5E4636", "#5E4636", "#5E4636"),
            L("Modern",   "#FBF8F2", "#C9C5BE", "#454B55", "#5F7F8C", "#B9B4AC", "#454B55", "#6E7780"),
        };
        static Look L(string name, params string[] hex) => new Look { name = name, c = Array.ConvertAll(hex, H) };

        // ------------------------------------------------------------ the shell's meshes
        class Shape { public Vector3[] v; public int[] t; public Color[] c; public byte[] part; public float[] shade; public int parts; public Color[] own; public float[] much; }
        static readonly Dictionary<(Mesh, int), Shape> shapes = new Dictionary<(Mesh, int), Shape>();
        class Laid { public Mesh mesh, layer; public int key; }
        static readonly Dictionary<Renderer, Laid> laid = new Dictionary<Renderer, Laid>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { shapes.Clear(); laid.Clear(); preview = null; }

        static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        /// <summary>What kind of mesh a renderer of the shell is: 0 plaster, 1 boards, 2 trim, -1 none of ours.</summary>
        static int Kind(Renderer r)
        {
            var m = r.sharedMaterial; if (!m) return -1;
            string n = m.name;
            if (n.StartsWith("M_InteriorGlow")) return -1;
            if (n.StartsWith("M_Interior")) return 0;
            if (n.StartsWith("M_Floor")) return 1;
            if (!n.StartsWith("M_HouseTrim")) return -1;
            n = r.name;
            return n.StartsWith("Floor mat") || n.StartsWith("Backdrop") || n.StartsWith("Plinth") || n.StartsWith("Garden") || n.StartsWith("Ceiling") || n.StartsWith("Pendant") || n.StartsWith("Fixtures") ? -1 : 2;
        }

        static Shape ShapeOf(Renderer r, int kind)
        {
            var mf = r.GetComponent<MeshFilter>(); var m = mf ? mf.sharedMesh : null; if (!m || kind < 0) return null;
            if (shapes.TryGetValue((m, kind), out var s)) return s;
            shapes[(m, kind)] = null;
            if (!m.isReadable) return null;
            s = new Shape { v = m.vertices, t = m.triangles, c = m.colors, own = new Color[Count], much = new float[Count] };
            int n = s.v.Length; s.part = new byte[n]; s.shade = new float[n];
            bool hasC = s.c.Length == n; if (!hasC) { s.c = new Color[n]; for (int i = 0; i < n; i++) s.c[i] = Color.white; }
            var weight = new float[Count]; var tally = new Dictionary<(int, Color32), int>();
            for (int i = 0; i < n; i++)
            {
                s.shade[i] = 1; int p = kind == 0 ? Wall : kind == 1 ? Floor : Nothing;
                if (kind == 2) p = Find(s.c[i], s.v[i].y, out s.shade[i]);
                s.part[i] = (byte)p;
                if (p == Nothing) continue;
                s.parts |= 1 << p;
                // the part's own colour (for "Original"): the one most of it has
                Color32 c32 = s.c[i]; c32.a = 255; tally.TryGetValue((p, c32), out int k); tally[(p, c32)] = ++k; s.much[p]++;
                if (k > weight[p]) { weight[p] = k; s.own[p] = c32; }
            }
            return shapes[(m, kind)] = s;
        }
        static int Find(Color c, float y, out float shade)
        {
            shade = 1; int best = Nothing; float off = 0.0125f, lum = Lum(c);
            foreach (var b in built)
            {
                float k = lum / Lum(b.c); if (k < b.lo || k > b.hi) continue;
                float d = Mathf.Max(Mathf.Abs(c.r - b.c.r * k), Mathf.Max(Mathf.Abs(c.g - b.c.g * k), Mathf.Abs(c.b - b.c.b * k)));
                if (d >= off) continue;
                if (b.part == Curtain && y < 0.78f) continue;
                off = d; best = b.part; shade = k;
            }
            // House 3's gallery is panelled below its chair rail in the trim's own white, a touch darker
            if (best == Trim && y > 0.145f && y < 0.865f && (Mathf.Abs(shade - 0.99f) < 0.004f || Mathf.Abs(shade - 0.96f) < 0.004f) && lum < 0.966f) best = Lower;
            return best;
        }

        static readonly List<Renderer> shell = new List<Renderer>(); static readonly List<int> shellMask = new List<int>();
        /// <summary>The renderers a home is made of (directly under its frame; the furniture has a root of its own) and the rooms
        /// each belongs to (bits; 0: the house is not shown room by room).  What two rooms share, like a door, takes the colour
        /// given to it last, in either.</summary>
        static void Collect(SidHomeContext ctx)
        {
            shell.Clear(); shellMask.Clear();
            if (ctx.id == "cottage") { foreach (var r in SidDecorCottage.Paintable) if (r) { shell.Add(r); shellMask.Add(0); } return; }
            if (!ctx.frame) return;
            var view = ctx.frame.GetComponent<SidRoomView>();
            foreach (Transform c in ctx.frame)
            {
                var mr = c.GetComponent<MeshRenderer>(); if (!mr) continue;
                int at = view ? view.renderers.IndexOf(mr) : -1;
                shell.Add(mr); shellMask.Add(at >= 0 && at < view.masks.Count ? view.masks[at] : 0);
            }
        }

        /// <summary>The parts this room has (bits), and each one's own colour.</summary>
        public static int PartsIn(SidHomeContext ctx, int room, Color[] own = null)
        {
            if (ctx == null) return 0;
            Collect(ctx); int parts = 0; var most = own != null ? new float[Count] : null;
            for (int i = 0; i < shell.Count; i++)
            {
                if (room >= 0 && shellMask[i] != 0 && (shellMask[i] & (1 << room)) == 0) continue;
                var s = ShapeOf(shell[i], Kind(shell[i])); if (s == null) continue;
                parts |= s.parts;
                if (own != null) for (int p = 0; p < Count; p++) if ((s.parts & (1 << p)) != 0) { float w = s.much[p] * (room >= 0 && shellMask[i] == 1 << room ? 20 : 1); if (w > most[p]) { most[p] = w; own[p] = s.own[p]; } }
            }
            return parts;
        }

        // ------------------------------------------------------------ trying a colour
        /// <summary>A colour shown but not kept (it is being mixed): for one part, in one room or the whole house.</summary>
        class Trial { public SidHomeContext ctx; public int part, room; public Color c; }
        static Trial preview;
        public static void Preview(SidHomeContext ctx, int part, int room, Color c) { preview = new Trial { ctx = ctx, part = part, room = room, c = c }; Apply(ctx); }
        public static void EndPreview() { if (preview == null) return; var c = preview.ctx; preview = null; Apply(c); }
        static bool In(int room, int mask) => room < 0 || mask == 0 || (mask & (1 << room)) != 0;
        /// <summary>The colour to draw a part of the shell in: one being tried, else the one its rooms were given last, else the
        /// whole house's.</summary>
        static Color Shown(SidHomeContext ctx, int part, int mask)
        {
            if (preview != null && preview.ctx == ctx && preview.part == part && In(preview.room, mask)) return preview.c;
            var list = List(ctx);
            if (list != null && mask != 0) for (int i = list.Count - 1; i >= 0; i--) if (list[i].room >= 0 && (mask & (1 << list[i].room)) != 0 && list[i].part == Ids[part]) return list[i].color;
            return Whole(ctx, part);
        }

        /// <summary>The colour an outside part is to be drawn in: the one being tried, else the one it was given.</summary>
        internal static Color Now(SidHomeContext ctx, int part, int slot) => preview != null && preview.ctx == ctx && preview.part == part ? preview.c : Get(ctx, part, slot);

        static MaterialPropertyBlock block;
        // The rooms' warm light turns pale blue into grey: paint leans the other way, so a wall looks like its swatch (linear;
        // measured from pictures of painted rooms).
        static readonly Vector4 WallGain = new Vector4(0.9f, 1.12f, 1.38f, 1), FloorGain = new Vector4(0.88f, 1.04f, 1.36f, 1);
        static readonly int ColorId = Shader.PropertyToID("_Color"), PaintId = Shader.PropertyToID("_Paint"), PaintLumId = Shader.PropertyToID("_PaintLum"), PaintGainId = Shader.PropertyToID("_PaintGain");

        /// <summary>Show a home's colours.  Only what changed is painted again.</summary>
        public static void Apply(SidHomeContext ctx)
        {
            if (ctx == null) return;
            Collect(ctx); Forget();
            var mpb = block ??= new MaterialPropertyBlock(); bool ownMat = ctx.ownMat != null && ctx.ownMat();
            for (int i = 0; i < shell.Count; i++)
            {
                var r = shell[i]; int kind = Kind(r), room = shellMask[i];
                if (SidDoormat.BuiltIn(r) && r.gameObject.activeSelf == ownMat) r.gameObject.SetActive(!ownMat);      // (this home has a doormat of its own)
                if (kind < 0) continue;
                if (kind <= 1)
                {
                    int part = kind == 0 ? Wall : Floor; var c = Shown(ctx, part, room); bool painted = c != Color.white;
                    // a chosen colour covers the plaster or the boards (multiplied over peach walls blue came out grey-brown);
                    // white = the house's own colours, as built
                    r.GetPropertyBlock(mpb, 0);
                    mpb.SetColor(ColorId, c);
                    mpb.SetFloat(PaintId, painted ? 1 : 0);
                    mpb.SetFloat(PaintLumId, painted && kind == 1 ? Boards(r) : 0);
                    mpb.SetVector(PaintGainId, kind == 0 ? WallGain : FloorGain);
                    r.SetPropertyBlock(mpb, 0);
                    continue;
                }
                Lay(ctx, r as MeshRenderer, kind, room);
            }
            SidHouseFront.Apply(ctx);
        }

        /// <summary>Lay the painted colours over a trim mesh, or take them off when nothing in it is painted.</summary>
        static void Lay(SidHomeContext ctx, MeshRenderer r, int kind, int room)
        {
            var s = r ? ShapeOf(r, kind) : null; if (s == null) return;
            int key = 17; bool any = false; var to = new Color[Count]; var on = new bool[Count];
            for (int p = 0; p < Count; p++)
            {
                if ((s.parts & (1 << p)) == 0) continue;
                var c = Shown(ctx, p, room); on[p] = c != Color.white; if (!on[p]) continue;
                to[p] = Gained(c); any = true; key = unchecked((key * 31 + p) * 31 + c.GetHashCode());
            }
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            laid.TryGetValue(r, out var l);
            if (!any) { if (r.additionalVertexStreams) r.additionalVertexStreams = null; if (l != null) { if (l.layer) UnityEngine.Object.Destroy(l.layer); laid.Remove(r); } return; }
            if (l != null && l.key == key && l.mesh == mesh && l.layer) return;
            if (l == null || l.mesh != mesh || !l.layer)
            {
                if (l != null && l.layer) UnityEngine.Object.Destroy(l.layer);
                l = new Laid { mesh = mesh, layer = new Mesh { name = mesh.name + " (painted)", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 } };
                l.layer.SetVertices(s.v); laid[r] = l;
            }
            l.key = key;
            var cs = new Color[s.v.Length];
            for (int i = 0; i < cs.Length; i++)
            {
                int p = s.part[i]; if (p == Nothing) { cs[i] = s.c[i]; continue; }
                var c = on[p] ? to[p] * s.shade[i] : s.c[i];
                c.a = s.c[i].a; cs[i] = c;
            }
            l.layer.SetColors(cs); l.layer.UploadMeshData(false);
            r.additionalVertexStreams = l.layer;
        }
        static Color Gained(Color c)
        {
            var l = c.linear; l.r *= WallGain.x; l.g *= WallGain.y; l.b *= WallGain.z;
            var g = l.gamma; return new Color(Mathf.Min(1, g.r), Mathf.Min(1, g.g), Mathf.Min(1, g.b), 1);
        }
        /// <summary>Take the painted layers off a home whose meshes are about to change (a cottage cut to another shape): the next
        /// Apply lays them again over the new ones.</summary>
        internal static void Strip(Transform frame)
        {
            if (!frame) return;
            foreach (var r in frame.GetComponentsInChildren<MeshRenderer>(true)) if (laid.TryGetValue(r, out var l)) { r.additionalVertexStreams = null; if (l.layer) UnityEngine.Object.Destroy(l.layer); laid.Remove(r); }
        }
        static readonly List<Renderer> dead = new List<Renderer>();
        static void Forget()
        {
            dead.Clear(); foreach (var kv in laid) if (!kv.Key) dead.Add(kv.Key);
            foreach (var r in dead) { if (laid[r].layer) UnityEngine.Object.Destroy(laid[r].layer); laid.Remove(r); }
            if (shapes.Count > 400) { var gone = new List<(Mesh, int)>(); foreach (var k in shapes.Keys) if (!k.Item1) gone.Add(k); foreach (var k in gone) shapes.Remove(k); }
        }
        static readonly Dictionary<Mesh, float> boards = new Dictionary<Mesh, float>();
        /// <summary>How bright a floor's boards are as built (linear): painting keeps the darker joints between them.</summary>
        static float Boards(Renderer r)
        {
            var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null; if (!mesh) return 0;
            if (boards.TryGetValue(mesh, out var v)) return v;
            v = 0; var cs = mesh.isReadable ? mesh.colors : null;
            if (cs != null) foreach (var c in cs) v = Mathf.Max(v, Lum(c.linear));
            return boards[mesh] = v;       // (the boards are the lightest thing in a floor mesh)
        }

        /// <summary>The part of the room under a ray (walls the dollhouse view has cut away don't count): -1 for none.  Exactly what
        /// is drawn there, so pointing at a curtain is the curtain and not the wall behind it.</summary>
        public static int Pick(SidHomeContext ctx, Ray world, out Vector3 at, out float distance)
        {
            at = default; distance = float.MaxValue; int found = -1;
            if (ctx == null) return -1;
            Collect(ctx);
            for (int i = 0; i < shell.Count; i++)
            {
                var r = shell[i]; if (!r.enabled || !r.gameObject.activeSelf || r.forceRenderingOff || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly || !r.bounds.IntersectRay(world, out float near) || near > distance) continue;
                var s = ShapeOf(r, Kind(r)); if (s == null) continue;
                var o = r.transform.InverseTransformPoint(world.origin); var d = r.transform.InverseTransformDirection(world.direction);
                for (int k = 0; k + 2 < s.t.Length; k += 3)
                {
                    int ia = s.t[k]; if (!Hit(o, d, s.v[ia], s.v[s.t[k + 1]], s.v[s.t[k + 2]], out float t) || t >= distance) continue;
                    distance = t; found = s.part[ia] == Nothing ? -1 : s.part[ia];
                }
            }
            if (distance < float.MaxValue) at = world.GetPoint(distance);
            return found;
        }
        internal static bool Hit(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0; var e1 = b - a; var e2 = c - a; var p = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, p);
            if (det < 1e-9f) return false;                          // (seen from behind, or edge on)
            var q = o - a; float u = Vector3.Dot(q, p) / det; if (u < 0 || u > 1) return false;
            var w = Vector3.Cross(q, e1); float v = Vector3.Dot(d, w) / det; if (v < 0 || u + v > 1) return false;
            t = Vector3.Dot(e2, w) / det; return t > 0.01f;
        }
        /// <summary>For checks: the colour a part is drawn in somewhere in a room now (its lightest vertex), as laid over the mesh.</summary>
        internal static Color TestDrawn(SidHomeContext ctx, int part, int room)
        {
            Collect(ctx); var best = Color.clear;
            for (int i = 0; i < shell.Count; i++)
            {
                if (room >= 0 && !In(room, shellMask[i])) continue; var r = shell[i] as MeshRenderer; var s = r ? ShapeOf(r, Kind(r)) : null; if (s == null || (s.parts & (1 << part)) == 0) continue;
                var cs = r.additionalVertexStreams ? r.additionalVertexStreams.colors : s.c;
                for (int k = 0; k < cs.Length && k < s.part.Length; k++) if (s.part[k] == part && Lum(cs[k]) > Lum(best)) best = cs[k];
            }
            return best;
        }
    }
}
