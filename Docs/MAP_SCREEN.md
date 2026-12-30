# Map screen (UI Toolkit): implementation report

Implements the approved Map screen of the "Map v3" design package (35 files: an interactive React prototype, its styles and tokens, the
illustrated town map and the ten building pictures) with Unity UI Toolkit, connected to the town, the player and the online session.

Press **M** in town to open the map. Scroll the lists on either side to see more destinations. The red marker shows your location.
Drag the map to pan, use the wheel or **+** / **−** to zoom, and click the pin button to recenter.
Select a destination and confirm the trip. **Esc** or **M** closes the map. Summer’s tour uses Town view for the trip home. The full map opens after you finish or skip the tour.

## The package, and what each part became

| In the package | Used for |
|---|---|
| `src/App.tsx` | the screen's structure and behaviour: lists, pins, hover sync, the pop-up, the toast, keys |
| `src/engine.ts` | the open / close motion, panning with inertia, zooming, the clamped camera |
| `src/data.ts` | the ten places (labels, sentences, icons, columns) and the map canvas (2682 x 1980) |
| `src/styles/map.css`, `src/components/buttons.css`, `Buttons.tsx` | every size, colour, radius and transition |
| `src/styles/tokens.css`, `scripts/build-tokens.mjs` | the colour, spacing, radius and type variables the styles name |
| `src/assets/map.png` | the town picture, used as it is |
| `src/assets/places/*.png` (10) | the buildings in the lists and the pop-up (reduced to 512 px) |
| `src/assets/world.png`, `components/WorldPlaceholder.tsx`, `TownMap.tsx` (placeholder branch) | stand-ins for the game world and for a missing map: not needed in the game |
| `src/kit/ease.ts`, `art.ts`, `main.tsx`, `base.css`, `index.html`, `package*.json`, `vite.config.ts`, `tsconfig.json`, `.gitignore`, `.claude/launch.json`, the two READMEs | how the prototype runs and is documented; read, nothing to carry over |

The prototype was also run (Chrome, 1920 x 1080) to capture what it looks like and where every element sits; those pictures are the visual
reference: `Docs/map-screen/reference/prototype-*.png`.

## What was built

| Piece | File |
|---|---|
| Layout (UXML) | `Assets/Sidney/Resources/UI/Map/SidMap.uxml` |
| Styles and states (USS) + theme | `Resources/UI/Map/SidMap.uss`, `SidMapTheme.tss` |
| Pictures: the town map, ten buildings, seventeen icons, the backdrop tile, the red marker, the dashed rule | `Resources/UI/Map/*.png`, built by `Tools/build_map_assets.py` from the package |
| Controller (lists, pins, camera, hover, pop-up, travel, players) and the arrival toast | `Assets/Sidney/Scripts/Game/SidMapScreen.cs` (`SidMapScreen`, `SidMapToast`) |
| Acceptance audit | `Assets/Sidney/Scripts/Game/SidMapScreenAudit.cs` (`-sidneyMapScreenAudit <folder>`) |
| Comparison with the prototype | `Tools/compare_map.py` |

It follows the login / registration / settings / profile screens in structure (a UI Toolkit document with its own panel settings, a
controller, an audit) and is a window on `SidWindows`' stack, like My Profile.

## Wiring into the game

| Change | File |
|---|---|
| **M** opens the Map screen (it opened the phone's map) | `SidGame.cs` (one line) |
| The HUD minimap's rectangle, so the frame can grow out of it | `SidHUD.cs` (`MinimapRect`) |
| The doorstep of a shop and of your home, reusing Town Overview's own "Go there" spot | `SidTownOverviewPick.cs` (`Doorstep`, `HomeDoorstep`) |
| The controls list names M as "Town map: places and fast travel" | `SidControls.cs` |
| README, attributions | `README.md`, `ATTRIBUTIONS.md` |

Nothing else was changed. In particular the HUD minimap, the phone's Map tab (directions, routes, the legend, street names, right-click
markers), `SidMapView`, `SidMapMarkers` and the taxi are as they were.

## How it is connected to the town

* **The picture is the town.** `map.png` covers exactly the world rectangle the other maps use (`SidMapMarkers.World`): its streets are the
  game's streets at 4.19 px per metre. `SidMapScreen.ToMap` turns a world point into a point of the map canvas, so everything drawn on it
  is where it really is.
