# The Star Theater: implementation report

28 December 2026, branch `theater-implementation`. How to put films on the screen: [Docs/THEATER.md](../../../Docs/THEATER.md). Concepts: `ArtSource/StarTheater/Concepts`.

## What was built

- **Place:** north side of Beacon Avenue at the roundabout, x -43.2 to -21.6, front line z 15. It replaces the decorative `cozy_shoprow_2` and the empty paving beside it. Harbour Homes Realty keeps its place.
- **Building and hall:** modelled in Blender after the two concepts. 40 seats, all usable.
- **Screen:** 16:9, films streamed over https, everyone at the same moment.
- **Delivered art in use:** six pictures (three outside, two of them again inside, two more inside, one on the idle screen) and the Meshy popcorn tub, reduced from 2.7 million triangles to 9,000. The candy jars are modelled after the delivered picture.

## Checks

| Check | Result |
| --- | --- |
| Theater audit, in the built game | 51 of 51 pass |
| Walking in the hall, footprint on the lot | Every free spot can be reached; no part stands on a road |
| Two players, visitor's clock 7 s wrong | Pass: both see the same moment, 0.07 s apart (median) |
| Location view, Beacon Avenue, phone, car destinations | All pass (the car list now expects 20 places) |
| Tutorial | 2 fail, the same 2 as on 24 December |
| Library | 7 fail, the same 7 as on 24 December |
| Map readability | 10 fail, 8 in the last run on 19 November. Not compared with a build without the theater |

Not checked: a real film host on the internet (the test films came from this computer), the live Firebase programme (the rules are not published yet), and play through Unity Relay.

## Seen on the way

A piece of kerb is missing where Beacon Avenue meets the roundabout, in front of the theater. The theater's installer does not touch the street.
