# Multiplayer room exploration and seating

Verified October 29, 2026.

## Cause and correction

The host used `Contains(position, .2f)` to track visitors. A positive margin shrinks each individual room rectangle, leaving gaps at internal doorways. For example, the living room and kitchen meet at local Z = 0.74, but this check accepted the living room only up to Z = 0.54 and the kitchen only from Z = 0.94. A visitor pausing there lost their authoritative house membership. Walking farther inside then looked like unauthorized entry and triggered eviction.

Action requests used an even larger 0.8-metre inset, rejecting legitimate approaches to seating near walls and partitions. Client-side current-home detection also excluded the bedroom's internal door threshold.

`SidHomeContext.ContainsInterior` now supplies a shared player-occupancy predicate with a small 20-centimetre tolerance. The host uses it for occupancy, interior actions, and decorating authorization; current-home detection uses it for closed rooms. This includes internal thresholds and positions beside walls without removing the existing floor and ceiling limits. The strict `Contains` geometry and placement clearances remain unchanged.

Entry permission, authoritative membership, and the requested action's Home Security permission are still required. Sitting retains its existing **Other house interactions** permission; owners retain full access. Furniture generation, sitting and standing behavior, seat positions, and multiplayer pose publication were not modified.

## Verification

The expanded `Tools/test_house_security.ps1` suite passed **1,394 checks with zero failures**, using three live LAN players and three distinct houses (P8, R_-14820_-9548, and R_-10640_-12600).

- All nine player-to-house combinations entered the selected interior, walked through the actual kitchen and bedroom doorways in both directions, and exited at the selected address.
- All **18 doorway pauses**, each lasting 3.5 seconds (longer than the entry grace period), retained the correct current home and authoritative house membership. Walking farther into the kitchen and bedroom did not evict anyone.
- All **54 existing seat interactions** were exercised, including chairs, an armchair, and both sofa seats. Another **81 interactions** used temporary real chair and sofa models in the living room, kitchen, and bedroom of each house. These loose fixtures never entered a save or inventory.
- All **75 permitted seating attempts** succeeded. All **60 restricted attempts** were correctly denied by the homeowner's Other permission while retaining entry access. Allowed seats published the seated pose, and standing restored normal movement.
- Houses used different action settings during reciprocal visits. Existing Public/Friends/Selected/Private policies, independent action permissions, revocation and eviction, decorating validation and rollback, reconnect, restart persistence, Solo owner access, and fall recovery also passed.
- Runtime scripts (195 files), the runtime editor configuration, and editor scripts (49 files) compiled without errors. See `compile-checks.txt`.

Per-role check files are saved beside this report. The complete run is `LocalToolData/HouseSecurity/run-20261029-130058`.

Validation used Unity's bundled Roslyn compiler and installed Netcode IL postprocessors with a refreshed, isolated copy of the current Windows assets. This verifies the current scripts in the actual multiplayer runtime; it does not produce a fresh editor-built release. Normal player saves and serialized game assets were not modified.

## Reproduction

With an activated Unity editor:

```powershell
& Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyHouseSecurityChecks.Build -LowMemory
& Tools/test_house_security.ps1
```

The isolated test player used here can be exercised with:

```powershell
& Tools/test_house_security.ps1 -Exe LocalToolData/HouseEntry/Player/SidneyHarbor.exe
```
