# Harbor Arcade: relocation to Beacon Avenue (implementation report)

The Harbor Arcade Game Room moved from First Street to Beacon Avenue. Its building, street front, room, 20 machines and the 11 minigames are unchanged. The former First Street lot is empty and ready for the residential replacement in Ticket #4.

Rules (TOWN_RULES §9.1): BLD-1, BLD-2, BLD-4, FUR-1, CAR-2, BLD-5 (venue lot), plus §6 (no coordinate patches, no triangle surgery).
Root cause addressed: RC7 (the data, not the scene, says where the arcade is). Producer: `SidneyPolish.Arcade` (`SidneyArcade.cs`). It now uses the same shop-POI venue pattern as Morning Tide, the Library, the Bank and The Stitchery.

## New location

| | |
|---|---|
| Street | Beacon Avenue, north side, between Second Street (x -165) and Third Street (x -235). It is next door west of Saanich Motors. |
| Lot | x -195.8 … -183.8 (12 m), z 12.5 … 30.5. This was the storybook storefront `cozy_shoprow_3`, which is 10.5 m wide, the same as the arcade, so the shop line is unchanged. |
| Building | `cozy_arcade_0`. Origin (-189.80, 0.18, 12.50), the middle of the front wall. Yaw 180, so the door faces Beacon Avenue (−z). |
| Door spot / exit spot | Street door at (-189.8, 1.2, 11.9). You come back out at (-189.80, 0.23, 10.73), facing the avenue. |
| Room | Below the town at (-189.8, -68, 17.5). This is the same y -68 level as before, and the layout is the same, turned with the building. |
| Neighbours | `cozy_shoprow_4` to the west and `cozy_shoprow_2` (Saanich Motors) to the east. The gap is 0.16 m on each side and nothing overlaps. |
| Chosen by | The user picked it from three candidate lots on 2026-11-26. No approved lot was found in the repo, the Town Planner exports or the design folders. |

## Former location (for Ticket #4)

- **Lot:** First Street, on the block between Beacon Avenue and Bevan Avenue. The old kit pivot was at (-103.1, -49.75), yaw 90 (facing First Street, +x), and the building was 10.5 × 10 m. The footprint is x -113.1 … -103.1, z -55.0 … -44.5. The ground is at y ≈ 0.18.
- **What was removed:** the `cozy_arcade_0` building, its street front (banner, display bays, doormat, door and map badge) and the door into the room.
- **What it is now:** open paving next to the block's pocket garden. No building, collider or prop stands on it (`site-check-after.txt`, and the in-game check).
- **Surface plan:** all 1680 footprint samples read *pavement*, the same as the downtown shop lots (TOWN_RULES B23). Ticket #4 will need to decide the ground and the front path for the house.
- The lot is recorded in code as `SidneyArcadeRelocation.FormerPivot` (editor) and in `SidArcadeAudit` (the check that it stays clear).
- **Not done here:** it is **not** a housing plot yet. Making it a plot and placing the house is Ticket #4.

## What changed

**Data (rebuild-safe):**
- `sidney_layout.json`:
  - New shop POI `arcade`: `"venue": "cozy_arcade_0"`, `"front"` (-189.8, 0.15, 12.5), `"door"`, `"inside"`, `"size"` [10.9, 17.4] and `"counter": false`.
  - The old storefront's shell collider (-189.8, 2.75, 21.5) was removed.
  - A full rebuild therefore cuts that lot (venue lot), places no storybook kit there, and the arcade's producer builds on it.
- `sidney_cozy.json`: the `cozy_arcade_0` building on First Street was removed.
- `plan_town.py`: `VENUES` is now empty, and a new `CLEARED = {(8, 1)}` keeps the former lot free if the cozy data is ever generated again.

