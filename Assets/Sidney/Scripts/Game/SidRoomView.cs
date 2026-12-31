using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Room by room (House 1): an interior whose rooms are shown one at a time.  Its inner doors stay shut;
    /// E at one of them (an interior Door interactable, SidGame.GoThrough) takes you into the room behind it, and only
    /// the room you are in is drawn and lit: its floor, ceiling, wall faces and fixtures, the furniture standing in
    /// it and the visitors in it.  The rest of the house (and the garden the whole-floor cottage plan shows round its
    /// walls) is never rendered; a dark backdrop lies under the room.  The room shown is simply the one the local
    /// player stands in, so the front door, the inner doors, waking up by the bed and online respawns all agree.
    /// Written by SidneyHousing.BuildFrame on the interior frame (next to its SidInteriorLayout) for Houses 1, 2 and 3,
    /// and made at run time for the kit cottages' shared plan (SidCottageRooms, SH-053), so every house you can build
    /// shows one room per view.</summary>
    public class SidRoomView : MonoBehaviour
    {
        public SidInteriorLayout layout;
        // every renderer of the plan and the rooms it belongs to (bit i = layout.rooms[i]; a shared piece, like a door
        // leaf seen from both sides, has several bits; the backdrop has all of them)
        public List<Renderer> renderers = new List<Renderer>();
        public List<int> masks = new List<int>();
        public List<Light> lights = new List<Light>();
        public List<int> lightMasks = new List<int>();
        // the inner doors' E prompts, each usable from the room it stands in
        public List<SidInteractable> doors = new List<SidInteractable>();
        public List<int> doorRooms = new List<int>();

        public static readonly List<SidRoomView> Live = new List<SidRoomView>();
        /// <summary>The room shown (index into layout.rooms), -1 before the first look.</summary>
        public int Current { get; private set; } = -1;
        public string CurrentName => layout && Current >= 0 && Current < layout.roomNames.Count ? layout.roomNames[Current] : "";
        /// <summary>The shown room changed (tests, the HUD).</summary>
        public static event System.Action<SidRoomView> Changed;

        float nextSweep;
        readonly HashSet<SidNetPlayer> hiddenAvatars = new HashSet<SidNetPlayer>();
        static readonly List<Renderer> scratch = new List<Renderer>();

        void Awake()
        {
            if (!layout) layout = GetComponent<SidInteriorLayout>();
            for (int i = 0; i < doors.Count && i < doorRooms.Count; i++)
            {
                if (!doors[i]) continue;
                int room = doorRooms[i];
                doors[i].available = () => isActiveAndEnabled && Current == room;
            }
        }
        void OnEnable()
        {
            Live.Add(this);
            Current = -1;
            Look(true);
        }
        /// <summary>Look again from scratch (the lists were filled in after the view came on: SidCottageRooms).</summary>
        public void Refresh() { Current = -1; Look(true); }
        void OnDisable()
        {
            Live.Remove(this);
            foreach (var np in hiddenAvatars) if (np) Avatar(np, false);
            hiddenAvatars.Clear();
            Furniture(-1);
        }

        void LateUpdate()
        {
            Look(false);
            if (Time.unscaledTime < nextSweep) return;
            nextSweep = Time.unscaledTime + 0.4f;
            // pieces that arrived since (an online owner decorating, a gift): decorate mode keeps the one in hand shown
            if (!SidGame.I || SidGame.I.Mode != SidGame.GameMode.Decorate) Furniture(Current);
            Visitors();
        }

        /// <summary>Show the room the local player stands in (the living room while they are elsewhere).</summary>
        void Look(bool force)
        {
            int want = Current;
            var p = SidPlayer.I;
            if (p && Inside(p.transform.position, out var l)) want = RoomAt(l);
            if (want < 0) want = 0;
            if (want != Current || force) Show(want);
        }

        void Show(int room)
        {
            bool changed = room != Current;
            Current = room;
            int bit = 1 << Mathf.Max(0, room);
            for (int i = 0; i < renderers.Count; i++)
            {
                var r = renderers[i]; if (!r) continue;
                bool on = i >= masks.Count || (masks[i] & bit) != 0;
                if (r.forceRenderingOff == on) r.forceRenderingOff = !on;
            }
            for (int i = 0; i < lights.Count; i++)
            {
                var l = lights[i]; if (!l) continue;
                bool on = i >= lightMasks.Count || (lightMasks[i] & bit) != 0;
                if (l.enabled != on) l.enabled = on;
            }
            Furniture(room);
            Visitors();
            if (changed) Changed?.Invoke(this);
        }

        /// <summary>Furniture shows in the room it stands in, and so does what hangs on the walls at run time (the chore
        /// board); room -1: all of it, when the view switches off.  A picture on a wall the dollhouse view has cut away
        /// (SidDecorCutaway) stays hidden either way.</summary>
        void Furniture(int room)
        {
            foreach (var f in GetComponentsInChildren<SidFurniture>(true))
                Draw(f.gameObject, !SidDecor.InHand(f) && (room >= 0 && RoomAt(transform.InverseTransformPoint(f.transform.position)) != room || SidDecorCutaway.Hides(f)));
            foreach (var x in GetComponentsInChildren<SidRoomFixture>(true))
                Draw(x.gameObject, room >= 0 && RoomAt(transform.InverseTransformPoint(x.ProbeWorld)) != room);
        }
        /// <summary>Decorating changed the furniture (a piece carried to another room and put back, an undo): sort it by room again.</summary>
        public void Redraw() { if (Current >= 0) Furniture(Current); }
        static void Draw(GameObject go, bool hide)
        {
            go.GetComponentsInChildren(true, scratch);
            foreach (var r in scratch) if (r && r.forceRenderingOff != hide) r.forceRenderingOff = hide;
            scratch.Clear();
        }

        /// <summary>Other players in this house: only the ones in the room you are in are drawn.</summary>
        void Visitors()
        {
            foreach (var np in SidNetPlayer.All)
            {
                if (!np || np == SidNetPlayer.Local || !np.Avatar) continue;
                bool hide = Inside(np.transform.position, out var l) && RoomAt(l) != Current;
                if (hide == hiddenAvatars.Contains(np)) continue;
                if (hide) hiddenAvatars.Add(np); else hiddenAvatars.Remove(np);
                Avatar(np, hide);
            }
            hiddenAvatars.RemoveWhere(np => !np);
        }
        static void Avatar(SidNetPlayer np, bool hide)
        {
            if (!np.Avatar) return;
            np.Avatar.GetComponentsInChildren(true, scratch);
            foreach (var r in scratch) if (r) r.forceRenderingOff = hide;
            scratch.Clear();
        }

        // ------------------------------------------------------------ geometry (frame-local x/z)
        /// <summary>A world point inside this interior (anywhere over its footprint, floor to ceiling); l = frame-local.</summary>
        public bool Inside(Vector3 world, out Vector3 l)
        {
            l = transform.InverseTransformPoint(world);
            if (!layout) return false;
            return l.y > -0.6f && l.y < layout.ceiling + 0.6f && Mathf.Abs(l.x) <= layout.size.x / 2 + 0.4f && Mathf.Abs(l.z) <= layout.size.y / 2 + 0.4f;
        }
        /// <summary>The room a frame-local point is in, or the nearest one (a point inside a wall belongs to a side).</summary>
        public int RoomAt(Vector3 l)
        {
            if (!layout || layout.rooms.Count == 0) return 0;
            int best = 0; float bestD = float.MaxValue;
            for (int i = 0; i < layout.rooms.Count; i++)
            {
                var r = layout.rooms[i];
                float dx = Mathf.Max(0, Mathf.Max(r.xMin - l.x, l.x - r.xMax)), dz = Mathf.Max(0, Mathf.Max(r.yMin - l.z, l.z - r.yMax));
                float d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }
        /// <summary>The rectangle of the room shown (frame-local x, z).</summary>
        public Rect CurrentRect => layout && Current >= 0 && Current < layout.rooms.Count ? layout.rooms[Current] : default;

        // ------------------------------------------------------------ the dollhouse view of the room
        /// <summary>The most of a big room (the living room) the view takes in at once, metres each way.</summary>
        const float Window = 6.6f;
        static readonly Vector3[] corners = new Vector3[8];

        /// <summary>Where the dollhouse camera should look and how far back it should sit (at this yaw and pitch, field of
        /// view and aspect) so the room you are in fills the screen: its whole floor and the tops of its far walls in
        /// view, a small room close up rather than a little box in the middle.  In a room bigger than the window the
        /// view follows the player inside it.</summary>
        public bool Frame(Vector3 player, float yaw, float pitch, float vfov, float aspect, out Vector3 pivot, out float dist)
        {
            pivot = player; dist = 6.5f;
            if (!layout || Current < 0 || Current >= layout.rooms.Count) return false;
            var r = layout.rooms[Current];
            var l = transform.InverseTransformPoint(player);
            float hx = Mathf.Max(0, r.width / 2 - Window / 2), hz = Mathf.Max(0, r.height / 2 - Window / 2);
            var c = new Vector2(Mathf.Clamp(l.x, r.center.x - hx, r.center.x + hx), Mathf.Clamp(l.z, r.center.y - hz, r.center.y + hz));
            var shown = Rect.MinMaxRect(Mathf.Max(r.xMin, c.x - Window / 2) - 0.15f, Mathf.Max(r.yMin, c.y - Window / 2) - 0.15f,
                                        Mathf.Min(r.xMax, c.x + Window / 2) + 0.15f, Mathf.Min(r.yMax, c.y + Window / 2) + 0.15f);
            pivot = transform.TransformPoint(new Vector3(c.x, 0.9f, c.y));
            float h = layout.ceiling;
            for (int i = 0; i < 4; i++)
            {
                float x = (i & 1) == 0 ? shown.xMin : shown.xMax, z = (i & 2) == 0 ? shown.yMin : shown.yMax;
                corners[i] = transform.TransformPoint(new Vector3(x, 0, z));
                corners[i + 4] = transform.TransformPoint(new Vector3(x, h, z));
            }
            var rot = Quaternion.Euler(pitch, yaw, 0);
            Vector3 fwd = rot * Vector3.forward, right = rot * Vector3.right, up = rot * Vector3.up;
            var flat = new Vector3(fwd.x, 0, fwd.z).normalized;
            float tv = Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad), th = tv * aspect;
            var p0 = pivot;
            bool Fits(float d)
            {
                var eye = p0 - fwd * d;
                for (int i = 0; i < 8; i++)
                {
                    var v = corners[i] - eye;
                    bool top = i >= 4;
                    // the near walls are cut away: only the far walls' tops have to be in view
                    if (top && Vector3.Dot(corners[i] - p0, flat) < 0) continue;
                    float z = Vector3.Dot(v, fwd); if (z < 0.2f) return false;
                    float x = Mathf.Abs(Vector3.Dot(v, right) / z), y = Mathf.Abs(Vector3.Dot(v, up) / z);
                    if (top ? (x > th * 1.02f || y > tv * 1.0f) : (x > th * 0.95f || y > tv * 0.93f)) return false;
                }
                return true;
            }
            float lo = 3.0f, hi = 9.5f;
            if (Fits(lo)) hi = lo;
            else for (int k = 0; k < 14; k++) { float mid = (lo + hi) / 2; if (Fits(mid)) hi = mid; else lo = mid; }
            dist = hi;
            return true;
        }

        /// <summary>The room-by-room house a world point is in (its room shown), or null.</summary>
        public static SidRoomView At(Vector3 world)
        {
            for (int i = 0; i < Live.Count; i++) if (Live[i] && Live[i].Current >= 0 && Live[i].Inside(world, out _)) return Live[i];
            return null;
        }

        // ------------------------------------------------------------ for the rest of the game
        /// <summary>The room-by-room view of a home's interior, if it has one and it is on.</summary>
        public static SidRoomView Of(SidHomeContext ctx)
        {
            var v = ctx != null && ctx.frame ? ctx.frame.GetComponent<SidRoomView>() : null;
            return v && v.isActiveAndEnabled && v.Current >= 0 ? v : null;
        }
        /// <summary>While above zero the room rule is off (the host checking a visitor's decorating, who may be in
        /// another room than the host).</summary>
        public static int Suspended;
        /// <summary>Decorate mode: a frame-local spot is in the room you can see (always, in a whole-floor home).</summary>
        public static bool Allows(SidHomeContext ctx, Vector3 local)
        {
            if (Suspended > 0) return true;
            var v = Of(ctx);
            return !v || v.RoomAt(local) == v.Current;
        }
        /// <summary>A world point in a room of a shown house that is not drawn right now: name tags over it stay down, and
        /// nothing there can be used (SidPlayer.FindTarget: no dresser through the bedroom wall).</summary>
        public static bool Hidden(Vector3 world)
        {
            for (int i = 0; i < Live.Count; i++)
            {
                var v = Live[i];
                if (v && v.Current >= 0 && v.Inside(world, out var l) && v.RoomAt(l) != v.Current) return true;
            }
            return false;
        }
    }
}
