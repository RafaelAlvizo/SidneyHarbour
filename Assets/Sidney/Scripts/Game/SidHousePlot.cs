using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A lot you can build a house on (Update 2.0).  Read from Resources/sidney_plots.json and
    /// validated, measured and given an interior below the town by SidneyHousing.Install; SidHousing keeps
    /// the list.  Plot space: origin on the ground at the lot's centre, +z the way the front faces (towards
    /// the street), +x to the right looking out of the front.  (The class name SidPlot is the garden beds'.)</summary>
    [Serializable]
    public class SidHousePlot
    {
        public string id, label, street, blurb;
        public Vector2 center, size;                 // world xz of the lot's centre; size = (width along the street, depth)
        public float yaw;                            // the way the front faces
        public float groundY = 0.15f;                // measured lawn height (installer)
        public List<string> types = new List<string>();   // house types that fit here and passed the checks
        // the interior below the town (built by the installer from the cottage template)
        public SidRoom room;
        public Transform frame, arrive;
        public SidInteractable exitDoor;             // its target (the path outside) is set when the house exists
        // Every interior plan built under this lot's room, one per kind of house (SidHouseType.interior): "cottage" is
        // the shared plan of the kit cottages, "house1" the Design Team's House 1.  frame/arrive/exitDoor above point at
        // the one in use (UseInterior); the others stay switched off.  Empty on data from before per-type interiors.
        public List<SidPlotInterior> interiors = new List<SidPlotInterior>();
        // Retained architecture is hidden only while a new adventure chooses its home.
        public GameObject existingHouse;
        public List<GameObject> existingYard = new List<GameObject>();
        // A retained prop that occupies the footprint of a newly built house.
        // It remains visible on an empty plot and returns when the house despawns.
        public List<GameObject> buildOnlyYard = new List<GameObject>();
        public bool neighborhoodOnly;
        // Two-lot houses (House 2, SidHouseType.lots 2): the neighbouring lot a house on this lot takes as well ("" none), the
        // two lots together in this lot's frame (centre and size: the ground the house is placed on), and the yard pieces
        // there that make way while such a house stands.  The installer pairs lots that pass the scene checks together.
        public string partner = "";
        public Vector2 pairCenter, pairSize;
        public List<GameObject> pairYard = new List<GameObject>();
        // NPC placeholder houses (sidney_plots.json "npcTypes", SidneyHousing.InstallNpcHouses): the Design Team's NPC designs
        // that fit this lot (each stands inside the ground a house the lot offers was checked on).  While no player's house
        // stands here, SidHousing shows one of them (SidHousing.NpcType) instead of the lot's own town house.  Empty: the lot
        // keeps its town house (a Design Team showcase house, House 1-3, or a lot the designs don't fit).
        public List<string> npcTypes = new List<string>();
        // ...and each one's ground (foundations, steps, the height it stands at), measured once by the installer: a town full
        // of NPC houses goes up without measuring the lawn under each one again (SidHouseGrounding.Measure, the same numbers)
        public List<SidNpcGround> npcGround = new List<SidNpcGround>();
        [NonSerialized] SidHousePlot site;

        /// <summary>Lawn between the bottom porch step and the street edge of the lot.</summary>
        public const float Setback = 1.1f;
        public const float RearClearance = 0.10f;
        public const float FrontClearance = 0.35f;
        public const float SideClearance = 0.08f;

        public Quaternion Rotation => Quaternion.Euler(0, yaw, 0);
        public Vector3 Forward => Rotation * Vector3.forward;
        public Vector3 Right => Rotation * Vector3.right;
        /// <summary>World point at plot-space (x, z), at height y (the lawn when omitted).</summary>
        public Vector3 World(float x, float z, float y = float.NaN)
            => new Vector3(center.x, float.IsNaN(y) ? groundY : y, center.y) + Right * x + Forward * z;
        public Vector2 Local(Vector3 w)
        {
            var d = new Vector3(w.x - center.x, 0, w.z - center.y);
            return new Vector2(Vector3.Dot(d, Right), Vector3.Dot(d, Forward));
        }
        public bool Contains(Vector3 w, float margin = 0)
        {
            var l = Local(w);
            return Mathf.Abs(l.x) <= size.x / 2 + margin && Mathf.Abs(l.y) <= size.y / 2 + margin;
        }

        /// <summary>Plot-space z of a house's front wall, with the complete model inside the lot.</summary>
        public float FrontZ(SidHouseType t)
        {
            float front = size.y / 2 - Setback - t.PorchDepth;
            float rearLimit = -size.y / 2 + RearClearance + t.BackDepth;
            float frontLimit = size.y / 2 - FrontClearance - t.PorchDepth;
            return Mathf.Clamp(front, rearLimit, frontLimit);
        }
        /// <summary>The house fits across the lot and keeps at least a short lawn in front of its steps.</summary>
        public bool Fits(SidHouseType t)
            => t != null && t.Width + 2 * SideClearance <= size.x + 0.01f
                && t.BackDepth + t.PorchDepth + RearClearance + FrontClearance <= size.y
                && size.y / 2 - (FrontZ(t) + t.PorchDepth) >= FrontClearance;
        /// <summary>World position of a house model's origin (centre of its front wall at ground level); the
        /// walls are centred across the lot.  Rotation is <see cref="Rotation"/>.</summary>
        public Vector3 HousePosition(SidHouseType t, float y) => World(-t.BodyCentreX, FrontZ(t), y);

        /// <summary>This lot's house of type t takes its partner lot as well (a two-lot house on a lot that is not already
        /// wide enough for it on its own: the Oakville corner, two old lots in one, is).</summary>
        public bool Pairs(SidHouseType t) => t != null && t.lots > 1 && !string.IsNullOrEmpty(partner) && pairSize.x > size.x && !Fits(t);
        /// <summary>The ground a house of type t stands on: this lot, or for a two-lot house both lots together (same id, room,
        /// interior plans and front direction; only the centre and the size differ).  Place and measure houses on this.</summary>
        public SidHousePlot Site(SidHouseType t)
        {
            if (!Pairs(t)) return this;
            if (site == null) site = new SidHousePlot();
            site.id = id; site.label = label; site.street = street; site.blurb = blurb; site.yaw = yaw; site.groundY = groundY;
            site.types = types; site.npcTypes = npcTypes; site.npcGround = npcGround; site.room = room; site.frame = frame; site.arrive = arrive; site.exitDoor = exitDoor; site.interiors = interiors;
            site.existingHouse = existingHouse; site.existingYard = existingYard; site.buildOnlyYard = buildOnlyYard; site.neighborhoodOnly = neighborhoodOnly;
            site.center = pairCenter; site.size = pairSize; site.partner = partner;
            return site;
        }
        /// <summary>A house of type t fits here: on this lot, or (a two-lot house) on this lot and its partner together.</summary>
        public bool Takes(SidHouseType t) => t != null && Site(t).Fits(t);

        /// <summary>The interior plan of this kind under the lot ("" or null = the shared cottage plan), or null.</summary>
        public SidPlotInterior InteriorFor(string kind)
        {
            kind = SidPlotInterior.Kind(kind);
            if (interiors != null) foreach (var i in interiors) if (i != null && i.frame && SidPlotInterior.Kind(i.kind) == kind) return i;
            return null;
        }
        /// <summary>Make the interior of this kind the lot's interior (frame, arrival spot and way out), and switch the
        /// other plans off.  A kind the lot doesn't have falls back to the first plan.  Lots installed before per-type
        /// interiors have one plan and nothing changes.</summary>
        public void UseInterior(string kind)
        {
            if (interiors == null || interiors.Count == 0) return;
            var want = InteriorFor(kind) ?? interiors.Find(i => i != null && i.frame);
            if (want == null) return;
            foreach (var i in interiors) if (i != null && i.frame && i.frame.gameObject.activeSelf != (i == want)) i.frame.gameObject.SetActive(i == want);
            frame = want.frame; arrive = want.arrive; exitDoor = want.exitDoor;
        }
        /// <summary>The kind of interior in use (frame is one of the plans).</summary>
        public string InteriorKind
        {
            get { if (interiors != null) foreach (var i in interiors) if (i != null && i.frame && i.frame == frame) return SidPlotInterior.Kind(i.kind); return SidPlotInterior.Cottage; }
        }
    }

    /// <summary>The measured ground of an NPC design on a lot (SidneyHousing.InstallNpcHouses).</summary>
    [Serializable]
    public class SidNpcGround { public string type; public SidHouseGrounding.Support support; }

    /// <summary>A lot whose id changed (sidney_plots.json "renamedPlots"): saved houses and neighbours on it follow.</summary>
    [Serializable]
    public class SidPlotRename { public string from, to; }

    /// <summary>One interior plan under a lot's room (SidneyHousing builds one per kind of house).</summary>
    [Serializable]
    public class SidPlotInterior
    {
        public const string Cottage = "cottage";
        public string kind = Cottage;
        public Transform frame, arrive;
        public SidInteractable exitDoor;
        // a plan with a back door (House 2's French doors): where it lets you in, and the way out through it
        public Transform backArrive;
        public SidInteractable backExit;
        /// <summary>The canonical name of an interior kind (empty = the shared cottage plan).</summary>
        public static string Kind(string kind) => string.IsNullOrEmpty(kind) ? Cottage : kind;
    }

    /// <summary>A house you can build: one of the kit cottages, measured from its mesh by the installer.
    /// Model space: origin at the centre of the front wall at ground level, +z out of the front door.</summary>
    [Serializable]
    public class SidHouseType
    {
        public string id, label, desc, dims;
        public GameObject prefab;
        public int price;                            // what the house is worth, in coins (sidney_plots.json types[].price)
        public bool free;                            // costs nothing whatever its price (types[].free)
        public Color swatch = Color.white;           // its wall colour, for the chooser's tiles
        public Vector2 doorLocal;                    // door centre x, door face z
        public Vector3 boundsMin, boundsMax;         // the whole model: back eave to the bottom porch step
        public Vector3 bodyMin, bodyMax;             // the walls
        public float deckTop = 0.5f;                 // porch floor height
        public Vector2 deckX;                        // (min, max) x of the porch deck
        public Vector2 stepsX;                       // (min, max) x of the porch steps
        public float stepsFront = 2.9f;              // z of the bottom step's front edge
        public List<Bounds> colliders = new List<Bounds>();   // walls, porch deck, steps and posts (simple boxes)
        public Bounds obstacle;                      // carved out of the town navmesh
        public bool measured;                        // read from the mesh (false: the json's offline numbers)
        public string interior = SidPlotInterior.Cottage;   // which interior plan of the lot this house has (SidHousePlot.interiors)
        public int lots = 1;                         // lots it takes (types[].lots: House 2 takes its lot and the partner lot)
        // types[].bodyParts: the walls as several boxes (x0, x1, z0, z1) when they are not one rectangle (House 2's garage
        // stands back from the front and short of the back): each gets its own foundation, and a solid one its collider (a
        // hollow one, the garage, is walled by "extra" boxes so a car can drive in)
        public List<Vector4> parts = new List<Vector4>();
        public List<bool> partSolid = new List<bool>();
        public Vector4 garageDoor;                   // types[].garageDoor: x from, x to, z of its face, height (a door that opens; zero: none)
        public bool HasGarage => garageDoor.y > garageDoor.x;
        public Vector2 backDoor;                     // types[].backDoor: x, z of a back door you can use (House 2's French doors)
        public bool hasBackDoor;
        public Vector3 drive;                        // a garage door (x from, x to, z of its face) a driveway runs from (types[].drive); x0 == x1: none
        public bool HasDrive => drive.y > drive.x;

        /// <summary>What the house costs in coins: nothing when it is free, else its price.</summary>
        public int Cost => free ? 0 : Mathf.Max(0, price);
        public float PorchDepth => boundsMax.z;
        public float BackDepth => -boundsMin.z;
        public float Width => boundsMax.x - boundsMin.x;
        public float BodyCentreX => (bodyMin.x + bodyMax.x) / 2;
        public float StepsCentreX => (stepsX.x + stepsX.y) / 2;
    }

    /// <summary>One piece of a new house's starter furniture, in the interior frame (see SidHomeContext).</summary>
    [Serializable]
    public class SidStarterPiece
    {
        public string item, mount = "floor";
        public float x, y, z, yaw;
        public string interior = "";                 // the interior plan it belongs to ("" = the shared cottage plan)
        // Not put in a new house: only where an essential brought from another kind of house goes when its old spot
        // stands in a wall or a doorway here (House 1 starts empty but for its bed and dresser).
        public bool spotOnly;
    }

    /// <summary>Generations of the house interior template.  Version 1 widened it by <see cref="Grow"/> on every
    /// side (10.8 × 9.6 m): the space went in either side of the hall and between the bedroom's dresser and bed
    /// (they left a gap nobody could walk through), so a saved piece keeps the walls and neighbours it stood by.</summary>
    public static class SidHouseInterior
    {
        public const int Version = 1;
        public const float Grow = 0.6f;
        public static float X(float x) => x > 2.0f ? x + Grow : x < -0.5f ? x - Grow : x;
        public static float Z(float z) => z > 2.1f ? z + Grow : z < -2.0f ? z - Grow : z;

        /// <summary>Move furniture saved in an older interior to where it belongs in this one.</summary>
        public static void Widen(List<SidPlaced> items)
        {
            var delta = new Dictionary<SidPlaced, Vector2>();
            foreach (var p in items) if (p != null && p.local) delta[p] = new Vector2(X(p.lx) - p.lx, Z(p.lz) - p.lz);
            // a vase goes with the table it stands on, whichever side of the new space the table's centre is
            foreach (var p in items)
            {
                if (p == null || !p.local || p.mount == "wall" || p.ly < 0.05f) continue;
                foreach (var host in items)
                    if (host != null && host != p && host.local && host.ly < 0.05f && Holds(host, p)) { delta[p] = delta[host]; break; }
            }
            foreach (var d in delta) { d.Key.lx += d.Value.x; d.Key.lz += d.Value.y; }
        }
        static bool Holds(SidPlaced host, SidPlaced p)
        {
            var it = SidCatalog.Get(host.item);
            if (it == null || !it.IsHost) return false;
            var l = Quaternion.Euler(0, -host.lyaw, 0) * new Vector3(p.lx - host.lx, 0, p.lz - host.lz);
            return l.x >= it.box.min.x && l.x <= it.box.max.x && l.z >= it.box.min.z && l.z <= it.box.max.z;
        }
    }
}
