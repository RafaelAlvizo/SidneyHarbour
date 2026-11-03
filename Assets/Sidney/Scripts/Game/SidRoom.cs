using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A room you reach through a door (shop interior, apartment lobby).  It's only loaded —
    /// drawn, lit and simulated — while you're inside; the rest of the time it is switched off.</summary>
    public class SidRoom : MonoBehaviour
    {
        public static SidRoom Current;
        public static SidRoom Of(Transform t) => t ? t.GetComponentInParent<SidRoom>(true) : null;
        /// <summary>A room was switched on (true) or off (false).  SidWeather swaps the outdoor weather light for the
        /// room's own fixed, warm ambient (and back) at once, behind the door fade.</summary>
        public static event System.Action<SidRoom, bool> Changed;

        void Start() { if (Current != this) gameObject.SetActive(false); }

        public void Load()
        {
            if (gameObject.activeSelf) return;
            gameObject.SetActive(true); Changed?.Invoke(this, true);
        }
        public void Unload()
        {
            if (Current == this) Current = null;
            if (!gameObject.activeSelf) return;
            gameObject.SetActive(false); Changed?.Invoke(this, false);
        }

        /// <summary>Leave whatever room the player was in (teleports, sleeping, the pause-menu reset).</summary>
        public static void LeaveCurrent() { if (Current) Current.Unload(); Current = null; }
    }
}
