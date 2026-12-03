using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The Mystery Club's screens around the case: the club board (make or join a team, ready up, start), Maria's
    /// briefing (the case, the map of leads, the roles handed out at random), the Observer's close looks at the display
    /// case and the packing table, and a word with Maria during the case (her hint and the evidence so far).</summary>
    public static class MysScreens
    {
        // ================================================================================================ the club board
        public static void Club()
        {
            var s = MysScreen.Open("club");
            Action redraw = null;
            redraw = () => { if (!s.Alive) { SidMystery.Changed -= redraw; return; } DrawClub(s); };
            SidMystery.Changed += redraw;
            DrawClub(s);
            if (SidMystery.Online && SidMystery.Town == null) SidNetPlayer.MysteryRequest(MysOp.Hello, 0, SidSave.State?.mysteryTeam ?? "");
        }

        static void DrawClub(MysScreen s)
        {
            s.Clear();
            var cs = SidMystery.Showing;
            var c = MysUI.Frame(s, "Sidney Harbour Mystery Club · Sidney Library", "The Mystery Club board");
            if (cs == null) { ArcUI.Txt(c, "There's no case pinned up this week. Check back soon!", 32, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleCenter, 0, 200, 1760, 80); return; }
            CaseCard(c, cs, 0, 0, 640, 700);
            var right = ArcUI.Box(c, "Team", 680, 0, 1080, 700);
            var team = SidMystery.Team;
            if (!SidMystery.Online) { Offline(right); return; }
            if (team == null) { Teams(right, cs); return; }
            switch (team.Phase)
            {
                case MysPhase.Lobby: Lobby(right, team); break;
                case MysPhase.Complete: Done(right, team, cs); break;
                default: Ongoing(right, team, cs, s); break;
            }
        }

        static void CaseCard(Transform c, MysCase cs, float x, float y, float w, float h)
        {
            var card = ArcUI.CardPanel(c, x, y, w, h, MysUI.Card, true, "Case card");
            var t = card.transform;
            MysUI.Kicker(t, "Case " + cs.number + " · this week's mystery", 36, 30, w - 72, MysUI.Teal);
            ArcUI.Fit(ArcUI.Txt(t, cs.title, 46, ArcUI.Display, MysUI.Ink, TextAnchor.UpperLeft, 36, 64, w - 72, 110), 26).horizontalOverflow = HorizontalWrapMode.Wrap;
            ArcUI.Txt(t, cs.tagline, 24, ArcUI.Body, MysUI.InkSoft, TextAnchor.UpperLeft, 36, 176, w - 72, 90);
            MysUI.Polaroid(t, SidMysteryArt.Compass(false), "The " + cs.item, 60, 276, 260, 280, -4, SidUI.Hex("#3B4A5E"));
            float cy = 300;
            foreach (var (emoji, text) in new[] { ("party", "2 or 3 players"), ("hourglass", "15 to 20 minutes"), ("heart", "No timer, no penalties"), ("puzzle", "Roles at random") })
            {
                ArcUI.Badge(t, emoji, text, 350, cy, 260, 52); cy += 64;
            }
            MysUI.Portrait(t, SidMysteryArt.Maria, "Maria", MysUI.Teal, 92, h - 92, 120);
            ArcUI.Txt(t, "“" + (cs.theory ?? "Let's find out what happened.") + "”", 22, ArcUI.Bold, MysUI.Ink, TextAnchor.MiddleLeft, 168, h - 150, w - 200, 116).fontStyle = FontStyle.Italic;
        }

        static void Offline(Transform r)
        {
            var card = ArcUI.CardPanel(r, 0, 0, 1080, 700, MysUI.Card, true, "Offline");
            ArcUI.Emoji(card.transform, "party", 540, 170, 120);
            ArcUI.Txt(card.transform, "Mysteries are solved together", 44, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleCenter, 40, 260, 1000, 70);
            ArcUI.Txt(card.transform, "The Mystery Club meets in online towns: every case needs two or three investigators.\nOpen Play together from the title screen and invite a friend, or join a public town.", 26, ArcUI.Body, MysUI.InkSoft, TextAnchor.UpperCenter, 80, 350, 920, 140);
        }

        static void Teams(Transform r, MysCase cs)
        {
            ArcUI.Txt(r, "Join a team", 40, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleLeft, 0, 0, 600, 60);
            ArcUI.Txt(r, "Teams of 2 or 3 investigators. Pick a team, or start your own and invite people in town.", 22, ArcUI.Body, MysUI.InkSoft, TextAnchor.MiddleLeft, 0, 58, 1080, 36);
            var open = (SidMystery.Town?.teams ?? new List<MysTeam>()).Where(t => t.members.Count < 3 && (t.Phase == MysPhase.Lobby || (t.Phase < MysPhase.Complete && t.orphanRoles != 0))).Take(4).ToList();
            float y = 110;
            if (open.Count == 0)
            {
                var empty = ArcUI.CardPanel(r, 0, y, 1080, 200, SidUI.Hex("#FFF8EC"), true, "No teams");
                ArcUI.Emoji(empty.transform, "magnifier", 110, 100, 90);
                ArcUI.Txt(empty.transform, "No teams are gathering yet.\nStart one, and the town will see it here.", 28, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleLeft, 190, 0, 860, 200);
                y += 220;
            }
            foreach (var t in open)
            {
                var row = ArcUI.CardPanel(r, 0, y, 1080, 118, MysUI.Card, false, "Team row");
                var lead = t.members.FirstOrDefault(m => m.key == t.leader) ?? t.members[0];
                ArcUI.Fit(ArcUI.Txt(row.transform, lead.name + "'s team", 30, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleLeft, 30, 14, 600, 44), 16);
                bool help = t.Phase != MysPhase.Lobby;
                ArcUI.Fit(ArcUI.Txt(row.transform, (help ? "On the case · needs a " + MysRoles.Names(t.orphanRoles) : "Forming · " + t.members.Count + " of 3") + " · " + string.Join(", ", t.members.Select(m => m.name)), 22, ArcUI.Body, MysUI.InkSoft, TextAnchor.MiddleLeft, 30, 60, 720, 40), 12);
                var id = t.id;
                ArcUI.Btn(row.transform, help ? "Help out" : "Join", () => SidMystery.Request(MysOp.Join, 0, id), help ? ArcUI.Look.Gold : ArcUI.Look.Sage, 820, 24, 230, 70, 26, "plus");
                y += 132;
            }
            ArcUI.Btn(r, "Start a new team", () => SidMystery.Request(MysOp.Create), ArcUI.Look.Sage, 0, 620, 420, 78, 28, "plus");
            ArcUI.Btn(r, "Ask in town chat", () => Invite(null), ArcUI.Look.Cream, 440, 620, 380, 78, 26, null, "envelope");
        }

        static void Invite(MysTeam t)
        {
            var cs = SidMystery.Showing;
            string msg = t == null ? "Anyone up for a Mystery Club case? Meet me at the club board in the Sidney Library!"
                : "Mystery Club: our team needs " + (3 - t.members.Count) + " more for “" + (cs?.title ?? "a case") + "”. Join us at the club board in the Sidney Library (phone, Mystery tab)!";
            if (SidChat.Send(msg)) SidHUD.I?.Toast("Sent to the town chat.", SidUI.Sage, 3);
        }

        static void Lobby(Transform r, MysTeam t)
        {
            var me = SidMystery.Me; bool lead = t.leader == SidMystery.MyKey;
            ArcUI.Txt(r, "Your team", 40, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleLeft, 0, 0, 600, 60);
            ArcUI.Txt(r, "Roles are handed out at random when the case starts. Each role brings back a different clue, and only together will they point to the answer.", 22, ArcUI.Body, MysUI.InkSoft, TextAnchor.UpperLeft, 0, 58, 1080, 70);
            for (int i = 0; i < 3; i++)
            {
                float x = i * 362;
                if (i < t.members.Count)
                {
                    var m = t.members[i];
                    var card = ArcUI.CardPanel(r, x, 140, 340, 280, m.key == SidMystery.MyKey ? SidUI.Hex("#F2FAF5") : MysUI.Card, true, "Member");
                    MysUI.Portrait(card.transform, null, m.name, m.ready ? MysUI.Good : SidUI.Hex("#D9CBB5"), 170, 90, 120);
                    ArcUI.Fit(ArcUI.Txt(card.transform, m.name + (m.key == SidMystery.MyKey ? " (you)" : ""), 28, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleCenter, 14, 160, 312, 44), 14);
                    bool leads = m.key == t.leader;
                    if (leads) ArcUI.Badge(card.transform, "crown", "Leader", 24, 216, 150, 44);
                    float px = leads ? 186 : 85, pw = leads ? 130 : 170;
                    var st = ArcUI.Panel(card.transform, m.ready ? MysUI.Good : SidUI.Hex("#EFE4D2"), px, 218, pw, 40, SidUI.Pill, "Ready");
                    ArcUI.Txt(st.transform, m.ready ? "Ready!" : "Not ready", 22, ArcUI.Heavy, m.ready ? Color.white : MysUI.InkSoft, TextAnchor.MiddleCenter, 0, 0, pw, 40);
                    if (!m.connected) ArcUI.Txt(card.transform, "(away)", 18, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleCenter, 0, 250, 340, 26);
                }
                else
                {
                    var card = ArcUI.CardPanel(r, x, 140, 340, 280, SidUI.Hex("#FBF5EA"), true, "Open seat");
                    ArcUI.Icon(card.transform, "plus", SidUI.Hex("#CDBFA8"), 170, 110, 70);
                    ArcUI.Txt(card.transform, i < 2 ? "Waiting for an investigator" : "Open seat (optional)", 24, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleCenter, 20, 170, 300, 60);
                }
            }
            float cx = 0;
            foreach (var role in MysRoles.Order) { MysUI.RoleChip(r, role, null, cx, 440, 340); cx += 362; }
            bool ready = me != null && me.ready;
            ArcUI.Btn(r, ready ? "Not ready" : "I'm ready!", () => SidMystery.Request(MysOp.Ready, ready ? 0 : 1), ready ? ArcUI.Look.Cream : ArcUI.Look.Sage, 0, 530, 330, 78, 28, ready ? "undo" : "check");
            if (lead)
            {
                bool can = t.members.Count >= 2 && t.members.All(m => m.ready && m.connected);
                var b = ArcUI.Btn(r, "Start the case", () => SidMystery.Request(MysOp.Start), ArcUI.Look.Gold, 350, 530, 360, 78, 28, "play");
                ArcUI.Enable(b, can);
                if (!can) ArcUI.Txt(r, t.members.Count < 2 ? "A case needs at least two investigators." : "Waiting for everyone to be ready.", 20, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleLeft, 350, 612, 600, 30);
            }
            else ArcUI.Txt(r, "The team leader starts the case when everyone is ready.", 22, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleLeft, 350, 530, 600, 78);
            ArcUI.Btn(r, "Invite", () => Invite(t), ArcUI.Look.Cream, 730, 530, 160, 78, 24, null, "envelope");
            ArcUI.Btn(r, "Leave", () => SidMystery.Request(MysOp.Leave), ArcUI.Look.Coral, 905, 530, 175, 78, 24, "cross");
        }

        static void Ongoing(Transform r, MysTeam t, MysCase cs, MysScreen s)
        {
            ArcUI.Txt(r, "Your team is on the case", 40, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleLeft, 0, 0, 1080, 60);
            ArcUI.Txt(r, SidMystery.PhaseLabel(t.Phase) + " · Clues " + t.ClueCount + "/3", 26, ArcUI.Heavy, MysUI.Teal, TextAnchor.MiddleLeft, 0, 62, 1080, 40);
            float y = 120;
            foreach (var m in t.members)
            {
                var role = MysRoles.Order.FirstOrDefault(x => MysRoles.Has(m.roles, x));
                bool done = m.roles != 0 && MysRoles.Order.Where(x => MysRoles.Has(m.roles, x)).All(x => MysRoles.Has(t.clues, x));
                MysUI.RoleChip(r, role, m.name + (m.connected ? "" : " (away)") + (MysRoles.Names(m.roles).Contains("+") ? " · " + MysRoles.Names(m.roles) : ""), 0, y, 760, done, m.key == SidMystery.MyKey);
                y += 70;
            }
            var g = SidMystery.Goal();
            if (g.Has) ArcUI.Txt(r, g.text, 24, ArcUI.Bold, MysUI.Ink, TextAnchor.UpperLeft, 0, y + 20, 1080, 140);
            ArcUI.Btn(r, "Continue the case", () => { s.Close(); SidMystery.UseBoard(); }, ArcUI.Look.Sage, 0, 620, 420, 78, 28, "play");
            ArcUI.ConfirmBtn(r, "Leave the case", "Tap again to leave", () => SidMystery.Request(MysOp.Leave), 760, 620, 320, "cross");
        }

        static void Done(Transform r, MysTeam t, MysCase cs)
        {
            ArcUI.Emoji(r, "trophy", 540, 110, 130);
            ArcUI.Txt(r, "Case solved!", 52, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleCenter, 0, 190, 1080, 70);
            ArcUI.Txt(r, "Well done, " + string.Join(", ", t.members.Select(m => m.name)) + ". " + (cs.nextTeaser ?? "A new case will be pinned up soon."), 26, ArcUI.Body, MysUI.InkSoft, TextAnchor.UpperCenter, 60, 270, 960, 120);
            bool lead = t.leader == SidMystery.MyKey || !t.members.Any(m => m.key == t.leader && m.connected);
            var again = ArcUI.Btn(r, "Play again together", () => SidMystery.Request(MysOp.Replay), ArcUI.Look.Gold, 150, 470, 420, 78, 26, "restart");
            ArcUI.Enable(again, lead);
            ArcUI.Btn(r, "Leave the team", () => SidMystery.Request(MysOp.Leave), ArcUI.Look.Cream, 590, 470, 340, 78, 26, "home");
        }

        // ================================================================================================ the briefing
        public static void Briefing()
        {
            var cs = SidMystery.Case; var t = SidMystery.Team;
            if (cs == null || t == null) return;
            var s = MysScreen.Open("briefing", null, false);
            if (SidMystery.Me != null && SidMystery.Me.briefed) { Roles(s, cs, true); return; }
            Intro(s, cs);
        }

        static void Intro(MysScreen s, MysCase cs)
        {
            s.Clear();
            var c = MysUI.Frame(s, "Case " + cs.number + " · briefing", cs.title);
            ArcUI.Cover(c, SidMysteryArt.LibraryScene(), 0, 0, 1760, 470);
            // the empty display case in the scene
            var dc = ArcUI.Box(c, "Display", 1280, 150, 300, 320);
            ArcUI.Panel(dc, SidUI.Hex("#6B4630"), 70, 150, 160, 170, SidUI.Round, "Plinth");
            ArcUI.Panel(dc, SidUI.Hex("#8E2F3A"), 95, 132, 110, 20, SidUI.Round, "Cushion");
            ArcUI.Panel(dc, ArcUI.A(Color.white, 0.35f), 60, 20, 180, 132, SidUI.Round, "Glass");
            var q = ArcUI.Txt(dc, "?", 90, ArcUI.Display, SidUI.Hex("#C8544B"), TextAnchor.MiddleCenter, 60, 20, 180, 120);
            ArcFx.Bob(q, 6, 1.2f);
            var lines = cs.briefing != null && cs.briefing.Length > 0 ? cs.briefing.ToList() : new List<string> { "The compass is missing." };
            RectTransform photo = null;
            MysUI.Speech(c, 80, 490, 1600, 210, SidMysteryArt.Maria, "Maria", MysUI.Teal, lines, "Show me the leads", () => Map(s, cs), 1, i =>
            {
                if (i == 1 && !photo)
                {
                    photo = MysUI.Polaroid(c, SidMysteryArt.Compass(false), "The " + cs.item, 860, 40, 300, 330, 5, SidUI.Hex("#3B4A5E"));
                    ArcFx.Pop(photo, 0.4f);
                    var note = ArcUI.CardPanel(c, 1180, 30, 380, 120, SidUI.Hex("#FFFDF4"), false, "Item note");
                    ArcUI.Txt(note.transform, cs.itemNote, 20, ArcUI.Bold, MysUI.Ink, TextAnchor.MiddleLeft, 18, 8, 346, 104);
                    ArcFx.Pop(note, 0.4f, 0.2f);
                    SidAudio.Play("paper", 0.5f, true);
                }
            });
        }

        static void Map(MysScreen s, MysCase cs)
        {
            s.Clear();
            var c = MysUI.Frame(s, "Case " + cs.number + " · the leads", "Three leads around town");
            var map = ArcUI.CardPanel(c, 0, 0, 1120, 560, Color.white, false, "Map card");
            ArcUI.Img(map.transform, SidMysteryArt.TownMap(), Color.white, 10, 10, 1100, 540, false);
            float k = 1100f / 512f;
            var pins = new (MysRole role, float x, float y)[] { (MysRole.Observer, 120, 92), (MysRole.Interviewer, 210, 92), (MysRole.Analyst, 300, 120) };
            int n = 0;
            foreach (var (role, x, y) in pins)
            {
                var lead = cs.Lead(role);
                var pin = ArcUI.Box(map.transform, "Pin " + role, 10 + x * k - 30, 10 + y * k - 96, 60, 90);
                var head = ArcUI.Panel(pin, MysRoles.Tint(role), 0, 0, 60, 60, SidUI.Circle, "Head");
                ArcUI.Emoji(head.transform, MysRoles.Emoji(role), 30, 30, 38);
                ArcUI.Img(pin, SidMini.Triangle(), MysRoles.Tint(role), 18, 50, 24, 24).rectTransform.localEulerAngles = new Vector3(0, 0, -135);
                var tag = ArcUI.Panel(map.transform, Color.white, 10 + x * k - 110, 10 + y * k + 4, 220, 40, SidUI.Pill, "Tag");
                ArcUI.Fit(ArcUI.Txt(tag.transform, lead.placeName, 18, ArcUI.Heavy, MysUI.Ink, TextAnchor.MiddleCenter, 8, 0, 204, 40), 11);
                ArcFx.Pop(pin, 0.35f, 0.2f + n * 0.25f); n++;
            }
            float cy = 0;
            foreach (var role in MysRoles.Order)
            {
                var lead = cs.Lead(role);
                var card = ArcUI.CardPanel(c, 1150, cy, 610, 170, MysRoles.Soft(role), false, "Lead " + role);
                ArcUI.Emoji(card.transform, MysRoles.Emoji(role), 56, 56, 64);
                ArcUI.Txt(card.transform, MysRoles.Name(role).ToUpperInvariant(), 20, ArcUI.Heavy, MysRoles.Tint(role), TextAnchor.MiddleLeft, 110, 14, 480, 30);
                ArcUI.Fit(ArcUI.Txt(card.transform, lead.placeName, 30, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleLeft, 110, 44, 480, 44), 16);
                ArcUI.Txt(card.transform, "Find: " + lead.evidence, 21, ArcUI.Body, MysUI.InkSoft, TextAnchor.UpperLeft, 110, 92, 480, 70);
                cy += 186;
            }
            MysUI.Speech(c, 0, 580, 1760, 130, SidMysteryArt.Maria, "Maria", MysUI.Teal, new List<string> { cs.briefing != null && cs.briefing.Length > 2 ? cs.briefing[2] : "Each of you will follow a different lead." }, "Who does what?", () => Roles(s, cs, false));
        }

        static void Roles(MysScreen s, MysCase cs, bool waiting)
        {
            s.Clear();
            var c = MysUI.Frame(s, "Case " + cs.number + " · your roles", "The roles are in!");
            var t = SidMystery.Team;
            float x = 0;
            int i = 0;
            foreach (var role in MysRoles.Order)
            {
                var holder = t?.Holder(role);
                bool mine = SidMystery.Has(role);
                var lead = cs.Lead(role);
                var card = ArcUI.CardPanel(c, x, mine ? 0 : 30, 560, mine ? 560 : 520, mine ? MysRoles.Soft(role) : MysUI.Card, true, "Role " + role);
                var band = ArcUI.Panel(card.transform, MysRoles.Tint(role), 0, 0, 560, 90, SidUI.RoundLg, "Band");
                ArcUI.Emoji(band.transform, MysRoles.Emoji(role), 60, 45, 60);
                ArcUI.Txt(band.transform, MysRoles.Name(role), 40, ArcUI.Display, Color.white, TextAnchor.MiddleLeft, 110, 0, 430, 90);
                var names = t != null ? string.Join(" & ", t.members.Where(m => MysRoles.Has(m.roles, role)).Select(m => m.key == SidMystery.MyKey ? "You" : m.name)) : "";
                ArcUI.Fit(ArcUI.Txt(card.transform, string.IsNullOrEmpty(names) ? "Nobody yet" : names, 34, ArcUI.Display, MysUI.Ink, TextAnchor.MiddleLeft, 30, 110, 500, 50), 16);
                ArcUI.Txt(card.transform, MysRoles.Kind(role).ToUpperInvariant(), 18, ArcUI.Heavy, MysRoles.Tint(role), TextAnchor.MiddleLeft, 30, 166, 500, 30);
                ArcUI.Txt(card.transform, "Go to: " + lead.placeName + "\nMeet: " + lead.npc + "\nBring back: " + lead.evidence, 23, ArcUI.Body, MysUI.Ink, TextAnchor.UpperLeft, 30, 206, 500, 150);
                if (role == MysRole.Analyst && t != null && t.Two) ArcUI.Txt(card.transform, "Two investigators: you each place two slips on the dispatch grid.", 20, ArcUI.Bold, MysUI.InkSoft, TextAnchor.UpperLeft, 30, 360, 500, 60);
                if (mine)
                {
                    var tag = ArcUI.Panel(card.transform, MysUI.Gold, 380, 470, 160, 50, SidUI.Pill, "You");
                    ArcUI.Txt(tag.transform, "YOUR ROLE", 20, ArcUI.Heavy, SidUI.Hex("#5A3A0A"), TextAnchor.MiddleCenter, 0, 0, 160, 50);
                    ArcFx.Pulse(tag, 0.05f, 3f);
                }
                ArcFx.Pop(card, 0.4f, 0.15f + i * 0.2f);
                if (mine && !waiting) { var px = x + 280; SidMystery.I?.StartCoroutine(After(0.8f, () => { if (s.Alive) MysUI.Sparkle(c, px, 280, 14); })); }
                x += 600; i++;
            }
            if (!waiting) SidAudio.Play("success", 0.5f, true);
            var hint = ArcUI.Txt(c, "", 24, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleCenter, 0, 600, 1760, 40);
            Button go = null;
            Action wait = () =>
            {
                var tm = SidMystery.Team;
                var left = tm?.members.Where(m => m.connected && !m.briefed).Select(m => m.name).ToList() ?? new List<string>();
                if (hint) hint.text = left.Count == 0 ? "Off you go!" : "Waiting for " + string.Join(" and ", left) + " to finish the briefing...";
            };
            go = ArcUI.Btn(c, "Let's investigate!", () =>
            {
                SidMystery.Request(MysOp.Briefed);
                ArcUI.Enable(go, false); ArcUI.SetText(go, "Ready!");
                wait();
            }, ArcUI.Look.Sage, 680, 640, 400, 84, 30, "right");
            if (waiting) { ArcUI.Enable(go, false); ArcUI.SetText(go, "Ready!"); wait(); }
            Action redraw = null;
            redraw = () => { if (!s.Alive || !hint) { SidMystery.Changed -= redraw; return; } if (!go.interactable) wait(); };
            SidMystery.Changed += redraw;
        }

        internal static System.Collections.IEnumerator After(float seconds, Action a) { yield return new WaitForSecondsRealtime(seconds); a?.Invoke(); }

        // ================================================================================================ the Observer's looks
        public static void Look(string what)
        {
            var cs = SidMystery.Case; if (cs == null) return;
            var s = MysScreen.Open("look");
            var c = MysUI.Frame(s, "Observer · Sidney Library", what == "display" ? "The empty display case" : "The packing table", MysRoles.Tint(MysRole.Observer));
            if (what == "display")
            {
                MysUI.Polaroid(c, SidMysteryArt.Compass(false), "Exhibition photo", 80, 40, 420, 470, -4, SidUI.Hex("#3B4A5E"));
                var card = ArcUI.CardPanel(c, 580, 30, 1100, 300, SidUI.Hex("#FFFDF4"), true, "Exhibition card");
                MysUI.Kicker(card.transform, "Exhibition card", 40, 30, 600, MysUI.Teal);
                ArcUI.Txt(card.transform, cs.displayNote, 28, ArcUI.Body, MysUI.Ink, TextAnchor.UpperLeft, 40, 70, 1020, 210);
                var mark = ArcUI.CardPanel(c, 580, 360, 520, 180, Color.white, false, "Mark");
                ArcUI.Img(mark.transform, SidMysteryArt.WaveMark(), Color.white, 20, 20, 140, 140);
                ArcUI.Txt(mark.transform, "The library's wave mark: look for it on the packing label.", 24, ArcUI.Bold, MysUI.Ink, TextAnchor.MiddleLeft, 180, 0, 320, 180);
            }
            else
            {
                var desk = ArcUI.Panel(c, SidUI.Hex("#C08F5E"), 40, 30, 760, 500, SidUI.RoundLg, "Desk");
                ArcUI.Panel(desk.transform, SidUI.Hex("#C99D68"), 60, 60, 300, 220, SidUI.Round, "Box");
                ArcUI.Panel(desk.transform, SidUI.Hex("#3E6FA8"), 60, 150, 300, 30, null, "Band").sprite = null;
                ArcUI.Img(desk.transform, SidMysteryArt.WaveMark(Color.white), Color.white, 170, 130, 80, 80);
                ArcUI.Panel(desk.transform, SidUI.Hex("#2F4A6B"), 430, 80, 200, 120, SidUI.Round, "Stamp pad");
                ArcUI.Img(desk.transform, SidMysteryArt.WaveMark(), Color.white, 440, 260, 180, 180);
                ArcUI.Img(desk.transform, SidMysteryArt.Scrap(3), Color.white, 120, 320, 220, 170).rectTransform.localEulerAngles = new Vector3(0, 0, 8);
                var card = ArcUI.CardPanel(c, 860, 30, 860, 380, SidUI.Hex("#FFFDF4"), true, "Note");
                MysUI.Kicker(card.transform, "What you notice", 40, 30, 600, MysUI.Teal);
                ArcUI.Txt(card.transform, cs.tableNote, 28, ArcUI.Body, MysUI.Ink, TextAnchor.UpperLeft, 40, 70, 780, 290);
            }
            MysUI.Speech(c, 0, 560, 1760, 140, SidMysteryArt.Maria, "Maria", MysUI.Teal, new List<string> { cs.observer.hint }, "Noted!", () => s.Close());
            SidAudio.Play("paper", 0.5f, true);
        }

        // ================================================================================================ a word with Maria
        public static void Maria()
        {
            var cs = SidMystery.Case; var t = SidMystery.Team; if (cs == null || t == null) return;
            var s = MysScreen.Open("maria");
            var c = MysUI.Frame(s, "Case " + cs.number + " · " + SidMystery.PhaseLabel(t.Phase), "Maria's case file");
            float x = 0;
            foreach (var role in MysRoles.Order)
            {
                var lead = cs.Lead(role);
                bool shared = MysRoles.Has(t.clues, role);
                MysUI.Evidence(c, role, shared ? lead.evidence : "Not found yet", shared ? lead.evidenceNote : "", x, 0, 560, 250, null, !shared);
                x += 600;
            }
            string line;
            if (t.Phase == MysPhase.Recover) line = "The answer is on the board: now let's see it with our own eyes. " + cs.recoverPlaceName + ", and check the crates together!";
            else
            {
                var mine = MysRoles.Order.FirstOrDefault(r => SidMystery.Has(r) && !MysRoles.Has(t.clues, r));
                line = SidMystery.Has(mine) && !MysRoles.Has(t.clues, mine) ? cs.Lead(mine).hint : "Your clue is in, thank you! Separately the clues tell us very little. Together, they should tell us exactly where to look.";
            }
            MysUI.Speech(c, 0, 300, 1760, 220, SidMysteryArt.Maria, "Maria", MysUI.Teal, new List<string> { line }, "On it!", () => s.Close());
            var g = SidMystery.Goal();
            if (g.Has) ArcUI.Txt(c, g.text, 24, ArcUI.Bold, MysUI.InkSoft, TextAnchor.UpperCenter, 60, 560, 1640, 120);
        }
    }
}
