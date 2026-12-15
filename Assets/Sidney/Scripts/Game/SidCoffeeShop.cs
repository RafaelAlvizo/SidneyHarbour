using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Morning Tide Coffee House, the town's coffee shop on Beacon Avenue (it replaced Beacon Bakery and keeps its
    /// store id, "cafe": Rosa still runs the counter, the counter shift still starts from her, the menu is the same).
    /// Lives on the venue's store root, which stays active while the room below the town is switched off, and owns the
    /// <see cref="SidKind.CoffeeShop"/> interactions:
    /// <list type="bullet">
    /// <item>"seat": a bentwood chair, a tub armchair, a place on the sofa, a rattan chair outside. A seat with someone
    /// on it (a townsperson, or a friend online) is busy;</item>
    /// <item>"pastry": the pastry case. Ordering is approved only at the counter, so it says what is in it and points there;</item>
    /// <item>"menu": the board over the counter.</item>
    /// </list>
    /// Ordering is the shop counter (<see cref="SidShops"/> id "cafe").  The room keeps the coffee-shop feeling: the bell over
    /// the door when you come in, now and then the espresso machine and the kettle, the street through the windows by day
    /// and by evening.  Zones (<see cref="SidCoffeeShopZone"/>) mark the counter, the pastry case, the tables, the lounge,
    /// the entrance and the pavement seats for the ordering and social gameplay to come.</summary>
    public class SidCoffeeShop : MonoBehaviour
    {
        public static SidCoffeeShop I;
        public const string StoreId = "cafe";
        /// <summary>The coffee shop's name (the sign, the door, the map, the menu window, Rosa's lines).</summary>
        public const string VenueName = "Morning Tide Coffee House";
        public const string ShortName = "Morning Tide";
        public SidStore store;
        public Transform machine;                       // the espresso machine: its sounds come from there
        public Renderer[] windowViews = new Renderer[0];
        public Material dayView, duskView;
        bool wasInside;
        float nextSound;

        void OnEnable()
        {
            I = this;
            SidGame.Handlers[SidKind.CoffeeShop] = Use;
            // the room is seen from one fixed camera, its things clicked on themselves, with an Exit button (SidCoffeeShopView)
            if (!GetComponent<SidCoffeeShopView>()) gameObject.AddComponent<SidCoffeeShopView>();
        }

        void OnDisable()
        {
            if (I == this) I = null;
            if (SidGame.Handlers.TryGetValue(SidKind.CoffeeShop, out var h) && h == (System.Action<SidInteractable>)Use) SidGame.Handlers.Remove(SidKind.CoffeeShop);
        }

        public bool PlayerInside => store && store.room && SidRoom.Current == store.room;

        void Update()
        {
            bool inside = PlayerInside;
            if (inside && !wasInside)
            {
                SidAudio.Play(SidAudio.Done, 0.35f);
                nextSound = Time.time + Random.Range(6f, 14f);
                UpdateWindows();
            }
            wasInside = inside;
            if (!inside) return;
            // the machine at work now and then (quietly, from the counter)
            if (Time.time > nextSound && SidGame.I && SidGame.I.Mode != SidGame.GameMode.Minigame)
            {
                nextSound = Time.time + Random.Range(18f, 40f);
                var at = machine ? machine.position : (store.keeperSpot ? store.keeperSpot.position : transform.position);
                SidAudio.PlayAt(Random.value < 0.65f ? "pour" : "kettle", at, 0.28f);
            }
            if (Time.frameCount % 120 == 0) UpdateWindows();
        }

        /// <summary>Beacon Avenue in the front windows: by day, or with the lamps lit from the evening on.</summary>
        void UpdateWindows()
        {
            if (!dayView || !duskView) return;
            float h = SidSave.State != null ? SidSave.State.Hours % 24f : 12f;
            var m = SidneyDayCycle.IsNight(h) ? duskView : dayView;
            foreach (var r in windowViews) if (r && r.sharedMaterial != m) r.sharedMaterial = m;
        }

        /// <summary>E at one of the coffee shop's interaction points.</summary>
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
                case "pastry":
                    SidAudio.Play("chime_soft", 0.4f);
                    SidHUD.I?.Toast("Croissants, doughnuts, cupcakes, muffins and a strawberry cream cake, all baked this morning. Scones and sourdough are sold at the counter.", SidUI.Gold, 4);
                    break;
                case "menu":
                    SidAudio.Play("paper", 0.4f);
                    SidHUD.I?.Toast("Coffee and London fog, blueberry scones and sourdough, at the counter. Ask at the counter about today's bakes.", SidUI.Gold, 4);
                    break;
            }
        }

        /// <summary>The coffee shop's zones (counter, pastry case, tables, lounge, entrance, pavement).</summary>
        public IEnumerable<SidCoffeeShopZone> Zones => GetComponentsInChildren<SidCoffeeShopZone>(true);
    }
}
