# Sidney Library: implementation report

Next to Morning Tide Coffee House on Beacon Avenue. The placement was proposed in `PROPOSAL.md` and approved: replace the corner building east of Morning Tide, Option A (build to the lot).

Rules (TOWN_RULES §9.1): BLD-1, BLD-4, WIN-2, WIN-3, ARC-3, FUR-1, FUR-5, BLD-5 (venue lot), plus §6 (no coordinate patches, no triangle surgery).
Root cause addressed: RC7 (data that installs delete: the old collider and a-board are removed from the data). Producer: new `SidneyPolish` partial `SidneyLibrary*.cs`, the same venue pattern as Morning Tide (`SidneyCafe.cs`).

## Confirmed location

| | |
|---|---|
| Street | Beacon Avenue, south side, directly east of Morning Tide Coffee House |
| Lot / footprint | x -113.55 … -103.35 (10.2 m), z -30.15 … -12.55 (17.6 m) |
| Front line, facing | z -12.55 (the same line as Morning Tide), yaw 0 (door faces +z, to the street) |
| Building origin | (-108.45, 0.18, -12.55), the middle of the front wall on the ground |
| Neighbours | Morning Tide west (flush: 0.00 m overlap, measured), cross street at x -95 east |
| Room | below the town at y -104 (café -92, restaurant -80, arcade -68), 16 × 10 × 4 m |
| Data | `sidney_layout.json` shop POI `library` with `"venue": "cozy_library_0"` and `"counter": false`; kit metadata in `sidney_buildings_meta.json` |

## Replaced structure

- The corner building that stood on the lot: in the saved scene a storybook kit object `cozy_shop_0` (parent `Storybook buildings`) at (-108.50, -12.50). Its layout collider (-108.5, -21.5, 10.6 × 18) and the `a_board` on its pavement (-106.8, -11.1) were removed from the data and from the saved scene. `CutVenueLots` cut 39 triangles of old building from `Buildings_-1_-1` (venue-lot rule, no coordinate surgery).
- **Name mismatch to flag:** the screenshot you sent labelled the building `cozy_shop_3`, but the object at that spot in the saved scene is `cozy_shop_0`. Both sit on the same lot front line, and nothing else was within 8 m of it. Please confirm it was the same building. (The planner/player build may name kits differently.)
- Nothing else was removed. Morning Tide is untouched (same kit, same room, same data); its materials were re-saved by the shared asset pass but have no content change in Git.

## What was built

**Exterior (`cozy_library_0`, 10.2 × 17.6 m, top 7.95 m)**
- Peach stucco with cream pilasters, cornice and plinth.
- Two wings, each with an arched display window under a shallow sage-green barrel roof with standing seams.
- A central portico with an arched double door (green leaves, glass, brass pulls, gold threshold) and a green-and-cream striped awning (lowest edge 2.65 m above the pavement).
- The arched pediment carries the sign: a gold-rimmed green board reading "Sidney / Library", and an open-book finial on top. The board is lit softly after dark.
- Brass wall lanterns on the pilasters, hydrangea planters, a bench (2 seats), the chalkboard A-frame with a book drawn on it, a doormat, a chimney, and arched windows on the east and back walls.
- Display windows (WIN-2): a shallow lit bookshelf display with a lamp, a plant and a pile of books. Never a room.

**Interior** (laid out as the floor plan)
- Back wall: the big arched window (the sea and lighthouse, painted), two high windows, two columns, wall bookcases either side, sconces, plants.
- Reading group: a round table and four armchairs on a round green rug.
- Three double-sided island bookcases with stacked books, each on its own rug.
- Lounge: two armchairs, a table, a floor lamp, an oval rug.
- Right wall: a tall bookcase, the lighthouse painting and a community notice board.
- Reception: the curved C-shaped circulation desk with a chair, monitor, lamp, books and flowers, on a round rug.
- Low bookcase with a plant, front left; the entrance mat; the door and a ceiling with beams and 4 flush lights. 15 lights in all.
- 2 townsfolk are seated as readers.

