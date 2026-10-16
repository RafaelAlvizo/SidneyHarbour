using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>A clipped atlas with cursor-centred zoom, bounded dragging and readable pins.</summary>
    public sealed class SidMapView : MonoBehaviour, IScrollHandler, IBeginDragHandler, IDragHandler
    {
        sealed class Pin
        {
            public RectTransform icon, caption;
            public Text text;
            public Vector3 position;
            public Func<Vector3?> follow;
            public float size;
            public int priority;
            public bool visible;
        }

        RectTransform viewport, atlas;
        Rect world;
        Vector2 fitSize, lastViewport, lastPointer;
        float zoom = 1;
        readonly List<Pin> pins = new List<Pin>();
        readonly List<Rect> occupied = new List<Rect>();
        Text zoomText;
        Button zoomIn, zoomOut;
        public float Zoom => zoom;

        public void Init(RectTransform image, Rect bounds, Text readout, Button plus, Button minus)
        {
            viewport = (RectTransform)transform; atlas = image; world = bounds;
            zoomText = readout; zoomIn = plus; zoomOut = minus;
            atlas.anchorMin = atlas.anchorMax = atlas.pivot = Vector2.one * 0.5f;
            RefreshSize();
        }

        public void AddPin(Vector3 position, Color color, string label, int size = 22,
            Sprite sprite = null, int priority = 0, Func<Vector3?> follow = null)
        {
            var icon = SidUI.Icon(viewport, sprite ? sprite : SidUI.Circle, sprite ? Color.white : color, size);
            var rt = (RectTransform)icon.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.one * 0.5f;
            if (!sprite)
            {
                var outline = icon.gameObject.AddComponent<Outline>();
                outline.effectColor = SidUI.Cream; outline.effectDistance = new Vector2(2, -2);
            }
            var pin = new Pin { icon = rt, position = position, size = size, priority = priority, follow = follow };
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

        public void ZoomBy(float factor) => SetZoom(zoom * factor, Vector2.zero);
        public void ResetView() { zoom = 1; atlas.anchoredPosition = Vector2.zero; RefreshSize(); }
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
        void SetZoom(float value, Vector2 point)
        {
            float next = Mathf.Clamp(value, 1, 5);
            atlas.anchoredPosition = point - (point - atlas.anchoredPosition) * (next / zoom);
            zoom = next; atlas.sizeDelta = fitSize * zoom;
            ClampPan(); RefreshPins(); RefreshControls();
        }
        Vector2 UV(Vector3 p) => new Vector2((p.x - world.xMin) / world.width, (p.z - world.yMin) / world.height);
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
        }
        void RefreshPins()
        {
            occupied.Clear();
            var bounds = viewport.rect;
            bounds.xMin += 6; bounds.xMax -= 6; bounds.yMin += 6; bounds.yMax -= 6;
            // Reserve every visible icon before placing any labels, including low-priority shops.
            foreach (var pin in pins)
            {
                var pos = pin.follow != null ? pin.follow() : (Vector3?)pin.position;
                var at = pos.HasValue ? atlas.anchoredPosition + Vector2.Scale(UV(pos.Value) - Vector2.one * 0.5f, atlas.sizeDelta) : Vector2.zero;
                pin.visible = pos.HasValue && bounds.Contains(at);
                pin.icon.gameObject.SetActive(pin.visible);
                if (pin.caption) pin.caption.gameObject.SetActive(false);
                if (!pin.visible) continue;
                pin.icon.anchoredPosition = at;
                occupied.Add(new Rect(at - Vector2.one * (pin.size * 0.5f + 3), Vector2.one * (pin.size + 6)));
            }
            foreach (var pin in pins)
            {
                if (!pin.visible || !pin.caption) continue;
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
