# Sidney Harbour Buildings Update 1.0

Implementation of the `town-plan` town-planner proposal (9 removals): the oversized blocks go, five
smaller **decorative** storefronts take their place on Beacon Avenue, and four sites are left as open
ground.

> **Status: implemented in the data and the producers, compiled, and checked offline. NOT yet rebuilt or
> tested in Unity.** Unity batch mode cannot run in this environment (see *What is not done*). The town
> will not change until somebody runs the rebuild in §9.2 below.

```
Rules: BLD-1, BLD-3, BLD-4, BLD-7 (new), BLD-8 (new), WIN-2, §6.8
Root cause: RC1 (old buildings baked into Buildings_*; a removal needs the lot to drive the cut)
Producer changed: SidneyRebuild.Buildings (new "open" / "shopKit" collider directives);
                  SidneyPolish.NewShops and SidneyRestaurant now skip SidDecorativeFacade
Town-wide check: BLD-4 overlaps 0/5 · BLD-1 no new Road/Kerb cells · footprints -82% to -86%
Idempotent: yes by construction (pure data -> producer; no saved-scene edit, no spot patch)
Regression: full Roslyn compile of all 456 project scripts, 0 errors
Debt added: none. B8 confirmed and 2 of 3 fixed; B22 addressed, pending verification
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

### What is not done

**Unity batch mode cannot run in this environment.** `Unity.exe -batchmode` exits 1 immediately after
"Successfully changed project path", before any import or compile; the same happens on a brand-new empty
project, so it is the toolchain here, not this change (log: `compile-check.log` beside this file). The
compile above was therefore run with Unity's own Roslyn directly, which proves the code builds but not that
the town does.

So these acceptance criteria are **not yet met** and need somebody with a working editor:

- the town rebuilt through the §9.2 pipeline;
- placement, navigation and rendering seen in Unity;
- `dev load` showing every change as *original-changed* at its planned position;
- before/after screenshots from the same camera (§9.1 step 7).

### To finish it

```
1. SidneyHarbor.EditorTools.SidneyGameBuilder.SceneOnly      (or BuildAll)
2. Tools/build_town_overhaul.ps1 -Step finalize
3. SidneyHousing.Install
4. SidneyCottageLot.Apply, then SidneyTownOverhaul.Navigation
5. SidneyMailboxCleanup.RemoveAndBuild   (check Builds/Windows afterwards)
6. SidneyGeometryFix.Apply, ApplyPass2, SidneyLandscaping.ApplyAndReview
7. SidneyStreetLights.Install            (B22: LGT-1 should reach 0)
8. PlayerOnly
```

Then read `SidneyRebuild.Log`. It should show five `decorative storefront …` lines, four `open ground at …`
lines, and the summary `… 4 lots left as open ground, 5 decorative storefronts`. Any line starting `REVIEW`
means a lot did not take — most likely it ran more than 1 m into an old building that stays, in which case
the producer deliberately leaves it alone and says so.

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
| `Assets/Sidney/Editor/SidneyRebuild.cs` | reads both directives; open lots cut but not built; decorative kits marked and given no front path; treated as fixed in `Separate`; logging |
| `Assets/Sidney/Editor/SidneyPolish.cs` | `NewShops` skips `SidDecorativeFacade` |
| `Assets/Sidney/Editor/SidneyRestaurant.cs` | venue picker skips `SidDecorativeFacade` |
| `Assets/Sidney/Scripts/Game/SidDecorativeFacade.cs` | **new** marker component (Unity will generate its `.meta` on next open) |
| `TOWN_RULES.md` | new BLD-7 and BLD-8; §4 ownership row; B8 and B22 updated |
| `Docs/TOWN_PLANNER.md` | *Implementing a proposal*: how to action an approved `storybook` / `old.building` removal |
| `Reports/Sidney/BuildingsUpdate/README.md` | **new** — this report |

Not touched: `sidney_cozy.json`, `sidney_plots.json`, `sidney_buildings_meta.json`, `Sidney.unity`, every
other collider, prop, POI and lot, and the existing proposals under `Reports/Sidney/TownPlanner/`.
