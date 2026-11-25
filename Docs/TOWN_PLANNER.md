# Town Planner (developer mode)

Dev mode is the game itself (`Builds/Windows/SidneyHarbor.exe`) started with developer options. It loads the saved town with its own save folder, and lets you fly around, test population, and plan a restructuring of existing objects. Plans are saved and exported as data that an AI coding assistant can implement in the authoritative town definitions. No Unity editor window is involved.

Dev mode is a proposal workspace. It never edits `Assets/`, `Sidney.unity`, the town data or a normal save. The one exception is the Houses view's *Write to game data* button, which you press (twice) to put house prices into `sidney_plots.json`. Moving or removing something only changes the proposal, which is drawn on top of the untouched town.

## Launch

From the project folder:

```
dev.cmd
```

| Command | What it does |
|---|---|
| `dev` | Start the local game build in dev mode (town state *settled*). |
| `dev new` | Same, with the residential lots vacant (the game's *new life* state). |
| `dev load <name>` | Same, then load `Reports/Sidney/TownPlanner/Proposals/<name>.townplan.json`. |
| `dev build` | Rebuild the local game first, then start it. |
| `dev test` | Run the automated planner check in the game, print the report and quit. |
| `dev houses` | Start dev mode on the **Houses** view (F6): every house outside and inside, with its price. |
| `dev houses test` | Run the automated Houses check in the game, print the report and quit. |
| `dev help` | Show the options. |

The first time (or whenever the local build is older than dev mode), `dev` rebuilds `Builds/Windows` once with the same hidden player build that `Global.cmd` (Manual, 4) uses. That takes several minutes and needs Unity to be closed. After that `dev` starts in seconds. If game scripts changed after the build, `dev` offers to rebuild (B) or plays the current build after a few seconds.

`Tools/dev.ps1` passes `-sidneyTownPlanner -sidneySaveDir Reports/Sidney/TownPlanner/TestSave` to the game. Without `-sidneySaveDir` dev mode refuses to start, so it can never touch your real save. The game log goes to `LocalToolData/PlayerLogs/dev-mode.log`.

## What "town state" means (and why there is no phase)

The project has **no town phase or development-stage system**. The planner does not invent one. The only town-wide state is the game's own housing state:

- **settled** (default): the planner claims the first free plot by id (`P1` on the current data), as `SidTownBaseline` does for its "after" views. Every resident home on the `R_*` plots stands. The state is recorded as `settled:P1`.
- **new-life** (`dev new`): a new game where the homes on residential lots are hidden while the player chooses a lot. The Dev tab can settle the town later in the same session.

The town state is written into every proposal, and loading a proposal in another state shows a warning.

## Using it

Press **F1** in the planner for the full controls.

| | |
|---|---|
| **Fly** | Hold the right mouse button and move to look. W A S D move, Q / E down / up. Shift ×5, Alt slow. The wheel moves forward; with the right button held it changes the fly speed. Middle-drag pans. |
| **Top view** | T or F3. W A S D or right-drag pans; the wheel zooms at the cursor. North (+z) is up. |
| **Camera** | F frames the selection. H or Home resets the camera. |
| **Select** | Click an object. Shift or Ctrl+click adds or removes. Drag on empty ground to box-select. Esc clears. The **Objects** tab (L) has a search box, category chips (Shift+click a chip to show only that category), and *changed only*. Double-click a row to frame it. |
| **Structures** | Clicking a house selects its whole structure: the house, its yard pieces and its mailbox. Alt+click (or turning off *select whole structures*) picks a single piece. |
| **Move / rotate** | Drag a selected object, or use the gizmo: red arrow = X, blue arrow = Z, centre square = free, green ring = rotate. Arrow keys nudge by the grid. `[` and `]` turn by the rotation step (Shift: 1°). G toggles snapping; hold Ctrl while dragging to invert it. |
| **Exact values** | Type X, Z and yaw in the inspector and press *Apply values*. The rest of the selection follows rigidly. |
| **Remove** | Del marks the selection for removal (red footprint with a cross). Del again restores it. Shift+R resets the selection, and *Reset all* resets the whole proposal. Both are undoable. |
| **Compare** | O toggles between the proposal and the original town. |
| **Reserved areas** | Press 2 (or *Area*) and drag on the ground. Name the area and write its purpose in the inspector, for example "future arcade". *Around selection* makes an area around the selected objects. The inspector counts the objects still standing inside and can select them. |
| **Proposal** | Ctrl+Z / Ctrl+Y undo / redo. Ctrl+S saves, Ctrl+O loads, Ctrl+E exports. The name field in the top bar names the files. A note per object, and a note on each area, go into the export. |
| **Old buildings** | The older buildings that are baked into the merged town meshes (for example the beige apartment block by the marina and the brick houses next to it) are selectable like any other building: click, move, rotate, remove. Their ids start with `old.building/`. See *How it works*. |
| **Developer** | F2 switches between playing as the character and the planning camera. P pauses or resumes the simulation. J puts the character on the ground where the mouse points. The **Dev** tab can spawn, move or despawn the character; set townsfolk (0 to all of the scene's strollers) and traffic (0 to 30 cars, using the game's own spawner); set the time of day and the weather; and show or hide view-only layers. |
| **Go to** | Dev tab: buttons for the town centre, the park, wharf, plaza, Beacon, cove, marina, pier, bandshell, market, café, promenade and your house. The camera flies there. |
| **People** | The **People** tab lists every resident with what they are doing now, where they are, and their next activity. *Day* shows the whole weekday and weekend schedule, *Go* flies to them. A toggle shows names and activities over their heads. |
| **Minigames** | Dev tab, *Play a minigame*: quilting, café, florist, dishes, fishing, or decorating your home. Dev mode switches to the character, gives the supplies the minigame needs, and starts it. F2 returns to planning afterwards. |
| **Dev save** | Dev tab: +1000 coins, one of every furniture item, minigame supplies, best friends with everyone, grow the garden. All of this happens in dev mode's own save (`TestSave`), never your real save. |
| **Accessibility preview** | Dev tab: view the game with protanopia, deuteranopia, tritanopia, greyscale, low vision (blur) or "older eyes" (haze, a yellowed lens and lower contrast). The game text size slider and *reduce motion* are the game's own settings, applied to dev mode's settings only. Text size applies to windows opened after the change. Check windows and the HUD in character mode (F2). |
| **Performance** | F9 shows frame rate, the slowest frame, memory, how many townsfolk are awake, cars, resolution and quality. It works while playing as the character too. |
| **Photo mode** | F5 (or *Photo* in the top bar). Fly as usual. The planner's overlays are hidden; the bottom bar sets the lens (also `-` / `=`), time, weather, people and traffic, a thirds grid and freeze. Space takes a photo at twice the screen resolution. Tab hides the bar, Esc or F5 leaves. |
| **Asset showroom** | F4 (or *Showroom*). See below. |
| **Houses & prices** | F6 (or *Houses*, or `dev houses`). See below. |

### Asset showroom (F4)

A neutral grey stage far from town, with a turntable, a 1-metre floor grid, a 1.7 m figure for scale and each asset's measured box. The left panel lists, by kind:

- **Town buildings**: every kit model used in town (`cozy_house_2`, `cozy_shop_7` …), with how many stand in town.
- **Old buildings**: each building baked into the merged meshes.
- **House presets**: the house types players can build on a plot.
- **Furniture**: every decoration item, with its catalogue entry.
- **Props & trees**: trees, plants, hedges, street furniture, mailboxes, cars, boats, rocks.
- **Characters**: every wearable character model.

Click an asset to show it alone. Shift+click adds up to three side by side to compare. Right-drag orbits, middle-drag pans, the wheel zooms. Space starts or stops the turntable. 1, 2, 3 and 4 give the front, side, top and three-quarter views. F frames. The inspector shows the size (width × depth × height), triangles, materials and the source file. *Show in town* flies to a copy of the asset in town.

**Proposing changes to an asset.** The inspector can preview a tint (a multiply on the asset's colours), a uniform scale, and new values for its catalogue fields: name, price and group for furniture; label, price and description for house presets; name and role for characters. You can also add a note. These changes apply to every copy of the asset. They are saved and exported with the proposal as `assetTweaks`, and listed in the Markdown under *Asset tweaks from the showroom*. They are not in the undo history; *Reset this asset's proposal* clears them. Nothing in the asset itself changes. Editing a model's geometry is not possible here: the game cannot write `.fbx` or prefab files.

Town assets are drawn from the town's own meshes, so nothing is copied or moved. House presets, furniture and characters are instantiated from their prefabs with every script, collider and sound removed, so they cannot register as interactables or furniture.

### Houses and prices (F6)

Every house type players can build on a lot (Primrose, Sagebrook and Rosehip cottages today), each with two views:

- **Exterior** (1, or *Outside* in the list): the house on the showroom's grey stage, front three-quarters on, with the 1.7 m figure for scale. Right-drag orbits, middle-drag pans, the wheel zooms, Space starts the turntable.
- **Interior** (2, or *Inside*): the house's room below the town, seen from above with the decorate mode's dollhouse cut-away (ceiling and the walls in front taken away). It is dev mode's own home when the town is settled, so it has the starter furniture; in `dev new` it is the first lot's empty room. Every house type uses the same `cottage` interior today, so the inside looks the same for all of them.

Tab switches between the two views; the arrow keys (or Page Up / Down) step through the houses. F frames.

**Price.** Type the coins, use the −100 / −10 / +10 / +100 buttons, or tick **Free** (the house then costs nothing; its price is kept as what it is worth). A change applies to this dev session at once, so the lot chooser shows it, and the list marks the house with a dot. The inspector shows what players pay: as a first home (the welcome deed makes the cheapest house on the lot free and the others cost the difference), and when moving from each other house (the difference). *Reset this house* and *Reset all to the game data* undo the changes. A *note for the AI* per house goes into the export.

**Export for an AI chat.** *Export file* (Ctrl+E) writes only the house prices to `Reports/Sidney/TownPlanner/Houses/house-prices.json` (schema `sidney-house-prices`): what to edit, the pricing rules (coins at the start of a new game, first home, moving, refund) and each house with its price, free, note, description, size, model, the number of lots it fits and its first-home cost. *Copy to clipboard* puts the same JSON on the clipboard. Paste it into an AI chat and ask for new prices.

**Bring the prices back.** Save the AI's answer over `house-prices.json` and press *Load file*, or copy the answer and press *Paste from clipboard* (text around the JSON, such as a ```json fence, is ignored). Only `id`, `price`, `free` and `note` are read, matched by id; unknown ids are reported and ignored, houses missing from the file keep their price.

**Use them in the game.** *Write to game data* (click twice) sets `price` and `free` of each house in `Assets/Sidney/Resources/sidney_plots.json` `types[]` and leaves the rest of the file as it was. This is the only button in dev mode that writes to `Assets/`. At start the game reads the prices from that file (`SidHousePrices`), so `dev build` (a player build) is enough for the game to use them; the housing install does not need to run again. `"free": true` in a type makes it cost nothing.

**Hiding is not removing.** The visibility layers (buildings, homes, fences, trees, plants, street furniture, mailboxes, parked cars, boats, rocks, facade fittings, townsfolk, residents, traffic, backdrop, merged white boundaries, meadow tufts) only change what you see. They are never written to a proposal. Only *Remove* (Del) creates a removal.

While you plan, collisions, the navmesh and NPC routes still follow the original town. The character walks through the original layout.

## Files

| What | Where |
|---|---|
| Saved proposals (reloadable) | `Reports/Sidney/TownPlanner/Proposals/<name>.townplan.json` (and `_autosave.townplan.json` every 30 s while you edit) |
| Exports for an AI assistant | `Reports/Sidney/TownPlanner/Exports/<name>.townplan.json` + `<name>.townplan.md` |
| Planner save game (isolated) | `Reports/Sidney/TownPlanner/TestSave` |
| Every catalogued object (id, category, pose, group, source) | `Reports/Sidney/TownPlanner/baseline-objects.tsv` (rewritten at each start; diff two of them to see what changed in the town) |
| Game log of the dev-mode session | `LocalToolData/PlayerLogs/dev-mode.log` |
| Photos (photo mode) | `Reports/Sidney/TownPlanner/Photos/photo-<date>-<time>.png` |
| House prices for an AI chat (Houses view) | `Reports/Sidney/TownPlanner/Houses/house-prices.json` |
| Houses self test report and screenshots | `Reports/Sidney/TownPlanner/Houses/SelfTest/` |
| Self test report and screenshots | `Reports/Sidney/TownPlanner/SelfTest/` |

A saved proposal and an export have the same JSON schema. Either one can be loaded again.

## How it works (for maintainers)

- **Same game, same town.** `SidPlanner` (Assets/Sidney/Scripts/Game/Planner) boots on `-sidneyTownPlanner`, the same way `SidTownBaseline` boots on its flag. It starts a game through `SidGame.NewGame` and reads the objects from the running scene. There is no separate copy of the town that could drift from the game.
- **Never moving the real objects.** The originals of changed objects are hidden with `Renderer.forceRenderingOff` and redrawn at the planned pose with their own meshes and materials (`Graphics.DrawMesh`; static-batched renderers are drawn from their slice of the combined mesh). Real transforms, colliders and the navmesh stay as they are. The self test checks this.
- **Stable ids** (`SidPlannerCatalog`). Every object is matched one-to-one to its source entry: same id, nearest first, within a tolerance. Its id is made from the **source** position, not the scene position or an array index. The array index and the match distance are recorded as hints.

| id prefix | Source (authoritative) | Producer |
|---|---|---|
| `cozy.building/<kit>@x,z` | `sidney_cozy.json` `buildings[]` | `SidneyCozyTown.Buildings` |
| `storybook/collider@x,z` | `sidney_layout.json` `colliders[]` (solid box of the old building; x,z = box centre) | `SidneyRebuild.Buildings` (rule) |
| `layout.prop/<id>@x,z` | `sidney_layout.json` `props[]` | `SidneyTownBuilder.Props`, then the passes in TOWN_RULES §4 |
| `cozy.prop/<id>@x,z` | `sidney_cozy.json` `props[]` | `SidneyCozyTown.Props` |
| `cozy.place/<id>` | `sidney_cozy.json` `places[]` (taxi stands) | `SidneyCozyTown.TaxiStands` (+ 2 other owners, RC4) |
| `housing.fence/<plot>` | `sidney_plots.json` `plots[id]` | `SidneyHousing.WhiteFence` |
| `housing.house/<plot>` | the plot (runtime house) | `SidHousing` |
| `meshy/hazels-seaside-cottage` | `SidneyMeshyExpansion` | same |
| `gen.dress/<prefab>@x,z` | none: procedural (seed 808 plus the previous map render) | `SidneyStreets.Dress` |
| `fittings/<owner>` | shop POIs (exterior fascia, window display, door marker of a shop) | `SidneyGameBuilder`, `SidneyPolish` |
| `old.building/collider@x,z` | `sidney_layout.json` `colliders[]` (solid box of an old building that was **not** replaced by the kit; x,z = box centre) + its triangles in the merged `Buildings_X_Y` chunk mesh | the Blender chunk export (RC1) |
| `scene/<parent>/<name>@x,z` | no data entry within tolerance (moved or added by a post-build pass) | find it in TOWN_RULES §4 |

  Current scene: 3,162 objects in 144 structures, including 6 old buildings still baked into the merged meshes (the rest of the old buildings were replaced by the storybook kit). All 131 cozy buildings and all 118 storybook buildings match exactly. About 94 % of props match their data entries; most of the rest are parked cars re-seated by `TownEnvironment.Parking` and hedges moved by a later pass.
- **Old buildings in the merged meshes.** Older buildings are not objects: their walls and roofs are triangles inside the shared `Buildings_X_Y` chunk meshes (RC1). The planner makes one selectable item per old building from its collision box under `Sidney (town)/Colliders` (`Collider solid`, at least 3.5 m tall and 20 m² in plan, not under a kit building). At start it copies each chunk mesh in memory and splits it into "this building" (triangles whose centre lies in the box, slightly enlarged, up to its roof) and "the rest". While one of a chunk's buildings is moved or removed, the chunk renderer is hidden and the pieces are drawn instead: the rest in place, the building at its planned pose (or not at all). Nothing is written. Boxes with no geometry of their own are skipped. If a build ever makes the merged meshes unreadable, old buildings stay selectable and exportable, and a planned change shows as an outline.
- **Logical structures** come from the project's own relationships, not proximity. A housing plot (`SidHousePlot`) has `existingHouse` and `existingYard`, which `SidneyHousing.Install` sets and the game shows and hides together. It also has the mailbox the game assigns with `SidHousing.AuthoredMailbox`, its white garden fence, and the house standing on it. A shop's exterior fittings (fascia, window display, door marker) join the building whose footprint holds them. Independent hedges, trees and props stay independent.
- **Baseline.** `dataHash` is a hash of the four town data files. `sceneHash` is a hash of every catalogued object's id and pose. A proposal made on another baseline still loads, and each change is checked one by one.
- **Protected objects.** Edits to the Beacon Avenue buildings (|z| < 55) carry the TOWN_RULES §6.8 note.

## Export format (schema `sidney-town-proposal`, version 1)

```jsonc
{
  "schema": "sidney-town-proposal", "schemaVersion": 1,
  "name": "arcade-site", "notes": "Free the corner lot for an arcade",
  "baseline": { "mapId": "sidney-harbour", "scene": "Assets/Sidney/Scenes/Sidney.unity", "townState": "settled:P1",
                "townPhase": "none: ...", "dataHash": "...", "sceneHash": "...", "objectCount": 3156, "dataFiles": [ ... ] },
  "conventions": { "units": "metres", "axes": "...", "yaw": "degrees about +y, clockwise seen from above; 0 faces +z, 90 faces +x" },
  "summary": { "moved": 4, "rotated": 1, "removed": 6, "groupsChanged": 1, "reservedAreas": 1, "text": "Proposal: remove 6 objects (...)" },
  "changes": [ { "id": "layout.prop/street_tree@-120.50,88.10", "name": "...", "category": "Trees", "groupId": "",
                 "sourceKind": "layout.prop", "sourceFile": "Assets/Sidney/Resources/sidney_layout.json", "sourceRef": "props[1234]",
                 "original": {"x":..,"y":..,"z":..,"yaw":..}, "proposed": {...}, "removed": true, "ops": ["remove"], "dx": 0, "dz": 0, "dyaw": 0,
                 "protectedNote": "", "sceneNote": "", "note": "" } ],
  "groups": [ { "id": "plot/R_-14820_-9548", "kind": "housing plot", "movedTogether": true, "dx": 6, "dz": -3, "dyaw": 90,
                "hasFrame": true, "frameX": .., "proposedFrameX": .., "members": [...], "rule": "..." } ],
  "operations": [ { "op": "remove", "id": "...", "from": {...}, "to": {...} } ],
  "reservedAreas": [ { "id": "area-1", "label": "Future arcade", "note": "...", "cx": .., "cz": .., "width": 24, "depth": 18, "yaw": 0,
                       "containedIds": [...], "removedInside": [...], "remainingInside": [...] } ],
  "unresolved": [ { "id": "...", "reason": "missing | original-changed", "detail": "...", "change": { ... } } ],
  "objectNotes": [ { "id": "...", "note": "..." } ],
  "assetTweaks": [ { "assetId": "furniture/furn_armchair_mustard", "kind": "Furniture", "name": "...", "prefab": "...",
                     "sourceFile": "Assets/Sidney/Resources/sidney_catalog.json", "sourceRef": "items[id=...]", "instancesInTown": 0,
                     "tinted": true, "tint": "F2D9CC", "scale": 1.0, "fields": [ { "key": "price", "original": "120", "proposed": "95" } ], "note": "" } ],
  "limitations": [ "..." ]
}
```

`assetTweaks` was added later and is optional: older files simply have none, and older planners ignore it.

`changes` is the authoritative list, one entry per changed object with its final planned state. `groups`, `operations` and the reserved-area contents are derived from it, for convenience. A removed object keeps its original pose as `proposed`. The Markdown file presents the same content as a summary.

## Loading and validation

Loading checks the schema, compares the baseline, and resolves every change by id:

- **missing**: the id is not in the current town.
- **original-changed**: the object exists but no longer stands where the proposal says it stood (more than 5 cm or 0.5°).

These changes are listed under *Proposal check* in the inspector. They are **not applied and not dropped**. They stay in the proposal and in every save and export, until you choose *Apply anyway* (rebased onto the object's current position) or *Discard*. A change is never applied to a different object.

## Implementing a proposal

This section is for an AI assistant (or a person) given an exported `.townplan.json` and `.townplan.md`.

1. **Read the rules.** Read `TOWN_RULES.md` §0, §6 and §9.1, plus the sections the Index lists for the asset classes in the proposal. The proposal never overrides those rules. If it conflicts with them, say so before editing.
2. **Check compatibility.** Compare `baseline.dataFiles[].hash` with FNV-1a 64 of the current files, or simply open the proposal with `dev load <name>`: the planner reports a changed baseline and any missing or moved objects. If anything differs, list what changed and ask before guessing.
3. **Resolve each change to its producer** with `sourceKind`, `sourceFile` and `sourceRef` (see the id table above). Confirm the data entry by id **and** by the `original` position (or `sourcePose` when `matchDistance` > 0.6 m), never by array index alone.
   - `cozy.building`, `cozy.prop`, `layout.prop`, `cozy.place`: edit `pos` / `yaw` of that entry, or delete it for a removal. For moved buildings, keep the y the producer computes. Then check the rules for its asset class (BLD, FEN, FUR, VEG, CAR, MBX …) for the whole town.
   - `housing.plot` groups: move `center` / `yaw` in `sidney_plots.json` (the export gives `proposedFrameX/Z/Yaw`) and re-run the housing install. Fence, gate and interior follow.
   - `housing.plot.derived` groups (`R_*`): the plot is derived from its house. Move the house's own source. The plot id changes with the house position, so migrate saves that reference the old id, and say so.
   - `storybook`: a kit placed on an old merged building's collider box (RC1). A move or removal needs a structural decision (the old building's triangles were cut out of `Buildings_*`). Propose the approach first. To put a specific design on the lot instead of the rule's best fit, give that collider entry `"kit": "<kit id>"` (a model in `Town/Cozy` whose meta has `"named": true`): `SidneyRebuild.Buildings` places it at its own size on the same pivot, and `SidneyRebuild.InstallNamedKits` applies it to the saved scene. House 1 on Bevan Avenue 270 was done this way (`Reports/Sidney/House1/README.md`). A design that takes two lots (meta `"lots": 2`, House 2) also gets `"joins": [x, z]`, the centre of the neighbouring old building's box: the kit stands in the middle of both lots along the naming lot's front, the joined lot's house goes, and its plot is merged into one whose id comes from the new pivot (list the old ids in `sidney_plots.json` `"renamedPlots"` so saves follow; `Reports/Sidney/House2/README.md`). A two-lot design can also stand on one wide lot at the old pivot (House 3 on Bevan Avenue 288): the plot id stays, `InstallHouseTypes` measures the lot again around the wider house, and the design is offered elsewhere on pairs of lots. If the old building's eaves stuck out past its collider box and the new house no longer hides them, give the collider `"eaveCut": <metres>` (only with the user's approval: it removes chunk triangles, wholly in the air only; `Reports/Sidney/House3/README.md`).
   - `old.building`: an old building baked into the merged `Buildings_X_Y` chunk mesh. It has no object of its own. First make it one: export it as a separate object from the chunk (TOWN_RULES BLD-5), or replace it by rule the way `SidneyRebuild.Buildings` replaces old buildings with the storybook kit. Move or delete its collision box (`colliders[]`) with it. Never cut or move chunk triangles by coordinates (§6). Propose the approach first.
   - **A removal of a `storybook` or `old.building`, once the user has approved it**, is data, not code: give that `colliders[]` entry `"open": true` (TOWN_RULES BLD-8) and `SidneyRebuild.Buildings` cuts the old building out of the chunk mesh, drops its shell collider and builds nothing, leaving open ground. **Keep the collider entry.** Deleting it instead leaves the old building's triangles in `Buildings_*`, because the entry is what drives the cut. To put a smaller building there rather than open ground, give the entry `"shopKit": "<kit id>"` instead: any kit in `Town/Cozy` stands there at its own size on the lot's front line, as scenery only — no room, no door, no shop (TOWN_RULES BLD-7, `SidDecorativeFacade`). `"shopKit"` is for decorative frontage; `"kit"` stays reserved for the approved named house designs (Houses 1–3), which do get a front path and may take two lots. Beacon Avenue transforms are protected (§6.8): ask first. Done this way for Buildings Update 1.0 (`Reports/Sidney/BuildingsUpdate/README.md`).
   - Asset tweaks (`assetTweaks`): change the asset itself, never one scene copy. A tint goes into the asset's material colours (or a material variant, if only some copies should change); a scale into the prefab or the producer that places it; catalogue fields into the named file and entry (`sidney_catalog.json` for furniture, the house type data for presets, `SidCharacterCatalog.asset` for characters). Say if a tint cannot be reproduced because the shader ignores `_Color`.
   - `gen.dress`, `scene`, `fittings`: no data entry exists. Find the producer in TOWN_RULES §4 and implement a rule or data change there. **Never** add a coordinate spot patch (§6.1).
   - Reserved areas are planning annotations. If the implementation needs the area to keep producers out (no trees in the arcade site, for example), propose a data-driven rule first (a named reserved zone in data that the producers honour), because a coordinate box in code is forbidden (§6.1).
4. **Apply only the requested changes.** Preserve every unrelated object, file and pass. Don't "fix" other things on the way.
5. **Report conflicts before making assumptions:** unresolved items, protected Beacon Avenue objects (§6.8), objects listed in `remainingInside`, rule violations the change would create, and owners that would fight the change (RC4).
6. **Verify regeneration.** Rebuild through the full pipeline (TOWN_RULES §9.2), not only the saved scene. Run the rule checks. Then run `dev load <name>`: every implemented change should now show up as *original-changed* with its planned position as the current one, and nothing else should have moved. Report with the §9.1 template.

### Reusable prompt

Attach the `.townplan.json` and `.townplan.md` and send:

```
Implement this town restructuring proposal in the actual game.
Read TOWN_RULES.md (§0, §6, §9.1 and the sections its Index lists for these asset classes) and
Docs/TOWN_PLANNER.md "Implementing a proposal". Check the baseline against the current project first.
Resolve every change by id and original position to its authoritative data entry or producer; apply only
those changes; preserve everything else. Treat reserved areas as annotations and propose a data rule if one
is needed. List conflicts (unresolved items, protected objects, objects still inside reserved areas,
rule violations) and stop for my answer before assuming anything. Rebuild with §9.2, verify the changes
survive regeneration (dev load <name>), and report with the §9.1 template.
```

## Self test

`dev test` runs `SidPlannerSelfTest` in the game build and writes `Reports/Sidney/TownPlanner/SelfTest/report.txt` with screenshots. The test:

- Moves and rotates a house with its yard and mailbox as one structure.
- Rotates a building and types exact values.
- Removes a tree and a hedge, moves a white garden fence, and hides a layer.
- Checks undo and redo, adds a reserved area, then saves, resets and reloads.
- Exercises the developer controls: pause, townsfolk and traffic counts, time of day, despawning and spawning the character, and switching to the character and back. It checks that none of them changes the proposal.
- Checks the export field by field and loads an outdated copy (one object missing, one moved).
- Checks that old buildings in the merged meshes are selectable and can be clicked (a ray from above picks each one), moves and removes one, and checks that its chunk is swapped for the in-memory cut and restored after a reset.
- Opens the asset showroom, shows a kit building, compares it with a house preset and a furniture item, proposes a tint, a scale and a price, and checks that they are exported, described, saved and reloaded.
- Exercises the developer tools: go to the marina, put the character there, list the residents' schedules, the performance overlay, the colour-vision and older-eyes filters, photo mode (a photo is written), dev-save coins and furniture, and starting and closing the quilting minigame.
- Checks that real transforms, the town data and `Sidney.unity` are unchanged.

## Limitations

- Old fences, low walls and trims baked into the merged ground meshes (`Ground_*`) are not separate objects (TOWN_RULES RC1). They can't be selected. The merged *white residential boundaries* can only be hidden as a layer. Old **buildings** (`Buildings_*`) are selectable, cut out by their collision box; parts of a building that stick far outside its box (a long porch, for example) may stay with the rest of the chunk.
- The showroom previews tint, scale and catalogue values only. It does not edit meshes, textures or prefabs, and terrain sculpting is not available (the ground is merged meshes, not a Unity terrain).
- The accessibility filters are simulations to check readability, not a medical model of any one person's vision. Text size changes apply to game windows opened afterwards; the HUD built at start keeps its size until the next start.
- Moves are horizontal. Height, collisions, navmesh and NPC routes are not re-evaluated for the plan.
- Traffic signals, crosswalks, the street surface, string lights, bunting and the backdrop are not editable. They follow the street graph or are decoration.
- The apartment entrances of the lived-in pass (`Rooms behind doors`) are placed at runtime and change between sessions, so they are not catalogued.
- Townsfolk counts reuse the scene's strollers (no new ones are created). Traffic is limited to 30 cars.
