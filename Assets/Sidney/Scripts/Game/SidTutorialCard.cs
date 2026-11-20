using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The tutorial's guide card (SidTutorial): a cream card at the top left that says which step this is,
    /// what to do in a sentence or two, the keys to press (drawn as key caps that light up), and a short checklist
    /// that ticks itself as you go.  It sits on its own canvas above every window, so it stays readable over the pause
    /// menu in the "Esc" step, and it never takes clicks (nothing on it needs the mouse).
    /// Also the tutorial's big explanation windows (<see cref="Info"/>) and the welcome offer.</summary>
    public sealed class SidTutorialCard
    {
        GameObject root; CanvasGroup group;
        RectTransform wrap, card, header, visual, tasks, banner;
        bool docked;
        Text stepT, titleT, bodyT, tipT, bannerT;
        readonly List<Image> dots = new List<Image>();
        readonly List<(Image box, GameObject tick, Text label)> rows = new List<(Image, GameObject, Text)>();
        float targetAlpha = 1;
        public const float Width = 600;
        public static readonly Color Ink = SidUI.Ink, Soft = SidUI.InkSoft;

        public static SidTutorialCard Create(int steps)
        {
            var c = new SidTutorialCard();
            c.Build(steps);
            return c;
        }

        void Build(int steps)
        {
            var r = SidUI.New("Tutorial guide", SidUI.RootRT); r.Fill();
            root = r.gameObject;
            var canvas = root.AddComponent<Canvas>(); canvas.overrideSorting = true; canvas.sortingOrder = 40;
            group = root.AddComponent<CanvasGroup>(); group.blocksRaycasts = false; group.interactable = false;
            // the card grows downwards from the top-left corner, its soft shadow behind it
            wrap = SidUI.New("Card holder", r); wrap.At(new Vector2(0, 1), new Vector2(30, -26), new Vector2(Width, 300));
            var wl = wrap.gameObject.AddComponent<VerticalLayoutGroup>(); wl.childControlWidth = wl.childControlHeight = true; wl.childForceExpandWidth = true; wl.childForceExpandHeight = false;
            wrap.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sh = SidUI.New("Shadow", wrap); sh.Place(Vector2.zero, Vector2.one, new Vector2(-26, -34), new Vector2(26, 18));
            var si = sh.gameObject.AddComponent<Image>(); si.sprite = SidUI.Soft; si.type = Image.Type.Sliced; si.color = new Color(0, 0, 0, 0.3f); si.raycastTarget = false;
            sh.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var panel = SidUI.Panel(wrap, new Color(1, 0.985f, 0.955f, 0.97f), SidUI.RoundLg, "Card");
            card = (RectTransform)panel.transform;
            var v = card.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(32, 32, 26, 26); v.spacing = 12;
            v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            var edge = card.gameObject.AddComponent<Outline>(); edge.effectColor = new Color(0.31f, 0.7f, 0.56f, 0.55f); edge.effectDistance = new Vector2(2.5f, -2.5f);

            // "Step 3 of 10" and a dot for each step
            header = SidUI.HStack(card, 8, 0, TextAnchor.MiddleLeft); header.Size(0, 30);
            stepT = SidUI.Label(header, "", 19, SidUI.Heavy, SidUI.SageDark, TextAnchor.MiddleLeft, "Step");
            stepT.rectTransform.Flex(1);
            for (int i = 0; i < steps; i++)
            {
                var d = SidUI.Icon(header, SidUI.Circle, new Color(0, 0, 0, 0.12f), 13);
                dots.Add(d);
            }
            titleT = SidUI.Label(card, "", 36, SidUI.Heavy, Ink, TextAnchor.UpperLeft, "Title");
            bodyT = SidUI.Label(card, "", 25, SidUI.Body, Ink, TextAnchor.UpperLeft, "Body");
            visual = SidUI.VStack(card, 10, 0, TextAnchor.UpperCenter, false); visual.name = "Keys";
            tasks = SidUI.VStack(card, 8); tasks.name = "Checklist";
            // "Well done!" in a green pill, shown as a step completes
            var bp = SidUI.Panel(card, SidUI.Sage, SidUI.Pill, "Well done");
            banner = (RectTransform)bp.transform; banner.Size(0, 58);
            var bt = TickMark(banner, 34, Color.white); bt.At(new Vector2(0, 0.5f), new Vector2(22, 0), new Vector2(34, 34));
            bannerT = SidUI.Label(banner, "Well done!", 26, SidUI.Heavy, Color.white, TextAnchor.MiddleLeft);
            bannerT.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(68, 4), new Vector2(-18, -4));
            bannerT.verticalOverflow = VerticalWrapMode.Truncate;          // one line in the pill, whatever its length
            bannerT.resizeTextForBestFit = true; bannerT.resizeTextMinSize = 15; bannerT.resizeTextMaxSize = bannerT.fontSize;
            banner.gameObject.SetActive(false);
            tipT = SidUI.Label(card, "", 21, SidUI.Body, Soft, TextAnchor.UpperLeft, "Tip");
            var foot = SidUI.Label(card, "Esc opens the menu: skip a step or leave the tutorial there.", 18, SidUI.Bold, new Color(0.48f, 0.42f, 0.38f, 0.85f), TextAnchor.UpperLeft, "Footer");
            foot.name = "Footer";
        }

        public GameObject Root => root;
        public RectTransform Visual => visual;

        /// <summary>Show a step: its number, title and words.  The keys and checklist start empty.</summary>
        public void Show(int step, int steps, string title, string body, string tip = null)
        {
            stepT.text = step > 0 ? "STEP " + step + " OF " + steps : "PRACTICE MEADOW";
            for (int i = 0; i < dots.Count; i++)
            {
                bool now = i == step - 1, done = i < step - 1;
                dots[i].color = now ? SidUI.Sage : done ? new Color(0.31f, 0.7f, 0.56f, 0.45f) : new Color(0, 0, 0, 0.12f);
                float s = now ? 17 : 13;
                ((RectTransform)dots[i].transform).Size(s, s);
            }
            titleT.text = title; bodyT.text = body;
            SetTip(tip);
            SidUI.Clear(visual); visual.gameObject.SetActive(false);
            SidUI.Clear(tasks); rows.Clear(); tasks.gameObject.SetActive(false);
            banner.gameObject.SetActive(false);
            SetVisible(true);
            Pulse();
        }

        public void SetBody(string body) => bodyT.text = body;
        public void SetTitle(string title) => titleT.text = title;
        public void SetTip(string tip) { tipT.text = tip ?? ""; tipT.gameObject.SetActive(!string.IsNullOrEmpty(tip)); }

        /// <summary>The visual row is in use (call after adding keys to <see cref="Visual"/>).</summary>
        public void ShowVisual() => visual.gameObject.SetActive(visual.childCount > 0);

        /// <summary>The checklist for this step.</summary>
        public void Tasks(params string[] items)
        {
            SidUI.Clear(tasks); rows.Clear();
            foreach (var item in items)
            {
                var row = SidUI.HStack(tasks, 14, 0, TextAnchor.MiddleLeft);
                var box = SidUI.Panel(row, SidUI.Cream, SidUI.Circle, "Box"); ((RectTransform)box.transform).Size(36, 36);
                var o = box.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.31f, 0.7f, 0.56f, 0.9f); o.effectDistance = new Vector2(2, -2);
                var tick = TickMark(box.transform, 26, Color.white); tick.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(26, 26));
                tick.gameObject.SetActive(false);
                var label = SidUI.Label(row, item, 24, SidUI.Bold, Ink, TextAnchor.MiddleLeft);
                label.rectTransform.Flex(1);
                rows.Add((box, tick.gameObject, label));
            }
            tasks.gameObject.SetActive(items.Length > 0);
        }

        public bool IsTicked(int i) => i >= 0 && i < rows.Count && rows[i].tick.activeSelf;
        public int Count => rows.Count;

        /// <summary>Tick a line of the checklist (once): it turns green with a check mark.</summary>
        public bool Tick(int i)
        {
            if (i < 0 || i >= rows.Count || rows[i].tick.activeSelf) return false;
            var r = rows[i];
            r.box.color = SidUI.Sage; r.tick.SetActive(true);
            r.label.color = SidUI.SageDark;
            SidAudio.Play("tick", 0.55f, true);
            return true;
        }
        public void SetTask(int i, string text) { if (i >= 0 && i < rows.Count) rows[i].label.text = text; }

        /// <summary>The step is complete: the green "Well done!" pill.</summary>
        public void Done(string message)
        {
            bannerT.text = message;
            banner.gameObject.SetActive(true);
            SidAudio.Play("success", 0.55f, true);
            Pulse();
        }

        public void SetVisible(bool on) { targetAlpha = on ? 1 : 0; }

        /// <summary>Move to the top-right corner (while the practice chat fills the bottom left) and back.</summary>
        public void Dock(bool right)
        {
            if (!wrap || docked == right) return;
            docked = right;
            var a = right ? new Vector2(1, 1) : new Vector2(0, 1);
            wrap.anchorMin = wrap.anchorMax = wrap.pivot = a;
            wrap.anchoredPosition = right ? new Vector2(-30, -26) : new Vector2(30, -26);
        }
        float pulse;
        void Pulse() { pulse = 1; }

        /// <summary>Fade in and out, and a little "pop" when something new is shown (SidTutorial calls this every frame).</summary>
        public void Frame()
        {
            if (!root) return;
            group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, Time.unscaledDeltaTime * 4f);
            pulse = Mathf.MoveTowards(pulse, 0, Time.unscaledDeltaTime * 3f);
            bool still = SidSave.Settings != null && SidSave.Settings.reduceMotion;
            card.localScale = Vector3.one * (still ? 1 : 1 + 0.025f * Mathf.Sin(pulse * Mathf.PI));
            root.transform.SetAsLastSibling();
        }

        public void Destroy() { if (root) UnityEngine.Object.Destroy(root); root = null; }

        // ------------------------------------------------------------ drawing helpers
        /// <summary>A check mark drawn from two rounded bars (the fonts have no check glyph).</summary>
        public static RectTransform TickMark(Transform parent, float size, Color c)
        {
            var g = SidUI.New("Tick", parent); g.sizeDelta = new Vector2(size, size);
            void Bar(Vector2 centre, float length, float angle)
            {
                var b = SidUI.Panel(g, c, SidUI.Pill, "Stroke"); b.raycastTarget = false;
                var r = ((RectTransform)b.transform).At(new Vector2(0.5f, 0.5f), centre * size, new Vector2(length * size, Mathf.Max(3, size * 0.14f)));
                r.pivot = new Vector2(0.5f, 0.5f); r.anchoredPosition = centre * size;
                r.localRotation = Quaternion.Euler(0, 0, angle);
            }
            Bar(new Vector2(-0.18f, -0.06f), 0.36f, -45);
            Bar(new Vector2(0.14f, 0.06f), 0.64f, 50);
            return g;
        }

        /// <summary>A keyboard key, big and easy to read.  <see cref="Light"/> turns it green once it has been pressed.</summary>
        public static Image Key(Transform parent, string key, float w = 66, float h = 62, int size = 28)
        {
            var cap = SidUI.Panel(parent, SidUI.Cream, SidUI.Round, "Key " + key);
            ((RectTransform)cap.transform).Size(w, h);
            var o = cap.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.42f, 0.36f, 0.3f, 0.45f); o.effectDistance = new Vector2(2, -3);
            var t = SidUI.Label(cap.transform, key, size, SidUI.Heavy, Ink, TextAnchor.MiddleCenter);
            t.rectTransform.Fill(4);
            t.resizeTextForBestFit = true; t.resizeTextMinSize = 12; t.resizeTextMaxSize = t.fontSize;
            return cap;
        }
        public static void Light(Image key, bool on)
        {
            if (!key) return;
            key.color = on ? SidUI.Sage : SidUI.Cream;
            var t = key.GetComponentInChildren<Text>(); if (t) t.color = on ? Color.white : Ink;
        }

        /// <summary>A row of keys with a caption after them ("[W][A][S][D]  walk").</summary>
        public static RectTransform KeyRow(Transform parent, string caption, params string[] keys)
        {
            var row = SidUI.HStack(parent, 10, 0, TextAnchor.MiddleLeft);
            foreach (var k in keys) Key(row, k, Mathf.Max(62, 26 + k.Length * 16));
            if (!string.IsNullOrEmpty(caption)) SidUI.Label(row, caption, 24, SidUI.Bold, Ink, TextAnchor.MiddleLeft).rectTransform.Flex(1);
            return row;
        }

        /// <summary>W on top, A S D underneath, as on the keyboard.  Returns the four caps in W, A, S, D order.</summary>
        public static Image[] Wasd(Transform parent)
        {
            var block = SidUI.VStack(parent, 8, 0, TextAnchor.UpperCenter, false);
            var top = SidUI.HStack(block, 8, 0, TextAnchor.MiddleCenter);
            var w = Key(top, "W", 72, 66, 32);
            var bottom = SidUI.HStack(block, 8, 0, TextAnchor.MiddleCenter);
            var a = Key(bottom, "A", 72, 66, 32); var s = Key(bottom, "S", 72, 66, 32); var d = Key(bottom, "D", 72, 66, 32);
            return new[] { w, a, s, d };
        }

        /// <summary>A little drawn computer mouse with arrows either side.</summary>
        public static RectTransform Mouse(Transform parent, string caption)
        {
            var row = SidUI.HStack(parent, 14, 0, TextAnchor.MiddleCenter);
            var arrow = Resources.Load<Sprite>("UI/icon_arrow");
            Image Arrow(float angle)
            {
                var a = SidUI.Icon(row, arrow ? arrow : SidUI.Circle, SidUI.Sage, 34);
                a.transform.localRotation = Quaternion.Euler(0, 0, angle);
                return a;
            }
            Arrow(90);
            var body = SidUI.Panel(row, SidUI.Cream, SidUI.Pill, "Mouse"); ((RectTransform)body.transform).Size(58, 84);
            var o = body.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.42f, 0.36f, 0.3f, 0.5f); o.effectDistance = new Vector2(2, -3);
            var line = SidUI.Panel(body.transform, new Color(0.42f, 0.36f, 0.3f, 0.5f), null, "Split"); line.sprite = null;
            ((RectTransform)line.transform).At(new Vector2(0.5f, 1), new Vector2(0, -6), new Vector2(3, 30));
            var wheel = SidUI.Panel(body.transform, SidUI.Sage, SidUI.Pill, "Wheel");
            ((RectTransform)wheel.transform).At(new Vector2(0.5f, 1), new Vector2(0, -12), new Vector2(10, 18));
            Arrow(-90);
            if (!string.IsNullOrEmpty(caption)) SidUI.Label(row, caption, 24, SidUI.Bold, Ink, TextAnchor.MiddleLeft).rectTransform.Flex(1);
            return row;
        }

        // ------------------------------------------------------------ explanation windows
        /// <summary>A big, calm explanation window with one way on (the green button, Enter or Esc all continue).
        /// <paramref name="fill"/> adds the content; <paramref name="onNext"/> runs once when it closes.</summary>
        public static GameObject Info(string title, string subtitle, Action<RectTransform> fill, string next, Action onNext, float w = 1080, float h = 720)
        {
            var body = SidUI.Modal(title, out var root, w, h, subtitle);
            var content = SidUI.VStack(body, 16); content.Place(Vector2.zero, Vector2.one, new Vector2(0, 100), Vector2.zero);
            fill?.Invoke(content);
            bool fired = false;
            var b = SidUI.Button(body, next, SidWindows.CloseTop, SidUI.Style.Primary, 30, 380, 76);
            ((RectTransform)b.transform).At(new Vector2(1, 0), Vector2.zero, new Vector2(380, 76));
            var hint = SidUI.Label(body, "or press Enter", 21, SidUI.Body, Soft, TextAnchor.MiddleRight, "Enter hint");
            hint.rectTransform.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(-400, 76));
            SidWindows.Push(root, () => { if (fired) return; fired = true; onNext?.Invoke(); });
            SidAudio.Play("ui_open", 0.5f, true);
            return root;
        }

        public static Text Para(Transform parent, string text, int size = 27, Color? color = null)
            => SidUI.Label(parent, text, size, SidUI.Body, color ?? Ink, TextAnchor.UpperLeft);

        /// <summary>One line of an explanation: key caps on the left, what they do on the right.</summary>
        public static RectTransform Explain(Transform parent, string what, params string[] keys)
        {
            var row = SidUI.HStack(parent, 18, 0, TextAnchor.MiddleLeft);
            var keysBox = SidUI.HStack(row, 8, 0, TextAnchor.MiddleLeft); keysBox.Size(160, 62);
            foreach (var k in keys) Key(keysBox, k, Mathf.Max(60, 24 + k.Length * 15), 56, 25);
            SidUI.Label(row, what, 26, SidUI.Body, Ink, TextAnchor.MiddleLeft).rectTransform.Flex(1);
            return row;
        }
    }
}
