# House 1 on Bevan Avenue · 270: implementation report

Ticket: *Implement House 1 Design in Unity – Bevan Avenue*. Town Planner proposal: `town-plan` (exported 2026-11-06 16:18 UTC), kept here as `Reports/Sidney/TownPlanner/Proposals/house1-bevan270.townplan.json` (+ `Exports/house1-bevan270.townplan.md`).

## Decisions (asked before editing, 2026-11-06)

| Question | Decision |
|---|---|
| Baseline mismatch in `sidney_plots.json` | Proceed. Only that file changed (PR #57 "Plot fences"); nothing in it touches this lot. |
| Where House 1's interior lives | House 1 is a **buildable house type** with **its own rooms** (per-type interiors). |
| 3D assets | The `House1` folder held concept images only. House 1 was modelled from them in the town's kit generator (`make_buildings.py`). |

## 1. Town Planner validation

FNV-1a 64 of the four town data files, compared with `baseline.dataFiles` before any edit:

| File | Export | Project before editing | |
|---|---|---|---|
| `sidney_layout.json` | `31fc41d156d6f7c9` (260,689 B) | `31fc41d156d6f7c9` | match |
| `sidney_cozy.json` | `4b94c1c806676f0c` | `4b94c1c806676f0c` | match |
| `sidney_plots.json` | `dbaaf69a12b894ca` (6,021 B) | `864cb6baa19aa811` (9,841 B) | **differs**: PR #57 added `boundaryAdjustments`, `approvedBoundaryCuts`, `buildOnlyYard`; none mention `R_-27000_-9537` |
| `sidney_buildings_meta.json` | `7274666ce6b6bc24` | `7274666ce6b6bc24` | match |

Every change was resolved by id **and** original position:

| Export id | Source entry | Confirmed |
|---|---|---|
| `storybook/collider@-270.00,-101.23` | `sidney_layout.json colliders[65]`, box centre (-270.000, -101.229), size 9.42 × 11.722 m, yaw 0 | yes |
| `layout.prop/flowerbed_long@-273.11,-92.07` | `props[238]` (-273.11, -92.068) | yes (scene object moved 1.10 m by a post-build pass) |
| `layout.prop/flowerbed_long@-266.89,-94.47` | `props[239]` (-266.89, -94.468) | yes (scene object moved 1.94 m) |
| `layout.prop/mailbox_post@-268.70,-88.10` | `props[242]` (-268.70, -88.10) | yes |

**Reload in dev mode** (`-sidneyTownPlanner -sidneyPlannerLoad house1-bevan270`, after the rebuild):

```
TOWN_PLANNER ready: 3152 objects (was 3155) ...
TOWN_PLANNER loaded ...house1-bevan270.townplan.json: Baseline differs: data CHANGED, scene objects CHANGED.
  Every change was checked one by one. | 1 change(s) applied ... 3 missing, 0 conflicting: kept as unresolved (not applied).
```

The 3 *missing* changes are the two flowerbeds and the mailbox: they no longer exist in the town. The 1 change that still resolves is the house id, because House 1 now stands on that same storybook lot. The planner catalog (`baseline-objects.tsv`) lists it as `storybook/collider@-270.00,-101.23 · cozy_house_12 · (-270.00, -95.37) yaw 0 · plot/R_-27000_-9537 · colliders[65]`. The planner can't tell one kit from another on the same lot, so in the planner view this proposal still marks the lot's house for removal. Discard that change in the planner, or don't load this proposal again.

## 2. Placement and footprint

| | Value |
|---|---|
| Plot | `R_-27000_-9537`, "Bevan Avenue · 270" (**unchanged**) |
| House pivot (centre of the front wall, ground) | x −270.000, y 0.150, z −95.368 (**unchanged**) |
| Yaw | 0°: front door faces +z (north, Bevan Avenue), body runs south |
| Plot frame | centre (−270.000, −97.948), 11.4 × 13.2 m, yaw 0 (**unchanged**) |

| Footprint (house frame: x across, z out of the front) | Old `cozy_house_2` (scaled 0.942 / 1.061 / 1.18) | House 1 (`cozy_house_12`, scale 1) |
|---|---|---|
| Walls | 9.42 × 10.62 m (z 0 … −10.62) | 9.40 × 7.60 m (z 0 … −7.60) |
| Whole model incl. eaves | at most 10.6 m wide (its plot came out at the 11.4 m minimum) | 10.23 m wide (x ±5.12), back deck to z −8.85 |
| Porch / steps out front | 2.90 m | 2.92 m (deck 1.95 m + three 0.32 m steps, same as the other buildable houses) |
| Height | 9.34 m | 5.74 m to the ridge, 6.77 m to the chimney top |
| Old building collision box (`colliders[65]`) | x −274.71 … −265.29, z −107.09 … −95.37 | House 1 walls x −274.70 … −265.30, z −102.97 … −95.37, deck to −104.22 |

House 1 lies wholly inside the old house's walls and the old collision box. **No overlap and no pivot change**, so player saves keyed by the plot id are unaffected.

## 3. How it is implemented (TOWN_RULES §6: producer and data only)

- **Model.** `Tools/art_scripts/art/make_buildings.py` → `house_one()` builds `Assets/Sidney/Town/Cozy/cozy_house_12.fbx`, with meta in `sidney_buildings_meta.json` (`"named": true`, `"design": "House 1"`).
- **Placement through the lot's producer.** `sidney_layout.json` `colliders[65]` gets `"kit": "cozy_house_12"`. `SidneyRebuild.Buildings` (the storybook rule named by the export's `sourceKind`/`sourceRef`) places a lot's named kit at scale 1 on the lot's front centre. Named kits are never picked for other lots, and `Separate` never shrinks them. There are no coordinates in code.
- **Removals.** `props[238]`, `props[239]` and `props[242]` were deleted from `sidney_layout.json` (TOWN_RULES LOT-4 / RC7).
- **Saved scene.** `SidneyRebuild.InstallNamedKits` applies the same to the saved scene without a full rebuild (idempotent; the second run reported 0 swapped, 1 already in place). On the first run it:
  - swapped `cozy_house_2` for `cozy_house_12` at (−270.000, 0.150, −95.368), yaw 0;
  - pointed the model's materials at the shared ones and gave it the kit collision, a navmesh obstacle and kit repairs;
  - re-pointed plot `R_-27000_-9537` at the new house;
  - removed the two flowerbeds and the mailbox post, which the layout no longer lists.
