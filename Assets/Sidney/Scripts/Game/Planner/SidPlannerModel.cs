using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    // =====================================================================================================
    // Town Planner (developer mode) data model.  Nothing here touches the town: these classes only describe
    // the existing town (catalog entries) and a proposal (data) about changing it.  See Docs/TOWN_PLANNER.md.
    // =====================================================================================================

    /// <summary>A pose on the ground: world position of the object's pivot (metres) and yaw (degrees about +y,
    /// clockwise from above, 0 = +z, 90 = +x).  The planner never changes y; it is reported for context.</summary>
    [Serializable]
    public class PlanPose
    {
        public float x, y, z, yaw;
        public PlanPose() { }
        public PlanPose(Vector3 p, float yaw) { x = R3(p.x); y = R3(p.y); z = R3(p.z); this.yaw = R2(SidPlannerMath.Yaw360(yaw)); }
        public Vector3 Pos => new Vector3(x, y, z);
        public static float R3(float v) => (float)Math.Round(v, 3);
        public static float R2(float v) => (float)Math.Round(v, 2);
        public override string ToString() { var c = System.Globalization.CultureInfo.InvariantCulture; return "(" + x.ToString("F2", c) + ", " + z.ToString("F2", c) + ") yaw " + yaw.ToString("F1", c) + "°"; }
    }

    /// <summary>The planned state of one object.  An object with no state in the proposal is unchanged.</summary>
    public struct PlanState
    {
        public Vector3 pos; public float yaw; public bool removed;
        public PlanState(Vector3 p, float y, bool r) { pos = p; yaw = y; removed = r; }
        public bool Same(PlanState o) => removed == o.removed && (pos - o.pos).sqrMagnitude < 1e-6f && Mathf.Abs(Mathf.DeltaAngle(yaw, o.yaw)) < 0.01f;
    }

    /// <summary>One selectable object of the existing town, as found in the running scene.</summary>
    public class PlanItem
    {
        public string id;                 // stable id (see SidPlannerCatalog: derived from the source definition)
        public string name;               // readable name
        public string category;           // SidPlannerCatalog.Categories
        public string prefab;             // the model it shows (kit / prop prefab name) when known
        public string sourceKind;         // how it is produced (cozy.building, layout.prop, housing.plot, ...)
        public string sourceFile;         // the authoritative file or producer
        public string sourceRef;          // where in it (e.g. "buildings[12]" or "props[656]")
        public int sourceIndex = -1;
        public PlanPose sourcePose;       // the pose written in the source data, when there is one
        public float matchDistance = -1;  // scene pivot to source position (m), -1 when not matched to data
        public string groupId;            // logical structure it belongs to (a plot, a building and its fittings)
        public string protectedNote;      // e.g. Beacon Avenue facades (TOWN_RULES §6.8)
        public string sceneNote;          // anything the implementer should know (procedural, derived id, ...)
        public bool dynamicPose;          // bobbing boats: the scene pose moves on its own
        public bool hiddenByGame;         // inactive in this town state (e.g. homes hidden while choosing a lot)
        public Transform root;
        public Renderer[] renderers = new Renderer[0];
        public Vector3 origPos; public Quaternion origRot; public float origYaw;
        public Bounds local;              // footprint box in the (origPos, origRot) frame, unscaled
        public PlanState Original => new PlanState(origPos, origYaw, false);
    }

    /// <summary>A logical structure whose pieces move together (a house with its yard and mailbox, a lot and its fence,
    /// a building and the fittings on its facade).  Derived from the project's own relationships, never from proximity alone.</summary>
    public class PlanGroup
    {
        public string id, kind, label, sourceKind, sourceFile, sourceRef, rule, note;
        public string anchorId;
        public readonly List<string> members = new List<string>();
        // a housing plot's frame, so the implementer can move the plot itself
        public bool hasFrame; public Vector2 frameCenter, frameSize; public float frameYaw;
    }

    // ------------------------------------------------------------------ the saved / exported proposal file
    [Serializable]
    public class TownProposalFile
    {
        public string schema = SidPlannerIO.Schema;
        public int schemaVersion = SidPlannerIO.SchemaVersion;
        public string name = "untitled";
        public string notes = "";
        public string tool = "Sidney Harbour Town Planner (dev.cmd)";
        public string createdUtc, savedUtc;
        public PlanBaseline baseline = new PlanBaseline();
        public PlanConventions conventions = new PlanConventions();
        public PlanSummary summary = new PlanSummary();
        /// <summary>Authoritative for reloading: the planned final state of every changed object.</summary>
        public List<PlanObjectChange> changes = new List<PlanObjectChange>();
        /// <summary>Derived: logical structures with changed members.</summary>
        public List<PlanGroupChange> groups = new List<PlanGroupChange>();
        /// <summary>Derived: one line per move / rotate / remove, in a stable order.</summary>
        public List<PlanOperation> operations = new List<PlanOperation>();
        public List<PlanArea> reservedAreas = new List<PlanArea>();
        /// <summary>Changes that could not be matched to the current town when the proposal was loaded. Kept, never dropped silently.</summary>
        public List<PlanUnresolved> unresolved = new List<PlanUnresolved>();
        public List<PlanNote> objectNotes = new List<PlanNote>();
        /// <summary>Additive (schema 1): changes proposed in the asset showroom to an asset itself (tint, scale, catalogue
        /// fields), as opposed to where it stands in town.  Older files simply have none.</summary>
        public List<PlanAssetTweak> assetTweaks = new List<PlanAssetTweak>();
        public List<string> limitations = new List<string>();
        public string implementationGuide = "Docs/TOWN_PLANNER.md, section 'Implementing a proposal'";
        public string safety = "Planning data only. Contains no scripts or code. The planner never edits Assets/, the scene or saved games.";
    }

    [Serializable]
    public class PlanBaseline
    {
        public string mapId = "sidney-harbour";
        public string scene = "Assets/Sidney/Scenes/Sidney.unity";
        public string townState;          // settled:<plot> (homes standing) or new-life (lots vacant)
        public string townPhase = "none: the project has no town phase or development-stage system";
        public string dataHash;           // FNV-1a 64 of the town data files below
        public string sceneHash;          // FNV-1a 64 of every catalogued object's id and pose (cm / 0.1°)
        public int objectCount;
        public List<PlanFileHash> dataFiles = new List<PlanFileHash>();
        public string unityVersion, gameVersion, capturedUtc;
    }

    [Serializable] public class PlanFileHash { public string file; public string hash; public int bytes; }

    [Serializable]
    public class PlanConventions
    {
        public string units = "metres";
        public string axes = "Unity world space: +x east (right on the town map), +y up, +z north (up on the map); left-handed";
        public string position = "world position of the object's pivot (kit buildings: centre of the front wall at ground level; props: their base)";
        public string yaw = "degrees about +y, clockwise seen from above; 0 faces +z, 90 faces +x, normalised to [0, 360)";
        public string height = "y is reported for context; the planner only moves objects horizontally";
        public string caveat = "shop POIs in sidney_layout.json use the opposite yaw convention (TOWN_RULES §7); kit buildings face +z out of the front door";
    }

    [Serializable]
    public class PlanSummary
    {
        public int moved, rotated, removed, groupsChanged, reservedAreas, unresolved, protectedTouched;
        public string text;
    }

    [Serializable]
    public class PlanObjectChange
    {
        public string id, name, category, prefab, groupId;
        public string sourceKind, sourceFile, sourceRef;
        public int sourceIndex = -1;
        public float matchDistance = -1;
        public PlanPose original = new PlanPose(), proposed = new PlanPose();
        public bool hasSourcePose;
        public PlanPose sourcePose = new PlanPose();
        public bool removed;
        public List<string> ops = new List<string>();
        public float dx, dz, dyaw;
        public string protectedNote = "", sceneNote = "", note = "";
    }

    [Serializable]
    public class PlanGroupChange
    {
        public string id, kind, label, rule, sourceKind, sourceFile, sourceRef, anchorId;
        public List<string> members = new List<string>();
        public List<string> changedMembers = new List<string>();
        public bool movedTogether, removedEntirely;
        public float dx, dz, dyaw;
        public bool hasFrame; public float frameX, frameZ, frameWidth, frameDepth, frameYaw;
        public float proposedFrameX, proposedFrameZ, proposedFrameYaw;
        public string note = "";
    }

    [Serializable]
    public class PlanOperation
    {
        public string op;        // move | rotate | remove
        public string id, groupId, category, sourceKind, sourceRef;
        public PlanPose from = new PlanPose(), to = new PlanPose();
    }

    [Serializable]
    public class PlanArea
    {
        public string id, label = "Reserved area", note = "";
        public float cx, cz, width = 20, depth = 15, yaw;
        public List<string> containedIds = new List<string>();     // derived on export: objects whose pivot is inside
        public List<string> removedInside = new List<string>();
        public List<string> remainingInside = new List<string>();  // still standing inside: likely conflicts with the purpose
        public PlanArea Clone() => (PlanArea)MemberwiseClone();
        public bool Contains(Vector3 p)
        {
            var l = Quaternion.Euler(0, -yaw, 0) * new Vector3(p.x - cx, 0, p.z - cz);
            return Mathf.Abs(l.x) <= width / 2 && Mathf.Abs(l.z) <= depth / 2;
        }
    }

    [Serializable]
    public class PlanUnresolved
    {
        public string id, reason, detail;
        public PlanObjectChange change = new PlanObjectChange();
    }

    [Serializable] public class PlanNote { public string id; public string note; }

    /// <summary>A proposed change to an asset (every copy of it), made in the asset showroom.</summary>
    [Serializable]
    public class PlanAssetTweak
    {
        public string assetId, kind, name, prefab, sourceFile, sourceRef;
        public int instancesInTown;
        public bool tinted; public string tint = "FFFFFF";     // multiply colour (RRGGBB), previewed on every material's _Color
        public float scale = 1;                                 // uniform scale proposal
        public List<PlanAssetField> fields = new List<PlanAssetField>();
        public string note = "";
        public bool Empty => !tinted && Mathf.Abs(scale - 1) < 0.001f && fields.Count == 0 && string.IsNullOrWhiteSpace(note);
        public PlanAssetTweak Clone() { var c = (PlanAssetTweak)MemberwiseClone(); c.fields = fields.Select(f => new PlanAssetField { key = f.key, original = f.original, proposed = f.proposed }).ToList(); return c; }
    }
    [Serializable] public class PlanAssetField { public string key, original, proposed; }

    public static class SidPlannerMath
    {
        public static float Yaw360(float y) { y %= 360f; if (y < 0) y += 360f; if (y >= 359.995f) y = 0; return y; }
        /// <summary>Ray against an oriented box given as a local AABB in the frame (pos, rot).</summary>
        public static bool RayBox(Ray ray, Vector3 pos, Quaternion rot, Bounds local, out float t)
        {
            var inv = Quaternion.Inverse(rot);
            var o = inv * (ray.origin - pos); var d = inv * ray.direction;
            float tmin = 0, tmax = float.MaxValue; t = 0;
            for (int a = 0; a < 3; a++)
            {
                float lo = local.min[a], hi = local.max[a];
                if (Mathf.Abs(d[a]) < 1e-7f) { if (o[a] < lo || o[a] > hi) return false; continue; }
                float t1 = (lo - o[a]) / d[a], t2 = (hi - o[a]) / d[a];
                if (t1 > t2) (t1, t2) = (t2, t1);
                tmin = Mathf.Max(tmin, t1); tmax = Mathf.Min(tmax, t2);
                if (tmin > tmax) return false;
            }
            t = tmin; return true;
        }
        /// <summary>FNV-1a 64-bit, as a 16-digit hex string.</summary>
        public static ulong Fnv(byte[] data, ulong h = 14695981039346656037UL)
        {
            foreach (var b in data) { h ^= b; h *= 1099511628211UL; }
            return h;
        }
        public static ulong Fnv(string s, ulong h = 14695981039346656037UL) => Fnv(System.Text.Encoding.UTF8.GetBytes(s), h);
        public static string Hex(ulong h) => h.ToString("x16");
    }
}
