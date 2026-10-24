# Interior polish: shops, closed shops and apartment lobbies

Covers the 24 rooms behind street doors: 7 shops, the 3 closed shops (Golden Lantern Kitchen, Harbour Homes Realty, Saanich Motors) and 14 apartment lobbies. House interiors use the cottage template. They were measured for their doors and arrival spots, and `SidInteriorNavigationAudit` already floods them with furniture placed; they needed no changes.

## What changed

- **Door wall.** It now has the chair rail and skirting the other three walls have, broken around the door casing. Every closed room also gets a mat inside the door, as the shops already had.
- **Back windows.** They're placed after the room is furnished, in the nearest stretch of wall with nothing in front of them. Before, the lobby lift was drawn over a window, and the Coastal Threads mirror and fitting room, the Fresh Market cabinets and the Woods & Co. dresser and bookcase stood in front of windows. The Market and Booktown back walls are fully shelved, so those rooms now have no back windows. Before, the windows there were hidden behind the shelves.
- **Settle (every room).** Pictures hang with their centre at 1.75 m. Before, they hung inside the crown moulding in all lobbies and at Woods & Co. Decor rests on the surface beneath it, and floor pieces stay inside the walls. Each piece's box collider is fitted to its model as it is turned. `Put` measures the world box at placement, which is inflated for turned rooms and wrong once a piece is rotated.
- **Harbour Homes Realty.** The waiting sofa stands beside the door, against the door wall. Before, it sat across the door, between the door and the arrival spot. The listing pictures face the room; they were drawn on the wall side of the boards, so the boards looked blank. The model house roof sits on the house; before, it floated 5 cm above it.
- **Plants.** The Beacon Bakery plant was inside a table group and the Booktown plant was inside the end of a bookcase. Both moved to the front corner away from the door. The lobby plants are square to the room and a plant's width from the walls; before, one went through the wall and into the clock.
- **Nothing to walk through.** 63 furnishings had no collider, so you could walk through them as if they were ghosts. Needle & Thread had its dress form, yarn baskets and spool wall like this. Elsewhere it was Booktown's back bookcases and globe, the Market's chilled cabinet, bread shelf and baskets, the Golden Lantern stools, the Saanich Motors balloons, the Coastal Threads mannequin and mirror, and the Bakery's coffee shelf. Every room now finds geometry at body height (0.15–1.75 m) with no collider under it and gives it a fitted box. The audit fails if any such geometry is left.
- **Seaside Florist.** The tall plant stood in the entrance; it now stands in the front corner. The hanging plants hung through the pendant lamps; they now hang over the flower stands along the walls.
- **Golden Lantern Kitchen.** The pendant shades ran through the paper lanterns, so the restaurant now has only the lanterns. Its lights are unchanged.
- **Woods & Co.** The extra vase and table lamp are removed. The dining table and nightstand models already carry their own posy and their own lamp and book, so the extra pieces stood inside them.

The same code runs in the town build (`SidneyPolish.Shops / NewShops / Apartments`, then `FinishRoom`) and as an in-place pass on the saved scene. Generated shell, listing and fittings meshes are overwritten where they are saved, so the scene keeps its references. The 48 room daylight meshes left unused are deleted; the shop-window strips at street level are kept. A repeat run leaves the scene file byte-identical: the pass refills its own meshes and reuses its own objects (mats, windows, colliders, the model roof) instead of making new ones.

## Commands

```powershell
# pass + audit (exits 1 if anything remains)
Tools\run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyInteriorPolish.ApplyAndValidate -LogDir Reports/Sidney/InteriorPolish
# audit only / renders (renders need -Graphics; they rewrite Assets/Sidney/Materials/SidneyPost.asset, so restore it after)
Tools\run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyInteriorPolish.Inspect -LogDir Reports/Sidney/InteriorPolish
Tools\run_unity_on_d.ps1 -Graphics -Method SidneyHarbor.EditorTools.SidneyInteriorPolish.ShotsAfter -LogDir Reports/Sidney/InteriorPolish
# in the built game
Tools\test_interior_navigation.ps1
```

## Validation

- `inspect.txt` is the audit run on the original scene (before the walk-through check existed): 160 problems. They break down as 56 windows blocked, 46 pieces through walls or colliders in walls, 17 rooms without a door mat, 16 pieces in the crown moulding, 16 pictures not at eye level, 7 piece-to-piece overlaps, 1 blocked entrance aisle, and 1 piece off its surface.
- `validation.txt` is the same audit after the pass, including the walk-through check: 0 problems in 166 rooms. It also confirms 24 street doors: you come out onto clear pavement, the prompt is at the door you see, the door leads to its own room, and the badge is present.
- `../InteriorNavigation/checks.txt` is from the rebuilt Windows player: PASS, 0 failures and 0 errors. The audit now walks through every shop and lobby door (25 including your house). In each room it checks clearance on arrival and that every counter, lift and exit is reachable with the real capsule. It also checks that all 69 free seats let you stand up onto clear floor, and that you come back out onto clear pavement at the door. It reports two pockets of 0.7 m² behind the counters of Woods & Co. and Coastal Threads that the player can't reach. Nobody arrives there; the editor flood, with no shopkeeper in the room, finds no sealed floor in either. `Tools/test_navigation.ps1` also passes.
- `before/` and `after/` hold renders of each room from the door and of the door from the back, plus close-ups.
