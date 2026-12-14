using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>The phone prototype's motion (src/motion.ts, Framer Motion) for UI Toolkit: physical springs and eased tweens on an
    /// element's translate, scale, rotate and opacity, with delays for staggering.  One <see cref="Track"/> per element holds where
    /// it is and where it is going; <see cref="Tick"/> (SidPhoneScreen.Update, unscaled time) moves every track and writes its style.
    /// Springs keep their velocity when a new target comes mid-flight, so every animation can be interrupted and retargeted, as in
    /// the prototype.  Elements that move are given <see cref="UsageHints.DynamicTransform"/> (without it the release player asserts).</summary>
    public sealed class SidPhoneMotion
    {
        /// <summary>A spring preset: stiffness, damping, mass (Framer Motion's units).</summary>
        public readonly struct Spring
        {
            public readonly float k, c, m;
            public Spring(float stiffness, float damping, float mass = 1) { k = stiffness; c = damping; m = mass; }
        }

        // src/motion.ts SPRING
        public static readonly Spring Phone = new Spring(230, 24, 1), Pop = new Spring(520, 24, 0.9f), Reveal = new Spring(420, 30, 0.9f),
            Glide = new Spring(480, 34, 0.9f), Soft = new Spring(380, 32, 1), Drop = new Spring(150, 17, 1);

        /// <summary>A cubic-bezier easing, as CSS writes it.</summary>
        public readonly struct Ease
        {
            readonly float x1, y1, x2, y2;
            public Ease(float x1, float y1, float x2, float y2) { this.x1 = x1; this.y1 = y1; this.x2 = x2; this.y2 = y2; }
            static float B(float a, float b, float t) { float u = 1 - t; return 3 * u * u * t * a + 3 * u * t * t * b + t * t * t; }
            public float At(float x)
            {
                if (x <= 0) return 0; if (x >= 1) return 1;
                float lo = 0, hi = 1, t = x;
                for (int i = 0; i < 24; i++) { t = (lo + hi) / 2; if (B(x1, x2, t) < x) lo = t; else hi = t; }
                return B(y1, y2, t);
            }
        }
        public static readonly Ease EaseIn = new Ease(0.42f, 0, 1, 1), EaseOut = new Ease(0, 0, 0.58f, 1), Linear = new Ease(0, 0, 1, 1),
            PhoneAway = new Ease(0.5f, 0, 0.9f, 0.45f), Lift = new Ease(0.5f, 0, 0.85f, 0.35f), DriveOff = new Ease(0.55f, 0, 0.9f, 0.4f);

        public enum P { X, Y, Scale, Rotate, Opacity }
        const int Props = 5;

        internal sealed class Channel
        {
            public float value, velocity, target, from, start, duration, delayUntil;
            public bool moving, tween;
            public Spring spring; public Ease ease;
        }

        public sealed class Track
        {
            public readonly VisualElement el;
            internal readonly Channel[] ch = new Channel[Props];
            internal bool dirty;
            internal Track(VisualElement e)
            {
                el = e;
                for (int i = 0; i < Props; i++) ch[i] = new Channel();
                ch[(int)P.Scale].value = ch[(int)P.Scale].target = 1;
                ch[(int)P.Opacity].value = ch[(int)P.Opacity].target = 1;
                e.usageHints |= UsageHints.DynamicTransform;
            }
            public float Get(P p) => ch[(int)p].value;
            public float Target(P p) => ch[(int)p].target;
            public bool Moving { get { foreach (var c in ch) if (c.moving) return true; return false; } }
        }

        readonly Dictionary<VisualElement, Track> tracks = new Dictionary<VisualElement, Track>();
        readonly List<Track> active = new List<Track>();
        /// <summary>The motion clock: unscaled, so the phone moves while the game is paused for it.</summary>
        public float Now => Time.unscaledTime;
        /// <summary>The player asked for less motion (SidSettings.reduceMotion): everything lands at once.</summary>
        public static bool Reduce => SidSave.Settings != null && SidSave.Settings.reduceMotion;

        public Track Of(VisualElement e)
        {
            if (!tracks.TryGetValue(e, out var t)) { t = new Track(e); tracks[e] = t; }
            return t;
        }

        /// <summary>Put the element at these values now (NaN leaves one as it is).</summary>
        public void Set(VisualElement e, float x = float.NaN, float y = float.NaN, float scale = float.NaN, float rotate = float.NaN, float opacity = float.NaN)
        {
            var t = Of(e);
            void S(P p, float v) { if (float.IsNaN(v)) return; var c = t.ch[(int)p]; c.value = c.target = v; c.velocity = 0; c.moving = false; }
            S(P.X, x); S(P.Y, y); S(P.Scale, scale); S(P.Rotate, rotate); S(P.Opacity, opacity);
            Write(t);
        }

        /// <summary>Spring the element to these values (NaN leaves one alone), after <paramref name="delay"/> seconds.</summary>
        public void To(VisualElement e, Spring s, float x = float.NaN, float y = float.NaN, float scale = float.NaN, float rotate = float.NaN, float opacity = float.NaN, float delay = 0)
        {
            var t = Of(e);
            void S(P p, float v)
            {
                if (float.IsNaN(v)) return;
                var c = t.ch[(int)p];
                c.target = v; c.tween = false; c.spring = s; c.delayUntil = Now + delay; c.moving = true;
            }
            S(P.X, x); S(P.Y, y); S(P.Scale, scale); S(P.Rotate, rotate); S(P.Opacity, opacity);
            Activate(t);
        }

        /// <summary>Tween the element to these values over <paramref name="seconds"/> with <paramref name="ease"/>.</summary>
        public void Tween(VisualElement e, float seconds, Ease ease, float x = float.NaN, float y = float.NaN, float scale = float.NaN, float rotate = float.NaN, float opacity = float.NaN, float delay = 0)
        {
            var t = Of(e);
            void S(P p, float v)
            {
                if (float.IsNaN(v)) return;
                var c = t.ch[(int)p];
                c.target = v; c.tween = true; c.ease = ease; c.duration = Mathf.Max(0.0001f, seconds); c.delayUntil = Now + delay; c.start = -1; c.moving = true;
            }
            S(P.X, x); S(P.Y, y); S(P.Scale, scale); S(P.Rotate, rotate); S(P.Opacity, opacity);
            Activate(t);
        }

        /// <summary>Opacity only, the quick way: a fade to <paramref name="to"/>.</summary>
        public void Fade(VisualElement e, float to, float seconds, float delay = 0) => Tween(e, seconds, EaseOut, opacity: to, delay: delay);

        void Activate(Track t) { if (!active.Contains(t)) active.Add(t); }

        /// <summary>Stop tracking an element that is going away.</summary>
        public void Forget(VisualElement e) { if (tracks.TryGetValue(e, out var t)) { active.Remove(t); tracks.Remove(e); } }
        /// <summary>Stop tracking an element and everything inside it (a screen that is being taken away).</summary>
        public void ForgetTree(VisualElement e)
        {
            if (e == null) return;
            var gone = new List<VisualElement>();
            foreach (var k in tracks.Keys) if (k == e || e.Contains(k)) gone.Add(k);
            foreach (var k in gone) Forget(k);
        }
        public void Clear() { tracks.Clear(); active.Clear(); }
        /// <summary>How many elements are animating right now (0 at rest: nothing is written to the panel).</summary>
        public int Moving => active.Count;
        public bool IsMoving(VisualElement e) => tracks.TryGetValue(e, out var t) && t.Moving;

        public void Tick()
        {
            float now = Now, dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 20);
            bool reduce = Reduce;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var t = active[i];
                if (t.el.panel == null && t.el.parent == null) { active.RemoveAt(i); continue; }
                bool any = false;
                foreach (var c in t.ch)
                {
                    if (!c.moving) continue;
                    if (now < c.delayUntil) { any = true; continue; }
                    if (reduce) { c.value = c.target; c.velocity = 0; c.moving = false; t.dirty = true; continue; }
                    if (c.tween)
                    {
                        if (c.start < 0) { c.start = now; c.from = c.value; }
                        float k = Mathf.Clamp01((now - c.start) / c.duration);
                        c.value = Mathf.LerpUnclamped(c.from, c.target, c.ease.At(k));
                        c.velocity = 0;
                        if (k >= 1) { c.value = c.target; c.moving = false; }
                    }
                    else
                    {
                        // semi-implicit Euler in small steps: stable for the stiffest preset (520 / 0.9)
                        const int steps = 8;
                        float h = dt / steps;
                        for (int s = 0; s < steps; s++)
                        {
                            float a = (-c.spring.k * (c.value - c.target) - c.spring.c * c.velocity) / c.spring.m;
                            c.velocity += a * h; c.value += c.velocity * h;
                        }
                        float scale = Mathf.Max(1, Mathf.Abs(c.target));
                        if (Mathf.Abs(c.velocity) < 0.01f * scale && Mathf.Abs(c.value - c.target) < 0.002f * scale) { c.value = c.target; c.velocity = 0; c.moving = false; }
                    }
                    t.dirty = true;
                    any |= c.moving;
                }
                if (t.dirty) Write(t);
                if (!any) active.RemoveAt(i);
            }
        }

        static void Write(Track t)
        {
            t.dirty = false;
            var s = t.el.style;
            float x = t.ch[(int)P.X].value, y = t.ch[(int)P.Y].value, sc = t.ch[(int)P.Scale].value, r = t.ch[(int)P.Rotate].value, o = t.ch[(int)P.Opacity].value;
            s.translate = new Translate(x, y);
            s.scale = new Scale(new Vector2(sc, sc));
            s.rotate = new Rotate(r);
            s.opacity = Mathf.Clamp01(o);
        }

        /// <summary>A short keyframe run (Framer's arrays): value through <paramref name="frames"/> at even times over <paramref name="seconds"/>.</summary>
        public System.Collections.IEnumerator Keys(VisualElement e, P p, float[] frames, float seconds, float[] times = null)
        {
            var t = Of(e);
            float start = Now;
            int n = frames.Length;
            while (true)
            {
                float k = Mathf.Clamp01((Now - start) / seconds);
                int seg = 0;
                float[] ts = times ?? EvenTimes(n);
                while (seg < n - 2 && k > ts[seg + 1]) seg++;
                float local = Mathf.InverseLerp(ts[seg], ts[seg + 1], k);
                float v = Mathf.Lerp(frames[seg], frames[seg + 1], EaseOut.At(local));
                var c = t.ch[(int)p]; c.value = c.target = v; c.velocity = 0; c.moving = false;
                Write(t);
                if (k >= 1) yield break;
                yield return null;
            }
        }
        static float[] EvenTimes(int n) { var a = new float[n]; for (int i = 0; i < n; i++) a[i] = n == 1 ? 0 : i / (float)(n - 1); return a; }
    }
}
