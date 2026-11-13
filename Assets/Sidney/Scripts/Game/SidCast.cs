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
        public string[] chat, morning, evening, rain, hearts2, hearts5, hearts8;
        public string intro;
    }

    /// <summary>The neighbours of Sidney: who they are, where they spend their day and what they say.</summary>
    public static class SidCast
    {
        public static readonly List<SidPerson> People = new List<SidPerson>
        {
            new SidPerson {
                id = "maggie", name = "Margaret Holloway", first = "Maggie", role = "Owner of Needle & Thread", shop = "supplies",
                loves = new[] { "quilt", "tea", "sweetpea" }, likes = new[] { "scone", "fabric_rose", "bouquet" }, dislikes = new[] { "fish_herring" },
                intro = "Oh! A new face. I'm Maggie, I run Needle & Thread. If you can hold a needle, dear, you'll never be lonely in this town.",
                day = new[] { new SidSlot(6, Act.Home, "home"), new SidSlot(8.5f, Act.Work, "shop:supplies"), new SidSlot(12.5f, Act.Sit, "bench:park"), new SidSlot(13.5f, Act.Work, "shop:supplies"), new SidSlot(18, Act.Wander, "promenade"), new SidSlot(19.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(6, Act.Home, "home"), new SidSlot(10, Act.Sit, "bench:park"), new SidSlot(12, Act.Work, "shop:supplies"), new SidSlot(16, Act.Wander, "promenade"), new SidSlot(19, Act.Home, "home") },
                chat = new[] { "Forty years I've had this shop. The bolts change, but the people who come in looking for a little comfort never do.",
                               "A quilt is just a story you can sleep under. Choose fabrics that remind you of something.",
                               "Mind the sea-glass cotton — it sells out every June when the tourists come off the ferry.",
                               "My late husband Arthur used to say I could hear a dropped pin from across the street. He wasn't wrong.",
                               "If you see any of my silver thimbles about town, bring them back, would you? I lose them like other people lose umbrellas." },
                morning = new[] { "Early bird! Kettle's just boiled if you'd like a cup.", "Good morning, dear. The light's lovely for colour-matching this time of day." },
                evening = new[] { "My eyes aren't what they were for evening sewing. Bed by nine, that's my rule.", "Off home soon. These old knees like their slippers." },
                rain = new[] { "Proper quilting weather, this. Nothing better than rain on the roof and a lap full of patchwork." },
                hearts2 = new[] { "You've got a good eye, you know. Most people pick fabrics with their heads. You pick them with your heart." },
                hearts5 = new[] { "I made my first quilt for my daughter when she was born. She lives in Toronto now. I still send her one every Christmas." },
                hearts8 = new[] { "I've been thinking. When I retire... well, someone ought to keep this shop open. Someone who loves it. Just a thought, dear." } },

            new SidPerson {
                id = "rosa", name = "Rosa Delgado", first = "Rosa", role = "Baker at Morning Tide Coffee House", shop = "cafe",
                loves = new[] { "tomato", "dahlia" }, likes = new[] { "lettuce", "bouquet", "fish_salmon" }, dislikes = new[] { "crab" },
                intro = "¡Hola! Welcome to Morning Tide. I'm Rosa. First coffee is on the house — that's the rule for new neighbours.",
                day = new[] { new SidSlot(5.5f, Act.Work, "shop:cafe"), new SidSlot(15, Act.Wander, "park"), new SidSlot(16.5f, Act.Sit, "bench:wharf"), new SidSlot(18, Act.Home, "home") },
                weekend = new[] { new SidSlot(6.5f, Act.Work, "shop:cafe"), new SidSlot(13, Act.Wander, "market"), new SidSlot(15, Act.Sit, "bandshell"), new SidSlot(19, Act.Home, "home") },
                chat = new[] { "The secret to my scones is cold butter and warm hands. Okay, and a little orange zest. Don't tell anyone.",
                               "I came here from Oaxaca twenty years ago for one summer. One summer! Sidney has a way of keeping people.",
                               "My sourdough starter is older than my car. Her name is Doña Clara.",
                               "If you ever want to help behind the counter, I'll pay you in coffee and scones. And coins. Mostly coins." },
                morning = new[] { "Smell that? Cinnamon buns, ten minutes. Stay close.", "Morning! I've been up since five, so if I'm floury, that's why." },
                evening = new[] { "My feet are singing. Bakers' hours are no joke, mija." },
                rain = new[] { "Rainy days are good for bread. Everybody wants something warm to hold." },
                hearts2 = new[] { "You know, you're becoming one of my regulars. I've started making your order before you get to the counter." },
                hearts5 = new[] { "My mother had a little panadería in Oaxaca. Every morning I bake, I feel like she's standing next to me." },
                hearts8 = new[] { "I'm thinking of entering the Sidney Days baking contest. Would you... be my taste-tester? You're the only one I trust." } },

            new SidPerson {
                id = "evelyn", name = "Evelyn Park", first = "Evelyn", role = "Florist at Seaside Florist", shop = "flowers",
                loves = new[] { "dahlia", "sweetpea" }, likes = new[] { "tea", "furn_vase_flowers", "quilt" }, dislikes = new[] { "fish_lingcod" },
                intro = "Hello there. I'm Evelyn — Seaside Florist, just along here. You have the look of someone who notices flowers.",
                day = new[] { new SidSlot(6, Act.Garden, "garden"), new SidSlot(9, Act.Work, "shop:flowers"), new SidSlot(17, Act.Wander, "park"), new SidSlot(19, Act.Home, "home") },
                weekend = new[] { new SidSlot(7, Act.Wander, "market"), new SidSlot(10, Act.Work, "shop:flowers"), new SidSlot(15, Act.Wander, "cove"), new SidSlot(18.5f, Act.Home, "home") },
                chat = new[] { "Sweet peas want their feet cool and their faces in the sun. A lot like people, really.",
                               "The arbutus trees here peel their bark every summer. Shedding the old to make room for the new.",
                               "I arrange the flowers for every wedding in town. And most of the funerals. You learn a lot about love that way.",
                               "Grow a few dahlias, would you? The town needs more colour by September." },
                morning = new[] { "I've already been out to the garden. The dew was perfect.", "Good morning. The lilies came in from the Fraser Valley — have a smell." },
                evening = new[] { "The evening light makes everything look like a painting. June should be out with her easel." },
                rain = new[] { "The garden is drinking it all up. I'll forgive the weather this once." },
                hearts2 = new[] { "Here — I saved you a stem of sweet pea. It's not much. It made me think of you." },
                hearts5 = new[] { "My husband Joon proposed with a single peony. I've kept it pressed in a book for thirty-one years." },
                hearts8 = new[] { "You've made this town feel brighter, you know. Like a window box in May." } },

            new SidPerson {
                id = "nora", name = "Nora Whitfield", first = "Nora", role = "Community organiser", shop = null,
                loves = new[] { "picnic", "quilt", "bouquet" }, likes = new[] { "coffee", "scone", "tomato" }, dislikes = new[] { "crab" },
                intro = "You must be our new neighbour on Bevan! I'm Nora. I organise... well, everything, apparently. Welcome to Sidney!",
                day = new[] { new SidSlot(7, Act.Wander, "promenade"), new SidSlot(9, Act.Stand, "board"), new SidSlot(12, Act.Sit, "bandshell"), new SidSlot(14, Act.Wander, "park"), new SidSlot(17, Act.Stand, "board"), new SidSlot(19.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(8, Act.Wander, "market"), new SidSlot(11, Act.Sit, "bandshell"), new SidSlot(15, Act.Wander, "park"), new SidSlot(19, Act.Home, "home") },
                chat = new[] { "The noticeboard by the wharf is the heart of this town. Commissions, lost cats, poetry readings. Check it every morning!",
                               "We have a music night at the bandshell in the summer. Everyone brings a chair and something to share.",
                               "I moved here from Calgary after my divorce. Best decision I ever made. The sea fixes things.",
                               "If you ever feel lonely, just walk Beacon Avenue twice. You'll have three invitations by the second lap." },
                morning = new[] { "Morning! I'm on my third coffee and it's not even nine. Productive day ahead!", "Have you seen the board today? Bea pinned up something new." },
                evening = new[] { "Sunsets on the promenade are mandatory, you know. Town bylaw. (Not really. But they should be.)" },
                rain = new[] { "A bit of rain never cancelled anything in Sidney. We just bring bigger umbrellas." },
                hearts2 = new[] { "I'm so glad you moved here. Honestly. The town needed someone like you." },
                hearts5 = new[] { "Can I tell you something? I organise everything because I'm terrified of empty evenings. You've made them less empty." },
                hearts8 = new[] { "You're my best friend in Sidney. There. I said it. Now help me carry these chairs." } },

            new SidPerson {
                id = "hal", name = "Harold Brennan", first = "Hal", role = "Retired fisherman", shop = "fishmarket",
                loves = new[] { "fish_lingcod", "fish_salmon", "coffee" }, likes = new[] { "bread", "fish_rockfish", "scone" }, dislikes = new[] { "bouquet" },
                intro = "Hal Brennan. Fished these waters forty-two years. Now I mostly tell the young ones they're doing it wrong.",
                day = new[] { new SidSlot(5, Act.Fish, "pier"), new SidSlot(10, Act.Work, "shop:fishmarket"), new SidSlot(14, Act.Sit, "bench:wharf"), new SidSlot(17, Act.Fish, "wharf"), new SidSlot(20, Act.Home, "home") },
                weekend = new[] { new SidSlot(5, Act.Fish, "pier"), new SidSlot(12, Act.Sit, "bench:wharf"), new SidSlot(16, Act.Wander, "marina"), new SidSlot(20, Act.Home, "home") },
                chat = new[] { "Lingcod like the rocks off the end of the pier. Patience. That's the whole trick.",
                               "Saw an orca pod past Sidney Island last week. Never gets old.",
                               "My boat's called the Margaret B. After my mother, not Maggie. Though Maggie likes to think otherwise.",
                               "Herring used to come in so thick you could walk on 'em. Well. Nearly." },
                morning = new[] { "Tide's turning. Good time to be on the pier.", "Morning. Coffee? No? Suit yourself." },
                evening = new[] { "Water's like glass tonight. That's when the big ones come up." },
                rain = new[] { "Rain's just the sky fishing for a change." },
                hearts2 = new[] { "Here, take my old lure. Painted it myself. Brought me luck for thirty years." },
                hearts5 = new[] { "Lost my partner Ted to the sea in '89. I still say good morning to the water, every day." },
                hearts8 = new[] { "You're good company. Quiet. Not many people know how to just sit and watch the water." } },

            new SidPerson {
                id = "daniel", name = "Daniel Okafor", first = "Daniel", role = "Bookseller at Sidney Booktown", shop = "books",
                loves = new[] { "tea", "furn_lantern" }, likes = new[] { "coffee", "scone", "quilt" }, dislikes = new[] { "fish_herring" },
                intro = "Welcome to Sidney — Canada's only booktown! Daniel Okafor, Sidney Booktown. I'll find you the perfect book. It's a superpower.",
                day = new[] { new SidSlot(7, Act.Sit, "cafe"), new SidSlot(9.5f, Act.Work, "shop:books"), new SidSlot(18, Act.Wander, "promenade"), new SidSlot(20, Act.Home, "home") },
                weekend = new[] { new SidSlot(8, Act.Wander, "park"), new SidSlot(10, Act.Work, "shop:books"), new SidSlot(17, Act.Sit, "bench:park"), new SidSlot(20, Act.Home, "home") },
                chat = new[] { "There are more bookshops per person in Sidney than anywhere in Canada. Dangerous for my wallet.",
                               "I'm reading a history of the Saanich Peninsula. Did you know the WSÁNEĆ (Saanich) people have fished these waters for thousands of years?",
                               "My wife says I have too many books. I say she has too few bookshelves.",
                               "A good mystery and a rainy afternoon. That's my idea of a holiday." },
                morning = new[] { "Morning. I've just put the new arrivals out — come have a browse." },
                evening = new[] { "Closing up. One more chapter at home, then bed. Well. Three more chapters." },
                rain = new[] { "Rain is very good for business. Everyone wants a book." },
                hearts2 = new[] { "I put a book aside for you. Poetry. Mary Oliver. Trust me." },
                hearts5 = new[] { "I grew up in Lagos with my grandmother's bookshelf. Six books. I read each one twenty times. Now look at me." },
                hearts8 = new[] { "If I ever write my own book, I think you'll be in it. A kind character. The kind the reader roots for." } },

            new SidPerson {
                id = "june", name = "June Tanaka", first = "June", role = "Watercolour painter", shop = null,
                loves = new[] { "dahlia", "tea", "furn_wall_art" }, likes = new[] { "sweetpea", "bouquet", "fish_salmon" }, dislikes = new[] { "bread" },
                intro = "Oh, hello! Sorry, I was miles away — chasing the light on the water. June. I paint. Badly, but happily.",
                day = new[] { new SidSlot(7, Act.Paint, "cove"), new SidSlot(11, Act.Sit, "cafe"), new SidSlot(13, Act.Paint, "park"), new SidSlot(17.5f, Act.Paint, "wharf"), new SidSlot(20, Act.Home, "home") },
                weekend = new[] { new SidSlot(8, Act.Paint, "marina"), new SidSlot(12, Act.Wander, "market"), new SidSlot(15, Act.Paint, "cove"), new SidSlot(19.5f, Act.Home, "home") },
                chat = new[] { "Watercolour is the art of letting go. The water decides; you just suggest.",
                               "Mount Baker comes out maybe one day in three. When it does, everyone in town stops and stares. It's lovely.",
                               "I was an accountant for thirty years. Numbers all day. Now it's colours all day. I'm much better at colours.",
                               "The blue of the Haro Strait at four o'clock in October. I've been trying to paint it for six years." },
                morning = new[] { "Morning light! Everything has edges. Hurry, before it softens." },
                evening = new[] { "Golden hour. Don't talk, just look. Isn't it something?" },
                rain = new[] { "Rain makes the most beautiful greys. Did you know there are hundreds of greys?" },
                hearts2 = new[] { "I did a little sketch of you on the promenade last week. You didn't notice. Here — keep it." },
                hearts5 = new[] { "I never married. People used to pity me. But I have the sea and my paints and good friends. Like you." },
                hearts8 = new[] { "Would you sit for a portrait? A proper one. For the gallery show at the Mary Winspear Centre." } },

            new SidPerson {
                id = "bea", name = "Beatrice Lindqvist", first = "Bea", role = "Postmistress", shop = null,
                loves = new[] { "scone", "quilt", "sweetpea" }, likes = new[] { "tea", "bread", "bouquet" }, dislikes = new[] { "fish_sole" },
                intro = "Beatrice Lindqvist, postmistress. Thirty-eight years. I know everyone's address and most of their secrets. Don't worry, I'm discreet. Mostly.",
                day = new[] { new SidSlot(7, Act.Stand, "board"), new SidSlot(12, Act.Sit, "bench:plaza"), new SidSlot(13, Act.Wander, "beacon"), new SidSlot(17, Act.Sit, "bench:park"), new SidSlot(18.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(8, Act.Sit, "cafe"), new SidSlot(10, Act.Wander, "beacon"), new SidSlot(14, Act.Sit, "bandshell"), new SidSlot(18, Act.Home, "home") },
                chat = new[] { "Nobody writes letters anymore. It's all bills and seed catalogues. Write someone a letter, would you? For me.",
                               "Maggie and Hal have been 'not courting' for eleven years. Everyone knows. Except them.",
                               "I once delivered a love letter forty years late. It had fallen behind a sorting cabinet. They married the next spring.",
                               "If you'd like to earn a few coins, I always have letters that need walking around town. My hip doesn't like hills." },
                morning = new[] { "Post's sorted! The early bird gets the gossip, dear." },
                evening = new[] { "Is it that time already? Where do the days go?" },
                rain = new[] { "Neither rain nor sleet. That's the motto. Still, I'll take the umbrella." },
                hearts2 = new[] { "You're a good egg. I can always tell. Thirty-eight years of reading handwriting." },
                hearts5 = new[] { "I was engaged once. He went to sea in 1968 and wrote every week for a year. Then the letters stopped. I still keep them in a hat box." },
                hearts8 = new[] { "I've written you a letter. A real one. Don't open it until you're home with a cup of tea." } },

            new SidPerson {
                id = "priya", name = "Priya Sharma", first = "Priya", role = "Furniture restorer (Woods & Co. closed to make way for the bank)", shop = null,
                loves = new[] { "furn_plant_tall", "quilt" }, likes = new[] { "coffee", "tomato", "bouquet" }, dislikes = new[] { "fish_herring" },
                intro = "Hi! Priya, Woods & Co. — furniture, home goods, and too many throw pillows. Let me know when you want to make that cottage yours.",
                day = new[] { new SidSlot(7, Act.Wander, "promenade"), new SidSlot(9, Act.Wander, "beacon"), new SidSlot(18, Act.Wander, "beacon"), new SidSlot(19.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(8, Act.Wander, "marina"), new SidSlot(10, Act.Wander, "beacon"), new SidSlot(16, Act.Sit, "bench:park"), new SidSlot(19, Act.Home, "home") },
                chat = new[] { "A home should look like the person who lives in it. Not like a catalogue. Even mine.",
                               "I restore old furniture on weekends. Every scratch has a story — I just add a coat of wax.",
                               "My parents thought I'd be a doctor. Now I'm a doctor for wobbly chairs.",
                               "Rugs! Everyone forgets rugs. A good rug makes a room feel like a hug." },
                morning = new[] { "Morning! New shipment of lamps came in. Lamps fix everything." },
                evening = new[] { "Closing up. My dog Biscuit will want his walk." },
                rain = new[] { "Rainy days are for rearranging furniture. Trust me." },
                hearts2 = new[] { "I've been saving a little discount for my favourite customers. You're on the list now." },
                hearts5 = new[] { "This shop was my grandfather's dream. He never got to open it. I put his photo above the till." },
                hearts8 = new[] { "Your cottage is honestly the coziest place in Sidney. Can I bring a photographer? For the shop's wall?" } },

            new SidPerson {
                id = "tom", name = "Tom Fletcher", first = "Tom", role = "Grocer at Fresh Market", shop = "market",
                loves = new[] { "tomato", "lettuce" }, likes = new[] { "bread", "coffee", "fish_rockfish" }, dislikes = new[] { "furn_wall_art" },
                intro = "Tom Fletcher, Fresh Market! If it grows on the Peninsula, I sell it. If you grow it, I'll buy it.",
                day = new[] { new SidSlot(6, Act.Work, "shop:market"), new SidSlot(12, Act.Sit, "bench:beacon"), new SidSlot(13, Act.Work, "shop:market"), new SidSlot(18, Act.Wander, "promenade"), new SidSlot(19.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(6, Act.Work, "shop:market"), new SidSlot(14, Act.Wander, "park"), new SidSlot(19, Act.Home, "home") },
                chat = new[] { "Saanich strawberries in June. Nothing else like them. Nothing.",
                               "Bring me your garden veg and I'll pay fair. Tomatoes especially — folks go mad for local tomatoes.",
                               "I coach the under-tens soccer on Saturdays. We lose a lot. We have a great time.",
                               "My dad ran this market, and his dad before him. I've got the same apron. Different stains." },
                morning = new[] { "Morning! Corn's sweet today. Don't ask me how I know." },
                evening = new[] { "Packing up the crates. Long day, good day." },
                rain = new[] { "Farmers love rain. Grocers tolerate it." },
                hearts2 = new[] { "You've got a green thumb. I can tell from your lettuce." },
                hearts5 = new[] { "My wife passed three winters ago. Some mornings, opening the shop is the only thing that gets me up. Thanks for coming by." },
                hearts8 = new[] { "Want a stall at the Saturday market? Your own sign and everything. I'll put in a word." } },

            new SidPerson {
                id = "grace", name = "Grace Mitchell", first = "Grace", role = "Dressmaker (Coastal Threads closed to make way for The Stitchery)", shop = null,
                loves = new[] { "bouquet", "dahlia" }, likes = new[] { "tea", "quilt", "scone" }, dislikes = new[] { "crab" },
                intro = "Darling, welcome. Grace Mitchell, Coastal Threads. Clothes are how we tell the world who we are before we say a word.",
                day = new[] { new SidSlot(7.5f, Act.Sit, "cafe"), new SidSlot(10, Act.Wander, "beacon"), new SidSlot(17.5f, Act.Wander, "promenade"), new SidSlot(19.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(9, Act.Wander, "beacon"), new SidSlot(11, Act.Wander, "beacon"), new SidSlot(16, Act.Sit, "bandshell"), new SidSlot(19, Act.Home, "home") },
                chat = new[] { "Navy is the new black. It has been since 1952, actually.",
                               "I was a buyer in Vancouver for twenty years. Then I came to Sidney for a long weekend and never left.",
                               "A good scarf can save any outfit. And most bad days.",
                               "Come by the shop sometime — let's find something that makes you feel like yourself." },
                morning = new[] { "Good morning, darling. You look well-rested. Or is it the light?" },
                evening = new[] { "Evening walks are my secret to everything." },
                rain = new[] { "Rain is an excuse for a good coat. I own eleven." },
                hearts2 = new[] { "That colour suits you, you know. Don't let anyone talk you out of it." },
                hearts5 = new[] { "My daughter doesn't call much. We had a falling out over nothing. It's been four years. Pride is a terrible tailor." },
                hearts8 = new[] { "I called her. My daughter. You gave me the nerve. She's visiting next month." } },

            new SidPerson {
                id = "walter", name = "Walter Ames", first = "Walter", role = "Beacon Park regular", shop = null,
                loves = new[] { "bread", "coffee" }, likes = new[] { "scone", "fish_herring", "tea" }, dislikes = new[] { "seeds_tomato" },
                intro = "Walter Ames. Retired schoolteacher. I feed the gulls, which I'm told I shouldn't, and I tell stories, which I'm told I should.",
                day = new[] { new SidSlot(7, Act.Wander, "promenade"), new SidSlot(9, Act.Sit, "bench:park"), new SidSlot(12, Act.Sit, "cafe"), new SidSlot(14, Act.Sit, "bench:park"), new SidSlot(17, Act.Wander, "park"), new SidSlot(18.5f, Act.Home, "home") },
                weekend = new[] { new SidSlot(8, Act.Sit, "bench:park"), new SidSlot(12, Act.Sit, "bandshell"), new SidSlot(17, Act.Home, "home") },
                chat = new[] { "I taught grade six at Sidney Elementary for thirty-four years. Half the town still calls me Mr. Ames.",
                               "The Sidney Spit ferry used to cost a quarter. I sound ancient. I am ancient.",
                               "That flagpole was put up for the centennial in 1967. I helped. I held the ladder.",
                               "Sit a while. The best thing about a bench is that it never asks you to hurry." },
                morning = new[] { "Good morning, young one. Everyone is young to me." },
                evening = new[] { "I'll see the sunset and then head home. It's a daily appointment." },
                rain = new[] { "I like the rain. It keeps the bench to myself." },
                hearts2 = new[] { "You listen properly. Most people wait for their turn to speak. You actually listen." },
                hearts5 = new[] { "My Eleanor and I sat on this very bench every Sunday for fifty years. I come to keep her seat warm." },
                hearts8 = new[] { "I've decided you're my honorary grandchild. Don't argue. I'm old, I'm allowed." } },
        };

        static SidCast() { People.AddRange(SidExpansionNeighbors.Create()); }
        public static SidPerson Get(string id) => People.FirstOrDefault(p => p.id == id);
        public static SidPerson ForShop(string fn) => People.FirstOrDefault(p => p.shop == fn);
    }
}
