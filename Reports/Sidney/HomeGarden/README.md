# Home gardens: a garden behind the back door

Branch `implement-expandible-garden`. First version 20 Nov 2026; revised 24 Nov 2026 at the team's request.

A house with a back door of its own, **House 2 and House 3**, has a garden. Its own back door (the French doors) leads out into it, and the garden's door leads back in. House 1 and the kit cottages have no back door, so they have no garden.

The garden is stored once, on the house's save record (`SidHouse.garden`), so it moves, gets renovated and goes online with the house. It is its own space (a `SidRoom`, `SidGardenSpace`) placed high above the lot under the town's sky, sun and rain, so only the people standing in it see it.

## 25 Nov revision 4: arrangements with pieces on tables, lanterns that light at night
**Lost arrangements, the cause found in the player's log.** Small changes were kept, but a real arrangement was lost on Done. `player.log` showed the host refusing it: `house: request 11 refused: It bumps into the ornamental Candle Lantern`.

The host checks every piece that changed against the finished layout. When it checked a table, it didn't count what stands on the table. So a rattan side table with a candle lantern on it "bumped into" its own lantern. Decorate mode had allowed it, because when you place or move a table, whatever stands on it moves with it. One refused piece sent the whole decorating back.

The garden audit now records the old check giving exactly the player's message, and the new one accepting it.

**Fix:**
- `SidHouseSecurity.CheckChanged` is now the host's one check for gardens and rooms (`ValidateGardenDecor` and `ValidateDecor`). What stands on a piece rides with it, as in decorate mode, and a piece's surface host is looked for in that home only.
- Before Done is sent online, `SidHouseSecurity.Precheck` runs the same check on this screen. If a piece couldn't stay, Done stays in decorate mode and says which piece and why ("The ... can't stay where it is (...). Move it a little, then click Done."). Nothing is thrown away.
- Growing or shrinking from decorate mode waits for that too (`Resizing`).

**Lighting at night:**
- `Garden/SidGardenLight.cs` (new): every lantern or lamp in a garden gets a warm point light at its flame. This covers the Ornamental Candle Lantern, the Iron lantern and anything in the Lighting tray group. The light eases in from dusk and fades out at dawn.
- The lanterns nearest the camera are drawn per pixel, so their pools on the lawn are smooth: 10 lanterns, or 6 on the lowest quality setting. The rest use Unity's cheaper lighting.
- `SidGardenSpace`: a soft, cool moonlight over the whole lawn at night, so the far corners read as a garden instead of black. The back-door lamp is now drawn per pixel too.
- Screenshots: `LocalToolData/GardenAudit/44-garden-night-lanterns.png` and `45-garden-night-table.png`.

**Verified:**
- The garden audit passes **93 of 93**. New checks cover a candle lantern on a side table, the host's check keeping it, every lantern lit at night, per-pixel lanterns and the moonlight.
- Online `gardenmine` on a copy of the player's save puts a candle lantern on the side table, moves the table with it and presses Done. The host keeps it, and it holds after a night, in the save and back home.
- Online `garden`, `homes2` and `gardenlate` pass.

## 25 Nov revision 3: decorating online while signed in
Arrangements were still lost after Done for a signed-in player hosting a town. The automated runs never lost one, because their house reaches the host the moment it is built.

