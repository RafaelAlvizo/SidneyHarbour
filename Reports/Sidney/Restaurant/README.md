# The Harbour Lights · Restaurant & Bar (the dancing place)

The Harbour Lights, the town's Restaurant & Bar, replaces **Golden Lantern Kitchen**, the town's Chinese restaurant, on **Beacon Avenue** (north side, about x −82, z 12.5). It uses the same storefront lot, faces the same street and takes over the same role: the town's food place behind a door. Beacon Bakery, the town's only coffee shop, is unchanged.

## Where things live

| What | Where |
|---|---|
| Producer: building swap, street front, room, seats, zones | `Assets/Sidney/Editor/SidneyRestaurant.cs` (`SidneyPolish.Restaurant`, called from `NewShops` in every town build) |
| Name | `SidRestaurant.VenueName` ("The Harbour Lights"): the sign texture, the door, the map, the menu window |
| Install on the saved scene (idempotent) | Menu **Sidney Harbor → Install Restaurant & Bar (saved scene)**, or `-executeMethod SidneyHarbor.EditorTools.SidneyPolish.InstallRestaurant`, then `PlayerOnly` |
| Venue building kit | `Tools/art_scripts/art/make_buildings.py` `restaurant_house` → `Assets/Sidney/Town/Cozy/cozy_restaurant_0.fbx` (meta: `venue: true`, so the storybook pass never places it on a random lot) |
| Meshy models (converted) | `Tools/art_scripts/art/make_restaurant_props.py` → `Assets/Sidney/Restaurant/Models/` |
| Textures (maps, sign, chalkboards, paintings, window view) | `Tools/art_scripts/art/make_restaurant_textures.py` → `Assets/Sidney/Restaurant/Models`, `/Textures` |
| Raw deliveries and concept art | `ArtSource/RestaurantBar/` (`Concepts/` holds the 11 reference images) |
| Runtime | `SidRestaurant.cs` (interactions, venue music), `SidRestaurantLights.cs`, `SidRestaurantZone.cs`, `SidExtra.cs` (dancing townsfolk) |
| Shaders | `Sidney/DanceFloor` (the animated light on the floor), `Sidney/DiscoSpots` (mirror-ball sparkles) |
| Checks (written, not yet run) | Single player: `LocalToolData/restaurant-run.ps1` (`-sidneyRestaurantAudit`). Two players: `Tools/test_online_on_d.ps1 -Scenario restaurant` |

## What was built

**Exterior (`cozy_restaurant_0`, 8 × 14 m, two storeys)**
- Slate-blue walls with cream pilasters, cornice and dentils under a plum slate hip roof.
- A raised arched pediment carries the crossed spoon-and-fork medallion.
- Ground floor: an arched wooden double door with glass in a cream surround with a keystone, and two display windows under navy-and-cream striped awnings.
- Upper floor: three arched windows. The outer two have iron balconies with potted plants and trailing vines; the middle one has a flower box.
- Wall lanterns throughout.
- The sign over the door reads **"The Harbour Lights"**, with the approved **"Restaurant & Bar ♪"** beneath it. It sits: gold frame, bulbs, two gooseneck lamps, and a light at night.
- The display windows are shallow lit displays (rule WIN-2): curtains, fairy lights and a candlelit table for two.
- On the pavement (the generic green shop board and the bin that stood in front were taken out of the town data; the bin now stands at the kerb past the cherry tree):
  - the **Meshy dancing-couple A-frame** (the approved exterior sign asset)
  - a chalk menu A-frame
  - two wine barrels (bottles and a candle lantern on one, a plant on the other)
  - two floor lanterns
  - a doormat, the door, and the map badge

**Interior (18 × 13.5 m room, laid out as the approved floor plan)**
- **Dining:** seven round tables with cloths, plates, cutlery, wine glasses and candle lanterns. Each has four **teal Meshy dining chairs** (28 in total): four tables on the left, two along the right wall, one at the front right.
- **Bar:** the **curved Meshy bar counter**, six **Meshy bar stools**, brass taps, lemons and a till. Behind it, a back bar with three lit shelves of bottles, a mirror, a hanging glass rack, an espresso machine and a bartender.
- **Dance floor:** brass-edged parquet with animated coloured light (a turning sunburst, rings, wandering spot pools) and a turning mirror ball. The ball's sparkles drift over the walls and ceiling, and two coloured lights circle overhead. Three townsfolk are dancing.
- **Stage / music area:** a raised stage with a rounded front and three steps, deep purple curtains with a valance, and a lighting rig of six cans with colour-changing sweeping beams and two real spotlights. On it: the **Meshy drum kit**, the **Meshy acoustic guitar** on its stand, a speaker, a mic stand and hydrangeas. A "Live music · coming soon" chalkboard stands at the steps.
- **Atmosphere:**
  - four **Meshy drum-shade chandeliers**, each with a lit diffuser and warm light
  - brass wall sconces
  - a coffered beamed ceiling, cream plaster over dark wood wainscot, and a plank floor
  - three framed paintings and white hydrangeas
  - two **Meshy coat stands** (by the bar and by the door)
  - an entrance rug
  - curtained front windows looking out on the street at dusk
