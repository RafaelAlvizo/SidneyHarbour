using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Traffic lights at one junction.  East-west and north-south approaches take turns:
    /// green, amber, a short all-red, then the other way.  Town traffic (and taxis) obey them; the
    /// player is free to do as they please.</summary>
    public class SidSignal : MonoBehaviour
    {
        public static readonly Dictionary<string, SidSignal> At = new Dictionary<string, SidSignal>();
        public string node;
        public float offset;
        public Renderer[] lamps;      // three per pole: red, amber, green
        public int[] poleAxis;        // 0 = traffic arriving along x, 1 = along z
        public Material redOn, amberOn, greenOn, redOff, amberOff, greenOff;
        const float Green = 11f, Amber = 2.6f, AllRed = 1.4f;
        static float Cycle => 2 * (Green + Amber + AllRed);
        int shownA = -1, shownB = -1;

        void OnEnable() { if (!string.IsNullOrEmpty(node)) At[node] = this; }
        void OnDisable() { if (At.TryGetValue(node ?? "", out var s) && s == this) At.Remove(node); }

        /// <summary>0 green, 1 amber, 2 red for traffic arriving along the given axis.</summary>
        public int State(int axis)
        {
            float t = Mathf.Repeat(Time.time + offset, Cycle);
            if (axis == 1) t = Mathf.Repeat(t + Cycle / 2, Cycle);
            return t < Green ? 0 : t < Green + Amber ? 1 : 2;
        }

        public static int Axis(Vector3 inDir) => Mathf.Abs(inDir.x) >= Mathf.Abs(inDir.z) ? 0 : 1;

        /// <summary>Should a car arriving along inDir, this far from its stop line and this fast, stop?</summary>
        public static bool MustStop(string node, Vector3 inDir, float toLine, float speed)
        {
            if (!At.TryGetValue(node, out var s)) return false;
            int st = s.State(Axis(inDir));
            if (st == 0) return false;
            if (st == 1) return toLine > speed * speed / (2 * 5f) + 0.8f;    // amber: stop if we comfortably can
            return true;
        }

        void Update()
        {
            int a = State(0), b = State(1);
            if (a == shownA && b == shownB) return;
            shownA = a; shownB = b;
            if (lamps == null) return;
            for (int i = 0; i * 3 + 2 < lamps.Length; i++)
            {
                int st = poleAxis != null && i < poleAxis.Length && poleAxis[i] == 1 ? b : a;
                if (lamps[i * 3]) lamps[i * 3].sharedMaterial = st == 2 ? redOn : redOff;
                if (lamps[i * 3 + 1]) lamps[i * 3 + 1].sharedMaterial = st == 1 ? amberOn : amberOff;
                if (lamps[i * 3 + 2]) lamps[i * 3 + 2].sharedMaterial = st == 0 ? greenOn : greenOff;
            }
        }
    }
}
