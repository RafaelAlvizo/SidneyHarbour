using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    internal static class SidVehicleImpact
    {
        // Use the measured front or rear of each model, including off-centre pivots and scaled town vehicles.
        internal static Transform Pedestrian(Transform car, Bounds footprint, Vector3 direction, float travel)
        {
            var shape = SidVehiclePlacement.Scaled(footprint, car);
            var centre = car.position + car.rotation * shape.center;
            var next = car.position + direction * (travel + .08f);
            float sign = Vector3.Dot(direction, car.forward) >= 0 ? 1 : -1;
            bool Touches(Vector3 p)
            {
                var delta = p - centre;
                float forward = Vector3.Dot(delta, car.forward) * sign;
                return forward > Mathf.Max(0, shape.extents.z - .85f) &&
                    SidVehiclePlacement.PersonTouches(shape, next, car.rotation, p);
            }
            var local = SidPlayer.I;
            if (local && !local.InVehicle && !local.RidingIn && !local.InInterior && !local.Knocked && Touches(local.transform.position)) return local.transform;
            foreach (var p in SidNetPlayer.All)
                if (p && !p.IsOwner && p.IsSpawned && p.OnFoot && (Touches(p.transform.position) || Touches(p.AcceptedPosition))) return p.transform;
            foreach (var n in SidNPC.All)
                if (n && n.isActiveAndEnabled && !n.atHome && !n.Knocked && Touches(n.transform.position)) return n.transform;
            foreach (var w in SidWalker.All)
                if (w && w.isActiveAndEnabled && w.Visible && !w.Knocked && Touches(w.transform.position)) return w.transform;
            foreach (var actor in SidJobActor.All)
                if (actor && actor.OnFoot && Touches(actor.transform.position)) return actor.transform;
            return null;
        }

        internal static bool Bump(Transform person, Transform car, Vector3 direction, float speed, SidVehicle driven)
        {
            bool tumble = speed > SidNetCars.TumbleSpeed;
            var side = Vector3.Dot(person.position - car.position, car.right) >= 0 ? car.right : -car.right;
            var push = tumble ? direction * .75f + side * .65f : direction;
            if (person.TryGetComponent<SidNetPlayer>(out var peer))
            {
                if (driven && driven == SidVehicle.Driving) return SidNetCars.Bump(peer, driven, push, speed);
                return peer.TrafficImpact(push, tumble);
            }
            if (person.TryGetComponent<SidPlayer>(out var local))
            {
                if (SidOnline.InSession && SidNetPlayer.Local && SidOnline.IsHost)
                    return SidNetPlayer.Local.TrafficImpact(push, tumble);
                local.Knock(push, tumble);
            }
            else if (!tumble)
            {
                if (person.TryGetComponent<NavMeshAgent>(out var agent) && agent.enabled && agent.isOnNavMesh) agent.Move(push * .26f);
                else if (person.TryGetComponent<SidJobActor>(out _)) person.position += push * .26f;
            }
            else if (person.TryGetComponent<SidNPC>(out var npc)) npc.Knock(push);
            else if (person.TryGetComponent<SidWalker>(out var walker)) walker.Knock(push);
            else if (person.TryGetComponent<SidJobActor>(out var actor)) actor.Knock(push);
            return tumble;
        }
    }
}
