# House entry and Home Security verification

Verified October 29, 2026.

## Cause and correction

`SidPlayer.Update` treated every world position below Y = -60 as a fall and called `ResetToHome`. Online house interiors occupy separate slots, 500 metres apart vertically. Slot 0 worked, while deeper slots immediately sent owners and visitors back to their own front path. Pending owner rooms use still deeper slots and had the same problem.

The fall boundary now uses the loaded room's height minus 60 metres. Outside a room, the boundary remains Y = -60. Door destinations, server authorization, saved Home Security policies, and visitor action checks retain their existing behavior. An actual fall below a room still triggers recovery.

## Results

- Reproduced the old failure using the same runtime and test assets with the original absolute fall check: the host entered slot 0, while both joining owners failed to remain inside their own homes. The expected failures are in `baseline/`.
- The complete corrected house acceptance suite passed **548 checks with zero failures**, across three simultaneous LAN players and three distinct houses: P8, R_-10640_-12600, and R_-14820_-9548.
- All nine player-to-house combinations passed through the actual E door interaction. Each player remained in the requested interior, retained the correct server house membership, and exited to that house's street address.
- All three owners entered their own homes under Public, Friends only, Selected players, and Private settings. Solo entry also passed under every privacy setting after leaving Online Play.
- Houses had different visitor action settings during reciprocal visits. Server RPC checks correctly applied each selected homeowner's Decorate, Chores, Closet, and Other settings, including denying those actions independently.
- Public entry, denied nonfriend/private visits, selected visitor inclusion and removal, concurrent visitors, eviction on privacy changes, decorating validation and revocation, reconnect, and saved policy restoration after process restart passed.
- The production authorization helper passed a 2,560-decision matrix per test role covering all privacy modes, all 16 action-toggle combinations, owner binding, friend/nonfriend status, and selected/unselected visitors. Positive friendship cases use synthetic policy inputs; real account friendship lookup and Relay services were not exercised by these isolated LAN tests.
- All 142 scene plots have their frame, arrival point, and exit bound to their own room. Authored Solo room roots range from Y = -54 to -38; the old failures arise when Online Play moves rooms to deeper slots.
- Runtime scripts (193 files), the runtime editor configuration, and editor scripts (49 files) compiled without errors. See `compile-checks.txt`.
- The existing navigation regression passed all 17 checks with zero failures or errors: outdoor rescue, swimming, town boundaries, ledge clearance, and underground interior behavior. See `navigation-checks.txt`.

The per-role acceptance results are saved beside this report. The completed run is `LocalToolData/HouseSecurity/run-20261029-094609`.

## Reproduction

With an activated Unity editor, build and run the checked-in acceptance suite:

```powershell
& Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyHouseSecurityChecks.Build -LowMemory
& Tools/test_house_security.ps1
```

The Unity editor on this machine reports no valid license (exit 198), so a full editor rebuild could not run. Runtime acceptance used a separate copy of the existing Windows build assets, the current C# runtime compiled with Unity's bundled Roslyn compiler, and the installed Netcode IL postprocessors. The isolated test player is `LocalToolData/HouseEntry/Player/SidneyHarbor.exe`; the full suite was run with `Tools/test_house_security.ps1 -Exe LocalToolData/HouseEntry/Player/SidneyHarbor.exe`. Player saves were isolated from normal play. No serialized game assets needed modification.