* **Pins** use street entrances for buildings and the activity coordinates for outdoor sights. Each time the screen opens,
  it collects public entrances from `SidStore.All`, sights from `SidMapMarkers.Landmarks`, fishing locations and the park lawn.
  Hovering a pin scrolls its entry into view. The original illustrated destinations keep their identifiers.

  | Design | In town (`SidStore` id) |
  |---|---|
  | My Home | your house, or the cottage (`SidMapMarkers.HomeDoor`) |
  | Arcade | `arcade` |
  | Bank | `bank` |
  | Dept. Store | `dept` |
  | Sidney Bookstore | `books` |
  | Sidney Library | `library` |
  | Coffee House | `cafe` |
  | The Stitchery | `stitchery` |
  | Fresh Market | `market` |
  | Homes Realty | `realestate` |

  Sidney Bookstore shows Thea Dueck’s collection and links to [her website](https://www.theadueck.com/books), her crosswords and [her BookSpace shop](https://bookspace.com/theadueck). Farther along Beacon Avenue, Sidney Library offers librarian shifts and the Mystery Club. The Stitchery’s workshop table opens [The Victoria Sampler course catalog](https://victoriasampler.com/pages/course-catalog). Fresh Market shows **Coming soon** in the travel dialog. You can still visit it during the tour and in free play.

* **The red marker is the player**, tracked every frame with the rule the HUD minimap and the phone map share
  (`SidMapMarkers.LocalMapPoint`: inside a shop you are drawn at its street door).
* **Where you are.** Within 12 m of a place's door (or inside it) the place answers "You're here": its pin gives way to the marker and it
  offers no trip, as in the design.
* **Other players** in the session each have a named marker (`SidPlayerIdentity.Players`, the roster the other maps use), "(indoors)" when
  they are inside a building. The design has no such marker; it is drawn in the design's own language (a blue disc with a white rim and a
  white name tag) so the multiplayer information the other maps give is not lost.
