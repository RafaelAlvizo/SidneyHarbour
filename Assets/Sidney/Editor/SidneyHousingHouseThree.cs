using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    public static partial class SidneyHousing
    {
        /// <summary>House 3 on the saved scene (the Town Planner proposal town-plan, Bevan Avenue 288, R_-28820_-14499): the
        /// named kit on its storybook lot at the same pivot with the planner's removals (SidneyRebuild.InstallNamedKits), every
        /// town house's foundations (RefreshResidentialElevation), then the house types: the lot is measured again around the
        /// wider house under the same id, and House 3 is offered there and on pairs of lots like House 2 (InstallHouseTypes).
        /// Then PlayerOnly.  Idempotent.</summary>
        [MenuItem("Sidney Harbor/Install House 3 (saved scene)")]
        public static void InstallHouse3()
        {
            SidneyRebuild.InstallNamedKits();
            RefreshResidentialElevation();
            InstallHouseTypes();
        }

        /// <summary>The rooms of every two-lot design (built fresh), by interior kind: TwoLotHouses puts each one under the
        /// lots that offer a house with that interior.</summary>
        static Dictionary<string, Plan> TwoLotPlans() => new Dictionary<string, Plan>
        {
            { HouseTwo.Kind, HouseTwo.ToPlan(HouseTwo.Build()) },
            { HouseThree.Kind, HouseThree.ToPlan(HouseThree.Build()) },
        };

        /// <summary>House 3's rooms (the Design Team's House3: groundfloorplan.png, secondfloorplan.png, lv.png, g.png,
        /// kitchenempty.png, b.png, stitchingroom.png), shown room by room like Houses 1 and 2 (SidRoomView).  The same
        /// arrangement as House 2: downstairs the living room (front) and the kitchen (back) on the left, the gallery the
        /// whole depth on the right with a curved staircase in its back corner and the French doors to the garden; upstairs
        /// (a narrower storey: the living-room wing is one storey) the bedroom across the front, the stitching room and the
        /// upstairs hall with the stairwell behind it.  The garage is a room of its own off the driveway (SidGarageDoor), as
        /// House 2's.  The floors lie side by side in the frame, the ground floor in front; E at the foot of the stairs takes
        /// you up, E at the stair head down.  Openings match the facade (interior x = -model x of cozy_house_14, WIN-3).
        /// Frame: x to the right as you walk in, z to the back, origin in the middle of the room slot below the lot.</summary>
        static class HouseThree
        {
            public const string Kind = "house3";
            const float H = Template.H, T = Template.T, PT = Template.PT;
            // the ground floor block (the whole main body) and its partitions; the upper floor block (narrower)
            const float X0 = -7.15f, X1 = 3.35f, G0 = -9.1f, G1 = -0.9f, PX = -1.26f, PZ = -5.0f;
            const float XU0 = -4.25f, U0 = 0.9f, U1 = 9.1f, UZ = 5.0f, UX = 0.6f;
            const float WinBottom = 0.75f, WinTop = 2.2f, UpBottom = 0.8f, UpTop = 2.1f, DoorTop = 2.4f, FrenchTop = 2.25f, InnerTop = 2.1f;
            // the curved staircase (g.png): a half turn round a column in the gallery's back corner, rising from the front
            // (you walk onto it towards the garage wall) to the back wall, where you step off towards the hall
            static readonly Vector2 StC = new Vector2(1.8f, -2.45f);
            const float StR0 = 0.25f, StR1 = 1.5f; const int Steps = 14;
            static readonly Rect Stair = Rect.MinMaxRect(1.6f, -3.95f, X1, G1);
            static readonly Rect Well = Rect.MinMaxRect(1.6f, -3.95f + 10f, X1, U1);     // (upstairs z = ground z + 10)
            const float TvZ = -7.6f;
            public const int Living = 0, Kitchen = 1, Gallery = 2, Bedroom = 3, Stitching = 4, Hall = 5;
            public static readonly Rect[] Rooms =
            {
                Rect.MinMaxRect(X0, G0, PX - PT / 2, PZ - PT / 2), Rect.MinMaxRect(X0, PZ + PT / 2, PX - PT / 2, G1), Rect.MinMaxRect(PX + PT / 2, G0, X1, G1),
                Rect.MinMaxRect(XU0, U0, X1, UZ - PT / 2), Rect.MinMaxRect(XU0, UZ + PT / 2, UX - PT / 2, U1), Rect.MinMaxRect(UX + PT / 2, UZ + PT / 2, X1, U1),
            };
            public static readonly string[] RoomNames = { "Living room", "Kitchen", "Gallery", "Bedroom", "Stitching room", "Upstairs hall" };
            static readonly Rect[] Blocks = { Rect.MinMaxRect(X0, G0, X1, G1), Rect.MinMaxRect(XU0, U0, X1, U1) };

            struct InnerDoor { public bool alongX; public float at, s0, s1, thick; public int low, high; }
            static readonly InnerDoor[] Doors =
            {
                new InnerDoor { alongX = true, at = PZ, s0 = -4.4f, s1 = -3.5f, thick = PT, low = Living, high = Kitchen },
                // (3 m from the front door: its "Exit house" takes over within 1.8 m of it, SidHouseSecurity.ExitNear)
                new InnerDoor { alongX = false, at = PX, s0 = -6.1f, s1 = -5.3f, thick = PT, low = Living, high = Gallery },
                new InnerDoor { alongX = false, at = PX, s0 = -3.0f, s1 = -2.1f, thick = PT, low = Kitchen, high = Gallery },
                new InnerDoor { alongX = true, at = UZ, s0 = -1.4f, s1 = -0.5f, thick = PT, low = Bedroom, high = Stitching },
                new InnerDoor { alongX = true, at = UZ, s0 = 0.85f, s1 = 1.65f, thick = PT, low = Bedroom, high = Hall },
            };

            static readonly Color Warm = H("#F0D3AF"), Sage = H("#BCCBBE"), SagePanel = H("#B2BCA5"), Ceiling = H("#F8E3CC"), Trim = H("#FFF8EF"),
                Floor = H("#B9662F"), FloorLine = H("#9A5226"), Door = H("#9A5A2E"), Navy = H("#2F4A70"), Brass = H("#D9B45A"), Tv = H("#3A2F2B"),
                Screen = H("#121214"), Console = H("#7A5034"), Riser = H("#F6EEDF"), Tread = H("#A9592A"), Shade = H("#FFF1D8");
            static readonly Vector2[] Pendants = { new Vector2(-4.2f, -7.0f), new Vector2(-4.2f, -2.9f), new Vector2(0.2f, -6.3f),
                new Vector2(-0.5f, 2.9f), new Vector2(-1.9f, 7.1f), new Vector2(1.1f, 6.9f) };
            const float PendantY = H - 0.62f;

            public static readonly Rect[] KeepClear = KeepClearAreas().ToArray();
            static IEnumerable<Rect> KeepClearAreas()
            {
                yield return new Rect(-0.9f, G0, 1.8f, 1.4f);                                  // in from the front door
                yield return Rect.MinMaxRect(-0.6f, G0 + 1.4f, 0.6f, -3.0f);                  // the gallery to its doors and the stairs
                foreach (var d in Doors)
                {
                    float a = Mathf.Min(d.s0, d.s1) - 0.1f, b = Mathf.Max(d.s0, d.s1) + 0.1f, w = d.thick / 2 + 1.0f;
                    yield return d.alongX ? Rect.MinMaxRect(a, d.at - w, b, d.at + w) : Rect.MinMaxRect(d.at - w, a, d.at + w, b);
                }
                yield return Rect.MinMaxRect(0.5f, Stair.yMin - 0.15f, X1, G1);               // the stairs and their foot
                yield return Rect.MinMaxRect(Well.xMin - 0.1f, Well.yMin, Well.xMax, Well.yMax); // the stairwell
                yield return Rect.MinMaxRect(UX + PT / 2, 7.8f, Well.xMin, U1);               // the stair head
                yield return Rect.MinMaxRect(-1.05f, G1 - 1.0f, 0.75f, G1);                    // the French doors
                yield return Rect.MinMaxRect(PX - PT / 2 - 0.5f, TvZ - 0.85f, PX - PT / 2, TvZ + 0.85f);   // the TV console
            }
            static readonly Vector3 Arrive = new Vector3(0, 0.05f, G0 + 1.45f), ExitDoor = new Vector3(0, 1.0f, G0 + 0.45f);

            // gap kinds: 0 front door, 1 window, 2 inner door (shut; E takes you through), 3 glazed French doors (the back door)
            public static List<Template.Wall> Walls() => WallsWithJunctions().Select(w => w.wall).ToList();
            static List<(Template.Wall wall, float[] junctions, int junctionSide)> WallsWithJunctions()
            {
                var list = new List<(Template.Wall, float[], int)>();
                Template.Wall W(string name, Vector2 a, Vector2 u, Vector2 n, float len, float thick = T, bool partition = false)
                    => new Template.Wall { name = name, a = a, u = u, n = n, len = len, thick = thick, partition = partition };
                // ground floor (fv.png, groundfloorplan.png)
                var front = W("Front", new Vector2(X0, G0), Vector2.right, Vector2.up, X1 - X0);
                front.gaps.Add((-6.65f - X0, -4.85f - X0, WinBottom, WinTop, 1));               // living room (the wing's triple window)
                front.gaps.Add((-0.75f - X0, 0.75f - X0, 0, DoorTop, 0));                        // the double front door
                front.gaps.Add((1.6f - X0, 2.6f - X0, WinBottom, WinTop, 1));                    // gallery, beside the door
                list.Add((front, new[] { PX - X0 }, 0));
                var back = W("Back", new Vector2(X0, G1), Vector2.right, Vector2.down, X1 - X0);
                back.gaps.Add((-0.95f - X0, 0.65f - X0, 0, FrenchTop, 3));                       // the French doors (rearview.png)
                list.Add((back, new[] { PX - X0 }, 0));
                var left = W("Left", new Vector2(X0, G0), Vector2.up, Vector2.right, G1 - G0);
                left.gaps.Add((-7.6f - G0, -6.2f - G0, WinBottom, WinTop, 1));                   // living room
                left.gaps.Add((-3.6f - G0, -2.0f - G0, WinBottom, WinTop, 1));                   // kitchen (kitchenempty.png)
                list.Add((left, new[] { PZ - G0 }, 0));
                list.Add((W("Right", new Vector2(X1, G0), Vector2.up, Vector2.left, G1 - G0), new float[0], 0));      // (the garage lies behind it: no door)
                var px = W("Partition X", new Vector2(PX + PT / 2, G0), Vector2.up, Vector2.right, G1 - G0, PT, true);
                px.gaps.Add((-6.1f - G0, -5.3f - G0, 0, InnerTop, 2)); px.gaps.Add((-3.0f - G0, -2.1f - G0, 0, InnerTop, 2));
                list.Add((px, new[] { PZ - G0 }, 1));
                var pz = W("Partition Z", new Vector2(X0, PZ - PT / 2), Vector2.right, Vector2.down, PX - PT / 2 - X0, PT, true);
                pz.gaps.Add((-4.4f - X0, -3.5f - X0, 0, InnerTop, 2));
                list.Add((pz, new float[0], 0));
                // upstairs (secondfloorplan.png)
                var uf = W("Up front", new Vector2(XU0, U0), Vector2.right, Vector2.up, X1 - XU0);
                uf.gaps.Add((-1.6f - XU0, 1.0f - XU0, UpBottom, UpTop, 1));                      // bedroom, under the gable (b.png)
                uf.gaps.Add((2.0f - XU0, 2.8f - XU0, UpBottom, UpTop, 1));                       // bedroom, beside the gable
                list.Add((uf, new float[0], 0));
                var ub = W("Up back", new Vector2(XU0, U1), Vector2.right, Vector2.down, X1 - XU0);
                ub.gaps.Add((-3.3f - XU0, -0.5f - XU0, UpBottom, UpTop, 1));                     // stitching room (stitchingroom.png)
                ub.gaps.Add((1.9f - XU0, 3.1f - XU0, UpBottom, UpTop, 1));                       // upstairs hall, over the stairs
                list.Add((ub, new[] { UX - XU0 }, 0));
                var ul = W("Up left", new Vector2(XU0, U0), Vector2.up, Vector2.right, U1 - U0);
                ul.gaps.Add((6.8f - U0, 7.8f - U0, UpBottom, UpTop, 1));                         // stitching room, over the wing roof
                list.Add((ul, new[] { UZ - U0 }, 0));
                var ur = W("Up right", new Vector2(X1, U0), Vector2.up, Vector2.left, U1 - U0);
                ur.gaps.Add((2.2f - U0, 3.4f - U0, UpBottom, UpTop, 1));                         // bedroom, over the garage roof
                list.Add((ur, new[] { UZ - U0 }, 0));
                var uz = W("Partition UZ", new Vector2(XU0, UZ - PT / 2), Vector2.right, Vector2.down, X1 - XU0, PT, true);
                uz.gaps.Add((-1.4f - XU0, -0.5f - XU0, 0, InnerTop, 2)); uz.gaps.Add((0.85f - XU0, 1.65f - XU0, 0, InnerTop, 2));
                list.Add((uz, new[] { UX - XU0 }, 1));
                list.Add((W("Partition UX", new Vector2(UX + PT / 2, UZ + PT / 2), Vector2.up, Vector2.right, U1 - (UZ + PT / 2), PT, true), new float[0], 0));
                return list;
            }

            /// <summary>Each inner door from both sides, then the stairs: up from the gallery to the hall, down from the head.</summary>
            static IEnumerable<(Vector3 at, Vector3 to, float yaw, int from, int into, string verb)> InnerDoors()
            {
                foreach (var d in Doors)
                {
                    float m = (d.s0 + d.s1) / 2, lo = d.at - d.thick / 2, hi = d.at + d.thick / 2;
                    if (d.alongX)
                    {
                        yield return (new Vector3(m, 1.0f, lo - 0.35f), new Vector3(m, 0.05f, hi + 0.75f), 0f, d.low, d.high, null);
                        yield return (new Vector3(m, 1.0f, hi + 0.35f), new Vector3(m, 0.05f, lo - 0.75f), 180f, d.high, d.low, null);
                    }
                    else
                    {
                        yield return (new Vector3(lo - 0.35f, 1.0f, m), new Vector3(hi + 0.75f, 0.05f, m), 90f, d.low, d.high, null);
                        yield return (new Vector3(hi + 0.35f, 1.0f, m), new Vector3(lo - 0.75f, 0.05f, m), 270f, d.high, d.low, null);
                    }
                }
                yield return (new Vector3(1.15f, 1.0f, Stair.yMin + 0.45f), new Vector3(1.15f, 0.05f, 8.1f), 270f, Gallery, Hall, "Go upstairs");
                yield return (new Vector3(1.15f, 1.0f, 8.5f), new Vector3(0.75f, 0.05f, Stair.yMin + 0.3f), 180f, Hall, Gallery, "Go downstairs");
            }

            public static Plan ToPlan(List<Piece> pieces)
            {
                var p = new Plan { kind = Kind, houseType = Kind, pieces = pieces, hw = X1 > -X0 ? X1 + T : -X0 + T, hd = U1 + T, h = H, roomView = true,
                    rooms = Rooms, roomNames = RoomNames, keepClear = KeepClear, arrive = Arrive, exitDoor = ExitDoor, walls = Walls() };
                foreach (var l in Pendants)
                {
                    p.lights.Add((new Vector3(l.x, H - 0.75f, l.y), 6f));
                    p.overhead.Add(new Bounds(new Vector3(l.x, PendantY + 0.3f, l.y), new Vector3(0.75f, 0.75f, 0.75f)));     // the drum pendants
                }
                // the French doors to the garden behind (rearview.png): in a step inside them, facing into the gallery; out by them
                p.backArrive = new Vector3(-0.15f, 0.05f, G1 - 1.3f); p.backArriveYaw = 180f; p.backExit = new Vector3(-0.15f, 1.0f, G1 - 0.45f);
                foreach (var (at, to, yaw, from, into, verb) in InnerDoors()) { p.innerDoors.Add((at, to, yaw, from, into)); p.innerDoorVerbs.Add(verb); }
                foreach (var b in Blocks)
                {
                    p.solids.Add((new Vector3(b.center.x, H / 2, b.yMin - T / 2), new Vector3(b.width + 2 * T, H, T), "Wall"));
                    p.solids.Add((new Vector3(b.center.x, H / 2, b.yMax + T / 2), new Vector3(b.width + 2 * T, H, T), "Wall"));
                    p.solids.Add((new Vector3(b.xMin - T / 2, H / 2, b.center.y), new Vector3(T, H, b.height), "Wall"));
                    p.solids.Add((new Vector3(b.xMax + T / 2, H / 2, b.center.y), new Vector3(T, H, b.height), "Wall"));
                    p.solids.Add((new Vector3(b.center.x, -0.06f, b.center.y), new Vector3(b.width + 2 * T, 0.12f, b.height + 2 * T), "Floor"));
                    p.solids.Add((new Vector3(b.center.x, H + 0.06f, b.center.y), new Vector3(b.width + 2 * T, 0.12f, b.height + 2 * T), "Ceiling"));
                }
                p.solids.Add((new Vector3(PX, H / 2, (G0 + G1) / 2), new Vector3(PT, H, G1 - G0), "Wall"));
                p.solids.Add((new Vector3((X0 + PX) / 2, H / 2, PZ), new Vector3(PX - X0, H, PT), "Wall"));
                p.solids.Add((new Vector3((XU0 + X1) / 2, H / 2, UZ), new Vector3(X1 - XU0, H, PT), "Wall"));
                p.solids.Add((new Vector3(UX, H / 2, (UZ + U1) / 2), new Vector3(PT, H, U1 - UZ), "Wall"));
                p.solids.Add((new Vector3(Stair.center.x, H / 2, Stair.center.y), new Vector3(Stair.width, H, Stair.height), "Stairs"));
                p.solids.Add((new Vector3(Well.center.x, 0.5f, Well.center.y), new Vector3(Well.width, 1.0f, Well.height), "Stairwell"));
                p.solids.Add((new Vector3(PX - PT / 2 - 0.25f, 0.7f, TvZ), new Vector3(0.5f, 1.4f, 1.6f), "TV console"));
                p.shots.Add(("living", new Vector3(-2.0f, 1.6f, -5.6f), new Vector3(-5.2f, 0.9f, -8.6f)));
                p.shots.Add(("gallery", new Vector3(-0.6f, 1.6f, -8.6f), new Vector3(1.8f, 1.3f, -1.6f)));
                p.shots.Add(("kitchen", new Vector3(-2.0f, 1.6f, -4.4f), new Vector3(-6.4f, 1.2f, -1.6f)));
                p.shots.Add(("bedroom", new Vector3(2.6f, 1.6f, 4.5f), new Vector3(-2.8f, 1.0f, 1.4f)));
                p.shots.Add(("stitching", new Vector3(0.0f, 1.6f, 5.8f), new Vector3(-3.0f, 1.1f, 9.1f)));
                p.shots.Add(("hall", new Vector3(0.9f, 1.6f, 5.6f), new Vector3(2.4f, -0.4f, 8.3f)));
                return p;
            }

            /// <summary>A room's floor (or ceiling) slab: out to the middle of each partition and under the outer walls.</summary>
            static Rect Cell(Rect r)
            {
                var block = Blocks.First(b => b.xMin <= r.center.x && b.xMax >= r.center.x && b.yMin <= r.center.y && b.yMax >= r.center.y);
                float E(float edge, float outer, float sign) => Mathf.Abs(edge - outer) < 0.01f ? edge + sign * T : edge + sign * PT / 2;
                return Rect.MinMaxRect(E(r.xMin, block.xMin, -1), E(r.yMin, block.yMin, -1), E(r.xMax, block.xMax, 1), E(r.yMax, block.yMax, 1));
            }
            /// <summary>A room's slab pieces: the cell, less the stairwell in the upstairs hall.</summary>
            static IEnumerable<Rect> Slabs(int room)
            {
                var c = Cell(Rooms[room]);
                if (room != Hall) { yield return c; yield break; }
                yield return Rect.MinMaxRect(c.xMin, c.yMin, Well.xMin, c.yMax);
                yield return Rect.MinMaxRect(Well.xMin, c.yMin, c.xMax, Well.yMin);
            }
            /// <summary>The room a point just in front of a wall face lies in, or -1.</summary>
            static int RoomAt(Vector2 p) { for (int i = 0; i < Rooms.Length; i++) if (Rooms[i].Contains(p)) return i; return -1; }
            static Vector2 FacePoint(Template.Wall w, int side, float s) => w.a + w.u * s + w.n * (side == 0 ? 0.2f : -(w.thick + 0.2f));

            /// <summary>The curved flight's steps (riser blocks and treads) at this height and z offset: step k turns a 14th of a
            /// half circle round the column, from the front (k = 0) to the back wall.</summary>
            static void Flight(SidneyPolish.MB mb, float y0, float dz)
            {
                float d = 180f / Steps, rise = H / Steps, mid = (StR0 + StR1) / 2, len = StR1 - StR0;
                for (int k = 0; k < Steps; k++)
                {
                    float a = -90f + (k + 0.5f) * d, top = rise * (k + 1);
                    var dir = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
                    var q = Quaternion.Euler(0, -a, 0);
                    var c = StC + dir * mid;
                    float wide = StR1 * d * Mathf.Deg2Rad * 1.04f;
                    mb.Box(new Vector3(c.x, y0 + top / 2, c.y + dz), new Vector3(len, top, wide), Riser, q);
                    var ct = StC + dir * (mid + 0.02f);
                    mb.Box(new Vector3(ct.x, y0 + top + 0.015f, ct.y + dz), new Vector3(len + 0.04f, 0.03f, wide + 0.02f), Tread, q);
                }
                mb.Cyl(new Vector3(StC.x, y0, StC.y + dz), StR0, H, Riser, 16);                         // the column it turns round
            }

            /// <summary>Every shared mesh of House 3's rooms (built once per install, under GenDir/House3), each split into one
            /// mesh per room (or set of rooms) for SidRoomView, and the backdrop each room stands on.</summary>
            public static List<Piece> Build()
            {
                string dir = GenDir + "/House3";
                if (AssetDatabase.IsValidFolder(dir)) AssetDatabase.DeleteAsset(dir);
                Directory.CreateDirectory(dir); AssetDatabase.Refresh();
                var pieces = new List<Piece>();
                void Save(string name, Mesh whole, Material mat, bool shadows, bool wall, Vector3 inward, bool ceiling, int rooms)
                {
                    var parts = rooms != 0 ? new List<(int, Mesh)> { (rooms, whole) } : HouseTwo.SplitByRoom(whole, Rooms);
                    foreach (var (mask, mesh) in parts)
                    {
                        string label = parts.Count == 1 && rooms != 0 ? name : name + " · " + string.Join("+", Enumerable.Range(0, Rooms.Length).Where(i => (mask & (1 << i)) != 0).Select(i => RoomNames[i]));
                        mesh.name = "Housing House3 " + label;
                        string path = dir + "/" + San(label.Replace("·", " ").Replace("+", " ")) + ".asset";
                        if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
                        AssetDatabase.CreateAsset(mesh, path);
                        pieces.Add(new Piece { name = label, mesh = mesh, mat = mat, shadows = shadows, wall = wall, inward = inward, ceiling = ceiling, rooms = mask });
                    }
                }
                void Add(string name, SidneyPolish.MB mb, Material mat, bool shadows = true, bool wall = false, Vector3 inward = default, bool ceiling = false, int rooms = 0)
                {
                    if (mb.Count == 0) return;
                    Save(name, mb.Build("Housing House3 " + name), mat, shadows, wall, inward, ceiling, rooms);
                }
                // walls, each broken where a partition meets it so every piece faces one room; the bedroom's window wall and the
                // stitching room's are sage (b.png, stitchingroom.png), the rest warm beige
                foreach (var (w, junctions, junctionSide) in WallsWithJunctions())
                {
                    var body = new SidneyPolish.MB(); var trim = new SidneyPolish.MB(); var day = new SidneyPolish.MB();
                    var cuts = new List<float> { 0, w.len };
                    foreach (var g in w.gaps) { cuts.Add(g.s0); cuts.Add(g.s1); }
                    foreach (var j in junctions) { cuts.Add(j - PT / 2); cuts.Add(j + PT / 2); }
                    cuts = cuts.Where(c => c >= 0 && c <= w.len).Distinct().OrderBy(c => c).ToList();
                    bool alongX = Mathf.Abs(w.u.x) > 0.5f;
                    for (int i = 0; i + 1 < cuts.Count; i++)
                    {
                        float s0 = cuts[i], s1 = cuts[i + 1], mid = (s0 + s1) / 2;
                        bool inGap = w.gaps.Any(g => mid > g.s0 && mid < g.s1);
                        var gap = w.gaps.FirstOrDefault(g => mid > g.s0 && mid < g.s1);
                        for (int side = 0; side < (w.partition ? 2 : 1); side++)
                        {
                            float w0 = w.partition ? side * w.thick / 2 : 0, w1 = w.partition ? (side + 1) * w.thick / 2 : w.thick;
                            int room = RoomAt(FacePoint(w, side, mid));
                            var colour = room == Bedroom && w.name == "Up front" ? Sage : room == Stitching && w.name == "Up back" ? SagePanel : Warm;
                            float sa = s0, sb = s1;
                            if (!w.partition && alongX) { if (s0 == 0) sa -= T; if (s1 == w.len) sb += T; }       // close the corners
                            if (!inGap) { w.Box(body, sa, sb, 0, H, w0, w1, colour); continue; }
                            if (gap.y0 > 0) w.Box(body, sa, sb, 0, gap.y0, w0, w1, colour);
                            w.Box(body, sa, sb, gap.y1, H, w0, w1, colour);
                        }
                    }
                    for (int side = 0; side < (w.partition ? 2 : 1); side++)
                        Mouldings(w, side, side == junctionSide ? junctions : new float[0], trim, day);
                    var inward = new Vector3(w.n.x, 0, w.n.y);
                    Add("Wall " + w.name, body, plaster, wall: true, inward: inward);
                    Add("Wall " + w.name + " trim", trim, toy, wall: true, inward: inward);
                    Add("Wall " + w.name + " daylight", day, sky, false, wall: true, inward: inward);
                }
                // the inner doors, shut in their doorways: panelled leaves with a brass knob on both faces
                for (int di = 0; di < Doors.Length; di++)
                {
                    var d = Doors[di];
                    var leaves = new SidneyPolish.MB();
                    float lw = Mathf.Abs(d.s1 - d.s0) - 0.02f, top = InnerTop - 0.02f, m = (d.s0 + d.s1) / 2;
                    Vector3 P(float along, float y, float off) => d.alongX ? new Vector3(along, y, d.at + off) : new Vector3(d.at + off, y, along);
                    Vector3 S(float along, float y, float off) => d.alongX ? new Vector3(along, y, off) : new Vector3(off, y, along);
                    leaves.Box(P(m, (top + 0.015f) / 2, 0), S(lw, top - 0.015f, 0.05f), Door);
                    foreach (var s in new[] { -1f, 1f })
                    {
                        float face = s * 0.025f;
                        foreach (var y in new[] { 0.55f, 1.45f }) leaves.Box(P(m, y, face + s * 0.004f), S(lw - 0.26f, 0.62f, 0.008f), Door * 1.08f);
                        float knob = d.s1 - 0.1f;
                        leaves.Box(P(knob, 1.0f, face + s * 0.012f), S(0.05f, 0.14f, 0.02f), Brass);
                        leaves.Sphere(P(knob, 1.0f, face + s * 0.05f), 0.035f, Brass, 8);
                    }
                    for (int k = 0; k < 2; k++) leaves.Box(P(d.s0 + 0.02f, 0.4f + k * 1.2f, 0.03f), S(0.03f, 0.12f, 0.02f), Brass);
                    Add("Door leaf " + (di + 1), leaves, toy, wall: true, inward: d.alongX ? new Vector3(0, 0, -1) : new Vector3(-1, 0, 0));
                }
                // floors: warm boards across each room, with staggered joints
                var floor = new SidneyPolish.MB(); var mat = new SidneyPolish.MB();
                for (int i = 0; i < Rooms.Length; i++)
                {
                    var r = Rooms[i];
                    foreach (var c in Slabs(i))
                        floor.Box(new Vector3(c.center.x, -0.06f, c.center.y), new Vector3(c.width, 0.12f, c.height), Floor);
                    int plank = 0;
                    for (float z = r.yMin + 0.19f; z < r.yMax - 0.05f; z += 0.19f, plank++)
                    {
                        if (i == Hall && z > Well.yMin - 0.02f && z < Well.yMax) { floor.Box(new Vector3((r.xMin + Well.xMin) / 2, 0.0015f, z), new Vector3(Well.xMin - r.xMin, 0.003f, 0.01f), FloorLine); continue; }
                        if (i == Gallery && z > Stair.yMin && z < Stair.yMax) { floor.Box(new Vector3((r.xMin + Stair.xMin) / 2, 0.0015f, z), new Vector3(Stair.xMin - r.xMin, 0.003f, 0.01f), FloorLine); continue; }
                        floor.Box(new Vector3(r.center.x, 0.0015f, z), new Vector3(r.width, 0.003f, 0.01f), FloorLine);
                        if (z + 0.19f > r.yMax) continue;
                        for (float x = r.xMin + Mathf.Repeat(plank * 1.31f, 2.6f) + 0.3f; x < r.xMax - 0.2f; x += 2.6f)
                            if (!(i == Hall && Well.Contains(new Vector2(x, z)))) floor.Box(new Vector3(x, 0.0015f, z + 0.095f), new Vector3(0.01f, 0.003f, 0.19f), FloorLine);
                    }
                }
                mat.Box(new Vector3(0, 0.006f, G0 + 0.72f), new Vector3(1.4f, 0.012f, 0.62f), H("#4F6386"));
                mat.Box(new Vector3(0, 0.01f, G0 + 0.72f), new Vector3(1.2f, 0.012f, 0.44f), H("#C9A27A"));
                Add("Floor", floor, boards);
                Add("Floor mat", mat, toy, false);
                // ceilings with a tray (lv.png, b.png: a stepped crown round a raised middle) and drum pendants with brass rims
                var ceil = new SidneyPolish.MB(); var rims = new SidneyPolish.MB(); var shades = new SidneyPolish.MB();
                for (int i = 0; i < Rooms.Length; i++)
                {
                    foreach (var c in Slabs(i)) ceil.Box(new Vector3(c.center.x, H + 0.06f, c.center.y), new Vector3(c.width, 0.12f, c.height), Ceiling);
                    var r = Rooms[i];
                    if (r.width < 3.2f || r.height < 3.2f) continue;
                    var inner = Rect.MinMaxRect(r.xMin + 0.55f, r.yMin + 0.55f, r.xMax - 0.55f, r.yMax - 0.55f);
                    if (i == Hall || i == Gallery) continue;                    // (the stairs and their well rise into these)
                    foreach (var (c, s) in new[] { (new Vector3(inner.center.x, H - 0.09f, inner.yMin), new Vector3(inner.width + 0.06f, 0.06f, 0.06f)),
                        (new Vector3(inner.center.x, H - 0.09f, inner.yMax), new Vector3(inner.width + 0.06f, 0.06f, 0.06f)),
                        (new Vector3(inner.xMin, H - 0.09f, inner.center.y), new Vector3(0.06f, 0.06f, inner.height)),
                        (new Vector3(inner.xMax, H - 0.09f, inner.center.y), new Vector3(0.06f, 0.06f, inner.height)) })
                        rims.Box(c, s, Trim);
                }
                foreach (var l in Pendants)
                {
                    rims.Cyl(new Vector3(l.x, PendantY + 0.27f, l.y), 0.012f, H - PendantY - 0.27f, Brass, 6);                // the rod
                    rims.Cyl(new Vector3(l.x, H - 0.03f, l.y), 0.08f, 0.03f, Brass, 12);                                   // its canopy
                    rims.Cyl(new Vector3(l.x, PendantY - 0.01f, l.y), 0.34f, 0.025f, Brass, 20);                         // the drum's rims
                    rims.Cyl(new Vector3(l.x, PendantY + 0.245f, l.y), 0.34f, 0.025f, Brass, 20);
                    rims.Sphere(new Vector3(l.x, PendantY - 0.05f, l.y), 0.035f, Brass, 8);                              // the finial
                    shades.Cyl(new Vector3(l.x, PendantY, l.y), 0.33f, 0.26f, Shade, 20);
                }
                Add("Ceiling", ceil, toy, ceiling: true);
                Add("Ceiling lights", rims, toy, false, ceiling: true);
                Add("Ceiling light glow", shades, glow, false, ceiling: true);
                // the TV on its low console against the living room's wall by the gallery, as Houses 1 and 2 have it
                var fx = new SidneyPolish.MB();
                float cxw = PX - PT / 2 - 0.25f;
                fx.Box(new Vector3(cxw, 0.29f, TvZ), new Vector3(0.46f, 0.5f, 1.6f), Console);
                fx.Box(new Vector3(cxw, 0.55f, TvZ), new Vector3(0.5f, 0.04f, 1.66f), Console * 1.08f);
                foreach (var dz in new[] { -0.4f, 0.4f }) fx.Box(new Vector3(cxw + 0.225f, 0.29f, TvZ + dz), new Vector3(0.012f, 0.36f, 0.7f), Console * 0.85f);
                foreach (var dz in new[] { -0.74f, 0.74f }) foreach (var dx in new[] { -0.18f, 0.18f }) fx.Box(new Vector3(cxw + dx, 0.02f, TvZ + dz), new Vector3(0.05f, 0.04f, 0.05f), Console * 0.7f);
                float tvW = 1.3f, tvH = 0.76f, tvY = 0.72f;
                foreach (var s in new[] { -1f, 1f })
                    fx.Box(new Vector3(cxw + 0.02f, 0.62f, TvZ + s * (tvW / 2 - 0.12f)), new Vector3(0.22f, 0.03f, 0.05f), Tv, Quaternion.Euler(0, s * 25f, 0));
                fx.Box(new Vector3(cxw + 0.02f, tvY + tvH / 2, TvZ), new Vector3(0.06f, tvH, tvW), Tv);
                fx.Box(new Vector3(cxw - 0.015f, tvY + tvH / 2 + 0.02f, TvZ), new Vector3(0.012f, tvH - 0.09f, tvW - 0.07f), Screen);
                fx.Box(new Vector3(cxw - 0.015f, tvY + 0.025f, TvZ), new Vector3(0.012f, 0.018f, 0.08f), H("#F1E2C2"));
                // the curved staircase (g.png): cream risers and warm treads turning round a white column, a newel post with a
                // ball cap at its foot, white balusters and a wooden handrail along the open side
                var stairs = new SidneyPolish.MB();
                Flight(stairs, 0, 0);
                float dAng = 180f / Steps, riseH = H / Steps;
                Vector3 OnArc(float a, float r, float y) => new Vector3(StC.x + Mathf.Cos(a * Mathf.Deg2Rad) * r, y, StC.y + Mathf.Sin(a * Mathf.Deg2Rad) * r);
                Vector3? prev = null;
                for (int k = 0; k < Steps; k++)
                {
                    float a = -90f + (k + 0.5f) * dAng;
                    if (a > -10f) break;                                        // (from here on the outer side runs along the walls)
                    var foot = OnArc(a, StR1 - 0.07f, riseH * (k + 1));
                    stairs.Box(foot + Vector3.up * 0.45f, new Vector3(0.035f, 0.9f, 0.035f), Riser);
                    var railAt = foot + Vector3.up * 0.93f;
                    if (prev.HasValue)
                    {
                        var delta = railAt - prev.Value;
                        stairs.Box((railAt + prev.Value) / 2, new Vector3(0.07f, 0.06f, delta.magnitude + 0.04f), Tread, Quaternion.LookRotation(delta));
                    }
                    prev = railAt;
                }
                var newel = OnArc(-90f + dAng * 0.5f, StR1 - 0.08f, 0);
                stairs.Box(newel + Vector3.up * 0.65f, new Vector3(0.22f, 1.3f, 0.22f), Tread);
                stairs.Box(newel + Vector3.up * 1.32f, new Vector3(0.26f, 0.05f, 0.26f), Tread * 0.96f);
                stairs.Sphere(newel + Vector3.up * 1.44f, 0.1f, Tread, 10);
                // upstairs: the whole flight going down into its well (a storey deep, warm walls with a skirting, the gallery's
                // floor at the bottom), the railing round its open sides, the stair head open towards the hall
                var well = new SidneyPolish.MB();
                const float deep = H;
                well.Box(new Vector3(Well.center.x, -deep - 0.05f, Well.center.y), new Vector3(Well.width, 0.1f, Well.height), Floor);
                Flight(well, -deep, 10f);
                foreach (var (c, s) in new[] { (new Vector3(Well.xMin - 0.03f, -deep / 2, Well.center.y), new Vector3(0.06f, deep, Well.height)),
                    (new Vector3(Well.xMax + 0.03f, -deep / 2, Well.center.y), new Vector3(0.06f, deep, Well.height)),
                    (new Vector3(Well.center.x, -deep / 2, Well.yMin - 0.03f), new Vector3(Well.width + 0.12f, deep, 0.06f)),
                    (new Vector3(Well.center.x, -deep / 2, Well.yMax + 0.03f), new Vector3(Well.width + 0.12f, deep, 0.06f)) })
                    well.Box(c, s, Warm);
                well.Box(new Vector3(Well.xMax - 0.005f, -deep + 0.07f, Well.center.y), new Vector3(0.02f, 0.14f, Well.height), Trim);
                well.Box(new Vector3(Well.center.x, -deep + 0.07f, Well.yMin + 0.005f), new Vector3(Well.width, 0.14f, 0.02f), Trim);
                float railTop = 0.95f, head = 7.75f;
                for (float z = Well.yMin + 0.12f; z < head; z += 0.16f) well.Box(new Vector3(Well.xMin + 0.04f, railTop / 2, z), new Vector3(0.035f, railTop, 0.035f), Riser);
                for (float x = Well.xMin + 0.12f; x < Well.xMax - 0.05f; x += 0.16f) well.Box(new Vector3(x, railTop / 2, Well.yMin + 0.04f), new Vector3(0.035f, railTop, 0.035f), Riser);
                well.Box(new Vector3(Well.xMin + 0.04f, railTop + 0.03f, (Well.yMin + head) / 2), new Vector3(0.07f, 0.06f, head - Well.yMin), Tread);
                well.Box(new Vector3(Well.center.x, railTop + 0.03f, Well.yMin + 0.04f), new Vector3(Well.width, 0.06f, 0.07f), Tread);
                well.Box(new Vector3(Well.xMin + 0.04f, 0.6f, head), new Vector3(0.2f, 1.2f, 0.2f), Tread);
                well.Sphere(new Vector3(Well.xMin + 0.04f, 1.3f, head), 0.09f, Tread, 10);
                Add("Fixtures", fx, toy);
                Add("Staircase", stairs, toy, rooms: 1 << Gallery);
                Add("Stairwell", well, toy, rooms: 1 << Hall);
                // light switches beside the front door: part of the front wall, cut away with it
                var switches = new SidneyPolish.MB();
                foreach (var s in new[] { -1f, 1f }) switches.Box(new Vector3(s * 1.05f, 1.2f, G0 + 0.012f), new Vector3(0.08f, 0.12f, 0.024f), Trim);
                Add("Light switches", switches, toy, wall: true, inward: new Vector3(0, 0, 1));
                // each room on a cream plinth over a soft pastel ground of its own, like the other houses' rooms
                var plinth = new SidneyPolish.MB();
                for (int i = 0; i < Rooms.Length; i++)
                    foreach (var c in Slabs(i))
                    {
                        plinth.Box(new Vector3(c.center.x, -0.12f - HouseTwo.PlinthH / 2, c.center.y), new Vector3(c.width, HouseTwo.PlinthH, c.height), Plinth);
                        plinth.Box(new Vector3(c.center.x, -0.12f - HouseTwo.PlinthH + 0.03f, c.center.y), new Vector3(c.width + 0.04f, 0.06f, c.height + 0.04f), Plinth * 0.86f);
                    }
                Add("Plinth", plinth, toy, false);
                for (int i = 0; i < Rooms.Length; i++)
                {
                    var (inner, outer) = Grounds[i];
                    Save("Backdrop " + RoomNames[i], HouseTwo.Ground(Cell(Rooms[i]), inner, outer, i == Hall ? Well : (Rect?)null), toy, false, false, default, false, 1 << i);
                }
                return pieces;
            }

            static readonly Color Plinth = H("#F1E4D2");
            static readonly (Color inner, Color outer)[] Grounds =
            {
                (H("#C9DDBE"), H("#8FAE92")), (H("#C4DDEC"), H("#86A8C2")), (H("#F1E2B6"), H("#C9B27C")),
                (H("#D6CDEA"), H("#9890C0")), (H("#F2CFD8"), H("#C493A4")), (H("#CDE6DC"), H("#8DB5A6")),
            };

            /// <summary>Skirting and crown (broken at doorways and partitions), the gallery's white wainscot (g.png), the
            /// stitching room's sage boards (stitchingroom.png), casings, sills, sashes and daylight at the windows, the double
            /// front door and the French doors.</summary>
            static void Mouldings(Template.Wall w, int side, float[] junctions, SidneyPolish.MB trim, SidneyPolish.MB day)
            {
                float face = side == 0 ? 0 : w.thick;
                float F(float d) => side == 0 ? -d : w.thick + d;               // d metres out from this face
                var stops = w.gaps.Where(g => g.kind != 1).Select(g => (a: g.s0 - 0.08f, b: g.s1 + 0.08f)).ToList();
                foreach (var j in junctions) stops.Add((j - PT / 2, j + PT / 2));
                var runs = new List<(float a, float b)> { (0, w.len) };
                foreach (var d in stops)
                {
                    var next = new List<(float, float)>();
                    foreach (var r in runs)
                    {
                        if (d.b <= r.a || d.a >= r.b) { next.Add(r); continue; }
                        if (d.a > r.a) next.Add((r.a, d.a));
                        if (d.b < r.b) next.Add((d.b, r.b));
                    }
                    runs = next;
                }
                foreach (var (ra, rb) in runs)
                {
                    w.Box(trim, ra, rb, 0, 0.13f, face, F(0.022f), Trim);                    // skirting
                    w.Box(trim, ra, rb, 0.13f, 0.15f, face, F(0.012f), Trim * 0.97f);
                    w.Box(trim, ra, rb, H - 0.12f, H, face, F(0.06f), Trim);                // crown
                    w.Box(trim, ra, rb, H - 0.16f, H - 0.12f, face, F(0.03f), Trim * 0.97f);
                    int room = RoomAt(FacePoint(w, side, (ra + rb) / 2));
                    if (room == Gallery && rb - ra > 0.5f)
                    {
                        // the wainscot: a chair rail and raised panels below it, broken where a window sits low
                        w.Box(trim, ra, rb, 0.86f, 0.92f, face, F(0.035f), Trim);
                        w.Box(trim, ra, rb, 0.15f, 0.86f, face, F(0.008f), Trim * 0.99f);
                        int n = Mathf.Max(1, Mathf.RoundToInt((rb - ra) / 0.9f)); float step = (rb - ra) / n;
                        for (int k = 0; k < n; k++)
                        {
                            float p0 = ra + k * step + 0.1f, p1 = ra + (k + 1) * step - 0.1f;
                            if (w.gaps.Any(g => g.kind == 1 && p1 > g.s0 - 0.05f && p0 < g.s1 + 0.05f && g.y0 < 0.92f)) continue;
                            w.Box(trim, p0, p1, 0.27f, 0.30f, face, F(0.02f), Trim * 0.96f);
                            w.Box(trim, p0, p1, 0.71f, 0.74f, face, F(0.02f), Trim * 0.96f);
                            w.Box(trim, p0, p0 + 0.03f, 0.27f, 0.74f, face, F(0.02f), Trim * 0.96f);
                            w.Box(trim, p1 - 0.03f, p1, 0.27f, 0.74f, face, F(0.02f), Trim * 0.96f);
                        }
                    }
                    if (room == Stitching && w.name == "Up back")
                        for (float s = ra + 0.3f; s < rb - 0.1f; s += 0.3f)
                            if (!w.gaps.Any(g => s > g.s0 - 0.12f && s < g.s1 + 0.12f))
                                w.Box(trim, s - 0.012f, s + 0.012f, 0.15f, H - 0.16f, face, F(0.008f), SagePanel * 0.9f);    // board joints
                }
                foreach (var g in w.gaps)
                {
                    float c = 0.08f, sm = (g.s0 + g.s1) / 2, gw = w.thick * 0.55f;
                    if (g.kind == 1)
                    {
                        w.Box(trim, g.s0 - c, g.s0, g.y0, g.y1, face, F(0.03f), Trim);
                        w.Box(trim, g.s1, g.s1 + c, g.y0, g.y1, face, F(0.03f), Trim);
                        w.Box(trim, g.s0 - c - 0.03f, g.s1 + c + 0.03f, g.y1, g.y1 + c + 0.02f, face, F(0.035f), Trim);
                        w.Box(trim, g.s0 - 0.12f, g.s1 + 0.12f, g.y0 - 0.05f, g.y0, F(-w.thick * 0.6f), F(0.07f), Trim);        // deep sill
                        w.Box(trim, g.s0 - 0.05f, g.s1 + 0.05f, g.y0 - 0.16f, g.y0 - 0.05f, face, F(0.02f), Trim);           // apron
                        w.Box(trim, g.s0, g.s1, g.y0, g.y0 + 0.05f, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(trim, g.s0, g.s1, g.y1 - 0.05f, g.y1, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(trim, g.s0, g.s0 + 0.05f, g.y0, g.y1, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(trim, g.s1 - 0.05f, g.s1, g.y0, g.y1, gw - 0.02f, gw + 0.02f, Trim);
                        // double-hung sashes, one per 0.65 m of width (lv.png, b.png, stitchingroom.png), two panes across, three up
                        int sashes = Mathf.Max(1, Mathf.RoundToInt((g.s1 - g.s0) / 0.65f));
                        for (int k = 1; k < sashes; k++) { float s = g.s0 + k * (g.s1 - g.s0) / sashes; w.Box(trim, s - 0.035f, s + 0.035f, g.y0, g.y1, gw - 0.025f, gw + 0.025f, Trim); }
                        for (int k = 0; k < sashes; k++) { float s = g.s0 + (k + 0.5f) * (g.s1 - g.s0) / sashes; w.Box(trim, s - 0.015f, s + 0.015f, g.y0, g.y1, gw - 0.02f, gw + 0.02f, Trim); }
                        foreach (var f in new[] { 1 / 3f, 0.5f, 2 / 3f }) { float y = g.y0 + f * (g.y1 - g.y0); w.Box(trim, g.s0, g.s1, y - (f == 0.5f ? 0.025f : 0.015f), y + (f == 0.5f ? 0.025f : 0.015f), gw - 0.02f, gw + 0.02f, Trim); }
                        w.Box(day, g.s0, g.s1, g.y0, g.y1, w.thick - 0.02f, w.thick - 0.01f, Color.white);
                        continue;
                    }
                    // doors: casing on this face, linings across the reveals
                    w.Box(trim, g.s0 - c, g.s0, 0, g.y1 + c, face, F(0.03f), Trim);
                    w.Box(trim, g.s1, g.s1 + c, 0, g.y1 + c, face, F(0.03f), Trim);
                    w.Box(trim, g.s0 - c, g.s1 + c, g.y1, g.y1 + c, face, F(0.03f), Trim);
                    if (side == 0)
                    {
                        w.Box(trim, g.s0, g.s0 + 0.02f, 0, g.y1, 0, w.thick, Trim);
                        w.Box(trim, g.s1 - 0.02f, g.s1, 0, g.y1, 0, w.thick, Trim);
                        w.Box(trim, g.s0, g.s1, g.y1 - 0.02f, g.y1, 0, w.thick, Trim);
                        w.Box(trim, g.s0, g.s1, 0, 0.015f, 0, w.thick, FloorLine);           // threshold
                    }
                    float dm = w.thick / 2;
                    if ((g.kind == 0 || g.kind == 3) && side == 0)
                    {
                        // the double front door from inside (navy, fv.png) and the French doors (white, rearview.png): two glazed
                        // leaves of six panes each, brass handles; they stay shut
                        var leaf = g.kind == 0 ? Navy : Trim;
                        foreach (var (a, b) in new[] { (g.s0 + 0.02f, sm - 0.01f), (sm + 0.01f, g.s1 - 0.02f) })
                        {
                            w.Box(trim, a, b, 0.015f, g.y1 - 0.02f, dm - 0.03f, dm + 0.03f, leaf);
                            float gy0 = g.kind == 0 ? 0.95f : 0.12f;
                            w.Box(day, a + 0.08f, b - 0.08f, gy0, g.y1 - 0.12f, dm - 0.036f, dm - 0.031f, Color.white);
                            float mid = (a + b) / 2; w.Box(trim, mid - 0.015f, mid + 0.015f, gy0, g.y1 - 0.12f, dm - 0.045f, dm - 0.035f, leaf);
                            for (int k = 1; k < 3; k++) { float y = gy0 + k * (g.y1 - 0.12f - gy0) / 3; w.Box(trim, a + 0.08f, b - 0.08f, y - 0.015f, y + 0.015f, dm - 0.045f, dm - 0.035f, leaf); }
                            if (g.kind == 0) w.Box(trim, a + 0.1f, b - 0.1f, 0.2f, 0.75f, dm - 0.045f, dm - 0.03f, leaf * 1.12f);       // the lower panel
                        }
                        foreach (var s in new[] { sm - 0.07f, sm + 0.05f }) w.Box(trim, s, s + 0.02f, 0.95f, 1.25f, dm - 0.07f, dm - 0.03f, Brass);
                    }
                }
            }
        }
    }
}
