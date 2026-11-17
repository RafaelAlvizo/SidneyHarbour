# Player markers and map synchronization

## Root causes found
1. The HUD minimap only ever drew the local arrow; other players existed only on the phone atlas, so the two maps disagreed in multiplayer.
2. Each map picked a player's position by its own rule. The atlas drew you at `SidPlayer.transform.position` even inside a shop (rooms are staged far below the town), so in solo mode the marker jumped off the map when you went indoors; the online roster had a separate, fragile "last outdoor position" rule.
3. `SidPlayerIdentity.Player.Move` kept `HasPosition` after a player stopped being active, leaving frozen, outdated markers.

## Fix (system level)
- `SidMapMarkers.PlaceOnMap` / `LocalMapPoint`: one rule for every player on every map: inside a shop, the shop's street door; otherwise the real position. Used by the roster (`SidPlayerIdentity`), the atlas and the minimap.
- `SidPlayerIdentity.Move`: an inactive player has no position (no marker); interior positions go through `PlaceOnMap`.
- `SidHUD.SyncPlayerPins`: minimap badges for the roster, created on join, removed on leave, one per player, kept on the rim when out of view. The local player stays the blue arrow with view cone; others are teal person badges.
- The atlas local pin now uses `LocalMapPoint` (solo and multiplayer alike).

## Verification
- Multi-process test (`SidPlayerIdentityAudit`, host + visitor + late joiner + rejoin, LAN): PASS, 89 checks, including the new "minimap shows exactly the one remote player left" check. One earlier run failed only on the late joiner's 45 s start-up timeout and passed on re-run.
- `SidMapReadabilityAudit` in batch mode: 9 failures that are screen-size checks (no window in `-nographics`) and one "destination card labels do not cover clickable location markers"; not compared against a baseline.

## Solo test (`SidMapMarkersAudit`, `-sidneyMapMarkersAudit <dir>`; results in `solo/checks.txt`)
PASS, 34 checks, 0 failures, 0 errors: empty roster in solo; one marker for you on the minimap and on the phone map, no remote markers; three open/close cycles with no duplicates or leftovers; the marker follows a 65 m walk and moves while the map stays open; in The Stitchery and in The Bank the marker stays at the shop's street door (not at the staged room below the town, y -128 / -116) and on the atlas, and follows your real position again after leaving.

## Readability audit
`SidMapReadabilityAudit` run with a real window (no `-nographics`): **PASS, 0 failures, 0 errors**, including every screen-size check and "destination card labels do not cover clickable location markers" (`readability/checks.txt`). The 9 failures seen in batch mode (`-nographics`) were artifacts of having no window to lay out and measure; the code before these changes gave the same 9 there. Nothing in the map needed fixing.
