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
        const float Green = 7f, Amber = 2f, AllRed = 1f;
        static float Cycle => 2 * (Green + Amber + AllRed);
        int shownA = -1, shownB = -1;

        void OnEnable() { if (!string.IsNullOrEmpty(node)) At[node] = this; }
        void OnDisable() { if (At.TryGetValue(node ?? "", out var s) && s == this) At.Remove(node); }

        /// <summary>0 green, 1 amber, 2 red for traffic arriving along the given axis.</summary>
        public int State(int axis) => StateAt(Time.time + offset, axis);
        internal static int StateAt(float seconds, int axis)
        {
            float t = Mathf.Repeat(seconds, Cycle);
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

        /// <summary>Summer's tour: the light a guided car is coming up to is green within <paramref name="within"/>
        /// seconds.  A red is cut short (the cross street gets the end of its amber and its red early), and an amber the
        /// car would stop for goes back to green.  Only this junction's own clock moves.</summary>
        internal static void Hurry(string node, Vector3 inDir, float within)
        {
            if (!At.TryGetValue(node, out var s) || !s) return;
            float t = Mathf.Repeat(Time.time + s.offset + (Axis(inDir) == 1 ? Cycle / 2 : 0), Cycle);
            if (t < Green - 1) return;
            if (t < Green + Amber) s.offset -= t - (Green - 4);             // back to four more seconds of green
            else if (Cycle - t > within) s.offset += Cycle - t - within;     // red: skip to its last moments
        }

        // The same junction legs and stripe dimensions as SidneyStreets.Crosswalks.
        // Include unsignalled junctions and leave room for a pedestrian's feet.
        internal static bool OnCrosswalk(Vector3 p) => CrosswalkExit(p, Vector3.zero, out _);
        internal static bool CrosswalkExit(Vector3 p, Vector3 heading, out Vector3 pavement, bool opposite = false)
        {
            pavement = default;
            if (Mathf.Abs(p.y) >= 5 || !SidTraffic.I) return false;
            var graph = SidTraffic.I.Adj;
            foreach (var junction in graph)
            {
                if (junction.Value.Count < 3) continue;
                var centre = SidCozyData.Nodes[junction.Key];
                var delta = p - centre;
                if (delta.sqrMagnitude > 300) continue;
                foreach (var next in junction.Value)
                {
                    var road = (SidCozyData.Nodes[next] - centre).normalized;
                    float along = Vector3.Dot(delta, road);
                    float start = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(junction.Key, road, graph));
                    if (along < start - .3f || along > start + SidTraffic.CrosswalkWidth + .3f) continue;
                    var right = Vector3.Cross(Vector3.up, road);
                    float side = Vector3.Dot(delta, right), half = SidTraffic.HalfWidth(junction.Key, next);
                    if (Mathf.Abs(side) > half + .25f) continue;
                    float direction = Vector3.Dot(heading, right);
                    float sign = Mathf.Sign(Mathf.Abs(direction) > .35f ? direction : side);
                    if (opposite) sign = -sign;
                    pavement = centre + road * (start + SidTraffic.CrosswalkWidth * .5f) + right * (sign * (half + 1.6f));
                    return true;
                }
            }
            return false;
        }

        // Test only entry at the kerb. A pedestrian already on the crossing must
        // finish, even when a light changes behind them.
        internal static bool WaitAtKerb(Vector3 p, Vector3 heading) => WaitAtKerb(p, heading, out _);
        internal static bool WaitAtKerb(Vector3 p, Vector3 heading, out bool crossing)
        {
            crossing = false;
            if (!SidTraffic.I || !SidCozyData.Load()) return false;
            heading.y = 0; heading.Normalize();
            if (OnCrosswalk(p)) { crossing = true; return false; }
            foreach (var pair in At)
            {
                if (!pair.Value || !SidCozyData.Nodes.TryGetValue(pair.Key, out var centre)) continue;
                Vector3 delta = p - centre; delta.y = 0;
                if (delta.sqrMagnitude > 300 || !SidTraffic.I.Adj.TryGetValue(pair.Key, out var neighbours)) continue;
                // At a corner the edge of one street may be in the middle of the other.
                // Check both axes before deciding to wait, independent of road order.
                foreach (var next in neighbours)
                {
                    var road = (SidCozyData.Nodes[next] - centre).normalized;
                    float along = Vector3.Dot(delta, road);
                    if (along < 0 || along > 13.5f) continue;
                    float side = Mathf.Abs(Vector3.Dot(delta, Vector3.Cross(Vector3.up, road)));
                    if (side < SidTraffic.HalfWidth(pair.Key, next) - .08f)
                    {
                        crossing = true;
                        return false;
                    }
                }
                foreach (string other in neighbours)
                {
                    Vector3 road = (SidCozyData.Nodes[other] - centre).normalized;
                    float along = Vector3.Dot(delta, road);
                    if (along < 0 || along > 13.5f) continue;
                    Vector3 right = Vector3.Cross(Vector3.up, road);
                    float side = Vector3.Dot(delta, right);
                    float gap = Mathf.Abs(side) - SidTraffic.HalfWidth(pair.Key, other);
                    if (gap < -.08f || gap > .85f || Vector3.Dot(heading, right) * Mathf.Sign(side) > -.35f) continue;
                    if (pair.Value.State(Axis(road)) != 2) return true;
                }
            }
            return false;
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
