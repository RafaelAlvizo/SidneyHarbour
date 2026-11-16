# Town restructuring proposal: town-plan

> Made with the Sidney Harbour Town Planner (`dev.cmd`). The JSON file with the same name is the exact, machine-readable version of this summary. This file describes intended changes as data; it contains no code.

**Summary.** Proposal: remove 3 objects (3 buildings). 3 protected Beacon Avenue object(s) are affected.

## Baseline

| | |
|---|---|
| Map / scene | sidney-harbour / `Assets/Sidney/Scenes/Sidney.unity` |
| Town state | `settled:P1` |
| Town phase | none: the project has no town phase or development-stage system |
| Data hash | `b893418b0ecc8027` (sidney_layout.json 7703c1928d53c1f4, sidney_cozy.json 4b94c1c806676f0c, sidney_plots.json befbf0e10189d37d, sidney_buildings_meta.json 1588d0535a5d6b7f) |
| Scene hash | `c8fb1f40d3e938ca` over 2544 catalogued objects |
| Captured | 2026-11-16T14:18:46.8732226Z (Unity 6000.6.4f1) |

Coordinates: metres; Unity world space: +x east (right on the town map), +y up, +z north (up on the map); left-handed. Positions: world position of the object's pivot (kit buildings: centre of the front wall at ground level; props: their base). Yaw: degrees about +y, clockwise seen from above; 0 faces +z, 90 faces +x, normalised to [0, 360). y is reported for context; the planner only moves objects horizontally. Note: shop POIs in sidney_layout.json use the opposite yaw convention (TOWN_RULES §7); kit buildings face +z out of the front door.

## Removals (3)

| id | object | category | source | at |
|---|---|---|---|---|
| `storybook/collider@-249.00,-21.50` | cozy_shoprow_4 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[72] (old building box centred at -249.00,-21.50) | (-249.00, -12.50) yaw 0° |
| `storybook/collider@-259.80,-21.50` | cozy_shoprow_2 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[71] (old building box centred at -259.80,-21.50) | (-259.80, -12.50) yaw 0° |
| `storybook/collider@-269.80,-21.50` | cozy_shop_3 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[70] (old building box centred at -269.80,-21.50) | (-269.80, -12.50) yaw 0° |

## Notes on specific objects

- `storybook/collider@-249.00,-21.50`: **Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.**
- `storybook/collider@-259.80,-21.50`: **Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.**
- `storybook/collider@-269.80,-21.50`: **Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.**

## Limitations

- Old fences, low walls and trims baked into the merged ground meshes (Ground_*) are not selectable objects (TOWN_RULES RC1); reserved areas list only catalogued objects. Old buildings baked into Buildings_* are selectable (old.building/...), cut out of the chunk mesh in memory by their collision box.
- The planner moves objects horizontally only; terrain height, collisions, navmesh and NPC routes were not re-evaluated for the proposed layout.
- Positions are the scene pivots. Where a post-build pass moved an object away from its data entry, matchDistance and sourcePose say by how much.
- Storybook buildings are a rule applied to old merged buildings: moving or removing one also involves the old building's collider box and cut triangles. Ask the user before a structural change.
- Protected Beacon Avenue transforms are affected: implement only with the user's explicit approval (TOWN_RULES §6.8).

## How to implement (for the AI assistant)

Follow `Docs/TOWN_PLANNER.md` (section *Implementing a proposal*) and `TOWN_RULES.md` (§0, §6, §9.1). In short:

1. Check compatibility: compare `baseline.dataHash` / per-file hashes and `baseline.sceneHash` with the current project. If they differ, re-resolve every id and report what changed before editing.
2. Resolve each change to its producer using `sourceKind`, `sourceFile` and `sourceRef` (table in the guide). Confirm the entry by id **and** original position; never by array index alone.
3. Apply only the listed changes in the authoritative data or rule (sidney_cozy.json, sidney_layout.json, sidney_plots.json, the named producer). Never edit only the saved scene, never delete chunk triangles, never add coordinate spot patches.
4. Preserve everything else. Report conflicts (unresolved items, protected objects, objects still inside reserved areas, rule violations from TOWN_RULES §5) before making assumptions.
5. Rebuild through the full pipeline (TOWN_RULES §9.2) and verify that the changes survive regeneration, e.g. by loading this proposal again in the planner: every applied change should now report the new position as the original.
