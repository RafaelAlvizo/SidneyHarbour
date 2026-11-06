# Town restructuring proposal: town-plan

> Made with the Sidney Harbour Town Planner (`dev.cmd`). The JSON file with the same name is the exact, machine-readable version of this summary. This file describes intended changes as data; it contains no code.

**Summary.** Proposal: remove 4 objects (2 plants, 1 mailboxes, 1 buildings).

## Baseline

| | |
|---|---|
| Map / scene | sidney-harbour / `Assets/Sidney/Scenes/Sidney.unity` |
| Town state | `settled:P1` |
| Town phase | none: the project has no town phase or development-stage system |
| Data hash | `ed1b35f60d527f5c` (sidney_layout.json 31fc41d156d6f7c9, sidney_cozy.json 4b94c1c806676f0c, sidney_plots.json dbaaf69a12b894ca, sidney_buildings_meta.json 7274666ce6b6bc24) |
| Scene hash | `b1580c8455c8a12a` over 3155 catalogued objects |
| Captured | 2026-11-06T16:18:35.0659039Z (Unity 6000.6.4f1) |

Coordinates: metres; Unity world space: +x east (right on the town map), +y up, +z north (up on the map); left-handed. Positions: world position of the object's pivot (kit buildings: centre of the front wall at ground level; props: their base). Yaw: degrees about +y, clockwise seen from above; 0 faces +z, 90 faces +x, normalised to [0, 360). y is reported for context; the planner only moves objects horizontally. Note: shop POIs in sidney_layout.json use the opposite yaw convention (TOWN_RULES §7); kit buildings face +z out of the front door.

## Logical structures

- **Bevan Avenue · 270 (R_-27000_-9537)** (`plot/R_-27000_-9537`, housing plot): removed entirely. Members: 4 (anchor `storybook/collider@-270.00,-101.23`). Rule: SidHousePlot.existingHouse + existingYard (SidneyHousing.Install) + SidHousing.AuthoredMailbox.
  - Note: R_ plot ids are made from the house position (x*100, z*100): moving the house renames the plot on the next install. Saved neighbours keyed by the old id must be migrated.

## Removals (4)

| id | object | category | source | at |
|---|---|---|---|---|
| `layout.prop/flowerbed_long@-266.89,-94.47` | flowerbed_long | Plants | `layout.prop` sidney_layout.json props[239] | (-265.09, -93.76) yaw 0° |
| `layout.prop/flowerbed_long@-273.11,-92.07` | flowerbed_long | Plants | `layout.prop` sidney_layout.json props[238] | (-274.21, -92.07) yaw 0° |
| `layout.prop/mailbox_post@-268.70,-88.10` | mailbox_post | Mailboxes | `layout.prop` sidney_layout.json props[242] | (-268.70, -87.60) yaw 0° |
| `storybook/collider@-270.00,-101.23` | cozy_house_2 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[65] (old building box centred at -270.00,-101.23) | (-270.00, -95.37) yaw 0° |

## Notes on specific objects

- `layout.prop/flowerbed_long@-266.89,-94.47`: the scene object is 1.94 m from its data entry (-266.89, -94.47) yaw 0°; a post-build pass moved it.
- `layout.prop/flowerbed_long@-273.11,-92.07`: the scene object is 1.10 m from its data entry (-273.11, -92.07) yaw 0°; a post-build pass moved it.

## Limitations

- Old fences, low walls and trims baked into the merged ground meshes (Ground_*) are not selectable objects (TOWN_RULES RC1); reserved areas list only catalogued objects. Old buildings baked into Buildings_* are selectable (old.building/...), cut out of the chunk mesh in memory by their collision box.
- The planner moves objects horizontally only; terrain height, collisions, navmesh and NPC routes were not re-evaluated for the proposed layout.
- Positions are the scene pivots. Where a post-build pass moved an object away from its data entry, matchDistance and sourcePose say by how much.
- Storybook buildings are a rule applied to old merged buildings: moving or removing one also involves the old building's collider box and cut triangles. Ask the user before a structural change.

## How to implement (for the AI assistant)

Follow `Docs/TOWN_PLANNER.md` (section *Implementing a proposal*) and `TOWN_RULES.md` (§0, §6, §9.1). In short:

1. Check compatibility: compare `baseline.dataHash` / per-file hashes and `baseline.sceneHash` with the current project. If they differ, re-resolve every id and report what changed before editing.
2. Resolve each change to its producer using `sourceKind`, `sourceFile` and `sourceRef` (table in the guide). Confirm the entry by id **and** original position; never by array index alone.
3. Apply only the listed changes in the authoritative data or rule (sidney_cozy.json, sidney_layout.json, sidney_plots.json, the named producer). Never edit only the saved scene, never delete chunk triangles, never add coordinate spot patches.
4. Preserve everything else. Report conflicts (unresolved items, protected objects, objects still inside reserved areas, rule violations from TOWN_RULES §5) before making assumptions.
5. Rebuild through the full pipeline (TOWN_RULES §9.2) and verify that the changes survive regeneration, e.g. by loading this proposal again in the planner: every applied change should now report the new position as the original.
