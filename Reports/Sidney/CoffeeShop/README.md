# Morning Tide Coffee House · the coffee shop

Morning Tide Coffee House replaces **Beacon Bakery** on **Beacon Avenue** (south side, x −119.8, front at z −12.55). It takes the bakery's lot, and it keeps the bakery's store id `cafe`. That means Rosa still runs the counter, her counter-shift minigame still starts from her dialogue, the menu (coffee, London fog, blueberry scone, sourdough) is unchanged, and the townsfolk who "go to the café" still find it.

## Where things live

| What | Where |
|---|---|
| Producer: building, street front, room, seats, zones | `Assets/Sidney/Editor/SidneyCafe.cs` (`SidneyPolish.Cafe`, called from `SidneyPolish.Run` on every town build) |
| Data | `sidney_layout.json` shop POI `cafe`: `label`, `"venue": "cozy_cafe_0"`, `"front"` (the facade line), `door`. The old building's six shell colliders were removed from the data. |
| Old building | Cut out of the merged chunk meshes. A full rebuild does it in `SidneyRebuild.Buildings` (venue lots). The saved scene does it in `SidneyRebuild.CutVenueLots` (3,056 triangles, meshes in `Generated/Venues`). |
| Install on the saved scene (idempotent) | Menu **Sidney Harbor → Install Morning Tide Coffee House (saved scene)**, or `-executeMethod SidneyHarbor.EditorTools.SidneyPolish.InstallCafe`, then `PlayerOnly`. `LocalToolData/cafe-run.ps1 -Install -Build` does both and runs the audit. |
| Name | `SidCoffeeShop.VenueName` ("Morning Tide Coffee House"): the door, the map, the menu window, Rosa's lines. The sign texture says "Morning Tide · Coffee House · Sidney Harbour". |
| Building kit | `Tools/art_scripts/art/make_buildings.py` `cafe_house` → `Assets/Sidney/Town/Cozy/cozy_cafe_0.fbx` (meta `venue: true`) |
| Room and furniture | `Tools/art_scripts/art/make_cafe_furniture.py` → `Assets/Sidney/CoffeeShop/Models/cafe_*.fbx`, `cafe_furniture.json` |
| Meshy models (converted) | `Tools/art_scripts/art/make_cafe_props.py` → `Assets/Sidney/CoffeeShop/Models/cafe_{espresso,latte,muffin,cookies,cake,hydrangea}.fbx` |
| Textures | `Tools/art_scripts/art/make_cafe_textures.py` → packed metallic/smoothness maps, the sign, the menu, the A-frame chalkboard, three coffee paintings, the rug and mat, the street seen through the windows (day and evening) |
| Raw deliveries and concept art | `ArtSource/CoffeeShop/` (`Concepts/` holds the 10 reference images) |
| Runtime | `SidCoffeeShop.cs` (interactions, the bell, the machine sounds, the window view), `SidCoffeeShopZone.cs` |
| Checks | Single player: `LocalToolData/cafe-run.ps1` (`-sidneyCafeAudit`). Two players: `Tools/test_online_on_d.ps1 -Scenario cafe`. |

## What was built

**Exterior (`cozy_cafe_0`, 12.5 × 17.6 m, between the apartment block and the yellow shop)**
- A dark walnut shopfront with two big display windows, panelled risers and walnut window boxes of greenery and yellow flowers.
- Caramel-and-cream striped scalloped awnings.
- A cream stucco portico with an arched walnut double door: glass panes, brass pulls, a gold threshold and a keystone. Wall lanterns sit either side, with a cream canopy on dark brackets and a lamp under it.
- A dark chocolate shingle mansard with two cream dormers. Each dormer has an arched window, a flower box, yellow flowers and trailing vines.
- In the middle, the arched cream frontispiece with the chocolate sign board, a gold rim, and a gold coffee cup with steam and sprigs of leaves in the arch. The sign face lights up softly at night.
- Display windows (WIN-2, a shallow lit display): two shelves with the Meshy strawberry cake and cookie stand, Meshy muffins, loaves, cupcakes, a hydrangea and fairy lights.
- On the pavement:
  - two terracotta planters of hydrangeas flanking the door
  - two rattan bistro sets with lattes and flowers (4 seats)
  - the chalkboard A-frame ("Good morning! Fresh coffee & warm pastries")
  - a "welcome" doormat
  - the door and its map badge

