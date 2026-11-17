# Town map: all location markers + hover names

Root causes: (1) place names were printed permanently next to markers (by zoom level); (2) secondary markers (landmarks at priority 30,
apartments at 5) were hidden whenever the map was crowded, so The Bandshell, The Cove, Beacon Roundabout, the apartments, etc. vanished;
(3) the roundabout, The Wharf Cafe and the Harbour Noticeboard had no marker at all (only `postcard` POIs were pinned).

Fix: `SidMapMarkers.Landmarks` adds those POIs; landmarks/apartments/shops now use priorities 55/50/52 so they are never culled (they fan out
with a leader line); `SidMapView` prints no place captions (only player captions remain) and shows one tooltip (`UpdateTooltip`) while the
cursor rests on a marker; it follows the marker at any zoom/pan, stays inside the map, ignores the cursor over cards/drags.
Taxi stands and "Available" home lots stay dense-secondary (they reappear with zoom) and now also have tooltips.

Verification: `-sidneyMapLocationsAudit` (solo, 123 checks, 0 failures; stores, sights, fishing spots, duplicates, hover at 3 zoom levels,
no printed names) and `-sidneyMapMarkersAudit` (player markers). Marker data comes from the shared scene, so multiplayer clients get the same markers.
Run with `-batchmode -nographics`; not manually play-tested with a real mouse.
