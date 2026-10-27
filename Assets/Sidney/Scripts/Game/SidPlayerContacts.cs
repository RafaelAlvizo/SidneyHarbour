using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Continuous vertical-capsule contact, shared by prediction and the host. Bodies block motion;
    /// they never apply forces to another player. Render meshes are not physics shapes.</summary>
    public static class SidPlayerContacts
    {
        public struct Body
        {
            public ulong id;
            public Vector3 feet;
            public float radius, height, center;
            public bool solid;
        }
        public const float Gap = .018f;
        static readonly List<Body> clientBodies = new List<Body>(4);
        static readonly Collider[] overlaps = new Collider[64];
        public static int Blocks { get; private set; }

        public static Body Shape(ulong id, Vector3 at, bool solid = true, bool seated = false, float seatTop = 0)
        {
            var cc = SidPlayer.I ? SidPlayer.I.GetComponent<CharacterController>() : null;
            float radius = cc ? cc.radius * Mathf.Abs(cc.transform.lossyScale.x) : .3f;
            float height = cc ? cc.height * Mathf.Abs(cc.transform.lossyScale.y) : 1.7f;
            float center = cc ? cc.center.y * Mathf.Abs(cc.transform.lossyScale.y) : .85f;
            if (seated) { height = Mathf.Max(radius * 2, height * .62f + Mathf.Clamp(seatTop, 0, 1)); center = height * .5f; }
            return new Body { id = id, feet = at, solid = solid, radius = radius, height = height, center = center };
        }

        static void Segment(Body b, out float lo, out float hi)
        { lo = b.feet.y + b.center - b.height * .5f + b.radius; hi = b.feet.y + b.center + b.height * .5f - b.radius; }
        public static float Separation(Body a, Body b, out Vector3 normal)
        {
            Segment(a, out var al, out var ah); Segment(b, out var bl, out var bh);
            float y = al > bh ? al - bh : ah < bl ? ah - bl : 0;
            var d = new Vector3(a.feet.x - b.feet.x, y, a.feet.z - b.feet.z);
            float length = d.magnitude;
            normal = length > .00001f ? d / length : (a.id < b.id ? Vector3.left : Vector3.right);
            return length - a.radius - b.radius;
        }

        static bool Sweep(Body moving, Vector3 delta, Body other, out float time, out Vector3 normal)
        {
            time = 0; normal = Vector3.zero;
            float speed = delta.magnitude;
            if (speed < .000001f) return false;
            for (int i = 0; i < 32; i++)
            {
                var b = moving; b.feet += delta * time;
                float gap = Separation(b, other, out normal) - Gap;
                if (gap < .0001f) return Vector3.Dot(delta, normal) < -.00001f;
                time += Mathf.Max(.00001f, gap / speed);
                if (time > 1) return false;
            }
            // Conservative advancement may converge slowly at a grazing contact. Stopping short is safe.
            return time <= 1 && Vector3.Dot(delta, normal) < -.00001f;
        }

        public static Vector3 Resolve(Body body, Vector3 delta, IList<Body> peers, bool slide, out CollisionFlags flags)
        {
            flags = CollisionFlags.None;
            if (!body.solid || peers.Count == 0) return body.feet + delta;
            var at = body.feet;
            for (int pass = 0; pass < (slide ? 4 : 1) && delta.sqrMagnitude > 1e-10f; pass++)
            {
                var b = body; b.feet = at;
                float first = 1; Vector3 normal = Vector3.zero; bool hit = false;
                foreach (var peer in peers)
                {
                    if (!peer.solid || peer.id == body.id) continue;
                    if (Sweep(b, delta, peer, out var t, out var n) && t <= first)
                    { first = Mathf.Max(0, t - .0001f); normal = n; hit = true; }
                }
                at += delta * first;
                if (!hit) break;
                Blocks++;
                flags |= normal.y > .6f ? CollisionFlags.Below : normal.y < -.6f ? CollisionFlags.Above : CollisionFlags.Sides;
                if (!slide) break;
                delta *= 1 - first;
                // Steering must not turn into an upward boost on a capsule's rounded head/foot.
                if (Mathf.Abs(delta.y) < .00001f) { normal.y = 0; normal.Normalize(); }
                float inward = Vector3.Dot(delta, normal);
                if (inward < 0) delta -= normal * inward;
                else break;
            }
            return at;
        }

        public static bool Clear(Body body, IList<Body> peers)
        {
            foreach (var p in peers) if (p.solid && p.id != body.id && Separation(body, p, out _) < Gap * .5f) return false;
            return true;
        }

        // Match the controller's steering-then-gravity order. Vertical position comes
        // from its world-collided sample; rejected horizontal input must not lose a jump
        // ascent and subsequently integrate its descent underneath the street.
        public static Vector3 Accept(Body body, Vector3 delta, float worldY, IList<Body> peers)
        {
            body.feet = Resolve(body, new Vector3(delta.x, 0, delta.z), peers, true, out _);
            return Resolve(body, Vector3.up * Mathf.Clamp(worldY - body.feet.y, -3, 3), peers, true, out _);
        }

        internal static bool WorldClear(Body body)
        {
            Segment(body, out var lo, out var hi);
            int n = Physics.OverlapCapsuleNonAlloc(new Vector3(body.feet.x, lo + .04f, body.feet.z),
                new Vector3(body.feet.x, hi, body.feet.z), Mathf.Max(.01f, body.radius - .025f), overlaps,
                ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore);
            if (n == overlaps.Length) return false;
            for (int i = 0; i < n; i++)
            {
                var c = overlaps[i];
                if (c is CharacterController || c.GetComponentInParent<SidNPC>() || c.GetComponentInParent<SidWalker>()) continue;
                if (c.bounds.max.y <= body.feet.y + .08f) continue;
                return false;
            }
            return true;
        }

        public static Vector3 Free(Body body, IList<Body> peers)
        {
            if (!body.solid || Clear(body, peers)) return body.feet;
            var original = body.feet;
            for (int ring = 1; ring <= 16; ring++) for (int k = 0; k < 24; k++)
            {
                float a = (k + (int)(body.id % 24)) * Mathf.PI / 12;
                body.feet = original + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (ring * .15f);
                if (Clear(body, peers) && WorldClear(body)) return body.feet;
            }
            return original;
        }

        internal static IList<Body> Peers()
        {
            clientBodies.Clear();
            if (SidOnline.InSession)
            {
                foreach (var p in SidNetPlayer.All)
                    if (p && p.IsSpawned && !p.IsOwner && p.MotionReady)
                    {
                        var predicted = p.ContactBody;
                        // Cover the rendered, accepted and predicted positions. Using only
                        // a future point could jump the blocker across the local player.
                        for (int path = 0; path < 2; path++)
                        {
                            var from = path == 0 ? (p.Avatar ? p.Avatar.transform.position : p.transform.position) : p.AcceptedPosition;
                            var to = path == 0 ? p.AcceptedPosition : predicted.feet;
                            if ((from - to).sqrMagnitude > 9) from = to; // room/door warp, not a walking trail
                            int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(from, to) / .3f), 1, 12);
                            for (int k = 0; k <= steps; k++)
                            { var b = predicted; b.feet = Vector3.Lerp(from, to, (float)k / steps); clientBodies.Add(b); }
                        }
                    }
            }
            else if (SidNet.I && (SidNet.I.Connected || SidNet.I.IsHost)) SidNet.I.ContactBodies(clientBodies, true);
            return clientBodies;
        }
        internal static ulong LocalId => SidOnline.InSession && SidNetPlayer.Local ? SidNetPlayer.Local.OwnerClientId : SidNet.I ? SidNet.I.ContactId : ulong.MaxValue;
        internal static bool LocalSolid => SidPlayer.I && !SidPlayer.I.InVehicle && !SidPlayer.I.RidingIn
            && !(SidNetPlayer.Local && SidNetPlayer.Local.InSeat);
        internal static Vector3 Move(Vector3 from, Vector3 delta, out CollisionFlags flags)
        {
            return Resolve(Shape(LocalId, from, LocalSolid, SidPlayer.I && SidPlayer.I.IsSeated), delta, Peers(), true, out flags);
        }
        internal static bool ClearLocal(Vector3 feet) => Clear(Shape(LocalId, feet), Peers());

        /// <summary>A dedicated trigger capsule can be queried as a player's physical boundary without PhysX
        /// moving a local controller when a delayed network sample arrives. Sweeps above perform the blocking.</summary>
        internal static CapsuleCollider Proxy(Transform parent)
        {
            var go = new GameObject("Player contact capsule"); go.layer = 2; go.transform.SetParent(parent, false);
            var c = go.AddComponent<CapsuleCollider>(); c.isTrigger = true; c.enabled = false; return c;
        }
        internal static void UpdateProxy(CapsuleCollider proxy, Body body)
        {
            if (!proxy) return;
            proxy.enabled = body.solid;
            proxy.radius = body.radius; proxy.height = body.height; proxy.center = Vector3.up * body.center;
        }
    }
}
