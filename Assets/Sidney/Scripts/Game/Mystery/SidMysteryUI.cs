using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>One Mystery Club screen: a full-screen card on the window stack (so Esc and the pause rules behave like
    /// every other window), laid out at a fixed 1840 x 900 design size like the arcade games and scaled to the window.
    /// Only one is open at a time; opening another replaces it.</summary>
    public sealed class MysScreen
    {
        public const float W = ArcGame.W, H = ArcGame.H;
        public GameObject Root { get; private set; }
        public RectTransform Stage { get; private set; }
        public string Name { get; private set; }
        public bool Alive => Root;
        Action closed; bool closing;
        public static MysScreen Top { get; private set; }
        public static bool IsOpen(string name) => Top != null && Top.Alive && Top.Name == name;

        public static MysScreen Open(string name, Action onClosed = null, bool music = false)
        {
            var before = Top;
            var s = new MysScreen { Name = name, closed = onClosed, music = music };
            var dim = SidUI.Panel(SidUI.RootRT, new Color(0.09f, 0.07f, 0.06f, 0.55f), null, "Mystery " + name); dim.sprite = null; dim.raycastTarget = true;
            ((RectTransform)dim.transform).Fill();
            s.Root = dim.gameObject;
            s.Stage = ArcFit.Make(dim.transform, new Vector2(W, H), "Stage", 1.25f);
            Top = s;
            // pushed before the screen it replaces goes, so the stack never empties in between (the mode the first
            // club screen was opened from, the phone say, is the one the last one goes back to)
            SidWindows.Push(s.Root, s.Closed);
            if (before != null && before.Alive) before.Discard();
            if (music && SidAudio.I) SidAudio.I.forcedTrack = "music_minigame";
            SidAudio.Play("ui_open", 0.5f, true);
            return s;
        }
        bool music;

        /// <summary>The window stack closed us (Esc, a close button), or we were replaced.</summary>
        void Closed()
        {
            if (closing) return;
            closing = true;
            if (music && SidAudio.I && (Top == null || Top == this || !Top.music)) SidAudio.I.forcedTrack = null;
            if (Top == this) Top = null;
            try { closed?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>Gone without touching the windows above or below (the stack drops a destroyed window by itself).</summary>
        void Discard()
        {
            Closed();
            if (Root) UnityEngine.Object.Destroy(Root);
        }

        /// <summary>Close this screen: through the window stack when it is on top (so the game's mode comes back),
        /// otherwise on its own, leaving any window opened over it (the chat...) alone.</summary>
        public void Close()
        {
            if (!Root || closing) return;
            if (SidWindows.IsTop(Root)) SidWindows.CloseTop();
            else Discard();
        }

        public static void CloseTop() { if (Top != null && Top.Alive) Top.Close(); Top = null; }

        public void Clear() { if (Stage) SidUI.Clear(Stage); }
    }

    /// <summary>Text that types itself out (55 letters a second, with a soft voice blip); a click or <see cref="Finish"/>
    /// shows it all at once.</summary>
    public sealed class MysTyper : MonoBehaviour
    {
        public Text text; public string full = ""; public float cps = 55; public Action done; public int voice = -1;
        float shown; bool finished;
        public bool Finished => finished;

        public static MysTyper On(Text t, string s, Action done = null, int voice = -1)
        {
            if (!t.TryGetComponent<MysTyper>(out var ty)) ty = t.gameObject.AddComponent<MysTyper>();
            ty.text = t; ty.full = s ?? ""; ty.done = done; ty.voice = voice; ty.shown = 0; ty.finished = false;
            if (SidSave.Settings != null && SidSave.Settings.reduceMotion) ty.Finish(); else t.text = "";
            return ty;
        }

        void Update()
        {
            if (finished || !text) return;
            int before = (int)shown;
            shown += Time.unscaledDeltaTime * cps;
            int n = Mathf.Min(full.Length, (int)shown);
            if (n != before && voice >= 0 && n % 4 == 0 && n < full.Length && full[n] != ' ') SidAudio.Play("voice_" + voice, 0.18f, true);
            text.text = full.Substring(0, n);
            if (n >= full.Length) Finish();
        }

        public void Finish()
        {
            if (finished) return;
            finished = true; if (text) text.text = full;
            var d = done; done = null; d?.Invoke();
        }
    }

    /// <summary>The Mystery Club's widgets, in design pixels (x, y from the parent's top-left), on top of ArcUI.</summary>
    public static class MysUI
    {
        public static readonly Color Teal = SidUI.Hex("#2E6F7E"), TealSoft = SidUI.Hex("#DCEEF0"), Plum = SidUI.Hex("#5B4A7A"), Card = SidUI.Hex("#FFFBF3"),
            Line = SidUI.Hex("#E2CBA8"), Ink = SidUI.Ink, InkSoft = SidUI.InkSoft, Gold = SidUI.Gold, Good = SidUI.Hex("#4FB38E"), Bad = SidUI.Hex("#E2655A");

        /// <summary>The club's frame: a warm backdrop, a teal band with the kicker and title, and a close button.  Returns
        /// the content area (1760 x 700 at 40, 160).</summary>
        public static RectTransform Frame(MysScreen s, string kicker, string title, Color? band = null, bool closable = true)
        {
            var st = s.Stage;
            ArcUI.Shadow(st, 0, 0, MysScreen.W, MysScreen.H, 0.35f, 20);
            var bg = ArcUI.Panel(st, SidUI.Hex("#FBF1E0"), 0, 0, MysScreen.W, MysScreen.H, SidUI.RoundLg, "Backdrop");
            bg.raycastTarget = true;
            ArcUI.Panel(st, band ?? Teal, 0, 0, MysScreen.W, 130, SidUI.RoundLg, "Band");
            ArcUI.Panel(st, band ?? Teal, 0, 60, MysScreen.W, 70, null, "Band foot").sprite = null;
            ArcUI.Emoji(st, "magnifier", 76, 66, 76);
            ArcUI.Txt(st, (kicker ?? "Sidney Harbour Mystery Club").ToUpperInvariant(), 20, ArcUI.Heavy, ArcUI.A(Color.white, 0.8f), TextAnchor.MiddleLeft, 130, 26, 1200, 30);
            ArcUI.Fit(ArcUI.Txt(st, title, 44, ArcUI.Display, Color.white, TextAnchor.MiddleLeft, 130, 54, 1400, 60), 24);
            if (closable)
            {
                var x = SidUI.CloseButton(st, () => s.Close(), 62);
                ((RectTransform)x.transform).TL(MysScreen.W - 96, 34, 62, 62);
            }
            var content = ArcUI.Box(st, "Content", 40, 160, MysScreen.W - 80, MysScreen.H - 190);
            return content;
        }

        /// <summary>A round portrait (a sprite, else a monogram) with a coloured ring.</summary>
        public static Image Portrait(Transform parent, Sprite sprite, string name, Color ring, float cx, float cy, float size)
        {
            var r = ArcUI.Panel(parent, ring, 0, 0, size, size, SidUI.Circle, "Portrait ring"); r.rectTransform.CC(cx, cy, size, size);
            var bgc = ArcUI.Panel(r.transform, SidUI.Hex("#FFF4E4"), 0, 0, size - 12, size - 12, SidUI.Circle, "Portrait bg"); bgc.rectTransform.CC(size / 2, size / 2, size - 12, size - 12);
            var holder = ArcUI.Box(bgc.transform, "Clip", 0, 0, size - 12, size - 12);
            var mask = bgc.gameObject.AddComponent<Mask>(); mask.showMaskGraphic = true;
            if (sprite)
            {
                var i = ArcUI.Img(holder, sprite, Color.white, -size * 0.06f, -size * 0.02f, size * 1.0f, size * 1.0f);
                return i;
            }
            var m = SidUI.Monogram(holder, name ?? "?", size - 12, SidUI.SoftTint(name ?? "?"));
            ((RectTransform)m.transform).TL(0, 0, size - 12, size - 12);
            return m;
        }

        /// <summary>A speech bubble with a portrait that types out a list of lines, one per Next.  The last line's button
        /// says <paramref name="lastButton"/> and calls <paramref name="onDone"/>.</summary>
        public static void Speech(Transform parent, float x, float y, float w, float h, Sprite portrait, string who, Color ring, IList<string> lines, string lastButton, Action onDone, int voice = 1, Action<int> onLine = null)
        {
            var box = ArcUI.Box(parent, "Speech " + who, x, y, w, h);
            Portrait(box, portrait, who, ring, 90, h / 2, 170);
            var tag = ArcUI.Panel(box, ring, 20, h / 2 + 70, 140, 40, SidUI.Pill, "Name");
            ArcUI.Fit(ArcUI.Txt(tag.transform, who, 22, ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, 6, 0, 128, 40), 12);
            var bub = ArcUI.CardPanel(box, 200, 0, w - 200, h, Card, false, "Bubble");
            var tail = ArcUI.Img(box, SidMini.Triangle(), Card, 180, h / 2 - 20, 40, 40); tail.rectTransform.localEulerAngles = new Vector3(0, 0, -45);
            var text = ArcUI.Txt(bub.transform, "", 30, ArcUI.Bold, Ink, TextAnchor.UpperLeft, 36, 28, w - 290, h - 110, "Line");
            text.lineSpacing = 1.05f;
            int i = -1; Button next = null; MysTyper typer = null;
            Action show = null;
            show = () =>
            {
                i++;
                if (i >= lines.Count) { onDone?.Invoke(); return; }
                onLine?.Invoke(i);
                typer = MysTyper.On(text, lines[i], null, voice);
                ArcUI.SetText(next, i == lines.Count - 1 ? lastButton : "Next");
            };
            next = ArcUI.Btn(bub.transform, "Next", () => { if (typer && !typer.Finished) { typer.Finish(); return; } show(); }, ArcUI.Look.Sage, w - 200 - 260, h - 86, 230, 64, 24, "right");
            var hit = ArcUI.Hit(bub.transform, () => { if (typer && !typer.Finished) typer.Finish(); }, 0, 0, w - 480, h, "Skip typing");
            hit.transform.SetSiblingIndex(1);
            show();
        }

        /// <summary>An evidence card: role colour, icon, title and the note that says what it does (and does not) prove.</summary>
        public static Image Evidence(Transform parent, MysRole role, string title, string note, float x, float y, float w = 380, float h = 230, Sprite pic = null, bool locked = false)
        {
            var card = ArcUI.CardPanel(parent, x, y, w, h, locked ? SidUI.Hex("#F1EBE2") : Card, true, "Evidence " + role);
            var band = ArcUI.Panel(card.transform, locked ? SidUI.Hex("#CFC6B8") : MysRoles.Tint(role), 0, 0, w, 50, SidUI.RoundLg, "Role band");
            ArcUI.Emoji(band.transform, MysRoles.Emoji(role), 32, 25, 34);
            ArcUI.Fit(ArcUI.Txt(band.transform, MysRoles.Name(role).ToUpperInvariant() + " · " + MysRoles.Kind(role), 18, ArcUI.Heavy, Color.white, TextAnchor.MiddleLeft, 60, 0, w - 74, 50), 11);
            if (locked)
            {
                ArcUI.Icon(card.transform, "lock", SidUI.Hex("#B5AA9A"), w / 2, h / 2 + 20, 56);
                ArcUI.Fit(ArcUI.Txt(card.transform, title, 22, ArcUI.Bold, InkSoft, TextAnchor.MiddleCenter, 20, h - 60, w - 40, 40), 12);
                return card;
            }
            float tx = 24;
            if (pic) { ArcUI.Img(card.transform, pic, Color.white, 18, 64, 110, 110); tx = 140; }
            ArcUI.Fit(ArcUI.Txt(card.transform, title, 30, ArcUI.Display, Ink, TextAnchor.UpperLeft, tx, 62, w - tx - 18, 44), 16);
            ArcUI.Txt(card.transform, note, 20, ArcUI.Body, InkSoft, TextAnchor.UpperLeft, tx, 108, w - tx - 18, h - 120);
            return card;
        }

        /// <summary>A photo with a white border and a caption, a little tilted.</summary>
        public static RectTransform Polaroid(Transform parent, Sprite pic, string caption, float x, float y, float w, float h, float tilt = -3f, Color? bg = null)
        {
            ArcUI.Shadow(parent, x, y, w, h, 0.22f, 14);
            var p = ArcUI.Panel(parent, Color.white, x, y, w, h, SidUI.Round, "Photo");
            var inner = ArcUI.Panel(p.transform, bg ?? SidUI.Hex("#2E3B4E"), 14, 14, w - 28, h - 80, SidUI.Round, "Picture");
            if (pic) ArcUI.Img(inner.transform, pic, Color.white, 20, 14, w - 68, h - 108);
            if (!string.IsNullOrEmpty(caption)) ArcUI.Fit(ArcUI.Txt(p.transform, caption, 22, SidUI.Hand ?? ArcUI.Bold, Ink, TextAnchor.MiddleCenter, 10, h - 64, w - 20, 54), 12);
            p.rectTransform.localEulerAngles = new Vector3(0, 0, tilt);
            return p.rectTransform;
        }

        /// <summary>A role chip: colour dot, role name and the player's name.</summary>
        public static void RoleChip(Transform parent, MysRole role, string who, float x, float y, float w, bool done = false, bool me = false)
        {
            var p = ArcUI.Panel(parent, me ? MysRoles.Soft(role) : Color.white, x, y, w, 56, SidUI.Pill, "Chip " + role);
            var o = p.gameObject.AddComponent<Outline>(); o.effectColor = MysRoles.Tint(role); o.effectDistance = new Vector2(2, -2);
            ArcUI.Emoji(p.transform, MysRoles.Emoji(role), 30, 28, 34);
            ArcUI.Fit(ArcUI.Txt(p.transform, MysRoles.Name(role) + (string.IsNullOrEmpty(who) ? "" : " · " + who), 22, ArcUI.Heavy, Ink, TextAnchor.MiddleLeft, 56, 0, w - 110, 56), 12);
            if (done) { var c = ArcUI.Panel(p.transform, Good, w - 48, 10, 36, 36, SidUI.Circle, "Done"); ArcUI.Icon(c.transform, "check", Color.white, 18, 18, 22); }
        }

        public static Text Kicker(Transform parent, string text, float x, float y, float w, Color? c = null) =>
            ArcUI.Txt(parent, text.ToUpperInvariant(), 20, ArcUI.Heavy, c ?? ArcUI.A(InkSoft, 0.9f), TextAnchor.MiddleLeft, x, y, w, 30);

        /// <summary>A pop of sparkles at a point (UI), for a correct move.</summary>
        public static void Sparkle(Transform parent, float cx, float cy, int n = 10)
        {
            var rnd = new System.Random();
            for (int i = 0; i < n; i++)
            {
                var s = ArcUI.Icon(parent, "sparkle", i % 2 == 0 ? Gold : Color.white, cx, cy, 18 + (float)rnd.NextDouble() * 16);
                var fx = ArcFx.Life(s, 0.8f + (float)rnd.NextDouble() * 0.4f, 0.4f);
                float a = (float)(rnd.NextDouble() * Math.PI * 2); float sp = 120 + (float)rnd.NextDouble() * 160;
                fx.drift = new Vector2(Mathf.Cos(a) * sp, Mathf.Sin(a) * sp); fx.spin = ((float)rnd.NextDouble() - 0.5f) * 400;
            }
        }
    }
}
