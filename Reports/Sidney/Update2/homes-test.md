# Online test report

Run: `C:\Users\Isabella Torres\OneDrive\Escritorio\CODE2\SidneyHarbour\LocalToolData\Online\test\homes-20261105-152047`

| role | client id | samples |
|---|---|---|
| host | 0 | 709 |
| visitor | 1 | 308 |

## host checks

```
PASS joined a session (Direct, client 0)
PASS housing follows the online town
PASS a new life chooses its first lot in town
PASS every player lot stands open while we choose (124 of 124)
PASS asked the host for P8
PASS our house stands on P8
PASS once chosen, every other lot has a neighbour's house
PASS no lot looks empty
PASS the visitor's house arrived
PASS a visitor choosing never opened lots on our screen
PASS the visitor got a lot of their own (R_-13000_-9528)
PASS the visitor's house left with them
PASS a neighbour's house is back on the visitor's lot
PASS still no empty lot
PASS one owned player object, no duplicates, camera on our own player
PASS saw 1 remote avatar(s)
PASS no errors or exceptions logged
RESULT PASS
```

## host events

```
0.00 in session Direct 192.168.1.18:7787 as client 0 (host)
0.00 players in session: 1 [0]
4.13 built on P8
20.12 players in session: 2 [0 1]
20.12 client 1 joined
22.70 avatar for client 1 (visitor) wearing hero_explorer
31.58 client 1 left
```

## visitor checks

```
PASS joined a session (Direct, client 1)
PASS housing follows the online town
PASS our saved house came along (home on P8)
PASS our house waits for the lot we choose
PASS the host's house is in town
PASS our saved lot is the host's lot in this town (P8)
PASS the host's lot shows their house, not a free lot
PASS the host refuses a lot another player holds
PASS the host refuses a lot where not every house fits (P7)
PASS asked the host for R_-13000_-9528
PASS our house stands on R_-13000_-9528
PASS our own house moved onto R_-13000_-9528 for this visit
PASS the same house with the same furniture (27 pieces)
PASS the save keeps our own town's lot
PASS once chosen, every other lot has a neighbour's house
PASS back in our own town
PASS our house is back on our own lot (P8)
PASS with all its furniture
PASS our own neighbourhood is back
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
10.03 leaving the town
```

## Remote avatar accuracy (observer sees owner)

| observer | owner | moving samples | display delay | mean error | p95 error | max error | max step | anim diff | flag lag |
|---|---|---|---|---|---|---|---|---|---|
| host | visitor | 105 | 0 ms | 0.000 m | 0.000 m | 0.000 m | 0.000 m | 0.000 | - |
| visitor | host | 154 | 0 ms | 0.000 m | 0.000 m | 0.000 m | 0.000 m | 0.000 | - |

Display delay = how far behind the owner the avatar is drawn (Netcode interpolation buffer + network); errors are measured after removing that delay. Max step = biggest move between two 50 ms samples outside teleports.

## Results

- host: RESULT PASS
- visitor: RESULT PASS
