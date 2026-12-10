# Asset provenance

## Reference

The user's local `D:\WORK\NEW MONEXUS\StitchingGame` project supplied the core game loops, place names, and cottage design direction. Its web source and content were left intact.

## Poly Haven — CC0 1.0

Downloaded from the official Poly Haven API. No runtime API access is required. Powered by Poly Haven: https://polyhaven.com

- https://polyhaven.com/a/wood_floor_deck
- https://polyhaven.com/a/white_plaster_02
- https://polyhaven.com/a/cobblestone_floor_08
- https://polyhaven.com/a/red_brick_03
- https://polyhaven.com/a/denim_fabric
- https://polyhaven.com/a/sofa_03
- https://polyhaven.com/a/potted_plant_02
- https://polyhaven.com/a/jacaranda_tree
- https://polyhaven.com/a/painted_wooden_bench
- https://polyhaven.com/a/mid_century_lounge_chair

License: https://polyhaven.com/license

Exact downloads are recorded in `Reports/asset-sources.json` and `Reports/model-sources.json`. Source glTF files are preserved in `ArtSource/PolyHaven`. Blender conversion reduces polygon counts and preserves scan UV coordinates.

## Fonts — SIL Open Font License

- DM Sans: https://github.com/google/fonts/tree/main/ofl/dmsans
- Cormorant Garamond: https://github.com/google/fonts/tree/main/ofl/cormorantgaramond

License text accompanies each font in `Assets/Harbor/Resources/Fonts`.

## Original assets

The architecture and commissioned Blender prop library are original. The short click, stitch, reward, footstep, and quiet harbor-noise audio files are original synthesis from `Tools/fetch_fonts_audio.py`; they are not field recordings. No image-generation models were used.

## Development tools

Unity editor and runtime: https://unity.com/releases/editor/whats-new/6000.6.4f1

Blender: https://www.blender.org

Archive format research used the NSIS/NSISBI layouts, 7-Zip's NSIS parser, and these independently authored extractors: https://github.com/KokerZhou/NSISExtractor and https://gist.github.com/Slaynash/57b3a911e4da092e2b2664046700fe7d. Development tools remain outside the game build. No installer registry operations are executed by the project-local extractor.


## City expansion — CC0 1.0

Additional Poly Haven models: wooden_picnic_table, outdoor_table_chair_set_01, fire_hydrant, street_lamp_01, shrub_01, fern_02, coast_rocks_02, dutch_ship_medium. Additional surfaces: asphalt_02, grass_ground, brick_wall_04, grey_roof_tiles, concrete_pavement, sandstone_brick_wall_01. HDR sky: kloofendal_48d_partly_cloudy_puresky. Source pages use `https://polyhaven.com/a/<asset id>`. Full download URLs and license metadata are in `Reports/city-asset-sources.json`. Polygon-reduced game conversions are recorded in `Reports/city-mesh-budget.json` and `Reports/city-tree-budget.json`.

Characters and animation source: Quaternius, Universal Base Characters Standard and Universal Animation Library Standard, both free CC0 editions:
- https://quaternius.com/packs/universalbasecharacters.html
- https://quaternius.com/packs/universalanimationlibrary.html

The game uses Blender-edited clothing/materials and directly baked resident animations. The original license texts are preserved under `ArtSource/City/Quaternius` and included with the portable player. Download provenance is in `Reports/character-asset-sources.json`. No paid editions were used.

Recorded ambient audio and engine sample, all CC0:
- Harbor Ambience 1 by clif_creates: https://freesound.org/people/clif_creates/sounds/254125/
- Bird Park Ambience by nick121087: https://freesound.org/people/nick121087/sounds/234315/
- Racing car engine sound loops by domasx2: https://opengameart.org/content/racing-car-engine-sound-loops

The publicly available high-quality MP3 versions of the ambient recordings and original engine WAV are recorded in `Reports/city-audio-sources.json`. The harbor and park recordings crossfade by location; vehicles use spatial attenuation.

The city architecture, street layout, gazebo, fountain, bus shelter, market stalls, and distant headlands were authored for this project in Blender. The original 0.2 car models are retained in source; version 0.3 uses the adapted Kenney cars below. Editable sources are in `ArtSource/City` and generation scripts in `Tools`.

## By the Sea collection — version 0.3

