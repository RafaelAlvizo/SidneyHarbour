# B24 — deliberate re-baseline of the Beacon §6.8 tripwire

Date: 26 Nov 2026
Reason: brown residential boundary fences ticket (see "Root cause" below)
Authorised by: the user, in session, after reviewing the two options

## Why the tripwire had to be re-baselined

`SidneyTownOverhaul.Environment` runs `SidneyTownEnvironment.Apply()` (which converts the baked brown
`M_Wood` boundary fences to the low white boundaries), then compares the Beacon building transforms
against `beacon-buildings-before.txt` and **throws before `SaveScene`** when they differ.

That baseline was written on 20 Oct 2026 and `Inspect()` only writes it `if (!File.Exists(path))`, so it
never refreshed itself. Since 20 Oct the town legitimately gained seven named venues (Morning Tide, the
Library, the Bank, the Department Store, the Stitchery, the Arcade, the Restaurant) and Buildings Update
1.0 deliberately changed which kit stands on which Beacon lot. The gate therefore failed on approved work,
every time, for everyone, and the protection it was meant to give was not in force (TOWN_RULES B24).

Consequence for this ticket: the 25 Nov run computed the fence conversion in full
(`environment.txt`: "residential: 28944 legacy wood-fence triangles lowered and painted white") and then
discarded it — `02a-environment.log:632`
`InvalidOperationException: Beacon building transforms changed; scene has not been saved.`
The saved scene kept the brown fences.

## The reviewed diff

Old baseline (20 Oct, 52 entries) vs the list measured on 25 Nov after `Apply()` (52 entries).
Every difference is an approved change; none is a Beacon building that moved unexpectedly. `Apply()`'s own
audit in `environment.txt` recorded "Beacon building transforms unchanged by this pass".

