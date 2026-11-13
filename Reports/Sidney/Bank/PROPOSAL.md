# Sidney Harbour Bank: placement proposal (not yet implemented)

Status: **waiting for approval.** No town data, scene or script has been changed. This file is the only thing written.

Rules checked: `Docs/TOWN_RULES.md` §0, §5.2 (BLD), §5.10 (WIN), §6 (forbidden actions), §9.1. Precedent: `Reports/Sidney/Library/PROPOSAL.md` and `README.md` (the Library took the corner building by the same method: a venue kit, an underground interior room, a runtime zone script).

## 1. What was confirmed (from `sidney_layout.json`)

North side of the avenue, row at z +12.7 … +30.5, west to east:

| x range | What | Source |
|---|---|---|
| −130.8 … −120.8 | Needle & Thread (`supplies` shop POI, 9.4 × 17.4) | POI + colliders |
| **−120.8 … −112.8** | **The "middle house": 8.0 m wide, 18 m deep, 7.5 m tall. Solid collider only: no shop POI, no interior** | collider (−116.8, 3.9, 21.5) |
| **−112.8 … −103.2** | **Woods & Co.** (`furniture` shop POI, 9.0 × 17.4, door at (−110.11, 13.4), yaw 360) | POI + colliders |

Both buildings face the avenue; their fronts are on the same line (z +12.7).

## 2. Does the approved Bank fit in the Woods & Co. space alone?

**Yes, with a compressed façade. The middle house is not needed.**

- **Interior.** The floor plan is wider than deep (about 1.28:1). Interiors are underground rooms (the Library's is 16 × 10 m at y −104), so the interior is not limited by the lot. The plan fits entirely: customer service desk, waiting area with rug, ropes and teller counters, private consultation room, two ATMs, entrance mat.
- **Exterior.** The concept façade is a wide single-storey building with a central arched frontispiece, an arched window each side and an ATM in the right wing. The Woods & Co. lot is 9.6 m wide (collider box x −112.8 … −103.2). A central portico of about 3.6 m plus two wings of about 3 m each fits. The Library did the same on a 10.2 m lot.
- **Design deviation (to be documented in the report):** the façade is narrower than the concept and the real exterior is 9.6 × 18 m; the building is 7.5 m tall to match its neighbours.

## 3. Proposed footprint

Option A (recommended): **Woods & Co. lot only.**
- Lot: x −112.8 … −103.2 (9.6 m), z +12.7 … +30.5 (18 m). Centre (−108.0, +21.5). Yaw 360 (door faces the avenue). Front line z +12.7, the same as its neighbours.
- Same method as the Library: add `"venue": "cozy_bank_0"` to a `bank` shop POI, drop the Woods lot's solid colliders from the layout data, and let `SidneyRebuild.VenueLots` / `CutVenueLots` cut the old building from the chunk meshes (no triangle edits by coordinates, §6.2).
- Removed: the Woods & Co. building and its shop POI `furniture`. The middle house and Needle & Thread are not touched.

Option B: Woods & Co. + the middle house (17.6 m wide). **Not recommended**: it removes a second building for a concept façade that is already adequate in 9.6 m. If chosen, the footprint above becomes x −120.8 … −103.2 and the middle house's collider is removed.

## 4. Things that need your answer

1. **Woods & Co. is the game's only furniture shop. Removing it breaks the home-decoration purchase loop unless the shop is moved.** What depends on it: shop `furniture` in `sidney_layout.json`; the owner Priya Sharma (`SidCast.cs`, `characters.json`, `shop = "furniture"`); the catalogue (`SidData.cs`, `case "furniture"`), the buy window (`SidWindows.cs`, which delivers furniture to the home), the friend price (`SidDecor.cs`, `SidDecorUI.cs`), the window title and `SidPolishAudit.cs`, which expects the `furniture` shop to exist, plus the Woods interior in `SidneyInteriorPolish.cs` / `SidneyGameBuilder.cs`. Options:
   - **1 (recommended).** Move Woods & Co. to the middle-house lot (8 m wide, no interior today) as a new venue. This keeps furniture buying and uses the lot you pointed out. It is a second building to build and is extra scope.
   - **2.** Keep the furniture catalogue reachable somewhere else for now (for example from another shop) and re-home the shop later.
   - **3.** Retire Woods & Co. outright and accept that furniture can't be bought until a new shop exists.
2. **Protected frontage.** These two rows sit on the avenue. §6.8 forbids changing the protected avenue facades "unless asked". This request asks for it, but please confirm for this lot. I did not verify whether Woods & Co. is one of the 52 tracked transforms.
3. **The Design Team's 3D assets are not in the repo.** I searched the repo and `CODE2`: nothing for bank, ATM, teller, counter or customer service. Only the concept images (exterior, interior, floor plan, five close-ups) came with the request. Without the files I would build everything as the Library did: kit-style models made in code, reusing the café's armchairs, round table, plants and sconces. Is that OK, or can the files be added first (for example to `ArtSource/Bank/`)?

## 5. Planned work, once approved

| Step | Files (new or edited) |
|---|---|
| Data | `Assets/Sidney/Resources/sidney_layout.json` (new `bank` POI with a venue, removal of the Woods lot's colliders; the `furniture` POI follows your answer to 4.1), `sidney_buildings_meta.json` (kit `cozy_bank_0`) |
| Producer | new `Assets/Sidney/Editor/SidneyBank*.cs` (installer, façade, room, furniture), called like `SidneyLibrary` |
| Runtime | new `SidBank.cs`, `SidBankZone.cs`: sit/look prompts and zones only (teller, ATMs, customer service, waiting, consultation, entrance). **No banking gameplay**, as the request says |
| Audit | `SidBankAudit.cs`: enter, walk the aisles, sit, use every point, exit; online test for two players |
| Docs | `Reports/Sidney/Bank/README.md` (final report in the §9.1 template, with missing assets, deviations and modified files) |

Verification (§9.1/§9.2): full rebuild, `SidneyValidate`, the bank audit, the two-player online test, and the Library and Morning Tide audits rerun to show them intact.
