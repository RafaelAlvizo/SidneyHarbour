using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in solo check of "Call My Car" and of the destination list (-sidneyCarCallAudit [dir]): no car yet; the car
    /// is set down within 3 seconds in a free bay in front of the player in several town locations (it does not drive there),
    /// with no second car, on the ground and on asphalt, the lanes clear, the "This is your car" tag over it (and gone once the
    /// player is in), and it can be entered and driven normally afterwards; then the nineteen destinations in the order asked
    /// for, six to a page, the same list from both buttons.</summary>
    public sealed class SidCarCallAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder; int failures, errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyCarCallAudit") && !FindAnyObjectByType<SidCarCallAudit>())
                new GameObject("Car call audit").AddComponent<SidCarCallAudit>();
        }
        void Awake()
        {
            var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, "-sidneyCarCallAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "CarCallAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (m, s, t) => { if (t == LogType.Error || t == LogType.Exception) { errors++; results.Add("ERROR " + m); } };
            StartCoroutine(Guarded());
        }
        void Check(bool ok, string name) { results.Add((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); }
        void Info(string s) { results.Add("INFO " + s); File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); }
        void Finish() { done = true; Time.timeScale = 1; results.Add("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors); File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); Application.Quit(failures + errors == 0 ? 0 : 1);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures + errors == 0 ? 0 : 1);
#endif
        }
        /// <summary>A step that throws must not leave the run hanging in Play Mode, nor may a run that never ends.</summary>
        IEnumerator Guarded()
        {
            var stack = new Stack<IEnumerator>(); stack.Push(Run());
            float limit = Time.realtimeSinceStartup + 900;
            while (stack.Count > 0)
            {
                object step = null; bool more;
                if (Time.realtimeSinceStartup > limit) { Check(false, "finished within fifteen minutes"); break; }
                try { more = stack.Peek().MoveNext(); if (more) step = stack.Peek().Current; }
                catch (Exception e) { errors++; results.Add("ERROR the checks stopped: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()); break; }
                if (!more) { stack.Pop(); continue; }
                if (step is IEnumerator nested) { stack.Push(nested); continue; }
                yield return step;
            }
            if (!done) Finish();
        }
        bool done;
        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        RenderTexture screen; int shot;
        /// <summary>The picture the camera draws now, the HUD included (the canvas drawn by the camera for one frame: in batch
        /// mode nothing else draws the town).</summary>
        IEnumerator Shot(string name)
        {
            var cam = SidCamera.I.cam;
            if (!screen) screen = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { name = "Car call check" };
            var canvas = SidHUD.I ? SidHUD.I.GetComponentInParent<Canvas>() : null;
            if (canvas) canvas = canvas.rootCanvas;
            var mode = RenderMode.ScreenSpaceOverlay; float far = cam.farClipPlane; var shade = QualitySettings.shadows;
            cam.targetTexture = screen; cam.farClipPlane = 140f; QualitySettings.shadows = ShadowQuality.Disable;
            if (canvas) { mode = canvas.renderMode; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 1f; yield return null; Canvas.ForceUpdateCanvases(); yield return null; }
            cam.Render();
            var keep = RenderTexture.active; RenderTexture.active = screen;
            var tex = new Texture2D(screen.width, screen.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, screen.width, screen.height), 0, 0); tex.Apply();
            RenderTexture.active = keep;
            File.WriteAllBytes(Path.Combine(folder, (++shot).ToString("00") + "-" + name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            cam.targetTexture = null; cam.farClipPlane = far; QualitySettings.shadows = shade;
            if (canvas) { canvas.renderMode = mode; canvas.worldCamera = null; }
            yield return null; yield return null;
        }

        /// <summary>One call: the player stands at <paramref name="spot"/> facing <paramref name="yaw"/>, the car far away.</summary>
        IEnumerator Trip(SidPlayer player, SidVehicle car, string place, Vector3 spot, float yaw, float maxDist = 30f, bool picture = false)
        {
            // (the car starts well away: sent home first if it stands near this spot)
            if (Flat(car.transform.position, spot) < 40f) { car.ParkAtHome(true); yield return new WaitForSecondsRealtime(0.5f); }
            SidGame.I.PlaceAt(new SidSpawn { pos = spot, yaw = yaw }); yield return new WaitForSecondsRealtime(1.2f);
            var from = car.transform.position; var stand = player.transform.position; var ahead = player.transform.forward; ahead.y = 0; ahead.Normalize();
            Info(place + ": player at " + stand.ToString("F1") + " facing " + player.transform.eulerAngles.y.ToString("F0") + ", car at " + from.ToString("F1") + " (" + Flat(from, stand).ToString("F0") + " m away)");
            int cars = FindObjectsByType<SidVehicle>(FindObjectsInactive.Include).Count(v => v.playerCar);
            bool drove = false; float t0 = Time.realtimeSinceStartup;
            SidCarCall.Call();
            float took = Time.realtimeSinceStartup - t0;
            drove |= car.Autopilot || SidCarCall.Active;
            var parked = car.transform.position;
            Info(place + ": " + SidCarCall.Debug);
            Check(SidCarCall.Outcome == "arrived" && !SidCarCall.Active, place + ": Call My Car brings the car (" + SidCarCall.Outcome + ")");
            if (SidCarCall.Outcome != "arrived") yield break;
            Check(took < 3f, place + ": the car is there within 3 seconds (" + took.ToString("F2") + " s after the call)");
            // set down, not driven: it is at its place in the frame of the call, never on autopilot, and it stays put
            for (int k = 0; k < 20; k++) { yield return null; drove |= car.Autopilot || SidCarCall.Active || Flat(car.transform.position, parked) > 0.3f; }
            Check(!drove && Flat(from, parked) > 8f, place + ": it is set down at once, it does not drive over (moved " + Flat(from, parked).ToString("F0") + " m in the frame of the call)");
            float away = Flat(parked, stand), forward = Vector3.Dot(parked - stand, ahead);
            Check(away <= maxDist, place + ": it is right by the player (" + away.ToString("F1") + " m away)");
            Check(forward > 0, place + ": in front of the player, the way they face (" + forward.ToString("F1") + " m ahead)");
            Check(away > 1.6f, place + ": with room left for the player (" + away.ToString("F1") + " m)");
            Check(FindObjectsByType<SidVehicle>(FindObjectsInactive.Include).Count(v => v.playerCar) == cars, place + ": the same car, no second one appears");
            var shape = SidVehiclePlacement.Measure(car.transform);
            Check(Mathf.Abs(parked.y - stand.y) < 1.2f, place + ": it stands on the ground (" + (parked.y - stand.y).ToString("F2") + " m from the player's level)");
            Check(SidVehiclePlacement.OnRoad(car.transform, shape, car.transform.position, car.transform.rotation), place + ": it is parked fully on asphalt");
            Check(SidVehiclePlacement.ParkingClear(car.transform, shape, car.transform.position, car.transform.rotation), place + ": it leaves every traffic lane and the roundabout clear");
            Check(SidVehiclePlacement.VehiclesClear(car.transform, shape, car.transform.position, car.transform.rotation, 0.0f), place + ": clear of other cars and of the player");
            Check(car.door && car.door.enabled, place + ": its door is ready");
            Check(Mathf.Abs(SidSave.State.carPos.x - car.transform.position.x) < 0.5f && Mathf.Abs(SidSave.State.carPos.z - car.transform.position.z) < 0.5f, place + ": the saved car position is where it stands");
            // "This is your car": over this car, on screen once the view has it
            Check(SidCarTag.Over == car, place + ": the “" + SidCarTag.Words + "” tag is over the player's own car");
            if (picture)
            {
                yield return new WaitForSecondsRealtime(1.5f);
                var label = SidHUD.I.GetComponentsInChildren<UnityEngine.UI.Text>().FirstOrDefault(t => t.text == SidCarTag.Words);
                Check(SidCarTag.Visible && label, place + ": the tag shows on screen and reads “" + (label ? label.text : "nothing") + "”");
                if (label)
                {
                    // the tag sits over the car: its place on screen is just above where the car's roof is drawn
                    var roof = SidCamera.I.cam.WorldToScreenPoint(car.transform.TransformPoint(car.Footprint.center + Vector3.up * car.Footprint.extents.y));
                    var tagAt = RectTransformUtility.WorldToScreenPoint(null, label.transform.position);
                    Info(place + ": tag at " + tagAt.ToString("F0") + " on screen, the car's roof at " + ((Vector2)roof).ToString("F0"));
                    Check(Mathf.Abs(tagAt.x - roof.x) < 60 && tagAt.y > roof.y && tagAt.y - roof.y < 220, place + ": the tag floats just over the car");
                }
                yield return Shot(place.Split(' ')[0].ToLowerInvariant() + "-your-car");
            }
            // asking again with the car right here never adds a car or moves it
            SidCarCall.Call(); yield return null;
            Check((SidCarCall.Outcome == "here" || SidCarCall.Outcome == "arrived") && Flat(car.transform.position, parked) < 0.3f && FindObjectsByType<SidVehicle>(FindObjectsInactive.Include).Count(v => v.playerCar) == cars,
                place + ": a second call leaves the one car where it stands (" + SidCarCall.Outcome + ")");
            // walk up and drive it like any car
            player.Teleport(car.transform.position + car.transform.right * -2.3f, car.transform.eulerAngles.y + 90); yield return new WaitForSecondsRealtime(0.4f);
            car.Use(car.door); yield return new WaitForSecondsRealtime(0.6f);
            Check(SidVehicle.Driving == car, place + ": the player gets in and drives normally");
            SidWindows.CloseTop(); yield return null;          // (the "Where to?" card)
            yield return null;
            Check(SidCarTag.Over == null && !SidCarTag.Visible, place + ": the tag goes once the player is in the car");
            // forward, and (where a parked car stands right ahead of the bay) backwards: either way it answers the controls
            car.TestDrive(1, 0, 1.0f); yield return new WaitForSecondsRealtime(1.3f);
            float rolled = Mathf.Abs(car.Speed);
            car.TestDrive(-1, 0, 2f); yield return new WaitForSecondsRealtime(1.2f);
            rolled = Mathf.Max(rolled, Mathf.Abs(car.Speed));
            Check(rolled > 1.0f, place + ": it drives under the player's control (speed " + rolled.ToString("F1") + ")");
            car.TestDrive(0, 0, 0.1f);
            for (int k = 0; k < 20 && Mathf.Abs(car.Speed) > 1.2f; k++) yield return new WaitForSecondsRealtime(0.25f);
            car.Exit(); yield return new WaitForSecondsRealtime(0.6f);
            Check(SidVehicle.Driving != car && !player.InVehicle, place + ": and gets out again");
        }

        /// <summary>The destination list: the nineteen places in the order asked for, six to a page, the same from both buttons.</summary>
        static readonly string[] Wanted =
        {
            "My home", "Grace's House", "Harbour Homes Realty", "Sidney Harbour Department Store", "The Stitchery", "Sidney Library",
            "Fresh Market · Coming soon", "Fish Market", "Sidney Harbour Bank", "Sidney Bookstore", "Needle & Thread", "Saanich Motors",
            "Morning Tide Coffee House", "The Harbour Lights", "Harbour Arcade", "Seaside Florist", "Gulf Islands House", "Orchard Court",
            "Shoal Harbour Flats",
        };
        static UnityEngine.UI.Button Button(string name) => SidUI.RootRT.GetComponentsInChildren<UnityEngine.UI.Button>().FirstOrDefault(b => b.name == name && b.gameObject.activeInHierarchy);
        /// <summary>Every name the open list shows, page after page (pressing Next as a player would), and the page sizes.</summary>
        IEnumerator ReadList(List<string> names, List<int> pages)
        {
            for (int page = 0; page < 8; page++)
            {
                yield return null;
                var content = SidUI.RootRT.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == "Destinations" && r.gameObject.activeInHierarchy);
                if (!content) yield break;
                var here = content.GetComponentsInChildren<UnityEngine.UI.Button>().Select(b => b.name).Where(n => n != "Previous" && n != "Next").ToList();
                names.AddRange(here); pages.Add(here.Count);
                var next = content.GetComponentsInChildren<UnityEngine.UI.Button>().FirstOrDefault(b => b.name == "Next");
                if (!next) yield break;
                next.onClick.Invoke();
            }
        }
        IEnumerator Destinations(SidPlayer player, SidVehicle car)
        {
            player.Teleport(car.transform.position + car.transform.right * -2.3f, car.transform.eulerAngles.y + 90); yield return new WaitForSecondsRealtime(0.4f);
            car.Use(car.door); yield return new WaitForSecondsRealtime(0.8f);
            Check(SidVehicle.Driving == car, "destinations: the player is at the wheel");
            if (SidVehicle.Driving != car) yield break;
            // way one: the "Where to?" card that opens on getting in, its "Choose a destination" button
            var choose = Button("Choose a destination");
            Check(choose, "destinations: getting in offers “Choose a destination”");
            var first = new List<string>(); var firstPages = new List<int>();
            if (choose) { choose.onClick.Invoke(); yield return new WaitForSecondsRealtime(0.3f); yield return ReadList(first, firstPages); }
            while (SidWindows.HasOpen) { SidWindows.CloseTop(); yield return null; }
            // way two: the "Destinations" button on the road
            SidHUD.I.SetVisible(true); yield return new WaitForSecondsRealtime(0.5f);
            var road = Button("Destinations");
            Check(road, "destinations: the driving bar has a “Destinations” button");
            var second = new List<string>(); var secondPages = new List<int>();
            if (road) { road.onClick.Invoke(); yield return new WaitForSecondsRealtime(0.3f); yield return ReadList(second, secondPages); }
            while (SidWindows.HasOpen) { SidWindows.CloseTop(); yield return null; }
            Info("destinations from “Choose a destination”: " + string.Join(" | ", first) + "  (pages " + string.Join(", ", firstPages) + ")");
            Info("destinations from “Destinations”: " + string.Join(" | ", second) + "  (pages " + string.Join(", ", secondPages) + ")");
            Check(first.SequenceEqual(Wanted), "destinations: “Choose a destination” lists the 19 places in the order asked for");
            Check(second.SequenceEqual(Wanted), "destinations: “Destinations” lists the 19 places in the order asked for");
            Check(first.SequenceEqual(second) && firstPages.SequenceEqual(secondPages), "destinations: both buttons show the same list");
            Check(firstPages.SequenceEqual(new[] { 6, 6, 6, 1 }), "destinations: six to a page, four pages (" + string.Join(", ", firstPages) + ")");
            Check(first.Count == first.Distinct().Count() && first.Count == 19, "destinations: nineteen places, none twice (" + first.Count + ")");
            Check(first.Contains("Harbour Arcade") && !first.Any(n => n.Contains("Harbor Arcade")), "destinations: the arcade reads “Harbour Arcade”");
            // a destination still starts its drive
            var places = SidDriveMenu.Places().ToList();
            var stop = places.FirstOrDefault(p => p.label == "Sidney Library");
            bool started = stop != null && stop.StartDrive(car);
            Check(started && SidCarCall.Active, "destinations: picking one still starts the drive there (" + SidCarCall.Outcome + ")");
            SidCarCall.Manual(car); yield return new WaitForSecondsRealtime(0.5f);
            car.Exit(); yield return new WaitForSecondsRealtime(0.6f);
        }

        /// <summary>Far from any street: the car still comes at once, to the nearest free kerb.</summary>
        IEnumerator Far(SidPlayer player, SidVehicle car, string place, Vector3 spot)
        {
            if (Flat(car.transform.position, spot) < 60f) { car.ParkAtHome(true); yield return new WaitForSecondsRealtime(0.5f); }
            SidGame.I.PlaceAt(new SidSpawn { pos = spot, yaw = 0 }); yield return new WaitForSecondsRealtime(1.2f);
            var from = car.transform.position; float t0 = Time.realtimeSinceStartup;
            SidCarCall.Call();
            float took = Time.realtimeSinceStartup - t0;
            Info(place + ": " + SidCarCall.Outcome + ", " + SidCarCall.Debug + " The car is " + Flat(car.transform.position, player.transform.position).ToString("F0") + " m from the player.");
            Check(SidCarCall.Outcome == "arrived" || SidCarCall.Outcome == "unreachable", place + ": the call ends at once, with the car or a clear answer (" + SidCarCall.Outcome + ", " + took.ToString("F2") + " s)");
            if (SidCarCall.Outcome != "arrived") yield break;
            var shape = SidVehiclePlacement.Measure(car.transform);
            Check(took < 3f && !car.Autopilot && !SidCarCall.Active, place + ": set down within 3 seconds, not driven");
            Check(SidVehiclePlacement.OnRoad(car.transform, shape, car.transform.position, car.transform.rotation) && SidVehiclePlacement.ParkingClear(car.transform, shape, car.transform.position, car.transform.rotation),
                place + ": on asphalt, out of the lanes");
            Check(SidCarTag.Over == car || Flat(car.transform.position, player.transform.position) > 70f, place + ": the tag marks it");
            yield return null;
        }

        /// <summary>The player sits in their car heading east on Beacon Avenue and picks a stop back west: the route turns
        /// round the roundabout at the end, and the car drives the whole lap and on without stopping or being recovered.</summary>
        IEnumerator RoundaboutLap(SidPlayer player, SidVehicle car)
        {
            var net = SidTraffic.I;
            if (SidVehicle.Driving == car) { car.Exit(); yield return new WaitForSecondsRealtime(.5f); }
            for (int run = 0; run < 3; run++)
            {
                // on the last stretch of Beacon before the roundabout, heading east, clear of other cars
                Vector3 start = default;
                for (float u = run == 0 ? .6f : .12f; u < .75f; u += .06f)
                {
                    start = net.LanePosition("-62.75,0", "-32,0", u);
                    start.y = SidVehiclePlacement.Ground(start, out float h) ? h : start.y;
                    car.HoldStill();
                    car.transform.SetPositionAndRotation(start, Quaternion.Euler(0, 90, 0)); Physics.SyncTransforms();
                    if (!car.ObstacleAhead(8) && SidVehiclePlacement.VehiclesClear(car.transform, car.Footprint, start, car.transform.rotation, .5f)) break;
                }
                player.Teleport(start + car.transform.right * 2.2f, 90); yield return new WaitForSecondsRealtime(.3f);
                car.Enter(); yield return new WaitForSecondsRealtime(.6f);
                var stop = net.LanePosition("-32,0", "-62.75,0", .55f);
                // the third time a neighbour stands chatting on the pavement just outside the ring, where a look straight
                // ahead from the bend lands (the screenshot): they are out of the car's way and must not stop it
                SidNPC bystander = null; Vector3 keepAt = default;
                if (run == 2)
                {
                    bystander = SidNPC.All.FirstOrDefault(n => n && n.isActiveAndEnabled && !n.atHome && !n.Knocked);
                    if (bystander)
                    {
                        keepAt = bystander.transform.position;
                        bystander.BeginTalk();
                        if (bystander.agent) bystander.agent.enabled = false;
                        float a = 335 * Mathf.Deg2Rad;
                        var at = SidCozyData.Roundabout + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 12.6f;
                        at.y = SidVehiclePlacement.Ground(at, out float gh) ? gh : at.y;
                        bystander.transform.position = at;
                        Info("roundabout 3: bystander " + bystander.name + " at " + at.ToString("F1"));
                    }
                    else Info("roundabout 3: no neighbour out to stand by the ring");
                }
                bool began = SidCarCall.DriveTo(car, stop);
                Check(began && SidVehicle.Driving == car, "roundabout drive " + (run + 1) + ": the auto-drive starts (" + SidCarCall.Debug + ")");
                if (!began) continue;
                bool lapped = false, recovered = false, heldByBystander = false; float maxAngle = 0, still = 0, worstStill = 0; string stuckAt = "";
                var rb = SidCozyData.Roundabout;
                for (float t = 0; t < 70 && SidCarCall.Active; t += .25f)
                {
                    var p = car.transform.position; var r = p - rb; r.y = 0;
                    if (r.magnitude < 16)
                    {
                        float a = Mathf.Atan2(r.z, r.x) * Mathf.Rad2Deg; if (a < 0) a += 360;
                        if (a < 150) a += 360;                   // 200..520 as the lap is drawn
                        maxAngle = Mathf.Max(maxAngle, a);
                    }
                    if (maxAngle > 470 && p.x < -36) lapped = true;
                    if (SidCarCall.Debug != null && SidCarCall.Debug.StartsWith("Recovered")) recovered = true;
                    if (bystander && SidCarCall.Debug != null && SidCarCall.Debug.Contains("BLOCKED by person " + bystander.name)) heldByBystander = true;
                    still = Mathf.Abs(car.Speed) < .2f ? still + .25f : 0;
                    if (still > worstStill) { worstStill = still; stuckAt = SidCarCall.Debug; }
                    if (Mathf.Abs(t - Mathf.Round(t)) < .01f && Mathf.RoundToInt(t) % 3 == 0) Info("roundabout " + (run + 1) + " t=" + t.ToString("F0") + " " + SidCarCall.Debug);
                    yield return new WaitForSecondsRealtime(.25f);
                }
                Check(lapped && !recovered && !heldByBystander, "roundabout drive " + (run + 1) + ": the car drives round the roundabout and back west on its own (lap to " +
                    maxAngle.ToString("F0") + " deg" + (recovered ? ", recovered" : "") + (heldByBystander ? ", stopped for the neighbour on the pavement" : "") +
                    (run == 2 ? ", a neighbour standing on the pavement by the ring" : "") + ")");
                if (bystander)
                {
                    bystander.transform.position = keepAt;
                    if (bystander.agent) SidNavMesh.PlaceAgent(bystander.agent, keepAt);
                    bystander.EndTalk();
                }
                Info("roundabout drive " + (run + 1) + ": longest stop " + worstStill.ToString("F1") + " s at: " + stuckAt + " | outcome " + SidCarCall.Outcome + " " + SidCarCall.Debug);
                if (SidCarCall.Active) SidCarCall.Cancel();
                if (SidVehicle.Driving == car) { car.Exit(); yield return new WaitForSecondsRealtime(.5f); }
            }
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I; game.NewGame("Car call check", new SidLook());
            // (a slow machine takes its time over the first frames of the town)
            for (float end = Time.realtimeSinceStartup + 150; Time.realtimeSinceStartup < end && !(game.Started && game.Mode == SidGame.GameMode.Play);) yield return null;
            yield return new WaitForSecondsRealtime(3);
            var player = SidPlayer.I; SidWorld.I.clockRunning = false; SidSave.State.minutes = 14 * 60;
            var housing = SidHousing.I; var car = SidVehicle.Player;
            Check(car, "the player car exists");
            if (!car) { Finish(); yield break; }
            // before a home is chosen there is no car to call
            if (housing.Owned == null)
            {
                SidCarCall.Call(); yield return null;
                Check(SidCarCall.Outcome == "no car" && !SidCarCall.Active, "no home yet: Call car says there is no car (" + SidCarCall.Outcome + ")");
                var plot = housing.plots.Where(p => housing.IsFree(p.id) && housing.TypesFor(p).Count > 0).OrderBy(p => (p.World(0, 0) - SidCozyData.CarPos).sqrMagnitude).FirstOrDefault();
                Check(plot != null && housing.TestClaim(plot.id, ""), "a house is chosen");
                yield return new WaitForSecondsRealtime(2);
            }
            Check(SidVehicle.Available && car.gameObject.activeInHierarchy, "with a home the car is available at the kerb");
            Info("car starts at " + car.transform.position.ToString("F1"));

            // the Actions window has the button, and the other buttons are still there
            SidPhone.Open("actions"); yield return new WaitForSecondsRealtime(0.8f);
            var buttons = SidUI.RootRT.GetComponentsInChildren<UnityEngine.UI.Text>().Select(t => t.text).ToList();
            foreach (var label in new[] { "Call car", "Change look", "Sit on the ground  ·  G", "Stand up", "Wave  ·  1", "Stretch  ·  8" })
                Check(buttons.Contains(label), "Actions window shows \"" + label + "\"");
            SidPhone.Close(); yield return new WaitForSecondsRealtime(0.4f);

            var flowers = SidStore.Get("flowers"); var stitch = SidStore.Get(SidStitchery.StoreId); var books = SidStore.Get("books");
            float Facing(SidStore s) => s.outside ? s.outside.eulerAngles.y : 0;
            if (flowers) yield return Trip(player, car, "Florist (Beacon Avenue)", flowers.DoorPosition, Facing(flowers), 30f, true);
            if (books) yield return Trip(player, car, "Sidney Bookstore (west end)", books.DoorPosition, Facing(books));
            if (stitch) yield return Trip(player, car, "Stitchery (Beacon Avenue)", stitch.DoorPosition, Facing(stitch));
            // outside the player's own home, and with their back to the street (the nearest space is then behind them)
            var mine = housing.Mine;
            if (mine != null) yield return Trip(player, car, "Home (the front path)", mine.outside.position, mine.outside.eulerAngles.y, 30f, true);
            // places the streets don't reach: the car is set down at the nearest free kerb, and the player is told where
            yield return Far(player, car, "Pier Hotel", new Vector3(-14, 0.3f, 100));

            // ---- the destination list
            yield return Destinations(player, car);
            // ---- auto-driving round the Beacon roundabout (Dec 2026: the car stopped in the ring for no reason)
            yield return RoundaboutLap(player, car);
            Check(errors == 0, "zero runtime errors");
            Finish();
        }
    }
}