**Producer (`SidneyArcade.cs`):**
- The building now comes from the shop POI (`ArcadePoi`, `ArcadeBuilding`) instead of `sidney_cozy.json`. It gets the same collision a town build gives every kit building: a mesh collider without flower boxes, plus a slim inner box.
- The room's way out is now labelled "Back out to Beacon Avenue".
- `InstallArcade` (saved scene, idempotent) now does the following:
  - runs `CutVenueLots`;
  - removes the lot's storybook building and the arcade's earlier building (`ArcadeClearOld`);
  - rebuilds the venue;
  - re-runs the parking pass (CAR-2), bakes the navmesh again and draws the map again.

**Map and labels:**
- The map's door badge, the shop marker and the activity marker all follow the store's door, so they moved with it.
- The activity label "Harbor Arcade · games coming soon" was out of date (all 11 games are playable). It now reads "Harbor Arcade · arcade games on Beacon Avenue".
- `sidney_map.png` was drawn again. `map-before-after.png` shows the arcade's roof on Beacon Avenue (magenta box) and the empty First Street lot (blue box).

**Multiplayer:**
- The arcade is part of the scene, so every player on this build sees it in the same place.
- The online protocol is now `SidneyOnline/15`, so a player on an older build (arcade still on First Street) cannot join a newer town or the other way round.
- New two-player scenario: `Tools/test_online_on_d.ps1 -Scenario arcade` (`SidOnlineTestArcade.cs`).

**Navigation:** route planning and the phone map's directions go to the store's door, so they now lead to Beacon Avenue. The navmesh was baked again.

## Verification (all run on 2026-11-26)

| Check | Result |
|---|---|
| Unity compile, `InstallArcade` on the saved scene | OK (`Reports/Sidney/Arcade/install.txt`) |
| Site check before the move (`site-check-before.txt`) | FAIL 6. This was expected: the arcade was still on First Street, so the check can fail |
| Site check after the move (`site-check-after.txt`) | **PASS, 0 failures** (detail below) |
| Windows player build (`PlayerOnly`) | Succeeded, 0 errors |
| Single-player audit (`-sidneyArcadeAudit`, `audit-single/checks.txt`) | **PASS: 231 checks, 0 failures, 0 runtime errors** (detail below) |
| Two players over LAN (`-Scenario arcade`, `online-test/`) | **PASS on both host and visitor**, 0 errors (detail below) |

**Site check after the move:**
- Exactly one arcade building and one arcade store.
- The building is on its lot and faces Beacon Avenue (BLD-2: road 6.5 m from the door).
- BLD-1: no road or kerb cells under the footprint.
- BLD-4: no overlap with any other building.
- Nothing else stands inside the arcade.
- FUR-1: the doorway is clear.
- CAR-2: no parked car within 9 m of the door.
- The map badge and both doors are at the new front.
- 20 machines.
- The former lot has no collider or object left on it.

**Single-player audit:**
- The arcade's door is on Beacon Ave and matches the data. The map marker is at the door and the label is current.
- The former lot is clear, and no shop door is left there.
- Directions lead to the door. The 100 m walking route from the Beacon Avenue shops was walked with the player's own controller and ends at the door's E prompt.
- E at the street door takes you in. All 7 aisle walks reach their points.
- All 20 machines: the E prompt shows, the player sits, the menu opens with all 11 games, and Exit or Esc stands the player up again. All 11 games launch and play.
- A machine that is already taken refuses you.
- The way out leads back to the arcade's door on Beacon Avenue.

**Two players over LAN:**
- Both players find the door on Beacon Avenue and the map marker at it, and both go in.
- Each sees the other sit at a machine, and each sees the other's machine as busy. The visitor cannot use the host's machine.
- Both go back out to the arcade's door on Beacon Avenue.

**Same-camera before and after pictures:**
- `shots-before/` and `shots-after/` show the Beacon Avenue front, a close view, views from east and west along the pavement, and a top-down view.
- The former lot is shown from the corner and from above.
- In-game screenshots are in `audit-single/`: day and night front, room, menu, seated view, back on Beacon Avenue, and the former lot.

**Limits:**
- Only two players were tested.
- The online screenshots come from hidden windows and may be black. The online results are state checks.
- A full town rebuild (`BuildAll`, §9.2) was not run. The data and producer are rebuild-safe, but only the saved-scene install was run.