**Interaction points and zones (no unapproved gameplay)**
- 6 seats: the existing sit action (busy if someone is on it, including online players).
- 6 shelf points (Browse), the desk (Ask) and the notice board (Read): each answers with a short "coming soon" note only. No borrowing, library cards or reading is implemented.
- 6 `SidLibraryZone` zones (Reception, Stacks, Reading, Lounge, Community, Entrance) hold the points for future gameplay. New: `SidKind.Library`, `SidLibrary`, `SidLibraryZone`.
- The door, its map badge and the "Back out" door use the same systems as every shop, so the Library shows on the phone map as a shop.

## Assets

- **Not delivered:** no 3D assets from the Design Team were found in the repo (`ArtSource/`, `Assets/`, any branch). Only the three concept images (exterior, interior, floor plan) came with the request. All Library-specific geometry was therefore authored in code in the town's kit style (vertex-coloured boxes, the same method as the shop street fronts): building, roofs, sign, bookcases and books, island shelves, reception desk, rugs, lamps, window frames.
- **Reused existing assets:** Morning Tide's models (armchairs retinted olive, round and coffee tables, bentwood chair, plants, planters, hydrangea, sconces, window street view), the town's bench seat kind, glass material, door badge and window-view materials.
- **Still wanted from the Design Team (nice-to-have):** a Library sign texture in the concept's serif lettering; Meshy-quality armchairs, desk, shelves and a librarian character (the desk is unstaffed); a library ambience track.

## Deviations from the concept

1. **Narrower, taller façade.** The concept is a wide single-storey building; the lot is 10.2 m wide. The façade keeps one arched window per wing, the central portico, pediment and sign, but is compressed (approved Option A). The interior is a separate room, so it is not squeezed: it follows the floor plan.
2. **No windows in the west (right-hand) interior wall.** That wall is the party wall with Morning Tide (WIN-3), so the concept's right-hand windows are omitted. A lighthouse painting and a tall bookcase are there instead.
3. **Window views are painted** (sea, headland, lighthouse; the two front windows show Beacon Avenue by day and evening), not live. Day/dusk switches by the clock.
4. **Sign lettering** uses the town's rounded sign font, not the concept's serif. Roof "curved metal" is a stepped 8-strip barrel.
5. **Arches are stepped** (a few boxes per arch), as in the town's toy style; the reception desk edge shows the same faceting.
6. **Armchairs** are Morning Tide's tub chair in olive, not a new model. No separate long reading tables: the concept has none.
7. **Beacon Avenue facade change.** TOWN_RULES §6.8 protects Beacon Avenue facades unless asked; the request asked for this lot.
8. **Parked cars:** `FrontsVenue` keeps parked cars at least 9 m from every venue door, so the Library front becomes a no-parking zone on the next parking pass (a full build, or `RefreshParking` on the saved scene). That pass was not run here; in the review screenshots no car stands in front of the Library door.

## Checks run

| Check | Result |
|---|---|
| Unity compile, `InstallLibrary` on the saved scene | OK (log: `install.txt`) |
| Footprint vs Morning Tide (BLD-4) | 0.00 m overlap in x: flush |
| Footprint vs the surface plan (BLD-1) | **2870 of 2870 samples read Pave** (pavement). Inherited: the old building stood on the same cells; Morning Tide's lot is mostly None. Nothing is visibly wrong; recorded as B23 in `TOWN_RULES.md`. The surface plan is an input generated by `plan_town.py`, so it was not edited here |
| Walkability (capsule 0.3 m / 1.7 m on a 0.25 m grid, flood-filled from the door) | 1,537 of 1,557 free cells reachable; all 6 seats, 6 shelves, the desk, the board and the exit door reachable (`shots.txt`) |
| Visual review | 14 screenshots in `shots/` (exterior from 6 angles, interior from 7) |
| Windows player build (`PlayerOnly`) | Succeeded, 0 errors (`Builds/Windows/SidneyHarbor.exe`, git-ignored) |
| Single-player and two-player runs in the game | PASS, see "Tested in the running game" |

## Tested in the running game (Windows player build)

| Test | Result |
|---|---|
| **Single player** (`SidLibraryAudit`, `-sidneyLibraryAudit`, isolated save) | **PASS, 88 checks, 0 failures, 0 runtime errors** (`audit-single/checks.txt`, 19 screenshots) |
| **Two players** (`Tools/test_online_on_d.ps1 -Scenario library`, host + visitor over LAN) | **PASS on both sides** (`online-test/`) |

