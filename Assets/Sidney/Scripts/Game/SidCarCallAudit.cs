using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in solo check of "Call car" (-sidneyCarCallAudit [dir]): no car yet, one call at a time without a second car,
    /// the car drives itself along streets to a free bay beside the player in several town locations, stays on the ground and on
    /// asphalt, leaves the lanes clear, can be entered and driven normally afterwards, and a spot with no road nearby gets a
    /// clear refusal instead of a trip.</summary>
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
            StartCoroutine(Run());
        }
        void Check(bool ok, string name) { results.Add((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); }
        void Info(string s) { results.Add("INFO " + s); File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); }
        void Finish() { Time.timeScale = 1; results.Add("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors); File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); Application.Quit(failures + errors == 0 ? 0 : 1); }
        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        IEnumerator Trip(SidPlayer player, SidVehicle car, string place, Vector3 spot)
        {
            player.Teleport(spot, 0); yield return new WaitForSecondsRealtime(1.0f);
            Info(place + ": player at " + player.transform.position.ToString("F1") + ", car at " + car.transform.position.ToString("F1") + " facing " + car.transform.eulerAngles.y.ToString("F0"));
            int cars = FindObjectsByType<SidVehicle>(FindObjectsInactive.Include).Count(v => v.playerCar);
            var start = car.transform.position;
            SidCarCall.Call(); yield return null;
            Info(place + ": " + SidCarCall.Debug);
            Check(SidCarCall.Outcome == "started" && SidCarCall.Active && car.Autopilot, place + ": Call car starts the trip (" + SidCarCall.Outcome + ")");
            if (!SidCarCall.Active) yield break;
            Info(place + ": path " + SidCarCall.PathLength.ToString("F0") + " m, bay " + SidCarCall.Destination.ToString("F1") + ", player " + spot.ToString("F1"));
            // asking again, or from a second press, never adds a car or a second trip
            SidCarCall.Call(); SidCarCall.Call(); yield return null;
            Check(SidCarCall.Outcome == "busy", place + ": a repeated call is refused politely (" + SidCarCall.Outcome + ")");
            Check(FindObjectsByType<SidVehicle>(FindObjectsInactive.Include).Count(v => v.playerCar) == cars, place + ": no second car appears");
            Check(!car.door || !car.door.enabled, place + ": the driver's door is shut while the car drives itself");
            Time.timeScale = 3;
            float t0 = Time.realtimeSinceStartup, worstY = 0, offRoad = 0; int samples = 0; var last = car.transform.position; float travelled = 0;
            while (SidCarCall.Active && Time.realtimeSinceStartup - t0 < 150)
            {
                yield return new WaitForSecondsRealtime(0.25f);
                if (samples % 12 == 0) Info(place + " t=" + (Time.realtimeSinceStartup - t0).ToString("F0") + ": " + SidCarCall.Debug);
                var p = car.transform.position; travelled += Flat(p, last); last = p;
                worstY = Mathf.Max(worstY, Mathf.Abs(p.y - 0.06f)); samples++;
            }
            Time.timeScale = 1; yield return new WaitForSecondsRealtime(0.5f);
            Check(SidCarCall.Outcome == "arrived" && !car.Autopilot && !SidCarCall.Active, place + ": the car arrived (" + SidCarCall.Outcome + ", " + (Time.realtimeSinceStartup - t0).ToString("F0") + " s)");
            Check(travelled > 8, place + ": it really drove (" + travelled.ToString("F0") + " m)");
            Check(worstY < 0.6f, place + ": it stayed on the street surface the whole way (max " + worstY.ToString("F2") + " m off)");
            var shape = SidVehiclePlacement.Measure(car.transform);
            Check(Flat(car.transform.position, spot) <= 52, place + ": it stopped near the player (" + Flat(car.transform.position, spot).ToString("F1") + " m)");
            Check(SidVehiclePlacement.OnRoad(car.transform, shape, car.transform.position, car.transform.rotation), place + ": it is parked fully on asphalt");
            Check(SidVehiclePlacement.ParkingClear(car.transform, shape, car.transform.position, car.transform.rotation), place + ": it leaves every traffic lane and the roundabout clear");
            Check(SidVehiclePlacement.VehiclesClear(car.transform, shape, car.transform.position, car.transform.rotation, 0.0f), place + ": clear of other cars and of the player");
            Check(car.door && car.door.enabled, place + ": its door works again");
            Check(Mathf.Abs(SidSave.State.carPos.x - car.transform.position.x) < 0.5f && Mathf.Abs(SidSave.State.carPos.z - car.transform.position.z) < 0.5f, place + ": the saved car position is where it stopped");
            // walk up and drive it like any car
            player.Teleport(car.transform.position + car.transform.right * -2.3f, car.transform.eulerAngles.y + 90); yield return new WaitForSecondsRealtime(0.4f);
            car.Use(car.door); yield return new WaitForSecondsRealtime(0.6f);
            Check(SidVehicle.Driving == car, place + ": the player gets in and drives normally");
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

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            var game = SidGame.I; game.NewGame("Car call check", new SidLook());
            yield return new WaitForSecondsRealtime(6);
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
            if (flowers) yield return Trip(player, car, "Beacon Avenue (Seaside Florist)", flowers.DoorPosition);
            if (books) yield return Trip(player, car, "West end (Booktown)", books.DoorPosition);
            if (stitch) yield return Trip(player, car, "Beacon Avenue (The Stitchery)", stitch.DoorPosition);

            // places the street network doesn't reach (the park east of the roundabout, the marina): a clear refusal, and the car stays put
            foreach (var (name, spot) in new[] { ("Beacon Park (Bandshell)", new Vector3(-4, 0.3f, 36)), ("Fishing pier", new Vector3(156.5f, 0.6f, -72.5f)) })
            {
                var before = car.transform.position;
                player.Teleport(spot, 0); yield return new WaitForSecondsRealtime(1);
                Info(name + ": player at " + player.transform.position.ToString("F1"));
                SidCarCall.Call(); yield return null;
                Info(name + ": " + SidCarCall.Debug);
                Check(Flat(player.transform.position, spot) < 3, name + ": the player stands there");
                Check(SidCarCall.Outcome == "unreachable" && !SidCarCall.Active && !car.Autopilot, name + ": no street near: the car cannot reach you, and says so (" + SidCarCall.Outcome + ")");
                Check(Flat(car.transform.position, before) < 0.5f, name + ": the car stays where it was");
            }
            Check(errors == 0, "zero runtime errors");
            Finish();
        }
    }
}
