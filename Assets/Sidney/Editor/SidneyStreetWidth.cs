using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Narrower streets (Nov 2026).  The street widths live in sidney_cozy.json (traffic.kerbInset,
    /// beaconKerbInset, lane): SidTraffic.HalfWidth and SidneySurface.Narrow read them, so a full BuildScene lays the
    /// narrower streets by itself.  Install brings the saved scene up to date without a full rebuild, re-running each
    /// producer that depends on the width: the street surface (SidneySurface.Build), the zebra crossings, the signal
    /// poles, the parked cars (SidneyTownEnvironment.Parking), your car's bay, the named houses' front paths and
    /// driveways (SidneyRebuild.Approach), the street lights (SidneyStreetLights.Place), the navmesh and the map.
    /// Every step is idempotent.  Check measures the whole town (ST-5 and the rules it touches) and writes
    /// Reports/Sidney/StreetWidth/check.txt.</summary>
    public static class SidneyStreetWidth
    {
        const string ScenePath = "Assets/Sidney/Scenes/Sidney.unity", Report = "Reports/Sidney/StreetWidth";
        static readonly List<string> Log = new List<string>();

        // ------------------------------------------------------------ preview (no scene)
        /// <summary>The narrowed plan without touching the scene: the cross-section checks, and the plan itself for a
        /// preview image (LocalToolData/RoadWidth/narrowed_plan.bytes; LocalToolData is not committed).</summary>
        [MenuItem("Sidney Harbor/Narrower streets/Preview the narrowed plan")]
        public static void Preview()
        {
            var lines = new List<string> { "SidneyStreetWidth.Preview " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
            try
            {
                SidneySurface.Reload();
                lines.Add("narrowing: " + SidneySurface.NarrowSummary);
                lines.AddRange(SidneySurface.Log);
                Directory.CreateDirectory("LocalToolData/RoadWidth");
                SidneySurface.WritePlan("LocalToolData/RoadWidth/narrowed_plan.bytes");
                lines.AddRange(Sections(out _));
            }
            catch (Exception e) { lines.Add("EXCEPTION " + e); Debug.LogException(e); }
            Directory.CreateDirectory(Report);
            File.WriteAllLines(Report + "/preview.txt", lines);
            if (Application.isBatchMode) EditorApplication.Exit(lines.Any(l => l.StartsWith("EXCEPTION")) ? 1 : 0);
        }

        // ------------------------------------------------------------ the saved scene
        [MenuItem("Sidney Harbor/Narrower streets/Install on the saved scene")]
        public static void Install()
        {
            Log.Clear();
            Log.Add("SidneyStreetWidth.Install " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            bool ok = false;
            try
            {
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                SidCozyData.Load();
                SidneySurface.Reload();
                var town = GameObject.Find("Sidney (town)")?.transform;
                if (!town) throw new Exception("Sidney (town) not found in the saved scene");
                Log.Add("streets: half-width " + SidTraffic.ScanHalfWidth + " -> " + SidTraffic.HalfWidth("-305,160", "-235,160") + " m, Beacon Avenue " +
                    SidTraffic.ScanBeaconHalfWidth + " -> " + SidTraffic.HalfWidth("-305,0", "-235,0") + " m; lanes " + SidCozyData.Lane + " / " + SidCozyData.BeaconLane + " m from the centreline");

                // 1. the street surface (road, kerbs, pavements, verges, the roundabout and the lane lines), from the narrowed plan
                var surface = All("Street surface").FirstOrDefault();
                if (!surface) throw new Exception("no 'Street surface' in the saved scene");
                var parent = surface.parent; int index = surface.GetSiblingIndex();
                // what SidneySurface.Build makes is replaced; anything another pass hung under it is kept and moved across
                bool Ours(Transform t) => t.name.StartsWith("Surface_") || t.name.StartsWith("Roundabout") || t.name == "Lane lines";
                var foreign = surface.Cast<Transform>().Where(t => !Ours(t)).ToList();
                foreach (var t in foreign) t.SetParent(null, true);
                UnityEngine.Object.DestroyImmediate(surface.gameObject);
                SidneySurface.Log.Clear();
                SidneySurface.Build(parent);
                var built = parent.Cast<Transform>().Last(t => t.name == "Street surface"); built.SetSiblingIndex(index);
                foreach (var t in foreign) { t.SetParent(built, true); Log.Add("kept under the street surface: " + t.name); }
                Log.AddRange(SidneySurface.Log.Select(l => "surface: " + l));
                Physics.SyncTransforms();

                // 2. zebra crossings and the signal poles beside them
                var streets = All("Streets").FirstOrDefault(t => t.GetComponentsInChildren<SidSignal>(true).Length > 0);
                if (!streets) throw new Exception("no 'Streets' with signals in the saved scene");
                SidneyStreets.Log.Clear();
                SidneyStreets.RebuildCrosswalks(streets.parent);
                SidneyStreets.PlaceSignals(streets);
                Log.AddRange(SidneyStreets.Log.Select(l => "streets: " + l));

                // 3. your car's bay outside home, then the parked cars (the one producer; they keep clear of your bay)
                foreach (var car in UnityEngine.Object.FindObjectsByType<SidVehicle>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(v => v.playerCar))
                {
                    var p = SidCozyData.CarPos; float top = SidneySurface.Top(p);
                    var to = new Vector3(p.x, float.IsNaN(top) ? car.transform.position.y : top, p.z);
                    Log.Add("your car: " + car.transform.position.ToString("F2") + " -> " + to.ToString("F2"));
                    car.transform.SetPositionAndRotation(to, Quaternion.Euler(0, SidCozyData.CarYaw, 0));
                }
                Physics.SyncTransforms();
                Log.AddRange(SidneyTownEnvironment.ReseatParking(town).Select(l => "parking: " + l));

                // 4. the named houses' own front paths and driveways reach the moved pavement
                SidneyRebuild.Log.Clear();
                int houses = SidneyRebuild.RefreshApproaches(town);
                Log.Add("named houses' front paths and driveways laid again: " + houses);
                Log.AddRange(SidneyRebuild.Log.Select(l => "  " + l));

                // 5. street lights on the new kerb edge
                SidneyTownBuilder.Root = town; SidneyTownBuilder.PropsRoot = town.Find("Props");
                SidneyTownBuilder.LoadLayout();
                SidneyStreetLights.Log.Clear();
                Physics.SyncTransforms();
                SidneyStreetLights.Place(SidneyTownBuilder.PropsRoot);
                Physics.SyncTransforms();
                Log.AddRange(SidneyStreetLights.Log.Select(l => "lights: " + l));
                Log.AddRange(SidneyStreetLights.Check(SidneyTownBuilder.PropsRoot).Select(l => "lights: " + l));

                // 6. the navmesh: townsfolk keep to the pavements (SidneyStreets.RoadBlockers follow the new widths)
                var nav = UnityEngine.Object.FindAnyObjectByType<SidNavMesh>();
                if (!nav) throw new Exception("no navigation loader in the saved scene");
                var hidden = SidneyHousing.PrepareNavBake();
                try { nav.data = SidneyGameBuilder.BakeNavMesh(); }
                finally { SidneyHousing.RestoreNavBake(hidden); }
                EditorUtility.SetDirty(nav);
                Log.Add("navmesh baked again");

                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                Log.Add("scene saved");
                // 7. the map is a picture of the town from above: drawn again after saving (it sets the time of day)
                SidneyGameBuilder.RenderMap(null);
                Log.Add("map drawn again");
                ok = true;
            }
            catch (Exception e) { Log.Add("EXCEPTION " + e); Debug.LogException(e); }
            Directory.CreateDirectory(Report);
            File.WriteAllLines(Report + "/install.txt", Log);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>The roundabout only: its ring, the kerbs of the streets that run into it and the surface tiles round it, laid
        /// again in place on the saved scene (SidneySurface.RebuildRoundabout).  Widths, lanes, crossings, cars, lights and the
        /// navmesh stay as they are (its road blockers already cover the street up to the ring).</summary>
        [MenuItem("Sidney Harbor/Narrower streets/Lay the roundabout again on the saved scene")]
        public static void InstallRoundabout()
        {
            Log.Clear();
            Log.Add("SidneyStreetWidth.InstallRoundabout " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            bool ok = false;
            try
            {
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                SidCozyData.Load(); SidneySurface.Log.Clear(); SidneySurface.Reload();
                var surface = All("Street surface").FirstOrDefault();
                if (!surface) throw new Exception("no 'Street surface' in the saved scene");
                SidneySurface.RebuildRoundabout(surface);
                // the hand-placed patch this replaces (SidneyRoundaboutPolish.RepairApproachSeam, until Dec 2026)
                const string patch = "Surface_Roundabout_Approach_Seam";
                foreach (var old in All(patch).ToList()) { Log.Add("removed the old patch " + old.name); UnityEngine.Object.DestroyImmediate(old.gameObject); }
                AssetDatabase.DeleteAsset("Assets/Sidney/Town/Generated/ScenePolish/" + patch + ".asset");
                Log.Add("narrowing: " + SidneySurface.NarrowSummary);
                Log.AddRange(SidneySurface.Log.Select(l => "surface: " + l));
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                Log.Add("scene saved"); ok = true;
            }
            catch (Exception e) { Log.Add("EXCEPTION " + e); Debug.LogException(e); }
            Directory.CreateDirectory(Report);
            File.WriteAllLines(Report + "/install-roundabout.txt", Log);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        // ------------------------------------------------------------ checks
        /// <summary>The whole town, on the saved scene: street widths, pavements, kerbs, lanes, crossings, parked cars,
        /// furniture and taxi stands.  Changes nothing.</summary>
        [MenuItem("Sidney Harbor/Narrower streets/Check the saved scene")]
        public static void Check()
        {
            var lines = new List<string> { "SidneyStreetWidth.Check " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
            int fails = 0;
            try
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                SidCozyData.Load(); SidneySurface.Reload();
                Physics.SyncTransforms();
                lines.Add("narrowing: " + SidneySurface.NarrowSummary);
                lines.AddRange(Sections(out int sectionFails)); fails += sectionFails;
                lines.AddRange(SceneChecks(out int sceneFails)); fails += sceneFails;
                lines.AddRange(RoundaboutKerb(out int kerbFails)); fails += kerbFails;
            }
            catch (Exception e) { lines.Add("EXCEPTION " + e); fails++; }
            lines.Add(fails == 0 ? "RESULT PASS" : "RESULT FAIL " + fails);
            Directory.CreateDirectory(Report);
            File.WriteAllLines(Report + "/check.txt", lines);
            if (Application.isBatchMode) EditorApplication.Exit(fails == 0 ? 0 : 1);
        }

        struct Side { public float kerbFace, kerb, pave, verge; public byte beyond; }
        /// <summary>Walk out from the centreline at 5 cm steps: road, kerb, pavement, verge, then what lies beyond.</summary>
        static Side Walk(Vector3 c, Vector3 outward, Func<Vector3, byte> cls)
        {
            var s = new Side(); const float step = 0.05f; int k = 1;
            byte At(int i) => cls(c + outward * (i * step - step / 2));
            while (k < 400 && At(k) == SidneySurface.Road) k++;
            s.kerbFace = (k - 1) * step;
            int k0 = k; while (k < 400 && At(k) == SidneySurface.Kerb) k++; s.kerb = (k - k0) * step;
            k0 = k; while (k < 400 && At(k) == SidneySurface.Pave) k++; s.pave = (k - k0) * step;
            k0 = k; while (k < 400 && At(k) == SidneySurface.Verge) k++; s.verge = (k - k0) * step;
            s.beyond = At(k);
            return s;
        }

        /// <summary>ST-5 cross-sections: every street, at three points along every block, both sides.</summary>
        static List<string> Sections(out int fails)
        {
            var lines = new List<string>(); fails = 0; int samples = 0, bands = 0;
            var widths = new Dictionary<string, List<float>>();
            foreach (var (a, b) in SidCozyData.Edges)
            {
                var pa = SidCozyData.Nodes[a]; var pb = SidCozyData.Nodes[b];
                var dir = (pb - pa).normalized; var right = Vector3.Cross(Vector3.up, dir);
                float inset = SidTraffic.KerbInset(a, b), lane = SidTraffic.IsBeacon(a, b) ? SidCozyData.BeaconLane : SidCozyData.Lane;
                string kind = SidTraffic.IsBeacon(a, b) ? "Beacon Avenue" : "street";
                foreach (float t in new[] { 0.3f, 0.5f, 0.7f })
                {
                    var c = Vector3.Lerp(pa, pb, t);
                    var now = new[] { Walk(c, right, SidneySurface.ClassAt), Walk(c, -right, SidneySurface.ClassAt) };
                    var was = new[] { Walk(c, right, SidneySurface.ScannedAt), Walk(c, -right, SidneySurface.ScannedAt) };
                    float carriage = now[0].kerbFace + now[1].kerbFace, scanned = was[0].kerbFace + was[1].kerbFace;
                    if (!widths.ContainsKey(kind)) widths[kind] = new List<float>(); widths[kind].Add(carriage);
                    string where = a + " - " + b + " at " + t.ToString("F1");
                    samples++;
                    if (Mathf.Abs(carriage - (scanned - 2 * inset)) > 0.11f) { fails++; lines.Add("FAIL ST-5 width " + where + ": carriageway " + carriage.ToString("F2") + " m, scanned " + scanned.ToString("F2") + " less 2 x " + inset); }
                    for (int s = 0; s < 2; s++)
                    {
                        var n = now[s]; var o = was[s]; string side = where + (s == 0 ? " right" : " left");
                        if (Mathf.Abs(n.kerb - o.kerb) > 0.06f) { fails++; lines.Add("FAIL ST-5 kerb " + side + ": " + n.kerb.ToString("F2") + " m, was " + o.kerb.ToString("F2")); }
                        // a pavement band (garden behind it) keeps its width and moves in; the strip behind it is verge or a path
                        bool band = o.pave <= SidneySurface.SidewalkWidth + 0.06f && o.beyond == SidneySurface.None;
                        if (band)
                        {
                            bands++;
                            if (n.pave + 0.06f < o.pave || (n.verge > 0 && Mathf.Abs(n.pave - o.pave) > 0.06f)) { fails++; lines.Add("FAIL ST-5 pavement " + side + ": " + n.pave.ToString("F2") + " m, was " + o.pave.ToString("F2")); }
                            if (Mathf.Abs(n.pave + n.verge - (o.pave + inset)) > 0.11f) { fails++; lines.Add("FAIL ST-5 sidewalk moved " + side + ": pavement " + n.pave.ToString("F2") + " + verge " + n.verge.ToString("F2") + " m, expected " + (o.pave + inset).ToString("F2")); }
                        }
                        else if (n.pave + 0.06f < Mathf.Min(o.pave, SidneySurface.SidewalkWidth)) { fails++; lines.Add("FAIL ST-5 pavement " + side + ": " + n.pave.ToString("F2") + " m, was " + o.pave.ToString("F2")); }
                        // traffic keeps clear of the kerb: lane centre + half a car + 0.25 m
                        if (lane + 0.96f + 0.25f > n.kerbFace) { fails++; lines.Add("FAIL LANE " + side + ": lane " + lane + " m, kerb face " + n.kerbFace.ToString("F2") + " m"); }
                    }
                }
            }
            foreach (var kv in widths) lines.Add("ST-5 " + kv.Key + ": carriageway " + kv.Value.Min().ToString("F2") + "-" + kv.Value.Max().ToString("F2") + " m between kerbs (" + kv.Value.Count + " samples)");
            lines.Insert(0, (fails == 0 ? "PASS" : "FAIL") + " ST-5 cross-sections: " + samples + " samples on " + SidCozyData.Edges.Count + " streets, " + bands + " pavement bands moved in whole");
            return lines;
        }

        /// <summary>ST-5 at the roundabout, on the scene's own meshes (not the plan): seen from above every 5 cm, the road never
        /// touches pavement, verge or bare ground without a kerb between them, and every kerb beside the road has a face
        /// down to it.</summary>
        static List<string> RoundaboutKerb(out int fails)
        {
            var kinds = new Dictionary<Collider, byte>();
            foreach (var c in All("Street surface").SelectMany(t => t.GetComponentsInChildren<MeshCollider>(false)))
            {
                string n = c.name;
                byte kind = n.StartsWith("Surface_1_") || n == "Roundabout_road" ? SidneySurface.Road
                    : n.StartsWith("Surface_2_") || n == "Roundabout_kerbs" || n == "Roundabout_island" ? SidneySurface.Kerb
                    : n.StartsWith("Surface_3_") || n == "Roundabout_pavement" ? SidneySurface.Pave
                    : n.StartsWith("Surface_5_") ? SidneySurface.Verge : SidneySurface.None;
                if (kind != SidneySurface.None) kinds[c] = kind;
            }
            const float step = 0.05f, reach = 16f; int size = Mathf.RoundToInt(2 * reach / step);
            var hits = new RaycastHit[64]; var seen = new byte[size, size];
            Vector3 At(int i, int j) => SidneySurface.RbCenter + new Vector3(-reach + i * step + 0.013f, 0, -reach + j * step + 0.013f);
            for (int i = 0; i < size; i++)
                for (int j = 0; j < size; j++)
                {
                    int count = Physics.RaycastNonAlloc(At(i, j) + Vector3.up, Vector3.down, hits, 1.2f, ~0, QueryTriggerInteraction.Ignore);
                    float top = float.NegativeInfinity;
                    for (int h = 0; h < count; h++)
                        if (kinds.TryGetValue(hits[h].collider, out byte kind) && hits[h].point.y > top + 0.001f) { top = hits[h].point.y; seen[i, j] = kind; }
                }
            var bare = new List<Vector3>(); var open = new List<Vector3>(); int edges = 0;
            for (int i = 1; i < size - 1; i++)
                for (int j = 1; j < size - 1; j++)
                {
                    if (seen[i, j] != SidneySurface.Road) continue;
                    foreach (var (di, dj) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        byte next = seen[i + di, j + dj];
                        if (next == SidneySurface.Road) continue;
                        edges++;
                        if (next != SidneySurface.Kerb) { bare.Add(At(i, j)); continue; }
                        int count = Physics.RaycastNonAlloc(At(i, j) + Vector3.up * 0.125f, new Vector3(di, 0, dj), hits, step * 1.5f, ~0, QueryTriggerInteraction.Ignore);
                        if (!Enumerable.Range(0, count).Any(h => kinds.TryGetValue(hits[h].collider, out byte kind) && kind == SidneySurface.Kerb)) open.Add(At(i, j));
                    }
                }
            var lines = new List<string>(); fails = 0;
            foreach (var (bad, what) in new[] { (bare, "road edge samples at the roundabout with no kerb"), (open, "kerb samples at the roundabout with no face down to the road") })
            {
                lines.Add((bad.Count == 0 && edges > 0 ? "PASS" : "FAIL") + " ST-5 " + what + ": " + bad.Count + " of " + edges);
                if (bad.Count == 0 && edges > 0) continue;
                fails++;
                // one line for each place (samples within 3 m of each other)
                foreach (var place in bad.GroupBy(p => (Mathf.RoundToInt(p.x / 3), Mathf.RoundToInt(p.z / 3))).Take(12))
                    lines.Add("    " + place.Count() + " near " + place.First().ToString("F2"));
            }
            return lines;
        }

        static List<string> SceneChecks(out int fails)
        {
            var lines = new List<string>(); int f = 0;
            void Rule(string id, int bad, int of, string what, IEnumerable<string> examples)
            {
                lines.Add((bad == 0 ? "PASS " : "FAIL ") + id + " " + what + ": " + bad + " of " + of);
                if (bad > 0) { f++; lines.AddRange(examples.Take(12).Select(e => "    " + e)); }
            }
            bool OnRoad(Vector3 p) { var c = SidneySurface.ClassAt(p); return c == SidneySurface.Road || c == SidneySurface.Kerb && !SidneySurface.InIsland(p) || c == SidneySurface.Round; }
            var town = GameObject.Find("Sidney (town)")?.transform;
            // XW-1/2: a crossing on every leg of every junction, each lands on the kerb
            var zebra = All("Zebra crossings").Select(t => t.GetComponent<MeshFilter>()).FirstOrDefault(m => m && m.sharedMesh);
            int legs = 0; var adj = new Dictionary<string, List<string>>();
            foreach (var (a, b) in SidCozyData.Edges) { (adj.TryGetValue(a, out var la) ? la : adj[a] = new List<string>()).Add(b); (adj.TryGetValue(b, out var lb) ? lb : adj[b] = new List<string>()).Add(a); }
            var badLegs = new List<string>();
            foreach (var kv in adj.Where(k => k.Value.Count >= 3))
                foreach (var nb in kv.Value)
                {
                    legs++;
                    var p = SidCozyData.Nodes[kv.Key]; var dir = (SidCozyData.Nodes[nb] - p).normalized; var across = Vector3.Cross(Vector3.up, dir);
                    float s = SidTraffic.CrosswalkStart(SidTraffic.CrossHalf(kv.Key, -dir, adj)), hw = SidTraffic.HalfWidth(kv.Key, nb);
                    var mid = p + dir * (s + SidTraffic.CrosswalkWidth / 2);
                    // the road runs the whole width under the crossing, and kerb or pavement meets each end
                    bool ok = Enumerable.Range(0, 9).All(i => SidneySurface.ClassAt(mid + across * Mathf.Lerp(-hw + 0.6f, hw - 0.6f, i / 8f)) == SidneySurface.Road)
                        && !OnRoad(mid + across * (hw + 0.6f)) && !OnRoad(mid - across * (hw + 0.6f));
                    if (!ok) badLegs.Add(kv.Key + " towards " + nb);
                }
            Rule("XW-2", badLegs.Count, legs, "junction legs whose crossing spans the road kerb to kerb", badLegs);
            int stripes = zebra ? zebra.sharedMesh.vertexCount / 4 : 0;
            lines.Add("     zebra stripes " + stripes);
            // CAR-1: parked cars on the road, 0.2-0.4 m from the kerb, clear of the lane
            var cars = town ? town.GetComponentsInChildren<Transform>(false).Where(t => t.name == "parked_car" || t.name.StartsWith("parked_car")).ToList() : new List<Transform>();
            var badCars = new List<string>(); int carCount = 0;
            foreach (var car in cars)
            {
                if (car.parent && car.parent.name.StartsWith("parked_car")) continue;
                carCount++;
                var p = car.position; var fwd = car.forward; fwd.y = 0; fwd.Normalize(); var side = Vector3.Cross(Vector3.up, fwd);
                bool on = new[] { -0.96f, 0.96f }.All(x => new[] { -1.85f, 1.85f }.All(z => SidneySurface.ClassAt(p + side * x + fwd * z) == SidneySurface.Road));
                if (!on) badCars.Add(car.name + " " + p.ToString("F2") + " off the road");
            }
            Rule("CAR-1", badCars.Count, carCount, "parked cars wholly on the road", badCars);
            // FUR-1 / FUR-6: furniture, lamps, signal poles and taxi stands stand off the road and kerb
            var furniture = new List<Transform>();
            var props = town ? town.Find("Props") : null;
            if (props) foreach (Transform group in props) if (!group.name.StartsWith("parked_car")) foreach (Transform t in group) if (!t.name.StartsWith("parked_car") && t.gameObject.activeInHierarchy) furniture.Add(t);
            var streets = All("Streets").FirstOrDefault(t => t.GetComponentsInChildren<SidSignal>(true).Length > 0);
            var poles = streets ? streets.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("traffic_light")).ToList() : new List<Transform>();
            var badFur = furniture.Where(t => OnRoad(t.position)).Select(t => t.parent.name + "/" + t.name + " " + t.position.ToString("F2") + " on " + SidneySurface.ClassAt(t.position)).ToList();
            Rule("FUR-1", badFur.Count, furniture.Count, "town props standing on the road or kerb", badFur);
            var badPoles = poles.Where(t => SidneySurface.ClassAt(t.position) != SidneySurface.Pave).Select(t => t.parent.name + " pole " + t.position.ToString("F2") + " on " + SidneySurface.ClassAt(t.position)).ToList();
            Rule("FUR-1", badPoles.Count, poles.Count, "signal poles on the pavement", badPoles);
            // the taxi stand signs as the scene has them (several passes place them, RC4), and the waiting spots in the data
            var signs = town ? town.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Taxi stand ")).ToList() : new List<Transform>();
            var badStands = signs.Where(t => OnRoad(t.position)).Select(t => t.name + " " + t.position.ToString("F2") + " on " + SidneySurface.ClassAt(t.position) + " (scanned plan: " + SidneySurface.ScannedAt(t.position) + ")").ToList();
            Rule("FUR-6", badStands.Count, signs.Count, "taxi stand signs off the road and kerb", badStands);
            var badSpots = SidCozyData.Places.Where(pl => OnRoad(pl.stand)).Select(pl => pl.id + " waiting spot " + pl.stand.ToString("F1") + " on " + SidneySurface.ClassAt(pl.stand) + " (scanned plan: " + SidneySurface.ScannedAt(pl.stand) + ")").ToList();
            Rule("FUR-6", badSpots.Count, SidCozyData.Places.Count, "taxi waiting spots off the road and kerb", badSpots);
            // your car on the road at the kerb
            var mine = UnityEngine.Object.FindObjectsByType<SidVehicle>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(v => v.playerCar).ToList();
            var badMine = mine.Where(v => { var p = v.transform.position; var r = v.transform.right; var fw = v.transform.forward;
                return !new[] { -0.86f, 0.86f }.All(x => new[] { -1.72f, 1.72f }.All(z => SidneySurface.ClassAt(p + r * x + fw * z) == SidneySurface.Road)); })
                .Select(v => v.name + " " + v.transform.position.ToString("F2")).ToList();
            Rule("CAR-1", badMine.Count, mine.Count, "your car wholly on the road", badMine);
            var parkedOnMine = mine.SelectMany(v => cars.Where(pc => pc.gameObject.activeInHierarchy && !(pc.parent && pc.parent.name.StartsWith("parked_car"))
                && Vector3.Distance(pc.position, v.transform.position) < 4.8f && Mathf.Abs(Vector3.Dot(pc.position - v.transform.position, v.transform.right)) < 1.9f)
                .Select(pc => pc.name + " " + pc.position.ToString("F2") + " in your car's bay " + v.transform.position.ToString("F2"))).ToList();
            Rule("CAR-3", parkedOnMine.Count, mine.Count, "your car's bay clear of parked cars", parkedOnMine);
            // the surface in the scene is the narrowed one: no road mesh where the plan has pavement
            var roadMeshes = All("Street surface").SelectMany(t => t.GetComponentsInChildren<MeshFilter>(true)).Where(m => m.name.StartsWith("Surface_1_")).ToList();
            var verges = All("Street surface").SelectMany(t => t.GetComponentsInChildren<MeshFilter>(true)).Count(m => m.name.StartsWith("Surface_5_"));
            int stale = 0, probes = 0;
            foreach (var mf in roadMeshes)
            {
                var v = mf.sharedMesh.vertices;
                for (int i = 0; i + 3 < v.Length; i += 4 * 37)
                {
                    var c = mf.transform.TransformPoint((v[i] + v[i + 2]) / 2); if (Mathf.Abs(c.y - SidneySurface.RoadY) > 0.01f) continue;
                    probes++; if (SidneySurface.ClassAt(c) != SidneySurface.Road) stale++;
                }
            }
            Rule("ST-5", stale, probes, "road mesh quads (sampled) where the narrowed plan has no road", Enumerable.Repeat("a stale street surface: run Install", 1));
            lines.Add("     verge meshes " + verges);
            fails = f;
            return lines;
        }

        // ------------------------------------------------------------ review shots
        /// <summary>The same cameras before and after (Reports/Sidney/StreetWidth/&lt;-streetShots name&gt;/): a residential
        /// street and junction, Beacon Avenue and a junction on it, the roundabout approach, your car outside home, and
        /// the named houses' driveways.  Every camera is set from the street graph or a house, so it frames the same
        /// spot whatever the widths.</summary>
        public static void Shots()
        {
            var args = Environment.GetCommandLineArgs(); int ai = Array.IndexOf(args, "-streetShots");
            string dir = Report + "/" + (ai >= 0 && ai + 1 < args.Length ? args[ai + 1] : "shots");
            var lines = new List<string>();
            try
            {
                Directory.CreateDirectory(dir);
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                SidCozyData.Load();
                SidneyLook.SetTime(11f);
                var camGo = new GameObject("ShotCam"); var cam = camGo.AddComponent<Camera>(); cam.nearClipPlane = 0.1f; cam.farClipPlane = 600; cam.clearFlags = CameraClearFlags.Skybox;
                Vector3 N(string id) => SidCozyData.Nodes[id];
                Vector3 Mid(string a, string b, float t = .5f) => Vector3.Lerp(N(a), N(b), t);
                var up = Vector3.up;
                // a residential street, at eye height on the pavement and from above
                var r = Mid("-235,-160", "-165,-160");
                Shot(cam, dir, "street-eye", r + new Vector3(-14, 1.7f, -6.2f), r + new Vector3(12, 0.6f, 0));
                Shot(cam, dir, "street-above", r + new Vector3(-10, 11, -14), r + new Vector3(4, 0, 0));
                Shot(cam, dir, "junction-above", N("-235,-160") + new Vector3(-16, 18, -16), N("-235,-160"));
                Shot(cam, dir, "junction-top", N("-235,-80") + up * 42, N("-235,-80"), 50, true);
                // Beacon Avenue
                var bc = Mid("-235,0", "-165,0");
                Shot(cam, dir, "beacon-eye", bc + new Vector3(-16, 1.7f, -9.2f), bc + new Vector3(10, 1, 0));
                Shot(cam, dir, "beacon-junction", N("-165,0") + new Vector3(-18, 16, -18), N("-165,0"));
                foreach (var (name, z) in new[] { ("north", 1), ("south", -1) })
                    Shot(cam, dir, "roundabout-kerb-" + name, SidneySurface.RbCenter + new Vector3(-13, 5, -z * 2), SidneySurface.RbCenter + new Vector3(-10.5f, 0, z * 6.4f));
                Shot(cam, dir, "roundabout-top", SidneySurface.RbCenter + new Vector3(-4, 34, 0), SidneySurface.RbCenter, 50, true);
                Shot(cam, dir, "roundabout", SidneySurface.RbCenter + new Vector3(-36, 18, 0), SidneySurface.RbCenter + new Vector3(-8, 0, 0));
                // your car outside home, and the named houses' frontages
                var car = SidCozyData.CarPos;
                Shot(cam, dir, "home-car", car + new Vector3(-12, 6, 9), car);
                foreach (var name in new[] { "cozy_house_13", "cozy_house_14", "cozy_house_12" })
                {
                    var h = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == name && t.parent && t.parent.name == "Storybook buildings");
                    if (!h) { lines.Add("no " + name); continue; }
                    Shot(cam, dir, "frontage-" + name, h.position + h.forward * 16 + h.right * 6 + up * 7, h.position + h.forward * 6);
                }
                UnityEngine.Object.DestroyImmediate(camGo);
                lines.Add("OK");
            }
            catch (Exception e) { lines.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines(dir + "/shots.txt", lines);
            if (Application.isBatchMode) EditorApplication.Exit(lines.LastOrDefault() == "OK" ? 0 : 1);
        }

        static void Shot(Camera cam, string dir, string name, Vector3 at, Vector3 look, float fov = 55, bool top = false)
        {
            cam.transform.position = at; cam.fieldOfView = fov;
            if (top) cam.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward); else cam.transform.LookAt(look);
            var rt = new RenderTexture(1400, 900, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(1400, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1400, 900), 0, 0); tex.Apply();
            File.WriteAllBytes(dir + "/" + name + ".png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex);
        }

        static IEnumerable<Transform> All(string name)
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                foreach (var root in UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).GetRootGameObjects())
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                        if (t.name == name) yield return t;
        }
    }
}