* **Fast travel** uses the game's own door transition (`SidGame.EnterSharedHouse`): the screen fades, you stand at the place's doorstep
  facing its door (the spot Town Overview's "Go there" uses), the room you were in is left, and online everybody sees you arrive. Then the
  design's green note says "You arrived at ...". While you are driving, on a boat, in a taxi or in the garden the pop-up says why you can't
  travel and Confirm is switched off.
* **The place lights up.** For six seconds after you arrive, the place you travelled to is highlighted (`SidArrivalHighlight`, shader
  `Resources/Fx/SidArrivalGlow`): a building gets a gold outline, light along the foot of its front and a band of light that climbs it; an
  outdoor sight gets a gold ring on the ground. Town Overview's "Go there" / "Teleport to front door" and the taxi's quick fade use the same
  highlight. It is light only (no collider, nothing on the HUD), never covers the player, and ends early when you go inside. With Reduce
  motion it stays still. Travelling from inside a building, the view now looks at the destination, as it does from the street; at the
  Bandshell you face the stage. Checks: `-sidneyArrivalAudit <folder> -sidneySaveDir <dir> -sidneyClickMove -sidneyArrivalPart a|b|routes`.
* **Window.** It is pushed on `SidWindows`: the HUD steps aside, the game's one Esc route closes the pop-up first and then the map, and
  closing returns to play. The frame grows out of the HUD minimap's own place on screen and shrinks back into it.

## Behaviour

| Element | Does |
|---|---|
| A place in either list | hover: its pill turns blue, the name rolls out and "Teleport →" rolls in, its building grows, its pin lights and the map pans to it. Click: the pop-up |
| A pin | hover: it grows, turns blue and shows its name; its place lights in the list (the map stays put under the pointer). Click: the pop-up |
| Drag on the map | pans, with a little inertia when thrown; the view stops at the map's edges |
| Wheel | zooms about the pointer |
| **+** / **−** | zoom x1.3 about the middle, from the whole town (0.43) to 1.6; each switches off at its end |
| Pin button | Locate me: glides back to your marker |
| Pop-up | **Confirm** closes the map and travels; **Maybe Later**, Esc or a click outside cancels |
| **Close**, Esc, M | close the map: the backdrop leaves upward, the frame shrinks back into the HUD |
| Settings ▸ Reduce motion | every motion is instant |

## Responsive layout

The panel is the window in design pixels: 1080 tall, or (on windows narrower than 1760 : 1080) 1760 wide, so the frame always has both
gutters. Nothing is stretched: the frame stays 1080 x 870 design pixels in the middle, each list is centred in its gutter, Close keeps its
place in the right gutter, and wider windows simply have wider gutters (the prototype's own rule). No transform scaling is used.

## Verification

Run in Unity 6000.6.4f1 (batch Play Mode, Direct3D 11) on 10 Dec 2026.

| Run | Result | Record |
|---|---|---|
| Standalone audit: the panel alone, the town stood in for with the places exactly where the prototype pins them | **273 checks passed, 0 failed**, no runtime errors | `Docs/map-screen/standalone-audit-checks.txt` |
| In-game audit: the real town scene, a new game, the real screen opened in play | **60 checks passed, 0 failed**, no runtime errors | `Docs/map-screen/in-game-audit-checks.txt` |
| Pixel comparison with the prototype at 1920 x 1080 | whole-screen mean difference **1.4 / 255** (open), 1.3 (hover), 1.9 (pop-up) | `Docs/map-screen/comparison/numbers.txt` |

What the standalone audit covers: every element's rectangle against the prototype's own (frame, map view, plaque, the three map buttons,
Close and its keycap, the rule, all ten list rows with their pills and pictures, nine pins, the red marker, the pop-up and its buttons, the
toast), colours, the ten labels, hover from the list and from a real pointer over a pin, the "You're here" state, zooming by button and
by wheel (about the pointer), the zoom limits, dragging with real pointer events, a throw's glide, the edge clamp, Locate me, a real click
on a pin, Esc / Maybe Later / Confirm, travelling only after the map has closed, the blocked and not-in-town states, the player marker
following the player, other players' markers appearing, moving and leaving, pins of neighbouring doors stepping apart, Close and Esc, and
thirteen window shapes (1920x1080, 1280x720, 1366x768, 1600x900, 2560x1440, 3840x2160, 1920x1200, 1280x800, 2560x1080, 3440x1440, 1024x768,
1280x1024, 800x600): nothing off screen, nothing overlapping, nothing on the map frame, every text inside its box, the pop-up centred.

What the in-game audit covers: M's entry point opens the screen in town as the top window; the HUD steps aside and comes back; the nine
shops of the design are the town's own (`SidStore`), each pinned on its building 9 m in from its street door; the red marker is the player
by the minimap's rule; the pop-up; the game's own Esc route cancels the pop-up only; **Confirm really moves the player to the Bank's
doorstep** and the game is back in play with "You arrived at the Bank"; reopened there the Bank says "You're here"; no pin covers another
on Beacon Avenue; Esc closes the map; the phone's Map tab still opens and closes.

Pictures:

* `Docs/map-screen/implementation/` – the open map, both hover states, the pop-up, the toast and three poses of the opening, as rendered
  (standalone), and `game-*.jpg` from the real town (the UI layer only: batch mode cannot capture the 3D view and the panel together)
* `Docs/map-screen/comparison/*-prototype-vs-unity.jpg` (prototype left, Unity right) and `*-difference.png` (difference x4)
* `Docs/map-screen/states/` – zoom limits, other players, neighbouring pins, a place that is not in town, a blocked trip, after a trip
* `Docs/map-screen/resolutions/` – the other twelve window shapes
* `Docs/map-screen/reference/` – the prototype's own pictures

To run them again (the folders must have no spaces in their path):

```
Tools/check_compile.ps1
Tools/run_unity_on_d.ps1 -UnityPath "C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe" -Graphics -NoQuit -Method SidneyHarbor.Editor.SidTitleScreenRunner.Run -LogDir Reports/Sidney/MapScreen -ExtraArgs @('-sidneyMapScreenAudit','C:\sidmap\audit','-sidneySaveDir','C:\sidmap\save','-sidneyMapStandalone')
Tools/run_unity_on_d.ps1 -UnityPath "C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe" -Graphics -NoQuit -Method SidneyHarbor.Editor.SidTitleScreenRunner.RunInGame -LogDir Reports/Sidney/MapScreen -ExtraArgs @('-sidneyMapScreenAudit','C:\sidmap\game','-sidneySaveDir','C:\sidmap\gsave')
python Tools/compare_map.py C:\sidmap\audit
```

## Not verified

* **A person playing it in a window.** Both runs were automated batch runs. Pointer and wheel input went through real UI Toolkit events in
  the standalone run; in the town the audit drove the screen through its own methods and the game's Esc route.
* **The motion, frame by frame.** The opening was checked as three pinned poses and as "it finishes by itself and ends open" in the
  game; it was not compared with the prototype in motion, and the frame growing out of the real HUD minimap was not captured.
* **The toast over the 3D town**, and the fade of the trip itself, were not captured as pictures (their text, colours and timing were checked).
* **My Home with a real house.** A new game has no home, so in the town the row showed "No home yet"; travelling home was only checked
  with the stand-in town. It uses the same doorstep as Town Overview's "Teleport to front door".
* **A real online session.** Other players' markers were checked with stand-in players only (the in-game run had nobody else in town).
* Travelling from inside a shop, from a seat, and the blocked cases (car, boat, taxi, garden) in the real town.

## Deviations from the design, and open questions

1. **The picture attached to the task differs from the package.** It shows a navy plaque without sparkles, the Arcade in the right
   column, no zoom buttons, a plain green map and "Coffe House". The package (the prototype and its styles) has a green plaque with
   sparkles, the Arcade on the left, the three map buttons, the illustrated map and "Coffee House". The package was followed, as the task
   names it the reference. Confirmed on 10 Dec 2026: the package is the design to keep.
2. **The prototype's HUD widget is not built.** The prototype also redraws the HUD (a square map widget bottom-left with a location chip,
   a clock chip and an "M" keycap). The game's round minimap, clock and goal tracker are untouched, since the task is the Map screen; the
   frame grows out of the existing minimap instead of the prototype's widget.
3. **Pins are where the places really are**, not at the prototype's fixed pixel positions (which pin buildings that are not those shops in
   the game). Each pin is on its building, 9 m in from its street door; the shops of Beacon Avenue stand close together, so where two pins
   would cover each other they step apart just enough not to (at most a few dozen pixels at the opening scale, none once zoomed in).
