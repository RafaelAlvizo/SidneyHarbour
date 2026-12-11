using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The host drives their personal car with visiting passengers. A visitor then borrows a
    /// public car while both machines check which car belongs to whom.</summary>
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
            yield return Until(() => h.Mine != null && !h.Choosing, 30);
            Check(waited, "a home was assigned automatically");
            yield return Until(() => SidVehicle.Available && !SidVehiclePlacement.Waiting(SidVehicle.Player.transform), 20);
            Check(waited, "own car parked at our new home");
        }

        /// <summary>Stand beside a car, facing it: the driver's side (-1) or the passenger side (+1).</summary>
        static void StandBy(SidVehicle car, int side)
        {
            StandBy(car.transform, side);
        }
        static void StandBy(Transform t, int side)
        {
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
            StandBy(car, -1);
            yield return new WaitForSecondsRealtime(1.5f);

            var guests = SidNetPlayer.All.Where(p => p && !p.IsOwner).ToList();
            var visitor = guests.FirstOrDefault(g => g.PlayerName == "visitor") ?? guests.FirstOrDefault();
            yield return Until(() => visitor && SidNetCars.VehicleOf(visitor.OwnerClientId), 60);
            Check(waited, "the visitor's car stands in our town too");
            Check(!car.PassengerDoor.Available, "the parked car offers no passenger seat");
            SidNetPlayer.Local.RequestSeat(Me, false);
            yield return new WaitForSecondsRealtime(.5f);
            Check(!SidNetPlayer.Local.InSeat, "the host denies boarding a driverless car");
            SidNetCars.Request(car, true);
            yield return Until(() => SidVehicle.Driving == car, 10);
            Check(waited && SidNetPlayer.Local.SeatInfo.seat == 0, "we take the driver's seat of our car");
            yield return Until(() => guests.All(g => g && g.InSeat && g.SeatInfo.car == Me), 75);
            var seats = guests.Where(g => g && g.InSeat).Select(g => g.SeatInfo.seat).ToList();
            Check(waited, "every visitor got in as a passenger (" + seats.Count + "/" + guests.Count + ")");
            Check(seats.All(s => s > 0) && seats.Distinct().Count() == seats.Count, "each passenger has a passenger seat of their own [" + string.Join(" ", seats) + "]");
            yield return Until(() => guests.All(g => g && g.Avatar && g.Avatar.transform.IsChildOf(car.transform)), 5);
            Check(waited, "the passengers are shown sitting in our car");
            yield return ShootCar("passengers_parked", car);

            if (SidWindows.HasOpen) SidWindows.CloseTop(); // Drive around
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

            Check(!SidNetPlayer.MayDrive(SidNetPlayer.Local, visitor), "personal car remains owner-only after passengers leave");
            yield return Until(() => visitor && visitor.InSeat && visitor.SeatInfo.seat == 0
                && (visitor.SeatInfo.car & SidTownCar.TownBit) != 0, 45);
            Check(waited, "the visitor drives a public vehicle while their own car stays parked");
            if (waited)
            {
                ulong id = visitor.SeatInfo.car;
                var borrowed = SidNetCars.VehicleOf(id);
                yield return Until(() => borrowed && borrowed.Following && visitor.Drive.on != 0 && visitor.Drive.car == id, 10);
                Check(waited && SidVehicle.Player == car, "the host follows the public vehicle separately from both personal cars");
            }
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
            yield return Until(() => SidNetCars.DriverOf(hostId) == host, 60);
            Check(car.PassengerDoor.Available && car.door.verb == "Ride along", "owner only: the driver's door offers a ride, not the wheel (" + car.door.Prompt + ")");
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

            Check(!SidNetPlayer.MayDrive(host, SidNetPlayer.Local), "a visitor cannot take the wheel of a personal car");
            var personal = SidVehicle.Player;
            var curbCar = SidTownCar.All.Values.Where(c => c && c.Ready && !c.OccupiedByNpc && c.Id < SidTownCar.TownBit + 10000)
                .OrderBy(c => (c.transform.position - SidPlayer.I.transform.position).sqrMagnitude).FirstOrDefault();
            Check(curbCar, "a public car is parked at the kerb");
            if (!curbCar) yield break;
            StandBy(curbCar.transform, -1);
            yield return new WaitForSecondsRealtime(1.5f);
            SidGame.I.Interact(curbCar.Door);
            yield return Until(() => curbCar.Vehicle && SidVehicle.Driving == curbCar.Vehicle, 10);
            Check(waited && SidVehicle.Player == personal, "borrowing a car keeps the visitor’s personal car");
            if (!waited) yield break;
            if (SidWindows.HasOpen) SidWindows.CloseTop();
            yield return new WaitForSecondsRealtime(3);
            curbCar.Vehicle.Exit();
            yield return Until(() => !SidNetPlayer.Local.InSeat, 10);
            Check(waited && SidVehicle.Available && SidVehicle.Player == personal, "exit leaves the public vehicle parked");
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
            yield return Until(() => SidNetCars.DriverOf(hostId) == host, 60);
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
