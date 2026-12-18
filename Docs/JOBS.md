# Jobs

Three jobs pay coins for every finished task: **taxi driver**, **delivery worker** and **store cashier**. Townsfolk play the customers, so every job works when you play alone; in an online town, other players can be customers too.

Open the phone (**M**) and choose the **Jobs** tab to start or end a shift, see the pay and your totals. One shift at a time. While you work, the goal card under the minimap says what to do next, the minimap's goal flag points at the next stop, and out in town a route is drawn to it.

| Job | What you do | Pay (default) |
| --- | --- | --- |
| Taxi driver | Drive any car you may drive (yours, or a friend's online). A townsperson waves you down at one of the town's taxi stops: pull up beside them and stop, and they get in the back. Drive them to their stop and stop at the kerb. | 20 coins per ride |
| Delivery worker | Press **E** on "Pick up the order" at a shop's door, then hand it to the customer (**E** at them) or leave it on the doorstep of the right house (**E** at the door). Walk or drive. | 20 coins per delivery |
| Store cashier | Work the register at Morning Tide, The Harbour Lights (the restaurant, bar and dance floor), the bank, The Stitchery, the department store, the library or the arcade. **E** serves the next customer, **E** scans each item (or processes a bank or library request), and a last **E** takes payment. | 10 coins per customer |

## Details

**Taxi.** Fares appear while you drive. A fare left waiting five minutes walks off; a passenger left alone in the car for a minute and a half gets out without paying. Cars on a taxi shift wear a **TAXI** roof sign that everyone in town sees.

**Delivery.** Orders come from the café, the restaurant, the market, the florist, the department store, Needle & Thread and the bookshop. Customers are a house no player lives in (the NPC houses and the residents' houses), a neighbour out and about (if they go home, leave it at their door), or a townsperson waiting at one of the town's stops.

**Cashier.** Start with **E** on "Work the register" beside the counter, or from the phone's Jobs page while you're in the shop (the page gives directions to the others). Townsfolk line up at the counter, up to three at a time; one left waiting too long gives up. Walk away from the register (or leave the shop, or disconnect) and the shift ends.

**The townsperson cashier.** While no player works a register, a townsperson stands behind it (Rosa during the café's hours, the bartender at The Harbour Lights, a townsperson elsewhere) and checks shoppers out at once. When a player takes the till they step away, and they come back as soon as the player goes. A player working the café's till keeps it open at any hour.

At Sidney Library, choose **Work as a Librarian** and **Start a Shift**. Press **E** at the circulation desk to greet the next reader, process each request and complete the visit. The shift uses the store cashier pay rate. Readers can borrow and return books or get a library card at the desk.

The other counter menus cover balance enquiries and the daily bank bonus at the bank, sewing supplies at The Stitchery, and tokens and treats at the arcade.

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
| `Scripts/Game/Jobs/SidJobCustomer.cs` | The customer side online: ride requests, baskets, delivery orders, refunds |
| `Scripts/Game/Jobs/SidJobActor.cs` | The townsfolk bodies the jobs bring along |
| `Scripts/Game/Online/SidNetPlayerJobs.cs` | Shift and request sync, the host's matching, checks and payouts |

The register spots are measured from each room's counter (see the venue builders under `Assets/Sidney/Editor`), so nothing was added to the scene.
