using System.Collections.Generic;
using System.Linq;

namespace SidneyHarbor.Game
{
    public enum Act { Work, Wander, Sit, Home, Stand, Garden, Paint, Fish }

    public class SidSlot { public float from; public Act act; public string spot; public SidSlot(float f, Act a, string s) { from = f; act = a; spot = s; } }

    public class SidPerson
    {
        public string id, name, first, role, shop, greetingTitle;
        public string[] loves, likes, dislikes;
        public SidSlot[] day, weekend;
        public string[] morning, evening, rain;
    }

    /// <summary>The neighbours of Sidney: who they are, where they spend their day and what they say.</summary>
    public static class SidCast
    {
        public static readonly List<SidPerson> People = new List<SidPerson>
        {
            new SidPerson {
                id = "maggie", name = "Margaret Holloway", first = "Maggie", role = "Owner of Needle & Thread", shop = "supplies",
                loves = new[] { "quilt", "tea", "sweetpea" }, likes = new[] { "scone", "fabric_rose", "bouquet" }, dislikes = new[] { "fish_herring" },
                day = new[] { new SidSlot(6, Act.Home, "home"), new SidSlot(8.5f, Act.Work, "shop:supplies"), new SidSlot(12.5f, Act.Sit, "bench:park"), new SidSlot(13.5f, Act.Work, "shop:supplies"), new SidSlot(18, Act.Wander, "promenade"), new SidSlot(19.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(6, Act.Home, "home"), new SidSlot(10, Act.Sit, "bench:park"), new SidSlot(12, Act.Work, "shop:supplies"), new SidSlot(16, Act.Wander, "promenade"), new SidSlot(19, Act.Home, "home") },
                morning = new[] { "Early bird! Kettle's just boiled if you'd like a cup.", "Good morning, dear. The light's lovely for colour-matching this time of day." },
                evening = new[] { "My eyes aren't what they were for evening sewing. Bed by nine, that's my rule.", "Off home soon. These old knees like their slippers." },
                rain = new[] { "Proper quilting weather, this. Nothing better than rain on the roof and a lap full of patchwork." },
            },

            new SidPerson {
                id = "rosa", name = "Rosa Delgado", first = "Rosa", role = "Baker at Morning Tide Coffee House", shop = "cafe",
                loves = new[] { "tomato", "dahlia" }, likes = new[] { "lettuce", "bouquet", "fish_salmon" }, dislikes = new[] { "crab" },
                day = new[] { new SidSlot(5.5f, Act.Work, "shop:cafe"), new SidSlot(15, Act.Wander, "park"), new SidSlot(16.5f, Act.Sit, "bench:wharf"), new SidSlot(18, Act.Home, "home") },
                weekend = new[] { new SidSlot(6.5f, Act.Work, "shop:cafe"), new SidSlot(13, Act.Wander, "market"), new SidSlot(15, Act.Sit, "bandshell"), new SidSlot(19, Act.Home, "home") },
                morning = new[] { "Smell that? Cinnamon buns, ten minutes. Stay close.", "Morning! I've been up since five, so if I'm floury, that's why." },
                evening = new[] { "My feet are singing. Bakers' hours are no joke, mija." },
                rain = new[] { "Rainy days are good for bread. Everybody wants something warm to hold." },
            },

            new SidPerson {
                id = "evelyn", name = "Evelyn Park", first = "Evelyn", role = "Florist at Seaside Florist", shop = "flowers",
                loves = new[] { "dahlia", "sweetpea" }, likes = new[] { "tea", "furn_vase_flowers", "quilt" }, dislikes = new[] { "fish_lingcod" },
                day = new[] { new SidSlot(6, Act.Garden, "garden"), new SidSlot(9, Act.Work, "shop:flowers"), new SidSlot(17, Act.Wander, "park"), new SidSlot(19, Act.Home, "home") },
                weekend = new[] { new SidSlot(7, Act.Wander, "market"), new SidSlot(10, Act.Work, "shop:flowers"), new SidSlot(15, Act.Wander, "cove"), new SidSlot(18.5f, Act.Home, "home") },
                morning = new[] { "I've already been out to the garden. The dew was perfect.", "Good morning. The lilies came in from the Fraser Valley — have a smell." },
                evening = new[] { "The evening light makes everything look like a painting. June should be out with her easel." },
                rain = new[] { "The garden is drinking it all up. I'll forgive the weather this once." },
            },

            new SidPerson {
                id = "nora", name = "Nora Whitfield", first = "Nora", role = "Community organiser", shop = null,
                loves = new[] { "picnic", "quilt", "bouquet" }, likes = new[] { "coffee", "scone", "tomato" }, dislikes = new[] { "crab" },
                day = new[] { new SidSlot(7, Act.Wander, "promenade"), new SidSlot(9, Act.Stand, "board"), new SidSlot(12, Act.Sit, "bandshell"), new SidSlot(14, Act.Wander, "park"), new SidSlot(17, Act.Stand, "board"), new SidSlot(19.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(8, Act.Wander, "market"), new SidSlot(11, Act.Sit, "bandshell"), new SidSlot(15, Act.Wander, "park"), new SidSlot(19, Act.Home, "home") },
                morning = new[] { "Morning! I'm on my third coffee and it's not even nine. Productive day ahead!", "Have you seen the board today? Bea pinned up something new." },
                evening = new[] { "Sunsets on the promenade are mandatory, you know. Town bylaw. (Not really. But they should be.)" },
                rain = new[] { "A bit of rain never cancelled anything in Sidney. We just bring bigger umbrellas." },
            },

            new SidPerson {
                id = "hal", name = "Harold Brennan", first = "Hal", role = "Retired fisherman", shop = "fishmarket",
                loves = new[] { "fish_lingcod", "fish_salmon", "coffee" }, likes = new[] { "bread", "fish_rockfish", "scone" }, dislikes = new[] { "bouquet" },
                day = new[] { new SidSlot(5, Act.Fish, "pier"), new SidSlot(10, Act.Work, "shop:fishmarket"), new SidSlot(14, Act.Sit, "bench:wharf"), new SidSlot(17, Act.Fish, "wharf"), new SidSlot(20, Act.Home, "home") },
                weekend = new[] { new SidSlot(5, Act.Fish, "pier"), new SidSlot(12, Act.Sit, "bench:wharf"), new SidSlot(16, Act.Wander, "marina"), new SidSlot(20, Act.Home, "home") },
                morning = new[] { "Tide's turning. Good time to be on the pier.", "Morning. Coffee? No? Suit yourself." },
                evening = new[] { "Water's like glass tonight. That's when the big ones come up." },
                rain = new[] { "Rain's just the sky fishing for a change." },
            },

            new SidPerson {
                id = "daniel", name = "Daniel Okafor", first = "Daniel", role = "Bookseller at Sidney Booktown", shop = "books",
                loves = new[] { "tea", "furn_lantern" }, likes = new[] { "coffee", "scone", "quilt" }, dislikes = new[] { "fish_herring" },
                day = new[] { new SidSlot(7, Act.Sit, "cafe"), new SidSlot(9.5f, Act.Work, "shop:books"), new SidSlot(18, Act.Wander, "promenade"), new SidSlot(20, Act.Home, "home") },
                weekend = new[] { new SidSlot(8, Act.Wander, "park"), new SidSlot(10, Act.Work, "shop:books"), new SidSlot(17, Act.Sit, "bench:park"), new SidSlot(20, Act.Home, "home") },
                morning = new[] { "Morning. I've just put the new arrivals out — come have a browse." },
                evening = new[] { "Closing up. One more chapter at home, then bed. Well. Three more chapters." },
                rain = new[] { "Rain is very good for business. Everyone wants a book." },
            },

            new SidPerson {
                id = "june", name = "June Tanaka", first = "June", role = "Watercolour painter", shop = null,
                loves = new[] { "dahlia", "tea", "furn_wall_art" }, likes = new[] { "sweetpea", "bouquet", "fish_salmon" }, dislikes = new[] { "bread" },
                day = new[] { new SidSlot(7, Act.Paint, "cove"), new SidSlot(11, Act.Sit, "cafe"), new SidSlot(13, Act.Paint, "park"), new SidSlot(17.5f, Act.Paint, "wharf"), new SidSlot(20, Act.Home, "home") },
                weekend = new[] { new SidSlot(8, Act.Paint, "marina"), new SidSlot(12, Act.Wander, "market"), new SidSlot(15, Act.Paint, "cove"), new SidSlot(19.5f, Act.Home, "home") },
                morning = new[] { "Morning light! Everything has edges. Hurry, before it softens." },
                evening = new[] { "Golden hour. Don't talk, just look. Isn't it something?" },
                rain = new[] { "Rain makes the most beautiful greys. Did you know there are hundreds of greys?" },
            },

            new SidPerson {
                id = "bea", name = "Beatrice Lindqvist", first = "Bea", role = "Postmistress", shop = null,
                loves = new[] { "scone", "quilt", "sweetpea" }, likes = new[] { "tea", "bread", "bouquet" }, dislikes = new[] { "fish_sole" },
                day = new[] { new SidSlot(7, Act.Stand, "board"), new SidSlot(12, Act.Sit, "bench:plaza"), new SidSlot(13, Act.Wander, "beacon"), new SidSlot(17, Act.Sit, "bench:park"), new SidSlot(18.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(8, Act.Sit, "cafe"), new SidSlot(10, Act.Wander, "beacon"), new SidSlot(14, Act.Sit, "bandshell"), new SidSlot(18, Act.Home, "home") },
                morning = new[] { "Post's sorted! The early bird gets the gossip, dear." },
                evening = new[] { "Is it that time already? Where do the days go?" },
                rain = new[] { "Neither rain nor sleet. That's the motto. Still, I'll take the umbrella." },
            },

            new SidPerson {
                id = "priya", name = "Priya Sharma", first = "Priya", role = "Furniture restorer", shop = null,
                loves = new[] { "furn_plant_tall", "quilt" }, likes = new[] { "coffee", "tomato", "bouquet" }, dislikes = new[] { "fish_herring" },
                day = new[] { new SidSlot(7, Act.Wander, "promenade"), new SidSlot(9, Act.Wander, "beacon"), new SidSlot(18, Act.Wander, "beacon"), new SidSlot(19.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(8, Act.Wander, "marina"), new SidSlot(10, Act.Wander, "beacon"), new SidSlot(16, Act.Sit, "bench:park"), new SidSlot(19, Act.Home, "home") },
                morning = new[] { "Morning! New shipment of lamps came in. Lamps fix everything." },
                evening = new[] { "Closing up. My dog Biscuit will want his walk." },
                rain = new[] { "Rainy days are for rearranging furniture. Trust me." },
            },

            new SidPerson {
                id = "tom", name = "Tom Fletcher", first = "Tom", role = "Grocer at Fresh Market", shop = "market",
                loves = new[] { "tomato", "lettuce" }, likes = new[] { "bread", "coffee", "fish_rockfish" }, dislikes = new[] { "furn_wall_art" },
                day = new[] { new SidSlot(6, Act.Work, "shop:market"), new SidSlot(12, Act.Sit, "bench:beacon"), new SidSlot(13, Act.Work, "shop:market"), new SidSlot(18, Act.Wander, "promenade"), new SidSlot(19.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(6, Act.Work, "shop:market"), new SidSlot(14, Act.Wander, "park"), new SidSlot(19, Act.Home, "home") },
                morning = new[] { "Morning! Corn's sweet today. Don't ask me how I know." },
                evening = new[] { "Packing up the crates. Long day, good day." },
                rain = new[] { "Farmers love rain. Grocers tolerate it." },
            },

            new SidPerson {
                id = "grace", name = "Grace Mitchell", first = "Grace", role = "Dressmaker", shop = null,
                loves = new[] { "bouquet", "dahlia" }, likes = new[] { "tea", "quilt", "scone" }, dislikes = new[] { "crab" },
                day = new[] { new SidSlot(7.5f, Act.Sit, "cafe"), new SidSlot(10, Act.Wander, "beacon"), new SidSlot(17.5f, Act.Wander, "promenade"), new SidSlot(19.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(9, Act.Wander, "beacon"), new SidSlot(11, Act.Wander, "beacon"), new SidSlot(16, Act.Sit, "bandshell"), new SidSlot(19, Act.Home, "home") },
                morning = new[] { "Good morning, darling. You look well-rested. Or is it the light?" },
                evening = new[] { "Evening walks are my secret to everything." },
                rain = new[] { "Rain is an excuse for a good coat. I own eleven." },
            },

            new SidPerson {
                id = "walter", name = "Walter Ames", first = "Walter", role = "Beacon Park regular", shop = null,
                loves = new[] { "bread", "coffee" }, likes = new[] { "scone", "fish_herring", "tea" }, dislikes = new[] { "seeds_tomato" },
                day = new[] { new SidSlot(7, Act.Wander, "promenade"), new SidSlot(9, Act.Sit, "bench:park"), new SidSlot(12, Act.Sit, "cafe"), new SidSlot(14, Act.Sit, "bench:park"), new SidSlot(17, Act.Wander, "park"), new SidSlot(18.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(8, Act.Sit, "bench:park"), new SidSlot(12, Act.Sit, "bandshell"), new SidSlot(17, Act.Home, "home") },
                morning = new[] { "Good morning, young one. Everyone is young to me." },
                evening = new[] { "I'll see the sunset and then head home. It's a daily appointment." },
                rain = new[] { "I like the rain. It keeps the bench to myself." },
            },
        };

        static SidCast() { People.AddRange(SidExpansionNeighbors.Create()); }
        public static SidPerson Get(string id) => People.FirstOrDefault(p => p.id == id);
        public static SidPerson ForShop(string fn) => People.FirstOrDefault(p => p.shop == fn);
    }
}
