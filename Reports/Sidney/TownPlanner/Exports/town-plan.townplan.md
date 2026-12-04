# Town restructuring proposal: town-plan

> Made with the Sidney Harbour Town Planner (`dev.cmd`). The JSON file with the same name is the exact, machine-readable version of this summary. This file describes intended changes as data; it contains no code.

**Summary.** Proposal: remove 9 objects (9 buildings). 5 protected Beacon Avenue object(s) are affected.

## Baseline

| | |
|---|---|
| Map / scene | sidney-harbour / `Assets/Sidney/Scenes/Sidney.unity` |
| Town state | `settled:P1` |
| Town phase | none: the project has no town phase or development-stage system |
| Data hash | `bd641ba20811ada2` (sidney_layout.json 440e20976c650a03, sidney_cozy.json d2391d986f255490, sidney_plots.json ce20b4e8b6936227, sidney_buildings_meta.json bc9e27a856c906d1) |
| Scene hash | `06e8a0d89d4b7075` over 2661 catalogued objects |
| Captured | 2026-11-25T16:47:29.8320446Z (Unity 6000.6.4f1) |

Coordinates: metres; Unity world space: +x east (right on the town map), +y up, +z north (up on the map); left-handed. Positions: world position of the object's pivot (kit buildings: centre of the front wall at ground level; props: their base). Yaw: degrees about +y, clockwise seen from above; 0 faces +z, 90 faces +x, normalised to [0, 360). y is reported for context; the planner only moves objects horizontally. Note: shop POIs in sidney_layout.json use the opposite yaw convention (TOWN_RULES §7); kit buildings face +z out of the front door.

## Removals (9)

| id | object | category | source | at |
|---|---|---|---|---|
| `old.building/collider@-41.00,150.00` | Old building 12 x 10 m (merged into the town mesh) | Buildings | `old.building` sidney_layout.json colliders[339] (old building box centred at -41.00,150.00) | (-41.00, 150.00) yaw 90° |
| `old.building/collider@-42.88,140.88` | Old building 10 x 10 m (merged into the town mesh) | Buildings | `old.building` sidney_layout.json colliders[257] (old building box centred at -42.88,140.88) | (-42.88, 140.88) yaw 0° |
| `storybook/collider@-136.80,-24.50` | cozy_apartment_0 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[185] (old building box centred at -136.80,-24.50) | (-136.80, -12.50) yaw 0° |
| `storybook/collider@-143.80,24.50` | cozy_apartment_1 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[186] (old building box centred at -143.80,24.50) | (-143.80, 12.50) yaw 180° |
| `storybook/collider@-211.80,-24.50` | cozy_apartment_2 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[117] (old building box centred at -211.80,-24.50) | (-211.80, -12.50) yaw 0° |
| `storybook/collider@-285.80,-24.50` | cozy_apartment_1 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[69] (old building box centred at -285.80,-24.50) | (-285.80, -12.50) yaw 0° |
| `storybook/collider@-330.50,-24.50` | cozy_apartment_0 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[25] (old building box centred at -330.50,-24.50) | (-330.50, -12.50) yaw 0° |
| `storybook/collider@-37.00,-178.00` | cozy_apartment_2 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[343] (old building box centred at -37.00,-178.00) | (-26.00, -178.00) yaw 90° |
| `storybook/collider@-37.00,-214.00` | cozy_apartment_2 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[344] (old building box centred at -37.00,-214.00) | (-26.00, -214.00) yaw 90° |

## Notes on specific objects

- `storybook/collider@-136.80,-24.50`: **Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.**
- `storybook/collider@-143.80,24.50`: **Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.**
- `storybook/collider@-211.80,-24.50`: **Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.**
- `storybook/collider@-285.80,-24.50`: **Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.**
- `storybook/collider@-330.50,-24.50`: **Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.**

## Limitations

- Old fences, low walls and trims baked into the merged ground meshes (Ground_*) are not selectable objects (TOWN_RULES RC1); reserved areas list only catalogued objects. Old buildings baked into Buildings_* are selectable (old.building/...), cut out of the chunk mesh in memory by their collision box.
- The planner moves objects horizontally only; terrain height, collisions, navmesh and NPC routes were not re-evaluated for the proposed layout.
- Positions are the scene pivots. Where a post-build pass moved an object away from its data entry, matchDistance and sourcePose say by how much.
- Some changes touch old buildings baked into the merged Buildings_X_Y chunk meshes (old.building/...). They have no object of their own: export them as separate objects first (TOWN_RULES BLD-5) or replace them by rule like SidneyRebuild.Buildings; move or delete their collision box (sidney_layout.json colliders[]) with them. Never edit chunk triangles by coordinates.
- Storybook buildings are a rule applied to old merged buildings: moving or removing one also involves the old building's collider box and cut triangles. Ask the user before a structural change.
- Protected Beacon Avenue transforms are affected: implement only with the user's explicit approval (TOWN_RULES §6.8).

## How to implement (for the AI assistant)

Follow `Docs/TOWN_PLANNER.md` (section *Implementing a proposal*) and `TOWN_RULES.md` (§0, §6, §9.1). In short:

1. Check compatibility: compare `baseline.dataHash` / per-file hashes and `baseline.sceneHash` with the current project. If they differ, re-resolve every id and report what changed before editing.
2. Resolve each change to its producer using `sourceKind`, `sourceFile` and `sourceRef` (table in the guide). Confirm the entry by id **and** original position; never by array index alone.
3. Apply only the listed changes in the authoritative data or rule (sidney_cozy.json, sidney_layout.json, sidney_plots.json, the named producer). Never edit only the saved scene, never delete chunk triangles, never add coordinate spot patches.
4. Preserve everything else. Report conflicts (unresolved items, protected objects, objects still inside reserved areas, rule violations from TOWN_RULES §5) before making assumptions.
5. Rebuild through the full pipeline (TOWN_RULES §9.2) and verify that the changes survive regeneration, e.g. by loading this proposal again in the planner: every applied change should now report the new position as the original.
