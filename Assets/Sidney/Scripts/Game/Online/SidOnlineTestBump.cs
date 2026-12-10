using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The car-bump routines of the online test (Tools/test_online_on_d.ps1 -Scenario carbump): three players,
    /// each with a home and a car of their own.  bumphost drives its car into bumpguest, who stands in the road: the
    /// guest is knocked over on its own machine and everyone sees it; then the host creeps into the guest at the bumper
    /// and only shoves them along.  bumpthird watches both from the pavement, then leaves, and the others check its car
    /// went with it.  The steps meet through files in the test folder (the copies share this machine).</summary>
    public partial class SidOnlineTest
    {
        void Signal(string name) { try { File.WriteAllText(Path.Combine(dir, name), "ready"); } catch (IOException) { } Event("signal " + name); }
        bool Signalled(string name) => File.Exists(Path.Combine(dir, name));

        /// <summary>No traffic or townsfolk: only players (and their cars) on the street.</summary>
        static void QuietStreets()
        {
            foreach (var npc in SidNPC.All.ToArray()) if (npc) npc.gameObject.SetActive(false);
            foreach (var w in SidWalker.All.ToArray()) if (w) w.gameObject.SetActive(false);
            if (SidTraffic.I) { SidTraffic.I.enabled = false; foreach (var c in SidTraffic.I.Cars) if (c) c.gameObject.SetActive(false); }
        }

        /// <summary>Where <paramref name="at"/> is, seen from the car (x right, z forward), and whether it is inside the body.</summary>
        static Vector3 FromCar(SidVehicle car, Vector3 at) => car.transform.InverseTransformPoint(at);
        static bool InsideCar(SidVehicle car, Vector3 at)
        {
            var l = FromCar(car, at);
            return Mathf.Abs(l.x) < car.halfExtents.x && Mathf.Abs(l.z) < car.halfExtents.z;
        }

        /// <summary>Stand in the road <paramref name="ahead"/> metres in front of a car's centre, facing it.</summary>
        static void StandInFront(SidVehicle car, float ahead)
        {
            var t = car.transform;
            var at = t.position + t.forward * ahead + Vector3.up * 0.1f;
            if (Physics.Raycast(at + Vector3.up * 3, Vector3.down, out var hit, 8, ~((1 << 2) | (1 << 4)), QueryTriggerInteraction.Ignore)) at.y = hit.point.y + 0.05f;
            SidPlayer.I.Teleport(at, t.eulerAngles.y + 180);
        }

        int CopiesOf(ulong owner) => FindObjectsByType<SidVehicle>(FindObjectsSortMode.None).Count(v => v.Remote && v.NetOwner == owner);

        IEnumerator EveryCarHere(string[] names)
        {
            System.Collections.Generic.List<SidNetPlayer> others = null;
            yield return Until(() =>
            {
                others = SidNetPlayer.All.Where(p => p && !p.IsOwner && names.Contains(p.PlayerName)).ToList();     // (late joiners too)
                return others.Count == names.Length && others.All(p => SidNetCars.VehicleOf(p.OwnerClientId));
            }, 90);
            Check(waited, "every other player's car stands in our town (" + string.Join(", ", others.Select(p => p.PlayerName)) + ")");
            if (!waited) yield break;
            Check(others.All(p => CopiesOf(p.OwnerClientId) == 1), "one car each, no duplicates");
            Check(others.All(p => (SidNetCars.VehicleOf(p.OwnerClientId).transform.position - p.Car.pos).magnitude < 0.5f), "each where its owner parked it");
            Check(SidVehicle.Available && !SidVehicle.Player.Remote, "and our own car is ours");
        }

        IEnumerator CarGoneWith(string name)
        {
            var who = SidNetPlayer.All.FirstOrDefault(p => p && p.PlayerName == name);
            ulong id = who ? who.OwnerClientId : ulong.MaxValue;
            yield return Until(() => !SidNetPlayer.All.Any(p => p && p.PlayerName == name), 90);
            Check(waited, name + " left the town");
            yield return Until(() => CopiesOf(id) == 0 && !SidNetCars.VehicleOf(id), 10);
            Check(waited, name + "'s car went with them");
        }

        // ------------------------------------------------------------ the driver
        IEnumerator BumpHostRoutine()
        {
            float give = Time.unscaledTime + 120;
            while (SidNetPlayer.All.Count(p => p && !p.IsOwner && p.Visible) < 2 && Time.unscaledTime < give) yield return null;
            t0 = Time.unscaledTime;
            Event("visitors in town: bump routine starts");
            QuietStreets();
            yield return ClaimHome(null);
            var car = SidVehicle.Player;
            if (!SidVehicle.Available) yield break;
            yield return EveryCarHere(new[] { "visitor", "third" });
            var visitor = SidNetPlayer.All.FirstOrDefault(p => p && p.PlayerName == "visitor");
            if (!visitor) { Check(false, "the visitor is here"); yield break; }

            StandBy(car, -1);
            yield return new WaitForSecondsRealtime(1);
            SidNetCars.Request(car, true);
            yield return Until(() => SidVehicle.Driving == car, 10);
            Check(waited, "we drive our own car");
            var driveAround = GameObject.Find("Drive around")?.GetComponent<UnityEngine.UI.Button>();
            Check(driveAround && driveAround.interactable, "the driver can choose to drive around");
            if (!driveAround) yield break;
            driveAround.onClick.Invoke();
            Signal("host-driving");

            // a proper bump: the visitor stands in the road ahead
            yield return Until(() => Signalled("visitor-standing"), 60);
            Check(waited, "the visitor stepped into the road"); if (!waited) yield break;
            yield return new WaitForSecondsRealtime(1.5f);
            var l = FromCar(car, visitor.transform.position);
            Check(l.z > 3 && Mathf.Abs(l.x) < 0.8f, "the visitor stands in front of our car (" + l.ToString("F1") + ")");
            var before = visitor.transform.position;
            car.TestDrive(1, 0, 4);
            Event("drive at the visitor");
            float top = 0, end = Time.unscaledTime + 6; bool stopped = false;
            while (!visitor.Current.Has(SidNetPlayer.Tumbled) && Time.unscaledTime < end)
            {
                top = Mathf.Max(top, car.Speed);
                if (top > 2 && car.Speed < 0.5f && !stopped) { stopped = true; car.TestDrive(0, 0, 0); Event("the car stopped at " + FromCar(car, visitor.transform.position).ToString("F2")); }
                yield return null;
            }
            car.TestDrive(0, 0, 0);
            Check(visitor.Current.Has(SidNetPlayer.Tumbled), "our car knocked the visitor over (" + top.ToString("0.0") + " m/s)");
            Check(stopped, "and stopped dead at them");
            yield return new WaitForSecondsRealtime(1.2f);
            float moved = (visitor.transform.position - before).magnitude;
            Check(moved > 1.5f, "the visitor tumbled " + moved.ToString("0.0") + " m away from the car");
            Check(!InsideCar(car, visitor.transform.position) && FromCar(car, visitor.transform.position).z > 0, "the car did not drive through them (" + FromCar(car, visitor.transform.position).ToString("F1") + ")");
            yield return ShootCar("bumped", car);
            Signal("host-bumped");
            yield return Until(() => !visitor.Current.Has(SidNetPlayer.Tumbled), 8);
            Check(waited, "the visitor is back on their feet");

            // a slow push: the visitor stands at the bumper and the car creeps forward
            yield return Brake(car);
            yield return Until(() => Signalled("visitor-standing2"), 30);
            Check(waited, "the visitor stands at our bumper"); if (!waited) yield break;
            yield return new WaitForSecondsRealtime(1.5f);
            var startCar = car.transform.position; before = visitor.transform.position;
            bool tumbled = false;
            car.TestDrive(0.2f, 0, 3);
            Event("creep into the visitor");
            end = Time.unscaledTime + 3.2f;
            while (Time.unscaledTime < end) { tumbled |= visitor.Current.Has(SidNetPlayer.Tumbled); yield return null; }
            car.TestDrive(0, 0, 0);
            yield return Brake(car);
            float pushed = Vector3.Dot(visitor.transform.position - before, car.transform.forward);
            Check(pushed > 0.8f, "creeping forward shoves the visitor along (" + pushed.ToString("0.0") + " m)");
            Check((car.transform.position - startCar).magnitude > 0.5f, "the car moves as it pushes (" + (car.transform.position - startCar).magnitude.ToString("0.0") + " m)");
            Check(!tumbled, "a slow push doesn't knock anyone over");
            Check(!InsideCar(car, visitor.transform.position), "and never through them");
            Signal("host-shoved");

            car.Exit(); yield return null;
            Check(!SidVehicle.Driving, "we got out");
            yield return CarGoneWith("third");
            yield return CarGoneWith("visitor");
        }

        // ------------------------------------------------------------ the one standing in the road
        IEnumerator BumpGuestRoutine()
        {
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.Visible, 60);
            var host = SidNetPlayer.Host;
            if (!host) { Check(false, "the host is here"); yield break; }
            ulong hostId = host.OwnerClientId;
            QuietStreets();
            yield return ClaimHome(host.transform.position);
            yield return EveryCarHere(new[] { "host", "third" });
            yield return Until(() => Signalled("host-driving") && SidNetCars.DriverOf(hostId) == host, 90);
            var car = SidNetCars.VehicleOf(hostId);
            Check(waited && car, "the host is driving their car"); if (!waited || !car) yield break;
            yield return new WaitForSecondsRealtime(1);
            Check(host.Avatar && host.Avatar.transform.IsChildOf(car.Seat(0)), "the host is shown in the driver's seat");

            StandInFront(car, 6.5f);
            yield return new WaitForSecondsRealtime(1);
            var before = SidPlayer.I.transform.position;
            Signal("visitor-standing");
            yield return Until(() => SidPlayer.I.Tumbling, 20);
            Check(waited, "the host's car knocked us over");
            Check(SidPlayer.I.Knocked, "no controls while we're down");
            yield return new WaitForSecondsRealtime(1.2f);
            float moved = (SidPlayer.I.transform.position - before).magnitude;
            Check(moved > 1.5f, "we tumbled " + moved.ToString("0.0") + " m");
            Check(!InsideCar(car, SidPlayer.I.transform.position), "the car is not on top of us here either");
            yield return ShootCar("knocked", car);
            yield return Until(() => !SidPlayer.I.Knocked, 6);
            Check(waited, "back on our feet with the controls back");
            Check(SidPlayer.I.Navigation.Velocity.magnitude < 0.5f, "and standing still (no leftover push)");

            yield return Until(() => Signalled("host-bumped"), 30);
            Check(waited, "the host finished the bump"); if (!waited) yield break;
            yield return Until(() => Mathf.Abs(car.Speed) < 0.3f && !SidNetPlayer.Local.Current.Has(SidNetPlayer.Tumbled), 10);
            yield return new WaitForSecondsRealtime(1.5f);
            StandInFront(car, car.halfExtents.z + 0.55f);
            yield return new WaitForSecondsRealtime(1);
            before = SidPlayer.I.transform.position;
            var forward = car.transform.forward;
            Signal("visitor-standing2");
            bool tumbled = false, shoved = false; float end = Time.unscaledTime + 30;
            while (!Signalled("host-shoved") && Time.unscaledTime < end) { tumbled |= SidPlayer.I.Tumbling; shoved |= SidPlayer.I.Knocked; yield return null; }
            float pushed = Vector3.Dot(SidPlayer.I.transform.position - before, forward);
            Check(shoved && pushed > 0.8f, "the creeping car shoved us along (" + pushed.ToString("0.0") + " m)");
            Check(!tumbled, "without knocking us over");

            yield return CarGoneWith("third");
            Check(CopiesOf(hostId) == 1, "the host's car is still here, once");
            yield return new WaitForSecondsRealtime(2);
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession, 15);
            Check(waited, "we left the town");
        }

        // ------------------------------------------------------------ watching from the pavement
        IEnumerator BumpThirdRoutine()
        {
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.Visible, 60);
            var host = SidNetPlayer.Host;
            if (!host) { Check(false, "the host is here"); yield break; }
            ulong hostId = host.OwnerClientId;
            QuietStreets();
            // after the visitor's lot is settled, so the two of us never ask the host for the same one
            yield return Until(() => SidNetPlayer.All.Any(p => p && p.PlayerName == "visitor" && p.HasCar), 90);
            yield return new WaitForSecondsRealtime(3);
            var lotTaken = SidNetPlayer.All.FirstOrDefault(p => p && p.PlayerName == "visitor");
            yield return ClaimHome(host.transform.position, host.Car.pos, lotTaken ? lotTaken.Car.pos : host.Car.pos);
            yield return EveryCarHere(new[] { "host", "visitor" });
            var visitor = SidNetPlayer.All.FirstOrDefault(p => p && p.PlayerName == "visitor");
            yield return Until(() => Signalled("host-driving"), 90);
            var car = SidNetCars.VehicleOf(hostId);
            if (!car || !visitor) { Check(false, "the host's car and the visitor are here"); yield break; }
            var side = car.transform.position + car.transform.right * 7 + car.transform.forward * 5;
            SidPlayer.I.Teleport(side, car.transform.eulerAngles.y - 90);

            yield return Until(() => Signalled("visitor-standing"), 60);
            Check(waited, "the visitor stepped into the road"); if (!waited) yield break;
            yield return new WaitForSecondsRealtime(1.2f);
            var before = visitor.transform.position;
            yield return Until(() => visitor.Current.Has(SidNetPlayer.Tumbled), 20);
            Check(waited, "we see the visitor knocked over too");
            yield return new WaitForSecondsRealtime(0.1f);          // (the avatar replays the pose in LateUpdate)
            Check(visitor.Avatar && visitor.Avatar.animator && visitor.Avatar.animator.GetBool("Down"), "their avatar lies down here");
            yield return new WaitForSecondsRealtime(1.2f);
            float moved = (visitor.transform.position - before).magnitude;
            Check(moved > 1.5f, "and tumbles " + moved.ToString("0.0") + " m here");
            Check(!InsideCar(car, visitor.transform.position), "the host's car stopped short of them here");
            yield return Shoot("bump_seen");
            yield return Until(() => !visitor.Current.Has(SidNetPlayer.Tumbled), 8);
            yield return new WaitForSecondsRealtime(0.1f);
            Check(waited && visitor.Avatar && !visitor.Avatar.animator.GetBool("Down"), "and they get up again");

            yield return Until(() => Signalled("host-shoved"), 60);
            yield return new WaitForSecondsRealtime(1);
            Signal("third-leaving");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession, 15);
            Check(waited, "we left the town");
        }
    }
}
