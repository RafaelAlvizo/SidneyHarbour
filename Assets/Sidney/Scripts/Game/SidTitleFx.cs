using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The title screen's finishing touches: the logo pops in, the ribbon and buttons ease in one after
    /// another, the logo bobs gently afterwards, and a few blossom petals drift past on the sea breeze.
    /// With Reduce motion everything simply fades in and stays still.</summary>
    public sealed class SidTitleFx : MonoBehaviour
    {
        public enum Kind { Pop, Slide, Fade }
        struct Item { public RectTransform rt; public CanvasGroup group; public Kind kind; public float delay; public Vector2 home; }
        struct Petal { public RectTransform rt; public Vector2 velocity; public float spin, phase; }
        readonly List<Item> items = new List<Item>();
        readonly List<Petal> petals = new List<Petal>();
        RectTransform logo, field; Vector2 logoHome;
        float start; bool calm, done;
        static readonly Color[] Blossom = { SidUI.Hex("#F9C5D5"), SidUI.Hex("#F6AFC6"), SidUI.Hex("#FDE3EA"), SidUI.Hex("#F3A0BA") };

        /// <summary>Start the show (<paramref name="intro"/>), or show everything at rest straight away (a rebuild).</summary>
        public void Begin(bool intro)
        {
            calm = SidSave.Settings.reduceMotion;
            start = intro ? Time.unscaledTime : -100;
            if (calm) return;
            // the petals drift behind the menu, over the scene
            field = SidUI.New("Petals", transform); field.Fill(); field.SetAsFirstSibling();
            var sprite = Resources.Load<Sprite>("UI/icon_petal") ?? SidUI.Circle;
            for (int i = 0; i < 12; i++)
            {
                var img = SidUI.Icon(field, sprite, Blossom[i % Blossom.Length], Random.Range(16f, 28f));
                img.color = new Color(img.color.r, img.color.g, img.color.b, Random.Range(0.7f, 0.95f));
                var rt = (RectTransform)img.transform; rt.anchorMin = rt.anchorMax = Vector2.zero;
                var p = new Petal { rt = rt, velocity = new Vector2(Random.Range(28f, 62f), Random.Range(-38f, -16f)), spin = Random.Range(-60f, 60f), phase = Random.value * 10 };
                rt.anchoredPosition = new Vector2(Random.Range(0, 1920f), Random.Range(0, 1080f));
                rt.localRotation = Quaternion.Euler(0, 0, Random.Range(0, 360f));
                petals.Add(p);
            }
        }

        public void Add(RectTransform rt, Kind kind, float delay)
        {
            var group = rt.TryGetComponent<CanvasGroup>(out var have) ? have : rt.gameObject.AddComponent<CanvasGroup>();      // (not ??: in the editor GetComponent returns a fake null that ?? keeps)
            items.Add(new Item { rt = rt, group = group, kind = calm ? Kind.Fade : kind, delay = delay, home = rt.anchoredPosition });
            Apply(items[items.Count - 1], Time.unscaledTime - start);
        }

        public void Logo(RectTransform rt) { logo = rt; logoHome = rt.anchoredPosition; Add(rt, Kind.Pop, 0.05f); }

        static float OutCubic(float t) { t = 1 - t; return 1 - t * t * t; }
        static float OutBack(float t) { const float c = 1.6f; t -= 1; return 1 + (c + 1) * t * t * t + c * t * t; }

        static void Apply(Item it, float time)
        {
            if (!it.rt) return;
            float length = it.kind == Kind.Pop ? 0.75f : it.kind == Kind.Slide ? 0.55f : 0.6f;
            float t = Mathf.Clamp01((time - it.delay) / length);
            it.group.alpha = Mathf.Clamp01(t * 1.6f);
            if (it.kind == Kind.Pop) it.rt.localScale = Vector3.one * Mathf.LerpUnclamped(0.82f, 1, OutBack(t));
            else if (it.kind == Kind.Slide) it.rt.anchoredPosition = it.home + new Vector2(-56 * (1 - OutCubic(t)), 0);
        }

        void Update()
        {
            float time = Time.unscaledTime - start;
            if (!done)
            {
                foreach (var it in items) Apply(it, time);
                done = time > 2.5f;
            }
            if (calm) return;
            if (logo && time > 0.9f) logo.anchoredPosition = logoHome + new Vector2(0, Mathf.Sin((time - 0.9f) * 0.9f) * 5);
            if (!field) return;
            var size = field.rect.size; float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < petals.Count; i++)
            {
                var p = petals[i]; if (!p.rt) continue;
                p.phase += dt;
                var pos = p.rt.anchoredPosition + (p.velocity + new Vector2(0, Mathf.Sin(p.phase * 1.3f) * 22)) * dt;
                if (pos.x > size.x + 40 || pos.y < -40)
                {
                    // back in from the left or the top edge, on the breeze
                    pos = Random.value < 0.5f ? new Vector2(-30, Random.Range(size.y * 0.3f, size.y)) : new Vector2(Random.Range(-30, size.x * 0.7f), size.y + 30);
                    p.velocity = new Vector2(Random.Range(28f, 62f), Random.Range(-38f, -16f));
                }
                p.rt.anchoredPosition = pos;
                p.rt.localRotation = Quaternion.Euler(0, Mathf.Sin(p.phase * 2.1f) * 55, p.rt.localEulerAngles.z + p.spin * dt);
                petals[i] = p;
            }
        }
    }
}
