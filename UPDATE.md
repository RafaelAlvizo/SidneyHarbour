# Updating Sidney Harbour

Double-click **Global.cmd** in this folder.

## Once

Clone this project. Unity **6000.6.4f1** is expected at `../Toolchain/UnityPortable/Editor/Unity.exe` (the `Toolchain` folder beside this repo). If Unity is installed somewhere else, give `global fix.txt` to Codex, or create `global.local.txt` with one line: `UNITY_PATH=` and the full path to `Unity.exe`. That file is gitignored.

## When a teammate has pushed

1. Double-click **Global.cmd**.
2. If Unity has this project open, choose **Manual**, then **Close Unity**. Unsaved editor work is lost.
3. **Automatic** fast-forwards `SidneyHarbourMain` when your files are committed or set aside, rebuilds `Builds\Windows\SidneyHarbor.exe` in this folder when the game is behind, then opens that local exe. A build often takes several minutes.
4. **Manual** does one step at a time: status, close Unity, update, build this working tree, or play. **B** builds a branch you pick into this folder's `Builds\Windows`, then opens that local exe.

**Branch.cmd** still does that branch build on its own, if you prefer it to the menu.

## What stays on each machine

The `Builds` folder is not shared. Each person keeps their own build. Do not force-add `Builds` to Git.

## Command

Global calls the updater directly:

```powershell
powershell -ExecutionPolicy Bypass -File Tools\update.ps1 -FullPlayer
```

`-UnityPath` overrides the editor. `-Branch SidneyHarbourMain` is the default branch. `-FullPlayer` deletes `Library\PlayerDataCache` before the player build so Unity repacks the town.
