using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Grace's House inside (the Design Team's 05 vestibule, 06 great room, 07 Grace's studio, 08 Grace's bedroom, 09 ground
    /// floor plan, 10 upper floor plan), below the town at y -152 like every room behind a door.  The room's frame is the house's own:
    /// x to the east (the model's x), z towards the street (the model's y: the front wall is z 0, the back wall z -13.2), so every
    /// window inside stands where the facade has it (WIN-3).  The upper floor lies 40 m east of the ground floor in the same frame and
    /// the same SidRoom; E at the foot of the stairs takes you up, E at the stair head down (as in Houses 2 and 3).
    ///
    /// Ground floor (09): the vestibule (stairs, the sage French doors to the great room), the office and the den (TV) on the east
    /// side, the guest bathroom and the small bedroom at the front, the great room with the stone fireplace, the kitchen along the
    /// back (its door to the kitchen garden) and the dining nook (the French doors to the terrace), and Grace's studio, the whole
    /// depth of the west side: class tables, the sewing table, the fabric shelves, mannequins and the chalkboard.  Upper floor (10):
    /// the hall and stairwell in the middle, Grace's room (the balcony doors over the garden) and three bedrooms, each with its own
    /// bathroom.  Rooms are built from rectangles (cells): walls go where a cell meets another room or the outside, doorways and
    /// windows are cut where the plan says, and each wall gets its own collider.</summary>
    public static partial class SidneyPolish
    {
        static Material ghViewDay, ghViewDusk;
        static readonly Rect GhStairHole = Rect.MinMaxRect(1.92f, -4.4f + GhPartInset, 2.97f, -2.75f);
        const float GhUpperX = 40f;
        const float GhExtInset = 0.16f, GhPartInset = 0.07f;
        static readonly Color GhWall = H("#F2E7D3"), GhSage = H("#A9BDA0"), GhSageDk = H("#8EA585"), GhTrim = H("#FBF6EC"), GhCeil = H("#FAF2E4"),
            GhFloorA = H("#D99B5E"), GhFloorB = H("#CD8E53"), GhBeam = H("#F2E4CC"), GhWood = H("#A9703F"), GhWoodDk = H("#7B5032"), GhWoodLt = H("#C98E55"),
            GhStone = H("#BBB1A3"), GhStoneDk = H("#9C9285"), GhNavy = H("#3A5480"), GhBlue = H("#90AFD8"), GhCream = H("#F7F0E3"), GhLav = H("#C9BDE2"),
            GhBrass = H("#C9A24A"), GhTileA = H("#EEF3EF"), GhTileB = H("#B7CDBF"), GhLilac = H("#DCD9EA"), GhBlueWall = H("#DCE7EF"), GhGreen = H("#5E8E5A"),
            GhPendant = H("#3F5A4B"), GhRugA = H("#F1E8D6"), GhRugB = H("#8AA6CE"), GhRugSage = H("#9DB596"), GhFloral = H("#F5EEDD");

        class GhRoomDef
        {
            public string name; public int floor; public float h = 3.2f; public Color wall = GhWall; public Color floorA = GhFloorA, floorB = GhFloorB;
            public bool wainscot = true, tile, vault; public Color wainscotCol = GhSage;
            public List<Rect> cells = new List<Rect>();
        }
        struct GhOpen { public int floor; public bool alongX; public float at, s0, s1, y0, y1; public int kind; }   // kind 0 doorway, 1 window, 2 glazed door, 3 front door

        static Rect R(float x0, float z0, float x1, float z1) => Rect.MinMaxRect(x0, z0, x1, z1);

        /// <summary>The plan (09, 10): rooms as cells in the house's frame (x east, z towards the street).</summary>
        static List<GhRoomDef> GhPlan()
        {
            return new List<GhRoomDef>
            {
                new GhRoomDef { name = "Vestibule", floor = 0, h = 3.2f, cells = { R(1.8f, -4.4f, 6.2f, 0f) } },
                new GhRoomDef { name = "Office", floor = 0, h = 3.2f, wall = H("#EFE3CC"), cells = { R(6.2f, -4.4f, 9.8f, 0f) } },
                new GhRoomDef { name = "Den", floor = 0, h = 3.2f, wall = H("#EADCC4"), cells = { R(6.2f, -8.8f, 9.8f, -4.4f) } },
                new GhRoomDef { name = "Guest bathroom", floor = 0, h = 3.2f, wall = H("#EAF1EC"), tile = true, wainscot = false, cells = { R(-0.6f, -4.4f, 1.8f, 0f) } },
                new GhRoomDef { name = "Small bedroom", floor = 0, h = 3.2f, wall = GhBlueWall, cells = { R(-4.4f, -4.4f, -0.6f, 0f) } },
                new GhRoomDef { name = "Great room", floor = 0, h = 3.4f, vault = true, wainscot = false, cells = { R(-4.4f, -13.2f, 6.2f, -4.4f), R(6.2f, -13.2f, 9.8f, -8.8f) } },
                new GhRoomDef { name = "Grace's studio", floor = 0, h = 3.4f, wall = GhLilac, wainscotCol = H("#9FB89A"), cells = { R(-9.8f, -13.2f, -4.4f, 0f) } },
                // upper floor (10): the hall and stairwell in the middle, two bedrooms each side, each with its bathroom
                new GhRoomDef { name = "Upstairs hall", floor = 1, h = 2.9f, cells = { R(-1.6f, -13.2f, 0.9f, 0f) } },
                new GhRoomDef { name = "South bedroom", floor = 1, h = 2.9f, wall = H("#F3E3D6"), cells = { R(-9.8f, -6.5f, -4.2f, 0f), R(-4.2f, -3.6f, -1.6f, 0f) } },
                new GhRoomDef { name = "South bathroom", floor = 1, h = 2.9f, wall = H("#EAF1EC"), tile = true, wainscot = false, cells = { R(-4.2f, -6.5f, -1.6f, -3.6f) } },
                new GhRoomDef { name = "Grace's bedroom", floor = 1, h = 3.3f, wall = GhWall, cells = { R(-9.8f, -13.2f, -4.2f, -6.5f), R(-4.2f, -13.2f, -1.6f, -9.6f) } },
                new GhRoomDef { name = "Grace's bathroom", floor = 1, h = 2.9f, wall = H("#E4EEF0"), tile = true, wainscot = false, cells = { R(-4.2f, -9.6f, -1.6f, -6.5f) } },
                new GhRoomDef { name = "West bedroom", floor = 1, h = 2.9f, wall = H("#E9EEDF"), cells = { R(2.9f, -6.5f, 5.0f, 0f), R(0.9f, -3.8f, 2.9f, 0f) } },
                new GhRoomDef { name = "West bathroom", floor = 1, h = 2.9f, wall = H("#EAF1EC"), tile = true, wainscot = false, cells = { R(0.9f, -6.5f, 2.9f, -3.8f) } },
                new GhRoomDef { name = "North bedroom", floor = 1, h = 2.9f, wall = H("#E7E2F0"), cells = { R(2.9f, -13.2f, 5.0f, -6.5f), R(0.9f, -13.2f, 2.9f, -9.4f) } },
                new GhRoomDef { name = "North bathroom", floor = 1, h = 2.9f, wall = H("#E4EEF0"), tile = true, wainscot = false, cells = { R(0.9f, -9.4f, 2.9f, -6.5f) } },
            };
        }

        /// <summary>Doorways and windows.  Windows and glazed doors stand where the model (grace_house.py) has them: interior y = the
        /// model's height less the floor (0.55 downstairs, 3.55 upstairs).</summary>
        static List<GhOpen> GhOpenings()
        {
            var l = new List<GhOpen>();
            void D(int f, bool alongX, float at, float s0, float s1, float top = 2.25f) => l.Add(new GhOpen { floor = f, alongX = alongX, at = at, s0 = s0, s1 = s1, y0 = 0, y1 = top, kind = 0 });
            void Wn(int f, bool alongX, float at, float c, float w, float y0, float h) => l.Add(new GhOpen { floor = f, alongX = alongX, at = at, s0 = c - w / 2, s1 = c + w / 2, y0 = y0, y1 = y0 + h, kind = 1 });
            void G(int f, bool alongX, float at, float c, float w, float h) => l.Add(new GhOpen { floor = f, alongX = alongX, at = at, s0 = c - w / 2, s1 = c + w / 2, y0 = 0.05f, y1 = h, kind = 2 });
            // ground floor: doorways
            D(0, true, -4.4f, 3.2f, 5.2f, 2.5f);          // vestibule - great room (the sage French doors, open)
            D(0, false, 6.2f, -3.2f, -1.9f);              // vestibule - office
            D(0, false, 6.2f, -8.0f, -5.2f, 2.6f);        // great room - den (a wide opening)
            D(0, true, -4.4f, 0.1f, 0.95f);               // great room - guest bathroom
            D(0, true, -4.4f, -1.7f, -0.75f);             // great room - small bedroom
            D(0, false, -4.4f, -11.9f, -10.2f, 2.5f);     // great room (kitchen) - studio (double doors)
            // ground floor: the facade's windows (grace_house.py, minus the floor 0.55) and doors
            l.Add(new GhOpen { floor = 0, alongX = true, at = 0f, s0 = 4.0f - 0.55f, s1 = 4.0f + 0.55f, y0 = 0, y1 = 2.3f, kind = 3 });   // the front door
            Wn(0, true, 0f, 3.0f, 0.6f, 0.25f, 1.95f);                 // its side light
            Wn(0, true, 0f, -2.4f, 2.7f, 0.65f, 2.15f);                // the picture window and its transom lights
            Wn(0, true, 0f, 0.55f, 0.6f, 1.55f, 0.9f);                 // guest bathroom
            Wn(0, true, 0f, 8.6f, 1.2f, 0.8f, 1.7f);                   // office
            Wn(0, true, 0f, -7.2f, 1.6f, 0.8f, 1.8f);                  // studio, front
            foreach (var u in new[] { 2.4f, 6.6f, 10.8f }) Wn(0, false, -9.8f, -u, 1.6f, 0.75f, 1.85f);   // studio, west
            Wn(0, false, 9.8f, -2.2f, 1.2f, 0.8f, 1.7f);               // office, east
            Wn(0, false, 9.8f, -6.6f, 1.2f, 0.8f, 1.7f);               // den, east
            Wn(0, true, -13.2f, 0f, 6.7f, 0.9f, 2.4f);                 // the great room's glass wall (above the kitchen counters)
            G(0, true, -13.2f, 4.35f, 1.1f, 2.25f);                    // the kitchen garden door
            G(0, true, -13.2f, 7.6f, 1.6f, 2.25f);                     // the dining nook's French doors to the terrace
            Wn(0, true, -13.2f, -8.4f, 1.5f, 0.75f, 1.8f);             // studio, back
            Wn(0, true, -13.2f, -6.2f, 0.9f, 0.75f, 1.8f);
            // upper floor: doorways
            D(1, false, -1.6f, -2.6f, -1.7f);             // hall - south bedroom
            D(1, false, -1.6f, -12.4f, -11.5f);           // hall - Grace's bedroom
            D(1, false, 0.9f, -2.6f, -1.7f);              // hall - west bedroom
            D(1, false, 0.9f, -12.4f, -11.5f);            // hall - north bedroom
            D(1, false, -4.2f, -5.6f, -4.7f);             // south bedroom - its bathroom
            D(1, false, -4.2f, -8.6f, -7.7f);             // Grace's bedroom - her bathroom
            D(1, false, 2.9f, -5.6f, -4.7f);              // west bedroom - its bathroom
            D(1, false, 2.9f, -8.4f, -7.5f);              // north bedroom - its bathroom
            // upper floor: the facade's windows (minus the floor 3.55)
            Wn(1, true, 0f, -0.95f, 1.1f, 1.55f, 1.35f);               // the front gable: the hall
            Wn(1, true, 0f, 2.15f, 1.1f, 1.55f, 1.35f);                // ... and the west bedroom
            Wn(1, true, 0f, -7.2f, 1.3f, 0.85f, 1.4f);                 // south bedroom, front
            Wn(1, false, -9.8f, -3.4f, 1.2f, 0.85f, 1.4f);             // south bedroom, west
            Wn(1, false, -9.8f, -9.6f, 1.2f, 0.85f, 1.4f);             // Grace's bedroom, west
            G(1, true, -13.2f, -6.8f, 1.5f, 2.25f);                    // Grace's balcony doors (08: the harbour and Mount Baker)
            Wn(1, true, -13.2f, -4.75f, 0.8f, 0.85f, 1.35f);           // Grace's bedroom, back
            Wn(1, true, -13.2f, 4.3f, 1.1f, 0.85f, 1.35f);             // north bedroom, back
            Wn(1, true, -13.2f, -0.35f, 1.6f, 0.9f, 1.4f);             // the hall's window over the great room's gable
            return l;
        }

        // ------------------------------------------------------------------ the rooms
        static int GhRooms(Transform root, Matrix4x4 F, out Transform roomRoot, out Dictionary<string, Transform> spots)
        {
            roomRoot = new GameObject("Room").transform; roomRoot.SetParent(root); roomRoot.gameObject.AddComponent<SidRoom>();
            roomRoot.position = F.GetColumn(3); roomRoot.rotation = F.rotation;
            spots = new Dictionary<string, Transform>();
            ghWindows.Clear();
            GhViews();
            var plan = GhPlan(); var opens = GhOpenings();
            var frames = new[] { F, F * Matrix4x4.Translate(new Vector3(GhUpperX, 0, 0)) };
            var rnd = new System.Random(1404);
            for (int f = 0; f < 2; f++)
            {
                var Ff = frames[f];
                var shell = new MB(); var trim = new MB();
                var rooms = plan.Where(r => r.floor == f).ToList();
                var cells = rooms.SelectMany(r => r.cells.Select(c => (room: r, cell: c))).ToList();
                // floors and ceilings
                var bounds = cells.Select(c => c.cell).Aggregate((a, b) => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax)));
                Wall(roomRoot, Ff, new Vector3(bounds.center.x, -0.06f, bounds.center.y), new Vector3(bounds.width + 0.4f, 0.12f, bounds.height + 0.4f), "Floor");
                var well = f == 1 ? R(-1.5f, -8.7f, -0.55f, -5.0f) : Rect.zero;
                foreach (var (room, cell) in cells)
                {
                    GhFloor(shell, room, cell, well, rnd);
                    if (room.vault) GhVault(shell, trim, room, cell);
                    else
                    {
                        // (the vestibule's ceiling is open over the top of the stairs: GhStairs draws the shaft above)
                        var c = Rect.MinMaxRect(cell.xMin - 0.05f, cell.yMin - 0.05f, cell.xMax + 0.05f, cell.yMax + 0.05f);
                        var hole = f == 0 && room.name == "Vestibule" ? GhStairHole : Rect.zero;
                        if (hole.width <= 0) LR(shell, c.xMin, c.xMax, room.h, room.h + 0.08f, c.yMin, c.yMax, GhCeil);
                        else
                        {
                            LR(shell, c.xMin, hole.xMin, room.h, room.h + 0.08f, c.yMin, c.yMax, GhCeil); LR(shell, hole.xMax, c.xMax, room.h, room.h + 0.08f, c.yMin, c.yMax, GhCeil);
                            LR(shell, hole.xMin, hole.xMax, room.h, room.h + 0.08f, c.yMin, hole.yMin, GhCeil); LR(shell, hole.xMin, hole.xMax, room.h, room.h + 0.08f, hole.yMax, c.yMax, GhCeil);
                        }
                    }
                    float ch = room.vault ? 5.2f : room.h;
                    Wall(roomRoot, Ff, new Vector3(cell.center.x, ch + 0.06f, cell.center.y), new Vector3(cell.width, 0.12f, cell.height), "Ceiling");
                }
                // walls: where a cell meets another room or the outside; doorways and windows cut in
                for (int ri = 0; ri < cells.Count; ri++)
                {
                    var (room, cell) = cells[ri];
                    foreach (var side in GhSides(cell))
                    {
                        foreach (var (s0, s1, other, otherIndex) in GhEdgeParts(cells, ri, side))
                        {
                            if (other == room) continue;
                            bool exterior = other == null;
                            float inset = exterior ? GhExtInset : GhPartInset;
                            float h = room.h;
                            var gaps = opens.Where(o => o.floor == f && o.alongX == side.alongX && Mathf.Abs(o.at - side.at) < 0.01f && o.s1 > s0 && o.s0 < s1).ToList();
                            GhWallSkin(shell, trim, room, side, s0, s1, inset, h, gaps);
                            // one collider per wall: the outside's, or the room with the lower index's
                            if (exterior || otherIndex > ri)
                            {
                                float thick = exterior ? 0.3f : 0.14f, hh = Mathf.Max(room.vault ? 5.6f : h, other != null ? (other.vault ? 5.6f : other.h) : h);
                                var solid = new List<(float, float)> { (s0, s1) };
                                foreach (var o in gaps.Where(o => o.kind == 0 || o.kind == 2 || o.kind == 3))
                                    solid = solid.SelectMany(p => Cut(p, o.s0, o.s1)).ToList();
                                foreach (var (a, b) in solid)
                                {
                                    if (b - a < 0.02f) continue;
                                    float m = (a + b) / 2;
                                    var c = side.alongX ? new Vector3(m, hh / 2, side.at + (exterior ? side.n * -0.08f : 0)) : new Vector3(side.at + (exterior ? side.n * -0.08f : 0), hh / 2, m);
                                    var size = side.alongX ? new Vector3(b - a, hh, thick) : new Vector3(thick, hh, b - a);
                                    Wall(roomRoot, Ff, c, size, "Wall");
                                }
                                foreach (var o in gaps.Where(o => o.kind == 0 || o.kind == 2 || o.kind == 3))
                                {
                                    float a = Mathf.Max(o.s0, s0), b = Mathf.Min(o.s1, s1); if (b - a < 0.02f) continue; float m = (a + b) / 2;
                                    var c = side.alongX ? new Vector3(m, (o.y1 + hh) / 2, side.at) : new Vector3(side.at, (o.y1 + hh) / 2, m);
                                    var size = side.alongX ? new Vector3(b - a, hh - o.y1, thick) : new Vector3(thick, hh - o.y1, b - a);
                                    Wall(roomRoot, Ff, c, size, "Lintel");
                                    // a glazed door or the front door is closed: its opening is solid too (you go through with E)
                                    if (o.kind != 0)
                                    {
                                        var cc = side.alongX ? new Vector3(m, o.y1 / 2, side.at) : new Vector3(side.at, o.y1 / 2, m);
                                        var ss = side.alongX ? new Vector3(b - a, o.y1, thick) : new Vector3(thick, o.y1, b - a);
                                        Wall(roomRoot, Ff, cc, ss, "Closed door");
                                    }
                                }
                            }
                        }
                    }
                }
                Emit(shell, f == 0 ? "Ground floor shell" : "Upper floor shell", roomRoot, Ff);
                Emit(trim, f == 0 ? "Ground floor trim" : "Upper floor trim", roomRoot, Ff);
                // the windows: frames, sashes and the painted harbour behind the glass
                foreach (var (side, o, frosted) in GhFacadeWindows(f, rooms))
                    GhWindow(roomRoot, Ff, side, o, f, frosted);
            }
            // stairs, fittings, furniture, lights and the points
            GhStairs(roomRoot, frames, spots);
            GhFurnish(roomRoot, frames, spots);
            return plan.Count;
        }

        static IEnumerable<(GhSide side, GhOpen opening, bool frosted)> GhFacadeWindows(int floor, List<GhRoomDef> rooms)
        {
            var sides = rooms.SelectMany(room => room.cells.SelectMany(cell => GhSides(cell).Select(side => (room, side)))).ToList();
            foreach (var o in GhOpenings().Where(o => o.floor == floor && (o.kind == 1 || o.kind == 2)))
            {
                var host = sides.First(p => p.side.alongX == o.alongX && Mathf.Abs(p.side.at - o.at) < 0.01f &&
                    p.side.s0 <= o.s0 + 0.01f && p.side.s1 >= o.s1 - 0.01f);
                yield return (host.side, o, host.room.tile);
            }
        }

        static IEnumerable<(float, float)> Cut((float a, float b) p, float c0, float c1)
        {
            if (c1 <= p.a || c0 >= p.b) { yield return p; yield break; }
            if (c0 > p.a) yield return (p.a, c0);
            if (c1 < p.b) yield return (c1, p.b);
        }

        struct GhSide { public bool alongX; public float at, s0, s1, n; }   // n: +1 = the room lies towards +z (alongX) or +x, -1 the other way
        static IEnumerable<GhSide> GhSides(Rect c)
        {
            yield return new GhSide { alongX = true, at = c.yMax, s0 = c.xMin, s1 = c.xMax, n = -1 };   // the front of the cell (the room lies behind it)
            yield return new GhSide { alongX = true, at = c.yMin, s0 = c.xMin, s1 = c.xMax, n = 1 };
            yield return new GhSide { alongX = false, at = c.xMax, s0 = c.yMin, s1 = c.yMax, n = -1 };
            yield return new GhSide { alongX = false, at = c.xMin, s0 = c.yMin, s1 = c.yMax, n = 1 };
        }

        /// <summary>A cell's side cut into parts by what lies across it: another cell (of the same room: open; of another room: a
        /// partition) or nothing (an outside wall).</summary>
        static List<(float s0, float s1, GhRoomDef other, int otherIndex)> GhEdgeParts(List<(GhRoomDef room, Rect cell)> cells, int self, GhSide side)
        {
            var across = new List<(float a, float b, GhRoomDef room, int index)>();
            for (int i = 0; i < cells.Count; i++)
            {
                if (i == self) continue;
                foreach (var s in GhSides(cells[i].cell))
                    if (s.alongX == side.alongX && Mathf.Abs(s.at - side.at) < 0.01f && s.n == -side.n && s.s1 > side.s0 + 0.01f && s.s0 < side.s1 - 0.01f)
                        across.Add((Mathf.Max(s.s0, side.s0), Mathf.Min(s.s1, side.s1), cells[i].room, i));
            }
            var cuts = new List<float> { side.s0, side.s1 };
            foreach (var a in across) { cuts.Add(a.a); cuts.Add(a.b); }
            cuts = cuts.Distinct().OrderBy(x => x).ToList();
            var parts = new List<(float, float, GhRoomDef, int)>();
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float a = cuts[i], b = cuts[i + 1]; if (b - a < 0.005f) continue; float m = (a + b) / 2;
                var hit = across.FirstOrDefault(x => x.a <= m && x.b >= m);
                parts.Add((a, b, hit.room, hit.room == null ? -1 : hit.index));
            }
            return parts;
        }

        /// <summary>A wall's face in one room: plaster above a sage wainscot (05, 07, 08), skirting and crown, cut round doorways and windows.</summary>
        static void GhWallSkin(MB sh, MB tr, GhRoomDef room, GhSide side, float s0, float s1, float inset, float h, List<GhOpen> gaps)
        {
            float d0 = side.at + side.n * inset, d1 = side.at + side.n * (inset - 0.05f);
            void Slab(float a, float b, float y0, float y1, Color c, float proud = 0f)
            {
                if (b - a < 0.005f || y1 - y0 < 0.005f) return;
                float f0 = d0 + side.n * proud, f1 = d1;
                if (side.alongX) LR(sh, a, b, y0, y1, Mathf.Min(f0, f1), Mathf.Max(f0, f1), c);
                else LR(sh, Mathf.Min(f0, f1), Mathf.Max(f0, f1), y0, y1, a, b, c);
            }
            void Band(MB mb, float a, float b, float y0, float y1, float proud, Color c)
            {
                if (b - a < 0.005f) return;
                float f0 = d0, f1 = d0 + side.n * proud;
                if (side.alongX) LR(mb, a, b, y0, y1, Mathf.Min(f0, f1), Mathf.Max(f0, f1), c);
                else LR(mb, Mathf.Min(f0, f1), Mathf.Max(f0, f1), y0, y1, a, b, c);
            }
            // the cut points along the wall
            var cuts = new List<float> { s0, s1 };
            foreach (var g in gaps) { cuts.Add(Mathf.Clamp(g.s0, s0, s1)); cuts.Add(Mathf.Clamp(g.s1, s0, s1)); }
            cuts = cuts.Distinct().OrderBy(x => x).ToList();
            float wy = room.wainscot ? 1.0f : 0f;
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float a = cuts[i], b = cuts[i + 1], m = (a + b) / 2;
                var gap = gaps.FirstOrDefault(g => g.s0 < m && g.s1 > m); bool inGap = gaps.Any(g => g.s0 < m && g.s1 > m);
                float lo = inGap ? gap.y0 : 0f, hi = inGap ? gap.y1 : 0f;
                // below the opening (a window's sill wall) and above it, or the whole height
                var spans = inGap ? new List<(float, float)> { (0f, lo), (hi, h) } : new List<(float, float)> { (0f, h) };
                foreach (var (y0, y1) in spans)
                {
                    if (y1 - y0 < 0.005f) continue;
                    if (room.tile && y0 < 1.2f) { Slab(a, b, y0, Mathf.Min(y1, 1.2f), GhTileA); if (y1 > 1.2f) Slab(a, b, 1.2f, y1, room.wall); }
                    else if (wy > 0 && y0 < wy) { Slab(a, b, y0, Mathf.Min(y1, wy), room.wainscotCol); if (y1 > wy) Slab(a, b, wy, y1, room.wall); }
                    else Slab(a, b, y0, y1, room.wall);
                    if (y0 < 0.01f) Band(tr, a, b, 0f, 0.13f, 0.025f, GhTrim);                         // skirting
                    if (wy > 0 && y0 < wy && y1 > wy) Band(tr, a, b, wy - 0.02f, wy + 0.05f, 0.035f, GhTrim);   // the wainscot's cap
                    if (room.tile && y0 < 1.2f && y1 > 1.2f) Band(tr, a, b, 1.18f, 1.24f, 0.02f, GhTileB);
                    if (y1 >= h - 0.01f && !room.vault) Band(tr, a, b, h - 0.12f, h, 0.06f, GhTrim);       // crown
                }
                if (room.wainscot && !inGap)
                    for (float p = a + 0.45f; p < b - 0.2f; p += 0.6f) Band(tr, p - 0.012f, p + 0.012f, 0.13f, wy - 0.02f, 0.012f, room.wainscotCol * 0.92f);   // panel lines
                if (inGap && gap.kind == 0)
                {
                    // a doorway's casing on this face
                    Band(tr, a - 0.08f, a, 0f, hi + 0.08f, 0.03f, GhTrim); Band(tr, b, b + 0.08f, 0f, hi + 0.08f, 0.03f, GhTrim);
                    Band(tr, a - 0.08f, b + 0.08f, hi, hi + 0.1f, 0.03f, GhTrim);
                    // the reveal through the wall's thickness
                    float t0 = side.at - side.n * 0.07f, t1 = side.at + side.n * inset;
                    if (side.alongX) { LR(tr, a, b, hi - 0.01f, hi, Mathf.Min(t0, t1), Mathf.Max(t0, t1), GhTrim); }
                    else { LR(tr, Mathf.Min(t0, t1), Mathf.Max(t0, t1), hi - 0.01f, hi, a, b, GhTrim); }
                }
            }
        }

        /// <summary>A floor: warm boards across the cell (tiles in a bathroom), with a hole for the stairwell upstairs.</summary>
        static void GhFloor(MB sh, GhRoomDef room, Rect c, Rect well, System.Random rnd)
        {
            if (room.tile)
            {
                float t = 0.4f;
                for (float x = c.xMin; x < c.xMax - 0.001f; x += t)
                    for (float z = c.yMin; z < c.yMax - 0.001f; z += t)
                    {
                        bool odd = (Mathf.RoundToInt((x - c.xMin) / t) + Mathf.RoundToInt((z - c.yMin) / t)) % 2 == 1;
                        LR(sh, x + 0.006f, Mathf.Min(x + t, c.xMax) - 0.006f, -0.04f, 0f, z + 0.006f, Mathf.Min(z + t, c.yMax) - 0.006f, odd ? GhTileB : GhTileA);
                    }
                LR(sh, c.xMin, c.xMax, -0.06f, -0.04f, c.yMin, c.yMax, H("#9FB2A6"));
                return;
            }
            float pw = 0.2f;
            for (float z = c.yMin; z < c.yMax - 0.001f; z += pw)
            {
                float z1 = Mathf.Min(z + pw, c.yMax);
                var col = (Mathf.RoundToInt((z - c.yMin) / pw) % 2 == 0 ? room.floorA : room.floorB) * (0.95f + 0.08f * (float)rnd.NextDouble()); col.a = 1;
                if (well.width > 0 && z1 > well.yMin && z < well.yMax && c.xMin < well.xMax && c.xMax > well.xMin)
                {
                    if (c.xMin < well.xMin) LR(sh, c.xMin, well.xMin, -0.04f, 0f, z + 0.004f, z1 - 0.004f, col);
                    if (c.xMax > well.xMax) LR(sh, well.xMax, c.xMax, -0.04f, 0f, z + 0.004f, z1 - 0.004f, col);
                    continue;
                }
                LR(sh, c.xMin, c.xMax, -0.04f, 0f, z + 0.004f, z1 - 0.004f, col);
            }
        }

        /// <summary>The great room's vaulted ceiling (06): two boarded slopes up to a ridge running front to back, white trusses with
        /// king posts and braces, the walls' tops cut to the slope; the back gable's clerestory glass over the kitchen.</summary>
        static void GhVault(MB sh, MB tr, GhRoomDef room, Rect c)
        {
            float wallTop = 3.4f, ridge = 5.8f;
            if (c.xMin > 6f) { LR(sh, c.xMin - 0.05f, c.xMax + 0.05f, wallTop, wallTop + 0.08f, c.yMin - 0.05f, c.yMax + 0.05f, GhCeil); return; }   // the dining nook: a flat ceiling
            float xm = (c.xMin + c.xMax) / 2, half = (c.xMax - c.xMin) / 2;
            int n = 18;
            for (int s = -1; s <= 1; s += 2)
                for (int k = 0; k < n; k++)
                {
                    float u0 = k / (float)n, u1 = (k + 1) / (float)n;
                    float x0 = xm + s * half * u0, x1 = xm + s * half * u1;
                    float y0 = ridge - (ridge - wallTop) * u0, y1 = ridge - (ridge - wallTop) * u1;
                    var col = (k % 2 == 0 ? GhCeil : GhCeil * 0.97f); col.a = 1;
                    var p = new[] { new Vector3(x0, y0, c.yMin), new Vector3(x1, y1, c.yMin), new Vector3(x1, y1, c.yMax), new Vector3(x0, y0, c.yMax) };
                    sh.Poly(p, Vector3.down + Vector3.right * -s * 0.4f, col);
                }
            // the gable ends above the walls (front partition and the back glass), plaster to the ridge
            foreach (var z in new[] { c.yMax - GhPartInset, c.yMin + GhExtInset })
                sh.Poly(new[] { new Vector3(c.xMin, wallTop, z), new Vector3(c.xMax, wallTop, z), new Vector3(xm, ridge, z) }, z > c.center.y ? Vector3.back : Vector3.forward, GhWall);
            // trusses: tie beam, rafters, king post and braces every 2.2 m
            for (float z = c.yMin + 1.4f; z < c.yMax - 0.8f; z += 2.2f)
            {
                LR(tr, c.xMin, c.xMax, wallTop - 0.25f, wallTop - 0.05f, z - 0.09f, z + 0.09f, GhBeam);
                LR(tr, xm - 0.09f, xm + 0.09f, wallTop - 0.25f, ridge, z - 0.09f, z + 0.09f, GhBeam);
                for (int s = -1; s <= 1; s += 2)
                {
                    float len = Mathf.Sqrt(half * half + (ridge - wallTop) * (ridge - wallTop));
                    var q = Quaternion.Euler(0, 0, s * Mathf.Atan2(ridge - wallTop, half) * Mathf.Rad2Deg);
                    tr.Box(new Vector3(xm + s * half / 2, (ridge + wallTop) / 2 - 0.12f, z), new Vector3(len, 0.2f, 0.18f), GhBeam, q);
                    var qb = Quaternion.Euler(0, 0, -s * 40f);
                    tr.Box(new Vector3(xm + s * 1.1f, wallTop + 0.65f, z), new Vector3(1.6f, 0.14f, 0.14f), GhBeam, qb);
                }
            }
            LR(tr, xm - 0.12f, xm + 0.12f, ridge - 0.2f, ridge, c.yMin, c.yMax, GhBeam);
        }

        /// <summary>A window or a glazed door on a wall: the painted harbour behind the glass, a cream frame, sashes and a sill.</summary>
        static void GhWindow(Transform parent, Matrix4x4 F, GhSide side, GhOpen o, int floor, bool frosted = false)
        {
            var fr = new MB();
            float face = side.at + side.n * GhExtInset;              // the room's face of the outside wall
            float w = o.s1 - o.s0, hgt = o.y1 - o.y0, cs = (o.s0 + o.s1) / 2;
            Vector3 P(float s, float y, float d) => side.alongX ? new Vector3(s, y, face + side.n * d) : new Vector3(face + side.n * d, y, s);
            Vector3 S(float s, float y, float d) => side.alongX ? new Vector3(s, y, d) : new Vector3(d, y, s);
            float t = 0.08f;
            // casing
            fr.Box(P(o.s0 - t / 2, (o.y0 + o.y1) / 2, 0.02f), S(t, hgt + 2 * t, 0.05f), GhTrim);
            fr.Box(P(o.s1 + t / 2, (o.y0 + o.y1) / 2, 0.02f), S(t, hgt + 2 * t, 0.05f), GhTrim);
            fr.Box(P(cs, o.y1 + t / 2, 0.02f), S(w + 2 * t, t, 0.05f), GhTrim);
            if (o.kind == 1) fr.Box(P(cs, o.y0 - 0.03f, 0.06f), S(w + 0.3f, 0.06f, 0.16f), GhTrim);       // sill
            else fr.Box(P(cs, o.y0 - 0.02f, 0.02f), S(w + 2 * t, 0.04f, 0.06f), GhTrim);
            // sashes: a mullion grid
            int cols = Mathf.Max(1, Mathf.RoundToInt(w / 0.55f)), rows = o.kind == 2 ? 3 : Mathf.Max(1, Mathf.RoundToInt(hgt / 0.7f));
            for (int k = 1; k < cols; k++) fr.Box(P(o.s0 + k * w / cols, (o.y0 + o.y1) / 2, -0.005f), S(0.04f, hgt, 0.03f), GhTrim);
            for (int k = 1; k < rows; k++) fr.Box(P(cs, o.y0 + k * hgt / rows, -0.005f), S(w, 0.04f, 0.03f), GhTrim);
            if (o.kind == 2) fr.Box(P(cs, (o.y0 + o.y1) / 2, -0.01f), S(0.07f, hgt, 0.04f), GhTrim);    // the meeting stiles
            Emit(fr, "Window frame", parent, F);
            var centre = F.MultiplyPoint3x4(P(cs, (o.y0 + o.y1) / 2, -0.012f));
            var normal = F.rotation * (side.alongX ? new Vector3(0, 0, side.n) : new Vector3(side.n, 0, 0));
            var view = Card(parent, "Window view", centre, normal, Vector3.up, w, hgt, ghViewDay);
            view.shadowCastingMode = ShadowCastingMode.Off;
            ghWindows.Add((floor, side, o, view, GhSunPatch(parent, F, side, o), frosted));
        }

        /// <summary>The painted view through the windows (01, 07, 08): the harbour with sailboats, the green islands, Mount Baker's
        /// snowy cone; by day and in the evening.</summary>
        static void GhViews()
        {
            if (ghViewDay && ghViewDusk) return;
            Directory.CreateDirectory("Assets/Sidney/GraceHouse/Textures"); Directory.CreateDirectory("Assets/Sidney/GraceHouse/Materials");
            ghViewDay = GhViewMat("M_GraceViewDay", GhViewTex("T_GraceViewDay", false));
            ghViewDusk = GhViewMat("M_GraceViewDusk", GhViewTex("T_GraceViewDusk", true));
        }
        static Material GhViewMat(string name, Texture tex)
        {
            string path = "Assets/Sidney/GraceHouse/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Sidney/Neon")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Sidney/Neon");
            m.SetTexture("_MainTex", tex); m.SetColor("_Color", Color.white); m.SetFloat("_Boost", 1.0f); m.SetFloat("_Day", 1f);
            m.SetFloat("_Scan", 0); m.SetFloat("_Pulse", 1); m.SetFloat("_Cull", 2);
            EditorUtility.SetDirty(m);
            return m;
        }
        static Texture2D GhViewTex(string name, bool dusk)
        {
            const int W = 256, Hh = 256;
            var px = new Color32[W * Hh];
            Color top = dusk ? H("#46507F") : H("#7EC1EC"), hor = dusk ? H("#F4A86E") : H("#E4F3F9");
            Color sea = dusk ? H("#41628A") : H("#4FA7D2"), sea2 = dusk ? H("#5B7CA0") : H("#7CC3E2");
            Color hill = dusk ? H("#3A5A55") : H("#4F8B5E"), hill2 = dusk ? H("#4C6B66") : H("#6FA273"), mount = dusk ? H("#8A86AE") : H("#A9B8D2"), snow = dusk ? H("#F7D9CC") : H("#FFFFFF");
            var rnd = new System.Random(7);
            for (int y = 0; y < Hh; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (float)W, v = y / (float)Hh;
                    Color c = Color.Lerp(hor, top, Mathf.Clamp01((v - 0.45f) / 0.5f));
                    // Mount Baker: a broad snowy cone behind the islands
                    float mh = 0.47f + 0.28f * Mathf.Max(0, 1 - Mathf.Abs(u - 0.58f) / 0.3f) - 0.02f * Mathf.Sin(u * 40);
                    if (v < mh && v > 0.44f) c = v > mh - 0.09f * Mathf.Max(0, 1 - Mathf.Abs(u - 0.58f) / 0.16f) ? snow : mount;
                    // the islands and the far shore
                    float h1 = 0.44f + 0.07f * Mathf.Exp(-Mathf.Pow((u - 0.15f) / 0.17f, 2)) + 0.05f * Mathf.Exp(-Mathf.Pow((u - 0.88f) / 0.12f, 2));
                    if (v < h1 && v > 0.40f) c = hill;
                    if (v < 0.445f && v > 0.40f) c = Color.Lerp(c, hill2, 0.5f);
                    // the sea, lighter towards the shore, a little sparkle
                    if (v <= 0.40f) { c = Color.Lerp(sea2, sea, v / 0.40f); if (((x * 7 + y * 13) % 31) == 0) c = Color.Lerp(c, Color.white, 0.5f); }
                    // a cloud
                    float cd = Mathf.Pow((u - 0.25f) / 0.15f, 2) + Mathf.Pow((v - 0.82f) / 0.05f, 2); if (cd < 1) c = Color.Lerp(c, dusk ? H("#F7C9A0") : Color.white, 0.85f);
                    px[y * W + x] = c;
                }
            // sailboats on the water: white sails over little hulls
            foreach (var (bx, by, s) in new[] { (0.12f, 0.25f, 1f), (0.33f, 0.3f, 0.7f), (0.47f, 0.2f, 1.2f), (0.7f, 0.33f, 0.6f), (0.82f, 0.22f, 0.9f), (0.92f, 0.3f, 0.7f) })
            {
                int cx = (int)(bx * W), cy = (int)(by * Hh);
                for (int y = 0; y < (int)(18 * s); y++)
                    for (int x = 0; x < (int)(10 * s * (1 - y / (18f * s))); x++) { int X = cx + x, Y = cy + 3 + y; if (X >= 0 && X < W && Y < Hh) px[Y * W + X] = dusk ? H("#FBE3D0") : Color.white; }
                for (int x = -(int)(7 * s); x < (int)(9 * s); x++) for (int y = 0; y < 3; y++) { int X = cx + x, Y = cy + y; if (X >= 0 && X < W) px[Y * W + X] = H("#8A5A3A"); }
            }
            var tex = new Texture2D(W, Hh, TextureFormat.RGBA32, false); tex.SetPixels32(px); tex.Apply();
            string path = "Assets/Sidney/GraceHouse/Textures/" + name + ".png";
            File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp) { imp.mipmapEnabled = false; imp.wrapMode = TextureWrapMode.Clamp; imp.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ the stairs
        static void GhStairs(Transform room, Matrix4x4[] F, Dictionary<string, Transform> spots)
        {
            var mb = new MB(); var up = new MB();
            Vector3 W0(float x, float y, float z) => F[0].MultiplyPoint3x4(new Vector3(x, y, z));
            Vector3 W1(float x, float y, float z) => F[1].MultiplyPoint3x4(new Vector3(x, y, z));
            float yaw = F[0].rotation.eulerAngles.y;
            // downstairs (05): a flight along the vestibule's west wall, from a wide turned bottom step beside the front door up to the
            // back, through an opening in the ceiling; the banister on its open side with a newel at the foot
            int n = 12; float rise = 0.25f, run = 0.25f, x0 = 1.92f, x1 = 2.87f, zLand = -1.25f, hLand = 0.23f;
            LR(mb, x0, 3.05f, 0, hLand, zLand, -0.3f, GhTrim * 0.97f);                                            // the turned bottom step
            LR(mb, x0, 3.08f, hLand - 0.03f, hLand + 0.01f, zLand, -0.27f, GhWoodLt);
            mb.Cyl(new Vector3(3.05f, 0, -0.78f), 0.47f, hLand + 0.01f, GhWoodLt, 16);                            // its rounded end
            for (int k = 0; k < n; k++)
            {
                float z = zLand - (k + 1) * run, top = hLand + rise * (k + 1);
                LR(mb, x0, x1, 0, top, z, z + run + 0.01f, k % 2 == 0 ? GhTrim : GhTrim * 0.97f);
                LR(mb, x0, x1 + 0.02f, top - 0.03f, top + 0.01f, z, z + run + 0.02f, GhWoodLt);
            }
            LR(mb, x1 - 0.02f, x1 + 0.12f, 0, 1.2f, zLand - 0.12f, zLand + 0.02f, GhWood);                        // newel
            mb.Box(new Vector3(x1 + 0.05f, 1.26f, zLand - 0.05f), new Vector3(0.18f, 0.08f, 0.18f), GhWood);
            for (int k = 0; k < n - 1; k++)
            {
                float z = zLand - (k + 0.5f) * run, yb = hLand + rise * (k + 1);
                LR(mb, x1 + 0.02f, x1 + 0.06f, yb, yb + 0.85f, z - 0.02f, z + 0.02f, GhTrim);
            }
            float rl = (n - 1) * run, rh = (n - 1) * rise, len = Mathf.Sqrt(rl * rl + rh * rh);
            mb.Box(new Vector3(x1 + 0.04f, hLand + rise + 0.9f + rh / 2, zLand - rl / 2), new Vector3(0.07f, 0.07f, len), GhWood, Quaternion.Euler(Mathf.Atan2(rh, rl) * Mathf.Rad2Deg, 0, 0));
            // the opening in the ceiling over the top steps: a short shaft going up to the floor above
            float zt0 = -4.4f + GhPartInset, zt1 = zLand - 6 * run;
            LR(mb, x0, x1 + 0.1f, 3.2f, 4.9f, zt0 - 0.06f, zt0, GhWall * 0.86f); LR(mb, x0, x1 + 0.1f, 3.2f, 4.9f, zt1, zt1 + 0.06f, GhWall * 0.9f);
            LR(mb, x1 + 0.04f, x1 + 0.1f, 3.2f, 4.9f, zt0, zt1, GhWall * 0.82f); LR(mb, x0 - 0.06f, x0, 3.2f, 4.9f, zt0, zt1, GhWall * 0.88f);
            LR(mb, x0, x1 + 0.1f, 4.9f, 4.95f, zt0, zt1, GhCeil * 0.75f);
            LR(mb, x0, x1 + 0.1f, 3.08f, 3.2f, zt1 - 0.02f, zt1 + 0.08f, GhTrim);                                // the opening's nosing
            Emit(mb, "Stairs", room, F[0]);
            Wall(room, F[0], new Vector3((x0 + x1) / 2 + 0.03f, 1.6f, (zLand + zt0) / 2), new Vector3(x1 - x0 + 0.1f, 3.2f, zLand - zt0), "Stairs");
            // upstairs: the flight going down at the front of the hall, a dark well under it, a banister round its open sides
            // (the head, at the back end, is open: you step onto the top stair there; E takes you down)
            float ux0 = -1.5f, ux1 = -0.55f, uz0 = -8.7f, uz1 = -5.0f;
            for (int k = 0; k < 10; k++)
            {
                float z = uz0 + k * 0.37f, top = -0.3f - k * 0.3f;
                LR(up, ux0, ux1, top - 0.3f, top, z, z + 0.38f, GhTrim * 0.95f);
                LR(up, ux0, ux1, top - 0.02f, top + 0.01f, z, z + 0.37f, GhWoodLt);
            }
            LR(up, ux0 - 0.02f, ux1 + 0.02f, -3.4f, -3.3f, uz0, uz1, H("#5A4A3E"));
            LR(up, ux0 - 0.06f, ux0, -3.3f, 0f, uz0, uz1, GhWall); LR(up, ux1, ux1 + 0.06f, -3.3f, 0f, uz0, uz1, GhWall);
            LR(up, ux0, ux1, -3.3f, 0f, uz0 - 0.06f, uz0, GhWall);
            for (float z = uz0 + 0.15f; z < uz1; z += 0.2f) LR(up, ux1 + 0.01f, ux1 + 0.05f, 0, 0.9f, z - 0.02f, z + 0.02f, GhTrim);
            for (float x = ux0 + 0.1f; x < ux1; x += 0.2f) LR(up, x - 0.02f, x + 0.02f, 0, 0.9f, uz1 - 0.01f, uz1 + 0.03f, GhTrim);
            LR(up, ux0, ux1 + 0.07f, 0.9f, 0.97f, uz1 - 0.03f, uz1 + 0.05f, GhWood);
            LR(up, ux1 - 0.01f, ux1 + 0.07f, 0.9f, 0.97f, uz0, uz1, GhWood);
            LR(up, ux1 - 0.02f, ux1 + 0.1f, 0, 1.15f, uz0 - 0.08f, uz0 + 0.04f, GhWood);                          // newel at the head
            up.Box(new Vector3(ux1 + 0.04f, 1.2f, uz0 - 0.02f), new Vector3(0.18f, 0.08f, 0.18f), GhWood);
            LR(up, ux0, ux1, -0.02f, 0.015f, uz0 - 0.08f, uz0 + 0.02f, GhWoodLt);                                    // the nosing at the head
            Emit(up, "Stairwell", room, F[1]);
            Wall(room, F[1], new Vector3(ux1 + 0.03f, 0.5f, (uz0 + uz1) / 2), new Vector3(0.1f, 1.0f, uz1 - uz0), "Banister");
            Wall(room, F[1], new Vector3((ux0 + ux1) / 2, 0.5f, uz0 + 0.35f), new Vector3(ux1 - ux0, 1.0f, 0.1f), "Stair head");   // (E takes you down)
            Wall(room, F[1], new Vector3((ux0 + ux1) / 2, 0.5f, uz1 + 0.01f), new Vector3(ux1 - ux0 + 0.1f, 1.0f, 0.1f), "Banister");
            // the ways in and out, and the stairs' E points
            spots["arrive"] = Spot(room, "Arrive", W0(4.0f, 0.05f, -1.4f), yaw + 180f);
            spots["exitDoor"] = Spot(room, "Exit door point", W0(4.0f, 1.0f, -0.5f), yaw);
            spots["backArrive"] = Spot(room, "Arrive from the terrace", W0(7.6f, 0.05f, -12.2f), yaw);
            spots["backExitDoor"] = Spot(room, "Terrace door point", W0(7.6f, 1.0f, -12.75f), yaw + 180f);
            var downArrive = Spot(room, "Arrive downstairs", W0(3.7f, 0.05f, -1.0f), yaw + 90f);
            var upArrive = Spot(room, "Arrive upstairs", W1(0.2f, 0.05f, -9.3f), yaw + 180f);
            var a = Door(room, W0(3.15f, 1.0f, -0.85f), "Stairs", "Go upstairs", upArrive, true, 1.3f);
            var b = Door(room, W1(-1.0f, 1.0f, -9.05f), "Stairs", "Go downstairs", downArrive, true, 1.5f);
            a.id = b.id = "grace_stairs";
        }

        // ------------------------------------------------------------------ fittings, furniture and lights
        static void GhFurnish(Transform room, Matrix4x4[] F, Dictionary<string, Transform> spots)
        {
            var g0 = new MB(); var g1 = new MB(); var glow0 = new MB(); var glow1 = new MB();
            float yaw = F[0].rotation.eulerAngles.y;
            Vector3 W(int f, float x, float y, float z) => F[f].MultiplyPoint3x4(new Vector3(x, y, z));
            MB M(int f) => f == 0 ? g0 : g1;
            MB Gl(int f) => f == 0 ? glow0 : glow1;
            GameObject PutL(int f, string id, float x, float z, float ry, float scale = 1f, bool col = true) => Put(id, room, W(f, x, 0, z), yaw + ry, col, scale);
            GameObject CafeL(int f, string id, float x, float y, float z, float ry, float scale = 1f, bool col = true) => CModel(id, room, W(f, x, y, z), Quaternion.Euler(0, yaw + ry, 0), scale, col, 0.8f);
            void SeatL(int f, float x, float z, float ry, string label, float top = 0.47f)
            {
                var p = W(f, x, 0, z); var q = Quaternion.Euler(0, yaw + ry, 0);
                var sp = new GameObject("SeatPoint").transform; sp.SetParent(room, true); sp.SetPositionAndRotation(p, q);
                var go = new GameObject("Seat " + label); go.transform.SetParent(room, true); go.transform.position = p + q * Vector3.forward * 0.45f + Vector3.up * 0.5f;
                var it = go.AddComponent<SidInteractable>(); it.kind = SidKind.Seat; it.id = "seat"; it.label = label; it.verb = "Sit"; it.radius = 1.3f; it.seat = sp; it.seatTop = top;
            }
            void Point(int f, string id, string label, float x, float y, float z, float r = 1.6f)
            {
                var go = new GameObject(label + " (" + id + ")"); go.transform.SetParent(room, true); go.transform.position = W(f, x, y, z);
                var it = go.AddComponent<SidInteractable>(); it.kind = SidKind.Visit; it.id = id; it.label = label; it.verb = "Look"; it.key = "E"; it.radius = r;
            }
            void Lamp(int f, float x, float z, float h, float drop = 0.9f, float range = 7f, float intensity = 0.9f, bool lantern = false)
            {
                var mb = M(f); float y = h - drop;
                LR(mb, x - 0.01f, x + 0.01f, y + 0.2f, h, z - 0.01f, z + 0.01f, H("#3A3A3A"));
                if (lantern)
                {
                    LR(mb, x - 0.2f, x + 0.2f, y + 0.15f, y + 0.2f, z - 0.2f, z + 0.2f, H("#2F2B28"));
                    LR(Gl(f), x - 0.15f, x + 0.15f, y - 0.25f, y + 0.15f, z - 0.15f, z + 0.15f, H("#FFE2A8"));
                    LR(mb, x - 0.17f, x + 0.17f, y - 0.3f, y - 0.25f, z - 0.17f, z + 0.17f, H("#2F2B28"));
                }
                else
                {
                    mb.Cyl(new Vector3(x, y, z), 0.32f, 0.08f, GhPendant, 14, null, 0.12f);
                    mb.Cyl(new Vector3(x, y + 0.08f, z), 0.12f, 0.12f, GhPendant, 10);
                    Gl(f).Sphere(new Vector3(x, y - 0.02f, z), 0.09f, H("#FFF1CF"), 8);
                }
                CLight(room, "Pendant light", W(f, x, y - 0.4f, z), new Color(1f, 0.88f, 0.72f), range, intensity);
            }
            void Rug(int f, float x, float z, float w, float d, Color a, Color b, float ry = 0)
            {
                var mb = M(f); var q = Quaternion.Euler(0, ry, 0);
                mb.Box(new Vector3(x, 0.006f, z), new Vector3(w, 0.012f, d), b, q);
                mb.Box(new Vector3(x, 0.014f, z), new Vector3(w - 0.22f, 0.012f, d - 0.22f), a, q);
                mb.Box(new Vector3(x, 0.02f, z), new Vector3(w - 0.5f, 0.012f, d - 0.5f), Color.Lerp(a, b, 0.25f), q);
                mb.Box(new Vector3(x, 0.026f, z), new Vector3(w - 0.62f, 0.012f, d - 0.62f), a, q);
            }
            void Picture(int f, float x, float y, float z, float ry, float w, float h, Color sea)
            {
                var mb = M(f); var q = Quaternion.Euler(0, ry, 0);
                mb.Box(new Vector3(x, y, z), new Vector3(w, h, 0.04f), GhWoodLt, q);
                mb.Box(new Vector3(x, y, z) + q * new Vector3(0, 0, 0.025f), new Vector3(w - 0.12f, h - 0.12f, 0.01f), H("#F6F1E6"), q);
                mb.Box(new Vector3(x, y - h * 0.12f, z) + q * new Vector3(0, 0, 0.032f), new Vector3(w - 0.24f, h * 0.35f, 0.01f), sea, q);
                mb.Box(new Vector3(x, y + h * 0.15f, z) + q * new Vector3(0, 0, 0.032f), new Vector3(w - 0.24f, h * 0.3f, 0.01f), H("#CFE6F3"), q);
                mb.Box(new Vector3(x + w * 0.05f, y + h * 0.05f, z) + q * new Vector3(0, 0, 0.036f), new Vector3(w * 0.12f, h * 0.32f, 0.01f), Color.white, q);   // a sail
            }
            void Hydrangea(int f, float x, float y, float z, Color bloom, float s = 1f)
            {
                var mb = M(f);
                mb.Cyl(new Vector3(x, y, z), 0.11f * s, 0.2f * s, H("#F3F0EA"), 10, null, 0.13f * s);
                mb.Cyl(new Vector3(x, y + 0.04f * s, z), 0.12f * s, 0.05f * s, H("#6E8FC8"), 10);
                for (int k = 0; k < 5; k++)
                {
                    float a = k * 1.26f;
                    mb.Sphere(new Vector3(x + Mathf.Cos(a) * 0.1f * s, y + 0.28f * s + (k % 2) * 0.05f * s, z + Mathf.Sin(a) * 0.1f * s), 0.1f * s, bloom * (0.92f + 0.04f * k), 8);
                }
                mb.Sphere(new Vector3(x, y + 0.36f * s, z), 0.11f * s, bloom, 8);
            }
            void Sofa(int f, float x, float z, float ry, float len, Color body, Color cushion, Color dot)
            {
                var mb = M(f); var q = Quaternion.Euler(0, ry, 0); var c = new Vector3(x, 0, z);
                Vector3 L(float a, float y, float b) => c + q * new Vector3(a, y, b);
                mb.Box(L(0, 0.24f, 0), new Vector3(len, 0.3f, 0.9f), body, q);
                mb.Box(L(0, 0.62f, -0.36f), new Vector3(len, 0.62f, 0.22f), body, q);
                foreach (var s in new[] { -1f, 1f }) mb.Box(L(s * (len / 2 - 0.12f), 0.5f, 0.02f), new Vector3(0.24f, 0.36f, 0.88f), body * 0.97f, q);
                int n = Mathf.Max(2, Mathf.RoundToInt(len / 0.75f)); float cw = (len - 0.5f) / n;
                for (int k = 0; k < n; k++)
                {
                    float a = -len / 2 + 0.25f + cw * (k + 0.5f);
                    mb.Box(L(a, 0.44f, 0.05f), new Vector3(cw - 0.04f, 0.12f, 0.66f), cushion, q);
                    for (int dd = 0; dd < 4; dd++) mb.Sphere(L(a - cw * 0.3f + dd * cw * 0.2f, 0.505f, -0.05f + (dd % 2) * 0.25f), 0.045f, dot, 6, new Vector3(1, 0.25f, 1));
                }
                mb.Box(L(-len / 2 + 0.5f, 0.68f, -0.18f), new Vector3(0.42f, 0.38f, 0.14f), GhNavy, q * Quaternion.Euler(-12, 0, 0));
                mb.Box(L(len / 2 - 0.5f, 0.68f, -0.18f), new Vector3(0.42f, 0.38f, 0.14f), GhNavy, q * Quaternion.Euler(-12, 0, 0));
                mb.Box(L(0, 0.68f, -0.18f), new Vector3(0.42f, 0.36f, 0.14f), GhCream, q * Quaternion.Euler(-12, 0, 0));
                foreach (var s in new[] { -1f, 1f }) foreach (var t in new[] { -1f, 1f }) mb.Box(L(s * (len / 2 - 0.1f), 0.05f, t * 0.35f), new Vector3(0.06f, 0.1f, 0.06f), GhWoodDk, q);
                Wall(room, F[f] * Matrix4x4.TRS(c, q, Vector3.one), new Vector3(0, 0.4f, -0.05f), new Vector3(len, 0.8f, 0.85f), "Sofa");
            }
            void Bed(int f, float x, float z, float ry, float w, Color quilt, Color band)
            {
                var mb = M(f); var q = Quaternion.Euler(0, ry, 0); var c = new Vector3(x, 0, z);
                Vector3 L(float a, float y, float b) => c + q * new Vector3(a, y, b);
                mb.Box(L(0, 0.2f, 0), new Vector3(w, 0.32f, 2.1f), GhCream, q);                             // frame
                mb.Box(L(0, 0.48f, 0.05f), new Vector3(w - 0.08f, 0.24f, 1.95f), Color.white, q);             // mattress
                mb.Box(L(0, 0.62f, 0.35f), new Vector3(w + 0.02f, 0.08f, 1.3f), quilt, q);                    // quilt
                mb.Box(L(0, 0.665f, 0.55f), new Vector3(w + 0.03f, 0.02f, 0.5f), band, q);
                foreach (var s in new[] { -0.25f, 0.25f }) mb.Box(L(s * w, 0.68f, -0.72f), new Vector3(w * 0.42f, 0.18f, 0.36f), Color.white, q);
                mb.Box(L(0, 0.95f, -1.04f), new Vector3(w + 0.1f, 1.0f, 0.08f), GhCream, q);                  // headboard
                for (float a = -w / 2 + 0.12f; a < w / 2; a += 0.16f) mb.Box(L(a, 0.95f, -1.0f), new Vector3(0.02f, 0.85f, 0.02f), GhCream * 0.94f, q);
                Wall(room, Matrix4x4.TRS(W(f, x, 0, z), F[f].rotation * q, Vector3.one), new Vector3(0, 0.35f, 0), new Vector3(w, 0.7f, 2.1f), "Bed");
            }
            void Nightstand(int f, float x, float z, float ry, Color lampBase)
            {
                var mb = M(f); var q = Quaternion.Euler(0, ry, 0);
                Wall(room, F[f], new Vector3(x, 0.45f, z), new Vector3(0.52f, 0.9f, 0.52f), "Nightstand");
                mb.Box(new Vector3(x, 0.3f, z), new Vector3(0.5f, 0.6f, 0.45f), GhCream, q);
                mb.Box(new Vector3(x, 0.38f, z) + q * new Vector3(0, 0, 0.23f), new Vector3(0.4f, 0.14f, 0.01f), GhCream * 0.92f, q);
                mb.Cyl(new Vector3(x, 0.6f, z), 0.09f, 0.3f, lampBase, 10, null, 0.07f);
                Gl(f).Cyl(new Vector3(x, 0.9f, z), 0.2f, 0.24f, H("#FFF0CF"), 12, null, 0.13f);
            }
            void Cabinet(MB mb, float x0, float x1, float z0, float z1, Color body, float h = 0.9f)
            {
                LR(mb, x0, x1, 0.08f, h - 0.04f, z0, z1, body);
                LR(mb, x0 - 0.02f, x1 + 0.02f, h - 0.04f, h, z0 - 0.02f, z1 + 0.03f, H("#EFE9DC"));         // the counter top
                LR(mb, x0 + 0.03f, x1 - 0.03f, 0f, 0.08f, z0 + 0.05f, z1 - 0.05f, body * 0.7f);
            }

            // ======================= ground floor (F[0]) =======================
            // the vestibule (05): a lantern, the console with a lamp and hydrangeas, a painting, a tall fig, a rug with a sage border
            Rug(0, 4.3f, -2.3f, 1.9f, 2.7f, GhRugA, GhRugSage);
            Lamp(0, 4.2f, -2.2f, 3.2f, 0.85f, 6f, 0.9f, true);
            LR(g0, 5.7f, 6.05f, 0.75f, 0.8f, -1.45f, -0.35f, GhWood); LR(g0, 5.72f, 6.03f, 0f, 0.75f, -1.43f, -0.37f, GhWoodDk);
            Wall(room, F[0], new Vector3(5.88f, 0.5f, -0.9f), new Vector3(0.36f, 1.0f, 1.1f), "Console");
            Hydrangea(0, 5.88f, 0.8f, -1.15f, H("#A99BE0"));
            g0.Cyl(new Vector3(5.88f, 0.8f, -0.6f), 0.08f, 0.28f, GhCream, 10); glow0.Cyl(new Vector3(5.88f, 1.08f, -0.6f), 0.17f, 0.22f, H("#FFF0CF"), 12, null, 0.11f);
            Picture(0, 6.11f, 1.75f, -0.9f, 270f, 0.9f, 0.7f, H("#4F9BC6"));
            CafeL(0, "cafe_plant_tall", 5.7f, 0, -3.85f, 0);
            // the sage French doors, open back against the walls (05)
            foreach (var (hx, s) in new[] { (3.2f, -1f), (5.2f, 1f) })
            {
                LR(g0, hx + s * 0.04f - 0.03f, hx + s * 0.04f + 0.03f, 0.02f, 2.45f, -4.4f + 0.12f, -4.4f + 1.0f, GhSage);
                for (int k = 0; k < 3; k++) LR(g0, hx + s * 0.07f - 0.005f, hx + s * 0.07f + 0.005f, 1.2f + k * 0.38f, 1.5f + k * 0.38f, -4.4f + 0.25f, -4.4f + 0.85f, H("#DCEBF1"));
            }
            // the front door from inside: navy, nine lites, brass
            LR(g0, 3.48f, 4.52f, 0f, 2.3f, -0.18f, -0.12f, GhNavy);
            for (int k = 0; k < 3; k++) for (int j = 0; j < 3; j++) LR(g0, 3.62f + k * 0.26f, 3.84f + k * 0.26f, 1.32f + j * 0.25f, 1.53f + j * 0.25f, -0.2f, -0.18f, H("#DCEBF1"));
            LR(g0, 3.58f, 3.64f, 0.95f, 1.15f, -0.22f, -0.19f, GhBrass);

            // the great room (06): the stone fireplace, the floral sofa and two armchairs on a rug, a coffee table, the grandfather
            // clock and a chest of drawers; the kitchen along the back (sage cabinets, the island, the range under a hood)
            float fx = -4.4f + GhPartInset, fz = -7.0f;
            LR(g0, fx, fx + 0.6f, 0f, 5.2f, fz - 1.0f, fz + 1.0f, GhStone);
            for (int k = 0; k < 18; k++) { float y = 0.15f + k * 0.29f, off = (k % 2) * 0.25f; for (float zz = fz - 0.95f + off; zz < fz + 0.9f; zz += 0.5f) LR(g0, fx + 0.58f, fx + 0.62f, y, y + 0.24f, zz, Mathf.Min(zz + 0.45f, fz + 0.98f), GhStone * (0.9f + 0.1f * ((k + (int)(zz * 3)) % 3) / 2f)); }
            LR(g0, fx + 0.6f, fx + 1.2f, 0f, 0.18f, fz - 1.1f, fz + 1.1f, GhStoneDk);                         // hearth
            Wall(room, F[0], new Vector3(fx + 0.4f, 2.6f, fz), new Vector3(0.8f, 5.2f, 2.0f), "Fireplace");
            LR(g0, fx + 0.6f, fx + 0.66f, 0.18f, 1.0f, fz - 0.45f, fz + 0.45f, H("#2E2622"));                 // firebox
            LR(glow0, fx + 0.64f, fx + 0.68f, 0.22f, 0.62f, fz - 0.32f, fz + 0.32f, H("#FFB252"));
            g0.Box(new Vector3(fx + 0.75f, 0.28f, fz), new Vector3(0.18f, 0.12f, 0.6f), GhWoodDk);             // logs
            LR(g0, fx + 0.55f, fx + 0.85f, 1.25f, 1.38f, fz - 1.1f, fz + 1.1f, GhWood);                        // mantel
            Picture(0, fx + 0.65f, 1.95f, fz, 90f, 0.85f, 0.7f, H("#3E86B8"));
            foreach (var dz in new[] { -0.75f, 0.75f }) Hydrangea(0, fx + 0.72f, 1.38f, fz + dz, H("#8FA9E2"), 0.8f);
            foreach (var dz in new[] { -0.45f, 0.45f }) { g0.Cyl(new Vector3(fx + 0.7f, 1.38f, fz + dz), 0.03f, 0.08f, GhBrass, 8); g0.Cyl(new Vector3(fx + 0.7f, 1.46f, fz + dz), 0.02f, 0.2f, GhCream, 8); }
            CLight(room, "Fire", W(0, fx + 1.3f, 0.6f, fz), new Color(1f, 0.62f, 0.3f), 4.5f, 0.8f);
            Point(0, "fireplace", "The fireplace", fx + 1.4f, 1.0f, fz, 1.8f);
            Rug(0, -0.6f, -7.0f, 4.2f, 3.2f, GhRugA, GhRugB);
            Sofa(0, 1.45f, -7.0f, 270f, 2.5f, GhFloral, H("#F8F2E4"), H("#7F9FD6"));
            for (int k = -1; k <= 1; k++) SeatL(0, 1.25f, -7.0f + k * 0.75f, 270f, "Sofa", 0.5f);
            foreach (var (ax, az, ry) in new[] { (-1.9f, -5.45f, 150f), (-1.9f, -8.55f, 30f) })
            {
                var chair = CafeL(0, "cafe_armchair", ax, 0, az, ry, 1.15f);
                SeatL(0, ax, az, ry, "Armchair", FurnF("cafe_armchair", "seat_top", 0.47f) * 1.15f);
            }
            PutL(0, "furn_coffee_table", -0.4f, -7.0f, 90f);
            Hydrangea(0, -0.4f, 0.45f, -7.0f, H("#8FA9E2"), 0.9f);
            LR(g0, -0.8f, -0.5f, 0.45f, 0.49f, -7.35f, -7.1f, H("#5E8E5A")); LR(g0, -0.15f, 0.15f, 0.45f, 0.48f, -6.8f, -6.6f, H("#C9774E"));
            g0.Cyl(new Vector3(-0.3f, 0f, -8.6f), 0.32f, 0.42f, GhNavy, 14); g0.Cyl(new Vector3(-0.3f, 0.2f, -8.6f), 0.33f, 0.03f, GhCream, 14);   // ottoman
            Wall(room, F[0], new Vector3(-0.3f, 0.21f, -8.6f), new Vector3(0.62f, 0.42f, 0.62f), "Ottoman");
            foreach (var sz in new[] { -5.45f, -8.55f })
            {
                LR(g0, 1.55f, 2.05f, 0f, 0.6f, sz - 0.25f, sz + 0.25f, GhWood);
                Wall(room, F[0], new Vector3(1.8f, 0.45f, sz), new Vector3(0.5f, 0.9f, 0.5f), "Side table");
                g0.Cyl(new Vector3(1.8f, 0.6f, sz), 0.1f, 0.3f, H("#7FA0D8"), 10, null, 0.08f); glow0.Cyl(new Vector3(1.8f, 0.9f, sz), 0.2f, 0.25f, H("#FFF0CF"), 12, null, 0.13f);
            }
            PutL(0, "furn_clock", -3.8f, -4.85f, 180f);
            Point(0, "clock", "The grandfather clock", -3.8f, 1.2f, -5.3f, 1.4f);
            PutL(0, "furn_dresser", -2.9f, -4.85f, 180f);
            Hydrangea(0, -2.9f, 0.95f, -4.85f, H("#F4E6C6"), 0.8f);
            CafeL(0, "cafe_plant_tall", 5.6f, 0, -4.95f, 0);
            Lamp(0, -0.6f, -7.0f, 5.4f, 1.4f, 9f, 1.0f);
            // the kitchen: sage cabinets along the back wall either side of the sink under the glass, the range under a hood, the
            // fridge beside the garden door, the island with three stools, two pendants
            float kb = -13.2f + GhExtInset;
            Cabinet(g0, -4.2f, 3.6f, kb, kb + 0.65f, H("#9DB596"));
            Wall(room, F[0], new Vector3(-0.3f, 0.47f, kb + 0.33f), new Vector3(7.8f, 0.94f, 0.66f), "Kitchen counter");
            LR(g0, -0.5f, 0.5f, 0.86f, 0.9f, kb + 0.12f, kb + 0.5f, H("#C9D4D6"));                            // the sink
            g0.Cyl(new Vector3(0, 0.9f, kb + 0.08f), 0.02f, 0.3f, GhBrass, 8);
            LR(g0, -3.0f, -2.2f, 0.9f, 0.95f, kb + 0.05f, kb + 0.6f, H("#3B3B3B"));                           // the range top
            g0.Box(new Vector3(-2.6f, 2.35f, kb + 0.3f), new Vector3(1.0f, 0.7f, 0.6f), H("#F4EFE6"), null);   // the hood
            g0.Box(new Vector3(-2.6f, 2.95f, kb + 0.2f), new Vector3(0.5f, 0.5f, 0.4f), H("#F4EFE6"), null);
            foreach (var (sx, c) in new[] { (-3.95f, H("#E2B35A")), (3.35f, H("#C9774E")) })
                for (int k = 0; k < 3; k++) LR(g0, sx - 0.2f, sx + 0.2f, 1.4f + k * 0.4f, 1.43f + k * 0.4f, kb, kb + 0.32f, GhWood);   // open shelves at the ends
            for (int k = 0; k < 5; k++) g0.Cyl(new Vector3(-4.05f + (k % 3) * 0.12f, 1.43f + (k / 3) * 0.4f, kb + 0.15f), 0.05f, 0.14f, k % 2 == 0 ? H("#F4EFE6") : H("#7FA0D8"), 8);
            PutL(0, "furn_fridge", 5.6f, kb + 0.4f, 0f);
            LR(g0, -1.3f, 1.3f, 0.1f, 0.88f, -11.25f, -10.4f, H("#9DB596")); LR(g0, -1.38f, 1.38f, 0.88f, 0.94f, -11.33f, -10.3f, H("#C99A62"));   // the island
            Wall(room, F[0], new Vector3(0, 0.47f, -10.83f), new Vector3(2.7f, 0.94f, 0.95f), "Island");
            g0.Cyl(new Vector3(-0.3f, 0.94f, -10.85f), 0.18f, 0.07f, H("#E9D7B5"), 12); for (int k = 0; k < 4; k++) g0.Sphere(new Vector3(-0.38f + k * 0.06f, 1.02f, -10.85f + (k % 2) * 0.05f), 0.04f, H("#F2C94C"), 6);
            Hydrangea(0, 0.6f, 0.94f, -10.85f, H("#F3B5C6"), 0.75f);
            foreach (var sx in new[] { -0.8f, 0f, 0.8f })
            {
                g0.Cyl(new Vector3(sx, 0f, -9.95f), 0.03f, 0.66f, GhWoodDk, 6); g0.Cyl(new Vector3(sx, 0.66f, -9.95f), 0.19f, 0.06f, GhWood, 12);
                Wall(room, F[0], new Vector3(sx, 0.36f, -9.95f), new Vector3(0.36f, 0.72f, 0.36f), "Stool");
                SeatL(0, sx, -9.85f, 180f, "Kitchen stool", 0.7f);
            }
            Lamp(0, -0.7f, -10.85f, 5.0f, 2.0f, 5f, 0.75f); Lamp(0, 0.7f, -10.85f, 5.0f, 2.0f, 5f, 0.75f);
            Point(0, "kitchen", "The kitchen", 1.6f, 1.0f, -11.6f, 1.6f);
            // the dining nook: a table, four chairs, hydrangeas and a pendant; the French doors to the terrace
            Rug(0, 8.0f, -10.9f, 3.0f, 2.6f, GhRugA, GhRugSage);
            PutL(0, "furn_dining_table", 8.0f, -10.9f, 90f);
            foreach (var (cx, cz, ry) in new[] { (7.35f, -10.0f, 180f), (8.65f, -10.0f, 180f), (7.35f, -11.8f, 0f), (8.65f, -11.8f, 0f) })
            { PutL(0, "furn_chair", cx, cz, ry); SeatL(0, cx, cz, ry, "Dining chair", 0.47f); }
            Hydrangea(0, 8.0f, 0.78f, -10.9f, H("#F4E6C6"), 0.85f);
            Lamp(0, 8.0f, -10.9f, 3.4f, 0.9f, 5.5f, 0.75f);
            // the den: TV on a console, the navy sofa, an armchair, a bookshelf, a floor lamp
            Rug(0, 8.0f, -6.6f, 2.8f, 2.4f, GhRugA, GhRugB);
            LR(g0, 7.1f, 8.9f, 0f, 0.55f, -8.8f + GhPartInset, -8.8f + GhPartInset + 0.45f, GhWood);
            Wall(room, F[0], new Vector3(8.0f, 0.7f, -8.8f + GhPartInset + 0.25f), new Vector3(1.8f, 1.4f, 0.5f), "TV console");
            LR(g0, 7.3f, 8.7f, 0.6f, 1.4f, -8.8f + GhPartInset + 0.15f, -8.8f + GhPartInset + 0.21f, H("#151517"));
            LR(g0, 7.25f, 8.75f, 0.55f, 0.6f, -8.8f + GhPartInset + 0.1f, -8.8f + GhPartInset + 0.3f, H("#2B2B2D"));
            PutL(0, "furn_sofa_navy", 8.0f, -4.95f, 180f);
            for (int k = -1; k <= 1; k += 2) SeatL(0, 8.0f + k * 0.45f, -5.05f, 180f, "Sofa", 0.47f);
            PutL(0, "furn_bookshelf", 9.45f, -7.9f, 270f);
            PutL(0, "furn_floor_lamp", 6.6f, -8.3f, 0f);
            Lamp(0, 8.0f, -6.6f, 3.2f, 0.7f, 5.5f, 0.7f);
            // the office (Oficina de Grace): a desk under the front window, a chair, bookshelf, a sage armchair, pattern books
            LR(g0, 7.8f, 9.4f, 0.72f, 0.77f, -0.95f, -0.25f, GhWood);
            foreach (var sx in new[] { 7.85f, 9.35f }) LR(g0, sx - 0.04f, sx + 0.04f, 0f, 0.72f, -0.92f, -0.28f, GhWoodDk);
            Wall(room, F[0], new Vector3(8.6f, 0.38f, -0.6f), new Vector3(1.6f, 0.76f, 0.7f), "Desk");
            PutL(0, "furn_chair", 8.6f, -1.35f, 0f); SeatL(0, 8.6f, -1.35f, 0f, "Desk chair", 0.47f);
            for (int k = 0; k < 4; k++) LR(g0, 8.0f + k * 0.12f, 8.1f + k * 0.12f, 0.77f, 0.97f, -0.85f, -0.7f, new[] { H("#C26AD0"), H("#5DBB8A"), H("#F0894A"), H("#5B8DE0") }[k]);
            g0.Cyl(new Vector3(9.15f, 0.77f, -0.5f), 0.07f, 0.3f, GhBrass, 8); glow0.Cyl(new Vector3(9.15f, 1.07f, -0.5f), 0.16f, 0.18f, H("#FFF0CF"), 12, null, 0.1f);
            PutL(0, "furn_bookshelf", 8.6f, -4.15f, 0f);
            Point(0, "books", "Grace's pattern books", 8.6f, 1.2f, -3.6f, 1.3f);
            PutL(0, "furn_chair_sage", 6.8f, -3.5f, 60f); SeatL(0, 6.8f, -3.5f, 60f, "Armchair", 0.47f);
            Lamp(0, 8.0f, -2.2f, 3.2f, 0.7f, 5.5f, 0.7f);
            // the guest bathroom: chequered floor, a pedestal sink and mirror, the toilet, a sconce
            g0.Cyl(new Vector3(-0.2f, 0f, -1.4f), 0.1f, 0.8f, Color.white, 10, null, 0.08f); g0.Box(new Vector3(-0.15f, 0.85f, -1.4f), new Vector3(0.45f, 0.12f, 0.55f), Color.white);
            g0.Box(new Vector3(-0.42f, 1.6f, -1.4f), new Vector3(0.04f, 0.75f, 0.55f), GhWoodLt); g0.Box(new Vector3(-0.395f, 1.6f, -1.4f), new Vector3(0.02f, 0.62f, 0.44f), H("#D6E6EE"));
            g0.Box(new Vector3(-0.2f, 0.22f, -3.3f), new Vector3(0.4f, 0.44f, 0.55f), Color.white); g0.Box(new Vector3(-0.38f, 0.65f, -3.3f), new Vector3(0.18f, 0.45f, 0.45f), Color.white);
            Hydrangea(0, 1.4f, 0f, -3.9f, H("#F3B5C6"), 0.7f);
            Wall(room, F[0], new Vector3(-0.2f, 0.45f, -2.3f), new Vector3(0.6f, 0.9f, 2.6f), "Bathroom fittings");
            CLight(room, "Bathroom light", W(0, 0.6f, 2.4f, -2.2f), new Color(1f, 0.92f, 0.8f), 4.5f, 0.6f);
            // the small bedroom (Habitacion pequena): a window seat under the picture window, a single bed, a nightstand, a quilt rack
            LR(g0, -3.8f, -1.0f, 0f, 0.45f, -0.75f, -0.18f, GhCream); LR(g0, -3.75f, -1.05f, 0.45f, 0.55f, -0.72f, -0.22f, H("#B7C9E6"));
            for (int k = 0; k < 3; k++) g0.Box(new Vector3(-3.4f + k * 1.0f, 0.75f, -0.3f), new Vector3(0.4f, 0.36f, 0.12f), k == 1 ? GhCream : H("#8FB0D9"), Quaternion.Euler(-15, 0, 0));
            SeatL(0, -2.4f, -0.5f, 180f, "Window seat", 0.55f);
            Wall(room, F[0], new Vector3(-2.4f, 0.27f, -0.46f), new Vector3(2.8f, 0.55f, 0.6f), "Window seat");
            Bed(0, -3.25f, -2.9f, 90f, 1.0f, H("#B9CDE9"), H("#F7F0E3"));
            Nightstand(0, -3.85f, -1.65f, 90f, H("#9DB596"));
            PutL(0, "furn_quilt_rack", -1.0f, -1.4f, 270f);
            Rug(0, -2.0f, -2.6f, 1.8f, 1.4f, GhRugA, GhRugB);
            Lamp(0, -2.5f, -2.2f, 3.2f, 0.7f, 5f, 0.6f);
            Point(0, "guest", "The small bedroom", -2.6f, 1.0f, -2.6f, 1.6f);

            // Grace's studio (07): two class tables with chairs, the sewing table in the middle on a rug with two stools, the
            // fabric shelves (bolts and folded fabrics) along the inner wall, the chalkboard and a little stage with two dress
            // forms at the front, a thread cart, a basket of fabric rolls, hanging plants and pendants
            float sx0 = -9.8f + GhExtInset, sx1 = -4.4f - GhPartInset;
            LR(g0, sx0 + 0.3f, sx1 - 0.3f, 0f, 0.18f, -2.6f, -0.3f, GhWoodLt);                                 // the stage
            Wall(room, F[0], new Vector3((sx0 + sx1) / 2, 0.09f, -1.45f), new Vector3(sx1 - sx0 - 0.6f, 0.18f, 2.3f), "Stage");
            LR(g0, sx1 - 0.04f, sx1, 0.95f, 2.35f, -2.97f, -0.53f, GhWood); LR(g0, sx1 - 0.07f, sx1 - 0.04f, 1.0f, 2.3f, -2.9f, -0.6f, H("#2F4A40"));   // chalkboard in its frame
            for (int k = 0; k < 6; k++) LR(g0, sx1 - 0.08f, sx1 - 0.07f, 1.4f + (k % 3) * 0.25f, 1.42f + (k % 3) * 0.25f, -2.5f + k * 0.3f, -2.3f + k * 0.3f, Color.white);
            g0.Cyl(new Vector3(sx1 - 0.07f, 1.75f, -2.2f), 0.12f, 0.015f, Color.white, 12, Quaternion.Euler(0, 0, 90));
            Point(0, "chalkboard", "The chalkboard", sx1 - 0.8f, 1.2f, -1.7f, 1.5f);
            foreach (var mz in new[] { -2.1f, -0.9f })
            {
                g0.Cyl(new Vector3(-8.3f, 0.18f, mz), 0.15f, 0.04f, GhWoodDk, 8); g0.Cyl(new Vector3(-8.3f, 0.22f, mz), 0.02f, 0.9f, GhWoodDk, 6);
                g0.Cyl(new Vector3(-8.3f, 1.1f, mz), 0.17f, 0.55f, mz < -1.5f ? H("#B7C9A6") : H("#F2E6D6"), 12, null, 0.13f);
                g0.Sphere(new Vector3(-8.3f, 1.75f, mz), 0.07f, GhWoodDk, 6);
            }
            Point(0, "mannequin", "The dress forms", -7.8f, 1.2f, -1.5f, 1.5f);
            Wall(room, F[0], new Vector3(-8.3f, 0.9f, -1.5f), new Vector3(0.5f, 1.8f, 1.7f), "Dress forms");
            foreach (var tz in new[] { -4.6f, -7.2f })
            {
                LR(g0, -8.4f, -5.8f, 0.72f, 0.77f, tz - 0.42f, tz + 0.42f, H("#F4EBD8"));
                foreach (var lx in new[] { -8.3f, -5.9f }) foreach (var lz in new[] { tz - 0.35f, tz + 0.35f }) LR(g0, lx - 0.04f, lx + 0.04f, 0f, 0.72f, lz - 0.04f, lz + 0.04f, GhWood);
                Wall(room, F[0], new Vector3(-7.1f, 0.38f, tz), new Vector3(2.6f, 0.77f, 0.84f), "Class table");
                for (int k = 0; k < 4; k++)
                {
                    float cx = -7.75f + (k % 2) * 1.3f, cz = tz + (k < 2 ? 0.75f : -0.75f), ry = k < 2 ? 180f : 0f;
                    PutL(0, "furn_chair_sage", cx, cz, ry); SeatL(0, cx, cz, ry, "Class chair", 0.47f);
                }
                for (int k = 0; k < 3; k++) { g0.Cyl(new Vector3(-7.9f + k * 0.8f, 0.77f, tz), 0.06f, 0.14f, H("#E9DCC2"), 8); LR(g0, -7.7f + k * 0.8f, -7.4f + k * 0.8f, 0.77f, 0.79f, tz - 0.2f, tz + 0.15f, new[] { H("#C9BCE3"), H("#F3B5C6"), H("#A8D26B") }[k]); }
            }
            Rug(0, -7.1f, -10.2f, 3.4f, 2.6f, H("#F2E8D5"), H("#C9BDE2"));
            LR(g0, -8.0f, -6.2f, 0.74f, 0.8f, -10.65f, -9.75f, GhWoodLt);
            foreach (var lx in new[] { -7.9f, -6.3f }) foreach (var lz in new[] { -10.55f, -9.85f }) LR(g0, lx - 0.05f, lx + 0.05f, 0f, 0.74f, lz - 0.05f, lz + 0.05f, H("#8EA585"));
            Wall(room, F[0], new Vector3(-7.1f, 0.4f, -10.2f), new Vector3(1.9f, 0.8f, 1.0f), "Sewing table");
            g0.Box(new Vector3(-7.1f, 0.95f, -10.25f), new Vector3(0.5f, 0.3f, 0.22f), H("#F4F0E6"));          // the sewing machine
            g0.Box(new Vector3(-7.3f, 1.15f, -10.25f), new Vector3(0.12f, 0.12f, 0.2f), H("#F4F0E6"));
            g0.Box(new Vector3(-6.95f, 1.15f, -10.25f), new Vector3(0.32f, 0.1f, 0.18f), H("#F4F0E6"));
            g0.Box(new Vector3(-6.6f, 0.81f, -10.15f), new Vector3(0.6f, 0.01f, 0.4f), H("#C9A9E0"));          // lavender fabric
            g0.Cyl(new Vector3(-7.7f, 0.8f, -9.95f), 0.06f, 0.05f, H("#E8556B"), 10);                           // pin cushion
            Point(0, "sewing", "Grace's sewing machine", -7.1f, 1.0f, -9.4f, 1.6f);
            foreach (var sz in new[] { -7.6f, -6.6f })
            { g0.Cyl(new Vector3(sz, 0f, -9.35f), 0.03f, 0.58f, GhWoodDk, 6); g0.Cyl(new Vector3(sz, 0.58f, -9.35f), 0.2f, 0.08f, GhCream, 12); SeatL(0, sz, -9.25f, 180f, "Stool", 0.66f); Wall(room, F[0], new Vector3(sz, 0.33f, -9.35f), new Vector3(0.38f, 0.66f, 0.38f), "Stool"); }
            // the fabric shelves on the inner wall (the Stitchery's shelving and bolts)
            for (int u = 0; u < 3; u++)
            {
                var M3 = Matrix4x4.TRS(new Vector3(sx1 - 0.22f, 0, -4.4f - u * 1.75f), Quaternion.Euler(0, -90, 0), Vector3.one);
                int uu = u;
                StShelf(g0, M3, 1.6f, 2.1f, 0.42f, 0.35f, 4, GhCream, (tier, y, gap) =>
                {
                    for (int k = 0; k < 6; k++)
                    {
                        var col = StHue((uu * 6 + k + tier * 3) / 18f, 0.35f, 0.95f);
                        if (tier % 2 == 0) BoxM(g0, M3, new Vector3(-0.62f + k * 0.25f, y + 0.08f, 0.02f), new Vector3(0.22f, 0.16f, 0.32f), col);
                        else StBolt(g0, M3.MultiplyPoint3x4(new Vector3(-0.62f + k * 0.25f, y, 0.02f)), Mathf.Min(gap - 0.05f, 0.42f), col, Color.Lerp(col, Color.white, 0.5f));
                    }
                });
                Wall(room, F[0] * M3, new Vector3(0, 1.05f, 0), new Vector3(1.6f, 2.1f, 0.42f), "Fabric shelves");
            }
            Point(0, "fabrics", "The fabric shelves", sx1 - 1.0f, 1.2f, -6.2f, 1.8f);
            LR(g0, -5.4f, -4.9f, 0f, 0.9f, -12.6f, -12.1f, H("#8EA585"));                                    // the thread cart
            Wall(room, F[0], new Vector3(-5.15f, 0.45f, -12.35f), new Vector3(0.5f, 0.9f, 0.5f), "Thread cart");
            Wall(room, F[0], new Vector3(-9.2f, 0.3f, -12.4f), new Vector3(0.7f, 0.6f, 0.7f), "Basket");
            for (int k = 0; k < 8; k++) g0.Cyl(new Vector3(-5.35f + (k % 4) * 0.12f, 0.9f, -12.45f + (k / 4) * 0.2f), 0.04f, 0.09f, StHue(k / 8f), 8);
            g0.Cyl(new Vector3(-9.2f, 0f, -12.4f), 0.3f, 0.45f, H("#C9A16A"), 12, null, 0.34f);               // the basket of rolls
            for (int k = 0; k < 4; k++) g0.Cyl(new Vector3(-9.3f + (k % 2) * 0.18f, 0.2f, -12.45f + (k / 2) * 0.15f), 0.06f, 0.75f, new[] { H("#F2E6D6"), H("#B7C9E6"), H("#C9BDE2"), H("#F7F0E3") }[k], 8);
            foreach (var pz in new[] { -3.5f, -8.5f, -11.8f })
            { g0.Cyl(new Vector3(-9.2f, 2.4f, pz), 0.01f, 0.95f, H("#8A6A4A"), 4); g0.Sphere(new Vector3(-9.2f, 2.35f, pz), 0.32f, GhGreen, 8, new Vector3(1, 0.8f, 1)); g0.Sphere(new Vector3(-9.05f, 2.1f, pz + 0.1f), 0.18f, GhGreen * 1.1f, 8); }
            foreach (var lz in new[] { -2.0f, -4.6f, -7.2f, -10.2f }) Lamp(0, -7.1f, lz, 3.4f, 1.0f, 6.5f, 0.75f);
            spots["owner"] = Spot(room, "Grace at home", W(0, -7.1f, 0.05f, -9.35f), yaw + 180f);

            // ======================= upper floor (F[1]) =======================
            // the hall: a runner, a console, a plant, pictures
            Rug(1, 0.2f, -10.9f, 1.1f, 3.6f, GhRugA, GhRugSage); Rug(1, -0.35f, -2.4f, 1.8f, 3.6f, GhRugA, GhRugSage);
            LR(g1, 0.45f, 0.8f, 0.75f, 0.8f, -4.6f, -3.5f, GhWood); LR(g1, 0.47f, 0.78f, 0f, 0.75f, -4.58f, -3.52f, GhWoodDk);
            Wall(room, F[1], new Vector3(0.62f, 0.5f, -4.05f), new Vector3(0.36f, 1.0f, 1.1f), "Console");
            Hydrangea(1, 0.62f, 0.8f, -4.05f, H("#8FA9E2"), 0.8f);
            Picture(1, 0.82f, 1.6f, -9.2f, 270f, 0.7f, 0.55f, H("#5FA8D0"));
            CafeL(1, "cafe_plant_tall", -1.25f, 0, -12.7f, 0);
            Lamp(1, -0.35f, -3.2f, 2.9f, 0.6f, 6.5f, 0.75f, true); Lamp(1, 0.2f, -10.6f, 2.9f, 0.6f, 5f, 0.5f, true);
            // Grace's bedroom (08): the bed with its blue quilt, nightstands and lamps, the sage dresser, an armchair by the balcony
            // doors with a throw, a floor lamp, sailboat pictures, a blue rug
            float hb = -6.5f - GhPartInset;                                                                   // the inner wall (to the south bedroom)
            Rug(1, -7.4f, -8.9f, 3.4f, 3.0f, H("#9BB4D6"), H("#F1E8D6"));
            Bed(1, -7.4f, hb - 1.1f, 180f, 1.7f, H("#9BB4D6"), H("#F7F0E3"));
            Nightstand(1, -8.65f, hb - 0.3f, 180f, H("#9DB596")); Nightstand(1, -6.15f, hb - 0.3f, 180f, H("#9DB596"));
            Hydrangea(1, -8.75f, 0.6f, hb - 0.25f, H("#8FA9E2"), 0.65f);
            for (int k = 0; k < 3; k++) Picture(1, -8.15f + k * 0.75f, 1.75f, hb - 0.02f, 180f, 0.5f, 0.62f, H("#4E8FC0"));
            PutL(1, "furn_dresser", -9.8f + GhExtInset + 0.3f, -11.9f, 90f);
            g1.Box(new Vector3(-9.45f, 1.05f, -11.6f), new Vector3(0.12f, 0.14f, 0.12f), H("#F4E7D4"));        // a shell
            CafeL(1, "cafe_armchair", -5.6f, 0, -12.4f, 200f, 1.15f); SeatL(1, -5.6f, -12.4f, 200f, "Armchair", FurnF("cafe_armchair", "seat_top", 0.47f) * 1.15f);
            PutL(1, "furn_floor_lamp", -4.6f, -12.7f, 0f);
            // curtains either side of the balcony doors
            foreach (var cx in new[] { -7.75f, -5.85f }) LR(g1, cx - 0.2f, cx + 0.2f, 0.05f, 2.6f, -13.2f + GhExtInset + 0.02f, -13.2f + GhExtInset + 0.12f, H("#7FA0C8"));
            LR(g1, -8.2f, -5.4f, 2.6f, 2.64f, -13.2f + GhExtInset + 0.05f, -13.2f + GhExtInset + 0.09f, GhWoodDk);
            Point(1, "bed", "Grace's bed", -7.4f, 1.0f, -8.6f, 1.8f);
            Point(1, "window", "The balcony doors", -6.8f, 1.2f, -12.5f, 1.4f);
            Lamp(1, -6.9f, -10.0f, 3.3f, 0.75f, 7f, 0.85f);
            // the three guest bedrooms: a bed, a nightstand, a dresser, a rug, a lamp each
            Rug(1, -6.8f, -3.2f, 2.6f, 2.2f, GhRugA, GhRugB);
            Bed(1, -8.65f, -3.4f, 90f, 1.5f, H("#F2C7C2"), H("#F7F0E3")); Nightstand(1, -9.35f, -1.95f, 90f, H("#E8B9A8"));
            PutL(1, "furn_dresser", -5.0f, -6.0f, 0f);
            Lamp(1, -6.8f, -3.2f, 2.9f, 0.6f, 6f, 0.7f);
            Rug(1, 3.4f, -2.4f, 1.8f, 2.4f, GhRugA, GhRugSage);
            Bed(1, 3.9f, -2.2f, 270f, 1.4f, H("#BFD7B4"), H("#F7F0E3")); Nightstand(1, 4.7f, -3.35f, 270f, H("#9DB596"));
            PutL(1, "furn_dresser", 1.6f, -0.4f, 180f);
            Lamp(1, 3.6f, -2.8f, 2.9f, 0.6f, 6f, 0.7f);
            Rug(1, 3.6f, -10.6f, 1.8f, 2.4f, GhRugA, GhLav);
            Bed(1, 4.0f, -12.1f, 0f, 1.4f, H("#D6CBE8"), H("#F7F0E3")); Nightstand(1, 4.75f, -10.65f, 0f, H("#C9BDE2"));
            PutL(1, "furn_dresser", 1.6f, -12.8f, 0f);
            Lamp(1, 3.6f, -10.6f, 2.9f, 0.6f, 6f, 0.7f);
            Point(1, "guest", "A guest room", 3.6f, 1.0f, -3.0f, 1.6f);
            // the four bathrooms: the tub along the end wall, the vanity and the toilet on the wall facing the door (never in the way in)
            foreach (var (bx0, bz0, bx1, bz1, doorWest) in new[] { (-4.2f, -6.5f, -1.6f, -3.6f, true), (-4.2f, -9.6f, -1.6f, -6.5f, true), (0.9f, -6.5f, 2.9f, -3.8f, false), (0.9f, -9.4f, 2.9f, -6.5f, false) })
            {
                float i0 = bx0 + GhPartInset, i1 = bx1 - GhPartInset, k0 = bz0 + GhPartInset, k1 = bz1 - GhPartInset;
                float wx = doorWest ? i1 : i0, s = doorWest ? -1f : 1f;                                       // the far wall and the way into the room from it
                // the vanity near the front, the mirror over it
                float vz = k1 - 0.55f;
                LR(g1, Mathf.Min(wx, wx + s * 0.55f), Mathf.Max(wx, wx + s * 0.55f), 0f, 0.85f, vz - 0.45f, vz + 0.45f, H("#9DB596"));
                LR(g1, Mathf.Min(wx, wx + s * 0.58f), Mathf.Max(wx, wx + s * 0.58f), 0.85f, 0.9f, vz - 0.48f, vz + 0.48f, Color.white);
                g1.Box(new Vector3(wx + s * 0.28f, 0.9f, vz), new Vector3(0.36f, 0.04f, 0.3f), H("#D6E6EE"));
                LR(g1, Mathf.Min(wx, wx + s * 0.04f), Mathf.Max(wx, wx + s * 0.04f), 1.2f, 1.9f, vz - 0.35f, vz + 0.35f, H("#D6E6EE"));
                LR(g1, Mathf.Min(wx, wx + s * 0.03f) - 0.005f, Mathf.Max(wx, wx + s * 0.03f) + 0.005f, 1.15f, 1.95f, vz - 0.4f, vz + 0.4f, GhWoodLt);
                Wall(room, F[1], new Vector3(wx + s * 0.29f, 0.45f, vz), new Vector3(0.6f, 0.9f, 0.96f), "Vanity");
                // the toilet between the vanity and the tub, its back to the same wall
                float tz = k0 + 0.75f + 0.45f;
                g1.Box(new Vector3(wx + s * 0.38f, 0.22f, tz), new Vector3(0.5f, 0.44f, 0.4f), Color.white);
                g1.Box(new Vector3(wx + s * 0.1f, 0.65f, tz), new Vector3(0.18f, 0.45f, 0.45f), Color.white);
                Wall(room, F[1], new Vector3(wx + s * 0.32f, 0.4f, tz), new Vector3(0.62f, 0.8f, 0.48f), "Toilet");
                // the tub across the end wall
                LR(g1, i0, i1, 0f, 0.55f, k0, k0 + 0.75f, Color.white); LR(g1, i0 + 0.08f, i1 - 0.08f, 0.45f, 0.56f, k0 + 0.08f, k0 + 0.67f, H("#BFDDE9"));
                Wall(room, F[1], new Vector3((i0 + i1) / 2, 0.3f, k0 + 0.37f), new Vector3(i1 - i0, 0.6f, 0.75f), "Bath tub");
                Hydrangea(1, wx + s * 0.28f, 0.9f, vz + 0.3f, H("#F3B5C6"), 0.45f);
                CLight(room, "Bathroom light", W(1, (bx0 + bx1) / 2, 2.4f, (bz0 + bz1) / 2), new Color(1f, 0.93f, 0.82f), 3.6f, 0.5f);
            }

            Emit(g0, "Ground floor furnishings", room, F[0]);
            Emit(glow0, "Ground floor lamps", room, F[0], glow, false);
            Emit(g1, "Upper floor furnishings", room, F[1]);
            Emit(glow1, "Upper floor lamps", room, F[1], glow, false);
            // daylight from the big windows
            CLight(room, "Window daylight (great room)", W(0, 0f, 2.6f, -11.8f), new Color(0.95f, 0.96f, 1f), 9f, 0.55f);
            CLight(room, "Window daylight (studio)", W(0, -8.6f, 2.2f, -6.6f), new Color(0.95f, 0.96f, 1f), 7f, 0.45f);
            CLight(room, "Window daylight (vestibule and office)", W(0, 6.2f, 2.2f, -1.2f), new Color(0.95f, 0.96f, 1f), 6f, 0.35f);
            CLight(room, "Window daylight (Grace's bedroom)", W(1, -6.8f, 2.0f, -11.6f), new Color(0.95f, 0.96f, 1f), 6f, 0.4f);
            CLight(room, "Window daylight (upstairs front)", W(1, -2.0f, 2.0f, -1.4f), new Color(0.95f, 0.96f, 1f), 7f, 0.35f);
        }
    }
}