4. **Additions the design does not have**: the other players' markers; "No home yet" / "Not open" for a place that is not in town, with a
   short note when it is pressed; the reason line and switched-off Confirm when you cannot travel.
5. **Keyboard focus** shows as a blue outline (map buttons, pop-up buttons) or a blue depth edge (list, Close) on the control itself; the
   design draws a separate ring 4 px outside it.
6. **Text**: Unity sets Sour Gummy's lines about 1.7 px taller (the pop-up's margins absorb it) and antialiases Quicksand Bold a little
   lighter than Chrome does. Labels sit within 1.5 px of the prototype's.
7. **While the map is open the game is in window mode**, like My Profile: in a solo game the town clock waits (online it keeps running).
   The phone's map, by contrast, lets it run.
8. The red marker shows where you are, not which way you face (the design's marker has no direction; the minimap's arrow still does).

## Files

New:

* `Assets/Sidney/Scripts/Game/SidMapScreen.cs`, `SidMapScreenAudit.cs` (+ `.meta`)
* `Assets/Sidney/Resources/UI/Map/` (+ `Map.meta`): `SidMap.uxml`, `SidMap.uss`, `SidMapTheme.tss`, `map.png`, `place-{home,arcade,bank,dept,book,library,coffee,stitchery,market,realty}.png`,
  `icon-{home,gamepad,banknote,store,book-open,library,coffee,scissors,apple,key,arrow-right,plus,minus,map-pin,sparkle,check,user}.png`,
  `backdrop-tile.png`, `player-marker.png`, `dash.png` (each with its `.meta`)
* `Tools/build_map_assets.py`, `Tools/compare_map.py`
* `Docs/MAP_SCREEN.md`, `Docs/map-screen/` (reference, implementation, comparison, states, resolutions, the two check lists)
* `Reports/Sidney/MapScreen/` (the two Unity logs of the last runs)

Changed:

* `Assets/Sidney/Scripts/Game/SidGame.cs` – M opens the Map screen
* `Assets/Sidney/Scripts/Game/SidHUD.cs` – `MinimapRect`
* `Assets/Sidney/Scripts/Game/SidTownOverviewPick.cs` – `Doorstep`, `HomeDoorstep`
* `Assets/Sidney/Scripts/Game/SidControls.cs` – the wording of M in the controls list
* `README.md`, `ATTRIBUTIONS.md`
