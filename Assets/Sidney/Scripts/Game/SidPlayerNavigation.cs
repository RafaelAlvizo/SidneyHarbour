using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Standing clearance and local recovery use the same capsule as walking.</summary>
    public sealed class SidPlayerNavigation
    {
        public const float DefaultRadius = 0.3f;
        readonly CharacterController controller;
        readonly Collider[] overlaps = new Collider[64];
        readonly RaycastHit[] rays = new RaycastHit[64];
        readonly float outdoorStep;
        Vector3 lastSafe;
        bool hasSafe;
        SidRoom safeRoom;
        float embeddedTime, wedgedTime;
        public Vector3 Velocity { get; private set; }
        public int Recoveries { get; private set; }
        public bool PlayerSupport { get; private set; }
        public float MaxContactCorrection { get; private set; }
        /// <summary>The step the player climbs outdoors (kerbs, stairs); indoors only 12 cm (Move).</summary>
        public float OutdoorStep => outdoorStep;

        public SidPlayerNavigation(CharacterController controller)
        {
            this.controller = controller;
            outdoorStep = controller.stepOffset;
            controller.minMoveDistance = 0;
            controller.enableOverlapRecovery = true;
        }

        public static float ClearanceRadius
        {
            get
            {
                var cc = SidPlayer.I ? SidPlayer.I.GetComponent<CharacterController>() : null;
                return cc ? cc.radius * Mathf.Max(Mathf.Abs(cc.transform.lossyScale.x), Mathf.Abs(cc.transform.lossyScale.z)) + 0.02f : DefaultRadius + 0.02f;
            }
        }

        bool Solid(Collider c) => c && c != controller && !c.transform.IsChildOf(controller.transform)
            && !Physics.GetIgnoreLayerCollision(controller.gameObject.layer, c.gameObject.layer)
            && !Physics.GetIgnoreCollision(controller, c);

        void Capsule(Vector3 feet, float inset, out Vector3 bottom, out Vector3 top, out float radius)
        {
            var t = controller.transform;
            var scale = t.lossyScale;
            radius = controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float height = Mathf.Max(2 * radius, controller.height * Mathf.Abs(scale.y));
            var center = feet + t.TransformVector(controller.center);
            bottom = center - Vector3.up * (height * 0.5f - radius);
            top = center + Vector3.up * (height * 0.5f - radius);
            // Ignore floor contact, but retain the full horizontal standing footprint.
            bottom += Vector3.up * 0.04f;
            radius = Mathf.Max(0.01f, radius - inset);
        }

        public bool Clear(Vector3 feet, float inset = 0)
        {
            if (!SidPlayerContacts.ClearLocal(feet)) return false;
            Capsule(feet, inset, out var bottom, out var top, out var radius);
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, overlaps, ~0, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length) return false;
            for (int i = 0; i < count; i++) if (Solid(overlaps[i])) return false;
            return true;
        }

        public bool Floor(Vector3 near, float floorY, out Vector3 feet)
        {
            feet = near;
            int count = Physics.RaycastNonAlloc(new Vector3(near.x, floorY + 0.3f, near.z), Vector3.down,
                rays, 0.65f, ~0, QueryTriggerInteraction.Ignore);
            if (count == rays.Length) return false;
            float nearest = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var hit = rays[i];
                if (!Solid(hit.collider) || hit.normal.y < 0.85f || hit.distance >= nearest) continue;
                nearest = hit.distance; feet = hit.point + Vector3.up * 0.025f; found = true;
            }
            return found && Clear(feet);
        }

        // Cast from above the town so a swimmer below terrain cannot mistake its
        // back face (or a missing downward hit) for open water.
        public bool DryLandAbove(Vector3 at, float sea)
        {
            int count = Physics.RaycastNonAlloc(new Vector3(at.x, sea + 60, at.z), Vector3.down,
                rays, 60.03f, ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore);
            if (count == rays.Length) return true;
            for (int i = 0; i < count; i++)
                if (Solid(rays[i].collider) && !rays[i].collider.GetComponentInParent<SidBoat>()
                    && rays[i].normal.y > .5f && rays[i].point.y >= sea - .03f) return true;
            return false;
        }

        public SidBoat BoatBelow(Vector3 feet)
        {
            int count = Physics.RaycastNonAlloc(feet + Vector3.up * .15f, Vector3.down, rays, .4f,
                ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue; SidBoat boat = null;
            for (int i = 0; i < count; i++)
                if (Solid(rays[i].collider) && rays[i].normal.y >= .85f && rays[i].distance < nearest)
                { nearest = rays[i].distance; boat = rays[i].collider.GetComponentInParent<SidBoat>(); }
            return boat;
        }

        public SidBoat OverlappingBoat(Vector3 feet, float inset)
        {
            Capsule(feet, inset, out var bottom, out var top, out var radius);
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, overlaps, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (Solid(overlaps[i]) && overlaps[i].GetComponentInParent<SidBoat>() is SidBoat boat) return boat;
            return null;
        }

        // A recovery must not place someone on the other side of a wall or another piece.
        bool LocalRoute(Vector3 from, Vector3 to, Transform seatOwner)
        {
            var delta = to - from; delta.y = 0;
            if (delta.sqrMagnitude < 0.0001f) return true;
            int count = Physics.RaycastNonAlloc(from + Vector3.up * 1.25f, delta.normalized,
                rays, delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
            if (count == rays.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var c = rays[i].collider;
                if (Solid(c) && !(seatOwner && c.transform.IsChildOf(seatOwner))) return false;
            }
            return true;
        }

        public bool FindStanding(Vector3 near, float floorY, Vector3 routeFrom, Transform seatOwner, out Vector3 feet, float minimumMove = 0, System.Func<Vector3, bool> accept = null)
        {
            var home = SidHomes.Current;
            for (int ring = 0; ring <= 10; ring++)
            {
                int samples = ring == 0 ? 1 : ring * 8;
                for (int k = 0; k < samples; k++)
                {
                    float angle = k * (Mathf.PI * 2 / samples);
                    var candidate = near + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (ring * 0.2f);
                    if (Vector3.ProjectOnPlane(candidate - routeFrom, Vector3.up).magnitude < minimumMove) continue;
                    if (!Floor(candidate, floorY, out feet)) continue;
                    if (!CanLeave(feet)) continue;
                    if (home != null && !home.Contains(feet, ClearanceRadius)) continue;
                    if (accept != null && !accept(feet)) continue;
                    if (LocalRoute(routeFrom, feet, seatOwner)) return true;
                }
            }
            feet = near; return false;
        }

        public void Reset() { hasSafe = false; embeddedTime = wedgedTime = 0; Velocity = Vector3.zero; PlayerSupport = false; }

        // CharacterController.isGrounded also reports contact on the rounded SIDE of
        // the capsule. That can leave the feet hanging beside a bed, with no floor below.
        bool FootSupport(Vector3 at)
        {
            int count = Physics.RaycastNonAlloc(at + Vector3.up * .12f, Vector3.down, rays, .28f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (Solid(rays[i].collider) && rays[i].normal.y >= .85f) return true;
            return false;
        }

        bool Enclosed(Vector3 at)
        {
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4;
                if (Clear(at + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * .15f, controller.skinWidth + .01f)) return false;
            }
            return true;
        }
        public bool CanLeave(Vector3 feet) => !Enclosed(feet);

        float RecoveryFloor(Vector3 at)
        {
            var home = SidHomes.Current;
            if (home != null) return home.frame.position.y;
            if (hasSafe) return lastSafe.y;
            int count = Physics.RaycastNonAlloc(at + Vector3.up * .12f, Vector3.down, rays, 5, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue, height = at.y;
            for (int i = 0; i < count; i++)
                if (Solid(rays[i].collider) && rays[i].normal.y >= .85f && rays[i].distance < nearest)
                { nearest = rays[i].distance; height = rays[i].point.y; }
            return height;
        }

        public CollisionFlags Move(Vector3 wish, float speed, float verticalSpeed, float dt, bool interior)
        {
            PlayerSupport = false;
            // Furniture edges are not stairs. Keep the outdoor stair height outside.
            float step = interior ? Mathf.Min(outdoorStep, 0.12f) : outdoorStep;
            if (!Mathf.Approximately(controller.stepOffset, step)) controller.stepOffset = step;
            var before = controller.transform.position;
            // Facing is animated separately: reversing or strafing must work immediately.
            var horizontal = wish.sqrMagnitude > 0.0001f ? wish.normalized * speed : Vector3.zero;
            // Resolve steering separately from gravity: a downward contact on a furniture
            // edge must not consume the entire diagonal move and cancel backing away.
            var destination = before + horizontal * dt;
            if (!interior && SidWorld.I?.NavigationArea != null)
                destination = SidWorld.I.NavigationArea.Clamp(destination, ClearanceRadius + .5f);
            var flags = MoveBody(destination - before);
            flags |= MoveBody(Vector3.up * Mathf.Max(-25f, verticalSpeed) * dt);
            Velocity = dt > 0 ? (controller.transform.position - before) / dt : Vector3.zero;
            if (!interior) { hasSafe = false; embeddedTime = wedgedTime = 0; return flags; }
            var at = controller.transform.position;
            if (hasSafe && (safeRoom != SidRoom.Current || (before - lastSafe).sqrMagnitude > 16)) Reset();
            bool clear = Clear(at, controller.skinWidth + 0.01f);
            if (clear)
            {
                embeddedTime = 0;
                if ((flags & CollisionFlags.Below) != 0 && FootSupport(at) && Clear(at) && !Enclosed(at))
                { lastSafe = at; hasSafe = true; safeRoom = SidRoom.Current; }
            }
            else
            {
                embeddedTime += dt;
            }
            float requested = horizontal.magnitude * dt;
            float travelled = Vector3.ProjectOnPlane(at - before, Vector3.up).magnitude;
            bool stalled = requested > .001f && travelled < requested * .15f && verticalSpeed <= 0;
            bool unsupported = !FootSupport(at) && !PlayerSupport;
            // A plain wall on a supported floor is not a trap: the player can back away.
            // A suspended capsule or a pocket with no clear direction needs recovery even
            // when PhysX reports grounded and there is no measurable penetration.
            bool perched = requested > .001f && verticalSpeed <= 0 && (flags & CollisionFlags.Below) != 0 && unsupported;
            bool wedged = perched || (stalled && (unsupported || Enclosed(at)));
            wedgedTime = wedged ? wedgedTime + dt : 0;
            if (embeddedTime >= .2f || wedgedTime >= .45f)
            {
                Vector3 recovery = at;
                bool found = hasSafe && (lastSafe - at).sqrMagnitude > .04f && Floor(lastSafe, lastSafe.y, out recovery) && LocalRoute(at, recovery, null);
                if (!found) found = FindStanding(at, RecoveryFloor(at), at, null, out recovery, .2f);
                if (found) { Place(recovery); Recoveries++; }
                else { embeddedTime = wedgedTime = 0; }
            }
            return flags;
        }

        public void Place(Vector3 feet)
        {
            bool enabled = controller.enabled;
            controller.enabled = false; controller.transform.position = feet; controller.enabled = enabled;
            Reset();
        }

        public CollisionFlags MoveBody(Vector3 delta)
        {
            var before = controller.transform.position;
            var target = SidPlayerContacts.Move(before, delta, out var contact);
            if (SidPlayer.I && !SidPlayer.I.InVehicle && !SidPlayer.I.RidingIn && !SidPlayer.I.Knocked)
            {
                var clear = SidVehiclePlacement.KeepOutsidePeople(target);
                if (!SidPlayer.I.InInterior) clear = SidVehiclePlacement.KeepOutsideCars(clear);
                if ((clear - target).sqrMagnitude > .000001f) contact |= CollisionFlags.Sides;
                target = clear;
            }
            PlayerSupport |= (contact & CollisionFlags.Below) != 0;
            return controller.Move(target - before) | contact;
        }

        internal void Correct(Vector3 target, bool warp = false)
        {
            var error = target - controller.transform.position;
            if (error.sqrMagnitude < .0000001f) return;
            if (warp || !controller.enabled)
            {
                bool enabled = controller.enabled; controller.enabled = false;
                controller.transform.position = target; controller.enabled = enabled;
            }
            else
            {
                var before = controller.transform.position;
                // Reconciliation is not a step input. Leave room for the controller's skin
                // and prevent its stair solver from adding a vertical step to a small ack.
                float step = controller.stepOffset;
                controller.stepOffset = 0;
                controller.Move(Vector3.ClampMagnitude(error, .08f));
                controller.stepOffset = step;
                MaxContactCorrection = Mathf.Max(MaxContactCorrection, (controller.transform.position - before).magnitude);
            }
        }
    }
}
