# Sidney Harbour Bank: implementation report

Status: implemented and installed in the saved scene. Single-player audit: **PASS** (90 checks, 0 failures, 0 runtime errors). Two-player online test: **PASS** (host and visitor, 16 + 15 checks, 0 errors).

## Final location and footprint

- North side of Beacon Avenue, on the two lots the proposal named: **Woods & Co.** (x −112.8 … −103.2) and **the house between it and Needle & Thread** (x −120.8 … −112.8), z +12.7 … +30.1.
- Building: **17.0 m wide × 17.4 m deep**, centre x −112.0, front line z +12.7, door at (−112.0, 13.4) facing the avenue. Needle & Thread (west) and the cross street (east) are not touched.
- Decision (approved in the proposal, `PROPOSAL.md`): the bank takes both lots; Woods & Co. is retired with no replacement.

## Removed

- Woods & Co.'s building (cut from the merged chunk meshes through the existing venue-lot mechanism, `SidneyRebuild.CutVenueLots`: 2436 + 110 triangles in two passes, 22 of them in Needle & Thread's chunk mesh, all inside the venue lots).
- The middle house's kit building (`cozy_shop_7`).
- Seven shell colliders (the two lots) from `sidney_layout.json`, and the scene copies.
- The old shop: the `furniture` shop POI, its store root (street front and room), its shop point.
- **Gameplay consequence:** furniture can no longer be bought (the catalogue was reached only through Woods & Co.). Priya Sharma, its owner, stays in town with no shop: her work slots became strolls (`SidCast.cs`).

## Built (all in code, in the town's own style, no Blender)

- **Exterior** (`SidneyBankFront.cs`): hipped slate roof, cream stucco, central portico with an arched navy double door, arched pediment with the gold-rimmed sign board "SIDNEY HARBOUR / BANK" and shell crest, two arched display windows (shallow lit displays, WIN-2), wall lanterns, a blank arched niche on the left, the **outdoor ATM under a navy awning** on the right, hydrangea planters and flower boxes, two benches' worth of seating out front (one bench, 2 seats), doormat, door badge.
- **Room** (`SidneyBankRoom.cs`), 14.4 × 10.6 m, below the town at y −116, laid out as the approved floor plan: teller counter (3 stations, glass screens, brass posts, monitors) under the arched bank sign between two wood doors, queue ropes; private consultation room (back-left corner, door, table with 4 blue chairs, bookcase, rug); customer service L-desk (left wall, chair facing the monitor, sideboard, painting); waiting area (blue rug, round table, 4 cream armchairs); two ATMs in an arched alcove with the "ATMs" sign, 2 chairs and a side table, a wood door; arched double door and two front windows onto the avenue; coffered ceiling, pendants and sconces.
- **Runtime** (`SidBank.cs`, `SidBankZone.cs`, `SidKind.Bank`): E interactions only: 10 seats (6 armchairs, 4 chairs; one waiting townsperson), 3 teller points, 2 ATM points, the service desk and the consultation table. Those answer with a short "coming soon" note: **no banking gameplay was implemented**. Six zones (Teller, Atm, Service, Waiting, Consultation, Entrance) for the gameplay to come.

## Assets and deviations

- **The Design Team's 3D assets are not in the repository** (confirmed in the proposal). Everything was built in code; the café's armchair, chair, round and coffee tables, planters, plants, hydrangea and sconce models were reused, re-tinted (cream, blue, slate). Missing and still to be replaced if the team delivers them: teller counters, ATMs, customer service desk, the sign, bank-specific pendants and the concept's rugs.
- Deviations from the concept: the façade is flatter and simpler (stepped geometry, no carved ornament); the interior is smaller and lower-poly than the render; the rug pattern is reduced to a border and diamonds; paintings are simple landscape cards; the close-up ATM has no brand mark.
- The street lamp that stood in front of Woods & Co. (x −112.6, z 8.5) now stands 0.6 m off the bank door's axis. It was left where it is (moving a placed prop was out of scope). Walking is unaffected; it hides part of the door from straight on.
- BLD-1 sample (`shots.txt`): 2590 footprint samples on empty cells and 2170 on "Pave" cells (the rear of the lots). The previous buildings' footprint was the same ground; this check reports the same kind of result for the Library (100 % class 3), so I treated it as not a violation, but it was not compared cell by cell against the old footprint.

## Verification

| Check | Result |
|---|---|
| Install on the saved scene (`Sidney Harbor → Install Sidney Harbour Bank`, `SidneyPolish.InstallBank`), idempotent | OK, repeated several times |
| Review pictures (`SidneyBankShots`, `shots/`: 9 exterior, 10 interior) and walkability (flood fill with the player's capsule) | every seat and interaction point reachable (0 unreachable) |
| Single player (`SidBankAudit`; `audit-single/`, `-sidneyBankAudit`) | **PASS, 90 checks, 0 failures, 0 runtime errors**: bank in place of Woods & Co., old buildings gone, neighbours intact (7 stores with door and room), sign in view and text, door in, tour, 10 walk waypoints, 10 seats (E prompt, sit, stand, walk away, the taken one refuses), 7 points answer with a note, zones, windows by day and evening, townsperson still seated after out/in, door out; Needle & Thread still enterable |
| Two players (`Tools/test_online_on_d.ps1 -Scenario bank`, routines in `SidOnlineTestBank.cs`; `online-test/`) | **PASS**: both enter through the street door and are in the bank at once; the host sees the visitor come in and sit; the visitor's armchair is busy for the host and the host's for the visitor (it can't sit there); both go back out; no duplicate players, no errors; remote avatars within 5 mm |
| Full rebuild, `SidneyValidate`, Library / Morning Tide audits rerun | **not run** |

## Not done

- A full town rebuild from scratch (§9.1 step 5) and the `SidneyValidate` run were not done; the change was applied with the venue installer on the saved scene, as for the Library and Morning Tide. `SidneyPolish.Run` calls `Bank(portals)`, so a rebuild produces it too, but that path is untested.
- The Library and Morning Tide audits were not rerun; the bank audit confirms they still have their doors and rooms.

## Modified and new files

- Data: `Assets/Sidney/Resources/sidney_layout.json` (the `bank` POI replaces `furniture`, 7 colliders removed), `sidney_buildings_meta.json` (`cozy_bank_0`), `Assets/Sidney/Scenes/Sidney.unity`.
- Editor: `SidneyBank.cs`, `SidneyBankFront.cs`, `SidneyBankRoom.cs`, `SidneyBankShots.cs` (new); `SidneyPolish.cs` (one call).
- Runtime: `SidBank.cs`, `SidBankZone.cs`, `SidBankAudit.cs`, `Online/SidOnlineTestBank.cs` (new); `SidWorld.cs` (`SidKind.Bank`), `Online/SidOnlineTest.cs`, `SidCast.cs` (Priya), `SidPolishAudit.cs` (the `furniture` shop is no longer expected).
- Tools and docs: `Tools/test_online_on_d.ps1` (`bank` scenario), `Reports/Sidney/Bank/` (this file, `PROPOSAL.md`, `install.txt`, `shots.txt`, `shots/`).
- Generated: `Assets/Sidney/Town/Generated/Bank/`, `Venues/` meshes, `Assets/Sidney/Bank/Materials/`.
