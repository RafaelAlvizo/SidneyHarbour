using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The player's phone: Map, Journal, Friends, Bag and Settings tabs.</summary>
    public static class SidPhone
    {
        static GameObject root; static RectTransform content; static string tab;
        static readonly Dictionary<string, Button> tabsById = new Dictionary<string, Button>();

        public static void Open(string which)
        {
            if (root) { Show(which); return; }
            SidGame.I.SetMode(SidGame.GameMode.Phone);
            var dim = SidUI.Panel(SidUI.RootRT, new Color(0, 0, 0, 0.35f), null, "Phone"); dim.sprite = null; ((RectTransform)dim.transform).Fill();
            root = dim.gameObject;
            var body = SidUI.Panel(dim.transform, SidUI.Hex("#2E2A28"), SidUI.RoundLg, "Body", true);
            var br = ((RectTransform)body.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1600, 960));
            var fit = body.gameObject.AddComponent<SidScreenFit>(); fit.designSize = br.sizeDelta; fit.Refresh();
            var screen = SidUI.Panel(br, SidUI.Paper, SidUI.RoundLg, "Screen"); var sr = ((RectTransform)screen.transform).Fill(16);
            var tabs = SidUI.HStack(sr, 10, 0, TextAnchor.MiddleLeft); tabs.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -86), new Vector2(-90, -16));
            tabsById.Clear();
            foreach (var (id, label) in new[] { ("map", "Map"), ("journal", "Journal"), ("friends", "Friends"), ("bag", "Bag"), ("actions", "Actions"), ("settings", "Settings") })
            {
                var k = id;
                tabsById[k] = SidUI.Button(tabs, label, () => Show(k), SidUI.Style.Secondary, 23, 174, 60);
            }
            var x = SidUI.CloseButton(sr, Close); ((RectTransform)x.transform).At(new Vector2(1, 1), new Vector2(-22, -22), new Vector2(56, 56));
            content = SidUI.New("Content", sr); content.Place(Vector2.zero, Vector2.one, new Vector2(24, 24), new Vector2(-24, -100));
            SidAudio.Play("phone", 0.5f, true);
            Show(which);
        }
        public static bool IsOpen => root;
        public static void Close()
        {
            if (root) UnityEngine.Object.Destroy(root);
            root = null;
            SidSave.SaveSettings(); SidGame.ApplySettings();
            SidGame.I.SetMode(SidGame.GameMode.Play);
        }

        static void Show(string which)
        {
            tab = which; SidUI.Clear(content);
            foreach (var pair in tabsById)
            {
                var face = pair.Value.targetGraphic; face.color = pair.Key == which ? SidUI.SageDark : SidUI.Cream;
                pair.Value.GetComponentInChildren<Text>().color = pair.Key == which ? Color.white : SidUI.Ink;
            }
            switch (which)
            {
                case "map": Map(); break;
                case "journal": Journal(); break;
                case "friends": Friends(); break;
                case "bag": Bag(); break;
                case "actions": Actions(); break;
                default: SidMenu.SettingsPanel(content); break;
            }
        }

        static void Map()
        {
            var w = SidWorld.I;
            var goal = SidQuests.Current();
            var mapColumn = SidUI.New("Map column", content);
            mapColumn.Place(Vector2.zero, new Vector2(0.69f, 1), Vector2.zero, new Vector2(-20, 0));
            var toolbar = SidUI.HStack(mapColumn, 8);
            toolbar.Place(new Vector2(0, 1), Vector2.one, new Vector2(0, -54), Vector2.zero);
            SidMapView map = null;
            var minus = SidUI.Button(toolbar, "−", () => map.ZoomBy(1 / 1.3f), SidUI.Style.Secondary, 25, 54, 50);
            var percentage = SidUI.Label(toolbar, "100%", 20, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter);
            percentage.horizontalOverflow = HorizontalWrapMode.Overflow;
            percentage.rectTransform.Size(96, 48);
            var plus = SidUI.Button(toolbar, "+", () => map.ZoomBy(1.3f), SidUI.Style.Secondary, 25, 54, 50);
            SidUI.Button(toolbar, "Whole town", () => map.ResetView(), SidUI.Style.Secondary, 19, 156, 50);
            SidUI.Button(toolbar, "Find me", () => { if (SidPlayer.I) map.Focus(SidPlayer.I.transform.position); }, SidUI.Style.Primary, 19, 130, 50);
            var frame = SidUI.Panel(mapColumn, SidUI.Hex("#AED6DA"), SidUI.RoundLg, "Map viewport");
            var fr = ((RectTransform)frame.transform).Place(Vector2.zero, Vector2.one, new Vector2(0, 38), new Vector2(0, -66));
            frame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var img = SidUI.New("Atlas", fr);
            var ri = img.gameObject.AddComponent<RawImage>(); ri.texture = Resources.Load<Texture2D>("sidney_map");
            Rect world = new Rect(-420, -300, 640, 560);
            var bounds = w && w.layout != null ? w.layout.L("map_bounds") : null;
            if (bounds != null && bounds.Count >= 4)
                world = new Rect(Convert.ToSingle(bounds[0]), Convert.ToSingle(bounds[1]), Convert.ToSingle(bounds[2]) - Convert.ToSingle(bounds[0]), Convert.ToSingle(bounds[3]) - Convert.ToSingle(bounds[1]));
            Canvas.ForceUpdateCanvases();
            map = frame.gameObject.AddComponent<SidMapView>(); map.Init(img, world, percentage, plus, minus);
            var hint = SidUI.Label(mapColumn, "Scroll to zoom · Drag to explore · N ↑", 18, SidUI.Bold, SidUI.InkSoft);
            hint.rectTransform.Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 30));

            if (SidPlayer.I) map.AddPin(SidPlayer.I.transform.position, SidUI.Coral, "You", 30, priority: 100,
                follow: () => SidPlayer.I ? (Vector3?)SidPlayer.I.transform.position : null);
            if (goal.where.HasValue) map.AddPin(goal.where.Value, SidUI.Heart, "Goal", 26, priority: 95);
            if (w && w.HasCottage) map.AddPin(w.homeDoor, SidUI.Coral, "Your cottage", 28, priority: 90);
            var house = SidHousing.I ? SidHousing.I.HouseStore : null;
            if (house) map.AddPin(house.DoorPosition, SidUI.Coral, "Your house", 28, priority: 91);
            if (SidHousing.I) foreach (var plot in SidHousing.I.plots)
                if (SidHousing.I.IsFree(plot.id)) map.AddPin(plot.World(0, 0), SidUI.Sage, "Available: " + plot.label, 18, priority: 40);
            if (SidVehicle.Player) map.AddPin(SidVehicle.Player.transform.position, SidUI.Hex("#5E8A58"), "Your car", 25, priority: 85,
                follow: () => SidVehicle.Available && SidVehicle.Driving != SidVehicle.Player ? (Vector3?)SidVehicle.Player.transform.position : null);
            map.AddPin(Vector3.zero, SidUI.Hex("#E9A931"), "Taxi", 24, priority: 84,
                follow: () => SidTaxi.Car && !SidTaxi.Riding ? (Vector3?)SidTaxi.Car.position : null);
            var board = w ? w.Poi("board", "board") : null;
            if (board != null) map.AddPin(board.V3("pos"), SidUI.Gold, "Noticeboard", priority: 80);
            if (w)
            {
                foreach (var p in w.Pois("postcard")) map.AddPin(p.V3("pos"), SidUI.Hex("#9C7FA8"), p.S("label"), priority: 70);
                foreach (var p in w.Pois("fishing").Take(2)) map.AddPin(p.V3("pos"), SidUI.Sea, "Fishing", priority: 60);
            }
            var shopIcon = Resources.Load<Sprite>("Fx/T_Marker_Shop"); var flatIcon = Resources.Load<Sprite>("Fx/T_Marker_Apartment");
            foreach (var st in SidStore.All.Where(x => x.kind == SidStore.Kind.Shop || x.kind == SidStore.Kind.Counter))
                map.AddPin(st.DoorPosition, SidStore.ColorOf(st.kind), st.label, 28, shopIcon, 50);
            foreach (var st in SidStore.All.Where(x => x.kind == SidStore.Kind.Apartment))
                map.AddPin(st.DoorPosition, SidStore.ColorOf(st.kind), null, 18, flatIcon);
            if (SidCozyData.Load()) foreach (var pl in SidCozyData.Places) map.AddPin(pl.stand, SidUI.Hex("#F2C14E"), null, 14);
            foreach (var n in SidNPC.All.Where(n => !n.atHome && SidSave.State.Friend(n.person.id).met))
            {
                var npc = n;
                map.AddPin(n.transform.position, SidUI.Hex("#E8C9A0"), n.person.first, 16, priority: 10,
                    follow: () => npc && !npc.atHome ? (Vector3?)npc.transform.position : null);
            }

            // All sidebar text contributes its measured wrapped height to a single scrollable column.
            // This also accommodates the player's larger text setting without overlapping sections.
            var sideView = SidUI.Scroll(content, out var side);
            sideView.Place(new Vector2(0.69f, 0), Vector2.one, Vector2.zero, Vector2.zero);
            StackLayout(side, 16, 6); SidUI.Fit(side);
            side.GetComponent<VerticalLayoutGroup>().padding.right = 22;
            AddSidebarScrollbar(sideView);
            SidUI.Label(side, "Sidney-by-the-Sea", 31, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft);
            SidUI.Label(side, "Saanich Peninsula, British Columbia", 18, SidUI.Bold, SidUI.SageDark, TextAnchor.UpperLeft);
            var goalCard = InfoCard(side, "Current goal", SidUI.Hex("#E7F1E8"));
            SidUI.Label(goalCard, goal.text, 22, SidUI.Bold, SidUI.Ink, TextAnchor.UpperLeft);
            var s = SidSave.State;
            var today = InfoCard(side, "Today", SidUI.Cream);
            SidUI.Label(today, s.DayName + ", " + s.Season.ToLowerInvariant() + " " + s.DayOfSeason + " · " + s.Clock, 20, SidUI.Bold, SidUI.Ink, TextAnchor.UpperLeft);
            string weather = w && w.rain > 0.6f ? "Heavy rain" : w && w.rain > 0.12f ? "Light rain" : s.weather == 0 ? "Sunny, the odd shower" : s.weather == 1 ? "Cloudy with showers" : "Showery, some heavy";
            SidUI.Label(today, weather, 18, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft);
            var legend = InfoCard(side, "Places", SidUI.Cream);
            LegendRow(legend, SidUI.Gold, "Shops · E at the door");
            if (SidHousing.I && SidHousing.I.Neighborhood && SidHousing.I.Owned == null) LegendRow(legend, SidUI.Sage, "Green lots · Choose your home");
            LegendRow(legend, SidUI.SageDark, "Apartments & roof gardens");
            LegendRow(legend, SidUI.Sea, "Fishing spots");
            LegendRow(legend, SidUI.Hex("#9C7FA8"), "Postcard landmarks");
            LegendRow(legend, SidUI.Heart, "Your current goal");
            SidUI.Label(side, "Call a taxi", 25, SidUI.Title, SidUI.Ink);
            SidUI.Label(side, "Choose a destination. Your cab comes to you.", 18, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft);
            if (SidCozyData.Load()) foreach (var pl in SidCozyData.Places)
            {
                var id = pl.id;
                SidUI.Button(side, SidTravel.DestinationLabel(pl), () => { Close(); SidTravel.Go(id); }, SidUI.Style.Secondary, 19, 0, 54);
            }
        }

        static void StackLayout(RectTransform rect, float spacing, int padding)
        {
            var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing; layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        }
        static void AddSidebarScrollbar(RectTransform view)
        {
            var track = SidUI.Panel(view, SidUI.PaperDark, SidUI.Pill, "Sidebar scrollbar");
            ((RectTransform)track.transform).Place(new Vector2(1, 0), Vector2.one, new Vector2(-10, 6), new Vector2(-2, -6));
            var slide = SidUI.New("Sliding area", track.transform); slide.Fill(1);
            var handle = SidUI.Panel(slide, SidUI.SageDark, SidUI.Pill, "Scroll thumb");
            ((RectTransform)handle.transform).Fill();
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = (RectTransform)handle.transform; bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            var scroll = view.GetComponent<ScrollRect>();
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }
        static RectTransform InfoCard(Transform parent, string heading, Color color)
        {
            var panel = SidUI.Panel(parent, color, SidUI.RoundLg, heading);
            var rect = (RectTransform)panel.transform; StackLayout(rect, 7, 18);
            SidUI.Label(rect, heading, 16, SidUI.Heavy, SidUI.SageDark);
            return rect;
        }
        static void LegendRow(Transform parent, Color color, string text)
        {
            var row = SidUI.HStack(parent, 10);
            SidUI.Icon(row, SidUI.Circle, color, 16);
            SidUI.Label(row, text, 18, SidUI.Body, SidUI.InkSoft).rectTransform.Flex();
        }

        static void Actions()
        {
            var view = SidUI.Scroll(content, out var column); view.Fill();
            StackLayout(column, 16, 12); SidUI.Fit(column);
            SidUI.Label(column, "Make yourself at home", 38, SidUI.Title);
            SidUI.Label(column, "Choose an expression, dance a little, or sit down and enjoy the harbour.", 23, SidUI.Body, SidUI.InkSoft);
            var grid = SidUI.Grid(column, new Vector2(350, 100), new Vector2(18, 18), 4);
            grid.Size(0, 218);
            var emotes = SidControls.EmoteNames;
            for (int i = 0; i < emotes.Length; i++)
            {
                int slot = i + 1;
                SidUI.Button(grid, emotes[i] + "  ·  " + slot, () => { Close(); if (SidPlayer.I) SidPlayer.I.PlayEmote(slot); }, SidUI.Style.Tile, 26);
            }
            SidUI.Label(column, "Take a break", 28, SidUI.Title);
            var row = SidUI.HStack(column, 18);
            SidUI.Button(row, "Sit on the ground  ·  G", () => { Close(); if (SidPlayer.I) SidPlayer.I.SitOnGround(); }, SidUI.Style.Primary, 24, 420, 72);
            var stand = SidUI.Button(row, "Stand up", () => { Close(); if (SidPlayer.I) SidPlayer.I.Stand(); }, SidUI.Style.Secondary, 24, 280, 72);
            stand.interactable = SidPlayer.I && SidPlayer.I.IsSeated;
            // your look and your home
            SidUI.Label(column, "Your look & your home", 28, SidUI.Title);
            var home = SidUI.HStack(column, 18);
            SidUI.Button(home, "Change outfit", () => { Close(); SidWindows.Wardrobe(); }, SidUI.Style.Secondary, 24, 340, 72);
            // inside a home of your own (any registered home): the same test SidHome.Enter makes
            if (SidPlayer.I && !SidPlayer.I.InVehicle && !SidPlayer.I.RidingIn && SidHome.HomeHere() != null)
                SidUI.Button(home, "Decorate  ·  H", () => { Close(); SidHome.Enter(); }, SidUI.Style.Primary, 24, 340, 72);
            // the keys for all of this, from the one controls table
            var keys = SidUI.HStack(column, 26); keys.Size(0, 44);
            SidUI.KeyBadge(keys, "B"); SidUI.Label(keys, "Actions", 20, SidUI.Body, SidUI.InkSoft);
            foreach (var b in SidControls.In(SidControls.Emotes))
            {
                if (b.hudOrder <= 0) continue;
                SidUI.KeyBadge(keys, b.hudKeys); SidUI.Label(keys, char.ToUpperInvariant(b.hudText[0]) + b.hudText.Substring(1), 20, SidUI.Body, SidUI.InkSoft);
            }
            SidUI.Label(column, "Esc closes the phone · the pause menu lists every control.", 20, SidUI.Body, SidUI.InkSoft);
        }

        static void Journal()
        {
            var s = SidSave.State;
            var view = SidUI.Scroll(content, out var col); view.Fill();
            StackLayout(col, 16, 4); SidUI.Fit(col);
            var g = SidQuests.Current();
            Card(col, g.title, g.text, SidUI.Hex("#FFF4C9"));
            foreach (var q in s.quests.Where(q => !q.done))
            {
                if (q.id == "commission") Card(col, "Commission: " + q.data, "For " + SidCast.Get(q.target)?.name + " · " + q.reward + " coins" + (s.Count("quilt") > 0 ? " · quilt ready!" : ""), SidUI.Hex("#E3F0EC"));
                if (q.id == "post") Card(col, "Bea's post round", "Letters for: " + string.Join(", ", q.data.Split(',').Select(x => SidCast.Get(x)?.first)), SidUI.Hex("#E7EEF6"));
                if (q.id == "hal_fish") Card(col, "Fish for Hal", "Catch " + q.data + " fish from the pier.", SidUI.Hex("#E7EEF6"));
                if (q.id == "thimbles") Card(col, "The missing thimbles", "Found " + s.Count("thimble") + " of 5. They glint in the sun.", SidUI.Hex("#F3E7EF"));
            }
            Card(col, "Your Sidney so far", "Quilts made: " + s.quiltsMade + " · Fish caught: " + s.fishCaught + " · Coffees served: " + s.coffeesServed + " · Bouquets: " + s.flowersArranged + " · Days in Sidney: " + s.day, SidUI.Cream);
        }
        static void Card(Transform parent, string title, string text, Color c)
        {
            var p = SidUI.Panel(parent, c, SidUI.RoundLg, "Card"); StackLayout((RectTransform)p.transform, 8, 20);
            SidUI.Label(p.transform, title, 26, SidUI.Title);
            SidUI.Label(p.transform, text, 23, SidUI.Body, SidUI.Ink, TextAnchor.UpperLeft);
        }

        static void Friends()
        {
            var s = SidSave.State;
            var view = SidUI.Scroll(content, out var c); view.Fill();
            var grid = c.gameObject.AddComponent<GridLayoutGroup>(); grid.cellSize = new Vector2(690, 150); grid.spacing = new Vector2(16, 16); grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 2;
            SidUI.Fit(c);
            foreach (var p in SidCast.People)
            {
                var f = s.Friend(p.id);
                var card = SidUI.Panel(c, f.met ? SidUI.Cream : SidUI.PaperDark, SidUI.RoundLg, p.id);
                var face = f.met ? SidUI.Portrait(p.id) : null;      // shared sprites: opening the tab no longer leaks new ones
                var ic = SidUI.Icon(card.transform, face ? face : SidUI.Circle, f.met ? Color.white : SidUI.InkSoft, 120);
                ((RectTransform)ic.transform).At(new Vector2(0, 0.5f), new Vector2(16, 0), new Vector2(120, 120));
                var t = SidUI.Label(card.transform, f.met ? "<b>" + p.name + "</b>\n<size=19>" + p.role + "</size>\n" + SidUI.Hearts(f.Hearts) + (f.met ? "\n<size=18>Loves: " + string.Join(", ", p.loves.Take(2).Select(SidCatalog.Name)) + "</size>" : "") : "<b>???</b>\nYou haven't met yet.", 24, SidUI.Body, SidUI.Ink, TextAnchor.MiddleLeft);
                ((RectTransform)t.transform).Place(Vector2.zero, Vector2.one, new Vector2(156, 8), new Vector2(-16, -8));
            }
        }

        static void Bag()
        {
            var s = SidSave.State;
            var view = SidUI.Scroll(content, out var c); view.Fill();
            var grid = c.gameObject.AddComponent<GridLayoutGroup>(); grid.cellSize = new Vector2(200, 220); grid.spacing = new Vector2(14, 14); grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 6;
            SidUI.Fit(c);
            if (s.inventory.Count == 0) SidUI.Label(c, "Your bag is empty.", 26);
            foreach (var st in s.inventory.OrderBy(i => SidCatalog.Get(i.id)?.category))
            {
                var it = SidCatalog.Get(st.id);
                var card = SidUI.Panel(c, SidUI.Cream, SidUI.RoundLg, st.id);
                var ic = SidUI.Icon(card.transform, SidUI.ItemIcon(st.id), Color.white, 120); ((RectTransform)ic.transform).At(new Vector2(0.5f, 1), new Vector2(0, -10), new Vector2(120, 120));
                var t = SidUI.Label(card.transform, (it?.name ?? st.id) + "\n<b>×" + st.count + "</b>", 20, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter);
                ((RectTransform)t.transform).Place(Vector2.zero, new Vector2(1, 0), new Vector2(6, 6), new Vector2(-6, 84));
            }
        }
    }
}
