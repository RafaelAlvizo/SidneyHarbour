# Registration (Sign Up) screen (UI Toolkit): implementation report

Implements the approved Registration frame (1920 x 1080, `Docs/register-screen/reference-1920x1080.png`) and the Design Team's Dropdown
component sheet (`reference-dropdown.jpg`) with Unity UI Toolkit, connected to the existing account system. It follows the login screen
(`Docs/LOGIN_SCREEN.md`) in structure and reuses its backdrop, portraits, field, eye and button styles.

**The "Old age" window (Date of Birth, "One last thing") is gone**: its UI, its code (`SidAccount.AgeCheck`, `AgeBlock`, `AgeMessage`,
the restriction card and `SidAgeAudit`) and its date field are removed. The frame replaces it with a notice and a checkbox (below).
The previous design's frame is kept in `Docs/register-screen/reference-v1/` and the removed dialog in `removed-old-age-window.png`.

## What was built

| Piece | File |
|---|---|
| Layout (UXML) | `Assets/Sidney/Resources/UI/Register/SidRegister.uxml` |
| Styles and states (USS), on top of the login screen's `SidLogin.uss` | `Assets/Sidney/Resources/UI/Register/SidRegister.uss` |
| Controller (validation, live username check, age box, Country, registration, states) | `Assets/Sidney/Scripts/Game/SidRegisterScreen.cs` |
| Dropdown component (field, option list, keyboard, type-ahead) | `Assets/Sidney/Scripts/Game/SidDropdown.cs` |
| Countries (199, code → name) | `Assets/Sidney/Scripts/Game/Account/SidNationality.cs` (`Countries`, `Name`) |
| New pictures: dropdown arrow (down / up), small tick, info icon, list shadow | `Resources/UI/Register/icon-chevron-down.png`, `icon-chevron-up.png`, `icon-check-small.png`, `icon-info.png`, `shadow-panel.png`, made by `Tools/build_register_assets.py` from the two references |
| Earlier pictures still used | `icon-check-white.png`, `icon-check-green.png`, `icon-alert.png`, `shadow-soft.png` (`Tools/build_register_icons.py`) |
| Fonts | Quicksand Medium / SemiBold / Bold, Fredoka (all in `Resources/Fonts/`) |
| Reused from the login screen | harbour (`Title/background.png`), `avatar-grandma.png`, `avatar-grandpa.png`, `icon-back.png`, `icon-eye*.png`, `SidLoginTheme.tss` |
| Wiring | `SidMenu.cs` (builds it, Esc), `SidAccountUI.cs`, `SidLoginScreen.cs` (`Settings()`, `Wanted`) |
| Audit and comparison tool | `SidRegisterScreenAudit.cs`, `Tools/compare_register.py` |

The screen is a UI Toolkit panel (1920 x 1080 reference, scale with screen) with its **own** panel settings (see *Responsive layout*).
`SidMenu.BuildMain` creates it over the title whenever the signed-out Create account form is wanted (`SidRegisterScreen.Wanted`: signed out,
`GateTab == Register`), so it is shown, hidden and destroyed with the title.

## Fields, as in the frame

Email Address* · Create a Password* · Username* · Country (dropdown, optional) · the 18+ notice and its checkbox · the newsletter checkbox ·
Create Account · the Terms line · "Already have an Account?" + Sign In · Back.

## Behaviour

