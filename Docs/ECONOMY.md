# Economy

Sidney Harbour has one currency, **coins**. This page lists what the game pays and charges, and why each number is
where it is (ticket *Economy Consistency*, December 2026). The code is `Assets/Sidney/Scripts/Game/SidEconomy.cs`. The
check is `-sidneyEconomyAudit <dir> -sidneySaveDir <dir>` (`LocalToolData/economy-run.ps1`). It writes `checks.txt` and
`economy.txt`, the tables below as the build actually has them.

## The rule

* **The anchor is the Department Store.** The Harbour Office sets its prices in Firebase (`sidneyHarbor/store/items`).
  On 23 December 2026, the 100 priced items on sale run from 650 to 19,400 coins, and a typical piece of furniture costs about 3,500. This ticket
  does not change them.
* **Every repeatable reward pays about 90 coins a minute of active play** (`SidEconomy.CoinsPerMinute`, about 5,400 an
  hour). A task that takes longer pays more and a quick one pays less, so no activity is much better than another. Fishing
  pays the same per minute as making coffee.
* **Every other price sits on the same scale.** Woods & Co., food, fabric, seeds, harvests, the garden and the counters'
  goods cost ten times what they did. A house costs more than any piece of furniture.
* **It shouldn't be too easy.** The pace was chosen low on purpose, because raising rewards later is easier than
  cutting them.

| At 90 coins a minute | Price | Play time |
| --- | --- | --- |
| Cheapest store item | 650 | about 7 minutes |
| Typical furniture | 3,500 | about 40 minutes |
| Dearest store item on sale (stainless steel fridge) | 19,400 | about 3.6 hours |
| Lavender House (House 3) | 77,000 | about 14 hours |

## Rewards

The seconds are estimates for a player who knows the game. Each counter's patience allows about twice that time before
a star is lost. The audit prints the same table from the build, so a play test can correct a time and the matching pay.

| Activity | Pays | One takes | Coins a minute |
| --- | --- | --- | --- |
| Department store checkout | 45 + tip | ~40 s | ~90 |
| Coffee bar order (Morning Tide) | 30 + tip | ~30 s | ~90 |
| Library front desk visit | 20 + bonus | ~22 s | ~95 |
| Other tills, served with E (Harbour Lights, bank, Stitchery, arcade) | 15 | ~11 s | ~80 |
| Taxi ride | 150 | ~100 s | ~90 |
| Delivery | 120 | ~80 s | ~90 |
| Fishing, a 5-minute session | 12 to 60 a fish (about 450 a session) | ~18 s a catch | ~90 |
| Chore (5 on the board each day) | 100 to 200, plus 200 when all are done | ~75 s | ~110 |
| Tea at the stove / washing up / picnic (once a day each) | 70 / 100 / 80 | 45 to 60 s | ~95 |

* **Tips** (coffee bar, checkout; the library calls it a bonus): 3 stars **+20**, 2 stars **+10**, 1 star nothing
  (`SidEconomy.TipGreat`, `TipGood`).
* **Job pay** comes from `Resources/sidney_jobs.json` (`taxi` 150, `delivery` 120, `cashier` 45). The Harbour Office can
  override it live with `sidneyHarbor/live/jobs`. `cashier` is one department store checkout. The coffee bar pays 2/3
  of it, the library desk 4/9 and the other tills 1/3 (`SidEconomy.CounterShare`), so one value moves every counter.
  **A live value set before this ticket (the old 20 / 20 / 10) still overrides the new defaults. Check it.**
* **Fish kept their values.** A catch takes about 18 seconds, so a five-minute session already paid about 90 a minute.
  Even the prize lingcod (60) pays less than the smallest chore.
* **Chores** pay 100 (Wi-Fi, batteries, trash, fuse box), 130 (leaks, plants, dusting, dishes, leaves), 160 (windows,
  bushes, grass, mop) or 200 (laundry): `SidChoreCatalog`. A full day pays at most about 1,040 with the bonus.

| Daily and one-time | Coins |
| --- | --- |
| Bank daily bonus | 75 a day, **400** on the fifth day in a row (700 a five-day run) |
| New game | 1,000 |
| Welcome gift (new accounts, by mail) | 800 |
| Mystery Club case, first solve | 600 (`coins` in the case file) |
| Postcard spot, first visit | 75 |
| Cozy-home star k | 250 × k, once each |
| Seaside Florist arrangement | 60 + 40 a star |

Together, the starting coins and the welcome gift (1,800) buy the cheapest Department Store item on day one.

## Prices

| What | Price |
| --- | --- |
| Department Store | Set in Firebase by the Harbour Office (650 to 19,400 on sale); not changed |
| Houses (`Resources/sidney_plots.json`) | Primrose 25,000 · Sagebrook 32,000 · Bluebell (House 1) 34,000 · Rosehip 36,000 · Hydrangea (House 2, two lots) 63,000 · Lavender (House 3, two lots) 77,000. The welcome deed still makes the first cottage free; moving pays the difference |
| Woods & Co. (`Resources/sidney_catalog.json`) | 250 (little fern) to 9,000 (upright piano), median about 1,400: plainer, cheaper furniture than the store's |
| Food and drink | 20 to 140 (a cup of coffee 50, fish & chips 120) |
| Fabric / notions | 180 to 260 a fabric; thread 60, batting 140; a finished quilt is worth 1,200 |
| Seeds / harvests | Seeds 60 to 400 (saplings); harvests sell for half their price (50 to 140) |
| Garden sizes / planters | 2,500 · 5,000 · 9,000 · 14,000 / raised bed 400, border 550, tree plot 600 |
| Counter goods | Coffee bar 40 to 60 an item; checkout everyday goods 20 to 80; arcade gumball 10, sticker 20 |
| Parking ticket | 50 (never more than the purse) |
| Bank transfers | 1 to 100,000 a transfer; quick picks 100, 500, 1,000, 5,000 |

The department store checkout's cash now uses notes of 50, 100, 200, 500 and 1,000, and the till holds 10, 20, 50, 100
and 200 (the 10 and 20 are coins). Townspeople pay cash for totals up to 400. Every counter price is a multiple of ten,
so the change can always be counted out.

## Older saves

A save from before the rescale has `economy` 0. When it loads, `SidEconomy.Migrate` multiplies its coins by 10 once, and
a bank transfer still being confirmed is scaled too, so savings keep their value next to the new prices. Then the save is
on economy 1. A new game starts on economy 1 and is never scaled. Edge case: a house whose lot disappears refunds its
price at the **new** price (`SidHousing.Evict`).

## Database

The welcome gift's rule (`rewards/<uid>/welcome` in `Docs/firebase/database.rules.json`) checks the amount. The updated
rules accept 800, and 100 for older builds. **Publish them.** Until then the game writes the claim with 100 (what the old
rules accept) and still pays 800 (`SidAccount.WelcomeCoinsBeforeRescale`).