## Notes and deviations

- **TOWN_RULES §6.8** protects Beacon Avenue facades unless asked. This request asked for the move to Beacon Avenue. Only the one storefront on the chosen lot changed.
- **Parking:** the parking pass moved no cars. No re-seated parked car stood within 9 m of the new door.
- **Material re-saves:** the `Assets/Sidney/Arcade/Materials/*.mat` files show as modified because they were re-saved with different line endings. Their content did not change (`git diff` is empty). `Town/Generated/Arcade/*` is regenerated by the producer every time it runs.
- **New file** `Town/Generated/Repaired/Collision/cozy_arcade_0_collision.asset`: the arcade kit's collision mesh, the same kind every kit building gets in a town build.

## Modified and new files

Modified:
- `Assets/Sidney/Resources/sidney_layout.json` (arcade shop POI added, the lot's old shell collider removed)
- `Assets/Sidney/Resources/sidney_cozy.json` (First Street arcade building removed)
- `Assets/Sidney/Resources/sidney_map.png` (map drawn again)
- `Assets/Sidney/Scenes/Sidney.unity`, `Assets/Sidney/Scenes/SidneyNavMesh.asset` (saved scene installed, navmesh baked again)
- `Assets/Sidney/Editor/SidneyArcade.cs` (POI-driven building, clearing the old ones, Beacon Avenue exit label, install also runs parking, navmesh and map)
- `Assets/Sidney/Editor/SidneyPolish.cs` (comment)
- `Assets/Sidney/Editor/SidneyTownEnvironment.cs` (`RefreshParkingInScene`, shared with `RefreshParking`)
- `Assets/Sidney/Scripts/Game/SidArcade.cs` (summary comment)
- `Assets/Sidney/Scripts/Game/SidMapMarkers.cs` (activity label, `NearestStreet`)
- `Assets/Sidney/Scripts/Game/SidArcadeAudit.cs` (location, map, directions walk, former-lot and Beacon Avenue exit checks)
- `Assets/Sidney/Scripts/Game/Online/SidOnline.cs` (protocol 15)
- `Assets/Sidney/Scripts/Game/Online/SidOnlineTest.cs` (routes `arcadehost` / `arcadeguest`)
- `Tools/test_online_on_d.ps1` (scenario `arcade`)
- `Tools/art_scripts/art/plan_town.py` (`CLEARED`), `Tools/art_scripts/art/make_buildings.py` (comment)
- `TOWN_RULES.md` (§4 arcade row, §9.2 arcade install, B23)
- `Reports/Sidney/Arcade/install.txt` (install log)
- `Assets/Sidney/Arcade/Materials/*.mat` (line endings only), `Assets/Sidney/Town/Generated/Arcade/*` (regenerated)

New:
- `Assets/Sidney/Editor/SidneyArcadeRelocation.cs` (site checks and same-camera shots)
- `Assets/Sidney/Scripts/Game/Online/SidOnlineTestArcade.cs` (two-player routines)
- `Assets/Sidney/Town/Generated/Repaired/Collision/cozy_arcade_0_collision.asset`
- `Reports/Sidney/ArcadeRelocation/` (this report, site checks, shots, `audit-single/`, `online-test/`, `map-before-after.png`)
- the matching `.meta` files

## How to run again

1. Optional: in Unity, run *Sidney Harbor → Harbor Arcade site check and shots* (or `-executeMethod SidneyHarbor.EditorTools.SidneyArcadeRelocation.Run -arcadeShotTag before`) with graphics on, so the shots are not grey.
2. `-executeMethod SidneyHarbor.EditorTools.SidneyPolish.InstallArcade`, then `SidneyGameBuilder.PlayerOnly` (`Tools/run_unity_on_d.ps1 … -LowMemory`).
3. `LocalToolData/arcade-run.ps1 [-Build]` and `Tools/test_online_on_d.ps1 -Scenario arcade`.

The saved scene from before the move is backed up at `LocalToolData/ArcadeRelocation/Sidney.unity.before`.
