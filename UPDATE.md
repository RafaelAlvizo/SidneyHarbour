# Updating Sidney Harbour

Double-click **Global.cmd** in this folder.

## Once

Clone this project. Unity **6000.6.4f1** is expected at `../Toolchain/UnityPortable/Editor/Unity.exe` (the `Toolchain` folder beside this repo). If Unity is installed somewhere else, give `global fix.txt` to Codex, or create `global.local.txt` with one line: `UNITY_PATH=` and the full path to `Unity.exe`. That file is gitignored.

## When a teammate has pushed

1. Double-click **Global.cmd**.
2. If Unity has this project open, choose **Manual**, then **Close Unity**. Unsaved editor work is lost.
3. **Automatic** fast-forwards `SidneyHarbourMain` when your files are committed or set aside, rebuilds `Builds\Windows\SidneyHarbor.exe` in this folder when the game is behind, then opens that local exe. A build often takes several minutes.
4. **Manual** does one step at a time: status, close Unity, update, build this working tree, or play. **B** builds a branch you pick into this folder's `Builds\Windows`, then opens that local exe.

**Branch.cmd** also supports local-only branches and asks whether to open the result.

### Building a branch

Choose **Manual > B** in Global, or open **Branch.cmd**. Pick a branch number to include its latest fetched commits. A clean local branch can fast-forward when you confirm. Press Enter to build the files currently on disk, including uncommitted work.

Before checkout or build, the script shows the latest commit on origin, the exact commit selected, its local date and time, and the number of commits ahead of and behind `origin/SidneyHarbourMain`. A branch behind main can still be built. With uncommitted work on the selected branch, the preview identifies the local version you would build.

Choose **Y** to reuse a matching player or let Unity rebuild incrementally, **F** to repack everything, or **N** (also Enter) to cancel. A change to the generated timing report alone still allows reuse. The menu shows elapsed time after a build.

The first build with this tool, a replaced player, or changes to editor scripts, packages, or project settings trigger a scene repack. This picks up changes made by scene-processing callbacks. Older branches that use the original Unity builder may also repack the town when the Performance Test Framework regenerates its test data.

## What stays on each machine

The `Builds` folder is not shared. Each person keeps their own build. Do not force-add `Builds` to Git.

## Command

Global calls the updater directly:

```powershell
powershell -ExecutionPolicy Bypass -File Tools\update.ps1 -FullPlayer
```

`-UnityPath` overrides the editor. `-Branch SidneyHarbourMain` is the default branch. `-FullPlayer` deletes `Library\PlayerDataCache` before the player build so Unity repacks the town.
