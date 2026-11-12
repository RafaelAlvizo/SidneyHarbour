# Sidney Library: placement proposal (not yet implemented)

Status: **waiting for approval.** No town data, scene or script has been changed. This file is the only thing written.

Rules checked first: `Docs/TOWN_RULES.md` §0, §4, §5.2 (BLD), §5.10 (WIN), §6, §9.1 and `Docs/TOWN_PLANNER.md` ("Implementing a proposal"). Precedent: `Reports/Sidney/CoffeeShop/README.md` (Morning Tide took Beacon Bakery's lot).

## 1. What was confirmed

Morning Tide Coffee House (`sidney_layout.json` shop POI `cafe`, venue kit `cozy_cafe_0`):
- Beacon Avenue, **south side**, centre x −119.8, z −28.3, yaw 180 (door faces +z, to the street).
- Front line z −12.55. Kit 12.5 × 17.6 m. Venue lot x −126.05 … −113.55, z −30.5 … −12.5.
- Interior room is built underground at y −92, so a room's size is not limited by its lot.

Everything on that row (south side of Beacon Avenue, z −30.5 … −12.5), west to east:

| x range | What | Source |
|---|---|---|
| −156.8 … −147.8 | Sidney Booktown (`books` shop POI, already a bookshop) | layout POI + colliders |
| −147.8 … −125.8 | Apartment block, 22 × 24 m, 14 m tall | collider (−136.8, −24.5) |
| −126.05 … −113.55 | **Morning Tide** | venue lot |
| **−113.8 … −103.2** | **Corner building, 10.6 × 18 m, 7.5 m tall. No shop POI, no interior** | collider (−108.5, 3.9, −21.5) |
| −103.2 … −86.8 | Cross street at x −95 (graph edge −95,−80 → −95,0) | `sidney_cozy.json` traffic |
| −86.8 … −77.8 | Market | layout POI + colliders |

## 2. Proposed location

**Replace the corner building directly east of Morning Tide.**

- Lot: x −113.8 … −103.2 (10.6 m), z −30.5 … −12.5 (18 m). Centre (−108.5, −21.5). Yaw 180, front at z −12.55, the same line as Morning Tide.
- It touches Morning Tide's east wall (flush, as ARC-3 wants) and the x −95 cross street's pavement on its other side. Nothing else needs to move.
- Why this one and not the apartment block: the apartment block is 22 × 24 m and 4 floors, and may hold homes or "rooms behind doors". Removing it is a much bigger change. The corner building has no POI and no interior, so only its looks go.
- Same method as Morning Tide and the Restaurant: give the lot to a venue. Concretely, add `"venue": "cozy_library_0"` to a new `library` shop POI and drop that lot's solid colliders from the layout data. `SidneyRebuild.VenueLots` and `CutVenueLots` then cut the old building out of the chunk meshes, with no triangle edits by coordinates (§6.2).

## 3. Things that need your answer

1. **Is the corner building OK to replace?** It sits on protected Beacon Avenue (§6.8). The Morning Tide work did the same, and this request does ask for it. Please confirm.
2. **Footprint vs. the concept art.** The exterior concept is a wide single-storey building (about 2:1 or wider, with a central arched frontispiece and two arched-window wings). The lot is 10.6 m wide. Options:
   - **A (recommended).** Build the façade to the lot: 10.6 × 18 m, compressed. One arched window each side of a central portico, with the sign, striped awning, lanterns, hydrangea pots and chalkboard kept. The interior is an underground room as large as the floor plan needs (about 16 × 11 m). This is a design deviation and will be documented.
   - **B.** Also take over the apartment block for a full-width building. This is a large, riskier change.
3. **The 3D assets don't exist in the repo.** I searched `ArtSource/`, `Assets/` and the git branches. Only the three concept images (exterior, interior, floor plan) came with the request, and those are chat attachments, not files in the repo. The Library's own models (shelves, reception desk, tables, armchairs, sign) were not delivered. Without them I would build everything the way the café did: in code or Blender, in the kit style, reusing `furn_bookshelf.fbx` and `cozy_bookcase.fbx`. Is that OK, or can the Design Team's files be added first (for example to `ArtSource/Library/`)?
4. **Sidney Booktown** (`books`, 8 m west, other side of the apartment block) is already a bookshop. Not affected, but you may want the two to read as different things (public library vs. shop).

## 4. Planned work, once approved

| Step | Files (new or edited) |
|---|---|
| Data | `Assets/Sidney/Resources/sidney_layout.json` (new `library` POI, remove the corner building's colliders), `sidney_buildings_meta.json` (kit `cozy_library_0`), `sidney_cozy.json` only if needed (nearby props or a parked car in front of the venue, per the Morning Tide precedent) |
| Building kit | `Tools/art_scripts/art/make_buildings.py` (`library_house`) → `Assets/Sidney/Town/Cozy/cozy_library_0.fbx` |
| Room and furniture | `Tools/art_scripts/art/make_library_furniture.py` → `Assets/Sidney/Library/Models/*.fbx` |
| Producer | new `Assets/Sidney/Editor/SidneyLibrary.cs` (one producer, called from `SidneyPolish.Run` like `SidneyPolish.Cafe`) |
| Runtime | new `Assets/Sidney/Scripts/Game/SidLibrary.cs` and `SidLibraryZone.cs`: sit/look prompts and zones only (reception, shelves, reading tables, lounge, entrance) for future activities. No borrowing or other unapproved gameplay |
| Docs | `Reports/Sidney/Library/README.md` (final report), this file, and `Docs/TOWN_RULES.md` if a quirk turns up |

Verification, per TOWN_RULES §9.1/§9.2: full rebuild, `SidneyValidate`, a library audit like `cafe-run.ps1` (enter, walk every aisle, sit, exit), the two-player online test, and Morning Tide's audit rerun so it is shown intact. The build needs Unity closed and takes several minutes. Report in the §9.1 template.
