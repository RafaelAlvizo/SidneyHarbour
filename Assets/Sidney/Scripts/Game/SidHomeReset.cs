using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>SH-088: every home starts again from the four things a house comes with.  A house is handed over almost
    /// empty: a bed and a wardrobe in the bedroom, a TV in the living room (SidHomeEssentials, SidHousing.Seed and
    /// EnsureEssentials) and the chore board on the living room wall (SidChoreBoardSpot); everything else is bought at the
    /// Department Store.  Adventures from before this update get the same home, once:
    /// <list type="bullet">
    /// <item>every piece of furniture set out in a house goes, the ones bought at the Department Store too (the house is
    /// seeded again the next time it stands, so its four pieces are there exactly once);</item>
    /// <item>every piece of house furniture waiting in the bag goes, so the Decorate tray starts empty;</item>
    /// <item>the cozy rating starts from the new, almost empty home (stars already paid stay paid).</item>
    /// </list>
    /// Nothing else in the save is touched: coins, the house itself and its paint, the garden (its planters, plants and
    /// ornaments), clothes, quests, friends and every other item in the bag stay as they were.
    /// It runs once per save: <see cref="SidState.homeReset"/> records that it has, a new adventure is born with it set, and
    /// SidSave.Migrate calls it after every older step (which may still have moved furniture to the bag).</summary>
    public static class SidHomeReset
    {
        /// <summary>The generation of this reset.  A save below it is reset when it is read.</summary>
        public const int Version = 1;

        /// <summary>What the last reset took away (the checks; 0 when the save was already up to date).</summary>
        public static int LastPlaced { get; private set; }
        public static int LastBagged { get; private set; }

        /// <summary>A piece of furniture that is set out inside a house (a garden's planters are not: they hold its plants).</summary>
        public static bool IsHouseFurniture(string id)
        {
            var it = SidCatalog.Get(id);
            return it != null && it.furniture && !SidGardenRules.GardenOnly(it);
        }

        /// <summary>Reset a save from before this update.  False when it had been reset already (nothing changes).</summary>
        public static bool Apply(SidState s)
        {
            LastPlaced = LastBagged = 0;
            if (s == null || s.homeReset >= Version) return false;
            int placed = 0, bagged = 0;
            void Empty(SidHouse h)
            {
                if (h == null) return;
                if (h.items == null) h.items = new List<SidPlaced>();
                placed += h.items.Count;
                h.items.Clear();
                h.seeded = false;           // the house gets its bed and wardrobe again when it next stands (Seed), then its TV
                h.furnished = h.mat = false;
            }
            if (s.houses != null) foreach (var h in s.houses) Empty(h);
            Empty(s.unplacedHome);          // a home still waiting for its lot (a player who started in someone else's town)
            if (s.home != null) { placed += s.home.Count; s.home.Clear(); }     // the retired starter cottage's list
            if (s.inventory != null)
                for (int i = s.inventory.Count - 1; i >= 0; i--)
                {
                    var stock = s.inventory[i];
                    if (stock == null || !IsHouseFurniture(stock.id)) continue;
                    bagged += Mathf.Max(0, stock.count);
                    s.inventory.RemoveAt(i);
                }
            // the cozy rating counts what is added to the home a house comes with: that home is the new one now
            if (s.flags != null) s.flags.RemoveAll(f => f != null && f.StartsWith("cozybase:"));
            s.homeReset = Version;
            LastPlaced = placed; LastBagged = bagged;
            Debug.Log("home reset (SH-088): " + placed + " placed pieces and " + bagged + " pieces in the bag removed; the home starts again with its bed, wardrobe, TV and chore board");
            if (placed + bagged > 0)
                SidHousing.Note("Homes have a fresh start: yours is back to its bed, wardrobe, TV and chore board, and your furniture bag is empty. Find new furniture at the Department Store.", SidUI.Sea);
            return true;
        }
    }
}
