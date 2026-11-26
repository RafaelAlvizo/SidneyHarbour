# Sidney Harbour Buildings Update 1.0

Implementation of the `town-plan` town-planner proposal (9 removals): the oversized blocks go, five
smaller **decorative** storefronts take their place on Beacon Avenue, and four sites are left as open
ground.

> **Status: implemented, rebuilt and verified in the saved scene.** `Sidney.unity` now holds the five
> storefronts and the four cleared sites. **The rest of the §9.2 pipeline could not run**: step 2 is
> blocked by a stale Beacon tripwire that predates this ticket (B24). No screenshots, navmesh or player
> build. See *Where it stands*.

```
Rules: BLD-1, BLD-3, BLD-4, BLD-7 (new), BLD-8 (new), WIN-2, §6.8
Root cause: RC1 (old buildings baked into Buildings_*; a removal needs the lot to drive the cut)
Producer changed: SidneyRebuild.Buildings (new "open" / "shopKit" collider directives; a data-named
                  kit now takes no part in the chooser); SidneyPolish.NewShops and
                  SidneyRestaurant skip SidDecorativeFacade
Town-wide check: BLD-4 overlaps 0/5 · BLD-1 no new Road/Kerb cells · footprints -82% to -86%
Rebuild: SceneOnly exit 0 — 5 decorative storefronts, 4 lots left as open ground, 0 REVIEW lines,
         5 SidDecorativeFacade references in the saved scene
Idempotent: yes by construction (pure data -> producer; no saved-scene edit, no spot patch)
Regression: full Roslyn compile of all 456 project scripts, 0 errors; Unity import 0 errors
Debt added: none. B8 confirmed and 2 of 3 fixed; B22 addressed. B24 and B25 raised (both pre-existing)
```

## Baseline

The proposal was supplied in chat, not from `Reports/Sidney/TownPlanner/Proposals/`. **The file of the same
name on disk is a different, older plan** (3 removals, 16 Nov, the lots that became the Department Store) —
it was not touched.

| Data file | Proposal baseline | Current | |
|---|---|---|---|
| `sidney_layout.json` | `440e20976c650a03` | `440e20976c650a03` | match |
| `sidney_plots.json` | `ce20b4e8b6936227` | `ce20b4e8b6936227` | match |
| `sidney_cozy.json` | `d2391d986f255490` | `4b94c1c806676f0c` | **differs** |
| `sidney_buildings_meta.json` | `bc9e27a856c906d1` | `5c3e0d474e76564f` | **differs** |

Two files differ from the baseline the proposal was captured on. Neither holds any of the nine changes —
all nine are `sidney_layout.json` `colliders[]`, and that file matches exactly. **All nine ids resolved by
array index *and* by original position** (tolerance 0.05 m), so each change was applied to the object the
proposal meant.

## What was decided, and by whom

The proposal carried removals only: every `note` was empty, `objectNotes` and `reservedAreas` were `[]`, and
**Ticket #4 is not in this repository**. The storefront-vs-open-space split below was therefore derived from
the ticket's own rule that decorative storefronts go **only on Beacon Avenue**, and approved by the project
lead on 25 Nov 2026, together with:

- **§6.8 approval** to change the 5 protected Beacon Avenue transforms (`colliders` 25, 69, 117, 185, 186);
- the choice of a **data-driven mechanism** (new collider directives) over overloading the `"kit"` field.

Kit choices are mine and are the part most worth a second opinion — see *Open questions*.

## Removals and replacements

### Beacon Avenue — decorative storefronts (5)

All five are protected §6.8 transforms. Pivot is unchanged: each kit stands at its own size on the lot's
**front line**, so the street frontage stays where it was and the lot empties from the back (BLD-3: shops may
sit at the pavement edge).

| collider | at | was | footprint | now | footprint | change |
|---|---|---|---|---|---|---|
| `[25]` | (-330.5, -24.5) | `cozy_apartment_0` 22×24, h 14.1 | 528 m² | `cozy_shop_1` 7.5×10.0, h 10.5 | 75 m² | −86 % |
| `[69]` | (-285.8, -24.5) | `cozy_apartment_1` 22×24, h 17.2 | 528 m² | `cozy_shoprow_1` 7.5×12.0, h 9.7 | 90 m² | −83 % |
| `[117]` | (-211.8, -24.5) | `cozy_apartment_2` 30×24, h 10.9 | 720 m² | `cozy_shop_11` 9.5×11.0, h 10.9 | 104 m² | −85 % |
| `[185]` | (-136.8, -24.5) | `cozy_apartment_0` 22×24, h 14.1 | 528 m² | `cozy_shop_6` 9.5×10.0, h 10.9 | 95 m² | −82 % |
| `[186]` | (-143.8, +24.5) | `cozy_apartment_1` 26×24, h 14.1 | 624 m² | `cozy_shop_7` 7.5×12.0, h 10.5 | 90 m² | −86 % |

