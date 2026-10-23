# Trees clear of sidewalks

Default placement no longer allows a street tree to use paved curbside planting. The validator recognizes the generated M_Street* surface materials, checks the street plan, and samples the entire low-trunk footprint at 0.25 m spacing. It requires continuous grass/soil with an additional 0.6 m separation beyond the existing physical clearance. Small grass cutouts within a sidewalk are insufficient.

Nearest valid locations must also clear fences, other planting, entrances, and every permitted future house footprint/path. Tree sizes and scene objects are retained. The rule runs in both full scene generation and the existing-town environment repair.

The pictured tree beside the Mount Baker Avenue home moved from (-114.803, 0.150, 168.500) to (-114.803, 0.150, 169.250), farther into the lawn.

Validation:
- 328 town trees / wild trees touching the street plan checked.
- Zero unresolved positions after saving and reloading.
- A repeat repair makes zero moves or size changes.
- Scene object IDs and asset GUID set match the pre-repair scene.
- Navigation rebuilt in the existing asset; GUID retained.
- Distant forest scenery and rooftop planting are outside this sidewalk repair.

See before.png, after.png, validation.txt and repeat.txt.

Windows build succeeded; isolated startup/home/traffic/taxi audit passed with zero runtime errors. All 160 installed files match the staged build. The three original save/settings files are unchanged.