| Element | Does |
|---|---|
| Email Address | Accepts input; checked when you leave it and when you press Create Account |
| Create a Password | Masked with `•`; the eye shows / hides it. At least 10 characters (the frame's placeholder), at most 128 |
| Username | 3 to 20 characters (the nametag rules). Checked half a second after typing stops: **Checking…**, then a green outline with a tick and "“name” is available.", or a red outline with *This username is not available,* and the link *Try a suggested username.* (fills in a free-looking variation and checks it). Rule violations are shown in the player's words |
| Country | The Dropdown component (below). Optional: stored as the player's nationality (`stats.nationality`, the code), which the My Profile screen already shows |
| "We required players to be 18 years old or over, please confirm your age" + "I Am at least 18 years old of age." | The checkbox is **required**. Create Account with it unticked is refused before anything is sent: the notice turns red and says *Please confirm that you are 18 or older to continue.*, the box gets a red outline and takes the focus. Ticking it puts the notice back |
| Send me news and special offers | Ticks / unticks (mouse, Space, Enter); recorded as `SidAccount.MarketingOptIn` |
| Create Account | Checks the form (first problem is focused), then `SidAccount.Register(username, email, password, password, adult, country, SidAccount.Remember, ...)`. While waiting: "Creating account…" (pulsing), the whole form locked. Success: the account system raises `Changed` and the title is rebuilt signed in (welcome gift, profile chip), exactly as before |
| Errors from the account system | "already an account" → under the email; "already taken" → under the username with the suggestion link; weak password → under the password; missing age → on the notice; anything else (no connection, too many tries...) → one line under the terms text |
| Terms of Service. | Opens `SidRegisterScreen.TermsUrl` when one is set; there is none yet, so it says "The Terms of Service page isn't available yet." |
| Back, Sign In | The login screen (Sign In carries the typed email over) |
| Esc | Closes the Country list while keeping the registration form open. Use Back or Sign In to leave the form. |
| Enter | In a text field: Create Account. Tab / Shift+Tab walk the form (email, password, eye, username, link, Country, age box, newsletter box, Create, Terms, Sign In, Back) |

**Duplicate submissions**: `busy` is set synchronously before the request leaves; Enter arriving as both a key and a "submit" event is
absorbed by a 0.25 s guard; `SidAccount.Launch` refuses a second request while one runs; every control (including Country, both checkboxes,
Sign In and Back) is disabled while waiting. The audit presses Create twice in one frame and checks the request is made once.

### The Country dropdown (`SidDropdown`)

States from the sheet: **Default** (grey outline #9DAAB3, arrow down) · **Hover** (#6E828D) · **Open** (blue #2A74D3, arrow up, list 8 px
under the field, 500 x 319, soft shadow, slim scroll bar) · **Selected** (value in navy) · **Open – Selected** (chosen row light blue
#E9F1FC, bold, ticked; the list opens scrolled to it) · option **Default / Hover (blue text) / Selected**.
Mouse: click opens / closes; click an option picks it; click anywhere else closes it. Keyboard: Enter / Space / Up / Down open it; Up, Down,
Home, End, Page Up / Down move the highlight; typing letters jumps to the next country starting with them ("can" → Canada); Enter / Space
picks; Esc or Tab closes without changing anything.

### What an account stores now (age, country)

The date of birth is no longer asked or stored. The account system keeps the database's age record satisfied by writing, in the same atomic
claim that creates the profile, `ageGate/<uid> = { adultSince: <server time>, at: <server time> }` — "this account confirmed it was 18+ at this
moment". `SidAccount.Register` and `ClaimFirstNametag` refuse (`SidAccount.AgeRequired`) when called without the confirmation, before any
network call, so no other caller can skip it. **The Firebase rules are unchanged** (`ageGate/$uid` and `createdAt` already accept this).
Existing accounts and player data are untouched. Country goes to `users/<uid>/stats/nationality` (an existing, allowed stat).

## States

Back (from the sheet): Default / Hover (navy outline + soft shadow, arrow nudges) / Pressed / Focus (blue outline). Create Account and Sign In:
Default / Hover (lifts, thicker lip) / Pressed / Focus / Disabled and Loading. Fields: Default / Hover / Focus (blue outline, 2 px bigger all
round, as in the frame) / Error (#D42A2A) / Success (#479800 + tick) / Busy. Checkboxes: unticked / hover / focus / ticked (#2A75D4 with a white
tick) / error (red outline). Dropdown and list: above. Colours are the sheets', sampled from them; the audit forces each state with classes and
checks the colours and movement. Pictures: `Docs/register-screen/state-*.png`, `dropdown-*.png`, `error-*.png`, `loading.png`.

## Responsive layout

A 500 px column centred in the left half, one full-screen "cover" picture, portraits placed as percentages. The form is about 1,000 px tall in the
design, taller than the login form, so on very wide screens (where "width and height weighted evenly" makes the panel only ~930 px tall) it
would run off the top and bottom. This screen therefore has **its own panel settings** (`SidRegisterScreen.Settings()`), and `FitMatch` leans
the width/height weighting towards the height just enough to leave the form room (1920x1080 and every 16:9 size stay at 0.5; 2560x1080
becomes a 2477 x 1045 panel). The login screen's settings are not touched. Verified at 1920x1080, 1280x720, 1366x768, 2560x1080,
1024x768, 1280x1024, 960x540, 800x600 and 3840x2160: everything inside the screen, no two elements overlapping, the form in the left half, the
terms line centred, no text wider than its box. Images: `resolution-*.png`.

## Visual comparison with the reference

The 1920 x 1080 render is compared with the reference by `Tools/compare_register.py` (`comparison-side-by-side.png`, `comparison-diff.png`,
`comparison-numbers.txt`). Mean per-channel difference (0-255) is **1.24** for the whole frame (the painted harbour alone 0.72; the form panel
1.76, with 1.8 % of its pixels differing by more than 24).

Every text, icon, box and button lands within 0-1 px of the frame (25 ink boxes measured; back text, labels, hint, Country label and text,
arrow, info icon, notice text, both checkboxes and their texts, Create Account label, Sign In prompt and button all at 0; the Terms line
and Sign In label ±1; password / username texts ±1; the email box in the picture also includes the text caret, which is why its top edge reads 4 px higher). The audit also checks the layout boxes against the frame's coordinates (Back 230,64;
fields 230,287 / 385 / 483; note 230,545; Country 230,609 500x54; age box 230,741; newsletter box 230,785; Create Account 230,849 500x56;
Sign In 519,972 140x46). What is left: the heading's typeface (below), small differences in the weight of body text and of the Terms link,
and anti-aliasing (the frame comes from a browser renderer). The open list was compared with the sheet's *Open* and *Open – Selected*
blocks by eye: rows, 44 px pitch, tick, selected row and scroll bar match; the shadow was tuned to the sheet's ~12 % darkening at the edge.

## Deviations from the approved design / missing assets

| Item | What was done |
|---|---|
| Heading typeface | The face was not named. Fredoka SemiBold matches the layout (41 px, 52 px lines, ±5 px widths) but not the letterforms ("y", "r", "w", "A"). Supply the font and swap the `url(...)` in `.login-title` (shared with the login screen) |
| Body text weight | Quicksand SemiBold / Bold (the notice is Bold) are the closest cuts in the project; the frame's text still reads a touch heavier, and the Terms link too |
| Dropdown arrow | The frame's arrow is only 20 x 12 px and dotted (anti-aliased browser raster); it is lifted from the frame as a mask and tinted, so it has the same pixels |
| Country | Not required (the frame marks only Email, Password and Username with *). Stored as `stats.nationality`; the 199-country list is built in (`SidNationality.CountryList`) because none was supplied |
| Age confirmation | A checkbox now, not a date: the account system records only "confirmed 18+" (see above). Players who are not 18+ simply cannot tick it; there is no restriction card any more |
| Confirm password | Not in the frame; the account system takes one, so the password is sent as its own confirmation. The eye lets the player check what was typed |
| Password length | The screen requires 10 characters (what the placeholder says); `SidAccount` itself accepts 6+. Existing accounts are not affected |
| Newsletter box | Only recorded on this computer (`SidAccount.MarketingOptIn`, in `sidney_account.json`): the database rules refuse extra profile fields and nothing sends mail yet |
| Terms of Service | There is no published terms page. The link is live but has no URL (`SidRegisterScreen.TermsUrl`). Please supply one |
| Underline of links | Drawn as a border (USS has no underline) |
| Error / busy / success lines, hover / pressed / focus / disabled | Not in the frame beyond the sheets; they follow the sheets, the login screen and the title buttons and sit in existing gaps so nothing moves |
| Text size setting | The screen stays at the design size (like login) |
| Old uGUI card | The old uGUI Create account card (`SidAccountUI.RegisterCard`, `NametagCard`) is still the fallback; both now show a plain "I am at least 18 years old." toggle instead of a date |

### A UI Toolkit pitfall found on the way

Shrinking the form with a `scale` style on the column (the first way of fitting ultra-wide screens) made UI Toolkit raise ~200 assertions
("Assertion failed" in `RenderTreeManager`) the first time the Country list was drawn, even after the scale went back to 1. The fix is the
per-screen panel match above (no element transforms). The audit now counts runtime errors and also checks that the open list really draws its
rows (dark pixels in its area).

## Tests

Run with the Hub editor (**the output folders must have no spaces in their path**, because the arguments are split on spaces):

```
Tools/run_unity_on_d.ps1 -UnityPath "C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe" -Graphics -NoQuit `
  -Method SidneyHarbor.Editor.SidTitleScreenRunner.Run -ExtraArgs -sidneyRegisterScreenAudit,C:\sidreg\audit,-sidneySaveDir,C:\sidreg\save,-sidneyRegisterStandalone
# in the real town scene, signed out (integration checks):
  -Method SidneyHarbor.Editor.SidTitleScreenRunner.RunInGame -ExtraArgs -sidneyRegisterScreenAudit,C:\sidreg\game,-sidneySaveDir,C:\sidreg\save2,-sidneyRequireAccount
python Tools/compare_register.py <audit folder> <output folder>
```

| Run | Result |
|---|---|
| Standalone panel (`SidRegisterScreenAudit`) | **482 checks, 0 failures, 0 runtime errors** (`audit-standalone-checks.txt`) |
| In the town scene, signed out | **490 checks, 0 failures, 0 runtime errors** (`audit-in-game-checks.txt`) |

Covered: wording (incl. the old age window being gone); layout against the frame and at the 9 window shapes; every state of Back, the push
buttons, fields, both checkboxes (colours checked against the sheets); typing, masking, eye; each validation (empty form, malformed email,
short password, bad or short username) and how errors clear; the live username check (stubbed taken / free, and a real read-only check
against the account server); **the age box** (unticked → red notice and box, nothing sent; ticked → cleared); **the Country dropdown** (199
countries, open / close / pick, 8 px under the field, 319 px high, 44 px rows, scrolling, type-ahead, arrows, Enter, Esc, reopening scrolled
to the choice, all border / text / row colours, the list actually drawn); busy state and form lock; **double press registers once**; the
account system receives username, email, password, the age confirmation and the country (optional: also tested empty); how each
registration error is placed (email in use, username taken meanwhile, no connection, age); a successful answer leaves nothing stuck; in the
game: the title underneath with no way to play, Sign Up opens the screen, Back and Sign In return to login (email carried), the Country list closes on Esc and
the form retains its values on a repeated Esc, the title's Log In reopens the gate, and **the real `SidAccount.Register` without the age confirmation** returns the
age message with nobody signed in and no request sent.

**Not verified:**
- **A successful registration against the real account server.** The audits answer `SidAccount.Register` themselves (`RegisterOverride`),
  because registering creates real accounts on the live project. `SidAccountTest` (throwaway accounts, deleted afterwards) was updated to tick
  the age box but **not run**. The new `ageGate` write (`adultSince` = server time) is built to the existing rules but has not been sent to the
  live database: please create one test account and confirm `ageGate/<uid>` and `users/<uid>/stats/nationality` appear.
- Real mouse hover / clicks and real keystrokes in a window (the audit drives the same events from code). Please click through it once in the editor.
- The look of the screen over the live title (batch mode has no Game view); it is a separate full-screen panel above the title.
- `SidTitleScreenAudit` was updated for the new screen but not re-run.

## Modified and new files

Modified:
- `Assets/Sidney/Resources/UI/Register/SidRegister.uxml`, `SidRegister.uss`: the new layout and styles
- `Assets/Sidney/Scripts/Game/SidRegisterScreen.cs`: age box, Country, new registration signature, own panel settings (`FitMatch`)
- `Assets/Sidney/Scripts/Game/SidRegisterScreenAudit.cs`: audit rewritten for the new screen
- `Assets/Sidney/Scripts/Game/Account/SidAccount.cs`: date-of-birth screening replaced by the age confirmation (`Register`, `ClaimFirstNametag`, `AgeRequired`, `MinAge`; `ageGate` write; optional country)
- `Assets/Sidney/Scripts/Game/Account/SidAccountUI.cs`: the old card's date field → an age toggle; `AgeBlock` branches removed
- `Assets/Sidney/Scripts/Game/Account/SidAccountTest.cs`: ticks the age box (not run)
- `Assets/Sidney/Scripts/Game/Account/SidNationality.cs`: `CountryList`, `Countries`, `Name`
- `Assets/Sidney/Scripts/Game/SidMenu.cs`, `SidLoginScreen.cs`: `AgeBlock` removed; Esc closes the Country list first
- `Docs/ACCOUNTS.md`, `Docs/LOGIN_SCREEN.md`, `Docs/TITLE_SCREEN.md`: the date-of-birth mentions
- `Docs/register-screen/reference-1920x1080.png` (the new approved frame) and every picture in that folder (regenerated)
- `Reports/Sidney/TexturedHero/unity-register-audit.log` (tracked audit log, rewritten by the runs)

New:
- `Assets/Sidney/Scripts/Game/SidDropdown.cs` (+ `.meta`)
- `Assets/Sidney/Resources/UI/Register/`: `icon-chevron-down.png`, `icon-chevron-up.png`, `icon-check-small.png`, `icon-info.png`, `shadow-panel.png` (+ `.meta`)
- `Tools/build_register_assets.py`, `Tools/compare_register.py`
- `Docs/register-screen/reference-dropdown.jpg`, `removed-old-age-window.png`, `reference-v1/`, `comparison-numbers.txt`, audit logs, new pictures
- `Reports/Sidney/TexturedHero/unity-register-audit-game.log`

Deleted:
- `Assets/Sidney/Scripts/Game/SidAgeAudit.cs` (+ `.meta`): audited the removed date-of-birth flow
- `Tools/compare_register.ps1`: compared the previous frame; replaced by `compare_register.py`

Unchanged: `SidFirebase`, the rest of `SidAccount`, the login screen's look and panel settings, the database rules. Nothing has been committed.
