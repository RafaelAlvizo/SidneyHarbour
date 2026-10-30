using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Cat = SidneyHarbor.Game.SidMapMarkers.Cat;

namespace SidneyHarbor.Game
{
    /// <summary>The player's phone: Map, Journal, Friends, Bag and Settings tabs.</summary>
    public static class SidPhone
    {
        static GameObject root; static RectTransform content; static string tab;
        static readonly Dictionary<string, Button> tabsById = new Dictionary<string, Button>();

        public static void Open(string which)
        {
            var game = SidGame.I;
            if (!game || !game.Started || (game.Mode != SidGame.GameMode.Play && game.Mode != SidGame.GameMode.Phone)) return;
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
            foreach (var (id, label) in new[] { ("map", "Map"), ("journal", "Journal"), ("friends", "Friends"), ("bag", "Bag"), ("actions", "Actions"), ("profile", "Profile"), ("settings", "Settings") })
            {
                if (id == "profile" && (SidAccount.Automated || !SidAccount.SignedIn)) continue;     // player accounts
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
            if (!root) return;
            Dismiss();
            if (SidGame.I && SidGame.I.Mode == SidGame.GameMode.Phone)
                SidGame.I.SetMode(SidGame.GameMode.Play);
        }

        static void Dismiss()
        {
            if (root) { root.SetActive(false); UnityEngine.Object.Destroy(root); }
            root = null; content = null; tab = null; tabsById.Clear();
            SidSave.SaveSettings(); SidGame.ApplySettings();
        }

        // A modal can cover the phone and return to it. All other departures end this phone session.
        internal static void SyncMode(SidGame.GameMode mode)
        {
            if (!root) return;
            if (mode != SidGame.GameMode.Phone && mode != SidGame.GameMode.Window) { Dismiss(); return; }
            root.SetActive(mode == SidGame.GameMode.Phone);
            if (root.activeSelf) root.transform.SetAsLastSibling();
        }

        static void Show(string which)
        {
            if (!content || !SidGame.I || SidGame.I.Mode != SidGame.GameMode.Phone) return;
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
                case "profile": SidAccountUI.ProfilePanel(content); break;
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
            var viewButtons = new List<Button>();
            void SelectView(int selected) { for (int i = 0; i < viewButtons.Count; i++) SidUI.SetChoice(viewButtons[i], i == selected); }
            viewButtons.Add(SidUI.Button(toolbar, "Whole town", () => { map.ResetView(); SelectView(0); }, SidUI.Style.Secondary, 19, 156, 50));
            viewButtons.Add(SidUI.Button(toolbar, "Find me", () => { if (SidPlayer.I) { map.Focus(SidPlayer.I.transform.position); SelectView(1); } }, SidUI.Style.Secondary, 19, 130, 50));
            viewButtons.Add(SidUI.Button(toolbar, "Show goal", () => { if (goal.where.HasValue) { map.Focus(goal.where.Value); SelectView(2); } }, SidUI.Style.Secondary, 19, 140, 50));
            viewButtons[1].interactable = SidPlayer.I;
            viewButtons[2].interactable = goal.where.HasValue;
            SelectView(0);
            var endRoute = SidUI.Button(toolbar, "End route", SidRoute.End, SidUI.Style.Secondary, 19, 150, 50);
            endRoute.interactable = SidRoute.Active;
            SidUI.SetChoice(endRoute, SidRoute.Active);
            bool hadRoute = SidRoute.Active;
            var frame = SidUI.Panel(mapColumn, SidUI.Hex("#AED6DA"), SidUI.RoundLg, "Map viewport");
            var fr = ((RectTransform)frame.transform).Place(Vector2.zero, Vector2.one, new Vector2(0, 38), new Vector2(0, -66));
            frame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var img = SidUI.New("Atlas", fr);
            var ri = img.gameObject.AddComponent<RawImage>(); ri.texture = Resources.Load<Texture2D>("sidney_map");
            Canvas.ForceUpdateCanvases();
            map = frame.gameObject.AddComponent<SidMapView>(); map.Init(img, SidMapMarkers.World, percentage, plus, minus);
            var routeLine = SidUI.New("Route", map.RouteLayer).Fill().gameObject.AddComponent<SidRouteLine>();     // pans and zooms with the map
            routeLine.width = 9; routeLine.casing = 3;
            var hint = SidUI.Label(mapColumn, "Scroll to zoom · Drag to explore · Click a place for directions or a taxi · Right-click to drop a marker", 18, SidUI.Bold, SidUI.InkSoft);
            hint.rectTransform.Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 30));

