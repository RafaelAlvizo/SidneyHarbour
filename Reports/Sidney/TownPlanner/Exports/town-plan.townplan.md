# Town restructuring proposal: town-plan

> Made with the Sidney Harbour Town Planner (`dev.cmd`). The JSON file with the same name is the exact, machine-readable version of this summary. This file describes intended changes as data; it contains no code.

**Summary.** Proposal: remove 13 objects (5 plants, 4 trees, 2 mailboxes, 2 buildings).

## Baseline

| | |
|---|---|
| Map / scene | sidney-harbour / `Assets/Sidney/Scenes/Sidney.unity` |
| Town state | `settled:P1` |
| Town phase | none: the project has no town phase or development-stage system |
| Data hash | `03ccea86a3d943f1` (sidney_layout.json 31fc41d156d6f7c9, sidney_cozy.json 4b94c1c806676f0c, sidney_plots.json 864cb6baa19aa811, sidney_buildings_meta.json 7274666ce6b6bc24) |
| Scene hash | `82dabe7689a34792` over 3155 catalogued objects |
| Captured | 2026-11-10T13:52:13.3329931Z (Unity 6000.6.4f1) |

Coordinates: metres; Unity world space: +x east (right on the town map), +y up, +z north (up on the map); left-handed. Positions: world position of the object's pivot (kit buildings: centre of the front wall at ground level; props: their base). Yaw: degrees about +y, clockwise seen from above; 0 faces +z, 90 faces +x, normalised to [0, 360). y is reported for context; the planner only moves objects horizontally. Note: shop POIs in sidney_layout.json use the opposite yaw convention (TOWN_RULES §7); kit buildings face +z out of the front door.

## Logical structures

- **Bevan Avenue · 252 (R_-25180_-14576)** (`plot/R_-25180_-14576`, housing plot): removed entirely. Members: 4 (anchor `storybook/collider@-251.80,-140.18`). Rule: SidHousePlot.existingHouse + existingYard (SidneyHousing.Install) + SidHousing.AuthoredMailbox.
  - Note: R_ plot ids are made from the house position (x*100, z*100): moving the house renames the plot on the next install. Saved neighbours keyed by the old id must be migrated.
- **Bevan Avenue · 288 (R_-28820_-14499)** (`plot/R_-28820_-14499`, housing plot): removed entirely. Members: 6 (anchor `storybook/collider@-288.20,-139.20`). Rule: SidHousePlot.existingHouse + existingYard (SidneyHousing.Install) + SidHousing.AuthoredMailbox.
  - Note: R_ plot ids are made from the house position (x*100, z*100): moving the house renames the plot on the next install. Saved neighbours keyed by the old id must be migrated.

## Removals (13)

| id | object | category | source | at |
|---|---|---|---|---|
| `layout.prop/flowerbed_long@-248.83,-149.06` | flowerbed_long | Plants | `layout.prop` sidney_layout.json props[226] | (-247.31, -149.41) yaw 180° |
| `layout.prop/flowerbed_long@-285.04,-145.89` | flowerbed_long | Plants | `layout.prop` sidney_layout.json props[210] | (-283.26, -145.18) yaw 180° |
| `layout.prop/flowerbed_long@-291.36,-145.89` | flowerbed_long | Plants | `layout.prop` sidney_layout.json props[212] | (-293.51, -145.27) yaw 180° |
| `layout.prop/garden_tree@-247.31,-149.03` | garden_tree (arbutus) | Trees | `layout.prop` sidney_layout.json props[227] | (-247.31, -147.28) yaw 286.9° |
| `layout.prop/garden_tree@-282.52,-148.65` | garden_tree (cherry) | Trees | `layout.prop` sidney_layout.json props[214] | (-283.03, -148.50) yaw 35.3° |
| `layout.prop/mailbox_post@-250.50,-151.90` | mailbox_post | Mailboxes | `layout.prop` sidney_layout.json props[228] | (-250.50, -151.90) yaw 180° |
| `layout.prop/mailbox_post@-286.90,-151.90` | mailbox_post | Mailboxes | `layout.prop` sidney_layout.json props[215] | (-286.90, -151.90) yaw 180° |
| `layout.prop/street_tree@-255.75,-151.50` | street_tree (cherry) | Trees | `layout.prop` sidney_layout.json props[250] | (-255.75, -150.75) yaw 316.7° |
| `layout.prop/street_tree@-291.30,-151.50` | street_tree (maple) | Trees | `layout.prop` sidney_layout.json props[248] | (-291.30, -150.75) yaw 117.5° |
| `scene/props/shrub@-285.82,-148.85` | shrub (no data entry) | Plants | `scene` scene Props/shrub | (-285.82, -148.85) yaw 235.2° |
| `scene/props/shrub@-292.52,-148.25` | shrub (no data entry) | Plants | `scene` scene Props/shrub | (-292.53, -148.26) yaw 235.3° |
| `storybook/collider@-251.80,-140.18` | cozy_cottage_9 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[61] (old building box centred at -251.80,-140.18) | (-251.80, -145.76) yaw 180° |
| `storybook/collider@-288.20,-139.20` | cozy_house_2 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[57] (old building box centred at -288.20,-139.20) | (-288.20, -144.99) yaw 180° |

