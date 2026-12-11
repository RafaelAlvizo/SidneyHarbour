# Pause menu (UI Toolkit): implementation report (SH-043)

The pause menu and its two dialogs, rebuilt from the approved Figma frames with Unity UI Toolkit. **Esc** in town opens it. It replaces
the uGUI list that `SidMenu.ShowPause` used to build.

The six Figma pictures are kept in `Docs/pause-menu/reference/`:

| Picture | Shows |
|---|---|
| `paused.png` | Paused: the day and time, Resume (focused), Unstuck me, Settings, Exit Game, the key hints |
| `go-home.png` | "Go back to your house?": Stay here / Go home (focused) |
| `leave.png` | "Leave Sidney Harbour?": Back to Title (focused) / Exit Game (red), the cross |
| `settings-focus-toast.png` | Paused with Settings focused and a "Settings are coming soon" note (see "Decisions") |
| `button-states.png` | Primary and Secondary buttons: default, hover, pressed, focus |
| `overview.png` | All five frames side by side |

## How it is built

| Piece | File |
|---|---|
| Layout (UXML): the three cards, the shades, the key hints | `Assets/Sidney/Resources/UI/Pause/SidPause.uxml` |
| Styles and states (USS) + theme | `Resources/UI/Pause/SidPause.uss`, `SidPauseTheme.tss` |
| The blurred backdrop | `Resources/UI/Pause/SidPauseBlur.shader` (a separable Gaussian), run by `SidPauseBlur` |
| Controller: views, copy, keyboard focus, icons, blur | `Assets/Sidney/Scripts/Game/SidPauseScreen.cs` (`SidPauseScreen`, `SidPauseIcons`, `SidPauseBlur`) |
| What every button does | `Assets/Sidney/Scripts/Game/SidMenu.cs` (`ShowPause`, `HidePause`, `Back`, `ExitFromPause`) |
| Acceptance audit | `Assets/Sidney/Scripts/Game/SidPauseMenuAudit.cs` (`-sidneyPauseMenuAudit <folder> -sidneySaveDir <dir>`), run by `LocalToolData/pause-run.ps1 [-Build]` |

It follows the Settings, Map and Profile screens: a UI Toolkit document with its own panel settings (1920 x 1080 reference, match 0.5),
a controller and an audit. The panel sorts at 15: above the uGUI canvas (10) and its toasts, below the Settings screen it opens (20) and
the tutorial card (40), which explains the menu during the tutorial. The GameObject is still named **Modal Paused** under the UI root, and
`SidMenu.PauseOpen`, `ShowPause`, `HidePause` and `Back` behave as before, so the code and audits that use them did not change.

## Views and what every button does

| View | Button | Does |
|---|---|---|
| **Paused** | Resume | closes the menu |
| | Unstuck me · Back to my house | opens "Go back to your house?" |
| | Settings | opens the Settings screen over the paused town; closing it comes back here with Settings focused |
| | Exit Game | opens "Leave Sidney Harbour?" |
| **Go back to your house?** | Stay here | back to Paused (Unstuck me focused) |
| | Go home | closes the menu and puts you at your front door (`SidGame.ResetToHome`, unchanged) |
| **Leave Sidney Harbour?** | Back to Title | saves and goes to the title (`SidGame.QuitToMenu`, unchanged; online it leaves the session) |
| | Exit Game | saves, then closes the game (online, `SidOnline` leaves the session first) |
| | ✕ | back to Paused (Exit Game focused) |

The copy changes with where "home" is:

| Where you are | Button | Dialog title | Dialog button |
|---|---|---|---|
| your own house | Unstuck me · Back to my house | Go back to your house? | Go home |
| the cottage | Unstuck me · Back to my cottage | Go back to your cottage? | Go home |
| no home yet | Unstuck me · Back to Bevan Avenue | Go back to Bevan Avenue? | Go there |
| the tutorial | Unstuck me · Start of this step | Start this step again? | Go back |

In the tutorial the card also shows **Skip this step** and **Leave the tutorial** under Unstuck me (Secondary buttons, 16 px apart),
and the subtitle reads "Tutorial · practice meadow". The card grows by 208 px and stays clear of the key hints.

## Keys and focus

| Key | Does |
|---|---|
| ↓ / → / S / Tab | next button (in reading order, round the end) |
| ↑ / ← / W / Shift+Tab | previous button |
| Enter / Space | picks the focused button |
| Esc | on Paused: Resume. In a dialog: Cancel (back to Paused). In Settings: closes Settings. |

The menu opens with **Resume** focused. "Go back to your house?" opens with **Go home** focused, and "Leave Sidney Harbour?" with **Back
to Title**, the safe choice. Leaving a dialog focuses the button that opened it. The focus ring is the design's Focus state and is shown
while the keyboard is in use. Moving the mouse hides it, and the buttons then show their own Hover and Pressed looks. The hint bar reads
"Esc Resume" on Paused and "Esc Cancel" in the dialogs, as drawn.

## Measured from the design (1920 x 1080)

