using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Runtime access to Resources/sidney_cozy.json: the traffic network, taxi stands
    /// (travel destinations) and where the player's car is parked on a new game.</summary>
    public static class SidCozyData
    {
        public class Place { public string id, label; public Vector3 stand, look; public float yaw; }
        static Dictionary<string, object> data;
        public static List<Place> Places = new List<Place>();
        public static Dictionary<string, Vector3> Nodes = new Dictionary<string, Vector3>();
        public static List<(string a, string b)> Edges = new List<(string, string)>();
        public static float Lane = 1.9f, BeaconLane = 2.6f;
        /// <summary>How far every kerb sits in from the scanned street surface (Nov 2026 narrower streets): residential and
        /// cross streets, and Beacon Avenue.  SidTraffic.HalfWidth and SidneySurface.Narrow both read these.</summary>
        public static float KerbInset, BeaconKerbInset;
        public static Vector3 Roundabout; public static float RoundaboutR = 7.5f;
        public static Vector3 CarPos; public static float CarYaw;

        public static bool Load()
        {
            if (data != null) return true;
            var ta = Resources.Load<TextAsset>("sidney_cozy");
            if (!ta) return false;
            data = (Dictionary<string, object>)SidneyJson.Parse(ta.text);
            var tr = data["traffic"] as Dictionary<string, object>;
            foreach (var kv in (Dictionary<string, object>)tr["nodes"])
            {
                var l = (List<object>)kv.Value;
                Nodes[kv.Key] = new Vector3(F(l[0]), 0, F(l[1]));
            }
            foreach (var e in (List<object>)tr["edges"]) { var l = (List<object>)e; Edges.Add(((string)l[0], (string)l[1])); }
            Lane = F(tr["lane"]); BeaconLane = F(tr["beaconLane"]);
            KerbInset = tr.ContainsKey("kerbInset") ? F(tr["kerbInset"]) : 0; BeaconKerbInset = tr.ContainsKey("beaconKerbInset") ? F(tr["beaconKerbInset"]) : 0;
            var rb = (List<object>)tr["roundabout"]; Roundabout = new Vector3(F(rb[0]), 0, F(rb[1])); RoundaboutR = F(rb[2]);
            foreach (var o in (List<object>)data["places"])
            {
                var d = (Dictionary<string, object>)o; var st = (List<object>)d["stand"]; var lk = (List<object>)d["look"];
                Places.Add(new Place { id = (string)d["id"], label = (string)d["label"], stand = new Vector3(F(st[0]), 0, F(st[1])), look = new Vector3(F(lk[0]), 0, F(lk[1])), yaw = F(d["yaw"]) });
            }
            var pc = (Dictionary<string, object>)data["playerCar"]; var pp = (List<object>)pc["pos"];
            CarPos = new Vector3(F(pp[0]), 0, F(pp[1])); CarYaw = F(pc["yaw"]);
            return true;
        }
        internal static Dictionary<string, object> ResidentialPlan => Load() ? data.D("residentialStreets") : null;
        /// <summary>How many neighbour homes the town data plans.</summary>
        internal static int HomeCount => Load() && data.TryGetValue("homes", out var homes) && homes is List<object> list ? list.Count : 0;
        /// <summary>Is this one of the planned neighbour homes (not one the residential streets add as the game starts)?</summary>
        internal static bool IsPlannedHome(SidNeighbourHome home) => home && Load() && data.TryGetValue("homes", out var homes) && homes is List<object> list
            && list.Any(o => o is Dictionary<string, object> d && (string)d["id"] == home.name);
        public static Place Get(string id) { Load(); return Places.FirstOrDefault(p => p.id == id); }
        static float F(object o) => o is double d ? (float)d : o is long l ? l : o is int i ? i : 0f;

        /// <summary>Ground height under a point (town colliders), or fallback.</summary>
        public static float Ground(Vector3 p, float fallback = 0.1f)
        {
            // start just above street level so roofs and awnings are never mistaken for the road
            if (Physics.Raycast(new Vector3(p.x, 2.5f, p.z), Vector3.down, out var hit, 30, ~((1 << 2) | (1 << 4)), QueryTriggerInteraction.Ignore)) return hit.point.y;
            return fallback;
        }
    }
}
