# Registration (Sign Up) screen (UI Toolkit): implementation report

Implements the approved Registration frame (1920 x 1080) and the "Components and Assets" sheet with Unity UI Toolkit, connected to the
existing account system. It follows the login screen (`Docs/LOGIN_SCREEN.md`) in structure, and reuses its backdrop, portraits, field,
eye and button styles.

## What was built

| Piece | File |
|---|---|
| Layout (UXML) | `Assets/Sidney/Resources/UI/Register/SidRegister.uxml` |
| Styles and states (USS), on top of the login screen's `SidLogin.uss` | `Assets/Sidney/Resources/UI/Register/SidRegister.uss` |
| Controller (validation, live username check, registration, states) | `Assets/Sidney/Scripts/Game/SidRegisterScreen.cs` |
| Icons and shadow (redrawn from the sheet) | `Resources/UI/Register/icon-check-white.png`, `icon-check-green.png`, `icon-alert.png`, `shadow-soft.png`, drawn by `Tools/build_register_icons.py` |
| Font | `Resources/Fonts/Quicksand-SemiBold.ttf` (static cut at wght 600 of the OFL variable font; licence `Quicksand-OFL.txt` already in the folder) |
| Reused from the login screen | harbour (`Title/background.png`, identical to the supplied image), `avatar-grandma.png`, `avatar-grandpa.png` (both byte-identical to the supplied ones), `icon-back.png`, `icon-eye.png`, `icon-eye-off.png`, `SidLoginTheme.tss`, Quicksand Medium / Bold, Fredoka |
| Wiring | `SidMenu.cs` (builds it, Esc), `SidAccountUI.cs` (`ShowSignIn`), `SidLoginScreen.cs` (`Settings()` shared) |
| Audit and comparison tool | `SidRegisterScreenAudit.cs`, `Tools/compare_register.ps1` |

The screen is a UI Toolkit panel (1920 x 1080 reference, scale with screen, width/height weighted 0.5, like the title and the login
screen). `SidMenu.BuildMain` creates it over the title whenever the signed-out Create account form is wanted
(`SidRegisterScreen.Wanted`: signed out, no age block, `GateTab == Register`), so it is shown, hidden and destroyed with the title.

## Behaviour

