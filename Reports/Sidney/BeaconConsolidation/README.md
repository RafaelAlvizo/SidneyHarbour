# Consolidate all stores on Beacon Avenue (implementation report)

Sidney Harbour's shops now stand on Beacon Avenue only. Every storefront off Beacon Avenue is gone, and a neighbour's
home stands on its lot. The Harbor Arcade's former lot on First Street holds one of those homes.

```
Rules: ST-6 (new: shops on Beacon Avenue only), BLD-1..4, FEN-1, FEN-5, GATE-1, GATE-2, LOT-4, BLD-8, §6
Root cause: RC7 (the data, not the scene, says what stands on each lot)
Producer changed: plan_town.py -> plan_neighbour_homes.py (sidney_cozy.json "homes"); SidneyCozyTown.Build ->
                  SidneyNeighbourHomes.Build; SidneyPolish.Entrances (homes' paths kept clear);
                  SidneyRebuild ("open" waterfront lots, as Buildings Update 1.0 does)
Town-wide check: storefront buildings off Beacon Avenue: before 66 -> after 0
                 stores / lobbies off Beacon Avenue:     before 3  -> after 0
Idempotent: yes (planner: second run changes no byte; installer: a repeat run removes, moves and clears nothing)
Regression: see Verification
Screenshots: shots-before/ and shots-after/ (same cameras), audit-single/, online-test/
Debt added: none (B8 closed; B23 noted for the downtown blocks)
```

## Prerequisite: the arcade had moved

Confirmed before starting. PR #106 (`relocate-arcade-to-beacon-avenue`, merged) moved the Harbor Arcade to Beacon
Avenue, north side, x -189.8, and left its First Street lot clear. The saved-scene inventory taken first
(`inventory-before.txt`) shows exactly one `cozy_arcade_0`, at (-189.80, 12.50), and its store door on Beacon Avenue.

## Decisions (asked on 26 Nov 2026)

| Question | Answer |
|---|---|
| The six mixed-use apartment blocks off Beacon Avenue (ground-floor café and shop fronts) | Replace with houses |
| The Fish Market and The Wharf Cafe on Beacon Wharf, past the roundabout | Keep: Beacon Wharf counts as the seaward end of Beacon Avenue |
| Should the new houses be buyable lots? | No: neighbour homes nobody can buy or enter. Saves, plots and online lot lists don't change |
| Which designs? | The Design Team's NPC designs (Garden Cottage, Harbour Townhouse), alternating along each street side, as on the residential lots |

**Deviation: the Pier Hotel stays.** The question grouped "the Pier Hotel block" with the apartment blocks. On
inspection it isn't one: it's an old merged hotel building by the park and the marina, not an apartment kit, with
no shop, counter or prompt. A hotel isn't a storefront, so it was left alone. Taking it out later is a data change:
give its two `sidney_layout.json` colliders, (-1, 100) and (7, 112), `"open": true, "homes": true`, then run the
planner and the installer.

**Already done by PR #107 (Buildings Update 1.0).** Two of the five waterfront apartment blocks, (-37, -178) and
(-37, -214), were already open ground, and five oversized Beacon Avenue blocks had become smaller storefronts. Both
waterfront lots now take homes too.

## Inventory

Shops kept on Beacon Avenue, unchanged (all doors measured in `site-check-after.txt`):

| Store | Door | | Store | Door |
|---|---|---|---|---|
| Sidney Booktown | (-154.6, -10.9) | | Sidney Harbour Department Store | (-259.0, -10.6) |
| Morning Tide Coffee House | (-119.8, -10.7) | | Harbor Arcade | (-189.8, 10.7) |
| Sidney Library | (-108.5, -10.7) | | The Harbour Lights (Restaurant & Bar) | (-82.3, 10.7) |
| Needle & Thread | (-123.3, 10.9) | | Harbour Homes Realty | (-54.2, 10.7) |
| Sidney Harbour Bank | (-112.0, 10.8) | | Saanich Motors | (-175.0, 10.7) |
| Fresh Market | (-84.6, -10.9) | | Fish Market (Beacon Wharf) | (62.0, 7.2) |
| Seaside Florist | (-43.2, -10.9) | | The Wharf Cafe (Beacon Wharf, a sight) | (84.2, -2.0) |
| The Stitchery | (-35.7, -10.7) | | | |

The four apartment blocks on Beacon Avenue keep their lobbies: Gulf Islands House, Shoal Harbour Flats, Resthaven
Rooms and Orchard Court.

Storefronts that stood off Beacon Avenue (66 buildings, all removed). The full lists, with each building's position
and the home that replaced it, are in [storefronts.md](storefronts.md).

