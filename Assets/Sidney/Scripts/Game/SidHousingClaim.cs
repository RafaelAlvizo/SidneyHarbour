using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The window you get at a free plot: the camera frames the lot, a see-through preview of the
    /// house stands exactly where it would be built, and a card at the side offers the cottages that fit,
    /// with Build here (or Move here, when you already have a house) and Cancel.  It goes on the SidWindows
    /// stack, so Esc, Cancel and anything else that closes windows all put everything back; only Build keeps
    /// the house (SidHousing.Build plays the rest).</summary>
    public class SidHousingClaim : MonoBehaviour
    {
        public static SidHousingClaim Current;
        public static bool IsOpen => Current;
        SidHousing hs; SidHousePlot plot; SidHousePlotView view;
        readonly List<SidHouseType> options = new List<SidHouseType>();
        int sel; GameObject ghost; bool confirmed;
        RectTransform list; Text info, wallet; Button build;

        public static void Open(SidHousing hs, SidHousePlot plot)
        {
            if (Current || !SidGame.I || !hs.IsFree(plot.id)) return;
            var opts = hs.TypesFor(plot);
            if (hs.Online && hs.Owned != null) opts.RemoveAll(t => t.id != hs.Owned.type);     // your own house comes to town as it is
            if (opts.Count == 0) return;
            if (hs.Owned == null) opts.Sort((a, b) => a.price.CompareTo(b.price));
            SidGame.I.SetMode(SidGame.GameMode.Window);
            var root = SidUI.New("Choose a house", SidUI.RootRT); root.Fill();
            var c = root.gameObject.AddComponent<SidHousingClaim>();
            Current = c;
            c.hs = hs; c.plot = plot; c.options.AddRange(opts);
            // start on the house you already have (moving), else the first that fits
            var own = hs.Owned; int i = own != null ? c.options.FindIndex(t => t.id == own.type) : -1;
            c.sel = Mathf.Max(0, i);
            c.view = hs.View(plot); if (c.view) c.view.selected = true;
            c.Build();
            c.Select(c.sel);
            hs.FramePlot(plot);
            SidWindows.Track(root.gameObject);
            SidAudio.Play("ui_open", 0.5f, true);
        }
        /// <summary>Close without building (a new game starting, a test taking over).</summary>
        public void Abort() { if (this && gameObject) SidWindows.CloseTop(); }

        void Build()
        {
            var s = SidSave.State; var own = hs.Owned;
            var from = own != null ? hs.Plot(own.plotId) : null;
            var card = SidUI.Panel(transform, SidUI.Paper, SidUI.RoundLg, "Card", true);
            var cr = ((RectTransform)card.transform).At(new Vector2(1, 0.5f), new Vector2(-44, 0), new Vector2(600, 900));
            var fit = card.gameObject.AddComponent<SidScreenFit>(); fit.designSize = new Vector2(600, 900); fit.Refresh();
            var col = SidUI.VStack(cr, 12, 34); col.Fill();
            bool visiting = hs.Online && own != null;
            Line(col, visiting ? "Your lot in this town" : own != null ? "Move house" : "Choose your home", 18, SidUI.Heavy, SidUI.Sage, 24);
            Line(col, plot.label, 42, SidUI.Title, SidUI.Ink, 54);
            Line(col, plot.blurb, 22, SidUI.Body, SidUI.InkSoft, -1);
            Line(col, visiting ? "Your house" : "Choose your house", 26, SidUI.Heavy, SidUI.Ink, 40);
            list = SidUI.VStack(col, 10);
            info = Line(col, visiting
                ? "Your house and everything in it will stand here while you're in this town. Your home in your own town stays where it is."
                : hs.Online ? "This becomes your home, here and in your own town. Next time you join a town you'll choose a lot there."
                : own != null
                ? "You'll move from " + (from != null ? from.label : "your house") + ". Your furniture and paint come too, and the old lot goes back on the market."
                : hs.Neighborhood ? "This will be your permanent home for this adventure. When you confirm, your neighbours will move into the remaining lots. Cancel to keep exploring."
                : "This becomes your home: it's on your map, and it's where you'll head back to.", 20, SidUI.Body, SidUI.InkSoft, -1);
            var spacer = SidUI.New("Spacer", col); spacer.Flex(1, 1);
            wallet = Line(col, "", 20, SidUI.Bold, SidUI.InkSoft, 28);
            var row = SidUI.HStack(col, 14, 0, TextAnchor.MiddleRight); row.Size(0, 66);
            SidUI.Button(row, "Cancel", SidWindows.CloseTop, SidUI.Style.Secondary, 24, 170, 62);
            build = SidUI.Button(row, "Build here", Confirm, SidUI.Style.Primary, 24, 330, 62);
        }

        static Text Line(Transform parent, string text, int size, Font font, Color color, float height)
        {
            var t = SidUI.Label(parent, text, size, font, color, TextAnchor.UpperLeft);
            t.rectTransform.Size(0, height > 0 ? height : SidUI.TextHeight(t, 532) + 6);
            return t;
        }

        void Tiles()
        {
            SidUI.Clear(list);
            for (int i = 0; i < options.Count; i++)
            {
                var t = options[i]; int k = i; bool on = i == sel;
                var b = SidUI.Button(list, "", () => Select(k), SidUI.Style.Tile, 22, 0, 112);
                var br = (RectTransform)b.transform;
                if (on)
                {
                    var face = b.targetGraphic.gameObject;
                    var o = face.GetComponent<Outline>(); if (!o) o = face.AddComponent<Outline>();
                    o.effectColor = SidUI.Sage; o.effectDistance = new Vector2(3, -3);
                }
                var sw = SidUI.Icon(br, SidUI.Circle, t.swatch, 58); ((RectTransform)sw.transform).At(new Vector2(0, 0.5f), new Vector2(22, 2), new Vector2(58, 58));
                sw.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.15f);
                var name = SidUI.Label(br, t.label, 25, SidUI.Heavy, SidUI.Ink, TextAnchor.LowerLeft); ((RectTransform)name.transform).Place(new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(98, 0), new Vector2(-150, -12));
                var desc = SidUI.Label(br, t.desc + "  ·  " + t.dims, 19, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft); ((RectTransform)desc.transform).Place(new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(98, 8), new Vector2(-24, -2));
                br.Size(0, Mathf.Max(112, 2 * (SidUI.TextHeight(desc, 410) + 10)));
                int cost = hs.CostFor(t, plot);
                var tag = SidUI.Panel(br, cost == 0 ? SidUI.Sage : SidSave.State.coins >= cost ? SidUI.Gold : SidUI.Hex("#C9B8A6"), SidUI.Pill, "Price");
                ((RectTransform)tag.transform).At(new Vector2(1, 1), new Vector2(-16, -14), new Vector2(124, 38));
                var tt = SidUI.Label(tag.transform, cost == 0 ? "Free" : (hs.Owned != null ? "+" : "") + cost.ToString("N0"), 19, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter); ((RectTransform)tt.transform).Fill();
            }
        }

        void Select(int i)
        {
            sel = Mathf.Clamp(i, 0, options.Count - 1);
            var t = options[sel];
            if (ghost) Destroy(ghost);
            ghost = hs.MakeGhost(plot, t);
            Tiles();
            int cost = hs.CostFor(t, plot), coins = SidSave.State.coins;
            bool afford = coins >= cost, moving = hs.Owned != null, visiting = moving && hs.Online;
            SidUI.SetLabel(build, !afford ? "Need " + (cost - coins).ToString("N0") + " more coins"
                : visiting ? "Choose this lot  ·  free"
                : moving ? "Move here" + (cost > 0 ? "  ·  " + cost.ToString("N0") : "  ·  free")
                : "Confirm home  ·  " + (cost > 0 ? cost.ToString("N0") : "free"));
            build.interactable = afford;
            wallet.text = visiting ? "Free: your house comes along with everything in it"
                : "You have " + coins.ToString("N0") + " coins" + (moving ? (cost > 0 ? "  ·  you only pay the difference" : "")
                : "  ·  the town's welcome deed covers your first cottage");
            wallet.rectTransform.Size(0, SidUI.TextHeight(wallet, 532) + 6);
            var column = (RectTransform)wallet.transform.parent;
            LayoutRebuilder.ForceRebuildLayoutImmediate(column);
            var fit = column.parent.GetComponent<SidScreenFit>();
            fit.designSize = new Vector2(600, Mathf.Max(900, LayoutUtility.GetPreferredHeight(column)));
            fit.Refresh();
        }

        void Confirm()
        {
            var t = options[sel]; int cost = hs.CostFor(t, plot);
            if (!hs.IsFree(plot.id)) { SidWindows.CloseTop(); return; }
            if (SidSave.State.coins < cost) { SidAudio.Play("ui_error", 0.5f, true); return; }
            confirmed = true;
            var g = ghost; ghost = null;
            if (view) view.selected = false;
            SidWindows.CloseTop();                 // back to Play for a moment; the build cutscene takes over at once
            hs.Build(plot, t, g, cost);
        }

        public bool TestConfirm()
        {
            if (!build || !build.interactable || !hs.IsFree(plot.id)) return false;
            Confirm(); return true;
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.LeftArrow)) { Select((sel + options.Count - 1) % options.Count); SidAudio.Click(); }
            if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.RightArrow)) { Select((sel + 1) % options.Count); SidAudio.Click(); }
            if ((Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) && build && build.interactable) Confirm();
        }

        void OnDestroy()
        {
            if (ghost) Destroy(ghost);
            if (view) view.selected = false;
            if (Current == this) Current = null;
            // cancelled: SidWindows put the game back in Play, which hands the camera back to the follow view
            if (!confirmed && SidCamera.I && SidCamera.I.mode == SidCamera.CamMode.Shot && SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play) SidCamera.I.mode = SidCamera.CamMode.Follow;
        }
    }
}
