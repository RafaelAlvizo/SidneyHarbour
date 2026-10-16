using System;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Runs a callback when its window is destroyed (closed by any route) unless cleared first.</summary>
    public class SidOnClose : MonoBehaviour
    {
        public Action onClose;
        void OnDestroy() { var a = onClose; onClose = null; a?.Invoke(); }
    }
}