```
0a1,3
> Cozy buildings/cozy_arcade_0 (-103.1000, 0.1800, -49.7500) (0.0000, 0.7071, 0.0000, 0.7071) (1.0000, 1.0000, 1.0000)
> Cozy buildings/cozy_bank_0 (-112.0000, 0.1500, 12.7000) (0.0000, 1.0000, 0.0000, 0.0000) (1.0000, 1.0000, 1.0000)
> Cozy buildings/cozy_cafe_0 (-119.8000, 0.1500, -12.5500) (0.0000, 0.0000, 0.0000, 1.0000) (1.0000, 1.0000, 1.0000)
1a5,6
> Cozy buildings/cozy_dept_0 (-259.0000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (1.0000, 1.0000, 1.0000)
> Cozy buildings/cozy_library_0 (-108.4500, 0.1800, -12.5500) (0.0000, 0.0000, 0.0000, 1.0000) (1.0000, 1.0000, 1.0000)
10d14
< Cozy buildings/cozy_shop_4 (-103.1000, 0.1800, -49.7500) (0.0000, 0.7071, 0.0000, 0.7071) (1.0000, 1.0000, 1.0000)
20c24
< Storybook buildings/cozy_apartment_0 (-136.8000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.8755, 0.9460, 0.9936)
---
> Cozy buildings/cozy_stitchery_0 (-35.6500, 0.1500, -12.6000) (0.0000, 0.0000, 0.0000, 1.0000) (1.0000, 1.0000, 1.0000)
22,23d25
< Storybook buildings/cozy_apartment_0 (-330.5000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.9637, 0.9786, 0.9936)
< Storybook buildings/cozy_apartment_0 (-349.5000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (1.0617, 1.0276, 0.9936)
25,26d26
< Storybook buildings/cozy_apartment_1 (-143.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8930, 0.9407, 0.9688)
< Storybook buildings/cozy_apartment_1 (-285.8000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.8087, 0.8944, 0.9688)
28,41c28,42
< Storybook buildings/cozy_apartment_2 (-211.8000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.9234, 0.9461, 0.9688)
< Storybook buildings/cozy_shop_0 (-108.5000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.8545, 1.0411, 1.1800)
< Storybook buildings/cozy_shop_0 (-213.3000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9362, 1.0581, 1.1800)
< Storybook buildings/cozy_shop_0 (-366.0000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.9362, 1.0581, 1.1800)
< Storybook buildings/cozy_shop_10 (-82.3000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9336, 1.0568, 1.1800)
< Storybook buildings/cozy_shop_3 (-269.8000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.8323, 1.0196, 1.1800)
< Storybook buildings/cozy_shop_3 (-331.5000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8591, 1.0196, 1.1800)
< Storybook buildings/cozy_shop_7 (-116.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8544, 1.0493, 1.1800)
< Storybook buildings/cozy_shop_7 (-222.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9187, 1.0493, 1.1800)
< Storybook buildings/cozy_shop_7 (-356.5000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.9187, 1.0493, 1.1800)
< Storybook buildings/cozy_shoprow_1 (-192.8000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.9143, 1.0472, 1.1800)
< Storybook buildings/cozy_shoprow_1 (-261.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9143, 1.0472, 1.1800)
< Storybook buildings/cozy_shoprow_2 (-178.5000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (1.0534, 1.1167, 1.1800)
< Storybook buildings/cozy_shoprow_2 (-259.8000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.9937, 1.0869, 1.1800)
---
> Storybook buildings/cozy_apartment_2 (-349.5000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8089, 0.8944, 0.9688)
> Storybook buildings/cozy_restaurant_0 (-82.3000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (1.0000, 1.0000, 1.0000)
> Storybook buildings/cozy_shop_0 (-178.5000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9021, 1.0411, 1.1800)
> Storybook buildings/cozy_shop_0 (-347.0000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.9362, 1.0581, 1.1800)
> Storybook buildings/cozy_shop_1 (-330.5000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (1.0000, 1.0000, 1.0000)
> Storybook buildings/cozy_shop_10 (-356.5000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.8299, 1.0049, 1.1800)
> Storybook buildings/cozy_shop_11 (-211.8000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (1.0000, 1.0000, 1.0000)
> Storybook buildings/cozy_shop_11 (-39.1500, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8707, 1.0254, 1.1800)
> Storybook buildings/cozy_shop_3 (-201.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (1.0309, 1.1055, 1.1800)
> Storybook buildings/cozy_shop_6 (-136.8000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (1.0000, 1.0000, 1.0000)
> Storybook buildings/cozy_shop_7 (-143.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (1.0000, 1.0000, 1.0000)
> Storybook buildings/cozy_shop_7 (-192.8000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.9187, 1.0493, 1.1800)
> Storybook buildings/cozy_shop_7 (-261.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9187, 1.0493, 1.1800)
> Storybook buildings/cozy_shoprow_1 (-222.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9143, 1.0472, 1.1800)
> Storybook buildings/cozy_shoprow_1 (-285.8000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (1.0000, 1.0000, 1.0000)
43,44c44
< Storybook buildings/cozy_shoprow_2 (-367.0000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8944, 1.0372, 1.1800)
< Storybook buildings/cozy_shoprow_2 (-39.1500, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9242, 1.0521, 1.1800)
---
> Storybook buildings/cozy_shoprow_2 (-367.0000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8585, 1.0372, 1.1800)
46,48c46,49
< Storybook buildings/cozy_shoprow_4 (-201.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9132, 1.0466, 1.1800)
< Storybook buildings/cozy_shoprow_4 (-249.0000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.8828, 1.0314, 1.1800)
< Storybook buildings/cozy_shoprow_4 (-347.0000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.8371, 1.0086, 1.1800)
---
> Storybook buildings/cozy_shoprow_3 (-331.5000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8247, 1.0178, 1.1800)
> Storybook buildings/cozy_shoprow_4 (-213.3000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8371, 1.0086, 1.1800)
> Storybook buildings/cozy_shoprow_4 (-319.8500, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (1.0122, 1.0961, 1.1800)
> Storybook buildings/cozy_shoprow_4 (-366.0000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.8371, 1.0086, 1.1800)
52d52
< Storybook buildings/cozy_shoprow_5 (-319.8500, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8785, 1.0292, 1.1800)
```
