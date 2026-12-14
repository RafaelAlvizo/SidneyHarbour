# Play Together (UI Toolkit): implementation report (SH-044)

The title's **Multiplayer** button is now **Play Together**. It opens a new screen, built with Unity UI Toolkit from the approved
interactive prototype (https://sidney-multiplayer-menu.vercel.app, the explainer at `?view=intro`). The screen is made for players
aged 40 to 50 and over: two clear actions (**Visit** a town, **Open Your Town**), one click each, and plain words. There are no codes,
no Wi-Fi/LAN options and no network terms. It replaces the uGUI window with three tabs (Public towns / Private town / Local network)
that `SidOnlineLobby` used to build.

Pictures of the prototype are kept in `Docs/play-together/reference/`:

| Picture | Shows |
|---|---|
| `towns.png` | Towns you can visit: three towns with Visit, Open Your Town, the key hints (the game leaves the hints out) |
| `how-it-works.png` | How Play Together Works: three rows, Never Show Again / Got It, the cross |

## How it is built

| Piece | File |
|---|---|
| Layout (UXML): the town list, the empty state, the two dialogs, the explainer, the toast | `Assets/Sidney/Resources/UI/PlayTogether/SidPlayTogether.uxml` |
| Styles and states (USS) + theme | `Resources/UI/PlayTogether/SidPlayTogether.uss`, `SidPlayTogetherTheme.tss` |
| Icons and the lighthouse picture (drawn from the prototype's SVGs) | `Resources/UI/PlayTogether/pt-*.png` |
| Controller: views, rows, keyboard focus, animations, toasts, plain-language errors | `Assets/Sidney/Scripts/Game/Online/SidPlayTogetherScreen.cs` |
| The town list and the actions behind the buttons | `Online/SidOnlineLobby.cs` (`OpenTowns`, `Visit`, `OpenYourTown`, `CancelAttempt`, `Notice`) and `Online/SidOnline.cs` |
| The "Never Show Again" choice | `SidData.cs`: `SidSettings.hidePlayTogetherIntro` (saved in the settings file) |
| Acceptance audit | `Online/SidPlayTogetherAudit.cs` (`-sidneyPlayTogetherAudit <folder> -sidneySaveDir <dir>`), run by `LocalToolData/playtogether-run.ps1 [-Build]` |

The screen follows the Pause, Settings, Map and Profile screens: one UI Toolkit document with its own panel settings (1920 x 1080
reference). The panel sorts at 15, above the uGUI canvas (10), below Settings (20) and the tutorial card (40). It is a normal
`SidWindows` window (**Modal Play Together**), so Esc and the window stack work as before. `SidOnline.ShowPlay()` and
`SidOnline.ShowLobby()` still open it from every place that opened the old window: the end of the tutorial, a town that ended, an
invitation.

## Views and what every button does

| View | Button | Does |
|---|---|---|
| **How Play Together Works** (first time, from the title only) | Got It (focused) | carries on to the town list |
| | Never Show Again | saves the choice, carries on to the list, toast "Okay, we won't show this screen again." |
| | ✕ / Esc | closes Play Together |
| **Towns you can visit** | Visit (one per town) | one click: *Heading to <town>…* with Cancel, then you arrive (`SidOnline.JoinListed`). A full town shows **Full**, greyed out |
| | ↻ Refresh list | the list dims, the arrow turns, then the toast "List updated." |
| | Open Your Town | opens *Your town is open!* |
| | ✕ / Esc | closes Play Together |
| **No towns are open right now.** (empty state) | Open Your Town (blue) | opens *Your town is open!* |
| | ↻ Refresh list | toast "Still no towns open. You can open yours." when still empty |
| **Your town is open!** | Start Playing (focused) | one click: opens your public town and enters it (`SidOnline.HostPublic`) |
| | Back / ✕ / Esc | back to the list |
| **Heading to <town>…** | Cancel / Esc | stops the visit, back to the list with that town's Visit focused |

An invitation from a friend shows as the first row ("<name>'s town · Invited you"), and its Visit accepts the invitation. When two open
towns have the same name, each gets a short tag (#AB12) so they can be told apart.

If a visit fails, the screen goes back to the list and explains the problem in plain words. Examples: "That town is full right now.
Please choose another one.", "That town just closed.", and for anything else "Something went wrong. Please try again." The exact
technical message stays in the log.

## Keys and focus

| Key | Does |
|---|---|
| ↑ ↓ ← → / W A S D / Tab | move to the nearest button that way (the prototype's scoring); up and down wrap round |
| Enter / Space | press the focused button |
| Esc | back one step: a dialog goes back to the list, the list closes Play Together |

The list opens with the first **Visit** focused (or Open Your Town when the list is empty). The focus ring appears once a key is used and
hides when the mouse moves, as in the prototype. Leaving a dialog puts the focus back on the button that opened it.

## Measured from the prototype (1920 x 1080)

The prototype's numbers are Figma values × 1.6. Every size below is copied from its `styles.css`.

| Element | Value |
|---|---|
| Main card | 1180 wide, padding 56 / 80 / 64, radius 96, 3.2 px navy outline #2D4361, 6.4 px lip, paper #F7F4E2; centred (measured 1179 x 897 at 370.5, 91.5 with three towns) |
| Dialogs | 900 wide; the explainer 1240 |
| Town rows | 112 high, radius 36, 3.2 px outline, face #F8F6E7; name Sour Gummy SemiBold 48, people Quicksand SemiBold 30.4; Visit 210 x 76 |
| Type | title Sour Gummy SemiBold 70.4, list heading 44.8; lede Quicksand Medium 32; buttons Quicksand Bold |
| Buttons | Primary #2A75D4 with cream text #FAF9EE, Secondary #F8F6E7. Only the face moves: hover lifts it 3.2 px, pressed sinks it 1.6 px (90 ms); the button's size, its neighbours and the card never move. Hover, Pressed and Focus show a light dot pattern on the face; focus adds the #6AA0F4 ring; disabled greys the outline and lip and fades the label (the game's button sheet, "Core Buttons States") |
| Scaling | like the prototype's stage, the whole 1920 x 1080 design always fits the window (panel match mode Expand), so a maximized 1920 x 991 window shows the same layout. Every card fits whole |
| Badges | teal #4DBC9D circles, 120 (104 small) |
| Key hints | none. The prototype's Move / Select / Close bar was removed at review (2026-12-11) |
| Refresh | the prototype's round arrow became a 280 x 68 button with the arrow and the words **Refresh list** (asked for at review: plainer than an icon). The arrow still turns while the list is looked up |
| Motion | views fade and scale in over 240 ms (ease cubic-bezier(.2,.7,.2,1)); their contents rise 300 ms, 60 ms later; toasts 200 ms in, shown 2.2 s; refresh turns 700 ms and takes at least 750 ms; the boat bobs every 1.6 s. The saved setting `reduceMotion` turns these off |
| Dialog shade | 76 % black (the game blends UI in linear colour; this matches the browser's 50 %) |

## Decisions (please confirm)

1. **Start Playing opens the town.** In the prototype, *Your town is open!* appears straight after Open Your Town. In the game, the
   dialog is the one-click confirmation, and **Start Playing** opens the public town and enters it. The town is open from that click,
   a moment after the dialog says so. Opening a town while the host is still on the title screen would leave visitors in a town
   without its host.
2. **Got It goes to the town list.** In the prototype the explainer stands alone, and Got It goes back to its mock title. Here it
   carries on to the list, so the player is one click from a town. There is no "Got it." toast.
3. **The explainer shows only from the title's Play Together button.** It is skipped when Play Together opens for an invitation, after
   the tutorial or after a town ends, because the player is already in the middle of something.
4. **Keyboard and mouse only.** The prototype shows gamepad prompts. The game has no gamepad support yet, as with the pause menu.
5. **No codes or Wi-Fi anywhere for players.** The Tab panel no longer shows a town code or **Copy code**. It says who can come
   (anyone, from Play Together, for a public town; only invited friends for a private one), and offers **Invite friends**. Joining by
   code is still how an invitation enters a town, and same-network towns remain for the automated tests (`-sidneyOnline*` flags,
   `SidLanBeacon`). **Single Player** is a private town that friends reach by invitation.

## Other changes

| Change | File |
|---|---|
| Title button text "Play Together" (the element is still named `multiplayer`) | `Resources/UI/Title/SidTitle.uxml` |
| The title opens Play Together with the explainer | `SidMenu.PlayMultiplayer` → `SidOnline.ShowPlayFromTitle` |
| Visits and openings can be cancelled; a cancelled attempt leaves quietly | `Online/SidOnline.cs` (`CancelAttempt`, `StopIfCancelled`) |
| Errors go to the screen as a toast when it is open, otherwise to the HUD as before; "Couldn't reach that town. It may have just closed." replaces "Check the code…" | `Online/SidOnline.cs` |
| Tab panel and People: no code or Wi-Fi wording | `Online/SidTownPanel.cs`, `Social/SidPeopleView.cs`, `Social/SidInvites.cs` |
| The tests drive the new screen (`SidPlayTogetherScreen.Press`) | `Online/SidOnlineTestServers.cs`, `Online/SidOnlineTest.cs`, `SidInterfaceFlowAudit.cs`, `SidTitleScreenAudit.cs` |

A note for later UI Toolkit screens: an element that scales every frame needs `usageHints = UsageHints.DynamicTransform`. Without it,
Unity's renderer logged one "Assertion failed" per town row the first time the list drew inside the scaling card. The hint is set on
every card in `SidPlayTogetherScreen.TryBind`.

## Verification

Run on 2026-12-11: `LocalToolData/playtogether-run.ps1 -Build` (the PlayerOnly build, then the audit at 1280 x 720).

- The player build succeeded with 0 errors.
- The audit passed: **94 PASS, 0 FAIL, 0 errors**, at 1280 x 720 and again at 1280 x 660 (the shape of a maximized 1920 x 991
  window: `playtogether-run.ps1 -Name PlayTogetherWide -Width 1280 -Height 660`). It wrote `checks.txt` and screenshots 00–14 (with
  hover and press pictures 01b, 01c, 04b, 09b, 11b) to `LocalToolData/PlayTogetherAudit/`.
- In every view the audit hovers and presses each button with the pointer and checks that the button, its neighbours and the card stay
  where they are (only the face lifts 3.2 / sinks 1.6, with the dots), that each card fits the window whole, that there is no key-hint bar, and that **Refresh list** shows its words in full.
- What the audit covers:
  - The title says Play Together. The first visit shows the explainer. Never Show Again is kept in memory and in the settings file,
    and reopening goes straight to the towns.
  - The three prototype towns: names, "n of 8 people", the order. The card is 1180 wide and centred.
  - Keyboard: the first Visit is focused, Down moves the ring through the towns to Open Your Town and wraps, and the mouse hides the ring.
  - Refresh dims the list and shows "List updated."
  - Visit: *Heading to Sunny Cove…*, then Esc cancels and the focus returns to that town.
  - A full town brings the player back to the list with the plain toast.
  - Open Your Town ▸ *Your town is open!* ▸ Start Playing / Back.
  - The empty state, its own Open Your Town, and the "Still no towns open" toast.
  - No "Multiplayer", "Join", "Create", LAN, Wi-Fi, network, code, IP, host, server, session or Relay wording on any view.
  - Esc and the ✕ close the screen. The live list from Unity's services answered, and nothing connected during the audit.
