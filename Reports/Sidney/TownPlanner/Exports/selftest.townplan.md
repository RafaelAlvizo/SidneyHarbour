# Town restructuring proposal: selftest

> Made with the Sidney Harbour Town Planner (`dev.cmd`). The JSON file with the same name is the exact, machine-readable version of this summary. This file describes intended changes as data; it contains no code.

**Summary.** Proposal: remove 2 objects (1 trees, 1 fences & hedges), move 9, rotate 8, reserve 1 area ('Future arcade' 14 x 10 m).

**Intent (from the planner).** Self test: move one plot, turn a shop, remove a tree and a hedge, reserve an arcade.

## Baseline

| | |
|---|---|
| Map / scene | sidney-harbour / `Assets/Sidney/Scenes/Sidney.unity` |
| Town state | `settled:P1` |
| Town phase | none: the project has no town phase or development-stage system |
| Data hash | `dd9c6ece02929240` (sidney_layout.json 8b1356ac40d9bc42, sidney_cozy.json 00e7b860ecb5494c, sidney_plots.json dbaaf69a12b894ca, sidney_buildings_meta.json 01c7ded3d9823b11) |
| Scene hash | `503c2d71956031f0` over 3162 catalogued objects |
| Captured | 2026-11-04T21:23:42.4785198Z (Unity 6000.6.4f1) |

Coordinates: metres; Unity world space: +x east (right on the town map), +y up, +z north (up on the map); left-handed. Positions: world position of the object's pivot (kit buildings: centre of the front wall at ground level; props: their base). Yaw: degrees about +y, clockwise seen from above; 0 faces +z, 90 faces +x, normalised to [0, 360). y is reported for context; the planner only moves objects horizontally. Note: shop POIs in sidney_layout.json use the opposite yaw convention (TOWN_RULES §7); kit buildings face +z out of the front door.

## Reserved areas

### Future arcade (`area-1`)

- Rectangle centred at (-314.95, -170.84), 14.00 m wide (local x) by 10.00 m deep (local z), yaw 0°.
- Purpose: Reserve this space for the arcade building (self test).
- Objects inside: 2; removed by this proposal: 1; still standing inside: 1.
- Removed to free the area: 1 trees: `layout.prop/garden_tree@-314.95,-170.84`
- **Still inside (decide or report):** 1 mailboxes: `layout.prop/mailbox_post@-321.28,-168.10`

## Logical structures

- **14 Second Street (P1)** (`plot/P1`, housing plot): 1 of 2 members changed individually. Members: 2 (anchor `housing.house/P1`). Rule: plot frame from sidney_plots.json; 'White garden fence P1' (SidneyHousing.WhiteFence); the house standing on the plot (SidHousing).
  - Plot frame: centre (-150.90, -116.00) yaw 270° → (-150.90, -116.00) yaw 270°; size 11.00 x 12.30 m. Source: Assets/Sidney/Resources/sidney_plots.json plots[id=P1].
  - Note: Move the plot's center/yaw in sidney_plots.json and re-run SidneyHousing (Install or AddVacantPlot); the fence, gate and interior follow.
- **Sidney Avenue · 78 (R_-7842_9402)** (`plot/R_-7842_9402`, housing plot): moved together by (6.00, -3.00) m, turned 90°. Members: 7 (anchor `storybook/collider@-78.42,99.22`). Rule: SidHousePlot.existingHouse + existingYard (SidneyHousing.Install) + SidHousing.AuthoredMailbox.
  - Plot frame: centre (-78.42, 96.60) yaw 180° → (-69.84, 91.02) yaw 270°; size 11.40 x 13.20 m. Source: derived from the house transform by SidneyHousing.ResidentialPlot plot R_-7842_9402.
  - Note: R_ plot ids are made from the house position (x*100, z*100): moving the house renames the plot on the next install. Saved neighbours keyed by the old id must be migrated.

## Removals (2)

| id | object | category | source | at |
|---|---|---|---|---|
| `layout.prop/garden_tree@-314.95,-170.84` | garden_tree (maple) | Trees | `layout.prop` sidney_layout.json props[57] | (-314.95, -170.84) yaw 238.4° |
| `scene/props/hedge@-21.50,-85.75` | hedge (no data entry) | Fences & hedges | `scene` scene Props/hedge | (-21.50, -85.75) yaw 0° |

## Moves and rotations (9)

