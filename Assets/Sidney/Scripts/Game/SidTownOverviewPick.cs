using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Town overview location pins, building hit testing, and action cards.</summary>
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
        RectTransform markers, card, pin;
        readonly List<(RectTransform badge, Pick place)> locations = new List<(RectTransform, Pick)>();
        int storeRevision = -1;
        SidHousing.House markedHome;
        bool markedRising;
        Pick cardPick, hoverPick;
        Vector2 hoverAt;
        bool busy;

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
        bool LocationsLive => active && !returning && !busy && !SidWindows.HasOpen;

        void BuildMarkers()
        {
            DestroyUI();
            var parent = UiParent;
            if (!parent) return;
            markers = SidUI.New(PinsName, parent).Fill();
            markers.SetAsFirstSibling();     // pins sit beneath the HUD and the building card
            storeRevision = -1;
        }

        void RefreshMarkers(SidHousing.House mine)
        {
            foreach (var entry in locations)
            {
                entry.badge.gameObject.SetActive(false);
                Destroy(entry.badge.gameObject);
            }
            locations.Clear();
            storeRevision = SidStore.Revision;
            markedHome = mine;
            markedRising = mine != null && mine.rising;
            foreach (var store in SidStore.All)
            {
                if (!store || store.kind == SidStore.Kind.Residence) continue;
                var place = FromStore(store, store.DoorPosition + Vector3.up * 3f, mine);
                if (place.actions.Count == 0) continue;
                var category = place.kind == PickKind.YourHome ? SidMapMarkers.Cat.Home
                    : store.kind == SidStore.Kind.Apartment ? SidMapMarkers.Cat.Apartment : SidMapMarkers.Cat.Shop;
                var badge = SidMapMarkers.Badge(markers, category, null, 28);
                badge.name = place.title;
                badge.At(new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * 28);
                locations.Add((badge, place));
            }
        }

        void UpdateMarkers(Camera camera, bool live)
        {
            if (!markers) return;
            if (markers.gameObject.activeSelf != live) markers.gameObject.SetActive(live);
            if (!live) return;
            var mine = SidHousing.I ? SidHousing.I.Mine : null;
            if (storeRevision != SidStore.Revision || mine != markedHome || markedRising != (mine != null && mine.rising))
                RefreshMarkers(mine);
            foreach (var entry in locations)
            {
                var screen = camera.WorldToScreenPoint(entry.place.anchor);
                bool visible = screen.z > camera.nearClipPlane && camera.pixelRect.Contains(screen);
                var badge = entry.badge;
                if (badge.gameObject.activeSelf != visible) badge.gameObject.SetActive(visible);
                if (!visible) continue;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(markers, screen, null, out var at);
                badge.anchoredPosition = at;
                badge.localScale = Vector3.one * Mathf.Lerp(1f, 0.64f, Mathf.InverseLerp(65f, 280f, screen.z));
                if (PinBoost > 1.01f)
                {
                    // the tutorial: large pins without names, the same ones for everyone (your own house is somewhere else for each player)
                    badge.localScale *= PinBoost;
                    if (entry.place.kind == PickKind.YourHome) badge.gameObject.SetActive(false);
                    continue;
                }
                if (entry.place.kind == PickKind.YourHome) Spotlight(badge, HomeBoost > 1.01f, "Your house", HomeBoost);
            }
        }

        void DestroyUI()
        {
            CloseCard();
            if (markers) Destroy(markers.gameObject);
            markers = null; locations.Clear(); markedHome = null; hoverPick = null;
        }

        void UpdateUI(SidCamera c)
        {
            bool live = LocationsLive;
            UpdateMarkers(c.cam, live);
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

        Pick PickAt(SidCamera c, Vector2 screen)
        {
            // The badges pass pointer events through so a drag can start on a pin just like on the ground.
            for (int i = locations.Count - 1; i >= 0; i--)
            {
                var entry = locations[i];
                if (entry.place.store && entry.badge.gameObject.activeInHierarchy &&
                    RectTransformUtility.RectangleContainsScreenPoint(entry.badge, screen, null))
                    return entry.place;
            }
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
                if (mine != null && s == mine.store) return YourHouse(mine, p);
                if (s.id == "home" && mine == null && (!SidHousing.I || !SidHousing.I.Neighborhood) && SidWorld.I && SidWorld.I.HasCottage) return YourCottage(s, p);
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
            if (s.outside) k.actions.Add(GoThere);
            if (k.door && (!s.outside || I && I.overviewCar)) k.actions.Add(s.kind == SidStore.Kind.Apartment ? EnterLobby : s.kind == SidStore.Kind.Residence ? Visit : GoInside);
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

        /// <summary>The doorstep of a place and what to face there: where the Map screen's fast travel lands (the same spot as "Go there").</summary>
        internal static Pick Doorstep(SidStore s) => s && s.isActiveAndEnabled ? FromStore(s, s.DoorPosition, SidHousing.I ? SidHousing.I.Mine : null) : null;

        /// <summary>The doorstep of your own home (your house, or the cottage on an adventure that started there); null before you have one.</summary>
        internal static Pick HomeDoorstep()
        {
            var mine = SidHousing.I ? SidHousing.I.Mine : null;
            if (mine != null) return YourHouse(mine, mine.outside ? mine.outside.position : Vector3.zero);
            var cottage = SidStore.Get("home");
            var k = cottage ? FromStore(cottage, cottage.DoorPosition, null) : null;
            return k != null && k.kind == PickKind.YourHome ? k : null;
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
        internal static void SelectHome()
        {
            if (Active && !Returning && !Busy) I.OpenCard(HomeDoorstep());
        }

        void OpenCard(Pick k)
        {
            CloseCard();
            if (SidTutorial.TownAllowed)
            {
                if (k == null || k.kind != PickKind.YourHome) return;
                k.actions.RemoveAll(label => label != TeleportHome);
            }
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
            if (overviewCar && SidVehicle.Driving == overviewCar)
            {
                var front = k.outside ? k.outside.position : k.door ? k.door.transform.position : k.anchor;
                if (!overviewCar.ParkForVisit(front))
                {
                    SidHUD.I?.Toast("There’s no free parking near this entrance.", SidUI.Coral, 3);
                    return;
                }
            }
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
            if (k.outside) g.PlaceAt(new SidSpawn { pos = k.outside.position, yaw = k.outside.eulerAngles.y });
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
                SidArrivalHighlight.ShowDoorstep(k, k.title);
                if (k.kind == PickKind.YourHome) SidTutorial.ReturnedHome(spot);
                Debug.Log("TOWN OVERVIEW: teleported to " + k.title + " at " + spot.position.ToString("F1"));
            }
            yield return new WaitForSecondsRealtime(0.15f);
            yield return Uncover();
            busy = false;
        }

        // ---------------------------------------------------------------- the tutorial (SidSlideTour)
        /// <summary>How much bigger the player's own house pin is drawn (1: as usual).  The tutorial's "Find your way home"
        /// slide makes it big, with a pulsing gold ring and its name under it, so it is the first thing seen.</summary>
        internal static float HomeBoost = 1f;
        /// <summary>How much bigger all the location pins are drawn (1: as usual; the tutorial's Town view slide).</summary>
        internal static float PinBoost = 1f;
        internal const string PinsName = "Town locations";
        /// <summary>The location pins on the screen.</summary>
        internal static IEnumerable<RectTransform> Pins => I ? I.locations.Select(l => l.badge) : Enumerable.Empty<RectTransform>();
        /// <summary>The Town view's "Your house" pin, while it is drawn (null otherwise).</summary>
        internal static RectTransform HomeBadge
        {
            get
            {
                if (!I) return null;
                foreach (var entry in I.locations) if (entry.place.kind == PickKind.YourHome && entry.badge) return entry.badge;
                return null;
            }
        }
        /// <summary>The tutorial (SH-085): where a place's pin is on the screen (screen pixels; the HUD is an overlay
        /// canvas), or null while it is not drawn.  Summer's slide puts a ring round the Bank's.</summary>
        internal static Rect? PinOnScreen(string storeId)
        {
            if (!I || !Active) return null;
            foreach (var entry in I.locations)
            {
                if (!entry.badge || !entry.place.store || entry.place.store.id != storeId || !entry.badge.gameObject.activeInHierarchy) continue;
                var w = new Vector3[4]; entry.badge.GetWorldCorners(w);
                return Rect.MinMaxRect(w[0].x, w[0].y, w[2].x, w[2].y);
            }
            return null;
        }
        static readonly Color SpotlightGold = SidUI.Hex("#F2B33D");

        /// <summary>A pin with a pulsing gold ring and its name under it.</summary>
        static void Spotlight(RectTransform badge, bool on, string text, float boost)
        {
            var tag = badge.Find("Pin tag"); var ring = badge.Find("Pin ring");
            if (tag) tag.gameObject.SetActive(on);
            if (ring) ring.gameObject.SetActive(on);
            if (!on) return;
            float pulse = Mathf.Sin(Time.unscaledTime * 3.2f) * .5f + .5f;
            badge.localScale *= boost * (1 + .05f * pulse);
            badge.SetAsLastSibling();
            float size = badge.sizeDelta.x;
            if (!ring)
            {
                var r = SidUI.Icon(badge, SidUI.Ring, SpotlightGold, size);
                r.name = "Pin ring"; ring = r.transform;
            }
            float grow = 1.25f + .55f * (Time.unscaledTime * .9f % 1f);
            ((RectTransform)ring).At(new Vector2(.5f, .5f), Vector2.zero, Vector2.one * size * grow);
            ring.GetComponent<Image>().color = new Color(SpotlightGold.r, SpotlightGold.g, SpotlightGold.b, Mathf.Clamp01(1.9f - grow));
            if (!tag)
            {
                // (drawn at the size it is seen and scaled back down with the pin, so its letters stay sharp)
                const float k = 3f;
                var edge = SidUI.Panel(badge, SidDesign.Strokes, SidUI.Pill, "Pin tag");
                var rt = edge.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(.5f, 0); rt.pivot = new Vector2(.5f, 1);
                rt.anchoredPosition = new Vector2(0, -3); rt.sizeDelta = new Vector2(80, 22) * k; rt.localScale = Vector3.one / k;
                edge.raycastTarget = false;
                var face = SidUI.Panel(edge.transform, Color.white, SidUI.Pill, "Face");
                face.rectTransform.Fill(1.5f * k); face.raycastTarget = false;
                var label = SidDesign.Label(face.transform, text, SidDesign.Type.SmallBodyBold, SidDesign.FontColor, TextAnchor.MiddleCenter, "Name");
                label.fontSize = Mathf.RoundToInt(12 * k); label.lineSpacing = 1; label.rectTransform.Fill();
            }
        }

        /// <summary>The tutorial: the opening view over downtown, wherever the player's own house is (Town view itself opens over it).</summary>
        internal static void LookOverTown(float widen)
        {
            SidCozyData.Load();
            if (Active) TestLook(SidCozyData.Roundabout + new Vector3(-32f, 0, 18f), StartYaw, StartPitch, StartDistance * widen);
        }
        /// <summary>The tutorial: look down at a spot from this far and this steep, facing as the opening view does.</summary>
        internal static void LookAt(Vector3 at, float distance, float pitch)
        {
            if (Active) TestLook(at, I.wantYaw, pitch, distance);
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
        /// <summary>Open a place's card.</summary>
        internal static void TestOpen(Pick k) { if (Active) I.OpenCard(k); }
        /// <summary>Press a button on the open building card.</summary>
        internal static bool TestButton(string label)
        {
            if (!I || !I.card) return false;
            foreach (var b in I.card.GetComponentsInChildren<Button>())
                if (b.name == "Button " + label && b.interactable) { b.onClick.Invoke(); return true; }
            return false;
        }
    }
}
