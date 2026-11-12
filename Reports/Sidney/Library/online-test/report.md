# Online test report

Run: `C:\Users\Isabella Torres\OneDrive\Escritorio\CODE2\SidneyHarbour\LocalToolData\Online\test\library-20261111-155117`

| role | client id | samples |
|---|---|---|
| host | 0 | 1071 |
| visitor | 1 | 598 |

## host checks

```
PASS joined a session (Direct, client 0)
PASS the Sidney Library is in this town
PASS the street door into the library
PASS went inside the library
PASS a free armchair
PASS sat in an armchair
PASS saw the visitor come into the library
PASS saw the visitor sit down
PASS the visitor's armchair is busy here (Armchair)
PASS both players are in the library at once
PASS the visitor left the library
PASS the library's door back out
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
4.56 inside the library
5.58 seated in the library
28.17 players in session: 2 [0 1]
28.17 client 1 joined
30.71 avatar for client 1 (visitor) wearing hero_explorer
34.02 host seated True at (-109.40, -104.00, -20.20); visitor avatar at (-107.50, -104.00, -20.20); nearest seat Armchair (-107.54, -104.00, -20.24)
35.25 screenshot host_library_seated.png of visitor
```

## visitor checks

```
PASS joined a session (Direct, client 1)
PASS the host is in the library
PASS the Sidney Library is in this town
PASS the street door into the library
PASS went inside the library
PASS the host is seated
PASS the host's armchair is busy
PASS can't sit in the host's place
PASS a free armchair
PASS sat down in the library
PASS the library's door back out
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
1.88 inside the library
2.91 seated at (-107.50, -104.00, -20.20), seat point (-107.54, -104.00, -20.24)
3.92 a second later at (-107.50, -104.00, -20.20), seat point (-107.54, -104.00, -20.24), seated True
13.13 screenshot visitor_library_seated.png of host
17.85 leaving the town
```

## Remote avatar accuracy (observer sees owner)

| observer | owner | moving samples | display delay | mean error | p95 error | max error | max step | anim diff | flag lag |
|---|---|---|---|---|---|---|---|---|---|
| host | visitor | 203 | 0 ms | 0.000 m | 0.000 m | 0.000 m | 0.000 m | 0.000 | - |
| visitor | host | 246 | 0 ms | 0.001 m | 0.005 m | 0.005 m | 0.000 m | 0.000 | - |

Display delay = how far behind the owner the avatar is drawn (Netcode interpolation buffer + network); errors are measured after removing that delay. Max step = biggest move between two 50 ms samples outside teleports.

## Results

- host: RESULT PASS
- visitor: RESULT PASS
