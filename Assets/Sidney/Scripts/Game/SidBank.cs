using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Sidney Harbour Bank on Beacon Avenue (where Woods &amp; Co. and the house beside it used to stand).  Lives on
    /// the venue's store root (the store id is "bank"), which stays active while the room below the town is switched off, and
    /// owns the <see cref="SidKind.Bank"/> interactions:
    /// <list type="bullet">
    /// <item>"seat": a waiting-area armchair, a chair by the ATMs or a consultation-room chair.  A seat with someone on it (a
    /// townsperson, or a friend online) is busy;</item>
    /// <item>"teller": one of the three teller stations: the teller's window (SidJobCashier.OpenCounter: balance, the daily
    /// bonus, served by the townsperson at the till or a player working it);</item>
    /// <item>"atm": one of the two ATMs;</item>
    /// <item>"service": the customer service desk;</item>
    /// <item>"consult": the private consultation table.</item>
    /// </list>
    /// The seats sit (the existing sit action) and the ATMs open the ATM screen (<see cref="SidAtm"/>: balance, the daily bank
    /// bonus, recent expenses and transfers to other players, kept by <see cref="SidBankAccount"/>).  Walking in while today's
    /// bonus waits says so.  The tellers, service desk and consultation table answer with a short note: deposits, withdrawals,
    /// loans and the rest are not approved gameplay yet.  The zones (<see cref="SidBankZone"/>) mark the areas so that gameplay
    /// can be attached later.</summary>
    public class SidBank : MonoBehaviour
    {
        public static SidBank I;
        public const string StoreId = "bank";
        /// <summary>The bank's name (the sign, the door, the map).</summary>
        public const string VenueName = "Sidney Harbour Bank";
        public SidStore store;
        /// <summary>The painted street view in the two front windows, by day or with the lamps lit from the evening on.</summary>
        public Renderer[] streetViews = new Renderer[0];
        public Material streetDay, streetDusk;

        bool wasInside;

        void OnEnable()
        {
            I = this;
            SidGame.Handlers[SidKind.Bank] = Use;
        }

        void OnDisable()
        {
            if (I == this) I = null;
            if (SidGame.Handlers.TryGetValue(SidKind.Bank, out var h) && h == (System.Action<SidInteractable>)Use) SidGame.Handlers.Remove(SidKind.Bank);
        }

        public bool PlayerInside => store && store.room && SidRoom.Current == store.room;

        void Update()
        {
            bool inside = PlayerInside;
            if (inside && !wasInside) { SidAudio.Play(SidAudio.Done, 0.25f); UpdateWindows(); BonusNudge(); }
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

        /// <summary>Walking in: today's daily bank bonus is waiting at the ATMs.</summary>
        static void BonusNudge()
        {
            if (!(SidGame.I && SidGame.I.Started)) return;
            var b = SidBankAccount.TodaysBonus;
            if (!b.ready) return;
            if (SidTutorial.Active) return;         // (Summer says it herself, and sends the player to the teller)
            SidHUD.I?.Toast("Welcome to the bank! Your daily bonus is waiting at the ATMs: " + b.coins + " coins (day " + b.day + " of " + SidBankAccount.RunLength + ").", SidUI.Gold, 5);
        }

        /// <summary>E at one of the bank's interaction points.</summary>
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
                case "teller":
                    // Jobs: the teller's window (a townsperson, or a player working the bank's register)
                    SidAudio.Play("chime_soft", 0.4f);
                    SidJobCashier.OpenCounter(StoreId);
                    break;
                case "atm":
                    SidAtm.Open();
                    break;
                case "service":
                    SidAudio.Play("chime_soft", 0.4f);
                    SidHUD.I?.Toast("Customer service. Accounts and questions are coming soon.", SidUI.Gold, 4);
                    break;
                case "consult":
                    SidAudio.Play("paper", 0.4f);
                    SidHUD.I?.Toast("The private consultation room. Meetings with the bank are coming soon.", SidUI.Gold, 4);
                    break;
            }
        }

        /// <summary>The bank's zones (tellers, ATMs, service desk, waiting area, consultation room, entrance).</summary>
        public IEnumerable<SidBankZone> Zones => GetComponentsInChildren<SidBankZone>(true);
    }
}