| Element | Value |
|---|---|
| Paused card | 742 x 625 at 589, 228; 3 px navy outline #2D4361, a 6 px navy lip below, corner radius 97, paper #F7F4E2 |
| Dialog cards | 912 x 425 at 504, 327 (Go back) and 912 x 466 at 504, 307 (Leave; Figma had 536 at 272, see below) |
| Buttons | 88 high: 3 px outline, 69 px face, 6 px lip, 10 px foot; radius 33. Primary #2A75D4 on #276BC3; Secondary #F8F6E7 on #DADAD0 |
| Button states | hover: the face rises 3 px. Pressed: the face sinks 2 px. Focus: a 9 px navy ring (3 px at the foot) |
| Paused buttons | 634 wide from x 643; Resume y 468, Unstuck me 572, Settings / Exit Game y 705 (305.5 each, 23 apart) |
| Dialog buttons | 391.5 wide, 23 apart, from x 558; y 617 (Go back) and 636 (Leave); the cross is 69 x 77 at 1302, 370, on the title's line |
| Type | titles Sour Gummy Bold 63; subtitle Quicksand SemiBold 29; buttons Quicksand Bold 29 ("· Back to my house" SemiBold); dialog copy Quicksand SemiBold 28 on 37 px lines, 690 px wide; hints Quicksand SemiBold 24; key caps Quicksand Bold 23 |
| Danger | Exit Game in the Leave dialog: red #C23834 label and icon on a Secondary button |
| Key hints | a 60 px pill, rgba(28, 51, 85, 0.92), 30 px above the bottom, centred; key caps 43 high (40 / 75 / 53 wide), cream on a navy rim with a 5 px foot, Quicksand Bold 23 |
| Backdrop | the town blurred (Gaussian about 13 px at 1080p) under a shade that halves it; a dialog adds a second one (every backdrop pixel of a dialog frame is half of the Paused frame's). The game blends UI in linear colour, so the shade is 76 % black (50 % only darkens to about 0.65) |
| Icons | play, house, cog, exit arrow, left arrow, cross, chevrons: drawn with Painter2D (`SidPauseIcons`) so they stay sharp at any size |

## Decisions (agreed for SH-043)

1. **Settings opens the real Settings screen.** The Figma has Settings show a "Settings are coming soon" note. The game already has a
   working Settings screen (`SidSettingsScreen`), which the pause menu opened before. Showing the note instead would take Settings away from
   paused players, so the note is not used. The frame's Settings focus ring is what you see when you come back from Settings.
2. **The menu has exactly the four designed buttons, plus the tutorial's two.** The old list also had Save game, Photo mode, My profile,
   People & friends, Controls and Play tutorial. Other ways in remain:
   - saving: autosave every 90 s, and on Back to Title / Exit Game;
   - Photo mode: **K** and the phone;
   - People & friends: **P**;
   - My profile: the title screen and the phone;
   - Play tutorial: the title screen.

   The full **Controls** list is no longer reachable from inside the game; the HUD's key hints cover the first days. The automated
   tours' **Weather** button is gone too: the audit opens `SidWindows.Weather` directly.
3. **Leave dialog layout (design review, 2026-12-11)**: the Figma frame put the cross on its own row above the title, which left an empty
   band at the top of the card. At the design review the title was moved up to the same line as the cross, with the cross beside it. The
   title sits 53 px from the top like the other cards, and it is centred 23 px left of the card's middle so it clears the cross by about 20 px.
   The body and buttons moved up 70 px with it, so the card is 466 high instead of 536.
4. **Copy to review with Design**: the Leave dialog says "Anything since your last save will be lost", as drawn. In fact both of its
   buttons save first, so nothing is lost. "Your progress is saved." would be accurate.

## Other changes

| Change | File |
|---|---|
| The tutorial's "game menu" step describes the new menu | `SidTutorial.cs` |
| "Leave this online session first (Esc, Exit Game, Back to Title)." (was "Esc, Back to title") | `Online/SidOnline.cs` |
| Audits that pressed the old uGUI buttons by name now use `SidPauseScreen.Press` / `Has`, or open the window directly | `SidMenuLayoutAudit`, `SidInterfaceFlowAudit`, `SidClickMoveAudit`, `SidPolishAudit`, `SidPhotoModeAudit`, `SidExpansionAudit`, `SidTutorialAudit`, `Online/SidOnlineTestSleep`, `Account/SidAccountTest` |

`SidTutorial.FromPause` (the old "Play tutorial" button) is no longer called; it was left in place.

## Verification

Run on 2026-12-11: `LocalToolData/pause-run.ps1 -Build` (the PlayerOnly build, then the `-sidneyPauseMenuAudit` run at 1280x720).

- The player build succeeded with 0 errors.
- The in-game audit passed: **71 PASS, 0 FAIL** (`RESULT PASS failures=0`). It wrote `checks.txt` and captures 00–10 to `LocalToolData/PauseMenuAudit/`.
- What the audit covers:
  - Esc opens and closes the menu; the blur, HUD hiding and input lock work.
  - Every card, button, icon and hint rect matches the design to within 1.5 px. The tutorial layout is checked to within 4 px because of rounding at 720p.
  - Copy, the focus ring, and keyboard and mouse navigation on all three views.
  - Unstuck → "Go back to your house?": Stay returns to the menu, and Go home really teleports the player.
  - Settings opens over the pause and goes back to it with the Settings focus.
  - Leave dialog: the ✕ sits on the title's line and clears the title. ✕ and Esc return to the menu. Exit Game saves, then quits through a test hook. Back to Title works.
  - The layout holds at 1280x720, 1024x768 and 1366x768.
- The backdrop measured against the unpaused town is about 0.46× behind the menu and about 0.2× behind a dialog, close to Figma's ~0.5× and ~0.25×. The hint bar colour reads (30,53,83) against the design's (32,53,83).
