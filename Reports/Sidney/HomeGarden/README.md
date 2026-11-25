# Home gardens: a garden behind the back door

Branch `implement-expandible-garden`. First version 20 Nov 2026; revised 24 Nov 2026 at the team's request.

A house with a back door of its own, **House 2 and House 3**, has a garden. Its own back door (the French doors) leads out into it, and the garden's door leads back in. House 1 and the kit cottages have no back door, so they have no garden.

The garden is stored once, on the house's save record (`SidHouse.garden`), so it moves, gets renovated and goes online with the house. It is its own space (a `SidRoom`, `SidGardenSpace`) placed high above the lot under the town's sky, sun and rain, so only the people standing in it see it.

## What changed in the 24 Nov revision
| Request | Done |
|---|---|
| Use the house's existing back door, no separate door | The interior's back door (`SidPlotInterior.backExit`) now reads "E · Go to the garden". It leads into the garden; the garden's "Go inside" leads back to just inside the French doors. The extra garden door that went on an interior wall is gone (`SidGardenDoor` deleted). Only House 2 and House 3 have a garden. From outside in town, the French doors still let you into the house as before. |
| Remove the outside garden view | The small hedged garden on the lot is gone (`SidGardenYard` deleted). Nothing of a garden shows in town; the town-rules row for it is removed. |
| An empty garden, laid out by the player | A new garden is an empty, freshly mown lawn: striped, with hedges, the house's back with its French doors, a small stone landing at the door, a few wildflowers at the foot of the hedges, and a lamp for the evenings. There are no preset beds, tree spots, sign, patio, path or rain barrel. Everything else is placed by the player in decorate mode (H). |
| Places to plant seeds | Three **planters** are new garden furniture in a new **Planters** tab of the decorate tray. That tab is offered in gardens only; planters are refused indoors with "That goes in the garden". Players place them anywhere on the lawn, move them (whatever grows moves along) or put them away (the plant goes with it). Walk up to one and press E to plant, water, weed, trim or pick. |
| Department store gardening items | The tray in a garden offers every gardening item from the department store (fountains, garden seating and tables, potted trees and so on), Woods & Co.'s garden bench and birdbath, and a few terrace pieces such as the lantern, rocking chair and pot plants. Indoor furniture is refused with "That belongs indoors". |
| Garden info and expanding without a sign | The info now lives in decorate mode. The header shows the garden's name, size and a size bar ("Starter garden · 12 × 10 m · 3 planters, 2 growing"). A **Grow garden · 250 coins** button sits in the tray's top row, for the owner only; it asks first, then the garden grows around you. Stepping into a garden shows a short note with its name and size. The very first time, a tip explains how to lay it out. |
| A pretty garden, good UI/UX | In decorate mode the house, the hedges and the nearest trees cut away like a room's walls, so the camera can look in from any side. The house's shadow stays, so the light doesn't jump. The planters have pictures in the tray, rendered from their models. |

### The planters
| Planter | Size | Takes | Price |
|---|---|---|---|
| Raised garden bed | 1.2 × 1.2 m | vegetables, flowers, a rose bush | 40 coins |
| Long flower border | 2.4 × 0.7 m | the same | 55 coins |
| Fruit tree plot | 1.7 m ring of stones | an apple or a pear sapling | 60 coins |

The plants, growth stages, watering, wilting, weeds, rose trimming, fruit trees and harvests work as in the first version, now per planter. The hedges no longer need trimming, and the rain barrel is gone; both were tied to the old preset layout.

### Sizes
The garden grows outwards at the sides and the back. Everything placed stays where it is, and the lot in town never changes.

| Size | Name | Lawn | Cost to reach |
|---|---|---|---|
| 1 | Starter garden | 12 × 10 m | free |
| 2 | Cottage garden | 16 × 13 m | 250 coins |
| 3 | Kitchen garden | 20 × 16 m | 500 coins |
| 4 | Orchard garden | 24 × 19 m | 900 coins |
| 5 | Grand garden | 28 × 22 m | 1400 coins |