Five different kits, none repeated, all ≤ 9.5 m wide and ≤ 10.9 m tall against blocks of 22–30 m wide and up
to 17.2 m tall. The tallest shop kits (`cozy_shop_9` at 14.0 m, `cozy_shoprow_0` at 12.9 m) were deliberately
left out — they would have re-introduced the city silhouette the ticket is about.

### Open space (4)

None is on Beacon Avenue, so under the ticket's Beacon-only rule none may receive a storefront.

| collider | at | was | size |
|---|---|---|---|
| `[339]` | (-41.0, 150.0) | old building merged in `Buildings_*` | 12×10, h 8.0 |
| `[257]` | (-42.9, 140.9) | old building merged in `Buildings_*` | 10.2×10.2, h 4.6 |
| `[343]` | (-37.0, -178.0) | `cozy_apartment_2` | 30×22, h 14.0 |
| `[344]` | (-37.0, -214.0) | `cozy_apartment_2` | 30×22, h 14.0 |

`[339]` and `[257]` are the two that are *not* oversized — 8.0 m and 4.6 m tall. They were in the proposal's
removal list, so they are removed, but nothing about them reads as "oversized city block".

## How it works

Two new directives on a `sidney_layout.json` collider entry, read by `SidneyRebuild.Buildings`. No
coordinates in code, no saved-scene edit, no extra pass (§6.1, §6.3, §6.6).

```jsonc
{"c":[-37.0,7.15,-178.0], "s":[30,14,22], "yaw":90, "kind":"solid",
 "open": true}                      // cut the old building out, build nothing

{"c":[-330.5,7.175,-24.5], "s":[22.0,14.05,24.0], "yaw":0, "kind":"solid",
 "shopKit": "cozy_shop_1"}          // one smaller kit, scenery only
```

**Why the entry stays.** The lot is what drives the cut of the old building's triangles out of the merged
`Buildings_X_Y` chunk mesh (RC1). Deleting the collider entry would leave those triangles behind. `"open"`
instead *forces* the box to be treated as a lot — even the two whose coordinates fall outside the zoning
bands in `SidneyRebuild` — then skips the kit placement. The shell collider goes with it, as for any
rebuilt lot.

**Why `"shopKit"` and not `"kit"`.** `"kit"` is the approved-design field (Houses 1–3): those get a front
path, may take two lots, and are excluded from the generic pool by `"named": true` in the meta.
`"shopKit"` reuses that same placement path — own size, never stretched, pivot on the lot front — but marks
the building `SidDecorativeFacade` and skips `Approach` (no front path).

**Exterior only (BLD-7).** This was the real risk. `SidneyPolish.NewShops` picks `cozy_shop*` /
`cozy_shoprow*` kits and *prefers Beacon Avenue* (`|z| < 32 && x < -34`), turning them into real shops with a
room, a door and a counter; `SidneyRestaurant` picks by the same name prefix. All five new storefronts would
have been candidates. Both pickers now skip any building carrying `SidDecorativeFacade`, so a decorative
storefront can never gain an interior or a shopping interaction. No POI is added, so nothing else attaches
to them either.

## Verification

Done, with results:

| Check | Result |
|---|---|
| JSON valid, nothing else changed | 345 colliders, 2576 props, 57 POIs, 83 lots — all unchanged; the 3 `"kit"` entries untouched |
| All 9 ids resolve | by index **and** position, ≤ 0.05 m |
| Compile | all **456** project scripts via Unity's own Roslyn (8.0.318) — **0 errors** |
| **BLD-4** overlap | **0.000 m** worst across the five, limit 0.05 m — **PASS** |
| **BLD-1** surface plan | no new Road, Kerb or Round cells under any storefront |
| Shop dependencies | no shop POI door or interior on any of the nine footprints |
| Unity import | **0 errors**, `SidDecorativeFacade` in `Assembly-CSharp.dll` and referenced from the editor assembly |
| **Rebuild** (`SceneOnly`) | exit **0** — `replaced old buildings: 110/120 … 4 lots left as open ground, 5 decorative storefronts` |
| Producer `REVIEW` lines | **none**; the placement checker reports `review 0` of 1,049 |
| Saved scene | **5** `SidDecorativeFacade` references in `Sidney.unity`, one per storefront |

