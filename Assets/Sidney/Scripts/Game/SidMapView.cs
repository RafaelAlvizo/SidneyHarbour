using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>A clipped atlas with cursor-centred zoom, bounded dragging, street names and readable pins.
    /// Pins belong to a layer the legend can hide; clicking one (or right-clicking the map) picks a destination.</summary>
    [DefaultExecutionOrder(250)]
    public sealed class SidMapView : MonoBehaviour, IScrollHandler, IBeginDragHandler, IDragHandler, IPointerClickHandler
    {
        sealed class Pin
        {
            public RectTransform icon, caption;
            public Text text;
            public Vector3 position;
            public Func<Vector3?> follow;
            public Action<RectTransform> animate;
            public CanvasGroup group;
            public Func<bool> open;
            public float size, captionZoom;     // captionZoom: the label waits until the map is zoomed in this far
            public int priority, fontSize, order;
            public SidMapMarkers.Cat? layer;
            public bool visible, pulse, captionPlaced;
            public bool player;
            public RectTransform leader, pointer;
            public string playerName; public bool interior;
            public string label;                // shown only in the hover tooltip (places); players keep their caption
        }
        /// <summary>One place marker as the player sees it (used by the map audit).</summary>
        public struct PlaceInfo { public string label; public Vector3 world; public bool visible; public SidMapMarkers.Cat? layer; public Vector2 screen; }
        sealed class Name { public RectTransform rt; public Text text; public Vector3 position; public bool street, vertical; public int fontSize; }

        RectTransform viewport, atlas, names, routes;
        Rect world;
        Vector2 fitSize, lastViewport, lastPointer;
        float zoom = 1;
        int nextPinOrder;
        readonly List<Pin> pins = new List<Pin>();
        readonly List<Name> labels = new List<Name>();
        readonly List<Rect> occupied = new List<Rect>();
        readonly List<Rect> locationIcons = new List<Rect>();
        readonly List<RectTransform> overlays = new List<RectTransform>();
        readonly List<Name> placedNames = new List<Name>();
        readonly Vector3[] corners = new Vector3[4];
        readonly Dictionary<SidPlayerIdentity.Player, Pin> playerPins = new Dictionary<SidPlayerIdentity.Player, Pin>();
        readonly List<SidPlayerIdentity.Player> departed = new List<SidPlayerIdentity.Player>();
        Pin localPlayer; bool trackPlayers; RectTransform playerLayer; SidPlayerIdentity.Player ownPlayer;
        Text zoomText;
        Button zoomIn, zoomOut;
        public float Zoom => zoom;
        /// <summary>Right-click on the map: the world point under the cursor.</summary>
        public Action<Vector3> onMark;
        /// <summary>Runs every frame after the pins move (the sidebar's live destination line).</summary>
        public Action onRefresh;

        public void Init(RectTransform image, Rect bounds, Text readout, Button plus, Button minus)
        {
            viewport = (RectTransform)transform; atlas = image; world = bounds;
            zoomText = readout; zoomIn = plus; zoomOut = minus;
            atlas.anchorMin = atlas.anchorMax = atlas.pivot = Vector2.one * 0.5f;
            names = SidUI.New("Names", viewport); names.Fill();       // above the atlas, under every pin
            routes = SidUI.New("Routes", viewport);                  // over the names, under the pins; kept on top of the atlas
            routes.anchorMin = routes.anchorMax = routes.pivot = Vector2.one * 0.5f;
            RefreshSize();
        }

        /// <summary>A pin made from a ready-built marker (see SidMapMarkers.Badge).  <paramref name="layer"/> lets the legend
        /// hide it; <paramref name="onClick"/> makes it clickable; <paramref name="animate"/> runs on the icon each frame.</summary>
        public void AddPin(RectTransform icon, Vector3 position, string label, float size, int priority = 0, Func<Vector3?> follow = null,
            SidMapMarkers.Cat? layer = null, Action onClick = null, Action<RectTransform> animate = null, bool pulse = false, Func<bool> open = null, float captionZoom = 0, bool captioned = false)
        {
            icon.SetParent(viewport, false);
            icon.anchorMin = icon.anchorMax = icon.pivot = Vector2.one * 0.5f;
            var pin = new Pin { icon = icon, position = position, size = size, priority = priority, order = nextPinOrder++, follow = follow, layer = layer, animate = animate, pulse = pulse, open = open, captionZoom = captionZoom, label = label };
            icon.name = "Map marker " + (label ?? layer?.ToString() ?? "place");
            if (open != null) pin.group = icon.gameObject.AddComponent<CanvasGroup>();
            if (onClick != null)
            {
                var face = icon.GetComponent<Image>();
                if (face)
                {
                    face.raycastTarget = true;
                    var b = icon.gameObject.AddComponent<Button>(); b.targetGraphic = face; b.transition = Selectable.Transition.None;
                    b.onClick.AddListener(() => { SidAudio.Click(); onClick(); });
                }
            }
            // Place names are never printed on the map: they appear in one tooltip while the cursor rests on the marker.
            // Only the session's players keep a caption, which is how everyone is told apart.
            if (captioned && !string.IsNullOrEmpty(label))
            {
                var panel = SidUI.Panel(viewport, new Color(1, 0.985f, 0.955f, 0.95f), SidUI.Round, "Map label " + label);
                panel.raycastTarget = false;
                pin.caption = (RectTransform)panel.transform;
                pin.caption.anchorMin = pin.caption.anchorMax = Vector2.one * 0.5f;
                pin.caption.pivot = Vector2.zero;
                pin.text = SidUI.Label(panel.transform, label, 17, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter);
                pin.text.horizontalOverflow = HorizontalWrapMode.Overflow;
                pin.text.verticalOverflow = VerticalWrapMode.Truncate;
                pin.text.rectTransform.Fill(4);
                pin.fontSize = pin.text.fontSize;
            }
            var leader = SidUI.Panel(icon, SidUI.Sea, SidUI.Pill, "Map position leader"); leader.raycastTarget = false;
            pin.leader = (RectTransform)leader.transform; pin.leader.anchorMin = pin.leader.anchorMax = pin.leader.pivot = Vector2.one * .5f; pin.leader.SetAsFirstSibling();
            pin.leader.gameObject.SetActive(false);
            pins.Add(pin);
            pins.Sort((a, b) => a.priority == b.priority ? a.order.CompareTo(b.order) : b.priority.CompareTo(a.priority));
        }

        /// <summary>Live session markers. You keep the blue direction arrow; visitors use teal person badges.</summary>
        public void TrackPlayers(Action<RectTransform> faceYou)
        {
            trackPlayers = true;
            playerLayer = SidUI.New("Online players", viewport); playerLayer.Fill();
            localPlayer = PlayerPin(SidMapMarkers.PlayerMarker(viewport, 34, true), "You", 34, 110,
                SidMapMarkers.LocalMapPoint, faceYou);
            SyncPlayers();
        }
        Pin PlayerPin(RectTransform icon, string name, float size, int priority, Func<Vector3?> position, Action<RectTransform> animate = null)
        {
            AddPin(icon, Vector3.zero, name, size, priority, position, animate: animate, captioned: true);
            var pin = pins.Find(p => p.icon == icon); pin.player = true;
            icon.SetParent(playerLayer, false); pin.caption.SetParent(playerLayer, false);
            pin.text.supportRichText = false; pin.text.horizontalOverflow = HorizontalWrapMode.Wrap;
            pin.caption.GetComponent<Image>().color = SidUI.Hex(animate != null ? "#E6EEFB" : "#E7F3F1");
            pin.text.color = SidUI.Hex(animate != null ? "#2459A4" : "#205C63");
            var pointer = SidUI.Icon(icon, SidMapMarkers.Pointer, SidUI.Sea, 12);
            pin.pointer = (RectTransform)pointer.transform; pin.pointer.anchorMin = pin.pointer.anchorMax = pin.pointer.pivot = Vector2.one * .5f;
            return pin;
        }
        void SyncPlayers()
        {
            var roster = SidPlayerIdentity.Players;
            departed.Clear();
            foreach (var pair in playerPins)
            {
                bool present = false; for (int i = 0; i < roster.Count; i++) if (roster[i] == pair.Key) { present = true; break; }
                if (present) continue;
                pair.Value.icon.gameObject.SetActive(false); Destroy(pair.Value.icon.gameObject);
                pair.Value.caption.gameObject.SetActive(false); Destroy(pair.Value.caption.gameObject);
                pins.Remove(pair.Value); departed.Add(pair.Key);
            }
            foreach (var player in departed) playerPins.Remove(player);
            SidPlayerIdentity.Player own = null;
            foreach (var player in roster)
            {
                if (player.Local) { own = player; continue; }
                if (!playerPins.TryGetValue(player, out var pin))
                {
                    var peer = player;
                    pin = PlayerPin(SidMapMarkers.Badge(viewport, SidMapMarkers.Cat.Player, "person", 28), player.Name, 28, 105,
                        () => peer.HasPosition ? (Vector3?)peer.MapPosition : null);
                    pin.icon.name = "Online player marker"; playerPins.Add(player, pin);
                }
                if (pin.playerName != player.Name || pin.interior != player.Interior)
                {
                    pin.playerName = player.Name; pin.interior = player.Interior;
                    pin.text.text = player.Name + (player.Interior ? " (indoors)" : "");
                }
            }
            localPlayer.icon.SetAsLastSibling();             // when two players stand together, your arrow stays visible on top
            string ownName = own != null ? own.Name : null;
            ownPlayer = own;
            if (localPlayer.playerName != ownName) { localPlayer.playerName = ownName; localPlayer.text.text = own != null ? ownName + " (you)" : "You"; }
        }

        /// <summary>A street or area name printed on the map: streets in small capitals along the road (turned for
        /// north–south streets), areas in handwriting.</summary>
        public void AddName(string text, Vector3 position, bool street, bool vertical)
        {
            var t = SidUI.Label(names, text, street ? 15 : 24, street ? SidUI.Heavy : SidUI.Hand,
                street ? new Color(0.29f, 0.23f, 0.21f, 0.9f) : SidUI.Hex("#2F5F6B"), TextAnchor.MiddleCenter, "Name " + text);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var o = t.gameObject.AddComponent<Outline>(); o.effectColor = new Color(1, 0.98f, 0.94f, 0.9f); o.effectDistance = new Vector2(1.5f, -1.5f);
            var rt = t.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.one * 0.5f;
            rt.sizeDelta = new Vector2(10, Mathf.Max(24, Mathf.Ceil(t.preferredHeight)));
            if (vertical) rt.localRotation = Quaternion.Euler(0, 0, 90);
            labels.Add(new Name { rt = rt, text = t, position = position, street = street, vertical = vertical, fontSize = t.fontSize });
        }

        /// <summary>Keep labels and markers clear of controls drawn over the atlas.</summary>
        public void Avoid(RectTransform overlay) => overlays.Add(overlay);

        public void ZoomBy(float factor) => SetZoom(zoom * factor, Vector2.zero);
        public void ResetView() { zoom = 1; atlas.anchoredPosition = Vector2.zero; RefreshSize(); }
        /// <summary>A layer exactly over the map picture, above the street names and below the pins (route lines).</summary>
        public RectTransform RouteLayer => routes;

        /// <summary>Zoom and pan so a route fits, a little above the middle (a place card covers the bottom).</summary>
        public void Frame(IList<Vector3> points)
        {
            if (points == null || points.Count == 0) return;
            Vector2 min = UV(points[0]), max = min;
            foreach (var p in points) { var u = UV(p); min = Vector2.Min(min, u); max = Vector2.Max(max, u); }
            var span = Vector2.Scale(max - min, fitSize);
            var room = viewport.rect.size * new Vector2(0.7f, 0.5f);
            zoom = Mathf.Clamp(Mathf.Min(room.x / Mathf.Max(span.x, 1), room.y / Mathf.Max(span.y, 1)), 1, 3.5f);
            atlas.sizeDelta = fitSize * zoom;
            atlas.anchoredPosition = -Vector2.Scale((min + max) * 0.5f - Vector2.one * 0.5f, atlas.sizeDelta) + new Vector2(0, viewport.rect.height * 0.12f);
            ClampPan(); RefreshPins(); RefreshControls();
        }

        public void Focus(Vector3 position)
        {
            zoom = Mathf.Max(zoom, 2.2f);
            atlas.sizeDelta = fitSize * zoom;
            atlas.anchoredPosition = -Vector2.Scale(UV(position) - Vector2.one * 0.5f, atlas.sizeDelta);
            ClampPan(); RefreshPins(); RefreshControls();
        }

        public void OnScroll(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, e.position, e.pressEventCamera, out var point);
            SetZoom(zoom * Mathf.Pow(1.18f, Mathf.Clamp(e.scrollDelta.y, -4, 4)), point);
            e.Use();
        }
        public void OnBeginDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, e.position, e.pressEventCamera, out lastPointer);
        }
        public void OnDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, e.position, e.pressEventCamera, out var point);
            atlas.anchoredPosition += point - lastPointer; lastPointer = point;
            ClampPan(); RefreshPins(); e.Use();
        }
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Right || onMark == null) return;
            var hit = e.pointerPressRaycast.gameObject;             // the map itself, not a card or panel laid over it
            if (hit != gameObject && hit != atlas.gameObject) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, e.position, e.pressEventCamera, out var point);
            var uv = Vector2.Scale(point - atlas.anchoredPosition, new Vector2(1 / atlas.sizeDelta.x, 1 / atlas.sizeDelta.y)) + Vector2.one * 0.5f;
            if (uv.x < 0 || uv.x > 1 || uv.y < 0 || uv.y > 1) return;
            onMark(new Vector3(world.xMin + uv.x * world.width, 0, world.yMin + uv.y * world.height));
            e.Use();
        }
        void SetZoom(float value, Vector2 point)
        {
            float next = Mathf.Clamp(value, 1, 5);
            atlas.anchoredPosition = point - (point - atlas.anchoredPosition) * (next / zoom);
            zoom = next; atlas.sizeDelta = fitSize * zoom;
            ClampPan(); RefreshPins(); RefreshControls();
        }
        Vector2 UV(Vector3 p) => new Vector2((p.x - world.xMin) / world.width, (p.z - world.yMin) / world.height);
        Vector2 InView(Vector3 p) => atlas.anchoredPosition + Vector2.Scale(UV(p) - Vector2.one * 0.5f, atlas.sizeDelta);
        void RefreshSize()
        {
            if (!viewport || !atlas) return;
            var size = viewport.rect.size;
            float factor = Mathf.Min(size.x / world.width, size.y / world.height);
            fitSize = new Vector2(world.width, world.height) * factor;
            atlas.sizeDelta = fitSize * zoom;
            lastViewport = size; ClampPan(); RefreshControls();
        }
        void ClampPan()
        {
            var limit = Vector2.Max(Vector2.zero, (atlas.sizeDelta - viewport.rect.size) * 0.5f);
            var p = atlas.anchoredPosition;
            atlas.anchoredPosition = new Vector2(Mathf.Clamp(p.x, -limit.x, limit.x), Mathf.Clamp(p.y, -limit.y, limit.y));
        }
        void RefreshControls()
        {
            if (zoomText) zoomText.text = Mathf.RoundToInt(zoom * 100) + "%";
            if (zoomIn) zoomIn.interactable = zoom < 4.99f;
            if (zoomOut) zoomOut.interactable = zoom > 1.01f;
        }
        void LateUpdate()
        {
            if (!atlas) return;
            if (trackPlayers) SyncPlayers();
            if (viewport.rect.size != lastViewport) RefreshSize();
            RefreshPins();
            onRefresh?.Invoke();
        }
        static bool Fits(Rect rect, Rect bounds) => rect.xMin >= bounds.xMin && rect.xMax <= bounds.xMax && rect.yMin >= bounds.yMin && rect.yMax <= bounds.yMax;
        static bool Collides(Rect rect, List<Rect> reservations)
        {
            foreach (var reserved in reservations) if (reserved.Overlaps(rect)) return true;
            return false;
        }
        static Rect Padded(Rect rect, float padding) => new Rect(rect.position - Vector2.one * padding, rect.size + Vector2.one * (padding * 2));
        static Vector2 ClampPoint(Vector2 point, Rect bounds, float inset) => new Vector2(
            Mathf.Clamp(point.x, bounds.xMin + inset, bounds.xMax - inset), Mathf.Clamp(point.y, bounds.yMin + inset, bounds.yMax - inset));

        void RefreshPins()
        {
            occupied.Clear(); placedNames.Clear();
            routes.sizeDelta = atlas.sizeDelta; routes.anchoredPosition = atlas.anchoredPosition;
            var bounds = Padded(viewport.rect, -10);
            foreach (var overlay in overlays)
            {
                if (!overlay || !overlay.gameObject.activeInHierarchy) continue;
                overlay.GetWorldCorners(corners);
                var min = (Vector2)viewport.InverseTransformPoint(corners[0]);
                var max = (Vector2)viewport.InverseTransformPoint(corners[2]);
                occupied.Add(Padded(Rect.MinMaxRect(min.x, min.y, max.x, max.y), 8));
            }
            // Compensate for the phone shrinking on smaller screens, while preserving the text-size setting.
            float readability = Mathf.Clamp(.82f / Mathf.Max(.1f, Mathf.Abs(viewport.lossyScale.x)), 1, 1.6f);
            float markerScale = Mathf.Lerp(1, 1.18f, (readability - 1) / .6f);
            float beat = SidSave.Settings.reduceMotion ? 1 : 1 + .06f * Mathf.Sin(Time.unscaledTime * 4);
            locationIcons.Clear();
            foreach (var pin in pins)
            {
                if (pin.player || pin.priority < 50 || (pin.layer.HasValue && !SidMapMarkers.IsShown(pin.layer.Value))) continue;
                var position = pin.follow != null ? pin.follow() : (Vector3?)pin.position;
                if (!position.HasValue) continue;
                float radius = pin.size * markerScale * .5f + 5;
                locationIcons.Add(new Rect(InView(position.Value) - Vector2.one * radius, Vector2.one * radius * 2));
            }
            for (int phase = 0; phase < 2; phase++)
            {
                foreach (var pin in pins)
                {
                    if ((pin.priority >= 80) != (phase == 0)) continue;
                    var pos = pin.follow != null ? pin.follow() : (Vector3?)pin.position;
                    var actual = pos.HasValue ? InView(pos.Value) : Vector2.zero;
                    float size = pin.size * markerScale;
                    var at = pin.player ? ClampPoint(actual, bounds, size * .5f + 12) : actual;
                    pin.visible = pos.HasValue && (pin.player || Fits(new Rect(at - Vector2.one * size * .5f, Vector2.one * size), bounds))
                        && (!pin.layer.HasValue || SidMapMarkers.IsShown(pin.layer.Value));
                    if (pin.icon.gameObject.activeSelf != pin.visible) pin.icon.gameObject.SetActive(pin.visible);
                    pin.captionPlaced = false;
                    if (!pin.visible) continue;
                    // Priority order puts players, destinations and goals first. Nearby places fan out only a short distance;
                    // a leader retains their actual position and every place keeps its original click action.
                    var origin = at;
                    if (pin.player) at = PlacePlayer(pin, at, bounds, readability, markerScale);
                    bool placed = pin.player;
                    int attempts = pin.priority >= 50 ? 48 : 0;
                    for (int attempt = 0; !pin.player && attempt <= attempts; attempt++)
                    {
                        var rect = new Rect(at - Vector2.one * (size * .5f + 3), Vector2.one * (size + 6));
                        if (Fits(rect, bounds) && !Collides(rect, occupied)) { placed = true; break; }
                        if (attempt == attempts) { at = origin; break; }
                        float radius = 18 * (1 + attempt / 8);
                        float angle = (attempt % 8) * Mathf.PI / 4;
                        at = ClampPoint(origin + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, bounds, size * .5f + 4);
                    }
                    // Dense secondary markers reappear as zoom creates space; never cover a player's identity.
                    if (!placed && pin.priority < 50) { pin.visible = false; pin.icon.gameObject.SetActive(false); continue; }
                    var delta = actual - at; bool outside = !bounds.Contains(actual);
                    if (pin.pointer)
                    {
                        pin.pointer.gameObject.SetActive(outside);
                        if (outside) { pin.pointer.anchoredPosition = delta.normalized * (pin.size * .5f + 7); pin.pointer.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg - 90); }
                    }
                    float length = Mathf.Max(0, delta.magnitude / markerScale - pin.size * .5f);
                    pin.leader.gameObject.SetActive(!outside && length > 3);
                    if (!outside && length > 3)
                    {
                        pin.leader.sizeDelta = new Vector2(1.5f, length); pin.leader.anchoredPosition = delta.normalized * (pin.size * .5f + length * .5f);
                        pin.leader.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg - 90);
                    }
                    pin.icon.anchoredPosition = at;
                    pin.icon.localScale = Vector3.one * markerScale * (pin.pulse ? beat : 1);
                    if (pin.group) pin.group.alpha = pin.open() ? 1 : .55f;
                    pin.animate?.Invoke(pin.icon);
                    occupied.Add(new Rect(at - Vector2.one * (size * .5f + 4), Vector2.one * (size + 8)));
                }
                if (phase == 0) PlaceCaptions(bounds, readability, markerScale, true);
            }
            // Personal information gets first choice of space. Streets then reserve their real text footprint
            // before secondary place captions; rotated names use a rotated bounding box too.
            names.gameObject.SetActive(SidMapMarkers.StreetNames);
            foreach (var n in labels)
            {
                if (!SidMapMarkers.StreetNames || (n.street && zoom < 1.35f)) { n.rt.gameObject.SetActive(false); continue; }
                n.text.fontSize = Mathf.RoundToInt(n.fontSize * readability);
                var size = new Vector2(Mathf.Ceil(n.text.preferredWidth) + 6, Mathf.Ceil(n.text.preferredHeight) + 4);
                n.rt.sizeDelta = size;
                var footprint = n.vertical ? new Vector2(size.y, size.x) : size;
                var at = InView(n.position);
                bool repeat = false;
                foreach (var placed in placedNames)
                    if (placed.text.text == n.text.text && Vector2.Distance(at, placed.rt.anchoredPosition) < Mathf.Max(180, size.x + 32)) { repeat = true; break; }
                if (repeat) { n.rt.gameObject.SetActive(false); continue; }
                bool visible = false;
                // Slide along the street only, keeping the name attached to the correct road.
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    float slide = attempt == 0 ? 0 : (attempt % 2 == 1 ? 1 : -1) * ((attempt + 1) / 2) * 24;
                    var candidate = at + (n.vertical ? Vector2.up : Vector2.right) * slide;
                    var rect = new Rect(candidate - footprint * .5f, footprint);
                    if (!Fits(rect, bounds) || Collides(Padded(rect, 4), occupied)) continue;
                    n.rt.anchoredPosition = candidate; visible = true;
                    occupied.Add(Padded(rect, 5)); placedNames.Add(n); break;
                }
                n.rt.gameObject.SetActive(visible);
            }
            PlaceCaptions(bounds, readability, markerScale, false);
            foreach (var pin in pins) if (pin.caption) pin.caption.gameObject.SetActive(pin.visible && pin.captionPlaced);
            UpdateTooltip(bounds, readability, markerScale);
        }

        // ------------------------------------------------------------ hover tooltip
        RectTransform tip; Text tipText;
        /// <summary>Test hook: a screen position that stands in for the mouse.</summary>
        public Vector2? pointerOverride;
        /// <summary>The place name currently shown in the tooltip, or null while none is.</summary>
        public string TooltipText => tip && tip.gameObject.activeSelf ? tipText.text : null;
        public RectTransform TooltipRect => tip;
        /// <summary>Largest distance in pixels between a player marker and the true map point of its player (0 = exact);
        /// markers pinned to the map edge because their player is off-screen are not counted.</summary>
        public float PlayerOffset()
        {
            float worst = 0; var bounds = Padded(viewport.rect, -10);
            foreach (var pin in pins)
            {
                if (!pin.player || !pin.visible) continue;
                var pos = pin.follow != null ? pin.follow() : null;
                if (!pos.HasValue) continue;
                var actual = InView(pos.Value);
                if (!bounds.Contains(actual)) continue;
                worst = Mathf.Max(worst, Vector2.Distance(actual, pin.icon.anchoredPosition));
            }
            return worst;
        }

        /// <summary>Every place marker (not players), where it truly is and where it sits on screen.</summary>
        public List<PlaceInfo> Places()
        {
            var list = new List<PlaceInfo>(); var cam = CanvasCamera();
            foreach (var pin in pins)
            {
                if (pin.player || string.IsNullOrEmpty(pin.label)) continue;
                var pos = pin.follow != null ? pin.follow() : (Vector3?)pin.position;
                list.Add(new PlaceInfo { label = pin.label, world = pos ?? Vector3.zero, visible = pin.visible && pos.HasValue, layer = pin.layer,
                    screen = RectTransformUtility.WorldToScreenPoint(cam, pin.icon.position) });
            }
            return list;
        }
        Camera CanvasCamera()
        {
            var canvas = GetComponentInParent<Canvas>();
            canvas = canvas ? canvas.rootCanvas : null;
            return canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        }
        void UpdateTooltip(Rect bounds, float readability, float markerScale)
        {
            Pin hit = null; Vector2 local = Vector2.zero;
            var screen = pointerOverride ?? (Vector2)Input.mousePosition;
            var cam = CanvasCamera();
            bool over = !Input.GetMouseButton(0) && RectTransformUtility.RectangleContainsScreenPoint(viewport, screen, cam)
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, screen, cam, out local);
            if (over)
            {
                // a card or control laid over the map owns the cursor
                foreach (var overlay in overlays)
                {
                    if (!overlay || !overlay.gameObject.activeInHierarchy) continue;
                    if (RectTransformUtility.RectangleContainsScreenPoint(overlay, screen, cam)) { over = false; break; }
                }
            }
            if (over)
                foreach (var pin in pins)          // highest priority first, so the marker drawn on top wins
                {
                    if (pin.player || !pin.visible || string.IsNullOrEmpty(pin.label) || !pin.icon.gameObject.activeSelf) continue;
                    float r = pin.size * markerScale * .5f + 3;
                    if ((pin.icon.anchoredPosition - local).sqrMagnitude <= r * r) { hit = pin; break; }
                }
            if (hit == null) { if (tip && tip.gameObject.activeSelf) tip.gameObject.SetActive(false); return; }
            if (!tip)
            {
                var panel = SidUI.Panel(viewport, new Color(1, 0.985f, 0.955f, 0.97f), SidUI.Round, "Map place tooltip");
                panel.raycastTarget = false;
                tip = (RectTransform)panel.transform; tip.anchorMin = tip.anchorMax = Vector2.one * 0.5f; tip.pivot = Vector2.zero;
                tipText = SidUI.Label(tip, "", 17, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter);
                tipText.raycastTarget = false; tipText.supportRichText = false;
                tipText.horizontalOverflow = HorizontalWrapMode.Wrap; tipText.verticalOverflow = VerticalWrapMode.Truncate;
                tipText.rectTransform.Fill(4);
            }
            tip.SetAsLastSibling();                          // above every pin and caption
            tipText.text = hit.label; tipText.fontSize = Mathf.RoundToInt(17 * readability);
            float width = Mathf.Min(Mathf.Ceil(tipText.preferredWidth) + 20, bounds.width * .6f);
            var size = new Vector2(width, Mathf.Max(tipText.fontSize * 1.35f, SidUI.TextHeight(tipText, width - 16)) + 12);
            var at = hit.icon.anchoredPosition; float half = hit.size * markerScale * .5f;
            var pos = new Vector2(at.x - size.x * .5f, at.y + half + 8);                                  // above the marker
            if (pos.y + size.y > bounds.yMax) pos.y = at.y - half - 8 - size.y;                          // no room: below it
            pos.x = Mathf.Clamp(pos.x, bounds.xMin, Mathf.Max(bounds.xMin, bounds.xMax - size.x));
            pos.y = Mathf.Clamp(pos.y, bounds.yMin, Mathf.Max(bounds.yMin, bounds.yMax - size.y));
            tip.sizeDelta = size; tip.anchoredPosition = pos;
            if (!tip.gameObject.activeSelf) tip.gameObject.SetActive(true);
        }
        Vector2 CaptionSize(Pin pin, Rect bounds, float readability)
        {
            pin.text.fontSize = Mathf.RoundToInt(pin.fontSize * readability);
            pin.text.horizontalOverflow = HorizontalWrapMode.Wrap;
            float width = Mathf.Min(Mathf.Ceil(pin.text.preferredWidth) + 20, Mathf.Min(pin.player ? 280 : 240, bounds.width * .46f));
            return new Vector2(width, Mathf.Max(pin.text.fontSize * 1.35f, SidUI.TextHeight(pin.text, width - 16)) + 12);
        }
        Vector2 PlacePlayer(Pin pin, Vector2 origin, Rect bounds, float readability, float markerScale)
        {
            var caption = CaptionSize(pin, bounds, readability);
            float size = pin.size * markerScale, gap = size * .5f + 7;
            float rowHeight = Mathf.Max(caption.y, size) + 6;
            // The marker NEVER moves off the player's true position (that read as being "off by several streets");
            // only the name tag slides around it, a couple of rows at most, to find free space.
            Vector2 best = Vector2.zero; bool found = false;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                int row = attempt / 2;
                float shift = row == 0 ? 0 : ((row + 1) / 2) * (row % 2 == 1 ? 1 : -1) * rowHeight * .8f;
                bool left = attempt % 2 == 1;
                float offset = left ? -gap - caption.x : gap;
                var tag = new Rect(origin.x + offset, origin.y + shift - caption.y * .5f, caption.x, caption.y);
                tag.x = Mathf.Clamp(tag.x, bounds.xMin, Mathf.Max(bounds.xMin, bounds.xMax - caption.x));
                tag.y = Mathf.Clamp(tag.y, bounds.yMin, Mathf.Max(bounds.yMin, bounds.yMax - caption.y));
                if (attempt == 0) { best = tag.position; found = true; }
                if (Collides(Padded(tag, 2), occupied) || Collides(tag, locationIcons)) continue;
                best = tag.position; found = true; break;
            }
            if (found)
            {
                pin.caption.sizeDelta = caption; pin.caption.anchoredPosition = best; pin.captionPlaced = true;
                occupied.Add(new Rect(best, caption));
            }
            occupied.Add(new Rect(origin - Vector2.one * (size * .5f + 3), Vector2.one * (size + 6)));
            return origin;
        }
        void PlaceCaptions(Rect bounds, float readability, float markerScale, bool personal)
        {
            foreach (var pin in pins)
            {
                if (!pin.visible || !pin.caption || pin.captionPlaced || zoom < pin.captionZoom || (pin.priority >= 80) != personal) continue;
                var size = CaptionSize(pin, bounds, readability); float width = size.x, height = size.y;
                var at = pin.icon.anchoredPosition; float gap = pin.size * markerScale * .5f + 7;
                for (int attempt = 0; attempt < (pin.player ? 32 : 4); attempt++)
                {
                    float row = attempt / 4 * (height + 6);
                    var offset = attempt % 4 == 0 ? new Vector2(gap, -height * .5f + row) : attempt % 4 == 1 ? new Vector2(-gap - width, -height * .5f - row)
                        : attempt % 4 == 2 ? new Vector2(-width * .5f, gap + row) : new Vector2(-width * .5f, -gap - height - row);
                    var rect = new Rect(at + offset, new Vector2(width, height));
                    if (pin.player && width <= bounds.width && height <= bounds.height)
                    { rect.x = Mathf.Clamp(rect.x, bounds.xMin, bounds.xMax - width); rect.y = Mathf.Clamp(rect.y, bounds.yMin, bounds.yMax - height); }
                    if (!Fits(rect, bounds) || Collides(Padded(rect, 3), occupied)) continue;
                    occupied.Add(Padded(rect, 3)); pin.caption.anchoredPosition = rect.position; pin.caption.sizeDelta = rect.size;
                    pin.captionPlaced = true; break;
                }
            }
        }
    }
}
