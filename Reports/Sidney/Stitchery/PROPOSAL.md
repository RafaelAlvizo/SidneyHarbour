# The Stitchery: placement proposal and confirmed footprint

Status: confirmed from the data; implementation follows the same method as the Library and the Bank. Nothing beyond Coastal Threads' own lot is touched.

Rules checked: `Docs/TOWN_RULES.md` §0, §4, §5.2 (BLD), §5.10 (WIN), §6, §9.1. Precedents: `Reports/Sidney/Library/` and `Reports/Sidney/Bank/`.

## 1. Confirmed location (from `sidney_layout.json`)

| | |
|---|---|
| Shop POI | `wardrobe`, label "Coastal Threads", door (−37.72, 0.15, −13.4), inside (−35.65, 0.15, −21.5), size 7.7 × 17.4, yaw 180 |
| Side of the avenue | Beacon Avenue, **south side** (the door faces +z, towards the avenue), same row as the Library, Morning Tide and Seaside Florist |
| Lot | x −39.8 … −31.5 (8.3 m), z −30.5 … −12.7 (17.8 m); centre (−35.65, −21.6); front line z −12.7 |
| West neighbour | Seaside Florist (x −51.8 … −39.8). Its east wall and Coastal Threads' west wall are the **same line** (x −39.8, two identical colliders in the data) |
| East neighbour | none: the lot's east wall (x −31.5) borders the pavement of the roundabout side; a street lamp stands at (−31.7, −8.5) on the pavement |
| Props on the frontage | two a-boards (−36.7, −11.1) and (−47.5, −11.1) (the first is Coastal Threads', the second Seaside Florist's), the lamp above |

## 2. Does the approved design fit?

**Yes, in the one lot. No second lot and no neighbouring building is needed.**

- The room is an underground pocket (as every venue room), so the floor plan (about 13.6 × 9.6 m) is not limited by the lot.
- The façade (a cottage with a covered porch, two striped awnings, a gable with the sign) is rebuilt at **8.1 m** wide to leave 0.1 m on each side. The concept's porch would project onto the pavement; here the porch is **recessed inside the footprint** (1.5 m deep) so no step, post or rail touches pavement cells (BLD-1). Only the sign, the porch roof and the awnings (bottom edge ≥ 2.6 m) and the roof's eave overhang (≥ 3.3 m) go past the front line.
- Orientation and entrance are preserved: the double door is on the lot's axis and faces the avenue.

## 3. Removals and data changes (before implementation)

- The Coastal Threads building (cut from the merged chunk meshes through the venue-lot mechanism, `SidneyRebuild.CutVenueLots`; the lot is widened a little behind and to the east so the roof and eaves go with it; the west edge stays on the shared wall line so Seaside Florist is untouched).
- Five colliders of the lot and the east wall (x −31.5); one of the two identical colliders on the shared line x −39.8 (the other is Seaside Florist's and stays).
- The `wardrobe` shop POI becomes a `stitchery` POI with `"venue": "cozy_stitchery_0"`; the old store root (street front and room), its shop point and a-board are removed from the saved scene.

## 4. What depends on Coastal Threads, and what happens to it

- **The wardrobe (look/character selector) stays.** It opens from the cottage dresser and from the phone ("Change look"); Coastal Threads was only a third door to it. Nothing is lost.
- Grace Mitchell (the owner, `SidCast.cs`) keeps living in town; her work slots become strolls and her shop link is cleared, as was done for Priya.
- `SidPolishAudit.cs` no longer expects the `wardrobe` shop.
- Needle & Thread (west of Seaside Florist, `supplies`) is also a sewing shop; The Stitchery is a second, embroidery-focused one. Not changed.

## 5. Assets

The Design Team's 3D assets are **not in the repository** (searched `ArtSource/`, `Assets/`, the git index): only the four concept images came with the request. Everything is drawn in code in the town's style, reusing the café's armchair/chair/table/plant/planter/hydrangea/sconce models. Missing assets and deviations are listed in `README.md`.

## 6. Planned work

Data (`sidney_layout.json`, `sidney_buildings_meta.json`), producer `SidneyStitchery*.cs` (called from `SidneyPolish.Run`), runtime `SidStitchery.cs` / `SidStitcheryZone.cs` (`SidKind.Stitchery`): browse and sit prompts and zones only, **no shopping or embroidery gameplay**; `SidStitcheryAudit.cs` (single player) and `SidOnlineTestStitchery.cs` + `-Scenario stitchery` (two players); report in `README.md`.
