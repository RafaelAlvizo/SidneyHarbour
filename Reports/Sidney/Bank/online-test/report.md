# Online test report

Run: `C:\Users\Isabella Torres\OneDrive\Escritorio\CODE2\SidneyHarbour\LocalToolData\Online\test\bank-20261112-154112`

| role | client id | samples |
|---|---|---|
| host | 0 | 961 |
| visitor | 1 | 594 |

## host checks

```
PASS joined a session (Direct, client 0)
PASS the Sidney Bank is in this town
PASS the street door into the bank
PASS went inside the bank
PASS a free armchair
PASS sat in an armchair
PASS saw the visitor come into the bank
PASS saw the visitor sit down
PASS the visitor's armchair is busy here (Armchair)
PASS both players are in the bank at once
PASS the visitor left the bank
PASS the bank's door back out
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
17.44 inside the bank
18.59 seated in the bank
38.35 players in session: 2 [0 1]
38.35 client 1 joined
41.22 avatar for client 1 (visitor) wearing hero_explorer
44.54 host seated True at (-110.50, -116.00, 17.40); visitor avatar at (-113.00, -116.00, 16.00); nearest seat Armchair (-112.96, -116.00, 16.02)
45.80 screenshot host_bank_seated.png of visitor
```

## visitor checks

```
PASS joined a session (Direct, client 1)
PASS the host is in the bank
PASS the Sidney Bank is in this town
PASS the street door into the bank
PASS went inside the bank
PASS the host is seated
PASS the host's armchair is busy
PASS can't sit in the host's place
PASS a free armchair
PASS sat down in the bank
PASS the bank's door back out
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
2.34 inside the bank
3.41 seated at (-113.00, -116.00, 16.00), seat point (-112.96, -116.00, 16.02)
4.43 a second later at (-113.00, -116.00, 16.00), seat point (-112.96, -116.00, 16.02), seated True
13.65 screenshot visitor_bank_seated.png of host
18.40 leaving the town
```

## Remote avatar accuracy (observer sees owner)

| observer | owner | moving samples | display delay | mean error | p95 error | max error | max step | anim diff | flag lag |
|---|---|---|---|---|---|---|---|---|---|
| host | visitor | 202 | 0 ms | 0.000 m | 0.000 m | 0.000 m | 0.000 m | 0.000 | - |
| visitor | host | 244 | 0 ms | 0.001 m | 0.005 m | 0.005 m | 0.000 m | 0.000 | - |

Display delay = how far behind the owner the avatar is drawn (Netcode interpolation buffer + network); errors are measured after removing that delay. Max step = biggest move between two 50 ms samples outside teleports.

## Results

- host: RESULT PASS
- visitor: RESULT PASS
