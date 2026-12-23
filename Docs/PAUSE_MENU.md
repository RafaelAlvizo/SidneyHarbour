# Pause menu (UI Toolkit)

First built for SH-043 from the Figma frames of December 2026; **redrawn for SH-073 in Day's design**, which this page describes.
**Esc** in town or the HUD's **Menu** tile opens it.

Reference, in `Docs/pause-menu/reference/`: `sh073-paused-game.webp`, `sh073-leave.webp` (and `sh073-hud.webp`, `sh073-hud-components.png`
for the HUD, see `PHONE_HUD.md`). The pictures without `sh073` are the old SH-043 frames. The prototype's source is `src/screens/Menus.tsx` and
`overlays.css`.

## How it is built

| Piece | File |
|---|---|
| Controller: builds the three cards, the copy, the motion and the keyboard focus | `Assets/Sidney/Scripts/Game/SidPauseScreen.cs` |
| Layout of the cards | `Resources/UI/Pause/SidPause.uss`; the buttons, text styles, colours and the corner pill are the phone's (`Resources/UI/Phone/SidPhone.uss`, `SidPhoneKit`) |
| The blurred backdrop | `SidPauseBlur` (in `SidPauseScreen.cs`), `Resources/UI/Pause/SidPauseBlur.shader` |
| What every button does | `SidMenu.cs` (`ShowPause`, `HidePause`, `Back`, `ExitFromPause`) |
| Acceptance audit | `SidPauseMenuAudit.cs` (`-sidneyPauseMenuAudit <folder> -sidneySaveDir <dir>`, built player) |

The panel sorts at 15: above the uGUI canvas (10) and the phone and HUD (11), below the Settings screen it opens (20) and the tutorial card
(40). The GameObject is still named **Modal Paused**, and `SidMenu.PauseOpen`, `ShowPause`, `HidePause` and `Back` behave as before.

## Views and what every button does

| View | Button | Does |
|---|---|---|
| **Paused Game** | Back to Game | closes the menu |
| | Unstuck Me - Back to Home | opens "Go back to your house?" |
| | Settings | opens the Settings screen over the paused game; closing it comes back here |
| | Exit Game | opens "Leave Sidney Harbour" |
| | Close ESC (corner), a click beside the card | closes the menu |
| **Go back to your house?** | Go home | closes the menu and puts you at your front door (`SidGame.ResetToHome`) |
| | Stay here, Back to menu ESC, a click beside the card | back to Paused Game |
| **Leave Sidney Harbour** | Back to Title | saves and goes to the title (`SidGame.QuitToMenu`; online it leaves the session) |
| | Exit Game (red) | saves, then closes the game (online, `SidOnline` leaves the session first) |
| | Back to menu ESC, a click beside the card | back to Paused Game |

"Go back to your house?" is not in the design; it is drawn like the Leave card. Without a home yet the button reads "Unstuck Me - Back to
Bevan Avenue". During the older tutorial the card grows by two buttons, **Restart tour** and **Leave the tutorial**.

## Keys and focus

| Key | Does |
|---|---|
| ↓ / → / S / Tab | next button (in reading order, round the end; the corner pill is last) |
| ↑ / ← / W / Shift+Tab | previous button |
| Enter / Space | picks the focused button |
| Esc | on Paused Game: back to the game. In a dialog: back to Paused Game. In Settings: closes Settings. |

The menu opens on **Back to Game** without a ring, as drawn: the first arrow key shows the ring, and moving the mouse hides it. "Leave Sidney
Harbour" opens on **Back to Title**, the safe choice. Leaving a dialog focuses the button that opened it.

## Measured from the design (1920 x 1080)

| Element | Value |
|---|---|
| Paused Game | 548 x 535 at 686, 271 (6 px of it the navy foot); radius 48; the town picture 114 x 84 |
| Leave Sidney Harbour, Go back to your house? | 548 x 448 at 686, 314 |
| Buttons | 402 x 57 (52 px face, 5 px edge), 73 apart, from x 759; first at y 493 (Paused Game) and 490 (dialogs) |
| Notice | 402 x 64, #E8F1FC, a 40 px #1357AE square with the save icon |
| Exit Game (red) | #F14641, #F56B67 under the pointer |
| Corner pill | right edge at 1840, bottom at 1040 |

## The backdrop

The design shows the HUD out of focus behind the menu. The HUD is drawn over the cameras, where a camera effect cannot reach it, so
`SidPauseBlur.BeginWithHud` keeps the HUD up for one more frame, takes a picture of the finished screen, blurs it once and shows it while the
menu (and Settings over it) is open. The HUD itself then steps aside. Online the town keeps running, but this picture stands still. During
the tutorials, in batch mode, and if the window is resized under the menu, the live blur of the town is used instead. The shade over it halves
the picture: 76 % black in the game's linear colour.

## Decisions

1. **Settings opens the real Settings screen**, and the old list's other entries stay out: saving is automatic, Photo mode is **K**, People &
   friends is **P**, the tour is on the title screen.
2. **Copy to review with Design**: the Leave dialog says "Anything since your last save will be lost.", as drawn. In fact both of its buttons
   save first, so nothing is lost.
