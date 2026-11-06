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
    /// Written by SidneyHousing.BuildFrame on the interior frame (next to its SidInteriorLayout).</summary>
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

        /// <summary>Furniture shows in the room it stands in (room -1: all of it, when the view switches off).</summary>
        void Furniture(int room)
        {
            foreach (var f in GetComponentsInChildren<SidFurniture>(true))
            {
                bool hide = room >= 0 && RoomAt(transform.InverseTransformPoint(f.transform.position)) != room;
                f.GetComponentsInChildren(true, scratch);
                foreach (var r in scratch) if (r && r.forceRenderingOff != hide) r.forceRenderingOff = hide;
            }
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
        /// <summary>A world point in a room of a shown house that is not drawn right now (name tags over it stay down).</summary>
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
