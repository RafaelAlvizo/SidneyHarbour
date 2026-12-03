# Grace's House (ticket 14J): implementation report

Ticket: *14J – Implement Grace's House in Unity – Update Surrounding Town Layout*. Design files: `SidneyHarbour/GraceHome-Implementation`. That folder holds 10 concept images: the front, the back, the garage with María's flat, the kitchen garden, the vestibule, the great room, Grace's studio, Grace's bedroom and the two floor plans. Its `town layout updates` subfolder holds 7 Town Planner screenshots marking the site and the removals. No 3D files and no planner export (`.townplan.json`) were supplied.

## Decisions (asked before editing, 1 Dec 2026)

| Question | Decision |
|---|---|
| What to remove | **All four:** <br>1. The storybook house on the site, with its buyable plot and yard. <br>2. What the two old buildings (already cleared on 26 Nov) left behind. <br>3. The Pier Hotel **and the land it stood on**. This turns land into water, which means cutting ground triangles (TOWN_RULES §6.2); approved, on condition it is done by data. <br>4. The Port Sidney Marina. |
| The marina's references (taxi place, postcard, NPC spot, map label) | **Moved to the promenade** beside the house and renamed **"Harbour Promenade"**. The id `marina` stays, so taxi and job place indices and saved `pc_marina` postcard flags still work. The map label goes. |
| Behaviour | **A furnished home you can visit:** single player and online, not buyable, through the front door or the terrace doors. Grace lives there and is in her studio in the evening. María's flat over the garage is exterior only. |
| Layout | **As the front concept (01):** the house faces Mount Baker Avenue (north) on the east of the site, towards the water. The three-car garage is on the west, with the curved driveway onto Mount Baker Avenue. |

## 1. Location and orientation (confirmed)

| | |
|---|---|
| Site | South side of Mount Baker Avenue at its east end, beside the harbour promenade. It covers the storybook lot `cozy_cottage_8` (layout box (-60.65, 141.68), plot `R_-6065_14632` "Sidney Avenue · 61", a label the street-name bands got wrong, B16) and the two lots Buildings Update 1.0 had already cleared, (-42.88, 140.88) and (-41.0, 150.0) |
| Lot | x -69.50 … -34.05, z 121.40 … 152.25 (35.5 × 30.9 m). Kept boundaries: the white boundary on the west (shared with the next lot) and the one along the back (shared with the Sidney Avenue gardens and their two sheds). Front boundary: the back of the pavement. East boundary: the promenade |
| Pivot (middle of the front wall) | (-45.200, 0.180, 146.000), **yaw 0**: the front door faces north onto Mount Baker Avenue, and the east side faces the water |
| Front door | (-41.2, 146.0); the front gate on the same line at the lot front |
| Driveway | x -64.9 … -59.8 at the lot front, onto Mount Baker Avenue's road (which ends at x ≈ -53) |
| Data | `sidney_layout.json` POI `{"kind": "estate", "id": "grace", "kit": "cozy_grace_0", "pos": [-45.2, 0, 146.0], "yaw": 0, "owner": "grace"}`; the lot comes from the kit's meta `"site"` |

## 2. What was removed

**Houses and buildings**

| Object | How |
|---|---|
| `cozy_cottage_8` (storybook kit on the old building box `colliders[]` (-60.65, 141.68)) | The box is `"open": true` (BLD-8): a full build cuts it and builds nothing. On the saved scene the kit was removed and its housing plot `R_-6065_14632` lost its house. `InstallHouseTypes` then took the plot and its rooms below the town away, and paired its west neighbour `R_-7842_14623` again |
| Old building 10 × 10 m (-42.88, 140.88) and old building 12 × 10 m (-41.0, 150.0) | **Already removed** on 26 Nov 2026 by Buildings Update 1.0 (`"open": true`). The planner screenshots came from an older build. Their leftovers are listed under props below |
| **Pier Hotel**, two blocks: old buildings (-1, 100) 36 × 16 m and (7, 112) 24 × 14 m | Both boxes `"open": true`. (-1, 100) also gets a new `"frontPad": 5.0`, so the cut also takes the entrance canopy and its posts 4.5 m in front of the box. 17,732 triangles cut from `Buildings_0_0` (`Generated/BuildingsUpdate`); both shell colliders removed. The map label PIER HOTEL is gone |

