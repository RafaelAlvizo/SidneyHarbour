# Releasing Sidney Harbour to players (itch.io)

Players get the game through itch.io. With the itch app they install it once and updates arrive by themselves.
This is separate from `Global.cmd`, which stays the team's way to build and play.

## Never upload `Builds\Windows`

That folder is your own copy: `UserData` in it holds your saves and the file that keeps your account signed in.
The release is built into its own folder, `Builds\Release\windows`, by `Tools\release.ps1`, which refuses to
finish if anything personal is in it.

## What is different in a release build

`SidneyGameBuilder.Release` compiles the game with `SIDNEY_RELEASE`:

- **Saves** live in `%LOCALAPPDATA%\Sidney Harbour` (not beside the game), so an update or reinstall cannot touch
  them. On first launch an earlier portable `UserData` beside the game is copied over; nothing is deleted.
- **Development switches** (`-sidneySaveDir`, `-sidneyFirebaseConfig`, the `-sidney…Test` / `…Audit` drivers) are
  refused: the game closes if it is started with any `-sidney…` option (`SidReleaseGuard.cs`).
- It is never a development (profiler) build.

Team builds (`Global.cmd`, `PlayerOnly`) are unchanged.

## Once

1. Make the game's page on itch.io (kind: downloadable; keep it Restricted or Draft while testing).
2. Install [butler](https://itch.io/docs/butler/) and run `butler login`.

## The quick way: Itch.cmd

Double-click **Itch.cmd** (on `SidneyHarbourMain`, Unity closed, nothing uncommitted). It:

1. checks this PC and fast-forwards `SidneyHarbourMain` to GitHub,
2. picks the next version number, one above what itch.io has (0.3.2 -> 0.3.3),
3. asks once, then builds the release, checks it and uploads it.

The version number is given to the build, so nothing is committed and the project's own version does not
change. If itch.io already has the current commit it says so and does nothing. It never commits, pushes to
GitHub or repairs git: when something is in the way it stops and says what.

`powershell -File Tools\itch.ps1 -CheckOnly` shows what it would do without building or uploading.
For a bigger version step (0.4.0), raise the version in Project Settings and merge that; Itch.cmd counts on from it.

## Each release, by hand


1. Raise the version (`bundleVersion` in Project Settings → Player → Version) and commit everything.
2. Build and check, without uploading:

   ```powershell
   powershell -ExecutionPolicy Bypass -File Tools\release.ps1
   ```

3. Start `Builds\Release\windows\SidneyHarbor.exe` and have a quick look.
4. Upload that same folder:

   ```powershell
   powershell -ExecutionPolicy Bypass -File Tools\release.ps1 -SkipBuild -Push youraccount/sidney-harbour
   ```

butler sends only what changed, and players download only what changed.

The script only uploads a folder that was built from the current commit with nothing uncommitted (`Reports/` is
ignored for this). `-AllowDirty` makes a test build that cannot be uploaded. `-Full` repacks everything from scratch.

## Asking players to update

Online towns already refuse a game with a different `SidOnline.Protocol`. To also tell players of an old version
to update, set `sidneyHarbor/live/minVersion` in the database (for example `"0.3.1"`). Older games then show the
notice on the title screen and cannot host or join until they update; playing alone still works. Remove the value
to lift it. The Harbour Office site has no button for this yet, and its database rules must allow admins to write
that key.

## Not covered yet

- The exe is not code-signed, so Windows shows its "unknown publisher" warning the first time.
- The game ships as readable .NET (Mono) code. Switching the build to IL2CPP makes it much harder to read.
- Check the licences in `ATTRIBUTIONS.md` allow redistribution before the page goes public.