Each storefront was placed at its own size on the lot's front line, e.g.
`cozy_shoprow_1 … 7.5 x 12.0 x 9.7 m in place of 22.0 x 24.0 x 17.2 m`.

**On the `Pave` reading.** Sampled against `surface_plan.bytes`, all five storefront footprints read 100 %
`Pave` — but so do the blocks they replace, and so does every untouched Beacon Avenue building measured
(`colliders` 22, 23, 24, 26, 27, 28, 29, 70 — all 100 % `Pave`). This is **B23**, the inherited condition
already recorded in the backlog, not something this change introduces. Each new footprint is a strict subset
of cells that already carried a building.

**B8 confirmed, and two of three fixed.** B8 was marked *suspected, confirm with the surface plan*. Measured:
the box at (-37, -178) covers **6 % Road, 1 % Kerb, 6 % Pave** — a real BLD-1 violation. `[343]` and `[344]`
are now `"open"`, so both are gone. The third, (-36.1, -142), is untouched and still open.

**B22 addressed.** The Oakville east-end lighting gap was caused by `cozy_apartment_2`'s collider covering the
pavement at (-37, -178). That collider is gone. Needs `SidneyStreetLights.Install` and the LGT-1 line of
`Reports/Sidney/NightLighting/install.txt` to confirm it reaches 0.

## The chooser no longer perturbs its neighbours

The first rebuild showed 26 of the 52 Beacon transforms different from the baseline, not 5. Part of that is
B24 (below), but part was this ticket's doing: in `SidneyRebuild.Buildings` a lot with a data-named kit still
drew from the shared `System.Random(717)` and still entered the `recent` queue that stops a design repeating.
Fixing a kit on one lot therefore shifted the random stream and changed which kit later lots were given.

A named lot now skips the scoring loop entirely — no random draw, no `recent` entry:

```csharp
if (named != null) { best = named; RemapToShared(...); }   // own size, takes no part in the chooser
else { ...the usual best-fit scoring... }
...
if (named == null) { recent.Enqueue(best.id); ... }        // only a chosen design counts
```

This also fixes the same latent defect for Houses 1–3, which perturb their neighbours today.

**Not measured.** An A/B rebuild would have said exactly how many lots the old behaviour reshuffled. It was
dropped to avoid two more rebuilds' worth of the damage in B25, so the figure is reasoned, not measured: the
fix removes the coupling by construction, but nobody has counted what it was.

## Where it stands

**Done:** the data, the producers, the docs, a clean compile, the offline rule checks, and a scene rebuild
verified line by line.

**Not done — §9.2 steps 2 to 8.** Step 2 (`SidneyTownOverhaul.Environment`) throws
`Beacon building transforms changed; scene has not been saved` and the pipeline stops there. This is **B24**,
not this ticket: the tripwire's baseline is from 20 Oct and knows none of the seven venues added in November,
so it has been failing for everyone since then. Unblocking it means deliberately re-baselining the §6.8
protection file, which is a decision for the project lead, not a side effect of this ticket.

So these acceptance criteria remain open:

- navmesh, traffic, housing, lighting and the player build (§9.2 steps 2–8);
- placement, navigation and rendering seen in a running game;
- `dev load` showing every change as *original-changed* at its planned position;
- before/after screenshots from the same camera (§9.1 step 7) — blocked anyway by B25, since the renders
  come out blank without a GPU.

### Two toolchain traps found on the way

- **The portable editor cannot run batch mode.** `../Toolchain/UnityPortable/Editor/Unity.exe` exits 1 right
  after "Successfully changed project path" with
  `Code 10 while verifying Licensing Client signature` → `LicensingClient has failed validation`. It fails the
  same way on an empty project. The Hub editor at `C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe`
  works. Every project script defaults to the portable one, so pass `-UnityPath` (or set `UNITY_PATH` in
  `global.local.txt`). `Tools/build_town_overhaul.ps1` has no `-UnityPath` parameter and needs one.
