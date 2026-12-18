using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The taxi driver job (SidJobs).  Drive any car you're allowed to drive (your own, or a friend's online): while
    /// you're on shift, fares appear at the town's taxi stops (SidCozyData places, the same stops the town taxis use).  A
    /// townsperson waits at the kerb and waves you down; pull up beside them and stop, and they climb into the back seat.
    /// Drive them to their stop and stop at the kerb: they get out, and SidJobs pays the ride once.  A fare left waiting five
    /// minutes finds another ride; a passenger left alone in the car for a minute and a half gets out without paying.
    /// Online, a player who asks for a player taxi at a taxi stand (SidJobCustomer) is given to the nearest free driver by
    /// the host; they ride along with E at the passenger door like any friend, and the host pays the ride once it sees them
    /// sitting in the driver's car at their stop.  Cars on a taxi shift wear a TAXI sign on the roof for everyone.</summary>
    public class SidJobTaxi : MonoBehaviour
    {
        sealed class Fare
        {
            public string task, name;
            public SidCozyData.Place from, to;
            public Vector3 waitAt, dropAt;
            public SidJobActor actor;
            public SidVehicle car;
            public bool boarding, riding;
            public float since, nextCall, awayFor;
            // a player passenger
            public bool player; public ulong client; public uint serial; public bool doneSent; public float doneAt;
        }
        Fare fare;
        float nextFareAt, signTimer;
        const float BoardRange = 10f, DropRange = 14f, StopSpeed = 1.2f, FarePatience = 300f, LeftAlone = 90f;
        readonly List<GameObject> signs = new List<GameObject>();

        public bool HasFare => fare != null;
        static SidVehicle MyCar => SidVehicle.Driving;

        internal void Begin()
        {
            SidCozyData.Load();
            if (SidTraffic.I) SidTraffic.I.BuildGraph();
            nextFareAt = Time.time + 2.5f;
            SidHUD.I?.Toast(MyCar ? "Taxi shift started! Watch for a fare waving at the kerb." : "Taxi shift started! Get behind the wheel of a car (yours, or a friend's) to pick up fares.", SidUI.Gold, 5);
        }

        internal void End()
        {
            if (fare != null)
            {
                if (fare.player && !fare.doneSent) SidNetPlayer.JobRelease(SidNetPlayer.JobKind.Ride, fare.client, fare.serial);
                if (fare.actor)
                {
                    if (fare.riding) LetOut(fare, false);
                    else fare.actor.Leave(fare.actor.transform.forward, 4f);
                }
            }
            fare = null;
        }

        // ------------------------------------------------------------ fares
        static Vector3 Kerb(Vector3 stand, out bool onRoad)
        {
            var net = SidTraffic.I; onRoad = false;
            if (net && net.BuildGraph() && net.Kerb(stand, out var a, out var b, out var t, out var dist) && dist < 70f) { onRoad = true; return net.LanePosition(a, b, t); }
            return stand;
        }

        static Vector3 Ground(Vector3 p) { p.y = SidCozyData.Ground(p, 0.2f) + 0.02f; return p; }

        void NewNpcFare()
        {
            var places = SidCozyData.Places;
            var car = MyCar; if (!car || places.Count < 2) return;
            var at = car.transform.position;
            var near = places.Where(p => { float d = SidJobs.FlatDistance(p.stand, at); return d > 45f && d < 350f; }).ToList();
            var from = near.Count > 0 ? near[Random.Range(0, near.Count)] : places.OrderByDescending(p => SidJobs.FlatDistance(p.stand, at)).First();
            var dests = places.Where(p => p != from && SidJobs.FlatDistance(p.stand, from.stand) > 70f).ToList();
            if (dests.Count == 0) dests = places.Where(p => p != from).ToList();
            var to = dests[Random.Range(0, dests.Count)];
            var lane = Kerb(from.stand, out bool road);
            var side = SidJobs.Flat(from.stand - lane);
            var wait = road && side.magnitude > 0.5f ? lane + side.normalized * Mathf.Min(side.magnitude, 4.2f) : from.stand;
            if (SidSignal.CrosswalkExit(wait, side.normalized, out var pavement)) wait = pavement;
            wait = Ground(wait);
            int seed = Random.Range(1, int.MaxValue);
            var f = new Fare { task = SidJobs.NewTaskId("ride"), name = SidJobs.NameFor(seed), from = from, to = to, waitAt = wait, dropAt = Kerb(to.stand, out _), since = Time.time };
            var face = lane - wait; face.y = 0;
            f.actor = SidJobActor.Spawn(seed, f.name, wait, face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face).eulerAngles.y : from.yaw);
            fare = f;
            SidAudio.Play("phone", 0.4f, true);
            SidHUD.I?.Toast("New fare: " + f.name + " is waiting at " + from.label + " for a ride to " + to.label + ".", SidUI.Gold, 5);
        }

        /// <summary>The host gave us a player passenger.</summary>
        internal void Assigned(ulong customer, uint serial, byte place)
        {
            if (SidJobs.Current != SidJob.Taxi || (fare != null && (fare.riding || fare.boarding || fare.player)) || !SidCozyData.Load() || place >= SidCozyData.Places.Count)
            {
                SidNetPlayer.JobRelease(SidNetPlayer.JobKind.Ride, customer, serial);
                return;
            }
            if (fare != null && fare.actor)
            {
                fare.actor.Say("Oh, I'll walk instead. Bye!");
                fare.actor.Leave(fare.actor.transform.forward, 4f);
            }
            var p = SidNetPlayer.ById(customer);
            var to = SidCozyData.Places[place];
            fare = new Fare { player = true, client = customer, serial = serial, name = p ? p.PlayerName : "A friend", to = to, dropAt = Kerb(to.stand, out _), since = Time.time };
            SidAudio.Play("phone", 0.5f, true);
            SidHUD.I?.Toast(fare.name + " needs a taxi to " + to.label + "! Their spot is on your minimap.", SidUI.Gold, 5);
        }

        internal void Cancelled(ulong customer, uint serial)
        {
            if (fare == null || !fare.player || fare.client != customer || fare.serial != serial) return;
            SidHUD.I?.Toast(fare.name + " doesn't need the taxi any more.", SidUI.Coral, 4);
            fare = null; nextFareAt = Time.time + 4f;
        }

        internal void Paid(ulong customer, uint serial)
        {
            var p = SidNetPlayer.ById(customer);
            string name = p ? p.PlayerName : fare != null && fare.player && fare.client == customer ? fare.name : "a friend";
            string where = fare != null && fare.player && fare.client == customer && fare.to != null ? fare.to.label : "their stop";
            SidJobs.Award(SidJob.Taxi, "ride-" + (p ? p.Key : customer.ToString()) + "-" + serial, "Drove " + name + " to " + where);
            if (fare != null && fare.player && fare.client == customer && fare.serial == serial) { fare = null; nextFareAt = Time.time + Random.Range(5f, 9f); }
        }

        internal void Refused(ulong customer, uint serial)
        {
            if (fare == null || !fare.player || fare.client != customer || fare.serial != serial) return;
            fare.doneSent = false;
            SidHUD.I?.Toast("Not quite there: stop at " + fare.to.label + " with " + fare.name + " in the car.", SidUI.Coral, 4);
        }

        // ------------------------------------------------------------ every frame
        void Update()
        {
            var g = SidGame.I;
            if (!g || !g.Started) return;
            if ((signTimer -= Time.deltaTime) <= 0) { signTimer = 0.3f; UpdateSigns(); }
            if (SidJobs.Current != SidJob.Taxi) return;
            var car = MyCar;
            if (fare == null)
            {
                if (car && Time.time > nextFareAt) NewNpcFare();
                SidJobs.I.Guide(null, null);
                return;
            }
            if (fare.player) PlayerFare(car); else NpcFare(car);
        }

        void NpcFare(SidVehicle car)
        {
            var f = fare;
            if (!f.actor) { fare = null; nextFareAt = Time.time + 3f; return; }           // the car (and the passenger in it) went away
            if (!f.riding)
            {
                SidJobs.I.Guide(f.waitAt, "Pick up " + f.name);
                if (f.boarding) return;
                float d = car ? SidJobs.FlatDistance(car.transform.position, f.waitAt) : 999f;
                if (car && d < 40f && Time.time > f.nextCall) { f.nextCall = Time.time + 7f; f.actor.Face(car.transform.position); f.actor.Wave(); f.actor.Say("Taxi! Over here!"); }
                if (car && d < BoardRange && Mathf.Abs(car.Speed) < StopSpeed) Board(f, car);
                else if (Time.time - f.since > FarePatience)
                {
                    f.actor.Say("Never mind, I'll walk!");
                    f.actor.Leave(f.actor.transform.forward, 5f);
                    SidHUD.I?.Toast(f.name + " got tired of waiting and walked off.", SidUI.Coral, 4);
                    fare = null; nextFareAt = Time.time + 4f;
                }
                return;
            }
            if (!f.car) { fare = null; nextFareAt = Time.time + 3f; return; }
            SidJobs.I.Guide(f.dropAt, f.name + " to " + f.to.label);
            if (car != f.car)
            {
                f.awayFor += Time.deltaTime;
                if (f.awayFor > LeftAlone)
                {
                    LetOut(f, false);
                    SidHUD.I?.Toast(f.name + " gave up waiting in the car and walked. No fare this time.", SidUI.Coral, 4);
                    fare = null; nextFareAt = Time.time + 5f;
                }
                return;
            }
            f.awayFor = 0;
            if (SidJobs.FlatDistance(car.transform.position, f.dropAt) < DropRange && Mathf.Abs(car.Speed) < StopSpeed)
            {
                LetOut(f, true);
                SidJobs.Award(SidJob.Taxi, f.task, "Drove " + f.name + " to " + f.to.label);
                fare = null; nextFareAt = Time.time + Random.Range(4f, 8f);
            }
        }

        void Board(Fare f, SidVehicle car)
        {
            f.boarding = true;
            var door = Ground(car.transform.position + car.transform.right * 1.3f - car.transform.forward * 0.5f);
            f.actor.WalkTo(door, () =>
            {
                f.boarding = false;
                if (fare != f || !f.actor) return;
                if (!car || MyCar != car || SidJobs.FlatDistance(car.transform.position, f.waitAt) > BoardRange + 4f || Mathf.Abs(car.Speed) > StopSpeed)
                {
                    f.actor.WalkTo(f.waitAt);                                     // the car drove off: back to the kerb
                    return;
                }
                f.actor.SitIn(car.Seat(FreeBackSeat(car)), car.seatTop);
                f.riding = true; f.car = car;
                SidAudio.PlayAt("car_door", car.transform.position, 0.6f);
                SidHUD.I?.Toast(f.name + ": \"" + Hello(f.to.label) + "\"", SidUI.Gold, 4);
            }, 1.6f);
        }

        /// <summary>A back seat no friend is sitting in (the rear right first, as in a cab).</summary>
        static int FreeBackSeat(SidVehicle car)
        {
            var taken = new HashSet<int>();
            if (SidOnline.InSession)
            {
                ulong owner = SidNetCars.OwnerOf(car);
                foreach (var p in SidNetPlayer.All) if (p && p.IsSpawned && p.InSeat && p.SeatInfo.car == owner) taken.Add(p.SeatInfo.seat);
            }
            foreach (int s in new[] { 3, 2, 1 }) if (s < car.SeatCount && !taken.Contains(s)) return s;
            return Mathf.Min(3, car.SeatCount - 1);
        }

        static string Hello(string to)
        {
            var l = new[] { "To " + to + ", please!", "Hi! " + to + ", if you don't mind.", to + ", please. No rush!", "Thanks for stopping! " + to + ", please." };
            return l[Random.Range(0, l.Length)];
        }

        void LetOut(Fare f, bool arrived)
        {
            var car = f.car; var a = f.actor;
            if (!a) return;
            if (!car) { Destroy(a.gameObject); return; }
            var spot = Ground(car.transform.position + car.transform.right * 1.9f - car.transform.forward * 0.6f);
            a.GetOut(spot, car.transform.eulerAngles.y + 90);
            SidAudio.PlayAt("car_door", car.transform.position, 0.6f);
            a.Say(arrived ? "Thanks for the ride!" : "I'll walk from here.");
            var away = (arrived && f.to != null ? f.to.look : spot + car.transform.right * 4f) - spot;
            a.Leave(away, 6f);
        }

        void PlayerFare(SidVehicle car)
        {
            var f = fare;
            var p = SidNetPlayer.ById(f.client);
            if (!p) { fare = null; nextFareAt = Time.time + 4f; return; }      // they left town (the host also cancels)
            ulong myCar = car ? SidNetCars.OwnerOf(car) : SidNetPlayer.NoWorker;
            bool aboard = car && p.InSeat && p.SeatInfo.seat > 0 && p.SeatInfo.car == myCar;
            if (aboard && !f.riding) { f.riding = true; SidHUD.I?.Toast(f.name + " is in! Drive them to " + f.to.label + ".", SidUI.Gold, 4); }
            else if (!aboard && f.riding && !f.doneSent) { f.riding = false; }
            if (!f.riding)
            {
                SidJobs.I.Guide(p.transform.position, "Pick up " + f.name, 25f);
                return;
            }
            SidJobs.I.Guide(f.dropAt, f.name + " to " + f.to.label);
            if (f.doneSent) { if (Time.time - f.doneAt > 6f) f.doneSent = false; return; }
            if (SidJobs.FlatDistance(car.transform.position, f.dropAt) < DropRange && Mathf.Abs(car.Speed) < StopSpeed)
            {
                f.doneSent = true; f.doneAt = Time.time;
                SidNetPlayer.JobDone(SidNetPlayer.JobKind.Ride, f.client, f.serial);
                SidHUD.I?.Toast("You've arrived at " + f.to.label + "! " + f.name + " can hop out with E.", SidUI.Sea, 4);
            }
        }

        // ------------------------------------------------------------ the goal card
        internal SidQuests.Goal Goal()
        {
            string title = SidJobs.Heading(SidJob.Taxi);
            var car = MyCar;
            if (fare == null)
            {
                if (!car)
                {
                    Vector3? mine = SidVehicle.Available && SidVehicle.Inside != SidVehicle.Player ? SidVehicle.Player.transform.position : (Vector3?)null;
                    return new SidQuests.Goal { title = title, text = "Get behind the wheel of a car (yours, or a friend's) to pick up fares.", where = mine };
                }
                return new SidQuests.Goal { title = title, text = "Drive around town: a fare will call for a taxi any moment." };
            }
            if (fare.player)
            {
                var p = SidNetPlayer.ById(fare.client);
                if (!fare.riding) return new SidQuests.Goal { title = title, text = "Pick up " + fare.name + " (a player): drive to them and stop. They get in with E at the passenger door.", where = p ? p.transform.position : (Vector3?)null };
                return new SidQuests.Goal { title = title, text = "Drive " + fare.name + " to " + fare.to.label + " and stop at the kerb.", where = fare.dropAt };
            }
            if (!fare.riding)
                return new SidQuests.Goal { title = title, text = car ? "Pick up " + fare.name + " at " + fare.from.label + ": pull up beside them and stop." : "Get back in your car to pick up " + fare.name + " at " + fare.from.label + ".", where = fare.waitAt };
            if (car != fare.car) return new SidQuests.Goal { title = title, text = "Get back in the car: " + fare.name + " is waiting to go to " + fare.to.label + ".", where = fare.car ? fare.car.transform.position : (Vector3?)null };
            return new SidQuests.Goal { title = title, text = "Drive " + fare.name + " to " + fare.to.label + " and stop at the kerb to let them out.", where = fare.dropAt };
        }

        // ------------------------------------------------------------ the roof sign
        /// <summary>A TAXI sign on every car a player drives on a taxi shift: ours, and friends' as this machine shows them.</summary>
        void UpdateSigns()
        {
            var want = new HashSet<SidVehicle>();
            if (SidJobs.Current == SidJob.Taxi && MyCar) want.Add(MyCar);
            if (SidOnline.InSession)
                foreach (var p in SidNetPlayer.Working(SidJob.Taxi))
                    if (p.Drive.on != 0) { var v = SidNetCars.VehicleOf(p.Drive.car); if (v) want.Add(v); }
            signs.RemoveAll(s => !s);
            foreach (var s in signs) { var v = s.GetComponentInParent<SidVehicle>(); bool on = v && want.Contains(v); if (s.activeSelf != on) s.SetActive(on); }
            foreach (var v in want)
            {
                var t = v.transform.Find("Taxi sign");
                if (t) { if (!t.gameObject.activeSelf) t.gameObject.SetActive(true); continue; }
                signs.Add(MakeSign(v));
            }
        }

        static Material signMat, textMat;
        static GameObject MakeSign(SidVehicle v)
        {
            var root = new GameObject("Taxi sign");
            root.transform.SetParent(v.transform, false);
            float top = 1.3f;
            foreach (var r in v.GetComponentsInChildren<MeshRenderer>(true))
                if (r && r.enabled && !r.GetComponentInParent<SidJobActor>() && !r.name.StartsWith("Wheel")) top = Mathf.Max(top, v.transform.InverseTransformPoint(r.bounds.center).y + r.bounds.extents.y);
            top = Mathf.Min(top, 2.3f);
            root.transform.localPosition = new Vector3(0, top + 0.11f, 0.1f);
            if (!signMat)
            {
                var sh = Shader.Find("Sidney/Toy"); if (!sh) sh = Shader.Find("Standard");
                signMat = new Material(sh) { name = "Taxi sign", color = new Color(0.98f, 0.8f, 0.2f) };
            }
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(box.GetComponent<Collider>());
            box.name = "Sign box"; box.transform.SetParent(root.transform, false);
            box.transform.localScale = new Vector3(0.62f, 0.22f, 0.26f);
            box.GetComponent<MeshRenderer>().sharedMaterial = signMat;
            var font = SidUI.Heavy;
            if (font)
            {
                if (!textMat) textMat = new Material(font.material) { name = "Taxi sign text", color = new Color(0.17f, 0.14f, 0.12f) };
                foreach (var back in new[] { false, true })
                {
                    var tg = new GameObject(back ? "Text back" : "Text front");
                    tg.transform.SetParent(root.transform, false);
                    tg.transform.localPosition = new Vector3(0, 0.005f, back ? -0.132f : 0.132f);
                    tg.transform.localRotation = Quaternion.Euler(0, back ? 0 : 180, 0);
                    var tm = tg.AddComponent<TextMesh>();
                    tm.text = "TAXI"; tm.font = font; tm.fontSize = 64; tm.characterSize = 0.022f; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = new Color(0.17f, 0.14f, 0.12f);
                    tg.GetComponent<MeshRenderer>().sharedMaterial = textMat;
                }
            }
            return root;
        }
    }
}
