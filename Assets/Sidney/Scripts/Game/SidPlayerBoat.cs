using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The player's own little boat.  Hal the fisherman hands it over when a chat with him ends (Unlock): it is then
    /// moored in the water beside the wharf, once, and stays wherever its owner last left it (saved with the game).
    /// E at the helm to get in, W / S throttle, A / D steer, Space brake, E to climb out (onto the dock when there is one
    /// in reach, otherwise onto the deck).  The hull is checked against the sea floor and against every solid thing around
    /// it each frame, so the boat only ever floats on open water: shallows, beaches, the wharf, the pier, piles, other
    /// boats and cars all stop it.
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
        float speed, steer, yaw, sea, bumpAt, idleLook, bobPhase, enteredAt = -10, exitedAt = -10;
        bool driving;
        SidInteractable door;
        // a friend's boat: the pose its owner's machine sends
        Vector3 followPos; Quaternion followRot = Quaternion.identity; bool followSet;
        static readonly Collider[] overlaps = new Collider[48];
        static readonly RaycastHit[] rays = new RaycastHit[24];
        static readonly Vector2[] samples = { Vector2.zero, new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(0, -1), new Vector2(0, 1), new Vector2(-1, 0), new Vector2(1, 0) };

        // ------------------------------------------------------------------ the unlock
        /// <summary>The fisherman's chat is over: boat driving is ours (once; chatting again changes nothing and never
        /// makes a second boat), saved right away.</summary>
        public static void Unlock()
        {
            var s = SidSave.State;
            if (s == null || s.boatDriving) return;
            s.boatDriving = true;
            SidHUD.I?.Toast("Boat Driving Unlocked!\nYour boat is moored beside the wharf. Walk up to it and press E.", SidUI.Gold, 6);
            SidAudio.Play("bell", 0.6f);
            if (SidGame.I && SidGame.I.Started) SidGame.I.SaveNow(false);
        }

        /// <summary>SidGame.SaveNow: remember where the boat is.</summary>
        public static void Remember()
        {
            var s = SidSave.State;
            if (s == null || !Mine || Mine.Remote) return;
            s.hasBoat = true; s.boatPos = Mine.transform.position; s.boatYaw = Mine.yaw;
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
                if (failures >= 6) return;
                if ((retry -= Time.unscaledDeltaTime) > 0) return;
                retry = 2f;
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
            if (!Mine) { Mine = null; return; }
            if (Mine.driving) Mine.Abandon();
            Destroy(Mine.gameObject); Mine = null;
        }

        /// <summary>Put our boat in the water: where it was left, otherwise in the moorage beside the wharf.</summary>
        static bool Spawn()
        {
            var s = SidSave.State;
            var boat = Build("Your boat", false);
            if (!boat) return false;
            Vector3 at; float yaw;
            if (s.hasBoat && boat.Clear(s.boatPos, s.boatYaw)) { at = s.boatPos; yaw = s.boatYaw; }
            else if (!boat.FindMoorage(out at, out yaw)) { Debug.LogWarning("boat: no free water beside the wharf to moor the player's boat"); Destroy(boat.gameObject); return false; }
            boat.Place(at, yaw);
            Mine = boat; boat.Remember1();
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
                if (f.owner < me && d.sqrMagnitude < r * r && FindMoorage(out var at, out var heading)) { Place(at, heading); Remember1(); SidOnline.Log("player boat moved to its own berth at " + at.ToString("0.0")); return; }
            }
        }

        void Remember1() { var s = SidSave.State; if (s != null) { s.hasBoat = true; s.boatPos = transform.position; s.boatYaw = yaw; } }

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
        /// <summary>Open water at <paramref name="p"/>: nothing solid stands at or just below the surface (beach, shallows, dock,
        /// pier deck above it).  Boats, people and cars are checked separately by Clear.</summary>
        bool Water(Vector3 p)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, sea + 7f, p.z), Vector3.down, rays, 14f, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = rays[i].collider;
                if (c is CharacterController || c.GetComponentInParent<SidBoat>() || Person(c)) continue;
                if (rays[i].point.y > sea - 0.9f) return false;          // floor within a boat's draught, or something over the water
            }
            return true;
        }
        static bool Person(Collider c) => c.GetComponentInParent<SidNetPlayer>() || c.GetComponentInParent<SidPlayer>() || c.GetComponentInParent<SidNPC>() || c.GetComponentInParent<SidWalker>();

        /// <summary>The hull at <paramref name="pos"/> facing <paramref name="heading"/> floats on open water and touches nothing
        /// solid.  <paramref name="margin"/> widens the hull (moorings keep a little room).</summary>
        bool Clear(Vector3 pos, float heading, float margin = 0)
        {
            var rot = Quaternion.Euler(0, heading, 0);
            float hx = half.x + margin, hz = half.z + margin;
            for (int i = 0; i < samples.Length; i++)
                if (!Water(pos + rot * (centre + new Vector3(samples[i].x * hx, 0, samples[i].y * hz)))) return false;
            var box = pos + rot * centre; box.y = sea + 0.9f;
            int n = Physics.OverlapBoxNonAlloc(box, new Vector3(hx, 0.6f, hz), overlaps, rot, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = overlaps[i];
                if (!c || c is CharacterController || c.transform.IsChildOf(transform) || Person(c)) continue;
                return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ moorage beside the wharf
        /// <summary>The nearest free water to the wharf that someone standing on the dock can step into: scan around the wharf,
        /// keep spots with a dock within a few metres, take the closest to the wharf's stand.</summary>
        bool FindMoorage(out Vector3 at, out float heading)
        {
            at = default; heading = 90;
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
                if (!Water(p) || NearFriend(p, room)) continue;
                foreach (var h in yaws)
                {
                    if (!Clear(p, h, 0.8f) || !DockNear(p, h)) continue;
                    at = p; heading = h;
                    return true;
                }
            }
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
            SidHUD.I?.Toast("W / S throttle · A / D steer · Space brake · E to climb out", SidUI.Sea, 5);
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
            if (!Remote) Remember1();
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
            Remember1();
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
        /// <summary>A dock or quay is within a step or two of the hull.</summary>
        public bool DockInReach => DockNear(transform.position, yaw);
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
                if ((Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.F)) && Time.time > enteredAt + 0.25f) { Leave(); return; }
            }
            if (driving && Time.time < testUntil) { throttle = testThrottle; steerIn = testSteer; }
            Sail(dt, throttle, steerIn, handbrake);
            Bob(dt);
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
            bool nowClear = Clear(transform.position, yaw);
            // the rudder bites with way on: gentle turning when slow, a wide arc when fast
            float turn = steer * maxTurn * Mathf.Clamp01(0.25f + Mathf.Abs(speed) / 3.5f) * (speed < -0.1f ? -1f : 1f);
            if (Mathf.Abs(turn) > 0.01f)
            {
                float next = yaw + turn * dt;
                if (!nowClear || Clear(transform.position, next)) yaw = next; else steer = 0;
            }
            if (Mathf.Abs(speed) > 0.01f)
            {
                var forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                var to = transform.position + forward * speed * dt;
                if (!nowClear || Clear(to, yaw)) transform.position = to;
                else
                {
                    // land, a dock or another boat dead ahead: bump and stop (never onto the shore)
                    if (Mathf.Abs(speed) > 2.2f && Time.time > bumpAt) { bumpAt = Time.time + 0.4f; SidAudio.PlayAt("car_bump", transform.position, 0.45f); }
                    speed = Mathf.Abs(speed) > 2.5f ? -speed * 0.2f : 0;
                }
            }
        }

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
