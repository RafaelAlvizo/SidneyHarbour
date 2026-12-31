using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A place to put the player: position, facing, and the room it is inside (null = the street).</summary>
    public struct SidSpawn
    {
        public Vector3 pos; public float yaw; public SidRoom room; public bool interior;
        /// <summary>A teleport to a place outdoors: you face it and the view looks at it from behind you, wherever you came from.</summary>
        public bool teleport;
    }

    /// <summary>One straight wall of an interior, in the interior frame (x right, z back, metres;
    /// see SidHomeContext).  Openings are door/window gaps measured along the wall from a.</summary>
    [Serializable]
    public struct SidWallSeg
    {
        public Vector2 a, b;                 // ends of the wall's inner face (frame-local xz)
        public float height;                 // floor to ceiling
        public Vector2 inward;               // unit normal pointing into the room (frame-local xz)
        public List<SidOpening> openings;
        public float Length => Vector2.Distance(a, b);
    }
    [Serializable]
    public struct SidOpening
    {
        public float from, to;               // metres along the wall from a
        public float bottom, top;            // height of the gap above the floor (door: 0..2.1, window: 0.9..2.0)
        public bool door;
    }

    /// <summary>A home the player can live in and decorate: the starter cottage or a house on a
    /// claimed plot.  Furniture is stored in its interior frame: origin on the floor at the middle of
    /// the interior, +z towards the back wall, +x to the right as you walk in, yaw relative to it.
    /// Built by the systems that own the home (SidHome for the cottage, SidHousing for plot houses);
    /// decorate mode, sleeping and saves only talk to this.</summary>
    public class SidHomeContext
    {
        public string id;                    // "cottage" or the plot id
        public string sharedId;              // server house ID while online; null in single player
        public bool guest;                   // this context belongs to another connected player
        public bool garden;                  // a house's full garden (SidHomeGarden): decorated like a room, but outdoors
        public string label;                 // "Your cottage", "Your house on Needle Street"
        public Transform frame;              // world transform of the interior frame (floor level)
        public SidInteriorLayout layout;     // walls, rooms, keep-clear areas (never null once registered)
        public Transform furnitureRoot;      // parent for spawned furniture (switches off with the room)
        public SidRoom room;                 // the closed room for plot houses; null for the walk-in cottage
        public List<SidPlaced> items;        // the save list for this home's furniture
        public Func<Color> getWallTint, getFloorTint;
        public Action<Color> setWallTint, setFloorTint;
        public Func<List<SidPaint>> getPaints;              // the home's other paints (SidHomePaint); null = walls and floor only
        public Action<List<SidPaint>> setPaints;
        public Func<bool> ownMat;            // it has a doormat of its own (SidDoormat): the one its rooms were built with is hidden
        public Func<Transform> front; public Func<string> design;       // the house on its street and the id of its design (null: nothing to paint outside)
        public SidSpawn entrance;            // just inside the front door, facing in
        public SidSpawn outside;             // on the path outside the front door, facing the street
        /// <summary>Wall spots that other things already hold (the chore board): pictures can't be hung over them.</summary>
        public readonly List<SidFixedDecor> extraFixed = new List<SidFixedDecor>();

        public Vector3 ToLocal(Vector3 world) => frame.InverseTransformPoint(world);
        public Vector3 ToWorld(Vector3 local) => frame.TransformPoint(local);
        public float YawToLocal(float worldYaw) => Mathf.DeltaAngle(frame.eulerAngles.y, worldYaw);
        public float YawToWorld(float localYaw) => frame.eulerAngles.y + localYaw;
        /// <summary>True when a world position is inside one of the interior's rooms (any height up to the ceiling).</summary>
        public bool Contains(Vector3 world, float margin = 0)
        {
            if (!frame || !layout) return false;
            var l = ToLocal(world);
            if (l.y < -0.5f || l.y > layout.ceiling + 0.5f) return false;
            return layout.InsideRooms(new Vector2(l.x, l.z), margin);
        }

        /// <summary>Player occupancy, including internal door thresholds and positions beside walls.
        /// Unlike furniture clearance, this tolerates 20 cm of network/partition boundary error.</summary>
        public bool ContainsInterior(Vector3 world) => Contains(world, -.2f);
    }

    /// <summary>Registry of the homes that exist right now and which one the player is in.</summary>
    public static class SidHomes
    {
        public static readonly List<SidHomeContext> All = new List<SidHomeContext>();
        public static event Action Changed;
        /// <summary>A home was (re)registered: SidHome spawns its furniture from ctx.items.</summary>
        public static event Action<SidHomeContext> Registered;
        public static SidHomeContext Get(string id) => All.Find(h => h.id == id);
        /// <summary>The player's one active home (where they respawn and sleep by default).</summary>
        public static SidHomeContext Active => Get(SidSave.State.activeHome) ?? Get("cottage");
        /// <summary>The home the player is standing in, or null.</summary>
        public static SidHomeContext Current
        {
            get
            {
                var p = SidPlayer.I; if (!p) return null;
                foreach (var h in All)
                {
                    if (h.room && SidRoom.Current != h.room) continue;
                    if (h.room ? h.ContainsInterior(p.transform.position) : h.Contains(p.transform.position)) return h;
                }
                return null;
            }
        }
        public static void Register(SidHomeContext h)
        {
            All.RemoveAll(x => x.id == h.id);
            All.Add(h);
            Registered?.Invoke(h);
            Changed?.Invoke();
        }
        public static void Unregister(string id) { if (All.RemoveAll(x => x.id == id) > 0) Changed?.Invoke(); }
    }
}
