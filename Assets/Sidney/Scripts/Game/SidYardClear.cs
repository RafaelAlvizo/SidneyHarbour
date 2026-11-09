using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Residential yards start empty: the trees, shrubs, flower beds, planters, benches, picnic tables, boulders
    /// and birdbaths that the town was authored with inside a lot are removed, so players have clear lawn to decorate.
    /// Houses, fences, gates, mailboxes, lamps, paths and everything outside a residential lot are left alone.
    ///
    /// It runs once, when the housing plots are set up (SidHousing.Awake), on the objects the scene was saved with, so it
    /// needs no saved state: a reloaded scene gives the same empty yards, and every player in an online town runs the
    /// same deterministic pass over the same plots.  Anything a player places later is created after this pass and is
    /// never matched.  Street, park and wild trees are public scenery and are not touched.</summary>
    public static class SidYardClear
    {
        /// <summary>Name prefixes of the authored yard decorations (an instance's " (1)" suffix is ignored).</summary>
        static readonly string[] Decorations = { "garden_tree", "tree_", "shrub", "hedge", "flowerbed", "planter", "bench", "picnic",
            "boulder", "flower_clump", "furn_birdbath", "furn_garden_bench", "furn_plant" };

        /// <summary>How many objects the last pass removed (for the checks).</summary>
        public static int LastRemoved { get; private set; }

        public static bool IsDecorationName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (var d in Decorations) if (name.StartsWith(d, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>Every authored decoration standing in a residential lot, with the lot it is in.</summary>
        public static List<(GameObject go, SidHousePlot lot)> Find(IList<SidHousePlot> plots, Transform keep = null)
        {
            var found = new List<(GameObject, SidHousePlot)>();
            var lots = plots == null ? new List<SidHousePlot>() : plots.Where(p => p != null && p.size.x > 0 && p.size.y > 0).ToList();
            if (lots.Count == 0) return found;
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!t || !IsDecorationName(t.name)) continue;
                if (SidRoom.Of(t) != null) continue;                              // furniture inside a house or shop room
                if (keep && (t == keep || t.IsChildOf(keep))) continue;           // anything the housing system built at run time
                var pos = t.position;
                foreach (var lot in lots)
                {
                    // inside the lot, standing on its lawn (not the interior plans built far below the town)
                    if (pos.y < lot.groundY - 2f || pos.y > lot.groundY + 8f || !lot.Contains(pos)) continue;
                    found.Add((t.gameObject, lot));
                    break;
                }
            }
            return found;
        }

        public static int Clear(IList<SidHousePlot> plots, Transform keep = null)
        {
            LastRemoved = 0;
            var gone = new HashSet<GameObject>();
            foreach (var (go, _) in Find(plots, keep)) if (gone.Add(go)) UnityEngine.Object.Destroy(go);
            // the plots' own lists of retained yard props must not keep (or bring back) what was removed
            foreach (var lot in plots ?? new List<SidHousePlot>())
            {
                if (lot == null) continue;
                lot.existingYard.RemoveAll(g => !g || gone.Contains(g));
                lot.buildOnlyYard.RemoveAll(g => !g || gone.Contains(g));
            }
            LastRemoved = gone.Count;
            if (gone.Count > 0) Debug.Log("yards: cleared " + gone.Count + " preset decorations from residential lots");
            return gone.Count;
        }
    }
}