| What | Where | Count |
|---|---|---|
| Shop-houses (`cozy_shop_*`, sign boards, shop windows and awnings, no interior) | Sidney Avenue, south side | 23 |
| | Bevan Avenue, north side | 23 |
| | Block ends facing First, Second, Third and Fourth Street | 14 |
| | Block ends at the town's west edge (2) and by Seaport Place (1), facing no street | 3 |
| Mixed-use apartment blocks with ground-floor shopfronts and an enterable lobby | Waterfront walkway: Bevan House (-37, -70), Marina Court (-37, -106), Beacon Flats (-37, -142) | 3 |

None of the shop-houses had a store, a door prompt, a map marker or a POI: their signs and shopfronts were part of
the kit model, so they went with the building. The three waterfront blocks had a street door, a lobby below the
town, a lift, a roof garden and two residents each, plus an "Apartment" marker on the phone map. All of that went
with the building. The shop signage, a-boards and bunting in `sidney_layout.json` and `sidney_cozy.json` were already
all on Beacon Avenue.

## Residential replacements (64 homes)

| Street | Homes | Lot | Replaces |
|---|---|---|---|
| Sidney Avenue, south side | 19 | 12.5–14.6 m wide, 17 m deep, facing north | 23 shop-houses |
| Bevan Avenue, north side | 19 | the same, facing south | 23 shop-houses |
| First, Second, Third and Fourth Street | 4 each (16) | 18 m wide along the street, 17 m deep, one per block end | 14 shop-houses and the arcade's former lot |
| Waterfront walkway | 10 | 12.8–17 m wide, 18.5 m deep, facing the walkway | 3 apartment blocks and the 2 lots PR #107 emptied |

- **Designs:** Garden Cottage (`cozy_npc_0`) 33, Harbour Townhouse (`cozy_npc_1`) 31, alternating along each street
  side. These are the designs that already stand on every free residential lot in the game, so the new homes match
  the houses across the street.
- **Each lot:** a rectangle from the back of the pavement, 8.0 m from the street's centre line (the housing plots
  use the same front edge). The porch front is 3.0 m behind it (BLD-3), and the house is centred on the lot's width,
  at least 0.5 m clear of every lot line.
- **Each yard:** a lawn where the lot was paved (the downtown blocks were paved right through), and a paver path
  from the pavement to the porch steps. Hedges run along every lot line, one hedge where two lots share a line, with
  a 1.4 m gate opening in line with the front door (GATE-1).
- **Collision:** the kit building gets the same collision every kit gets in a build (exact mesh without flower
  boxes, plus a slim inner box). The lawns are 0.12 m steps. The hedges are solid, and the gate opening is open.
- **Not housing plots:** no interior, door prompt, mailbox or claim marker. Housing only makes plots of
  `cozy_house` / `cozy_cottage` kits north of Sidney Avenue and south of Bevan Avenue, so the 141 plots are
  unchanged, and online towns still offer the same lots.
- **Pocket gardens:** each downtown block keeps its pocket garden, shrunk to the ground the homes leave (for
  example 26.5 × 20.5 m → 19 × 17 m). Its benches, trees, planters and picnic tables keep their distance from the
  edge they stood by. Its string lights were drawn again over the new lawn. The small south-east garden at First
  Street lost two benches that would have stood in a home's yard.

### The arcade's former lot

The lot at kit pivot (-103.1, -49.75) is now home **H22**: a Garden Cottage at (-108.92, -46.00), facing First Street,
on an 18 × 17 m lot. No arcade object, door, prompt or marker is left there. The arcade's own checks
(`SidArcadeAudit`, `SidneyArcadeRelocation.Run`) now expect a home on that lot instead of open paving.

## Map and navigation

- The map's shop markers, activity markers and directions come from the stores' doors. All of them are on Beacon
  Avenue (the Fish Market on Beacon Wharf), so no marker needed moving. The three waterfront "Apartment" markers
  went with their blocks.
- `sidney_map.png` was drawn again: the homes' roofs show where the shop rows were.
- The navmesh was baked again, so townsfolk walk round the homes and hedges.
- Street names, taxi places and map labels are unchanged. None of them named a removed shop.

## Multiplayer

The homes are part of the scene, so every player on this build sees the same 64 homes. The online protocol is now
`SidneyOnline/16`, so a player on an older build (the old shop rows) can't join a newer town, and the other way
round. The new two-player scenario is `Tools/test_online_on_d.ps1 -Scenario beacon`.

## Verification

All checks were run on 26 Nov 2026 on this machine, with the portable Unity editor and the `PlayerOnly` build.