**Interior (11.8 × 9.8 m, 3.9 m high, inside the building's own footprint)**
- Shell:
  - honey plank floor
  - walnut wainscot with raised panels under cream plaster
  - walnut pilasters
  - the panelled walnut wall behind the counter
  - a beamed ceiling with twelve recessed lights
  - two front windows where the facade has its display windows (WIN-3), showing Beacon Avenue: by day, or with the lamps lit from 7 pm
- Coffee counter (4 m): the Meshy espresso machine, the strawberry cake, a vase of hydrangeas, two lattes, cup stacks, syrups, a tip jar, a bell and the register. Rosa stands behind it when she is working.
- Curved glass pastry case with:
  - croissants, doughnuts, cupcakes, fruit tarts and cake slices
  - Meshy muffins on the glass shelf
  - the Meshy cookie stand under a glass cloche, a cake and a plate of muffins on top
- Seating as the floor plan:
  - the lounge on the left as you come in: a caramel leather sofa, two cream tub armchairs, a coffee table and a rug
  - two round tables with tub armchairs in the middle
  - two square tables with bentwood chairs on the right
  - two window tables with bentwood chairs at the front
- Decorations:
  - a Meshy hydrangea and a latte on every table
  - six brass dome pendants
  - six brass sconces
  - eight framed coffee paintings
  - the arched menu board over the counter (the real menu, in chalk)
  - a wall shelf of bean jars and cups
  - four tall plants, plants on the window sills
  - a doormat
- Three townsfolk with a coffee (on the sofa, at a window table, at a square table).
- Atmosphere: a bell when you come in; now and then the espresso machine or the kettle, from the counter; the time-of-day music keeps playing.

**Interactions (existing systems only)**
- Every seat inside: **E · Sit**. That is 8 chairs, 6 armchairs and 2 places on the sofa. A seat taken by a townsperson, or by another player online, says it's busy.
- The 4 bistro chairs outside use the town's ordinary seat kind, so townsfolk sit there too.
- Counter: **E · Order**. This is the existing coffee shop window, with Rosa's menu.
- Pastry case: **E · Look**. Menu board: **E · Read**. Both answer with a note only. No new ordering is added, because ordering pastries is not approved gameplay yet.
- Zones for future gameplay (`SidCoffeeShopZone`):
  - Counter (order point and menu)
  - Pastry case
  - Tables (12 seats)
  - Lounge (4 seats)
  - Entrance
  - Patio (the 4 pavement seats)

**Multiplayer:** the room is part of the shared scene like every shop, so any number of players can be inside together. Avatars and sitting sync through the existing player sync, and seats check for online players before seating you.

## Approved assets: all six integrated

| Asset | Used as | Source → game triangles |
|---|---|---|
| Coffee machine (Golden Espresso Station) | On the counter, facing the room | 1.07M → 16k |
| Coffee cup (Latte Glow) | 11 cups: counter, tables, coffee table, bistro tables | 514k → 2.4k |
| Food 1: Blueberry Muffin | 9 in the pastry case and on top, 8 in the display windows | 711k → 1.8k |
| Food 2: Cookie Pedestal | On the pastry case under a glass cloche; in the right display window | 985k → 6k |
| Food 3: Strawberry Cream Cake | On the counter, on the pastry case; in the left display window | 522k → 6k |
| Flower decoration (Hydrangea Bouquet) | On every table, the counter, the coffee table, in the display windows; scaled up in the door planters | 3.5M → 8k |

The colour, normal and metallic/roughness maps are all kept, with roughness repacked as smoothness. The small props use 512–1024 px textures.

## Differences from the approved design

1. **Name.** The concept's sign reads "Coffee Shop · Sidney Harbour". The sign now reads **Morning Tide · Coffee House · Sidney Harbour**.
2. **Mansard instead of a full pitched roof.** The building sits in a row between taller neighbours, as in concept image 2. The roof is a steep mansard with a flat top, so it meets them cleanly. From the street it reads as the concept's roof with two dormers.
3. **No side windows inside.** The concept's interior view shows arched windows on the side wall. Both side walls are party walls, so under WIN-3 the room has windows only on the front wall, where the facade has them. The street seen through them is a painted view (day or evening), not the live street.
4. **Extra seating.** Two window tables with bentwood chairs were added at the front of the room, so it doesn't feel empty between the door and the tables. The concept leaves that area bare apart from plants.
5. **No parked car at the door.** A named venue's front is now a no-parking zone (`SidneyTownEnvironment.Parking`, `FrontsVenue`), so the yellow road-trip car that stood at the kerb in front of the door now parks about 10 m west, in front of the apartment block. On the saved scene this was applied with `SidneyTownEnvironment.RefreshParking`, and only that car moved.
6. **A second bistro set** stands on the pavement, so the townsfolk who used Beacon Bakery's four outdoor chairs still have four.
7. **Pastry case contents.** The concept's doughnuts, croissants, cupcakes and cake slices are modelled in the kit style. The Meshy muffins, cake and cookies stand alongside them.
8. **Pendant shades** are brass cones with a lit diffuser, a little flatter than the concept's domes.
9. **Beacon Avenue facade change.** TOWN_RULES §6.8 protects Beacon Avenue facades unless asked. This lot was changed because the request asked to replace Beacon Bakery.
10. **The phone map image** is rendered by a full town build, so it shows the old roof until the next full rebuild. The map pin and label already say Morning Tide.

## Missing assets (built procedurally instead, or still needed)

- **Built in Blender / code** (no delivered asset):
  - the building, the sign and its gold cup
  - the room shell
  - the counter and the pastry case with its pastries
  - bentwood chairs, tub armchairs, the sofa, tables, the coffee table
  - rattan bistro sets
  - pendants, sconces, frames and paintings, the menu board, the wall shelf
  - plants and planters, the A-frame, the cloche, the rug and mat

  The design team may want Meshy versions of the sofa, armchairs, bentwood chairs, pastry case and pendants in particular.
- **Still needed for future gameplay:** a barista character other than Rosa (the counter is unstaffed when she is off work), an ordering/purchase flow for the pastries and the latte, sitting-together social actions, and a dedicated café ambience track (the time-of-day music plays inside).

## Status

- **Installed** in the saved scene with `InstallCafe`. **Player built** with `PlayerOnly`: 0 errors.
- **Single player** (`LocalToolData/cafe-run.ps1`, `-sidneyCafeAudit`): **PASS, 90 checks, 0 runtime errors**. Coverage:
  - the sign in view from across the street; day and night shots
  - the door in and out
  - every aisle walked with the player's own controller
  - all 16 seats inside and the 4 outside: prompt, sit, stand and walk away; taken seats refuse
  - the pastry case and the menu board
  - Rosa walks in to work, and ordering opens her menu
  - zones, the window views by day and evening, the townsfolk still seated after going out and back in
- **Two players** (`Tools/test_online_on_d.ps1 -Scenario cafe`): **PASS on both sides**.
  - The host sits on the sofa and sees the visitor come in and sit at a table. That armchair is busy for the host.
  - The host's place on the sofa is busy for the visitor. Both go back out to Beacon Avenue.
- Note from the online test: sitting on a seat more than 3 m away in one step (only scripted tests do this; a player is within 0.9 m when E appears) gets clamped by the server's motion check, so the sitter ends up short of the seat. The test now walks up to the chair first, as a player does. The same pattern is in the Restaurant & Bar's online test, which fails today for that and other reasons; that was not changed here.
