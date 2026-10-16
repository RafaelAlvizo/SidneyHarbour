using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Shared frame for the minigames: full-screen paper backdrop, title bar, a
    /// results card with stars, and the bookkeeping for modes and music.</summary>
    public abstract class SidMini : MonoBehaviour
    {
        protected RectTransform root, stage;
        protected Text titleT, subT;
        protected bool running;
        public static SidMini Active;

        protected void Frame(string title, string sub, Color tint)
        {
            SidGame.I.SetMode(SidGame.GameMode.Minigame);
            Active = this;
            if (SidAudio.I) SidAudio.I.forcedTrack = "music_minigame";
            var bg = SidUI.Panel(SidUI.RootRT, new Color(0.1f, 0.09f, 0.08f, 0.6f), null, "Minigame " + title); bg.sprite = null;
            root = ((RectTransform)bg.transform).Fill();
            var card = SidUI.Panel(root, SidUI.Paper, SidUI.RoundLg, "Card", true);
            var cr = ((RectTransform)card.transform).Fill(40);
            var band = SidUI.Panel(cr, tint, SidUI.RoundLg, "Band"); ((RectTransform)band.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -110), Vector2.zero);
            titleT = SidUI.Label(band.transform, title, 50, SidUI.Title, Color.white, TextAnchor.MiddleLeft); ((RectTransform)titleT.transform).Place(Vector2.zero, Vector2.one, new Vector2(44, 0), new Vector2(-600, 0));
            subT = SidUI.Label(band.transform, sub, 24, SidUI.Bold, new Color(1, 1, 1, 0.9f), TextAnchor.MiddleRight); ((RectTransform)subT.transform).Place(Vector2.zero, Vector2.one, new Vector2(600, 0), new Vector2(-150, 0));
            var x = SidUI.Button(band.transform, "✕", Quit, SidUI.Style.Secondary, 26, 60, 60); ((RectTransform)x.transform).At(new Vector2(1, 0.5f), new Vector2(-28, 0), new Vector2(60, 60));
            stage = SidUI.New("Stage", cr); stage.Place(Vector2.zero, Vector2.one, new Vector2(40, 34), new Vector2(-40, -130));
            running = true;
        }

        public virtual void Quit() { Close(); }

        protected void Close()
        {
            running = false;
            if (root) Destroy(root.gameObject);
            if (SidAudio.I) SidAudio.I.forcedTrack = null;
            if (Active == this) Active = null;
            SidGame.I.SetMode(SidGame.GameMode.Play);
            Destroy(gameObject, 0.1f);
        }

        protected void Results(string headline, int stars, string details, string button = "Lovely!", Action after = null)
        {
            running = false;
            var dim = SidUI.Panel(root, new Color(0, 0, 0, 0.45f), null, "ResultsDim"); dim.sprite = null; ((RectTransform)dim.transform).Fill();
            var card = SidUI.Panel(dim.transform, SidUI.Cream, SidUI.RoundLg, "Results", true);
            var cr = ((RectTransform)card.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(720, 520));
            var h = SidUI.Label(cr, headline, 48, SidUI.Title, SidUI.Ink, TextAnchor.UpperCenter); ((RectTransform)h.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -110), new Vector2(-30, -36));
            var row = SidUI.HStack(cr, 16, 0, TextAnchor.MiddleCenter); row.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -220), new Vector2(0, -120));
            for (int i = 0; i < 3; i++)
            {
                var st = SidUI.Label(row, "★", 84, SidUI.Body, i < stars ? SidUI.Gold : new Color(0.8f, 0.76f, 0.7f), TextAnchor.MiddleCenter);
                ((RectTransform)st.transform).Size(90, 100);
            }
            var d = SidUI.Label(cr, details, 26, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperCenter); ((RectTransform)d.transform).Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(40, 110), new Vector2(-40, -240));
            var b = SidUI.Button(cr, button, () => { after?.Invoke(); Close(); }, SidUI.Style.Primary, 26, 260, 64);
            ((RectTransform)b.transform).At(new Vector2(0.5f, 0), new Vector2(0, 34), new Vector2(260, 64));
            SidAudio.Play(stars >= 2 ? "success" : "chime_soft", 0.8f);
        }

        protected static Sprite tri;
        public static Sprite Triangle()
        {
            if (tri) return tri;
            int S = 128; var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) px[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01((S - x - y) * 0.7f + 0.5f) * 255));
            t.SetPixels32(px); t.Apply();
            return tri = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
        }
    }

    // =====================================================================================

    public static class SidLinq
    {
        public static System.Collections.Generic.IEnumerable<R> Select2<T, R>(this System.Collections.Generic.IEnumerable<T> e, Func<T, R> f) { foreach (var x in e) yield return f(x); }
    }
}
