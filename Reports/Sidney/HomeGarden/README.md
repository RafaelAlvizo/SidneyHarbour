# Home gardens: one garden per house, two views

Branch `implement-expandible-garden`, 20 Nov 2026.

Every player house now has one garden. It is stored once, on the house's save record (`SidHouse.garden`), so it moves, gets renovated and goes online with the house. Two views are drawn from that one record:

| View | Where | Who sees it | Size |
|---|---|---|---|
| **Yard view** (`SidGardenYard`) | On the house's own lot, inside a low clipped hedge with a white rose-arch gate | Everyone in town | Fixed by the lot (largest clear lawn rectangle, at most 9 × 7 m). Never grows. |
| **Full garden** (`SidGardenSpace`) | Through a **garden door** inside the house. It is its own room (a `SidRoom`), placed high above the lot under the town's sky, sun and rain | Only whoever is standing in it (owner and admitted visitors) | 12 × 10 m to start, expandable to 28 × 22 m |

There is no second garden. Planting, watering, weeding, picking, decorating and expanding all change the same record. Both views redraw from it within half a second (`SidHomeGarden.Update` compares a fingerprint of the record).

## Design decisions (please confirm)

The ticket listed six decisions to confirm. Nobody answered them, so I took the defaults below. Each one is a small, contained change if you want something else.

1. **How the expanded garden shows outside: a simplified selection.** The yard shows as many mini beds as fit (scale 0.62). The beds furthest along come first, so ripe crops and blooms show, followed by the rest in bed order. It also shows one fruit tree if any grows, and up to four of the garden's ornaments, fountains first. Shaggy hedges, thirsty or watered soil, weeds and wilting show there too. Lots are only 13.2 m deep, so a house leaves about 0.3 m behind it. On most lots the yard view therefore sits in the **front garden beside the porch**. It stays clear of the house (its collider boxes, porch and steps plus 0.35 m), the front path, any driveway, the mailbox and a back door. It keeps 0.5 m from the lot's sides, 0.45 m from the back and 0.7 m from the pavement, and it only goes on level ground with nothing standing on it. It needs at least 1.6 × 1.3 m and prefers a squarish patch to a long strip. In a narrow yard the beds and ornaments shrink to fit (two smaller beds side by side rather than one).
2. **Sizes and limits:**

   | Level | Name | Size | Beds | Tree spots | Price |
   |---|---|---|---|---|---|
   | 0 | Starter garden | 12 × 10 m | 6 | 1 | free |
   | 1 | Cottage garden | 16 × 13 m | 15 | 2 | 250 |
   | 2 | Kitchen garden (adds the rain barrel) | 20 × 16 m | 28 | 6 | 500 |
   | 3 | Orchard garden | 24 × 19 m | 35 | 12 | 900 |
   | 4 | Grand garden | 28 × 22 m | 42 | 12 | 1400 |

   The garden only grows outwards, at the sides and the back. Every bed, tree spot and ornament keeps its place.
3. **Expansion costs coins** and only the owner can do it, from the garden plan sign by the patio.
4. **The way in** is a garden door with a glass light and a wreath. It goes on a free stretch of the house's back wall (the code prefers an outside back wall and the middle of a run). It avoids doors (with 0.5 m to spare), windows and the chore board, and is never placed in front of another doorway. The prompt reads "E · Go to the garden". The wall span and a 1.1 m strip in front of the door are kept clear for decorating. In the garden, "Go inside" leads back to the same spot.
5. **Connection to the house:** the garden's front edge is the **real model of your own house type**, turned so that its back wall faces the garden. The garden door sits on that wall; for House 2 and House 3 it is at their French doors. Hedges close the gaps where the garden is wider than the house. Beyond the hedges, three rings of the town's own trees and a meadow run to the horizon.
6. **Plants available from the start** (all in the shops now):

   | Plant | Type | Ready after | Regrows | Gives | Sold at |
   |---|---|---|---|---|---|
   | Lettuce | vegetable | 3 nights | no | 3 lettuce | Florist, Market (existing) |
   | Carrots | vegetable | 4 | no | 3 home-grown carrots | Market |
   | Cherry tomatoes | vine | 5 | every 2 | 2 tomatoes | Florist, Market (existing) |
   | Strawberries | berry | 4 | every 2 | 2 home-grown strawberries | Market |
   | Sweet peas | flower | 3 | no | 2 sweet peas | Florist (existing) |
   | Tulips | flower | 4 | no | 3 tulips | Florist |
   | Dahlias | flower | 6 | no | 2 dahlias | Florist (existing) |
   | Sunflowers | flower | 5 | no | 2 sunflowers | Florist |
   | Rose bush | bush | 5 | every 2, while trimmed | 2 roses | Florist |
   | Apple tree | tree (tree spots only) | 7 | every 3 | 3 home-grown apples | Market |
   | Pear tree | tree (tree spots only) | 8 | every 3 | 3 pears | Market |

   All produce is in the "Harvest" category, so the shops buy it like the community garden's crops.

