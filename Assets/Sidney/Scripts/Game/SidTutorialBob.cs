using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Tutorial meadow (SidTutorialWorld): a gentle bob, an optional slow spin and an optional turn towards
    /// the camera, for the floating markers, key caps and balloons.  Uses unscaled time so the markers keep breathing
    /// while the pause menu is open in the "Esc" step.</summary>
    public class SidTutorialBob : MonoBehaviour
    {
        public float height = 0.12f, speed = 1.6f, spin;
        public bool billboard;
        Vector3 rest; float phase; bool started;

        void Start() { rest = transform.localPosition; phase = Random.Range(0f, 6.28f); started = true; }

        /// <summary>Move the point it bobs around (the marker was re-parented or moved on).</summary>
        public void Rest(Vector3 local) { rest = local; transform.localPosition = local; }

        void LateUpdate()
        {
            if (!started) return;
            float t = Time.unscaledTime;
            bool still = SidSave.Settings != null && SidSave.Settings.reduceMotion;
            transform.localPosition = rest + Vector3.up * (still ? 0 : Mathf.Sin(t * speed + phase) * height);
            if (billboard)
            {
                var cam = SidCamera.I ? SidCamera.I.transform : Camera.main ? Camera.main.transform : null;
                if (cam)
                {
                    var to = Vector3.ProjectOnPlane(transform.position - cam.position, Vector3.up);
                    if (to.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(to, Vector3.up);
                }
            }
            else if (spin != 0 && !still) transform.Rotate(0, spin * Time.unscaledDeltaTime, 0, Space.Self);
        }
    }
}
