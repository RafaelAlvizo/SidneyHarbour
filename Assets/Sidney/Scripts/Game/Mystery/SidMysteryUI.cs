using System;
using System.Collections.Generic;
using System.Linq;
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
        /// <summary>The layer over the stage that a redraw leaves alone: the team's faces and chat (MysChat).</summary>
        public RectTransform Dock { get; private set; }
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
            s.Dock = ArcFit.Make(dim.transform, new Vector2(W, H), "Dock", 1.25f);
            MysChat.CloseWindow();
            MysChat.Attach(s);
            Top = s;
            MysAuto.Step = null;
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
            if (Top == this) { Top = null; MysAuto.Step = null; MysChat.ScreensClosed(); }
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

        public void Clear() { if (Stage) SidUI.Clear(Stage); MysAuto.Step = null; }
    }

    /// <summary>The next right move on the open club screen, for the walk-through audit (and anyone automating a
    /// review): each puzzle sets it while it is open.  Null when there is nothing to do.</summary>
    public static class MysAuto
    {
        public static Action Step;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Step = null; }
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

    /// <summary>A small tween on unscaled time that lives and dies with the object it animates: a step from 0 to 1,
    /// an optional delay, a callback at the end.</summary>
    public sealed class MysAnim : MonoBehaviour
    {
        float t, dur, delay; Action<float> step; Action done;

        public static MysAnim Run(Component on, float seconds, Action<float> step, Action done = null, float delay = 0)
        {
            var a = on.gameObject.AddComponent<MysAnim>();
            a.dur = Mathf.Max(0.01f, seconds); a.step = step; a.done = done; a.delay = delay;
            return a;
        }
        /// <summary>Call <paramref name="a"/> after a moment, unless the object has gone by then.</summary>
        public static MysAnim Later(Component on, float seconds, Action a) => Run(on, 0.01f, null, a, seconds);

        void Update()
        {
            if (delay > 0) { delay -= Time.unscaledDeltaTime; return; }
            t += Time.unscaledDeltaTime / dur;
            try { step?.Invoke(Mathf.Clamp01(t)); } catch (Exception e) { Debug.LogException(e); t = 1; }
            if (t >= 1) { var d = done; done = null; step = null; Destroy(this); try { d?.Invoke(); } catch (Exception e) { Debug.LogException(e); } }
        }

        public static float Ease(float k) => 1 - (1 - k) * (1 - k);
        public static float Smooth(float k) => k * k * (3 - 2 * k);
        /// <summary>Ease out with a little overshoot (a card landing, a stamp).</summary>
        public static float Back(float k) { const float c = 1.70158f; float u = k - 1; return 1 + (c + 1) * u * u * u + c * u * u; }
    }

    /// <summary>The Mystery Club's look, after the approved concept deck: an illustrated scene behind everything, Maria
    /// talking from the left, cream panels with a stitched border and a navy title tab, a step tracker with dots and
    /// one big green button for the next thing to do.  All in design pixels (x, y from the parent's top-left), on top
    /// of ArcUI.</summary>
    public static class MysUI
    {
        public static readonly Color Teal = SidUI.Hex("#2E6F7E"), TealSoft = SidUI.Hex("#DCEEF0"), Plum = SidUI.Hex("#5B4A7A"), Card = SidUI.Hex("#FFFBF3"),
            Line = SidUI.Hex("#E2CBA8"), Ink = SidUI.Ink, InkSoft = SidUI.InkSoft, Gold = SidUI.Gold, Good = SidUI.Hex("#4FB38E"), Bad = SidUI.Hex("#E2655A"),
            Navy = SidUI.Hex("#2B4674"), NavySoft = SidUI.Hex("#5C6E90"), Cream = SidUI.Hex("#FFF8E8"), Tan = SidUI.Hex("#DDBF8E"), Sky = SidUI.Hex("#EAF4FC"),
            SkyLine = SidUI.Hex("#9CC3E6"), Frame = SidUI.Hex("#4A3526");

        public const float W = MysScreen.W, H = MysScreen.H;
        /// <summary>The steps of a case, as the tracker counts them.</summary>
        public static readonly string[] Steps = { "The briefing", "Investigate", "Compare clues", "Recover", "Return" };
        public static int StepOf(MysPhase p) => p <= MysPhase.Briefing ? 0 : p == MysPhase.Investigate ? 1 : p == MysPhase.Board ? 2 : p == MysPhase.Recover ? 3 : 4;

        // ------------------------------------------------------------------------------------------------ the scene
        /// <summary>The club's scene: a picture behind everything (library, market, plaza, wharf, cork, table), the
        /// club's name top left, the step tracker and the close button top right.  Returns the layer the screen draws
        /// on (the whole 1840 x 900 stage).</summary>
        public static RectTransform Scene(MysScreen s, string backdrop, int step = -1, bool closable = true, string caption = null)
        {
            var st = s.Stage;
            ArcUI.Shadow(st, 0, 0, W, H, 0.4f, 24);
            var frame = ArcUI.Panel(st, Frame, 0, 0, W, H, SidUI.RoundLg, "Frame"); frame.raycastTarget = true;
            var back = ArcUI.Panel(st, Color.white, 6, 6, W - 12, H - 12, SidUI.RoundLg, "Backdrop");
            back.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            bool tiled = backdrop == "cork" || backdrop == "table";
            if (tiled)
            {
                var t = ArcUI.Img(back.transform, backdrop == "cork" ? SidMysteryArt.Cork() : SidMysteryArt.Planks(), Color.white, 0, 0, W - 12, H - 12, false);
                t.type = Image.Type.Tiled;
            }
            else ArcUI.Cover(back.transform, SidMysteryArt.Backdrop(backdrop), 0, 0, W - 12, H - 12);
            var root = ArcUI.Box(st, "Content", 0, 0, W, H);
            // the club's name
            var name = Pill(root, 26, 20, 548, 72, Cream, Tan);
            ArcUI.Emoji(name.transform, "book", 46, 36, 50);
            ArcUI.Txt(name.transform, "Sidney Harbour Mystery Club", 31, ArcUI.Display, Navy, TextAnchor.MiddleLeft, 82, 0, 450, 70);
            float right = W - 26;
            if (closable)
            {
                var x = SidUI.CloseButton(root, () => s.Close(), 66);
                ((RectTransform)x.transform).TL(right - 66, 23, 66, 66);
                right -= 80;
            }
            if (step >= 0)
            {
                var cs = SidMystery.Showing;
                var pill = Pill(root, right - 600, 20, 600, 72, Cream, Tan);
                var cap = ArcUI.Txt(pill.transform, caption ?? "Mystery " + (cs != null ? cs.number.TrimStart('0') : "1") + " · " + Steps[Mathf.Clamp(step, 0, Steps.Length - 1)], 25, ArcUI.Heavy, Navy, TextAnchor.MiddleLeft, 28, 0, 380, 70);
                cap.horizontalOverflow = HorizontalWrapMode.Overflow;
                for (int i = 0; i < Steps.Length; i++)
                {
                    float cx = 436 + i * 34;
                    var dot = ArcUI.Panel(pill.transform, i < step ? Good : i == step ? SidUI.Hex("#4B93D8") : SidUI.Hex("#F1E3C8"), 0, 0, 28, 28, SidUI.Circle, "Step " + i);
                    dot.rectTransform.CC(cx, 36, 28, 28);
                    if (i < step) ArcUI.Icon(dot.transform, "check", Color.white, 14, 14, 18);
                    if (i == step) ArcFx.Pulse(dot, 0.12f, 3f);
                }
            }
            else if (!string.IsNullOrEmpty(caption))
            {
                var pill = Pill(root, right - 420, 20, 420, 72, Cream, Tan);
                ArcUI.Fit(ArcUI.Txt(pill.transform, caption, 25, ArcUI.Heavy, Navy, TextAnchor.MiddleCenter, 20, 0, 380, 70), 14);
            }
            return root;
        }

        /// <summary>The layer under the content that is clipped to the frame's round corners (Maria stands in it).</summary>
        /// <summary>The scene's picture layer (masked to the frame): Maria stands in it.  A redrawn screen still holds
        /// the old layer until the frame ends, so the newest one is taken.</summary>
        public static Transform Back(MysScreen s)
        {
            var st = s.Stage;
            for (int i = st.childCount - 1; i >= 0; i--) { var c = st.GetChild(i); if (c.name == "Backdrop" && c.gameObject.activeSelf) return c; }
            return st;
        }

        public static Image Pill(Transform parent, float x, float y, float w, float h, Color fill, Color line, string name = "Pill")
        {
            ArcUI.Shadow(parent, x, y, w, h, 0.2f, 10);
            var edge = ArcUI.Panel(parent, line, x - 3, y - 3, w + 6, h + 6, SidUI.Pill, name + " edge");
            return ArcUI.Panel(edge.transform, fill, 3, 3, w, h, SidUI.Pill, name);
        }

        /// <summary>A cream panel with the stitched border and, when it has a title, a navy tab on its top edge.</summary>
        public static RectTransform Panel(Transform parent, float x, float y, float w, float h, string title = null, string emoji = null, Color? fill = null, Color? tab = null)
        {
            var card = ArcUI.CardPanel(parent, x, y, w, h, fill ?? Cream, true, "Panel " + (title ?? ""));
            var stitch = card.transform.Find("Stitch")?.GetComponent<Image>(); if (stitch) stitch.color = Tan;
            if (!string.IsNullOrEmpty(title)) Tab(card.transform, w / 2, 0, title, emoji, tab);
            return card.rectTransform;
        }

        /// <summary>A navy title tab centred on (cx, cy).</summary>
        public static Image Tab(Transform parent, float cx, float cy, string title, string emoji = null, Color? color = null, int size = 29)
        {
            float tw = Mathf.Clamp(title.Length * size * 0.56f + 70 + (emoji != null ? 50 : 0), 180, 900);
            var tab = ArcUI.Panel(parent, color ?? Navy, 0, 0, tw, 56, SidUI.Pill, "Tab");
            tab.rectTransform.CC(cx, cy, tw, 56);
            var o = tab.gameObject.AddComponent<Outline>(); o.effectColor = ArcUI.A(Color.white, 0.9f); o.effectDistance = new Vector2(3, -3);
            if (emoji != null) ArcUI.Emoji(tab.transform, emoji, 40, 28, 40);
            ArcUI.Fit(ArcUI.Txt(tab.transform, title, size, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, emoji != null ? 60 : 20, 0, tw - (emoji != null ? 80 : 40), 54), 16);
            return tab;
        }

        /// <summary>The big green button of a scene, bottom right: the one next thing to do.</summary>
        public static Button Cta(Transform root, string label, Action onClick, ArcUI.Look look = ArcUI.Look.Sage, float w = 500, float x = -1, float y = -1)
        {
            if (x < 0) x = W - 30 - w;
            if (y < 0) y = H - 30 - 96;
            var edge = ArcUI.Panel(root, Cream, x - 6, y - 6, w + 12, 108, SidUI.Pill, "Cta edge");
            var b = ArcUI.Btn(edge.transform, label, onClick, look, 6, 6, w, 96, 36, null, null);
            var t = b.transform.Find("Face/HStack/Label")?.GetComponent<Text>(); if (t) t.font = ArcUI.Display;
            var arrow = SidUI.Icon(b.transform.Find("Face/HStack"), SidArcadeArt.Icon("right"), look == ArcUI.Look.Gold ? SidUI.Hex("#5A3A0A") : Color.white, 38); arrow.name = "Arrow";
            ArcFx.Pop(edge, 0.3f);
            return b;
        }

        /// <summary>Show or hide a big button with its cream edge.</summary>
        public static void ShowCta(Button b, bool on) { if (b && b.transform.parent) b.transform.parent.gameObject.SetActive(on); }

        // ------------------------------------------------------------------------------------------------ Maria
        /// <summary>Maria at the left of the scene, talking: her lines type out one at a time (a click finishes a line,
        /// Next shows the following one); with the last line the big button appears and calls <paramref name="onDone"/>.
        /// Returns the big button (null without a <paramref name="cta"/> label).</summary>
        public static Button Maria(MysScreen s, RectTransform root, IList<string> lines, string cta, Action onDone, Action<int> onLine = null, ArcUI.Look look = ArcUI.Look.Sage, bool enter = true)
            => Talker(s, root, SidMysteryArt.MariaFull, SidMysteryArt.Maria, "Maria", Navy, lines, cta, onDone, onLine, look, 1, enter);

        /// <summary>Maria with one line (no typing again when the screen only redraws: <paramref name="enter"/> false).</summary>
        public static Button Maria(MysScreen s, RectTransform root, string line, string cta = null, Action onDone = null, ArcUI.Look look = ArcUI.Look.Sage, bool enter = true)
            => Talker(s, root, SidMysteryArt.MariaFull, SidMysteryArt.Maria, "Maria", Navy, new[] { line }, cta, onDone, null, look, 1, enter);

        /// <summary>Someone of the case talking from the left (the delivery worker, the harbour attendant): a large
        /// round portrait, since only Maria has a full picture.</summary>
        public static Button Person(MysScreen s, RectTransform root, Sprite portrait, string who, Color tint, IList<string> lines, string cta, Action onDone, Action<int> onLine = null, int voice = 2)
            => Talker(s, root, null, portrait, who, tint, lines, cta, onDone, onLine, ArcUI.Look.Sage, voice, true);

        static Button Talker(MysScreen s, RectTransform root, Sprite full, Sprite face, string who, Color tint, IList<string> lines, string cta, Action onDone, Action<int> onLine, ArcUI.Look look, int voice, bool enter)
        {
            const float BX = 34, BY = 650, BW = 664, BH = 216;
            if (full)
            {
                float mh = 716, mw = mh * full.rect.width / full.rect.height;
                var m = ArcUI.Img(Back(s), full, Color.white, 4, H - 12 - mh + 14, mw, mh);
                m.name = who;
                if (enter) { var mr = m.rectTransform; var to = mr.anchoredPosition; mr.anchoredPosition = to + new Vector2(-70, 0); MysAnim.Run(m, 0.35f, k => mr.anchoredPosition = to + new Vector2(-70 * (1 - MysAnim.Ease(k)), 0)); }
            }
            else
            {
                var p = Portrait(root, face, who, tint, BX + 190, BY - 190, 360);
                if (enter) ArcFx.Pop(p, 0.35f);
            }
            ArcUI.Shadow(root, BX, BY, BW, BH, 0.25f, 16);
            var edge = ArcUI.Panel(root, SkyLine, BX - 4, BY - 4, BW + 8, BH + 8, SidUI.RoundLg, "Speech edge");
            var box = ArcUI.Panel(edge.transform, Sky, 4, 4, BW, BH, SidUI.RoundLg, "Speech"); box.raycastTarget = true;
            var tag = ArcUI.Panel(root, tint, BX + 26, BY - 30, Mathf.Clamp(who.Length * 20 + 70, 150, 320), 54, SidUI.Pill, "Name");
            var to2 = tag.gameObject.AddComponent<Outline>(); to2.effectColor = Color.white; to2.effectDistance = new Vector2(3, -3);
            ArcUI.Fit(ArcUI.Txt(tag.transform, who, 28, ArcUI.Display, Color.white, TextAnchor.MiddleCenter, 12, 0, tag.rectTransform.sizeDelta.x - 24, 52), 14);
            var text = ArcUI.Txt(box.transform, "", 28, ArcUI.Bold, Navy, TextAnchor.UpperLeft, 30, 36, BW - 60, BH - 56, "Line");
            text.lineSpacing = 1.08f; ArcUI.Fit(text, 20); text.verticalOverflow = VerticalWrapMode.Truncate;
            Button big = null, next = null; MysTyper typer = null; int i = -1;
            if (!string.IsNullOrEmpty(cta)) { big = Cta(root, cta, () => onDone?.Invoke(), look); ShowCta(big, false); }
            Action show = null;
            show = () =>
            {
                i++;
                if (i >= lines.Count) { if (big == null) onDone?.Invoke(); return; }
                onLine?.Invoke(i);
                typer = MysTyper.On(text, lines[i], null, voice);
                if (!enter && i == 0) typer.Finish();
                bool last = i == lines.Count - 1;
                if (next) next.gameObject.SetActive(!last || (big == null && onDone != null));
                if (last && big != null) { ShowCta(big, true); ArcFx.Pop(big.transform.parent, 0.3f); }
                if (last && big == null && next) ArcUI.SetText(next, "OK");
            };
            next = ArcUI.Btn(box.transform, "Next", () => { if (typer && !typer.Finished) { typer.Finish(); return; } show(); }, ArcUI.Look.Teal, BW - 176, BH - 70, 156, 56, 24, "right");
            ArcUI.Restyle(next, ArcUI.Look.Cream);
            var hit = ArcUI.Hit(box.transform, () => { if (typer && !typer.Finished) typer.Finish(); }, 0, 0, BW, BH, "Skip typing");
            hit.transform.SetSiblingIndex(0);
            show();
            return big;
        }

        /// <summary>Maria's one-line help along the bottom of a puzzle (her face and a speech strip).  Returns the text:
        /// <see cref="Say"/> changes it.</summary>
        public static Text Hint(RectTransform root, string line, float w = -1, float y = -1)
        {
            if (y < 0) y = H - 30 - 104;
            if (w < 0) w = W - 60;
            ArcUI.Shadow(root, 30 + 60, y, w - 60, 104, 0.22f, 14);
            var edge = ArcUI.Panel(root, SkyLine, 86, y - 4, w - 56 + 4, 112, SidUI.RoundLg, "Hint edge");
            var box = ArcUI.Panel(edge.transform, Sky, 4, 4, w - 60, 104, SidUI.RoundLg, "Hint");
            var text = ArcUI.Txt(box.transform, "", 26, ArcUI.Bold, Navy, TextAnchor.MiddleLeft, 84, 8, w - 60 - 110, 88, "Line");
            ArcUI.Fit(text, 18);
            Portrait(root, SidMysteryArt.Maria, "Maria", Navy, 30 + 62, y + 52, 128);
            Say(text, line);
            return text;
        }

        public static void Say(Text hint, string line, bool sound = true)
        {
            if (!hint || line == null) return;
            if (hint.TryGetComponent<MysTyper>(out var ty) && ty.full == line) return;
            MysTyper.On(hint, line, null, sound ? 1 : -1);
            ArcFx.Pop(hint.transform.parent.parent, 0.2f);
        }

        // ------------------------------------------------------------------------------------------------ pieces
        /// <summary>A round portrait (a sprite, else a monogram) with a coloured ring.  Returns the ring.</summary>
        public static Image Portrait(Transform parent, Sprite sprite, string name, Color ring, float cx, float cy, float size)
        {
            float rim = Mathf.Max(5, size * 0.045f), inner = size - rim * 2;
            var r = ArcUI.Panel(parent, ring, 0, 0, size, size, SidUI.Circle, "Portrait ring"); r.rectTransform.CC(cx, cy, size, size);
            var white = ArcUI.Panel(r.transform, Color.white, rim * 0.5f, rim * 0.5f, size - rim, size - rim, SidUI.Circle, "Portrait rim");
            var bgc = ArcUI.Panel(white.transform, SidUI.Hex("#FFF4E4"), rim * 0.5f, rim * 0.5f, inner, inner, SidUI.Circle, "Portrait bg");
            bgc.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            if (sprite) { ArcUI.Cover(bgc.transform, sprite, 0, 0, inner, inner); return r; }
            var m = SidUI.Monogram(bgc.transform, name ?? "?", inner, SidUI.SoftTint(name ?? "?"));
            ((RectTransform)m.transform).TL(0, 0, inner, inner);
            return r;
        }

        /// <summary>A player's own avatar illustration in a ring (a monogram of their name when they have no picture).</summary>
        public static Image Avatar(Transform parent, MysMember m, Color ring, float cx, float cy, float size)
        {
            var r = Portrait(parent, SidMysteryArt.FaceOf(m), m != null ? m.name : "?", ring, cx, cy, size);
            r.name = "Avatar " + (m != null ? m.name : "?");
            return r;
        }

        /// <summary>Who plays a role, in the role's colour ring: their own avatar illustration (both of them, side by
        /// side, when two share it); the role's emoji while nobody holds it.</summary>
        public static void RoleFace(Transform parent, MysTeam t, MysRole role, float cx, float cy, float size)
        {
            var who = t != null ? t.members.Where(m => MysRoles.Has(m.roles, role)).ToList() : new List<MysMember>();
            if (who.Count == 1) { Avatar(parent, who[0], MysRoles.Tint(role), cx, cy, size); return; }
            if (who.Count > 1)
            {
                float each = size * 0.74f, step = each * 0.8f, x0 = cx - step * (who.Count - 1) / 2f;
                for (int i = 0; i < who.Count; i++) Avatar(parent, who[i], MysRoles.Tint(role), x0 + i * step, cy, each);
                return;
            }
            var disc = ArcUI.Panel(parent, MysRoles.Tint(role), 0, 0, size, size, SidUI.Circle, "Role disc"); disc.rectTransform.CC(cx, cy, size, size);
            ArcUI.Emoji(disc.transform, MysRoles.Emoji(role), size / 2, size / 2, size * 0.6f);
        }

        /// <summary>An evidence card: the role's colour band, a picture, the clue in big letters and one line about what
        /// it does (and does not) prove.</summary>
        public static Image Evidence(Transform parent, MysRole role, string title, string note, float x, float y, float w = 380, float h = 230, Sprite pic = null, bool locked = false)
        {
            var card = ArcUI.CardPanel(parent, x, y, w, h, locked ? SidUI.Hex("#F1EBE2") : Card, false, "Evidence " + role);
            var band = ArcUI.Panel(card.transform, locked ? SidUI.Hex("#CFC6B8") : MysRoles.Tint(role), 0, 0, w, 52, SidUI.RoundLg, "Role band");
            ArcUI.Panel(card.transform, locked ? SidUI.Hex("#CFC6B8") : MysRoles.Tint(role), 0, 26, w, 26, null, "Role band foot").sprite = null;
            ArcUI.Emoji(card.transform, MysRoles.Emoji(role), 34, 26, 36);
            ArcUI.Fit(ArcUI.Txt(card.transform, MysRoles.Name(role).ToUpperInvariant(), 21, ArcUI.Heavy, Color.white, TextAnchor.MiddleLeft, 62, 0, w - 76, 52), 12);
            if (locked)
            {
                ArcUI.Icon(card.transform, "question", SidUI.Hex("#B5AA9A"), w / 2, 52 + (h - 52) * 0.42f, Mathf.Min(64, h * 0.3f));
                ArcUI.Fit(ArcUI.Txt(card.transform, title, 21, ArcUI.Bold, InkSoft, TextAnchor.MiddleCenter, 16, h - 52, w - 32, 40), 12);
                return card;
            }
            float tx = 22, ph = h - 52 - 24;
            if (pic) { float ps = Mathf.Min(ph, 120); ArcUI.Img(card.transform, pic, Color.white, 16, 52 + (h - 52 - ps) / 2, ps, ps); tx = 16 + ps + 14; }
            bool noted = !string.IsNullOrEmpty(note);
            ArcUI.Fit(ArcUI.Txt(card.transform, title, 30, ArcUI.Display, Ink, noted ? TextAnchor.LowerLeft : TextAnchor.MiddleLeft, tx, 58, w - tx - 16, noted ? (h - 64) * 0.42f : h - 68), 16);
            if (noted) ArcUI.Fit(ArcUI.Txt(card.transform, note, 20, ArcUI.Body, InkSoft, TextAnchor.UpperLeft, tx, 62 + (h - 64) * 0.42f, w - tx - 16, (h - 64) * 0.58f - 8), 13);
            return card;
        }

        /// <summary>A photo with a white border and a caption, a little tilted.</summary>
        public static RectTransform Polaroid(Transform parent, Sprite pic, string caption, float x, float y, float w, float h, float tilt = -3f, Color? bg = null)
        {
            ArcUI.Shadow(parent, x, y, w, h, 0.22f, 14);
            var p = ArcUI.Panel(parent, Color.white, x, y, w, h, SidUI.Round, "Photo");
            var inner = ArcUI.Panel(p.transform, bg ?? SidUI.Hex("#2E3B4E"), 14, 14, w - 28, h - 80, SidUI.Round, "Picture");
            if (pic) ArcUI.Img(inner.transform, pic, Color.white, 14, 10, w - 56, h - 100);
            if (!string.IsNullOrEmpty(caption)) ArcUI.Fit(ArcUI.Txt(p.transform, caption, 24, SidUI.Hand ?? ArcUI.Bold, Ink, TextAnchor.MiddleCenter, 10, h - 64, w - 20, 54), 12);
            p.rectTransform.localEulerAngles = new Vector3(0, 0, tilt);
            return p.rectTransform;
        }

        /// <summary>A role chip: the role's emoji, its name and the player's name.</summary>
        public static void RoleChip(Transform parent, MysRole role, string who, float x, float y, float w, bool done = false, bool me = false)
        {
            var edge = ArcUI.Panel(parent, MysRoles.Tint(role), x, y, w, 56, SidUI.Pill, "Chip " + role);
            var p = ArcUI.Panel(edge.transform, me ? MysRoles.Soft(role) : Color.white, 3, 3, w - 6, 50, SidUI.Pill, "Chip face");
            ArcUI.Emoji(p.transform, MysRoles.Emoji(role), 28, 25, 32);
            ArcUI.Fit(ArcUI.Txt(p.transform, MysRoles.Name(role) + (string.IsNullOrEmpty(who) ? "" : " · " + who), 22, ArcUI.Heavy, Ink, TextAnchor.MiddleLeft, 52, 0, w - 110, 50), 12);
            if (done) { var c = ArcUI.Panel(p.transform, Good, w - 50, 7, 36, 36, SidUI.Circle, "Done"); ArcUI.Icon(c.transform, "check", Color.white, 18, 18, 22); }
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

        /// <summary>A straight line between two points of a parent (design px from its top-left): string on the case
        /// board, the pen circling a detail.</summary>
        public static Image Rope(Transform parent, Vector2 a, Vector2 b, Color c, float thick = 5)
        {
            var d = b - a;
            var l = ArcUI.Panel(parent, c, 0, 0, d.magnitude, thick, SidUI.Pill, "String");
            var r = l.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 0.5f);
            r.anchoredPosition = new Vector2(a.x, -a.y); r.sizeDelta = new Vector2(d.magnitude, thick);
            r.localEulerAngles = new Vector3(0, 0, -Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            return l;
        }

        /// <summary>Turn a card over: it closes to an edge, <paramref name="swap"/> changes its face, it opens again.</summary>
        public static void Flip(RectTransform card, Action swap, float delay = 0, Action done = null)
        {
            MysAnim.Run(card, 0.16f, k => card.localScale = new Vector3(1 - k, 1, 1), () =>
            {
                try { swap?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
                SidAudio.Play("paper", 0.45f, true);
                MysAnim.Run(card, 0.24f, k => card.localScale = new Vector3(Mathf.Max(0.02f, MysAnim.Back(k)), 1, 1), () => { card.localScale = Vector3.one; done?.Invoke(); });
            }, delay);
        }

        /// <summary>A pulsing ring to click in a scene (the Observer's close looks).  Calls back once, then shows a tick.</summary>
        public static Button Hotspot(Transform parent, float cx, float cy, float size, Action onFound)
        {
            var hold = ArcUI.Box(parent, "Hotspot", 0, 0, size, size); hold.CC(cx, cy, size, size);
            var glow = ArcUI.Img(hold, SidArcadeArt.Glow(), ArcUI.A(Gold, 0.55f), -size * 0.25f, -size * 0.25f, size * 1.5f, size * 1.5f); ArcFx.Pulse(glow, 0.12f, 3f);
            var ring = ArcUI.Img(hold, SidUI.Ring, Color.white, 0, 0, size, size); ArcFx.Pulse(ring, 0.07f, 3f);
            var lens = ArcUI.Emoji(hold, "magnifier", size / 2, size / 2, size * 0.5f);
            bool found = false; Button b = null;
            b = ArcUI.Hit(hold, () =>
            {
                if (found) return;
                found = true;
                UnityEngine.Object.Destroy(glow.gameObject); UnityEngine.Object.Destroy(lens.gameObject);
                ring.color = Good;
                var f = ring.GetComponent<ArcFx>(); if (f) f.pulse = 0;
                var tick = ArcUI.Panel(hold, Good, 0, 0, size * 0.5f, size * 0.5f, SidUI.Circle, "Found"); tick.rectTransform.CC(size / 2, size / 2, size * 0.5f, size * 0.5f);
                ArcUI.Icon(tick.transform, "check", Color.white, size * 0.25f, size * 0.25f, size * 0.3f);
                ArcFx.Pop(tick, 0.3f);
                Sparkle(parent, cx, cy, 8);
                SidAudio.Play("chime_soft", 0.5f, true);
                onFound?.Invoke();
            }, 0, 0, size, size, "Hotspot hit");
            b.gameObject.AddComponent<SidHover>();
            return b;
        }
    }

    /// <summary>The Observer's magnifying glass: it follows the pointer over a picture, and the things to find only show
    /// (their sparkle fading in) when the glass comes near them, so the picture has to be searched.  Nobody gets stuck:
    /// after a few seconds without a find, the next one starts to glimmer on its own.</summary>
    public sealed class MysLens : MonoBehaviour
    {
        const float Near = 80, Far = 210, HintAfter = 6f;
        /// <summary>Where the glass is held, in the picture's own design pixels (the walk-through audit; null: the pointer).</summary>
        public static Vector2? Held;
        RectTransform area, lens; RectTransform[] spots; CanvasGroup[] groups; bool[] found; float idle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Held = null; }

        public static MysLens On(RectTransform area, Button[] hits)
        {
            var l = area.gameObject.AddComponent<MysLens>();
            l.area = area;
            l.spots = new RectTransform[hits.Length]; l.groups = new CanvasGroup[hits.Length]; l.found = new bool[hits.Length];
            for (int i = 0; i < hits.Length; i++)
            {
                if (!hits[i]) { l.found[i] = true; continue; }
                l.spots[i] = (RectTransform)hits[i].transform.parent;
                l.groups[i] = l.spots[i].gameObject.AddComponent<CanvasGroup>(); l.groups[i].alpha = 0;
            }
            const float S = 210;
            l.lens = ArcUI.Box(area, "Magnifying glass", 0, 0, S, S); l.lens.pivot = new Vector2(0.5f, 0.5f);
            var cg = l.lens.gameObject.AddComponent<CanvasGroup>(); cg.blocksRaycasts = false; cg.interactable = false;
            var handle = ArcUI.Panel(l.lens, SidMysteryArt.Wood, 0, 0, 30, 110, SidUI.Pill, "Handle"); handle.rectTransform.CC(S / 2 + 106, S / 2 + 106, 30, 110); handle.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
            ArcUI.Img(l.lens, SidUI.Ring, SidMysteryArt.BrassDark, -3, -3, S + 6, S + 6);
            ArcUI.Img(l.lens, SidUI.Ring, SidMysteryArt.BrassLight, 3, 3, S - 6, S - 6);
            ArcUI.Panel(l.lens, ArcUI.A(Color.white, 0.14f), 10, 10, S - 20, S - 20, SidUI.Circle, "Glass");
            var shine = ArcUI.Panel(l.lens, ArcUI.A(Color.white, 0.5f), 44, 38, 46, 18, SidUI.Pill, "Shine"); shine.rectTransform.localEulerAngles = new Vector3(0, 0, 30);
            l.lens.gameObject.SetActive(false);
            return l;
        }

        /// <summary>One was found: it stays in view, and the wait for a hint starts again.</summary>
        public void Found(int i) { if (i >= 0 && i < found.Length) found[i] = true; idle = 0; }

        void Update()
        {
            Vector2 at;
            if (Held.HasValue) at = Held.Value;
            else
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(area, Input.mousePosition, null, out var local);
                var r = area.rect; at = new Vector2(local.x - r.xMin, r.yMax - local.y);
            }
            bool inside = at.x >= 0 && at.y >= 0 && at.x <= area.rect.width && at.y <= area.rect.height;
            if (lens.gameObject.activeSelf != inside) lens.gameObject.SetActive(inside);
            if (inside) { lens.anchoredPosition = new Vector2(at.x, -at.y); lens.SetAsLastSibling(); }
            idle += Time.unscaledDeltaTime;
            bool hinted = false;
            for (int i = 0; i < spots.Length; i++)
            {
                if (!groups[i]) continue;
                float a = 1;
                if (!found[i])
                {
                    var p = spots[i].anchoredPosition;
                    float d = Vector2.Distance(at, new Vector2(p.x, -p.y));
                    a = inside ? Mathf.Clamp01((Far - d) / (Far - Near)) : 0;
                    if (!hinted && idle > HintAfter) { hinted = true; a = Mathf.Max(a, 0.4f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f)); }
                }
                groups[i].alpha = Mathf.MoveTowards(groups[i].alpha, a, Time.unscaledDeltaTime * 5f);
            }
        }
    }
}
