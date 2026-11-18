using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Scenario carcall: the host calls its own car to the spot where it stands (Actions, Call car) and the visitor watches
    /// it drive through its own copy of the town: it moves smoothly (no jumps), its wheels turn, it ends where the host's machine
    /// parked it, and it is one car, never two.  The host's Call car never touches the visitor's car.</summary>
    public partial class SidOnlineTest
    {
        static float Flat2(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        IEnumerator CallHostRoutine()
        {
            int expected = int.TryParse(Arg("-sidneyOnlineTestGuests"), out var n) ? n : 1;
            float give = Time.unscaledTime + 120;
            while (SidNetPlayer.All.Count(p => p && !p.IsOwner && p.Visible) < expected && Time.unscaledTime < give) yield return null;
            t0 = Time.unscaledTime;
            Event("visitors in town: call car routine starts");
            yield return ClaimHome(null);
            var car = SidVehicle.Player;
            if (!SidVehicle.Available) { Check(false, "we have a car"); yield break; }
            var visitor = SidNetPlayer.All.FirstOrDefault(p => p && !p.IsOwner);
            yield return Until(() => visitor && SidNetCars.VehicleOf(visitor.OwnerClientId), 60);
            var visitorCar = visitor ? SidNetCars.VehicleOf(visitor.OwnerClientId) : null;
            var visitorCarAt = visitorCar ? visitorCar.transform.position : Vector3.zero;

            // stand on Beacon Avenue, far from where the car is parked
            var spot = SidStore.Get("flowers");
            SidPlayer.I.Teleport(spot ? spot.DoorPosition : new Vector3(-43, 0.2f, -11), 0);
            yield return new WaitForSecondsRealtime(6);                       // the visitor sees the parked car settle
            var parked = car.transform.position;
            Check(Flat2(parked, SidPlayer.I.transform.position) > 40, "our car is parked well away from us (" + Flat2(parked, SidPlayer.I.transform.position).ToString("0") + " m)");
            visitorCarAt = visitorCar ? visitorCar.transform.position : Vector3.zero;       // after it settled at its own home
            Event("call car from " + SidPlayer.I.transform.position.ToString("F1") + ", car at " + parked.ToString("F1"));
            SidCarCall.Call(); yield return null;
            Check(SidCarCall.Outcome == "started" && SidCarCall.Active, "Call car starts the trip (" + SidCarCall.Outcome + ")");
            SidCarCall.Call(); yield return null;
            Check(SidCarCall.Outcome == "busy", "a second call is refused, one trip at a time (" + SidCarCall.Outcome + ")");
            int cars = FindObjectsByType<SidVehicle>(FindObjectsInactive.Include).Count(v => v.playerCar);
            Check(cars == 1, "only one car of ours exists (" + cars + ")");
            yield return Until(() => !SidCarCall.Active, 160);
            Check(waited && SidCarCall.Outcome == "arrived", "the car arrived (" + SidCarCall.Outcome + ", " + (Time.unscaledTime - t0).ToString("0") + " s)");
            Check(Flat2(car.transform.position, SidPlayer.I.transform.position) < 52, "it stopped near us (" + Flat2(car.transform.position, SidPlayer.I.transform.position).ToString("0") + " m)");
            Event("car arrived at " + car.transform.position.ToString("F1"));
            yield return new WaitForSecondsRealtime(2);
            Check(Flat2(SidNetPlayer.Local.Car.pos, car.transform.position) < 0.5f, "the position we publish is where the car stopped");
            Check(visitorCar && Flat2(visitorCar.transform.position, visitorCarAt) < 0.5f, "the visitor's own car did not move");
            yield return new WaitForSecondsRealtime(10);                      // the visitor checks what it saw

            // a place the streets don't reach: the park east of the roundabout
            SidPlayer.I.Teleport(new Vector3(-4, 0.3f, 36), 0);
            yield return new WaitForSecondsRealtime(1);
            var before = car.transform.position;
            SidCarCall.Call(); yield return null;
            Check(SidCarCall.Outcome == "unreachable" && !SidCarCall.Active, "no street near: the car says it cannot reach us (" + SidCarCall.Outcome + ")");
            Check(Flat2(car.transform.position, before) < 0.5f, "and it stays where it was");
            float until = Time.unscaledTime + 60;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        IEnumerator CallGuestRoutine()
        {
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.Visible, 60);
            var host = SidNetPlayer.Host;
            if (!host) { Check(false, "the host is here"); yield break; }
            ulong hostId = host.OwnerClientId;
            yield return ClaimHome(host.transform.position);               // a car of our own, which the host's call must leave alone
            yield return Until(() => SidNetCars.VehicleOf(hostId), 90);
            var ownCar = SidVehicle.Player; var ownCarAt = ownCar ? ownCar.transform.position : Vector3.zero;
            var car = SidNetCars.VehicleOf(hostId);
            Check(car, "the host's car stands in our town");
            if (!car) yield break;
            // wait for the host to be standing away from it, then for the car to start moving
            var start = car.transform.position;
            yield return Until(() => Flat2(car.transform.position, start) > 3f, 150);
            Check(waited, "the host's car sets off on our screen");
            float t = Time.unscaledTime, maxStep = 0, maxSpeed = 0, still = 0; var last = car.transform.position; float drove = 0;
            while (Time.unscaledTime - t < 160)
            {
                yield return null;
                var p = car.transform.position; float step = Flat2(p, last); last = p;
                maxStep = Mathf.Max(maxStep, step); drove += step; maxSpeed = Mathf.Max(maxSpeed, Mathf.Abs(car.Speed));
                bool settled = host.HasCar && Flat2(p, host.Car.pos) < 0.8f && step < 0.002f;
                still = settled ? still + Time.unscaledDeltaTime : 0;
                if (still > 3f && drove > 20f) break;
            }
            Check(still > 3f, "it comes to rest on our screen where the host stopped it");
            Check(host.HasCar && Flat2(car.transform.position, host.Car.pos) < 1f, "and that is where the host's machine says it is (" + Flat2(car.transform.position, host.Car.pos).ToString("0.0") + " m)");
            Check(drove > 20f, "we watched it drive " + drove.ToString("0") + " m");
            Check(maxStep < 3f, "it moved smoothly, never jumping (largest step in one frame " + maxStep.ToString("0.00") + " m)");
            Check(maxSpeed > 2f, "its wheels turned while it rolled (" + maxSpeed.ToString("0.0") + " m/s)");
            int copies = FindObjectsByType<SidVehicle>(FindObjectsInactive.Include).Count(v => v.Remote && v.NetOwner == hostId);
            Check(copies == 1, "the host's car is one car here, not two (" + copies + ")");
            Check(car.gameObject.activeInHierarchy && Mathf.Abs(car.transform.position.y - 0.06f) < 0.6f, "it stays on the street surface");
            Check(ownCar && Flat2(ownCar.transform.position, ownCarAt) < 0.5f, "our own car did not move when the host called theirs");
            yield return new WaitForSecondsRealtime(14);
        }
    }
}
