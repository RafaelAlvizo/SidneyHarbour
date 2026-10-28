using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The shared-car routines of the online test (Tools/test_online_on_d.ps1 -Scenario cars | cars3):
    /// carhost owns the car and keeps the default "Owner only", so the visitors ride along as passengers while it
    /// drives and gets out; then it selects the visitor as a driver, watches its own car follow the visitor's driving,
    /// and takes the permission back mid-drive.  carguest does the visitor's half; carthird (cars3) has no car of
    /// its own and rides in the back.  Every step waits for what the others' games do, with a time limit.</summary>
    public partial class SidOnlineTest
    {
        bool waited;
        IEnumerator Until(Func<bool> done, float seconds)
        {
            float end = Time.unscaledTime + seconds;
            while (!SafeTrue(done) && Time.unscaledTime < end) yield return null;
            waited = SafeTrue(done);
        }
        static bool SafeTrue(Func<bool> f) { try { return f(); } catch (Exception) { return false; } }
        static ulong Me => SidOnline.Net ? SidOnline.Net.LocalClientId : 0;

        /// <summary>A home of our own (straight away, as the housing tests do), so we have a car: the free lot nearest
        /// to us, or, with <paramref name="awayFrom"/>, one at least 40 m from each of those places (separate parking bays).</summary>
        IEnumerator ClaimHome(params Vector3[] awayFrom)
        {
            var h = SidHousing.I;
            if (!h) { Check(false, "housing is ready"); yield break; }
            yield return Until(() => !SidOnline.InSession || h.Online, 10);
            if (h.Online ? h.Choosing : h.Owned == null)       // (in an online town every visit chooses a lot)
            {
                var me = SidPlayer.I.transform.position;
                var free = h.PlotIds.Where(h.IsFree).Select(h.Plot).Where(p => p != null).ToList();
                var pick = free.Where(p => awayFrom == null || awayFrom.All(a => Vector2.Distance(p.center, new Vector2(a.x, a.z)) > 40))
                    .OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).FirstOrDefault();
                Event("claim " + (pick != null ? pick.id : "nothing") + ": " + (pick != null && h.TestClaim(pick.id, "")));
            }
            yield return Until(() => SidVehicle.Available && !SidVehiclePlacement.Waiting(SidVehicle.Player.transform), 20);
            Check(waited, "own car parked at our new home");
        }

        /// <summary>Stand beside a car, facing it: the driver's side (-1) or the passenger side (+1).</summary>
        static void StandBy(SidVehicle car, int side)
        {
            var t = car.transform;
            var at = t.position + t.right * side * 2.1f + Vector3.up * 0.1f;
            if (Physics.Raycast(at + Vector3.up * 3, Vector3.down, out var hit, 8, ~((1 << 2) | (1 << 4)), QueryTriggerInteraction.Ignore)) at.y = hit.point.y + 0.05f;
            SidPlayer.I.Teleport(at, t.eulerAngles.y - side * 90);
        }

        /// <summary>A screenshot of a car from a little above and to the side.</summary>
        IEnumerator ShootCar(string tag, SidVehicle car)
        {
            var cam = SidCamera.I;
            if (cam && car)
            {
                var t = car.transform;
                var pos = t.position + (t.right * 4.2f - t.forward * 2.4f) + Vector3.up * 2.6f;
                cam.Shot(pos, t.position + Vector3.up * 0.9f, 50); cam.transform.position = pos; cam.transform.LookAt(t.position + Vector3.up * 0.9f);
            }
            yield return new WaitForSecondsRealtime(0.5f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "_" + tag + ".png"));
            Event("screenshot " + role + "_" + tag + ".png");
            yield return new WaitForSecondsRealtime(0.3f);
            if (cam) { cam.mode = SidCamera.CamMode.Follow; cam.target = SidVehicle.Inside ? SidVehicle.Inside.transform : SidPlayer.I.transform; cam.Snap(); }
        }

        IEnumerator Brake(SidVehicle car)
        {
            car.TestDrive(-1, 0, 0.6f);
            yield return Until(() => Mathf.Abs(car.Speed) < 0.4f, 4);
            car.TestDrive(0, 0, 0);
            yield return new WaitForSecondsRealtime(0.8f);
        }

        IEnumerator Settings(string shot)
        {
            SidCarSettings.Open(); yield return null;
            Check(SidCarSettings.IsOpen && SidGame.I.Mode == SidGame.GameMode.Window, "the car security window opens (" + shot + ")");
            yield return new WaitForSecondsRealtime(1.2f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "_" + shot + ".png"));
            yield return new WaitForSecondsRealtime(0.4f);
            SidWindows.CloseTop(); yield return null;
            Check(!SidCarSettings.IsOpen && SidGame.I.Mode == SidGame.GameMode.Play, "and closes back to play");
        }

        // ------------------------------------------------------------ the car's owner
        IEnumerator CarHostRoutine()
        {
            int expected = int.TryParse(Arg("-sidneyOnlineTestGuests"), out var n) ? n : 1;
            float give = Time.unscaledTime + 120;
            while (SidNetPlayer.All.Count(p => p && !p.IsOwner && p.Visible) < expected && Time.unscaledTime < give) yield return null;
            t0 = Time.unscaledTime;
            Event("visitors in town: car routine starts");
            yield return ClaimHome(null);
            var car = SidVehicle.Player;
            if (!SidVehicle.Available) yield break;
            Check(SidSave.State.carAccess == SidCarAccess.OwnerOnly, "a car starts as owner only");
            StandBy(car, -1);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(SidCarSettings.PromptVisible, "\"F · Car settings\" shows beside our own car");
            yield return Settings("car_settings_owner_only");

            var guests = SidNetPlayer.All.Where(p => p && !p.IsOwner).ToList();
            var visitor = guests.FirstOrDefault(g => g.PlayerName == "visitor") ?? guests.FirstOrDefault();
            yield return Until(() => visitor && SidNetCars.VehicleOf(visitor.OwnerClientId), 60);
            Check(waited, "the visitor's car stands in our town too");
            // owner only: everyone else can only ride along
            yield return Until(() => guests.All(g => g && g.InSeat && g.SeatInfo.car == Me), 75);
            var seats = guests.Where(g => g && g.InSeat).Select(g => g.SeatInfo.seat).ToList();
            Check(waited, "every visitor got in as a passenger (" + seats.Count + "/" + guests.Count + ")");
            Check(seats.All(s => s > 0) && seats.Distinct().Count() == seats.Count, "each passenger has a passenger seat of their own [" + string.Join(" ", seats) + "]");
            yield return Until(() => guests.All(g => g && g.Avatar && g.Avatar.transform.IsChildOf(car.transform)), 5);
            Check(waited, "the passengers are shown sitting in our car");
            yield return ShootCar("passengers_parked", car);

            SidNetCars.Request(car, true);
            yield return Until(() => SidVehicle.Driving == car, 10);
            Check(waited && SidNetPlayer.Local.SeatInfo.seat == 0, "we take the driver's seat of our car");
            var from = car.transform.position;
            car.TestDrive(1, 0, 3.5f); Event("drive with passengers");
            yield return Until(() => car.Speed > 3, 3);
            Check(waited && guests.All(g => g && g.Avatar && (g.Avatar.transform.position - car.Seat(g.SeatInfo.seat).position).magnitude < 0.05f),
                "passengers stay in their seats while the car moves (" + car.Speed.ToString("0.0") + " m/s)");
            yield return ShootCar("driving_with_passengers", car);
            yield return Brake(car);
            float drove = (car.transform.position - from).magnitude;
            Check(drove > 3, "the car drove " + drove.ToString("0.0") + " m");
            car.Exit(); yield return null;
            Check(!SidVehicle.Driving && !SidPlayer.I.InVehicle, "we got out");
            yield return new WaitForSecondsRealtime(1.0f);           // (the visitors get out 2 s after the driver)
            Check(guests.All(g => g && g.InSeat && g.SeatInfo.seat > 0), "the passengers stay in the car when the driver gets out");
            Check(!SidNetCars.DriverOf(Me), "and nobody took the wheel");
            yield return Until(() => guests.All(g => !g || !g.InSeat), 45);
            Check(waited, "the passengers got out on their own");

            // selected players: the visitor may drive now (and it is saved)
            if (!visitor) yield break;
            SidCarSettings.SetAccess(SidCarAccess.Selected);
            SidCarSettings.SetDriver(visitor.Key, visitor.PlayerName, true);
            yield return Settings("car_settings_selected");
            var saved = File.ReadAllText(Path.Combine(SidSave.Dir, "sidney_save.json"));
            Check(saved.Contains("\"carAccess\": " + (int)SidCarAccess.Selected) && saved.Contains(visitor.Key), "the setting and the allowed driver are in the save file");
            var parked = car.transform.position;
            yield return Until(() => visitor && visitor.SeatInfo.car == Me && visitor.SeatInfo.seat == 0, 45);
            Check(waited, "the selected visitor took the driver's seat");
            yield return Until(() => (car.transform.position - parked).magnitude > 3, 20);
            Check(waited && car.Following, "our car follows the visitor's driving here (" + (car.transform.position - parked).magnitude.ToString("0.0") + " m)");
            yield return ShootCar("visitor_driving_our_car", car);
            // owner only again, mid-drive: the host takes the wheel back
            SidCarSettings.SetAccess(SidCarAccess.OwnerOnly);
            yield return Until(() => !visitor || visitor.SeatInfo.seat != 0, 10);
            Check(waited, "owner only again: the visitor no longer drives");
            yield return Until(() => guests.All(g => !g || !g.InSeat), 45);
            yield return new WaitForSecondsRealtime(1);
            Check(!car.Following, "our car is ours to drive again");
            SidGame.I.SaveNow(false);
            Check((SidSave.State.carPos - car.transform.position).magnitude < 0.5f, "where the visitor left our car is saved");
            float until = Time.unscaledTime + 40;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        // ------------------------------------------------------------ a visitor with a car of their own
        IEnumerator CarGuestRoutine()
        {
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.Visible, 60);
            yield return new WaitForSecondsRealtime(3);
            var host = SidNetPlayer.Host;
            if (!host) { Check(false, "the host is here"); yield break; }
            ulong hostId = host.OwnerClientId;
            yield return ClaimHome(host.transform.position);
            yield return Until(() => SidNetCars.VehicleOf(hostId), 60);
            var car = SidNetCars.VehicleOf(hostId);
            Check(car, "the host's car stands in our town");
            if (!car) yield break;
            Check((car.transform.position - host.Car.pos).magnitude < 0.5f, "where the host parked it");
            StandBy(car, -1);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(!SidCarSettings.PromptVisible, "no \"Car settings\" beside someone else's car");
            Check(car.door.verb == "Ride along", "owner only: the driver's door offers a ride, not the wheel (" + car.door.Prompt + ")");
            SidNetCars.Request(car, true);
            yield return Until(() => SidVehicle.Riding == car, 10);
            Check(waited && !SidVehicle.Driving, "asking to drive without permission seats us as a passenger (seat " + car.RideSeat + ")");

            yield return Until(() => SidNetCars.DriverOf(hostId) == host && host.Drive.on != 0, 60);
            var from = car.transform.position;
            yield return Until(() => (car.transform.position - from).magnitude > 4, 15);
            Check(waited, "we ride along while the host drives");
            Check((SidPlayer.I.transform.position - car.Seat(car.RideSeat).position).magnitude < 0.1f && !SidVehicle.Driving, "we move with the car, without controls");
            yield return ShootCar("riding", car);
            yield return Until(() => !SidNetCars.DriverOf(hostId), 40);
            yield return new WaitForSecondsRealtime(2);
            Check(SidVehicle.Riding == car && !SidVehicle.Driving, "still riding after the driver got out, and not driving");
            yield return Until(() => Mathf.Abs(car.Speed) < 1.5f, 10);
            car.GetOut(); yield return null;
            Check(!SidVehicle.Inside && !SidPlayer.I.InVehicle, "a passenger gets out on their own");

            yield return Until(() => SidNetPlayer.MayDrive(host, SidNetPlayer.Local), 60);
            Check(waited, "the host selected us as a driver");
            yield return new WaitForSecondsRealtime(1.5f);
            StandBy(car, -1);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(car.door.verb == "Drive", "the door now offers the wheel (" + car.door.Prompt + ")");
            SidNetCars.Request(car, true);
            yield return Until(() => SidVehicle.Driving == car, 10);
            Check(waited, "we drive the host's car");
            var start = car.transform.position;
            car.TestDrive(1, -0.2f, 30f);                    // until the host takes the permission back
            yield return Until(() => SidVehicle.Driving != car, 30);
            car.TestDrive(0, 0, 0);
            Check((car.transform.position - start).magnitude > 3, "the host's car moved under our driving (" + (car.transform.position - start).magnitude.ToString("0.0") + " m)");
            Check(SidVehicle.Riding == car || !SidVehicle.Inside, "when the host took the permission back we stopped driving");
            yield return Until(() => Mathf.Abs(car.Speed) < 1.5f, 15);
            yield return new WaitForSecondsRealtime(1);
            if (SidVehicle.Riding == car) car.GetOut();
            yield return new WaitForSecondsRealtime(3);
            Check(!SidVehicle.Inside, "out of the car");
            yield return new WaitForSecondsRealtime(3);
        }

        // ------------------------------------------------------------ a visitor without a car, in the back seat
        IEnumerator CarThirdRoutine()
        {
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.Visible, 60);
            yield return new WaitForSecondsRealtime(2);
            var host = SidNetPlayer.Host;
            if (!host) { Check(false, "the host is here"); yield break; }
            ulong hostId = host.OwnerClientId;
            yield return Until(() => SidNetCars.VehicleOf(hostId), 60);
            var car = SidNetCars.VehicleOf(hostId);
            Check(car, "the host's car stands in our town");
            if (!car) yield break;
            StandBy(car, 1);
            yield return new WaitForSecondsRealtime(1.5f);
            SidNetCars.Request(car, false);
            yield return Until(() => SidVehicle.Riding == car, 10);
            Check(waited, "the passenger door seats us as a passenger (seat " + car.RideSeat + ")");
            // the other passenger is shown in their own seat here too
            yield return Until(() => SidNetPlayer.All.Any(p => p && !p.IsOwner && p != host && p.InSeat && p.SeatInfo.car == hostId && p.Avatar && p.Avatar.transform.IsChildOf(car.transform)), 45);
            Check(waited, "the other passenger sits in the car here too");
            yield return Until(() => SidNetCars.DriverOf(hostId) == host, 60);
            Check(waited, "the host is driving");
            yield return new WaitForSecondsRealtime(2);
            Check(host.Avatar && host.Avatar.transform.IsChildOf(car.Seat(0)), "the driver is shown in the driver's seat");
            yield return ShootCar("back_seat", car);
            yield return Until(() => !SidNetCars.DriverOf(hostId), 40);
            yield return new WaitForSecondsRealtime(3);
            yield return Until(() => Mathf.Abs(car.Speed) < 1.5f, 10);
            car.GetOut(); yield return null;
            Check(!SidVehicle.Inside, "we got out");
            yield return new WaitForSecondsRealtime(3);
        }
    }
}
