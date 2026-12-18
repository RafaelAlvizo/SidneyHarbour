using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Stitchery on Beacon Avenue (where Coastal Threads stood, between Seaside Florist and the roundabout).  Lives on
    /// the venue's store root (the store id is "stitchery"), which stays active while the room below the town is switched off, and
    /// owns the <see cref="SidKind.Stitchery"/> interactions:
    /// <list type="bullet">
    /// <item>"seat": a chair at the workshop table.  A seat with someone on it (a townsperson, or a friend online) is busy;</item>
    /// <item>"thread": the thread wall; "fabric": the fabric shelves; "hoops": the hoop and pattern display
    /// ("Visit · Thea Dueck's designs": it opens her website, <see cref="OpenDesigns"/>);
    /// "display": the central display tables; "counter": the checkout counter; "craft": the workshop table.</item>
    /// </list>
    /// Players can sit, shop at the counter, browse free patterns at the display and find courses at the workshop table.</summary>
    public class SidStitchery : MonoBehaviour
    {
        public static SidStitchery I;
        public const string StoreId = "stitchery";
        /// <summary>The shop's name (the sign, the door, the map).</summary>
        public const string VenueName = "The Stitchery";
        public SidStore store;
        /// <summary>The painted street view in the front windows' glass, by day or with the lamps lit from the evening on.</summary>
        public Renderer[] streetViews = new Renderer[0];
        public Material streetDay, streetDusk;

        bool wasInside;

        void OnEnable()
        {
            I = this;
            SidGame.Handlers[SidKind.Stitchery] = Use;
            // Keep the authored interaction points and give the workshop its course prompt.
            foreach (var it in GetComponentsInChildren<SidInteractable>(true))
            {
                if (it.kind == SidKind.Stitchery && it.id == DesignsPoint) { it.verb = DesignsVerb; it.label = DesignsLabel; }
                else if (it.kind == SidKind.Stitchery && it.id == "craft") { it.verb = "Browse"; it.label = "Stitchery courses"; }
            }
            // the shop is seen from one fixed camera, with an Exit button; its display is clicked on itself (SidStitcheryView)
            if (!GetComponent<SidStitcheryView>()) gameObject.AddComponent<SidStitcheryView>();
        }

        /// <summary>The hoop and pattern display's interaction point, and what its prompt says: "Visit · Thea Dueck's designs".</summary>
        public const string DesignsPoint = "hoops", DesignsVerb = "Visit", DesignsLabel = "Thea Dueck's designs";
        /// <summary>Thea Dueck's free patterns (opened in the player's browser; the address is never shown in the game).</summary>
        const string DesignsUrl = "https://www.theadueck.com/login?redirect=%2Ffree-patterns";
        internal const string SamplerUrl = "https://victoriasampler.com/";
        internal const string CoursesUrl = SamplerUrl + "pages/course-catalog";
        /// <summary>Opens a web page.  Null: the player's browser (automated runs open nothing); the checks put their own here.</summary>
        public static System.Action<string> WebsiteOpener;

        /// <summary>The display's action: Thea Dueck's designs, in the browser.</summary>
        public static void OpenDesigns() => OpenWebsite(DesignsUrl);
        internal static void OpenCourses() => OpenWebsite(CoursesUrl);
        internal static void OpenSampler() => OpenWebsite(SamplerUrl);

        static void OpenWebsite(string url)
        {
            if (WebsiteOpener != null) WebsiteOpener(url);
            else if (!SidAccount.Automated) Application.OpenURL(url);
        }

        void OnDisable()
        {
            if (I == this) I = null;
            if (SidGame.Handlers.TryGetValue(SidKind.Stitchery, out var h) && h == (System.Action<SidInteractable>)Use) SidGame.Handlers.Remove(SidKind.Stitchery);
        }

        public bool PlayerInside => store && store.room && SidRoom.Current == store.room;

        void Update()
        {
            bool inside = PlayerInside;
            if (inside && !wasInside) { SidAudio.Play(SidAudio.Done, 0.25f); UpdateWindows(); }
            wasInside = inside;
            if (inside && Time.frameCount % 120 == 0) UpdateWindows();
        }

        /// <summary>The windows by day, or at dusk and after dark (from 6 pm to 6 am).</summary>
        void UpdateWindows()
        {
            float h = SidSave.State != null ? SidSave.State.Hours % 24f : 12f;
            bool dusk = SidneyDayCycle.IsNight(h);
            var m = dusk ? streetDusk : streetDay; if (!m) return;
            foreach (var r in streetViews) if (r && r.sharedMaterial != m) r.sharedMaterial = m;
        }

        /// <summary>E at one of The Stitchery's interaction points.</summary>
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
                case "thread":
                    SidAudio.Play("paper", 0.4f);
                    SidHUD.I?.Toast("The thread wall: every colour of floss and spool. Buying thread is coming soon.", SidUI.Gold, 4);
                    break;
                case "fabric":
                    SidAudio.Play("paper", 0.4f);
                    SidHUD.I?.Toast("Fabric bolts and folded fabrics. Buying fabric is coming soon.", SidUI.Gold, 4);
                    break;
                case DesignsPoint:
                    // the display opens Thea Dueck's designs on her website (no note: the browser is the answer)
                    SidAudio.Play("paper", 0.4f);
                    OpenDesigns();
                    break;
                case "display":
                    SidAudio.Play("paper", 0.4f);
                    SidHUD.I?.Toast("The display tables: seasonal sets and craft essentials. Shopping is coming soon.", SidUI.Gold, 4);
                    break;
                case "counter":
                    // Jobs: the checkout sells sewing supplies (a townsperson at the till, or a player working it)
                    SidAudio.Play("chime_soft", 0.4f);
                    SidJobCashier.OpenCounter(StoreId);
                    break;
                case "craft":
                    SidAudio.Play("paper", 0.4f);
                    OpenCourses();
                    break;
            }
        }

        /// <summary>The shop's zones (checkout, threads, fabrics, hoops, display tables, workshop, entrance).</summary>
        public IEnumerable<SidStitcheryZone> Zones => GetComponentsInChildren<SidStitcheryZone>(true);
    }
}
