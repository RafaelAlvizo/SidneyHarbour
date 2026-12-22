namespace SidneyHarbor.Game
{
    /// <summary>Washing up at your own sink or from the kitchen.  SH-068 retired the old five-plate scrub (players found it
    /// slow and samey): the sink now opens the household Washing Dishes game straight away, the same one as on the chore
    /// board (a plate, a cup and a glass: scrub, one click to rinse, into the rack).  When dishes are on today's chore
    /// list, finishing here ticks them off and pays the coins.</summary>
    public static class SidDishes
    {
        public static void Open()
        {
            if (SidHouseSecurity.Gate(SidHouseAction.Chores, Open)) return;
            SidChoreBoard.OpenChore("washingDishes", "Kitchen");
        }
    }
}
