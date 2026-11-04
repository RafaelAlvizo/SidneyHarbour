using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>One arcade minigame running on a machine's screen.  The machine owns the frame around it (All games,
    /// the title, Exit); the game builds itself into <see cref="Stage"/>, a fixed 1840 x 900 design-pixel area that is
    /// scaled to the window, and is ticked every frame with unscaled time.</summary>
    public abstract class ArcGame
    {
        public const float W = 1840, H = 900;
        public SidArcadeMachine Host;
        public RectTransform Stage;
        public ArcadeEntry Entry;
        bool completed;

        /// <summary>Overlays (dialogs, results, pause) on top of the game, newest last.</summary>
        protected readonly List<GameObject> overlays = new List<GameObject>();

        public abstract void Build();
        public virtual void Tick(float dt) { }
        /// <summary>Esc while this game is up.  True when the game used it (closed a dialog, paused); false sends the
        /// player back to the game list.</summary>
        public virtual bool Escape() => CloseTopOverlay();
        public virtual void Dispose() { }

        /// <summary>A step of progress (a difference found, a pair matched...).</summary>
        protected void Progress(int steps = 1) { if (steps > 0) Host?.OnProgress(Entry, steps); }
        /// <summary>The game was finished (once per launch, like the web host's notifyComplete).</summary>
        protected void Complete()
        {
            if (completed) return;
            completed = true;
            Host?.OnComplete(Entry);
        }
        public bool IsCompleted => completed;
        protected void BackToMenu() => Host?.ShowMenu();

        readonly HashSet<GameObject> sticky = new HashSet<GameObject>();
        /// <summary>Tracks an overlay so Esc closes it; a <paramref name="closable"/> = false one (a result card) stays,
        /// and Esc then goes back to the game list instead.</summary>
        protected GameObject Push(GameObject overlay, bool closable = true) { if (overlay) { overlays.Add(overlay); if (!closable) sticky.Add(overlay); } return overlay; }
        protected bool CloseTopOverlay()
        {
            overlays.RemoveAll(o => !o);
            if (overlays.Count == 0) return false;
            var top = overlays[overlays.Count - 1];
            if (sticky.Contains(top)) return false;
            overlays.RemoveAt(overlays.Count - 1);
            UnityEngine.Object.Destroy(top);
            return true;
        }
        protected void CloseOverlays() { foreach (var o in overlays) if (o) UnityEngine.Object.Destroy(o); overlays.Clear(); }
        protected bool HasOverlay { get { overlays.RemoveAll(o => !o); return overlays.Count > 0; } }

        protected static void Sfx(string name, float vol = 0.7f) => SidAudio.Play(name, vol, true);
        protected void Later(float seconds, Action a) => Host?.Later(seconds, a);

        /// <summary>Clears the stage for a new screen of this game.</summary>
        protected void ClearStage() { CloseOverlays(); SidUI.Clear(Stage); }

        /// <summary>The cosy backdrop most games sit on: warm paper with a faint stitched pattern.</summary>
        protected void Backdrop(Color? top = null, Color? bottom = null)
        {
            var bg = ArcUI.Img(Stage, SidArcadeArt.Gradient(top ?? SidUI.Hex("#FFF9EE"), bottom ?? SidUI.Hex("#F3E3C8"), "paper" + (top.HasValue ? ColorUtility.ToHtmlStringRGB(top.Value) : "") + (bottom.HasValue ? ColorUtility.ToHtmlStringRGB(bottom.Value) : "")), Color.white, 0, 0, W, H, false);
            bg.name = "Backdrop"; bg.raycastTarget = true;
        }

        // ---- automated checks (SidArcadeAudit) ----
        /// <summary>Plays the game a little on its own: a few correct moves, or a whole round.  The audit uses it to show
        /// the game reaching its finish without a person at the keyboard.  Returns a note on what it did.</summary>
        public virtual string AutoPlay() => "no auto-play";
    }

    /// <summary>A game on the arcade list.</summary>
    public sealed class ArcadeEntry
    {
        public string id, title, blurb, skill, how;
        public Color color;
        public Func<ArcGame> make;
        public bool available = true;
        public Action<RectTransform, float, float> cover;     // draws the cover art into a w x h box
    }
}
