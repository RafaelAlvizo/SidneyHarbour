using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{
    /// <summary>Mouse/touch events on a UI rect, reported as a position inside it: <c>uv</c> runs 0..1 from the TOP-left
    /// corner (the way the web games stored their hotspots, in % from the top-left).</summary>
    public sealed class ArcPointer : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerEnterHandler, IPointerExitHandler, IPointerMoveHandler, IScrollHandler
    {
        public Action<Vector2> down, up, click, drag, beginDrag, endDrag, move;
        public Action enter, exit;
        public Action<float> scroll;
        public Action<PointerEventData> rawBeginDrag, rawDrag, rawEndDrag;
        public bool hovering;

        public static ArcPointer On(Component c)
        {
            var p = c.GetComponent<ArcPointer>() ?? c.gameObject.AddComponent<ArcPointer>();
            var g = c.GetComponent<UnityEngine.UI.Graphic>();
            if (g) g.raycastTarget = true;
            return p;
        }

        public Vector2 UV(PointerEventData e) => UV(e.position, e.pressEventCamera ?? e.enterEventCamera);

        public Vector2 UV(Vector2 screen, Camera cam = null)
        {
            var rt = (RectTransform)transform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screen, cam, out var local);
            var r = rt.rect;
            return new Vector2((local.x - r.xMin) / r.width, 1 - (local.y - r.yMin) / r.height);
        }

        /// <summary>Where the mouse is over this rect right now (uv, may be outside 0..1).</summary>
        public Vector2 MouseUV() => UV(Input.mousePosition);

        public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) down?.Invoke(UV(e)); }
        public void OnPointerUp(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) up?.Invoke(UV(e)); }
        public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left && !e.dragging) click?.Invoke(UV(e)); }
        public void OnBeginDrag(PointerEventData e) { rawBeginDrag?.Invoke(e); beginDrag?.Invoke(UV(e)); }
        public void OnDrag(PointerEventData e) { rawDrag?.Invoke(e); drag?.Invoke(UV(e)); }
        public void OnEndDrag(PointerEventData e) { rawEndDrag?.Invoke(e); endDrag?.Invoke(UV(e)); }
        public void OnPointerEnter(PointerEventData e) { hovering = true; enter?.Invoke(); }
        public void OnPointerExit(PointerEventData e) { hovering = false; exit?.Invoke(); }
        public void OnPointerMove(PointerEventData e) { move?.Invoke(UV(e)); }
        public void OnScroll(PointerEventData e) { scroll?.Invoke(e.scrollDelta.y); }
    }
}
