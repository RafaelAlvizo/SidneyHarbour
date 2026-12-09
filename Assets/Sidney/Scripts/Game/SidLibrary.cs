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
    /// Only the seats do something (the existing sit action).  The desk, shelves and notice board answer with a short note:
    /// borrowing books, library cards, reading or any other library activity is not approved gameplay yet, so none of it is
    /// implemented.  The zones (<see cref="SidLibraryZone"/>) mark the reception, the stacks, the reading areas and the
    /// entrance so that gameplay can be attached to them later.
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
        /// <summary>The author's name, as her own website writes it.</summary>
        public const string TheaName = "Thea Dueck";
        /// <summary>What the books are called when the pointer is on them, and the little sign that stands over them.</summary>
        public const string TheaBooksLabel = TheaName + "'s books", TheaBooksVerb = "Visit", TheaSignText = "Author " + TheaName + "'s collection";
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
        public static void VisitTheaBooks()
        {
            SidAudio.Play("paper", 0.4f);
            LastLink = TheaBooksUrl; LinksOpened++;
            SidHUD.I?.Toast("Opening " + TheaBooksLabel + " (" + TheaBooksSite + ") in your web browser.", SidUI.Gold, 5);
            if (OpenLink != null) OpenLink(TheaBooksUrl);
            else if (!SidAccount.Automated) Application.OpenURL(TheaBooksUrl);      // (automated runs never open a browser)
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
            _ = TheaBooks;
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
            if (inside && !wasInside) { SidAudio.Play("bell", 0.25f); UpdateWindows(); }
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
