using System;
using System.Collections;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Conversations: portrait card, typewriter text, friendship hearts, gifts and
    /// options that depend on the story, the neighbour's job and what you're carrying.</summary>
    public class SidDialogue : MonoBehaviour
    {
        static SidDialogue I;
        SidNPC npc; SidPerson person;
        GameObject root; Text nameT, roleT, hearts, body; RectTransform options; Image portrait;
        string full; float shown; bool typing;

        public static void Open(SidNPC n)
        {
            if (!I) { var go = new GameObject("Dialogue"); I = go.AddComponent<SidDialogue>(); I.Build(); }
            I.Begin(n);
        }

        void Build()
        {
            var r = SidUI.New("Dialogue", SidUI.RootRT); r.Fill(); root = r.gameObject;
            var grad = SidUI.Panel(r, new Color(0, 0, 0, 0.0f), null, "Dim"); ((RectTransform)grad.transform).Fill(); grad.raycastTarget = true;
            var card = SidUI.Panel(r, SidUI.Paper, SidUI.RoundLg, "Card", true);
            var cr = ((RectTransform)card.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-760, 40), new Vector2(760, 360));
            var frame = SidUI.Panel(cr, SidUI.PaperDark, SidUI.RoundLg, "PortraitFrame");
            ((RectTransform)frame.transform).Place(new Vector2(0, 0), new Vector2(0, 1), new Vector2(26, 26), new Vector2(286, -26));
            portrait = SidUI.Icon(frame.transform, null, Color.white, 250); ((RectTransform)portrait.transform).Fill(8); portrait.preserveAspect = true;
            nameT = SidUI.Label(cr, "", 40, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft); ((RectTransform)nameT.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(316, -78), new Vector2(-30, -22));
            roleT = SidUI.Label(cr, "", 21, SidUI.Bold, SidUI.Sage, TextAnchor.UpperLeft); ((RectTransform)roleT.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(318, -112), new Vector2(-300, -78));
            hearts = SidUI.Label(cr, "", 26, SidUI.Body, SidUI.Heart, TextAnchor.UpperRight); ((RectTransform)hearts.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-330, -70), new Vector2(-34, -28));
            body = SidUI.Label(cr, "", 29, SidUI.Body, SidUI.Ink, TextAnchor.UpperLeft); ((RectTransform)body.transform).Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(318, 104), new Vector2(-40, -124));
            options = SidUI.HStack(cr, 12, 0, TextAnchor.MiddleLeft); options.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(316, 24), new Vector2(-30, 88));
            root.SetActive(false);
        }

        void Begin(SidNPC n)
        {
            npc = n; person = n.person;
            var s = SidSave.State; var f = s.Friend(person.id);
            SidGame.I.SetMode(SidGame.GameMode.Dialogue);
            var pl = SidPlayer.I;
            if (pl && !pl.IsSeated)
            {
                var to = Vector3.ProjectOnPlane(n.transform.position - pl.transform.position, Vector3.up);
                if (to.sqrMagnitude > 0.01f) pl.transform.rotation = Quaternion.LookRotation(to);
                // standing nose to nose the two heads overlap in the conversation shot: step back a little
                var cc = pl.GetComponent<CharacterController>();
                if (cc && cc.enabled && !pl.InVehicle && to.magnitude < 1.2f) cc.Move(-to.normalized * (1.2f - to.magnitude));
            }
            n.BeginTalk();
            SidCamera.I.talkPartner = n.transform; SidCamera.I.mode = SidCamera.CamMode.Dialogue;
            root.SetActive(true);
            nameT.text = person.name; roleT.text = person.role;
            var face = SidUI.Portrait(person.id);       // cached; a new Sprite per conversation used to leak
            portrait.sprite = face ? face : SidUI.Circle;
            portrait.color = face ? Color.white : SidUI.Sage;
            if (!f.met)
            {
                f.met = true; f.points += 30;
                Say(person.intro, new[] { ("Nice to meet you!", (Action)(() => { AfterIntro(); })) });
                return;
            }
            Menu(n.Greeting(false));
        }

        void AfterIntro()
        {
            var s = SidSave.State;
            if (person.id == "nora" && s.Flag("read_letter") && !s.Flag("met_nora")) { NoraWelcome(); return; }
            Menu("So, what can I do for you?");
        }

        void NoraWelcome()
        {
            var s = SidSave.State; s.SetFlag("met_nora"); s.Friend("nora").points += 40;
            Say("You got my letter! Wonderful. Now — Maggie at Needle & Thread tells me you sew? The Harbour Noticeboard by the wharf always has someone looking for a quilt. Why not take a commission?",
                new[] { ("I'll go and have a look.", (Action)(() => Menu("The board's just past the roundabout, by the flagpole. Off you go!"))) });
        }

        // ------------------------------------------------------------ menu
        void Menu(string line)
        {
            var s = SidSave.State; var f = s.Friend(person.id);
            var opts = new List<(string, Action)>();
            // story & errands first
            if (person.id == "nora" && s.Flag("read_letter") && !s.Flag("met_nora")) { NoraWelcome(); return; }
            var com = s.Quest("commission");
            if (com != null && !com.done && com.target == person.id && s.Count("quilt") > 0)
                opts.Add(("Give the quilt", () => { SidQuests.TryDeliver(npc); npc.body.Do(SidCharacter.Action.Clap); Say(QuiltThanks(), new[] { ("You're welcome!", (Action)(() => Menu("Come and see me again soon."))) }); }));
            var post = s.Quest("post");
            if (post != null && !post.done && post.data.Split(',').Contains(person.id))
                opts.Add(("Deliver a letter", () => { SidQuests.TryPost(npc); Say("A letter? For me? Oh, how lovely. Thank you, " + SidSave.Settings.playerName + "!", new[] { ("Enjoy!", (Action)(() => Menu("Anything else?"))) }); }));
            if (person.id == "nora" && s.Flag("planted") && !s.Flag("picnic_ready") && s.Hours >= 17)
            {
                if (s.Count("scone") > 0 && (s.Count("bouquet") > 0 || s.Count("sweetpea") > 0))
                    opts.Add(("Share the picnic", () => Picnic()));
            }
            if (person.id == "bea" && s.Quest("post") == null && !s.Flag("post_" + s.day))
                opts.Add(("Help with the post", () => { s.SetFlag("post_" + s.day); SidQuests.StartPost(); Say("Bless you! Three letters — the names are on the envelopes. My hip thanks you.", new[] { ("On my way!", (Action)Close) }); }));
            if (person.id == "hal") HalOptions(opts);
            if (person.id == "maggie") MaggieOptions(opts);
            bool working = npc.CurrentSlot().act == Act.Work && person.shop != null;
            if (working && person.shop != null) opts.Add(("Browse the shop", () => { Close(); SidWindows.Shop(person.shop, npc); }));
            if (person.id == "rosa" && working) opts.Add(("Help behind the counter", () => { Close(); SidCafe.Open(); }));
            if (person.id == "evelyn" && working) opts.Add(("Arrange a bouquet", () => { Close(); SidFlowers.Open(); }));
            if (f.lastTalk != s.day) opts.Add(("Chat", () => Chat()));
            if (f.lastGift != s.day && s.inventory.Any(i => Giftable(i.id))) opts.Add(("Give a gift", () => GiftMenu()));
            opts.Add(("Goodbye", Close));
            Say(line, opts.ToArray());
        }

        static bool Giftable(string id) { var it = SidCatalog.Get(id); return it != null && it.category != "Notions" && it.id != "letter" && it.id != "thimble" && it.category != "Seeds"; }

        void HalOptions(List<(string, Action)> opts)
        {
            var s = SidSave.State; var q = s.Quest("hal_fish");
            if (q == null && s.day >= 2 && !s.Flag("hal_" + s.day))
                opts.Add(("Need any fish?", () => { s.SetFlag("hal_" + s.day); s.quests.Add(new SidQuest { id = "hal_fish", data = "3", stage = s.fishCaught, reward = 90 }); Say("Bring me three fish from the pier and I'll make it worth your while. End of the pier, by the rocks. Patience.", new[] { ("Deal.", (Action)Close) }); }));
            else if (q != null && !q.done && s.fishCaught - q.stage >= int.Parse(q.data))
                opts.Add(("Here are your fish", () => { q.done = true; s.quests.Remove(q); s.coins += q.reward; s.Friend("hal").points += 60; SidAudio.Play("coin"); SidHUD.I.Toast("+" + q.reward + " coins from Hal", SidUI.Gold); Say("Ha! Not bad at all. You've got the patience for it. Same time tomorrow?", new[] { ("Maybe!", (Action)(() => Menu("Tide waits for no one."))) }); }));
            if (s.inventory.Any(i => SidCatalog.Get(i.id)?.category == "Fish") && npc.CurrentSlot().act == Act.Work)
                opts.Add(("Sell my catch", () => { int total = 0; foreach (var i in s.inventory.Where(x => SidCatalog.Get(x.id)?.category == "Fish").ToList()) { total += SidCatalog.Get(i.id).sell * i.count; s.Add(i.id, -i.count); } s.coins += total; SidAudio.Play("coin"); Say("Fair price for fair fish. " + total + " coins.", new[] { ("Thanks, Hal.", (Action)(() => Menu("Anything else?"))) }); }));
        }

        void MaggieOptions(List<(string, Action)> opts)
        {
            var s = SidSave.State; var q = s.Quest("thimbles");
            if (q == null && s.Flag("delivered_first"))
                opts.Add(("Lost something?", () => { s.quests.Add(new SidQuest { id = "thimbles", reward = 150 }); SidThimbles.Scatter(); Say("My thimbles! Five of them, silver, all over town — I have holes in every pocket. If you spot one glinting, would you bring it back?", new[] { ("I'll keep my eyes open.", (Action)Close) }); }));
            else if (q != null && !q.done && s.Count("thimble") >= 5)
                opts.Add(("Found your thimbles", () => { q.done = true; s.Add("thimble", -5); s.coins += q.reward; s.Friend("maggie").points += 100; s.Add("fabric_sea", 2); s.Add("fabric_rose", 2); SidAudio.Play("coin"); SidHUD.I.Toast("+" + q.reward + " coins and four fat quarters from Maggie", SidUI.Gold); Say("All five! You clever thing. Here — some of my best fabric, and don't you dare say no.", new[] { ("Thank you, Maggie!", (Action)(() => Menu("Now. What else can I do for you?"))) }); }));
        }

        string QuiltThanks()
        {
            var lines = new[] { "Oh, it's beautiful. I'm going to put it on the end of my bed and look at it every morning.", "Look at those stitches! You've got a gift. This is going straight on the sofa.", "I didn't expect it to be this lovely. Thank you — truly." };
            return lines[SidSave.State.day % lines.Length];
        }

        void Picnic()
        {
            var s = SidSave.State;
            s.Add("scone", -1); if (s.Count("bouquet") > 0) s.Add("bouquet", -1); else s.Add("sweetpea", -1);
            s.SetFlag("picnic_ready"); s.Friend("nora").points += 150; s.coins += 100;
            foreach (var n in SidNPC.All) n.body.Do(SidCharacter.Action.Clap);
            SidHUD.I.Toast("The neighbours gather at the bandshell. Welcome to Sidney!", SidUI.Coral, 6);
            Say("You brought Rosa's scones and flowers? You're officially one of us now. Everyone — this is " + SidSave.Settings.playerName + "! Let's eat!",
                new[] { ("Thank you, everyone.", (Action)Close) });
        }

        void Chat()
        {
            var s = SidSave.State; var f = s.Friend(person.id);
            f.lastTalk = s.day; f.points += 15;
            string line;
            int h = f.Hearts;
            if (h >= 8 && !s.Flag("h8_" + person.id)) { s.SetFlag("h8_" + person.id); line = person.hearts8[0]; }
            else if (h >= 5 && !s.Flag("h5_" + person.id)) { s.SetFlag("h5_" + person.id); line = person.hearts5[0]; }
            else if (h >= 2 && !s.Flag("h2_" + person.id)) { s.SetFlag("h2_" + person.id); line = person.hearts2[0]; }
            else line = person.chat[(s.day + person.name.Length) % person.chat.Length];
            Say(line, new[] { ("That's lovely.", (Action)(() => Menu(Pick("Anyway — how are you settling in?", "Listen to me go on! What about you?", "Mm. Anything else on your mind?")))) });
        }

        void GiftMenu()
        {
            var s = SidSave.State;
            var gifts = s.inventory.Where(i => Giftable(i.id)).Take(6).Select(i => (SidCatalog.Name(i.id) + (i.count > 1 ? " ×" + i.count : ""), (Action)(() => Give(i.id)))).ToList();
            gifts.Add(("Never mind", () => Menu("Oh! I thought for a second you had something for me.")));
            Say("Is that for me?", gifts.ToArray());
        }

        void Give(string id)
        {
            var s = SidSave.State; var f = s.Friend(person.id);
            s.Add(id, -1); f.lastGift = s.day;
            string line; int pts;
            if (person.loves.Contains(id)) { pts = 80; line = Pick("Oh! This is my absolute favourite. How did you know?", "You remembered! I love this. Thank you so much.", "This made my whole week. Truly."); npc.body.Do(SidCharacter.Action.Clap); }
            else if (person.likes.Contains(id)) { pts = 45; line = Pick("How thoughtful of you. Thank you!", "Oh, that's lovely. Thank you, dear.", "What a nice surprise!"); }
            else if (person.dislikes.Contains(id)) { pts = -10; line = Pick("Oh. Um. Thank you. I'm sure someone will enjoy it.", "That's... very kind. Not really my thing, but kind."); }
            else { pts = 20; line = Pick("Thank you! That's very kind.", "For me? You're sweet."); }
            f.points = Mathf.Max(0, f.points + pts);
            if (pts > 0) SidAudio.Play("gift", 0.6f);
            Say(line, new[] { ("You're welcome.", (Action)(() => Menu("Anything else?"))) });
        }

        static string Pick(params string[] a) => a[UnityEngine.Random.Range(0, a.Length)];

        // ------------------------------------------------------------ presentation
        void Say(string text, (string label, Action act)[] opts)
        {
            full = text.Replace("{name}", SidSave.Settings.playerName); shown = 0; typing = true; body.text = "";
            hearts.text = SidUI.Hearts(SidSave.State.Friend(person.id).Hearts);
            SidUI.Clear(options);
            foreach (var (label, act) in opts)
            {
                var b = SidUI.Button(options, label, act, label == "Goodbye" || label == "Never mind" ? SidUI.Style.Secondary : SidUI.Style.Primary, 23, 0, 58);
                ((RectTransform)b.transform).Size(Mathf.Max(150, label.Length * 13 + 50), 58);
            }
            SidAudio.Play("voice_" + (person.id.Length % 3), 0.35f);
        }

        void Update()
        {
            if (!root || !root.activeSelf) return;
            if (typing)
            {
                shown += Time.unscaledDeltaTime * 55f;
                int n = Mathf.Min(full.Length, Mathf.FloorToInt(shown));
                body.text = full.Substring(0, n);
                if (n >= full.Length) typing = false;
                if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space)) { shown = full.Length; }
            }
        }

        public static void Close()
        {
            if (!I || !I.root.activeSelf) return;
            SyncMode(SidGame.GameMode.Play);
            SidGame.I.SetMode(SidGame.GameMode.Play);
        }
        internal static void SyncMode(SidGame.GameMode mode)
        {
            if (mode == SidGame.GameMode.Dialogue || !IsOpen) return;
            I.root.SetActive(false);
            if (I.npc) I.npc.EndTalk();
            SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.talkPartner = null;
        }
        public static bool IsOpen => I && I.root.activeSelf;
    }
}