**The harbour/port (Port Sidney Marina)**

All of it lies in the new open water (§3):

- the breakwater: `Ground_0_1` and `Ground_1_1` entirely, the root in `Ground_-1_1`, and the end cap
- the docks and piles: `Details_0_1`, the gangway rail `Details_-1_1`, and the docks' collision ("Ground marina decks")
- 40 moored boats (28 in the scene; the rest had already been culled by earlier passes)
- 138 breakwater boulders and the breakwater's end light
- the gangway's ramp and rail colliders
- the map label PORT SIDNEY MARINA

**The land under the hotel (approved ground cut, by data)**

The hotel's platform is now open sea:

- the paved strip north of it
- the sand
- the lawns either side of it

A rock sea wall runs down the new edge, along the promenade (x = -15.1) and along the park's shore.

**Props (layout data, `sidney_layout.json`)**

19 props on the lot:

- 2 hedges
- 3 flowerbeds
- 3 shrubs
- 2 mailboxes (one of them alone on the plaza)
- 2 street trees
- 1 picnic table
- 6 parked cars of the old marina car park (already switched off in the scene)

On the saved scene the plot's yard pieces went with it.

Full list: `data-plan-first-run.txt`. Install log: `install.txt`.

**Kept**

- 3 riprap boulders inside the new water, at the promenade's edge.
- The promenade and its 6 lamps.
- The two garden sheds on the back boundary.
- Every neighbouring house.
- The park, the bandshell, Beacon Wharf and the fishing pier.

## 3. Open water and terrain

- **New rule WTR-4 (TOWN_RULES §5.12): open water is data.** `sidney_layout.json` `"sea"` holds two areas:
  - `port-sidney-marina`: x -15.1 … 140, z 118 … 262.
  - `pier-hotel-platform`: two convex pieces between the promenade, the park's old shore line and z 118.
- **The producer is `SidneySeaAreas.Apply`.** `SidneyTownBuilder.Build` runs it after `SidneyRebuild.Buildings`; `InstallGraceHouse` runs it on the saved scene.
  - It clips every `Ground*`, `Details_*` and `Buildings_*` mesh at the outline: what lies inside goes, and a mesh left empty is removed. The town's sea plane already ran under the whole town, so the water shows there with nothing to add.
  - Wherever the outline runs along ground above the water, it draws a rock sea wall (`Sea areas/Sea wall`, M_Rock, with collision): a 0.35 m lip, then a face leaning out to the sea bed. That is 176 m of wall.
  - It is idempotent: a second run cuts 0 triangles and draws the same wall.
- **Lot ground.** The house's model brings a lawn sheet over the whole lot, 5 cm above it, which covers the old paving and its dotted remnant. The pivot stands on the lowest of six ground samples (0.18 m), so nothing floats.
  - Cut inside the lot: the old lots' white boundaries, the two-lot divider, and the old low concrete garden wall along the front (508 triangles). The house's own picket fence stands there instead (FEN-5: no double fence).
- **Navigation.**
  - The navmesh was baked again.
  - The street lights were placed again; one had stood on the hotel's roof and was left floating.
  - The map (`sidney_map.png`) was drawn again with graphics.
  - The shore colliders along x = -15 are unchanged, so townsfolk and cars stay on land.

## 4. Grace's House

**Model.** `Tools/art_scripts/art/grace_house.py` (registered in `make_buildings.py`) builds `Town/Cozy/cozy_grace_0.fbx` with the storybook kit, 57,209 triangles.

**The house (01 front, 02 back):**

- **Walls and roofs:** warm cedar-shingle siding, charcoal roofs and cream trim.
- **Front:** the big front cross gable with outlookers, a vent and knee braces over a covered porch. The porch has tapered cream columns on stone piers and climbing roses.
- **Front door:** navy with nine lites and a glazed side light, between lanterns, with hanging baskets.
- **Windows and chimneys:** the picture window with transom lights, the stone chimneys, and the east wing (office, den) with its own front and back gables.
- **Back:** the great room's two-storey glass gable and the balcony on stone-pier columns. The French doors open onto a flagstone terrace with a dining table under a parasol and wicker sofas round a fire pit.

