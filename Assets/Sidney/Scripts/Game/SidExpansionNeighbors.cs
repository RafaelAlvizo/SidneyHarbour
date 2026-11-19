using System.Collections.Generic;

namespace SidneyHarbor.Game
{
    public static class SidExpansionNeighbors
    {
        public static readonly string[] Ids = { "poppy", "hazel", "finn", "cedar" };
        public static IEnumerable<SidPerson> Create()
        {
            yield return Neighbor("poppy", "Poppy Bennett", "Cafe regular and coffee enthusiast", "cafe",
                new[] { "coffee", "scone" }, new[] { "tea", "bouquet" },
                "Rain on the cafe windows, a warm mug... this might be my favourite weather.");
            yield return Neighbor("hazel", "Hazel Green", "Neighbourhood gardener", "park",
                new[] { "sweetpea", "dahlia" }, new[] { "tea", "tomato" },
                "That rain will save me a trip with the watering can.");
            yield return Neighbor("finn", "Finn Brooks", "Young harbour explorer", "wharf",
                new[] { "fish_herring", "fish_salmon" }, new[] { "bread", "scone" },
                "I'll wait for the rain to ease before I go back to the water.");
            yield return Neighbor("cedar", "Cedar Wells", "Craftsman and repair enthusiast", "beacon",
                new[] { "quilt", "coffee" }, new[] { "tea", "bread" },
                "Perfect weather for a little work indoors. I'll let the paint dry another day.");
        }
        static SidPerson Neighbor(string id, string name, string role, string spot, string[] loves, string[] likes, string rain)
        {
            var schedule = new[] { new SidSlot(6, Act.Home, "home"), new SidSlot(7.5f, Act.Wander, spot),
                new SidSlot(12, Act.Sit, "cafe"), new SidSlot(14, id == "finn" ? Act.Fish : Act.Wander, id == "finn" ? "pier" : spot),
                new SidSlot(17, Act.Wander, "promenade"), new SidSlot(20, Act.Home, "home") };
            return new SidPerson { id=id, name=name, first=name.Split(' ')[0], role=role,
                loves=loves, likes=likes, dislikes=new string[0], day=schedule,
                weekend=new[] { new SidSlot(7, Act.Home, "home"), new SidSlot(9, Act.Wander, "market"), new SidSlot(12, Act.Sit, "bandshell"), new SidSlot(15, Act.Wander, spot), new SidSlot(20, Act.Home, "home") },
                morning=new[] { "Good morning! It's lovely to see a familiar face." }, evening=new[] { "One more little walk before I head home." }, rain=new[] { rain }, };
        }
    }
}
