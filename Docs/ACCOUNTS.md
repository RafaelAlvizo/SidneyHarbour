# Player accounts

Everyone needs an account to play Sidney Harbour. The title screen shows a sign-in card until the player is signed in
and holds a **nametag**, a unique name that the whole town sees (letters, the online name tags, the profile).

## For players

* **Create account** (the Registration screen, `Docs/REGISTER_SCREEN.md`; reached from the login screen's *Sign Up*): email,
  password (10+ characters on the screen, the account system itself accepts 6+), username (the nametag), and an optional
  newsletter box, plus an optional Country and a required "I Am at least 18 years old" box (there is no date of birth any more). A line under the
  username field says whether it is free while you type; if it's taken, *Try a suggested username.* fills in a variation.
* **Sign in**: email + password. **Keep me signed in on this computer** (on by default) signs you straight in next
  time. Without internet a remembered account still plays (the profile chip says *Offline*) and reconnects by itself.
* **Forgot your password?** sends a reset link by email.
* **My profile** is on the title screen (the chip in the top-right corner, or the *My profile* button), in the pause
  menu (the My Profile screen, `Docs/PROFILE_SCREEN.md`) and on the phone (**Profile** tab, the older panel). It shows your portrait (the outfit you wear), nametag, motto, when you
  joined, and your life in Sidney (days, coins, friends, best friendship, quilts, fish, time played, home). From there:
  edit your motto (bio) and nametag (once every 14 days; the old one becomes free), verify your email, change your password or get a
  reset link, sign out, or delete your account (asks for your password; frees your nametag; your town saved on this PC
  stays).
* Each account has **its own save** on this computer. All players, including staff, start the launch version with zero coins, no prior designs and no prior home. First-visit onboarding still offers a free home. The mail gift remains claimable once per eligible account.
* On Windows, sign in from the Monexus Launcher profile menu before playing. The release build restores the same session. Sign out from either app on shared PCs. Registration, reset links and manual sign-in remain available in the game.

## Nametag rules

3–20 characters: letters, numbers, spaces, `.` `-` `_`; must start with a letter or number, end with a letter, number or
full stop, and contain a letter. Spaces are tidied (`"  John   Smith "` → `John Smith`). Uniqueness ignores case:
`John Smith` blocks `john smith`, but `John Smith Jr.` is a different nametag. A few names are reserved (admin, support,
Sidney Harbour...). See `SidNametag.cs`.

## How it works

| Piece | What it does |
|---|---|
| `Scripts/Game/Account/SidFirebase.cs` | Firebase over REST with `UnityWebRequest` (no SDK): Auth (Identity Toolkit + Secure Token) and the Realtime Database. Error codes → player-friendly messages. |
| `Scripts/Game/Account/SidAccount.cs` | The account state machine (`Unconfigured / Restoring / SignedOut / NeedsNametag / Ready`), sessions (refresh token in `UserData/sidney_account.json`), register / sign in / nametag claim and change / motto / password / verification / delete, offline play + reconnect, profile stats sync (at most once a minute, on manual saves and on quitting to the title). |
| `Scripts/Game/Account/SidAccountUI.cs` | The sign-in card, the profile chip, the profile (window and phone tab) and its dialogs. |
| `Scripts/Game/Account/SidAccountForm.cs` | Tab / Shift+Tab / Enter in the forms, and the live nametag check (0.5 s after typing stops). |
| `Scripts/Game/Account/SidNametag.cs` | Nametag cleaning, rules, database key, suggestions. |
| `Scripts/Game/Account/SidAccountTest.cs` + `Tools/test_account_on_d.ps1` | End-to-end test against the real project (only with `-sidneyAccountTest`). |
| `Editor/SidneyFirebaseConfig.cs` | Copies the web config from `env.local.txt` into `Resources/Account/firebase.json` (git-ignored) on editor load and before every player build. |
| `Docs/firebase/database.rules.json` | The Realtime Database rules (published Oct 26, 2026). |

Hooks in existing files: `SidGame.Start` calls `SidAccount.Boot()`; `NewGame` / `Continue` refuse to start without an
account; `SaveNow` / `QuitToMenu` sync the profile stats; `SidMenu` builds the sign-in card or the play buttons (+ chip,
*My profile*) and rebuilds when the account changes; the creator uses the nametag; the pause menu
has *My profile*; `SidPhone` has the Profile tab; `SidSave.AccountId` puts the save in `UserData/accounts/<uid>/launch/`
(settings stay machine-wide in `UserData/`). The in-game name (`SidSave.Settings.playerName`, used by dialogue,
letters and the online name tags) is the nametag.

**Automated runs** (any other `-sidney...` flag: tours, audits, online tests) skip accounts completely and keep the
shared save folder, so all existing tests behave as before. `-sidneyRequireAccount` puts the gate back for them.

### Data in Firebase (project `stitchinggame-1941e`)

* **Authentication → Email/Password**: the accounts (display name = nametag).
* **Realtime Database**, everything under `sidneyHarbor/`:
  * `nametags/<key>` = `{ uid, name, at }`, where key = lower-case nametag with `.` → `,` (`john smith jr,`).
    Anyone can look up one key (the availability hint works before signing in); signed-in players can also list them by prefix, 20 at a time (Find players).
  * `users/<uid>` = `{ nametag, nametagKey, motto, createdAt, lastSeen, stats: { day, coins, friends, bestHearts, quilts, fish, coffees, flowers, playMinutes, look, home, houses, nationality } }`.
    Readable by signed-in players, writable only by its owner. No email is stored here.
  * `social/<uid>/...` and `presence/<uid>`: friends, requests, blocks and online status (see `Docs/SOCIAL.md`).
    Since the friends update, signed-in players can also list nametags by prefix (Find players, 20 at a time).

The rules make uniqueness the server's job, not just the game's: a nametag can only be created by the account it names,
only if it is free, only under the key that matches its name, and only together with that account's profile pointing
at it. Changing nametag must release the old one in the same write (one nametag per account). Claims, changes and
deletions are single atomic multi-path writes, so two players racing for one nametag can't both get it.

### Configuration

`env.local.txt` (project root, git-ignored) holds the Firebase **web** config (`apiKey`, `authDomain`, `databaseURL`,
`projectId`, ...). Those values are public identifiers; access is controlled by the rules above. The build copies them
into the game (`Resources/Account/firebase.json`, also git-ignored). **A build made without `env.local.txt` shows
"Accounts aren't set up" and can't start a game.** In the editor, `env.local.txt` is read directly.

Firebase console settings this relies on: Authentication → Sign-in method → **Email/Password enabled** (it is), and the
rules in `Docs/firebase/database.rules.json` published under Realtime Database → Rules. Password-reset and
verification emails use Firebase's default templates (Authentication → Templates).

## Testing

```
powershell -File Tools/test_account_on_d.ps1
```

Needs a fresh player build (`Tools/build_update2_on_d.ps1 -Steps player`). Runs the game windowed with its own save
folder and `-sidneyAccountTest`: creates two throwaway accounts (`sidtest-<id>-a/b@example.com`), checks the gate, the
forms, nametag rules and uniqueness (in the game and directly against the server), the profile on the title, pause menu
and phone, sessions (relaunch, offline + reconnect, wrong / changed passwords, *keep me signed in* off), per-account
saves, isolation from beta saves and backups, and deletion, then deletes both accounts (also when something failed). Results:
`LocalToolData/Account/test/<time>/checks.txt` + screenshots.

Oct 26, 2026: 71/71 PASS on two runs. Regression: the interface-flow audit (`-sidneyInterfaceFlowAudit`, an automated
run, so no account gate) passes at 1280×720, 1920×1080 and 1024×768 with zero runtime errors.

## Not done yet / next steps

* Saves are per account but stay on the computer. The profile's numbers sync, the town itself doesn't (a cloud save
  could live under `sidneyHarbor/saves/<uid>`).
* Sign-in with Google or Apple, and seeing other players' profiles online (the data is readable already).
* Windows protects remembered refresh tokens with current-user DPAPI. Release builds and the launcher share
  `%LOCALAPPDATA%\Sidney Harbour\sidney_account.json`. Existing sessions migrate on save. On other platforms, untick
  *Keep me signed in* on shared computers.
* Nametags are ASCII only (no accents) because the database rules check the key with `toLowerCase()`.

## Welcome gift (800 coins, once per account)

New accounts find a Welcome Mail in their mailbox with a one-time gift of 800 coins. The database enforces the "once":
`rewards/<uid>/welcome` can only be **created** (never overwritten or deleted) by its own account, only while
`users/<uid>/createdAt` (a write-once server timestamp) is at or after the cutoff `1795111072000` (Nov 19, 2026). Every
account made before the cutoff, so every existing player, is refused by the rules. The game (`SidAccount.ClaimWelcome`)
grants the coins only after that write succeeded, so repeated opening, a second session, signing in again, another computer
or another town can never pay twice. **The updated `Docs/firebase/database.rules.json` must be published (Realtime Database →
Rules) before the gift works; until then the mailbox says the gift is held.** The `createdAt` cutoff lives in both the rules
and `SidAccount.WelcomeCutoffMs`; keep them equal. The amount (`SidEconomy.WelcomeCoins`, 800 since Economy Consistency)
is checked by the rules too: they accept 800, and 100 for older builds. Rules published before the rescale accept only 100,
so a refused claim is tried once more with 100 (`SidAccount.WelcomeCoinsBeforeRescale`) and the full 800 is still paid.
Publish the updated rules anyway, so the claim records the real amount. Check: `-sidneyWelcomeAudit <dir> -sidneySaveDir <dir>`.
Limit: Realtime Database rules cannot read the Auth account's creation date, so a tampered client could try to fake a new
`createdAt`; a Cloud Function that grants the coins would close that gap completely.
