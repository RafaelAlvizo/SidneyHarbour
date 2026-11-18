# Call car (Actions window)

Button "Call car" (no key) in the phone's Actions tab, in the row with "Change look" (section renamed "Your look, home & car"); the other buttons are unchanged.

- `SidCarCall` (new): picks a free parking bay at the right-hand kerb within 45 m of the player (asphalt, clear of traffic lanes, other cars,
  people, and the whole pull-in swing validated), routes along the traffic street graph (`SidTraffic.RouteTo`), and drives the player's own car there with pure pursuit.
  Slows for bends, stops for people / traffic / solids. Boxed in at the kerb, or blocked for 8 s, it is set down on the route lane a few metres on (last resort, max 4 times).
- `SidVehicle`: autopilot hooks (`SetAutopilot`, `AutoControl`, `ObstacleAhead/Behind`); never knocks anyone over; door disabled while it drives itself;
  remote copies derive wheel speed from the glide.
- One call at a time, only `SidVehicle.Player` (your own car), nothing is spawned, refused while someone is in the car, while you drive/ride or are indoors.
- Messages: on its way / arrived / cannot reach you (no street or bay within reach; the park east of the roundabout and the fishing pier are outside the street network) / busy / no car yet.
- Multiplayer: the car's pose is published like any parked car (`SidNetPlayer.PublishCar`); friends see it glide in.

Tests: `-sidneyCarCallAudit` solo (65 checks, 0 failures: three trips on Beacon Avenue/West end, repeated call, no second car, asphalt, lanes clear, drive normally after, refusals),
`Tools/test_online_on_d.ps1 -Scenario carcall` (host + visitor PASS), `-Scenario cars` still PASS, vehicle spawn audit.
Run with `-batchmode -nographics`; not played by hand with a real mouse.
