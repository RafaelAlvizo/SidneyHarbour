using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>One household chore being played at the chore board.  The board owns the frame around it (back to the
    /// board, the title, the hint line with its progress meter, Exit); the chore builds its scene into <see cref="Stage"/>
    /// (a fixed W x H design-pixel area scaled to the window) and is ticked every frame with unscaled time.
    /// Chores were web minigames laid out in their own small coordinate space (e.g. 900 x 520, y down): <see cref="View"/>
    /// makes that space, fitted into the stage, so the original numbers carry over unchanged.</summary>
    public abstract class ChoreGame
    {
        public const float W = 1840, H = 850;
        public SidChoreBoard Host;
        public RectTransform Stage;
        public ChoreEntry Entry;
        bool completed;

        /// <summary>The chore's own coordinate space (x right, y down from the top-left), and its size.</summary>
        protected RectTransform Scene;
        protected float VW, VH;
        ArcPointer input;
        bool pressed;
        Vector2 lastMouse;

        protected readonly List<GameObject> overlays = new List<GameObject>();

        public abstract void Build();
        /// <summary>Every frame, after the pointer has been handled.</summary>
        protected virtual void Tick(float dt) { }
        /// <summary>The mouse went down on the scene (logical position).</summary>
        protected virtual void OnDown(Vector2 p) { }
        /// <summary>The mouse is held (every frame after the press; delta since last frame).</summary>
        protected virtual void OnHold(Vector2 p, Vector2 delta, float dt) { }
        /// <summary>The mouse was let go after a press on the scene.</summary>
        protected virtual void OnUp(Vector2 p) { }
        /// <summary>The mouse moved over the scene while not pressed.</summary>
        protected virtual void OnHover(Vector2 p) { }
        public virtual bool Escape() => CloseTopOverlay();
        public virtual void Dispose() { }

        /// <summary>True while the chore is doing something on its own (the washer running) that carries on if the
        /// player leaves; the board then offers "Leave it running" instead of "your progress won't be saved".</summary>
        public virtual bool KeepsRunning => false;
        /// <summary>Called when the player leaves while <see cref="KeepsRunning"/> (save what has to carry on).</summary>
        public virtual void LeaveRunning() { }
        /// <summary>The leave card's words while <see cref="KeepsRunning"/>.</summary>
        public virtual string LeaveNote => "The washer keeps going while you're away. Come back to the board to unload it.";

        public bool IsCompleted => completed;
        protected bool Pressed => pressed;
        /// <summary>The mouse in the chore's coordinates (may be outside the view).</summary>
        protected Vector2 Mouse => input ? Vector2.Scale(input.MouseUV(), new Vector2(VW, VH)) : Vector2.zero;
        protected bool MouseInside { get { var m = Mouse; return m.x >= 0 && m.y >= 0 && m.x <= VW && m.y <= VH; } }

        /// <summary>The board calls this every frame.</summary>
        public void Frame(float dt)
        {
            if (input)
            {
                var m = Mouse;
                if (pressed)
                {
                    if (!Input.GetMouseButton(0)) { pressed = false; OnUp(m); }
                    else OnHold(m, m - lastMouse, dt);
                }
                else if (m != lastMouse && MouseInside) OnHover(m);
                lastMouse = m;
            }
            Tick(dt);
        }

        /// <summary>Makes the chore's coordinate space (w x h, fitted into the stage, clipped, rounded paper frame)
        /// with an optional background picture covering it.  Pointer presses on it go to <see cref="OnDown"/>.</summary>
        protected RectTransform View(float w, float h, Sprite background = null, Color? fill = null)
        {
            VW = w; VH = h;
            var holder = ArcUI.Box(Stage, "Fit", 0, 0, W, H);
            var fit = ArcFit.Make(holder, new Vector2(w, h), "Scene frame", 10);
            // a soft shadow and a cream rim, so the scene sits on the page like the web stage did
            float rim = Mathf.Max(w, h) * 0.008f;
            var sh = SidUI.Panel(fit, new Color(0, 0, 0, 0.22f), SidUI.Soft, "Shadow"); sh.raycastTarget = false;
            sh.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(-rim * 3, -rim * 5), new Vector2(rim * 3, rim));
            var frame = SidUI.Panel(fit, SidUI.Hex("#FFF7E8"), SidUI.RoundLg, "Rim"); frame.raycastTarget = false;
            frame.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(-rim, -rim), new Vector2(rim, rim));
            var clip = SidUI.Panel(fit, fill ?? SidUI.Hex("#F3E6D2"), SidUI.RoundLg, "Scene");
            clip.rectTransform.Fill();
            clip.raycastTarget = true;
            clip.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            Scene = SidUI.New("Content", clip.transform).Fill();
            if (background) ArcUI.Cover(Scene, background, 0, 0, w, h).name = "Backdrop";
            input = ArcPointer.On(clip);
            input.down = uv => { if (!completed) { pressed = true; lastMouse = Vector2.Scale(uv, new Vector2(VW, VH)); OnDown(lastMouse); } };
            return Scene;
        }

        // ---------------------------------------------------------------- status line (the web game's progress row)
        protected void Hint(string text) => Host?.SetHint(text);
        protected void Step(string text) => Host?.SetStep(text);
        protected void Meter(float value) => Host?.SetMeter(value);
        protected void Badge(string text) => Host?.SetBadge(text);

        /// <summary>The chore was finished (once per launch, like the web runner's onComplete).</summary>
        protected void Complete()
        {
            if (completed) return;
            completed = true;
            pressed = false;
            Host?.OnComplete(Entry);
        }

        protected static void Sfx(string name, float vol = 0.7f) => SidAudio.Play(name, vol, true);
        protected void Later(float seconds, Action a) => Host?.Later(seconds, a);

        protected GameObject Push(GameObject overlay) { if (overlay) overlays.Add(overlay); return overlay; }
        protected bool CloseTopOverlay()
        {
            overlays.RemoveAll(o => !o);
            if (overlays.Count == 0) return false;
            var top = overlays[overlays.Count - 1];
            overlays.RemoveAt(overlays.Count - 1);
            UnityEngine.Object.Destroy(top);
            return true;
        }

        // ---------------------------------------------------------------- placement helpers in the chore's coordinates
        /// <summary>An image centred on (x, y), w x h, rotated <paramref name="deg"/> clockwise (CSS rotate).</summary>
        protected Image Pic(Transform parent, Sprite s, float x, float y, float w, float h, float deg = 0, Color? tint = null, bool aspect = false, string name = "Image")
        {
            var i = ArcUI.Img(parent, s, tint ?? Color.white, 0, 0, w, h, aspect);
            i.rectTransform.CC(x, y, w, h);
            if (deg != 0) i.rectTransform.localRotation = Quaternion.Euler(0, 0, -deg);
            i.name = name;
            return i;
        }
        /// <summary>An empty rect centred on (x, y), for grouping parts that move together.</summary>
        protected RectTransform Group(Transform parent, string name, float x, float y, float w = 1, float h = 1)
            => ArcUI.Box(parent, name, 0, 0, w, h).CC(x, y, w, h);
        protected static void Move(Component c, float x, float y) { var r = (RectTransform)c.transform; r.anchoredPosition = new Vector2(x, -y); }
        protected static void Turn(Component c, float deg) => c.transform.localRotation = Quaternion.Euler(0, 0, -deg);
        protected static Vector2 Pos(Component c) { var p = ((RectTransform)c.transform).anchoredPosition; return new Vector2(p.x, -p.y); }
        protected static Text Label(Transform parent, string text, int size, Color color, float x, float y, float w, float h, Font font = null, TextAnchor align = TextAnchor.MiddleCenter)
        {
            var t = ArcUI.Txt(parent, text, size, font ?? ArcUI.Heavy, color, align, 0, 0, w, h);
            t.rectTransform.CC(x, y, w, h);
            return t;
        }

        /// <summary>A floating message in the middle of the scene that fades away.</summary>
        protected void Pop(string text, Color c, float y = -1, float seconds = 1.6f)
        {
            float size = Mathf.Max(VW, VH) * 0.024f;
            float w = Mathf.Clamp(text.Length * size * 0.62f + size * 2, size * 8, VW * 0.9f), h = size * 2.4f;
            var p = ArcUI.Panel(Scene, c, 0, 0, w, h, SidUI.Pill, "Pop");
            p.rectTransform.CC(VW / 2, y < 0 ? VH * 0.14f : y, w, h);
            var sh = p.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.25f); sh.effectDistance = new Vector2(0, -size * 0.2f);
            ArcUI.Fit(ArcUI.Txt(p.transform, text, Mathf.RoundToInt(size), ArcUI.Heavy, Color.white, TextAnchor.MiddleCenter, size * 0.6f, 0, w - size * 1.2f, h), 8);
            ArcFx.Pop(p, 0.25f); ArcFx.Life(p, seconds, 0.35f);
        }

        /// <summary>Little white sparkles that pop around a point.</summary>
        protected void Sparkles(float x, float y, float spread, int count = 6, float size = 0)
        {
            if (size <= 0) size = Mathf.Max(VW, VH) * 0.022f;
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2 / count + UnityEngine.Random.value;
                var s = Pic(Scene, ChoreArt.Sparkle(), x + Mathf.Cos(a) * spread * UnityEngine.Random.Range(0.4f, 1f), y + Mathf.Sin(a) * spread * UnityEngine.Random.Range(0.4f, 1f), size, size, 0, new Color(1, 0.98f, 0.82f));
                ArcFx.Pop(s, 0.3f, i * 0.05f); ArcFx.Life(s, 0.9f + i * 0.05f, 0.4f).spin = 90;
            }
        }

        // ---- automated checks (SidChoreAudit) ----
        /// <summary>Plays the chore on its own to the end, the way a player would finish it (the audit uses this to
        /// check the board's complete flow).  Returns a note on what it did.</summary>
        public virtual string AutoPlay() => "no auto-play";
        public static float Rand(float a, float b) => UnityEngine.Random.Range(a, b);
        public static int RandInt(int a, int bInclusive) => UnityEngine.Random.Range(a, bInclusive + 1);
        public static void Shuffle<T>(IList<T> list) { for (int i = list.Count - 1; i > 0; i--) { int j = UnityEngine.Random.Range(0, i + 1); (list[i], list[j]) = (list[j], list[i]); } }
    }

    /// <summary>A chore on the board.</summary>
    public sealed class ChoreEntry
    {
        public string id, title, blurb, emoji, room;
        public string[] how;              // the short how-to on the start card
        public Color color;
        public Func<ChoreGame> make;
        /// <summary>Coins it pays when it is ticked off today's list (once a day; practice pays nothing).  SH-068.</summary>
        public int coins = SidEconomy.ChoreDefault;
    }
}