**The garage (03):** three navy carriage doors with lites and carriage lamps, a pent roof, and María's slate-blue flat above. The flat has two flower-box windows, the front gable, a side deck and the outside stair.

**The garden (01, 02, 04):**

- the curved paver driveway and the front walk, plus a curved walk from the porch to the drive
- a cream picket fence with square posts along the street and the promenade
- deep flower borders: blue and pink hydrangeas, roses, lavender and white flowers, plus boulders
- the kitchen garden behind the garage: raised beds of tomatoes, lettuces and beans, sunflowers, and a picket fence with a rose arbour gate
- hydrangea beds along the terrace, a bench and a birdbath on the back lawn
- three garden trees and the mailbox by the gate, from the layout data

**Interior.** `SidneyGraceHouseRooms.cs` builds the rooms below the town at y -152, in the house's own frame, so every window inside matches the facade (WIN-3). The upper floor lies 40 m east in the same room; E at the stairs goes up and down. The windows are see-through: each shows the real town outside it, live (see §4a).

**Ground floor (09):**

| Room | Contents |
|---|---|
| Vestibule (05) | Lantern, console with a lamp and hydrangeas, painting, fig, rug, the stairs, and the sage French doors standing open to the great room |
| Great room (06) | Vaulted ceiling with white trusses; stone fireplace with a fire, a sailboat painting, candles and hydrangeas; floral sofa, two armchairs, coffee table, navy ottoman, side tables with lamps, grandfather clock, chest of drawers; green dome pendants |
| Kitchen | Sage cabinets under the glass wall, range and hood, open shelves, fridge beside the kitchen-garden door, island with three stools |
| Dining nook | Table, four chairs, and the French doors to the terrace |
| Den | TV, navy sofa, bookshelf, floor lamp |
| Grace's office | Desk under the window, pattern books, bookshelf, sage armchair |
| Guest bathroom | Chequered floor, pedestal sink and mirror |
| Small bedroom | Window seat under the picture window, single bed, quilt rack |
| Grace's studio (07) | The whole west side, lilac walls over sage wainscot: chalkboard and stage, two dress forms, two class tables with eight chairs, the sewing table with the machine and two stools, three fabric shelving units (bolts and folded fabric), thread cart, basket of rolls, hanging plants, pendants |

**Upper floor (10):**

| Room | Contents |
|---|---|
| Hall | The open stair head (newel post, nosing and banisters on two sides), console, runner rugs |
| Grace's room (08) | Bed with a blue quilt, nightstands with lamps, sage dresser, armchair, floor lamp, sailboat pictures, blue rug, the balcony doors with blue curtains |
| Three guest bedrooms | Each with its own bathroom (vanity, mirror, toilet, tub) |

**Gameplay.** `SidGraceHouse` (runtime) and `SidneyPolish.GraceHouse` (producer, also run inside `SidneyPolish.Run`) set up:

- **Ways in and out:**
  - the front door ("Visit · Grace's House"; out with "Leave", onto the front walk)
  - the terrace doors (in to the dining nook; out with "Go out")
  - the stairs ("Go upstairs" / "Go downstairs")
- **Things to use:**
  - 28 seats: sofa, armchairs, stools, chairs, the window seat
  - 12 look-at points (`SidKind.Visit`) with a short note each: the sewing machine, the fabrics, the chalkboard, the dress forms, the fireplace, the clock, the kitchen, the bed, the guest room, the pattern books and the balcony doors
- **On the map:** a map place (`SidStore.Kind.Residence`: minimap and phone pin "Grace's House"), and a visitor inside is shown at the door.
- **Grace:** `SidNPC.homeInside`. Her home door is her front walk; at home she stands in her studio at the sewing table instead of vanishing at the door. A welcome note on entering says whether she is in.

