using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>A public vehicle keeps the same town identity when its driver changes or it is left parked.</summary>
    public sealed class SidTownCar : MonoBehaviour
    {
        public const ulong TownBit = 1UL << 63;
        internal static readonly Dictionary<ulong, SidTownCar> All = new Dictionary<ulong, SidTownCar>();
        static GameObject pickup, roadster;
        internal const ulong TaxiBit = 1UL << 60;
        static ushort nextCab;
        internal static ulong TaxiId(ulong client, ushort serial) => TownBit | TaxiBit | (client << 16) | serial;
        internal static void AttachCab(SidTrafficCar cab)
        {
            ulong client = SidOnline.InSession && SidOnline.Net ? SidOnline.Net.LocalClientId : 0;
            Attach(cab.gameObject, TaxiId(client, ++nextCab), -3, cab);
        }
        public ulong Id { get; private set; }
        public int Model { get; private set; }
        public SidVehicle Vehicle { get; private set; }
        public SidInteractable Door { get; private set; }
        public bool Ready => isActiveAndEnabled && !SidVehiclePlacement.Waiting(transform);
        SidTrafficCar traffic;
        bool replicaDriver;
        SidJobActor npc;
        Transform npcSeat;
        float checkDriverAt;
        internal bool OccupiedByNpc => traffic && traffic.enabled || replicaDriver;

        public static SidTownCar Find(ulong id) => All.TryGetValue(id, out var car) && car ? car : null;

        // The FBX cushion is 0.70 m above the ground. SidCharacter fits the hips 0.30 m above this point.
        internal static readonly Vector3 RoadsterDriverSeat = new Vector3(-.38f, .40f, -.18f);
        internal const float SportsTopSpeed = 50f * .44704f;

        internal static int ModelFor(int index, int ordinaryCount)
        {
            if (index % 16 == 7) return -2;
            if (index % 3 == 1) return -1;
            return index % ordinaryCount;
        }
        internal static GameObject Prefab(int model)
        {
            if (model == -3) return SidTaxi.I.taxiPrefab;
            if (model == -1) return pickup ? pickup : pickup = Resources.Load<GameObject>("TownVehicles/Pickup");
            if (model == -2) return roadster ? roadster : roadster = Resources.Load<GameObject>("TownVehicles/Roadster");
            var cars = SidTraffic.I.carPrefabs;
            return cars.Length > 0 ? cars[model % cars.Length] : null;
        }

        internal static SidTownCar Attach(GameObject go, ulong number, int model, SidTrafficCar traffic = null)
        {
            var car = go.AddComponent<SidTownCar>();
            car.Id = TownBit | number; car.Model = model; car.traffic = traffic;
            All[car.Id] = car;
            if (traffic && model == -2) traffic.SportHandling();
            var b = SidVehiclePlacement.Measure(go.transform);
            if (!go.TryGetComponent<BoxCollider>(out var box)) box = go.AddComponent<BoxCollider>();
            box.center = b.center; box.size = b.size;
            var door = new GameObject("Driver door");
            door.transform.SetParent(go.transform, false);
            door.transform.localPosition = new Vector3(b.min.x, b.min.y + .65f, b.center.z);
            car.Door = door.AddComponent<SidInteractable>();
            car.Door.radius = 2.8f; car.Door.kind = SidKind.Vehicle; car.Door.verb = "Drive";
            car.Door.label = model == -3 ? "Taxi" : model == -2 ? "Roadster" : model == -1 ? "Pickup truck" : "Town car";
            car.Door.available = () => car.Ready && (!SidOnline.InSession || !SidNetCars.DriverOf(car.Id));
            SidVehiclePlacement.Register(go.transform, b);
            return car;
        }

        internal void AwaitPickup(Vector3 walker)
        {
            if (!traffic || !traffic.enabled || traffic.HasRoute || traffic.Parked ||
                (walker-transform.position).sqrMagnitude<4*4 || SidOnline.InSession && !SidOnline.IsHost) return;
            traffic.PullOver(() => StartCoroutine(ResumeTraffic()));
        }
        System.Collections.IEnumerator ResumeTraffic()
        {
            yield return new WaitForSeconds(16f);
            if (traffic && traffic.enabled && traffic.Parked && !Vehicle) { traffic.Release(); traffic.Depart(); }
        }

        public void Use()
        {
            if (!Ready || SidVehicle.Inside || !SidPlayer.I || SidPlayer.I.InInterior) return;
            if (SidOnline.InSession)
            {
                var me = SidNetPlayer.Local;
                if (me && Model == -3 && traffic && !SidOnline.IsHost && !Vehicle)
                    me.TakeHailedCab(Id, transform.position, transform.eulerAngles.y);
                else if (me) me.RequestSeat(Id, true);
                return;
            }
            TakeWheel().Enter();
        }
        internal SidVehicle TakeWheel(bool react = true)
        {
            if (Vehicle) return Vehicle;
            if (react && OccupiedByNpc) EjectDriver();
            if (traffic)
            {
                if (Model == -3 && SidTaxi.I) SidTaxi.I.ReleaseToDriver(traffic);
                traffic.YieldToDriver();
            }
            replicaDriver = false;
            transform.SetParent(SidTraffic.I.transform, true);
            Vehicle = gameObject.AddComponent<SidVehicle>();
            // The body is now driven by SidVehicle. A borrowed car keeps its own parking and save identity.
            gameObject.layer = 0;

            return Vehicle;
        }

        void LateUpdate()
        {
            if (!OccupiedByNpc || Time.time < checkDriverAt) return;
            checkDriverAt = Time.time + .55f;
            var p = SidPlayer.I;
            if (!p) return;
            float distance = (p.transform.position - transform.position).sqrMagnitude;
            if (distance < 22 * 22) SeatDriver();
            else if (npc && distance > 34 * 34) { Destroy(npc.gameObject); npc = null; }
        }

        void SeatDriver()
        {
            if (npc) return;
            npc = SidJobActor.Spawn((int)(Id & 0x7fffffff), "Driver", transform.position, transform.eulerAngles.y);
            if (!npc) return;
            if (!npcSeat)
            {
                npcSeat = new GameObject("Resident driver seat").transform;
                npcSeat.SetParent(transform, false);
                npcSeat.localPosition = Model == -2 ? RoadsterDriverSeat : new Vector3(-.33f, .18f, .02f);
            }
            npc.SitIn(npcSeat, .30f);
        }

        void EjectDriver()
        {
            if (!npc && SidPlayer.I && (SidPlayer.I.transform.position - transform.position).sqrMagnitude < 50 * 50) SeatDriver();
            if (!npc) return;
            var side = transform.position - transform.right * 1.85f;
            if (NavMesh.SamplePosition(side, out var hit, 2.2f, NavMesh.AllAreas)) side = hit.position;
            npc.GetOut(side, transform.eulerAngles.y + 90);
            npc.Face(transform.position);
            npc.Gesture(SidCharacter.Action.Point);
            npc.Say("Hey! That's my ride!", 3.4f);
            npc.StartCoroutine(WalkHome(npc, transform.forward));
            npc = null;
        }
        static System.Collections.IEnumerator WalkHome(SidJobActor actor, Vector3 along)
        {
            yield return new WaitForSeconds(3.4f);
            actor.Leave(along, 7);
        }

        internal void Mirror(Vector3 position, Quaternion rotation, bool npc, bool converted)
        {
            if (converted)
            {
                var v = TakeWheel();
                if (!SidNetCars.DriverOf(Id) && SidVehicle.Driving != v)
                    v.Follow(true, position, rotation, 0, 0, false);
                return;
            }
            replicaDriver = npc;
            if (traffic) traffic.MirrorPose(position, rotation);
            else transform.SetPositionAndRotation(position, rotation);
        }

        internal static void FollowDrivers()
        {
            foreach (var pair in All)
            {
                var car = pair.Value;
                if (!car || !car.Vehicle) continue;
                var driver = SidNetCars.DriverOf(pair.Key);
                if (!driver || driver.IsOwner) { if (SidOnline.IsHost || driver) car.Vehicle.StopFollowing(); continue; }
                var drive = driver.Drive;
                if (drive.on != 0 && drive.car == pair.Key)
                    car.Vehicle.Follow(true, drive.pos, drive.rot, drive.speed, drive.steer, true, drive.lights);
            }
        }
        void OnDestroy()
        {
            if (Find(Id) == this) All.Remove(Id);
            SidVehiclePlacement.Forget(transform);
        }
    }

}
