using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>There are no story chapters or missions any more. The guidance left is the one-off prompt to choose a home
    /// on a new life, and then a job's next step (or what you're waiting for from another player's job: SidJobs.Goal),
    /// which the HUD and the map show while they apply.</summary>
    public static class SidQuests
    {
        public struct Goal { public string title, text; public Vector3? where; public bool Has => title != null; }

        public static Goal Current()
        {
            // a Mystery Club case in progress leads the way (Mystery/SidMystery.cs): the team is waiting, a home can wait
            var mystery = SidMystery.Goal();
            if (mystery.Has) return mystery;
            var housing = SidHousing.I;
            // a new life starts by choosing a home (only a town that still had the starter cottage let you skip it)
            if (housing && (housing.Neighborhood || !(SidWorld.I && SidWorld.I.HasCottage)) && housing.Ready && housing.Owned == null)
            {
                var p = housing.NearestFreePlot(SidPlayer.I ? SidPlayer.I.transform.position : Vector3.zero);
                if (p != null) return new Goal { title = "A place to call home", text = SidPov.Text("Click on a green lot to walk onto it, then click the prompt to preview.", "Press E on a green lot to preview.") + " Use the arrows to browse every free plot, then Select house. M opens the map.", where = p.World(0, p.size.y / 2) };
            }
            return SidJobs.Goal();
        }
    }
}
