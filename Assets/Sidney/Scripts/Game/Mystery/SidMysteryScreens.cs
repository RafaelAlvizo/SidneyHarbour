using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The Mystery Club's screens around the case: the club board (make or join a team, ready up, start), Maria's
    /// briefing (the mystery, the three leads, the roles dealt face down and turned over), the Observer's close looks at
    /// the display case and the packing table, and a word with Maria during the case (her hint and the clues so far).</summary>
    public static class MysScreens
    {
        const float RX = 730, RW = 1080;          // the column right of Maria

        // ================================================================================================ the club board
        public static void Club()
        {
            var s = MysScreen.Open("club");
            bool first = true;
            Action redraw = null;
            redraw = () => { if (!s.Alive) { SidMystery.Changed -= redraw; return; } DrawClub(s, false); };
            SidMystery.Changed += redraw;
            DrawClub(s, first);
            if (SidMystery.Online && SidMystery.Town == null) SidNetPlayer.MysteryRequest(MysOp.Hello, 0, SidSave.State?.mysteryTeam ?? "");
        }

        static void DrawClub(MysScreen s, bool enter)
        {
            s.Clear();
            var cs = SidMystery.Showing;
            var team = SidMystery.Team;
            var root = MysUI.Scene(s, "library", team != null && team.Phase > MysPhase.Lobby ? MysUI.StepOf(team.Phase) : -1, true, team == null || team.Phase == MysPhase.Lobby ? "This week's case" : null);
            if (cs == null) { MysUI.Maria(s, root, "There's no case pinned up this week. Check back soon!", null, null, ArcUI.Look.Sage, enter); return; }
            CaseCard(root, cs);
            if (!SidMystery.Available) { Offline(s, root, enter); return; }
            if (team == null) { Teams(s, root, cs, enter); return; }
            switch (team.Phase)
            {
                case MysPhase.Lobby: Lobby(s, root, team, enter); break;
                case MysPhase.Complete: Done(s, root, team, cs, enter); break;
                default: Ongoing(s, root, team, cs, enter); break;
            }
        }

        /// <summary>This week's mystery: the missing thing, the case's name and one line about it.</summary>
        static void CaseCard(Transform root, MysCase cs)
        {
            var p = MysUI.Panel(root, RX, 150, RW, 250, "The Mystery");
            var tile = ArcUI.Panel(p, SidUI.Hex("#33466B"), 36, 44, 180, 180, SidUI.RoundLg, "Picture");
            var pic = ArcUI.Img(tile.transform, SidMysteryArt.Compass(false), Color.white, 16, 16, 148, 148);
            ArcFx.Bob(pic, 4, 0.7f);
            var stamp = ArcUI.Panel(p, SidUI.Hex("#D9534F"), 96, 176, 150, 44, SidUI.Round, "Missing");
            ArcUI.Txt(stamp.transform, "MISSING", 24, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 150, 44);
            stamp.rectTransform.localEulerAngles = new Vector3(0, 0, -8);
            MysUI.Kicker(p, "Case " + cs.number, 250, 40, 400, MysUI.NavySoft);
            ArcUI.Fit(ArcUI.Txt(p, cs.title, 42, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, 250, 68, RW - 290, 58), 22);
            ArcUI.Fit(ArcUI.Txt(p, cs.tagline, 24, ArcUI.Body, MysUI.Ink, TextAnchor.UpperLeft, 250, 128, RW - 290, 60), 16);
            float x = 250;
            foreach (var (emoji, text, w) in new[] { ("party", "2 or 3 players", 230f), ("hourglass", "15 to 20 minutes", 250f), ("heart", "No timer", 170f) })
            {
                ArcUI.Badge(p, emoji, text, x, 192, w, 44); x += w + 12;
            }
        }

        static void Offline(MysScreen s, RectTransform root, bool enter)
        {
            var p = MysUI.Panel(root, RX, 440, RW, 300, "Solved Together", "party");
            ArcUI.Txt(p, "The Mystery Club meets in online towns: every case needs two or three investigators.", 28, ArcUI.Bold, MysUI.Navy, TextAnchor.MiddleCenter, 60, 60, RW - 120, 90);
            ArcUI.Txt(p, "Choose Play on the title screen, then invite a friend or join a public town.", 24, ArcUI.Body, MysUI.Ink, TextAnchor.MiddleCenter, 60, 160, RW - 120, 80);
            MysUI.Maria(s, root, "Mysteries are best solved together. Come back with a friend or two!", null, null, ArcUI.Look.Sage, enter);
        }

        static void Teams(MysScreen s, RectTransform root, MysCase cs, bool enter)
        {
            var p = MysUI.Panel(root, RX, 440, RW, 300, "Teams in Town", "party");
            var open = (SidMystery.Town?.teams ?? new List<MysTeam>()).Where(t => t.members.Count < 3 && (t.Phase == MysPhase.Lobby || (t.Phase < MysPhase.Complete && t.orphanRoles != 0))).Take(2).ToList();
            if (open.Count == 0)
            {
                ArcUI.Emoji(p, "magnifier", 150, 160, 110);
                ArcUI.Txt(p, "No team is gathering yet.", 34, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, 250, 96, RW - 300, 50);
                ArcUI.Txt(p, "Start one, and everyone in town will see it here.", 25, ArcUI.Body, MysUI.Ink, TextAnchor.MiddleLeft, 250, 150, RW - 300, 44);
            }
            float y = 52;
            foreach (var t in open)
            {
                var row = ArcUI.Panel(p, Color.white, 30, y, RW - 60, 108, SidUI.RoundLg, "Team row");
                var o = row.gameObject.AddComponent<Outline>(); o.effectColor = MysUI.Tan; o.effectDistance = new Vector2(2, -2);
                var lead = t.members.FirstOrDefault(m => m.key == t.leader) ?? t.members[0];
                MysUI.Avatar(row.transform, lead, MysUI.Tan, 62, 54, 80);
                ArcUI.Fit(ArcUI.Txt(row.transform, lead.name + "'s team", 30, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, 120, 12, 560, 44), 16);
                bool help = t.Phase != MysPhase.Lobby;
                ArcUI.Fit(ArcUI.Txt(row.transform, (help ? "On the case · needs a " + MysRoles.Names(t.orphanRoles) : t.members.Count + " of 3 · " + string.Join(", ", t.members.Select(m => m.name))), 22, ArcUI.Body, MysUI.Ink, TextAnchor.MiddleLeft, 120, 56, 600, 36), 12);
                var id = t.id;
                ArcUI.Btn(row.transform, help ? "Help out" : "Join", () => SidMystery.Request(MysOp.Join, 0, id), help ? ArcUI.Look.Gold : ArcUI.Look.Sage, RW - 60 - 250, 18, 230, 72, 28, "plus");
                y += 122;
            }
            ArcUI.Btn(root, "Ask in town chat", () => Invite(null), ArcUI.Look.Cream, MysUI.W - 30 - 500 - 350, MysUI.H - 30 - 88, 330, 80, 26, null, "envelope");
            MysUI.Cta(root, "Start a team", () => SidMystery.Request(MysOp.Create));
            MysUI.Maria(s, root, "A new case is on the board! Gather two or three investigators, and I'll tell you all about it.", null, null, ArcUI.Look.Sage, enter);
        }

        static void Invite(MysTeam t)
        {
            var cs = SidMystery.Showing;
            string msg = t == null ? "Anyone up for a Mystery Club case? Meet me at the club board in the Sidney Library!"
                : "Mystery Club: our team needs " + (3 - t.members.Count) + " more for “" + (cs?.title ?? "a case") + "”. Join us at the club board in the Sidney Library (phone, Mystery tab)!";
            if (SidChat.Send(msg)) SidHUD.I?.Toast("Sent to the town chat.", SidUI.Sage, 3);
        }

        static void Lobby(MysScreen s, RectTransform root, MysTeam t, bool enter)
        {
            var me = SidMystery.Me; bool lead = t.leader == SidMystery.MyKey;
            var p = MysUI.Panel(root, RX, 440, RW, 300, "Your Team", "party");
            for (int i = 0; i < 3; i++)
            {
                float x = 30 + i * 345;
                if (i < t.members.Count)
                {
                    var m = t.members[i]; bool mine = m.key == SidMystery.MyKey;
                    var seat = ArcUI.Panel(p, mine ? SidUI.Hex("#EEF8F1") : Color.white, x, 50, 330, 186, SidUI.RoundLg, "Seat");
                    var o = seat.gameObject.AddComponent<Outline>(); o.effectColor = m.ready ? MysUI.Good : MysUI.Tan; o.effectDistance = new Vector2(3, -3);
                    MysUI.Avatar(seat.transform, m, m.ready ? MysUI.Good : MysUI.Tan, 70, 70, 100);
                    ArcUI.Fit(ArcUI.Txt(seat.transform, m.name + (mine ? " (you)" : ""), 28, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, 134, 24, 186, 44), 14);
                    ArcUI.Txt(seat.transform, m.key == t.leader ? "Team leader" : "Investigator", 20, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleLeft, 134, 66, 186, 30);
                    var st = ArcUI.Panel(seat.transform, m.ready ? MysUI.Good : SidUI.Hex("#F3E7D2"), 20, 132, 290, 40, SidUI.Pill, "Ready");
                    ArcUI.Txt(st.transform, !m.connected ? "Away" : m.ready ? "Ready!" : "Getting ready…", 22, ArcUI.Heavy, m.ready ? Color.white : MysUI.InkSoft, TextAnchor.MiddleCenter, 0, 0, 290, 40);
                    if (m.ready) { var c = ArcUI.Icon(st.transform, "check", Color.white, 60, 20, 24); if (enter) ArcFx.Pop(c, 0.3f); }
                }
                else
                {
                    var seat = ArcUI.Img(p, SidArcadeArt.DashedBox(), MysUI.Tan, x, 50, 330, 186, false); seat.type = Image.Type.Sliced;
                    ArcUI.Icon(seat.transform, "plus", MysUI.Tan, 165, 70, 60);
                    ArcUI.Txt(seat.transform, i < SidMysteryHost.MinTeam ? "Waiting for an investigator" : "Open seat", 22, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleCenter, 16, 110, 298, 60);
                }
            }
            bool ready = me != null && me.ready;
            bool can = t.members.Count >= SidMysteryHost.MinTeam && t.members.All(m => m.ready && m.connected);
            string status = t.members.Count < SidMysteryHost.MinTeam ? "A case needs at least two investigators." : can ? (lead ? "Everyone is ready!" : "Everyone is ready: the leader starts the case.") : "Waiting for everyone to be ready.";
            ArcUI.Txt(p, status, 22, ArcUI.Bold, MysUI.InkSoft, TextAnchor.MiddleCenter, 30, 246, RW - 60, 36);
            float by = MysUI.H - 30 - 88;
            ArcUI.Btn(root, "Leave", () => SidMystery.Request(MysOp.Leave), ArcUI.Look.Coral, RX, by, 170, 80, 25, "cross");
            ArcUI.Btn(root, "Invite", () => Invite(t), ArcUI.Look.Cream, RX + 182, by, 170, 80, 25, null, "envelope");
            if (!ready) MysUI.Cta(root, "I'm ready!", () => SidMystery.Request(MysOp.Ready, 1));
            else
            {
                ArcUI.Btn(root, "Not ready", () => SidMystery.Request(MysOp.Ready, 0), ArcUI.Look.Cream, RX + 364, by, 200, 80, 25, "undo");
                if (lead)
                {
                    var b = MysUI.Cta(root, "Start the case", () => SidMystery.Request(MysOp.Start), ArcUI.Look.Gold);
                    ArcUI.Enable(b, can);
                }
            }
            MysUI.Maria(s, root, lead && can ? "Everyone's here! Start the case whenever you like." : t.members.Count < SidMysteryHost.MinTeam ? "We need one more investigator. Invite a friend!" : "Press I'm ready! Roles are dealt when the case starts.", null, null, ArcUI.Look.Sage, enter);
        }

        static void Ongoing(MysScreen s, RectTransform root, MysTeam t, MysCase cs, bool enter)
        {
            var p = MysUI.Panel(root, RX, 440, RW, 300, "On the Case");
            float y = 50;
            foreach (var m in t.members)
            {
                var role = MysRoles.Order.FirstOrDefault(x => MysRoles.Has(m.roles, x));
                bool done = m.roles != 0 && MysRoles.Order.Where(x => MysRoles.Has(m.roles, x)).All(x => MysRoles.Has(t.clues, x));
                MysUI.RoleChip(p, role, m.name + (m.connected ? "" : " (away)") + (MysRoles.Names(m.roles).Contains("+") ? " · " + MysRoles.Names(m.roles) : ""), 30, y, RW - 60, done, m.key == SidMystery.MyKey);
                y += 66;
            }
            var next = SidMystery.Step();
            ArcUI.Fit(ArcUI.Txt(p, next.Has ? "Next: " + next.text + (string.IsNullOrEmpty(next.place) ? "" : " · " + next.place) : SidMystery.PhaseLabel(t.Phase) + " · Clues " + t.ClueCount + "/3", 24, ArcUI.Heavy, MysUI.NavySoft, TextAnchor.MiddleCenter, 30, 250, RW - 60, 36), 14);
            ArcUI.ConfirmBtn(root, "Leave the case", "Tap again to leave", () => SidMystery.Request(MysOp.Leave), RX, MysUI.H - 30 - 88, 320, "cross");
            MysUI.Cta(root, "Continue", () => { s.Close(); SidMystery.UseBoard(); });
            MysUI.Maria(s, root, "Your team is on the case. Shall we carry on?", null, null, ArcUI.Look.Sage, enter);
        }

        static void Done(MysScreen s, RectTransform root, MysTeam t, MysCase cs, bool enter)
        {
            var p = MysUI.Panel(root, RX, 440, RW, 300, "Case Solved!", "trophy");
            ArcUI.Emoji(p, "trophy", 150, 150, 150);
            ArcUI.Fit(ArcUI.Txt(p, "Well done, " + string.Join(", ", t.members.Select(m => m.name)) + "!", 34, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, 260, 70, RW - 300, 54), 18);
            ArcUI.Txt(p, cs.nextTeaser ?? "A new case will be pinned up soon.", 25, ArcUI.Body, MysUI.Ink, TextAnchor.UpperLeft, 260, 134, RW - 300, 100);
            bool lead = t.leader == SidMystery.MyKey || !t.members.Any(m => m.key == t.leader && m.connected);
            ArcUI.Btn(root, "Leave the team", () => SidMystery.Request(MysOp.Leave), ArcUI.Look.Cream, RX, MysUI.H - 30 - 88, 320, 80, 26, "home");
            var again = MysUI.Cta(root, "Play again", () => SidMystery.Request(MysOp.Replay), ArcUI.Look.Gold);
            ArcUI.Enable(again, lead);
            MysUI.Maria(s, root, "Our Harbour Helpers! The compass is safely back on show.", null, null, ArcUI.Look.Sage, enter);
        }

        // ================================================================================================ the briefing
        public static void Briefing()
        {
            var cs = SidMystery.Case; var t = SidMystery.Team;
            if (cs == null || t == null) return;
            var s = MysScreen.Open("briefing", null, false);
            if (SidMystery.Me != null && SidMystery.Me.briefed) { Deal(s, cs, true); return; }
            Intro(s, cs);
        }

        /// <summary>What is missing, what we know, and the three leads: one new thing with each of Maria's lines.</summary>
        static void Intro(MysScreen s, MysCase cs)
        {
            s.Clear();
            var root = MysUI.Scene(s, "library", 0);
            var p = MysUI.Panel(root, RX, 150, RW, 300, "The Mystery");
            var photo = MysUI.Polaroid(p, SidMysteryArt.Compass(false), "The " + cs.item, 40, 36, 230, 250, -4, SidUI.Hex("#33466B"));
            var stamp = ArcUI.Panel(p, SidUI.Hex("#D9534F"), 150, 30, 150, 44, SidUI.Round, "Missing");
            ArcUI.Txt(stamp.transform, "MISSING", 24, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 0, 0, 150, 44);
            stamp.rectTransform.localEulerAngles = new Vector3(0, 0, 9);
            ArcFx.Pop(stamp, 0.35f, 0.5f);
            ArcUI.Txt(p, "The <color=#D9534F>" + cs.item + "</color> is missing from the library's exhibition!", 38, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, 320, 40, RW - 370, 130);
            var lines = cs.briefing != null && cs.briefing.Length > 0 ? cs.briefing.ToList() : new List<string> { "The compass is missing." };
            bool noted = false, stepped = false;
            MysUI.Maria(s, root, lines, "Deal the roles", () => Deal(s, cs, false), i =>
            {
                if (i >= 1 && !noted)
                {
                    noted = true;
                    var note = ArcUI.Panel(p, MysUI.Sky, 320, 180, RW - 370, 90, SidUI.RoundLg, "What we know");
                    var o = note.gameObject.AddComponent<Outline>(); o.effectColor = MysUI.SkyLine; o.effectDistance = new Vector2(2, -2);
                    ArcUI.Emoji(note.transform, "wave", 46, 45, 50);
                    ArcUI.Fit(ArcUI.Txt(note.transform, cs.itemNote, 24, ArcUI.Bold, MysUI.Navy, TextAnchor.MiddleLeft, 88, 6, RW - 370 - 106, 78), 16);
                    ArcFx.Pop(note, 0.35f);
                    SidAudio.Play("paper", 0.5f, true);
                }
                if (i >= 2 && !stepped)
                {
                    stepped = true;
                    var next = MysUI.Panel(root, RX, 500, RW, 250, "Our Next Step", "magnifier");
                    float x = 30;
                    foreach (var role in MysRoles.Order)
                    {
                        var lead = cs.Lead(role);
                        var tile = ArcUI.Panel(next, MysRoles.Soft(role), x, 52, 330, 170, SidUI.RoundLg, "Lead " + role);
                        var o = tile.gameObject.AddComponent<Outline>(); o.effectColor = MysRoles.Tint(role); o.effectDistance = new Vector2(2, -2);
                        ArcUI.Emoji(tile.transform, MysRoles.Emoji(role), 52, 56, 62);
                        ArcUI.Fit(ArcUI.Txt(tile.transform, lead.Task, 25, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, 96, 14, 222, 84), 15).horizontalOverflow = HorizontalWrapMode.Wrap;
                        var tag = ArcUI.Panel(tile.transform, MysRoles.Tint(role), 20, 114, 290, 40, SidUI.Pill, "Place");
                        ArcUI.Fit(ArcUI.Txt(tile.transform, lead.placeName, 20, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 30, 114, 270, 40), 11);
                        ArcFx.Pop(tile, 0.3f, 0.1f + (int)role * 0.15f);
                        x += 345;
                    }
                    ArcFx.Pop(next, 0.3f);
                    SidAudio.Play("paper", 0.5f, true);
                }
            });
        }

        /// <summary>The roles: three cards dealt face down, turned over one by one.  The host dealt them at random when
        /// the case started; this is everyone finding out.  <paramref name="waiting"/>: we have seen this already.</summary>
        static void Deal(MysScreen s, MysCase cs, bool waiting)
        {
            s.Clear();
            var root = MysUI.Scene(s, "library", 0);
            var t = SidMystery.Team;
            var p = MysUI.Panel(root, RX, 150, RW, 590, "Your Roles", "puzzle");
            const float CW = 330, CH = 480;
            var cards = new List<RectTransform>();
            int n = 0;
            foreach (var role in MysRoles.Order)
            {
                int k = n++;
                var home = new Vector2(30 + k * 345, 56);
                var card = ArcUI.Box(p, "Role card " + role, home.x, home.y, CW, CH);
                card.pivot = new Vector2(0.5f, 0.5f); card.anchoredPosition = new Vector2(home.x + CW / 2, -(home.y + CH / 2));
                cards.Add(card);
                if (waiting) { RoleFront(card, cs, t, role, CW, CH); continue; }
                RoleBack(card, CW, CH);
                // dealt from the middle of the table, then turned over one after another
                var to = card.anchoredPosition; var from = new Vector2(RW / 2, -(home.y + CH / 2) - 30);
                card.anchoredPosition = from; card.localEulerAngles = new Vector3(0, 0, (k - 1) * 7);
                MysAnim.Run(card, 0.35f, e => { float q = MysAnim.Ease(e); card.anchoredPosition = Vector2.Lerp(from, to, q); card.localEulerAngles = new Vector3(0, 0, (k - 1) * 7 * (1 - q)); }, () => SidAudio.Play("place", 0.4f, true), 0.25f + k * 0.18f);
                MysUI.Flip(card, () => { SidUI.Clear(card); RoleFront(card, cs, t, role, CW, CH); }, 1.3f + k * 0.55f, () =>
                {
                    if (SidMystery.Has(role)) { MysUI.Sparkle(p, card.anchoredPosition.x, -card.anchoredPosition.y - 60, 14); SidAudio.Play("chime_soft", 0.5f, true); }
                });
            }
            var hint = ArcUI.Txt(root, "", 24, ArcUI.Bold, Color.white, TextAnchor.MiddleRight, RX, MysUI.H - 30 - 96, RW - 540, 96);
            var sh = hint.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.6f); sh.effectDistance = new Vector2(0, -2);
            Button go = null;
            Action wait = () =>
            {
                var tm = SidMystery.Team;
                var left = tm?.members.Where(m => m.connected && !m.briefed).Select(m => m.name).ToList() ?? new List<string>();
                if (hint) hint.text = left.Count == 0 ? "Off you go!" : "Waiting for " + string.Join(" and ", left) + "…";
            };
            Action offer = () =>
            {
                if (!root) return;
                go = MysUI.Cta(root, "Start Investigation", () =>
                {
                    SidMystery.Request(MysOp.Briefed);
                    ArcUI.Enable(go, false); ArcUI.SetText(go, "Ready!");
                    wait();
                });
                if (waiting) { ArcUI.Enable(go, false); ArcUI.SetText(go, "Ready!"); wait(); }
            };
            if (waiting) offer(); else { MysAnim.Later(root, 1.3f + 3 * 0.55f + 0.3f, offer); SidAudio.Play("paper", 0.4f, true); }
            Action redraw = null;
            redraw = () => { if (!s.Alive || !hint) { SidMystery.Changed -= redraw; return; } if (go && !go.interactable) wait(); };
            SidMystery.Changed += redraw;
            MysUI.Maria(s, root, t != null && t.Two ? "Find your card! You'll share the Analyst's records between you." : "Find your card! It says what to do and where to go.", null, null, ArcUI.Look.Sage, !waiting);
        }

        static void RoleBack(RectTransform card, float w, float h)
        {
            ArcUI.Shadow(card, 0, 0, w, h, 0.25f, 14);
            var back = ArcUI.Panel(card, MysUI.Navy, 0, 0, w, h, SidUI.RoundLg, "Back");
            var st = ArcUI.Img(back.transform, SidArcadeArt.Outline(30, 3), ArcUI.A(Color.white, 0.5f), 12, 12, w - 24, h - 24, false); st.type = Image.Type.Sliced;
            var disc = ArcUI.Panel(back.transform, SidUI.Hex("#3D5C92"), 0, 0, 180, 180, SidUI.Circle, "Disc"); disc.rectTransform.CC(w / 2, h / 2 - 20, 180, 180);
            ArcUI.Emoji(disc.transform, "magnifier", 90, 90, 110);
            ArcUI.Txt(back.transform, "?", 60, ArcUI.Display, ArcUI.A(Color.white, 0.85f), TextAnchor.MiddleCenter, 0, h - 150, w, 80);
        }

        static void RoleFront(RectTransform card, MysCase cs, MysTeam t, MysRole role, float w, float h)
        {
            bool mine = SidMystery.Has(role);
            var lead = cs.Lead(role);
            ArcUI.Shadow(card, 0, 0, w, h, 0.25f, 14);
            var edge = ArcUI.Panel(card, mine ? MysUI.Gold : MysRoles.Tint(role), 0, 0, w, h, SidUI.RoundLg, "Edge");
            var face = ArcUI.Panel(edge.transform, mine ? Color.white : MysRoles.Soft(role), 5, 5, w - 10, h - 10, SidUI.RoundLg, "Front");
            var f = face.transform; float fw = w - 10;
            var band = ArcUI.Panel(f, MysRoles.Tint(role), 0, 0, fw, 66, SidUI.RoundLg, "Band");
            ArcUI.Panel(f, MysRoles.Tint(role), 0, 34, fw, 32, null, "Band foot").sprite = null;
            ArcUI.Emoji(f, MysRoles.Emoji(role), 40, 33, 44);
            ArcUI.Fit(ArcUI.Txt(f, MysRoles.Name(role), 34, ArcUI.Display, Color.white, TextAnchor.MiddleLeft, 74, 0, fw - 84, 66), 18);
            MysUI.RoleFace(f, t, role, fw / 2, 158, 164);
            var names = t != null ? string.Join(" & ", t.members.Where(m => MysRoles.Has(m.roles, role)).Select(m => m.key == SidMystery.MyKey ? "You" : m.name)) : "";
            var who = ArcUI.Panel(f, mine ? MysUI.Gold : MysRoles.Tint(role), 30, 248, fw - 60, 46, SidUI.Pill, "Player");
            ArcUI.Fit(ArcUI.Txt(who.transform, string.IsNullOrEmpty(names) ? "Nobody yet" : names, 26, ArcUI.Display, mine ? SidUI.Hex("#5A3A0A") : Color.white, TextAnchor.MiddleCenter, 14, 0, fw - 88, 46), 13);
            ArcUI.Fit(ArcUI.Txt(f, lead.Task, 27, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleCenter, 16, 304, fw - 32, 80), 16).horizontalOverflow = HorizontalWrapMode.Wrap;
            ArcUI.Icon(f, "home", MysUI.NavySoft, 34, 418, 26);
            ArcUI.Fit(ArcUI.Txt(f, lead.placeName, 21, ArcUI.Bold, MysUI.NavySoft, TextAnchor.MiddleLeft, 54, 398, fw - 68, 40), 12);
            if (mine)
            {
                var tag = ArcUI.Panel(card, SidUI.Hex("#D9534F"), w - 150, -16, 160, 44, SidUI.Pill, "You");
                ArcUI.Txt(tag.transform, "YOUR ROLE", 20, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 160, 44);
                tag.rectTransform.localEulerAngles = new Vector3(0, 0, 6);
            }
        }

        internal static System.Collections.IEnumerator After(float seconds, Action a) { yield return new WaitForSecondsRealtime(seconds); a?.Invoke(); }

        // ================================================================================================ the Observer's looks
        /// <summary>A close look at the display case or the packing table: three things to find in the picture, each a
        /// short note.  Finding all three is the Observer's step.</summary>
        public static void Look(string what)
        {
            var cs = SidMystery.Case ?? SidMystery.Showing; if (cs == null) return;
            bool display = what == "display";
            var s = MysScreen.Open("look");
            var root = MysUI.Scene(s, display ? "library" : "table", 1);
            var finds = (display ? cs.displayFinds : cs.tableFinds) ?? new MysFind[0];
            if (finds.Length == 0)
                finds = display
                    ? new[] { new MysFind { label = "The empty cushion", note = "No broken glass, no scratches. Nobody forced the case open." }, new MysFind { label = "The exhibition card", note = cs.displayNote }, new MysFind { label = "A pencilled note", note = "Packed for safekeeping. Not for delivery!" } }
                    : new[] { new MysFind { label = "The stamp pad", note = "Still damp: parcels were packed here this morning." }, new MysFind { label = "The collection note", note = cs.tableNote }, new MysFind { label = "A torn corner", note = "The rest of this label must be in the recycling basket." } };
            // the picture
            const float PX = 40, PY = 150, PW = 1050, PH = 590;
            RectTransform pic;
            Vector2[] spots;
            if (display)
            {
                pic = MysUI.Panel(root, PX, PY, PW, PH, "The Empty Display Case", "magnifier", SidUI.Hex("#F3E4CC"));
                DrawDisplay(pic, cs, PW, PH);
                spots = new[] { SidMysteryArt.DisplayCase(false) ? new Vector2(525, 214) : new Vector2(525, 300), new Vector2(852, 388), new Vector2(190, 440) };
            }
            else
            {
                pic = ArcUI.Box(root, "Table", PX, PY, PW, PH);
                MysUI.Tab(pic, PW / 2, 0, "The Packing Table", "magnifier");
                DrawTable(pic, cs, PW, PH);
                spots = new[] { new Vector2(600, 190), new Vector2(880, 420), new Vector2(214, 492) };
            }
            // what we notice
            var notes = MysUI.Panel(root, 1120, PY, 690, PH, "What You Notice");
            var slots = new RectTransform[3];
            for (int i = 0; i < 3; i++)
            {
                var slot = ArcUI.Img(notes, SidArcadeArt.DashedBox(), MysUI.Tan, 30, 48 + i * 176, 630, 160, false); slot.type = Image.Type.Sliced;
                ArcUI.Txt(slot.transform, "?", 60, ArcUI.Display, MysUI.Tan, TextAnchor.MiddleCenter, 0, 0, 630, 160);
                slots[i] = slot.rectTransform;
            }
            var hint = MysUI.Hint(root, "Search the picture with your magnifying glass. Three things to find!", MysUI.W - 60 - 350);
            int found = 0; var hits = new Button[3]; var got = new bool[3];
            MysLens lens = null;
            for (int i = 0; i < 3 && i < finds.Length; i++)
            {
                int k = i;
                hits[i] = MysUI.Hotspot(pic, spots[i].x, spots[i].y, 120, () =>
                {
                    got[k] = true; found++;
                    if (lens) lens.Found(k);
                    var slot = slots[found - 1];
                    SidUI.Clear(slot); slot.GetComponent<Image>().enabled = false;
                    var card = ArcUI.Panel(slot, Color.white, 0, 0, 630, 160, SidUI.RoundLg, "Note");
                    var o = card.gameObject.AddComponent<Outline>(); o.effectColor = MysRoles.Tint(MysRole.Observer); o.effectDistance = new Vector2(3, -3);
                    ArcUI.Emoji(card.transform, "magnifier", 52, 80, 60);
                    ArcUI.Fit(ArcUI.Txt(card.transform, finds[k].label, 28, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleLeft, 100, 14, 510, 42), 16);
                    ArcUI.Fit(ArcUI.Txt(card.transform, finds[k].note, 22, ArcUI.Body, MysUI.Ink, TextAnchor.UpperLeft, 100, 58, 510, 92), 14);
                    ArcFx.Pop(card, 0.3f);
                    if (found < 3) { MysUI.Say(hint, found == 1 ? "Good eye! Two more to find." : "One more. Keep looking!"); return; }
                    if (display) SidMystery.lookedDisplay = true; else SidMystery.lookedTable = true;
                    MysUI.Say(hint, display ? "Packed away, not snatched! Now look at the packing table." : "A torn label… Search the recycling basket!");
                    MysUI.Cta(root, "Noted!", () => s.Close(), ArcUI.Look.Sage, 310);
                    SidAudio.Play("success", 0.5f, true);
                });
            }
            lens = MysLens.On(pic, hits);
            MysAuto.Step = () =>
            {
                if (!s.Alive) return;
                for (int i = 0; i < 3; i++) if (!got[i] && hits[i]) { hits[i].onClick.Invoke(); return; }
                s.Close();
            };
            SidAudio.Play("paper", 0.5f, true);
        }

        /// <summary>The display case close up: the plinth, the glass, the empty cushion, the exhibition card and a note.</summary>
        static void DrawDisplay(RectTransform p, MysCase cs, float w, float h)
        {
            var wall = ArcUI.Panel(p, SidUI.Hex("#EAD7B8"), 20, 20, w - 40, h - 40, SidUI.RoundLg, "Wall");
            ArcUI.Panel(wall.transform, SidUI.Hex("#C99D68"), 0, h - 150, w - 40, 110, null, "Floor").sprite = null;
            ArcUI.Panel(wall.transform, SidUI.Hex("#B88955"), 0, h - 150, w - 40, 8, null, "Skirting").sprite = null;
            // the exhibition photo on the wall
            MysUI.Polaroid(p, SidMysteryArt.Compass(false), "Exhibition photo", 70, 60, 210, 240, -5, SidUI.Hex("#33466B"));
            var render = SidMysteryArt.DisplayCase(false);
            if (render)
            {
                // the modelled case, as it stands in the library: 405 x 540, its cushion at (525, 214)
                ArcUI.Shadow(p, 360, 520, 330, 50, 0.3f, 30);
                ArcUI.Img(p, render, Color.white, 322, 26, 405, 540);
                var gap = ArcUI.Img(p, SidUI.Ring, ArcUI.A(Color.white, 0.7f), 480, 169, 90, 90); ArcFx.Pulse(gap, 0.05f, 2f);
            }
            else DrawnCase(p);
            // the exhibition card on its stand
            var card = ArcUI.Panel(p, SidUI.Hex("#FFFDF4"), 760, 318, 190, 140, SidUI.Round, "Exhibition card");
            var co = card.gameObject.AddComponent<Outline>(); co.effectColor = SidUI.Hex("#C9973A"); co.effectDistance = new Vector2(3, -3);
            ArcUI.Img(card.transform, SidMysteryArt.WaveMark(), Color.white, 65, 10, 60, 60);
            ArcUI.Txt(card.transform, "THE HARBOUR\nCOMPASS", 17, ArcUI.Heavy, SidMysteryArt.Navy, TextAnchor.MiddleCenter, 6, 72, 178, 56);
            card.rectTransform.localEulerAngles = new Vector3(0, 0, 4);
            ArcUI.Panel(p, SidUI.Hex("#8A5E3B"), 846, 452, 14, 108, null, "Stand").sprite = null;
            // the pencilled note
            var note = ArcUI.Panel(p, SidUI.Hex("#FFE9A8"), 110, 372, 170, 140, SidUI.Round, "Sticky note");
            for (int i = 0; i < 4; i++) ArcUI.Panel(note.transform, ArcUI.A(SidMysteryArt.Navy, 0.45f), 18, 30 + i * 24, i == 3 ? 80 : 134, 4, SidUI.Pill, "Scribble");
            note.rectTransform.localEulerAngles = new Vector3(0, 0, -6);
        }

        /// <summary>The display case drawn from simple shapes (a build without its picture).</summary>
        static void DrawnCase(RectTransform p)
        {
            ArcUI.Panel(p, SidUI.Hex("#6B4630"), 370, 370, 310, 190, SidUI.Round, "Plinth");
            ArcUI.Panel(p, SidUI.Hex("#8A5E3B"), 350, 350, 350, 34, SidUI.Round, "Plinth top");
            ArcUI.Panel(p, SidUI.Hex("#8E2F3A"), 420, 312, 210, 46, SidUI.RoundLg, "Cushion");
            ArcUI.Panel(p, SidUI.Hex("#A63B48"), 430, 316, 190, 22, SidUI.Pill, "Cushion top");
            var ghost = ArcUI.Img(p, SidUI.Ring, ArcUI.A(Color.white, 0.55f), 480, 256, 90, 90); ArcFx.Pulse(ghost, 0.05f, 2f);
            var glass = ArcUI.Panel(p, ArcUI.A(Color.white, 0.22f), 372, 110, 306, 244, SidUI.Round, "Glass");
            var go = glass.gameObject.AddComponent<Outline>(); go.effectColor = ArcUI.A(SidUI.Hex("#C9973A"), 0.95f); go.effectDistance = new Vector2(4, -4);
            ArcUI.Panel(p, ArcUI.A(Color.white, 0.35f), 392, 126, 26, 170, SidUI.Pill, "Shine").rectTransform.localEulerAngles = new Vector3(0, 0, -8);
        }

        /// <summary>The packing table from above: a wave-marked parcel, the stamp pad and its stamp, paperwork, the
        /// delivery team's note and a torn corner of a label.</summary>
        static void DrawTable(RectTransform p, MysCase cs, float w, float h)
        {
            ArcUI.Shadow(p, 90, 300, 270, 200, 0.25f, 16);
            var parcel = ArcUI.Img(p, SidMysteryArt.Parcel(), Color.white, 60, 60, 330, 330);
            parcel.rectTransform.localEulerAngles = new Vector3(0, 0, 5);
            // twine
            var twine = ArcUI.Img(p, SidUI.Ring, SidUI.Hex("#D9C29A"), 400, 380, 120, 120); twine.rectTransform.localScale = new Vector3(1, 0.8f, 1);
            ArcUI.Img(p, SidUI.Ring, SidUI.Hex("#C9B085"), 416, 394, 88, 88);
            // the stamp pad and the stamp
            ArcUI.Shadow(p, 500, 120, 220, 140, 0.25f, 12);
            ArcUI.Panel(p, SidUI.Hex("#263B58"), 500, 120, 220, 140, SidUI.RoundLg, "Stamp pad");
            var ink = ArcUI.Panel(p, SidUI.Hex("#3E6FA8"), 516, 136, 188, 108, SidUI.Round, "Ink");
            ArcUI.Img(ink.transform, SidMysteryArt.WaveMark(ArcUI.A(Color.white, 0.5f)), Color.white, 54, 14, 80, 80);
            var stamp = ArcUI.Panel(p, SidUI.Hex("#8A5E3B"), 760, 100, 110, 110, SidUI.Circle, "Stamp");
            ArcUI.Panel(stamp.transform, SidUI.Hex("#A9774C"), 16, 16, 78, 78, SidUI.Circle, "Stamp top");
            ArcUI.Img(p, SidMysteryArt.WaveMark(), ArcUI.A(Color.white, 0.75f), 890, 140, 110, 110).rectTransform.localEulerAngles = new Vector3(0, 0, 14);
            // paperwork
            var sheet = ArcUI.Img(p, SidMysteryArt.Scrap(0), Color.white, 480, 320, 280, 224, false); sheet.rectTransform.localEulerAngles = new Vector3(0, 0, -7);
            var sheet2 = ArcUI.Img(p, SidMysteryArt.Scrap(5), Color.white, 560, 380, 250, 200, false); sheet2.rectTransform.localEulerAngles = new Vector3(0, 0, 9);
            // the delivery team's note
            var note = ArcUI.Panel(p, SidUI.Hex("#FFE9A8"), 800, 340, 170, 160, SidUI.Round, "Collection note");
            ArcUI.Txt(note.transform, "Collected\nthis morning.\nIn a rush!", 22, SidUI.Hand ?? ArcUI.Bold, SidMysteryArt.Navy, TextAnchor.MiddleCenter, 8, 8, 154, 144);
            note.rectTransform.localEulerAngles = new Vector3(0, 0, 5);
            // a torn corner of a label
            var corner = ArcUI.Img(p, SidMysteryArt.LabelHalf(true), Color.white, 150, 430, 150, 138, false);
            corner.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            ArcUI.Img(corner.transform, SidMysteryArt.WaveMark(), Color.white, 14, 20, 40, 40);
            corner.rectTransform.localEulerAngles = new Vector3(0, 0, -16);
        }

        // ================================================================================================ a word with Maria
        public static void Maria()
        {
            var cs = SidMystery.Case; var t = SidMystery.Team; if (cs == null || t == null) return;
            var s = MysScreen.Open("maria");
            var root = MysUI.Scene(s, "library", MysUI.StepOf(t.Phase));
            var p = MysUI.Panel(root, RX, 150, RW, 300, "Our Clues  " + t.ClueCount + "/3");
            float x = 30;
            foreach (var role in MysRoles.Order)
            {
                var lead = cs.Lead(role);
                bool shared = MysRoles.Has(t.clues, role);
                MysUI.Evidence(p, role, shared ? lead.evidence : "Not found yet", shared ? lead.evidenceNote : "", x, 52, 330, 216, null, !shared);
                x += 345;
            }
            string line;
            if (t.Phase == MysPhase.Recover) line = "Off to " + cs.recoverPlaceName + "! Check the crates together.";
            else
            {
                var mine = MysRoles.Order.FirstOrDefault(r => SidMystery.Has(r) && !MysRoles.Has(t.clues, r));
                line = SidMystery.Has(mine) && !MysRoles.Has(t.clues, mine) ? cs.Lead(mine).hint : "Your clue is in, thank you! Meet your team at my board.";
            }
            var g = SidMystery.Goal();
            if (g.Has)
            {
                var step = MysUI.Panel(root, RX, 500, RW, 240, "Your Next Step", "magnifier");
                ArcUI.Fit(ArcUI.Txt(step, g.text, 27, ArcUI.Bold, MysUI.Navy, TextAnchor.MiddleCenter, 50, 44, RW - 100, 176), 18);
            }
            MysUI.Maria(s, root, line, "On it!", () => s.Close());
        }
    }
}
