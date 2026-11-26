# Brown fences around the residential plots

Reported 26 Nov 2026: unwanted brown fences around residential house plots throughout the town,
after the latest update. Fixed the same day.

```
Rules: FEN-7 (new, §5.3), FEN-6
Root cause: RC6 (the pass that converts them is not part of the build) + B24 (a stale tripwire
            threw away the pass's work before the scene was saved)
Producer changed: SidneyTownEnvironment.ApplyResidentialBoundaries (new public entry round the
            existing ResidentialBoundaries), now called by SidneyGameBuilder.BuildScene
Town-wide check: before 28,948 M_Wood triangles across the 16 residential Ground_* chunks
            -> after 4, and those 4 are the fishing pier's inboard deck end, not a fence.
            Non-residential pier / marina wood: 2,616 before -> 2,616 after, untouched.
Idempotent: yes (second run returns early: no "residential:" line, still 16 boundary meshes)
Regression: Roslyn compile of all 456 scripts, 0 errors. Beacon gate PASS 52 on both runs.
            git touched nothing outside the two scripts, the scene and Reports/.
Screenshots: none - see "Not verified" below
Debt added: none. B24's remaining gap (Inspect never refreshes its own baseline) stays open
            and is recorded in the B24 row of §8.
```

## What the brown fences actually were

Not a prefab, not a spawner, not procedural placement. They are triangles **baked into the Blender
chunk meshes** `Ground_X_Y` with the material `M_Wood` (`#CFA073`) - the glossary row in §2 already
describes the `Ground_*` meshes as holding "old fences in `M_Wood`". This is RC1.

They are always in the mesh. What normally makes them look right is
`SidneyTownEnvironment.ResidentialBoundaries`: it cuts those triangles out of the ground mesh **and its
collider**, then rebuilds them as a separate object, lowered to 38 % of their height and painted
`M_WhiteBoundary`. The familiar low white plot fences *are* these brown fences, converted.

Ruled out as sources, each checked:

| Candidate | Verdict |
|---|---|
| `SidneyHousing.WhiteFence` | builds its own geometry in `#F8F4E9`, off-white, not brown |
| a fence prop or prefab | none exists; `sidney_layout.json` / `sidney_plots.json` hold only `fence_clearance` and a per-plot `fence` flag |
| runtime placement | nothing in `Assets/Sidney/Scripts/` creates fence geometry; `SidHousing.ApplyCover` only toggles `SetActive` on objects that already exist |

## Why they appeared in this update

`eb7a1304` regenerated the scene from scratch, and `SidneyGameBuilder.SceneOnly` / `BuildAll` never
called `SidneyTownEnvironment.Apply()` - the conversion lived only in the post-build pass (RC6, §2.3).
The run that should have re-applied it on 25 Nov did all the work and then threw it away:

```
Reports/Sidney/BuildingsUpdate/02a-environment.log:632
InvalidOperationException: Beacon building transforms changed; scene has not been saved.
```

`Environment()` runs `Apply()` first and only then compares the Beacon transforms, so the throw
discarded a finished conversion - `environment.txt` from that run still records
`residential: 28944 legacy wood-fence triangles lowered and painted white`. The gate itself was
B24: a 20 Oct baseline that knew none of the seven venues added since, nor the lots Buildings
Update 1.0 deliberately changed.

Before / after, from the scene files themselves:

| | scene before the rebuild (`b9fef152`) | scene as committed (`eb7a1304`) | now |
|---|---|---|---|
| `White residential boundaries` | present | **absent** | present |
| `Ground_X_Y_WhiteBoundaries` | 16 | **0** | 16 |

## The fix

1. **B24 cleared.** Re-baselined deliberately, diff reviewed and recorded in
   `../TownOverhaul/beacon-rebaseline-2026-11-26.md`; the old baseline is kept as
   `beacon-buildings-before-2026-10-20-superseded.txt`. `Environment` then passed and saved.
2. **The scene corrected** by §9.2 step 2 (`SidneyTownOverhaul.Environment`), Hub editor 6000.6.4f1.
3. **Made permanent**: `BuildScene` now performs the conversion itself, after `SidneyScenePolish`
   (so the ground meshes are final) and before the lamps and the navmesh bake (so the lamp free-spot
   test and the collision see the finished boundaries). Before this, every rebuild shipped the brown
   fences until somebody re-ran the post-build pass by hand.

## Preserved, and checked

- Pier and marina decking (`Ground_0_-1`, `Ground_0_0`, `Ground_1_-1`, plus the 4-triangle inboard end
  in `Ground_-1_-1`): byte-for-byte the same triangle counts before and after. The producer's
  `x < -30` test keeps it out of range.
- Beacon buildings: `beacon-preservation.txt` PASS 52, twice.
- No plot sizes, positions, layouts or buildable areas touched: the producer only edits chunk mesh
  triangles and their colliders, and `SidHousing` plot data was not read or written.
- Nothing outside `Assets/Sidney/Editor/` (2 files), the scene and `Reports/` changed - checked with
  `git status` after every run, against B25.

Evidence: `wood-inventory-before-after.txt` (measured with the same `Inspect` method both times).

## Not verified

- **The build-time integration has not been exercised by a real rebuild.** It compiles and sits in the
  right place, but only a `SceneOnly` run proves it. That run wipes §9.2 steps 2-8 again by design, so
  it belongs to a full pipeline run, not to this ticket on its own.
- **No before / after renders** (§9.1 step 7). The check here is numeric and covers all 16 chunks,
  which a few camera angles could not.
- **The navmesh was not re-baked.** The boundaries keep their footprint and are still obstacles at
  1.08 m, and the pass updates the chunk's `MeshCollider` and gives the new object its own, so FEN-6
  holds. Run §9.2 step 2's `Navigation` if you want the bake refreshed anyway.
- **`Builds/Windows` is still the old player.** The saved scene is correct; a `PlayerOnly` build
  (Global.cmd -> Build this tree) is needed to see it in game.