Single player covered:
- The Library is a store with a street door and a room; one store only; it is a shop on the phone map.
- It stands next to Morning Tide (11.4 m between the doors); the old corner building and its a-board are gone.
- Morning Tide and the stores "arcade", "restaurant", "books" and "market" still have their doors and rooms.
- Morning Tide still works: in through its door, a chair seats you, the counter keeps its Order point, and the door out works.
- The sign is in view from across the street and reads "Sidney" / "Library".
- The E prompt at the door, in, and out.
- 15 waypoints walked with the player's own controller and collision, all reached.
- All 6 armchairs: the two taken by readers refuse, the other four show the prompt, seat you, and let you stand and walk away.
- The 6 shelves, the desk and the notice board each show their prompt and answer with a note only.
- The 6 zones and their points; the windows by day and in the evening; the readers still seated after going out and back in; the pavement bench.

Two players covered:
- Host and visitor are both in the Library at the same time.
- Each sees the other come in and sit; each sees the other's armchair as busy; the visitor cannot sit in the host's place.
- Both leave to Beacon Avenue.
- No errors or exceptions in either log.

Limits of these tests:
- The multiplayer screenshots came out black (the test windows run hidden), so there is no picture of the two avatars together; those results are state checks, not visual.
- Only two players were tested, not more.
- The test pressed E through the game's own interact code, not through a keyboard.
- The seated-camera screenshot `20-seated.png` is blank because the audit's camera angle ended up inside a wall; the sit, stand and walk checks themselves passed.

## Not done / not verified

- **Full town rebuild (`BuildAll`, §9.2):** not run. The producer is wired into `SidneyPolish.Run` (after `Cafe`) and the data is rebuild-safe (no collider, no a-board, venue lot), but only the saved-scene install was executed.
- **Parking pass** (`RefreshParking`) not run (see deviation 8).

## Modified and new files

Modified:
- `Assets/Sidney/Resources/sidney_layout.json` (library POI; the old corner collider and a-board removed)
- `Assets/Sidney/Resources/sidney_buildings_meta.json` (`cozy_library_0`)
- `Assets/Sidney/Editor/SidneyPolish.cs` (calls `Library(portals)`)
- `Assets/Sidney/Scripts/Game/Online/SidOnlineTest.cs` (routes `libhost` / `libguest`) and `Tools/test_online_on_d.ps1` (scenario `library`)
- `Assets/Sidney/Editor/SidneyGameBuilder.cs` (a shop POI with `"counter": false` gets no sales-counter interaction)
- `Assets/Sidney/Scripts/Game/SidWorld.cs` (`SidKind.Library`)
- `Assets/Sidney/Scenes/Sidney.unity` (saved scene: Library installed, old building removed)
- `Assets/Sidney/Town/Generated/Venues/Buildings_-1_-1_venues.asset` (39 old-building triangles cut)
- `TOWN_RULES.md` (backlog B23)
- Material re-saves with no content change: Morning Tide `M_Cafe*.mat`, `Resources/Fx/M_Marker_*.mat`, `Town/Generated/M_DisplayGlass.mat`, `M_InteriorToy.mat`

New:
- `Assets/Sidney/Editor/SidneyLibrary.cs`, `SidneyLibraryFront.cs`, `SidneyLibraryRoom.cs`, `SidneyLibraryFurniture.cs` (the producer), `SidneyLibraryShots.cs` (review shots and checks)
- `Assets/Sidney/Scripts/Game/SidLibrary.cs`, `SidLibraryZone.cs`, `SidLibraryAudit.cs` (single-player audit), `Online/SidOnlineTestLibrary.cs` (two-player routines)
- `Assets/Sidney/Library/` (materials, window-view textures) and `Assets/Sidney/Town/Generated/Library/` (meshes)
- `Reports/Sidney/Library/` (`PROPOSAL.md`, this file, `install.txt`, `shots.txt`, `shots/`, `audit-single/`, `online-test/`)
- the matching `.meta` files

How to reinstall on the saved scene (idempotent): menu *Sidney Harbor → Install Sidney Library (saved scene)* or `-executeMethod SidneyHarbor.EditorTools.SidneyPolish.InstallLibrary`, then `SidneyGameBuilder.PlayerOnly` (pass `-quit`, or Unity stays open). Review shots: `-executeMethod SidneyHarbor.EditorTools.SidneyLibraryShots.Run`.
