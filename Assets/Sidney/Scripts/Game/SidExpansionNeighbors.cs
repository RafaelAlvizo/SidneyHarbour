using System.Collections.Generic;

namespace SidneyHarbor.Game
{
    public static class SidExpansionNeighbors
    {
        public static readonly string[] Ids = { "poppy", "hazel", "finn", "cedar" };
        public static IEnumerable<SidPerson> Create()
        {
            yield return Neighbor("poppy", "Poppy Bennett", "Cafe regular and coffee enthusiast", "cafe",
                "Hi, I'm Poppy! I came for a cup of Rosa's coffee and ended up staying for the whole town. Come sit with me sometime!",
                new[] { "coffee", "scone" }, new[] { "tea", "bouquet" },
                new[] { "I practise little hearts in the milk foam. So far, most of them look like potatoes.", "Buddy knows exactly which cafe table drops the most crumbs.", "A walk along the water makes even an ordinary morning feel special." },
                "Rain on the cafe windows, a warm mug... this might be my favourite weather.");
            yield return Neighbor("hazel", "Hazel Green", "Neighbourhood gardener", "park",
                "Well hello, dear. Hazel Green. Yes, a gardener called Green! If you need a hand with your seedlings, I'm usually enjoying the park.",
                new[] { "sweetpea", "dahlia" }, new[] { "tea", "tomato" },
                new[] { "The trick with a garden is to visit it every day, even when there's nothing to do.", "I keep a little notebook of what blooms first each spring.", "A few flowers by the doorstep make a house feel like a welcome." },
                "That rain will save me a trip with the watering can.");
            yield return Neighbor("finn", "Finn Brooks", "Young harbour explorer", "wharf",
                "I'm Finn! Have you seen the little fishing boats? One day I'll know the name of every fish in this harbour.",
                new[] { "fish_herring", "fish_salmon" }, new[] { "bread", "scone" },
                new[] { "Hal says patience catches more fish than fancy tackle. I'm practising the patience part.", "I saw a seal beside a blue boat this morning! It looked like it was waiting for breakfast.", "The best treasure I've found is a shell shaped like a tiny ear." },
                "I'll wait for the rain to ease before I go back to the water.");
            yield return Neighbor("cedar", "Cedar Wells", "Craftsman and repair enthusiast", "beacon",
                "Cedar Wells. Good to meet you. I mend wobbly chairs, squeaky gates, and anything else that needs a second chance.",
                new[] { "quilt", "coffee" }, new[] { "tea", "bread" },
                new[] { "Every scratch in an old workbench has a story. Usually it's a story about me measuring badly.", "That little cottage has lovely bones. A fresh coat of paint will bring it to life.", "A good repair should make something useful for another twenty years." },
                "Perfect weather for a little work indoors. I'll let the paint dry another day.");
        }
        static SidPerson Neighbor(string id, string name, string role, string spot, string intro, string[] loves, string[] likes, string[] chat, string rain)
        {
            var schedule = new[] { new SidSlot(6, Act.Home, "home"), new SidSlot(7.5f, Act.Wander, spot),
                new SidSlot(12, Act.Sit, "cafe"), new SidSlot(14, id == "finn" ? Act.Fish : Act.Wander, id == "finn" ? "pier" : spot),
                new SidSlot(17, Act.Wander, "promenade"), new SidSlot(20, Act.Home, "home") };
            return new SidPerson { id=id, name=name, first=name.Split(' ')[0], role=role, intro=intro,
                loves=loves, likes=likes, dislikes=new string[0], day=schedule,
                weekend=new[] { new SidSlot(7, Act.Home, "home"), new SidSlot(9, Act.Wander, "market"), new SidSlot(12, Act.Sit, "bandshell"), new SidSlot(15, Act.Wander, spot), new SidSlot(20, Act.Home, "home") },
                chat=chat, morning=new[] { "Good morning! It's lovely to see a familiar face." }, evening=new[] { "One more little walk before I head home." }, rain=new[] { rain },
                hearts2=new[] { "I'm always glad when you stop for a chat." }, hearts5=new[] { "Sidney has begun to feel like home. You've been a big part of that." },
                hearts8=new[] { "Any day with a friend like you in it is a good day." } };
        }
    }
}