| id | object | ops | from | to | delta | source |
|---|---|---|---|---|---|---|
| `cozy.building/cozy_shop_4@-365.65,71.40` | cozy_shop_4 (cozy building) | move+rotate | (-365.65, 71.40) yaw 0° | (-363.15, 70.15) yaw 180° | (2.50, -1.25) 180° | `cozy.building` sidney_cozy.json buildings[0] |
| `housing.fence/P1` | White garden fence P1 | move | (-150.90, -116.00) yaw 270° | (-150.90, -115.00) yaw 270° | (0.00, 1.00) 0° | `housing.fence` sidney_plots.json plots[id=P1] |
| `layout.prop/flowerbed_long@-75.45,93.12` | flowerbed_long | move+rotate | (-74.16, 93.84) yaw 180° | (-72.60, 86.76) yaw 270° | (1.56, -7.08) 90° | `layout.prop` sidney_layout.json props[689] |
| `layout.prop/flowerbed_long@-81.38,93.12` | flowerbed_long | move+rotate | (-82.48, 93.86) yaw 180° | (-72.58, 95.08) yaw 270° | (9.91, 1.23) 90° | `layout.prop` sidney_layout.json props[691] |
| `layout.prop/garden_tree@-83.88,90.86` | garden_tree (cherry) | move+rotate | (-83.79, 91.14) yaw 97.4° | (-75.30, 96.39) yaw 187.4° | (8.49, 5.25) 90° | `layout.prop` sidney_layout.json props[693] |
| `layout.prop/mailbox_post@-77.12,88.10` | mailbox_post | move+rotate | (-77.12, 88.10) yaw 180° | (-78.33, 89.72) yaw 270° | (-1.22, 1.62) 90° | `layout.prop` sidney_layout.json props[694] |
| `layout.prop/shrub@-73.25,93.62` | shrub | move+rotate | (-74.10, 91.48) yaw 310.6° | (-74.96, 86.70) yaw 40.6° | (-0.86, -4.78) 90° | `layout.prop` sidney_layout.json props[690] |
| `scene/props/shrub@-81.58,91.15` | shrub (no data entry) | move+rotate | (-81.58, 91.15) yaw 119.9° | (-75.28, 94.18) yaw 209.9° | (6.30, 3.03) 90° | `scene` scene Props/shrub |
| `storybook/collider@-78.42,99.22` | cozy_house_8 (storybook kit on an old building) | move+rotate | (-78.42, 94.02) yaw 180° | (-72.42, 91.02) yaw 270° | (6.00, -3.00) 90° | `storybook` sidney_layout.json colliders[266] (old building box centred at -78.42,99.22) |

## Notes on specific objects

- `cozy.building/cozy_shop_4@-365.65,71.40`: Turn the shop to face the park (self test note).
- `layout.prop/flowerbed_long@-75.45,93.12`: the scene object is 1.48 m from its data entry (-75.45, 93.12) yaw 180°; a post-build pass moved it.
- `layout.prop/flowerbed_long@-81.38,93.12`: the scene object is 1.33 m from its data entry (-81.38, 93.12) yaw 180°; a post-build pass moved it.
- `layout.prop/shrub@-73.25,93.62`: the scene object is 2.30 m from its data entry (-73.25, 93.62) yaw 310.6°; a post-build pass moved it.

## Limitations

- Old fences, low walls and trims baked into the merged ground meshes (Ground_*) are not selectable objects (TOWN_RULES RC1); reserved areas list only catalogued objects. Old buildings baked into Buildings_* are selectable (old.building/...), cut out of the chunk mesh in memory by their collision box.
- The planner moves objects horizontally only; terrain height, collisions, navmesh and NPC routes were not re-evaluated for the proposed layout.
- Positions are the scene pivots. Where a post-build pass moved an object away from its data entry, matchDistance and sourcePose say by how much.
- Storybook buildings are a rule applied to old merged buildings: moving or removing one also involves the old building's collider box and cut triangles. Ask the user before a structural change.
- Some changed objects matched no data entry (prefix 'scene/'): find their producer before editing (TOWN_RULES §4).
- Some reserved areas still contain standing objects (see remainingInside).

## How to implement (for the AI assistant)

Follow `Docs/TOWN_PLANNER.md` (section *Implementing a proposal*) and `TOWN_RULES.md` (§0, §6, §9.1). In short:

1. Check compatibility: compare `baseline.dataHash` / per-file hashes and `baseline.sceneHash` with the current project. If they differ, re-resolve every id and report what changed before editing.
2. Resolve each change to its producer using `sourceKind`, `sourceFile` and `sourceRef` (table in the guide). Confirm the entry by id **and** original position; never by array index alone.
3. Apply only the listed changes in the authoritative data or rule (sidney_cozy.json, sidney_layout.json, sidney_plots.json, the named producer). Never edit only the saved scene, never delete chunk triangles, never add coordinate spot patches.
4. Preserve everything else. Report conflicts (unresolved items, protected objects, objects still inside reserved areas, rule violations from TOWN_RULES §5) before making assumptions.
5. Rebuild through the full pipeline (TOWN_RULES §9.2) and verify that the changes survive regeneration, e.g. by loading this proposal again in the planner: every applied change should now report the new position as the original.