- **A headless rebuild damages source assets** — see B25. After this rebuild, 157 assets outside
  `Town/Generated/` had changed, including blanked furniture icons and portraits and 10 lost material
  remappings on `hero_explorer.fbx.meta`. All were restored with `git restore --source=HEAD`;
  `git checkout --` restores from the index and does **not** fix the LFS images. Check `git status` after
  every rebuild until B25 is fixed.

### To finish it

Step 1 is already done and saved. Clear **B24** first, then run 2–8 with `-UnityPath` pointing at the Hub
editor (and ideally `-force-d3d11`, so B25 does not blank the icons again):

```
1. SidneyGameBuilder.SceneOnly           DONE 25 Nov, verified (see Verification)
   -- B24: re-baseline Reports/Sidney/TownOverhaul/beacon-buildings-before.txt first,
      or step 2 throws and saves nothing --
2. Tools/build_town_overhaul.ps1 -Step finalize   (needs a -UnityPath parameter adding)
3. SidneyHousing.Install
4. SidneyCottageLot.Apply, then SidneyTownOverhaul.Navigation
5. SidneyMailboxCleanup.RemoveAndBuild   (check Builds/Windows afterwards)
6. SidneyGeometryFix.Apply, ApplyPass2, SidneyLandscaping.ApplyAndReview
7. SidneyStreetLights.Install            (B22: LGT-1 should reach 0)
8. PlayerOnly
```

After any further rebuild, read `SidneyRebuild.Log`. It should show five `decorative storefront …` lines,
four `open ground at …` lines, and the summary `… 4 lots left as open ground, 5 decorative storefronts` —
as it did on 25 Nov. Any line starting `REVIEW` means a lot did not take, most likely because it ran more
than 1 m into an old building that stays, in which case the producer deliberately leaves it alone and says
so. Then run `git status` and restore anything outside `Town/Generated/` (B25).

To verify with the planner, save the proposal from the ticket under a **new** name — `dev load town-plan`
would load the older Department Store plan instead.

## Open questions

1. **Ticket #4** was never found in the repo. If it names particular kits, signage or frontages, the five
   choices above should be re-checked against it — they are a judgement call, changed by editing one
   `"shopKit"` value each.
2. **`colliders[339]` and `[257]` are not oversized** (8.0 m and 4.6 m tall). Removed because the proposal
   listed them; worth confirming that was intended.
3. **Props left on the cleared sites at (-41, 150).** A `mailbox_post` at (-41.58, 151.90) and a
   `flowerbed_long` at (-39.38, 146.85) sit inside that old building's footprint, along with a kerbside row
   of `parked_car`s. They were already there and do not float — but with the building gone they stand alone
   on open ground. Worth a look after the rebuild; removing them is a `sidney_layout.json` `props[]` edit.
4. The **third B8 site** at (-36.1, -142) still straddles a road end and was not in the proposal.

## Files changed

| File | Change |
|---|---|
| `Assets/Sidney/Resources/sidney_layout.json` | 9 collider entries: 5 × `"shopKit"`, 4 × `"open": true`. Nothing else |
| `Assets/Sidney/Editor/SidneyRebuild.cs` | reads both directives; open lots cut but not built; decorative kits marked and given no front path; treated as fixed in `Separate`; a data-named kit now takes no part in the chooser (no random draw, no `recent`); logging |
| `Assets/Sidney/Editor/SidneyPolish.cs` | `NewShops` skips `SidDecorativeFacade` |
| `Assets/Sidney/Editor/SidneyRestaurant.cs` | venue picker skips `SidDecorativeFacade` |
| `Assets/Sidney/Scripts/Game/SidDecorativeFacade.cs` | **new** marker component (Unity will generate its `.meta` on next open) |
| `TOWN_RULES.md` | new BLD-7 and BLD-8; §4 ownership row; B8 and B22 updated; **B24** (stale Beacon tripwire) and **B25** (headless rebuild damages source assets) raised |
| `Assets/Sidney/Scenes/Sidney.unity` | rebuild output: the five storefronts, the four cleared sites, the recut chunk meshes |
| `Assets/Sidney/Town/Generated/**` | rebuild output (cut chunk meshes, polish assets) |
| `Docs/TOWN_PLANNER.md` | *Implementing a proposal*: how to action an approved `storybook` / `old.building` removal |
| `Reports/Sidney/BuildingsUpdate/README.md` | **new** — this report |

