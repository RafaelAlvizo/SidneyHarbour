using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The home garden's windows: choosing what to plant in a bed or tree spot (from the seeds, bulbs and saplings
    /// in your bag), looking after a rose bush or a fruit tree, and the garden plan by the patio (how the garden is doing,
    /// trimming the hedges, the rain barrel, and - for the owner - growing the garden).</summary>
    public static class SidGardenWindow
    {
        static GameObject open;
        public static bool IsOpen => open;

        static RectTransform Window(string title, float w, float h, string sub)
        {
            var body = SidUI.Modal(title, out open, w, h, sub, SidWindows.CloseTop);
            SidWindows.Track(open);
            SidAudio.Play("ui_open", 0.5f, true);
            return body;
        }

        /// <summary>What to plant here: every seed packet, bulb or sapling you carry that suits the spot.</summary>
        public static void Seeds(SidHomeGarden.Garden g, SidGardenRules.Spot spot)
        {
            var why = SidHomeGarden.Refusal(g, SidGardenRules.Act.Plant);
            if (why != null) { SidHUD.I?.Toast(why, SidUI.Coral, 4); return; }
            var s = SidSave.State;
            var mine = SidGardenRules.Crops.Where(c => c.Tree == spot.tree && s.Count(c.seed) > 0).ToList();
            if (mine.Count == 0)
            {
                SidHUD.I?.Toast(spot.tree ? "You have no saplings. Fresh Market sells apple and pear saplings."
                    : "You have no seeds. Seaside Florist sells flower seeds and bulbs; Fresh Market sells vegetable seeds.", SidUI.Coral, 5);
                return;
            }
            var body = Window(spot.tree ? "Plant a fruit tree" : "Plant this bed", 900, 300 + 104 * Mathf.CeilToInt(mine.Count / 2f), "Choose from what's in your bag");
            var grid = SidUI.Grid(body, new Vector2(390, 92), new Vector2(18, 12), 2);
            grid.Place(Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            foreach (var c in mine)
            {
                var crop = c;
                string line = crop.name + "  ×" + s.Count(crop.seed) + "\n<size=18>" + (crop.Tree ? "Fruits from night " : "Ready in ") + crop.nights + (crop.Tree ? "" : " nights")
                    + (crop.Perennial ? ", then again every " + crop.regrow + " nights" : "") + "</size>";
                var b = SidUI.Button(grid, line, () => { SidWindows.CloseTop(); SidHomeGarden.Act(g, SidGardenRules.Act.Plant, spot.id, crop.seed); }, SidUI.Style.Secondary, 22, 390, 92);
                var t = b.GetComponentInChildren<Text>(); if (t) { t.supportRichText = true; t.alignment = TextAnchor.MiddleLeft; t.rectTransform.offsetMin = new Vector2(96, t.rectTransform.offsetMin.y); }
                var ic = SidUI.Icon(b.transform, SidUI.ItemIcon(crop.seed), Color.white, 64);
                ((RectTransform)ic.transform).At(new Vector2(0, 0.5f), new Vector2(50, 0), new Vector2(64, 64));
            }
        }

        /// <summary>A rose bush or a fruit tree that has nothing to do just now: how it's getting on, and digging it up.</summary>
        public static void Tend(SidHomeGarden.Garden g, SidGardenRules.Spot spot, SidGardenPlant p)
        {
            var c = SidGardenRules.Get(p.crop); if (c == null) return;
            var body = Window(c.name, 820, 470, null);
            var col = SidUI.VStack(body, 14); col.Fill();
            string state = p.growth < c.nights ? "Growing: night " + p.growth + " of " + c.nights + "." : "Grown. " + (c.Tree ? "Fruit" : "Flowers") + " again in " + Mathf.Max(1, c.nights - p.growth) + " night(s).";
            if (p.growth >= c.nights && !SidGardenRules.Ready(p)) state = "Grown, and getting ready to " + (c.Tree ? "fruit" : "flower") + " again.";
            SidUI.Label(col, state + (p.harvests > 0 ? "  Picked " + p.harvests + " time" + (p.harvests == 1 ? "" : "s") + " so far." : ""), 25, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft).rectTransform.Size(0, 76);
            SidUI.Label(col, p.watered || SidHomeGarden.Raining ? "It has had its water today." : "It would like some water today.", 24, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft).rectTransform.Size(0, 40);
            if (c.kind == SidGardenRules.Kind.Bush) SidUI.Label(col, "Trim it every few nights once it has grown, or it stops flowering.", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft).rectTransform.Size(0, 40);
            var row = SidUI.HStack(col, 16, 0, TextAnchor.MiddleRight); row.Size(0, 70);
            SidUI.Button(row, "Dig it up", () =>
            {
                SidWindows.CloseTop();
                SidWindows.Confirm("Dig up the " + c.name.ToLowerInvariant() + "?", "It won't come back, and the spot will be free to plant again.", "Dig it up",
                    () => SidHomeGarden.Act(g, SidGardenRules.Act.DigUp, spot.id, ""));
            }, SidUI.Style.Secondary, 24, 220, 62);
            if (c.kind == SidGardenRules.Kind.Bush && p.untrimmed > 0 && p.growth >= c.nights)
                SidUI.Button(row, "Trim it", () => { SidWindows.CloseTop(); SidHomeGarden.Act(g, SidGardenRules.Act.Trim, spot.id, ""); }, SidUI.Style.Secondary, 24, 180, 62);
            if (!p.watered && !SidHomeGarden.Raining)
                SidUI.Button(row, "Water it", () => { SidWindows.CloseTop(); SidHomeGarden.Act(g, SidGardenRules.Act.Water, spot.id, ""); }, SidUI.Style.Primary, 24, 200, 62);
            SidUI.Button(row, "Close", SidWindows.CloseTop, SidUI.Style.Ghost, 24, 160, 62);
        }

        /// <summary>The garden plan sign: the garden at a glance, the hedges, the rain barrel and (yours) the next expansion.</summary>
        public static void Plan(SidHomeGarden.Garden g)
        {
            var d = g.data; var L = SidGardenRules.At(d.level);
            var planted = d.plants.Where(p => SidGardenRules.Get(p.crop) != null).ToList();
            int beds = SidGardenRules.BedCount(d.level), trees = SidGardenRules.TreeCount(d.level);
            int bedsUsed = planted.Count(p => !SidGardenRules.Get(p.crop).Tree), treesUsed = planted.Count - bedsUsed;
            int ready = planted.Count(SidGardenRules.Ready), thirsty = planted.Count(p => SidGardenRules.Thirsty(p, SidHomeGarden.Raining)), weedy = d.plants.Count(p => p.weeds > 0);
            var body = Window(g.Label, 1000, 760, L.name + "  ·  " + L.w + " × " + L.d + " m");
            var col = SidUI.VStack(body, 12); col.Fill();
            void Line(string text, int size = 25) { var l = SidUI.Label(col, text, size, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft); l.supportRichText = true; l.rectTransform.Size(0, size + 16); }
            Line("<b>Beds</b>  " + bedsUsed + " of " + beds + " planted    <b>Fruit trees</b>  " + treesUsed + " of " + trees);
            Line("<b>Ready to pick</b>  " + ready + "    <b>Thirsty</b>  " + thirsty + "    <b>Weedy beds</b>  " + weedy);
            Line("<b>Hedges</b>  " + (SidGardenRules.HedgesOvergrown(d) ? "shaggy: they want a trim" : d.hedge >= 2 ? "growing out a little" : "neatly clipped") + "    <b>Picked so far</b>  " + d.harvested);
            Line(g.own ? "Passers-by see a small version of this garden in your yard, inside its little hedge."
                : "This is " + g.ownerName + "'s garden. What you may do here follows their house settings.", 21);
            var row = SidUI.HStack(col, 14, 0, TextAnchor.MiddleLeft); row.Size(0, 72);
            if (d.hedge >= 2)
                SidUI.Button(row, "Trim the hedges", () => { SidWindows.CloseTop(); SidHomeGarden.Act(g, SidGardenRules.Act.TrimHedges, 0, ""); }, SidUI.Style.Secondary, 23, 270, 64);
            if (d.level >= SidGardenRules.RainBarrelLevel)
                SidUI.Button(row, "Water from the rain barrel", () => { SidWindows.CloseTop(); SidHomeGarden.Act(g, SidGardenRules.Act.WaterAll, 0, ""); }, SidUI.Style.Secondary, 23, 360, 64);
            else Line("A rain barrel (water everything at once) comes with the " + SidGardenRules.Levels[SidGardenRules.RainBarrelLevel].name + ".", 20);
            if (g.own)
            {
                if (d.level < SidGardenRules.MaxLevel)
                {
                    var next = SidGardenRules.Levels[d.level + 1];
                    Line("<b>Grow your garden</b>  " + next.name + ": " + next.w + " × " + next.d + " m, " + SidGardenRules.BedCount(d.level + 1) + " beds and "
                        + SidGardenRules.TreeCount(d.level + 1) + " tree spots" + (d.level + 1 == SidGardenRules.RainBarrelLevel ? ", and a rain barrel" : "") + ". Only the garden behind your door grows; your lot stays as it is.", 21);
                    var row2 = SidUI.HStack(col, 14, 0, TextAnchor.MiddleLeft); row2.Size(0, 72);
                    var b = SidUI.Button(row2, "Expand  ·  " + next.price + " coins", () =>
                    {
                        SidWindows.CloseTop();
                        SidWindows.Confirm("Expand your garden?", "Your garden becomes " + ("AEIOU".IndexOf(next.name[0]) >= 0 ? "an " : "a ") + next.name + " (" + next.w + " × " + next.d + " m) for " + next.price + " coins. Everything planted stays where it is.",
                            "Expand", () => SidHomeGarden.Act(g, SidGardenRules.Act.Expand, 0, ""));
                    }, SidUI.Style.Primary, 24, 340, 64);
                    b.interactable = SidSave.State.coins >= next.price;
                }
                else Line("<b>Your garden is as big as it gets.</b> Lovely.", 22);
            }
            var end = SidUI.HStack(col, 14, 0, TextAnchor.MiddleRight); end.Size(0, 70);
            SidUI.Button(end, "Close", SidWindows.CloseTop, SidUI.Style.Ghost, 24, 180, 62);
        }
    }
}
