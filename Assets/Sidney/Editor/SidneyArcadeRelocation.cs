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
    /// <summary>The Harbor Arcade's move from First Street to Beacon Avenue (Nov 2026, Reports/Sidney/ArcadeRelocation):
    /// the town-rule checks of its new lot and of the lot it left, and review pictures of both from fixed cameras, so the
    /// same shots can be taken before and after the install.  Changes nothing in the scene.
    /// Run: -executeMethod SidneyHarbor.EditorTools.SidneyArcadeRelocation.Run [-arcadeShotTag before|after]</summary>
    public static class SidneyArcadeRelocation
    {
        const string Report = "Reports/Sidney/ArcadeRelocation";

        /// <summary>The arcade's former lot on First Street (the kit building's pivot, the middle of its front wall, its
        /// facing and size until Nov 2026).  The lot is left clear for its residential replacement; this is the record of
        /// where it is, and what the check below keeps clear.</summary>
        public static readonly Vector3 FormerPivot = new Vector3(-103.1f, 0f, -49.75f);
        public const float FormerYaw = 90f, FormerW = 10.5f, FormerD = 10f;

        static readonly List<string> Lines = new List<string>();
        static int fails;
        static void Check(bool ok, string what) { Lines.Add((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }
        static void Info(string what) => Lines.Add("INFO " + what);

        [MenuItem("Sidney Harbor/Harbor Arcade site check and shots (saved scene)")]
        public static void Run()
        {
            Lines.Clear(); fails = 0;
            var args = Environment.GetCommandLineArgs();
            int ti = Array.IndexOf(args, "-arcadeShotTag");
            string tag = ti >= 0 && ti + 1 < args.Length ? args[ti + 1] : "after";
            string shots = Report + "/shots-" + tag;
            bool ok = false;
            try
            {
                Directory.CreateDirectory(shots);
                EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                var town = GameObject.Find("Sidney (town)")?.transform; if (!town) throw new Exception("Sidney (town) not found");
                SidneyTownBuilder.Root = town;
                var layout = SidneyTownBuilder.LoadLayout();
                SidCozyData.Load();
                Physics.SyncTransforms();
                var poi = layout.L("pois").Cast<Dictionary<string, object>>().FirstOrDefault(p => p.S("kind") == "shop" && p.S("id") == "arcade" && p.Has("venue"));
                if (poi == null) throw new Exception("no arcade shop POI with a venue in sidney_layout.json");
                var front = poi.V3("front"); float yaw = poi.F("yaw") + 180f;
                var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward; var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;      // the building's right: west on the north side
                Lines.Add("tag " + tag + "; arcade lot front " + front.ToString("F2") + " facing yaw " + Mathf.Repeat(yaw, 360).ToString("F0") + "; former lot pivot " + FormerPivot.ToString("F2"));

                Rules(town, poi);

                // review pictures from fixed cameras (the same before and after)
                SidneyLook.SetTime(13f);
                var camGo = new GameObject("ShotCam"); var cam = camGo.AddComponent<Camera>(); cam.nearClipPlane = 0.1f; cam.farClipPlane = 500; cam.clearFlags = CameraClearFlags.Skybox;
                var b = front;
                Shot(cam, shots, "beacon-front", b + fwd * 19 + Vector3.up * 4.5f, b + Vector3.up * 4f - fwd * 2, 55);
                Shot(cam, shots, "beacon-near", b + fwd * 8.5f + Vector3.up * 2.0f, b + Vector3.up * 3.0f, 60);
                Shot(cam, shots, "beacon-from-west", b + right * 22 + fwd * 5 + Vector3.up * 3.0f, b + Vector3.up * 3.2f - right * 2, 55);
                Shot(cam, shots, "beacon-from-east", b - right * 22 + fwd * 5 + Vector3.up * 3.0f, b + Vector3.up * 3.2f + right * 2, 55);
                Shot(cam, shots, "beacon-top", b + fwd * 4 + Vector3.up * 60, b + fwd * 4, 50, true);
                var fFwd = Quaternion.Euler(0, FormerYaw, 0) * Vector3.forward; var fRight = Quaternion.Euler(0, FormerYaw, 0) * Vector3.right;
                var f0 = FormerPivot + Vector3.up * SurfaceY(FormerPivot);
                Shot(cam, shots, "former-corner", f0 + fFwd * 9 + fRight * 14 + Vector3.up * 5.5f, f0 - fFwd * 5 + Vector3.up * 1.0f, 58);
                Shot(cam, shots, "former-top", f0 - fFwd * 3 + Vector3.up * 60, f0 - fFwd * 3, 50, true);
                UnityEngine.Object.DestroyImmediate(camGo);
                ok = true;
            }
            catch (Exception e) { Lines.Add("EXCEPTION " + e); Debug.LogException(e); }
            Lines.Add("RESULT " + (ok && fails == 0 ? "PASS" : "FAIL") + " failures=" + fails);
            Directory.CreateDirectory(Report);
            File.WriteAllLines(Report + "/site-check-" + tag + ".txt", Lines);
            foreach (var l in Lines) Debug.Log("SIDNEY_ARCADE_SITE " + l);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        static float SurfaceY(Vector3 p)
        {
            float best = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, 40, p.z), Vector3.down, 80, ~0, QueryTriggerInteraction.Ignore))
                if (SidneyScenePolish.IsGround(h.collider)) best = Mathf.Max(best, h.point.y);
            return float.IsNegativeInfinity(best) ? 0.15f : best;
        }

        static bool Under(Transform t, Transform root) { for (var p = t; p; p = p.parent) if (p == root) return true; return false; }

        /// <summary>A building's footprint on the ground: its meshes' extent in its own frame (awnings and signs over the
        /// pavement included), as an oriented rectangle.</summary>
        struct Rect2 { public Vector2 c, u, v; public float hu, hv; public string name; }
        static Rect2 Footprint(Transform b)
        {
            var e = SidneyRebuild.LocalExtent(b); var s = b.lossyScale;
            var c = b.TransformPoint(new Vector3(e.center.x, 0, e.center.z));      // LocalExtent is in the building's scaled local frame
            var u = new Vector2(b.right.x, b.right.z).normalized; var v = new Vector2(b.forward.x, b.forward.z).normalized;
            return new Rect2 { c = new Vector2(c.x, c.z), u = u, v = v, hu = e.extents.x * s.x, hv = e.extents.z * s.z, name = b.name };
        }
        /// <summary>How far two rectangles overlap along their least-overlapping axis (negative: the gap between them).</summary>
        static float Overlap(Rect2 a, Rect2 b)
        {
            float best = float.MaxValue;
            foreach (var axis in new[] { a.u, a.v, b.u, b.v })
            {
                float ra = a.hu * Mathf.Abs(Vector2.Dot(a.u, axis)) + a.hv * Mathf.Abs(Vector2.Dot(a.v, axis));
                float rb = b.hu * Mathf.Abs(Vector2.Dot(b.u, axis)) + b.hv * Mathf.Abs(Vector2.Dot(b.v, axis));
                float d = Mathf.Abs(Vector2.Dot(b.c - a.c, axis));
                best = Mathf.Min(best, ra + rb - d);
            }
            return best;
        }

        static void Rules(Transform town, Dictionary<string, object> poi)
        {
            var front = poi.V3("front"); float yaw = poi.F("yaw") + 180f;
            string street = SidneyTownBuilder.ShopStreet("arcade");       // (Beacon Avenue until SH-087; Fourth Street since)
            var kits = town.GetComponentsInChildren<Transform>(true).Where(t => t.parent && (t.parent.name == "Storybook buildings" || t.parent.name == "Cozy buildings")).ToList();
            var arcades = kits.Where(t => t.name.StartsWith("cozy_arcade_")).ToList();
            Check(arcades.Count == 1, "one Harbor Arcade building in the town (" + arcades.Count + ": " + string.Join(", ", arcades.Select(a => a.position.ToString("F1"))) + ")");
            var stores = UnityEngine.Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(s => s.id == "arcade").ToList();
            Check(stores.Count == 1 && stores[0].outside && stores[0].room, "one Harbor Arcade store with a street door and a room (" + stores.Count + ")");
            var building = arcades.FirstOrDefault();
            if (!building) return;
            Check(Vector3.ProjectOnPlane(building.position - front, Vector3.up).magnitude < 0.05f && Mathf.Abs(Mathf.DeltaAngle(building.eulerAngles.y, yaw)) < 0.5f,
                "the arcade stands on its " + street + " lot: pivot " + building.position.ToString("F2") + " yaw " + building.eulerAngles.y.ToString("F0") + " (lot front " + front.ToString("F2") + ")");
            var store = stores.FirstOrDefault();
            if (store && store.outside)
            {
                // the street in front: the nearest street-graph edge to the door spot must be the arcade's
                var o = store.outside.position; float bestD = float.MaxValue; string nearest = "";
                foreach (var (ea, eb) in SidCozyData.Edges)
                {
                    var a = SidCozyData.Nodes[ea]; var bb = SidCozyData.Nodes[eb];
                    var ab = bb - a; ab.y = 0; var ap = o - a; ap.y = 0;
                    float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                    float d = (ap - ab * t).magnitude;
                    if (d < bestD) { bestD = d; nearest = SidMapMarkers.FullStreet(SidneyNeighbourHomes.StreetOf(o, out _)); }
                }
                Check(nearest == street && bestD < 12f, "the door spot outside " + o.ToString("F2") + " is on " + street + " ("+ bestD.ToString("F1") + " m from its centre line)");
                var marker = store.GetComponentsInChildren<SidDoorMarker>(true).FirstOrDefault();
                Check(marker && Vector3.ProjectOnPlane(marker.transform.position - store.outside.position, Vector3.up).magnitude < 4f, "the door's map badge stands at the new door" + (marker ? " (" + marker.transform.position.ToString("F1") + ")" : ""));
                var exit = store.room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.Door && i.target == store.outside);
                Check(exit && exit.label.Contains(street), "the room's way out leads back to the " + street + " door (" + (exit ? exit.label : "none") + ")");
                var entry = store.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == store.room);
                Check(entry && Vector3.ProjectOnPlane(entry.transform.position - front, Vector3.up).magnitude < 1.5f, "the street door into the arcade is at the new front" + (entry ? " (" + entry.transform.position.ToString("F1") + ")" : ""));
                Check(store.room.GetComponentsInChildren<SidInteractable>(true).Count(i => i.kind == SidKind.Arcade) == 20, "20 machines in the room");
            }

            // BLD-1: the footprint against the surface plan (road, kerb, roundabout: never; pavement: reported)
            if (SidneySurface.Load())
            {
                var meta = (Dictionary<string, object>)((Dictionary<string, object>)SidneyJson.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_buildings_meta.json").text))[building.name];
                float w = meta.F("w"), d = meta.F("d");
                var counts = new Dictionary<byte, int>(); int n = 0; string first = "";
                for (float x = -w / 2 + 0.125f; x < w / 2; x += 0.25f)
                    for (float z = -d + 0.125f; z <= 0.01f; z += 0.25f)
                    {
                        var p = building.TransformPoint(new Vector3(x, 0, z)); byte c = SidneySurface.ClassAt(p); n++;
                        counts[c] = (counts.TryGetValue(c, out var k) ? k : 0) + 1;
                        if ((c == SidneySurface.Road || c == SidneySurface.Kerb || c == SidneySurface.Round) && first == "") first = "; first at " + p.ToString("F2");
                    }
                int inStreet = new[] { SidneySurface.Road, SidneySurface.Kerb, SidneySurface.Round }.Sum(c => counts.TryGetValue(c, out var k) ? k : 0);
                Check(inStreet == 0, "BLD-1 the arcade's footprint (" + w + " x " + d + " m) touches no road or kerb: " + n + " samples, " + string.Join(", ", counts.OrderBy(kv => kv.Key).Select(kv => ClassName(kv.Key) + " " + kv.Value)) + first);
                // BLD-2: the door faces the street (road within 15 m straight out)
                float roadAt = -1; var df = building.forward; df.y = 0; df.Normalize();
                for (float s = 0; s <= 15f; s += 0.25f) if (SidneySurface.ClassAt(building.position + df * s) == SidneySurface.Road) { roadAt = s; break; }
                Check(roadAt >= 0, "BLD-2 the arcade faces " + street + ": road " + (roadAt >= 0 ? roadAt.ToString("F2") + " m" : "not found") + " straight out from the door");
                // the former lot, for its residential replacement
                var fr = Quaternion.Euler(0, FormerYaw, 0); var fc = new Dictionary<byte, int>(); int fn = 0;
                for (float x = -FormerW / 2 + 0.125f; x < FormerW / 2; x += 0.25f)
                    for (float z = -FormerD + 0.125f; z <= 0.01f; z += 0.25f) { var c = SidneySurface.ClassAt(FormerPivot + fr * new Vector3(x, 0, z)); fn++; fc[c] = (fc.TryGetValue(c, out var k) ? k : 0) + 1; }
                Info("former lot surface: " + fn + " samples, " + string.Join(", ", fc.OrderBy(kv => kv.Key).Select(kv => ClassName(kv.Key) + " " + kv.Value)));
            }
            else Check(false, "surface plan loads");

            // BLD-4: no overlap with any other building (the kit buildings, storybook and venues)
            var mine = Footprint(building);
            var near = kits.Where(t => t != building && Vector3.Distance(t.position, building.position) < 40).Select(t => (t, o: Overlap(mine, Footprint(t)))).OrderByDescending(x => x.o).ToList();
            var hits = near.Where(x => x.o > 0.05f).ToList();
            Check(hits.Count == 0, "BLD-4 the arcade overlaps no other building" + (hits.Count > 0 ? ": " + string.Join(", ", hits.Select(x => x.t.name + " " + x.o.ToString("F2") + " m")) : ""));
            foreach (var x in near.Take(3)) Info("neighbour " + x.t.name + " at " + x.t.position.ToString("F1") + ": " + (x.o > 0 ? "overlap " + x.o.ToString("F2") : "gap " + (-x.o).ToString("F2")) + " m");

            // nothing else stands inside the arcade (an old shell collider, a prop)
            Physics.SyncTransforms();
            var store0 = stores.FirstOrDefault();
            var ext = SidneyRebuild.LocalExtent(building);
            var inside = Physics.OverlapBox(building.TransformPoint(new Vector3(ext.center.x, 3.2f, ext.center.z)), new Vector3(ext.extents.x - 0.4f, 2.7f, ext.extents.z - 0.6f), building.rotation, ~0, QueryTriggerInteraction.Ignore)
                .Where(c => !Under(c.transform, building) && !(store0 && Under(c.transform, store0.transform)) && !SidneyScenePolish.IsGround(c) && !c.name.StartsWith("Ground") && !c.name.StartsWith("Surface") && !c.name.StartsWith("Land")).ToList();
            Check(inside.Count == 0, "nothing else stands inside the arcade" + (inside.Count > 0 ? ": " + string.Join(", ", inside.Take(8).Select(c => c.name + " " + c.transform.position.ToString("F1"))) : ""));
            // FUR-1: 1.5 m clear in front of the door
            var door = building.TransformPoint(new Vector3(0, 0, 0.07f));
            var block = Physics.OverlapBox(door + building.forward * 1.05f + Vector3.up * 1.1f, new Vector3(0.9f, 0.85f, 0.75f), building.rotation, ~0, QueryTriggerInteraction.Ignore)
                .Where(c => !Under(c.transform, building) && !(store0 && Under(c.transform, store0.transform)) && !SidneyScenePolish.IsGround(c)).ToList();
            Check(block.Count == 0, "FUR-1 the doorway is clear for 1.5 m" + (block.Count > 0 ? ": " + string.Join(", ", block.Select(c => c.name)) : ""));
            // CAR-2: no parked car within 9 m of the door
            var cars = town.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith("parked_car")).Where(t => Vector3.ProjectOnPlane(t.position - door, Vector3.up).magnitude < 9f).ToList();
            Check(cars.Count == 0, "CAR-2 no parked car within 9 m of the door" + (cars.Count > 0 ? ": " + string.Join(", ", cars.Select(c => c.position.ToString("F1"))) : ""));

            // the former lot: since the Beacon Avenue consolidation (Nov 2026) a neighbour's home stands there (SidneyNeighbourHomes);
            // nothing of the arcade, and nothing but the home and its yard
            var fr2 = Quaternion.Euler(0, FormerYaw, 0);
            var fcentre = FormerPivot + fr2 * new Vector3(0, 0, -FormerD / 2);
            var fy = SurfaceY(FormerPivot + fr2 * new Vector3(0, 0, -FormerD / 2));
            var leftCols = Physics.OverlapBox(new Vector3(fcentre.x, fy + 0.45f + 7f, fcentre.z), new Vector3(FormerW / 2 + 0.3f, 7f, FormerD / 2 + 0.3f), fr2, ~0, QueryTriggerInteraction.Collide)
                .Where(c => !SidneyScenePolish.IsGround(c) && !c.name.StartsWith("Ground") && !c.name.StartsWith("Surface") && !c.name.StartsWith("Land"))
                .Where(c => !c.GetComponentInParent<SidNeighbourHome>() && !c.GetComponentInParent<SidNeighbourYard>() && c.name != "Lawn").ToList();
            var home = UnityEngine.Object.FindObjectsByType<SidNeighbourHome>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault(h => h.Contains(fcentre));
            Check(home, "the former First Street lot holds a neighbour's home" + (home ? " (" + home.name + ", " + home.design + ", facing " + home.street + ")" : ""));
            Check(leftCols.Count == 0, "the former First Street lot has no other collider on it" + (leftCols.Count > 0 ? ": " + string.Join(", ", leftCols.Take(8).Select(c => c.name + " " + c.transform.position.ToString("F1"))) : ""));
            var inv = Matrix4x4.TRS(fcentre, fr2, Vector3.one).inverse;
            var leftR = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(r => r.enabled && r.bounds.size.x < 30 && r.bounds.size.z < 30 && r.bounds.max.y > fy + 0.4f && r.bounds.min.y > -5f)
                .Where(r => { var l = inv.MultiplyPoint3x4(r.bounds.center); return Mathf.Abs(l.x) < FormerW / 2 + 0.3f && Mathf.Abs(l.z) < FormerD / 2 + 0.3f; })
                .Where(r => !r.name.StartsWith("Ground") && !r.name.StartsWith("Surface") && !r.name.StartsWith("Land"))
                .Where(r => !r.GetComponentInParent<SidNeighbourHome>() && !r.GetComponentInParent<SidNeighbourYard>()).ToList();
            Check(leftR.Count == 0, "the former First Street lot shows nothing but the home standing on it" + (leftR.Count > 0 ? ": " + string.Join(", ", leftR.Take(10).Select(r => r.name + " " + r.bounds.center.ToString("F1"))) : ""));
            Info("former lot ground height " + fy.ToString("F2") + " at its middle " + fcentre.ToString("F1"));
        }

        static string ClassName(byte c) => c == SidneySurface.None ? "none (lot ground)" : c == SidneySurface.Road ? "road" : c == SidneySurface.Kerb ? "kerb" : c == SidneySurface.Pave ? "pavement" : c == SidneySurface.Round ? "roundabout" : c == SidneySurface.Verge ? "verge" : "class " + c;

        static void Shot(Camera cam, string dir, string name, Vector3 at, Vector3 look, float fov, bool top = false)
        {
            cam.transform.position = at; cam.fieldOfView = fov;
            if (top) cam.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward); else cam.transform.LookAt(look);
            var rt = new RenderTexture(1400, 900, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(1400, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1400, 900), 0, 0); tex.Apply();
            File.WriteAllBytes(dir + "/" + name + ".png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}
