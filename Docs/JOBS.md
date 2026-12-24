# Jobs

Three jobs pay coins for every finished task: **taxi driver**, **delivery worker** and **store cashier**. Townsfolk play the customers, so every job works when you play alone; in an online town, other players can be customers too.

Open the phone (**M**) and choose the **Jobs** tab to start or end a shift, see the pay and your totals. One shift at a time. While you work, the goal card under the minimap says what to do next, the minimap's goal flag points at the next stop, and out in town a route is drawn to it.

| Job | What you do | Pay (default) |
| --- | --- | --- |
| Taxi driver | Drive any car you may drive (yours, or a friend's online). A townsperson waves you down at one of the town's taxi stops: pull up beside them and stop, and they get in the back. Drive them to their stop and stop at the kerb. | 150 coins per ride |
| Delivery worker | Press **E** on "Pick up the order" at a shop's door, then hand it to the customer (**E** at them) or leave it on the doorstep of the right house (**E** at the door). Walk or drive. | 120 coins per delivery |
| Store cashier | Work the register at Morning Tide, The Harbour Lights (the restaurant, bar and dance floor), the bank, The Stitchery, the department store, the library or the arcade. At Morning Tide you make each customer's order (a drink, a pastry or both) at the **coffee bar**, at the department store you run the **checkout**, and at the library the **front desk** (all below). Elsewhere, **E** serves the next customer, **E** scans each item (or processes a bank or library request), and a last **E** takes payment. | 15 to 45 coins per customer: department store checkout 45, coffee bar 30, library desk 20, the other tills 15 (plus tips at Morning Tide and the department store, and the library's bonus) |

## Details

**Taxi.** Fares appear while you drive. A fare left waiting five minutes walks off; a passenger left alone in the car for a minute and a half gets out without paying. Cars on a taxi shift wear a **TAXI** roof sign that everyone in town sees.

**Delivery.** Orders come from the café, the restaurant, the market, the florist, the department store, Needle & Thread and the bookshop. Customers are a house no player lives in (the NPC houses and the residents' houses), a neighbour out and about (if they go home, leave it at their door), or a townsperson waiting at one of the town's stops.

**Cashier.** Start with **E** on "Work the register" beside the counter, or from the phone's Jobs page while you're in the shop (the page gives directions to the others). Townsfolk line up at the counter, up to three at a time; one left waiting too long gives up. Walk away from the register (or leave the shop, or disconnect) and the shift ends.

**Morning Tide's coffee bar.** Starting the café shift (the Barista pin, "Work the register", or Rosa's "Help behind the counter") opens a full-screen coffee bar instead of the E-to-scan till. The customer at the counter shows in the pick-up window and orders one of three drinks, each made its own way, and sometimes a pastry:

| Drink | Steps |
| --- | --- |
| Cup of coffee | Mug under the machine, brew a shot, top up from the kettle, serve |
| Latte | Mug, brew, hold the milk jug to steam it (let go in the green), pour it in (a latte-art heart), serve |
| Mocha | Mug, shake in cocoa, brew, whipped cream on top, serve |
| Pastry (blueberry scone, croissant, cinnamon bun) | Drag it from the platter on the counter to the pick-up mat on the window's ledge, right under the customer (it goes on a plate). With a drink it's a side task: the ticket says "Any time: plate the croissant", it can be plated at any point (even while the machine brews or the kettle pours), and serving the drink waits for it. Alone, plating it hands it over |

Townsfolk order a drink (55 %), a drink and a pastry (30 %) or just a pastry (15 %); the first customer ever orders a plain cup of coffee. Picking the wrong pastry shakes it and names the one wanted.

Everything is dragged onto the mug, the drip tray or the pick-up mat; a plain click on the right item works too (it goes there on its own). The order ticket on the left lists the steps and lights the next one, and the hint line says it in words. A wrong item shakes and names the next step. If nothing happens, the next item glows after about 4 seconds, wiggles after 6, and a hand shows the move after 9.

