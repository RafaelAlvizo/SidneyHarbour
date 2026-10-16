using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>Update 2.0 environment regression sweep, a hook for the integrator's automated test: stands the player
    /// 1.5-6 m around a spread of storybook buildings, swings the follow camera into and along each facade, and counts
    /// frames where a building renderer was shadows-only (the old foliage-fade bug: buildings turning see-through) or
    /// the camera sat inside geometry. Usage: <c>yield return SidEnvSweep.Run(40, log);</c> then read <see cref="Last"/>.</summary>
    public static class SidEnvSweep
    {
        public sealed class Result
        {
            public int buildings, samples, skipped, hiddenBuildingFrames, insideFrames, rescuedFrames, foliageFaded;
            public readonly List<string> lines = new List<string>();
            public bool Pass => hiddenBuildingFrames == 0 && insideFrames == 0;
            public override string ToString() =>
                (Pass ? "PASS" : "FAIL") + " environment sweep: " + buildings + " buildings, " + samples + " camera samples (" + skipped + " skipped), " +
                hiddenBuildingFrames + " frames with a building shadows-only, " + insideFrames + " frames with the camera inside geometry, " +
                rescuedFrames + " frames rescued by the camera penetration check, " + foliageFaded + " samples where foliage faded as intended";
        }
        public static Result Last;

        static readonly float[] Distances = { 1.5f, 3f, 6f };
        static readonly Collider[] probe = new Collider[16];
        const int Mask = ~((1 << 2) | (1 << 4) | (1 << 8));

        /// <summary>The kit buildings, Hazel's cottage included (other scenery is not a building).</summary>
        public static List<Transform> Buildings()
        {
            var list = new List<Transform>();
            foreach (var root in new[] { "Storybook buildings", "Cozy buildings", "Meshy town expansion" })
            {
                var go = GameObject.Find(root); if (!go) continue;
                foreach (Transform t in go.transform)
                    if (t.gameObject.activeInHierarchy && ((t.name.StartsWith("cozy_", StringComparison.Ordinal) && !t.name.StartsWith("cozy_far", StringComparison.Ordinal)) || t.name.Contains("cottage")))
                        list.Add(t);
            }
            list.Sort((a, b) => a.position.x != b.position.x ? a.position.x.CompareTo(b.position.x) : a.position.z.CompareTo(b.position.z));
            return list;
        }

        static bool Own(Collider c) => SidPlayer.I && c.transform.IsChildOf(SidPlayer.I.transform);

        /// <summary>Is the camera inside (or within 5 cm of) a collider other than the player's own?</summary>
        public static bool CameraInside(Vector3 p)
        {
            int n = Physics.OverlapSphereNonAlloc(p, 0.05f, probe, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!Own(probe[i])) return true;
            return false;
        }

        /// <summary>A building renderer the foliage fade (or anything else) left shadows-only, or null.</summary>
        static Renderer HiddenPart(Renderer[] parts)
        {
            foreach (var r in parts) if (r && r.enabled && r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) return r;
            foreach (var r in SidFoliageFade.Hidden) if (r && !SidFoliage.Qualifies(r)) return r;
            return null;
        }

        /// <summary>Runs the sweep on the game's own object (no harness needed) and writes every line to
        /// Reports/Sidney/Update2Audit/env-sweep.txt when it finishes. False when no game is running.</summary>
        public static bool Begin(int maxBuildings = 40)
        {
            if (!SidGame.I || Running) return false;
            SidGame.I.StartCoroutine(RunAndWrite(maxBuildings));
            return true;
        }
        public static bool Running { get; private set; }

        static IEnumerator RunAndWrite(int maxBuildings)
        {
            yield return Run(maxBuildings, s => Debug.Log("SIDNEY_ENV_SWEEP " + s));
            try
            {
                var dir = System.IO.Path.Combine(SidSave.ReportsDir, "Update2Audit");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, "env-sweep.txt"), Last != null ? Last.lines : new List<string> { "REVIEW sweep did not run" });
            }
            catch (Exception e) { Debug.LogWarning("SIDNEY_ENV_SWEEP report not written: " + e.Message); }
        }

        public static IEnumerator Run(int maxBuildings = 40, Action<string> log = null)
        {
            Running = true;
            try { yield return Sweep(maxBuildings, log); }
            finally { Running = false; }
        }

        static IEnumerator Sweep(int maxBuildings, Action<string> log)
        {
            var res = Last = new Result();
            void Log(string s) { res.lines.Add(s); log?.Invoke(s); }
            var pl = SidPlayer.I; var cam = SidCamera.I;
            if (!pl || !cam || !SidGame.I) { Log("REVIEW sweep needs a running game (player, camera)"); yield break; }
            var all = Buildings();
            if (all.Count == 0) { Log("REVIEW no storybook buildings found"); yield break; }
            int step = Mathf.Max(1, all.Count / Mathf.Max(1, maxBuildings));
            var startPos = pl.transform.position; float startYaw = pl.transform.eulerAngles.y;
            float camYaw = cam.yaw, camPitch = cam.pitch, camDist = cam.distance; bool fp = cam.firstPerson;
            if (fp) cam.SetFirstPerson(false);
            cam.mode = SidCamera.CamMode.Follow; cam.target = pl.transform;
            int rescuedAtStart = SidCamera.RescuedFrames;
            for (int b = 0; b < all.Count; b += step)
            {
                var t = all[b]; if (!t) continue;
                var parts = t.GetComponentsInChildren<Renderer>();
                if (parts.Length == 0) continue;
                res.buildings++;
                // footprint in the building's own (unscaled) frame
                var frame = Matrix4x4.TRS(t.position, Quaternion.Euler(0, t.eulerAngles.y, 0), Vector3.one).inverse;
                var lo = new Vector2(float.MaxValue, float.MaxValue); var hi = -lo; float top = t.position.y;
                foreach (var r in parts)
                {
                    var bb = r.bounds; top = Mathf.Max(top, bb.max.y);
                    for (int k = 0; k < 4; k++)
                    {
                        var c = frame.MultiplyPoint3x4(new Vector3((k & 1) == 0 ? bb.min.x : bb.max.x, 0, (k & 2) == 0 ? bb.min.z : bb.max.z));
                        lo = Vector2.Min(lo, new Vector2(c.x, c.z)); hi = Vector2.Max(hi, new Vector2(c.x, c.z));
                    }
                }
                var centre = (lo + hi) * 0.5f; var half = (hi - lo) * 0.5f;
                for (int a = 0; a < 8; a++)
                    for (int di = 0; di < Distances.Length; di++)
                    {
                        float ang = a * 45f * Mathf.Deg2Rad;
                        var ld = new Vector2(Mathf.Sin(ang), Mathf.Cos(ang));
                        float reach = Mathf.Abs(ld.x) * half.x + Mathf.Abs(ld.y) * half.y + Distances[di];
                        var local = centre + ld * reach;
                        var world = t.position + Quaternion.Euler(0, t.eulerAngles.y, 0) * new Vector3(local.x, 0, local.y);
                        var outward = Quaternion.Euler(0, t.eulerAngles.y, 0) * new Vector3(ld.x, 0, ld.y);
                        // stand on open ground (not on a roof, not inside something)
                        if (!Physics.Raycast(new Vector3(world.x, top + 5, world.z), Vector3.down, out var g, top + 30, Mask, QueryTriggerInteraction.Ignore)
                            || g.normal.y < 0.7f || g.collider.transform.IsChildOf(t) || g.point.y > t.position.y + 2.5f || g.point.y < t.position.y - 4f) { res.skipped++; continue; }
                        var at = g.point + Vector3.up * 0.05f;
                        if (Physics.CheckCapsule(at + Vector3.up * 0.35f, at + Vector3.up * 1.45f, 0.3f, Mask, QueryTriggerInteraction.Ignore)) { res.skipped++; continue; }
                        // camera into the facade (away), or along it either way
                        int mode = (a + di) % 3;
                        float yaw = Quaternion.LookRotation(outward).eulerAngles.y + (mode == 0 ? 0 : mode == 1 ? 90 : -90);
                        pl.Teleport(at, yaw);
                        cam.yaw = yaw; cam.pitch = (a & 1) == 0 ? 12 : 35; cam.distance = 4.2f; cam.Snap();
                        res.samples++;
                        bool faded = false, hiddenLogged = false, insideLogged = false;
                        for (int f = 0; f < 4; f++)
                        {
                            yield return null;
                            var hp = HiddenPart(parts);
                            if (hp) { res.hiddenBuildingFrames++; if (!hiddenLogged && res.hiddenBuildingFrames <= 25) Log("FAIL shadows-only " + hp.name + " of " + t.name + " camera " + cam.transform.position.ToString("F1")); hiddenLogged = true; }
                            if (f > 0 && CameraInside(cam.transform.position)) { res.insideFrames++; if (!insideLogged && res.insideFrames <= 25) Log("FAIL camera inside geometry near " + t.name + " at " + cam.transform.position.ToString("F2") + " player " + at.ToString("F1")); insideLogged = true; }
                            faded |= SidFoliageFade.Hidden.Count > 0;
                        }
                        if (faded) res.foliageFaded++;
                    }
            }
            res.rescuedFrames = SidCamera.RescuedFrames - rescuedAtStart;
            pl.Teleport(startPos, startYaw);
            cam.yaw = camYaw; cam.pitch = camPitch; cam.distance = camDist; cam.Snap();
            if (fp) cam.SetFirstPerson(true);
            Log(res.ToString());
        }
    }
}