- **Kenney Car Kit 3.1, CC0:** https://kenney.nl/assets/car-kit. Six vehicle styles are adapted in Blender, with shared physically lit materials, separate wheels, adjusted proportions, and bevelled edges. Original files and license are preserved in `ArtSource/City/Kenney`. The license is included in the portable game.
- **Poly Haven botanical scans, CC0:** https://polyhaven.com/a/flower_gazania, https://polyhaven.com/a/flower_ursinia, https://polyhaven.com/a/periwinkle_plant. These scans are arranged in Blender into flower beds, hanging baskets, and potted plants. Texture maps and alpha masks are preserved; polygon budgets are capped. Sources are under `ArtSource/City/PolyHaven`; license: https://polyhaven.com/license.
- Six resident presets reuse the Quaternius base rigs and hairstyles listed above. Relaxed clothing silhouettes, shoes, and wave/cheer clips are authored in Blender. Walking, idle, running, talking, sitting, dancing, working, and the base fishing pose use the free Universal Animation Library, baked onto each final rig.
- The coastal storefronts, cedar terraces, blue pier market, bandshell, Canadian flags, rope bollards, bicycles, café furnishings, sewing shelves, clothes rails, and gulls are original Blender work. The player references supplied by the user were used for visual direction only; their photographs are not distributed in the game.

Download records are in `Reports/cozy-asset-sources.json`. Fab's free catalogue was researched, including Mena Assets' free racing car at https://www.fab.com/listings/c59d52c0-c5e3-4291-8aa4-b0045bf82f8d. Fab rejected direct asset access with an HTTP 403 challenge. **No Fab asset was downloaded or included**, and no Fab license entitlement is claimed.

## Alex — supplied Meshy character

Alex uses the user's `Meshy_AI_Little_Trailblazer_1015201023_texture.fbx` export and its supplied base-color, normal, metallic, and roughness PNG maps. The source files are retained in `ArtSource/ImportedHero/MeshyOriginal`. This asset is user-supplied; the CC0 statements above do not apply to it. The original mesh topology and UVs are preserved, with a fitted skeleton for the game's humanoid animations. Its original textured face replaces the earlier approximate painted material regions and eye inserts. Metallic and roughness maps are packed into Unity's metallic/smoothness layout without repainting the artwork.

## Supplied Meshy town expansion

User-supplied exports preserved in `ArtSource/MeshyExpansion`: Coffee Shop Cutie (Poppy), Grandma Gardener (Hazel), Little Angler (Finn), The Kindly Craftsman (Cedar), Bandana Buddy, Cozy Road Trip, Harbor Haven, and `Meshy_AI__1015210644_part-segmentation.fbx` (cottage). The CC0 statements for other assets do not apply to these exports.

The four people's topology and texture UVs are retained, with fitted humanoid skeletons using the existing game animations. Buddy has a fitted procedural walking and tail rig. Dense prop meshes are simplified for the game; the untouched exports remain in source. Original colour/normal maps are used with packed metallic/smoothness maps. A vertex mask allows car panel and boat paint variants without tinting all of their details. The cottage export contains no UVs or texture maps; its temporary colours were explicitly approved by the user. NPC names, dialogue, and schedules were written for this integration.

## Microsoft Fluent Emoji: MIT License

The Harbor Arcade minigames show item art (spools, scissors, teacups, buttons and so on) that the original web games drew with system emoji. These pictures are the 3D set of Microsoft's Fluent Emoji, MIT licensed: https://github.com/microsoft/fluentui-emoji (licence: https://github.com/microsoft/fluentui-emoji/blob/main/LICENSE). `Tools/art_scripts/art/make_arcade_minigames.py` downloads them into `ArtSource/FluentEmoji` and resizes them into `Assets/Sidney/Resources/ArcadeGames/Emoji`.

## StitchingGame minigame kit

The Harbor Arcade games, their puzzle data and the painted scenes and notion cut-outs in `Assets/Sidney/Resources/ArcadeGames/Scenes` and `Notions` come from the team's StitchingGame "Parlor Arcade" minigame kit (`stitching-minigames-kit`), rebuilt natively in Unity.

## Pixelarticons: MIT License

The Map screen's glyphs (the pins' icons, the arrow, plus, minus, map pin, sparkle, check and person) are Pixelarticons by Gerrit Halfmann, MIT licensed: https://pixelarticons.com (licence: https://github.com/halfmage/pixelarticons/blob/master/LICENSE). They are the icon set of the approved Map design; `Tools/build_map_assets.py` holds the path data of the seventeen used and draws them into `Assets/Sidney/Resources/UI/Map/icon-*.png`.

## Map screen art

The illustrated town map and the ten building pictures in `Assets/Sidney/Resources/UI/Map` (`map.png`, `place-*.png`) are the Design Team's exports from the approved "Map v3" package (user-supplied; the CC0 statements above do not apply to them).
