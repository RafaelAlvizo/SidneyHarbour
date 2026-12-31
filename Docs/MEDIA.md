# Media: Firebase Storage, never GitHub

New images, video, audio, textures, 3D models, animations and fonts are **not** committed or pushed. They live in Firebase Storage, in
the game's own Firebase project, and the game loads them from there.

Media that was in the repository before this rule is still there and still works. Changing one of those files counts as new media.

## Where things are

| | |
|---|---|
| In Firebase Storage | `sidneyHarbor/<type>/<purpose>/...`, for example `sidneyHarbor/images/ui/phone/img-controls.png` |
| On your computer | `Media/<type>/<purpose>/...`, the same folders (git-ignored) |
| In code | the path without `sidneyHarbor/`: `SidMedia.Picture("images/ui/phone/img-controls.png", ...)`, or `SidPhoneKit.StoredPic` on the phone |

Types: `images`, `video`, `audio`, `models`, `animations`, `fonts`. `SidMedia` loads pictures; the other types need a loader when the first
one is added (theater films already play from an `https://` address, see [THEATER.md](THEATER.md)).

## Adding a picture

1. Look in Firebase Storage first, and use what is already there.
2. Put the file in `Media/` in the right folder.
3. Upload it to the same folder under `sidneyHarbor/`: in the Firebase console (Storage), or all of `Media/` at once with
   `Tools/firebase/upload_media.mjs`, which skips what is already there. The script needs a service account key, which must never be
   in this repository.
4. Use its path in code, with one of the game's own pictures as the stand-in.

A changed picture gets a **new name**: the game keeps what it has downloaded.

## How it loads

The game downloads a picture once and keeps it in `Media/` beside the save, so it is there without a connection afterwards. The bucket is
`storageBucket` in the Firebase web config (`env.local.txt`, see [ACCOUNTS.md](ACCOUNTS.md)). Until a picture arrives, or if it can't, the stand-in
shows. In the editor only, a picture that can't be downloaded comes from your `Media/`, with a warning in the console.

The bucket's rules must let anyone read `sidneyHarbor/`: see [firebase/storage.rules](firebase/storage.rules). Add that block to the project's
rules in the Firebase console; do not replace what is there.

## What stops media from being committed

`.gitignore` leaves media out of `git add`. `Tools/check_no_media.sh` also stops a commit or a push that has any. Turn it on once in each clone:

```
sh Tools/check_no_media.sh install
```
