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
    /// entrance so that gameplay can be attached to them later.</summary>
    public class SidLibrary : MonoBehaviour
    {
        public static SidLibrary I;
        public const string StoreId = "library";
        /// <summary>The library's name (the sign, the door, the map).</summary>
        public const string VenueName = "Sidney Library";
        public SidStore store;
        /// <summary>The painted views in the windows: the street (the two front windows, as on the facade) and the sea and
        /// lighthouse (the side and back windows), each by day or with the lamps lit from the evening on.</summary>
        public Renderer[] streetViews = new Renderer[0], skyViews = new Renderer[0];
        public Material streetDay, streetDusk, skyDay, skyDusk;

        bool wasInside;

        void OnEnable()
        {
            I = this;
            SidGame.Handlers[SidKind.Library] = Use;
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
