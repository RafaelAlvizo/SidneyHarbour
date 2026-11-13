# Online test report

Run: `C:\Users\Isabella Torres\OneDrive\Escritorio\CODE2\SidneyHarbour\LocalToolData\Online\test\stitchery-20261113-091105`

| role | client id | samples |
|---|---|---|
| host | 0 | 898 |
| visitor | 1 | 590 |

## host checks

```
PASS joined a session (Direct, client 0)
PASS The Stitchery is in this town
PASS the street door into the shop
PASS went inside the shop
PASS a free chair
PASS sat in a workshop chair
PASS saw the visitor come into the shop
PASS saw the visitor sit down
PASS the visitor's chair is busy here (Chair)
PASS both players are in the shop at once
PASS the visitor left the shop
PASS the shop's door back out
PASS back out on Beacon Avenue
PASS one owned player object, no duplicates, camera on our own player
PASS saw 1 remote avatar(s)
PASS no errors or exceptions logged
RESULT PASS
```

## host events

```
0.00 in session Direct 192.168.1.28:7787 as client 0 (host)
0.00 players in session: 1 [0]
4.50 inside the shop
5.51 seated in the shop
20.78 players in session: 2 [0 1]
20.78 client 1 joined
22.97 avatar for client 1 (visitor) wearing hero_explorer
26.36 host seated True at (-39.80, -128.00, -19.87); visitor avatar at (-40.70, -128.00, -19.87); nearest seat Chair (-40.70, -128.00, -19.92)
27.60 screenshot host_stitchery_seated.png of visitor
```

## visitor checks

```
PASS joined a session (Direct, client 1)
PASS the host is in the shop
PASS The Stitchery is in this town
PASS the street door into the shop
PASS went inside the shop
PASS the host is seated
PASS the host's chair is busy
PASS can't sit in the host's place
PASS a free chair
PASS sat down in the shop
PASS the shop's door back out
PASS back out on Beacon Avenue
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
1.81 inside the shop
2.90 seated at (-40.70, -128.00, -19.87), seat point (-40.70, -128.00, -19.92)
3.90 a second later at (-40.70, -128.00, -19.87), seat point (-40.70, -128.00, -19.92), seated True
13.12 screenshot visitor_stitchery_seated.png of host
17.86 leaving the town
```

## Remote avatar accuracy (observer sees owner)

| observer | owner | moving samples | display delay | mean error | p95 error | max error | max step | anim diff | flag lag |
|---|---|---|---|---|---|---|---|---|---|
| host | visitor | 200 | 0 ms | 0.000 m | 0.000 m | 0.000 m | 0.000 m | 0.000 | - |
| visitor | host | 242 | 0 ms | 0.001 m | 0.005 m | 0.005 m | 0.000 m | 0.000 | - |

Display delay = how far behind the owner the avatar is drawn (Netcode interpolation buffer + network); errors are measured after removing that delay. Max step = biggest move between two 50 ms samples outside teleports.

## Results

- host: RESULT PASS
- visitor: RESULT PASS
