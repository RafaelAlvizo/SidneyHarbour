# The Star Theater

The town's cinema, on Beacon Avenue at the roundabout. Its screen plays films from the web. You change them in Firebase, without a new build of the game.

## Put films on the screen

**1. Prepare each film**

- An MP4 file: H.264 video, AAC sound, 16:9. 1280 x 720 or 1920 x 1080 is enough. Other shapes play with black bars.
- To convert a film: `ffmpeg -i in.mov -c:v libx264 -crf 21 -pix_fmt yuv420p -c:a aac -movflags +faststart out.mp4`
- Only show films you have the right to show to players.

**2. Host it** at an `https://` address that opens the file itself, such as a Firebase Storage download link. YouTube, Vimeo and Google Drive page links do not work. Anyone who has the address can open the film.

**3. Make the programme.** Write one film a line in a text file, then run the tool. It reads each film's length and format, and sends nothing.

```
The Lighthouse Keeper | https://example.com/lighthouse.mp4
A Day at the Wharf | https://example.com/wharf.mp4
```

```
python Tools/firebase/theater_programme.py films.txt programme.json --gap 10
```

**4. Import it.** In the Firebase console, open Realtime Database, go to `sidneyHarbor/theater`, choose Import JSON and pick `programme.json`. Import at that node only: an import replaces everything below the node it is made at.

Players in the theater get the change within about 30 seconds.

### The first time only

The database rules need the `theater` block from [database.rules.json](firebase/database.rules.json). Add it to the live rules and publish them. Until then the game cannot read the programme, and the theater plays the welcome film that comes with the build.

### The programme

| Field | Meaning |
| --- | --- |
| `enabled` | `false` leaves the idle picture up |
| `startedAt` | When the first film starts, in milliseconds since 1970. Everyone's place in the show is counted from it |
| `loop` | `true`: start again after the last film |
| `gap` | Seconds of the idle picture between films. 10 or more gives the next film time to load |
| `videos/<id>/title` | Shown on the board in the foyer |
| `videos/<id>/url` | The film's `https://` address, or `bundled:name.mp4` for a file in `Assets/StreamingAssets/StarTheater` |
| `videos/<id>/seconds` | The film's true length. A film without it is left out |
| `videos/<id>/order` | Its place in the programme |
| `videos/<id>/active` | `false` takes the film off without deleting it |

## How the show works

- The shared clock decides what is on and how far in it is, so everyone sees the same moment. Someone who comes in late sees the film part way through.
- In a multiplayer town the host shares its clock with everyone. Otherwise each computer uses the Firebase server's clock, which is good to about a second.
- During a film the house lights go down, and the game's music and the harbour radio give way. The film's sound follows the Sound effects slider.
- Sitting down brings the screen close. While a film plays and the mouse rests, the buttons step aside after a few seconds. Moving the mouse brings them back.
- If a film cannot be opened, the idle picture stays and the game tries again after 30 seconds.
- Without a connection, the game keeps the last programme it read.
- Nothing is downloaded until the player walks in.

## Change the look

| To change | Do this |
| --- | --- |
| Posters and the picture over the entrance | The six pictures delivered in December 2026 are in use. To replace one, put `camera.png` (16:9), `ballerina.png`, `masks.png`, `inside1.png` and `inside2.png` (all 5:8) in `ArtSource/StarTheater/Images`, then run `python Tools/art_scripts/art/make_theater_textures.py` |
| The idle picture | The same, with `idle.png` (16:9) |
| The welcome film | `python Tools/art_scripts/art/make_theater_welcome.py -- . <work folder>`, or replace `Assets/StreamingAssets/StarTheater/welcome.mp4` and its `seconds` in `Assets/Sidney/Resources/StarTheater/programme.json` |
| The popcorn tub | It is the Meshy model in `ArtSource/StarTheater`. `Tools/art_scripts/art/make_theater_popcorn.py` makes the light version the game uses |
| Any other model | Edit `Tools/art_scripts/art/make_theater.py` and run it with Blender (the command is at the top of the file) |

Then run `SidneyHarbor.EditorTools.SidneyPolish.InstallTheater` in Unity (menu Sidney Harbor > Install The Star Theater) and build the player.

## For developers

| Part | File |
| --- | --- |
| Lot, building, street front | `Assets/Sidney/Editor/SidneyTheater.cs`, from the `theater` shop in `sidney_layout.json` |
| Hall and its fixed view | `Assets/Sidney/Editor/SidneyTheaterRoom.cs` |
| The show | `Assets/Sidney/Scripts/Game/SidTheater.cs` |
| The programme | `Assets/Sidney/Scripts/Game/SidTheaterProgramme.cs` |
| The town's show clock | `Assets/Sidney/Scripts/Game/Online/SidNetPlayerTheater.cs` (protocol 22) |
| Close view of the screen | `closePoints` in `SidLocationView.cs` |
| Review pictures, lot and walking checks | `SidneyHarbor.EditorTools.SidneyTheaterShots.Run` |
| In-game check | `-sidneyTheaterAudit <dir> -sidneyTheaterFile <dir>\programme.json -theaterFilms <address of the test films>` |

`-sidneyTheaterFile <json>` reads the programme from a file instead of Firebase, and also allows films from this computer. Use it to try a programme before you import it.
