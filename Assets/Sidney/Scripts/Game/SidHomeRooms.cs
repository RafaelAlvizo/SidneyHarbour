using UnityEngine;

namespace SidneyHarbor.Game
{
    // An owned plot can be rebuilt with a different floor plan. Keep the view on the active plan.
    internal static class SidHomeRooms
    {
        internal const string Decor = "home.decorate", Avatar = "home.avatar", Rooms = "home.rooms";

        internal static void Install(SidHomeContext h, SidInteractable exit)
        {
            if (h == null || !h.frame || !h.layout || !h.room || !exit || h.guest) return;
            var v = h.frame.GetComponent<SidLocationView>() ?? h.frame.gameObject.AddComponent<SidLocationView>();
            v.home = h;
            v.title = h.label;
            v.exit = exit;
            v.halfWidth = h.layout.size.x * .5f;
            v.halfDepth = h.layout.size.y * .5f;
            v.height = h.layout.ceiling;
            v.actions = new[] { Decor, Avatar, Rooms };
            SidLocationView.Register(new SidLocationView.LocationAction { id = Decor, label = "Decorate", run = _ => SidHome.Enter() });
            SidLocationView.Register(new SidLocationView.LocationAction { id = Avatar, label = "Avatar", run = _ => SidCustomizer.OpenCloset("Home") });
            SidLocationView.Register(new SidLocationView.LocationAction { id = Rooms, label = "Rooms", run = Open });
        }

        internal static int Current(SidHomeContext h)
        {
            var local = h.ToLocal(SidPlayer.I.transform.position);
            var view = SidRoomView.Of(h);
            if (view) return view.RoomAt(local);
            var rooms = h.layout.rooms;
            for (int i = 0; i < rooms.Count; i++)
                if (rooms[i].Contains(new Vector2(local.x, local.z))) return i;
            return 0;
        }

        internal static Rect CurrentBounds(SidHomeContext h)
        {
            if (h.layout.rooms.Count == 0) return default;
            var r = h.layout.rooms[Current(h)];
            return Rect.MinMaxRect(r.xMin - .12f, r.yMin - .12f, r.xMax + .12f, r.yMax + .12f);
        }

        internal static string Name(SidHomeContext h, int i) =>
            i < h.layout.roomNames.Count && !string.IsNullOrWhiteSpace(h.layout.roomNames[i]) ?
                h.layout.roomNames[i] : "Room " + (i + 1);

        static void Open(SidLocationView view)
        {
            var h = view.home;
            if (h == null) return;
            int count = Mathf.Max(1, h.layout.rooms.Count), here = Current(h);
            var body = SidUI.Modal("Your rooms", out var root, 780, 270 + 78*((count+1)/2),
                "Choose a room to visit. Click a clear spot on the floor to walk.", SidWindows.CloseTop);
            var list = SidUI.VStack(body, 12, 0, TextAnchor.MiddleCenter);
            list.Fill();
            RectTransform row = null;
            for (int i = 0; i < count; i++)
            {
                if (i%2 == 0) row = SidUI.HStack(list, 12, 0, TextAnchor.MiddleCenter);
                int index = i;
                SidUI.Button(row, Name(h, i) + (here == i ? "  ·  Here" : ""), () => {
                    SidWindows.CloseTop();
                    Visit(h, index);
                }, here == i ? SidUI.Style.Secondary : SidUI.Style.Primary, 23, 320, 66);
            }
            SidWindows.Track(root);
        }

        /// <summary>Into room <paramref name="index"/> of the house (the Rooms list; the tutorial's slides).</summary>
        internal static void Visit(SidHomeContext h, int index)
        {
            if (SidRoom.Current != h.room || SidGame.I.Mode != SidGame.GameMode.Play) return;
            if (Current(h) == index) return;
            if (ClearSpot(h, index, out var feet)) SidGame.I.PlaceAt(new SidSpawn { pos = feet, yaw = h.YawToWorld(0), room = h.room, interior = true });
            else SidHUD.I?.Toast("There’s no clear floor space in that room.", SidUI.Coral, 3);
        }

        /// <summary>Somewhere to stand in a room, as near its middle as the furniture allows.</summary>
        internal static bool ClearSpot(SidHomeContext h, int index, out Vector3 feet)
        {
            // Search from the centre out. Furniture, other players and internal walls can all block a landing.
            var r = h.layout.rooms[index];
            var nav = SidPlayer.I.Navigation;
            for (int ring = 0; ring <= Mathf.CeilToInt(r.size.magnitude * 2); ring++)
            {
                int samples = Mathf.Max(1, ring * 8);
                for (int k = 0; k < samples; k++)
                {
                    float angle = k * Mathf.PI * 2 / samples;
                    var p = r.center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (ring * .25f);
                    if (p.x < r.xMin+.34f || p.x > r.xMax-.34f || p.y < r.yMin+.34f || p.y > r.yMax-.34f) continue;
                    var at = h.ToWorld(new Vector3(p.x, 0, p.y));
                    if (!nav.Floor(at, at.y, out feet)) continue;
                    return true;
                }
            }
            feet = default;
            return false;
        }
    }
}