| Element | Does |
|---|---|
| Email Address | Accepts input; checked when you leave it and when you press Create Account |
| Create a Password | Masked with `•`; the eye shows / hides it. At least 10 characters (the frame's placeholder), at most 128 |
| Username | 3 to 20 characters (the account system's nametag rules). Checked half a second after typing stops: **Checking…**, then a green outline with a tick and "“name” is available.", or a red outline with the sheet's message *This username is not available,* and the link *Try a suggested username.*, which fills in a free-looking variation (`SidNametag.Suggest`) and checks it. Rule violations are shown in the player's words ("A username needs at least 3 characters.") |
| Email Preferences box | Ticks / unticks (mouse, Space, Enter); recorded as `SidAccount.MarketingOptIn` |
| Create Account | Checks the form, then asks the date of birth (see deviations), then `SidAccount.Register(username, email, password, password, birth, SidAccount.Remember, ...)`. While waiting: "Creating account…" (pulsing), the whole form locked. Success: the account system raises `Changed`, and the title is rebuilt signed in (welcome gift, profile chip) exactly as before. Under-age: `AgeBlock` is set and the existing restriction card appears; nothing is sent to the server |
| Errors from the account system | "already an account" → under the email; "already taken" → under the username with the suggestion link; weak password → under the password; anything else (no connection, too many tries...) → one line under the terms text |
| Terms of Service. | Opens `SidRegisterScreen.TermsUrl` when one is set; there is none yet, so it says "The Terms of Service page isn't available yet." |
| Back, Sign In | The login screen (the email typed here is carried to it by Sign In) |
| Esc | Closes the age question first, then the gate (back to the title), as for the login screen |
| Enter | In a field: Create Account (in the age question: Continue). Tab / Shift+Tab walk the form |

**Duplicate submissions**: `busy` is set synchronously before the request leaves; Enter arriving as both a key and a "submit" event is
absorbed by a 0.25 s guard; `SidAccount.Launch` refuses a second request while one runs; the button, fields, checkbox, links and Back are
disabled while waiting. The audit presses Create / Continue twice in one frame and checks the request is made once.

## States

Back (from the sheet): Default (no outline) / Hover (navy outline + soft shadow, arrow nudges) / Pressed (outline, darker face) / Focus (blue
outline). Create Account and Sign In: Default / Hover (lifts, thicker lip) / Pressed / Focus / Disabled and Loading. Fields: Default /
Hover / Focus (blue outline, 2 px bigger all round, as in the frame) / Error (#D42A2A) / Success (#479800 + tick) / Busy. Checkbox:
unticked / hover / focus / ticked (#2A75D4 with a white tick). Colours are the sheet's, sampled from it.

## Responsive layout

Same rules as the login screen: a 500 px column centred in the left half (content 879 px high, starts at y 100 at 1080), one full-screen
"cover" picture, portraits placed as percentages. Verified at 1920x1080, 1280x720, 1366x768, 2560x1080, 1024x768, 1280x1024, 960x540,
800x600 and 3840x2160: everything inside the screen, no two elements overlapping, the form in the left half, the terms line centred, no text
wider than its box. Images: `resolution-*.png`.

## Visual comparison with the reference

The 1920 x 1080 render was compared pixel by pixel with the reference (`Tools/compare_register.ps1`; images `comparison-side-by-side.png`,
`comparison-diff.png`):

| Region | Mean difference (0-255) | Pixels off by more than 24 |
|---|---|---|
| Whole screen | 1.17 | 0.91 % |
| Right half (painted harbour) | 0.64 | 0.01 % |
| Grandma / grandpa portraits | 1.47 / 0.69 | 0.03 % / 0.01 % |
| Email / password / username (labels + fields) | 1.19 / 2.70 / 0.94 | 1.6 / 3.8 / 1.2 % |
| Supportive text, checkbox + text | 3.54, 4.08 | 6.1 %, 8.2 % |
| Create Account / Sign In | 4.34 / 7.79 | 5.1 / 8.0 % |
| Back, Email Preferences, "Already have an Account?" | 6.08, 5.49, 4.04 | text |
| Terms line | 19.96 | text, see below |
| Heading | 27.05 | text, see below |

Layout: every box sits on the frame's coordinates to the pixel, checked by the audit (Back 254,113 text, 230,100 pill 120x50; fields 230,339 /
445 / 551, 500x54; note 230,613; Email Preferences 230,657; box 230,694 24x24; Create Account 230,758 500x56; prompt 230,887; Sign In
395,925 170x54; portraits 1209,594 and 1608,484). The terms line spans x 285..675 exactly as in the frame. The remaining differences are
glyph anti-aliasing (the frame comes from a browser renderer) and, in the heading, the typeface (below).

## Deviations from the approved design / missing assets

| Item | What was done |
|---|---|
| **Date of birth** | The frame has no such field, but the account system must screen age (18+, `SidAccount.AgeCheck`; the database rules require the age record to create a profile). So the form is exactly the frame, and pressing Create Account opens a small dialog in the same style ("One last thing", Date of Birth `MM / DD / YYYY`, Continue / Cancel). **This dialog is a new element that needs the design team's approval**; if they prefer another place for it (a field in the form), it is a small change. |
| Confirm password | Not in the frame; the account system takes one, so the password is sent as its own confirmation. The eye lets the player check what was typed. |
| Password length | The screen requires 10 characters (what the placeholder says); `SidAccount` itself accepts 6+. Existing accounts are not affected. |
| Newsletter box | The preference is only recorded on this computer (`SidAccount.MarketingOptIn`, in `sidney_account.json`): the database rules refuse any extra field on a profile (`users/$uid/$other`), and nothing sends mail yet. Sending it to the server needs a rules change and a consent decision. |
| Terms of Service | There is no published terms page. The link is live but has no URL (`SidRegisterScreen.TermsUrl`). Please supply one. |
| Heading typeface | Same as the login screen: the face was not named; Fredoka SemiBold matches the layout (41 px, 52 px lines) but not the letterforms exactly ("y", "r", "w"), so the heading is the largest remaining difference. Supply the font and swap the `url(...)` in `.login-title` (it is shared with the login screen). |
| Quicksand SemiBold | Not in the project. The body text of the checkbox, supportive text and terms line matched weight 600 better than Medium; a static cut was made like the login's Medium / Bold. |
| Icons | Check (box), green check, and the red warning were not supplied as files; redrawn from the sheet at 4x. |
| Back button | Built from the sheet (pill, hover outline and shadow). The shadow is a blurred picture (USS has no box-shadow). The login screen's Back keeps its own look; they differ, as the two frames do. |
| Underline of links | Drawn as a border (USS has no underline); the frame's underline is anti-aliased across 3 rows, ours is 2 solid rows. |
| Error / busy / success lines | Not in the frame beyond the sheet's Error row; placed in the existing gaps so nothing moves. The line for connection problems is under the terms text. |
| Loading, hover, pressed, focus | Not in the frame; follow the title / login buttons and the sheet. |
| Text size setting | The screen stays at the design size (like login). |
| "Sign Up" fallback | The old uGUI Create account card (`SidAccountUI.RegisterCard`) is no longer reached from the title; it remains as fallback code. |

## Tests

Run with the Hub editor (the portable one cannot run batch mode here; **the output folders must have no spaces in their path**, because the
arguments are split on spaces):

```
Tools/run_unity_on_d.ps1 -UnityPath "C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe" -Graphics -NoQuit `
  -Method SidneyHarbor.Editor.SidTitleScreenRunner.Run -ExtraArgs -sidneyRegisterScreenAudit,C:\sidreg\audit,-sidneySaveDir,C:\sidreg\save,-sidneyRegisterStandalone
# in the real town scene, signed out (integration checks):
  -Method SidneyHarbor.Editor.SidTitleScreenRunner.RunInGame -ExtraArgs -sidneyRegisterScreenAudit,C:\sidreg\game,-sidneySaveDir,C:\sidreg\save2,-sidneyRequireAccount
Tools/compare_register.ps1 -Reference Docs/register-screen/reference-1920x1080.png -Candidate <folder>/panel-1920x1080.png -Out <folder>
```

| Run | Result |
|---|---|
| Standalone panel (`SidRegisterScreenAudit`) | 409 checks, 0 failures (`audit-standalone-checks.txt`) |
| In the town scene, signed out | 418 checks, 0 failures (`audit-in-game-checks.txt`) |

Covered: wording; layout against the frame to the pixel and at the 9 window shapes above; every state of Back, the push buttons, fields and
checkbox (colours checked against the sheet's); typing, masking, eye; each validation (empty form, malformed email, short password, bad or
short username) and how errors clear; the live username check (stubbed "taken" and "free", and a real read-only check against the account
server); the age dialog (empty, invalid, Cancel, Esc); busy state and form lock; **double press registers once**; the account system receives
the typed values; how each registration error is placed (email in use, username taken meanwhile, no connection); a successful answer leaves
nothing stuck; in the game: the title underneath with no way to play, Sign Up opens the screen, Back and Sign In return to login (email carried), Esc order,
the title's Log In button reopens the gate, and an **under-age date through the real `SidAccount.Register`** ends at the restriction card with
nobody signed in and nothing sent.

**Not verified:**
- **A successful registration against the real account server.** The audits answer `SidAccount.Register` themselves
  (`SidRegisterScreen.RegisterOverride`, like `SidAccount.TestDb`) because registering creates real accounts on the live project.
  `SidAccountTest` (throwaway accounts, deleted afterwards) was updated to drive this screen but **not run**.
- Real mouse hover / clicks and real keystrokes in a window (the audit drives the same events from code). Please click through it once in the editor.
- The look of the screen over the live title (batch mode has no Game view). It is a separate full-screen panel above the title.
- `SidAgeAudit` and `SidTitleScreenAudit` were updated for the new screen but not re-run.

## Modified and new files

Modified:
- `Assets/Sidney/Scripts/Game/SidMenu.cs`: builds the registration screen; Esc closes its age dialog first
- `Assets/Sidney/Scripts/Game/Account/SidAccountUI.cs`: `ShowSignIn`
- `Assets/Sidney/Scripts/Game/Account/SidAccount.cs`: `MarketingOptIn` (a stored flag, additive)
- `Assets/Sidney/Scripts/Game/SidLoginScreen.cs`: `Settings()` made `internal` so both screens share one panel
- `Assets/Sidney/Scripts/Game/SidLoginScreenAudit.cs`, `SidAgeAudit.cs`, `Account/SidAccountTest.cs`: drive the registration screen instead of the old Create account card
- `Docs/ACCOUNTS.md`

New:
- `Assets/Sidney/Scripts/Game/SidRegisterScreen.cs`, `SidRegisterScreenAudit.cs` (+ `.meta`)
- `Assets/Sidney/Resources/UI/Register/` (+ `.meta`): `SidRegister.uxml`, `SidRegister.uss`, `icon-check-white.png`, `icon-check-green.png`, `icon-alert.png`, `shadow-soft.png`
- `Assets/Sidney/Resources/Fonts/Quicksand-SemiBold.ttf` (+ `.meta`)
- `Tools/build_register_icons.py`, `Tools/compare_register.ps1`
- `Docs/REGISTER_SCREEN.md`, `Docs/register-screen/` (reference, implementation, side by side, diff, states, errors, resolutions, audit logs)

Unchanged: `SidFirebase`, the rest of `SidAccount`, the login screen's look, the database rules. Nothing has been committed.
