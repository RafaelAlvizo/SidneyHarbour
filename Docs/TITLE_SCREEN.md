# Title screen (UI Toolkit) — implementation report

Implements the approved Figma "Title Screen v1" (1920 x 1080) with Unity UI Toolkit.

## What was built

| Piece | File |
|---|---|
| Layout (UXML) | `Assets/Sidney/Resources/UI/Title/SidTitle.uxml` |
| Styles, button states (USS) | `Assets/Sidney/Resources/UI/Title/SidTitle.uss` |
| Panel theme (needed by UI Toolkit) | `Assets/Sidney/Resources/UI/Title/SidTitleTheme.tss` |
| Controller | `Assets/Sidney/Scripts/Game/SidTitleScreen.cs` |
| Wiring (what each button does) | `Assets/Sidney/Scripts/Game/SidMenu.cs` |

The title is a UI Toolkit panel (1920 x 1080 reference, scale with screen, width/height weighted 0.5 like the uGUI canvas).
It is a child of the uGUI "Main menu" object, so it is shown, hidden and destroyed with the title exactly as before. The panel
sorts below the uGUI canvas, so the sign-in card, Settings and the Play window still draw over it. The rest of the game stays uGUI.

### Buttons

| Button | Does |
|---|---|
| Single Player | `SidOnline.PlayPrivate`: goes straight into your own private town with no Play window (a "Opening your town…" toast shows progress; failures such as no connection or a ban also come as toasts, and the title stays up). Only you, and friends you invite, can be in it. No tutorial starts by itself (SH-095): a brand-new player chooses a home and a character, then plays. |
| Play Together | The Play Together screen (`SidOnline.ShowPlayFromTitle`, SH-044, `Docs/PLAY_TOGETHER.md`): How Play Together Works the first time, then the towns you can visit and Open Your Town. Was "Multiplayer"; the element is still named `multiplayer`. |
| Settings | The existing Settings window. |
| Exit | `SidMenu.QuitGame` (`Application.Quit`; in the editor it stops Play Mode). |
| Log In (top left) | Signed out: opens/closes the sign-in card (it opens with the title, and has a cross, Esc and this button). Signed in: shows the nametag and opens the profile. Hidden in automated runs. |

Signed out, Single Player and Play Together are **disabled** (with a "Log in to start playing" hint): nobody plays without an account.

### States (Default / Hover / Pressed / Focus / Disabled)

USS pseudo-classes on `.sh-button`: hover lifts 2 px and thickens the lip, pressed pushes down onto the lip, focus draws the blue ring,
disabled fades face, outline and text. Colours sampled from the Figma frame: cream `#F8F6E7`, navy `#1A3355`.
Keyboard: Tab/arrows move focus, Enter/Space press (UI Toolkit navigation).

### Responsive layout

Everything is flex and percentage based (column at 24.2 % from the top, centred; Log In pinned top left). Positions at 16:9 match the frame:
Single Player 760,437 400x52; Play Together 760,503; Settings/Exit row at y 593, 194 wide each; Log In 204,50 180x52.
Text size (Settings > Graphics) scales the labels up to 1.2x.

## Deviations from the approved design / missing assets

| Item | What was done |
|---|---|
| Painted harbour background | The approved picture (T1, 1674 x 941) is `Resources/UI/Title/background.png`, scaled to cover the window. Replace the file to change it. |
| Arched "WELCOME TO / SIDNEY HARBOUR" logo | **Not supplied.** Rebuilt as live text on an arch (Fredoka), measured from the frame. Drop `logo.png` into `Resources/UI/Title/` and it replaces the lettering. |
| Quicksand (button font) | **Not supplied.** Nunito Bold stands in (already in the project). |
| Button art / icons | The frame has none beyond the cream pill; it is drawn in USS (no image assets needed). |
| Single Player | The game has been online-only since 20 Nov, so there is no offline solo. Single Player starts a private online town (agreed with the project owner). |
| Extras not in the frame | A full-width **Play Tutorial** button under Settings and Exit (Summer’s 18 slides: Docs/SH-072.md), the version line bottom right. Hide them by removing the elements in the UXML / `Show(...)` calls. |
| Removed from the old title | The "Friends activity" card (top right; `SidTitleFriends.Card` is no longer called from the title), clay logo, tagline ribbon, events card, profile chip, drifting petals (`SidTitleFx` is now unused). |
| Sign-in card | Now centred over a soft shade with a close cross instead of sitting on the right. |

## Tests

`SidTitleScreenAudit` (`-sidneyTitleScreenAudit <folder> -sidneySaveDir <dir>`, optional `-sidneyRequireAccount` for the signed-out title,
`-sidneyTitleStandalone` to audit the panel alone in an empty scene, run with `SidneyHarbor.Editor.SidTitleScreenRunner.Run`) checks content, layout
against the frame, layout at other window shapes (render textures), the five button states and what each button does. Older audits
(`SidPolishAudit`, `SidInterfaceFlowAudit`, `SidMenuLayoutAudit`, `SidAccountTest`) were updated to find the
new buttons.

See "Verification status" below for what has actually been run.

## Verification status

**Done:** the whole project compiles in Unity 6000.6.4f1 with no errors, and the UXML, USS and TSS import cleanly. The first Play Mode
run also showed that UI Toolkit needs a theme on the panel ("No Theme Style Sheet set to PanelSettings"), which is why `SidTitleTheme.tss` exists.

**Not done: nothing has been seen running yet.** Three Play Mode attempts (the full town scene with graphics, an empty scene with graphics, an empty scene
with `-nographics`) never produced a result: this machine (8 GB RAM, about 1 GB free) leaves the batch editor idle or thrashing after start-up, before the
audit's first frame. So these are **unverified**: layout against the Figma frame, the arched lettering, hover/pressed/focus/disabled looks, behaviour at other
resolutions, the Log In card toggle, and what each button opens. Run the audit on a machine with more free memory (commands above), or open the project
and press Play, then check the captures it writes.

Unity also needs to be run once to confirm that the uGUI sign-in card and Settings window draw above the UI Toolkit panel (the panel is set to sort
below the uGUI canvas; if it does not, hide the title column while a card is open).
