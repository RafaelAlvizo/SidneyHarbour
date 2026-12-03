# Online test report

Run: `C:\Users\kimbe\OneDrive\Desktop\Work\Database\SidneyHarbour\LocalToolData\Online\test\beacon-20261126-115017`

| role | client id | samples |
|---|---|---|
| host | 0 | 1233 |
| visitor | 1 | 720 |

## host checks

```
PASS joined a session (Direct, client 0)
PASS every store in this town opens onto Beacon Avenue or Beacon Wharf (18)
PASS 64 neighbour homes stand on the old storefront lots (64)
PASS no home has a prompt
PASS the arcade's former lot on First Street holds a home
PASS in through the gate of the home on the arcade's former lot
PASS up its front path to the porch steps
PASS saw the visitor come to the same home's gate
PASS the Harbor Arcade's door is on Beacon Avenue
PASS saw the visitor at the arcade's door on Beacon Avenue
PASS one owned player object, no duplicates, camera on our own player
PASS saw 1 remote avatar(s)
PASS no errors or exceptions logged
RESULT PASS
```

## host events

```
0.00 in session Direct 192.168.100.6:7787 as client 0 (host)
0.00 homes signature 64-da46937f
0.00 players in session: 1 [0]
9.59 at the gate of cozy_npc_0: (-101.6, 0.2, -46.0)
11.21 at the porch of cozy_npc_0 (-108.9, 0.2, -46.0)
25.73 players in session: 2 [0 1]
25.73 client 1 joined
29.39 avatar for client 1 (visitor) wearing hero_explorer
30.56 screenshot host_beacon_home.png (no friend in view)
45.28 screenshot host_beacon_arcade.png of visitor
```

## visitor checks

```
PASS joined a session (Direct, client 1)
PASS every store in this town opens onto Beacon Avenue or Beacon Wharf (18)
PASS 64 neighbour homes stand on the old storefront lots (64)
PASS no home has a prompt
PASS the arcade's former lot on First Street holds a home
PASS the host is at the home on the arcade's former lot
PASS in through the gate of the home on the arcade's former lot
PASS up its front path to the porch steps
PASS the house's front wall stops you (0.42 m)
PASS the host is at the arcade's door on Beacon Avenue too
PASS one owned player object, no duplicates, camera on our own player
PASS saw 1 remote avatar(s)
PASS no errors or exceptions logged
RESULT PASS
```

## visitor events

```
0.00 in session Direct 127.0.0.1:7787 as client 1
0.00 homes signature 64-da46937f
0.00 avatar for client 0 (host) wearing hero_explorer
0.00 players in session: 2 [0 1]
0.00 client 0 joined
4.03 at the gate of cozy_npc_0: (-101.6, 0.2, -46.0)
5.65 at the porch of cozy_npc_0 (-108.9, 0.2, -46.0)
16.88 screenshot visitor_beacon_home.png of host
24.52 screenshot visitor_beacon_arcade.png of host
24.93 leaving the town
```

## Remote avatar accuracy (observer sees owner)

| observer | owner | moving samples | display delay | mean error | p95 error | max error | max step | anim diff | flag lag |
|---|---|---|---|---|---|---|---|---|---|
| host | visitor | 291 | 100 ms | 0.006 m | 0.044 m | 0.127 m | 0.271 m | 0.000 | - |
| visitor | host | 306 | 0 ms | 0.005 m | 0.005 m | 0.005 m | 0.000 m | 0.000 | - |

Display delay = how far behind the owner the avatar is drawn (Netcode interpolation buffer + network); errors are measured after removing that delay. Max step = biggest move between two 50 ms samples outside teleports.

## Results

- host: RESULT PASS
- visitor: RESULT PASS
