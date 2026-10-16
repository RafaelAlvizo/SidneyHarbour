using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A room you reach through a door (shop interior, apartment lobby).  It's only loaded —
    /// drawn, lit and simulated — while you're inside; the rest of the time it is switched off.</summary>
    public class SidRoom : MonoBehaviour
    {
        public static SidRoom Current;
        public static SidRoom Of(Transform t) => t ? t.GetComponentInParent<SidRoom>(true) : null;

        void Start() { if (Current != this) gameObject.SetActive(false); }

        public void Load() { gameObject.SetActive(true); }
        public void Unload() { if (Current == this) Current = null; gameObject.SetActive(false); }

        /// <summary>Leave whatever room the player was in (teleports, sleeping, the pause-menu reset).</summary>
        public static void LeaveCurrent() { if (Current) Current.Unload(); Current = null; }
    }
}