### Rules of the garden
- A plant grows one step each night it was watered. A rainy day waters the first night.
- A plant left without water wilts after 2 dry nights: its colours fade and it droops. Wilting stops its growth but doesn't kill it.
- Weeds creep in overnight, in empty beds too. A bed with 2 or more weeds stops growing, and a weedy bed must be weeded before planting. Weeds follow the garden's own night count, so every screen gets the same weeds.
- A rose bush left untrimmed for 3 nights after it has grown stops flowering until you trim it.
- Hedges look shaggy after 4 nights untrimmed, both in the full garden and in the yard. You trim them from the garden plan sign.
- E on a bed or tree spot does the next useful thing, in this order: pick, pull weeds, trim, plant (opens a seed picker with what's in your bag), water. A grown rose bush or tree that only needs watching opens a small window where you can also dig it up.
- **Decorating:** press H in the garden to use the normal decorate mode. The tray only offers garden pieces: the department store's whole gardening section (fountains, garden seating and tables, the cherry tree, topiary and so on), Woods & Co.'s garden bench and birdbath, the lantern, the rocking chair, the bench and the two pot plants. The paint tab is hidden. Beds, tree spots, the patio, the path and the sign are kept clear. Ornaments are saved in the garden record and never in the house's furniture. A garden earns no cozy stars; those stay the house's.

## Permissions and multiplayer
- The host keeps every house's garden as part of that house (`SidSharedHouse.house.garden`), and the house snapshots carry it to every screen. Online protocol is now **SidneyOnline/13**.
- A gardening action is an RPC to the host (`SidNetPlayer.GardenActRpc`), bound to the sender's player. Before applying it with the same rules as solo play, the host checks:
  - the player is **in that house's garden** (and admitted to the house, for a visitor);
  - the house's existing visitor permissions allow it:

    | Action | Permission needed |
    |---|---|
    | Plant, dig up, decorate the garden | Decorate |
    | Water, weed, trim, trim the hedges, rain barrel | Do chores |
    | Pick | Other house interactions |
    | Expand | Owner only |
- Then it sends the new snapshot to everyone and the gardener's result (seeds used, crops gained, coins) back to them. Seeds come from the gardener's own bag and produce goes to whoever picks it.
- Being in the garden counts as being in the house: `HouseTick`, `HouseUseRpc` and `HouseEditRpc` use `InHouse`, which covers the rooms and the garden. If the owner closes the house or leaves, visitors are evicted from the garden as well.
- Decorating a garden uses the house's decorate transaction (draft, commit, host validation) with a `garden` flag. The host checks the ornaments against the garden's own plan (`SidHouseSecurity.ValidateGardenDecor`) and only copies `garden.decor`. Decorate drafts compare a new `SidSharedHouse.edits` counter instead of `revision`, so someone watering a bed meanwhile doesn't spoil a draft.
- Nights: solo, `SidWorld.Sleep` grows your garden. Online, only the host grows every player's garden (`SidNetPlayer.GardenNights`), and the owners' saves pick it up from the snapshots.
- Every screen builds each house's full garden at the same place (the house's online room slot), but switched off. It loads only on the screen of the player standing in it.
- If a garden that comes with a house has something the host can't accept, the host drops just that part (`SidGardenRules.Sanitize`). It never refuses the whole house.

