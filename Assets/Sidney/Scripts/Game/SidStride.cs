using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Townsfolk gait (quality pass, Oct 2026). Neighbours used to feed their raw speed into the walk/jog
    /// blend, whose thresholds were made for full-size bodies: a storybook body's walk cycle covers only ~0.4 m/s
    /// (its jog ~2.3 m/s), so at 1.1-1.4 m/s their feet skated along the pavement. Each body's own walk and jog
    /// ground speeds at normal playback (<paramref name="walk"/>, <paramref name="jog"/>, measured from its feet when
    /// the scene is built) now set both the cycle rate and the stride: the cadence rises up to 1.8x, and beyond that
    /// a little of the longer jog stride is blended in (a brisk, bouncy step) until the planted feet keep pace.
    /// NPC only: the playable heroes keep their own tuned gait in SidPlayer.</summary>
    public static class SidStride
    {
        const float WalkParam = 1.35f, JogParam = 3.3f, Ease = 0.6f, MaxRate = 1.8f;

        /// <summary>Drive <paramref name="body"/> at <paramref name="v"/> m/s. Uncalibrated bodies (walk 0) keep the old behaviour.</summary>
        public static void Drive(SidCharacter body, float v, float walk, float jog)
        {
            if (!body) return;
            var a = body.animator;
            if (walk <= 0.05f || !a) { body.Move(v); return; }
            float param = 0, rate = 1;
            if (v >= 0.05f && v < Ease)
            {
                // setting off / slowing down: shorter steps of the walk at a steady cadence
                param = WalkParam * v / Ease; rate = Mathf.Min(MaxRate, Ease / walk);
            }
            else if (v >= Ease)
            {
                rate = Mathf.Min(MaxRate, v / walk);
                float ground = v / rate;                                  // what the blended stride must cover per second at that rate
                float w = jog > walk + 0.05f ? Mathf.Clamp01((ground - walk) / (jog - walk)) : 0;
                if (jog > 0.3f && ground > jog) { rate = v / jog; w = 1; }
                param = Mathf.Lerp(WalkParam, JogParam, w);
            }
            body.Move(param);
            a.speed = v < 0.05f ? 1f : Mathf.Clamp(rate, 0.6f, 2.4f);
        }
    }
}
