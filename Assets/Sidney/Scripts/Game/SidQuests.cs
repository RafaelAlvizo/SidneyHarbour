using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Story chain ("Settling In"), daily noticeboard commissions and side errands.
    /// Progress is stored in SidState.flags / quests; this class turns state into goals.</summary>
    public static class SidQuests
    {
        public struct Goal { public string title, text; public Vector3? where; }

        // ---- main story stages (flags)
        static readonly (string flag, string title, string text, string where)[] Story =
        {
            ("read_letter", "Settling In", "Read the welcome letter in your mailbox", "mailbox"),
            ("met_nora", "Settling In", "Find Nora by the Beacon Park bandshell", "nora"),
            ("took_commission", "Settling In", "Check the Harbour Noticeboard by the wharf", "board"),
            ("bought_fabric", "Your First Quilt", "Buy fabric and thread at Needle & Thread", "shop:supplies"),
            ("sewed_quilt", "Your First Quilt", "Sew the quilt at your sewing table", "sewing"),
            ("delivered_first", "Your First Quilt", "Deliver the quilt", "recipient"),
            ("decorated", "Make It Home", "Buy something at Woods & Co. and place it at home (press H at home)", "shop:furniture"),
            ("planted", "Make It Home", "Plant seeds in the community garden beds on Bevan Avenue", "garden"),
            ("picnic_ready", "Picnic at the Bandshell", "Bring a scone and a bouquet for Nora's evening picnic", "nora"),
        };

        public static Goal Current()
        {
            var s = SidSave.State;
            var housing = SidHousing.I;
            // a new life starts by choosing a home (only a town that still had the starter cottage let you skip it)
            if (housing && (housing.Neighborhood || !(SidWorld.I && SidWorld.I.HasCottage)) && housing.Ready && housing.Owned == null)
            {
                var p = housing.NearestFreePlot(SidPlayer.I ? SidPlayer.I.transform.position : Vector3.zero);
                if (p != null) return new Goal { title = "A place to call home", text = "Explore the green lots. Press E to preview a home, then confirm your favourite plot. M opens the map.", where = p.World(0, p.size.y / 2) };
            }
            foreach (var st in Story)
            {
                if (s.Flag(st.flag)) continue;
                var g = new Goal { title = st.title, text = st.text, where = Where(st.where) };
                if (st.flag == "delivered_first")
                {
                    var c = s.Quest("commission");
                    if (c != null) g.text = "Deliver the quilt to " + SidCast.Get(c.target)?.first;
                }
                if (st.flag == "picnic_ready" && s.Hours < 17) g.text = "Gather a scone and a bouquet for Nora's picnic (from 5 pm)";
                return g;
            }
            var com = s.Quest("commission");
            if (com != null && !com.done)
                return new Goal { title = "Commission", text = s.Count("quilt") > 0 ? "Deliver the quilt to " + SidCast.Get(com.target)?.first : "Sew a quilt for " + SidCast.Get(com.target)?.first + " (" + com.data + ")", where = Where(s.Count("quilt") > 0 ? "recipient" : "sewing") };
            var post = s.Quest("post");
            if (post != null && !post.done) return new Goal { title = "Bea's post round", text = "Deliver letters: " + string.Join(", ", post.data.Split(',').Select(x => SidCast.Get(x)?.first)), where = null };
            var fish = s.Quest("hal_fish");
            if (fish != null && !fish.done) return new Goal { title = "Hal's request", text = "Catch " + fish.data + " fish for Hal (" + Mathf.Min(s.fishCaught - fish.stage, int.Parse(fish.data)) + "/" + fish.data + ")" };
            var th = s.Quest("thimbles");
            if (th != null && !th.done) return new Goal { title = "The Missing Thimbles", text = "Find Maggie's thimbles around town (" + s.Count("thimble") + "/5)" };
            return new Goal { title = "Life in Sidney", text = s.Hours > 21 ? "It's getting late. Head home to bed" : "Explore, visit friends, or check the noticeboard" };
        }

        public static Vector3? Where(string key)
        {
            var w = SidWorld.I; if (!w) return null;
            if (key == "mailbox") return SidHousing.I && SidHousing.I.HouseMailbox ? SidHousing.I.HouseMailbox.position : w.Poi("home_spot", "mailbox")?.V3("pos");
            if (key == "sewing") return SidHome.UseSpot("sewing") ?? w.Poi("home_spot", "sewing")?.V3("pos");     // wherever the table stands now
            if (key == "garden") return w.Poi("home_spot", "garden")?.V3("pos");
            if (key == "board") return w.Poi("board", "board")?.V3("pos");
            if (key.StartsWith("shop:")) return w.Poi("shop", key.Substring(5))?.V3("door");
            var npc = SidNPC.All.FirstOrDefault(n => n.person.id == (key == "recipient" ? SidSave.State.Quest("commission")?.target : key));
            return npc ? npc.transform.position : (Vector3?)null;
        }

        // ---- commissions
        static readonly string[] Patterns = { "Sea-glass stars", "Rose garden nine-patch", "Harbour log cabin", "Lighthouse steps", "Picnic gingham", "Sunset flying geese", "Arbutus leaves", "Tide-pool baskets" };
        static readonly string[][] Palettes = {
            new[] { "fabric_sea", "fabric_cream", "fabric_sky" }, new[] { "fabric_rose", "fabric_cream", "fabric_sage" }, new[] { "fabric_navy", "fabric_cream", "fabric_mustard" },
            new[] { "fabric_navy", "fabric_sky", "fabric_cream" }, new[] { "fabric_berry", "fabric_cream", "fabric_rose" }, new[] { "fabric_mustard", "fabric_rose", "fabric_berry" },
            new[] { "fabric_sage", "fabric_mustard", "fabric_cream" }, new[] { "fabric_sea", "fabric_sand", "fabric_navy" } };
        public static string[] PaletteFor(SidQuest q) => Palettes[Mathf.Abs(q.reward) % Palettes.Length].Select(x => x == "fabric_sand" ? "fabric_cream" : x).ToArray();

        public static List<SidQuest> BoardOffers()
        {
            var s = SidSave.State;
            var rng = new System.Random(s.day * 31 + 7);
            var people = SidCast.People.Where(p => p.id != "nora" || s.day > 1).ToList();
            var list = new List<SidQuest>();
            for (int i = 0; i < 3; i++)
            {
                int pi = rng.Next(Patterns.Length);
                var who = people[rng.Next(people.Count)];
                list.Add(new SidQuest { id = "commission", target = who.id, data = Patterns[pi], reward = 140 + rng.Next(0, 6) * 15 + (s.quiltsMade > 3 ? 40 : 0), stage = pi });
            }
            return list;
        }

        public static void Accept(SidQuest offer)
        {
            var s = SidSave.State;
            s.quests.RemoveAll(q => q.id == "commission");
            s.quests.Add(offer);
            s.SetFlag("took_commission");
            SidHUD.I?.Toast("Commission accepted: " + offer.data + " for " + SidCast.Get(offer.target)?.first, SidUI.Sage);
        }

        public static bool TryDeliver(SidNPC npc)
        {
            var s = SidSave.State; var c = s.Quest("commission");
            if (c == null || c.done || c.target != npc.person.id || s.Count("quilt") < 1) return false;
            s.Add("quilt", -1); c.done = true; s.coins += c.reward;
            s.Friend(npc.person.id).points += 120;
            s.SetFlag("delivered_first");
            s.quests.Remove(c);
            SidHUD.I?.Toast("Quilt delivered! +" + c.reward + " coins", SidUI.Gold);
            SidAudio.Play("coin", 0.7f);
            return true;
        }

        // ---- post round (Bea)
        public static void StartPost()
        {
            var s = SidSave.State;
            var rng = new System.Random(s.day * 13);
            var who = SidCast.People.Where(p => p.id != "bea").OrderBy(_ => rng.Next()).Take(3).Select(p => p.id);
            s.quests.RemoveAll(q => q.id == "post");
            s.quests.Add(new SidQuest { id = "post", data = string.Join(",", who), reward = 60 });
            s.Add("letter", 3);
            SidHUD.I?.Toast("Bea gave you 3 letters to deliver", SidUI.Sea);
        }
        public static bool TryPost(SidNPC npc)
        {
            var s = SidSave.State; var q = s.Quest("post");
            if (q == null || q.done) return false;
            var left = q.data.Split(',').ToList();
            if (!left.Contains(npc.person.id)) return false;
            left.Remove(npc.person.id); s.Add("letter", -1);
            s.Friend(npc.person.id).points += 20;
            if (left.Count == 0) { q.done = true; s.coins += q.reward; s.quests.Remove(q); SidHUD.I?.Toast("Post round complete! +" + q.reward + " coins", SidUI.Gold); SidAudio.Play("coin", 0.7f); }
            else { q.data = string.Join(",", left); SidHUD.I?.Toast("Letter delivered to " + npc.person.first, SidUI.Sea); }
            return true;
        }

        public static void OnNewDay()
        {
            var s = SidSave.State;
            s.quests.RemoveAll(q => q.id == "post" && q.done);
        }
    }
}
