using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Seat shapes and sittable benches (Oct 2026). Every seat knows its real surface height, front edge and
    /// backrest, measured on the furniture meshes, so <see cref="SidCharacter"/> rests the thighs on the cushion with the
    /// lower legs hanging clear of the front edge (they used to sink into sofas and pass through bench planks; room
    /// chairs, sofas and armchairs also had a 0.47 m top on 0.51-0.57 m cushions). On scene load, benches that were
    /// scattered without collision or seats (the garden dressing, a shop bench) are made solid and sittable.</summary>
    public static class SidSeats
    {
        /// <summary>A model's seat, in model units: surface height, front edge and backrest face along the facing
        /// (+1 = model +Z, -1 = model -Z) from the model origin; NaN = no backrest. Facing 0: a plank seat used anywhere
        /// along its length, whose front is measured from the seat point.</summary>
        struct Shape
        {
            public float top, front, back; public int facing;
            public Shape(float top, float front, float back, int facing) { this.top = top; this.front = front; this.back = back; this.facing = facing; }
        }
        // measured with mesh colliders on the props (profiles of the seat surface along each seat's facing, Oct 2026)
        static readonly Dictionary<string, Shape> Shapes = new Dictionary<string, Shape>
        {
            ["bench"] = new Shape(0.49f, 0.25f, -0.27f, -1),               // street bench (sits facing the prop's -Z)
            ["furn_garden_bench"] = new Shape(0.44f, 0.23f, -0.22f, 1),
            ["furn_bench"] = new Shape(0.50f, 0.20f, float.NaN, 1),
            ["furn_chair"] = new Shape(0.51f, 0.19f, -0.18f, 1),
            ["furn_armchair"] = new Shape(0.54f, 0.36f, -0.09f, 1),
            ["furn_sofa"] = new Shape(0.52f, 0.36f, -0.02f, 1),
            ["furn_rocking_chair"] = new Shape(0.56f, 0.19f, -0.18f, 1),
            ["taxi_stand"] = new Shape(0.505f, 0.23f, -0.30f, 1),
            ["picnic_table"] = new Shape(0.44f, 0.14f, float.NaN, 0),
        };
        /// <summary>Benches that get collision and seats when a scene left them without (the seat points the town
        /// builders use for each model, in model space, and their facing).</summary>
        static readonly Dictionary<string, (Vector3[] at, float yaw)> BenchSeats = new Dictionary<string, (Vector3[], float)>
        {
            ["bench"] = (new[] { new Vector3(-0.45f, 0, -0.04f), new Vector3(0.45f, 0, -0.04f) }, 180),
            ["furn_garden_bench"] = (new[] { new Vector3(-0.3f, 0, 0.02f), new Vector3(0.3f, 0, 0.02f) }, 0),
            ["furn_bench"] = (new[] { new Vector3(-0.3f, 0, 0.02f), new Vector3(0.3f, 0, 0.02f) }, 0),
        };
        static readonly int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));

        static bool TryShape(string mesh, out Shape shape)
        {
            shape = default;
            if (string.IsNullOrEmpty(mesh)) return false;
            if (Shapes.TryGetValue(mesh, out shape)) return true;
            int cut = mesh.LastIndexOf('_');                     // colour variants: furn_sofa_navy, furn_chair_sage...
            return cut > 0 && Shapes.TryGetValue(mesh.Substring(0, cut), out shape);
        }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            int benches = 0, seats = 0;
            var owners = new HashSet<Transform>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                var mesh = mf.sharedMesh;
                if (!mesh || !BenchSeats.ContainsKey(mesh.name) || mf.GetComponentInParent<SidFurniture>()) continue;
                var owner = mf.transform;
                while (owner.parent && owner.parent.name.StartsWith(mesh.name)) owner = owner.parent;
                if (owners.Add(owner)) { int n = Furnish(owner); if (n >= 0) { benches++; seats += n; } }
            }
            foreach (var it in Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Fit(it);
            if (benches > 0) Debug.Log("seats: " + benches + " benches made solid / sittable, " + seats + " seats added");
        }

        /// <summary>Give a bench without them a collider fitted to its model and the usual seats, wherever there is room
        /// in front to sit down and stand up again. Returns the seats added, or -1 when the bench needed nothing.</summary>
        public static int Furnish(Transform owner)
        {
            var mf = owner.GetComponentInChildren<MeshFilter>(true);
            if (!mf || !mf.sharedMesh || !BenchSeats.TryGetValue(mf.sharedMesh.name, out var layout)) return -1;
            bool solid = false, seated = false;
            foreach (var c in owner.GetComponentsInChildren<Collider>(true)) if (!c.isTrigger) solid = true;
            foreach (var s in owner.GetComponentsInChildren<SidInteractable>(true)) if (s.kind == SidKind.Seat) seated = true;
            if (solid && seated) return -1;
            if (!solid)
            {
                var b = mf.sharedMesh.bounds;
                var box = mf.gameObject.AddComponent<BoxCollider>(); box.center = b.center; box.size = b.size;
                Physics.SyncTransforms();
            }
            if (seated) return 0;
            int added = 0;
            var model = mf.transform;
            // a bench without a backrest can be sat on from either side: use the open one
            var yaws = mf.sharedMesh.name == "furn_bench" ? new[] { layout.yaw, layout.yaw + 180 } : new[] { layout.yaw };
            foreach (var yaw in yaws)
            {
                var facing = model.rotation * Quaternion.Euler(0, yaw, 0);
                foreach (var at in layout.at)
                {
                    var local = Quaternion.Euler(0, yaw - layout.yaw, 0) * at;
                    var p = model.TransformPoint(local);
                    if (!Room(p, Flat(facing * Vector3.forward), owner)) continue;
                    var sp = new GameObject("SeatPoint").transform; sp.SetParent(model, false); sp.position = p; sp.rotation = Quaternion.LookRotation(Flat(facing * Vector3.forward));
                    var g = new GameObject("Seat"); g.transform.SetParent(model, false); g.transform.position = p + Flat(facing * Vector3.forward) * 0.45f;
                    var it = g.AddComponent<SidInteractable>(); it.kind = SidKind.Seat; it.id = "seat"; it.label = "Bench"; it.verb = "Sit"; it.radius = 1.3f; it.seat = sp;
                    Fit(it);
                    added++;
                }
                if (added > 0) break;
            }
            return added;
        }

        /// <summary>Open floor in front of a seat: somewhere to stand, nothing solid where the legs and the person go.</summary>
        static bool Room(Vector3 seat, Vector3 fwd, Transform owner)
        {
            var stand = seat + fwd * 0.6f;
            if (!Physics.Raycast(stand + Vector3.up * 0.6f, Vector3.down, out var floor, 1.2f, GroundMask, QueryTriggerInteraction.Ignore)
                || floor.normal.y < 0.8f || Mathf.Abs(floor.point.y - seat.y) > 0.35f) return false;
            foreach (var c in Physics.OverlapCapsule(stand + Vector3.up * 0.4f, stand + Vector3.up * 1.3f, 0.24f, GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (c.transform.IsChildOf(owner) || c is CharacterController || c.GetComponentInParent<SidWalker>() || c.GetComponentInParent<SidNPC>()) continue;
                if (c is MeshCollider && (c.name.StartsWith("Ground") || c.name.StartsWith("Surface") || c.name.StartsWith("Land") || c.name == "Lawn")) continue;
                return false;
            }
            return true;
        }

        /// <summary>Fill in a seat's shape (surface height, front edge, backrest) from the measured furniture, or failing
        /// that, the front of the furniture's own collider. Unknown parts stay -1.</summary>
        public static void Fit(SidInteractable it)
        {
            if (!it || it.kind != SidKind.Seat || !it.seat || it.seatFitted) return;
            it.seatFitted = true;
            var owner = it.seat.parent; if (!owner) return;
            var sp = it.seat.position; var fwd = Flat(it.seat.forward);
            foreach (var mf in owner.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh || !TryShape(mf.sharedMesh.name, out var sh)) continue;
                var m = mf.transform;
                float top = m.TransformPoint(new Vector3(0, sh.top, 0)).y - sp.y;
                if (sh.facing == 0)
                {
                    it.seatTop = top; it.seatFront = sh.front * Mathf.Abs(m.lossyScale.z); it.seatBack = -1;
                    return;
                }
                var axis = Vector3.forward * sh.facing;
                if (Vector3.Dot(Flat(m.TransformDirection(axis)), fwd) < 0.7f) continue;     // a seat facing another way
                float front = Vector3.Dot(m.TransformPoint(axis * sh.front) - sp, fwd);
                float back = float.IsNaN(sh.back) ? -1 : Vector3.Dot(sp - m.TransformPoint(axis * sh.back), fwd);
                if (front < 0.05f || front > 0.8f) continue;
                it.seatTop = top; it.seatFront = front; it.seatBack = back > 0.02f ? back : -1;
                return;
            }
            // unmeasured furniture: its collider's front face just under the seat surface
            float best = -1;
            foreach (var h in Physics.RaycastAll(sp + fwd * 0.9f + Vector3.up * Mathf.Max(0.1f, it.seatTop - 0.06f), -fwd, 0.9f, GroundMask, QueryTriggerInteraction.Ignore))
                if (h.collider.transform.IsChildOf(owner) && 0.9f - h.distance > best) best = 0.9f - h.distance;
            if (best > 0.08f && best < 0.6f) it.seatFront = best;
        }

        /// <summary>The seat a sitter is on: the one whose seat point this is, or (an online friend's copy, sat where
        /// their seat is) the seat right there facing the same way.</summary>
        public static SidInteractable Find(Transform at)
        {
            if (!at) return null;
            SidInteractable best = null; float bd = 0.2f * 0.2f;
            var fwd = Flat(at.forward);
            foreach (var it in SidInteractable.All)
            {
                if (!it || it.kind != SidKind.Seat || !it.seat) continue;
                if (it.seat == at) { best = it; break; }
                var d = it.seat.position - at.position;
                if (Mathf.Abs(d.y) > 0.15f) continue;
                d.y = 0;
                if (d.sqrMagnitude < bd && Vector3.Dot(Flat(it.seat.forward), fwd) > 0.85f) { bd = d.sqrMagnitude; best = it; }
            }
            Fit(best);
            return best;
        }
    }
}
