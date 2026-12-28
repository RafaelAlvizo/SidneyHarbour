# Places spread out (SH-087, December 2026)

Thirteen shops and places stood along one street. Four of them now have a lot of their own on a nearby street, and a small
garden takes the place of each lot they left on Beacon Avenue. Approved by the project owner on 24 December 2026
(TOWN_RULES.md, ST-6).

| Place | Was | Now |
| --- | --- | --- |
| Sidney Library | Beacon Avenue, next to the Coffee House | Sidney Avenue, between Third and Second Street |
| Morning Tide Coffee House | Beacon Avenue, next to the Library | Bevan Avenue, at the sea end, beside the Fishing Pier taxi stand |
| The Stitchery | Beacon Avenue, next to the restaurant | Third Street, south of Beacon Avenue |
| Harbour Arcade | Beacon Avenue, between two shops | Fourth Street, north of Beacon Avenue |

The Bank, the Department Store, the Fresh Market, the Bookstore, the florist, Needle & Thread, the restaurant, Harbour Homes
Realty and Saanich Motors stay on Beacon Avenue; the Fish Market stays on Beacon Wharf.

* **Gardens on Beacon Avenue:** Tidewater Garden (the Library and Coffee House lots), Thimble Garden (The Stitchery's) and
  Lantern Garden (the Arcade's): lawns, trees, flower beds and benches you can sit on.
* **Homes:** each of the four takes the lot of one neighbour home (none was a lot players can buy): 65 homes became 61. The home
  round the corner from the Library, on Second Street, has a lot 1.5 m narrower and stands 1.25 m further south.
* **Stitchery Garden**, the older garden by Needle Street, keeps its name although The Stitchery has moved.
* The rooms inside are the same rooms: each venue was carried whole, building, street front and room.
* Players on an older build cannot join a town with the new layout (online protocol 21).

## How it is made

`Tools/art_scripts/town/plan_places.py` holds the lots and the gardens and writes the town data (`plan.txt`). `SidneyPlaceDistribution.Install`
brings the saved scene up to it (`install.txt`), `SidneyPlaceDistribution.Check` checks it against the town rules
(`check.txt`, `shots/`). `beacon-buildings-changes.txt` lists what changed in the record of Beacon Avenue's buildings; the record before
this was older than the November consolidation, so its own diff in git also shows the shop-houses that were removed then.
`Tools/art_scripts/art/make_map_places.py` moved the four buildings on the painted maps.
