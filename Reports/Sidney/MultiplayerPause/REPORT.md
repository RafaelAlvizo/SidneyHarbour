# Multiplayer pause menu

The pause menu previously set Unity's time scale to zero in every mode. The online town clock uses server time, so it continued while scaled physics, animations and other simulation stopped on the player opening the menu, including the host.

`SidMenu.ShowPause` now keeps time scale at 1 in an online session. The existing Paused mode still blocks local gameplay input and releases the cursor. Solo retains time scale 0. Resume retains the existing control and cursor restoration. Settings and Controls opened from the menu also preserve the running multiplayer simulation.

Validation on 2026-10-30:

- Runtime, editor runtime and editor assemblies compile without errors (197 runtime files, 49 editor files).
- Two actual Windows players over local LAN: 56 checks passed, zero failures (27 host, 29 visitor). Results are in `host-checks.txt` and `visitor-checks.txt`.
- Both host and visitor open the menu, Settings and Controls. Scaled time and an isolated falling Rigidbody keep advancing; the other player's replicated movement remains visible; local gameplay input is blocked; no local horizontal movement or teleport occurs; Resume restores controls and the locked cursor in the same session.
- Existing sleeping, morning synchronization, 2 am bedtime, return to the visitor's own day, ownership and avatar checks pass. After leaving multiplayer, Solo pause freezes both simulation time and the clock, and Resume restores gameplay.

Commands:

```powershell
python -B Tools/compile_check.py
python -B LocalToolData/HouseEntry/build_runtime.py --refresh-assets
& Tools/test_online_on_d.ps1 -Scenario night -Exe 'LocalToolData/HouseEntry/Player/SidneyHarbor.exe'
```

Raw run: `LocalToolData/Online/test/night-20261030-121447`. The player runtime was compiled using Unity's bundled compiler and Netcode IL postprocessors against the current Windows player's managed assemblies. This tested runtime was copied to the local Windows build, with the prior DLL backed up; hashes and paths are recorded in `windows-runtime-update.json`. No scenes or real player saves were changed. Relay was not exercised; both transports use the same pause-menu path.