| Check | Result |
|---|---|
| Planner (`plan.txt`), run twice | 63 shop-houses out, 64 homes in, 10 gardens trimmed. The second run changes no byte of either JSON file (`plan-rerun.txt`) |
| Site check before (`site-check-before.txt`) | **FAIL 3, as expected:** 66 storefront buildings and 3 apartment lobbies off Beacon Avenue |
| Saved-scene install (`install.txt`), run 6 times while fixing | OK. The last two runs changed nothing: 0 shop-houses, 0 moves, 0 dressing cleared, 0 hedge gaps |
| Site check after (`site-check-after.txt`) | **PASS, 24 checks, 0 failures** (detail below) |
| Windows player build | Succeeded, 0 errors |
| Single-player audit (`audit-single/checks.txt`, `-sidneyBeaconAudit`) | **PASS: 50 checks, 0 failures, 0 runtime errors** (detail below) |
| Harbor Arcade audit, as a regression (`arcade-regression/checks.txt`) | **PASS: 233 checks**: the arcade on Beacon Avenue, all 20 machines and 11 games, and its former lot now holding a home |
| Two players over LAN (`online-test/`, `-Scenario beacon`) | **PASS on both host and visitor**, 0 errors. Both see the same town: homes signature `64-da46937f` on both screens |

**Site check after:**
- **ST-6:** every storefront building (33: 9 shop, 13 shop-row, 4 apartment, 7 venue kits) stands on Beacon Avenue.
- Every store, counter and lobby (18) opens onto Beacon Avenue or Beacon Wharf, and so does every shop door (17).
- Every shop in the town data (11), which drives the map markers and directions, is on Beacon Avenue or Beacon Wharf.
- **Homes:** 64 of 64 stand where the data puts them, and none has a store, door or prompt. No housing plot (141) overlaps a home's lot.
- **BLD-4:** no overlap with any building or old building box (the closest gap is 2.68 m).
- **BLD-1:** no road, kerb or roundabout cells under any home. They do stand on 'pavement' cells, which is the inherited B23.
- **Lots:** every home is inside its lot, 0.5 m clear of its lines.
- **BLD-2:** every home faces its street, or the walkway on the waterfront.
- **BLD-3:** every porch front is 3.75 m behind the pavement.
- **GATE-1:** every gate is open. **GATE-2:** a player's capsule fits along every front path.
- **FEN-1:** every lot is closed on all four sides. **FEN-5:** no hedge is doubled (183 hedge runs).
- Every yard and hedge is marked as its home's.
- Nothing but its own house, lawn and hedges stands on any lot.
- No shop-house is left, and the arcade's former lot holds a home with nothing of the arcade near it.

**Single-player audit, in the game:**
- All 14 named stores are still in the town, and all 18 store doors and street shop prompts are on Beacon Avenue or Beacon Wharf.
- The four Beacon Avenue apartment blocks keep their lobbies.
- The map's shop activities sit at Beacon Avenue doors.
- A walking route on the navmesh leads from the Beacon Avenue taxi stand to every shop's door.
- 64 homes stand, none with a prompt, and the former arcade lot holds one.
- **Five sample homes** (the former arcade lot, the waterfront, Sidney Avenue, Bevan Avenue and Third Street), walked with the player's own controller:
  - in from the pavement through the gate, and along the path to the porch steps;
  - the house's front wall stops you (0.42–0.45 m from it);
  - the side hedge stops you at the lot line;
  - back out through the gate.
- Screenshots by day and at night (lit windows) are in `audit-single/`.

**Two players over LAN:**
- Both check their own town: 18 stores on Beacon Avenue or Beacon Wharf, 64 homes, no prompt on any home, and a home on the former arcade lot.
- The host walks in through that home's gate to its porch, and sees the visitor arrive at the same gate.
- The visitor walks the same path, and the house's wall stops it.
- Both then meet at the Harbor Arcade's door on Beacon Avenue, and each sees the other there.

**Same-camera pictures** (`shots-before/`, `shots-after/`):
- the Sidney Avenue and Bevan Avenue rows;
- a Second Street block end;
- the former arcade lot;
- the waterfront walkway;
- pavement level on Sidney Avenue;
- two views from above;
- Beacon Avenue's shops, unchanged.

**Limits:**
- Only two players were tested online. The online screenshots come from hidden windows and are black, so the online results are state checks.
- A full town rebuild (`BuildAll`, §9.2) was not run (it is blocked for everyone by B24, and it would strip the post-build passes). The data and producers are rebuild-safe, but only the saved-scene install was run.
- Two pieces of pocket-garden dressing had drifted from their data position in the saved scene before this change. The installer could not find them to move (`REVIEW not found 2`). They stay where they stood, inside their gardens.
- `cozy_cottage_3`, the old storybook cottage at the town's west edge, faces west to no street (inherited, B9). The first Sidney Avenue home starts 0.5 m beside it, and the hedge on that line is kept.

## How to run again

1. `python Tools/art_scripts/town/plan_neighbour_homes.py -- .` changes the data (idempotent, writes `plan.txt`).
2. `Tools/run_unity_on_d.ps1 -Graphics -Method SidneyHarbor.EditorTools.SidneyNeighbourHomes.Install` updates the
   saved scene (writes `install.txt`).
