using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The player's own little boat.  Hal the fisherman hands it over when a chat with him ends (Unlock): it is then
    /// moored in the water beside the wharf, once.  It stays wherever its owner leaves it while the game runs, and is moored at
    /// the wharf again whenever the game is started anew (a boat is never saved anywhere else).
    /// E near the boat, on the dock or swimming beside it, to get in; arrows / W A S D drive, Space brakes, E climbs out (onto the dock when there
    /// is one in reach, otherwise onto the deck).  The boat sails over all the water the swimmers use (the harbour's water
    /// mesh) and is stopped by land, docks, piles, other boats and cars; it slides along such things instead of sticking.
    /// Online (SidNetPlayerBoat / SidNetBoats): every player's boat is shown on every machine; the owner's machine drives
    /// it, the others glide after the pose it publishes, and the driver sits at the helm on every screen.</summary>
    [DisallowMultipleComponent]
    public sealed class SidPlayerBoat : MonoBehaviour
    {
        /// <summary>Our own boat (null until boat driving is unlocked and the game is running).</summary>
        public static SidPlayerBoat Mine;
        public static bool Unlocked => SidSave.State != null && SidSave.State.boatDriving;
        /// <summary>Something that may float.  Layers 2 (Ignore Raycast) and 4 (water surface) never count as solid.</summary>
        const int Mask = SidTraffic.WorldMask;

        public bool Remote { get; private set; }
        public bool IsDriven => driving;
        public float Speed => speed;
        /// <summary>Where the captain sits (made on first use).</summary>
        public Transform HelmSeat { get; private set; }

        public float maxSpeed = 9f, reverseSpeed = 3f, accel = 3.2f, brake = 7f, maxTurn = 62f;
        Vector3 half = new Vector3(1f, 0.5f, 2f), centre;      // hull half extents and its centre, in the boat's own frame
        Vector3 helm;
        float speed, steer, yaw, sea, bumpAt, idleLook, bobPhase, enteredAt = -10, exitedAt = -10, slideSide = 1;
        bool driving;
        SidInteractable door;
        // a friend's boat: the pose its owner's machine sends
        Vector3 followPos; Quaternion followRot = Quaternion.identity; bool followSet;
        static readonly Collider[] overlaps = new Collider[48];
        static readonly RaycastHit[] rays = new RaycastHit[24];
        /// <summary>Open water or not, per half-metre cell of the town (land, docks and the water mesh never move; refreshed now and then).</summary>
        static readonly Dictionary<long, bool> cells = new Dictionary<long, bool>();
        static float cellsStamp;
        static readonly Vector2[] samples = { Vector2.zero, new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(0, -1), new Vector2(0, 1), new Vector2(-1, 0), new Vector2(1, 0) };

        // ------------------------------------------------------------------ the unlock
        /// <summary>The fisherman's chat is over: boat driving is ours (once; chatting again changes nothing and never
        /// makes a second boat), saved right away.</summary>
        public static void Unlock()
        {
            var s = SidSave.State;
            if (s == null || s.boatDriving) return;
            s.boatDriving = true;
            SidHUD.I?.Toast("Boat Driving Unlocked!\nYour boat is moored beside the wharf. Go up to it, on foot or swimming, and " + SidPov.Text("click on it.", "press E."), SidUI.Gold, 6);
            SidAudio.Play(SidAudio.Done, 0.6f);
            if (SidGame.I && SidGame.I.Started) SidGame.I.SaveNow(false);
        }

        // ------------------------------------------------------------------ keeping exactly one boat per player
        sealed class Keeper : MonoBehaviour
        {
            float retry, crowd; int failures;
            void Update()
            {
                var game = SidGame.I; var s = SidSave.State;
                bool ready = game && game.Started && s != null && SidPlayer.I && SidWorld.I;
                if (Mine && (!ready || !s.boatDriving)) { Retire(); return; }      // title screen, or another save without a boat
                if (!ready || !s.boatDriving) { failures = 0; return; }
                if (Mine)
                {
                    // two players mooring at once, or leaving boats in one spot: the player with the higher id moves over
                    if (!Mine.driving && (crowd -= Time.unscaledDeltaTime) <= 0) { crowd = 1f; Mine.MakeRoom(); }
                    return;
                }
                if ((retry -= Time.unscaledDeltaTime) > 0) return;
                retry = failures >= 6 ? 6f : 2f;                      // every berth taken for now (a crowded wharf): keep trying, slowly
                if (Spawn()) failures = 0; else failures++;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindFirstObjectByType<Keeper>()) return;
            var go = new GameObject("Sidney boat keeper"); DontDestroyOnLoad(go); go.AddComponent<Keeper>();
        }

        static void Retire()
        {
            cells.Clear();
            if (!Mine) { Mine = null; return; }
            if (Mine.driving) Mine.Abandon();
            Destroy(Mine.gameObject); Mine = null;
        }

        /// <summary>Put our boat in the water, in the moorage beside the wharf: wherever it was left when the last game ended,
        /// a new game always finds it back at the dock.</summary>
        static bool Spawn()
        {
            var boat = Build("Your boat", false);
            if (!boat) return false;
            if (!boat.FindMoorage(out var at, out var yaw))
            {
                Debug.LogWarning("boat: no free water beside the wharf to moor the player's boat; " + boat.Why(new Vector3(12, 0, -9)) + "; hull half " + boat.half.ToString("0.0") + " centre " + boat.centre.ToString("0.0") + "; rejected " + boat.rejects);
                Destroy(boat.gameObject); return false;
            }
            SidOnline.Log("moorage chosen " + at.ToString("0.0") + "; ideal spot: " + boat.Why(new Vector3(12, 0, -9)) + "; rejected on the way " + boat.rejects);
            boat.Place(at, yaw);
            Mine = boat;
            foreach (var other in SidBoat.All) if (other) HullOf(other);                  // measure the town's boats now, not in the middle of a drive
            SidOnline.Log("player boat moored at " + at.ToString("0.0"));
            return true;
        }
        /// <summary>Friends' boats as their owners publish them (before our copy of them exists), nearest to <paramref name=p/> first.</summary>
        static IEnumerable<(ulong owner, Vector3 pos)> FriendBoats()
        {
            if (!SidOnline.InSession) yield break;
            foreach (var n in SidNetPlayer.All)
                if (n && n.IsSpawned && !n.IsOwner && n.HasBoat) yield return (n.OwnerClientId, n.BoatInfo.pos);
        }
        bool NearFriend(Vector3 p, float radius) { foreach (var f in FriendBoats()) { var d = f.pos - p; d.y = 0; if (d.sqrMagnitude < radius * radius) return true; } return false; }

        /// <summary>Online: if a friend's boat floats on top of ours and its owner has the lower id, moor somewhere else, so
        /// everyone's boat has its own berth.</summary>
        void MakeRoom()
        {
            if (!SidOnline.InSession || !SidOnline.Net) return;
            ulong me = SidOnline.Net.LocalClientId;
            float r = Mathf.Max(half.x, half.z) + 1f;
            foreach (var f in FriendBoats())
            {
                var d = f.pos - transform.position; d.y = 0;
                if (f.owner < me && d.sqrMagnitude < r * r && FindMoorage(out var at, out var heading)) { Place(at, heading); SidOnline.Log("player boat moved to its own berth at " + at.ToString("0.0")); return; }
            }
        }

        // ------------------------------------------------------------------ building the hull
        /// <summary>A friend's boat as this town shows it (SidNetBoats).</summary>
        public static SidPlayerBoat CreateCopy(string owner, Vector3 pos, Quaternion rot)
        {
            var b = Build(owner + "'s boat", true);
            if (!b) return null;
            b.Place(pos, rot.eulerAngles.y);
            b.followPos = pos; b.followRot = rot; b.followSet = true;
            return b;
        }

        static SidBoat PickSource()
        {
            var all = SidBoat.All.Where(b => b && !b.GetComponent<SidPlayerBoat>()).ToList();
            float Length(SidBoat b) { var r = b.GetComponentsInChildren<Renderer>(); if (r.Length == 0) return 0; var bb = r[0].bounds; foreach (var x in r) bb.Encapsulate(x.bounds); return Mathf.Max(bb.size.x, bb.size.z); }
            var small = all.Where(b => b.name.StartsWith("boat_small")).OrderBy(Length).FirstOrDefault();
            if (small) return small;
            return all.Where(b => Length(b) >= 3f && Length(b) <= 14f).OrderBy(Length).FirstOrDefault();
        }

        static SidPlayerBoat Build(string name, bool remote)
        {
            GameObject go;
            var src = PickSource();
            if (src)
            {
                go = Instantiate(src.gameObject);
                // the sea boat's loop and bobbing scripts must not move our copy
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) if (mb && !(mb is SidBoat)) DestroyImmediate(mb);
            }
            else
            {
                // no boat model in this town: a plain wooden hull so the feature still works
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.transform.localScale = new Vector3(1.8f, 0.7f, 4.2f);
                go.GetComponent<Renderer>().material.color = new Color(0.55f, 0.36f, 0.2f);
                go.AddComponent<SidBoat>();
            }
            go.name = name;
            go.SetActive(true);
            // a hull that moves every frame as a plain collider makes the physics rebuild its tree each time: a kinematic body is cheap
            var rb = go.GetComponent<Rigidbody>() ? go.GetComponent<Rigidbody>() : go.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.None; rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            var b = go.AddComponent<SidPlayerBoat>();
            b.Remote = remote;
            b.Measure();
            return b;
        }

        void Measure()
        {
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Physics.SyncTransforms();
            var rs = GetComponentsInChildren<Renderer>();
            Bounds bb = rs.Length > 0 ? rs[0].bounds : new Bounds(Vector3.up, new Vector3(1.8f, 1f, 4f));
            foreach (var r in rs) bb.Encapsulate(r.bounds);
            half = new Vector3(Mathf.Max(0.6f, bb.extents.x), Mathf.Max(0.4f, bb.extents.y), Mathf.Max(1.2f, bb.extents.z));
            centre = new Vector3(bb.center.x, 0, bb.center.z);
            sea = SidWorld.I ? SidWorld.I.seaY : -1.7f;
            // where the captain sits: aft of the middle, on whatever deck the hull has there
            helm = centre + new Vector3(0, bb.max.y, -half.z * 0.2f);
            var top = new Vector3(helm.x, bb.max.y + 2f, helm.z);
            float best = float.NegativeInfinity;
            int n = Physics.RaycastNonAlloc(top, Vector3.down, rays, bb.size.y + 4f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (rays[i].collider.transform.IsChildOf(transform) && rays[i].point.y > best) best = rays[i].point.y;
            if (!float.IsNegativeInfinity(best)) helm.y = best;
            HelmSeat = new GameObject("Helm seat").transform;
            HelmSeat.SetParent(transform, false); HelmSeat.localPosition = helm; HelmSeat.localRotation = Quaternion.identity;
            if (!Remote)
            {
                door = new GameObject("Boat helm").AddComponent<SidInteractable>();
                door.transform.SetParent(transform, false);
                door.transform.localPosition = centre + new Vector3(0, 0.8f, 0);
                door.kind = SidKind.Vehicle; door.id = "boat"; door.verb = "Drive"; door.label = "Your boat";
                door.radius = Mathf.Max(3.2f, half.z + 1.6f);
                door.available = () => !driving && SidSave.State != null && SidSave.State.boatDriving && SidPlayer.I && !SidPlayer.I.Aboard && !SidPlayer.I.InVehicle;
            }
        }

        void Place(Vector3 pos, float newYaw)
        {
            yaw = newYaw; speed = steer = 0;
            pos.y = sea + 0.1f;
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            Physics.SyncTransforms();
        }

        void OnDestroy() { if (Mine == this) Mine = null; }

        // ------------------------------------------------------------------ is this stretch of water free?
        /// <summary>Open water at <paramref name="p"/>: inside the town's bounds with no land, dock, pier or pile standing at or above
        /// the surface (the sea the swimmers use; there is no draught to run aground on).  Land and water never move, so the answer is remembered per half-metre
        /// cell; boats, people and cars are checked separately by Clear.</summary>
        bool Water(Vector3 p)
        {
            if (Time.unscaledTime > cellsStamp + 40f) { cells.Clear(); cellsStamp = Time.unscaledTime; }
            int ix = Mathf.RoundToInt(p.x * 2f), iz = Mathf.RoundToInt(p.z * 2f);
            long key = ix * 200003L + iz;
            if (cells.TryGetValue(key, out var open)) return open;
            Probes++;
            open = Probe(new Vector3(ix * 0.5f, 0, iz * 0.5f));
            cells[key] = open;
            return open;
        }

        bool Probe(Vector3 p)
        {
            var area = SidWorld.I ? SidWorld.I.NavigationArea : null;
            // inside the town's bounds, and nothing solid at the surface.  (The water mesh the swimmers use is not asked: a built
            // game may not carry its triangles, and then every berth beside the wharf looked like land.)
            if (area != null && !area.Contains(p, 0.8f)) return false;
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, sea + 6f, p.z), Vector3.down, rays, 6.03f, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (rays[i].point.y < sea - 0.03f) continue;                // below the surface: a boat floats over it
                var c = rays[i].collider;
                if (c is CharacterController || c.GetComponentInParent<SidBoat>() || Person(c)) continue;
                return false;
            }
            return true;
        }
        /// <summary>Why a point is, or is not, open water (for logs).</summary>
        string Why(Vector3 p)
        {
            var area = SidWorld.I ? SidWorld.I.NavigationArea : null;
            string r = "(" + p.x.ToString("0.0") + "," + p.z.ToString("0.0") + ") area " + (area == null ? "none" : "in " + area.Contains(p, 0.8f) + " water " + area.WaterAt(p));
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, sea + 6f, p.z), Vector3.down, rays, 6.03f, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) r += " | " + rays[i].collider.name + " y" + rays[i].point.y.ToString("0.00");
            return r;
        }
        static bool Person(Collider c) => c.GetComponentInParent<SidNetPlayer>() || c.GetComponentInParent<SidPlayer>() || c.GetComponentInParent<SidNPC>() || c.GetComponentInParent<SidWalker>();

        // ---- the town's other boats and sailing ships are solid: every part of them (hull, cabin, mast, sail) keeps us off
        /// <summary>Every mesh part of another boat as it floats now.  Colliders are not trusted for this: a boat's single mesh collider
        /// is a thin shell that moves with the swell, and the sails stand high above the waterline.</summary>
        sealed class Hull { public Renderer[] parts; public float reach; }
        static readonly Dictionary<SidBoat, Hull> hulls = new Dictionary<SidBoat, Hull>();
        static float hullsStamp;
        static readonly Vector3[] corners = new Vector3[8];
        static readonly Vector2[] poly = new Vector2[8], mine = new Vector2[4];

        static Hull HullOf(SidBoat b)
        {
            if (hulls.TryGetValue(b, out var h)) return h;
            var list = new List<Renderer>(); float reach = 0; var root = b.transform.position;
            foreach (var r in b.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                var bb = r.bounds; if (bb.size.x < 0.05f && bb.size.z < 0.05f) continue;
                list.Add(r);
                reach = Mathf.Max(reach, new Vector2(bb.center.x - root.x, bb.center.z - root.z).magnitude + bb.extents.magnitude);
            }
            return hulls[b] = new Hull { parts = list.ToArray(), reach = reach };
        }

        /// <summary>The hull's rectangle at this pose overlaps a part of another boat; <paramref name="push"/> is the shortest move
        /// (flat, x and z) that gets us out of the deepest one.</summary>
        bool HitsBoat(Vector3 pos, float heading, float hx, float hz, out Vector2 push)
        {
            push = Vector2.zero;
            if (SidBoat.All.Count == 0 || SidSave.Arg("-sidneyBoatNoFootprints") != null) return false;
            if (Time.unscaledTime > hullsStamp + 20f) { hullsStamp = Time.unscaledTime; var dead = new List<SidBoat>(); foreach (var k in hulls.Keys) if (!k) dead.Add(k); foreach (var k in dead) hulls.Remove(k); }
            var rot = Quaternion.Euler(0, heading, 0);
            var c = pos + rot * centre;
            var ax = new Vector2(Mathf.Cos(heading * Mathf.Deg2Rad), -Mathf.Sin(heading * Mathf.Deg2Rad));         // our right
            var az = new Vector2(Mathf.Sin(heading * Mathf.Deg2Rad), Mathf.Cos(heading * Mathf.Deg2Rad));          // our forward
            var c2 = new Vector2(c.x, c.z);
            mine[0] = c2 + ax * hx + az * hz; mine[1] = c2 - ax * hx + az * hz; mine[2] = c2 - ax * hx - az * hz; mine[3] = c2 + ax * hx - az * hz;
            float myReach = Mathf.Sqrt(hx * hx + hz * hz); bool hit = false;
            foreach (var b in SidBoat.All)
            {
                if (!b || b.transform == transform || b.transform.IsChildOf(transform)) continue;
                var bp = b.transform.position;
                if ((new Vector2(bp.x, bp.z) - c2).sqrMagnitude > 2500f) continue;                // no boat is 50 m across: far ones cost nothing
                var h = HullOf(b);
                if ((new Vector2(bp.x, bp.z) - c2).sqrMagnitude > (h.reach + myReach + 1f) * (h.reach + myReach + 1f)) continue;
                foreach (var r in h.parts)
                {
                    if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var wb = r.bounds; if (wb.min.y > sea + 7f || wb.max.y < sea - 0.3f) continue;
                    if (OverlapPart(r, c2, ax, az, out var p) && (!hit || p.sqrMagnitude > push.sqrMagnitude)) { push = p; hit = true; }
                }
            }
            return hit;
        }

        static bool OverlapPart(Renderer r, Vector2 c2, Vector2 ax, Vector2 az, out Vector2 push)
        {
            push = Vector2.zero;
            var lb = r.localBounds;
            var m = r.localToWorldMatrix; var e = lb.extents; int n = 0;
            for (int sx = -1; sx <= 1; sx += 2) for (int sy = -1; sy <= 1; sy += 2) for (int sz = -1; sz <= 1; sz += 2)
            { var w = m.MultiplyPoint3x4(lb.center + new Vector3(e.x * sx, e.y * sy, e.z * sz)); corners[n] = w; poly[n] = new Vector2(w.x, w.z); n++; }
            var pc = Vector2.zero; for (int i = 0; i < 8; i++) pc += poly[i]; pc /= 8f;
            var a1 = new Vector2(m.m00, m.m20); var a2 = new Vector2(m.m02, m.m22); var a3 = new Vector2(m.m01, m.m21);
            Vector2 d1 = a1.sqrMagnitude > 1e-6f ? a1.normalized : Vector2.right, d2 = a2.sqrMagnitude > 1e-6f ? a2.normalized : Vector2.up, d3 = a3.sqrMagnitude > 1e-6f ? a3.normalized : Vector2.right;
            float best = float.MaxValue; var bestAxis = Vector2.zero;
            if (!Depth(ax, ref best, ref bestAxis) || !Depth(az, ref best, ref bestAxis) || !Depth(d1, ref best, ref bestAxis) || !Depth(d2, ref best, ref bestAxis) || !Depth(d3, ref best, ref bestAxis)) return false;
            if (Vector2.Dot(c2 - pc, bestAxis) < 0) bestAxis = -bestAxis;               // away from the other boat's part
            push = bestAxis * best;
            return true;
        }

        /// <summary>How deep the two shapes overlap along this axis (false when they are apart); keeps the shallowest axis.</summary>
        static bool Depth(Vector2 axis, ref float best, ref Vector2 bestAxis)
        {
            float a0 = float.MaxValue, a1 = float.MinValue, b0 = float.MaxValue, b1 = float.MinValue;
            for (int i = 0; i < 4; i++) { float d = Vector2.Dot(mine[i], axis); if (d < a0) a0 = d; if (d > a1) a1 = d; }
            for (int i = 0; i < 8; i++) { float d = Vector2.Dot(poly[i], axis); if (d < b0) b0 = d; if (d > b1) b1 = d; }
            float depth = Mathf.Min(a1, b1) - Mathf.Max(a0, b0);
            if (depth <= 0) return false;
            if (depth < best) { best = depth; bestAxis = axis; }
            return true;
        }

        /// <summary>The hull at <paramref name="pos"/> facing <paramref name="heading"/> floats on open water and touches nothing
        /// solid.  <paramref name="margin"/> widens the hull (moorings keep a little room).</summary>
        bool Clear(Vector3 pos, float heading, float margin = 0, bool boats = true)
        {
            var rot = Quaternion.Euler(0, heading, 0);
            float hx = half.x + margin, hz = half.z + margin;
            for (int i = 0; i < samples.Length; i++)
                if (!Water(pos + rot * (centre + new Vector3(samples[i].x * hx, 0, samples[i].y * hz)))) return false;
            if (boats && HitsBoat(pos, heading, hx, hz, out _)) return false;
            var box = pos + rot * centre; box.y = sea + 0.9f;
            int n = Physics.OverlapBoxNonAlloc(box, new Vector3(hx, 0.6f, hz), overlaps, rot, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = overlaps[i];
                if (!c || c is CharacterController || c.transform.IsChildOf(transform) || Person(c)) continue;
                if (!boats && c.GetComponentInParent<SidBoat>()) continue;
                return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ moorage beside the wharf
        /// <summary>The nearest free water to the wharf that someone standing on the dock can step into: scan around the wharf,
        /// keep spots with a dock within a few metres, take the closest to the wharf's stand.</summary>
        string rejects = "";
        bool FindMoorage(out Vector3 at, out float heading)
        {
            at = default; heading = 90;
            int noWater = 0, friend = 0, noRoom = 0, noDock = 0;
            if (!SidCozyData.Load()) return false;
            var wharf = SidCozyData.Get("wharf");
            var anchor = wharf != null ? new Vector3(wharf.look.x, 0, wharf.look.z) : new Vector3(10, 0, 0);
            // nearest to the wharf first, and stop at the first berth that works: a long search would freeze the game for
            // seconds (and, online, drop the connection)
            var grid = new List<(float d, float x, float z)>();
            for (float x = anchor.x - 40; x <= anchor.x + 100; x += 2f)
                for (float z = anchor.z - 45; z <= anchor.z + 45; z += 2f)
                    grid.Add(((new Vector3(x, 0, z) - anchor).sqrMagnitude, x, z));
            grid.Sort((a, c) => a.d.CompareTo(c.d));
            float[] yaws = { 90, 0, 180, 270 };
            float room = Mathf.Max(half.x, half.z) * 2f + 2f;
            foreach (var g in grid)
            {
                var p = new Vector3(g.x, sea + 0.1f, g.z);
                if (!Water(p)) { noWater++; continue; }
                if (NearFriend(p, room)) { friend++; continue; }
                foreach (var h in yaws)
                {
                    if (!Clear(p, h, 0.8f)) { noRoom++; continue; }
                    if (!DockNear(p, h)) { noDock++; continue; }
                    at = p; heading = h;
                    rejects = "water " + noWater + ", friend " + friend + ", room " + noRoom + ", dock " + noDock;
                    return true;
                }
            }
            rejects = "water " + noWater + ", friend " + friend + ", room " + noRoom + ", dock " + noDock;
            return false;
        }

        /// <summary>Solid, walkable ground (a dock) within a few metres of the hull's side.</summary>
        bool DockNear(Vector3 pos, float heading)
        {
            float r = Mathf.Max(half.x, half.z);
            for (float reach = r + 1f; reach <= r + 3.5f; reach += 1.25f)
                for (int k = 0; k < 8; k++)
                {
                    float a = k * 45f * Mathf.Deg2Rad;
                    if (Landing(pos + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * reach, out _)) return true;
                }
            return false;
        }

        /// <summary>A spot at <paramref name="p"/> a person can stand on (dock, quay, beach): firm, above the water, with room.</summary>
        bool Landing(Vector3 p, out Vector3 spot)
        {
            spot = p;
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, sea + 4f, p.z), Vector3.down, rays, 9f, Mask, QueryTriggerInteraction.Ignore);
            float top = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                var c = rays[i].collider;
                if (c is CharacterController || c.GetComponentInParent<SidBoat>() || Person(c)) continue;
                if (rays[i].normal.y > 0.7f && rays[i].point.y > sea + 0.35f && rays[i].point.y > top) top = rays[i].point.y;
            }
            if (float.IsNegativeInfinity(top)) return false;
            var feet = new Vector3(p.x, top + 0.05f, p.z);
            if (Physics.CheckCapsule(feet + Vector3.up * 0.45f, feet + Vector3.up * 1.5f, 0.3f, Mask, QueryTriggerInteraction.Ignore)) return false;
            spot = feet; return true;
        }

        // ------------------------------------------------------------------ boarding and leaving
        /// <summary>How far <paramref name="p"/> is from the hull's edge (flat), 0 when it is over the hull.</summary>
        public float EdgeDistance(Vector3 p)
        {
            var l = transform.InverseTransformPoint(p) - centre;
            float dx = Mathf.Max(Mathf.Abs(l.x) - half.x, 0), dz = Mathf.Max(Mathf.Abs(l.z) - half.z, 0);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>The boat the player can climb into right now from the water (swimming beside it): ours, free, unlocked, in reach.</summary>
        public static SidPlayerBoat Boardable(SidPlayer pl)
        {
            var b = Mine;
            if (!b || b.Remote || b.driving || !Unlocked || !pl || pl.Aboard || pl.InVehicle || pl.RidingIn) return null;
            return b.EdgeDistance(pl.transform.position) <= 3f && Mathf.Abs(pl.transform.position.y - b.transform.position.y) < 4f ? b : null;
        }

        /// <summary>E at the helm.</summary>
        public void Use()
        {
            var pl = SidPlayer.I; var game = SidGame.I;
            if (Remote || driving || !pl || !game || game.Mode != SidGame.GameMode.Play) return;
            if (!Unlocked) { SidHUD.I?.Toast("Talk to Hal the fisherman at the wharf to unlock boat driving.", SidUI.Coral, 3); return; }
            if (pl.InVehicle || pl.Aboard || pl.RidingIn || pl.IsSeated || Time.frameCount <= SidVehicle.ExitFrame + 2 || Time.time < exitedAt + 0.3f) return;
            driving = true; enteredAt = Time.time; speed = steer = 0; idleLook = 0;
            pl.EnterBoat(this);
            if (door) door.enabled = false;
            if (SidCamera.I) { SidCamera.I.target = transform; SidCamera.I.distance = Mathf.Max(SidCamera.I.distance, 9f); SidCamera.I.yaw = yaw; SidCamera.I.pitch = 16; }
            SidAudio.Play("pop", 0.5f, true);
            SidHUD.I?.Toast("Arrows (or W A S D) to drive · Space brake · E to climb out", SidUI.Sea, 5);
        }

        void Leave()
        {
            if (!driving) return;
            if (Mathf.Abs(speed) > 1.5f) { SidHUD.I?.Toast("Slow down to get out", SidUI.Coral, 2); return; }
            Vector3 spot = default; bool dock = false;
            float r0 = Mathf.Max(half.x, half.z);
            for (float r = r0 + 1.2f; r <= r0 + 6f && !dock; r += 1.2f)
                for (int k = 0; k < 16 && !dock; k++)
                {
                    float a = k * 22.5f * Mathf.Deg2Rad;
                    dock = Landing(transform.position + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * r, out spot);
                }
            if (!dock) spot = HelmSeat.position + Vector3.up * 0.05f;          // no dock in reach: stand on the deck
            Disembark(spot);
            SidAudio.Play("pop", 0.4f, true);
        }

        void Disembark(Vector3 spot)
        {
            driving = false; speed = 0; steer = 0; exitedAt = Time.time; SidVehicle.ExitFrame = Time.frameCount;
            if (door) door.enabled = true;
            var pl = SidPlayer.I;
            if (pl) pl.ExitBoat(spot, transform.eulerAngles.y);
            if (SidCamera.I && pl) { SidCamera.I.target = pl.transform; SidCamera.I.distance = Mathf.Min(SidCamera.I.distance, 4.5f); SidCamera.I.Snap(); }
        }

        /// <summary>We're leaving the boat some other way (a teleport, "Unstuck me", the title screen): the caller puts the player somewhere.</summary>
        public void Abandon()
        {
            if (!driving) return;
            driving = false; speed = steer = 0; exitedAt = Time.time; SidVehicle.ExitFrame = Time.frameCount;
            if (door) door.enabled = true;
            var pl = SidPlayer.I;
            if (pl) pl.ExitBoat(pl.transform.position, pl.transform.eulerAngles.y);
            if (SidCamera.I && pl) SidCamera.I.target = pl.transform;
        }

        // ------------------------------------------------------------------ a friend's boat
        /// <summary>SidNetBoats, every frame: glide after the pose our friend's machine sends.</summary>
        public void Follow(Vector3 pos, Quaternion rot, float netSpeed, bool aboard)
        {
            followPos = pos; followRot = rot; followSet = true; speed = netSpeed; driving = aboard;
        }

        // ------------------------------------------------------------------ audit hooks
        float testThrottle, testSteer, testUntil;
        /// <summary>Automated tests: hold the throttle / rudder for a while.</summary>
        public void TestDrive(float throttle, float rudder, float seconds) { testThrottle = throttle; testSteer = rudder; testUntil = Time.time + seconds; }
        public void TestLeave() => Leave();
        public float Heading => yaw;
        /// <summary>The hull floats on open water and touches nothing solid right now.</summary>
        public bool OnOpenWater => Clear(transform.position, yaw);
        /// <summary>Whether a boat may float at this point (the water the swimmers use, free of land at the surface).</summary>
        public bool OpenAt(Vector3 p) => Water(p);
        /// <summary>Audits: put the boat here, at rest.</summary>
        public void TestPlace(Vector3 p, float heading) => Place(p, heading);
        /// <summary>Audits: how many points of the boat's rectangle (0.4 m apart) lie over the real geometry of another boat, seen from above.</summary>
        public int CoveredByOtherBoats()
        {
            int covered = 0; var rot = Quaternion.Euler(0, yaw, 0);
            for (float x = -half.x; x <= half.x + 0.01f; x += 0.4f)
                for (float z = -half.z; z <= half.z + 0.01f; z += 0.4f)
                {
                    var p = transform.position + rot * (centre + new Vector3(x, 0, z));
                    int n = Physics.RaycastNonAlloc(new Vector3(p.x, sea + 14f, p.z), Vector3.down, rays, 17f, ~0, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++)
                    {
                        var sb = rays[i].collider.GetComponentInParent<SidBoat>();
                        if (sb && sb.transform != transform && !sb.transform.IsChildOf(transform) && rays[i].point.y > sea - 0.3f) { covered++; break; }
                    }
                }
            return covered;
        }
        /// <summary>The whole hull fits at this point facing this way (audits flood-fill the sea with it).</summary>
        public bool FitsAt(Vector3 p, float heading) => Clear(p, heading);
        /// <summary>Per-frame cost of steering and bobbing, in milliseconds (audits watch it for hitches).</summary>
        public static float CostAvg => costFrames > 0 ? costTotal / costFrames : 0;
        public static float CostMax, LastMs; public static int Probes;
        static float costTotal; static int costFrames;
        public static void ResetCost() { costTotal = CostMax = 0; costFrames = 0; }
        /// <summary>A dock or quay is within a step or two of the hull.</summary>
        public bool DockInReach => DockNear(transform.position, yaw);
        /// <summary>Why the hull could not float at this pose (empty when it can): the thing that stops it.  For logs and audits.</summary>
        public string BlockerAt(Vector3 pos, float heading)
        {
            var rot = Quaternion.Euler(0, heading, 0);
            for (int i = 0; i < samples.Length; i++)
            {
                var why = WhyLand(pos + rot * (centre + new Vector3(samples[i].x * half.x, 0, samples[i].y * half.z)));
                if (why != null) return "land: " + why;
            }
            if (HitsBoat(pos, heading, half.x, half.z, out _)) return "touch: another boat (hull, cabin, mast or sail)";
            var box = pos + rot * centre; box.y = sea + 0.9f;
            int n = Physics.OverlapBoxNonAlloc(box, new Vector3(half.x, 0.6f, half.z), overlaps, rot, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = overlaps[i];
                if (!c || c is CharacterController || c.transform.IsChildOf(transform) || Person(c)) continue;
                return "touch: " + c.name + " (" + (c.transform.parent ? c.transform.parent.name : "-") + ")";
            }
            return "";
        }
        string WhyLand(Vector3 p)
        {
            var area = SidWorld.I ? SidWorld.I.NavigationArea : null;
            if (area != null && !area.Contains(p, 0.8f)) return "outside the town bounds";
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, sea + 6f, p.z), Vector3.down, rays, 6.03f, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (rays[i].point.y < sea - 0.03f) continue;
                var c = rays[i].collider;
                if (c is CharacterController || c.GetComponentInParent<SidBoat>() || Person(c)) continue;
                return c.name + " (" + (c.transform.parent ? c.transform.parent.name : "-") + ") at y" + rays[i].point.y.ToString("0.00");
            }
            return null;
        }
        /// <summary>Why the hull is not on open water right now (empty when it is): for logs and tests.</summary>
        public string Blocker()
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            for (int i = 0; i < samples.Length; i++)
            {
                var p = transform.position + rot * (centre + new Vector3(samples[i].x * half.x, 0, samples[i].y * half.z));
                if (!Water(p)) return "shallow or solid under the hull at " + p.ToString("F1");
            }
            var box = transform.position + rot * centre; box.y = sea + 0.9f;
            int n = Physics.OverlapBoxNonAlloc(box, new Vector3(half.x, 0.6f, half.z), overlaps, rot, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = overlaps[i];
                if (!c || c is CharacterController || c.transform.IsChildOf(transform) || Person(c)) continue;
                return "touching " + c.name + " (" + (c.transform.parent ? c.transform.parent.name : "-") + ")";
            }
            return "";
        }

        // ------------------------------------------------------------------ every frame
        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (Remote) { Glide(dt); return; }
            var game = SidGame.I;
            float throttle = 0, steerIn = 0; bool handbrake = false;
            if (driving && game && game.Mode == SidGame.GameMode.Play)
            {
                throttle = Input.GetAxisRaw("Vertical"); steerIn = Input.GetAxisRaw("Horizontal"); handbrake = Input.GetKey(KeyCode.Space);
                if ((Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.F) || SidPov.UsePulse) && Time.time > enteredAt + 0.25f) { Leave(); return; }
            }
            if (driving && Time.time < testUntil) { throttle = testThrottle; steerIn = testSteer; }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Sail(dt, throttle, steerIn, handbrake);
            Bob(dt);
            Shove();
            float ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000f / System.Diagnostics.Stopwatch.Frequency;
            costTotal += ms; costFrames++; LastMs = ms; if (ms > CostMax) CostMax = ms;
            if (driving)
            {
                var pl = SidPlayer.I;
                if (!pl || pl.Aboard != this) { driving = false; if (door) door.enabled = true; return; }     // the player left some other way
                pl.transform.SetPositionAndRotation(HelmSeat.position, transform.rotation);
                CameraFollow(dt);
            }
        }

        void Sail(float dt, float throttle, float steerIn, bool handbrake)
        {
            if (handbrake) speed = Mathf.MoveTowards(speed, 0, brake * 1.2f * dt);
            else if (throttle > 0.1f) speed = Mathf.MoveTowards(speed, maxSpeed * throttle, (speed < 0 ? brake : accel) * dt);
            else if (throttle < -0.1f) speed = Mathf.MoveTowards(speed, -reverseSpeed * -throttle, (speed > 0 ? brake : accel * 0.7f) * dt);
            else speed = Mathf.MoveTowards(speed, 0, (0.5f + Mathf.Abs(speed) * 0.28f) * dt);          // the water slows her gently
            steer = Mathf.MoveTowards(steer, steerIn, 3.2f * dt);
            if (Mathf.Abs(speed) < 0.02f && Mathf.Abs(throttle) < 0.1f) speed = 0;

            if (speed == 0 && Mathf.Abs(steer) < 0.01f) return;                // moored or idle: nothing to check
            // the rudder bites with way on: gentle turning when slow, a wide arc when fast
            float turn = steer * maxTurn * Mathf.Clamp01(0.25f + Mathf.Abs(speed) / 3.5f) * (speed < -0.1f ? -1f : 1f);
            float nextYaw = yaw + turn * dt;
            var pos = transform.position;
            var to = pos + Quaternion.Euler(0, nextYaw, 0) * Vector3.forward * speed * dt;
            // one look at where the hull is going this frame; only when that is blocked do we try the easier moves
            if (Clear(to, nextYaw)) { yaw = nextYaw; transform.position = to; return; }
            bool turned = Mathf.Abs(turn) > 0.01f && Clear(pos, nextYaw);          // swing off the obstacle without going on
            bool moved = Mathf.Abs(speed) > 0.01f && Clear(to, yaw);               // keep going straight, the rudder only brushes it
            if (!turned && !moved && !Clear(pos, yaw) && !HitsBoat(pos, yaw, half.x, half.z, out _)) { yaw = nextYaw; transform.position = to; return; }   // stuck inside land or a mooring (never inside a boat: that is Shove's business)
            if (turned) yaw = nextYaw;
            if (moved && !turned) transform.position = to;
            if (!moved && Mathf.Abs(speed) > 0.01f)
            {
                // something ahead: swing the course a little either way so the hull glides along it instead of stopping dead
                float side = steerIn != 0 ? Mathf.Sign(steerIn) : slideSide;
                float[] swing = { 22f, 45f, 70f };
                for (int k = 0; k < swing.Length && !moved; k++)
                    for (int s = 0; s < 2 && !moved; s++)
                    {
                        float a = swing[k] * (s == 0 ? side : -side);
                        var step = Quaternion.Euler(0, yaw + a, 0) * Vector3.forward * speed * dt * 0.85f;
                        if (Clear(pos + step, turned ? nextYaw : yaw)) { transform.position = pos + step; moved = true; slideSide = s == 0 ? side : -side; speed *= 1f - Mathf.Min(0.9f, 1.6f * dt); }
                    }
            }
            if (!moved)
            {
                // land, a dock or another boat dead ahead: ease to a stop (never onto the shore)
                if (Mathf.Abs(speed) > 2.2f && Time.time > bumpAt) { bumpAt = Time.time + 0.5f; SidAudio.PlayAt("car_bump", transform.position, 0.45f); }
                speed = Mathf.MoveTowards(speed, 0, (4f + Mathf.Abs(speed) * 3f) * dt);
            }
            if (!turned) steer = Mathf.MoveTowards(steer, 0, 6f * dt);
        }

        /// <summary>Another boat (a sailing ship on its loop, a friend's boat) has come into ours: it pushes us aside like a real hull,
        /// whether we are under way or moored.  It never pushes us onto land.</summary>
        void Shove()
        {
            var pos = transform.position;
            if (!HitsBoat(pos, yaw, half.x, half.z, out var push)) return;
            var step = new Vector3(push.x, 0, push.y); float m = step.magnitude;
            if (m < 1e-4f) return;
            var dir = step / m; float mag = Mathf.Min(0.5f, m) * 1.1f;
            // straight away from the other hull, or, when land is in that way, sliding along it
            foreach (float a in shoveAngles)
            {
                var to = pos + Quaternion.Euler(0, a, 0) * dir * (mag * (a == 0 ? 1f : 1.3f));
                if (!Clear(to, yaw, 0, false)) continue;
                transform.position = to; if (Mathf.Abs(speed) > 0.5f) speed *= 0.96f;
                return;
            }
        }
        static readonly float[] shoveAngles = { 0f, 50f, -50f, 100f, -100f };

        void Bob(float dt)
        {
            bobPhase += dt;
            var p = transform.position;
            p.y = Mathf.Lerp(p.y, sea + 0.1f + Mathf.Sin(bobPhase * 1.6f) * 0.05f, 1 - Mathf.Exp(-8f * dt));
            transform.SetPositionAndRotation(p, Quaternion.Euler(Mathf.Sin(bobPhase * 1.3f) * 0.9f - speed * 0.25f, yaw, Mathf.Sin(bobPhase * 1.1f + 1f) * 1.3f - steer * Mathf.Clamp01(speed / maxSpeed) * 4f));
        }

        void Glide(float dt)
        {
            if (!followSet) return;
            if ((transform.position - followPos).sqrMagnitude > 400) transform.SetPositionAndRotation(followPos, followRot);
            else
            {
                float k = 1 - Mathf.Exp(-14f * dt);
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, followPos, k), Quaternion.Slerp(transform.rotation, followRot, k));
            }
        }

        void CameraFollow(float dt)
        {
            var cam = SidCamera.I; if (!cam) return;
            if (Mathf.Abs(Input.GetAxis("Mouse X")) + Mathf.Abs(Input.GetAxis("Mouse Y")) > 0.05f) idleLook = 1.6f;
            idleLook -= dt;
            if (idleLook <= 0 && Mathf.Abs(speed) > 1f) cam.yaw = Mathf.LerpAngle(cam.yaw, yaw, 1 - Mathf.Exp(-1.8f * dt));
        }
    }
}