- **Music:** inside, the game plays its evening playlist, unless a minigame or the taxi has already chosen the music. It stops when you leave.

**Interactions (existing systems only)**
- Every chair and stool: **E · Sit**. A seat taken by a townsperson, or by another player online, says it's busy.
- Dance floor: **E · Dance** / **E · Stop**. This is the existing dance emote (key 3), so it syncs to other players.
- Bar: **E · Order**. This is the shop window the Golden Lantern used, now with the restaurant menu: clam chowder, fish & chips, seafood linguine, chocolate lava cake, sparkling lemonade, berry spritzer. All drinks are alcohol-free.
- Drum kit and guitar: **E · Play** says live music nights are coming soon. No unapproved gameplay is added.
- Zones for future gameplay (`SidRestaurantZone`): three dining zones holding the 28 chairs, the bar (stools and order point), the dance floor (its four dance points), the stage (the two instruments) and the entrance.

**Map:** a shop pin on the phone map and minimap ("The Harbour Lights"), the door badge, an activities entry "The Harbour Lights · dinner and dancing" with a music-note icon, and "Inside The Harbour Lights" while you're in it.

**Multiplayer:** the room is part of the shared scene like every shop, so any number of players can be inside together. Avatars, sitting and dancing sync through the existing player sync, and seats check for online players before seating you.

## Approved assets: all eight integrated

| Asset | Used as | Source → game triangles |
|---|---|---|
| Curved bar counter | The bar, 4.2 m long, 1.1 m high | 380k → 14k |
| Dining chair (muted teal) | 28 chairs | 191k → 4.2k |
| Bar stool | 6 stools, seat 0.76 m | 154k → 3.2k |
| Drum kit | On stage | 962k → 36k |
| Acoustic guitar | On stage, on its stand | 747k → 9k |
| Coat rack | 2 stands | 493k → 9k |
| Ceiling chandelier | 4 pendants | 693k → 16k |
| Exterior sign (two dancers, music notes) | A-frame by the door | 382k → 6k |

The deliveries were reduced to game budgets: 28 chairs at full detail would have been over 5 million triangles. Colour, normal and metallic/roughness maps are all kept, with roughness repacked as smoothness. Small props use 1024 px textures.

## Differences from the approved design

1. **Venue name.** The concept's sign only reads "Restaurant & Bar ♪". The venue is now named **The Harbour Lights**, with "Restaurant & Bar ♪" kept as the sign's second line.
2. **Interior bigger than the building.** The room is 18 × 13.5 m behind an 8 × 14 m facade, to fit the full approved plan. This is the same known debt as the Harbor Arcade (TOWN_RULES B14).
3. **Interior windows.** The concept shows arched windows with a night view on the side walls. Rule WIN-3 only allows interior windows that match the facade, so the room has two curtained windows on the front wall, either side of the door, matching the two display windows outside. Through them you see a painted dusk street; it does not follow the time of day.
4. **Awnings** are the town kit's striped scalloped awnings, not the concept's rounded domes.
5. **Not in the concept, added for the town rules:** stage steps (0.11 m risers, the interior step limit), so players can get onto the stage.
6. **Omitted:** the framed wall menu by the door (the pier is too narrow on an 8 m facade) and the concept's street lamp (Beacon Avenue already has its own lamps).
7. **Golden Lantern Kitchen** is gone, along with its red-and-gold room and dumpling menu. Its food items are kept so saved bags still know them; a leftover fortune cookie can still crack at the bar.
8. **Beacon Avenue facade change.** TOWN_RULES §6.8 protects Beacon Avenue facades unless asked. This lot was changed because the request asked to replace the Chinese restaurant.

## Missing assets (built procedurally instead, or still needed)

- **Built in code / Blender** (no delivered asset):
  - the building itself, the spoon-and-fork medallion and the facade sign board
  - round tables and cloths, place settings and candle lanterns
  - the back bar, bottles and glass rack
  - the stage, curtains, lighting rig, speaker and mic stand
  - the mirror ball and dance floor
  - the menu A-frame, barrels, floor lanterns, wall sconces, paintings and hydrangeas

  The design team may want Meshy versions of any of these, especially the tables, the back bar and the stage set.
- **Still needed for future gameplay:** a dedicated venue music track or live-music loops (the evening playlist stands in), table-service and band animations, and a bartender or waiter character.

## Status

- **Installed** in the saved scene with `InstallRestaurant`.
- **Player built** with `PlayerOnly`: 0 errors.
- **Tests not run yet** (per request): the automated single-player audit and the two-player online test are written but haven't been run.