3. `... -Method SidneyHarbor.EditorTools.SidneyNeighbourHomes.Check -ExtraArgs @('-beaconShotTag','after')` runs the
   rules and takes the pictures.
4. `... -Method SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly -LowMemory`, then `LocalToolData/beacon-run.ps1`
   and `Tools/test_online_on_d.ps1 -Scenario beacon`.

A full rebuild (`BuildScene`) makes the same homes in `SidneyCozyTown.Build`, cuts the waterfront lots in
`SidneyRebuild.Buildings`, and keeps the homes' paths clear in `SidneyPolish.Entrances`. The saved scene from before
the install is backed up at `LocalToolData/BeaconConsolidation/Sidney.unity.before`, with its navmesh.

## Modified and new files

**Data (rebuild-safe):**
- `Assets/Sidney/Resources/sidney_cozy.json`: the 63 shop-houses taken out; a new `"homes"` list (64); the pocket gardens trimmed, their dressing moved, and their string lights drawn again; two benches that stood in a home's yard taken out.
- `Assets/Sidney/Resources/sidney_layout.json`: the five waterfront colliders (-37, -70 … -214) now carry `"open": true, "homes": true`; four waterfront hedges that crossed the new lots were taken out.

**Producers and tools:**
- `Tools/art_scripts/town/plan_neighbour_homes.py` (**new**): the planner.
- `Tools/art_scripts/art/plan_town.py`: runs the planner on its own output.
- `Assets/Sidney/Editor/SidneyNeighbourHomes.cs` (**new**): `Build` (producer), `Install` (saved scene), `Check` (rules and shots).
- `Assets/Sidney/Editor/SidneyCozyTown.cs`: `Build` calls `SidneyNeighbourHomes.Build`. `Gardens`, `StringLights` and `GroundOnly` are now internal, so the installer can reuse them.
- `Assets/Sidney/Editor/SidneyRebuild.cs`: `RunBuildingsUpdate`, the Buildings Update installer without the batch exit, so another installer can run it first. It also never takes a neighbour home off an "open" lot.
- `Assets/Sidney/Editor/SidneyPolish.cs`: `Entrances` keeps the homes' front paths clear, as it does for other houses.
- `Assets/Sidney/Editor/SidneyBeaconInventory.cs` (**new**): a read-only dump of the scene's kits, stores, prompts, hedges and yards (`inventory-before.txt`, `inventory-after.txt`).

**Runtime and tests:**
- `Assets/Sidney/Scripts/Game/SidNeighbourHome.cs` and `SidNeighbourYard.cs` (**new**): markers for a home's lot, gate and steps, and for the yard it owns.
- `Assets/Sidney/Scripts/Game/SidBeaconAudit.cs` (**new**): the in-game audit, `-sidneyBeaconAudit`.
- `Assets/Sidney/Scripts/Game/Online/SidOnlineTestBeacon.cs` (**new**), `SidOnlineTest.cs` and `Tools/test_online_on_d.ps1`: the scenario `beacon`.
- `Assets/Sidney/Scripts/Game/Online/SidOnline.cs`: protocol `SidneyOnline/16`.
- `Assets/Sidney/Scripts/Game/SidArcadeAudit.cs` and `Assets/Sidney/Editor/SidneyArcadeRelocation.cs`: the arcade's former lot must now hold a home, with nothing of the arcade left on it.
- `LocalToolData/beacon-run.ps1` (**new**, git-ignored): builds the player if asked, then runs the audit.

**Scene and generated output:**
- `Assets/Sidney/Scenes/Sidney.unity` and `SidneyNavMesh.asset`: the installed scene and the navmesh baked again.
- `Assets/Sidney/Resources/sidney_map.png`: drawn again.
- `Assets/Sidney/Town/Generated/StringLights.asset`, `Generated/Repaired/Collision/cozy_npc_0|1_collision.asset` (**new**: the homes' collision meshes) and `Generated/BuildingsUpdate/*`, all regenerated.

**Docs and reports:**
- `TOWN_RULES.md`: new rule ST-6; a §4 row for the neighbour homes; the arcade row (its former lot); B8 closed; a note on B23; the §9.2 run order; an Index row.
- `Reports/Sidney/BeaconConsolidation/` (**new**): this report, `storefronts.md`, `plan.txt` and `plan-rerun.txt`, `prop-moves.json`, `install.txt`, `site-check-before.txt` and `site-check-after.txt`, `inventory-*.txt`, `shots-before/`, `shots-after/`, `audit-single/`, `arcade-regression/` and `online-test/`.
- `Reports/Sidney/BuildingsUpdate/saved-scene-install.txt`: rewritten by the waterfront step.
