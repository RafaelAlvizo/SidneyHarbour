# The Harbour Office (admin website integration)

The admin website lives in its own project, `../../SidneyAdmin` (React site, Cloud Functions, database rules, tests). This
page covers the game's side. Branch: `harbour-office-admin`.

## What the game does

| Piece | What it does |
| --- | --- |
| `Scripts/Game/Admin/SidLiveLink.cs` | For a signed-in account: one **session** per running copy of the game (`sidneyHarbor/sessions/<sid>`, a random id), a heartbeat every 30 s with server timestamps (where the player is, the session code, host or visitor, title/playing/restricted/maintenance, and what the radio and weather actually did). A session that stops beating goes stale by itself, so a crash never leaves anyone "online". A normal quit writes `online: false`. Streams `sidneyHarbor/live` and the player's own `control/<uid>`. Issues and checks **join tickets** for online towns. |
| `Scripts/Game/Admin/SidDbWatch.cs` | Keeps one database location up to date over REST streaming (Server-Sent Events), falling back to polling when a stream can't stay open. Renews the ID token when the database says it ran out. |
| `Scripts/Game/Admin/SidRadio.cs` | The town-wide radio, **audio only** through a 2D `AudioSource`: a bundled track (`Resources/Audio/music_*`) or an MP3/OGG/WAV file the office links to (downloaded, at most 50 MB). Plays at server time minus start time, so everyone hears the same moment and late joiners start mid-track. Drift beyond 0.75 s is corrected. Scaled by the player's **Music** volume, switched off with **Settings → Harbour radio**. Fades the game's own music while it plays. |
| `Scripts/Game/Admin/SidHarbourOffice.cs` | **Weather override** (`SidWorld.SetAdminWeather`: Sunny, Light rain or Heavy rain, rain strength tunable within the preset's band, gradual or instant; the player's own choice is kept and returns afterwards). **Announcements** (a toast and a chat line, once). **Maintenance** (warning countdown, then save and back to the title; staff may still play). The title-screen notice. |
| `Scripts/Game/Admin/SidHouseOffers.cs` | **Houses on offer** (the website's Houses page, `setHouseOffers`): `sidneyHarbor/live/houses` = `{ rev, updatedAt, types: { <house id>: "offered" \| "withdrawn" \| "hidden" } }`, a missing id counting as offered. The house chooser (`SidHousingClaim`, first home and a new house on your own lot) lists offered and withdrawn houses, marks withdrawn ones "Not for sale" and won't build them, and leaves hidden ones out; the list updates while the chooser is open. The welcome deed covers the cheapest house still for sale. A house a player already owns stays theirs (and still comes along to online towns); the town's neighbour houses don't change. Games that aren't signed in offer every house in the build. |
| `Scripts/Game/Admin/SidModeration.cs` | **Restrictions** (ban or timeout): leave the online town, save, return to the title, refuse to start until it ends; remembered in `UserData/sidney_restriction.json` so offline play respects it too. **Commands**: a warning card, a kick, send home (`SidGame.ResetToHome`: the player's house, or the Bevan Avenue safe spawn). **Rewards** (an admin's custom reward, coins for now): kept until the player is in town, claimed by exactly one session (the rules allow one acknowledgement), then added to the save with the admin's message. Each command runs once per session, only on the sessions it names, never after it expires, and is acknowledged. |
| `Scripts/Game/Admin/SidChatCommands.cs` | **Admin chat commands** (branch `chat-commands`), typed in the chat box (T) by accounts with the admin or owner role, alone in town too; only the admin sees them. `/weather sunny`, `rain`, `rain low`, `rain high`, `rain 30`, `storm`, `auto` (+ `now`, `30m`/`2h`/`1d`) call the `weatherControl` Cloud Function, so it's the website's global override (role re-checked, audited). `/timeset night`, `morning`, `noon`, `evening`, `sunset`, `midnight`, `21:30`, `7pm` move this game's clock within the town day (`SidWorld.SetClock`); a host's change reaches the whole town, visitors are refused. `/time`, `/help`. Other players' lines starting with these words are refused rather than sent. |
| `Scripts/Game/Admin/SidAdminTest.cs` | Test driver, only with `-sidneyAdminTest`. Used by SidneyAdmin's `tests/game-e2e.mjs` (41 checks) and `tests/game-online-e2e.mjs` (two signed-in copies in one town: 10 checks); the latter goes through `SidOnline.TestHostLan` and `TestJoinLan`. |

Hooks in existing files:
- `SidFirebase`: `Call` for the Harbour Office's callable Cloud Functions (and a `functionsEmulator` config field); the emulator switch (`-sidneyFirebaseConfig <json>`, and the `authEmulator` and `databaseNamespace` config fields), `DbUrl`, the server clock (`ServerNow`), friendlier text for suspended accounts.
- `SidAccount`: the new flags count as manual.
- `SidGame.NewGame` and `Continue`: refuse while restricted or in maintenance.
- `SidWorld`: `AdminWeather` and `SavedWeatherChoice`.
- `SidAudio.RadioDuck`.
- `SidData`: `radioOn`.
- `SidMenu`: the radio toggle in Settings.
- `SidWindows.Weather`: shows the override.
- `SidHousing` (`ChooserTypes`, `CostFor`, `Build`) and `SidHousingClaim`: follow `SidHouseOffers`.
- `SidOnline`: protocol `SidneyOnline/7`, join tickets, host-side checks.
- `Packages/manifest.json`: `com.unity.modules.unitywebrequestaudio`, a built-in module.

## Online towns: what the host enforces

A visitor's game asks the database for a single-use **join ticket** (`joinTickets/<id>`: account, session, server time). The
rules only issue one to an account that isn't banned or timed out, for its own live (unrevoked) session, and not during
maintenance (staff excepted). The ticket travels in the connection data. A signed-in host reads it, uses it up, checks the
session, and only then approves (Netcode's pending approval). Every 15 s the host checks its verified visitors' sessions and
disconnects anyone whose session a moderator revoked, or whose game claims a different account. Tickets expire after two
minutes on the server clock.

Limits: the host is a player's PC, so this holds for hosts running official builds. A host with no connection to Firebase
lets visitors in unverified (logged). Automated test runs, which have no accounts, skip all of it, so the existing
online tests behave as before.

## What the server enforces regardless of the game

- Bans disable the Firebase Auth account and revoke its refresh tokens.
- Bans and timeouts block the player's database writes (profile, friends, nametag, join tickets). The rules compare `until` with the server's `now`, so expiry is exact.
- Kicks, bans and timeouts revoke live sessions. A revoked session can't heartbeat, and hosts drop it.

Single-player play on a player's own PC can't be controlled from a server. The game respects restrictions, including offline from its local copy, but a modified client could ignore that part.

## Development against the emulators

Never point a development build at the live project's data. Run the emulators from SidneyAdmin (`npm run emulators`), then
start the game with:

```
SidneyHarbor.exe -sidneyFirebaseConfig D:\path\firebase-emulator.json -sidneySaveDir D:\path\save
```

`firebase-emulator.json`:

```json
{ "apiKey": "demo-key", "projectId": "demo-sidneyharbor", "databaseURL": "http://127.0.0.1:9000",
  "databaseNamespace": "demo-sidneyharbor-default-rtdb", "authEmulator": "http://127.0.0.1:9099",
  "functionsEmulator": "http://127.0.0.1:5001" }
```

The automated end-to-end test (`npm run test:game` in SidneyAdmin) does all of this itself.

## Rules

`Docs/firebase/database.rules.json` is kept identical to `SidneyAdmin/database.rules.json`, which is the copy to deploy.
The new rules keep every existing path's behaviour for players in good standing. They add staff read access, the
restriction checks, sessions, join tickets, `live`, `control` and `admin`.
