using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The home garden's windows: choosing what to plant in a planter (from the seeds, bulbs and saplings in your
    /// bag), and looking after a rose bush or a fruit tree.</summary>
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
        public static void Seeds(SidHomeGarden.Garden g, string uid, SidGardenRules.Planter spot)
        {
            var why = SidHomeGarden.Refusal(g, SidGardenRules.Act.Plant);
            if (why != null) { SidHUD.I?.Toast(why, SidUI.Coral, 4); return; }
            var s = SidSave.State;
            var mine = SidGardenRules.Crops.Where(c => c.Tree == spot.tree && s.Count(c.seed) > 0).ToList();
            if (mine.Count == 0)
            {
                SidHUD.I?.Toast(spot.tree ? "You have no saplings for this fruit tree plot. Fresh Market sells apple and pear saplings."
                    : "You have no seeds. Seaside Florist sells flower seeds and bulbs; Fresh Market sells vegetable seeds.", SidUI.Coral, 5);
                return;
            }
            var body = Window(spot.tree ? "Plant a fruit tree" : "Plant your " + spot.name.ToLowerInvariant(), 900, 300 + 104 * Mathf.CeilToInt(mine.Count / 2f), "Choose from what's in your bag");
            var grid = SidUI.Grid(body, new Vector2(390, 92), new Vector2(18, 12), 2);
            grid.Place(Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            foreach (var c in mine)
            {
                var crop = c;
                string line = crop.name + "  ×" + s.Count(crop.seed) + "\n<size=18>" + (crop.Tree ? "Fruits from night " : "Ready in ") + crop.nights + (crop.Tree ? "" : " nights")
                    + (crop.Perennial ? ", then again every " + crop.regrow + " nights" : "") + "</size>";
                var b = SidUI.Button(grid, line, () => { SidWindows.CloseTop(); SidHomeGarden.Act(g, SidGardenRules.Act.Plant, uid, crop.seed); }, SidUI.Style.Secondary, 22, 390, 92);
                var t = b.GetComponentInChildren<Text>(); if (t) { t.supportRichText = true; t.alignment = TextAnchor.MiddleLeft; t.rectTransform.offsetMin = new Vector2(96, t.rectTransform.offsetMin.y); }
                var ic = SidUI.Icon(b.transform, SidUI.ItemIcon(crop.seed), Color.white, 64);
                ((RectTransform)ic.transform).At(new Vector2(0, 0.5f), new Vector2(50, 0), new Vector2(64, 64));
            }
        }

        /// <summary>A rose bush or a fruit tree that has nothing to do just now: how it's getting on, and digging it up.</summary>
        public static void Tend(SidHomeGarden.Garden g, string uid, SidGardenPlant p)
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
                    () => SidHomeGarden.Act(g, SidGardenRules.Act.DigUp, uid, ""));
            }, SidUI.Style.Secondary, 24, 220, 62);
            if (c.kind == SidGardenRules.Kind.Bush && p.untrimmed > 0 && p.growth >= c.nights)
                SidUI.Button(row, "Trim it", () => { SidWindows.CloseTop(); SidHomeGarden.Act(g, SidGardenRules.Act.Trim, uid, ""); }, SidUI.Style.Secondary, 24, 180, 62);
            if (!p.watered && !SidHomeGarden.Raining)
                SidUI.Button(row, "Water it", () => { SidWindows.CloseTop(); SidHomeGarden.Act(g, SidGardenRules.Act.Water, uid, ""); }, SidUI.Style.Primary, 24, 200, 62);
            SidUI.Button(row, "Close", SidWindows.CloseTop, SidUI.Style.Ghost, 24, 160, 62);
        }
    }
}
