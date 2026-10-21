# Updating Sidney Harbour

Everyone uses the same two clicks in this folder.

## Once

Clone this project. Unity **6000.6.4f1** is expected at `../Toolchain/UnityPortable/Editor/Unity.exe` (the `Toolchain` folder beside this repo). If Unity is installed somewhere else, run the command below with `-UnityPath`.

## When a teammate has pushed

1. Close Unity if this project is open.
2. Commit or set aside your own uncommitted work. Update stops when the project is dirty, so a pull cannot mix with local edits.
3. Double-click **Update.cmd** and wait. It pulls `SidneyHarbourMain`. When that branch has commits newer than your game, it rebuilds `Builds\Windows\SidneyHarbor.exe`. A build often takes several minutes. If the branch and the game already match, it finishes immediately.
4. Double-click **Play.cmd**.

Later clicks of **Play.cmd** open that same build. They do not pull. When someone pushes more work, run **Update.cmd** again, then use **Play.cmd**.

## What stays on each machine

`Play.cmd` and the `Builds` folder are not shared. Each person keeps their own launcher and their own build. If `Play.cmd` is missing, **Update.cmd** creates the standard one and leaves an existing one unchanged. Do not force-add `Play.cmd` or `Builds` to Git.

## Command

```powershell
powershell -ExecutionPolicy Bypass -File Tools\update.ps1
```

`-UnityPath "D:\Path\To\Unity.exe"` overrides the editor. `-Branch SidneyHarbourMain` is the default branch.