The tutorial is spread over the first drinks: the very first visit opens with Rosa's welcome card (the three recipes; **Recipes** in the top bar shows it again), the first customer ever asks for a cup of coffee, and the first time each step comes up Rosa's tip explains it and the hand shows it straight away. Steps learned are kept in the save (`coffeebar_<step>` flags). These three job screens are new for everyone: the first time a save made before them is loaded (marked by the `jobscreens_v1` flag), any `coffeebar_`, `checkout_` and `libdesk_` flags are cleared, so players of the old E-E-E till, and anyone who tried a test build, get each tutorial once. To replay them on your own save, close the game and run `python -B LocalToolData/reset-job-tutorials.py`.

**Stars and tips.** A badge under the customer shows the stars they'd give right now and the tip that goes with them: 3 stars (+20 coins tip), 2 stars (+10), 1 star (no tip). A star goes for extra-hot milk, and one each time the customer's patience runs out: 20 seconds plus 9 per step of the order (a cup of coffee 56 s, a mocha and a pastry 74 s), a second star at twice that. The clock stops while Rosa explains a new step or a card is open, so the tutorial never costs stars; the star about to go blinks for its last 12 seconds. Serving pays the cashier job as before (once per customer) plus the townsperson's tip (`SidJobs.Tip`: into the purse and the shift's earnings, not counted as a task), counts a coffee served for drinks (profile and phone), and the customer beams. A player customer pays for their own order and doesn't tip. Exit asks: **Keep brewing**, **Take a break** (the shift goes on; E at the register, now labelled "Coffee bar", opens it again) or **End shift**. A player customer online gets the first coffee in their basket made at the bar and a blueberry scone plated; anything else, or a basket with neither, is handed over in a bag.

**The Department Store's checkout.** Starting the store's cashier shift opens a full-screen checkout instead of the E-to-scan till. The customer shows in the frame on the right; their things (one to four) roll in on the conveyor belt. Each is swiped over the scanner (drag it there, or click it and it slides over by itself): it beeps, rings up on the till's screen and on the receipt card on the left, then goes its own way:

