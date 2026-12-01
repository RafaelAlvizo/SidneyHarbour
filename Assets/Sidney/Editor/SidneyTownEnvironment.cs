using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Repeatable, local corrections to the existing town. Does not regenerate streets or buildings.</summary>
    public static class SidneyTownEnvironment
    {
        public const string Folder = "Assets/Sidney/Town/Generated/Environment";
        public static readonly List<string> Log = new List<string>();
        static readonly List<Bounds> parkedBounds = new List<Bounds>();
        static Dictionary<string, object> layout;
        static Transform town;
        static float sea;

        public static void Apply()
        {
            Log.Clear();
            Directory.CreateDirectory(Folder);
            layout = SidneyTownBuilder.LoadLayout();
            SidCozyData.Load();
            town = GameObject.Find("Sidney (town)")?.transform;
            if (!town) throw new InvalidOperationException("Load the existing Sidney scene before applying environment corrections.");
            sea = layout.F("seaY", -1.7f);
            Physics.SyncTransforms();
            var game = Object.FindAnyObjectByType<SidGame>();
            if (game) { SidneyStreets.RebuildCrosswalks(game.transform); Log.Add(SidneyStreets.Log.Last()); }
            ResidentialBoundaries();
            ResidentialTreeClearance();
            EntryTreeClearance();
            TaxiStandClearance();
            Parking();
            Marina();
            CoastalSurfaces();
            ParkAndPromenade();
            Log.AddRange(SidneyLandscaping.FixPlants(treesOnly: true));
            Physics.SyncTransforms();
            Validate();
            Directory.CreateDirectory("Reports/Sidney/TownOverhaul");
            File.WriteAllLines("Reports/Sidney/TownOverhaul/environment.txt", Log);
            AssetDatabase.SaveAssets();
        }

        static bool Parked(Transform t) => t.name == "parked_car" ||
            System.Text.RegularExpressions.Regex.IsMatch(t.name, "^car_[0-9]+$") && !t.GetComponentInParent<SidVehicle>();

        static bool Ground(Collider c) => c is MeshCollider &&
            (c.name.StartsWith("Ground", StringComparison.Ordinal) || c.name.StartsWith("Surface", StringComparison.Ordinal) || c.name.StartsWith("Land", StringComparison.Ordinal));

        static float Height(Vector3 p, float fallback = float.NaN)
        {
            float best = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, 6, p.z), Vector3.down, 18, ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore))
                if (Ground(h.collider) && h.normal.y > .6f) best = Mathf.Max(best, h.point.y);
            return float.IsNegativeInfinity(best) ? fallback : best;
        }

        static Bounds BoundsOf(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToArray();
            var b = new Bounds(t.position, Vector3.zero);
            if (rs.Length == 0) return b;
            b = rs[0].bounds;
            foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds);
            return b;
        }

        static bool Occupied(Vector3 p, Vector3 half, Quaternion rotation, Transform own = null)
        {
            return Physics.OverlapBox(p, half, rotation, ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore)
                .Any(c => !Ground(c) && (!own || !c.transform.IsChildOf(own)) && !c.GetComponentInParent<SidVehicle>() &&
                    !c.GetComponentInParent<SidNPC>() && c.bounds.max.y > p.y - half.y + .12f);
        }

        /// <summary>The town's residential boundary fences are baked into the Ground_* chunk meshes in M_Wood, so
        /// every rebuild produces them at their original height in their original brown wood.  Until now only the
        /// post-build SidneyTownOverhaul.Environment pass converted them to the low white boundaries, and because
        /// that pass is not part of the build (RC6, B20), each rebuild brought the brown fences back.  BuildScene
        /// now calls this, so the saved scene carries the white boundaries without a post-build step.  Idempotent:
        /// ResidentialBoundaries returns at once when the scene already holds "White residential boundaries".</summary>
        public static void ApplyResidentialBoundaries(Transform townRoot = null)
        {
            Directory.CreateDirectory(Folder);
            town = townRoot ? townRoot : GameObject.Find("Sidney (town)")?.transform;
            if (!town) throw new InvalidOperationException("The Sidney town root is missing; the residential boundaries cannot be converted.");
            Physics.SyncTransforms();
            ResidentialBoundaries();
        }

        static void ResidentialBoundaries()
        {
            // The legacy fences are merged into the ground, not separate props. Restrict the correction to
            // their wood triangles in residential ground chunks; porches/buildings and Beacon are untouched.
            if (town.Find("White residential boundaries")) return;
            var white = MaterialCopy("M_Wood", "M_WhiteBoundary", new Color(.94f, .95f, .91f, 1));
            var parent = new GameObject("White residential boundaries").transform; parent.SetParent(town, false);
            int changed = 0;
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name.StartsWith("Ground_")).ToArray())
            {
                var source = mf.sharedMesh; var renderer = mf.GetComponent<MeshRenderer>();
                if (!source || !renderer || !SidneyMeshRepair.CanRead(source)) continue;
                var positions = source.vertices; var materials = renderer.sharedMaterials;
                var reduced = Object.Instantiate(source); bool edited = false;
                var whiteVertices = new List<Vector3>(); var whiteTriangles = new List<int>();
                for (int sub = 0; sub < source.subMeshCount && sub < materials.Length; sub++)
                {
                    if (!materials[sub] || !materials[sub].name.StartsWith("M_Wood", StringComparison.Ordinal)) continue;
                    var indices = source.GetTriangles(sub); var keep = new List<int>();
                    for (int j = 0; j < indices.Length; j += 3)
                    {
                        var points = new[] { mf.transform.TransformPoint(positions[indices[j]]), mf.transform.TransformPoint(positions[indices[j + 1]]), mf.transform.TransformPoint(positions[indices[j + 2]]) };
                        bool fence = points.All(p => p.x < -30 && Mathf.Abs(p.z) > 35 && p.y >= .09f && p.y < 2.6f);
                        if (!fence) { keep.Add(indices[j]); keep.Add(indices[j + 1]); keep.Add(indices[j + 2]); continue; }
                        foreach (var point in points)
                        {
                            var p = point; p.y = .15f + Mathf.Max(0, p.y - .15f) * .38f;
                            whiteTriangles.Add(whiteVertices.Count); whiteVertices.Add(p);
                        }
                        edited = true; changed++;
                    }
                    reduced.SetTriangles(keep, sub);
                }
                if (!edited) { Object.DestroyImmediate(reduced); continue; }
                reduced.name = source.name + "_low_boundaries";
                reduced = SaveMesh(reduced, mf.name + "_Ground"); mf.sharedMesh = reduced;
                var oldCollider = mf.GetComponent<MeshCollider>(); if (oldCollider) oldCollider.sharedMesh = reduced;
                var boundary = new Mesh { name = mf.name + "_WhiteBoundaries", indexFormat = IndexFormat.UInt32 };
                boundary.SetVertices(whiteVertices); boundary.SetTriangles(whiteTriangles, 0);
                boundary.SetColors(whiteVertices.Select(_ => Color.white).ToList());
                boundary.SetUVs(0, whiteVertices.Select(p => new Vector2((p.x + p.z) * .25f, p.y)).ToList());
                boundary.RecalculateNormals(); boundary.RecalculateBounds(); boundary = SaveMesh(boundary, boundary.name);
                var go = new GameObject(boundary.name); go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = boundary; go.AddComponent<MeshRenderer>().sharedMaterial = white;
                go.AddComponent<MeshCollider>().sharedMesh = boundary;
            }
            Log.Add("residential: " + changed + " legacy wood-fence triangles lowered and painted white; Beacon and building meshes preserved");
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            string path = Folder + "/" + name + ".asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved) { EditorUtility.CopySerialized(mesh, saved); Object.DestroyImmediate(mesh); return saved; }
            else AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static void ResidentialTreeClearance()
        {
            // Fixed views 02/03 exposed four separate tree prefabs planted directly through the front
            // picket lines at z=+/-88.5. Move only those confirmed trunks 1.4m onto their own lawns.
            int moved = 0;
            foreach (var original in new[] { new Vector2(-151.3f, -88.5f), new Vector2(-132.508f, -88.5f),
                new Vector2(-110.617f, -88.5f), new Vector2(-270.233f, 88.5f) })
            {
                var tree = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "street_tree" &&
                    Mathf.Abs(t.position.x - original.x) < .08f && Mathf.Abs(t.position.z - original.y) < .08f);
                if (!tree) continue;
                float previousGround = Height(tree.position);
                var p = tree.position; p.z += Mathf.Sign(original.y) * 1.4f; float height = Height(p);
                if (float.IsNaN(height) || float.IsNaN(previousGround) || Mathf.Abs(height - previousGround) > .2f)
                    throw new InvalidOperationException("Residential tree has no level lawn at " + p);
                p.y += height - previousGround;
                if (Occupied(p + Vector3.up * 1.1f, new Vector3(.72f, 1f, .72f), Quaternion.identity, tree))
                    throw new InvalidOperationException("Residential tree correction would hit another solid at " + p);
                tree.position = p; PrefabUtility.RecordPrefabInstancePropertyModifications(tree); moved++;
            }
            if (moved > 0) Log.Add("residential: " + moved + " standalone front-row trees moved 1.4m into lawns to clear picket fences; Beacon trees unchanged");
        }

        static void EntryTreeClearance()
        {
            // The occupied-home capture exposed this pink tree in the original 1.55m gate at
            // x[-200.73,-199.18], z88.08. Move its existing prefab onto the adjacent lawn, not along
            // the entry path. The exact original position makes this correction repeatable.
            var tree = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "street_tree" &&
                Mathf.Abs(t.position.x + 200.326f) < .08f && Mathf.Abs(t.position.z - 88.5f) < .08f);
            if (!tree) return;
            float previousGround = Height(tree.position);
            var destination = new Vector3(-202f, 0, 89.9f); float nextGround = Height(destination);
            if (float.IsNaN(previousGround) || float.IsNaN(nextGround) || Mathf.Abs(nextGround - previousGround) > .2f)
                throw new InvalidOperationException("Entry-tree correction has no level supporting lawn.");
            destination.y = tree.position.y + nextGround - previousGround;
            if (Occupied(destination + Vector3.up * 1.1f, new Vector3(.72f, 1f, .72f), Quaternion.identity, tree))
                throw new InvalidOperationException("Entry-tree correction would hit a solid on the adjacent lawn.");
            tree.position = destination;
            PrefabUtility.RecordPrefabInstancePropertyModifications(tree);
            Physics.SyncTransforms();
            Log.Add("residential: pink entry tree moved laterally/inward to " + destination.ToString("F3") + " to clear the original gate and straight approach at R_-20000_9363");
        }

        static void TaxiStandClearance()
        {
            var parent = GameObject.Find("Taxi stands"); if (!parent) return;
            var stands = parent.GetComponentsInChildren<Transform>(true)
                .Where(t => t.name.StartsWith("Taxi stand ", StringComparison.Ordinal)).ToArray();
            // The old polish pass left these as siblings. Moving a sign/bench then left its solid
            // collision in the road. Keep the collision in the same local space as the actual seat.
            foreach (var collider in parent.GetComponentsInChildren<BoxCollider>(true)
                .Where(c => c.name == "Taxi bench collider").ToArray()) Object.DestroyImmediate(collider.gameObject);
            foreach (var stand in stands)
            {
                var box = new GameObject("Taxi bench collider"); box.transform.SetParent(stand, false);
                box.transform.localPosition = new Vector3(1.4f, .42f, -.06f);
                box.AddComponent<BoxCollider>().size = new Vector3(1.55f, .84f, .62f);
            }
            var marina = stands.FirstOrDefault(t => t.name == "Taxi stand marina");
            if (marina && !TaxiClearOfTraffic(marina))
            {
                bool placed = false;
                foreach (float z in new[] { 169f, 170f, 171f, 151f, 150f })
                {
                    foreach (float x in new[] { -48f, -43f, -38f, -51f })
                    {
                        var p = new Vector3(x, 0, z); float y = Height(p);
                        if (float.IsNaN(y) || y < .05f || y > .4f) continue;
                        p.y = y; marina.SetPositionAndRotation(p, Quaternion.LookRotation(z > 160 ? Vector3.back : Vector3.forward));
                        Physics.SyncTransforms();
                        var center = marina.TransformPoint(new Vector3(.7f, .7f, 0));
                        if (!TaxiClearOfTraffic(marina) || Occupied(center, new Vector3(1.8f, .65f, .6f), marina.rotation, marina)) continue;
                        bool grounded = true;
                        foreach (float dx in new[] { -.9f, 0f, 1.4f, 2.3f })
                            foreach (float dz in new[] { -.5f, .5f })
                            {
                                var q = marina.TransformPoint(new Vector3(dx, 0, dz)); float ground = Height(q);
                                grounded &= !float.IsNaN(ground) && Mathf.Abs(ground - y) < .12f;
                            }
                        if (!grounded) continue;
                        placed = true; break;
                    }
                    if (placed) break;
                }
                if (!placed) throw new InvalidOperationException("Could not place the marina taxi bench clear of the driving and turning corridor.");
            }
            Physics.SyncTransforms();
            Log.Add("taxi stands: " + stands.Length + " bench colliders attached to their visual stands; marina position=" + (marina ? marina.position.ToString("F2") : "missing") + "; driving/turning corridor clear=" + (marina && TaxiClearOfTraffic(marina)));
        }

        static bool TaxiClearOfTraffic(Transform stand)
        {
            // Include the full sign, planter and bench, even where the paving plan ends the visible
            // road early: traffic still follows the authored graph through the marina forecourt.
            foreach (float x in new[] { -.9f, 0f, 1.4f, 2.3f })
                foreach (float z in new[] { -.55f, .55f })
                {
                    var p = stand.TransformPoint(new Vector3(x, 0, z));
                    foreach (var edge in SidCozyData.Edges)
                    {
                        var a = SidCozyData.Nodes[edge.a]; var b = SidCozyData.Nodes[edge.b];
                        var delta = b - a; float along = Mathf.Clamp01(Vector3.Dot(p - a, delta) / delta.sqrMagnitude);
                        var nearest = a + delta * along;
                        if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(nearest.x, nearest.z)) < SidTraffic.HalfWidth(edge.a, edge.b) + .7f) return false;
                    }
                }
            return true;
        }

        static void Parking()
        {
            // Imported cars are wider than the old primitives. A bay must fit the real renderer and collider,
            // remain clear of the moving lane, and leave the entire intersection/turning corridor available.
            var cars = town.GetComponentsInChildren<Transform>(true).Where(Parked)
                .OrderBy(t => t.parent ? t.parent.name : "").ThenBy(t => t.GetSiblingIndex()).ToList();
            foreach (var car in cars) car.gameObject.SetActive(false);
            Physics.SyncTransforms();
            parkedBounds.Clear();
            // your car's bay outside home (sidney_cozy.json playerCar) is yours: no parked car takes it (the vehicles
            // themselves are left out of Occupied, so it is reserved here)
            foreach (var mine in Object.FindObjectsByType<SidVehicle>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(v => v.playerCar))
                parkedBounds.Add(new Bounds(mine.transform.position + Vector3.up, new Vector3(2.6f, 2, 5.2f)));
            int used = 0, rejected = 0;
            foreach (var edge in SidCozyData.Edges)
            {
                var a = SidCozyData.Nodes[edge.a]; var b = SidCozyData.Nodes[edge.b];
                var delta = b - a; float length = delta.magnitude;
                if (length < 40) continue;
                var along = delta / length; var right = Vector3.Cross(Vector3.up, along);
                float width = SidTraffic.HalfWidth(edge.a, edge.b);
                float lane = Mathf.Abs(a.z) < .5f && Mathf.Abs(b.z) < .5f ? SidCozyData.BeaconLane : SidCozyData.Lane;
                // A single staggered bay on each side avoids rows of identical parked cars and gives entrances space.
                foreach (int side in new[] { -1, 1 })
                {
                    if (used >= cars.Count || used >= 64) break;
                    var car = cars[used]; car.gameObject.SetActive(true);
                    var rotation = Quaternion.LookRotation(along * side);
                    bool placed = false;
                    foreach (float fraction in new[] { side < 0 ? .36f : .64f, .5f, side < 0 ? .64f : .36f })
                    {
                        float distance = Mathf.Clamp(length * fraction, 18, length - 18);
                        // the kerb on this side, measured on the street surface (SidneySurface, ST-2): the bay keeps 0.3 m
                        // from it (CAR-1), and the car beside the lane keeps clear of the traffic driving past it
                        float kerb = KerbDistance(a + along * distance, right * side, width + 2f);
                        float offset = kerb - .96f - .3f;
                        var p = a + along * distance + right * side * offset;
                        p.y = SidneySurface.RoadY + .01f;
                        if (offset - lane < 2.1f) continue;
                        car.SetPositionAndRotation(p, rotation);
                        Physics.SyncTransforms();
                        var bounds = BoundsOf(car);
                        if (bounds.size.y > .1f) car.position += Vector3.up * (p.y - bounds.min.y);
                        Physics.SyncTransforms(); bounds = BoundsOf(car);
                        bool onRoad = true;
                        foreach (float x in new[] { -.96f, .96f })
                            foreach (float z in new[] { -1.85f, 1.85f })
                                onRoad &= SidneySurface.ClassAt(p + rotation * new Vector3(x, 0, z)) == SidneySurface.Road;
                        var check = new Bounds(bounds.center, bounds.size + new Vector3(.5f, 0, 1.1f));
                        if (!onRoad || FrontsVenue(p) || parkedBounds.Any(q => q.Intersects(check)) ||
                            Occupied(p + Vector3.up * 1.05f, new Vector3(1.02f, .87f, 2.15f), rotation, car)) continue;
                        parkedBounds.Add(check); placed = true; used++; break;
                    }
                    if (!placed) { car.gameObject.SetActive(false); rejected++; }
                }
            }
            foreach (var car in cars.Skip(used)) car.gameObject.SetActive(false);
            Log.Add("parking: " + used + " validated curb bays; " + (cars.Count - used) + " excess parked cars deactivated; " + rejected + " occupied bay candidates skipped");
        }

        /// <summary>Distance from a street's centreline to its kerb face on one side: the last road cell of the surface plan.</summary>
        static float KerbDistance(Vector3 centre, Vector3 outward, float max)
        {
            int k = 0;
            while (k * .05f <= max && SidneySurface.ClassAt(centre + outward * ((k + 1) * .05f)) == SidneySurface.Road) k++;
            return (k + 1) * .05f;
        }

        /// <summary>The saved scene (SidneyStreetWidth.Install): re-run the parking producer on an open town.</summary>
        internal static List<string> ReseatParking(Transform townRoot)
        {
            Log.Clear();
            layout = SidneyTownBuilder.LoadLayout();
            SidCozyData.Load();
            town = townRoot;
            Physics.SyncTransforms();
            Parking();
            return new List<string>(Log);
        }

        /// <summary>A named venue's front stays clear of parked cars (Morning Tide Coffee House: its door, the bistro sets
        /// and the sign are the view from across Beacon Avenue).  The venues are the shop POIs with a "venue" kit.</summary>
        static bool FrontsVenue(Vector3 bay)
        {
            foreach (var o in layout.L("pois"))
            {
                if (!(o is Dictionary<string, object> poi) || poi.S("kind") != "shop" || !poi.Has("venue") || !poi.Has("door")) continue;
                var d = poi.V3("door") - bay; d.y = 0;
                if (d.magnitude < 9f) return true;
            }
            return false;
        }

        /// <summary>The saved scene only: re-run the parking pass (the one producer of parked cars) without the rest of
        /// Apply, e.g. after a venue's front became a no-parking zone.  Reports which cars moved.</summary>
        [MenuItem("Sidney Harbor/Refresh parked cars (saved scene)")]
        public static void RefreshParking()
        {
            var lines = new List<string>();
            try
            {
                var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
                lines.AddRange(RefreshParkingInScene());
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene); UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
                lines.Add("OK");
            }
            catch (Exception e) { lines.Add("EXCEPTION " + e); Debug.LogException(e); }
            Directory.CreateDirectory("Reports/Sidney/CoffeeShop");
            File.WriteAllLines("Reports/Sidney/CoffeeShop/parking.txt", lines);
            if (Application.isBatchMode) EditorApplication.Exit(lines.LastOrDefault() == "OK" ? 0 : 1);
        }

        /// <summary>The parking pass on the scene that is open (a venue's install runs it before saving): returns which
        /// cars moved and the pass's own log.  The caller saves the scene.</summary>
        public static List<string> RefreshParkingInScene()
        {
            var lines = new List<string>();
            Log.Clear();
            layout = SidneyTownBuilder.LoadLayout();
            SidCozyData.Load();
            town = GameObject.Find("Sidney (town)")?.transform;
            if (!town) throw new InvalidOperationException("Sidney (town) not found");
            var cars = town.GetComponentsInChildren<Transform>(true).Where(Parked).ToList();
            var before = cars.ToDictionary(c => c, c => (c.gameObject.activeSelf, c.position));
            Physics.SyncTransforms();
            Parking();
            foreach (var c in cars)
            {
                var (on, at) = before[c];
                if (on != c.gameObject.activeSelf || (on && (at - c.position).sqrMagnitude > 0.01f))
                    lines.Add("moved " + c.name + ": " + (on ? at.ToString("F1") : "off") + " -> " + (c.gameObject.activeSelf ? c.position.ToString("F1") : "off"));
            }
            lines.AddRange(Log);
            return lines;
        }

        static void Marina()
        {
            RepairMarinaFingerEnds();
            MarinaCollision();
            var boats = town.GetComponentsInChildren<Transform>(true)
                .Where(t => t.name == "boat" && t.position.x > -10 && t.position.z > 125 && t.position.z < 220)
                .OrderBy(t => t.position.z).ThenBy(t => t.position.x).ToArray();
            int fitted = 0, moored = 0;
            foreach (var boat in boats)
            {
                // The two boats between adjacent finger piers have only 3.6 m between their centers.
                // Use the actual imported hull/rig extents, preserving its proportions and existing berth.
                var bounds = BoundsOf(boat);
                float fit = Mathf.Min(1, 2.85f / Mathf.Max(.01f, bounds.size.x), 9.0f / Mathf.Max(.01f, bounds.size.z));
                if (fit < .999f) { boat.localScale *= fit; fitted++; }
                boat.position = new Vector3(boat.position.x, sea, boat.position.z);
                // The legacy z=188 row sat beyond the 182.5 m ends of the finger piers. Use the existing,
                // empty south-side berths, clear of the breakwater and the central walking deck at z=160.
                if (boat.position.z > 183)
                {
                    foreach (float z in new[] { 150f, 151f, 152f, 174f })
                    {
                        var proposed = new Vector3(boat.position.x, sea, z);
                        var footprint = BoundsOf(boat); footprint.center += proposed - boat.position;
                        if (boats.Any(other => other != boat && footprint.Intersects(BoundsOf(other)))) continue;
                        bool wet = true;
                        foreach (float x in new[] { -footprint.extents.x - .1f, 0, footprint.extents.x + .1f })
                            foreach (float forward in new[] { -footprint.extents.z - .1f, 0, footprint.extents.z + .1f })
                        {
                            float ground = Height(proposed + new Vector3(x, 0, forward));
                            if (!float.IsNaN(ground) && ground > sea - .3f) wet = false;
                        }
                        if (!wet) continue;
                        boat.position = proposed; moored++; break;
                    }
                    if (boat.position.z > 183)
                        Log.Add("REVIEW boat has no wet berth: " + boat.position.ToString("F3") + " bounds=" + BoundsOf(boat));
                }
            }
            Physics.SyncTransforms();
            Log.Add("marina: " + fitted + " oversized boats proportionally fitted to existing berths; " + moored + " boats beyond pier ends moored in existing south berths; " + boats.Length + " waterline origins retained at " + sea.ToString("F2"));
        }

        static void RepairMarinaFingerEnds()
        {
            if (town.Find("Trimmed marina finger ends v2")) return;
            var mf = town.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.name == "Details_0_1");
            if (!mf || !SidneyMeshRepair.CanRead(mf.sharedMesh)) return;
            // Start from the preserved repair asset so an earlier correction cannot leave skewed piles.
            var original = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Sidney/Town/Generated/Repaired/Town/Details_0_1.asset");
            var mesh = Object.Instantiate(original ? original : mf.sharedMesh); var vertices = mesh.vertices; int changed = 0;
            var materials = mf.GetComponent<MeshRenderer>().sharedMaterials;
            var deckVertices = new HashSet<int>();
            for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
                if (materials[sub] && materials[sub].name == "M_Wood") foreach (int index in mesh.GetTriangles(sub)) deckVertices.Add(index);
            for (int i = 0; i < vertices.Length; i++)
            {
                if (!deckVertices.Contains(i)) continue;
                var p = mf.transform.TransformPoint(vertices[i]);
                // The last two south fingers run into the sloping rock breakwater. End their existing
                // boards just before that rock, keeping the central deck, posts and northern fingers intact.
                float end = Mathf.Abs(p.x - 80) < 1.3f ? 144.5f : Mathf.Abs(p.x - 92) < 1.3f ? 146.5f : float.NaN;
                if (float.IsNaN(end) || p.z >= end || p.y > -.7f) continue;
                p.z = end; vertices[i] = mf.transform.InverseTransformPoint(p); changed++;
            }
            if (changed == 0) { Object.DestroyImmediate(mesh); throw new InvalidOperationException("Expected south finger ends were not found; marina geometry unchanged."); }
            mesh.vertices = vertices; mesh.RecalculateBounds(); mesh.name = "MarinaClearOfBreakwater";
            mf.sharedMesh = SaveMesh(mesh, mesh.name);
            var existingCollider = mf.GetComponent<MeshCollider>(); if (existingCollider) existingCollider.sharedMesh = mf.sharedMesh;
            var oldDeck = town.Find("Ground marina decks"); if (oldDeck) Object.DestroyImmediate(oldDeck.gameObject);
            var oldMarker = town.Find("Trimmed marina finger ends"); if (oldMarker) Object.DestroyImmediate(oldMarker.gameObject);
            new GameObject("Trimmed marina finger ends v2").transform.SetParent(town, false);
            Log.Add("marina: " + changed + " deck vertices shortened at x80/z144.5 and x92/z146.5 to clear the rock breakwater");
        }

        static void MarinaCollision()
        {
            int staleRamp = 0;
            foreach (var box in town.GetComponentsInChildren<BoxCollider>(true).Where(c => c.name == "Collider ramp" &&
                Vector3.Distance(c.transform.position, new Vector3(-7.5f, -.55f, 160)) < .2f && c.size.x > 14.8f && c.size.z < 3.1f).ToArray())
            {
                // Its imported X-axis tilt slopes across the width although this ramp runs along X.
                // The exact visible ramp faces below replace the elevated invisible box floor.
                Object.DestroyImmediate(box); staleRamp++;
            }
            if (staleRamp > 0) Log.Add("marina: removed " + staleRamp + " incorrectly tilted approach box; exact ramp surface supplies collision");
            if (town.Find("Ground marina decks")) return;
            var source = town.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.name == "Details_0_1");
            if (!source || !SidneyMeshRepair.CanRead(source.sharedMesh)) return;
            var vertices = source.sharedMesh.vertices; var output = new List<Vector3>(); var indices = new List<int>();
            var triangles = source.sharedMesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var a = source.transform.TransformPoint(vertices[triangles[i]]);
                var b = source.transform.TransformPoint(vertices[triangles[i + 1]]);
                var c = source.transform.TransformPoint(vertices[triangles[i + 2]]);
                var normal = Vector3.Cross(b - a, c - a).normalized;
                if (normal.y < .7f || new[] { a, b, c }.Any(p => p.y < sea + .1f || p.y > .25f)) continue;
                int index = output.Count; output.Add(a); output.Add(b); output.Add(c); indices.AddRange(new[] { index, index + 1, index + 2 });
            }
            if (indices.Count == 0) throw new InvalidOperationException("Marina deck surface extraction produced no walkable faces.");
            var mesh = new Mesh { name = "MarinaDeckCollision", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(output); mesh.SetTriangles(indices, 0); mesh.RecalculateBounds(); mesh = SaveMesh(mesh, mesh.name);
            var deck = new GameObject("Ground marina decks"); deck.transform.SetParent(town, false);
            deck.AddComponent<MeshCollider>().sharedMesh = mesh;
            Physics.SyncTransforms();
            Log.Add("marina: " + indices.Count / 3 + " walkable deck/ramp triangles receive matching collision; original dock geometry retained");
        }

        static Material MaterialCopy(string source, string name, Color color, bool wet = false)
        {
            string path = Folder + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                var original = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/" + source + ".mat");
                mat = original ? new Material(original) : new Material(Shader.Find("Sidney/Lit"));
                mat.name = name; AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_CozyColor", color); mat.SetFloat("_Sat", .95f); mat.SetFloat("_Detail", .32f);
            mat.SetFloat("_Glossiness", wet ? .18f : .08f); mat.SetFloat("_Puddles", 0);
            EditorUtility.SetDirty(mat); return mat;
        }

        static void CoastalSurfaces()
        {
            // Town of Sidney's Glass Beach habitat survey: gravel high shore, cobbles middle shore,
            // boulder/cobble and seaweed at the low shore. Preserve the stylized terrain and walkway.
            var shingle = MaterialCopy("M_Gravel", "M_CoastalShingle", new Color(.63f, .64f, .59f, .82f));
            var wet = MaterialCopy("M_Gravel", "M_CoastalWetShingle", new Color(.40f, .46f, .43f, .86f), true);
            int replaced = 0;
            foreach (var renderer in town.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.name.StartsWith("Ground", StringComparison.Ordinal)) continue;
                var materials = renderer.sharedMaterials; bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (!materials[i]) continue;
                    if (materials[i].name.StartsWith("M_Sand", StringComparison.Ordinal)) { materials[i] = shingle; changed = true; replaced++; }
                    else if (materials[i].name.StartsWith("M_WetSand", StringComparison.Ordinal)) { materials[i] = wet; changed = true; replaced++; }
                }
                if (changed) renderer.sharedMaterials = materials;
            }
            string waterPath = Folder + "/M_CoastalWater.mat";
            var water = AssetDatabase.LoadAssetAtPath<Material>(waterPath);
            if (!water)
            {
                water = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/M_Water.mat"));
                water.name = "M_CoastalWater"; AssetDatabase.CreateAsset(water, waterPath);
            }
            water.SetColor("_Deep", new Color(.095f, .29f, .35f));
            water.SetColor("_Shallow", new Color(.29f, .53f, .52f));
            EditorUtility.SetDirty(water);
            foreach (var renderer in town.GetComponentsInChildren<MeshRenderer>(true))
                if (renderer.name.StartsWith("Water", StringComparison.Ordinal)) renderer.sharedMaterial = water;
            CoastalTransition(shingle, wet);
            UpperShingleMargin(shingle);
            Physics.SyncTransforms();
            DressShore();
            Log.Add("shore: " + replaced + " sandy material slots changed to grey coastal shingle; subdued Salish Sea water palette");
        }

        static void UpperShingleMargin(Material material)
        {
            if (town.Find("Ground upper shingle margin v2")) return;
            var previous = town.Find("Ground upper shingle margin"); if (previous) Object.DestroyImmediate(previous.gameObject);
            Physics.SyncTransforms();
            // The cream strip beside the rail is M_Pavers at y=.15, not M_Sand. Cover the visible
            // near shore as well as the southern reach; keep a six-metre paved approach to the pier.
            // The continuous main promenade west of x=-12 remains unchanged.
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            foreach (var stretch in new[] { new Vector2(-60, -77), new Vector2(-83, -250) })
            {
                int rows = Mathf.CeilToInt(Mathf.Abs(stretch.y - stretch.x) / 2f);
                int start = vertices.Count;
                for (int row = 0; row <= rows; row++)
                {
                    float z = Mathf.Lerp(stretch.x, stretch.y, row / (float)rows);
                    float inset = Mathf.Sin(z * .16f) * .12f;
                    foreach (float x in new[] { -11.7f + inset, -4.42f })
                    {
                        var point = new Vector3(x, 0, z); float y = Height(point);
                        if (float.IsNaN(y) || y < .05f || y > .4f) throw new InvalidOperationException("Unexpected promenade margin height at " + point);
                        point.y = y + .018f; vertices.Add(point);
                    }
                    if (row == 0) continue;
                    int k = start + (row - 1) * 2; triangles.AddRange(new[] { k, k + 3, k + 2, k, k + 1, k + 3 });
                }
            }
            var mesh = new Mesh { name = "UpperShingleMargin" }; mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0);
            mesh.SetColors(vertices.Select(_ => Color.white).ToList()); mesh.SetUVs(0, vertices.Select(p => new Vector2(p.x * .6f, p.z * .6f)).ToList());
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh = SaveMesh(mesh, mesh.name);
            var go = new GameObject("Ground upper shingle margin v2"); go.transform.SetParent(town, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = material;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            Log.Add("shore: grey shingle seaside margin from z=-60 to -250; six-metre paved pier access and continuous promenade west of x=-12 retained");
        }

        static void CoastalTransition(Material dry, Material wet)
        {
            if (town.Find("Ground coastal transition")) return;
            var vertices = new List<Vector3>(); var dryTriangles = new List<int>(); var wetTriangles = new List<int>();
            const int rows = 33;
            for (int row = 0; row <= rows; row++)
            {
                float z = -92 - row * 4.8f;
                float irregular = Mathf.Sin(row * .81f) * .22f + Mathf.Cos(row * 1.71f) * .12f;
                vertices.Add(new Vector3(-4.02f, .16f, z));
                vertices.Add(new Vector3(-2.65f + irregular, -.31f, z));
                vertices.Add(new Vector3(1.7f + irregular * 2, sea - .17f, z));
                if (row == 0) continue;
                int i = (row - 1) * 3;
                dryTriangles.AddRange(new[] { i, i + 4, i + 3, i, i + 1, i + 4 });
                wetTriangles.AddRange(new[] { i + 1, i + 5, i + 4, i + 1, i + 2, i + 5 });
            }
            var mesh = new Mesh { name = "CoastalShingleTransition" }; mesh.SetVertices(vertices);
            mesh.subMeshCount = 2; mesh.SetTriangles(dryTriangles, 0); mesh.SetTriangles(wetTriangles, 1);
            mesh.SetColors(vertices.Select(_ => Color.white).ToList()); mesh.SetUVs(0, vertices.Select(p => new Vector2(p.x * .45f, p.z * .45f)).ToList());
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh = SaveMesh(mesh, mesh.name);
            var go = new GameObject("Ground coastal transition"); go.transform.SetParent(town, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterials = new[] { dry, wet };
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            Log.Add("shore: continuous gently sloped dry/wet shingle transition south of the fishing pier; promenade and pier access retained");
        }

        static void DressShore()
        {
            if (town.Find("Coastal details")) return;
            var parent = new GameObject("Coastal details").transform; parent.SetParent(town, false);
            int count = 0;
            // Small, irregular groups on the existing cove/intertidal strip. Keep the beachcombing point open.
            var spots = new[] { new Vector3(-7.8f, 0, -22), new Vector3(-6.3f, 0, -25), new Vector3(-8.3f, 0, -39),
                new Vector3(-4.4f, 0, -44), new Vector3(-2.1f, 0, -48), new Vector3(-1.5f, 0, -58),
                new Vector3(-2.2f, 0, -105), new Vector3(-2.0f, 0, -133), new Vector3(-1.8f, 0, -190), new Vector3(-2.5f, 0, -224) };
            for (int i = 0; i < spots.Length; i++)
            {
                var p = spots[i]; float height = Height(p);
                if (float.IsNaN(height) || height < sea - .15f || height > .13f || SidneySurface.IsRoad(p)) continue;
                if (Occupied(new Vector3(p.x, height + .28f, p.z), new Vector3(.65f, .25f, .65f), Quaternion.identity)) continue;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Sidney/Props/rock_round_" + (i % 2) + ".fbx");
                if (!prefab) continue;
                var prop = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                prop.name = "Shore cobbles " + i; prop.transform.SetParent(parent, false);
                prop.transform.SetPositionAndRotation(new Vector3(p.x, height - .07f, p.z), Quaternion.Euler(0, i * 137.5f, 0));
                prop.transform.localScale = Vector3.one * (.34f + (i % 3) * .09f);
                count++;
            }
            Log.Add("shore: " + count + " grounded cobble groups added; existing driftwood retained");
        }

        static void ParkAndPromenade()
        {
            var paths = layout.D("paths");
            if (paths == null) return;
            var pathPoints = new List<Vector3>();
            foreach (string id in new[] { "park_inner", "promenade_park", "promenade_south" })
                if (paths.TryGetValue(id, out var raw)) foreach (var point in (List<object>)raw) pathPoints.Add(SidneyJson.ToV3((List<object>)point));
            if (paths.TryGetValue("park_inner", out var parkPath)) ContinuousParkPath(((List<object>)parkPath).Cast<List<object>>().Select(SidneyJson.ToV3).ToArray());
            var props = town.Find("Props"); if (!props) return;
            int seats = 0, cleared = 0;
            foreach (Transform t in props)
            {
                var p = t.position;
                if (p.x < -20 || p.x > 38 || p.z < 10 || p.z > 91) continue;
                if (t.name == "bench")
                {
                    var target = p.x > 15 ? p + Vector3.right * 12 : new Vector3(-5.147f, p.y, 28.362f);
                    var direction = target - p; direction.y = 0;
                    if (direction.sqrMagnitude > 1) t.rotation = Quaternion.LookRotation(-direction.normalized);
                    seats++;
                }
                if (!(t.name.StartsWith("shrub") || t.name.StartsWith("flowerbed") || t.name.StartsWith("planter"))) continue;
                var bounds = BoundsOf(t);
                // Keep the full width of existing park paths; only move an obstruction to an adjacent supported lawn.
                if (!pathPoints.Any(q => Mathf.Abs(q.x - bounds.center.x) < bounds.extents.x + 1.05f && Mathf.Abs(q.z - bounds.center.z) < bounds.extents.z + 1.05f)) continue;
                bool moved = false;
                foreach (var shift in new[] { Vector3.right * 2.5f, Vector3.left * 2.5f, Vector3.forward * 2.5f, Vector3.back * 2.5f })
                {
                    var candidate = p + shift; float y = Height(candidate);
                    if (float.IsNaN(y) || y < .15f || SidneySurface.ClassAt(candidate) != SidneySurface.None) continue;
                    if (pathPoints.Any(q => Vector2.Distance(new Vector2(q.x, q.z), new Vector2(candidate.x, candidate.z)) < 2)) continue;
                    if (Occupied(candidate + Vector3.up * .7f, new Vector3(.8f, .55f, .8f), Quaternion.identity, t)) continue;
                    t.position = new Vector3(candidate.x, y, candidate.z); moved = true; break;
                }
                if (moved) cleared++;
            }
            Log.Add("park: " + seats + " benches face the sea or preserved shell landmark; " + cleared + " obstructing planted props moved clear of existing paths");
        }

        static void ContinuousParkPath(Vector3[] points)
        {
            if (town.Find("Ground continuous shell path") || points.Length < 2) return;
            var vertices = new List<Vector3>(); var indices = new List<int>();
            for (int i = 0; i < points.Length; i++)
            {
                var tangent = points[Mathf.Min(i + 1, points.Length - 1)] - points[Mathf.Max(0, i - 1)]; tangent.y = 0;
                var side = Vector3.Cross(Vector3.up, tangent.normalized) * 1.65f;
                var center = points[i]; center.y = .335f;
                vertices.Add(center - side); vertices.Add(center + side);
                if (i == 0) continue;
                int k = (i - 1) * 2; indices.AddRange(new[] { k, k + 2, k + 3, k, k + 3, k + 1 });
            }
            // Order depends on the imported path direction; keep the walking surface front-facing.
            if (Vector3.Cross(vertices[indices[1]] - vertices[indices[0]], vertices[indices[2]] - vertices[indices[0]]).y < 0)
                for (int i = 0; i < indices.Count; i += 3) { int t = indices[i + 1]; indices[i + 1] = indices[i + 2]; indices[i + 2] = t; }
            var mesh = new Mesh { name = "ContinuousShellPath" }; mesh.SetVertices(vertices); mesh.SetTriangles(indices, 0);
            mesh.SetColors(vertices.Select(_ => Color.white).ToList()); mesh.SetUVs(0, vertices.Select(p => new Vector2(p.x * .25f, p.z * .25f)).ToList());
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh = SaveMesh(mesh, mesh.name);
            var go = new GameObject("Ground continuous shell path"); go.transform.SetParent(town, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = MaterialCopy("M_Gravel", "M_ParkPath", new Color(.81f, .79f, .69f, .78f));
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            Log.Add("park: connected ribbon follows the existing inner path, closing gaps at segmented joins");
        }

        public static void Validate()
        {
            if (!town) town = GameObject.Find("Sidney (town)")?.transform;
            if (!town) return;
            if (layout == null) layout = SidneyTownBuilder.LoadLayout();
            SidCozyData.Load(); sea = layout.F("seaY", -1.7f);
            var boats = town.GetComponentsInChildren<Transform>().Where(t => t.name == "boat" && t.position.z > 125).ToArray();
            int overlaps = 0, beyondPiers = boats.Count(t => t.position.z > 183);
            for (int i = 0; i < boats.Length; i++) for (int j = i + 1; j < boats.Length; j++)
                if (BoundsOf(boats[i]).Intersects(BoundsOf(boats[j]))) overlaps++;
            var cars = town.GetComponentsInChildren<Transform>().Where(Parked).ToArray();
            int junctionIntrusions = 0;
            foreach (var car in cars)
                if (SidCozyData.Nodes.Values.Any(p => Vector2.Distance(new Vector2(p.x, p.z), new Vector2(car.position.x, car.position.z)) < 16)) junctionIntrusions++;
            Log.Add("validation: active parked cars=" + cars.Length + "; parked junction intrusions=" + junctionIntrusions + "; overlapping marina boat bounds=" + overlaps + "; boats beyond finger piers=" + beyondPiers);
            int walkingFailures = ValidateWalking();
            int entryFailures = ValidateEntryApproach();
            AuditBuildings();
            if (overlaps > 0 || junctionIntrusions > 0 || beyondPiers > 0 || walkingFailures > 0 || entryFailures > 0)
            {
                Directory.CreateDirectory("Reports/Sidney/TownOverhaul");
                File.WriteAllLines("Reports/Sidney/TownOverhaul/environment.txt", Log);
                throw new InvalidOperationException("Environment spatial validation failed; see environment audit.");
            }
        }

        static int ValidateEntryApproach()
        {
            int samples = 0, blocked = 0;
            var player = Object.FindAnyObjectByType<SidPlayer>(FindObjectsInactive.Include);
            var controller = player ? player.GetComponent<CharacterController>() : null;
            float radius = controller ? controller.radius + controller.skinWidth : .33f;
            float step = controller ? controller.stepOffset : .35f;
            float bodyHeight = controller ? controller.height : 1.7f;
            // Three parallel player capsules cover a 0.9m approach, through the authored picket
            // opening and into the front lawn. Keep merged-ground colliders in this check because
            // the pickets are part of those meshes. The original concrete gate paving reaches y=.32
            // from adjoining ground at .15/.18: exclude only the real controller's climbable step
            // height, while retaining all tree/fence collisions above it.
            foreach (float x in new[] { -200.08f, -199.96f, -199.84f })
                for (int i = 0; i <= 14; i++)
                {
                    var p = new Vector3(x, 0, 87.4f + i * .2f); float height = Height(p); samples++;
                    if (float.IsNaN(height)) { blocked++; Log.Add("REVIEW entry approach lacks ground at " + p.ToString("F3")); continue; }
                    p.y = height;
                    var obstacles = Physics.OverlapCapsule(p + Vector3.up * (step + radius + .02f), p + Vector3.up * (bodyHeight - radius), radius,
                        ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore)
                        .Where(c => !c.GetComponentInParent<SidPlayer>() && !c.GetComponentInParent<SidNPC>() && !c.GetComponentInParent<SidWalker>()).ToArray();
                    if (obstacles.Length == 0) continue;
                    blocked++;
                    Log.Add("REVIEW entry approach at " + p.ToString("F3") + " blocked by " + string.Join(", ", obstacles.Select(c => c.name).Distinct()));
                }
            Log.Add("entry validation: R_-20000_9363 street-to-lawn approach; " + samples + " player capsules over 0.9m corridor, radius=" + radius.ToString("F2") + "m, stepOffset=" + step.ToString("F2") + "m; blocked=" + blocked);
            return blocked;
        }

        static int ValidateWalking()
        {
            int samples = 0, missing = 0, steps = 0; float maximumStep = 0;
            void Route(Vector3 a, Vector3 b)
            {
                int count = Mathf.CeilToInt(Vector3.Distance(a, b) / .5f); float previous = float.NaN;
                for (int i = 0; i <= count; i++)
                {
                    var point = Vector3.Lerp(a, b, i / (float)count); float height = Height(point);
                    samples++;
                    if (float.IsNaN(height)) { missing++; previous = float.NaN; continue; }
                    if (!float.IsNaN(previous))
                    {
                        float step = Mathf.Abs(height - previous); maximumStep = Mathf.Max(maximumStep, step);
                        if (step > .28f)
                        {
                            steps++;
                            Log.Add("REVIEW walking seam at " + point.ToString("F3") + " previousY=" + previous.ToString("F3") + " nextY=" + height.ToString("F3") + " delta=" + step.ToString("F3"));
                        }
                    }
                    previous = height;
                }
            }
            // the marina's deck and finger piers, while they stand (ticket 14J made the marina open water: sidney_layout.json "sea")
            var seaAreas = SidneySeaAreas.Load(layout); int inSea = 0;
            void Walk(Vector3 a, Vector3 b) { if (SidneySeaAreas.InSea(seaAreas, (a + b) / 2)) { inSea++; return; } Route(a, b); }
            Walk(new Vector3(-14, 0, 160), new Vector3(98, 0, 160));
            for (int x = 8; x <= 92; x += 12)
                Walk(new Vector3(x, 0, x == 80 ? 144.6f : x == 92 ? 146.6f : 143), new Vector3(x, 0, 181));
            if (inSea > 0) Log.Add("walking validation: " + inSea + " marina routes skipped: the marina is open water (sidney_layout.json \"sea\")");
            var paths = layout.D("paths");
            if (paths != null && paths.TryGetValue("park_inner", out var raw))
            {
                var points = ((List<object>)raw).Cast<List<object>>().Select(SidneyJson.ToV3).ToArray();
                for (int i = 0; i + 1 < points.Length; i++) Route(points[i], points[i + 1]);
            }
            Log.Add("walking validation: " + samples + " ground rays along marina approach, main deck, all finger piers and shell park path; unsupported=" + missing + "; steps over .28m=" + steps + "; largest height change=" + maximumStep.ToString("F3") + "m");
            return missing + steps;
        }

        static void AuditBuildings()
        {
            // Primary wall boxes exclude attached trim, flower boxes, roof overhangs and porch decorations.
            var walls = town.GetComponentsInChildren<BoxCollider>(true).Where(c => c.transform.parent &&
                (c.transform.parent.name == "Storybook buildings" || c.transform.parent.name == "Cozy buildings") && c.size.y > 2).ToArray();
            var rows = new List<string>(); int conflicts = 0;
            for (int i = 0; i < walls.Length; i++) for (int j = i + 1; j < walls.Length; j++)
            {
                var a = walls[i]; var b = walls[j];
                if (!Physics.ComputePenetration(a, a.transform.position, a.transform.rotation, b, b.transform.position, b.transform.rotation, out _, out float distance) || distance < .12f) continue;
                conflicts++;
                rows.Add(a.name + " " + a.transform.position.ToString("F2") + " / " + b.name + " " + b.transform.position.ToString("F2") + " wall-box penetration=" + distance.ToString("F3") + "m");
            }
            Log.Add("building audit: " + walls.Length + " primary building wall boxes (including dormant residential houses); structural overlaps over .12m=" + conflicts + "; Beacon building transforms unchanged by this pass");
            Directory.CreateDirectory("Reports/Sidney/TownOverhaul");
            File.WriteAllLines("Reports/Sidney/TownOverhaul/building-footprints.txt", rows.Count > 0 ? rows : new List<string> { "No primary wall-box overlaps over 0.12 m found." });
        }

        public static void Inspect()
        {
            var lines = new List<string>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name == "boat" || t.name == "boat_small" || t.name.StartsWith("Ground") || t.name.StartsWith("Details"))
                    lines.Add(t.name + " position=" + t.position.ToString("F3") + " bounds=" + BoundsOf(t) + " materials=" +
                        string.Join(",", t.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m).Select(m => m.name).Distinct()));
                var mf = t.GetComponent<MeshFilter>(); var mr = t.GetComponent<MeshRenderer>();
                if (!t.name.StartsWith("Ground_") || !mf || !mr || !SidneyMeshRepair.CanRead(mf.sharedMesh)) continue;
                for (int i = 0; i < mf.sharedMesh.subMeshCount && i < mr.sharedMaterials.Length; i++)
                    if (mr.sharedMaterials[i] && mr.sharedMaterials[i].name.StartsWith("M_Wood"))
                    {
                        var points = mf.sharedMesh.vertices; var tris = mf.sharedMesh.GetTriangles(i);
                        var bounds = new Bounds(); bool first = true;
                        foreach (int index in tris)
                        {
                            var point = t.TransformPoint(points[index]);
                            if (first) { bounds = new Bounds(point, Vector3.zero); first = false; } else bounds.Encapsulate(point);
                        }
                        lines.Add("WOOD " + t.name + " triangles=" + tris.Length / 3 + " bounds=" + bounds);
                    }
            }
            Directory.CreateDirectory("Reports/Sidney/TownOverhaul");
            File.WriteAllLines("Reports/Sidney/TownOverhaul/environment-inspection.txt", lines);
        }
    }
}
