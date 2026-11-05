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
                    SidWindows.Confirm("Harbour Homes Realty",
                        "\"Welcome in! This week's listings: a big corner lot on Bevan Avenue, a loft above Beacon Avenue with a roof garden, " +
                        "and a little blue boathouse at the marina. Bigger homes and renovations are coming to Sidney soon. Take a brochure?\"",
                        "Take a brochure", () => { SidAudio.Play("pickup", 0.5f); SidHUD.I?.Toast("You took a glossy brochure. Dream big!", SidUI.Sage, 3); });
                    break;
                case "dealership":
                    SidWindows.Confirm("Saanich Motors",
                        "\"Have a look around! The mint coupé and the butter-yellow wagon just came in. " +
                        "Your own car is parked on Bevan Avenue, and a test drive of the new models is coming soon.\"",
                        "Grab a keyring", () => { SidAudio.Play("pickup", 0.5f); SidHUD.I?.Toast("A little Saanich Motors keyring. Cute!", SidUI.Sage, 3); });
                    break;
            }
        }
    }
}
