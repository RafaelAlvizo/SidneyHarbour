using System;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Little self-running UI animations for the arcade games (unscaled time, so a paused world doesn't stop
    /// them): pop in, fade out and die, pulse, bob, shake, fly from a point, drift and spin.  Add with the helpers.</summary>
    public sealed class ArcFx : MonoBehaviour
    {
        public float life = -1;            // seconds until the object is destroyed (-1 = forever)
        public float fadeOut = 0.25f;      // fade over the last part of its life
        public float pop;                  // seconds of pop-in left
        public float popDelay;
        public float pulse;                // scale amplitude (0 = none)
        public float pulseSpeed = 5;
        public float bob;                  // vertical bob in px
        public float bobSpeed = 2;
        public float shake;                // seconds of shake left
        public float spin;                 // degrees per second
        public Vector2 drift;              // px per second
        public float gravity;              // px per second², downwards
        public Vector2 flyFrom; public float fly, flyTime;
        public Action done;

        float age, popTotal; Vector2 home; Vector3 baseScale = Vector3.one; CanvasGroup group; bool started, shook;
        RectTransform rt;

        void Start()
        {
            rt = (RectTransform)transform;
            home = rt.anchoredPosition; baseScale = rt.localScale; popTotal = pop;
            if (life > 0 || pop > 0) { group = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>(); }
            if (popTotal > 0) { rt.localScale = baseScale * 0.4f; if (group) group.alpha = 0; }
            if (flyTime > 0) rt.anchoredPosition = flyFrom;
            started = true;
        }

        public void Rebase() { if (rt) home = rt.anchoredPosition; }

        void Update()
        {
            if (!started) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            age += dt;
            if (popTotal > 0)
            {
                float t = Mathf.Clamp01((age - popDelay) / popTotal);
                float e = t <= 0 ? 0 : 1 + 2.2f * Mathf.Pow(t - 1, 3) + 1.2f * Mathf.Pow(t - 1, 2);   // back-out
                rt.localScale = baseScale * Mathf.LerpUnclamped(0.4f, 1, e);
                if (group) group.alpha = Mathf.Clamp01(t * 3);
                if (t >= 1) popTotal = 0;
            }
            bool moves = flyTime > 0 || drift != Vector2.zero || gravity != 0 || bob != 0 || shake > 0 || shook;
            shook = shake > 0;
            if (!moves) home = rt.anchoredPosition;
            else
            {
                var pos = home;
                if (flyTime > 0)
                {
                    fly += dt; float t = Mathf.Clamp01(fly / flyTime); t = 1 - (1 - t) * (1 - t) * (1 - t);
                    pos = Vector2.LerpUnclamped(flyFrom, home, t);
                    if (fly >= flyTime) flyTime = 0;
                }
                if (drift != Vector2.zero || gravity != 0) { drift.y -= gravity * dt; home += drift * dt; pos = home; }
                if (bob != 0) pos.y += Mathf.Sin(age * bobSpeed * Mathf.PI * 2) * bob;
                if (shake > 0) { shake -= dt; pos.x += Mathf.Sin(age * 70) * 9 * Mathf.Clamp01(shake * 4); }
                rt.anchoredPosition = pos;
            }
            if (pulse != 0 && popTotal <= 0) rt.localScale = baseScale * (1 + Mathf.Sin(age * pulseSpeed) * pulse);
            if (spin != 0) rt.localRotation = Quaternion.Euler(0, 0, spin * age);
            if (life > 0)
            {
                if (group && age > life - fadeOut) group.alpha = Mathf.Clamp01((life - age) / Mathf.Max(0.01f, fadeOut));
                if (age >= life) { done?.Invoke(); Destroy(gameObject); }
            }
        }

        // ------------------------------------------------------------------ helpers
        static ArcFx Get(Component c) => c.GetComponent<ArcFx>() ?? c.gameObject.AddComponent<ArcFx>();
        public static ArcFx Pop(Component c, float seconds = 0.35f, float delay = 0) { var f = Get(c); f.pop = seconds; f.popDelay = delay; return f; }
        public static ArcFx Life(Component c, float seconds, float fade = 0.3f) { var f = Get(c); f.life = seconds; f.fadeOut = fade; return f; }
        public static ArcFx Pulse(Component c, float amount = 0.06f, float speed = 5) { var f = Get(c); f.pulse = amount; f.pulseSpeed = speed; return f; }
        public static ArcFx Bob(Component c, float px = 6, float speed = 0.8f) { var f = Get(c); f.bob = px; f.bobSpeed = speed; return f; }
        public static ArcFx Shake(Component c, float seconds = 0.4f) { var f = Get(c); if (f.started) f.Rebase(); f.shake = seconds; return f; }
        public static ArcFx Fly(Component c, Vector2 from, float seconds = 0.5f) { var f = Get(c); f.flyFrom = from; f.flyTime = seconds; f.fly = 0; return f; }
    }
}