- **Buildable type and per-type interiors.**
  - `sidney_plots.json` gets type `house1`, "Bluebell Cottage", 480 coins, `"interior": "house1"`, back-deck colliders in `"extra"`. It also gets `interiors[house1].starter`: 25 pieces, including every essential (bed, stove, sink, fridge, sewing table).
  - `SidneyHousing` builds every interior plan under every lot: `Frame` is the shared cottage plan and `Frame house1` is House 1's rooms (`HouseOne`).
  - `SidHousePlot.UseInterior` switches plans. `SidHousing.Spawn` picks the plan by house type, and `SidHouseSession` picks it for online guests.
  - Furniture laid out for another house's rooms is refitted when you move between a cottage and House 1. Pieces that would stand in a wall or doorway go back to the bag; essentials move to their House 1 spots.
  - `SidneyHousing.InstallHouseTypes` did this on the saved scene. It offers House 1 wherever the lot fits it and its house and path stand inside a house type the lot already passed the full scene checks with. That is 121 lots, and every lot that takes all the house types. Online lots: 124 before, 124 after.

## 4. Verification

- **In-game audit** `-sidneyHouse1Audit` (`LocalToolData/House1/house1-run.ps1`): **39/39 PASS, 0 errors**. It covers:
  - plot id, pivot, yaw and plot frame unchanged; House 1 on the lot; flowerbeds and post gone;
  - House 1 offered on the lot; online lots kept;
  - a new life builds House 1 there and gets House 1's rooms with all 25 starter pieces and every essential;
  - every piece is inside a room, through no wall and clear of the doors;
  - the front door goes in and back out; a mailbox stands on the lot; everything survives save and reload;
  - a cottage's furniture refits correctly.
  - Screenshots are in `LocalToolData/House1/Audit/`.
