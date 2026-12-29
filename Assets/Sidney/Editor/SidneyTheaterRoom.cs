using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>The Star Theater's hall (see SidneyTheater.cs), after the concept image: 20.8 m wide, 14.6 m deep, 7.7 m high.
    /// Room space: origin at the floor's centre, +z towards the street door; -x is the right of the picture.  From the back:
    /// the stage with its curtains and the 16:9 screen; four rows of five seats either side of the carpeted aisle; the low
    /// walls with the double gate; the foyer (snack bar, projection desk, the "What's On" board).  The fixed view looks in
    /// from over the street door, with that wall and the ceiling taken away; its close picture is the screen.</summary>
    public static partial class SidneyPolish
    {
        static Room ThRoom(Transform root, SidTheater venue, Vector3 above, float yaw, out Transform arrive, out Transform roomRoot)
        {
            roomRoot = new GameObject("Room").transform; roomRoot.SetParent(root); roomRoot.gameObject.AddComponent<SidRoom>();
            const string Hall = "hall";
            float hw = ThF(Hall, "hw"), hd = ThF(Hall, "hd"), h = ThF(Hall, "h");
            var r = new Room { frame = Matrix4x4.TRS(new Vector3(above.x, ThRoomY, above.z), Quaternion.Euler(0, yaw, 0), Vector3.one), hw = hw, hd = hd, height = h, doorX = 0 };
            var F = r.frame; var rot = F.rotation; var parent = roomRoot;
            roomRoot.position = F.GetColumn(3); roomRoot.rotation = rot;
            Vector3 W(float x, float y, float z) => F.MultiplyPoint3x4(new Vector3(x, y, z));
            Quaternion R(float deg) => rot * Quaternion.Euler(0, deg, 0);
            GameObject M(string id, float x, float y, float z, float deg = 0, float scale = 1, bool isStatic = true) => ThModel(id, parent, W(x, y, z), R(deg), scale, isStatic);
            void Solid(string name, float x0, float x1, float y1, float z0, float z1) => Wall(parent, F, new Vector3((x0 + x1) / 2, y1 / 2, (z0 + z1) / 2), new Vector3(Mathf.Abs(x1 - x0), y1, Mathf.Abs(z1 - z0)), name);

            // ---- the box
            const float t = 0.2f;
            Wall(parent, F, new Vector3(0, -0.1f, 0), new Vector3(hw * 2 + t * 2, 0.2f, hd * 2 + t * 2), "Floor");
            Wall(parent, F, new Vector3(0, h + 0.1f, 0), new Vector3(hw * 2 + t * 2, 0.2f, hd * 2 + t * 2), "Ceiling");
            foreach (var s in new[] { -1f, 1f })
            {
                Wall(parent, F, new Vector3(s * (hw + t / 2), h / 2, 0), new Vector3(t, h, hd * 2));
                Wall(parent, F, new Vector3(0, h / 2, s * (hd + t / 2)), new Vector3(hw * 2 + t * 2, h, t));
            }
            arrive = Spot(parent, "Arrive", r.L(0, 0.05f, hd - 1.9f), r.Yaw(180));
            M("theater_hall", 0, 0, 0);
            var frontWall = M("theater_hall_front", 0, 0, 0); frontWall.name = "Shell front wall";
            var ceiling = M("theater_hall_ceiling", 0, 0, 0); ceiling.name = "Shell ceiling";

            // ---- the stage and the screen
            M("theater_stage", 0, 0, 0);
            float stageTop = ThF(Hall, "stage_top");
            var curve = ((List<object>)ThD("theater_stage")["front"]).Select(o => ((List<object>)o).Select(v => (float)(double)v).ToArray()).ToList();
            for (int i = 0; i + 1 < curve.Count; i++) Solid("Stage", curve[i][0], curve[i + 1][0], stageTop, -hd, Mathf.Max(curve[i][1], curve[i + 1][1]));
            var sc = ThL(Hall, "screen");
            var screen = Card(parent, "Screen", W(sc[0], sc[1], sc[2]), rot * Vector3.forward, Vector3.up, sc[3], sc[4], thScreen);
            screen.gameObject.isStatic = false; venue.screen = screen;

            // ---- the seats
            var rows = ThL(Hall, "rows"); float block = ThF(Hall, "block"), pitch = ThF(Hall, "seat_pitch"), top = ThF(Hall, "seat_top"); int n = Mathf.RoundToInt(ThF(Hall, "seats"));
            float half = n * pitch / 2;
            foreach (var z in rows)
                foreach (var s in new[] { -1f, 1f })
                {
                    float cx = s * (block + half);
                    M(s < 0 ? "theater_row_l" : "theater_row_r", cx, 0, z, 180);          // (they face the stage, -z)
                    for (int k = 0; k < n; k++)
                    {
                        // Each seat is clickable itself.  Its solid part stops short of the cushion's front, so there is room to
                        // walk along the row before it.
                        var g = new GameObject("Seat body"); g.transform.SetParent(parent, false); g.transform.SetPositionAndRotation(W(cx - half + (k + 0.5f) * pitch, 0, z), R(180));
                        var back = g.AddComponent<BoxCollider>(); back.center = new Vector3(0, 0.58f, -0.36f); back.size = new Vector3(pitch, 1.16f, 0.26f);
                        var cushion = g.AddComponent<BoxCollider>(); cushion.center = new Vector3(0, top / 2, -0.12f); cushion.size = new Vector3(pitch, top, 0.24f);
                        var it = ThSeat(parent, g.transform.position, R(180), s > 0 ? "Left Seats" : "Right Seats", top);
                        var cp = g.AddComponent<SidClickProxy>(); cp.use = it; cp.anchor = true;
                    }
                }

            // ---- the low walls and the gate
            M("theater_halfwalls", 0, 0, 0);
            float hz = ThF(Hall, "halfwall"), gate = ThF(Hall, "gate"), ht = ThF("theater_halfwalls", "top");
            foreach (var s in new[] { -1f, 1f }) Solid("Low wall", s * gate, s * hw, ht, hz - 0.2f, hz + 0.2f);
            venue.gates = new[] { M("theater_gate", -gate, 0, hz, 0, 1, false).transform, M("theater_gate", gate, 0, hz, 180, 1, false).transform };
            venue.gateSwing = new[] { 82f, -82f };

            // ---- walls: lamps, banners, posters
            var pil = ThL(Hall, "pilasters");
            foreach (var s in new[] { -1f, 1f })
            {
                float turn = -s * 90;
                // (the lamps hang on the pilasters, the posters in the bays between them)
                foreach (var z in pil) M("theater_sconce", s * (hw - 0.34f), 4.55f, z, turn);
                M(s > 0 ? "theater_banner_star" : "theater_banner_masks", s * 9.0f, 5.75f, -hd);
                M(s > 0 ? "theater_poster_ballerina" : "theater_poster_masks", s * hw, 2.98f, -1.3f, turn, 1.2f); M(s > 0 ? "theater_poster_inside1" : "theater_poster_inside2", s * hw, 2.98f, 2.7f, turn, 1.2f);
                foreach (var (px, pz, ps) in new[] { (9.2f, -5.2f, 1.3f), (2.5f, hz + 0.65f, 1f) })
                {
                    var plant = M("theater_plant", s * px, 0, pz, 0, ps);
                    var c = plant.AddComponent<CapsuleCollider>(); c.radius = 0.3f; c.height = 1.6f; c.center = new Vector3(0, 0.8f, 0);
                }
            }

            // ---- the foyer
            float fz = hz + 0.65f;
            const float snackX = 7.2f, deskX = -6.4f, boardX = 3.75f;
            float counter = ThF("theater_snackbar", "counter"); var jars = ThL("theater_snackbar", "jars"); var corn = ThL("theater_snackbar", "popcorn");
            var bar = M("theater_snackbar", snackX, 0, fz);
            M("theater_jars", snackX + jars[0], counter, fz + jars[1]); M("theater_popcorn", snackX + corn[0], counter, fz + corn[1], 0, 1.25f);
            Clickable(bar, new Vector3(0, 1.1f, 0), new Vector3(ThF("theater_snackbar", "w"), 2.2f, ThF("theater_snackbar", "d")), ThPoint(parent, "snacks", "Popcorn", "Get", W(snackX, 1.0f, fz + 0.75f), 1.9f));
            var desk = M("theater_desk", deskX, 0, fz);
            var db = desk.AddComponent<BoxCollider>(); db.center = new Vector3(0, 0.95f, 0); db.size = new Vector3(ThF("theater_desk", "w"), 1.9f, ThF("theater_desk", "d"));
            const float boardK = 1.25f; var board = M("theater_aframe", boardX, 0, fz + 0.2f, 0, boardK);
            Clickable(board, new Vector3(0, 0.8f, 0), new Vector3(1.0f, 1.6f, 0.5f), ThPoint(parent, "board", "What's On", "See", W(boardX, 1.0f, fz + 0.6f), 1.7f));
            void Clickable(GameObject go, Vector3 c, Vector3 size, SidInteractable use)
            {
                var bc = go.AddComponent<BoxCollider>(); bc.center = c; bc.size = size;
                var cp = go.AddComponent<SidClickProxy>(); cp.use = use; cp.anchor = true;
            }
            // the board's chalk lettering, on its leaning front face (written by SidTheater while the hall is open)
            var face = Matrix4x4.TRS(W(boardX, 0, fz + 0.2f), rot, Vector3.one * boardK) * Matrix4x4.TRS(new Vector3(0, 0, 0.26f), Quaternion.Euler(-0.17f * Mathf.Rad2Deg, 0, 0), Vector3.one);
            TextMesh Chalk(string name, float y, float height, Color ink, string text)
            {
                var g = new GameObject(name); g.transform.SetParent(parent, false);
                g.transform.SetPositionAndRotation(face.MultiplyPoint3x4(new Vector3(0, y, 0.022f)), face.rotation * Quaternion.Euler(0, 180, 0));
                var tm = g.AddComponent<TextMesh>(); tm.text = text; tm.font = signFont; tm.fontSize = 96; tm.characterSize = height * boardK / 9.6f; tm.lineSpacing = 0.86f;
                tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = ink;
                var mr = g.GetComponent<MeshRenderer>(); mr.sharedMaterial = signFont.material; mr.shadowCastingMode = ShadowCastingMode.Off;
                g.AddComponent<SidSignText>();
                return tm;
            }
            venue.boardHead = Chalk("Board heading", 1.01f, 0.085f, H("#F2C35B"), "Welcome");
            venue.boardTitle = Chalk("Board title", 0.71f, 0.115f, H("#FFF6E4"), "The Star\nTheater");
            venue.boardFoot = Chalk("Board foot", 0.36f, 0.07f, H("#F2C35B"), "Next show soon");

            // ---- light: the house lights (they go down for a film) and the picture's own
            var warm = new Color(1f, 0.87f, 0.69f); var house = new List<Light>();
            void Lamp(string name, float x, float y, float z, float range, float intensity) => house.Add(CLight(parent, name, W(x, y, z), warm, range, intensity));
            foreach (var x in new[] { -5.4f, 5.4f }) { Lamp("House light", x, 5.9f, -0.4f, 10.5f, 0.75f); Lamp("Foyer light", x, 4.4f, 5.2f, 7.5f, 0.6f); }
            Lamp("Stage light", 0, 5.6f, -3.6f, 9.5f, 0.6f);
            foreach (var s in new[] { -1f, 1f }) Lamp("Wall light", s * (hw - 0.9f), 4.4f, -2.4f, 5f, 0.6f);
            venue.houseLights = house.ToArray();
            venue.screenLight = CLight(parent, "Screen light", W(0, 3.4f, -4.2f), new Color(0.72f, 0.82f, 1f), 13f, 0.85f);

            ThView(roomRoot, r, frontWall, ceiling, sc);
            return r;
        }

        /// <summary>The hall's fixed view (SidLocationView): the whole hall from over the street door, and the close picture of
        /// the screen for whoever sits down.</summary>
        static void ThView(Transform roomRoot, Room r, GameObject frontWall, GameObject ceiling, float[] sc)
        {
            const float entrance = 3.2f, bulk = 1.8f;
            DioramaFrame(roomRoot, r, entrance, bulk);
            var v = roomRoot.gameObject.AddComponent<SidLocationView>();
            v.title = ThRootName; v.hint = "Take a seat and enjoy the show"; v.emoji = "star"; v.accent = H("#B8322F");
            v.actions = new[] { "theater_screen", "theater_hall" };
            v.halfWidth = r.hw; v.halfDepth = r.hd; v.height = r.height;
            var (ec, es) = DioramaEntrance(r, entrance); v.entranceCentre = ec; v.entranceSize = es;
            v.framePoints = DioramaCorners(r, entrance, bulk);
            v.pitch = 22; v.fov = 26;
            v.backdrop = H("#130F17");
            v.cutaway = frontWall.GetComponentsInChildren<Renderer>(true).Concat(ceiling.GetComponentsInChildren<Renderer>(true)).ToArray();
            var fr = roomRoot.Find("Diorama frame"); if (!fr || v.cutaway.Length < 2) throw new Exception("the theater's cutaway shell pieces are missing");
            v.frame = new[] { fr.GetComponent<Renderer>() };
            // (the 16:9 picture with a margin of curtain round it)
            float px = sc[3] / 2 + 0.55f, y0 = sc[1] - sc[4] / 2 - 0.35f, y1 = sc[1] + sc[4] / 2 + 0.35f;
            v.closePoints = new[] { new Vector3(-px, y0, sc[2]), new Vector3(px, y0, sc[2]), new Vector3(-px, y1, sc[2]), new Vector3(px, y1, sc[2]) };
            v.closePitch = 3; v.closeFov = 30;
            ThLog.Add("fixed view: cutaway " + v.cutaway.Length + ", pitch " + v.pitch + ", lens " + v.fov + "; close picture " + (px * 2).ToString("F2") + " x " + (y1 - y0).ToString("F2") + " m");
        }

        static SidInteractable ThSeat(Transform parent, Vector3 seatPos, Quaternion facing, string label, float top)
        {
            var sp = new GameObject("SeatPoint").transform; sp.SetParent(parent, true); sp.SetPositionAndRotation(seatPos, facing);
            var g = new GameObject(label); g.transform.SetParent(parent, true); g.transform.position = seatPos + facing * Vector3.forward * 0.3f + Vector3.up * 0.55f;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Theater; it.id = "seat"; it.label = label; it.verb = "Sit"; it.key = "E"; it.radius = 1.2f; it.seat = sp; it.seatTop = top;
            return it;
        }
        static SidInteractable ThPoint(Transform parent, string id, string label, string verb, Vector3 pos, float radius)
        {
            var g = new GameObject(label + " (" + id + ")"); g.transform.SetParent(parent, true); g.transform.position = pos;
            var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Theater; it.id = id; it.label = label; it.verb = verb; it.key = "E"; it.radius = radius;
            return it;
        }
    }
}
