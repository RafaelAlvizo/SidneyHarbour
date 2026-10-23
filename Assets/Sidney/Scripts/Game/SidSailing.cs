using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A boat out on the water, slowly sailing a long lazy loop and bobbing on the swell.</summary>
    [DefaultExecutionOrder(-200)]
    public class SidSailing : MonoBehaviour
    {
        public Vector3 center; public float rx = 120, rz = 80, period = 300, phase, seaY = -1.6f;
        void Update()
        {
            float t = (Time.time / period + phase) * Mathf.PI * 2;
            var p = center + new Vector3(Mathf.Cos(t) * rx, 0, Mathf.Sin(t) * rz);
            var tangent = new Vector3(-Mathf.Sin(t) * rx, 0, Mathf.Cos(t) * rz) * Mathf.Sign(period);     // negative period = clockwise
            p.y = seaY + Mathf.Sin(Time.time * 0.9f + phase * 7) * 0.12f;
            transform.position = p;
            transform.rotation = Quaternion.LookRotation(tangent) * Quaternion.Euler(Mathf.Sin(Time.time * 0.7f + phase) * 2.5f, 0, Mathf.Sin(Time.time * 0.8f + phase * 3) * 3.5f);
        }
    }
}
