using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Sidney Library on Beacon Avenue, next to Morning Tide Coffee House.  Lives on the venue's store root (the
    /// store id is "library"), which stays active while the room below the town is switched off, and owns the
    /// <see cref="SidKind.Library"/> interactions:
    /// <list type="bullet">
    /// <item>"seat": an armchair or a reading-table chair.  A seat with someone on it (a townsperson, or a friend online) is busy;</item>
    /// <item>"desk": the reception and circulation desk;</item>
    /// <item>"shelf": a bookshelf (fiction, harbour and history, children's corner, gardening and crafts, the new arrivals table);</item>
    /// <item>"board": the community notice board.</item>
    /// </list>
    /// The desk supports librarian shifts and circulation. The room pins also link to Thea's reader resources.
    ///
    /// One shelf is more than a note: the island bookcase in the middle of the room (the stacks of books on its top) is
    /// "Thea's Books", the library's action in the Current Sitemap.  Using it opens the author's own page of books
    /// (<see cref="TheaBooksUrl"/>) in the player's web browser.  The room is seen from one fixed camera, its books
    /// clicked on themselves, with an Exit button (<see cref="SidLibraryView"/>).</summary>
    public class SidLibrary : MonoBehaviour
    {
        public static SidLibrary I;
        public const string StoreId = "library";
        /// <summary>The library's name (the sign, the door, the map).</summary>
        public const string VenueName = "Sidney Library";
        public SidStore store;

        // ---------------------------------------------------------------- Thea's Books (Current Sitemap: Locations > Library)
        /// <summary>The author's page of books, and the same address as it is shown to the player.</summary>
        public const string TheaBooksUrl = "https://www.theadueck.com/books", TheaBooksSite = "theadueck.com/books";
        internal const string BookshopUrl = "https://bookspace.com/theadueck";
        internal const string AuthorUrl = "https://www.theadueck.com/";
        internal const string PuzzlesUrl = AuthorUrl + "crossword-puzzles";
        /// <summary>The author's name, as her own website writes it.</summary>
        public const string TheaName = "Thea Dueck";
        /// <summary>What the books are called when the pointer is on them, and the little sign that stands over them.</summary>
        public const string TheaBooksLabel = TheaName + "'s books", TheaBooksVerb = "Visit", TheaSignText = TheaName + "'s collection";
        /// <summary>Where the middle island bookcase stands (room space: SidneyLibraryFurniture, the second of the three),
        /// how wide, tall and long it is, and how high its stacks of books reach.</summary>
        public static readonly Vector3 TheaIsland = new Vector3(0, 0, 1.0f), TheaIslandSize = new Vector3(1.0f, 1.0f, 3.3f);
        public const float TheaBooksTop = 1.36f;
        /// <summary>The checks put a stand-in here, so no browser opens while they run.</summary>
        public static System.Action<string> OpenLink;
        /// <summary>The last address opened from the library and how many were (the checks).</summary>
        public static string LastLink; public static int LinksOpened;

        SidInteractable theaBooks;
        /// <summary>The interaction point of the middle island bookcase: the author's books.  It is the room's own shelf
        /// point (the one that stands on that bookcase), named for what it is now.</summary>
        public SidInteractable TheaBooks
        {
            get
            {
                if (theaBooks) return theaBooks;
                var room = store && store.room ? store.room.transform : null;
                if (!room) return null;
                float best = 0.6f;
                foreach (var it in room.GetComponentsInChildren<SidInteractable>(true))
                {
                    if (it.kind != SidKind.Library || it.id != "shelf") continue;
                    var l = room.InverseTransformPoint(it.transform.position); l.y = 0;
                    float d = Vector3.Distance(l, TheaIsland);
                    if (d < best) { best = d; theaBooks = it; }
                }
                if (theaBooks) { theaBooks.label = TheaBooksLabel; theaBooks.verb = TheaBooksVerb; }
                return theaBooks;
            }
        }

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

        // ---------------------------------------------------------------- the sign on the author's bookcase
        public const string SignName = "Thea's Books sign";
        /// <summary>The sign's board (room space): on the end of the middle island bookcase that faces the door, filling
        /// that end between the plinth and the top deck, no wider than the bookcase.</summary>
        public static readonly Vector3 SignCentre = new Vector3(TheaIsland.x, 0.56f, TheaIsland.z + TheaIslandSize.z / 2), SignSize = new Vector3(0.98f, 0.84f, 0.05f);
        Transform sign; TextMesh signWords;
        /// <summary>The sign (a board with the inscription on the bookcase's end), once the room is there.</summary>
        public Transform Sign => sign;

        /// <summary>The sign that says whose books these are: a cream board in a dark frame fixed to the end of the
        /// bookcase, the inscription on it.  Part of the room (it stands behind whoever walks in front of it).</summary>
        void EnsureSign()
        {
            if (sign) return;
            var room = store && store.room ? store.room.transform : null;
            if (!room) return;
            var old = room.Find(SignName);
            if (old) { sign = old; signWords = old.GetComponentInChildren<TextMesh>(true); return; }
            var go = new GameObject(SignName);
            go.transform.SetParent(room, false);
            go.transform.localPosition = SignCentre; go.transform.localRotation = Quaternion.identity;
            // the frame: the room's own material, lit and coloured as the bookcase it is fixed to
            var frame = new SidGardenMesh();
            frame.Box(new Vector3(0, 0, SignSize.z * 0.3f), new Vector3(SignSize.x, SignSize.y, SignSize.z * 0.6f), SidUI.Hex("#6E3F1C"));
            var shell = room.Find("Library shell"); var like = shell ? shell.GetComponent<MeshRenderer>() : null;
            SidGardenMesh.Show(go.transform, "Frame", frame.Build(SignName + " frame"), like && like.sharedMaterial ? like.sharedMaterial : SidGardenMesh.Toy, false);
            // the face: plain cream that the room's lamps do not dim, so the small words on it read from the door
            var face = new SidGardenMesh();
            face.Box(new Vector3(0, 0, SignSize.z * 0.5f), new Vector3(SignSize.x - 0.08f, SignSize.y - 0.08f, SignSize.z), SidUI.Hex("#FFF6E2"));
            var plain = Shader.Find("Sprites/Default");
            var faceShown = SidGardenMesh.Show(go.transform, "Face", face.Build(SignName + " face"), plain ? new Material(plain) { name = "Sign face" } : SidGardenMesh.Toy, false);
            // the inscription, as large as the face takes (a TextMesh reads from behind its forward: the reader looks
            // into the room from the door, so its forward is the room's -z)
            var words = new GameObject("Inscription");
            words.transform.SetParent(go.transform, false);
            words.transform.localPosition = new Vector3(0, 0, SignSize.z + 0.006f); words.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var tm = words.AddComponent<TextMesh>();
            // (the game's own heavy face, loaded here: the room can be set up before the UI has loaded its fonts)
            var heavy = Resources.Load<Font>("Fonts/Nunito-ExtraBold");
            tm.font = heavy ? heavy : SidUI.Heavy; tm.text = TheaSignText.Replace(' ', '\n'); tm.fontSize = 40; tm.characterSize = 0.05f;
            tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = SidUI.Hex("#2E211C"); tm.lineSpacing = 0.86f;
            var mr = words.GetComponent<MeshRenderer>(); if (tm.font) mr.sharedMaterial = tm.font.material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.sortingOrder = faceShown.GetComponent<MeshRenderer>().sortingOrder + 1;      // (the words over their face)
            var size = mr.localBounds.size;
            float fit = Mathf.Min((SignSize.x - 0.11f) / Mathf.Max(0.01f, size.x), (SignSize.y - 0.13f) / Mathf.Max(0.01f, size.y));
            if (size.x > 0.001f && size.y > 0.001f) tm.characterSize *= fit;
            else tm.characterSize = 0.035f;          // (not measured yet: a size that is known to fit)
            words.AddComponent<SidSignText>();          // (depth-tested, so the words stay on their board)
            sign = go.transform; signWords = tm;
        }

        /// <summary>The inscription's letters are drawn about as large as they are on screen (a TextMesh draws its
        /// letters fontSize pixels high and scales them: drawn much larger than shown, small words come out thin).
        /// Their size in the room does not change.</summary>
        public void SharpenSign(Camera cam)
        {
            if (!signWords || !cam) return;
            var t = signWords.transform;
            float perMetre = (cam.WorldToScreenPoint(t.position + t.right * 0.5f) - cam.WorldToScreenPoint(t.position - t.right * 0.5f)).magnitude;
            float line = signWords.characterSize * signWords.fontSize * 0.1f;          // (metres, about)
            int want = Mathf.Clamp(Mathf.CeilToInt(line * perMetre * 1.5f), 12, 96);
            if (Mathf.Abs(want - signWords.fontSize) < 2) return;
            signWords.characterSize *= signWords.fontSize / (float)want; signWords.fontSize = want;
        }

        // ---------------------------------------------------------------- the notice board (the Mystery Club's board)
        /// <summary>Where the notice board hangs (room space, its middle): on the east wall by the front corner, over the
        /// low bookcase, where the room's fixed view shows it (the front wall, where it hung before, is not in that
        /// picture).  SidneyLibraryRoom draws it there; the club's name plate hangs over it (SidMysteryWorld).</summary>
        public static readonly Vector3 BoardCentre = new Vector3(8f, 1.9f, 3.85f);
        /// <summary>Where its interaction point stands (on the floor side of the low bookcase), and its zone's middle.</summary>
        public static readonly Vector3 BoardPoint = new Vector3(7.0f, 1.2f, 3.95f), BoardZone = new Vector3(6.9f, 0, 3.9f);
        /// <summary>How high over the board's middle the club's name plate hangs.</summary>
        public const float BoardPlateLift = 0.82f;
        bool boardPlaced;

        /// <summary>The board's interaction point and its zone stand where the board hangs (the saved scene has them at
        /// the front wall, where the board was; a town build puts them here itself).</summary>
        void PlaceBoard()
        {
            if (boardPlaced) return;
            var room = store && store.room ? store.room.transform : null;
            if (!room) return;
            boardPlaced = true;
            foreach (var it in room.GetComponentsInChildren<SidInteractable>(true))
                if (it.kind == SidKind.Library && it.id == "board") it.transform.position = room.TransformPoint(BoardPoint);
            foreach (var z in room.GetComponentsInChildren<SidLibraryZone>(true))
                if (z.kind == SidLibraryZone.Kind.Community) z.transform.position = room.TransformPoint(BoardZone);
        }

        /// <summary>The painted views in the windows: the street (the two front windows, as on the facade) and the sea and
        /// lighthouse (the side and back windows), each by day or with the lamps lit from the evening on.</summary>
        public Renderer[] streetViews = new Renderer[0], skyViews = new Renderer[0];
        public Material streetDay, streetDusk, skyDay, skyDusk;

        bool wasInside;

        void OnEnable()
        {
            I = this;
            SidGame.Handlers[SidKind.Library] = Use;
            _ = TheaBooks; EnsureSign(); PlaceBoard();
            // the room is seen from one fixed camera, the author's books clicked on themselves, with an Exit button (SidLibraryView)
            if (!GetComponent<SidLibraryView>()) gameObject.AddComponent<SidLibraryView>();
        }

        void OnDisable()
        {
            if (I == this) I = null;
            if (SidGame.Handlers.TryGetValue(SidKind.Library, out var h) && h == (System.Action<SidInteractable>)Use) SidGame.Handlers.Remove(SidKind.Library);
        }

        public bool PlayerInside => store && store.room && SidRoom.Current == store.room;

        void Update()
        {
            bool inside = PlayerInside;
            if (!sign || !boardPlaced) { EnsureSign(); PlaceBoard(); }          // (the room may come after this does)
            if (inside && !wasInside) { SidAudio.Play(SidAudio.Done, 0.25f); UpdateWindows(); }
            wasInside = inside;
            if (inside && Time.frameCount % 120 == 0) UpdateWindows();
        }

        /// <summary>The windows by day, or at dusk and after dark (from 6 pm to 6 am).</summary>
        void UpdateWindows()
        {
            float h = SidSave.State != null ? SidSave.State.Hours % 24f : 12f;
            bool dusk = SidneyDayCycle.IsNight(h);
            Apply(streetViews, dusk ? streetDusk : streetDay);
            Apply(skyViews, dusk ? skyDusk : skyDay);
        }
        static void Apply(Renderer[] views, Material m)
        {
            if (!m) return;
            foreach (var r in views) if (r && r.sharedMaterial != m) r.sharedMaterial = m;
        }

        /// <summary>E at one of the library's interaction points.</summary>
        public static void Use(SidInteractable it)
        {
            var player = SidPlayer.I;
            if (!it || !player) return;
            switch (it.id)
            {
                case "seat":
                    if (!it.seat) return;
                    if (SidRestaurant.Busy(it)) { SidHUD.I?.Toast("Someone's already sitting there. There's another seat close by!", SidUI.Coral, 3); return; }
                    player.SitOn(it);
                    break;
                case "desk":
                    // Jobs: the circulation desk (borrowing, returns, a library card), served by a townsperson or a player working it
                    SidAudio.Play("chime_soft", 0.4f);
                    SidJobCashier.OpenCounter("library");
                    break;
                case "shelf":
                    if (I && it == I.TheaBooks) { VisitTheaBooks(); break; }
                    SidAudio.Play("paper", 0.4f);
                    SidHUD.I?.Toast(string.IsNullOrEmpty(it.label) ? "Rows and rows of books." : it.label + ". Borrowing books is coming soon.", SidUI.Gold, 4);
                    break;
                case "board":
                    // the community board is the Mystery Club's board (Mystery/SidMystery.cs): this week's case and the teams
                    SidAudio.Play("paper", 0.4f);
                    SidMystery.UseBoard();
                    break;
            }
        }

        /// <summary>The library's zones (reception, stacks, reading areas, entrance).</summary>
        public IEnumerable<SidLibraryZone> Zones => GetComponentsInChildren<SidLibraryZone>(true);
    }
}
