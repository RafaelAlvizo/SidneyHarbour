# Landscaping validation

The saved town now checks plant footprints against level ground, road/curb boundaries, fences (including fences merged into ground meshes), buildings, other planting, and entrances. Public planting also avoids the footprints and approach paths of all permitted future house models. Rectangular beds follow the property's orientation. Where oversized decorative planting cannot fit, it is reduced proportionally and repositioned; objects and housing yard references are retained. Rooftop gardens and distant backdrop vegetation are excluded.

The previous camera fade switched an entire renderer to ShadowsOnly whenever the camera entered its expanded, cached bounds. It now clips only foliage fragments within 0.35 m of the camera lens. Trunks, crowns, shadow casting, and building renderers remain enabled. Per-renderer shader properties are initialized on Unity's main thread and cleared when the camera is disabled.

Validation in Unity 6000.6.4f1:
- 739 plant roots checked; zero unresolved placements.
- A repeat validation found zero moves, resizes, or grounding corrections.
- 35 decorative objects resized across the repair; no scene objects removed.
- Both affected shaders compile; close-camera renderer/shadow and property cleanup checks pass.
- All 53,959 serialized scene object IDs remain. The scene references the same asset GUID set; additional references only record overrides of an existing flowerbed prefab.
- Navigation rebuilt in place, retaining the navigation asset GUID and scene reference.

Evidence: validation.txt, plants.txt, and before/after screenshots.

Pending wall identification: beach-end.png shows the large gray side elevation of Coastal Threads, connected to the shop's roof. The wall has not been altered while confirmation of the requested wall is pending.


Final Windows build succeeded with zero build errors. The isolated live startup/home/traffic/taxi audit passed with zero runtime errors. Installed files match staged SHA-256 hashes; the original three save/settings files are unchanged.