## Files
Added (`Assets/Sidney/Scripts/Game/Garden/`):
- `SidGardenData.cs`: the record (`SidGardenData`, `SidGardenPlant`) and every rule (`SidGardenRules`): crops, levels, spot layout, `Apply`, `Night`, `Normalize`/`Sanitize`, permissions.
- `SidHomeGarden.cs`: one record per house view (`own` and other players' houses by id); lifecycle, sync, nights, interactions.
- `SidGardenSpace.cs`: the full garden room. `SidGardenYard.cs`: the yard view and its lot measuring (`Find`). `SidGardenDoor.cs`: the door inside the house. `SidGardenMesh.cs`: vertex-coloured beds, plants at every stage, weeds, trees and hedges. `SidGardenWindow.cs`: the seed picker, the tend window and the garden plan. `SidGardenArt.cs` with `Resources/HomeGarden/GardenArt.asset`: brings the town's hedge, trees, shrubs, flower clumps, grass and paver materials into the build. `SidGardenAudit.cs`: the in-game check.
- `Online/SidNetPlayerGarden.cs`: the host's gardening RPC and nights. `Online/SidOnlineTestGarden.cs`: the `garden` online scenario.

Modified:
- **Save, catalog and shops:** `SidData.cs` (`SidHouse.garden`, new seeds and produce, shop lists, normalize on load) and `SidWorld.cs` (`SidKind.HomeGarden`; nights in `Sleep`).
- **Player, camera and weather in the garden:** `SidHomeContext.cs` (`garden` flag), `SidPlayer.cs` (a garden counts as outdoors), `SidCamera.cs` (no ceiling clamp in a garden), `SidWeather.cs` (sun and rain in a garden) and `SidGame.cs` (no saved position in a garden).
- **Housing and decorating:** `SidHousing.cs` (own garden on spawn and despawn), `SidHouseSession.cs` (guest gardens, sync, yard on other players' houses, slots, removal), `SidHome.cs` (`SyncItems`; no cozy stars for gardens), `SidDecorUI.cs` (garden tray), `SidDecorPlacement.cs` (garden-only pieces and messages) and `Chores/SidChoreBoardSpot.cs` (not in gardens; avoids the garden door).
- **Online:** `SidHouseSecurity.cs` (owner check, `Allows`, `AskResult`, garden decorating, `ValidateGardenDecor`), `SidHousePolicy.cs` (`edits`), `Online/SidNetPlayerHouse.cs` (garden in `ReadHouse`, `InHouse`, garden decor commits), `Online/SidOnline.cs` (protocol 13), `Online/SidOnlineTest.cs` (dispatch) and `Tools/test_online_on_d.ps1` (`-Scenario garden`).
- **Other:** `Planner/SidPlannerTools.cs` (the grow cheat also grows home gardens) and `TOWN_RULES.md` (ownership row for the yard view).

## Missing assets (placeholders in use)
- **No 3D models for garden pieces.** The beds, every plant at every stage, the fruit trees, weeds, the yard hedge, the gate, the garden door and the sign are low-poly vertex-coloured shapes in the town's Sidney/Toy look (`SidGardenMesh`). Proper models from the Design Team would drop in per crop and stage.
- **No item icons** for the 7 new seeds and 7 new produce items. They use the procedural icons (seed packets and so on).
- **No new sounds.** The existing dig, water, pickup and chime sounds are reused.
- **Ornament prices:** the department store's gardening items still have `price: null` in Firebase. Until the Harbour Office prices them, players can only place ones they already own. That was already the case before this change.

## Verification (20 Nov 2026, after the Unity licence was renewed)
- **Compiles:** the runtime scripts (`LocalToolData/ChoresCheck/check.sh`) and the editor scripts (`LocalToolData/House1/EditorCheck/check.sh`) both compile with no errors. The PlayerOnly build succeeds.
- **Rules, outside Unity:** 54 checks pass against the compiled game scripts. They cover:
  - every level's spots lie inside the hedges, never overlap and keep clear of the patio, path and sign, and each level keeps every earlier spot in place;
  - planting rules for beds and trees, watering, rain, dry nights, growth to ready, and harvest amounts;
  - perennials, weeds blocking growth and weeding, rose trimming;
  - deterministic weeds, hedges, expansion prices (3050 in all), and plants surviving expansion;
  - the rain barrel, digging up, the permission mapping and clean-up of bad records.
- **In-game audit:** `LocalToolData/Garden/garden-run.ps1 [-Build]` passes **77 of 77, with no errors**. Screenshots are in `LocalToolData/GardenAudit`. It covers:
  - one garden per house;
  - the yard view inside the lot, off the house and off every neighbour;
  - every one of the town's **649 lot and house-type combinations** has lawn for a yard garden, and it stays inside the lot every time;
  - the garden door kept clear of furniture;
  - the full garden: outdoor light, a room of its own;
  - planting, watering, nights, thirst, weeds, roses, the fruit tree, harvests and hedges;
  - decorating with garden pieces only;
  - expanding to the Grand garden, with the lot, the yard and every plant's position unchanged;
  - the rain barrel, the evening lamp, the way back in, and save and reload.
- **Online:** `Tools/test_online_on_d.ps1 -Scenario garden` passes for both the host and the visitor. On the visitor's screen, the host's yard garden shows but its full garden isn't loaded. The visitor is refused from the street and at the private door, and is let in once the house opens. Through the garden door it sees the same lettuce, plants tulips with its own bulbs, waters, is refused picking and expanding, and places a bench. On the host's screen, all of that arrives in its own garden, its save and its yard. One night on the host grows the garden on both screens.
- **Nothing else broke** (all pass): House 1, House 2, House 3, NPC houses, the chore board, and online `homes`, `homes2` and `npchomes`.
- **Decorate-camera audit** (`decorcam-run.ps1 -Build`): 9 failures with the garden and 8 on `SidneyHarbourMain` without it (`618cc3e2`, the same audit on a baseline build). They are the same borderline kinds: one or two "jumpy" frames at 1.01–1.27× the allowed step, and 98% instead of 100% of the floor in view, scattered across the same rooms, with the counts moving by a frame or two from run to run. This was already there before the garden; it comes from main.
- Found and fixed while testing:
  - the interior garden door could land behind furniture (a kitchen counter): it now avoids furniture first;
  - a narrow yard could end up with no beds;
  - the town-wide lot probe was measuring the NPC placeholder designs instead of the houses players can build;
  - every bed was recreated whenever the hedges changed state;
  - "a Orchard garden" in two messages.