**Multiplayer.** No new protocol. The rooms are ordinary places below the town, everyone sees everyone in them, and seats are shared as in the venues. The online scenario `grace` covers it.

## 4a. Second round (feedback of 1 Dec 2026)

| Feedback | Fix |
|---|---|
| Two mailboxes at the gate | The old mailbox of the cleared lot (MBX-3) is removed by the installer; only the estate's mailbox by the gate is left |
| Furniture you could walk through | Every piece of furniture in both floors now has a collider (sofas, chairs, tables, beds, dressers, shelves, the island, the class tables, dress forms, bathroom fittings, plants). The audit walks routes through every room and every bathroom, and checks each seat can still be reached |
| The stairs: no proper start, and only a box at the top | The stairs start with a turned bottom step at the foot of the flight, and the 12 steps rise to the back. Upstairs there is now an open stair well with a newel post, a nosing and banisters on two sides, with the flight coming up through the floor, instead of the shaft box. "Go upstairs" is at the foot of the stairs, "Go downstairs" at the stair head |
| Upstairs bathroom: toilet in the doorway | The upstairs bathrooms lay out their fittings from where the door is: the toilet and the tub go on the walls away from the doorway |
| Painting hanging in the bedroom window | Grace's bed now stands against the inner wall, with the pictures above the headboard; nothing hangs on a wall with a window. The dresser moved to the west wall |
| Window views, see-through windows | The windows are see-through. While you are inside, a second camera stands where you would be in the real house on the street, on the floor you are on, looks the way you look, and sees everything except the house's own walls (layer 29, the house's `_body` mesh). Each window shows that picture where it lies on the screen (`Sidney/WindowView`). So the view moves as you move and is the real town: the street and the houses across it from the front, the garden and terrace from the back, the promenade and the open water to the east, with the real sky, clouds, weather, boats, cars, people, the time of day, and the lit windows and street lights at night. The bathrooms have frosted glass (a soft milky blur of the same view) |
| Fallback views | If the live view cannot run (no room frame, no main camera), each window shows its own view baked from where it is on the facade, at 13:00, golden hour and 22:00. These are blended by the clock, with a slow ripple and glints on open water, drifting light in the sky and now and then a bird. The baked night views get the game's night grade |
| Natural light | By day, sunlit patches lie on the floor under the windows that face the sun (east in the morning, south at midday, west in the afternoon: warm and low early and late, white at midday). A soft daylight fills the great room, the studio, the vestibule and office, Grace's room and the upstairs front. At dusk the daylight fades and the pendants come up; at night there are no sun patches and the lamps carry the rooms |

## 5. Verification

