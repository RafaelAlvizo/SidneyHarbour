# Sidney Harbour Department Store: implementation report

Status: implemented and installed in the saved scene. Play-mode audit in the built player: **PASS** (see Verification). The five sections can be walked to, each opens its own full-screen shop with E, every catalog is empty, and closing gives the controls back on the same spot.

## Placement (the town-plan export)

- The placement file (`town-plan.townplan.json`, captured from this branch's scene on 2026-11-16; its hashes were not re-checked) removes three storybook kits on the south side of Beacon Avenue's west end: `cozy_shop_3` (x −269.8), `cozy_shoprow_2` (x −259.8) and `cozy_shoprow_4` (x −249.0), front line z −12.5, yaw 0. These are protected Beacon Avenue facades (TOWN_RULES §6.8); the ticket's instruction to follow the file is the approval.
- The store takes their three lots: building `cozy_dept_0`, front-wall centre at **(−259.0, −12.5), yaw 0** (faces the avenue, +z), 31.2 m wide (x −274.6 … −243.4) and 17.8 m deep, the old lots' line and depth. The tall apartment block to the west (its box ends at x −274.8) and the street lamps stay.
- How it was applied (TOWN_RULES §9.1, as the Stitchery and the Bank): in `sidney_layout.json` the three old layout boxes (`colliders[70..72]`, matched by centre and size) and the old shops' a-board (`props`, at −259.7, −11.1) are gone, and a shop POI `dept` with `"venue": "cozy_dept_0"` takes the lots. No storybook kit is put on the lots any more, and `SidneyRebuild` cuts the old buildings from the merged chunks through the venue-lot mechanism (`CutVenueLots`; `eaveCut 0.4` for the old eaves). The installer removed the three kits, their shell colliders and the a-board from the saved scene (`install.txt`).
- BLD-1 (`shots.txt`): all footprint samples read "Pave", the same inherited result the Library recorded (B23 in TOWN_RULES: the surface plan marks these shop lots as pavement). Nothing stands on the pavement except the canopy and awnings (bottom edges 3.7 m and up), two potted trees and two benches against the facade.

## The building (no exterior image was given)

The design images show interiors only, so the facade is drawn in their palette: a peach ground floor with **six lit display windows** (WIN-2: shallow displays of real goods, never a room), under awnings in the sections' colours with their names on the valances (Gardening, Cleaning, Grocery, Appliances, Furniture, Bedroom); a **recessed glass entrance** under a rounded terracotta canopy with lanterns; a honey sign band; a cream upper floor with six windows and flower boxes; **the store's cloud sign** ("Sidney Harbour / Department Store", the same cloud as the section signs) over the entrance; a white cornice and a raised parapet with a medallion. The side-street (east) wall has windows, matching the gardening windows inside (WIN-3).

## The sales floor

One open floor (30 × 22 m, below the town at y −140, as every venue room), laid out after the five images, the grocery image (5) giving the overall arrangement: salmon tiles, peach walls, honey beams, bronze dome pendants, framed landscapes, a cloud sign over each section.

| Section | Where | What (from its image) |
|---|---|---|
| **Grocery / Food** | the middle, first thing you see | produce stand of fruit crates (apples, cherries, oranges, grapes) with jars and boxes below, curved shelves either side, a gondola of jars behind, gold planters, bananas, kale, spinach, baguettes, cookie platter, olive rug, the sign on two posts |
| **Furniture** | right wall | bedroom (bed, nightstands, lamps, glass cabinet), dining set (table, six olive chairs, sideboard), leather-sofa living room (trunk table, green armchair, knitted pouf, floor lamp), cream-sofa living room (coffee table, grey loveseat, side tables, lamps), bookcase, rugs |
| **Appliances** | back wall, right | two washers under a cabinet, towel shelf, French-door fridges, two ranges under a chimney hood, small-appliance hutch; two display counters (stand mixer, air fryer, toaster, blender, microwave, coffee maker, kettle); floor models (fridges, range, washers) on a platform |
| **Cleaning** | back wall, left | shelves of pastel jugs and sprays, the mop corner with buckets, a display table and an oval counter on a beige rug, a double-sided gondola |
| **Gardening** | left wall, three windows | tool pegboard, hand-tool board with pruners and hose reel, shelves of seeds and soil and of terracotta pots, potted flowers under the windows, garden table on a green rug (watering can, seed rack, gloves, flowers), round display |

Entrance: checkout counter, stack of baskets, potted trees, featured displays. Walkability (`shots.txt`, the player's capsule flood-filled from the door): every shop point and the exit reachable; aisles at least 1.4 m.

## Shopping

- Each section has one shop point (`SidKind.DepartmentStore`, id = section) in the aisle in front of its main display, under its sign, at least 6 m from the next. The HUD prompt reads **[E] Shop · Furniture** (the game's usual key badge plus verb; "Shop" is `SidDepartmentStore.ShopVerb` if the wording should change).
- E opens **one reusable full-screen page** (`SidDeptShop`) for that section only: a top bar with the store name, the breadcrumb and a round close button; the section's banner (its cloud sign, name, tagline); an item count and sort pill; the product grid (cards are built from the catalog: picture, name, price; a click raises `SidDeptShop.ItemChosen` for the buying gameplay to come); while the catalog is empty, **"No items available yet"**; a large **Close** button and an Esc hint.
- The page goes on the game's window stack, so the game is in Window mode: the character does not move, the HUD and camera rest, the cursor is free. Close, the cross or Esc shut it and return to play on the same spot and facing.
- Catalogs (`SidDeptCatalog`): five sections, each with its own empty item list, ready for items (`SidDeptCatalog.Add(section, item)`).

## Assets

- **Delivered Meshy models used (all 30)**: cream sofa, leather sofa, grey-blue loveseat, green armchair, knitted pouf, olive dining chair, bed, indoor tree pot, leafy plant, trailing plant, pink hydrangeas, wicker basket, washing machine, stand mixer, air fryer, coffee maker, copper blender, electric kettle, mop, soap brush, watering can, hose reel, garden gloves, pruners, bananas, grapes, kale, spinach, baguettes, cookie platter. Converted by `make_dept_props.py` (turned to face +Z, real-world size, decimated to 2–14 k triangles from 0.3–2 M, textures resized and metallic/smoothness packed by `make_dept_textures.py`).
- **Made for the store** (`make_dept_furniture.py`, Blender, the town kit's style): stocked shelving for cleaning, grocery, seeds, pots and towels; small-appliance hutch; bookcase; glass cabinet; sideboard; nightstand; coffee, trunk, round and square side tables; table and floor lamps; dining table; hydrangea vase; books; French-door fridge; range; chimney hood; microwave; toaster; wall cabinet; display counter; oval counter; round display; checkout; mop station; two pegboards with tools; pot stack; four potted flowers; seed rack; toolbox; soil bag; hose coil; garden table; produce stand; curved grocery shelf; gold planter; dome pendant; downlight; six cloud signs. Textures (`make_dept_textures.py`): the sign faces, the shop window's badges and icons, four landscape paintings, four rugs, the side-street window views.
- Deviations: the images' many product labels are simple coloured shapes; there are no washing powder boxes with art, seed packet pictures or jar labels with text; furniture lamps and paintings are generic; the exterior is my design (no reference). The room is larger than the building outside, as every venue room.

## Verification

| Check | Result |
|---|---|
| Install on the saved scene (`Sidney Harbor → Install Department Store`, `SidneyPolish.InstallDeptStore`), idempotent | OK, run four times (`install.txt`) |
| Review renders and walkability (`SidneyDeptStoreShots.Run`; `shots/`, `shots.txt`, `walk-map.txt`) | every shop point and the exit reachable from the door with the player's capsule |
| **Unity editor Play Mode** (`SidneyDeptStoreShots.PlayModeAudit` + `-sidneyDeptAudit`; `audit-playmode/checks.txt`) | **PASS, 95 checks, 0 failures, 0 errors** |
| Built player (`LocalToolData/dept-run.ps1 -Build`, `-sidneyDeptAudit`; `audit-single/`) | **PASS, 95 checks, 0 failures, 0 errors**, with screenshots of each prompt and each shop |
| Full town rebuild from scratch, `SidneyValidate`, the other venues' audits, the online test | **not run** (as for the Library, Bank and Stitchery, the change was applied with the venue installer; `SidneyPolish.Run` calls `DeptStore(portals)`, so a rebuild produces it too, untested) |

What the audit does, in the running game: checks the placement (front line (−259.0, −12.5), yaw 0), that the three removed buildings are gone and the apartment block and eight other stores remain, the sign is in view from across the avenue; goes in through the street door; then **walks the player with its own controller and collision** from the door to grocery → furniture → appliances → cleaning → gardening, and at each: the "Shop · section" prompt shows; E opens that section's shop and only that one; the page fills the screen, shows the section's name and "No items available yet" with no cards, the Close button and the cross are visible; the game is in Window mode with gameplay input off and the cursor free; the character does not move and a second E opens nothing more; Close, the cross or Esc (each used) shut it; the player is on the same spot facing the same way, input is live, and the player walks on at once. Then the zones, the five separate empty catalogs, the windows, and the door out.

## Shared code touched

- `SidWorld.cs`: `SidKind.DepartmentStore` (appended at the end of the enum, so saved values don't shift).
- `SidneyPolish.cs`: one call, `DeptStore(portals)`, in the town build.
- `Tools/run_unity_on_d.ps1`: an optional `-NoQuit` switch (leaves out `-quit`) so a method can run Play Mode and exit the editor itself. Default behaviour unchanged.
- `SidTitleFx.cs`: one line. `GetComponent<CanvasGroup>() ?? AddComponent` never added the component in the editor (Unity's fake-null), so the title screen threw three MissingComponentExceptions in editor Play Mode; now `TryGetComponent`. Players were not affected.

## Files

- Data: `Assets/Sidney/Resources/sidney_layout.json` (3 colliders and an a-board removed, `dept` POI), `sidney_buildings_meta.json` (`cozy_dept_0`), `Assets/Sidney/Scenes/Sidney.unity` (backup of the scene before: `LocalToolData/Dept/Sidney.unity.before`).
- Editor: `SidneyDeptStore.cs`, `SidneyDeptStoreFront.cs`, `SidneyDeptStoreRoom.cs`, `SidneyDeptStoreShots.cs`.
- Runtime: `SidDepartmentStore.cs`, `SidDeptShop.cs`, `SidDeptCatalog.cs`, `SidDeptZone.cs`, `SidDeptStoreAudit.cs`.
- Art: `Tools/art_scripts/art/make_dept_props.py`, `make_dept_furniture.py`, `make_dept_textures.py`; output in `Assets/Sidney/DepartmentStore/` (Models, Textures, Materials), `Assets/Sidney/Resources/DepartmentStore/` (sign faces, badges, icons for the shop page), `Assets/Sidney/Town/Generated/DepartmentStore/` (baked meshes).

## Re-running

- Models: `blender -b --factory-startup -P Tools/art_scripts/art/make_dept_props.py -- "<store assets folder>" <repo>` (about 3 minutes a model; `LocalToolData/Dept/props-par.sh` runs four Blenders), `... make_dept_furniture.py -- <repo>`, then `python Tools/art_scripts/art/make_dept_textures.py "<store assets folder>" <repo>`.
- Scene and checks: `LocalToolData/dept-run.ps1 [-Install] [-Shots] [-Build] [-Name <folder>]`; editor Play Mode: `Tools/run_unity_on_d.ps1 -NoQuit -Graphics -Method SidneyHarbor.EditorTools.SidneyDeptStoreShots.PlayModeAudit -ExtraArgs -sidneyDeptAudit,<dir>,-deptExitEditor,-deptQuick`.
- To try it by hand: Play, walk to the west end of Beacon Avenue (south side, next to the tall apartment block), E at the glass doors.

## Items, shop interface and Firebase catalog (ticket 2)

The store now sells 111 items, one per reference image in `SidneyHarbour/department store assets` (115 images, 4 exact duplicates in `Bedroom/Decor/Appliances`). The full inventory with every Firebase id, name, section, category and asset reference is **`Docs/DEPARTMENT_STORE_ITEMS.md`**; the Firebase records are **`Docs/firebase/store_items.seed.json`**.

| Section | Items | From the design folders |
|---|---|---|
| Furniture | 78 | Bedroom, Living Room, Kitchen and Stitching Room: beds, seating, tables, storage, lighting, decor, windows, utensils |
| Appliances | 14 | every *Appliances* folder (sewing machine, iron, ironing board, dehumidifier, TV console, diffusers, ceiling fans, ranges, fridges, microwave, fireplace) |
| Gardening | 19 | Garden (decor, plants and trees, fountains, seating, tables) |
| Cleaning, Grocery / Food | 0 | no reference images were given; their shops still read "No items available yet" |

Decisions: images showing a matching pair (two table lamps, two lanterns, two armchairs) are sold as one piece. Scenes with accessories (a desk with a lamp and books, a vanity with roses) are one item including the accessories. The porch swing got a matching wooden A-frame so it stands on its own. The three-tier fountain is 2.3 m tall to fit under a ceiling. Hanging pieces (ceiling fans, pendants) are placed in decorating mode by picking the floor under them; the game lifts them to the room's ceiling (`SidDeptCeilingMount`).

**Assets.** Every item is a procedural Blender model in the town kit's cozy style (`Tools/art_scripts/art/make_dept_items.py`, builders `dept_items/b_*.py`, helpers `dept_items/common.py`, the master list `dept_items/spec.json`), real-world size, 286–12.8 k triangles (580 k in all), vertex-coloured shared materials. Flat printed art that cannot be modelled (embroidery, quilt prints, window views, plaques, rug patterns, displays) uses 38 small textures cropped from the reference images (`dept_items/tex_*.py` → `Assets/Sidney/DepartmentStore/Items/Textures`). Unity: `SidneyDeptItems.Install` (menu *Sidney Harbor → Department Store → Install Items*) imports the models, maps materials, saves `Assets/Sidney/Resources/DepartmentStore/Items/<id>.prefab`, renders `Previews/<id>.png` in the game's lighting and writes the runtime manifest `Resources/DepartmentStore/dept_items.json`. Report: `items-install.txt`.

**Shop interface** (`SidDeptShop`). E at a section opens its page: filter chips by room and category, a grid of cards (preview, name, price or "Price coming soon"), and a detail panel (large preview, room · category, description, price, owned count, Buy). Buy is enabled only for an active item with a valid price the player can afford: coins are spent (`SidState.Spend`), the item goes into the bag under its id, and it is placed at home in decorating mode (H) like any furniture. Beds sleep, sofas and chairs seat, ranges cook, the sink cabinet washes up, the sewing pieces sew, the wardrobe changes clothes.

**Firebase** (`SidDeptCatalog`, `SidDeptCatalogSync`). Records live at `sidneyHarbor/store/items/<itemId>` (Realtime Database, the game's branch). Read is public; write is staff (`admin/roles/<uid>/level >= 2`) or the Harbour Office's Cloud Functions. The shop reads the catalog when it opens and every 20 s while open, and keeps the last good copy (`sidney_dept_catalog.json` in the save folder) for offline play. `active: false` hides an item, deleting a record removes only that item, `price` must be a whole number ≥ 1 (missing / null / 0 / text = no price, not purchasable), and `name`, `description`, `room`, `category`, `section`, `sortOrder` override the game's own. Until the catalog is in Firebase the shop shows the build's items with no prices. **To do on the admin side**: copy the `store` block of `Docs/firebase/database.rules.json` into `SidneyAdmin/database.rules.json` and deploy, then load the records (import `store_items.seed.json` at `sidneyHarbor/store/items` while the node is empty, or `node Tools/firebase/seed_dept_store_items.mjs --database-url …`, which never overwrites prices or edits).

Shared code touched: `SidData.cs` (one line: `SidDeptItems.AddToCatalog` at the end of `SidCatalog.Load`), `SidHome.cs` (`Prefab` falls back to the store's prefabs; `Functional` gives store pieces their use), `SidUI.cs` (`ItemIcon` falls back to the store preview). Re-run: `python Tools/art_scripts/art/dept_items/textures.py .`, `blender -b --factory-startup -P Tools/art_scripts/art/make_dept_items.py -- .`, `LocalToolData/dept-items.ps1` (Unity install), `python Tools/firebase/dept_store_catalog.py .` (seed + inventory), `LocalToolData/dept-run.ps1 -Build -Name <folder>` (player + audit with a stand-in catalog file).
