# The Stitchery: implementation report

Status: implemented and installed in the saved scene. Single-player audit **PASS** (70 checks, 0 failures, 0 runtime errors). Two-player test **PASS** (host 16 + visitor 15 checks, 0 errors). Placement and footprint were confirmed before building (`PROPOSAL.md`).

## Confirmed location and footprint

- South side of Beacon Avenue, **Coastal Threads' own lot**: x −39.8 … −31.5, z −30.5 … −12.7 (8.3 × 17.8 m), front line z −12.6, door on the lot's axis (x −35.65) facing the avenue (yaw 180, as before). No second lot, no neighbouring building touched: Seaside Florist (west) and the roundabout pavement (east) stay.
- Building: **8.1 m wide × 17.4 m deep**, a cottage with a gable roof 7.1 m at the ridge. BLD-1 sample (`shots.txt`): 2240 footprint samples, **all on empty cells** (no road, kerb or pavement). The porch is recessed inside the footprint, so no step, post or rail is on the pavement; only the roof eaves (≥ 3.3 m up) and the awnings (bottom edge 2.75 m) go past the front line.

## Removed

- Coastal Threads' building (cut from the merged chunk meshes through the venue-lot mechanism; its roof and fascia overhang is cut by the data-driven `eaveCut` — see "Code change in shared logic"), six colliders (its walls, lintel and front pieces and one of the two identical colliders on the line shared with Seaside Florist; Florist's own copy stays), the old store root (street front and room) and its shop point.
- **Gameplay consequence:** none of the wardrobe (look/character selector) is lost: it still opens from the cottage dresser and the phone ("Change look"); Coastal Threads was a third door to it. Grace Mitchell, its owner, stays in town with no shop (her work slots became strolls, `SidCast.cs`).

## Built (all in code, in the town's style, no Blender)

- **Exterior** (`SidneyStitcheryFront.cs`): sage siding, cream shingle gable with white barge boards and a small window, steep slate roof, covered porch (recessed) with white posts, brackets and railings, two striped maroon and cream awnings over display windows (shallow lit displays: a mannequin with scarf, yarn and folded fabrics on the left; thread-spool shelves, hoop and fabric rolls on the right), a maroon double door with six panes a leaf, lanterns, flower boxes, topiary pots, the gable sign "The Stitchery" (maroon plaque, hoop emblem, laurel) lit after dark, a bench with a plaid cushion (2 seats), a chalkboard A-frame with a spool, the doormat and the door badge.
- **Room** (`SidneyStitcheryRoom.cs`), 13.6 × 9.6 m, below the town at y −128, as the approved plan: the checkout counter in an arched alcove (shelves, hoop, sign) with tall shelves either side; the **thread wall** (a rainbow of spools over sage drawers); the **hoop and pattern display** with a grid of embroidery hoops; the **fabric shelves** (a rack of standing bolts and a unit of folded fabrics); the **workshop** (table with cutting mat, scissors and thread, four chairs on a lavender rug, an easel); two **central display tables** on a lavender rug with a loop of aisles (hydrangeas, hoop, yarn baskets, buttons jars, pin cushion, pattern cards); front display platforms under the street windows; maroon banners with a spool and scissors; coffered ceiling, dome pendants and sconces.
- **Runtime** (`SidStitchery.cs`, `SidStitcheryZone.cs`, `SidKind.Stitchery`): E interactions only. 4 workshop chairs (one with a waiting townsperson) sit the player; the thread wall, fabric shelves, hoop display, display tables, checkout and workshop table answer with a short "coming soon" note. **No shopping or embroidery gameplay was implemented.** Seven zones (Checkout, Threads, Fabrics, Hoops, Display, Workshop, Entrance) are ready for it.

## Code change in shared logic

`SidneyRebuild.CutVenueLots` now honours two optional fields on a venue's shop POI: `eaveCut` and `eaveMinY`. A triangle of the old building that lies wholly in the air above `eaveMinY`, inside the lot widened by `eaveCut`, **and whose centre is inside the lot** is cut with it. The Stitchery's POI uses `eaveCut 0.01`, `eaveMinY 3.9` to remove the old roof and fascia that overhung into Seaside Florist's air; a neighbour's own trim (centre outside the lot) is never touched. Existing venues (café, library, bank) have neither field, so their cut is unchanged. Without it, the west slope of the old roof stayed floating above the new building.

## Assets and deviations