- **Town Planner reload:** see §1.
- Runtime and editor scripts compile; `PlayerOnly` build succeeded.
- **Cost:** House 1's room plan is built, switched off, under all 142 lots (the shared meshes are 1.7 MB). The saved scene grew from 47.9 MB to 59.5 MB of text. Only the plan of the house that stands on a lot is ever switched on.
- **Multiplayer:** online guests see the visiting player's House 1 rooms (`SidHouseSession` picks the plan by the shared house type) and its exterior (`RebuildFront` uses the type's model). The two-player online test (`Tools/test_online_on_d.ps1`) was **not** run.

## 5. Deviations from the approved design

1. **No Design Team 3D files existed.** The model is built from the concept images in the town's toy style, not from supplied meshes.
2. **Back wall.** `back.png` shows glazed French doors where the floor plan and `B.png` show a bedroom double window. The French doors were used both outside and in the bedroom, so the two sides match (WIN-3). They stay shut and can't be entered. *Superseded by revision 1 (§7): no back door; the bedroom has the floor plan's double window.*
3. **Chimney.** It is on the west side as in `front.png`; `back.png` shows it on the east.
4. **Porch.** The stoop is a 1.95 m deck with three steps under the front gable, on white columns, so House 1 has the same porch and door spot as the other buildable houses and fits every lot they fit. The concept shows a shallower stoop.
5. **Interior size.** The rooms keep the shared 10.8 × 9.6 m shell (the room slot under every lot), so they are larger than the 9.4 × 7.6 m exterior. This is the existing debt B14. Windows and doors are placed proportionally.
6. **TV.** The TV (`tv.png`) is a fixed piece on a low console in the living room, not a furniture item you can move. A movable TV would need a new catalogue item, icon and model.
7. **Name.** "Bluebell Cottage" is a placeholder for the house chooser. Change it in `sidney_plots.json` → `types[house1].label`.
8. **Not in the design.** Starter furniture was added, because every new house needs a bed, kitchen and sewing table (the chores and quilting depend on them). *Superseded by revision 1 (§7): only the bed and the dresser.*
9. **Mailbox.** As the export asked, the lot's old mailbox post is gone. A player who lives there gets the plot's own mailbox; the neighbour's House 1 shows none.
10. **Front tree.** A yard tree (`garden_tree`, `props[241]`) still stands in the front yard because the export didn't remove it, so it partly hides the façade from the street.

## 6. Rule report (TOWN_RULES §9.1)

```
Rules: BLD-1, BLD-4, BLD-5, MBX-3/MBX-4, LOT-1, LOT-4, WIN-3
Root cause: RC1 (storybook kit on an old merged building), RC7 (props removed in data, not in the scene)
Producer changed: SidneyRebuild.Buildings (named "kit" on a layout collider) + InstallNamedKits; SidneyHousing (per-type interior plans, HouseOne, InstallHouseTypes); SidHousing/SidHousePlot/SidHouseSession (plan per house type)
Town-wide check: 142 lots; House 1 offered on 121; online lots 124 → 124; 0 lots lost a type
Idempotent: yes (InstallNamedKits second run: 0 swapped; InstallHouseTypes rebuilds the same frames)
Regression: in-game audit 39/39 PASS; PlayerOnly build OK
Screenshots: LocalToolData/House1/Audit/*.png
Debt added: none new (interior larger than exterior is the existing B14)
```

## 7. Revision 1 (2026-11-06): empty house, no back door, room by room

Requested after review: House 1 is empty but for the bed, the dresser and the TV; the back door goes completely; inside, you go from room to room through the doors (E) and only the room you are in is drawn, never the whole floor.

