using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Town Overview, part two (Rafa's feedback on the pov update):
    ///
    /// * The "Camera" mini menu at the bottom right while the overview is open, built from the interface guide
    ///   (<see cref="SidDesign"/>): turn the view an eighth of the way round either way (hold to keep turning), a compass
    ///   whose needle shows where north is (a click faces north), "Back to me" over your character, and a "Facing N" chip
    ///   beside its title.  Zooming is the mouse wheel's (and + / −): no buttons for it.
    /// * Pointing at a building names it beside the pointer; a click opens a small card pinned to it with what you can
    ///   do there:
    ///   - a shop, a café, the bar, the arcade, the department store (any <see cref="SidStore"/> with a door): Go inside;
    ///     the apartment blocks: Enter the lobby; Grace's House: Visit; an open-air counter: Go there;
    ///   - your own house: Go inside, Decorate (in, then decorate mode), Teleport to front door;
    ///   - a neighbour's house (the NPC houses, the neighbourhood's homes): "Someone lives here.", nothing to press yet;
    ///   - online, another player's house: their name, nothing to press.
    ///   An action fades the screen out, closes the overview (the camera is back on your character) and does it there:
    ///   the shop door is the real door (the same walk-in as clicking it on the street), the teleport puts you on your
    ///   doorstep facing the house.  A click on open ground, the card's ×, or Esc closes the card.</summary>
    public sealed partial class SidTownOverview
    {
        public const string GoInside = "Go inside", EnterLobby = "Enter the lobby", Visit = "Visit", GoThere = "Go there",
            Decorate = "Decorate", TeleportHome = "Teleport to front door";
        public const string SomeoneLivesHere = "Someone lives here.";

        public enum PickKind { Place, YourHome, Neighbour, Player }

        /// <summary>A building picked in Town Overview: what it is, and what can be done with it.</summary>
        public sealed class Pick
        {
            public PickKind kind;
            public string title, sub, body;
            public Vector3 anchor;               // the spot clicked: the card is pinned there
            public SidStore store;
            public SidInteractable door;         // the door "Go inside" walks through
            public Transform outside;            // the spot in front of the door, where a teleport lands
            public Vector3 faces;                // what the character faces when it lands there
            public readonly List<string> actions = new List<string>();
            public bool Same(Pick o) => o != null && o.kind == kind && o.title == title && o.store == store;
        }

        // ---------------------------------------------------------------- state
        RectTransform menu, card, pin;
        Text heading;
        Pick cardPick, hoverPick;
        Vector2 hoverAt;
        bool busy;
        float heldAt = -9;

        /// <summary>Tests: a pointer position (screen pixels) used instead of the mouse, and a click there.</summary>
        internal static Vector2? TestPointer; internal static bool TestPress;

        /// <summary>The building's card that is open, or null.</summary>
        public static Pick Card => I && I.card ? I.cardPick : null;
        /// <summary>An action from a card is under way (the fade, the door, the teleport).</summary>
        public static bool Busy => I && I.busy;
        /// <summary>The name of the building under the pointer (the HUD shows it beside the pointer), or null.</summary>
        public static string HoverName => Active && !I.returning && !I.busy && I.hoverPick != null && !I.hoverPick.Same(I.OpenPick) ? I.hoverPick.title : null;
        public static Vector2 HoverAt => I ? I.hoverAt : default;
        Pick OpenPick => card ? cardPick : null;

        static RectTransform UiParent => SidHUD.I && SidHUD.I.Root ? SidHUD.I.Root : SidUI.RootRT;
        bool MenuLive => active && !returning && !busy && !SidWindows.HasOpen;

        // ---------------------------------------------------------------- the "Camera" mini menu
        // Built from the interface guide (SidDesign): the title in Sour Gummy, a "Facing N" chip, the two turn buttons
        // either side of a compass (its needle points to north on the screen; a click faces north), and "Back to me".
        // Zoom is the mouse wheel's job: no buttons for it.
        const float MenuWidth = 312f;

        void BuildMenu()
        {
            DestroyUI();
            var parent = UiParent; if (!parent) return;
            menu = SidDesign.Panel(parent, "Camera menu");
            var inside = menu.Find("Inside");
            var v = inside.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(22, 22, 16, 18); v.spacing = 0; v.childAlignment = TextAnchor.UpperCenter;
            v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;

            // Camera ................................................ [Facing N]
            var top = SidUI.HStack(inside, 8, 0, TextAnchor.MiddleLeft); top.Size(0, 44);
            SidDesign.Label(top, "Camera", SidDesign.Type.H3, null, TextAnchor.MiddleLeft, "Title").rectTransform.Flex();
            var chip = SidUI.Panel(top, SidDesign.Background3, SidUI.Pill, "Facing");
            var cl = chip.gameObject.AddComponent<HorizontalLayoutGroup>(); cl.padding = new RectOffset(12, 12, 0, 0); cl.childForceExpandHeight = true;
            cl.childControlWidth = cl.childControlHeight = true; cl.childAlignment = TextAnchor.MiddleCenter;
            ((RectTransform)chip.transform).Size(0, 28);
            heading = SidDesign.Label(chip.transform, "Facing N", SidDesign.Type.SmallBodyBold, SidDesign.Primary, TextAnchor.MiddleCenter, "Heading");
            heading.horizontalOverflow = HorizontalWrapMode.Overflow;
            SidUI.New("Gap", inside).Size(0, 14);

            // [↺]  (compass)  [↻], each with its caption under it
            var keys = SidUI.HStack(inside, 22, 0, TextAnchor.MiddleCenter);
            TurnKey(keys, -1);
            Compass(keys);
            TurnKey(keys, 1);
            SidUI.New("Gap", inside).Size(0, 16);

            // Back to me
            SidDesign.Button(inside, "Back to me", () => { if (MenuLive) Recentre(); }, SidDesign.ButtonKind.Primary, 0, SidDesign.LocateIcon);
            SidUI.New("Gap", inside).Size(0, 10);
            SidDesign.Label(inside, "Scroll to zoom · drag to move around", SidDesign.Type.SmallBody, SidDesign.FontSoft, TextAnchor.MiddleCenter, "Hint")
                .rectTransform.Size(0, 20);

            // above the row of HUD buttons, as tall as what's in it
            menu.At(new Vector2(1, 0), new Vector2(-32, 100), new Vector2(MenuWidth, 400));
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)inside);
            menu.sizeDelta = new Vector2(MenuWidth, LayoutUtility.GetPreferredHeight((RectTransform)inside) + 4);
        }

        /// <summary>A key with its caption under it.</summary>
        RectTransform Captioned(Transform row, string caption, float width)
        {
            var col = SidUI.VStack(row, 6, 0, TextAnchor.UpperCenter, true);
            col.Size(width, 0);
            var key = SidUI.New("Key", col); key.Size(width, SidDesign.ButtonHeight);
            SidDesign.Label(col, caption, SidDesign.Type.SmallBodyBold, SidDesign.FontSoft, TextAnchor.MiddleCenter, "Caption").rectTransform.Size(0, 18);
            return key;
        }

        void TurnKey(Transform row, int way)
        {
            var at = Captioned(row, way < 0 ? "Turn left" : "Turn right", 72);
            var b = SidDesign.Button(at, "", () => { if (MenuLive && Time.unscaledTime - heldAt > 0.25f) Turn(way * 45); },
                SidDesign.ButtonKind.Secondary, 72, SidDesign.RotateIcon, way < 0, way < 0 ? "Rotate left" : "Rotate right");
            ((RectTransform)b.transform).Fill();
            var hold = b.gameObject.AddComponent<SidHoldRepeat>();
            hold.onHeld = dt => { if (MenuLive) { TurnHeld(way * 100 * dt); heldAt = Time.unscaledTime; } };
        }

        RectTransform needle;
        /// <summary>The compass: the needle shows where north is on the screen; a click turns the view to face north.</summary>
        void Compass(Transform row)
        {
            var at = Captioned(row, "North", 64);
            float d = SidDesign.ButtonHeight;
            var disc = SidUI.Panel(at, SidDesign.Strokes, SidUI.Circle, "Button North");
            ((RectTransform)disc.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(d, d));
            var face = SidUI.Panel(disc.transform, SidDesign.Background3, SidUI.Circle, "Face");
            ((RectTransform)face.transform).Fill(2);
            needle = SidUI.New("Needle", face.transform);
            needle.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(d - 10, d - 10));
            var n = SidUI.Panel(needle, SidDesign.Error, SidDesign.Needle(true), "North"); n.raycastTarget = false; n.type = Image.Type.Simple;
            ((RectTransform)n.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(15, 40));
            var s = SidUI.Panel(needle, SidDesign.Strokes, SidDesign.Needle(false), "South"); s.raycastTarget = false; s.type = Image.Type.Simple;
            ((RectTransform)s.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(15, 40));
            var hub = SidUI.Panel(needle, Color.white, SidUI.Circle, "Hub"); hub.raycastTarget = false;
            ((RectTransform)hub.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(6, 6));
            var b = disc.gameObject.AddComponent<Button>();
            b.targetGraphic = face; b.navigation = new Navigation { mode = Navigation.Mode.None };
            var cb = b.colors; cb.highlightedColor = new Color(0.93f, 0.95f, 0.98f); cb.pressedColor = new Color(0.82f, 0.86f, 0.92f); cb.selectedColor = Color.white; b.colors = cb;
            b.onClick.AddListener(() => { SidAudio.Click(); if (MenuLive) FaceTo(0); });
            disc.gameObject.AddComponent<SidHover>();
        }

        /// <summary>Face north (0°), east (90°), south or west: the shortest way round.</summary>
        public static void FaceTo(float degrees) { if (Active && !I.returning) I.wantYaw += Mathf.DeltaAngle(I.wantYaw, degrees); }

        static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        /// <summary>The compass point a heading is nearest (0° north, +z on the town map).</summary>
        public static string Heading(float yawDegrees) => Points[Mathf.RoundToInt(Mathf.Repeat(yawDegrees, 360f) / 45f) % 8];

        void DestroyUI()
        {
            CloseCard();
            if (menu) Destroy(menu.gameObject);
            menu = null; heading = null; needle = null; hoverPick = null;
        }

        /// <summary>Each frame, after the camera is placed: the menu while you look round, the card pinned to its building.</summary>
        void UpdateUI(SidCamera c)
        {
            bool live = MenuLive;
            if (menu)
            {
                if (menu.gameObject.activeSelf != live) menu.gameObject.SetActive(live);
                if (live && heading) heading.text = "Facing " + Heading(yaw);
                if (live && needle) needle.localRotation = Quaternion.Euler(0, 0, yaw);       // north, as the screen shows it
            }
            if (!card) return;
            var sp = c.cam.WorldToScreenPoint(cardPick.anchor);
            bool show = live && sp.z > 0;
            if (card.gameObject.activeSelf != show) { card.gameObject.SetActive(show); pin.gameObject.SetActive(show); }
            if (!show) return;
            var parent = (RectTransform)card.parent;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, sp, null, out var at);
            pin.anchoredPosition = at;
            // above the spot, kept on the screen
            var half = parent.rect.size * 0.5f; var size = card.rect.size;
            var pos = at + new Vector2(0, 24);
            pos.x = Mathf.Clamp(pos.x, -half.x + size.x * 0.5f + 16, half.x - size.x * 0.5f - 16);
            pos.y = Mathf.Clamp(pos.y, -half.y + 16, half.y - size.y - 16);
            card.anchoredPosition = pos;
        }

        // ---------------------------------------------------------------- pointing at buildings
        void Hover(SidCamera c, bool input, bool overUI)
        {
            hoverPick = null;
            Vector2? at = TestPointer ?? (overUI || Input.GetMouseButton(0) ? (Vector2?)null : (Vector2)Input.mousePosition);
            if (!input || !at.HasValue) return;
            hoverAt = at.Value;
            hoverPick = PickAt(c, at.Value);
        }

        static Pick PickAt(SidCamera c, Vector2 screen)
        {
            var ray = c.cam.ScreenPointToRay(screen);
            return Physics.Raycast(ray, out var hit, 4000f, Mask, QueryTriggerInteraction.Ignore) ? Resolve(hit) : null;
        }

        /// <summary>A click (not a drag) at this screen point: the card of the building there, or (open ground) no card.</summary>
        void ClickAt(SidCamera c, Vector2 screen)
        {
            if (busy || returning) return;
            var k = PickAt(c, screen);
            if (k == null) { CloseCard(); return; }
            OpenCard(k);
        }

        /// <summary>What was hit, as a building with things to do (null: nothing to pick there).</summary>
        internal static Pick Resolve(RaycastHit hit)
        {
            var p = hit.point; var col = hit.collider; var t = col ? col.transform : null;
            var hs = SidHousing.I; var mine = hs ? hs.Mine : null;
            // your own house (its model, or anywhere on its lot)
            if (mine != null && (mine.root && t && t.IsChildOf(mine.root.transform) || OnLot(mine.site, p) || OnLot(mine.plot, p)))
                return YourHouse(mine, p);
            // a place with a door: a shop, a lobby, Grace's House
            var store = t ? t.GetComponentInParent<SidStore>() : null;
            if (store) { var s = FromStore(store, p, mine); if (s != null) return s; }
            // the neighbourhood's lots: a house stands there, or it's free (nothing to do from up here)
            if (hs)
                foreach (var lot in hs.plots)
                {
                    if (lot == null || !lot.Contains(p, 0.3f) || !Live(hs, lot.id)) continue;
                    var on = hs.CoveredBy(lot) ?? lot;               // half of a two-lot house
                    if (mine != null && mine.plot == on) return YourHouse(mine, p);
                    if (SidHouseSecurity.HasOtherHouse(on.id))
                    {
                        var who = SidHouseSecurity.OtherHouseOwner(on.id);
                        return Lives(PickKind.Player, string.IsNullOrEmpty(who) ? "Another player's house" : who + "'s house", on.label,
                            string.IsNullOrEmpty(who) ? "Another player lives here." : who + " lives here.", p);
                    }
                    if (hs.HouseStands(on.id)) return Lives(PickKind.Neighbour, "A neighbour's house", on.label, SomeoneLivesHere, p);
                    return null;
                }
            // the homes on Beacon Avenue's old storefront lots
            foreach (var n in SidNeighbourHome.All)
                if (n && n.isActiveAndEnabled && n.Contains(p, 0.3f)) return Lives(PickKind.Neighbour, "A neighbour's house", n.street, SomeoneLivesHere, p);
            // a building with a shop's door in its front
            var near = StoreOnBuilding(col, p);
            if (near) { var s = FromStore(near, p, mine); if (s != null) return s; }
            // the houses behind the neighbourhood, and any house the town builds by name
            if (hs && t)
                foreach (var go in hs.neighborhoodBackdropHomes)
                    if (go && go.activeInHierarchy && t.IsChildOf(go.transform)) return Lives(PickKind.Neighbour, "A neighbour's house", null, SomeoneLivesHere, p);
            for (var a = t; a; a = a.parent)
                if (a.name.StartsWith(SidHousing.NpcHousePrefix) || a.name.StartsWith("Neighbour's house ("))
                    return Lives(PickKind.Neighbour, "A neighbour's house", null, SomeoneLivesHere, p);
            return null;
        }

        static bool OnLot(SidHousePlot lot, Vector3 p) => lot != null && lot.Contains(p, 0.3f);

        static readonly HashSet<string> livePlots = new HashSet<string>();
        static int livePlotsFrame = -1;
        /// <summary>The lot is part of the town as it is now (solo, the neighbourhood, or the online town).</summary>
        static bool Live(SidHousing hs, string id)
        {
            if (livePlotsFrame != Time.frameCount) { livePlots.Clear(); foreach (var i in hs.PlotIds) livePlots.Add(i); livePlotsFrame = Time.frameCount; }
            return livePlots.Contains(id);
        }

        static Pick Lives(PickKind kind, string title, string sub, string body, Vector3 p)
            => new Pick { kind = kind, title = title, sub = sub, body = body, anchor = p };

        static Pick YourHouse(SidHousing.House h, Vector3 p)
        {
            var k = new Pick { kind = PickKind.YourHome, title = "Your house", sub = h.plot != null ? h.plot.label : null, anchor = p, store = h.store, outside = h.outside };
            k.door = h.rising ? null : h.door;
            k.faces = h.door ? h.door.transform.position : h.root ? h.root.transform.position : p;
            k.body = h.rising ? "It's still being built." : "Home sweet home.";
            if (k.door) { k.actions.Add(GoInside); k.actions.Add(Decorate); }
            if (k.outside) k.actions.Add(TeleportHome);
            return k;
        }

        static Pick FromStore(SidStore s, Vector3 p, SidHousing.House mine)
        {
            if (s.kind == SidStore.Kind.Home)
            {
                if (mine != null && (s == mine.store || s.id == "house")) return YourHouse(mine, p);
                if (s.id == "home" && SidWorld.I && SidWorld.I.HasCottage) return YourCottage(s, p);
                return Lives(PickKind.Neighbour, "A neighbour's house", null, SomeoneLivesHere, p);
            }
            var k = new Pick { kind = PickKind.Place, title = s.label, store = s, anchor = p, outside = s.outside };
            k.door = s.kind == SidStore.Kind.Counter ? null : DoorInto(s);
            k.faces = k.door ? k.door.transform.position : s.outside ? s.outside.position - s.outside.forward : s.transform.position;
            switch (s.kind)
            {
                case SidStore.Kind.Shop: k.sub = "Shop"; break;
                case SidStore.Kind.Apartment: k.sub = "Apartments"; break;
                case SidStore.Kind.Residence: k.sub = "A townsperson's home"; k.body = "You're welcome to visit."; break;
                default: k.sub = "Counter"; break;
            }
            if (k.door) k.actions.Add(s.kind == SidStore.Kind.Apartment ? EnterLobby : s.kind == SidStore.Kind.Residence ? Visit : GoInside);
            else if (s.outside) k.actions.Add(GoThere);
            return k;
        }

        /// <summary>The seaside cottage (older saves): its door is the one leading inside it.</summary>
        static Pick YourCottage(SidStore s, Vector3 p)
        {
            var w = SidWorld.I;
            var k = new Pick { kind = PickKind.YourHome, title = string.IsNullOrEmpty(s.label) ? "Your cottage" : s.label, anchor = p, store = s, outside = s.outside, body = "Home sweet home." };
            float best = float.MaxValue;
            foreach (var i in SidInteractable.All)
            {
                if (!i || i.kind != SidKind.Door || !i.target || !i.gameObject.activeInHierarchy || !w.InHome(i.target.position) || w.InHome(i.transform.position)) continue;
                float d = (i.transform.position - s.DoorPosition).sqrMagnitude;
                if (d < best) { best = d; k.door = i; }
            }
            k.faces = k.door ? k.door.transform.position : s.transform.position;
            if (k.door) { k.actions.Add(GoInside); k.actions.Add(Decorate); }
            if (k.outside) k.actions.Add(TeleportHome);
            return k;
        }

        /// <summary>The street door into a place's room: a door whose way leads into the room, from outside it.</summary>
        public static SidInteractable DoorInto(SidStore s)
        {
            if (!s || !s.room) return null;
            SidInteractable best = null; float bd = float.MaxValue;
            foreach (var i in SidInteractable.All)
            {
                if (!i || i.kind != SidKind.Door || !i.target || !i.gameObject.activeInHierarchy) continue;
                if (SidRoom.Of(i.target) != s.room || SidRoom.Of(i.transform) == s.room) continue;
                float d = (i.transform.position - s.DoorPosition).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        /// <summary>The place whose door is in the front of the building hit (the nearest one, on a long block), or null.</summary>
        static SidStore StoreOnBuilding(Collider col, Vector3 p)
        {
            if (!col) return null;
            var b = col.bounds; float wide = Mathf.Max(b.size.x, b.size.z);
            bool building = wide > 2.5f && wide < 150f;              // (not the ground of a whole district)
            SidStore best = null; float bd = float.MaxValue;
            foreach (var s in SidStore.All)
            {
                if (!s || !s.isActiveAndEnabled) continue;
                var d = s.DoorPosition; float flat = new Vector2(d.x - p.x, d.z - p.z).magnitude;
                // the door is on the footprint of what was hit, give or take the pavement (3 m), and it rises over the door
                // (a wall, a roof); or the click is on something raised right by the door
                bool over = building && d.x >= b.min.x - 3 && d.x <= b.max.x + 3 && d.z >= b.min.z - 3 && d.z <= b.max.z + 3
                    && b.max.y > d.y + 2.2f && b.min.y < d.y + 15f;
                bool on = over || flat < 7f && p.y > d.y + 0.6f;
                if (on && flat < bd) { bd = flat; best = s; }
            }
            return best;
        }

        // ---------------------------------------------------------------- the card
        const float CardWidth = 380f;

        /// <summary>The card, from the interface guide: the name in Sour Gummy (H3), the street and kind in Large Body Bold, a line
        /// in Large Body, then the things to do as the guide's buttons (the first Primary, the rest Secondary).</summary>
        void OpenCard(Pick k)
        {
            CloseCard();
            var parent = UiParent; if (!parent || k == null) return;
            cardPick = k;
            var dot = SidUI.Panel(parent, SidDesign.Primary, SidUI.Circle, "Building pin");
            dot.raycastTarget = false;
            pin = (RectTransform)dot.transform;
            pin.anchorMin = pin.anchorMax = pin.pivot = new Vector2(0.5f, 0.5f); pin.sizeDelta = new Vector2(18, 18);
            var ring = dot.gameObject.AddComponent<Outline>(); ring.effectColor = Color.white; ring.effectDistance = new Vector2(2, -2);

            card = SidDesign.Panel(parent, "Building card");
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f); card.pivot = new Vector2(0.5f, 0); card.sizeDelta = new Vector2(CardWidth, 120);
            foreach (Transform ch in card) ch.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;      // (its shadow and face)
            var v = card.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(26, 16, 16, 24); v.spacing = 4;
            v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            card.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var top = SidUI.HStack(card, 8, 0, TextAnchor.UpperLeft);
            var title = SidDesign.Label(top, k.title, SidDesign.Type.H3, null, TextAnchor.MiddleLeft, "Title");
            title.rectTransform.Size(CardWidth - 26 - 16 - 44 - 8, 0);
            SidDesign.Button(top, "×", CloseCard, SidDesign.ButtonKind.Alt, 44, null, false, "Close", 44, SidDesign.Type.GeneralBold);
            if (!string.IsNullOrEmpty(k.sub)) SidDesign.Label(card, k.sub, SidDesign.Type.LargeBodyBold, SidDesign.OnSecondary, TextAnchor.MiddleLeft, "Sub");
            if (!string.IsNullOrEmpty(k.body)) SidDesign.Label(card, k.body, SidDesign.Type.LargeBody, null, TextAnchor.MiddleLeft, "Body");
            if (k.actions.Count > 0) SidUI.New("Gap", card).Size(0, 12);
            for (int i = 0; i < k.actions.Count; i++)
            {
                var label = k.actions[i];
                if (i > 0) SidUI.New("Gap", card).Size(0, 6);
                SidDesign.Button(card, label, () => Act(k, label), i == 0 ? SidDesign.ButtonKind.Primary : SidDesign.ButtonKind.Secondary);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(card);
            card.gameObject.SetActive(false); pin.gameObject.SetActive(false);      // (UpdateUI places and shows them)
        }

        void CloseCard()
        {
            if (card) Destroy(card.gameObject);
            if (pin) Destroy(pin.gameObject);
            card = pin = null; cardPick = null;
        }

        // ---------------------------------------------------------------- doing it
        void Act(Pick k, string label)
        {
            if (busy || !active || returning || k == null) return;
            switch (label)
            {
                case GoInside: case EnterLobby: case Visit: StartCoroutine(GoIn(k, false)); break;
                case Decorate: StartCoroutine(GoIn(k, true)); break;
                case GoThere: case TeleportHome: StartCoroutine(GoTo(k)); break;
            }
        }

        /// <summary>Fade out and close the overview: the camera is back on the character, play resumes (behind the fade).</summary>
        IEnumerator Leave()
        {
            busy = true;
            CloseCard();
            if (SidHUD.I) yield return SidHUD.I.Fade(1, 0.3f);
            var g = SidGame.I;
            if (g && g.Mode == SidGame.GameMode.Overview) g.SetMode(SidGame.GameMode.Play);       // (ModeChanged closes the overview)
            else End(false);
        }
        IEnumerator Uncover() { if (SidHUD.I) yield return SidHUD.I.Fade(0, 0.45f); }

        /// <summary>In through the place's own door (the walk-in clicking it on the street plays), then decorate mode.</summary>
        IEnumerator GoIn(Pick k, bool decorate)
        {
            var door = k.kind == PickKind.YourHome && SidHousing.I && SidHousing.I.Mine != null && k.store == SidHousing.I.Mine.store
                ? (SidHousing.I.Mine.rising ? null : SidHousing.I.Mine.door) : k.door;
            yield return Leave();
            var g = SidGame.I;
            if (!door || !g || g.Mode != SidGame.GameMode.Play) { yield return Uncover(); busy = false; yield break; }
            Debug.Log("TOWN OVERVIEW: " + (decorate ? "decorate " : "go inside ") + k.title);
            g.Interact(door);
            // the door's own transition takes it from here, behind the same fade; if it didn't start (the host is asked
            // first, online) the town comes back into view
            float until = Time.unscaledTime + 0.6f;
            while (g.Mode == SidGame.GameMode.Play && Time.unscaledTime < until) yield return null;
            if (g.Mode == SidGame.GameMode.Play) yield return Uncover();
            busy = false;
            if (!decorate) yield break;
            until = Time.unscaledTime + 8f;
            while (!SidHome.CanDecorateHere && Time.unscaledTime < until) yield return null;
            if (SidHome.CanDecorateHere) SidHome.Enter();
            else SidHUD.I?.Toast("You can decorate once you're inside your home.", SidUI.Sea, 3);
        }

        /// <summary>To the doorstep, facing the door.</summary>
        IEnumerator GoTo(Pick k)
        {
            yield return Leave();
            var g = SidGame.I; var pl = SidPlayer.I; var spot = k.outside;
            if (g && pl && spot && g.Mode == SidGame.GameMode.Play)
            {
                if (pl.IsSeated) pl.Stand();
                var look = k.faces - spot.position; look.y = 0;
                float yawTo = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look).eulerAngles.y : spot.eulerAngles.y + 180;
                g.PlaceAt(new SidSpawn { pos = spot.position + Vector3.up * 0.05f, yaw = yawTo });
                Debug.Log("TOWN OVERVIEW: teleported to " + k.title + " at " + spot.position.ToString("F1"));
            }
            yield return new WaitForSecondsRealtime(0.15f);
            yield return Uncover();
            busy = false;
        }

        // ---------------------------------------------------------------- tests (SidClickMoveAudit)
        /// <summary>Look at a spot straight away: no glide.</summary>
        internal static void TestLook(Vector3 at, float yawDeg, float pitchDeg, float distance)
        {
            if (!Active) return;
            var o = I; var f = ClampToTown(at);
            o.groundY = GroundY(f); f.y = o.groundY;
            o.focus = o.wantFocus = f; o.yaw = o.wantYaw = yawDeg;
            o.pitch = o.wantPitch = Mathf.Clamp(pitchDeg, MinPitch, MaxPitch);
            o.dist = o.wantDist = Mathf.Clamp(distance, MinDistance, MaxDistance);
            o.openT = 1;
        }
        /// <summary>What a pointer at this world spot would pick (through the overview camera as it is now).</summary>
        internal static Pick TestPickAt(Vector3 world) => SidCamera.I ? PickAt(SidCamera.I, SidCamera.I.cam.WorldToScreenPoint(world)) : null;
        /// <summary>Press a button on the open card ("Go inside") or the Camera menu ("North", "Rotate left", "Back to me").</summary>
        internal static bool TestButton(string label)
        {
            if (!I) return false;
            foreach (var root in new[] { I.card, I.menu })
            {
                if (!root) continue;
                foreach (var b in root.GetComponentsInChildren<Button>(true))
                    if (b.name == "Button " + label && b.gameObject.activeInHierarchy && b.interactable) { b.onClick.Invoke(); return true; }
            }
            return false;
        }
        /// <summary>The Camera menu as it is on screen (null when hidden).</summary>
        internal static RectTransform TestMenu => I && I.menu && I.menu.gameObject.activeInHierarchy ? I.menu : null;
        internal static string TestHeading => I && I.heading ? I.heading.text : null;
        /// <summary>The compass needle's turn on the screen (degrees anticlockwise; the view's heading when it's right).</summary>
        internal static float TestNeedle => I && I.needle ? I.needle.localEulerAngles.z : float.NaN;
    }
}
