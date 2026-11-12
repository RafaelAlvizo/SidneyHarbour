using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{
    /// <summary>Keeps doing something while a button is held down (the customisation screen's Turn buttons).</summary>
    public class SidHoldRepeat : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public Action<float> onHeld;
        bool held; float since;
        public void OnPointerDown(PointerEventData e) { held = true; since = 0; }
        public void OnPointerUp(PointerEventData e) => held = false;
        public void OnPointerExit(PointerEventData e) => held = false;
        void OnDisable() => held = false;
        void Update()
        {
            if (!held) return;
            since += Time.unscaledDeltaTime;
            if (since > 0.25f) onHeld?.Invoke(Time.unscaledDeltaTime);      // a short press is the button's own click
        }
    }
}