| Change | Where |
|---|---|
| **Starter furniture:** a new House 1 gets the double bed and the dresser only; the TV stays a fixture on the living room's console. The old kitchen, sewing and living-room starter set is gone. | `sidney_plots.json` `interiors[house1].starter` |
| **Essentials when moving in from a cottage:** the stove, fridge, sink counter and sewing table still never get lost. If their old place stands in a wall or doorway, they go to House 1's `spots` (places that are not seeded). | `interiors[house1].spots`, `SidStarterPiece.spotOnly`, `SidHousing.Seed` / `Refit` |
| **No back door, outside:** the French doors, their two lanterns, the back deck and its step are removed. The bedroom has a plain double 12-pane window there, as on the floor plan and `B.png`. The model's back is now at −8.38 m (was −8.85), and the type's `extra` deck colliders are gone. | `make_buildings.py` `house_one` → `cozy_house_12.fbx`, meta, `sidney_plots.json` type `house1` |
| **No back door, inside:** the bedroom's back wall has the matching double window. | `SidneyHousing.HouseOne.Walls` |
| **Lot collision:** the standing House 1 on Bevan 270 gets its collision mesh and navmesh footprint refreshed from the regenerated model. | `SidneyRebuild.InstallNamedKits` (already-in-place branch) |
| **Doors stay shut:** the kitchen and bedroom doors are now closed doors with a collider in each doorway. Each door has an E prompt on both sides (`Enter · Kitchen`, `Enter · Bedroom`, `Enter · Living room`), and each prompt works only from the room it stands in. E fades through the door, as the front door does, to a step inside the other room, facing away from the door. | `SidneyHousing.HouseOne` (`InnerDoors`, `Door` solids), `SidneyHousing.RoomView` |
| **Room by room:** every House 1 mesh is split by room (triangle by triangle, by the room it faces). `SidRoomView` on the frame draws and lights only the room the local player is in (`forceRenderingOff`, so it never fights the dollhouse cut-away). Furniture and visiting players in other rooms are not drawn, and their name tags stay down. The garden round the walls is gone: each room stands on a cream plinth, like a diorama, over a soft pastel ground of its own (sage living room, sky-blue kitchen, lavender bedroom). The ground is lightest under the room, with a soft shadow at the plinth's foot. The shut doors are part of partition A for the cut-away. | `SidRoomView.cs`, `SidneyHousing.HouseOne.Build` / `SplitByRoom`, `SidPlayerNames` |
| **Camera fits the room:** the dollhouse camera frames the room you are in. It moves in until the floor and the tops of the far walls fill the screen, so a small room is seen close up. In the living room (bigger than the 6.6 m window) the view follows you. | `SidRoomView.Frame`, `SidCamera` |
| **Decorating** stays in the room you are in. The view frames that room, and a piece put into another room is refused ("Go into that room to decorate it"). The host checking a visitor's decorating skips this rule. | `SidDecor.Frame`, `SidDecorPlacement.Check`, `SidHouseSecurity.ValidateDecor` |

**Verification:**
- `LocalToolData/House1/house1-run.ps1 -Install` runs the install (`InstallHouse1`), the PlayerOnly build and the audit.
- The online lots are still 124.
- The in-game audit (`-sidneyHouse1Audit`) covers:
  - the starter set is exactly the bed and the dresser;
  - there is no back door and no deck;
  - the inner doors are shut;
  - every room is reached with E and only that room is drawn and lit (renderers, lights, furniture);
  - each room fills the view and stands over its own coloured ground;
  - decorating is limited to the room you are in;
  - a refitted cottage keeps every essential.

**Cost:** the room split adds meshes under every lot's House 1 frame, so the saved scene grew from 59.5 MB to about 75 MB of text.

**Gameplay note:** the stove, fridge, sink counter and sewing table are free essentials that can't be bought (`sidney_catalog.json`). A player who *starts* in House 1 can't cook, do sink chores or quilt at home until that changes. Players who move in from a cottage keep theirs.
