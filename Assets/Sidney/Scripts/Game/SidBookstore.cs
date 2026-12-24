using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The Sidney Bookstore on Beacon Avenue (store id "books"), Daniel's shop and the home of Thea Dueck's
    /// collection (SH-077; her books and their link were in the Library before).  The shop's shared fixed view
    /// (<see cref="SidStoreRoomView"/>) and:
    /// <list type="bullet">
    /// <item>her books on show on the two display tables (built by SidneyPolish.TheaDisplay), clicked on themselves: a
    /// click walks up to them and opens the author's own page of books (<see cref="TheaBooksUrl"/>) in the player's web
    /// browser.  While the pointer is on them a small card beside it says where a click leads;</item>
    /// <item>a sign on the end of the front table that says whose they are;</item>
    /// <item>the counter with the cash register, sideways at the front on the left, where her books are bought (<see cref="BuyTheaBooks"/>).</item>
    /// </list>
    /// There is nowhere to sit in the shop.  SidStore adds this to the Bookstore.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class SidBookstore : SidStoreRoomView
    {
        public static SidBookstore I;
        public const string StoreId = "books";

        // ---------------------------------------------------------------- the author's pages
        /// <summary>The author's page of books, and the same address as it is shown to the player.</summary>
        public const string TheaBooksUrl = "https://www.theadueck.com/books", TheaBooksSite = "theadueck.com/books";
        internal const string BookshopUrl = "https://bookspace.com/theadueck";
        internal const string AuthorUrl = "https://www.theadueck.com/";
        internal const string PuzzlesUrl = AuthorUrl + "crossword-puzzles";
        /// <summary>The author's name, as her own website writes it.</summary>
        public const string TheaName = "Thea Dueck";
        /// <summary>What the books are called when the pointer is on them, and the sign on their table.</summary>
        public const string TheaBooksLabel = TheaName + "'s books", TheaBooksVerb = "Visit", TheaSignText = TheaName + "'s collection";
        /// <summary>The checks put a stand-in here, so no browser opens while they run.</summary>
        public static System.Action<string> OpenLink;
        /// <summary>The last address opened from the shop and how many were (the checks).</summary>
        public static string LastLink; public static int LinksOpened;

        /// <summary>Thea's Books: the author's page opens in the player's web browser (the game keeps running behind it).</summary>
        public static void VisitTheaBooks() => Visit(TheaBooksUrl, TheaBooksLabel + " (" + TheaBooksSite + ")");
        internal static void BuyTheaBooks() => Visit(BookshopUrl, "Thea Dueck’s BookSpace shop");
        internal static void VisitAuthor() => Visit(AuthorUrl, "Thea Dueck’s website");
        internal static void VisitPuzzles() => Visit(PuzzlesUrl, "Thea Dueck’s crosswords");

        static void Visit(string url, string label)
        {
            SidAudio.Play("paper", 0.4f);
            LastLink = url; LinksOpened++;
            SidHUD.I?.Toast("Opening " + label + " in your web browser.", SidUI.Gold, 5);
            if (OpenLink != null) OpenLink(url);
            else if (!SidAccount.Automated) Application.OpenURL(url);
        }

        // ---------------------------------------------------------------- the books on the tables
        /// <summary>A display table's top, and how high the books on it reach (SidneyPolish.TheaDisplay).</summary>
        public const float TableTop = 0.765f, BooksTop = 1.5f;
        const string PointName = "Thea's Books", SignName = "Thea's Books sign";
        SidInteractable books;
        readonly List<Bounds> displays = new List<Bounds>();
        /// <summary>The books on each table (room space): what is pointed at and clicked.</summary>
        public IReadOnlyList<Bounds> Displays => displays;
        /// <summary>The interaction point of the author's books, between the two tables.</summary>
        public SidInteractable TheaBooks => books;
        internal static bool IsBooks(SidInteractable it) => it && it.kind == SidKind.Bookstore;

        public override string Hint => "Click to walk · Click the books on the tables to visit " + TheaBooksLabel + " online · Exit to leave";

        /// <summary>The tables with her books and the cash register, as boxes' corners in the world: Summer's dialogue box
        /// keeps clear of them (SidSlideTour).</summary>
        internal IEnumerable<Vector3[]> Showpieces
        {
            get
            {
                Furnish();
                var f = Frame; if (!f) yield break;
                foreach (var b in displays) yield return Corners(f, b);
                var counter = Room.Find("Counter"); var box = counter ? counter.GetComponent<BoxCollider>() : null;
                if (box) yield return Corners(counter, new Bounds(box.center + Vector3.up * .2f, box.size + Vector3.up * .4f));
            }
        }
        internal static Vector3[] Corners(Transform frame, Bounds b)
        {
            var c = new Vector3[8];
            for (int i = 0; i < 8; i++)
                c[i] = frame.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
            return c;
        }

        /// <summary>Once: the books' point and sign, from where the display tables stand.</summary>
        void Furnish()
        {
            if (books) return;
            var room = Room; var f = Frame;
            if (!room || !f) return;
            displays.Clear();
            var tables = room.Cast<Transform>().Where(t => t.name == "Table" && t.GetComponent<BoxCollider>())
                .Select(t => (at: f.InverseTransformPoint(t.position), size: t.GetComponent<BoxCollider>().size)).OrderBy(t => t.at.z).ToList();
            if (tables.Count == 0) return;
            foreach (var t in tables)
                displays.Add(new Bounds(new Vector3(t.at.x, (TableTop + BooksTop) / 2, t.at.z), new Vector3(t.size.x, BooksTop - TableTop, t.size.z)));
            var middle = tables.Aggregate(Vector3.zero, (sum, t) => sum + t.at) / tables.Count; middle.y = 1;
            // (made while switched off, so it is whole when it signs in)
            var go = new GameObject(PointName); go.SetActive(false);
            go.transform.SetParent(room, false); go.transform.SetPositionAndRotation(f.TransformPoint(middle), f.rotation);
            books = go.AddComponent<SidInteractable>();
            books.kind = SidKind.Bookstore; books.id = "thea"; books.label = TheaBooksLabel; books.verb = TheaBooksVerb; books.radius = 2.4f;
            go.SetActive(true);
            var front = tables[tables.Count - 1];
            BuildSign(room, f, new Vector3(front.at.x, 0.5f, front.at.z + front.size.z / 2));
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            I = this;
            SidGame.Handlers[SidKind.Bookstore] = Use;
            Furnish();
        }
        protected override void OnDisable()
        {
            base.OnDisable();
            if (holder) Destroy(holder.gameObject);
            if (I == this) I = null;
            if (SidGame.Handlers.TryGetValue(SidKind.Bookstore, out var h) && h == (System.Action<SidInteractable>)Use) SidGame.Handlers.Remove(SidKind.Bookstore);
        }
        static void Use(SidInteractable it) => VisitTheaBooks();

        protected override void OnPrepared(Transform room)
        {
            Furnish();
            if (books) AddPointed(books, displays.ToArray());
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            if (Active && SidCamera.I) SharpenSign(SidCamera.I.cam);
            PlacePreview();
        }

        // ---------------------------------------------------------------- the sign on the front table
        public static readonly Vector3 SignSize = new Vector3(0.96f, 0.42f, 0.04f);
        Transform sign; TextMesh signWords;
        /// <summary>The sign on the front table (a board with the inscription), once the room is there.</summary>
        public Transform Sign => sign;

        /// <summary>A cream board in a dark frame on the end of the front table that faces the door, the inscription on it.</summary>
        void BuildSign(Transform room, Transform f, Vector3 at)
        {
            var go = new GameObject(SignName);
            go.transform.SetParent(room, false);
            go.transform.SetPositionAndRotation(f.TransformPoint(at), f.rotation);
            var frame = new SidGardenMesh();
            frame.Box(new Vector3(0, 0, SignSize.z * 0.3f), new Vector3(SignSize.x, SignSize.y, SignSize.z * 0.6f), SidUI.Hex("#6E4A30"));
            var fittings = room.Find("Fittings"); var like = fittings ? fittings.GetComponent<MeshRenderer>() : null;
            SidGardenMesh.Show(go.transform, "Frame", frame.Build(SignName + " frame"), like && like.sharedMaterial ? like.sharedMaterial : SidGardenMesh.Toy, false);
            // the face: plain cream that the room's lamps do not dim, so the words on it read from the door
            var face = new SidGardenMesh();
            face.Box(new Vector3(0, 0, SignSize.z * 0.5f), new Vector3(SignSize.x - 0.05f, SignSize.y - 0.05f, SignSize.z), SidUI.Hex("#FFF6E2"));
            var plain = Shader.Find("Sprites/Default");
            var faceShown = SidGardenMesh.Show(go.transform, "Face", face.Build(SignName + " face"), plain ? new Material(plain) { name = "Sign face" } : SidGardenMesh.Toy, false);
            // (a TextMesh reads from behind its forward: the reader looks into the room from the door)
            var words = new GameObject("Inscription");
            words.transform.SetParent(go.transform, false);
            words.transform.localPosition = new Vector3(0, 0, SignSize.z + 0.006f); words.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var tm = words.AddComponent<TextMesh>();
            var heavy = Resources.Load<Font>("Fonts/Nunito-ExtraBold");
            tm.font = heavy ? heavy : SidUI.Heavy; tm.text = TheaName + "'s\ncollection"; tm.fontSize = 40; tm.characterSize = 0.05f;
            tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = SidUI.Hex("#2E211C"); tm.lineSpacing = 0.86f;
            var mr = words.GetComponent<MeshRenderer>(); if (tm.font) mr.sharedMaterial = tm.font.material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.sortingOrder = faceShown.GetComponent<MeshRenderer>().sortingOrder + 1;
            var size = mr.localBounds.size;
            if (size.x > 0.001f && size.y > 0.001f) tm.characterSize *= Mathf.Min((SignSize.x - 0.1f) / size.x, (SignSize.y - 0.09f) / size.y);
            else tm.characterSize = 0.03f;          // (not measured yet: a size that is known to fit)
            words.AddComponent<SidSignText>();          // (depth-tested, so the words stay on their board)
            sign = go.transform; signWords = tm;
        }

        /// <summary>The inscription's letters are drawn about as large as they are on screen (a TextMesh drawn much larger
        /// than shown comes out thin).  Their size in the room does not change.</summary>
        void SharpenSign(Camera cam)
        {
            if (!signWords || !cam) return;
            var t = signWords.transform;
            float perMetre = (cam.WorldToScreenPoint(t.position + t.right * 0.5f) - cam.WorldToScreenPoint(t.position - t.right * 0.5f)).magnitude;
            float line = signWords.characterSize * signWords.fontSize * 0.1f;
            int want = Mathf.Clamp(Mathf.CeilToInt(line * perMetre * 1.5f), 12, 96);
            if (Mathf.Abs(want - signWords.fontSize) < 2) return;
            signWords.characterSize *= signWords.fontSize / (float)want; signWords.fontSize = want;
        }

        // ---------------------------------------------------------------- where a click leads, beside the pointer
        public const string PreviewTitle = "Opens a website", PreviewNote = "Click the books to visit " + TheaBooksLabel + " in your web browser";
        RectTransform holder, preview;
        public RectTransform Preview => preview;
        /// <summary>The card is showing: the pointer is on the books.</summary>
        public bool PreviewShown => preview && preview.gameObject.activeInHierarchy;

        void EnsurePreview()
        {
            if (holder || !SidHUD.I) return;
            var hud = SidHUD.I.transform;
            holder = SidUI.New("Bookstore view", hud).Fill();
            var fade = hud.Find("Fade");
            if (fade) holder.SetSiblingIndex(fade.GetSiblingIndex());
            var card = SidDesign.Tip(holder, "Link preview"); card.raycastTarget = false;
            preview = (RectTransform)card.transform;
            preview.anchorMin = preview.anchorMax = new Vector2(0.5f, 0.5f);
            var title = SidUI.Label(preview, PreviewTitle, 16, SidDesign.SecondaryBold, SidUI.Hex("#576981"), TextAnchor.UpperLeft, "Title");
            var site = SidUI.Label(preview, TheaBooksSite, 22, SidDesign.SecondaryBold, SidPinUI.Blue, TextAnchor.UpperLeft, "Address");
            var note = SidUI.Label(preview, PreviewNote, 16, SidDesign.SecondaryMedium, SidPinUI.Ink, TextAnchor.UpperLeft, "Note");
            float y = -10;
            foreach (var t in new[] { title, site, note })
            {
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                float h = Mathf.Ceil(t.preferredHeight);
                t.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, y - h), new Vector2(-16, y));
                y -= h + 2;
            }
            preview.sizeDelta = new Vector2(Mathf.Ceil(Mathf.Max(title.preferredWidth, site.preferredWidth, note.preferredWidth)) + 32, -y + 8);
            preview.gameObject.SetActive(false);
        }

        /// <summary>The card beside the pointer while it is on the books.</summary>
        void PlacePreview()
        {
            var game = SidGame.I; var pl = SidPlayer.I;
            Vector2? test = pl ? pl.Click.TestPointer : null;
            bool show = Active && books && game && pl && game.Mode == SidGame.GameMode.Play && game.CanUseGameplayInput &&
                pl.Click.Hover == books && (test.HasValue || !SidPov.PointerOverUI);
            if (show) EnsurePreview();
            if (!preview) return;
            if (preview.gameObject.activeSelf != show) preview.gameObject.SetActive(show);
            if (!show) return;
            var canvas = holder.GetComponentInParent<Canvas>(); canvas = canvas ? canvas.rootCanvas : null;
            var ui = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(holder, test ?? (Vector2)Input.mousePosition, ui, out var at)) return;
            // under the HUD's label for the thing, right of the pointer (left of it near the edge, over it near the bottom)
            float w = preview.sizeDelta.x, h = preview.sizeDelta.y;
            bool flip = at.x + 30 + w > holder.rect.width * 0.5f - 12;
            bool above = at.y - 62 - h < -holder.rect.height * 0.5f + 12;
            preview.pivot = new Vector2(flip ? 1 : 0, above ? 0 : 1);
            preview.anchoredPosition = at + new Vector2(flip ? -22 : 30, above ? 4 : -62);
        }
    }
}
