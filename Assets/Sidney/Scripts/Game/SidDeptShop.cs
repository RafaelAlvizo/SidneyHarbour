using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The department store's shop window: one full-screen online-storefront page, reused by all five sections.
    /// <see cref="Open"/> builds it for one section (<see cref="SidDeptCatalog"/>): a top bar with the store's name, the breadcrumb
    /// and the round close button; the section's banner (its cloud sign, name and tagline); a toolbar with the item count; the
    /// product grid (a card per catalog item, or "No items available yet" while the catalog is empty); a footer with a big Close
    /// button.  It goes on the window stack (<see cref="SidWindows.Push"/>), so the game is in Window mode while it is open: the
    /// character stands still, the camera and the HUD rest, the cursor is free; Esc, the cross or Close shut it and the stack gives
    /// the controls back where the player stood.</summary>
    public sealed class SidDeptShop : MonoBehaviour
    {
        public static SidDeptShop Current { get; private set; }
        public static bool IsOpen => Current && Current.root;
        /// <summary>Raised when a product card is clicked (the buying gameplay to come hooks in here).</summary>
        public static event Action<SidDeptSection, SidDeptItem> ItemChosen;

        public SidDeptSection Section { get; private set; }
        GameObject root;
        Button closeButton, crossButton;
        Text titleText, countText, emptyText;
        RectTransform grid;
        bool closing;

        // the page's own palette on top of SidUI's (cream paper, warm ink)
        static readonly Color Bar = SidUI.Hex("#FFFDF8"), Line = SidUI.Hex("#EADCC6"), Field = SidUI.Hex("#F6ECDC");

        /// <summary>Open the shop of one section (null if the section is unknown or a shop is already open).</summary>
        public static SidDeptShop Open(string sectionId)
        {
            var s = SidDeptCatalog.Get(sectionId);
            if (s == null || IsOpen || !SidGame.I) return null;
            var bg = SidUI.Panel(SidUI.RootRT, SidUI.Paper, null, "Department store shop " + s.id); bg.sprite = null; bg.raycastTarget = true;
            var rt = ((RectTransform)bg.transform).Fill(); rt.SetAsLastSibling();
            var shop = bg.gameObject.AddComponent<SidDeptShop>();
            shop.root = bg.gameObject; shop.Section = s; Current = shop;
            shop.Build(rt);
            SidWindows.Push(bg.gameObject, shop.OnClosed);
            SidAudio.Play("ui_open", 0.5f, true);
            return shop;
        }

        /// <summary>Close the open shop (the same as its Close button).</summary>
        public static void CloseCurrent() { if (IsOpen) Current.Close(); }

        public void Close()
        {
            if (closing || !root) return;
            if (SidWindows.IsTracked(root)) SidWindows.CloseTop();      // the stack runs OnClosed, destroys the page and gives control back
            else { OnClosed(); Destroy(root); }
        }

        void OnClosed()
        {
            closing = true;
            if (Current == this) Current = null;
            SidAudio.Play("pop", 0.35f, true);
        }

        void OnDestroy() { if (Current == this) Current = null; }

        // ------------------------------------------------------------------ the page
        void Build(RectTransform page)
        {
            var s = Section;
            // ---- top bar: the store, the breadcrumb, the cross
            var bar = SidUI.Panel(page, Bar, null, "Top bar"); bar.sprite = null;
            ((RectTransform)bar.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -108), Vector2.zero);
            var line = SidUI.Panel(bar.transform, Line, null, "Rule"); line.sprite = null; ((RectTransform)line.transform).Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 3));
            var badge = SidUI.Panel(bar.transform, SidUI.Hex("#D9783F"), SidUI.Circle, "Store badge");
            ((RectTransform)badge.transform).At(new Vector2(0, 0.5f), new Vector2(56, 0), new Vector2(68, 68));      // At: the pivot is the anchor (the left edge)
            var bagIcon = SidUI.Label(badge.transform, "SH", 26, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter); bagIcon.rectTransform.Fill();
            SidUI.Label(bar.transform, "Sidney Harbour", 20, SidUI.Bold, SidUI.InkSoft, TextAnchor.LowerLeft, "Store name small").rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 1), new Vector2(142, 0), new Vector2(560, -14));
            SidUI.Label(bar.transform, "Department Store", 34, SidUI.Heavy, SidUI.Ink, TextAnchor.UpperLeft, "Store name").rectTransform.Place(Vector2.zero, new Vector2(0, 0.5f), new Vector2(142, 8), new Vector2(560, 4));
            var crumb = SidUI.Label(bar.transform, "Department Store  ›  <b>" + s.name + "</b>", 24, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter, "Breadcrumb");
            crumb.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 1), new Vector2(-420, 0), new Vector2(420, 0));
            crossButton = SidUI.CloseButton(bar.transform, Close, 64); crossButton.name = "Button Close (cross)";
            ((RectTransform)crossButton.transform).At(new Vector2(1, 0.5f), new Vector2(-62, 0), new Vector2(64, 64));

            // ---- the section's banner: its cloud sign, name and tagline
            var hero = SidUI.Panel(page, s.color, SidUI.RoundLg, "Section banner", true);
            var hr = ((RectTransform)hero.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(64, -366), new Vector2(-64, -136));
            float signW = 300;
            var signTex = Resources.Load<Texture2D>(s.sign);
            if (signTex)
            {
                var ri = SidUI.New("Section sign", hr).gameObject.AddComponent<RawImage>(); ri.texture = signTex; ri.raycastTarget = false;
                float h = 196, w = h * signTex.width / Mathf.Max(1f, signTex.height); signW = w;
                ri.rectTransform.At(new Vector2(0, 0.5f), new Vector2(36, 0), new Vector2(w, h));
            }
            titleText = SidUI.Label(hr, s.name, 66, SidUI.Heavy, Color.white, TextAnchor.LowerLeft, "Section name");
            titleText.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(signW + 76, -6), new Vector2(-40, -20));
            titleText.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.18f);
            var tag = SidUI.Label(hr, s.tagline, 28, SidUI.Bold, new Color(1, 1, 1, 0.92f), TextAnchor.UpperLeft, "Tagline");
            tag.rectTransform.Place(Vector2.zero, new Vector2(1, 0.5f), new Vector2(signW + 78, 20), new Vector2(-40, -8));

            // ---- toolbar: the number of items, the sort order
            countText = SidUI.Label(page, "", 26, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleLeft, "Item count");
            countText.rectTransform.Place(new Vector2(0, 1), new Vector2(0.5f, 1), new Vector2(72, -440), new Vector2(0, -384));
            var sort = SidUI.Panel(page, Field, SidUI.Pill, "Sort");
            ((RectTransform)sort.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-380, -438), new Vector2(-64, -386));
            SidUI.Label(sort.transform, "Sort by:  <b>Featured</b>", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter).rectTransform.Fill();

            // ---- the product grid (a scrolling area of cards)
            var area = SidUI.Panel(page, Bar, SidUI.RoundLg, "Product area");
            var ar = ((RectTransform)area.transform).Place(Vector2.zero, Vector2.one, new Vector2(64, 132), new Vector2(-64, -456));
            var view = SidUI.Scroll(ar, out grid); view.Fill(24); view.name = "Product grid view";
            grid.name = "Product grid";
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>(); gl.cellSize = new Vector2(300, 372); gl.spacing = new Vector2(28, 28);
            gl.padding = new RectOffset(8, 8, 8, 8); gl.constraint = GridLayoutGroup.Constraint.Flexible; gl.childAlignment = TextAnchor.UpperLeft;
            SidUI.Fit(grid);

            // ---- footer: Esc and the Close button
            var hint = SidUI.KeyHint(page, "Esc", "Close the shop", 22);
            hint.At(new Vector2(0, 0), new Vector2(240, 66), new Vector2(360, 48));
            closeButton = SidUI.Button(page, "Close", Close, SidUI.Style.Primary, 30, 300, 76);
            closeButton.name = "Button Close";
            ((RectTransform)closeButton.transform).At(new Vector2(1, 0), new Vector2(-214, 66), new Vector2(300, 76));

            Fill(ar);
        }

        /// <summary>The cards, or the empty catalog's note.</summary>
        void Fill(RectTransform area)
        {
            var s = Section;
            SidUI.Clear(grid);
            int n = s.items.Count;
            countText.text = n == 0 ? "0 items" : n == 1 ? "1 item" : n + " items";
            foreach (var item in s.items) Card(item);
            if (n > 0) return;
            var empty = SidUI.New("Empty catalog", area); empty.Fill(24);
            var iconTex = Resources.Load<Texture2D>(s.icon);
            if (iconTex)
            {
                var disc = SidUI.Panel(empty, new Color(s.color.r, s.color.g, s.color.b, 0.16f), SidUI.Circle, "Icon disc");
                ((RectTransform)disc.transform).At(new Vector2(0.5f, 0.5f), new Vector2(0, 110), new Vector2(170, 170));
                var ri = SidUI.New("Icon", disc.transform).gameObject.AddComponent<RawImage>(); ri.texture = iconTex; ri.color = s.color; ri.raycastTarget = false;
                ri.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110, 110));
            }
            emptyText = SidUI.Label(empty, "No items available yet", 46, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleCenter, "Empty message");
            emptyText.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, -30), new Vector2(1100, 70));
            var sub = SidUI.Label(empty, "New " + s.name + " products are on their way. Check back soon!", 26, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter, "Empty note");
            sub.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, -90), new Vector2(1100, 50));
        }

        /// <summary>A product card: its picture (or the section's icon), name, price; a click raises <see cref="ItemChosen"/>.</summary>
        void Card(SidDeptItem item)
        {
            var s = Section;
            var b = SidUI.Button(grid, "", () => ItemChosen?.Invoke(s, item), SidUI.Style.Tile, 22, 300, 372);
            b.name = "Item " + item.id;
            var face = b.targetGraphic.transform;
            var pic = SidUI.Panel(face, Field, SidUI.RoundLg, "Picture"); ((RectTransform)pic.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -232), new Vector2(-16, -16));
            var tex = !string.IsNullOrEmpty(item.icon) ? Resources.Load<Texture2D>(item.icon) : null;
            var ri = SidUI.New("Image", pic.transform).gameObject.AddComponent<RawImage>(); ri.raycastTarget = false;
            if (tex) { ri.texture = tex; ri.rectTransform.Fill(10); }
            else { ri.texture = Resources.Load<Texture2D>(s.icon); ri.color = new Color(s.color.r, s.color.g, s.color.b, 0.55f); ri.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110, 110)); }
            SidUI.Label(face, item.name ?? item.id, 26, SidUI.Heavy, SidUI.Ink, TextAnchor.UpperLeft, "Name").rectTransform.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(20, 54), new Vector2(-16, 132));
            SidUI.Label(face, item.price > 0 ? item.price + " coins" : "", 24, SidUI.Heavy, SidUI.Hex("#C98A1E"), TextAnchor.MiddleLeft, "Price").rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(20, 14), new Vector2(-16, 52));
        }

        // ---- automated checks (SidDeptStoreAudit) ----
        internal Button CloseButton => closeButton;
        internal Button CrossButton => crossButton;
        internal string TitleShown => titleText ? titleText.text : null;
        internal string EmptyShown => emptyText && emptyText.isActiveAndEnabled ? emptyText.text : null;
        internal int CardCount => grid ? grid.childCount : 0;
        internal GameObject Root => root;
    }
}
