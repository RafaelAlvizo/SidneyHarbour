# B24 - second deliberate re-baseline of the Beacon §6.8 tripwire

Date: 26 Nov 2026, after `SidneyRebuild.InstallBuildingsUpdate`
Reason: Buildings Update 1.0 applied to the saved scene (see `Reports/Sidney/BuildingsUpdate/README.md`, *Saved-scene install*)

## Why

The baseline this branch carried was measured on 26 Nov on the branch's own 37 MB rebuild
(`beacon-rebaseline-2026-11-26.md`). The merge of `origin/SidneyHarbourMain` (`dae1ec31`) took origin's scene, whose
other Beacon lots carry the designs origin's chooser gave them, so that baseline no longer described the saved scene,
and `SidneyTownOverhaul.Environment` would have thrown before saving for the same reason as before. Re-measured with
`SidneyTownOverhaul.Inspect` on the scene as installed: 52 entries, as before.

## What the diff says

The five decorative storefronts are **not** in the diff: they stand exactly where, and as, the branch's rebuild put
them. Every line that changed is a *neighbouring* Beacon lot: the branch's full rebuild had given those lots other
designs, while the saved-scene install changes only the nine lots the data names and leaves every other building as
origin's scene has it.

```
--- beacon-buildings-before.txt (26 Nov, branch scene)
+++ beacon-buildings-before.txt (26 Nov, after the install)
@@ -30 +30,2 @@
-Storybook buildings/cozy_shop_0 (-189.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (1.0213, 1.1006, 1.1800)
+Storybook buildings/cozy_shop_0 (-213.3000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9362, 1.0581, 1.1800)
+Storybook buildings/cozy_shop_0 (-366.0000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.9362, 1.0581, 1.1800)
@@ -32,2 +32,0 @@
-Storybook buildings/cozy_shop_10 (-192.8000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.8299, 1.0049, 1.1800)
-Storybook buildings/cozy_shop_10 (-261.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8299, 1.0049, 1.1800)
@@ -35,2 +34 @@
-Storybook buildings/cozy_shop_11 (-39.1500, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8707, 1.0254, 1.1800)
-Storybook buildings/cozy_shop_3 (-178.5000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9107, 1.0453, 1.1800)
+Storybook buildings/cozy_shop_3 (-331.5000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8591, 1.0196, 1.1800)
@@ -39,0 +38,3 @@
+Storybook buildings/cozy_shop_7 (-356.5000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.9187, 1.0493, 1.1800)
+Storybook buildings/cozy_shoprow_1 (-192.8000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.9143, 1.0472, 1.1800)
+Storybook buildings/cozy_shoprow_1 (-261.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9143, 1.0472, 1.1800)
@@ -41 +42 @@
-Storybook buildings/cozy_shoprow_1 (-356.5000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.9143, 1.0472, 1.1800)
+Storybook buildings/cozy_shoprow_2 (-178.5000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (1.0534, 1.1167, 1.1800)
@@ -44,5 +45,4 @@
-Storybook buildings/cozy_shoprow_3 (-201.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (1.0267, 1.1033, 1.1800)
-Storybook buildings/cozy_shoprow_3 (-331.5000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8556, 1.0178, 1.1800)
-Storybook buildings/cozy_shoprow_3 (-347.0000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.9411, 1.0606, 1.1800)
-Storybook buildings/cozy_shoprow_4 (-213.3000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.8371, 1.0086, 1.1800)
-Storybook buildings/cozy_shoprow_4 (-366.0000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.8371, 1.0086, 1.1800)
+Storybook buildings/cozy_shoprow_2 (-39.1500, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9242, 1.0521, 1.1800)
+Storybook buildings/cozy_shoprow_3 (-189.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (1.0267, 1.1033, 1.1800)
+Storybook buildings/cozy_shoprow_4 (-201.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (0.9132, 1.0466, 1.1800)
+Storybook buildings/cozy_shoprow_4 (-347.0000, 0.1800, -12.5000) (0.0000, 0.0000, 0.0000, 1.0000) (0.8371, 1.0086, 1.1800)
```

## Third measurement: after merging PR #106 (Harbor Arcade to Beacon Avenue)

The merge of `origin/SidneyHarbourMain` at `be8b61cc` took the scene of PR #106, which already carried the
relocated Arcade, and `InstallBuildingsUpdate` was replayed on it (same 9 lots, same counts). Re-measured with
`SidneyTownOverhaul.Inspect`: 51 entries. The diff against the measurement above is exactly PR #106's change and
nothing else: the Arcade moves from First Street to its Beacon Avenue lot, and the storefront that stood there goes.

```
< Cozy buildings/cozy_arcade_0 (-103.1000, 0.1800, -49.7500) (0.0000, 0.7071, 0.0000, 0.7071) (1.0000, 1.0000, 1.0000)
> Cozy buildings/cozy_arcade_0 (-189.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (1.0000, 1.0000, 1.0000)
< Storybook buildings/cozy_shoprow_3 (-189.8000, 0.1800, 12.5000) (0.0000, 1.0000, 0.0000, 0.0000) (1.0267, 1.1033, 1.1800)
```
