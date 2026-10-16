using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Townsfolk gait: which blend of the walk / jog cycles, at what cycle rate, keeps a body's planted feet
    /// moving with the ground at a given speed. Each body's own walk and jog ground speeds at normal playback
    /// (measured from its feet when the scene is built, see SidneyStride) set both. A storybook body's walk covers only
    /// ~0.4 m/s at normal rate (its jog ~2 m/s).
    /// Update 2.0: <see cref="SidNpcMotor"/> now picks speeds the stride can carry (about 1.3-1.55x the body's walk) and
    /// smooths what this returns; before, neighbours walked at three times their stride with the cadence capped, so a
    /// fixed walk/jog mix still skated a quarter of the way. Above the walk's top cadence the stride now lengthens
    /// towards the jog while the cadence eases back, with no jump where the two meet.
    /// NPC only: the playable heroes keep their own tuned gait in SidPlayer.</summary>
    public static class SidStride
    {
        public const float WalkParam = 1.35f, JogParam = 3.3f;
        /// <summary>Cycle rate of short steps when setting off / slowing down, and the walk's top cycle rate.</summary>
        public const float EaseRate = 1.25f, MaxRate = 1.8f;

        /// <summary>Blend parameter (the controller's Speed) and cycle rate for <paramref name="v"/> m/s. An uncalibrated
        /// body (walk 0) gets the raw speed at normal rate, as before.</summary>
        public static void Solve(float v, float walk, float jog, out float param, out float rate)
        {
            if (walk <= 0.05f) { param = v; rate = 1; return; }
            if (v < 0.03f) { param = 0; rate = 1; return; }
            float full = walk * EaseRate;
            // setting off / slowing down: shorter steps of the walk at a steady cadence
            if (v < full) { param = WalkParam * v / full; rate = EaseRate; return; }
            if (v <= walk * MaxRate || jog <= walk + 0.05f) { param = WalkParam; rate = Mathf.Min(v / walk, jog <= walk + 0.05f ? 2.4f : MaxRate); return; }
            if (v >= jog) { param = JogParam; rate = Mathf.Min(v / jog, 2.0f); return; }
            // between: stride (walk -> jog) and cadence (top rate -> 1) change together; ground = stride x cadence is
            // monotonic in w for any jog more than ~2.5x the walk, which every measured body is
            float lo = 0, hi = 1;
            for (int i = 0; i < 12; i++)
            {
                float w = (lo + hi) * 0.5f;
                if ((walk + w * (jog - walk)) * Mathf.Pow(MaxRate, 1 - w) < v) lo = w; else hi = w;
            }
            float k = (lo + hi) * 0.5f;
            param = Mathf.Lerp(WalkParam, JogParam, k); rate = Mathf.Pow(MaxRate, 1 - k);
        }

        /// <summary>Drive <paramref name="body"/> at <paramref name="v"/> m/s directly (no smoothing). Neighbours use
        /// <see cref="SidNpcMotor"/>; this stays for audits that drive a body by hand.</summary>
        public static void Drive(SidCharacter body, float v, float walk, float jog)
        {
            if (!body) return;
            var a = body.animator;
            if (walk <= 0.05f || !a) { body.Move(v); return; }
            Solve(v, walk, jog, out float param, out float rate);
            body.Move(param);
            a.speed = Mathf.Clamp(rate, 0.6f, 2.4f);
        }
    }
}
