# Online test report

Run: `C:\Users\kimbe\OneDrive\Desktop\Work\Database\SidneyHarbour\LocalToolData\Online\test\arcade-20261126-085953`

| role | client id | samples |
|---|---|---|
| host | 0 | 1013 |
| visitor | 1 | 554 |

## host checks

```
PASS joined a session (Direct, client 0)
PASS the Harbor Arcade is in this town
PASS its door is on Beacon Avenue (Beacon Ave, (-189.8, 0.2, 10.7))
PASS the map's arcade marker is at that door
PASS the street door into the arcade
PASS went inside the arcade
PASS a free machine
PASS sat at a machine and its menu opened
PASS saw the visitor come into the arcade
PASS saw the visitor sit at a machine
PASS the visitor's machine is busy here (Machine 20)
PASS both players are in the arcade at once
PASS the visitor left the arcade
PASS the arcade's door back out to Beacon Avenue (Back out to Beacon Avenue)
PASS back out on Beacon Avenue at the arcade's door
PASS one owned player object, no duplicates, camera on our own player
PASS saw 1 remote avatar(s)
PASS no errors or exceptions logged
RESULT PASS
```

## host events

```
0.00 in session Direct 192.168.100.6:7787 as client 0 (host)
0.00 arcade door at (-189.80, 0.23, 10.73)
0.00 players in session: 1 [0]
2.06 inside the arcade
3.70 playing in the arcade
25.16 players in session: 2 [0 1]
25.16 client 1 joined
26.64 avatar for client 1 (visitor) wearing hero_explorer
30.91 host seated True at (-188.14, -68.00, 17.99); visitor avatar at (-191.47, -68.00, 17.99); nearest machine Machine 20 (-191.52, -68.00, 17.99)
32.12 screenshot host_arcade_playing.png of visitor
```

## visitor checks

```
PASS joined a session (Direct, client 1)
PASS the host is in the arcade
PASS the Harbor Arcade is in this town
PASS its door is on Beacon Avenue (Beacon Ave, (-189.8, 0.2, 10.7))
PASS the map's arcade marker is at that door
PASS the street door into the arcade
PASS went inside the arcade
PASS the host is seated at a machine
PASS the host's machine is busy
PASS can't play at the host's machine
PASS a free machine
PASS sat at another machine and its menu opened
PASS the arcade's door back out to Beacon Avenue (Back out to Beacon Avenue)
PASS back out on Beacon Avenue at the arcade's door
PASS one owned player object, no duplicates, camera on our own player
PASS saw 1 remote avatar(s)
PASS no errors or exceptions logged
RESULT PASS
```

## visitor events

```
0.00 in session Direct 127.0.0.1:7787 as client 1
0.00 avatar for client 0 (host) wearing hero_explorer
0.00 players in session: 2 [0 1]
0.00 client 0 joined
0.32 arcade door at (-189.80, 0.23, 10.73)
1.40 inside the arcade
3.59 playing at (-191.47, -68.00, 17.99), stool (-191.52, -68.00, 17.99)
12.81 screenshot visitor_arcade_playing.png of host
17.57 leaving the town
```

## Remote avatar accuracy (observer sees owner)

| observer | owner | moving samples | display delay | mean error | p95 error | max error | max step | anim diff | flag lag |
|---|---|---|---|---|---|---|---|---|---|
| host | visitor | 183 | 0 ms | 0.000 m | 0.000 m | 0.000 m | 0.650 m | 0.000 | - |
| visitor | host | 226 | 0 ms | 0.001 m | 0.005 m | 0.005 m | 0.000 m | 0.000 | - |

Display delay = how far behind the owner the avatar is drawn (Netcode interpolation buffer + network); errors are measured after removing that delay. Max step = biggest move between two 50 ms samples outside teleports.

## Results

- host: RESULT PASS
- visitor: RESULT PASS
