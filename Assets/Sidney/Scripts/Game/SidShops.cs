using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The shops behind a door (v0.9): the Restaurant &amp; Bar (which replaced Golden Lantern Kitchen), Harbour
    /// Homes Realty and Saanich Motors.  They have their own staff inside, so they're always open.</summary>
    public static class SidShops
    {
        public static bool Special(string id) => id == "restaurant" || id == "realestate" || id == "dealership";

        static readonly string[] Fortunes = {
            "A quiet harbour brings a calm heart.", "Someone in town is about to give you a gift.", "Your next quilt will be your best yet.",
            "Good things come to those who fish patiently.", "A new friend waits on a park bench.", "Today is a good day for a stroll by the sea." };

        public static void Open(string id)
        {
            var s = SidSave.State;
            switch (id)
            {
                case "restaurant":
                    SidWindows.Shop("restaurant", null);
                    if (s.Count("fortune") > 0 && Random.value < 0.3f) SidHUD.I?.Toast("A fortune cookie from the old Golden Lantern: \"" + Fortunes[Random.Range(0, Fortunes.Length)] + "\"", SidUI.Gold, 5);
                    break;
                case "realestate":
                    Realty();
                    break;
                case "dealership":
                    SidWindows.Confirm("Saanich Motors",
                        "\"Have a look around! The mint coupé and the butter-yellow wagon just came in. " +
                        "Your own car is parked on Bevan Avenue, and a test drive of the new models is coming soon.\"",
                        "Grab a keyring", () => { SidAudio.Play("pickup", 0.5f); SidHUD.I?.Toast("A little Saanich Motors keyring. Cute!", SidUI.Sage, 3); });
                    break;
            }
        }

        const string Realtor = "Harbour Homes Realty";

        /// <summary>Harbour Homes Realty sells the houses the Harbour Office offers (SidHouseOffers): with a house of your
        /// own, any of them can go up on your lot instead (SidHousingClaim.OpenRenovation, you pay the difference); before
        /// your first home they show you the free lots.  In an online town a different house is bought in the lot chooser
        /// (SidHousingClaim: "Buy and build here").</summary>
        public static void Realty()
        {
            var hs = SidHousing.I; var s = SidSave.State;
            if (!hs || !hs.Ready || s == null)
            {
                Brochure("\"Welcome in! Our new listings are on their way. Take a brochure while you wait?\"");
                return;
            }
            if (hs.Online)
            {
                Brochure(hs.Choosing ? "\"Welcome to town! Pick any green lot and " + SidPov.Text("click its prompt", "press E") + ": bring your own house along, or buy any house on our list for that lot.\""
                    : "\"Lovely to see a visitor! Your house came along with you. For a different one, choose it when you pick your lot in the next town you visit, or come and see us in your own town.\"");
                return;
            }
            if (hs.Owned == null)
            {
                var lot = SidPlayer.I ? hs.NearestFreePlot(SidPlayer.I.transform.position) : null;
                if (lot == null || hs.ChooserTypes(lot).Count == 0) { Brochure("\"Welcome in! Every lot in town has a family on it right now. Take a brochure?\""); return; }
                SidWindows.Confirm(Realtor, "\"Welcome in! You don't have a home yet: the town's welcome deed covers your first cottage. Shall we show you the free lots? Use the arrows to browse them all.\"",
                    "Show me the lots", () => SidHousingClaim.Open(hs, lot));
                return;
            }
            if (hs.Mine == null || !hs.CanRenovate) { Brochure("\"Welcome in! Come back when your house is finished and we'll talk about something bigger.\""); return; }
            var own = hs.Type(hs.Owned.type);
            SidWindows.Confirm(Realtor,
                "\"Welcome back! Ready for a change? Any house on our list can go up on your lot at " + hs.Mine.plot.label + ". Your furniture comes along, and your "
                + (own != null ? own.label : "house") + " is part-exchanged, so you only pay the difference.\"\n\nYou have " + s.coins.ToString("N0") + " coins.",
                "See the houses", () => { if (!SidHousingClaim.OpenRenovation(hs)) SidHUD.I?.Toast("No other house fits your lot right now.", SidUI.Coral, 4); });
        }

        static void Brochure(string text) =>
            SidWindows.Confirm(Realtor, text, "Take a brochure", () => { SidAudio.Play("pickup", 0.5f); SidHUD.I?.Toast("You took a glossy brochure. Dream big!", SidUI.Sage, 3); });
    }
}
