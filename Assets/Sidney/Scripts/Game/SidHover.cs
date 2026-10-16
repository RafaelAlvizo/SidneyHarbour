using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{
    /// <summary>Gentle scale-up on hover for buttons.</summary>
    public class SidHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        Vector3 target = Vector3.one;
        public void OnPointerEnter(PointerEventData e) { target = Vector3.one * 1.04f; SidAudio.Hover(); }
        public void OnPointerExit(PointerEventData e) { target = Vector3.one; }
        void Update() { transform.localScale = Vector3.Lerp(transform.localScale, target, 1 - Mathf.Exp(-14 * Time.unscaledDeltaTime)); }
    }
}
