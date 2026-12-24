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
    /// <item>"board": the community notice board.</item>
    /// </list>
    /// The room has two actions, each with its pin: the Mystery Club and the librarian's job at the desk
    /// (SidLocationOptions).  Its bookshelves, the reading circle and the middle bookcase are furniture, with nothing to
    /// use on them (SH-079: <see cref="Retire"/>).  The room is seen from one fixed camera, with an Exit button
    /// (<see cref="SidLibraryView"/>).</summary>
    public class SidLibrary : MonoBehaviour
    {
        public static SidLibrary I;
        public const string StoreId = "library";
        /// <summary>The library's name (the sign, the door, the map).</summary>
        public const string VenueName = "Sidney Library";
        public SidStore store;

        // ---------------------------------------------------------------- the bookstore's link (Sidney Bookstore's pin and window)
        internal const string BookshopUrl = "https://bookspace.com/theadueck";
        /// <summary>The checks put a stand-in here, so no browser opens while they run.</summary>
        public static System.Action<string> OpenLink;
        /// <summary>The last address opened and how many were (the checks).</summary>
        public static string LastLink; public static int LinksOpened;

        internal static void BuyTheaBooks() => Visit(BookshopUrl, "Thea Dueck’s BookSpace shop");

        static void Visit(string url, string label)
        {
            SidAudio.Play("paper", 0.4f);
            LastLink = url; LinksOpened++;
            SidHUD.I?.Toast("Opening " + label + " in your web browser.", SidUI.Gold, 5);
            if (OpenLink != null) OpenLink(url);
            else if (!SidAccount.Automated) Application.OpenURL(url);
        }

        // ---------------------------------------------------------------- what the room no longer offers (SH-079)
        bool retired;
        /// <summary>The bookshelves' "Browse" points and the reading circle's free armchairs were things to use; the room
        /// keeps the furniture and loses the interactions (the saved scene still holds their points, so they are taken
        /// out here, once the room is there).  A townsperson reading in the circle keeps their chair.</summary>
        void Retire()
        {
            if (retired) return;
            var room = store && store.room ? store.room.transform : null;
            if (!room) return;
            retired = true;
            foreach (var it in room.GetComponentsInChildren<SidInteractable>(true))
                if (it.kind == SidKind.Library && it.id == "shelf") Destroy(it.gameObject);
            var sat = new HashSet<SidInteractable>(room.GetComponentsInChildren<SidExtra>(true).Select(e => e.seat));
            foreach (var z in room.GetComponentsInChildren<SidLibraryZone>(true))
            {
                if (z.kind != SidLibraryZone.Kind.Reading) continue;
                foreach (var seat in z.points)
                    if (seat && seat.id == "seat" && !seat.occupied && !sat.Contains(seat)) Destroy(seat);
            }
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
            Retire(); PlaceBoard();
            // the room is seen from one fixed camera, with an Exit button (SidLibraryView)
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
            if (!retired || !boardPlaced) { Retire(); PlaceBoard(); }          // (the room may come after this does)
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
