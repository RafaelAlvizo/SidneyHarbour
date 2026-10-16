using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Townsfolk turning round and backing onto a seat (quality pass, Oct 2026). Neighbours used to
    /// jump the last half metre and spin up to 180° in a single frame when they sat down. The sit animation
    /// starts at once; this eases the body there: the turn finishes in the first 60% of the move.
    /// Interrupted (put to sleep far from the player, or told to stand up) it snaps to the end or is dropped.</summary>
    public class SidSettle : MonoBehaviour
    {
        Vector3 from, to; Quaternion r0, r1; float t, duration;

        public static void Begin(Component who, Vector3 position, Quaternion rotation, float metresPerSecond = 1.3f)
        {
            var s = who.GetComponent<SidSettle>() ?? who.gameObject.AddComponent<SidSettle>();
            s.from = who.transform.position; s.r0 = who.transform.rotation; s.to = position; s.r1 = rotation; s.t = 0;
            float turn = Quaternion.Angle(s.r0, s.r1) / 360f;          // about half a second for a half turn
            s.duration = Mathf.Clamp(Mathf.Max(Vector3.Distance(s.from, s.to) / metresPerSecond, turn), 0.2f, 0.8f);
            s.enabled = true;
        }
        /// <summary>Drop a settle still in progress (standing up again).</summary>
        public static void Cancel(Component who) { var s = who ? who.GetComponent<SidSettle>() : null; if (s) s.enabled = false; }

        void Update()
        {
            t += Time.deltaTime / duration;
            float k = Mathf.Clamp01(t);
            transform.SetPositionAndRotation(Vector3.Lerp(from, to, Mathf.SmoothStep(0, 1, k)), Quaternion.Slerp(r0, r1, Mathf.SmoothStep(0, 1, Mathf.Clamp01(k / 0.6f))));
            if (k >= 1) enabled = false;
        }
        void OnDisable()
        {
            if (t < 1 && duration > 0 && !gameObject.activeInHierarchy) transform.SetPositionAndRotation(to, r1);   // slept mid-move
            t = 1;
        }
    }
}