| Kind | What happens |
| --- | --- |
| Everyday things (dish soap, tea towels, a scrub brush, light bulbs, potting soil, a plant mister, seed packets, honey, tea, a biscuit tin, and the store's small things: Dutch oven, knife block, steam iron, sewing bits) | Drop straight into the store bag |
| Fragile things (the store's lamps, the dish set, pantry jars, fruit bowl, diffuser trio) | Stop on the tissue paper: a tap wraps them, then they go in the bag. Nothing else can be scanned until it's wrapped |
| Furniture and appliances (every other store item) | Comes as an order card with its picture: a tap on the stamp marks it **DELIVERY** and it goes in the home delivery box |

Then the customer pays. **By card:** tap the card reader on the ledge; they tap their card. **Cash** (only for totals up to 400, about half the time): their note lies in the dish on the ledge; drag it into the till's drawer (it slides out under the counter) and the till shows the change. Tap coins and notes (10, 20, 50, 100, 200) to put that much in the dish: one that would be too much is refused, and the payment completes on its own when the change is right. Last, the receipt prints and drops into the bag, and the bag is dragged up to the customer; an order that is all furniture hands over just the receipt.

Townsfolk's baskets are mostly everyday things, sometimes something fragile, now and then (at most one) piece of furniture; the first customer ever buys dish soap and tea towels and pays by card. Prices come from the store's catalogue where the Harbour Office set one, otherwise a fixed fair price per item.

Guidance, the tutorial, stars and tips work as at the coffee bar: Morgan, the head cashier, has the welcome card (**How to** in the top bar shows it again) and explains each new kind of step the first time (`checkout_<step>` flags: scan, wrap, stamp, card, note, change, hand). Patience is 20 seconds plus 8 per action (each scan, wrap or stamp, the payment, counting change, the hand-over): two everyday things by card get 52 s. A player customer online has paid at the shelves already: their things are scanned and packed (or stamped for delivery) and handed over, with no payment step and no tip. Exit offers **Keep going**, **Take a break** (E at the register, now labelled "Checkout", opens it again) or **End shift**.

**The Sidney Library's front desk.** Choose **Work as a Librarian** and **Start a Shift** to open the full-screen front desk. It is kept calm on purpose: a green blotter where the book lies, the date stamp beside it, the returns cart under the patron and a small Staff picks shelf on the wall. The patron shows in the archway on the right with one request:

| Request | Steps |
| --- | --- |
| Borrow | Tap the date stamp (the book opens and "Due back in 2 weeks" is stamped inside), then drag the book up to the patron (or tap them) |
| Return | Put the book on the returns cart: the shelf whose colour matches the sticker on its cover (Stories coral, Crafts green, Nature & Sea blue). A wrong shelf is refused and the right one named. Drag it there, or tap the shelf |
| A suggestion ("Something about nature or the sea?") | Staff picks always has one book of each colour: drag down the one with the colour asked for (another colour is refused, with both colours named), then stamp it and hand it over |

The sticker colours are the one thing to learn, and both returns and suggestions use them; the welcome card ends with the colour key. Nine books, three of each section: The Tidal Quilt, Stitches in Time, Patchwork for Beginners (Crafts); Harbour Lights at Dusk, The Lighthouse Keeper's Cat, The Picnic on Pier Street (Stories); Knots and Nets, A Year of Sweet Peas, Tide Pools of the Saanich Shore (Nature & Sea). Townsfolk borrow (38 %), return (38 %) or ask for a suggestion (24 %), one request each; the first patron ever borrows one book. A player at the desk's counter menu gets "Borrow a book" or "Return a book" as a book of the library's (up to two requests), and "Library card" as a new card, which is stamped and handed over the same way. Older request names still read: renewals and holds are lent like any book.

Guidance, the tutorial, stars and the Exit choices work as at the coffee bar: Rowan, the head librarian, has the welcome card (**How to** shows it again) and explains each new kind of step the first time (`libdesk_<step>` flags: stamp, hand, sort, pick). Patience is 20 seconds plus 8 per step (a borrow: 36 s, a suggestion: 44 s). Library visits are free, so instead of a tip happy patrons earn the library's **bonus** (same amounts: 3 stars +4, 2 stars +2, paid like a tip, not for player patrons). Take a break, then E at the desk (now labelled "Front desk") opens it again.

**The townsperson cashier.** While no player works a register, a townsperson stands behind it (Rosa during the café's hours, the bartender at The Harbour Lights, a townsperson elsewhere) and checks shoppers out at once. When a player takes the till they step away, and they come back as soon as the player goes. A player working the café's till keeps it open at any hour.

The librarian shift uses the store cashier pay rate. Readers can borrow and return books or get a library card at the desk.

The other counter menus cover balance enquiries and the daily bank bonus at the bank, sewing supplies at The Stitchery, and tokens and treats at the arcade.

## Playing together

Each player's shift and customer request travel with their online player (protocol `SidneyOnline/13`: everyone in a town needs this build).

- **Player taxi.** At a taxi stand, while a player drives a taxi, the window offers **Player taxi** (or the town taxi). The host sends the nearest free driver; get in with **E** at their passenger door.
- **Paying a player cashier.** Buying in a shop whose till a player works (the shop windows or the counter menu) charges you straight away and puts the item in your basket. Wait at the counter: when the cashier checks you out, the items are yours. Leave the shop first and the basket goes back on the shelf (refunded); if the cashier goes, the townsperson at the till checks you out instead.
- **Ordering a delivery.** While a player works deliveries, the phone's Jobs page has **Order a delivery** (café, restaurant and market items). You pay when you order and get the item when the courier hands it to you; it's refunded if nobody can deliver it.

The phone's Jobs page cancels a ride or order you're waiting for (with a refund).

## Pay is adjustable, and paid once

- **In the build:** `Assets/Sidney/Resources/sidney_jobs.json` (`taxi`, `delivery`, `cashier`: coins per task; 150, 120 and 45 since Economy Consistency, see [ECONOMY.md](ECONOMY.md)). `cashier` is one department store checkout: the coffee bar pays 2/3 of it, the library desk 4/9 and the other tills 1/3 (`SidEconomy.CounterShare`), so changing it moves every counter.
- **Live, for every linked game:** the Harbour Office value `sidneyHarbor/live/jobs` = `{ "taxi": 150, "delivery": 120, "cashier": 45 }` overrides the file for games that are signed in (any key left out uses the file). **A value set there before Economy Consistency (for example the old 20/20/10) still overrides the new defaults: check it and update or remove it.** `live` is written server-side only, so set it with the Firebase console or the admin SDK; the admin website has no page for it yet.
- A task pays at most 1,000 coins.

Every task has an id, and `SidJobs.Award` refuses an id it has paid before. Tasks for another player are also checked by the host before anyone is paid: the passenger must be sitting in the driver's car near their stop, the courier beside the customer, the cashier working the register the shopper queues at. The host pays each customer request once.

## Code

| File | What it does |
| --- | --- |
| `Scripts/Game/Jobs/SidJobs.cs` | Shifts, pay (`PayFor`, `Award`), the goal card, route guidance, the phone's Jobs page |
| `Scripts/Game/Jobs/SidJobTaxi.cs` | Fares, boarding and drop-off, player passengers, the roof sign |
| `Scripts/Game/Jobs/SidJobDelivery.cs` | Orders, pickup, doorsteps, handing over, player orders |
| `Scripts/Game/Jobs/SidJobCashier.cs` | The seven registers, the townsperson cashier, the shared customer line, checkout, the counter menus |
| `Scripts/Game/Jobs/SidCoffeeBar.cs` | Morning Tide's coffee bar: the three drinks and three pastries, drag-and-drop, guidance and tutorial, stars and tips, serving |
| `Scripts/Game/Jobs/SidCoffeeBarAudit.cs` | `-sidneyCoffeeBarAudit [dir]`: plays the bar in the real game (`LocalToolData/coffeebar-run.ps1 [-Build]`) |
| `Scripts/Game/Jobs/SidCheckout.cs` | The Department Store's checkout: the catalogue and baskets, belt and scanner, wrapping, delivery stamps, card and cash with change, guidance and tutorial, stars and tips |
| `Scripts/Game/Jobs/SidCheckoutAudit.cs` | `-sidneyCheckoutAudit [dir]`: plays the checkout in the real game (`LocalToolData/checkout-run.ps1 [-Build]`) |
| `Scripts/Game/Jobs/SidLibraryDesk.cs` | The Sidney Library's front desk: the books and requests, the date stamp, the returns cart, Staff picks, guidance and tutorial, stars and the bonus |
| `Scripts/Game/Jobs/SidLibraryDeskAudit.cs` | `-sidneyLibraryDeskAudit [dir]`: plays the desk in the real game (`LocalToolData/librarydesk-run.ps1 [-Build]`) |
| `Scripts/Game/Jobs/SidJobCustomer.cs` | The customer side online: ride requests, baskets, delivery orders, refunds |
| `Scripts/Game/Jobs/SidJobActor.cs` | The townsfolk bodies the jobs bring along |
| `Scripts/Game/Online/SidNetPlayerJobs.cs` | Shift and request sync, the host's matching, checks and payouts |

The coffee bar's pictures are drawn by `python Tools/art_scripts/art/make_coffee_bar.py . [--preview]` into `Resources/CoffeeBar` (plus `Resources/Audio/steam.wav`); the checkout's by `python Tools/art_scripts/art/make_checkout.py . [--preview]` into `Resources/Checkout`; its sounds are `Resources/Audio/beep.wav` and `stamp.wav`; the front desk's by `python Tools/art_scripts/art/make_library_desk.py . [--preview]` into `Resources/LibraryDesk` (it borrows the checkout's stamp and the coffee bar's hand).

The register spots are measured from each room's counter (see the venue builders under `Assets/Sidney/Editor`), so nothing was added to the scene.
