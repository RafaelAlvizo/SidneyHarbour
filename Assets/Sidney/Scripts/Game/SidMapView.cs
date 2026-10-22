using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>A clipped atlas with cursor-centred zoom, bounded dragging, street names and readable pins.
    /// Pins belong to a layer the legend can hide; clicking one (or right-clicking the map) picks a destination.</summary>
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
            public int priority;
            public SidMapMarkers.Cat? layer;
            public bool visible, pulse;
        }
        sealed class Name { public RectTransform rt; public Text text; public Vector3 position; public bool street; }

        RectTransform viewport, atlas, names, routes;
        Rect world;
        Vector2 fitSize, lastViewport, lastPointer;
        float zoom = 1;
        readonly List<Pin> pins = new List<Pin>();
        readonly List<Name> labels = new List<Name>();
        readonly List<Rect> occupied = new List<Rect>();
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
            SidMapMarkers.Cat? layer = null, Action onClick = null, Action<RectTransform> animate = null, bool pulse = false, Func<bool> open = null, float captionZoom = 0)
        {
            icon.SetParent(viewport, false);
            icon.anchorMin = icon.anchorMax = icon.pivot = Vector2.one * 0.5f;
            var pin = new Pin { icon = icon, position = position, size = size, priority = priority, follow = follow, layer = layer, animate = animate, pulse = pulse, open = open, captionZoom = captionZoom };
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
            if (!string.IsNullOrEmpty(label))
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
            }
            pins.Add(pin);
            pins.Sort((a, b) => b.priority.CompareTo(a.priority));
        }

        /// <summary>A street or area name printed on the map: streets in small capitals along the road (turned for
        /// north–south streets), areas in handwriting.</summary>
        public void AddName(string text, Vector3 position, bool street, bool vertical)
        {
            var t = SidUI.Label(names, text, street ? 13 : 24, street ? SidUI.Heavy : SidUI.Hand,
                street ? new Color(0.29f, 0.23f, 0.21f, 0.9f) : SidUI.Hex("#2F5F6B"), TextAnchor.MiddleCenter, "Name " + text);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var o = t.gameObject.AddComponent<Outline>(); o.effectColor = new Color(1, 0.98f, 0.94f, 0.9f); o.effectDistance = new Vector2(1.5f, -1.5f);
            var rt = t.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.one * 0.5f;
            rt.sizeDelta = new Vector2(10, Mathf.Max(24, Mathf.Ceil(t.preferredHeight)));
            if (vertical) rt.localRotation = Quaternion.Euler(0, 0, 90);
            labels.Add(new Name { rt = rt, text = t, position = position, street = street });
        }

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
            if (viewport.rect.size != lastViewport) RefreshSize();
            RefreshPins();
            onRefresh?.Invoke();
        }
        void RefreshPins()
        {
            occupied.Clear();
            routes.sizeDelta = atlas.sizeDelta; routes.anchoredPosition = atlas.anchoredPosition;
            var bounds = viewport.rect;
            bounds.xMin += 6; bounds.xMax -= 6; bounds.yMin += 6; bounds.yMax -= 6;
            // street and area names grow a little as you zoom in
            names.gameObject.SetActive(SidMapMarkers.StreetNames);
            float grow = Mathf.Lerp(1, 1.5f, (zoom - 1) / 4);
            foreach (var n in labels)
            {
                var at = InView(n.position);
                bool show = SidMapMarkers.StreetNames && bounds.Contains(at);
                n.rt.gameObject.SetActive(show);
                if (!show) continue;
                n.rt.anchoredPosition = at; n.rt.localScale = Vector3.one * grow;
            }
            float beat = SidSave.Settings.reduceMotion ? 1 : 1 + 0.08f * Mathf.Sin(Time.unscaledTime * 4);
            // Reserve every visible icon before placing any labels, including low-priority shops.
            foreach (var pin in pins)
            {
                var pos = pin.follow != null ? pin.follow() : (Vector3?)pin.position;
                var at = pos.HasValue ? InView(pos.Value) : Vector2.zero;
                pin.visible = pos.HasValue && bounds.Contains(at) && (!pin.layer.HasValue || SidMapMarkers.IsShown(pin.layer.Value));
                if (pin.icon.gameObject.activeSelf != pin.visible) pin.icon.gameObject.SetActive(pin.visible);
                if (pin.caption) pin.caption.gameObject.SetActive(false);
                if (!pin.visible) continue;
                pin.icon.anchoredPosition = at;
                if (pin.pulse) pin.icon.localScale = Vector3.one * beat;
                if (pin.group && Time.frameCount % 30 == 0) pin.group.alpha = pin.open() ? 1 : 0.45f;
                pin.animate?.Invoke(pin.icon);
                occupied.Add(new Rect(at - Vector2.one * (pin.size * 0.5f + 3), Vector2.one * (pin.size + 6)));
            }
            foreach (var pin in pins)
            {
                if (!pin.visible || !pin.caption || zoom < pin.captionZoom) continue;
                float width = Mathf.Ceil(pin.text.preferredWidth) + 12;
                float height = Mathf.Ceil(pin.text.fontSize * 1.35f) + 8;
                var at = pin.icon.anchoredPosition; float gap = pin.size * 0.5f + 5;
                var offsets = new[] { new Vector2(gap, -height * 0.5f), new Vector2(-gap - width, -height * 0.5f), new Vector2(-width * 0.5f, gap), new Vector2(-width * 0.5f, -gap - height) };
                foreach (var offset in offsets)
                {
                    var rect = new Rect(at + offset, new Vector2(width, height));
                    if (rect.xMin < bounds.xMin || rect.xMax > bounds.xMax || rect.yMin < bounds.yMin || rect.yMax > bounds.yMax) continue;
                    bool collision = false;
                    foreach (var reserved in occupied) if (reserved.Overlaps(rect)) { collision = true; break; }
                    if (collision) continue;
                    occupied.Add(rect); pin.caption.anchoredPosition = rect.position; pin.caption.sizeDelta = rect.size;
                    pin.caption.gameObject.SetActive(true); break;
                }
            }
        }
    }
}
