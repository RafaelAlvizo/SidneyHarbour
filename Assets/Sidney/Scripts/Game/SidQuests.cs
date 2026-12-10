using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Current mystery or job objective for the map and HUD.</summary>
    public static class SidQuests
    {
        public struct Goal { public string title, text; public Vector3? where; public bool Has => title != null; }

        public static Goal Current()
        {
            // a Mystery Club case in progress leads the way (Mystery/SidMystery.cs), then a job's next step
            var mystery = SidMystery.Goal();
            if (mystery.Has) return mystery;
            return SidJobs.Goal();
        }
    }
}
