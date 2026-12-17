# Jobs

Three jobs pay coins for every finished task: **taxi driver**, **delivery worker** and **store cashier**. Townsfolk play the customers, so every job works when you play alone; in an online town, other players can be customers too.

Open the phone (**M**) and choose the **Jobs** tab to start or end a shift, see the pay and your totals. One shift at a time. While you work, the goal card under the minimap says what to do next, the minimap's goal flag points at the next stop, and out in town a route is drawn to it.

| Job | What you do | Pay (default) |
| --- | --- | --- |
| Taxi driver | Drive any car you may drive (yours, or a friend's online). A townsperson waves you down at one of the town's taxi stops: pull up beside them and stop, and they get in the back. Drive them to their stop and stop at the kerb. | 20 coins per ride |
| Delivery worker | Press **E** on "Pick up the order" at a shop's door, then hand it to the customer (**E** at them) or leave it on the doorstep of the right house (**E** at the door). Walk or drive. | 20 coins per delivery |
| Store cashier | Work the register at Morning Tide, The Harbour Lights (the restaurant, bar and dance floor), the bank, The Stitchery, the department store, the library or the arcade. At Morning Tide you make each customer's order (a drink, a pastry or both) at the **coffee bar** (below). Elsewhere, **E** serves the next customer, **E** scans each item (or processes a bank or library request), and a last **E** takes payment. | 10 coins per customer (plus tips at Morning Tide) |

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

The tutorial is spread over the first drinks: the very first visit opens with Rosa's welcome card (the three recipes; **Recipes** in the top bar shows it again), the first customer ever asks for a cup of coffee, and the first time each step comes up Rosa's tip explains it and the hand shows it straight away. Steps learned are kept in the save (`coffeebar_<step>` flags).

**Stars and tips.** A badge under the customer shows the stars they'd give right now and the tip that goes with them: 3 stars (+4 coins tip), 2 stars (+2), 1 star (no tip). A star goes for extra-hot milk, and one each time the customer's patience runs out: 20 seconds plus 9 per step of the order (a cup of coffee 56 s, a mocha and a pastry 74 s), a second star at twice that. The clock stops while Rosa explains a new step or a card is open, so the tutorial never costs stars; the star about to go blinks for its last 12 seconds. Serving pays the cashier job as before (once per customer) plus the townsperson's tip (`SidJobs.Tip`: into the purse and the shift's earnings, not counted as a task), counts a coffee served for drinks (profile and phone), and the customer beams. A player customer pays for their own order and doesn't tip. Exit asks: **Keep brewing**, **Take a break** (the shift goes on; E at the register, now labelled "Coffee bar", opens it again) or **End shift**. A player customer online gets the first coffee in their basket made at the bar and a blueberry scone plated; anything else, or a basket with neither, is handed over in a bag.

**The townsperson cashier.** While no player works a register, a townsperson stands behind it (Rosa during the café's hours, the bartender at The Harbour Lights, a townsperson elsewhere) and checks shoppers out at once. When a player takes the till they step away, and they come back as soon as the player goes. A player working the café's till keeps it open at any hour.

The counters at the bank (any teller), The Stitchery, the library desk and the arcade's prize counter now have a small menu: a balance enquiry and the daily bank bonus; sewing supplies; borrowing and returning books, and a library card; tokens and treats.

## Playing together

Each player's shift and customer request travel with their online player (protocol `SidneyOnline/13`: everyone in a town needs this build).

- **Player taxi.** At a taxi stand, while a player drives a taxi, the window offers **Player taxi** (or the town taxi). The host sends the nearest free driver; get in with **E** at their passenger door.
- **Paying a player cashier.** Buying in a shop whose till a player works (the shop windows or the counter menu) charges you straight away and puts the item in your basket. Wait at the counter: when the cashier checks you out, the items are yours. Leave the shop first and the basket goes back on the shelf (refunded); if the cashier goes, the townsperson at the till checks you out instead.
- **Ordering a delivery.** While a player works deliveries, the phone's Jobs page has **Order a delivery** (café, restaurant and market items). You pay when you order and get the item when the courier hands it to you; it's refunded if nobody can deliver it.

The phone's Jobs page cancels a ride or order you're waiting for (with a refund).

## Pay is adjustable, and paid once

- **In the build:** `Assets/Sidney/Resources/sidney_jobs.json` (`taxi`, `delivery`, `cashier`: coins per task).
- **Live, for every linked game:** the Harbour Office value `sidneyHarbor/live/jobs` = `{ "taxi": 20, "delivery": 20, "cashier": 10 }` overrides the file for games that are signed in (any key left out uses the file). `live` is written server-side only, so set it with the Firebase console or the admin SDK; the admin website has no page for it yet.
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
| `Scripts/Game/Jobs/SidJobCustomer.cs` | The customer side online: ride requests, baskets, delivery orders, refunds |
| `Scripts/Game/Jobs/SidJobActor.cs` | The townsfolk bodies the jobs bring along |
| `Scripts/Game/Online/SidNetPlayerJobs.cs` | Shift and request sync, the host's matching, checks and payouts |

The coffee bar's pictures are drawn by `python Tools/art_scripts/art/make_coffee_bar.py . [--preview]` into `Resources/CoffeeBar` (plus `Resources/Audio/steam.wav`).

The register spots are measured from each room's counter (see the venue builders under `Assets/Sidney/Editor`), so nothing was added to the scene.
