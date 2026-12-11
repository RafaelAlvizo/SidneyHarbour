# Beacon Avenue and fishing pier pilot

The pilot uses The Stitchery, the parked car across from it and the Garden Cottage on Bevan Avenue (lot H19). The environment blends in between the storefront and the fishing pier. The town clock and forecast still determine the hour, cloud cover, rain and drying time.

| Camera | Matched daylight, sunset and after-rain views |
| --- | --- |
| The Stitchery | [Storefront comparison](stitchery-comparison.jpg) |
| Fishing pier | [Waterfront comparison](pier-comparison.jpg) |

The full-resolution frames are in [before](before/) and [after](after/). Each pair uses the same gameplay camera position, orientation and 52° field of view. Traffic, pedestrians, cloud drift and water animation continue between exposures.

## Review results

Unity 6000.6.4f1 completed the Play Mode review with Direct3D 11. All ten material bindings switched to their pilot materials and back to their original slots. The sunset frames show sage doors, amber panes and the player's silhouette against the pavement. At the pier, distant water picks up the pink horizon while the foreground retains a cooler body color.

The drying pass recorded zero rain and zero emitted drops, with wetness at 0.83 and puddles at 0.87 on the game's 0–1 scales. The cobbles keep visible joints under the sheen. The sunset Game view captures show the clock, coin counter and minimap at both locations, plus the swimming prompt at the pier. [Storefront HUD](after/stitchery-sunset.hud.png) · [Pier HUD](after/pier-sunset.hud.png)

The review covered the two requested camera views. The cottage's four material bindings passed the runtime check. A dedicated cottage close-up, standalone build and multiplayer session were outside this run.

## Adjust the pilot in Unity

Open `Assets/Sidney/Scenes/Sidney.unity` and select the scene object carrying `SidWorld`. In Play Mode, toggle **Sid Coastal Pilot** to compare the original and pilot finishes. The component restores the original renderer slots when disabled. Turning it off in the saved scene disables the pilot for subsequent runs.

| Control or asset | What it changes |
| --- | --- |
| **Sid Coastal Pilot** | Sunset sunlight, sky, cloud and ambient colors, rain reflection strength, calm water blend and the extent of the pilot area. |
| **Coastal grade.asset** and **Grade Weight** | The PPv2 color grade and bloom. The existing weather and night volumes keep their higher priorities. |
| **Coastal grain.png**, **CoastalFinishes.shader**, **Stitchery finishes.mat** and four **Cottage** materials | A repeating three-channel pattern for plaster, wood grain and shingle courses. The shader projects it in metres and uses the storefront's vertex colors to distinguish finishes. |
| **Beacon sage enamel.mat** and **SidVehiclePlacement.cs** | Car panel paint through the game's Meshy Paint mask and original atlas. The parked-car factory passes the selected space's finish to its drivable instance. |
| **SidWeather.cs**, **SidneyLit.shader**, **SidneySky.shader**, **SidneyWater.shader** | Connect the pilot to the existing light cycle, lagged wetness, sky and shore masks. |

The new art and settings are in `Assets/Sidney/CoastalPilot/`. The scene change adds one component to the world object. Removing its serialized block and component reference reproduces the base scene's SHA-256, `d2696af68de6f23327002111cd7ab3825ff80c93616348704bdd8c5b803397d5`.

## Reproduce the review

From the project root, run the following in PowerShell. The editor review uses an isolated save and exits after capturing both views.

```powershell
./Tools/run_unity_on_d.ps1 -Graphics -NoQuit `
    -Method SidneyHarbor.Editor.SidTitleScreenRunner.RunInGame `
    -LogDir LocalToolData/CoastalReview `
    -ExtraArgs @('-sidneyCoastalReview', 'Reports/Sidney/CoastalPilot', '-sidneySaveDir', 'LocalToolData/CoastalReview/ReviewSave')
```

The daylight frames use noon. The sunset frames use 17:33. For the after-rain frames, the review settles the weather into heavy rain, clears the forecast and advances the game's weather state machine by 29 seconds. The streets retain moisture after the drops stop.

The batch command captures the world and player at 1280 × 720. Running the same review flags in the graphical editor also writes the sunset `.hud.png` frames at the Game view resolution.