## Multiplayer
- The host keeps every house's garden as part of that house, and the snapshots carry it to every screen. A visitor reaches it the same way the owner does: in through the front door, then out through the back door. Online protocol: **SidneyOnline/13**.
- **Decorating a garden** (planters and pieces) uses the house's own decorate transaction: a draft, the host's placement checks against the garden's plan (`SidHouseSecurity.ValidateGardenDecor`), then the commit. It needs the **Decorate** permission.
- **Gardening** is an RPC to the host (`SidNetPlayer.GardenActRpc`), sent with the planter's id. The host checks that the player is in that garden and that the house's permissions allow the action:

  | Action | Permission needed |
  |---|---|
  | Plant, dig up | Decorate |
  | Water, weed, trim | Do chores |
  | Pick | Other house interactions |
  | Grow the garden | Owner only |

- Seeds come from the gardener's own bag, and produce goes to whoever picks it. The host grows every player's garden overnight.

## Files
- `Assets/Sidney/Scripts/Game/Garden/`:
  - `SidGardenData.cs`: the record and the rules (crops, planters, sizes, every action, nights).
  - `SidHomeGarden.cs`: back-door entry, the planters' plants and prompts, the planter models and tray pictures, growing from decorate mode, sync and nights.
  - `SidGardenSpace.cs`: the garden room.
  - `SidGardenMesh.cs`: planters, plants at every stage, weeds.
  - `SidGardenWindow.cs`: the seed picker and the tend window.
  - `SidGardenArt.cs` with `Resources/HomeGarden/GardenArt.asset`: the town's hedge, trees, flowers and lawn.
  - `SidGardenAudit.cs`: the in-game check.
- Deleted in this revision: `SidGardenYard.cs` and `SidGardenDoor.cs`.
- Online: `Online/SidNetPlayerGarden.cs` (the RPC and nights) and `Online/SidOnlineTestGarden.cs` (the `garden` scenario).
- Touched elsewhere:
  - **Housing:** `SidHousing.cs`, `SidHouseSession.cs` (each copy's back door leads to its garden), `SidHouseSecurity.cs` and `Online/SidNetPlayerHouse.cs`.
  - **Decorating:** `SidHome.cs` (planter models), `SidUI.cs` (planter pictures), `SidDecorUI.cs` (Planters tab, garden header, Grow garden), `SidDecor.cs` (`Reframe`) and `SidDecorPlacement.cs` (garden-only and indoor-only pieces).
  - **Catalogue, player, camera and weather:** `SidData.cs` (planters in the catalogue), `SidWorld.cs`, `SidPlayer.cs`, `SidCamera.cs`, `SidWeather.cs` and `SidGame.cs`.
  - **Audits and town rules:** `SidHouse2Audit.cs` and `SidHouse3Audit.cs` (the back door now leads into the garden) and `TOWN_RULES.md`.

## Missing assets (placeholders in use)
- **The planters and plants are low-poly shapes** in the town's toy style (`SidGardenMesh`). Design Team models would drop in.
- **Planter prices** are set in code (40, 55 and 60 coins). The department store's gardening items still come from Firebase.
- **The new seeds and produce use generated icons.** The planters' tray pictures are rendered at run time from their models.

## Verification (24 Nov 2026)
- **Compiles:** runtime and editor scripts compile with no errors, and the PlayerOnly build succeeds.
- **Garden audit:** `LocalToolData/Garden/garden-run.ps1 [-Build]` passes **72 of 72, with no errors**. Screenshots are in `LocalToolData/GardenAudit`. It covers:
  - only House 2 and House 3 have a garden; nothing shows in town;
  - the French doors lead into the garden and back;
  - a new garden is empty;
  - decorate mode starts on the Planters tab; planters, a bench and a fountain go anywhere on the lawn; a sofa and anything on the landing are refused;
  - planting, watering, nights, thirst, weeds, rose trimming, the apple tree, harvests;
  - a planted bed moved keeps its tomatoes, and a border put away takes its tulips along;
  - Grow garden asks first, and growing to the Grand garden leaves the lot and every piece exactly where they were;
  - the evening lamp; planters are refused indoors; save and reload.
- **Online:** `Tools/test_online_on_d.ps1 -Scenario garden` passes for both the host and the visitor. The host lays out two beds and plants lettuce. The visitor is refused from the street and at the private door. Once the house is open, the visitor goes out through the host's back door, plants tulips with its own bulbs, waters, is refused picking and growing the garden, and places a bench. The host sees all of it in its own garden and save, and a night grows it on both screens.
- **Nothing else broke** (all pass):
  - House 1, House 2 and House 3; House 2 and 3 now check that the back door leads into the garden and back;
  - NPC houses and the chore board;
  - online `homes`, `homes2`, `homes3` and `npchomes`.
