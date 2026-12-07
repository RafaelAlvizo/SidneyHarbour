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
    /// <item>"thread": the thread wall; "fabric": the fabric shelves; "hoops": the hoop and pattern display;
    /// "display": the central display tables; "counter": the checkout counter; "craft": the workshop table.</item>
    /// </list>
    /// Only the seats do something (the existing sit action).  The rest answer with a short note: shopping for needlework supplies
    /// and embroidery are not approved gameplay yet, so none of it is implemented.  The zones (<see cref="SidStitcheryZone"/>) mark
    /// the areas so that gameplay can be attached later.</summary>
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
            if (inside && !wasInside) { SidAudio.Play("bell", 0.25f); UpdateWindows(); }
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
                case "hoops":
                    SidAudio.Play("paper", 0.4f);
                    SidHUD.I?.Toast("Embroidery hoops and pattern books. Embroidery is coming soon.", SidUI.Gold, 4);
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
                    SidHUD.I?.Toast("The workshop table. Sewing and embroidery sessions are coming soon.", SidUI.Gold, 4);
                    break;
            }
        }

        /// <summary>The shop's zones (checkout, threads, fabrics, hoops, display tables, workshop, entrance).</summary>
        public IEnumerable<SidStitcheryZone> Zones => GetComponentsInChildren<SidStitcheryZone>(true);
    }
}
