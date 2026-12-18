using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Scenario carcall: the host calls its own car to the spot where it stands (Call My Car): it is set down in front of
    /// the host at once (it does not drive there), with the "This is your car" tag over it on the host's screen only.  The
    /// visitor sees the host's car at its new place, where the host's machine parked it, as one car, never two, and never
    /// sees a tag on it (a tag marks the visitor's own car alone).  The host's call never touches the visitor's car.</summary>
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
            float called = Time.realtimeSinceStartup;
            SidCarCall.Call();
            float took = Time.realtimeSinceStartup - called;
            Check(SidCarCall.Outcome == "arrived" && !SidCarCall.Active && !car.Autopilot, "Call My Car sets the car down at once, it does not drive (" + SidCarCall.Outcome + ")");
            Check(took < 3f, "within 3 seconds (" + took.ToString("0.00") + " s)");
            yield return null;
            int cars = FindObjectsByType<SidVehicle>(FindObjectsInactive.Include).Count(v => v.playerCar);
            Check(cars == 1, "only one car of ours exists (" + cars + ")");
            Check(Flat2(car.transform.position, SidPlayer.I.transform.position) < 30, "it stands right by us (" + Flat2(car.transform.position, SidPlayer.I.transform.position).ToString("0") + " m)");
            Check(SidCarTag.Over == car, "the “" + SidCarTag.Words + "” tag is over our own car");
            Event("car arrived at " + car.transform.position.ToString("F1"));
            yield return new WaitForSecondsRealtime(2);
            Check(Flat2(SidNetPlayer.Local.Car.pos, car.transform.position) < 0.5f, "the position we publish is where the car stopped");
            Check(visitorCar && Flat2(visitorCar.transform.position, visitorCarAt) < 0.5f, "the visitor's own car did not move");
            yield return new WaitForSecondsRealtime(10);                      // the visitor checks what it saw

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
            // wait for the host to be standing away from it, then for the car to be set down beside the host
            var start = car.transform.position;
            yield return Until(() => Flat2(car.transform.position, start) > 20f, 150);
            Check(waited, "the host's car leaves its old place on our screen");
            float t = Time.unscaledTime, still = 0, wandered = 0; var last = car.transform.position;
            while (Time.unscaledTime - t < 20)
            {
                yield return null;
                var p = car.transform.position; float step = Flat2(p, last); last = p;
                bool settled = host.HasCar && Flat2(p, host.Car.pos) < 0.8f && step < 0.002f;
                if (!settled) wandered += step;
                still = settled ? still + Time.unscaledDeltaTime : 0;
                if (still > 3f) break;
            }
            Check(still > 3f, "it stands on our screen where the host set it down");
            Check(host.HasCar && Flat2(car.transform.position, host.Car.pos) < 1f, "and that is where the host's machine says it is (" + Flat2(car.transform.position, host.Car.pos).ToString("0.0") + " m)");
            Check(Flat2(car.transform.position, host.transform.position) < 30f, "right by the host (" + Flat2(car.transform.position, host.transform.position).ToString("0") + " m)");
            Check(wandered < 12f, "it appears there, it does not drive across the town (" + wandered.ToString("0") + " m of movement seen after the jump)");
            Check(SidCarTag.Over != car, "no “" + SidCarTag.Words + "” tag on the host's car here: the tag marks our own car only");
            int copies = FindObjectsByType<SidVehicle>(FindObjectsInactive.Include).Count(v => v.Remote && v.NetOwner == hostId);
            Check(copies == 1, "the host's car is one car here, not two (" + copies + ")");
            Check(car.gameObject.activeInHierarchy && Mathf.Abs(car.transform.position.y - 0.06f) < 0.6f, "it stays on the street surface");
            Check(ownCar && Flat2(ownCar.transform.position, ownCarAt) < 0.5f, "our own car did not move when the host called theirs");
            yield return new WaitForSecondsRealtime(14);
        }
    }
}
