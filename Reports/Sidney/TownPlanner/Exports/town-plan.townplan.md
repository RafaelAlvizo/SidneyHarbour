# Town restructuring proposal: town-plan

> Made with the Sidney Harbour Town Planner (`dev.cmd`). The JSON file with the same name is the exact, machine-readable version of this summary. This file describes intended changes as data; it contains no code.

**Summary.** Proposal: remove 5 objects (1 mailboxes, 4 buildings). 4 protected Beacon Avenue object(s) are affected.

## Baseline

| | |
|---|---|
| Map / scene | sidney-harbour / `Assets/Sidney/Scenes/Sidney.unity` |
| Town state | `settled:P1` |
| Town phase | none: the project has no town phase or development-stage system |
| Data hash | `dd9c6ece02929240` (sidney_layout.json 8b1356ac40d9bc42, sidney_cozy.json 00e7b860ecb5494c, sidney_plots.json dbaaf69a12b894ca, sidney_buildings_meta.json 01c7ded3d9823b11) |
| Scene hash | `7bbf5e873147c7ce` over 3156 catalogued objects |
| Captured | 2026-11-04T19:35:03.4254984Z (Unity 6000.6.4f1) |

Coordinates: metres; Unity world space: +x east (right on the town map), +y up, +z north (up on the map); left-handed. Positions: world position of the object's pivot (kit buildings: centre of the front wall at ground level; props: their base). Yaw: degrees about +y, clockwise seen from above; 0 faces +z, 90 faces +x, normalised to [0, 360). y is reported for context; the planner only moves objects horizontally. Note: shop POIs in sidney_layout.json use the opposite yaw convention (TOWN_RULES §7); kit buildings face +z out of the front door.

## Removals (5)

| id | object | category | source | at |
|---|---|---|---|---|
| `scene/props/mailbox_post@-41.58,156.40` | mailbox_post (no data entry) | Mailboxes | `scene` scene Props/mailbox_post | (-41.58, 156.40) yaw 0° |
| `storybook/collider@-319.85,21.50` | cozy_shoprow_5 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[29] (old building box centred at -319.85,21.50) | (-319.85, 12.50) yaw 180° |
| `storybook/collider@-331.50,21.50` | cozy_shop_3 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[28] (old building box centred at -331.50,21.50) | (-331.50, 12.50) yaw 180° |
| `storybook/collider@-349.50,24.50` | cozy_apartment_0 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[27] (old building box centred at -349.50,24.50) | (-349.50, 12.50) yaw 180° |
| `storybook/collider@-367.00,21.50` | cozy_shoprow_2 (storybook kit on an old building) | Buildings | `storybook` sidney_layout.json colliders[26] (old building box centred at -367.00,21.50) | (-367.00, 12.50) yaw 180° |

## Notes on specific objects

- `storybook/collider@-319.85,21.50`: **Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.**
- `storybook/collider@-331.50,21.50`: **Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.**
- `storybook/collider@-349.50,24.50`: **Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.**
- `storybook/collider@-367.00,21.50`: **Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.**

## Limitations

- Old fences, low walls, trims and roofs baked into the merged chunk meshes (Ground_*, Buildings_*) are not selectable objects (TOWN_RULES RC1); reserved areas list only catalogued objects.
- The planner moves objects horizontally only; terrain height, collisions, navmesh and NPC routes were not re-evaluated for the proposed layout.
- Positions are the scene pivots. Where a post-build pass moved an object away from its data entry, matchDistance and sourcePose say by how much.
- Storybook buildings are a rule applied to old merged buildings: moving or removing one also involves the old building's collider box and cut triangles. Ask the user before a structural change.
- Some changed objects matched no data entry (prefix 'scene/'): find their producer before editing (TOWN_RULES §4).
- Protected Beacon Avenue transforms are affected: implement only with the user's explicit approval (TOWN_RULES §6.8).

## How to implement (for the AI assistant)

Follow `Docs/TOWN_PLANNER.md` (section *Implementing a proposal*) and `TOWN_RULES.md` (§0, §6, §9.1). In short:

1. Check compatibility: compare `baseline.dataHash` / per-file hashes and `baseline.sceneHash` with the current project. If they differ, re-resolve every id and report what changed before editing.
2. Resolve each change to its producer using `sourceKind`, `sourceFile` and `sourceRef` (table in the guide). Confirm the entry by id **and** original position; never by array index alone.
3. Apply only the listed changes in the authoritative data or rule (sidney_cozy.json, sidney_layout.json, sidney_plots.json, the named producer). Never edit only the saved scene, never delete chunk triangles, never add coordinate spot patches.
4. Preserve everything else. Report conflicts (unresolved items, protected objects, objects still inside reserved areas, rule violations from TOWN_RULES §5) before making assumptions.
5. Rebuild through the full pipeline (TOWN_RULES §9.2) and verify that the changes survive regeneration, e.g. by loading this proposal again in the planner: every applied change should now report the new position as the original.
