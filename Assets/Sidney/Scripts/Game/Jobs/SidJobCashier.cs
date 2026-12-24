using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The store cashier job (SidJobs).  Eight registers: Morning Tide Coffee House, The Harbour Lights (the
    /// restaurant, bar and dance floor: the town's nightclub), the Sidney Harbour Bank's middle teller, The Stitchery, the
    /// Department Store's checkout, the Sidney Library's desk, the Harbor Arcade's prize counter and Saanich Motors.
    /// <list type="bullet">
    /// <item><b>Taking the till.</b>  "Work the register" beside the counter (or the phone's Jobs page while you're in the shop)
    /// puts you behind it.  Walk away from the register, leave the shop or disconnect and the shift ends.</item>
    /// <item><b>The townsperson cashier.</b>  While no player works a register, a townsperson stands behind it (Rosa at the
    /// café during her hours, the bartender at The Harbour Lights, a townsperson elsewhere) and checks shoppers out at once.
    /// The moment a player takes the till they step away; when the player goes, they come back.  Everyone in the shop sees
    /// the same (each player publishes the register they work: SidNetPlayer.JobDuty).</item>
    /// <item><b>Customers.</b>  Townsfolk line up at the counter (up to three), so the job works alone; their queue travels
    /// with the shift (seed and serials), so everyone in the shop sees the same line.  Players shopping there while a player
    /// works the till pay at the register: their purchase waits in a basket (SidJobCustomer) until the cashier checks them out.</item>
    /// <item><b>Checking out.</b>  E at the till serves the next customer (players first), E scans each item (a bank or library
    /// request is processed), and a last E takes payment: SidJobs pays the cashier once per customer (a player's checkout is
    /// confirmed by the host first).  A townsperson left waiting too long gives up.</item>
    /// </list>
    /// The registers' spots are measured from each room's counter (the venue builders' layouts), so nothing is added to the scene.</summary>
    public class SidJobCashier : MonoBehaviour
    {
        public const int QueueMax = 3;
        const float QueueSpacing = 1.05f, LeaveRange = 4.5f, Patience = 150f;

        /// <summary>Something sold or done at a counter: its name, price and (for a player at the counter) what it gives.</summary>
        public sealed class Ware { public string name; public int price; public Action done; }

        public sealed class Venue
        {
            public string id, label, shortLabel;
            public byte index;
            /// <summary>Customers come for a service (the bank, the library): requests are processed, not scanned.</summary>
            public bool service;
            /// <summary>The counter has its own menu for players (bank, stitchery, library, arcade); the others use the shop windows.</summary>
            public bool counterMenu;
            internal Func<Venue, bool> locate;
            internal Func<List<Ware>> wares;
            public bool located;
            public Vector3 cashier, customer, toCustomers, queueDir, startSpot;
            public float cashierYaw;
            public SidRoom room; public SidStore store; public Transform root;
            internal SidInteractable startPoint, servePoint, counterPoint;
            internal SidJobActor npcCashier;
            internal readonly Dictionary<uint, SidJobActor> line = new Dictionary<uint, SidJobActor>();
            internal uint lineSeed;
            internal readonly List<Renderer> hiddenStaff = new List<Renderer>();
            internal bool staffTalkHidden;
            public Vector3 Slot(int i) => customer + queueDir * (QueueSpacing * i);
        }

        public readonly List<Venue> Venues = new List<Venue>();
        public Venue CurrentVenue { get; private set; }
        public string CurrentVenueLabel => CurrentVenue != null ? CurrentVenue.label : "";
        public static SidJobCashier I;

        // the shift (local cashier)
        uint seed, front; int waiting; float nextArrival, waitedFor, awayFor;
        sealed class Serving
        {
            public bool player; public ulong client; public uint serial; public string name, key;
            public List<(string name, int price)> items = new List<(string, int)>();
            public int scanned; public bool sent; public float sentAt;
            public int Total => items.Sum(i => i.price);
        }
        Serving current;
        readonly HashSet<(ulong, uint)> handled = new HashSet<(ulong, uint)>();
        float tick;

        void Awake()
        {
            I = this;
            Add("cafe", SidCoffeeShop.VenueName, "Morning Tide", false, false, LocateCafe, () => Catalog("cafe"));
            Add("restaurant", SidRestaurant.VenueName, "Harbour Lights", false, false, LocateRestaurant, () => Catalog("restaurant"));
            Add("bank", SidBank.VenueName, "Bank", true, true, LocateBank, BankWares);
            Add("stitchery", SidStitchery.VenueName, "Stitchery", false, true, LocateStitchery, StitcheryWares);
            Add("dept", SidDepartmentStore.VenueName, "Dept. store", false, false, LocateDept, DeptWares);
            Add("library", "Sidney Library", "Library", true, true, LocateLibrary, LibraryWares);
            Add("arcade", "Harbour Arcade", "Arcade", false, true, LocateArcade, ArcadeWares);
            // Venue indices travel over the network. Append new counters to keep existing indices stable.
            Add("dealership", "Saanich Motors", "Motors", true, false, LocateSales, () => new List<Ware>());
        }

        void Add(string id, string label, string shortLabel, bool service, bool counterMenu, Func<Venue, bool> locate, Func<List<Ware>> wares)
            => Venues.Add(new Venue { id = id, label = label, shortLabel = shortLabel, index = (byte)Venues.Count, service = service, counterMenu = counterMenu, locate = locate, wares = wares });

        public Venue Get(string id) => Venues.FirstOrDefault(v => v.id == id);
        public Venue Get(byte index) => index < Venues.Count ? Venues[index] : null;

        // ------------------------------------------------------------ where each register is
        static Vector3 Up(Vector3 p, float dy) => p + Vector3.up * dy;
        static IEnumerable<SidInteractable> Points(Component root, SidStore store)
        {
            var list = new List<SidInteractable>();
            if (root) list.AddRange(root.GetComponentsInChildren<SidInteractable>(true));
            if (store && store.room) list.AddRange(store.room.GetComponentsInChildren<SidInteractable>(true));
            return list.Distinct();
        }
        static Transform Named(Component root, SidStore store, string name)
        {
            foreach (var t in new[] { root ? root.transform : null, store && store.room ? store.room.transform : null })
                if (t) foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c;
            return null;
        }
        static void Finish(Venue v, Transform at, Vector3 cashier, float yaw, Vector3 customer, Vector3 toCustomers, Vector3 queueDir)
        {
            v.cashier = cashier; v.cashierYaw = yaw; v.customer = customer;
            v.toCustomers = SidJobs.Flat(toCustomers).normalized; v.queueDir = SidJobs.Flat(queueDir).normalized;
            var side = Vector3.Cross(Vector3.up, v.toCustomers).normalized;
            v.startSpot = customer + side * 1.3f;
            if (!v.room) v.room = SidRoom.Of(at);
            v.located = v.room;
        }

        bool LocateSales(Venue v)
        {
            var motors = SidSaanichMotorsView.I;
            if (!motors || !motors.Frame) return false;
            v.store = motors.Store; v.room = v.store.room; v.root = motors.transform;
            // SidneyPolish places the desk 2.2 m from the side and 1.6 m from the back wall.
            var frame = motors.Frame;
            Finish(v, frame, frame.TransformPoint(5.8f, 0, -5.1f), frame.eulerAngles.y,
                frame.TransformPoint(5.8f, 0, -3.35f), frame.forward, -frame.right);
            return v.located;
        }

        bool LocateCafe(Venue v)
        {
            var shop = SidCoffeeShop.I; if (!shop || !shop.store || !shop.store.keeperSpot) return false;
            v.root = shop.transform; v.store = shop.store; v.room = shop.store.room;
            var k = shop.store.keeperSpot; var dir = SidJobs.Flat(k.forward).normalized;
            Finish(v, k, k.position, k.eulerAngles.y, k.position + dir * 2.6f, dir, dir);
            return v.located;
        }
        bool LocateRestaurant(Venue v)
        {
            var r = SidRestaurant.I; if (!r) return false;
            v.root = r.transform; v.store = r.store; v.room = r.store ? r.store.room : null;
            var a = Points(r, r.store).FirstOrDefault(i => i.kind == SidKind.Shop && i.id == SidRestaurant.StoreId); if (!a) return false;
            var p = Up(a.transform.position, -1f);
            Finish(v, a.transform, p + new Vector3(-0.65f, 0, 1.5f), 180, p + new Vector3(-0.25f, 0, -1.1f), Vector3.back, Vector3.back);
            return v.located;
        }
        bool LocateBank(Venue v)
        {
            var b = SidBank.I; if (!b) return false;
            v.root = b.transform; v.store = b.store; v.room = b.store ? b.store.room : null;
            var tellers = Points(b, b.store).Where(i => i.kind == SidKind.Bank && i.id == "teller").OrderBy(i => i.transform.position.x).ToList();
            if (tellers.Count == 0) return false;
            var a = tellers[tellers.Count / 2]; var p = Up(a.transform.position, -1f);
            Finish(v, a.transform, p + new Vector3(0, 0, 2.25f), 180, p + new Vector3(0, 0, -0.35f), Vector3.back, Vector3.back);
            return v.located;
        }
        bool LocateStitchery(Venue v)
        {
            var s = SidStitchery.I; if (!s) return false;
            v.root = s.transform; v.store = s.store; v.room = s.store ? s.store.room : null;
            var a = Points(s, s.store).FirstOrDefault(i => i.kind == SidKind.Stitchery && i.id == "counter"); if (!a) return false;
            var p = Up(a.transform.position, -1f);
            // the counter stands sideways on the right, next to the exit (SidneyStitcheryRoom): the cashier behind it with
            // their back to the right wall, the line in front of it towards the middle of the shop
            var left = v.room ? v.room.transform.right : Vector3.right;              // (the left of the picture)
            Finish(v, a.transform, p - left * 2.3f, Quaternion.LookRotation(left).eulerAngles.y, p, left, left);
            return v.located;
        }
        bool LocateDept(Venue v)
        {
            var d = SidDepartmentStore.I; if (!d) return false;
            v.root = d.transform; v.store = d.store; v.room = d.store ? d.store.room : null;
            // the checkout by the entrance, measured from the cleaning section's shop point (SidneyDeptStoreRoom)
            var a = Points(d, d.store).FirstOrDefault(i => i.kind == SidKind.DepartmentStore && i.id == "cleaning"); if (!a) return false;
            var c = Up(a.transform.position, -1f) + new Vector3(-0.4f, 0, 12.6f);
            Finish(v, a.transform, c + new Vector3(1.0f, 0, 0), 270, c + new Vector3(-1.2f, 0, 0), Vector3.left, Vector3.left);
            return v.located;
        }
        bool LocateLibrary(Venue v)
        {
            var l = SidLibrary.I; if (!l) return false;
            v.root = l.transform; v.store = l.store; v.room = l.store ? l.store.room : null;
            var spot = Named(l, l.store, "Librarian's spot"); if (!spot) return false;
            var p = spot.position;
            // the circulation desk is a C: the librarian stands inside it, borrowers come to its opening
            Finish(v, spot, p + new Vector3(0, 0, -0.45f), 180, p + new Vector3(0, 0, -1.6f), Vector3.back, Vector3.back);
            return v.located;
        }
        bool LocateArcade(Venue v)
        {
            var a = SidArcade.I; if (!a) return false;
            v.root = a.transform; v.store = a.store; v.room = a.store ? a.store.room : null;
            var counter = Named(a, a.store, "Counter"); if (!counter) return false;
            var p = Up(counter.position, -0.5f);
            // the prize counter is close to the back wall: the attendant stands at its end, by the gumball machine
            Finish(v, counter, p + new Vector3(-0.05f, 0, 2.25f), 90, p + new Vector3(1.05f, 0, 1.45f), Vector3.right, Vector3.forward);
            return v.located;
        }

        bool Ready(Venue v)
        {
            if (v.located) return true;
            try { return v.locate(v); }
            catch (Exception e) { Debug.LogException(e); return false; }
        }

        // ------------------------------------------------------------ what's sold
        static List<Ware> Catalog(string shop)
            => SidCatalog.Shop(shop).Where(i => i != null).Select(i => { var item = i; return new Ware { name = item.name, price = item.price, done = () => SidSave.State?.Add(item.id, 1) }; }).ToList();

        static List<Ware> BankWares() => new List<Ware>
        {
            new Ware { name = "Balance enquiry", done = () => SidHUD.I?.Toast("Your balance: " + SidSave.State.coins.ToString("N0") + " coins.", SidUI.Gold, 4) },
            new Ware { name = "Daily bank bonus", done = () =>
                {
                    int got = SidBankAccount.CollectBonus();
                    SidHUD.I?.Toast(got > 0 ? "+" + got + " coins: today's bank bonus!" : "Today's bonus is already in your purse. Come back tomorrow!", SidUI.Gold, 4);
                } },
            new Ware { name = "Roll of shiny coins", done = () => SidHUD.I?.Toast("A neat paper roll for your coins. Very official.", SidUI.Gold, 3) },
        };
        static List<Ware> StitcheryWares() => Catalog("supplies");
        internal static readonly string[] Books = { "The Tidal Quilt", "Harbour Lights at Dusk", "Knots and Nets", "A Year of Sweet Peas", "The Lighthouse Keeper's Cat", "Stitches in Time" };
        static List<Ware> LibraryWares() => new List<Ware>
        {
            new Ware { name = "Borrow a book", done = () => SidHUD.I?.Toast("You borrowed \"" + Books[UnityEngine.Random.Range(0, Books.Length)] + "\". It's due back in two weeks!", SidUI.Sea, 4) },
            new Ware { name = "Return a book", done = () => SidHUD.I?.Toast("Book returned. Thank you!", SidUI.Sea, 3) },
            new Ware { name = "Library card", done = () => { SidSave.State?.SetFlag("library_card"); SidHUD.I?.Toast("Your very own Sidney Library card!", SidUI.Sea, 3); } },
        };
        static List<Ware> ArcadeWares() => new List<Ware>
        {
            new Ware { name = "Bag of game tokens", done = () => SidHUD.I?.Toast("A jingly bag of tokens. (The machines are free, but tokens are fun.)", SidUI.Lilac, 4) },
            new Ware { name = "Gumball", price = 10, done = () => SidHUD.I?.Toast("A cherry gumball. Chewy!", SidUI.Lilac, 3) },
            new Ware { name = "Neon sticker", price = 20, done = () => SidHUD.I?.Toast("A glow-in-the-dark invader sticker.", SidUI.Lilac, 3) },
        };
        // the checkout's everyday things (SidCheckout draws them); townsfolk's baskets come from SidCheckout.Basket
        static List<Ware> DeptWares() => SidCheckout.Catalog.Where(g => g.drawn).Select(g => new Ware { name = g.name, price = g.price }).ToList();
        static readonly string[] BankRequests = { "Deposit · 1,200 coins", "Withdrawal · 400 coins", "Balance enquiry", "New savings jar", "Change for the ferry", "Cash a cheque" };
        static readonly string[] SalesRequests = { "Explain the blue model", "Compare the red and coral models", "Prepare a quote", "Check showroom availability" };
        static readonly string[] LibraryRequests = { "Borrow: The Tidal Quilt", "Return: Knots and Nets", "Suggest: Stories", "Borrow: Harbour Lights at Dusk", "Return: A Year of Sweet Peas", "Suggest: Nature & Sea" };

        static int Hash(uint a, uint b) { unchecked { uint h = a * 2654435761u ^ (b + 0x9E3779B9u + (a << 6) + (a >> 2)); h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (int)(h & 0x7fffffff); } }

        /// <summary>A townsperson's basket (the same on every machine for the same shift and place in line).</summary>
        List<(string, int)> Basket(Venue v, uint s, uint serial)
        {
            var rng = new System.Random(Hash(s, serial));
            var list = new List<(string, int)>();
            // the Sidney Library: borrowing, returns, renewals, holds, library cards (SidLibraryDesk)
            if (v.id == SidLibrary.StoreId) return SidLibraryDesk.Basket(rng);
            if (v.service)
            {
                var pool = v.id == "bank" ? BankRequests : v.id == "dealership" ? SalesRequests : LibraryRequests;
                list.Add((pool[rng.Next(pool.Length)], 0));
                if (rng.NextDouble() < 0.3) list.Add((pool[rng.Next(pool.Length)], 0));
                return list;
            }
            // Morning Tide: a drink (made at the coffee bar, SidCoffeeBar), a drink and a pastry, or just a pastry
            if (v.id == SidCoffeeShop.StoreId)
            {
                var d = SidCoffeeBar.Menu[rng.Next(SidCoffeeBar.Menu.Length)];
                var p = SidCoffeeBar.Pastries[rng.Next(SidCoffeeBar.Pastries.Length)];
                double r = rng.NextDouble();
                if (r < 0.85) list.Add((d.name, d.price));          // 55 % a drink, 30 % both, 15 % a pastry
                if (r >= 0.55) list.Add((p.name, p.price));
                return list;
            }
            // the Department Store: everyday things, something fragile now and then, sometimes furniture (SidCheckout)
            if (v.id == SidDepartmentStore.StoreId) return SidCheckout.Basket(rng);
            var wares = v.wares();
            if (wares.Count == 0) { list.Add(("A few odds and ends", 5)); return list; }
            int n = 1 + rng.Next(Math.Min(3, wares.Count));
            for (int i = 0; i < n; i++) { var w = wares[rng.Next(wares.Count)]; list.Add((w.name, Mathf.Max(1, w.price))); }
            return list;
        }

        // ------------------------------------------------------------ who works where
        /// <summary>The player working this register: "you", another player's name, or null for the townsperson.</summary>
        public static string CashierName(Venue v)
        {
            if (v == null || !I) return null;
            if (SidJobs.Current == SidJob.Cashier && I.CurrentVenue == v) return "you";
            var p = CashierPlayer(v);
            return p ? p.PlayerName : null;
        }
        /// <summary>Another player working this register (the earliest to join when two claim it), or null.</summary>
        public static SidNetPlayer CashierPlayer(Venue v)
        {
            if (v == null || !SidOnline.InSession) return null;
            SidNetPlayer best = null;
            foreach (var p in SidNetPlayer.Working(SidJob.Cashier))
                if (p.Duty.venue == v.index && (!best || p.OwnerClientId < best.OwnerClientId)) best = p;
            return best;
        }
        /// <summary>A player (you or someone else) works this shop's till: SidGame keeps a shop open while they do.</summary>
        public static bool PlayerCashierAt(string venueId) => I && CashierName(I.Get(venueId)) != null;
        public bool PlayerInside(Venue v) => Ready(v) && v.room && SidRoom.Current == v.room;

        public bool CanStart(string venueId, out string why)
        {
            var v = Get(venueId ?? "");
            var pl = SidPlayer.I;
            why = null;
            if (v == null || !Ready(v)) { why = "That register isn't open for work."; return false; }
            if (!pl || pl.InVehicle || pl.RidingIn) { why = "Step inside " + v.label + " to work its register."; return false; }
            if (SidRoom.Current != v.room) { why = "Go inside " + v.label + " to work its register."; return false; }
            var other = CashierPlayer(v);
            if (other) { why = other.PlayerName + " is already working this register."; return false; }
            return true;
        }

        /// <summary>The phone: directions to a venue's door (you start the shift at its register).</summary>
        public void HeadTo(Venue v)
        {
            if (!Ready(v)) return;
            var door = v.store ? v.store.DoorPosition : v.customer;
            SidRoute.Start(door, v.label);
            SidHUD.I?.Toast(v.id == SidLibrary.StoreId ? "Head to Sidney Library and choose Work as a Librarian at the desk."
                : "Head to " + v.label + " and press E on \"Work the register\" beside the counter.", SidUI.Sea, 5);
        }

        // ------------------------------------------------------------ the shift
        internal void Begin(string venueId)
        {
            var v = Get(venueId);
            CurrentVenue = v;
            seed = (uint)UnityEngine.Random.Range(1, int.MaxValue); front = 1; waiting = 0; current = null; handled.Clear();
            nextArrival = Time.time + 3f; waitedFor = 0; awayFor = 0;
            StartCoroutine(TakeTill(v));
        }

        IEnumerator TakeTill(Venue v)
        {
            var pl = SidPlayer.I; var game = SidGame.I;
            if (SidHUD.I) yield return SidHUD.I.Fade(1, 0.25f);
            if (pl && SidJobs.Current == SidJob.Cashier && CurrentVenue == v)
            {
                pl.Teleport(v.cashier + Vector3.up * 0.05f, v.cashierYaw, v.room);
                pl.InInterior = true;
                if (SidCamera.I) { SidCamera.I.yaw = v.cashierYaw; SidCamera.I.pitch = 22; SidCamera.I.Snap(); }
            }
            if (SidHUD.I) yield return SidHUD.I.Fade(0, 0.35f);
            // Morning Tide's register is the coffee bar: it opens straight away
            if (v.id == SidCoffeeShop.StoreId)
            {
                if (SidJobs.Current == SidJob.Cashier && CurrentVenue == v) SidCoffeeBar.Open();
                yield break;
            }
            // and the Department Store's is the checkout
            if (v.id == SidDepartmentStore.StoreId)
            {
                if (SidJobs.Current == SidJob.Cashier && CurrentVenue == v) SidCheckout.Open();
                yield break;
            }
            // and the library's is the front desk
            if (v.id == SidLibrary.StoreId)
            {
                if (SidJobs.Current == SidJob.Cashier && CurrentVenue == v) SidLibraryDesk.Open();
                yield break;
            }
            SidHUD.I?.Toast("You're on the register at " + v.label + "! Customers line up at the counter: E serves them, scans each " + (v.service ? "request" : "item") + " and takes payment.", SidUI.Gold, 6);
        }

        internal void End()
        {
            current = null; waiting = 0;
            var v = CurrentVenue; CurrentVenue = null;
            if (SidCoffeeBar.Current) SidCoffeeBar.Current.Quit();
            if (SidCheckout.Current) SidCheckout.Current.Quit();
            if (SidLibraryDesk.Current) SidLibraryDesk.Current.Quit();
            if (v != null) SidAudio.Play(SidAudio.Done, 0.3f);
        }

        // ------------------------------------------------------------ serving (E at the till)
        internal void Use(SidInteractable it)
        {
            var id = it.id;
            if (id.StartsWith("cashier:start:", StringComparison.Ordinal)) { SidJobs.Start(SidJob.Cashier, id.Substring("cashier:start:".Length)); return; }
            if (id.StartsWith("cashier:serve:", StringComparison.Ordinal)) Serve();
        }

        void Serve()
        {
            var v = CurrentVenue;
            if (v == null || SidJobs.Current != SidJob.Cashier) return;
            if (v.id == SidCoffeeShop.StoreId) { SidCoffeeBar.Open(); return; }
            if (v.id == SidDepartmentStore.StoreId) { SidCheckout.Open(); return; }
            if (v.id == SidLibrary.StoreId) { SidLibraryDesk.Open(); return; }
            if (current == null)
            {
                current = Next(v);
                if (current == null) { SidHUD.I?.Toast("No one's waiting just now. Customers will come to the counter.", SidUI.Sea, 3); return; }
                waitedFor = 0;
                SidAudio.Play("chime_soft", 0.4f);
                Say(v, current, current.player ? "Hi! Ready to pay." : Greeting(v));
                return;
            }
            if (current.sent) return;
            if (current.scanned < current.items.Count)
            {
                var item = current.items[current.scanned++];
                SidAudio.Play(v.service ? "paper" : "pickup", 0.45f);
                var pl = SidPlayer.I; if (pl && pl.body) pl.body.Do(SidCharacter.Action.Interact);
                SidHUD.I?.Toast((v.service ? "Done: " : "Scanned: ") + item.name + (item.price > 0 ? " · " + item.price + " coins" : "") + " (" + current.scanned + " of " + current.items.Count + ")", SidUI.Sage, 2.5f);
                return;
            }
            Pay(v, current);
        }

        Serving Next(Venue v)
        {
            // players first: they're people waiting at the counter
            foreach (var p in SidOnline.InSession ? SidNetPlayer.All : Enumerable.Empty<SidNetPlayer>())
            {
                if (!p || p.IsOwner || !p.IsSpawned) continue;
                var ask = p.Ask;
                if (ask.kind != (byte)SidNetPlayer.JobKind.Checkout || ask.place != v.index || ask.serial == 0 || handled.Contains((p.OwnerClientId, ask.serial))) continue;
                var s = new Serving { player = true, client = p.OwnerClientId, serial = ask.serial, name = p.PlayerName, key = p.Key };
                var names = p.AskNote.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries);
                int n = Mathf.Max(1, ask.count);
                // their basket's prices aren't itemised: the total goes on the last line
                for (int i = 0; i < n; i++) s.items.Add((i < names.Length ? names[i] : "Item " + (i + 1), i == n - 1 ? Mathf.Max(0, ask.amount) : 0));
                return s;
            }
            if (waiting > 0)
            {
                var s = new Serving { serial = front, name = SidJobs.NameFor(Hash(seed, front)) };
                s.items.AddRange(Basket(v, seed, front));
                return s;
            }
            return null;
        }

        /// <summary>Takes the customer's payment: the coins paid now (a player's checkout is paid once the host confirms it).</summary>
        int Pay(Venue v, Serving c, bool toast = true)
        {
            SidAudio.Play("coin", 0.5f);
            if (c.player)
            {
                c.sent = true; c.sentAt = Time.time;
                handled.Add((c.client, c.serial));
                SidNetPlayer.JobDone(SidNetPlayer.JobKind.Checkout, c.client, c.serial);
                return 0;
            }
            var task = "checkout-" + v.id + "-" + seed + "-" + c.serial;
            if (InLine(v, c.serial) is SidJobActor a) a.Say(Thanks());
            int paid = SidJobs.Award(SidJob.Cashier, task + "-" + RunTag, (v.id == SidCoffeeShop.StoreId ? "Served " : "Checked out ") + c.name + (c.Total > 0 ? " (" + c.Total + " coins)" : ""), toast, v.id);
            front++; waiting = Mathf.Max(0, waiting - 1); current = null; waitedFor = 0;
            nextArrival = Mathf.Min(nextArrival, Time.time + UnityEngine.Random.Range(4f, 9f));
            return paid;
        }

        // ------------------------------------------------------------ Morning Tide's coffee bar (SidCoffeeBar)
        /// <summary>The customer at the café counter as an order for the coffee bar (the one being served, or the next in
        /// line), or null when no one is waiting.  A townsperson orders one drink; a player's basket is made into the
        /// first coffee in it (anything else goes in the bag), or handed over in a bag when it has no coffee.</summary>
        internal SidCoffeeBar.Ticket CafeTake()
        {
            var v = CurrentVenue;
            if (v == null || v.id != SidCoffeeShop.StoreId || SidJobs.Current != SidJob.Cashier) return null;
            if (current == null)
            {
                current = Next(v);
                if (current == null) return null;
                waitedFor = 0;
                Say(v, current, current.player ? "Hi! Ready to order." : CafeGreeting());
            }
            if (current.sent) return null;
            var t = new SidCoffeeBar.Ticket { who = current.name, player = current.player, serial = current.serial };
            t.face = current.player ? current.key : SidJobActor.ModelFor(Hash(seed, current.serial));
            foreach (var (name, _) in current.items)
            {
                var d = SidCoffeeBar.Find(name);
                if (d != null && t.drink == null) { t.drink = d; continue; }
                var p = SidCoffeeBar.FindPastry(name);
                if (p != null && t.pastry == null) { t.pastry = p; continue; }
                t.extras.Add(name);
            }
            // the very first customer you ever serve here asks for the simplest drink: the tutorial starts gently
            if (!current.player && SidSave.State != null && !SidSave.State.Flag("coffeebar_first")) { t.drink = SidCoffeeBar.Coffee; t.pastry = null; }
            if (t.drink == null && t.pastry == null) t.drink = current.player ? SidCoffeeBar.BagOrder : SidCoffeeBar.Coffee;
            return t;
        }

        /// <summary>The coffee bar handed the customer their order: they pay (no toast: the bar shows its own).  The coins paid.</summary>
        internal int CafeServed()
        {
            var v = CurrentVenue;
            if (v == null || current == null || current.sent || v.id != SidCoffeeShop.StoreId) return 0;
            current.scanned = current.items.Count;
            return Pay(v, current, false);
        }

        /// <summary>Townsfolk waiting behind the one being served.</summary>
        internal int WaitingBehind => Mathf.Max(0, waiting - (current != null && !current.player ? 1 : 0));

        /// <summary>While a job screen is open with no one at the counter, the next townsperson comes in soon.</summary>
        internal void Hurry()
        {
            if (waiting == 0 && current == null) nextArrival = Mathf.Min(nextArrival, Time.time + 4f);
        }

        // ------------------------------------------------------------ the Department Store's checkout (SidCheckout)
        /// <summary>The customer at the store's checkout as a ticket for the checkout screen (the one being served, or the
        /// next in line), or null when no one is waiting.  A player's purchase is paid for already.</summary>
        internal SidCheckout.Ticket DeptTake()
        {
            var v = CurrentVenue;
            if (v == null || v.id != SidDepartmentStore.StoreId || SidJobs.Current != SidJob.Cashier) return null;
            if (current == null)
            {
                current = Next(v);
                if (current == null) return null;
                waitedFor = 0;
                Say(v, current, current.player ? "Hi! Ready to check out." : Greeting(v));
            }
            if (current.sent) return null;
            var t = new SidCheckout.Ticket { who = current.name, player = current.player, prepaid = current.player, serial = current.serial };
            t.face = current.player ? current.key : SidJobActor.ModelFor(Hash(seed, current.serial));
            // the very first customer you ever check out buys two everyday things and pays by card: the tutorial starts gently
            bool first = !current.player && SidSave.State != null && !SidSave.State.Flag("checkout_first");
            var names = first ? new List<(string name, int price)> { ("Dish soap", 0), ("Tea towels", 0) } : current.items;
            int n = 0;
            foreach (var (name, price) in names)
            {
                if (n >= 4) break;
                var g = SidCheckout.FindGoods(name) ?? new SidCheckout.Goods { id = "", name = name, label = name, kind = SidCheckout.Kind.Plain, price = price, drawn = false };
                t.items.Add((g, current.player || first ? g.price : price));
                n++;
            }
            if (t.items.Count == 0) { var g = SidCheckout.FindGoods("Dish soap"); t.items.Add((g, g.price)); }
            if (!first) SidCheckout.ChoosePayment(t, new System.Random(Hash(seed ^ 0x5eed, current.serial)));
            return t;
        }

        /// <summary>The checkout handed the customer their bag: they pay (no toast: the checkout shows its own).  The coins paid.</summary>
        internal int DeptServed()
        {
            var v = CurrentVenue;
            if (v == null || current == null || current.sent || v.id != SidDepartmentStore.StoreId) return 0;
            current.scanned = current.items.Count;
            return Pay(v, current, false);
        }

        /// <summary>The job screen's coins for the customer just served: the café's or the store's.</summary>
        internal int OrderServed() => CurrentVenue?.id == SidDepartmentStore.StoreId ? DeptServed() : CurrentVenue?.id == SidLibrary.StoreId ? LibServed() : CafeServed();

        // ------------------------------------------------------------ the Sidney Library's front desk (SidLibraryDesk)
        /// <summary>The patron at the library desk as a ticket for the desk screen (the one being helped, or the next in
        /// line), or null when no one is waiting.  A player's "Borrow a book" or "Return a book" gets a book of the library's.</summary>
        internal SidLibraryDesk.Ticket LibTake()
        {
            var v = CurrentVenue;
            if (v == null || v.id != SidLibrary.StoreId || SidJobs.Current != SidJob.Cashier) return null;
            if (current == null)
            {
                current = Next(v);
                if (current == null) return null;
                waitedFor = 0;
                Say(v, current, current.player ? "Hi! Could you help me?" : Greeting(v));
            }
            if (current.sent) return null;
            var t = new SidLibraryDesk.Ticket { who = current.name, player = current.player, serial = current.serial };
            t.face = current.player ? current.key : SidJobActor.ModelFor(Hash(seed, current.serial));
            var rng = new System.Random(Hash(seed ^ 0x11b, current.serial));
            // the very first patron you ever help borrows one book: the tutorial starts gently
            bool first = !current.player && SidSave.State != null && !SidSave.State.Flag("libdesk_first");
            if (first) t.requests.Add(SidLibraryDesk.Parse("Borrow: Knots and Nets", rng));
            else
                foreach (var (name, _) in current.items)
                {
                    var r = SidLibraryDesk.Parse(name, rng);
                    if (r == null || t.requests.Count >= (current.player ? 2 : 1)) continue;   // townsfolk: one request each
                    if (r.kind == SidLibraryDesk.Kind.NewCard ? t.requests.Count > 0 : t.requests.Any(x => x.kind == SidLibraryDesk.Kind.NewCard)) continue;
                    if (r.book != null && t.requests.Any(x => x.book == r.book)) continue;
                    t.requests.Add(r);
                }
            if (t.requests.Count == 0) t.requests.Add(SidLibraryDesk.Parse("Borrow a book", rng));
            return t;
        }

        /// <summary>The desk finished the patron's requests (no toast: the desk shows its own).  The coins paid.</summary>
        internal int LibServed()
        {
            var v = CurrentVenue;
            if (v == null || current == null || current.sent || v.id != SidLibrary.StoreId) return 0;
            current.scanned = current.items.Count;
            return Pay(v, current, false);
        }

        /// <summary>The face of the townsperson behind a venue's till (the job screens' coach).</summary>
        internal static string StaffFace(string venueId)
        {
            var v = I ? I.Get(venueId) : null;
            return SidJobActor.ModelFor(Hash(7001, v != null ? (uint)v.index : 4u));
        }

        static string CafeGreeting() { var l = new[] { "Morning! I'd like to order, please.", "Hi! Something warm, please.", "Hello! I know just what I want." }; return l[UnityEngine.Random.Range(0, l.Length)]; }
        static readonly string RunTag = Guid.NewGuid().ToString("N").Substring(0, 6);

        /// <summary>The host confirmed (or refused) a player's checkout.</summary>
        internal void NetPaid(ulong customer, uint serial)
        {
            var p = SidNetPlayer.ById(customer);
            string name = p ? p.PlayerName : "a friend";
            SidJobs.Award(SidJob.Cashier, "checkout-" + (p ? p.Key : customer.ToString()) + "-" + serial, "Checked out " + name, true, CurrentVenue?.id ?? "");
            if (current != null && current.player && current.client == customer && current.serial == serial) current = null;
        }
        internal void NetRefused(ulong customer, uint serial)
        {
            handled.Remove((customer, serial));              // they can be served again once they're back at the counter
            if (current != null && current.player && current.client == customer && current.serial == serial)
            {
                SidHUD.I?.Toast("Couldn't check out " + current.name + ": they've left the counter.", SidUI.Coral, 4);
                current = null;
            }
        }

        static SidJobActor InLine(Venue v, uint serial) => v.line.TryGetValue(serial, out var a) ? a : null;
        void Say(Venue v, Serving c, string text) { if (!c.player && InLine(v, c.serial) is SidJobActor a) a.Say(text); }
        static string Greeting(Venue v)
        {
            var lines = v.service ? new[] { "Hello! I'd like some help, please.", "Good day! Just a quick one." } : new[] { "Hi! Just these, please.", "Hello! This is everything.", "Morning! Ready when you are." };
            return lines[UnityEngine.Random.Range(0, lines.Length)];
        }
        static string Thanks() { var l = new[] { "Thank you!", "Lovely, thanks!", "Have a nice day!", "See you soon!" }; return l[UnityEngine.Random.Range(0, l.Length)]; }

        // ------------------------------------------------------------ the counter (players shopping)
        internal void UseCounter(SidInteractable it) => OpenCounter(it.id.Substring("counter:".Length));

        /// <summary>A venue's counter for a shopper: its menu, served by the townsperson at the till (at once) or by the player
        /// working it (the purchase waits in your basket until they check you out).</summary>
        public static void OpenCounter(string venueId)
        {
            var self = I; var v = self ? self.Get(venueId) : null; var s = SidSave.State;
            if (v == null || s == null || !SidGame.I || SidGame.I.Mode != SidGame.GameMode.Play) return;
            if (SidJobs.Current == SidJob.Cashier && self.CurrentVenue == v) { SidHUD.I?.Toast("You're the one behind the till! Press E at the register to serve.", SidUI.Sea, 3); return; }
            var cashier = CashierPlayer(v);
            var wares = v.wares();
            string who = cashier ? cashier.PlayerName + " is at the register: choose, then wait at the counter to be checked out." : "The townsperson at the register will help you.";
            var body = SidUI.Modal(v.label, out var root, 1180, 720, who + "  You have " + s.coins.ToString("N0") + " coins.", SidWindows.CloseTop);
            SidGame.I.SetMode(SidGame.GameMode.Window);
            SidWindows.Track(root);
            SidAudio.Play("ui_open", 0.5f, true);
            var view = SidUI.Scroll(body, out var content); view.Fill();
            var grid = content.gameObject.AddComponent<UnityEngine.UI.GridLayoutGroup>();
            grid.cellSize = new Vector2(520, 96); grid.spacing = new Vector2(16, 14); grid.constraint = UnityEngine.UI.GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 2;
            SidUI.Fit(content);
            foreach (var w in wares)
            {
                var ware = w;
                var b = SidUI.Button(content, ware.name + "  ·  " + (ware.price > 0 ? ware.price + " coins" : "free"), () => BuyAtCounter(v, ware), SidUI.Style.Tile, 24, 520, 96);
                b.interactable = ware.price <= s.coins;
            }
        }

        static void BuyAtCounter(Venue v, Ware w)
        {
            var s = SidSave.State; if (s == null) return;
            if (w.price > 0 && !s.Spend(w.price, w.name, v.label)) { SidHUD.I?.Toast("Not enough coins for the " + w.name.ToLowerInvariant() + ".", SidUI.Coral, 3); SidAudio.Play("ui_error", 0.5f, true); return; }
            var done = w.done ?? (() => { });
            if (SidJobCustomer.Hold(v.id, w.name, w.price, v.label, done)) { SidWindows.CloseAll(); return; }
            SidAudio.Play(w.price > 0 ? "coin" : "chime_soft", 0.5f);
            done();
            if (w.price > 0) SidHUD.I?.Toast("Bought: " + w.name + ".", SidUI.Sage, 2.5f);
            SidWindows.CloseAll();
        }

        // ------------------------------------------------------------ every frame
        void Update()
        {
            var g = SidGame.I;
            if (!g || !g.Started) return;
            if ((tick -= Time.deltaTime) <= 0)
            {
                tick = 0.25f;
                foreach (var v in Venues) Keep(v);
            }
            if (SidJobs.Current == SidJob.Cashier && CurrentVenue != null) Shift(CurrentVenue);
        }

        /// <summary>The townsperson at this shop's till, if one stands there now (the tutorial and the checks).</summary>
        internal static SidJobActor Attendant(string venueId) { var v = I ? I.Get(venueId) : null; return v != null && v.npcCashier && v.npcCashier.Shown ? v.npcCashier : null; }
        /// <summary>Bring the townsperson to the till at once (the tutorial's slides).</summary>
        internal static void Attend(string venueId) { var v = I ? I.Get(venueId) : null; if (v != null) I.Keep(v); }

        /// <summary>Points, the townsperson cashier and the line of customers, for the shop you're in.</summary>
        void Keep(Venue v)
        {
            if (!Ready(v)) return;
            bool here = SidRoom.Current == v.room;
            EnsurePoints(v);
            if (!here)
            {
                RestoreStaff(v);
                if (v.npcCashier) { Destroy(v.npcCashier.gameObject); v.npcCashier = null; }
                ClearLine(v);
                return;
            }
            // the townsperson at the till steps away while a player works it
            ShowStaff(v, CashierName(v) == null);
            // the line: from our own shift, or from the player working here
            uint s = 0, f = 0; int n = 0;
            if (SidJobs.Current == SidJob.Cashier && CurrentVenue == v) { s = seed; f = front; n = waiting; }
            else { var p = CashierPlayer(v); if (p) { s = p.Duty.seed; f = p.Duty.front; n = Mathf.Min(QueueMax, p.Duty.queue); } }
            SyncLine(v, s, f, n);
        }

        void EnsurePoints(Venue v)
        {
            var parent = v.room ? v.room.transform : null;
            if (!v.startPoint)
                v.startPoint = SidJobs.Point("cashier:start:" + v.id, v.id == SidLibrary.StoreId ? "Work as a Librarian" : "Work the register", StartLabel(v),
                    parent, Up(v.startSpot, 1f), 1.2f, () => !(SidJobs.Current == SidJob.Cashier && CurrentVenue == v) && CashierPlayer(v) == null);
            if (!v.servePoint)
                v.servePoint = SidJobs.Point("cashier:serve:" + v.id, "Serve", "", parent, Up(v.cashier, 1f), 1.4f, () => SidJobs.Current == SidJob.Cashier && CurrentVenue == v);
            if (!v.counterPoint && v.id == "arcade")
                v.counterPoint = SidJobs.Point("counter:" + v.id, "Prize counter", "", parent, Up(v.customer, 1f), 1.4f, () => !(SidJobs.Current == SidJob.Cashier && CurrentVenue == v));
            if (v.counterPoint) v.counterPoint.label = CashierPlayer(v) is SidNetPlayer cp ? cp.PlayerName : "tokens and treats";
            v.startPoint.label = StartLabel(v);
        }

        /// <summary>What follows "Work the register" on the prompt: the shop, and what a customer pays.  Morning Tide's, The
        /// Stitchery's and The Harbour Lights' are the shop's name alone: their rooms are seen whole from a fixed camera
        /// (SidCoffeeShopView, SidStitcheryView, SidRestaurantView), where the long line ran out of its pill beside the
        /// pointer.</summary>
        static string StartLabel(Venue v) =>
            v.id == SidCoffeeShop.StoreId || v.id == SidStitchery.StoreId || v.id == SidRestaurant.StoreId ? v.shortLabel
                : v.shortLabel + " · " + SidJobs.CounterPay(v.id) + " coins a customer";

        void ShowStaff(Venue v, bool on)
        {
            var staff = Staff(v);
            if (staff != null)
            {
                if (on) RestoreStaff(v);
                else
                {
                    foreach (var r in staff) if (r && r.enabled) { r.enabled = false; if (!v.hiddenStaff.Contains(r)) v.hiddenStaff.Add(r); }
                    if (v.id == "cafe" && Rosa() is SidNPC rosa && rosa.talkPoint && rosa.talkPoint.enabled) { rosa.talkPoint.enabled = false; v.staffTalkHidden = true; }
                }
                if (v.npcCashier) { Destroy(v.npcCashier.gameObject); v.npcCashier = null; }
                return;
            }
            if (!v.npcCashier && on)
            {
                v.npcCashier = SidJobActor.Spawn(Hash(7001, v.index), "Cashier", v.cashier, v.cashierYaw, v.room ? v.room.transform : null);
                if (v.npcCashier) v.npcCashier.name = "Job cashier " + v.id;
            }
            if (v.npcCashier) v.npcCashier.Show(on);
        }

        /// <summary>Show the shop's own staff again (and put Rosa's "talk" back), after a player's shift or when you leave.</summary>
        static void RestoreStaff(Venue v)
        {
            foreach (var r in v.hiddenStaff) if (r) r.enabled = true;
            v.hiddenStaff.Clear();
            if (v.staffTalkHidden) { v.staffTalkHidden = false; var rosa = Rosa(); if (rosa && rosa.talkPoint) rosa.talkPoint.enabled = !rosa.atHome; }
        }

        static SidNPC Rosa() => SidNPC.All.FirstOrDefault(n => n && n.person != null && n.person.shop == "cafe");

        /// <summary>The shop's own staff at the till (Rosa at the café while she's at work, the bartender), or null.</summary>
        static List<Renderer> Staff(Venue v)
        {
            if (v.id == "cafe")
            {
                var rosa = Rosa();
                var list = new List<Renderer>();
                if (rosa && rosa.InsideStore && !rosa.atHome) list.AddRange(rosa.GetComponentsInChildren<Renderer>(true));
                return list;            // the café never gets a stand-in: outside Rosa's hours it is closed
            }
            if ((v.id == "restaurant" || v.id == "dealership") && v.room)
            {
                var list = new List<Renderer>();
                foreach (var e in v.room.GetComponentsInChildren<SidExtra>(true)) if (e && e.work) list.AddRange(e.GetComponentsInChildren<Renderer>(true));
                if (list.Count > 0) return list;
            }
            return null;
        }

        void SyncLine(Venue v, uint s, uint f, int n)
        {
            if (s != v.lineSeed)
            {
                // the shift ended: the line walks out; a new shift starts a new line
                if (s == 0) { foreach (var a in v.line.Values) if (a) a.Leave(v.toCustomers, 6f); v.line.Clear(); }
                else ClearLine(v);
                v.lineSeed = s;
            }
            if (s == 0) return;
            foreach (var serial in v.line.Keys.ToList())
            {
                if (serial >= f && serial < f + n) continue;
                var a = v.line[serial]; v.line.Remove(serial);
                if (a) a.Leave(v.toCustomers + v.queueDir * 0.3f, 6f);
            }
            for (int i = 0; i < n; i++)
            {
                uint serial = f + (uint)i;
                var spot = v.Slot(i);
                if (!v.line.TryGetValue(serial, out var a) || !a)
                {
                    var from = v.Slot(QueueMax) + v.toCustomers * 1.5f;
                    a = SidJobActor.Spawn(Hash(s, serial), SidJobs.NameFor(Hash(s, serial)), from, Quaternion.LookRotation(-v.queueDir).eulerAngles.y, v.room ? v.room.transform : null);
                    if (!a) continue;
                    v.line[serial] = a;
                    var cashierAt = v.cashier;
                    a.WalkTo(spot, () => a.Face(cashierAt));
                }
                else if (!a.Walking && !a.Leaving && SidJobs.FlatDistance(a.transform.position, spot) > 0.2f)
                {
                    var cashierAt = v.cashier; var actor = a;
                    a.WalkTo(spot, () => actor.Face(cashierAt), 1.0f);
                }
            }
        }

        static void ClearLine(Venue v)
        {
            foreach (var a in v.line.Values) if (a) Destroy(a.gameObject);
            v.line.Clear(); v.lineSeed = 0;
        }

        void Shift(Venue v)
        {
            var pl = SidPlayer.I;
            // another player took this till first (two claimed it at once): theirs it is
            var other = CashierPlayer(v);
            if (other && SidNetPlayer.Local && other.OwnerClientId < SidNetPlayer.Local.OwnerClientId) { SidJobs.Stop(other.PlayerName + " is already working this register."); return; }
            // walking off ends the shift (the townsperson comes back)
            bool away = !pl || SidRoom.Current != v.room || SidJobs.FlatDistance(pl.transform.position, v.cashier) > LeaveRange;
            awayFor = away ? awayFor + Time.deltaTime : 0;
            if (awayFor > 2.5f) { SidJobs.Stop("You left the register, so a townsperson is back at the till. " + (SidJobs.ShiftTasks > 0 ? SidJobs.ShiftTasks + " customers, " + SidJobs.ShiftEarned + " coins earned." : "")); return; }
            // townsfolk come in now and then
            if (waiting < QueueMax && Time.time > nextArrival)
            {
                waiting++;
                nextArrival = Time.time + UnityEngine.Random.Range(9f, 20f);
                if (waiting == 1 && current == null && !SidCoffeeBar.IsOpen && !SidCheckout.IsOpen && !SidLibraryDesk.IsOpen)
                    SidHUD.I?.Toast(SidJobs.NameFor(Hash(seed, front)) + " is at the counter. Press E to " + (v.id == SidCoffeeShop.StoreId ? "open the coffee bar." : v.id == SidDepartmentStore.StoreId ? "open the checkout." : v.id == SidLibrary.StoreId ? "open the front desk." : "serve them."), SidUI.Gold, 3);
            }
            if (waiting >= QueueMax) nextArrival = Mathf.Max(nextArrival, Time.time + 6f);
            // the first in line gives up if nobody serves them
            bool frontServed = current != null && !current.player && current.serial == front;
            if (waiting > 0 && !frontServed)
            {
                waitedFor += Time.deltaTime;
                if (waitedFor > Patience)
                {
                    if (InLine(v, front) is SidJobActor a) a.Say("I'll come back later!");
                    SidHUD.I?.Toast(SidJobs.NameFor(Hash(seed, front)) + " got tired of waiting and left.", SidUI.Coral, 3);
                    front++; waiting--; waitedFor = 0;
                }
            }
            else if (waiting == 0) waitedFor = 0;
            if (current != null && current.sent && Time.time - current.sentAt > 8f) current = null;     // no word from the host
            if (current != null && current.player && !current.sent)
            {
                var p = SidNetPlayer.ById(current.client);
                if (!p || p.Ask.serial != current.serial) { SidHUD.I?.Toast(current.name + " left the counter.", SidUI.Coral, 3); current = null; }
            }
            // the till's prompt says what E does next
            var sp = v.servePoint;
            if (sp && (v.id == SidCoffeeShop.StoreId || v.id == SidDepartmentStore.StoreId || v.id == SidLibrary.StoreId))
            {
                int n = waiting + (current != null && current.player ? 1 : 0);
                string who = v.id == SidLibrary.StoreId ? (n == 1 ? " patron" : " patrons") : (n == 1 ? " customer" : " customers");
                sp.verb = v.id == SidCoffeeShop.StoreId ? "Coffee bar" : v.id == SidLibrary.StoreId ? "Front desk" : "Checkout"; sp.label = n > 0 ? n + who + " waiting" : "no one waiting";
            }
            else if (sp)
            {
                if (current == null)
                {
                    var next = Next(v);
                    sp.verb = next != null ? "Serve" : "Register"; sp.label = next != null ? next.name + (next.player ? " (player)" : "") : "no one waiting";
                }
                else if (current.sent) { sp.verb = "Taking payment"; sp.label = current.name; }
                else if (current.scanned < current.items.Count) { sp.verb = v.service ? "Process" : "Scan"; sp.label = current.items[current.scanned].name + " (" + (current.scanned + 1) + " of " + current.items.Count + ")"; }
                else { sp.verb = "Take payment"; sp.label = (current.Total > 0 ? current.Total + " coins · " : "") + current.name; }
            }
        }

        // ------------------------------------------------------------ for the goal card and the network
        internal SidQuests.Goal Goal()
        {
            var v = CurrentVenue; if (v == null) return default;
            string text;
            if (v.id == SidCoffeeShop.StoreId)
                text = SidCoffeeBar.IsOpen ? "Make each customer's order at the coffee bar: the order ticket shows the next step. Quick, happy customers tip."
                    : "Press E at the register to open the coffee bar and make the next order.";
            else if (v.id == SidDepartmentStore.StoreId)
                text = SidCheckout.IsOpen ? "Check out each customer: scan, pack (wrap the fragile things, stamp furniture for delivery), take payment, hand over the bag. Quick, happy customers tip."
                    : "Press E at the register to open the checkout and serve the next customer.";
            else if (v.id == SidLibrary.StoreId)
                text = SidLibraryDesk.IsOpen ? "Help each patron at the front desk: stamp and lend books, put returns on the cart by colour, suggest a good read. Quick, happy visits earn a bonus."
                    : "Press E at the desk to open the front desk and help the next patron.";
            else if (current == null)
            {
                var next = Next(v);
                text = next == null ? "Wait behind the register at " + v.label + ". Customers will line up at the counter."
                    : next.name + (next.player ? " (a player)" : "") + " is next in line. Press E to serve them.";
            }
            else if (current.sent) text = "Taking " + current.name + "'s payment…";
            else if (current.scanned < current.items.Count) text = (v.service ? "Process " : "Scan ") + current.name + "'s " + (v.service ? "requests" : "items") + ": press E for each one (" + current.scanned + " of " + current.items.Count + " done).";
            else text = "Press E to take payment" + (current.Total > 0 ? ": " + current.Total + " coins" : "") + " from " + current.name + ".";
            return new SidQuests.Goal { title = SidJobs.Heading(SidJob.Cashier), text = text, where = v.customer };
        }

        internal SidNetPlayer.JobDuty Duty()
            => CurrentVenue == null ? new SidNetPlayer.JobDuty { job = (byte)SidJob.Cashier }
                : new SidNetPlayer.JobDuty { job = (byte)SidJob.Cashier, venue = CurrentVenue.index, queue = (byte)Mathf.Clamp(waiting, 0, QueueMax), seed = seed, front = front };

        /// <summary>Automated checks: where each register's spots are, and whether they're in the shop's room.</summary>
        internal string Describe(Venue v) => Ready(v) ? v.id + ": cashier " + v.cashier.ToString("F2") + " customer " + v.customer.ToString("F2") + " room " + (v.room ? v.room.name : "none") : v.id + ": not found";
    }
}
