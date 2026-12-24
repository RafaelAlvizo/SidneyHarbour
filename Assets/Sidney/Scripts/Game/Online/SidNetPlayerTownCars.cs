using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    public partial class SidNetPlayer
    {
        struct TownCarFrame : INetworkSerializeByMemcpy, IEquatable<TownCarFrame>
        {
            public ulong id;
            public int model;
            public Vector3 position;
            public Quaternion rotation;
            public byte mode; // 0 parked, 1 NPC at the wheel, 2 taken over
            public bool Equals(TownCarFrame other) => id == other.id && model == other.model && mode == other.mode
                && position.Equals(other.position) && rotation.Equals(other.rotation);
        }
        NetworkList<TownCarFrame> townCars;
        /// <summary>Dec 2026: the host's traffic-light offsets (its lights answer its traffic), in SidSignal.Order.</summary>
        NetworkList<float> signalOffsets;
        float nextTrafficSync;
        readonly List<ulong> vanished = new List<ulong>();
        readonly Dictionary<ulong, SidTownCar> proxyCars = new Dictionary<ulong, SidTownCar>();

        void SyncTownCars()
        {
            if (OwnerClientId != NetworkManager.ServerClientId || Time.unscaledTime < nextTrafficSync || !SidTraffic.I) return;
            nextTrafficSync = Time.unscaledTime + .15f;
            if (IsServer)
            {
                for (int i = townCars.Count - 1; i >= 0; i--)
                {
                    var car = SidTownCar.Find(townCars[i].id);
                    if (!car || !car.Ready) townCars.RemoveAt(i);
                }
                foreach (var car in SidTownCar.All.Values)
                {
                    if (!car || !car.Ready) continue;
                    var frame = new TownCarFrame { id = car.Id, model = car.Model, position = car.transform.position,
                        rotation = car.transform.rotation, mode = (byte)(car.Vehicle ? 2 : car.OccupiedByNpc ? 1 : 0) };
                    int index = 0;
                    while (index < townCars.Count && townCars[index].id != car.Id) index++;
                    if (index == townCars.Count) townCars.Add(frame);
                    else if (!townCars[index].Equals(frame)) townCars[index] = frame;
                }
                SyncSignals(true);
                return;
            }
            SyncSignals(false);
            vanished.Clear();
            vanished.AddRange(proxyCars.Keys);
            foreach (var frame in townCars)
            {
                vanished.Remove(frame.id);
                var car = SidTownCar.Find(frame.id);
                if (!car)
                {
                    var prefab = SidTownCar.Prefab(frame.model);
                    if (!prefab) continue;
                    var copy = Instantiate(prefab, frame.position, frame.rotation, SidTraffic.I.transform);
                    car = SidTownCar.Attach(copy, frame.id, frame.model);
                    proxyCars[car.Id] = car;
                }
                car.Mirror(frame.position, frame.rotation, frame.mode == 1, frame.mode == 2);
            }
            foreach (var id in vanished)
            {
                if (proxyCars[id]) Destroy(proxyCars[id].gameObject);
                proxyCars.Remove(id);
            }
        }

        /// <summary>Host: publish each junction's light offset. Guest: take the host's, so both see the same lights.</summary>
        void SyncSignals(bool host)
        {
            var order = SidSignal.Order;
            if (host)
            {
                for (int i = 0; i < order.Length; i++)
                {
                    float value = SidSignal.At.TryGetValue(order[i], out var s) && s ? s.offset : 0;
                    if (i >= signalOffsets.Count) signalOffsets.Add(value);
                    else if (Mathf.Abs(signalOffsets[i] - value) > .01f) signalOffsets[i] = value;
                }
                while (signalOffsets.Count > order.Length) signalOffsets.RemoveAt(signalOffsets.Count - 1);
                return;
            }
            if (signalOffsets.Count != order.Length) return;
            for (int i = 0; i < order.Length; i++)
                if (SidSignal.At.TryGetValue(order[i], out var s) && s) s.offset = signalOffsets[i];
        }

        void ClearTownCars()
        {
            foreach (var car in proxyCars.Values) if (car) Destroy(car.gameObject);
            proxyCars.Clear();
            if (OwnerClientId != NetworkManager.ServerClientId) return;
            foreach (var car in SidTownCar.All.Values) if (car && car.Vehicle) car.Vehicle.StopFollowing();
        }
    }
}