            // street and area names, then the pins from least to most important (later pins draw on top)
            foreach (var street in SidMapMarkers.Streets)
                foreach (var spot in street.NameSpots()) map.AddName(street.name.ToUpperInvariant(), spot, true, street.northSouth);
            // an area whose name a pin already carries (The Cove, the marina, the fishing pier) isn't printed twice
            var pinned = new HashSet<string>(SidMapMarkers.Activities().Select(a => a.label), StringComparer.OrdinalIgnoreCase);
            if (w) foreach (var p in w.Pois("postcard")) pinned.Add(p.S("label"));
            foreach (var area in SidMapMarkers.Areas.Where(a => !pinned.Contains(a.name))) map.AddName(area.name, area.pos, false, area.vertical);
            // picking a place (a pin, or a right-click anywhere) opens a card with the way there, like a maps app
            Vector3? picked = null; string pickedLabel = null; SidRoute.Plan preview = null; int previewKey = 0;
            RectTransform placeCard = null; Text placeTitle = null, placeInfo = null; Button placeGo = null, placeTaxi = null;
            bool RoutingTo(Vector3 p) => SidRoute.Active && (SidRoute.Destination.Value - p).sqrMagnitude < 1;
            void Head(Vector3 p, string label)
            {
                picked = p; pickedLabel = label;
                preview = SidRoute.Make(SidRoute.From(), p, SidRoute.HowNow()); previewKey++;
                map.Frame(preview.points);
                var from = SidRoute.From();
                placeTitle.text = label;
                placeInfo.text = SidRoute.Summary(preview.Length, preview.mode) + " · to the " + SidMapMarkers.Heading(SidMapMarkers.Bearing(from, p));
                SidUI.SetLabel(placeGo, RoutingTo(p) ? "End route" : "Start route");
                placeTaxi.interactable = !SidTaxi.Busy && !SidVehicle.Driving;
                placeCard.gameObject.SetActive(true);
            }
            void Unpick() { picked = null; preview = null; placeCard.gameObject.SetActive(false); }
            map.onMark = p => Head(p, "Your marker");
            foreach (var n in SidNPC.All.Where(n => !n.atHome && SidSave.State.Friend(n.person.id).met))
            {
                var npc = n;
                map.AddPin(SidMapMarkers.Badge(fr, Cat.Friend, "person", 20), n.transform.position, n.person.first, 20, 10,
                    () => npc && !npc.atHome ? (Vector3?)npc.transform.position : null, Cat.Friend, captionZoom: 1.8f);
            }
            if (SidCozyData.Load()) foreach (var pl in SidCozyData.Places)
            {
                var stand = pl; map.AddPin(SidMapMarkers.Badge(fr, Cat.Taxi, "taxi", 20), pl.stand, null, 20, 6, layer: Cat.Taxi, onClick: () => Head(stand.stand, stand.label + " taxi stand"));
            }
            foreach (var st in SidStore.All.Where(x => x.kind == SidStore.Kind.Apartment))
            {
                var flat = st; map.AddPin(SidMapMarkers.Badge(fr, Cat.Apartment, null, 20), st.DoorPosition, null, 20, 5, layer: Cat.Apartment, onClick: () => Head(flat.DoorPosition, flat.label));
            }
            if (w) foreach (var p in w.Pois("postcard"))
            {
                var at = p.V3("pos"); var label = p.S("label");
                map.AddPin(SidMapMarkers.Badge(fr, Cat.Landmark, "landmark", 22), at, label, 22, 30, layer: Cat.Landmark, onClick: () => Head(at, label));
            }
            if (SidHousing.I && SidHousing.I.PickingHome) foreach (var plot in SidHousing.I.plots)
                if (SidHousing.I.IsFree(plot.id))
                {
                    var at = plot.World(0, 0); var label = "Available: " + plot.label;
                    map.AddPin(SidMapMarkers.Badge(fr, Cat.Lot, "plot", 18), at, label, 18, 40, layer: Cat.Lot, onClick: () => Head(at, label), captionZoom: 2.6f);
                }
            foreach (var st in SidStore.All.Where(x => x.kind == SidStore.Kind.Shop || x.kind == SidStore.Kind.Counter))
            {
                var shop = st; map.AddPin(SidMapMarkers.Badge(fr, Cat.Shop, null, 28), st.DoorPosition, st.label, 28, 50, layer: Cat.Shop, onClick: () => Head(shop.DoorPosition, shop.label), captionZoom: 1.35f);
            }
            foreach (var spot in SidMapMarkers.Activities())
            {
                var a = spot; bool closed = a.open != null && !a.open();
                map.AddPin(SidMapMarkers.Badge(fr, Cat.Activity, a.glyph, 28), a.pos, a.label + (closed ? " · closed now" : ""), 28, 60,
                    layer: Cat.Activity, onClick: () => Head(a.pos, a.label), open: a.open, captionZoom: 1.15f);
            }
            map.AddPin(SidMapMarkers.Badge(fr, Cat.Taxi, "taxi", 26), Vector3.zero, "Your taxi", 26, 84,
                () => SidTaxi.Car && !SidTaxi.Riding ? (Vector3?)SidTaxi.Car.position : null);
            if (SidVehicle.Player) map.AddPin(SidMapMarkers.Badge(fr, Cat.Car, "car", 28), Vector3.zero, "Your car", 28, 85,
                () => SidVehicle.Available && SidVehicle.Inside != SidVehicle.Player ? (Vector3?)SidVehicle.Player.transform.position : null,
                onClick: () => { if (SidVehicle.Player) Head(SidVehicle.Player.transform.position, "Your car"); });
            var home = SidMapMarkers.HomeDoor();
            if (home.HasValue)
            {
                string homeLabel = SidHousing.I && SidHousing.I.HouseStore ? "Your house" : "Your cottage";
                map.AddPin(SidMapMarkers.Badge(fr, Cat.Home, null, 34), home.Value, homeLabel, 34, 90, onClick: () => Head(home.Value, homeLabel));
            }
            if (goal.where.HasValue) map.AddPin(SidMapMarkers.Badge(fr, Cat.Goal, "flag", 32), goal.where.Value, "Goal · " + goal.title, 32, 95,
                onClick: () => Head(goal.where.Value, goal.title), pulse: true);
            map.AddPin(SidMapMarkers.Badge(fr, Cat.Destination, "pin", 32), Vector3.zero, "Destination", 32, 97, () => picked ?? SidRoute.Destination, pulse: true);
            map.TrackPlayers(FaceYou);
            // a north arrow in the corner: this map always keeps north at the top
            var rose = SidUI.Icon(fr, SidUI.Circle, SidUI.Paper, 60); rose.name = "North arrow";
            ((RectTransform)rose.transform).At(new Vector2(1, 1), new Vector2(-14, -14), new Vector2(60, 60));
            map.Avoid((RectTransform)rose.transform);
            var roseShadow = rose.gameObject.AddComponent<Shadow>(); roseShadow.effectColor = new Color(0, 0, 0, 0.25f); roseShadow.effectDistance = new Vector2(0, -2);
            var needle = SidUI.Icon(rose.transform, SidMapMarkers.Pointer, SidUI.Heart, 28); ((RectTransform)needle.transform).At(new Vector2(0.5f, 0.5f), new Vector2(0, 7), new Vector2(28, 28));
            var north = SidUI.Label(rose.transform, "N", 16, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleCenter); north.rectTransform.At(new Vector2(0.5f, 0), new Vector2(0, 3), new Vector2(30, 22));
            // the place card along the bottom of the map: name, how far, and Start route / Taxi here
            var cardPanel = SidUI.Panel(fr, SidUI.Paper, SidUI.RoundLg, "Place card", true);
            placeCard = ((RectTransform)cardPanel.transform).At(new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(660, 150));
            map.Avoid(placeCard);
            placeTitle = SidUI.Label(placeCard, "", 26, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft);
            placeTitle.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(24, -50), new Vector2(-80, -14));
            placeTitle.horizontalOverflow = HorizontalWrapMode.Wrap; placeTitle.verticalOverflow = VerticalWrapMode.Truncate;
            placeTitle.resizeTextForBestFit = true; placeTitle.resizeTextMinSize = 18; placeTitle.resizeTextMaxSize = placeTitle.fontSize;
            placeInfo = SidUI.Label(placeCard, "", 18, SidUI.Bold, SidUI.InkSoft, TextAnchor.UpperLeft);
            placeInfo.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(24, -80), new Vector2(-24, -52));
            var cardClose = SidUI.CloseButton(placeCard, Unpick, 44); ((RectTransform)cardClose.transform).At(new Vector2(1, 1), new Vector2(-14, -14), new Vector2(44, 44));
            var cardButtons = SidUI.HStack(placeCard, 12); cardButtons.Place(Vector2.zero, new Vector2(1, 0), new Vector2(24, 14), new Vector2(-24, 66));
            placeGo = SidUI.Button(cardButtons, "Start route", () =>
            {
                if (!picked.HasValue) return;
                if (RoutingTo(picked.Value)) { SidRoute.End(); Unpick(); return; }
                var to = picked.Value; var label = pickedLabel;
                SidRoute.Start(to, label);
                Close();
                SidHUD.I?.Toast("Route to " + label + " started. Follow the blue line on your minimap.", SidUI.Sea, 4);
            }, SidUI.Style.Primary, 21, 230, 52);
            placeTaxi = SidUI.Button(cardButtons, "Taxi here", () =>
            {
                if (!picked.HasValue) return;
                var to = picked.Value; var label = pickedLabel;
                SidRoute.Start(to, label);          // the minimap shows the ride, then any walk left after the drop-off
                Close();
                SidTaxi.Request(SidTravel.Stop(to, label));
            }, SidUI.Style.Secondary, 21, 200, 52);
            placeCard.gameObject.SetActive(false);
            // already on a route: its card is up as soon as the map opens, with End route on it
            if (SidRoute.Active)
            {
                picked = SidRoute.Destination; pickedLabel = SidRoute.Label;
                placeTitle.text = SidRoute.Label;
                placeInfo.text = SidRoute.Current != null ? "On your way · " + SidRoute.Summary(SidRoute.Remaining, SidRoute.Current.mode) : "On your way";
                SidUI.SetLabel(placeGo, "End route");
                placeTaxi.interactable = !SidTaxi.Busy && !SidVehicle.Driving;
                placeCard.gameObject.SetActive(true);
                if (SidRoute.Current != null) map.Frame(SidRoute.Current.points);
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
            if (SidPlayer.I)
            {
                var here = InfoCard(side, "You are here", SidUI.Hex("#E6EEFB"));
                SidUI.Label(here, SidMapMarkers.WhereIs(SidPlayer.I.transform.position) + " · facing " + SidMapMarkers.Heading(SidPlayer.I.transform.eulerAngles.y), 20, SidUI.Bold, SidUI.Ink, TextAnchor.UpperLeft);
            }
            var goalCard = InfoCard(side, "Current goal", SidUI.Hex("#E7F1E8"));
            SidUI.Label(goalCard, goal.text, 22, SidUI.Bold, SidUI.Ink, TextAnchor.UpperLeft);
            if (goal.where.HasValue) SidUI.Button(goalCard, "Show on map", () => map.Focus(goal.where.Value), SidUI.Style.Secondary, 19, 0, 50);
            var destCard = InfoCard(side, "Destination", SidUI.Hex("#E9ECF5"));
            var destText = SidUI.Label(destCard, "", 19, SidUI.Bold, SidUI.Ink, TextAnchor.UpperLeft);
            string destShown = null;
            map.onRefresh = () =>
            {
                // the line: the place you're looking at, else the route you're on
                if (preview != null) routeLine.Show(preview, -previewKey);
                else routeLine.Show(SidRoute.Current, SidRoute.Version);
                string text = "Click any place on the map for directions or a taxi, or right-click to drop your own marker. Your minimap shows the way.";
                if (SidRoute.Active && SidRoute.Current != null)
                {
                    float facing = SidPlayer.I ? SidPlayer.I.transform.eulerAngles.y : 0;
                    text = "<b>" + SidRoute.Label + "</b>\n" + SidRoute.Summary(SidRoute.Remaining, SidRoute.Current.mode) + "\n" + (SidRoute.NextStep(facing) ?? "");
                }
                if (text != destShown) { destShown = text; destText.text = text; }
                endRoute.interactable = SidRoute.Active;
                if (hadRoute != SidRoute.Active) { hadRoute = SidRoute.Active; SidUI.SetChoice(endRoute, hadRoute); }
                if (preview == null && picked.HasValue && !SidRoute.Active) Unpick();      // the route ended (toolbar, arrival)
            };
            var s = SidSave.State;
            var today = InfoCard(side, "Today", SidUI.Cream);
            SidUI.Label(today, s.DayName + ", " + s.Season.ToLowerInvariant() + " " + s.DayOfSeason + " · " + s.Clock, 20, SidUI.Bold, SidUI.Ink, TextAnchor.UpperLeft);
            string weather = w && w.rain > 0.6f ? "Heavy rain" : w && w.rain > 0.12f ? "Light rain" : s.weather == 0 ? "Sunny, the odd shower" : s.weather == 1 ? "Cloudy with showers" : "Showery, some heavy";
            SidUI.Label(today, weather, 18, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft);
            // the legend: the same markers as the map; click a row to show or hide that kind of place
            var legend = InfoCard(side, "On the map", SidUI.Cream);
            SidUI.Label(legend, "Zoom in for more place names.", 18, SidUI.Body, SidUI.InkSoft);
            LegendRow(legend, row => SidMapMarkers.PlayerMarker(row, 30, false).Size(30, 30), "You · the arrow shows where you face");
            LegendRow(legend, row => SidMapMarkers.Badge(row, Cat.Player, "person", 30), "Other players · teal name badges");
            LegendRow(legend, row => SidMapMarkers.Badge(row, Cat.Home, null, 30), "Your home");
            LegendRow(legend, row => SidMapMarkers.Badge(row, Cat.Car, "car", 30), "Your car");
            LegendRow(legend, row => SidMapMarkers.Badge(row, Cat.Goal, "flag", 30), "Current goal");
            LegendRow(legend, row => SidMapMarkers.Badge(row, Cat.Destination, "pin", 30), "Your destination");
            SidUI.Label(legend, "Click to show or hide:", 16, SidUI.Heavy, SidUI.InkSoft);
            LayerRow(legend, Cat.Activity, "star", "Activities · faded when closed");
            LayerRow(legend, Cat.Shop, null, "Shops · E at the door");
            if (SidHousing.I && SidHousing.I.PickingHome) LayerRow(legend, Cat.Lot, "plot", "Free lots · choose your home");
            LayerRow(legend, Cat.Apartment, null, "Apartments & roof gardens");
            LayerRow(legend, Cat.Taxi, "taxi", "Taxi stands");
            LayerRow(legend, Cat.Landmark, "landmark", "Postcard landmarks");
            LayerRow(legend, Cat.Friend, "person", "Friends you've met");
            ToggleRow(legend, row => { var t = SidUI.Label(row, "Aa", 18, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleCenter); t.rectTransform.Size(30, 30); return t.rectTransform; },
                "Street & area names", () => SidMapMarkers.StreetNames, v => SidMapMarkers.StreetNames = v);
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
        /// <summary>The "You" pin: the arrow turns to where you face, the cone to where the camera looks.</summary>
        static void FaceYou(RectTransform icon)
        {
            if (!SidPlayer.I) return;
            var arrow = icon.Find("Arrow"); if (arrow) arrow.localRotation = Quaternion.Euler(0, 0, -SidPlayer.I.transform.eulerAngles.y);
            var cone = icon.Find("Cone"); var cam = Camera.main;
            if (cone) { cone.gameObject.SetActive(cam); if (cam) cone.localRotation = Quaternion.Euler(0, 0, -cam.transform.eulerAngles.y); }
        }

        static RectTransform LegendRow(Transform parent, Func<RectTransform, RectTransform> icon, string text)
        {
            var row = SidUI.HStack(parent, 12); row.Size(0, 38);
            icon(row);
            SidUI.Label(row, text, 18, SidUI.Body, SidUI.InkSoft).rectTransform.Flex();
            return row;
        }
        static void LayerRow(Transform parent, Cat cat, string glyph, string text) =>
            ToggleRow(parent, row => SidMapMarkers.Badge(row, cat, glyph, 30), text, () => SidMapMarkers.IsShown(cat), v => SidMapMarkers.Shown[cat] = v);
        /// <summary>A legend row that switches its markers on the map on and off.</summary>
        static void ToggleRow(Transform parent, Func<RectTransform, RectTransform> icon, string text, Func<bool> get, Action<bool> set)
        {
            var row = LegendRow(parent, icon, text);
            var state = SidUI.Label(row, "", 14, SidUI.Heavy, SidUI.SageDark, TextAnchor.MiddleRight); state.rectTransform.Size(64, 30);
            var group = row.gameObject.AddComponent<CanvasGroup>();
            var hit = row.gameObject.AddComponent<Image>(); hit.color = new Color(1, 1, 1, 0.001f);
            var button = row.gameObject.AddComponent<Button>(); button.targetGraphic = hit; button.transition = Selectable.Transition.None;
            void Paint() { bool on = get(); state.text = on ? "SHOWN" : "HIDDEN"; state.color = on ? SidUI.SageDark : SidUI.InkSoft; group.alpha = on ? 1 : 0.5f; }
            button.onClick.AddListener(() => { SidAudio.Click(); set(!get()); Paint(); });
            Paint();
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
            // players: your friends list and voice/chat controls live in the People window
            {
                var card = SidUI.Panel(c, SidUI.Hex("#E3F0EC"), SidUI.RoundLg, "Players & friends");
                string line = SidFriends.Available ? SidFriends.OnlineCount + " friends online" + (SidFriends.RequestCount > 0 ? " · " + SidFriends.RequestCount + " friend requests" : "")
                    : SidAccount.SignedIn ? "Friends are offline right now" : "Sign in with an account to keep friends";
                var t = SidUI.Label(card.transform, "<b>Players & friends</b>\n<size=19>" + line + "</size>", 24, SidUI.Body, SidUI.Ink, TextAnchor.MiddleLeft);
                ((RectTransform)t.transform).Place(Vector2.zero, Vector2.one, new Vector2(24, 8), new Vector2(-250, -8));
                var b = SidUI.Button(card.transform, "People · P", () => SidPeople.Open(), SidUI.Style.Primary, 21, 200, 54);
                ((RectTransform)b.transform).At(new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(200, 54));
            }
            // players first: friends online (who "Friends only" lets drive your car) and anyone visiting now
            foreach (var e in SidCarSettings.Roster(SidSave.Settings.playerFriends))
            {
                var here = SidNetPlayer.All.FirstOrDefault(p => p && p.IsSpawned && !p.IsOwner && p.Key == e.id);
                bool account = here && SidFriends.Available && !string.IsNullOrEmpty(here.AccountId);
                bool friend = account ? SidFriends.IsFriend(here.AccountId) : SidSave.Settings.IsFriend(e.id);
                var card = SidUI.Panel(c, SidUI.Cream, SidUI.RoundLg, "Player " + e.name);
                var mono = SidUI.Monogram(card.transform, e.name, 110, SidUI.SoftTint(e.id));
                ((RectTransform)mono.transform).At(new Vector2(0, 0.5f), new Vector2(20, 0), new Vector2(110, 110));
                var t = SidUI.Label(card.transform, "<b>" + e.name + "</b>\n<size=19>" + (e.here ? "Playing in town now" : "Not in town right now") + "</size>" + (friend ? "\n<color=#D9656B>♥</color> <size=19>Friend</size>" : ""), 24, SidUI.Body, SidUI.Ink, TextAnchor.MiddleLeft);
                ((RectTransform)t.transform).Place(Vector2.zero, Vector2.one, new Vector2(156, 8), new Vector2(-230, -8));
                var id = e.id; var name = e.name;
                var b = account
                    ? SidUI.Button(card.transform, friend ? "Friend ♥" : SidFriends.RelationTo(here.AccountId) == SidFriends.Relation.Sent ? "Request sent" : "More...", () => SidSocial.ShowCard(here), SidUI.Style.Secondary, 21, 190, 54)
                    : SidUI.Button(card.transform, friend ? "Friend ♥" : "Add friend", () => { SidCarSettings.SetFriend(id, name, !friend); Show("friends"); }, SidUI.Style.Secondary, 21, 190, 54);
                ((RectTransform)b.transform).At(new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(190, 54));
                SidUI.SetChoice(b, friend);
            }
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