**Cause.** A signed-in player's house reaches the host only after the host has checked the account, which can take a while. Until then the house is the player's alone, so decorating it, garden or rooms, is kept on that screen only. When the check finished partway through decorating, the host's copy of the house was the house as it was at that moment. Then:
- the snapshot that came back replaced the pieces being arranged;
- Done was never sent to the host (decorating had started without the host's copy);
- the host's next snapshot (a night, watering a bed, a visitor) put the garden back as it was. The save followed.

**Fix:**
- `SidHouseSecurity`: decorating your own home before the host has it is remembered, including the pieces taken from your bag. If the house is shared by Done, what you made goes to the host like any other decorating, checked the same way. If the host refuses, the bag is refunded.
- `SidHomeGarden.Sync` and `SidHouseSession.Apply`: a host snapshot that arrives while you are decorating that garden or those rooms leaves the pieces as you are arranging them. Plants, size and permissions still update. Done sends the arrangement.
- `player.log` now records each step: `decor: draft of / decorating ... locally / sending / the host kept / refused`, `garden: the host's record of our garden arrived` and `house: request ... refused`.

**Verified:**
- New online routine `gardenlate` (`LocalToolData/Garden/repro-run.ps1 -Script gardenlate -Save <a save>`) holds the house back from the host (`SidNetPlayer.TestHoldHouse`) as a slow account check does. It shares the house halfway through decorating, then moves more pieces and adds a bird bath. Before the fix it **failed** and lost the moves and the bird bath, as the player saw. After the fix it **passes**: the arrangement holds after Done, after the host's next snapshot, in the save and back home.
- New online routine `gardenmouse` arranges with a virtual mouse through the real decorate code (`SidDecor.TestMouse`). It drags pieces, clicks to pick up and set down, sets down a new piece from the bag and waits before Done. It passes. So do `gardenmine` and `gardenrepro`, run on a copy of the player's own save.
- Online `garden` (host and visitor) and `homes2` pass. The garden audit passes 88 of 88.
- The host-alone routines report one FAIL, "saw 0 remote avatar(s)". That check looks for other players, and these routines run with none.

## 25 Nov revision 2: rearranging is kept
Arranging the garden lost some moves. Decorate mode is click to pick up, click to set down. A player who drags a piece (press, move, release) left it stuck to the cursor. Their next click, on another piece, tried to set the first one down on top of that piece, which was refused. On Done the first piece went back to where it had been, without a word. Choosing something from the tray while holding a moved piece did the same.

Fixed in `SidDecor.cs`; indoor decorating gets the same fixes:
- **Drag and drop works:** press on a piece, drag it, let go, and it is set down there if it fits. A click without moving still picks it up, as before.
- Choosing another piece from the tray first sets down the one in hand, if it fits.
- Done and H set down a piece in hand where it fits. One that can't stay goes back to its place (a new one to the bag) with a note saying why. It is never silent.

Verified:
- The garden audit passes **88 of 88**. New checks cover choosing a tray piece with a moved bench in hand, and a bench held over the fountain going back with a note on Done.
- The online host repro now rearranges pieces (swaps two, moves a planted bed), presses Done, sleeps a night and leaves town. The arrangement holds on our screen, in the host's record and back home.
- Online `garden`, House 1, House 2 and the chore board pass.
- The decorate-camera audit shows only the same borderline smoothness and framing failures `SidneyHarbourMain` has.

## 25 Nov revision: pieces kept on Done, resizing
- **Pieces vanished after Done.** A piece chosen from the tray stays in your hand as a see-through ghost until you click the lawn. Clicking Done (or pressing H) while it was still in hand put it back in the bag. With the mouse over the Done button the ghost even sits still and green, so it looks placed. Now Done (and H) places a piece in your hand wherever it fits. One that doesn't fit goes back with the note "The ... didn't fit where it was, so it's back in your bag." A host-only online reproduction (`LocalToolData/Garden/repro-run.ps1`, routine `gardenrepro`) confirmed every Done is kept through the host's checks. That held across growing the garden from decorate mode and back in the solo town.
- **Smaller and bigger.** The decorate tray's top row in your garden has **Smaller** and **Bigger** buttons.
  - The garden remembers the largest size you've bought (`SidGardenData.unlocked`). Any size up to it is free to go back to, and only a size never had before costs coins (it asks first).
  - Shrinking needs the lawn it gives up to be clear ("Move or put away the 2 pieces near the edge first"). Nothing is ever thrown away.
  - If the garden shrinks around you, you're brought back in by the door.
  - The header shows the current size (SIZE 2/5).
  - Online, the change goes through the host as `SidGardenRules.Act.Resize` and is the owner's alone.
- Verified: the garden audit passes **83 of 83**. New checks:
  - Done places the piece in your hand;
  - Bigger asks first and charges 250 coins; Smaller is free; Bigger back up is free;
  - a piece on the extra lawn blocks shrinking until it's put away;
  - growing to the Grand garden is paid once (3050 coins in all); all the way down and up again is free.

  Also passing: online `garden` (host and visitor), the online repro, House 2 and House 3.

## What changed in the 24 Nov revision
| Request | Done |
|---|---|
| Use the house's existing back door, no separate door | The interior's back door (`SidPlotInterior.backExit`) now reads "E · Go to the garden". It leads into the garden; the garden's "Go inside" leads back to just inside the French doors. The extra garden door that went on an interior wall is gone (`SidGardenDoor` deleted). Only House 2 and House 3 have a garden. From outside in town, the French doors still let you into the house as before. |
| Remove the outside garden view | The small hedged garden on the lot is gone (`SidGardenYard` deleted). Nothing of a garden shows in town; the town-rules row for it is removed. |
| An empty garden, laid out by the player | A new garden is an empty, freshly mown lawn: striped, with hedges, the house's back with its French doors, a small stone landing at the door, a few wildflowers at the foot of the hedges, and a lamp for the evenings. There are no preset beds, tree spots, sign, patio, path or rain barrel. Everything else is placed by the player in decorate mode (H). |
| Places to plant seeds | Three **planters** are new garden furniture in a new **Planters** tab of the decorate tray. That tab is offered in gardens only; planters are refused indoors with "That goes in the garden". Players place them anywhere on the lawn, move them (whatever grows moves along) or put them away (the plant goes with it). Walk up to one and press E to plant, water, weed, trim or pick. |
| Department store gardening items | The tray in a garden offers every gardening item from the department store (fountains, garden seating and tables, potted trees and so on), Woods & Co.'s garden bench and birdbath, and a few terrace pieces such as the lantern, rocking chair and pot plants. Indoor furniture is refused with "That belongs indoors". |
| Garden info and expanding without a sign | The info now lives in decorate mode. The header shows the garden's name, size and a size bar ("Starter garden · 12 × 10 m · 3 planters, 2 growing"). **Smaller / Bigger** buttons sit in the tray's top row, for the owner only (see the 25 Nov revision). Stepping into a garden shows a short note with its name and size. The very first time, a tip explains how to lay it out. |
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
