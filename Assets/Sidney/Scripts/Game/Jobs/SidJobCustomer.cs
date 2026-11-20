using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The customer's side of the jobs, online: what this player wants from another player (one request at a time,
    /// published as SidNetPlayer.JobAsk).
    /// <list type="bullet">
    /// <item><b>A player taxi</b>: at a taxi stand, while a player drives a taxi, "Player taxi" asks for a ride to the stop you
    /// pick.  The host sends the nearest free driver; get in with E at their passenger door.</item>
    /// <item><b>Paying a player cashier</b>: buying in a shop whose till a player works (the shop windows, or the counter menu)
    /// charges you at once and puts the item in a basket; the cashier checks you out and the items are yours.  Leave the
    /// shop first and the basket goes back on the shelf (refunded); if the cashier goes, the townsperson at the till checks you
    /// out instead.</item>
    /// <item><b>A delivery</b>: the phone's Jobs page orders food or groceries while a player works deliveries; you pay when you
    /// order, and get the item when they hand it to you (refunded if it can't be delivered).</item>
    /// </list></summary>
    public class SidJobCustomer : MonoBehaviour
    {
        public static SidJobCustomer I;
        static SidNetPlayer.JobKind want;
        static uint serial = (uint)(Environment.TickCount & 0x3fff) * 1000 + 1;
        static byte place;
        static float askedAt, missingFor;
        static ulong worker = SidNetPlayer.NoWorker;
        static string workerName;
        // a checkout: what's waiting to be paid for, and in which shop
        sealed class Held { public string name, where; public int price; public Action served; }
        static readonly List<Held> basket = new List<Held>();
        static string basketVenue;
        // a delivery: what was ordered
        static string orderItemId, orderName; static int orderPrice;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; want = SidNetPlayer.JobKind.None; basket.Clear(); basketVenue = null; worker = SidNetPlayer.NoWorker; orderItemId = null; }

        void Awake() { I = this; }

        public static bool Waiting => want != SidNetPlayer.JobKind.None;

        static void Ask(SidNetPlayer.JobKind kind, byte at)
        {
            want = kind; place = at; serial++; askedAt = Time.time; missingFor = 0;
            worker = SidNetPlayer.NoWorker; workerName = null;
        }
        static void Done() { want = SidNetPlayer.JobKind.None; worker = SidNetPlayer.NoWorker; workerName = null; basket.Clear(); basketVenue = null; orderItemId = null; }

        // ------------------------------------------------------------ published (SidNetPlayer.PublishJobs)
        internal static SidNetPlayer.JobAsk NetAsk()
        {
            if (want == SidNetPlayer.JobKind.None) return default;
            return new SidNetPlayer.JobAsk { kind = (byte)want, place = place, serial = serial, count = (byte)Mathf.Clamp(basket.Count, 0, 255), amount = basket.Sum(b => b.price) };
        }
        internal static string NetNote() => want == SidNetPlayer.JobKind.Checkout ? string.Join(", ", basket.Select(b => b.name)) : want == SidNetPlayer.JobKind.Delivery ? orderName ?? "" : "";

        // ------------------------------------------------------------ asking
        /// <summary>Someone else works <paramref name="job"/> right now (online).</summary>
        public static bool Available(SidJob job) => SidOnline.InSession && SidNetPlayer.Working(job).Any();

        /// <summary>The taxi stand: a ride to a stop with a player driving.</summary>
        public static bool RequestRide(int stop)
        {
            if (!Available(SidJob.Taxi)) { SidHUD.I?.Toast("No player is driving a taxi right now.", SidUI.Coral, 3); return false; }
            if (Waiting) { SidHUD.I?.Toast(Busy(), SidUI.Coral, 4); return false; }
            if (SidJobs.Current == SidJob.Taxi) { SidHUD.I?.Toast("You're the taxi driver right now!", SidUI.Coral, 3); return false; }
            Ask(SidNetPlayer.JobKind.Ride, (byte)stop);
            SidHUD.I?.Toast("Asking for a player taxi to " + SidCozyData.Places[stop].label + "…", SidUI.Gold, 4);
            return true;
        }

        /// <summary>A purchase in a shop whose till another player works: the coins are already paid (the caller spent them);
        /// the item waits in the basket and <paramref name="served"/> runs when the cashier checks you out.  False (do the
        /// purchase now, as usual) when the townsperson works the till here.</summary>
        public static bool Hold(string venueId, string name, int price, string where, Action served)
        {
            var cash = SidJobCashier.I; var v = cash ? cash.Get(venueId) : null;
            var cashier = SidJobCashier.CashierPlayer(v);
            if (!cashier || (SidJobs.Current == SidJob.Cashier && cash.CurrentVenue == v)) return false;
            if (want != SidNetPlayer.JobKind.None && !(want == SidNetPlayer.JobKind.Checkout && basketVenue == venueId)) return false;   // one request at a time: buy as usual
            if (want == SidNetPlayer.JobKind.None) { Ask(SidNetPlayer.JobKind.Checkout, v.index); basketVenue = venueId; }
            basket.Add(new Held { name = name, price = price, where = where, served = served });
            SidAudio.Play("pickup", 0.4f);
            SidHUD.I?.Toast(name + " is in your basket. Wait at the counter: " + cashier.PlayerName + " will check you out.", SidUI.Gold, 5);
            return true;
        }

        /// <summary>The phone: order food or groceries from a player working deliveries.</summary>
        static void OpenOrder()
        {
            var s = SidSave.State; var g = SidGame.I;
            if (s == null || !g) return;
            if (!Available(SidJob.Delivery)) { SidHUD.I?.Toast("No player is working deliveries right now.", SidUI.Coral, 3); return; }
            SidPhone.Close();
            var body = SidUI.Modal("Order a delivery", out var root, 1180, 760, "A player working deliveries picks it up and brings it to you. You pay now; it's refunded if it can't come.  You have " + s.coins.ToString("N0") + " coins.", SidWindows.CloseTop);
            g.SetMode(SidGame.GameMode.Window);
            SidWindows.Track(root);
            SidAudio.Play("ui_open", 0.5f, true);
            var view = SidUI.Scroll(body, out var content); view.Fill();
            var grid = content.gameObject.AddComponent<UnityEngine.UI.GridLayoutGroup>();
            grid.cellSize = new Vector2(520, 90); grid.spacing = new Vector2(16, 12); grid.constraint = UnityEngine.UI.GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 2;
            SidUI.Fit(content);
            foreach (var (shop, pickup) in new[] { ("cafe", 0), ("restaurant", 1), ("market", 2) })
                foreach (var it in SidCatalog.Shop(shop).Where(i => i != null && !i.furniture && i.price > 0))
                {
                    var item = it; int at = pickup;
                    var store = SidStore.Get(SidJobDelivery.Pickups[at].store);
                    var b = SidUI.Button(content, item.name + "  ·  " + item.price + " coins" + (store ? "  ·  " + store.label : ""), () => Order(item, at), SidUI.Style.Tile, 22, 520, 90);
                    b.interactable = item.price <= s.coins;
                }
        }

        static void Order(SidItem item, int pickup)
        {
            var s = SidSave.State;
            if (s == null || Waiting) { SidHUD.I?.Toast(Busy(), SidUI.Coral, 4); return; }
            var store = SidStore.Get(SidJobDelivery.Pickups[pickup].store);
            if (!s.Spend(item.price, item.name + " (delivery)", store ? store.label : "Delivery")) { SidHUD.I?.Toast("Not enough coins.", SidUI.Coral, 3); return; }
            Ask(SidNetPlayer.JobKind.Delivery, (byte)pickup);
            orderItemId = item.id; orderName = item.name; orderPrice = item.price;
            SidWindows.CloseAll();
            SidAudio.Play("coin", 0.5f);
            SidHUD.I?.Toast("Ordered " + item.name + "! A courier will bring it to you.", SidUI.Gold, 4);
        }

        /// <summary>Give up the current request (refunding whatever was paid).</summary>
        public static void Cancel(bool silent = false, string why = null)
        {
            if (!Waiting) return;
            var s = SidSave.State;
            if (want == SidNetPlayer.JobKind.Checkout && s != null) foreach (var h in basket) if (h.price > 0) s.Refund(h.price, h.name);
            if (want == SidNetPlayer.JobKind.Delivery && s != null && orderPrice > 0) s.Refund(orderPrice, orderName + " (delivery)");
            bool refunded = (want == SidNetPlayer.JobKind.Checkout && basket.Any(h => h.price > 0)) || (want == SidNetPlayer.JobKind.Delivery && orderPrice > 0);
            Done();
            if (!silent) SidHUD.I?.Toast((why ?? "Cancelled.") + (refunded ? " Your coins are back in your purse." : ""), SidUI.Sea, 5);
        }
        public static void CancelAll(bool silent) => Cancel(silent);

        static string Busy() => want == SidNetPlayer.JobKind.Ride ? "You're already waiting for a player taxi."
            : want == SidNetPlayer.JobKind.Delivery ? "You're already waiting for a delivery." : "Pay for your basket first.";

        // ------------------------------------------------------------ the host's answers
        internal static void Assigned(SidNetPlayer.JobKind kind, uint s, ulong to)
        {
            if (kind != want || s != serial) return;
            if (to == SidNetPlayer.NoWorker)
            {
                if (worker != SidNetPlayer.NoWorker) SidHUD.I?.Toast(workerName + " had to stop. Finding someone else…", SidUI.Coral, 4);
                worker = SidNetPlayer.NoWorker; workerName = null; askedAt = Time.time;
                return;
            }
            worker = to;
            var p = SidNetPlayer.ById(to); workerName = p ? p.PlayerName : "A friend";
            SidHUD.I?.Toast(kind == SidNetPlayer.JobKind.Ride ? workerName + " is coming to pick you up! Wait by the road." : workerName + " is bringing your order.", SidUI.Gold, 5);
        }

        internal static void Served(SidNetPlayer.JobKind kind, uint s, ulong by)
        {
            if (kind != want || s != serial) return;
            var p = SidNetPlayer.ById(by); string who = p ? p.PlayerName : "Your friend";
            switch (kind)
            {
                case SidNetPlayer.JobKind.Ride:
                    SidHUD.I?.Toast("You've arrived at " + SidCozyData.Places[place].label + "! Press E to get out. Thanks for riding with " + who + ".", SidUI.Sea, 5);
                    break;
                case SidNetPlayer.JobKind.Checkout:
                    foreach (var h in basket) { try { h.served?.Invoke(); } catch (Exception e) { Debug.LogException(e); } }
                    SidAudio.Play("coin", 0.6f);
                    SidHUD.I?.Toast(who + " checked you out: " + string.Join(", ", basket.Select(h => h.name)) + ". Thanks for shopping!", SidUI.Sage, 5);
                    break;
                case SidNetPlayer.JobKind.Delivery:
                    if (!string.IsNullOrEmpty(orderItemId)) SidSave.State?.Add(orderItemId, 1);
                    SidAudio.Play("pickup", 0.6f);
                    SidHUD.I?.Toast(who + " delivered your " + orderName + "! It's in your bag.", SidUI.Sage, 5);
                    break;
            }
            Done();
            SidSave.Save();
        }

        // ------------------------------------------------------------ every frame
        void Update()
        {
            if (!Waiting) return;
            if (!SidOnline.InSession) { Cancel(false, "You left the online town, so your request was cancelled."); return; }
            if (want == SidNetPlayer.JobKind.Checkout)
            {
                var cash = SidJobCashier.I; var v = cash ? cash.Get(basketVenue) : null;
                if (v == null) { Cancel(true); return; }
                if (!SidJobCashier.CashierPlayer(v))
                {
                    // the player at the till went: the townsperson there checks you out
                    foreach (var h in basket) { try { h.served?.Invoke(); } catch (Exception e) { Debug.LogException(e); } }
                    SidHUD.I?.Toast("The townsperson at the till checked you out: " + string.Join(", ", basket.Select(h => h.name)) + ".", SidUI.Sage, 5);
                    Done();
                    return;
                }
                missingFor = SidRoom.Current == v.room ? 0 : missingFor + Time.deltaTime;
                if (missingFor > 4f) Cancel(false, "You left " + v.label + " without paying, so your basket went back on the shelf.");
                return;
            }
            // nobody is working that job any more (or nobody took the request for a long while)
            var job = SidNetPlayer.JobOf(want);
            missingFor = Available(job) ? 0 : missingFor + Time.deltaTime;
            if (missingFor > 20f) { Cancel(false, want == SidNetPlayer.JobKind.Ride ? "No player is driving a taxi any more." : "No player is working deliveries any more."); return; }
            if (worker == SidNetPlayer.NoWorker && Time.time - askedAt > 120f)
                Cancel(false, want == SidNetPlayer.JobKind.Ride ? "Every player taxi stayed busy. Try a town taxi instead!" : "Every courier stayed busy, so the order was cancelled.");
        }

        // ------------------------------------------------------------ the goal card and the phone
        internal static SidQuests.Goal Goal()
        {
            if (!Waiting) return default;
            var p = worker != SidNetPlayer.NoWorker ? SidNetPlayer.ById(worker) : null;
            switch (want)
            {
                case SidNetPlayer.JobKind.Ride:
                {
                    string to = place < SidCozyData.Places.Count ? SidCozyData.Places[place].label : "your stop";
                    var me = SidNetPlayer.Local;
                    bool aboard = me && p && me.InSeat && me.SeatInfo.seat > 0 && p.InSeat && p.SeatInfo.seat == 0 && p.SeatInfo.car == me.SeatInfo.car;
                    if (!p) return new SidQuests.Goal { title = "Player taxi", text = "Waiting for a free player taxi to " + to + "…" };
                    if (aboard) return new SidQuests.Goal { title = "Player taxi", text = p.PlayerName + " is driving you to " + to + "." };
                    var car = p.Drive.on != 0 ? SidNetCars.VehicleOf(p.Drive.car) : null;
                    return new SidQuests.Goal { title = "Player taxi", text = p.PlayerName + " is coming to pick you up. Wait by the road, then press E at their passenger door.", where = car ? car.transform.position : p.transform.position };
                }
                case SidNetPlayer.JobKind.Checkout:
                {
                    var cash = SidJobCashier.I; var v = cash ? cash.Get(basketVenue) : null;
                    var c = SidJobCashier.CashierPlayer(v);
                    return new SidQuests.Goal { title = "Your basket · " + basket.Sum(h => h.price) + " coins", text = "Wait at the counter: " + (c ? c.PlayerName : "the cashier") + " will check you out.", where = v != null ? v.customer : (Vector3?)null };
                }
                case SidNetPlayer.JobKind.Delivery:
                    return new SidQuests.Goal { title = "Your delivery", text = p ? p.PlayerName + " is bringing your " + orderName + "." : "Waiting for a courier to take your order (" + orderName + ")…", where = p ? p.transform.position : (Vector3?)null };
            }
            return default;
        }

        /// <summary>The phone's Jobs page: order a delivery, or cancel what you're waiting for.</summary>
        internal static void PhoneButtons(RectTransform row)
        {
            if (!SidOnline.InSession) return;
            if (Waiting)
            {
                string label = want == SidNetPlayer.JobKind.Ride ? "Cancel my ride" : want == SidNetPlayer.JobKind.Delivery ? "Cancel my order" : "Put my basket back";
                SidUI.Button(row, label, () => { Cancel(); SidPhone.Close(); }, SidUI.Style.Secondary, 22, 300, 60);
                return;
            }
            var b = SidUI.Button(row, "Order a delivery", OpenOrder, SidUI.Style.Secondary, 22, 300, 60);
            b.interactable = Available(SidJob.Delivery);
            var hint = SidUI.Label(row, Available(SidJob.Delivery) ? "A player is working deliveries." : "Ordering opens while a player works deliveries.", 19, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleLeft);
            hint.rectTransform.Size(380, 60);
        }
    }
}