## Notes on specific objects

- `layout.prop/flowerbed_long@-248.83,-149.06`: the scene object is 1.56 m from its data entry (-248.83, -149.06) yaw 180°; a post-build pass moved it.
- `layout.prop/flowerbed_long@-285.04,-145.89`: the scene object is 1.91 m from its data entry (-285.04, -145.89) yaw 180°; a post-build pass moved it.
- `layout.prop/flowerbed_long@-291.36,-145.89`: the scene object is 2.24 m from its data entry (-291.36, -145.89) yaw 180°; a post-build pass moved it.
- `layout.prop/garden_tree@-247.31,-149.03`: the scene object is 1.75 m from its data entry (-247.31, -149.03) yaw 286.9°; a post-build pass moved it.
- `layout.prop/street_tree@-255.75,-151.50`: the scene object is 0.75 m from its data entry (-255.75, -151.50) yaw 316.7°; a post-build pass moved it.
- `layout.prop/street_tree@-291.30,-151.50`: the scene object is 0.75 m from its data entry (-291.30, -151.50) yaw 117.5°; a post-build pass moved it.

## Limitations

- Old fences, low walls and trims baked into the merged ground meshes (Ground_*) are not selectable objects (TOWN_RULES RC1); reserved areas list only catalogued objects. Old buildings baked into Buildings_* are selectable (old.building/...), cut out of the chunk mesh in memory by their collision box.
- The planner moves objects horizontally only; terrain height, collisions, navmesh and NPC routes were not re-evaluated for the proposed layout.
- Positions are the scene pivots. Where a post-build pass moved an object away from its data entry, matchDistance and sourcePose say by how much.
- Storybook buildings are a rule applied to old merged buildings: moving or removing one also involves the old building's collider box and cut triangles. Ask the user before a structural change.
- Some changed objects matched no data entry (prefix 'scene/'): find their producer before editing (TOWN_RULES §4).

## How to implement (for the AI assistant)

Follow `Docs/TOWN_PLANNER.md` (section *Implementing a proposal*) and `TOWN_RULES.md` (§0, §6, §9.1). In short:

1. Check compatibility: compare `baseline.dataHash` / per-file hashes and `baseline.sceneHash` with the current project. If they differ, re-resolve every id and report what changed before editing.
2. Resolve each change to its producer using `sourceKind`, `sourceFile` and `sourceRef` (table in the guide). Confirm the entry by id **and** original position; never by array index alone.
3. Apply only the listed changes in the authoritative data or rule (sidney_cozy.json, sidney_layout.json, sidney_plots.json, the named producer). Never edit only the saved scene, never delete chunk triangles, never add coordinate spot patches.
4. Preserve everything else. Report conflicts (unresolved items, protected objects, objects still inside reserved areas, rule violations from TOWN_RULES §5) before making assumptions.
5. Rebuild through the full pipeline (TOWN_RULES §9.2) and verify that the changes survive regeneration, e.g. by loading this proposal again in the planner: every applied change should now report the new position as the original.