| Check | Result |
|---|---|
| `-sidneyGraceHouseAudit` (`LocalToolData/GraceHouse/grace-run.ps1`) | **132/132 PASS, 0 runtime errors** on the final build (after the second round). Covers: <br>• the house on the data's pivot and yaw, facing Mount Baker Avenue, on the ground <br>• no storybook house and no buyable plot left on the lot, one mailbox <br>• the sea areas sampled every 2.5 m: 3,000+ samples, nothing solid above the sea, no moored boat <br>• the sea wall, the promenade still walkable, the Harbour Promenade place, the two map labels gone <br>• a walking route from Beacon Avenue to the gate <br>• the front door in (E prompt) and out, the terrace doors in and out <br>• a camera tour of every room, a walk through the ground floor and the upper floor with the player's own controller <br>• the stairs up and down, one seat of each kind, every look-at point <br>• Grace at 9 pm in her studio, and out again in the morning <br>• second round: one mailbox, furniture is solid (walking routes through every room and bathroom), the stairs' foot and head, the windows see-through (`12c`, `18b`), sun patches by day and none at night, the views' time of day <br>Screenshots: `LocalToolData/GraceHouseAudit/` |
| Online, `Tools/test_online_on_d.ps1 -Scenario grace` (host and visitor) | **host PASS, visitor PASS** (`LocalToolData/Online/test/grace-20261201-135546`, rerun after the second round). The host comes in by the front door and sits on the sofa, and sees the visitor come in by the terrace doors and sit. The visitor goes upstairs and back down, then sits in an armchair by the fire. Each sees the other's seat as busy, both are in the house at once, and both leave by the front door. One remote avatar each, no duplicates, no errors |
| Regressions (first-round build; the second round only changed the house) | Beacon Avenue audit (`beacon-run.ps1`) **50/50 PASS** (every store still on Beacon Avenue; Grace's House is a home, not a shop). Boat navigation audit (`test_boats.ps1`) **PASS**. House 3 audit (`house3-run.ps1`) **PASS**, including the two-lot pairs |
| Not run | A full town rebuild from scratch (`BuildScene`, §9.2). The change was applied on the saved scene, as for the venues and Houses 1–3. A rebuild produces the same through `SidneyTownBuilder.Build` (sea areas) and `SidneyPolish.Run` (the estate), but that path is untested. The taxi and car-call audits were not rerun; the `marina` place keeps its id and stand |
| Install (`InstallGraceHouse`) | OK and idempotent: on a second run nothing is cut (sea 0, lot 0) and the same wall and house are made. Scene backup before the work: `LocalToolData/GraceHouse/Sidney.unity.before` |
| Review pictures | `shots-before/` and `shots-after/` (`SidneyGraceHouseShots`, same cameras) |

## 6. Missing assets and differences from the design

1. **No 3D files were supplied.** The house, garage and garden are modelled from the concept images in the town's storybook kit. The interior is built in code; the town's furniture models (`furn_*`) and the café's armchairs and plants are reused. Concept props without a model are drawn as simple coloured solids: sewing machine, dress forms, fabric bolts, chalkboard, fireplace, kitchen, bathroom fittings.
2. **The water.** Concept 02 shows the garden running down to a seawall on the water with kayaks. On the town's site the back garden meets the neighbours' gardens. The water lies 19 m east of the house, beyond the promenade, so it shows in the east windows; the back windows look onto the garden, as they would in the real house. The garage and the house keep the concept's arrangement as seen from the street, so the studio is on the garage (west) side, as in plan 09.
3. **Size.** The house is 19.6 × 13.2 m and the garage 10.2 × 7.2 m, on a 35.5 m lot. The terrace is 4.6 m deep, and the porch is 7.2 m wide and 2.7 m deep. The upper floor covers the two-storey block (14.8 m); the east wing is one and a half storeys, as concept 02 shows.
4. **Interior heights.** The interior floors are rooms below the town, like every interior in the game, so the great room's vault (5.8 m) and the upper floor are not physically stacked. They sit side by side in one room, and the stairs work with E as in Houses 2 and 3.
5. **Room details.** Plan 09 draws the guest bathroom and the small bedroom on the front. The exterior concept shows the picture window there, so the small bedroom has the picture window, with a window seat under it.
6. **Doors.** Inner doorways are open, with no shut doors, so the house can be walked through (the vestibule's French doors stand open, as in 05). The garage doors and María's flat are not enterable (decision).
7. **Windows from outside.** The glass uses the town's shared window material (interior-mapped, glowing at night) like every kit house (B13).
8. **Removed planner object no longer present.** The two old buildings the screenshots mark had already been removed on 26 Nov; this ticket removed what they left on the lot.
9. **Pier Hotel.** It had been kept on purpose in the Beacon Avenue consolidation (ST-6). It was removed here as the screenshots ask, and ST-6 now says so.

## 7. Rule report (TOWN_RULES §9.1)

```
Rules: BLD-1..5, BLD-8 (+ "frontPad"), ARC-1 (hotel canopy), WIN-3, FEN-1/4/5 (own picket fence, old dividers cut), GATE-1/2, MBX-2/3, FUR-4,
       LOT-4, ST-6 (Pier Hotel note), WTR-1, new WTR-4 (open water is data), LGT (street lights placed again)
Root cause: RC1 (the hotel, the marina and the land were baked into the chunk meshes), RC7 (props removed in data)
Producers: new SidneySeaAreas.Apply (open water), new SidneyPolish.GraceHouse (estate) + InstallGraceHouse (saved scene);
           SidneyRebuild.PlanLots reads "frontPad"; marina passes skip open water (TownEnvironment.ValidateWalking,
           GeometryFix.RepairMarinaApproach / RepairMarinaOverwaterSheet / CapBreakwaterRoot)
Town-wide check: sea areas sampled (3,000+ points, 0 solid); 1 housing plot removed (R_-6065_14632), its neighbour re-paired
Idempotent: yes (second install: 0 triangles cut, same wall, same house)
Debt added: none (no coordinates in code; the outline, the lot and the pivot are data)
```

## 8. Files

**New**

| Kind | Files |
|---|---|
| Model | `Tools/art_scripts/art/grace_house.py`, `Assets/Sidney/Town/Cozy/cozy_grace_0.fbx` |
| Data plan | `Tools/art_scripts/town/plan_grace_house.py` |
| Editor | `Assets/Sidney/Editor/SidneyGraceHouse.cs`, `SidneyGraceHouseRooms.cs`, `SidneyGraceHouseViews.cs` (window views, sun patches), `SidneySeaAreas.cs`, `SidneyGraceHouseShots.cs`, `SidneyGraceHouseInspect.cs` |
| Shader | `Assets/Sidney/GraceHouse/Shaders/SidneyWindowView.shader` (live see-through view, frosted glass, baked fallback) |
| Runtime and tests | `Assets/Sidney/Scripts/Game/SidGraceHouse.cs`, `SidGraceHouseAudit.cs`, `Online/SidOnlineTestGrace.cs` |
| Generated | `Assets/Sidney/GraceHouse/` (`Views/`: each window's baked views and material; the sun-patch texture and material), `Assets/Sidney/Town/Generated/GraceHouse/` (rooms), `GraceHouseSite/` (lot cut), `SeaAreas/` (cut meshes, sea wall) |
| Report | this folder |

**Changed**

| Kind | Files |
|---|---|
| Data | `Assets/Sidney/Resources/sidney_layout.json`, `sidney_cozy.json` (the marina place's name and view), `sidney_buildings_meta.json` (`cozy_grace_0`) |
| Scene and generated | `Assets/Sidney/Scenes/Sidney.unity`, `SidneyNavMesh.asset`, `Resources/sidney_map.png`, `Town/Generated/BuildingsUpdate/*` (the hotel cut) |
| Regenerated by `InstallHouseTypes` | The Houses' room meshes under `Town/Generated/Housing/` |
| Editor | `SidneyPolish.cs` (calls `GraceHouse`), `SidneyTownBuilder.cs` (calls `SidneySeaAreas`), `SidneyRebuild.cs` (`"frontPad"`), `SidneyTownEnvironment.cs`, `SidneyGeometryFix.cs` (marina passes skip open water) |
| Runtime: the house | `SidNPC.cs` (`homeInside`, `Replan`; the `marina` spot on the promenade), `SidStore.cs` (`Kind.Residence`), `SidWorld.cs` (`SidKind.Visit`), `SidPhone.cs` (map pin) |
| Runtime: the marina's references | `SidTravel.cs`, `SidWindows.cs` (place and postcard text), `SidMenu.cs` (the title tour's marina shot now shows Grace's House) |
| Tests and tools | `SidBeaconAudit.cs`, `Online/SidOnlineTestBeacon.cs` (homes are not shops), `SidBoatNavigationAudit.cs` (no moored sailboats any more), `Online/SidOnlineTest.cs`, `Tools/test_online_on_d.ps1` (scenario `grace`), `make_buildings.py`, `TOWN_RULES.md` (§4 rows, ST-6, BLD-8 `frontPad`, WTR-4, §9.2) |
| Re-saved only | Café and bank materials, rewritten by the shared venue asset setup; line endings only, no content change |

## 9. How to run it again

```
python Tools/art_scripts/town/plan_grace_house.py -- .
"C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b --factory-startup -P Tools/art_scripts/art/make_buildings.py -- <repo root> cozy_grace
LocalToolData/GraceHouse/grace-run.ps1 -Install -Build      (InstallGraceHouse with -Graphics, PlayerOnly, the audit)
Tools/test_online_on_d.ps1 -Scenario grace
```