- **The Design Team's 3D assets are not in the repository** (searched `ArtSource/`, `Assets/`, git). Everything is drawn in code; the café's chair, table, plant, hydrangea and sconce models are reused (chairs re-tinted lavender). Missing and still to replace if the team delivers them: thread display and spools, hoops and hoop display, fabric rolls and shelves, checkout counter, display tables, the sign, banners, mannequin, pendants.
- Deviations: the concept's wider cottage is compressed to 8.1 m (the lot); the porch is shallower (1.5 m, recessed) than the concept's; roof and walls are simpler, stepped geometry; thread, fabric and merchandise are simple coloured solids (hundreds of boxes and cylinders, no textures or embroidery detail); no lace curtain or hanging flower baskets; the street lamp in the concept is not added (a town lamp already stands 3.9 m east of the door, on the pavement).
- A plain, tall cream wall of Seaside Florist (its east side, hidden until now by the old building) shows above the new roof.

## Verification

| Check | Result |
|---|---|
| Install on the saved scene (`Sidney Harbor → Install The Stitchery`, `SidneyPolish.InstallStitchery`), idempotent | OK, repeated several times |
| Review pictures (`SidneyStitcheryShots`, `shots/`: 8 exterior, 10 interior) and walkability (flood fill with the player's capsule) | every seat and interaction point reachable (0 unreachable) |
| Single player (`SidStitcheryAudit`, `-sidneyStitcheryAudit`; `audit-single/`) | **PASS, 70 checks, 0 failures, 0 errors**: shop in place of Coastal Threads, old building gone, 9 neighbouring stores intact, sign in view and text, chalkboard and bench, door in (E prompt), tour, 8 walk waypoints, 4 workshop chairs (E prompt, sit, stand, walk away; the taken one refuses), 6 points answer with a note, 7 zones, windows by day and evening, townsperson still seated after out/in, door out, Seaside Florist still enterable |
| Two players (`Tools/test_online_on_d.ps1 -Scenario stitchery`; `online-test/`) | **PASS**: both enter through the street door and are in the shop at once; the host sees the visitor come in and sit; each one's chair is busy for the other; both go out; no duplicate players, no errors |
| Full rebuild, `SidneyValidate`, Library / Morning Tide / Bank audits rerun | **not run** |

## Not done

- A full town rebuild from scratch (§9.1 step 5) and `SidneyValidate`: the change was applied with the venue installer on the saved scene, as for the Library, Morning Tide and the Bank. `SidneyPolish.Run` calls `Stitchery(portals)`, so a rebuild produces it too, but that path is untested.
- The Library, Morning Tide and Bank audits were not rerun (the Stitchery audit checks that their doors and rooms exist).

## Modified and new files

- Data: `Assets/Sidney/Resources/sidney_layout.json` (the `stitchery` POI replaces `wardrobe`, six colliders removed), `sidney_buildings_meta.json` (`cozy_stitchery_0`), `Assets/Sidney/Scenes/Sidney.unity`.
- Editor: `SidneyStitchery.cs`, `SidneyStitcheryFront.cs`, `SidneyStitcheryRoom.cs`, `SidneyStitcheryShots.cs` (new); `SidneyPolish.cs` (one call), `SidneyRebuild.cs` (`eaveCut` / `eaveMinY` for venue lots).
- Runtime: `SidStitchery.cs`, `SidStitcheryZone.cs`, `SidStitcheryAudit.cs`, `Online/SidOnlineTestStitchery.cs` (new); `SidWorld.cs` (`SidKind.Stitchery`), `Online/SidOnlineTest.cs`, `SidCast.cs` (Grace), `SidPolishAudit.cs` (the `wardrobe` shop is no longer expected).
- Tools and docs: `Tools/test_online_on_d.ps1` (`stitchery` scenario), `Reports/Sidney/Stitchery/` (this file, `PROPOSAL.md`, `install.txt`, `shots.txt`, `shots/`, `audit-single/`, `online-test/`).
- Generated: `Assets/Sidney/Town/Generated/Stitchery/`, `Venues/` meshes, `Assets/Sidney/Bank/Materials/M_StitcheryUpholsteryLavender.mat`.

## Layout revision (interior)

After in-game review: the central rug with its two display tables moved 1.2 m toward the checkout (rug db 3.3–7.3), the checkout counter with its props, pendant and zone moved 0.5 m toward the back wall, and the folded-fabric unit moved 0.8 m away from the fabric rack (gap now about 1.1 m) and lowered from 1.55 m to 0.9 m, the height of the display tables. Reinstalled, rebuilt, single-player audit re-run: PASS, 0 failures, 0 errors (waypoint at the centre aisle adjusted to the new table position).
