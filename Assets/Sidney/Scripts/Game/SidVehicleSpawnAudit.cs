using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in physical spawn regressions. Requires an explicit report path and isolated save.</summary>
    public sealed class SidVehicleSpawnAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        readonly List<GameObject> fixtures = new List<GameObject>();
        readonly HashSet<BoxCollider> authoredInitiallyActive = new HashSet<BoxCollider>();
        readonly Dictionary<BoxCollider, Vector3> authoredPositions = new Dictionary<BoxCollider, Vector3>();
        string folder; int failures, errors; bool finished;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyVehicleSpawnAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Vehicle spawn acceptance").AddComponent<SidVehicleSpawnAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyVehicleSpawnAudit")); Directory.CreateDirectory(folder);
            foreach (var c in FindObjectsByType<BoxCollider>()) if (c.name == "parked_car") { authoredInitiallyActive.Add(c); authoredPositions[c] = c.transform.position; }
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string trace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message + " " + trace);
        }
        void Write(string s) { lines.Add(s); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string s) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + s); }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(240); if (!finished) { Check(false, "spawn checks finish within four minutes"); Finish(); } }
        void Finish()
        {
            finished = true;
            Check(errors == 0, "no Unity errors or exceptions");
            Write("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 ? 0 : 1);
        }
        GameObject Cube(string name, Vector3 position, Vector3 size, int layer = 0)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name; fixtures.Add(g);
            g.transform.SetPositionAndRotation(position, Quaternion.identity); g.transform.localScale = size; g.layer = layer; return g;
        }
        SidVehicle Car(string name, Vector3 size, Vector3 scale)
        {
            var root = new GameObject(name); fixtures.Add(root); root.transform.localScale = scale;
            var model = GameObject.CreatePrimitive(PrimitiveType.Cube); model.transform.SetParent(root.transform, false);
            model.transform.localPosition = Vector3.up * size.y / 2; model.transform.localScale = size;
            DestroyImmediate(model.GetComponent<Collider>());
            var box = root.AddComponent<BoxCollider>(); box.center = Vector3.up * size.y / 2; box.size = size;
            root.layer = 2; return root.AddComponent<SidVehicle>();
        }
        bool Penetrates(BoxCollider a, BoxCollider b)
        {
            return Physics.ComputePenetration(a, a.transform.position, a.transform.rotation, b, b.transform.position,
                b.transform.rotation, out _, out float depth) && depth > .025f;
        }
        void CaptureParking(SidVehicle car, string name)
        {
            var go = new GameObject("Parking review camera"); var cam = go.AddComponent<Camera>();
            cam.CopyFrom(Camera.main); cam.enabled = false; cam.fieldOfView = 55; cam.aspect = 1280f / 720;
            var at = car.transform.position;
            cam.transform.position = at - car.transform.forward * 5 + car.transform.right * 7 + Vector3.up * 4;
            cam.transform.LookAt(at + Vector3.up * .8f);
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            var previous = RenderTexture.active; cam.targetTexture = target; cam.Render(); RenderTexture.active = target;
            var texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); texture.Apply();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), texture.EncodeToPNG());
            RenderTexture.active = previous; cam.targetTexture = null; RenderTexture.ReleaseTemporary(target);
            Destroy(texture); Destroy(go);
        }
        void VerifyBody(SidVehicle car, string context)
        {
            Physics.SyncTransforms(); var body = car.GetComponent<BoxCollider>();
            bool bad = false;
            foreach (var other in Physics.OverlapBox(body.bounds.center, body.bounds.extents, Quaternion.identity, ~(1 << 4), QueryTriggerInteraction.Ignore))
            {
                if (other.transform.IsChildOf(car.transform)) continue;
                if (!Physics.ComputePenetration(body, body.transform.position, body.transform.rotation, other, other.transform.position,
                    other.transform.rotation, out var away, out float depth) || depth < .025f) continue;
                if (SidVehiclePlacement.IsGround(other) && away.y > .7f && depth < .06f) continue;
                Write("CONTACT " + other.name + " depth=" + depth); bad = true;
            }
            Check(car.gameObject.activeInHierarchy && !bad, context + " has a live body without solid penetration");
            Check(car.transform.position.y < .4f && car.transform.position.y > -.1f, context + " remains at street level, never on another roof");
            Check(SidVehiclePlacement.OnRoad(car.transform, SidVehiclePlacement.Measure(car.transform), car.transform.position, car.transform.rotation),
                context + " has its entire footprint on asphalt, clear of sidewalk and kerb");
        }
        IEnumerator Playing()
        {
            float until = Time.realtimeSinceStartup + 40;
            while ((!SidGame.I.Started || SidGame.I.Mode != SidGame.GameMode.Play) && Time.realtimeSinceStartup < until) yield return null;
            Check(SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play, "adventure reaches play");
            yield return new WaitForSecondsRealtime(1);
        }
        void VerifyHome(SidVehicle car, string context)
        {
            var housing = SidHousing.I;
            var plot = housing && housing.Owned != null ? housing.Plot(housing.Owned.plotId) : null;
            float nearest = float.PositiveInfinity;
            var frontage = plot != null ? plot.World(0, plot.size.y / 2 + 1.1f) : Vector3.zero;
            foreach (var edge in SidCozyData.Edges)
            {
                var a = SidCozyData.Nodes[edge.a]; var delta = SidCozyData.Nodes[edge.b] - a;
                if (delta.sqrMagnitude > .01f) nearest = Mathf.Min(nearest, Vector3.Distance(frontage, a + delta * Mathf.Clamp01(Vector3.Dot(frontage - a, delta) / delta.sqrMagnitude)));
            }
            Check(plot != null && car.gameObject.activeInHierarchy && Vector3.Distance(car.transform.position, frontage) <= nearest + 20.01f,
                context + " parks near its owned house using the closest street, not the legacy fixed position");
        }
        bool ClaimHome(bool distant)
        {
            var housing = SidHousing.I;
            var choices = housing.plots.Where(p => housing.IsFree(p.id) && housing.TypesFor(p).Count > 0);
            var ordered = distant ? choices.OrderByDescending(p => (p.World(0, 0) - SidCozyData.CarPos).sqrMagnitude) : choices.OrderBy(p => (p.World(0, 0) - SidCozyData.CarPos).sqrMagnitude);
            var plot = ordered.FirstOrDefault();
            return plot != null && housing.TestClaim(plot.id, "");
        }
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            Write("INFO initial ambient cars=" + SidTraffic.I.Cars.Count);
            var authored = FindObjectsByType<BoxCollider>(FindObjectsInactive.Include).Where(c => c.name == "parked_car").ToArray();
            Write("INFO authored parked cars=" + authored.Length + " initially active=" + authoredInitiallyActive.Count + " deferred=" + authored.Count(c => SidVehiclePlacement.Waiting(c.transform)));
            foreach (var pair in authoredPositions)
                if (Vector2.Distance(new Vector2(pair.Key.transform.position.x, pair.Key.transform.position.z), new Vector2(pair.Value.x, pair.Value.z)) > .1f)
                    Write("INFO relocated parking " + pair.Value + " -> " + pair.Key.transform.position);
            Check(authoredInitiallyActive.Count > 50 && authored.Where(c => authoredInitiallyActive.Contains(c)).All(c => c.gameObject.activeInHierarchy), "authored parking stays available instead of disappearing during validation");
            Check(authored.Where(c => !authoredInitiallyActive.Contains(c)).All(c => !c.gameObject.activeInHierarchy), "intentionally hidden scenery cars remain hidden");
            bool authoredClear = true;
            foreach (var body in authored)
                foreach (var other in authored)
                    if (body != other && body.gameObject.activeInHierarchy && other.gameObject.activeInHierarchy && Penetrates(body, other)) authoredClear = false;
            Check(authoredClear, "all authored parked bodies are pairwise separated");
            Check(authored.Where(c => c.gameObject.activeInHierarchy).All(c => SidVehiclePlacement.ParkingClear(c.transform, SidVehiclePlacement.Measure(c.transform), c.transform.position, c.transform.rotation)),
                "authored parking leaves traffic lanes and the roundabout clear");
            Check(authored.Where(c => c.gameObject.activeInHierarchy).All(c => SidVehiclePlacement.OnRoad(c.transform, SidVehiclePlacement.Measure(c.transform), c.transform.position, c.transform.rotation)),
                "every active authored parked car stays fully on asphalt");
            bool roundabout = true;
            for (int i = 0; i < 4; i++)
            {
                var facing = Quaternion.Euler(0, i * 90, 0);
                var at = SidCozyData.Roundabout + facing * Vector3.forward * SidCozyData.RoundaboutR;
                roundabout &= SidVehiclePlacement.Ground(at, out float height) && Mathf.Abs(height - .06f) < .01f
                    && SidVehiclePlacement.OnRoad(null, new Bounds(Vector3.up, new Vector3(1.83f, 2.03f, 3.5f)), at, facing * Quaternion.Euler(0, 90, 0));
            }
            Check(roundabout, "roundabout road supports vehicles at asphalt height instead of the old ground underneath");
            if (SidSave.HasSave) SidGame.I.Continue(); else SidGame.I.NewGame("Vehicle spawn verification", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Playing();
            var actual = SidVehicle.Player;
            Check(actual, "player car available");
            if (!actual) { Finish(); yield break; }
            if (SidHousing.I.Owned == null)
            {
                Check(!actual.gameObject.activeInHierarchy && !SidVehiclePlacement.Waiting(actual.transform) && !SidSave.State.hasCar, "no house means no visible car or queued spawn");
                Check(ClaimHome(false), "choosing a house automatically makes the player car available");
                yield return new WaitForSecondsRealtime(1.5f);
            }
            VerifyBody(actual, "initial session");
            VerifyHome(actual, "initial session");
            Write("INFO home parking position=" + actual.transform.position + " dimensions=" + SidVehiclePlacement.Measure(actual.transform));
            CaptureParking(actual, "home-street");
            Check(SidVehiclePlacement.ParkingClear(actual.transform, SidVehiclePlacement.Measure(actual.transform), actual.transform.position, actual.transform.rotation),
                "home parking leaves room for future traffic and taxis");
            actual.Stage(new Vector3(-128.4f, .2f, -11.31f), 90);
            VerifyBody(actual, "sidewalk fallback reproduction");
            CaptureParking(actual, "sidewalk-replacement");
            Write("INFO street replacement position=" + actual.transform.position);
            actual.ParkAtHome();
            // Reproduce the reported parked-car roof directly on an isolated piece of paving.
            var anchor = new Vector3(1000, 0, 1000);
            Cube("Surface_1_spawn fixture", anchor - Vector3.up * .1f, new Vector3(180, .2f, 180));
            var sidewalk = Cube("Surface_3_sidewalk fixture", anchor + Vector3.right * 65 + Vector3.up * .1f, new Vector3(4, .2f, 12));
            var shape = new Bounds(Vector3.up, new Vector3(2, 2, 4));
            Check(!SidVehiclePlacement.TryPose(null, shape, sidewalk.transform.position, 0, out _, out _), "sidewalk over underlying road cannot be accepted as a road support");
            Check(!SidVehiclePlacement.TryPose(null, shape, sidewalk.transform.position + Vector3.right * 2.4f, 0, out _, out _), "asphalt center is insufficient when part of the vehicle overhangs the sidewalk");
            var parked = Car("Parked roof fixture", new Vector3(1.9f, 2.03f, 3.6f), Vector3.one); parked.Stage(anchor, 0);
            var arriving = Car("Joining player's car", new Vector3(1.9f, 2.03f, 3.6f), Vector3.one); arriving.Stage(anchor, 0);
            Check(!Penetrates(parked.GetComponent<BoxCollider>(), arriving.GetComponent<BoxCollider>()), "same-frame arrival uses a different space");
            Check(SidVehiclePlacement.Ground(anchor, out float floor) && Mathf.Abs(floor) < .01f, "roof collider is never accepted as ground");
            arriving.transform.position = anchor + Vector3.up * 2.1f;
            typeof(SidVehicle).GetMethod("SnapToGround", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(arriving, new object[] { true });
            Check(Mathf.Abs(arriving.transform.position.y) < .05f, "ground-following cannot ratchet a vehicle onto another car");
            arriving.Stage(anchor, 0);
            var arrivingShape = SidVehiclePlacement.Measure(arriving.transform);
            var passing = parked.transform.position + Vector3.right * 2;
            Check(SidVehiclePlacement.VehiclesClear(arriving.transform, arrivingShape, passing, Quaternion.identity, .01f)
                && !SidVehiclePlacement.VehiclesClear(arriving.transform, arrivingShape, passing, Quaternion.identity),
                "moving cars can pass a parked car through a positive gap smaller than spawn clearance");
            var samples = new List<SidVehicle> { parked, arriving };
            parked.GetComponent<BoxCollider>().enabled = false;
            bool separated = true;
            for (int i = 0; i < 24; i++)
            {
                var car = Car("Concurrent car " + i, new Vector3(1.8f + i % 3 * .2f, 1.4f + i % 4 * .3f, 3.1f + i % 3 * .4f),
                    new Vector3(1 + i % 3 * .12f, 1, 1 + i % 2 * .15f));
                car.Stage(anchor, i * 37);
                if (!car.gameObject.activeInHierarchy) separated = false;
                foreach (var other in samples) if (Penetrates(car.GetComponent<BoxCollider>(), other.GetComponent<BoxCollider>())) separated = false;
                samples.Add(car);
            }
            Check(separated, "24 synchronous arrivals preserve separation across yaw, dimensions, scale and disabled layer-2 bodies");
            parked.GetComponent<BoxCollider>().enabled = true;
            Check(!SidVehiclePlacement.TryPose(null, new Bounds(Vector3.up, new Vector3(2, 2, 4)), new Vector3(5000, 0, 5000), 0, out _, out _), "missing ground rejects placement without using a fallback height");
            Check(!SidVehiclePlacement.TryPose(null, new Bounds(Vector3.up, new Vector3(2, 2, 4)), anchor, float.NaN, out _, out _), "nonfinite spawn variables fail closed");
            // A network visitor has no physical collider; use the real peer table without starting sockets.
            var originalNet = SidNet.I;
            var offline = new GameObject("Offline join fixture").AddComponent<SidNet>(); offline.enabled = false; SidNet.I = offline;
            var table = (IDictionary)typeof(SidNet).GetField("peers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(offline);
            var peerType = typeof(SidNet).GetNestedType("Peer", BindingFlags.NonPublic);
            var peer = Activator.CreateInstance(peerType, true); var avatar = new GameObject("Joining visitor");
            var visitor = anchor + Vector3.forward * 40;
            peerType.GetField("pos").SetValue(peer, visitor); peerType.GetField("avatar").SetValue(peer, avatar); table.Add((byte)9, peer);
            peerType.GetField("hasPosition").SetValue(peer, true);
            Check(!SidVehiclePlacement.TryPose(null, new Bounds(Vector3.up, new Vector3(2, 2, 4)), visitor, 0, out _, out _), "a newly joined collider-free peer blocks vehicle admission");
            peerType.GetField("avatar").SetValue(peer, null);
            Check(!SidVehiclePlacement.TryPose(null, new Bounds(Vector3.up, new Vector3(2, 2, 4)), visitor, 0, out _, out _), "known visitor positions reserve space before the avatar is created");
            peerType.GetField("avatar").SetValue(peer, avatar);
            peerType.GetField("pos").SetValue(peer, visitor - Vector3.up * 38);
            Check(SidVehiclePlacement.TryPose(null, new Bounds(Vector3.up, new Vector3(2, 2, 4)), visitor, 0, out _, out _), "a visitor in an underground interior does not occupy the street above");
            table.Clear(); Destroy(avatar); SidNet.I = originalNet; Destroy(offline.gameObject);
            // Fully occupied parking defers the vehicle; it becomes available once the obstruction is removed.
            var blocked = new Vector3(1300, 0, 1000);
            Cube("Surface_1_blocked fixture", blocked - Vector3.up * .1f, new Vector3(180, .2f, 180));
            var obstruction = Cube("All bays occupied", blocked + Vector3.up * 2, new Vector3(180, 4, 180), 2);
            var waiting = Car("Deferred player", new Vector3(2, 2, 4), Vector3.one); waiting.Stage(blocked, 0);
            Check(!waiting.gameObject.activeInHierarchy && SidVehiclePlacement.Waiting(waiting.transform), "no free space defers placement instead of creating a collision");
            Destroy(obstruction); yield return new WaitForSecondsRealtime(1.5f);
            Check(waiting.gameObject.activeInHierarchy && !SidVehiclePlacement.Waiting(waiting.transform), "deferred placement retries and succeeds after space becomes free");
            actual.Stage(anchor + Vector3.forward * 60, 0);
            SidPlayer.I.Teleport(actual.transform.position - actual.transform.right * 2, 0);
            actual.Enter(); Check(SidVehicle.Driving == actual && SidPlayer.I.InVehicle == actual, "player can enter the safely placed car");
            var driveStart = actual.transform.position; var wheelStart = actual.wheels[0].localRotation;
            actual.TestDrive(1, .2f, 2.2f); yield return new WaitForSecondsRealtime(2.4f);
            Check(Vector3.Distance(driveStart, actual.transform.position) > 1 && Quaternion.Angle(wheelStart, actual.wheels[0].localRotation) > 2,
                "player car drives, steers and rotates its wheels after placement");
            actual.TestDrive(0, 0, 1); yield return new WaitForSecondsRealtime(6);
            actual.Exit(); Check(!SidVehicle.Driving && !SidPlayer.I.InVehicle, "player can stop and exit the car");
            actual.ParkAtHome(); SidPlayer.I.Teleport(SidCozyData.Get("home").stand, 0);
            foreach (var g in fixtures) if (g) Destroy(g); fixtures.Clear(); yield return null;
            // The exact occupied lane must reject each traffic/taxi prefab, including immediate back-to-back calls.
            var net = SidTraffic.I; int admitted = 0; bool rejected = true;
            var prefabs = net.carPrefabs.Concat(new[] { SidTaxi.I.taxiPrefab }).Where(p => p).Distinct().ToArray();
            foreach (var prefab in prefabs)
            {
                SidTrafficCar sample = null;
                foreach (var edge in SidCozyData.Edges)
                {
                    sample = net.Spawn(prefab, edge.a, edge.b, .45f, 100 + admitted);
                    if (sample) break;
                }
                if (!sample) { rejected = false; continue; }
                admitted++;
                if (net.Spawn(prefab, sample.From, sample.To, sample.EdgeT(), 999)) rejected = false;
            }
            Check(admitted == prefabs.Length && rejected, "all ambient/taxi variants admit clear lanes and reject duplicates before physics advances (" + admitted + ")");
            for (int i = 0; i < 3; i++)
            {
                actual.ParkAtHome(); yield return new WaitForSecondsRealtime(.2f); VerifyBody(actual, "repeated parking " + i);
                VerifyHome(actual, "repeated parking " + i);
            }
            SidGame.I.SaveNow(false); SidGame.I.QuitToMenu(); yield return new WaitForSecondsRealtime(1);
            SidGame.I.Continue(); yield return Playing(); VerifyBody(actual, "save/reload");
            VerifyHome(actual, "save/reload");
            SidGame.I.QuitToMenu(); yield return new WaitForSecondsRealtime(1);
            SidGame.I.NewGame("Next player's life", new SidLook { modelId = SidLooks.DefaultModel }); yield return Playing();
            Check(!actual.gameObject.activeInHierarchy && !SidVehiclePlacement.Waiting(actual.transform), "new life removes previous house's car and reservations");
            SidGame.I.SaveNow(false); SidGame.I.QuitToMenu(); yield return new WaitForSecondsRealtime(1);
            SidGame.I.Continue(); yield return Playing();
            Check(!actual.gameObject.activeInHierarchy && !SidSave.State.hasCar, "saved homeless player still has no car after reload");
            Check(ClaimHome(true), "a distant newly chosen house enables the car automatically");
            yield return new WaitForSecondsRealtime(1.5f);
            VerifyBody(actual, "next new player"); VerifyHome(actual, "distant home");
            SidGame.I.SaveNow(false);
            yield return new WaitForEndOfFrame();
            var screenshot = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(folder, "final.png"), screenshot.EncodeToPNG()); Destroy(screenshot);
            Finish();
        }
    }
}
