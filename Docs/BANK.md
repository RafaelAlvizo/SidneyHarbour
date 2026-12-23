# The bank's ATMs

The Sidney Harbour Bank on Beacon Avenue has two ATMs on the right-hand wall inside. Walk up to one and press **E**: the
ATM screen fills the window. **Esc**, the round cross or **Done** close it.

## For players

The screen has three columns.

* **Current balance**: the coins in your purse (the same number as the HUD), your nametag as the account holder and a
  four-digit account number.
* **Daily bank bonus**: come to the bank once a day and press **Collect**. Days 1 to 4 of a run pay **75 coins**; the
  fifth day in a row pays **400 coins**, and the next day starts a new run. Miss a day and the run starts again at day 1.
  "A day" is the calendar date where you are (on the Sidney Harbour server's clock while you're signed in), not the town's
  day, so sleeping doesn't bring the next bonus sooner. Walking into the bank while today's bonus waits shows a reminder.
* **Recent expenses**: your last 8 purchases, newest first: what, where, when, and how much. Every shop counts (the
  counters, the department store, furniture bought while decorating, a new house) and so do coins you send to someone.
  A purchase that's refunded (a house that couldn't be built) leaves the list again.
* **Transfer coins**: pick one of your friends or type a player's nametag and press **Find**, then type an amount (or pick
  100, 500, 1,000 or 5,000) and press **Send**. You confirm before anything happens. The coins leave your purse at once and
  reach the other player as soon as they're playing (a toast and a chat line say who sent how much). At most 100,000
  coins per transfer. A transfer can't be undone. You can't send coins to yourself, to a player who blocked you or while
  your account is restricted. Transfers need a signed-in account and a connection; offline the column says so.

## How it works

| Piece | What it does |
| --- | --- |
| `Scripts/Game/SidAtm.cs` | The full-screen ATM page (window stack, Window mode). |
| `Scripts/Game/SidBankAccount.cs` | The bonus rules (`BonusFor`, `CollectBonus`), transfers (`Send`, the inbox, settling sends whose answer was lost), finding players. Added beside `SidLiveLink` by its `Boot`. |
| `Scripts/Game/SidBank.cs` | E at an ATM opens the screen; the reminder when walking in. |
| `Scripts/Game/SidData.cs` | `SidState.Spend(coins, what, where)` records each purchase in `expenses` (the last 8); `Refund` takes one back. The save also keeps `bankStreak`, `bankLastDay` and `bankPending`. All additive: older saves load as before. |

**Transfers in the database** (`sidneyHarbor/bank/<uid>`, readable by its owner only):

* `inbox/<id>` = `{ from, fromName, amount, at }`: coins on their way to this player. Only another signed-in player can
  create one, only as themselves, with their own nametag, 1 to 100,000 coins, to an account that has a profile and hasn't
  blocked them, and not while they're banned or in a timeout.
* `inbox/<id>/claim` = `{ by, at }`: the receiving game marks a transfer as taken before it adds the coins. The rules let
  this be written once, so two copies of the same account's game can't both add it. The entry is then deleted.
* `sent/<id>` = `{ to, toName, amount, at }`: the sender's receipt, written in the same atomic update as the inbox entry.
  If the connection drops mid-send, the transfer stays in the save as pending (the coins already out of the purse); the
  game later checks the receipt and either forgets it (it landed) or gives the coins back (it didn't).

### Publishing the rules

The `bank` rules are in `Docs/firebase/database.rules.json`. That file is kept identical to
`SidneyAdmin/database.rules.json`, which is the copy that gets deployed: copy the `bank` block there and deploy the
database rules. Until then the server refuses transfers: the sender sees that the player can't receive coins right now,
and the coins go straight back to their purse. The bonus and the expenses don't need the server.

## Limits

* Coins live in each player's save on their own computer, so the server can't check that a sender really has the coins
  they send. A modified game could send coins it doesn't have, as it could already give itself coins. Transfers don't
  change that trust model.
* The bonus is remembered in the save, so a new life on the same account (or another computer) has its own bonus day.

## Testing

The bank audit includes the ATM: build the player (`Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly -LowMemory`), then
run it with an isolated save so your own town isn't touched:

```
SidneyHarbor.exe -sidneyBankAudit <folder> -sidneySaveDir <another folder>
```

It checks the bonus rules, opens an ATM with E, collects a full run on pinned dates (10, 10, 10, 10, 50, then 10, once
per day), skips a day, fills the expenses past 8 and refunds one, and closes it with Done. `checks.txt` and the
screenshots `40-atm.png` and `41-atm-collected.png` go to the folder. Automated runs have no account, so transfers are
checked as closed there; sending between two accounts needs two signed-in copies of the game.
