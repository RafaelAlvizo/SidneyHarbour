using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Actions in the room. A pin can have a model to follow or an authored point in the fixed view.</summary>
    internal sealed class SidLocationOptions
    {
        internal Vector3 point;
        internal SidInteractable target;
        internal string label, title;
        internal bool job, external;
        internal (string label, Action run)[] choices;

        internal SidLocationOptions(Vector3 at, string label, string title, params (string, Action)[] choices)
        {
            point = at; this.label = label; this.title = title; this.choices = choices;
        }

        static void Note(string text) => SidHUD.I?.Toast(text, SidUI.Sea, 5);

        static void Use(SidInteractable it)
        {
            var pl = SidPlayer.I;
            if (!pl || !it || !it.isActiveAndEnabled || it.occupied || !it.Available || SidRoomView.Hidden(HomeAnchor(it)))
            { Note("That spot is no longer available."); return; }
            if (pl.IsSeated) pl.Stand();
            pl.Click.GoUse(it);
        }

        static SidLocationOptions Job(Vector3 at, string store, string role, string title)
        {
            void Start()
            {
                if (SidJobs.Current == SidJob.Cashier && SidJobCashier.I && SidJobCashier.I.CurrentVenue?.id == store)
                {
                    if (store == SidCoffeeShop.StoreId) { SidCoffeeBar.Open(); return; }
                    if (store == SidDepartmentStore.StoreId) { SidCheckout.Open(); return; }
                    if (store == SidLibrary.StoreId) { SidLibraryDesk.Open(); return; }
                    Note("You're already working here. Press E at the counter to serve the next customer."); return;
                }
                SidJobs.Start(SidJob.Cashier, store);
            }
            void Details() => SidWindows.Confirm(title, (store == SidCoffeeShop.StoreId
                ? "Make coffee behind the counter: a cup of coffee, a latte or a mocha, and pastries from the platter, step by step from the order ticket (Rosa shows you how). Happy customers tip. Earn "
                : store == SidDepartmentStore.StoreId
                ? "Run the checkout: swipe each thing over the scanner, wrap the fragile ones, stamp furniture for home delivery, take card or cash (and count the change) and hand over the bag (Morgan shows you how). Happy customers tip. Earn "
                : store == SidLibrary.StoreId
                ? "Run the front desk: stamp due dates and lend books, put returns on the cart by colour, and suggest a good read (Rowan shows you how). Quick, happy visits earn a bonus. Earn "
                : "Work at the counter. Press E to greet a customer, process each request and finish the sale. Earn ") +
                SidJobs.PayFor(SidJob.Cashier) + " coins per customer. End the shift from Jobs on your phone.", "Start a Shift", Start, "Close", null);
            return new SidLocationOptions(at, "Work as a " + role, title, ("Start a Shift", Start), ("View Job Details", Details)) { job = true };
        }

        static SidLocationOptions Seats(Vector3 at, string title, IEnumerable<SidInteractable> seats, bool circle = false)
        {
            void Sit()
            {
                var seat = seats.Where(i => i && i.isActiveAndEnabled && i.seat && !i.occupied && i.Available && !SidRestaurant.Busy(i))
                    .OrderBy(i => (i.seat.position - at).sqrMagnitude).FirstOrDefault();
                if (seat) Use(seat); else Note("All the seats here are taken.");
            }
            void People()
            {
                var names = SidNetPlayer.All.Where(p => p && p.IsSpawned && !p.IsOwner && (p.transform.position - at).sqrMagnitude < 16)
                    .Select(p => p.PlayerName).ToArray();
                Note(names.Length == 0 ? "You're the first one at the reading circle." : "At the reading circle · " + string.Join(", ", names));
            }
            return circle
                ? new SidLocationOptions(at, "Join the Reading Circle", title, ("Take a Seat", Sit), ("See Who's Here", People))
                : new SidLocationOptions(at, "Take a Seat", title, ("Sit Down", Sit), ("Invite a Friend", SidInviteView.OpenPicker));
        }

        static SidLocationOptions Books(Vector3 at, string label, string title, int first, bool collection = false)
        {
            void Details()
            {
                var books = SidJobCashier.Books;
                Note(collection ? string.Join(" · ", books) : title + " · " + books[first] + " and " + books[first + 1] + ". Loans last two weeks.");
            }
            return new SidLocationOptions(at, label, title, ("Borrow a Book", () => SidJobCashier.OpenCounter("library")),
                (collection ? "View Collection" : "View Book Details", Details));
        }

        static SidLocationOptions Car(Vector3 at, string model)
        {
            void Enquire() => SidWindows.Confirm("Saanich Motors", "The " + model + " is on display only. Car purchases aren't available yet. You can visit the sales desk for a souvenir.",
                "Sales Desk", () => SidShops.Open("dealership"), "Close", null);
            return new SidLocationOptions(at, "See Car Options", "Car Options", ("Buy this Car", Enquire),
                ("View Car Details", () => Note("Saanich Motors · " + model + " · Showroom model, display only.")));
        }

        // Convert the supplied artwork's pin tips into room coordinates once. Project them through
        // the live camera thereafter, including when a narrower screen moves the camera back.
        internal static List<SidLocationOptions> Reference(string id, SidRoom room)
        {
            const float aspect = 1917f / 1020f;
            Vector3 eye; Quaternion rot;
            float floor = room.transform.position.y;
            switch (id)
            {
                case "cafe": SidCoffeeShopView.I.Pose(aspect, out eye, out rot); break;
                case "library":
                    if (!SidLibraryView.I) return null;          // (the checks switch the view off)
                    SidLibraryView.I.Pose(aspect, out eye, out rot); break;
                case "dealership":
                    var motors = SidSaanichMotorsView.I;
                    motors.Pose(aspect, out eye, out rot); floor = motors.Frame.position.y; break;
                default: return null;
            }
            Vector3 At(float x, float y, float height = 1)
            {
                float t = Mathf.Tan(18 * Mathf.Deg2Rad); // all three reference lenses have a vertical FOV of 36°
                var ray = rot * new Vector3((2 * x - 1917) / 1020 * t, (1 - 2 * y / 1020) * t, 1);
                return eye + ray * ((floor + height - eye.y) / ray.y);
            }
            var items = room.GetComponentsInChildren<SidInteractable>();
            var seats = items.Where(i => i.id == "seat" && i.seat).ToList();
            if (id == "cafe")
            {
                var counter = items.FirstOrDefault(i => i.kind == SidKind.Shop && i.id == id);
                return new List<SidLocationOptions>
                {
                    Seats(At(584,526,.6f), "Coffee Table", seats.Where(i => i.label == "Sofa" || i.label == "Armchair")),
                    Job(At(733,335), id, "Barista", "Barista Job"),
                    new SidLocationOptions(At(1131,352), "See Menu", "Café Menu",
                        ("Order a Coffee", () => SidGame.I.OpenShop(counter, "coffee")),
                        ("Order a Pastry", () => SidGame.I.OpenShop(counter, "scone"))),
                    Seats(At(1425,600,.6f), "Window Table", seats.Where(i => i.label == "Chair"))
                };
            }
            if (id == "dealership") return new List<SidLocationOptions>
            {
                Car(At(578,479), "blue car"), Job(At(585,380), id, "Salesperson", "Sales Job"),
                Car(At(958,422), "red car"), Car(At(1344,485), "coral car")
            };
            void Clue()
            {
                var display = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Mystery && i.id == "display");
                if (display) SidMystery.Use(display); else SidMystery.UseBoard();
            }
            return new List<SidLocationOptions>
            {
                new SidLocationOptions(At(421,561), "Join the Mystery Club", "Mystery Club",
                    ("Inspect the Clue", Clue), ("View Club Board", () => SidMystery.UseBoard())),
                Books(At(660,522), "Browse New Arrivals", "New Arrivals", 0),
                Seats(At(958,423,.6f), "Reading Circle", seats.Where(i => i.label == "Armchair"), true),
                Books(At(1293,531), "Browse Staff Picks", "Staff Picks", 2),
                Books(At(1333,253,2), "Browse the Shelf", "Bookshelf", 4, true),
                Job(At(1539,664), id, "Librarian", "Librarian Job")
            };
        }

        // These fixtures normally accept clicks only over their model. Their pins are an
        // additional explicit hit area, with the same menu/link after confirmation.
        internal static bool Available(SidInteractable it) =>
            it.kind == SidKind.Stitchery && it.id == SidStitchery.DesignsPoint ||
            it.kind == SidKind.Shop && it.id == SidRestaurant.StoreId || SidBookstore.IsBooks(it) || it.Available;

        /// <summary>Used through its pin alone (SH-070): the fishing spots, whose "Go Fishing" pin replaced the old
        /// "Click · Fish" card and hover bubble.  (The automated runs' classic keyboard camera has no pins: E there.)</summary>
        internal static bool PinOnly(SidInteractable it) => it.kind == SidKind.Fishing && SidPov.Click;

        internal static bool Outdoor(SidInteractable it) => it.kind == SidKind.Fishing || it.kind == SidKind.Landmark ||
            it.kind == SidKind.Shop || it.kind == SidKind.Taxi && it.id != "ride" ||
            it.kind == SidKind.Door && it.verb == "Go down"; // roof garden lift

        /// <summary>Where a thing in a home is: the middle of its piece of furniture (the TV, not the spot in front of
        /// it where you stand to watch), or the thing itself.  Decides which room's pins it joins.</summary>
        internal static Vector3 HomeAnchor(SidInteractable it)
        {
            var f = it ? it.GetComponentInParent<SidFurniture>() : null;
            return f ? f.transform.TransformPoint(f.bounds.center) : it ? it.transform.position : Vector3.zero;
        }

        static Bounds WorldBounds(SidFurniture f)
        {
            var b = f.bounds; var w = new Bounds(f.transform.TransformPoint(b.center), Vector3.zero);
            for (int c = 0; c < 8; c++)
                w.Encapsulate(f.transform.TransformPoint(new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z)));
            return w;
        }

        static string Title(string verb) =>
            string.Join(" ", verb.Split(' ').Select(w => w.Length > 0 && (w.Length > 2 || w == "TV") ? char.ToUpperInvariant(w[0]) + w.Substring(1) : w));

        /// <summary>Inside a home: one pin per thing you can do something with, sitting right over it.  A piece with
        /// several uses (the stove: Cook and Make tea; the bed: Sleep and Sit) gets one pin with a choice; plain seats
        /// (sofas, chairs) get none, since a click on the seat itself sits down, so a decorated room doesn't fill up
        /// with pins.  A pin with one use does it on the first click (SidLocationPins.Select).</summary>
        static void UseAtHome(SidInteractable it)
        {
            // a piece standing against an inner wall can have its use spot in the room behind (a TV backed onto the
            // bedroom): use it from this room rather than walking round into the other one
            if (it && it.isActiveAndEnabled && !it.occupied && it.Available && !it.seat &&
                SidRoomView.Hidden(it.transform.position) && !SidRoomView.Hidden(HomeAnchor(it)))
            {
                var pl = SidPlayer.I;
                if (pl && pl.IsSeated) pl.Stand();
                SidGame.I.Interact(it);
                return;
            }
            Use(it);
        }

        static List<SidLocationOptions> Home(List<SidInteractable> items, SidLocationView view)
        {
            var pins = new List<SidLocationOptions>();
            var groups = new List<(SidFurniture piece, List<SidInteractable> things)>();
            foreach (var it in items)
            {
                if (!it || it.kind == SidKind.Npc || it.kind == SidKind.Handshake || it.kind == SidKind.Job || it.kind == SidKind.Tutorial ||
                    it.kind == SidKind.Mystery || !Available(it)) continue;
                if (it.kind == SidKind.Door && (!it.target || it == view.exit || it == SidHouseSecurity.CurrentExit)) continue;
                var f = it.GetComponentInParent<SidFurniture>();
                int at = f ? groups.FindIndex(g => g.piece == f) : -1;
                if (at >= 0) groups[at].things.Add(it); else groups.Add((f, new List<SidInteractable> { it }));
            }
            foreach (var (piece, things) in groups)
            {
                var uses = things.Where(i => i.kind != SidKind.Seat && i.id != "home_seat").ToList();
                if (uses.Count == 0) continue;                       // a sofa or a chair: click it to sit
                var seats = things.Where(i => i.seat && (i.kind == SidKind.Seat || i.id == "home_seat")).ToList();
                var first = uses[0];
                string title = piece ? SidCatalog.Name(piece.item) : string.IsNullOrEmpty(first.label) ? first.verb : first.label;
                if (string.IsNullOrEmpty(title)) title = "Use";
                var choices = uses.Select(i => { var u = i; return (string.IsNullOrEmpty(u.verb) ? "Use" : u.verb, (Action)(() => UseAtHome(u))); }).ToList();
                if (seats.Count > 0 && choices.Count > 0)
                    choices.Add(("Sit down", () =>
                    {
                        var seat = seats.FirstOrDefault(i => i && i.isActiveAndEnabled && !i.occupied && i.Available);
                        if (seat) Use(seat); else Note("Someone is already sitting there.");
                    }));
                string label;
                if (choices.Count > 1) { label = string.IsNullOrEmpty(first.label) ? title : first.label; choices = choices.Select(c => (Title(c.Item1), c.Item2)).ToList(); }
                else
                {
                    string verb = choices[0].Item1, thing = string.IsNullOrEmpty(first.label) ? "" : SidDecorPlacement.Lower(first.label);
                    label = verb.Contains(' ') || thing == "" ? verb : first.kind == SidKind.Sewing ? "Sew at the " + thing : verb + " the " + thing;
                }
                Vector3 point;
                if (piece) { var b = WorldBounds(piece); point = new Vector3(b.center.x, b.max.y + .15f, b.center.z); }
                else point = view.HasMarker(first) ? view.MarkerWorld(Array.IndexOf(view.markers, first)) : SidClickProxy.BubblePoint(first);
                pins.Add(new SidLocationOptions(point, label, title, choices.ToArray()) { target = first });
            }
            return pins;
        }

        internal static List<SidLocationOptions> FromTargets(List<SidInteractable> items, SidLocationView view, SidJobCashier.Venue venue)
        {
            // (a home's Decorate / Avatar / Rooms are the corner buttons, not a pin in the middle of the room)
            if (view && view.home != null) return Home(items, view);
            var pins = new List<SidLocationOptions>();
            if (venue != null)
            {
                string role = venue.id == "bank" ? "Teller" : venue.id == "restaurant" ? "Bartender" : "Cashier";
                pins.Add(Job(venue.cashier + Vector3.up * 1.85f, venue.id, role, role + " Job"));
            }
            var seats = items.Where(i => i.seat && (i.id == "seat" || i.kind == SidKind.Seat)).ToList();
            while (seats.Count > 0)
            {
                var first = seats[0];
                var group = seats.Where(s => s.label == first.label && (s.transform.position - first.transform.position).sqrMagnitude < 9).ToList();
                seats.RemoveAll(group.Contains);
                var at = group.Aggregate(Vector3.zero, (sum, s) => sum + s.seat.position) / group.Count;
                pins.Add(Seats(at + Vector3.up, first.label, group));
            }
            foreach (var it in items)
            {
                if (it.kind == SidKind.Seat || it.id == "seat" || it.kind == SidKind.Npc || it.kind == SidKind.Handshake ||
                    it.kind == SidKind.Job || it.kind == SidKind.Tutorial || it.kind == SidKind.Mystery || !Available(it)) continue;
                if (it.kind == SidKind.Door && (!it.target || (view && it == view.exit) || it == SidHouseSecurity.CurrentExit)) continue;
                if (it.kind == SidKind.Restaurant && it.id == "dance" && pins.Any(p => p.target && p.target.id == "dance")) continue;
                var at = SidClickProxy.BubblePoint(it);
                if (view && view.HasMarker(it)) at = view.MarkerWorld(Array.IndexOf(view.markers, it));
                string title = string.IsNullOrEmpty(it.label) ? it.verb : it.label;
                string verb = string.IsNullOrEmpty(it.verb) ? "Use" : it.verb;
                string label = verb + (title == verb ? "" : " " + title);
                if (SidBookstore.IsBooks(it))
                {
                    pins.Add(new SidLocationOptions(it.transform.position + Vector3.up * .55f, "Explore Thea Dueck’s Books", "Thea Dueck",
                        ("Explore the Books", SidBookstore.VisitTheaBooks), ("Meet the Author", SidBookstore.VisitAuthor),
                        ("Crossword Puzzles", SidBookstore.VisitPuzzles)) { target = it, external = true });
                    continue;
                }
                bool link = it.kind == SidKind.Stitchery && it.id == SidStitchery.DesignsPoint;
                if (it.kind == SidKind.Arcade) { label = "Play an Arcade Game"; verb = "Choose a Game"; }
                if (it.kind == SidKind.DepartmentStore) { label = "Shop " + title; verb = "Browse " + title; }
                if (it.kind == SidKind.Shop && it.id == "realestate") { label = "Explore Homes"; verb = "View Homes"; }
                if (it.kind == SidKind.Shop && it.id == "fishmarket") { label = "Sell Your Catch"; verb = "Sell Fish"; }
                if (it.kind == SidKind.Bank && it.id == "teller") verb = "View Banking Services";
                if (it.kind == SidKind.Door && it.verb == "Leave") { label = "Leave"; title = "Leave Location"; verb = "Exit"; }
                if (it.kind == SidKind.Door && (verb == "Ride up" || verb == "Go down")) label = title;
                if (it.kind == SidKind.Restaurant && it.id == "dance") { label = "Dance"; verb = "Toggle Dancing"; }
                if (it.kind == SidKind.Fishing) { label = "Go Fishing"; verb = "Start Fishing"; }
                if (it.kind == SidKind.Taxi) { label = "Call a Taxi"; verb = "Choose Destination"; }
                if (it.kind == SidKind.Landmark) verb = "View Postcard";
                var pin = new SidLocationOptions(at, label, title, (verb, () => Use(it))) { target = it, external = link };
                if (link)
                    pin.choices = new (string, Action)[] { ("Thea’s Free Patterns", SidStitchery.OpenDesigns),
                        ("The Victoria Sampler", SidStitchery.OpenSampler) };
                else if (it.kind == SidKind.Stitchery && it.id == "craft")
                {
                    pin.external = true;
                    pin.choices = new (string, Action)[] { ("Browse Academy Courses", SidStitchery.OpenCourses),
                        ("The Victoria Sampler", SidStitchery.OpenSampler) };
                }
                else if (it.kind == SidKind.Shop && it.id == "books")
                {
                    pin.label = "Buy Thea Dueck’s Books";
                    pin.choices = new (string, Action)[] { ("Buy Thea’s Books Online", SidBookstore.BuyTheaBooks),
                        ("Browse Shop", () => Use(it)), ("View Inventory", () => SidPhone.Open("inventory")) };
                }
                else if (it.kind == SidKind.Shop && it.id == "market")
                {
                    pin.label = pin.title = SidStore.MarketPreview;
                    pin.choices = new (string, Action)[] { ("Preview Market", () => Use(it)), ("View Inventory", () => SidPhone.Open("inventory")) };
                }
                else if (it.kind == SidKind.Shop && it.id == SidRestaurant.StoreId)
                    pin.choices = new (string, Action)[] { ("See Menu", () => SidShops.Open(it.id)), ("Invite a Friend", SidInviteView.OpenPicker) };
                else if (it.kind == SidKind.Shop && it.id != "realestate" && it.id != "fishmarket")
                    pin.choices = new (string, Action)[] { ("Browse Shop", () => Use(it)), ("View Inventory", () => SidPhone.Open("inventory")) };
                pins.Add(pin);
            }
            return pins;
        }
    }
}
