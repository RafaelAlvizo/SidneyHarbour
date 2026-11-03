using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The Play together window: three tabs (public towns, private town, local network) on a cream card with a
    /// painted header. Positions are in the 1920×1080 reference canvas, measured top-left from the card, and the card
    /// scales down on smaller screens (SidScreenFit). The town list and every join go through SidOnline.</summary>
    public partial class SidOnline
    {
        const float CardW = 1370, CardH = 950, PagesY = 291, PageH = 563;

        static readonly Color CardPaper = SidUI.Hex("#FCF5E8"), PanelPaper = SidUI.Hex("#FFFAF2"), Line = SidUI.Hex("#EADFCC"),
            Brown = SidUI.Hex("#553425"), BrownSoft = SidUI.Hex("#7D6A5E"), Green = SidUI.Hex("#46AE88"), GreenLip = SidUI.Hex("#2F9270"),
            TabOff = SidUI.Hex("#FCF7EE"), TabOffLip = SidUI.Hex("#E7DCC9"), FullFace = SidUI.Hex("#ECE5D8"), FullLip = SidUI.Hex("#DDD3C3"),
            FullInk = SidUI.Hex("#B4A998"), Mint = SidUI.Hex("#D3EEE5"), InviteFill = SidUI.Hex("#FBF3E5"), LinkBlue = SidUI.Hex("#3E8FD0");

        static Font fredokaBold, fredokaSemi;
        static Font Display => fredokaBold ? fredokaBold : fredokaBold = Resources.Load<Font>("Fonts/Fredoka-Bold") ?? SidUI.Title;
        static Font Heading => fredokaSemi ? fredokaSemi : fredokaSemi = Resources.Load<Font>("Fonts/Fredoka-SemiBold") ?? SidUI.Heavy;
        static Texture2D art;
        static Texture2D Art => art ? art : art = Resources.Load<Texture2D>("UI/lobby_lighthouse");

        // ------------------------------------------------------------ window
        public static void ShowLobby()
        {
            Ensure();
            if (I.lobby && I.lobby.activeSelf) return;
            if (InSession) { I.Say("You're already in a session: " + Code); }
            I.freshPublic = null; I.publicListStale = false; I.publicHeading = null; I.lobbyPages = null; I.lobbyTabs = null;

            var dim = SidUI.Panel(SidUI.RootRT, new Color(0.08f, 0.1f, 0.14f, 0.1f), null, "Modal Play together");
            dim.sprite = null; ((RectTransform)dim.transform).Fill();
            var root = dim.gameObject;
            I.lobby = root;
            SidWindows.Track(root);                        // Esc closes the lobby too

            bool solo = !(SidGame.I && SidGame.I.Started);
            float extra = solo ? 86f : 0f;                 // room for Continue / New life; the town pages stay put
            float cardH = CardH + extra;
            var frameImg = SidUI.Panel(dim.transform, Line, SidUI.RoundLg, "Card", true);
            frameImg.pixelsPerUnitMultiplier = 1.5f;
            var frame = ((RectTransform)frameImg.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(CardW + 4, cardH + 4));
            var fit = frame.gameObject.AddComponent<SidScreenFit>(); fit.designSize = new Vector2(CardW + 4, cardH + 4); fit.Refresh();
            var cardImg = SidUI.Panel(frame, CardPaper, SidUI.RoundLg, "Paper");
            cardImg.pixelsPerUnitMultiplier = 1.55f;
            var card = ((RectTransform)cardImg.transform).Fill(2);

            HeaderArt(card);
            Seagull(card);
            var title = Txt(card, "Play together", 92, Display, Brown, 88, 8, 820, 108);
            title.resizeTextForBestFit = false;
            Txt(card, "A little seaside life, better together.", 34, Heading, Brown, 94, 118, 900, 44);
            Txt(card, "Up to " + Room(true) + " players  •  Keep your own save.", 23, SidUI.Bold, BrownSoft, 96, 160, 900, 32);
            var close = SidUI.CloseButton(card, SidWindows.CloseTop, 60);
            Box(close.transform, 1286, 22, 60, 60);

            I.lobbyTabs = new[]
            {
                Tab(card, "Public towns", Resources.Load<Sprite>("UI/icon_people"), 0, 75),
                Tab(card, "Private town", Shape("lock"), 1, 431),
                Tab(card, "Local network", Resources.Load<Sprite>("UI/icon_home"), 2, 787),
            };
            var pages = Box(SidUI.New("Pages", card), 0, PagesY, CardW, PageH);
            I.lobbyPages = new[] { I.PublicPage(pages, root), I.PrivatePage(pages), I.LocalPage(pages, root) };
            I.SelectLobbyPage(0);

            if (solo) SoloRow(card);
            float foot = 866 + extra, row = 880 + extra;
            Box(SidUI.Panel(card, Line, null, "Footer line").transform, 41, foot, 1288, 2);
            var back = PillButton(card, "Back", SidWindows.CloseTop, Color.white, TabOffLip, Brown, 26, Shape("arrow"));
            Box(back.transform, 41, row, 178, 62);
            Box(SidUI.Panel(card, Line, null, "Footer divider").transform, 262, row + 10, 2, 42);
            SaveIcon(card, 300, row + 16);
            Txt(card, "Your progress stays with you.", 22, SidUI.Bold, BrownSoft, 342, row, 420, 62);
            I.statusLabel = Txt(card, I.status, 21, SidUI.Bold, I.problem != Problem.None ? SidUI.Coral : SidUI.Sea, 770, row, 560, 62, TextAnchor.MiddleRight);
            I.statusLabel.resizeTextForBestFit = true; I.statusLabel.resizeTextMinSize = 14;
        }

        /// <summary>Continue and New life, in the same pill style, while Play was opened from the title.</summary>
        static void SoloRow(RectTransform card)
        {
            var save = SidSave.HasSave ? SidSave.PeekSave() : null;
            Txt(card, "Solo", 26, Heading, Brown, 75, 866, 100, 70);
            Txt(card, save != null ? "Just you, in your own Sidney  ·  day " + save.day + ", " + save.Season : "Just you, in your own Sidney", 20, SidUI.Bold, BrownSoft, 180, 866, 540, 70);
            if (SidSave.HasSave)
            {
                var cont = PillButton(card, "Continue", () => { SidWindows.CloseAll(); if (SidGame.I) SidGame.I.Continue(); }, Color.white, TabOffLip, Brown, 24, null);
                Box(cont.transform, 760, 870, 240, 62);
            }
            var life = PillButton(card, "New life in Sidney", () => { SidWindows.CloseAll(); SidMenu.ShowCreator(); }, Color.white, TabOffLip, Brown, 22, null);
            Box(life.transform, SidSave.HasSave ? 1016 : 900, 870, SidSave.HasSave ? 310 : 426, 62);
        }

        void SelectLobbyPage(int page)
        {
            for (int i = 0; i < 3; i++)
            {
                if (lobbyPages != null && i < lobbyPages.Length && lobbyPages[i]) lobbyPages[i].SetActive(i == page);
                if (lobbyTabs == null || i >= lobbyTabs.Length || !lobbyTabs[i]) continue;
                bool on = i == page;
                var tab = lobbyTabs[i];
                tab.GetComponent<Image>().color = on ? GreenLip : TabOffLip;
                tab.targetGraphic.color = on ? Green : TabOff;
                foreach (var t in tab.GetComponentsInChildren<Text>(true)) t.color = on ? Color.white : Brown;
                foreach (var img in tab.GetComponentsInChildren<Image>(true)) if (img.name == "Icon") img.color = on ? Color.white : Brown;
            }
        }

        static Button Tab(Transform card, string label, Sprite icon, int page, float x)
        {
            var b = PillButton(card, label, () => I.SelectLobbyPage(page), TabOff, TabOffLip, Brown, 25, icon);
            Box(b.transform, x, 216, 346, 62);
            var colors = b.colors; colors.highlightedColor = new Color(0.96f, 0.96f, 0.94f); b.colors = colors;
            return b;
        }

        // ------------------------------------------------------------ public towns
        GameObject PublicPage(RectTransform pages, GameObject root)
        {
            var page = Box(SidUI.New("Public page", pages), 0, 0, CardW, PageH);
            var left = Card(page, PanelPaper, 41, 0, 864, PageH);
            Txt(left, "Find a town", 42, Display, Brown, 30, 16, 600, 52);
            publicHeading = Txt(left, "Join an open town and make new friends!", 22, SidUI.Bold, BrownSoft, 31, 66, 640, 30);
            var refresh = PillButton(left, "", () => publicListStale = true, Color.white, TabOffLip, Brown, 20, null, SidUI.Circle);
            refresh.name = "Button Refresh";
            Box(refresh.transform, 778, 18, 64, 62);
            var arc = SidUI.Icon(refresh.targetGraphic.transform, Shape("refresh"), LinkBlue, 34); arc.name = "Icon";
            ((RectTransform)arc.transform).At(new Vector2(0.5f, 0.5f), new Vector2(0, 2), new Vector2(34, 34));

            float listTop = 106, listH = 446;
            if (SidInvites.IncomingCount > 0)
            {
                var host = Box(SidUI.New("Invites", left), 18, 106, 828, 64);
                var invites = host.gameObject.AddComponent<VerticalLayoutGroup>();
                invites.childControlWidth = invites.childControlHeight = true;
                invites.childForceExpandWidth = true; invites.childForceExpandHeight = false;
                SidInviteView.PlayRow(host);
                listTop = 180; listH = 372;
            }
            var view = SidUI.Scroll(left, out var towns); Box(view, 12, listTop, 840, listH);
            var layout = towns.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 14; layout.padding = new RectOffset(4, 4, 2, 6);
            layout.childControlWidth = layout.childControlHeight = true; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            SidUI.Fit(towns);
            StartCoroutine(ListPublic(towns, root));

            // white rim, then the mint card with the lighthouse painting
            var rim = Card(page, Color.white, 915, -2, 432, 449, false);
            var mint = Card(rim, Mint, 2, 2, 428, 445, false);
            var hero = Masked(mint, 0, 0, 428, 282);
            Painting(hero, new Rect(0f, 0.20f, 1f, 0.78f));
            Txt(mint, "Make room for friends", 31, Heading, Brown, 0, 288, 428, 40, TextAnchor.MiddleCenter);
            Txt(mint, "Start a public town for anyone to join.", 21, SidUI.Bold, BrownSoft, 0, 326, 428, 30, TextAnchor.MiddleCenter);
            var create = PillButton(mint, "Create public town", () => HostPublic(), Green, GreenLip, Color.white, 27, Resources.Load<Sprite>("UI/icon_people"));
            Box(create.transform, 20, 366, 388, 62);
            if (!RelayAvailable) Disable(rim.gameObject);

            var inviteRim = Card(page, Line, 915, 457, 432, 106, false);
            var invite = Card(inviteRim, InviteFill, 2, 2, 428, 102, false);
            var ticket = SidUI.Icon(invite, Shape("ticket"), SidUI.Hex("#8E6A4C"), 56);
            var tr = Box(ticket.transform, 30, 24, 58, 52); tr.localRotation = Quaternion.Euler(0, 0, 25);
            Txt(invite, "Have an invite code?", 25, Heading, Brown, 112, 10, 310, 32);
            Txt(invite, "Join a private town instead.", 19, SidUI.Bold, BrownSoft, 112, 40, 310, 26);
            TextLink(invite, "Join a private town", () => SelectLobbyPage(1), 112, 66);
            return page.gameObject;
        }

        void PaintPublicList(RectTransform list, List<ISessionInfo> towns, bool more)
        {
            SidUI.Clear(list);
            if (towns.Count == 0)
            {
                EmptyRow(list, "No public towns are open right now", "Create one with the button on the right, and it shows up here for everyone.");
                return;
            }
            foreach (var info in towns)
            {
                var town = info;
                Occupancy(town, out var here, out _, out var max);
                bool can = Joinable(town);
                string action = can ? "Join" : town.IsLocked ? "Closed" : town.HasPassword ? "Code" : "Full";
                var id = town.Id; var label = TownTitle(town);
                TownRow(list, CleanName(town.Name, "Public Sidney"), "#" + TownTag(town.Id), here, max, can, action, () => JoinListed(id, label), town.Id);
            }
            if (more) ListNote(list, "More towns are open than fit here. These have the most room.", false);
        }

        // ------------------------------------------------------------ private town
        GameObject PrivatePage(RectTransform pages)
        {
            var page = Box(SidUI.New("Private page", pages), 0, 0, CardW, PageH);
            var panel = Card(page, PanelPaper, 41, 0, 1304, PageH);
            Txt(panel, "A town just for friends", 42, Display, Brown, 30, 16, 900, 52);
            Txt(panel, "Private towns never appear in the public list. Only people with the code can come in.", 22, SidUI.Bold, BrownSoft, 31, 66, 1200, 30);

            var make = Card(panel, Color.white, 24, 116, 616, 424);
            var pic = Masked(make, 14, 14, 588, 230);
            Painting(pic, new Rect(0.38f, 0.24f, 0.60f, 0.3125f));
            Txt(make, "Open a private town", 31, Heading, Brown, 0, 256, 616, 40, TextAnchor.MiddleCenter);
            Txt(make, "You'll get a code to share. Press Tab in town to see it again.", 20, SidUI.Bold, BrownSoft, 30, 296, 556, 50, TextAnchor.UpperCenter);
            var create = PillButton(make, "Create a private town", () => HostRelay(), Green, GreenLip, Color.white, 27, Shape("lock"));
            Box(create.transform, 110, 346, 396, 62);

            var join = Card(panel, Color.white, 664, 116, 616, 424);
            var ticket = SidUI.Icon(join, Shape("ticket"), SidUI.Hex("#8E6A4C"), 90);
            Box(ticket.transform, 263, 40, 90, 80).localRotation = Quaternion.Euler(0, 0, 25);
            Txt(join, "Have an invite code?", 31, Heading, Brown, 0, 140, 616, 40, TextAnchor.MiddleCenter);
            Txt(join, "Type the 6 letters and numbers your friend shared.", 20, SidUI.Bold, BrownSoft, 30, 182, 556, 30, TextAnchor.MiddleCenter);
            var codeField = CodeField(join, "Enter code", 0);
            Box(codeField.transform, 108, 240, 400, 70);
            codeField.characterLimit = 12;
            codeField.onValidateInput = (text, at, c) => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : '\0';    // codes are letters and digits
            var go = PillButton(join, "Join with code", () => JoinRelay(codeField.text), Green, GreenLip, Color.white, 27, null);
            Box(go.transform, 110, 346, 396, 62);
            if (!RelayAvailable) Disable(panel.gameObject);
            return page.gameObject;
        }

        // ------------------------------------------------------------ local network
        GameObject LocalPage(RectTransform pages, GameObject root)
        {
            var page = Box(SidUI.New("Local page", pages), 0, 0, CardW, PageH);
            var left = Card(page, PanelPaper, 41, 0, 864, PageH);
            Txt(left, "Towns on your network", 42, Display, Brown, 30, 16, 700, 52);
            Txt(left, "Same Wi-Fi or LAN, no internet needed. Nobody types an address.", 22, SidUI.Bold, BrownSoft, 31, 66, 800, 30);
            var view = SidUI.Scroll(left, out var towns); Box(view, 12, 106, 840, 446);
            var layout = towns.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 14; layout.padding = new RectOffset(4, 4, 2, 6);
            layout.childControlWidth = layout.childControlHeight = true; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            SidUI.Fit(towns);
            StartCoroutine(ListLanTowns(towns, root));

            var rim = Card(page, Color.white, 915, -2, 432, 449, false);
            var mint = Card(rim, Mint, 2, 2, 428, 445, false);
            var hero = Masked(mint, 0, 0, 428, 282);
            Painting(hero, new Rect(0.42f, 0.22f, 0.56f, 0.49f));
            Txt(mint, "Play at home", 31, Heading, Brown, 0, 288, 428, 40, TextAnchor.MiddleCenter);
            Txt(mint, "Open your town to everyone on this network.", 21, SidUI.Bold, BrownSoft, 0, 326, 428, 30, TextAnchor.MiddleCenter);
            var host = PillButton(mint, "Host on this network", () => HostDirect(DefaultPort), Green, GreenLip, Color.white, 27, Resources.Load<Sprite>("UI/icon_home"));
            Box(host.transform, 20, 366, 388, 62);

            var classicRim = Card(page, Line, 915, 457, 432, 106, false);
            var classic = Card(classicRim, InviteFill, 2, 2, 428, 102, false);
            Txt(classic, "Friend on an older build?", 25, Heading, Brown, 30, 10, 380, 32);
            Txt(classic, "Use the classic co-op lobby.", 19, SidUI.Bold, BrownSoft, 30, 40, 380, 26);
            TextLink(classic, "Classic co-op (older builds)", () => { CloseLobby(); SidNet.ShowLobby(); }, 30, 66);
            return page.gameObject;
        }

        /// <summary>The Local network tab's towns (SidLanBeacon), kept up to date while the lobby is open; rows are only
        /// rebuilt when the towns change, so a click never lands on a row being replaced.</summary>
        IEnumerator ListLanTowns(RectTransform list, GameObject root)
        {
            string shown = null;
            while (root)
            {
                SidLanBeacon.Listen();                     // again each time: a lobby closed just before this one stops it
                var towns = SidLanBeacon.Towns.Take(8).ToList();
                var now = string.Join(",", towns.Select(t => t.id + "/" + t.players + "/" + t.capacity));
                if (now != shown)
                {
                    shown = now;
                    SidUI.Clear(list);
                    if (towns.Count == 0) EmptyRow(list, "Looking for towns on your network…", "When someone nearby presses Host on this network, their town appears here.");
                    foreach (var t in towns)
                    {
                        var town = t;
                        bool can = town.players < town.capacity;
                        TownRow(list, CleanName(town.name, "A Sidney"), "Wi-Fi", town.players, town.capacity, can, can ? "Join" : "Full",
                            () => JoinDirect(town.address.ToString(), town.name), town.id);
                    }
                }
                yield return new WaitForSecondsRealtime(0.5f);
            }
            SidLanBeacon.StopListening();
        }

        // ------------------------------------------------------------ rows
        static void TownRow(RectTransform list, string name, string tag, int here, int max, bool can, string action, Action join, string seed)
        {
            var row = SidUI.Panel(list, SidUI.Hex("#EFE6D7"), SidUI.RoundLg, "Town " + tag);
            row.pixelsPerUnitMultiplier = 2.1f;
            ((RectTransform)row.transform).Size(0, 125);
            var rt = Inset(row.transform, Color.white);
            var thumb = Masked(rt, 12, 11, 276, 103);
            int v = (int)((uint)(seed ?? name).GetHashCode() % 3);
            Painting(thumb, new Rect(0, 0, 1, 1), Tex("lobby_thumb_" + v));
            Txt(rt, name, 30, Heading, Brown, 312, 18, 320, 42);
            var people = Resources.Load<Sprite>("UI/icon_people");
            if (people) { var ic = SidUI.Icon(rt, people, BrownSoft, 26); Box(ic.transform, 313, 70, 28, 26); }
            Txt(rt, max > 0 ? here + " / " + max + " players" : "Size unknown", 22, SidUI.Bold, can ? BrownSoft : SidUI.Coral, 350, 64, 150, 38);
            Box(SidUI.Panel(rt, Line, null, "Bar divider").transform, 506, 70, 2, 26);
            Meter(rt, here, max, 522, 66);
            var b = PillButton(rt, action, join, can ? Green : FullFace, can ? GreenLip : FullLip, can ? Color.white : FullInk, 28, null);
            ((RectTransform)b.transform).At(new Vector2(1, 0.5f), new Vector2(-22, 2), new Vector2(180, 60));
            b.interactable = can;
        }

        static void EmptyRow(RectTransform list, string title, string line)
        {
            var row = SidUI.Panel(list, SidUI.Hex("#EFE6D7"), SidUI.RoundLg, "Empty");
            row.pixelsPerUnitMultiplier = 2.1f;
            ((RectTransform)row.transform).Size(0, 125);
            var rt = Inset(row.transform, Color.white);
            var thumb = Masked(rt, 12, 11, 276, 103);
            Painting(thumb, new Rect(0, 0, 1, 1), Tex("lobby_thumb_0"));
            thumb.GetComponentInChildren<RawImage>().color = new Color(1, 1, 1, 0.55f);
            Txt(rt, title, 26, Heading, Brown, 312, 20, 510, 40);
            var t = Txt(rt, line, 19, SidUI.Bold, BrownSoft, 312, 60, 510, 52, TextAnchor.UpperLeft);
            t.resizeTextForBestFit = true; t.resizeTextMinSize = 13;
        }

        /// <summary>A plain line in a town list: loading, an error (coral), or "more towns than fit".</summary>
        static void ListNote(RectTransform list, string text, bool problem)
        {
            var t = SidUI.Label(list, text, 22, SidUI.Bold, problem ? SidUI.Coral : BrownSoft, TextAnchor.MiddleLeft);
            t.rectTransform.Size(0, 54);
        }

        /// <summary>Three bars that light up as the town fills, beside the player count.</summary>
        static void Meter(RectTransform parent, int here, int max, float x, float y)
        {
            int lit = max <= 0 ? 0 : Mathf.Clamp(Mathf.CeilToInt(here / (float)max * 3f), here > 0 ? 1 : 0, 3);
            for (int i = 0; i < 3; i++)
            {
                float h = 10 + i * 8;
                var bar = SidUI.Panel(parent, i < lit ? SidUI.Hex("#3DAE78") : SidUI.Hex("#E3D8C6"), SidUI.Pill, "Meter");
                bar.pixelsPerUnitMultiplier = 6;
                Box(bar.transform, x + i * 10, y + 28 - h, 6, h);
            }
        }

        // ------------------------------------------------------------ header art
        static void HeaderArt(RectTransform card) => Decal(card, "lobby_header", 960, 28, 310, 168);
        static void Seagull(RectTransform card) => Decal(card, "lobby_seagull", 68, -42, 88, 82);

        static Texture2D Tex(string name) => Resources.Load<Texture2D>("UI/" + name);

        /// <summary>A picture with its own transparency, placed by its top-left corner. Used for the seagull and the hills.</summary>
        static void Decal(RectTransform parent, string name, float x, float y, float w, float h)
        {
            var r = SidUI.New(name, parent);
            var img = r.gameObject.AddComponent<RawImage>();
            img.texture = Tex(name); img.raycastTarget = false;
            if (!img.texture) img.color = new Color(1, 1, 1, 0);
            Box(r, x, y, w, h);
        }

        static void SaveIcon(RectTransform card, float x, float y)
        {
            var s = SidUI.Panel(card, SidUI.Hex("#4A86C5"), SidUI.Round, "Save icon"); s.pixelsPerUnitMultiplier = 3;
            Box(s.transform, x, y, 30, 30);
            Box(SidUI.Panel(s.transform, Color.white, null, "Label").transform, 6, 4, 18, 9);
            Box(SidUI.Panel(s.transform, SidUI.Hex("#DCE8F5"), null, "Plate").transform, 5, 17, 20, 10);
        }

        // ------------------------------------------------------------ kit
        /// <summary>Place <paramref name="t"/> by its top-left corner inside its parent.</summary>
        static RectTransform Box(Transform t, float x, float y, float w, float h)
        {
            var r = (RectTransform)t;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
            return r;
        }

        static Text Txt(Transform parent, string text, int size, Font font, Color color, float x, float y, float w, float h, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var t = SidUI.Label(parent, text, size, font, color, align);
            t.supportRichText = false;
            t.verticalOverflow = VerticalWrapMode.Truncate; t.lineSpacing = 1f;
            t.resizeTextForBestFit = true; t.resizeTextMinSize = Mathf.Max(12, t.fontSize * 2 / 3); t.resizeTextMaxSize = t.fontSize;
            Box(t.transform, x, y, w, h);
            return t;
        }

        /// <summary>A rounded panel; with <paramref name="border"/>, a 2 px line round it (the panel sits inside a
        /// slightly larger one in the line colour). Returns the panel to put content in.</summary>
        static RectTransform Card(Transform parent, Color fill, float x, float y, float w, float h, bool border = true)
        {
            if (!border)
            {
                var img = SidUI.Panel(parent, fill, SidUI.RoundLg, "Panel");
                img.pixelsPerUnitMultiplier = 2.2f;
                return Box(img.transform, x, y, w, h);
            }
            var rim = SidUI.Panel(parent, Line, SidUI.RoundLg, "Panel");
            rim.pixelsPerUnitMultiplier = 2.1f;
            Box(rim.transform, x, y, w, h);
            return Inset(rim.transform, fill);
        }

        static RectTransform Inset(Transform rim, Color fill)
        {
            var inner = SidUI.Panel(rim, fill, SidUI.RoundLg, "Fill");
            inner.pixelsPerUnitMultiplier = 2.2f;
            return ((RectTransform)inner.transform).Fill(2);
        }

        static Image Blob(RectTransform parent, Color c, float x, float y, float w, float h)
        {
            var b = SidUI.Panel(parent, c, SidUI.Circle, "Blob"); b.type = Image.Type.Simple; b.raycastTarget = false;
            Box(b.transform, x, y, w, h);
            return b;
        }

        /// <summary>A rounded window onto the lighthouse painting; <paramref name="x"/>.. are inside <paramref name="parent"/>.</summary>
        static RectTransform Masked(RectTransform parent, float x, float y, float w, float h)
        {
            var m = SidUI.Panel(parent, Color.white, SidUI.RoundLg, "Picture");
            m.pixelsPerUnitMultiplier = 2.4f;
            m.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            return Box(m.transform, x, y, w, h);
        }

        static void Painting(RectTransform frame, Rect uv, Texture2D tex = null)
        {
            var r = SidUI.New("Painting", frame); r.Fill();
            var img = r.gameObject.AddComponent<RawImage>();
            img.texture = tex ? tex : Art; img.uvRect = uv; img.raycastTarget = false;
            if (!img.texture) img.color = SidUI.Sky;
        }

        static void Disable(GameObject go)
        {
            var g = go.AddComponent<CanvasGroup>(); g.alpha = 0.45f; g.interactable = false;
        }

        /// <summary>A soft pill button in the lobby's own colours: a darker lip under a raised face, an optional icon
        /// before the label (both centred).</summary>
        static Button PillButton(Transform parent, string label, Action onClick, Color face, Color lip, Color ink, int size, Sprite icon, Sprite shape = null)
        {
            var lipImg = SidUI.Panel(parent, lip, shape ?? SidUI.Pill, "Button " + label);
            var r = (RectTransform)lipImg.transform;
            var faceImg = SidUI.Panel(r, face, shape ?? SidUI.Pill, "Face");
            ((RectTransform)faceImg.transform).Place(Vector2.zero, Vector2.one, new Vector2(0, 4), Vector2.zero);
            var b = lipImg.gameObject.AddComponent<Button>(); b.targetGraphic = faceImg;
            var cb = b.colors; cb.normalColor = Color.white; cb.highlightedColor = new Color(0.95f, 0.95f, 0.93f); cb.pressedColor = new Color(0.85f, 0.85f, 0.83f);
            cb.selectedColor = Color.white; cb.disabledColor = Color.white; cb.fadeDuration = 0.08f; b.colors = cb;
            if (onClick != null) b.onClick.AddListener(() => { SidAudio.Click(); onClick(); });
            if (!string.IsNullOrEmpty(label) || icon)
            {
                var row = SidUI.HStack(faceImg.transform, 12, 0, TextAnchor.MiddleCenter); row.Fill();
                ((RectTransform)row).offsetMin = new Vector2(12, 0); ((RectTransform)row).offsetMax = new Vector2(-12, 0);
                if (icon)
                {
                    var ic = SidUI.Icon(row, icon, ink, size); ic.name = "Icon";
                    ((RectTransform)ic.transform).Size(size, size);
                }
                if (!string.IsNullOrEmpty(label))
                {
                    var t = SidUI.Label(row, label, size, Heading, ink, TextAnchor.MiddleCenter);
                    t.supportRichText = false; t.horizontalOverflow = HorizontalWrapMode.Overflow;
                }
            }
            lipImg.gameObject.AddComponent<SidHover>();
            return b;
        }

        static void TextLink(RectTransform parent, string label, Action onClick, float x, float y)
        {
            var hit = SidUI.Panel(parent, new Color(1, 1, 1, 0), null, "Button " + label);
            var r = Box(hit.transform, x, y, 320, 32);
            var b = hit.gameObject.AddComponent<Button>(); b.targetGraphic = hit;
            b.onClick.AddListener(() => { SidAudio.Click(); onClick(); });
            var t = SidUI.Label(r, label, 21, Heading, Brown, TextAnchor.MiddleLeft);
            t.supportRichText = false; t.horizontalOverflow = HorizontalWrapMode.Overflow;
            float w = Mathf.Min(270, t.preferredWidth);
            Box(t.transform, 0, 0, w + 4, 28);
            Box(SidUI.Panel(r, Brown, null, "Underline").transform, 0, 27, w, 2);
            var arrow = SidUI.Icon(r, Shape("arrow"), Brown, 18); arrow.preserveAspect = false;
            var ar = Box(arrow.transform, w + 8, 6, 18, 16); ar.localScale = new Vector3(-1, 1, 1); ar.pivot = new Vector2(0.5f, 0.5f);
            ar.anchoredPosition = new Vector2(w + 17, -14);
            hit.gameObject.AddComponent<SidHover>();
        }

        static InputField CodeField(Transform parent, string hint, float width)
        {
            var field = SidUI.Panel(parent, Color.white, SidUI.Round, "Field");
            ((RectTransform)field.transform).Size(width, 70);
            field.gameObject.AddComponent<Outline>().effectColor = TabOffLip;
            var input = field.gameObject.AddComponent<InputField>();
            var it = SidUI.Label(field.transform, "", 32, Heading, Brown, TextAnchor.MiddleCenter); ((RectTransform)it.transform).Fill(14);
            var ph = SidUI.Label(field.transform, hint, 28, Heading, FullInk, TextAnchor.MiddleCenter); ((RectTransform)ph.transform).Fill(14);
            it.supportRichText = false; it.horizontalOverflow = ph.horizontalOverflow = HorizontalWrapMode.Overflow;
            input.textComponent = it; input.placeholder = ph;
            return input;
        }

        static string CleanName(string name, string fallback)
        {
            var n = (name ?? "").Trim().Replace("\r", " ").Replace("\n", " ");
            return n.Length == 0 ? fallback : n;
        }
        /// <summary>Player-chosen names go into rich text: drop the brackets that would start a tag.</summary>
        static string Escape(string s) => (s ?? "").Replace("<", "‹").Replace(">", "›");

        // ------------------------------------------------------------ drawn shapes
        static readonly Dictionary<string, Sprite> shapes = new Dictionary<string, Sprite>();

        /// <summary>Small icons the game has no art for (lock, refresh, ticket, arrow, tree, bird), drawn once at 128 px
        /// with 4×4 supersampling and cached.</summary>
        static Sprite Shape(string kind)
        {
            if (shapes.TryGetValue(kind, out var s) && s) return s;
            Func<float, float, bool> inside;
            if (kind == "tri") inside = (x, y) => y > 0.04f && y < 0.96f && Mathf.Abs(x - 0.5f) < 0.48f * (0.96f - y) / 0.92f;
            else if (kind == "lock") inside = Lock;
            else if (kind == "refresh") inside = Refresh;
            else if (kind == "ticket") inside = Ticket;
            else if (kind == "arrow") inside = Arrow;
            else if (kind == "bird") inside = (x, y) => Seg(x, y, 0.06f, 0.70f, 0.5f, 0.32f) < 0.075f || Seg(x, y, 0.5f, 0.32f, 0.94f, 0.70f) < 0.075f;
            else inside = (x, y) => false;
            const int S = 128, N = 4;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Lobby " + kind };
            var px = new Color32[S * S];
            for (int py = 0; py < S; py++)
                for (int pxl = 0; pxl < S; pxl++)
                {
                    int hit = 0;
                    for (int sy = 0; sy < N; sy++)
                        for (int sx = 0; sx < N; sx++)
                            if (inside((pxl + (sx + 0.5f) / N) / S, (py + (sy + 0.5f) / N) / S)) hit++;
                    px[py * S + pxl] = new Color32(255, 255, 255, (byte)(hit * 255 / (N * N)));
                }
            tex.SetPixels32(px); tex.Apply();
            s = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100);
            shapes[kind] = s;
            return s;
        }

        static float Seg(float px, float py, float ax, float ay, float bx, float by)
        {
            var p = new Vector2(px, py); var a = new Vector2(ax, ay); var ab = new Vector2(bx, by) - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        static bool RoundRect(float x, float y, float x0, float y0, float x1, float y1, float r)
        {
            float cx = Mathf.Clamp(x, x0 + r, x1 - r), cy = Mathf.Clamp(y, y0 + r, y1 - r);
            return x >= x0 && x <= x1 && y >= y0 && y <= y1 && (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r;
        }

        static bool Lock(float x, float y)
        {
            if (RoundRect(x, y, 0.18f, 0.06f, 0.82f, 0.56f, 0.08f)) return !(new Vector2(x - 0.5f, y - 0.33f).magnitude < 0.07f);
            float d = new Vector2(x - 0.5f, y - 0.56f).magnitude;
            return y >= 0.5f && d > 0.17f && d < 0.29f;
        }

        static bool Refresh(float x, float y)
        {
            float dx = x - 0.5f, dy = y - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
            float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg; if (ang < 0) ang += 360;
            bool ring = r > 0.27f && r < 0.39f && !(ang > 15 && ang < 70);
            // arrowhead at the ring's end (15°), pointing along the turn
            float a = 15 * Mathf.Deg2Rad; var p = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.33f;
            var n = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); var tng = new Vector2(-n.y, n.x);
            var tip = p + tng * 0.2f; var b1 = p + n * 0.17f; var b2 = p - n * 0.17f;
            return ring || InTri(new Vector2(dx, dy), tip, b1, b2);
        }

        static bool Ticket(float x, float y)
        {
            if (!RoundRect(x, y, 0.06f, 0.24f, 0.94f, 0.76f, 0.07f)) return false;
            if (new Vector2(x - 0.06f, y - 0.5f).magnitude < 0.1f || new Vector2(x - 0.94f, y - 0.5f).magnitude < 0.1f) return false;
            bool stub = Mathf.Abs(x - 0.68f) < 0.018f && Mathf.Repeat(y * 14, 1) < 0.55f;
            return !stub;
        }

        static bool Arrow(float x, float y)
        {
            bool shaft = x > 0.2f && x < 0.88f && Mathf.Abs(y - 0.5f) < 0.07f;
            bool head = Seg(x, y, 0.16f, 0.5f, 0.46f, 0.82f) < 0.075f || Seg(x, y, 0.16f, 0.5f, 0.46f, 0.18f) < 0.075f;
            return shaft || head;
        }

        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float Cross(Vector2 u, Vector2 v, Vector2 w) => (v.x - u.x) * (w.y - u.y) - (v.y - u.y) * (w.x - u.x);
            float d1 = Cross(a, b, p), d2 = Cross(b, c, p), d3 = Cross(c, a, p);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }
    }
}