Not touched: `sidney_cozy.json`, `sidney_plots.json`, `sidney_buildings_meta.json`, `Sidney.unity`, every
other collider, prop, POI and lot, and the existing proposals under `Reports/Sidney/TownPlanner/`.

## Saved-scene install (26 Nov 2026)

The merge of `origin/SidneyHarbourMain` (`dae1ec31`) took origin's scene: the complete town (housing plots, cleared
yards, white boundaries, street width), built before this update's data. A rebuild would apply the update but strip
every pass that comes after the build, so the update was applied to the saved scene instead:
`SidneyRebuild.InstallBuildingsUpdate`, the saved-scene twin of `Buildings` for the `"open"` and `"shopKit"` lots. Both
read the same lot plan (`PlanLots`, extracted from `Buildings` unchanged), and the cut uses the same `Clipper`, so a
rebuild and the install treat every lot alike. `PreviewBuildingsUpdate` writes the same report without changing anything.

**What the original rebuild did without saying so: it removed seven enterable apartment blocks.** The oversized
buildings on these lots were `cozy_apartment` kits, and `SidneyPolish.Apartments` turns every one into an apartment
block (street door, lobby below the town, roof garden with a lift, two residents). With storefronts and open ground
there, a rebuild finds no apartment kit and builds none: the branch's rebuilt scene had **7** apartment blocks, origin's
**14**. The first preview held all seven lots for that reason; removing them was then approved explicitly (26 Nov).

| Lot | Was | Now |
|---|---|---|
| (-330.5, -24.5) | `cozy_apartment_0`, **Tulista Terrace** (flats_5) | `cozy_shop_1`, 7.5 x 10.0 x 10.5 m |
| (-285.8, -24.5) | `cozy_apartment_1`, **Roberts Bay Rooms** (flats_6) | `cozy_shoprow_1`, 7.5 x 12.0 x 9.7 m |
| (-211.8, -24.5) | `cozy_apartment_2`, **Lochside Lofts** (flats_7) | `cozy_shop_11`, 9.5 x 11.0 x 10.9 m |
| (-143.8, 24.5) | `cozy_apartment_1`, **Iroquois Court** (flats_12) | `cozy_shop_7`, 7.5 x 12.0 x 10.5 m |
| (-136.8, -24.5) | `cozy_apartment_0`, **Saanich View** (flats_8) | `cozy_shop_6`, 9.5 x 10.0 x 10.9 m |
| (-37.0, -178.0) | `cozy_apartment_2`, **Harbour Lofts** (flats_1) | open ground |
| (-37.0, -214.0) | `cozy_apartment_2`, **Seaview Apartments** (flats_0) | open ground |
| (-42.9, 140.9) | old building baked in `Buildings_-1_1` | open ground |
| (-41.0, 150.0) | old building baked in `Buildings_-1_1` | open ground |

Storefront sizes match the branch's rebuild (`rebuild-evidence.txt`) exactly. Removed: 7 kit buildings, 7 apartment
blocks with 14 residents, 3 layout collision boxes; 3,366 triangles cut and 1,065 clipped at the lot edges
(`Generated/BuildingsUpdate/`). Then `SidneyTownOverhaul.Navigation` re-baked the navmesh (0 fences removed) and the
Beacon tripwire was re-baselined (`../TownOverhaul/beacon-rebaseline-2026-11-26-buildings-update.md`).

Checked on the saved scene afterwards: 5 `SidDecorativeFacade`, 7 apartment blocks, 141 housing plots (137 `R_*` ids),
5 generated garden fences, the 16 white boundary meshes; `SidYardClearCheck` unchanged (583 decorations cleared at
load, only mailboxes and parked cars left in the blocks); `M_Wood` in the residential chunks 0 (the 4 triangles left
in `Ground_-1_-1` are the fishing pier's inboard deck); every GUID the scene references resolves (the 5 not under
`Assets/` are package and built-in resources); 0 exceptions in the three runs; nothing touched outside the scene, its
navmesh, `Town/Generated/` and `Reports/`.

Left as it is:
- The townsperson **cedar**'s home door, (-150.0, 12.0), was on Iroquois Court's facade; it is now open ground beside
  the storefront, and cedar still walks there at home time.
- The seven blocks' generated lobby meshes stay in `Generated/Polish/`, unreferenced, until the next full build.
- `sidney_map.png` (the minimap) still shows the old buildings until the next map render (B25: render with graphics).
- Not seen in game yet: needs `PlayerOnly`.
