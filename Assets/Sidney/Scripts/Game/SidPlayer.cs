using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Third-person walker: camera-relative movement, walk / jog, smooth turning,
    /// gravity, sitting on seats, interaction targeting, emotes and footsteps.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class SidPlayer : MonoBehaviour
    {
        public static SidPlayer I;
        public SidCharacter body;
        public SidCharacter[] heroes;           // the playable characters (one shown at a time)
        public float walkSpeed = 2.3f, jogSpeed = 5.2f, turnSpeed = 900f;
        public bool Indoors { get; private set; }
        /// <summary>Inside one of the closed rooms reached through a door (shops, lobbies): no weather, no swimming.</summary>
        public bool InInterior;
        float faceUntil; Vector3 faceAt;
        public SidInteractable Target { get; private set; }
        public SidInteractable SeatedOn { get; private set; }
        public bool GroundSitting { get; private set; }
        public bool IsSeated => GroundSitting || SeatedOn;
        Transform groundSeatPoint;
        /// <summary>Out of our depth in the sea: floating at the surface and swimming.</summary>
        public bool Swimming { get; private set; }
        public const float SwimDepth = 0.08f;      // how far the root sits below the water surface while swimming
        float strokeDist;
        CharacterController cc;
        Vector3 velocity; float vy, stepDist, speedNow, lastGrounded = -1; bool airborne;
        const float JumpSpeed = 5.6f;
        public bool frozen;
        const float AnimRate = 1.6f;

        void Awake()
        {
            I = this; cc = GetComponent<CharacterController>(); if (!body) body = GetComponentInChildren<SidCharacter>();
            Physics.IgnoreLayerCollision(gameObject.layer, 8);       // the shore walls (layer 8) only keep townsfolk and cars out of the sea
        }

        /// <summary>Show the chosen hero and drive animation through it.</summary>
        public void SetHero(int index)
        {
            if (heroes == null || heroes.Length == 0) return;
            if (IsSeated) Stand();
            body?.CancelAction();
            index = Mathf.Clamp(index, 0, heroes.Length - 1);
            for (int i = 0; i < heroes.Length; i++) if (heroes[i]) heroes[i].gameObject.SetActive(i == index);
            body = heroes[index];
            if (InVehicle || RidingIn) foreach (var r in body.GetComponentsInChildren<Renderer>()) r.enabled = false;
        }

        // ------------------------------------------------------------ taxi passenger
        public Transform RidingIn { get; private set; }
        public void Ride(Transform taxi)
        {
            if (IsSeated) Stand();
            body?.CancelAction();
            RidingIn = taxi; cc.enabled = false; velocity = Vector3.zero; vy = 0; speedNow = 0;
            if (body) { foreach (var r in body.GetComponentsInChildren<Renderer>()) r.enabled = false; body.Move(0); }
        }
        public void LeaveRide(Vector3 at, float yaw)
        {
            RidingIn = null;
            if (body) foreach (var r in body.GetComponentsInChildren<Renderer>()) r.enabled = true;
            transform.position = at; transform.rotation = Quaternion.Euler(0, yaw, 0);
            cc.enabled = true;
            if (SidCamera.I) { SidCamera.I.target = transform; SidCamera.I.Snap(); }
        }

        public void Teleport(Vector3 p, float yaw)
        {
            if (IsSeated) Stand();
            body?.CancelAction(); body?.Eat(false);
            if (InVehicle) { var v = InVehicle; SidVehicle.Driving = null; ExitVehicle(p, yaw); if (v.door) v.door.enabled = true; if (SidCamera.I) SidCamera.I.target = transform; }
            if (RidingIn) { RidingIn = null; if (body) foreach (var r in body.GetComponentsInChildren<Renderer>()) r.enabled = true; }
            cc.enabled = false; transform.position = p; transform.rotation = Quaternion.Euler(0, yaw, 0); cc.enabled = true;
            InInterior = false;
            SidRoom.LeaveCurrent();
            velocity = Vector3.zero; vy = 0; speedNow = 0; airborne = false;
            if (Swimming) SetSwimming(false);
            if (SidCamera.I) SidCamera.I.Snap();
        }

        public SidVehicle InVehicle { get; private set; }
        public void EnterVehicle(SidVehicle v)
        {
            if (IsSeated) Stand();
            body?.CancelAction();
            InVehicle = v; cc.enabled = false; velocity = Vector3.zero; vy = 0; speedNow = 0;
            if (body) foreach (var r in body.GetComponentsInChildren<Renderer>()) r.enabled = false;
            body?.Move(0);
        }
        public void ExitVehicle(Vector3 at, float yaw)
        {
            InVehicle = null;
            if (body) foreach (var r in body.GetComponentsInChildren<Renderer>()) r.enabled = true;
            if (body && SidSave.State != null) SidLooks.Apply(body, SidSave.State.look);   // only the chosen hairstyle
            transform.position = at; transform.rotation = Quaternion.Euler(0, yaw, 0);
            cc.enabled = true;
        }

        void Update()
        {
            var game = SidGame.I;
            if (InVehicle) { Target = null; Indoors = false; return; }
            if (RidingIn) { transform.SetPositionAndRotation(RidingIn.position, RidingIn.rotation); Target = null; Indoors = false; return; }
            bool control = game && game.Mode == SidGame.GameMode.Play && !frozen;
            Indoors = SidWorld.I && SidWorld.I.InHome(transform.position);
            if (IsSeated)
            {
                body?.Move(0);
                if (control && (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.G) || Input.GetKeyDown(KeyCode.X)
                    || Mathf.Abs(Input.GetAxisRaw("Vertical")) > 0.1f || Mathf.Abs(Input.GetAxisRaw("Horizontal")) > 0.1f || Input.GetKeyDown(KeyCode.Space))) Stand();
                if (control && Input.GetKeyDown(KeyCode.B)) SidPhone.Open("actions");
                Target = null;
                return;
            }
            Vector3 input = Vector3.zero;
            if (control)
            {
                input = new Vector3(Input.GetAxisRaw("Horizontal"), 0, Input.GetAxisRaw("Vertical"));
                if (input.sqrMagnitude > 1) input.Normalize();
                if (input.sqrMagnitude > 0.01f || Input.GetKeyDown(KeyCode.X) || Input.GetKeyDown(KeyCode.Space)) body?.CancelAction();
            }
            var cam = SidCamera.I ? SidCamera.I.transform : Camera.main ? Camera.main.transform : null;
            Vector3 fwd = cam ? Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized : Vector3.forward;
            if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 wish = fwd * input.z + right * input.x;
            bool run = SidSave.Settings.alwaysRun ^ (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
            float targetSpeed = wish.magnitude * (run && !Indoors ? jogSpeed : walkSpeed * (Indoors ? 0.85f : 1f));
            speedNow = Mathf.MoveTowards(speedNow, targetSpeed, (targetSpeed > speedNow ? 6f : 9f) * Time.deltaTime);
            if (wish.sqrMagnitude > 0.001f)
            {
                var q = Quaternion.LookRotation(wish.normalized, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, q, turnSpeed * Time.deltaTime);
            }
            else if (Time.time < faceUntil)
            {
                // turn to whoever we're waving at
                var to = Vector3.ProjectOnPlane(faceAt - transform.position, Vector3.up);
                if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 420 * Time.deltaTime);
            }
            // first person: the (hidden) body always faces where we look
            if (SidCamera.I && SidCamera.I.FirstPersonActive) transform.rotation = Quaternion.Euler(0, SidCamera.I.yaw, 0);
            // the sea: once the floor drops away below chest height we float and swim
            float sea = SidWorld.I ? SidWorld.I.seaY : -1.7f;
            bool deep = !InInterior && FloorBelow() < sea - 1.15f && transform.position.y < sea + 0.6f;
            if (deep != Swimming) SetSwimming(deep);
            if (Swimming) { Swim(wish, run, control, sea); return; }
            if (transform.position.y < -60f && game) { game.ResetToHome(); return; }      // fell out of the world somehow
            Vector3 move = transform.forward * speedNow;
            // gravity, then jumping (Space) with a little coyote time
            bool grounded = cc.isGrounded && vy <= 0.5f;
            if (grounded) lastGrounded = Time.time;
            vy = grounded ? -2f : vy - 18f * Time.deltaTime;
            if (control && Input.GetKeyDown(KeyCode.Space) && Time.time - lastGrounded < 0.15f && !airborne)
            {
                vy = JumpSpeed; airborne = true; lastGrounded = -1;
                body?.Jump(); SidAudio.Play("hop", 0.45f, true);
            }
            cc.Move((move + Vector3.up * vy) * Time.deltaTime);
            if (airborne && cc.isGrounded && vy <= 0) { airborne = false; SidAudio.Play("pop", 0.3f, true); }
            body?.SetGrounded(!airborne || (cc.isGrounded && vy <= 0));
            var hv = cc.velocity; hv.y = 0;
            // faster than the townsfolk: play the walk / jog cycles quicker so the feet keep up
            float v = Mathf.Min(hv.magnitude, speedNow + 0.2f);
            body?.Move(v / AnimRate);
            if (body && body.animator) body.animator.speed = Mathf.Lerp(1f, AnimRate, Mathf.Clamp01(v / 1.2f));
            // footsteps
            stepDist += hv.magnitude * Time.deltaTime;
            float stride = speedNow > 3.6f ? 1.7f : 0.95f;
            if (stepDist > stride && cc.isGrounded) { stepDist = 0; Footstep(); }
            // interaction target
            Target = FindTarget();
            var taxiDoor = SidTaxi.DoorNear(transform.position);      // anywhere near a waiting taxi, E hops in
            if (taxiDoor) Target = taxiDoor;
            // (the E that just got us out of the car must not count again here, or we'd hop straight back in)
            if (control && Target && Time.frameCount > SidVehicle.ExitFrame + 2 && (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.F))) game.Interact(Target);
            if (control)
            {
                if (Input.GetKeyDown(KeyCode.B)) SidPhone.Open("actions");
                if (Input.GetKeyDown(KeyCode.G)) SitOnGround();
                if (input.sqrMagnitude < 0.01f && !airborne)
                    for (int i = 1; i <= 8; i++) if (Input.GetKeyDown(KeyCode.Alpha0 + i)) PlayEmote(i);
            }
        }

        /// <summary>The same action slots are used by the keyboard and the phone's Actions panel.</summary>
        public void PlayEmote(int slot)
        {
            if (!body || slot < 1 || slot > 8 || Swimming || InVehicle || RidingIn || airborne || frozen) return;
            if (SidGame.I && SidGame.I.Mode != SidGame.GameMode.Play) return;
            if (IsSeated) Stand();
            speedNow = 0; body.Move(0); body.Eat(false);
            if (body.animator) body.animator.speed = 1;
            bool wasDancing = body.Dancing;
            body.CancelAction();
            switch (slot)
            {
                case 1: WaveHello(); break;
                case 2: body.Do(SidCharacter.Action.Clap); break;
                case 3: body.Dance(!wasDancing); break;
                case 4: body.Do(SidCharacter.Action.Point); break;
                case 5: body.Do(SidCharacter.Action.Cheer); break;
                case 6: body.Do(SidCharacter.Action.Bow); break;
                case 7: body.Do(SidCharacter.Action.Shrug); break;
                case 8: body.Do(SidCharacter.Action.Stretch); break;
            }
        }

        /// <summary>Rest on any dry, reasonably level floor with room for the outstretched legs.</summary>
        public bool SitOnGround()
        {
            if (GroundSitting) { Stand(); return true; }
            if (!body || Swimming || InVehicle || RidingIn || airborne || frozen || !cc.enabled) return false;
            if (SidGame.I && SidGame.I.Mode != SidGame.GameMode.Play) return false;
            if (!Physics.Raycast(transform.position + Vector3.up * 0.35f, Vector3.down, out var floor, 0.75f, GroundMask, QueryTriggerInteraction.Ignore)
                || floor.normal.y < 0.94f || (!InInterior && SidWorld.I && floor.point.y < SidWorld.I.seaY + 0.03f))
            {
                SidHUD.I?.Toast("Find a dry, level spot to sit.", SidUI.Sea, 3); return false;
            }
            var ahead = floor.point + transform.forward * 0.45f;
            if (!Physics.Raycast(ahead + Vector3.up * 0.35f, Vector3.down, out var front, 0.6f, GroundMask, QueryTriggerInteraction.Ignore)
                || Mathf.Abs(front.point.y - floor.point.y) > 0.1f
                || Physics.OverlapSphere(ahead + Vector3.up * 0.25f, 0.18f, GroundMask, QueryTriggerInteraction.Ignore).Any(c => c != cc && !c.transform.IsChildOf(transform)))
            {
                SidHUD.I?.Toast("A little more space in front is needed to sit here.", SidUI.Sea, 3); return false;
            }
            if (IsSeated) Stand();
            if (!groundSeatPoint)
            {
                groundSeatPoint = new GameObject("Player ground seat").transform;
                groundSeatPoint.SetParent(transform.parent, false);
            }
            groundSeatPoint.SetPositionAndRotation(floor.point, transform.rotation);
            cc.enabled = false; transform.position = floor.point;
            GroundSitting = true; Target = null; velocity = Vector3.zero; speedNow = 0; vy = 0;
            body.Move(0); body.animator.speed = 1; body.SitAt(groundSeatPoint, 0, true);
            SidHUD.I?.Toast("Take a moment. E, G, Space or move to stand.", SidUI.Sage, 3);
            return true;
        }

        /// <summary>Wave: turn towards the nearest neighbour in view, who turns and waves back.</summary>
        public void WaveHello()
        {
            body?.Do(SidCharacter.Action.Wave);
            Transform best = null; float bd = 10f * 10f; System.Action reply = null;
            var p = transform.position;
            foreach (var n in SidNPC.All)
            {
                if (!n || n.atHome || n.talking) continue;
                float d = (n.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = n.transform; var nn = n; reply = () => nn.WaveBack(transform); }
            }
            foreach (var w in SidWalker.All)
            {
                if (!w || !w.Visible) continue;
                float d = (w.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = w.transform; var ww = w; reply = () => ww.WaveBack(transform); }
            }
            if (!best) return;
            faceAt = best.position; faceUntil = Time.time + 0.9f;
            reply?.Invoke();
        }

        static readonly int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));
        /// <summary>Height of whatever we would stand on below us (the sea floor counts, the water doesn't).</summary>
        float FloorBelow()
        {
            if (Physics.Raycast(transform.position + Vector3.up * 1.0f, Vector3.down, out var hit, 80f, GroundMask, QueryTriggerInteraction.Ignore)) return hit.point.y;
            return -999f;
        }

        void SetSwimming(bool on)
        {
            Swimming = on;
            body?.Swim(on);
            if (on) { vy = 0; airborne = false; body?.SetGrounded(true); SidAudio.Play("splash", 0.55f, true); }
        }

        /// <summary>Gentle breaststroke: float at the surface with a little bob, camera-relative steering,
        /// and climb out wherever a ledge (sea wall, pier, slipway) is within reach.</summary>
        void Swim(Vector3 wish, bool run, bool control, float sea)
        {
            float dt = Time.deltaTime;
            float target = wish.magnitude * (run ? 2.9f : 1.9f);
            speedNow = Mathf.MoveTowards(speedNow, target, 3.5f * dt);
            if (wish.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(wish.normalized, Vector3.up), turnSpeed * 0.5f * dt);
            float floatY = sea - SwimDepth + Mathf.Sin(Time.time * 2.1f) * 0.05f;
            float up = Mathf.Clamp((floatY - transform.position.y) * 3.5f, -4f, 3f);
            var flags = cc.Move((transform.forward * speedNow + Vector3.up * up) * dt);
            body?.Move(speedNow);
            if (body && body.animator) body.animator.speed = 1;
            strokeDist += speedNow * dt;
            if (strokeDist > 1.6f) { strokeDist = 0; SidAudio.Play("splash", 0.12f, true); }
            Target = null;
            // reach a ledge while pushing toward it (or press Space / E): pull ourselves out
            bool push = (flags & CollisionFlags.Sides) != 0 && wish.sqrMagnitude > 0.1f;
            if (control && (push || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.E))) TryClimbOut(sea);
        }

        void TryClimbOut(float sea)
        {
            for (float reach = 0.6f; reach <= 1.4f; reach += 0.4f)
            {
                var probe = transform.position + transform.forward * reach;
                if (!Physics.Raycast(new Vector3(probe.x, sea + 2.8f, probe.z), Vector3.down, out var hit, 4f, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                if (hit.point.y < sea - 0.3f || hit.point.y > sea + 2.6f || hit.normal.y < 0.7f) continue;
                var c = hit.point + Vector3.up * (cc.height * 0.5f + 0.08f);
                if (Physics.CheckCapsule(c - Vector3.up * (cc.height * 0.5f - cc.radius), c + Vector3.up * (cc.height * 0.5f - cc.radius), cc.radius * 0.9f, GroundMask, QueryTriggerInteraction.Ignore)) continue;
                cc.enabled = false; transform.position = hit.point + Vector3.up * 0.05f; cc.enabled = true;
                SetSwimming(false); speedNow = 0; vy = 0;
                body?.Jump(); SidAudio.Play("hop", 0.45f, true);
                if (SidCamera.I) SidCamera.I.Snap();
                return;
            }
        }

        SidInteractable FindTarget()
        {
            SidInteractable best = null; float bestScore = 1e9f;
            var p = transform.position;
            foreach (var it in SidInteractable.All)
            {
                if (!it || !it.isActiveAndEnabled || it.occupied || !it.Available) continue;
                var d = it.transform.position - p; d.y *= 0.5f;
                float dist = d.magnitude;
                if (dist > it.radius) continue;
                float facing = Vector3.Dot(transform.forward, new Vector3(d.x, 0, d.z).normalized);
                if (dist > 0.8f && facing < -0.2f) continue;
                float score = dist - facing * 0.6f;
                if (score < bestScore) { bestScore = score; best = it; }
            }
            return best;
        }

        void Footstep()
        {
            string surf = "step_stone";
            if (Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out var hit, 1f))
            {
                var r = hit.collider.GetComponent<Renderer>();
                string n = hit.collider.name;
                string m = r && r.sharedMaterial ? r.sharedMaterial.name : "";
                if (Indoors || n.Contains("Home") || m.Contains("Wood") || m.Contains("Floor")) surf = "step_wood";
                else if (m.Contains("Grass") || m.Contains("Terrain") || n == "Lawn") surf = "step_grass";
                else if (m.Contains("Sand") || m.Contains("Gravel")) surf = "step_sand";
                else if (hit.collider is MeshCollider mc && mc.sharedMesh && SurfaceAt(mc, hit) is string sub) surf = sub;
            }
            if (transform.position.x > 8 && Mathf.Abs(transform.position.z) < 12) surf = "step_wood";   // the wharf
            SidAudio.Step(surf, speedNow > 3.6f ? 0.34f : 0.26f);
        }

        static Texture2D groundMap;
        /// <summary>The town ground is one big mesh: read the painted town map under our feet instead.</summary>
        static string SurfaceAt(MeshCollider mc, RaycastHit hit)
        {
            if (!groundMap) groundMap = Resources.Load<Texture2D>("sidney_map");
            if (!groundMap || !groundMap.isReadable) return null;
            var p = hit.point;
            float u = (p.x + 420f) / 640f, v = (p.z + 300f) / 560f;
            if (u < 0 || u > 1 || v < 0 || v > 1) return "step_grass";
            var c = groundMap.GetPixelBilinear(u, v);
            if (c.g > c.r + 0.04f && c.g > c.b + 0.06f) return "step_grass";
            if (c.r > 0.7f && c.g > 0.62f && c.b < c.g - 0.08f) return "step_sand";
            return "step_stone";
        }

        /// <summary>Automated tour hook: jump as if Space were pressed.</summary>
        public void TestJump() { vy = JumpSpeed; airborne = true; lastGrounded = -1; body?.Jump(); }

        public void SitOn(SidInteractable seat)
        {
            if (!seat || !seat.seat) return;
            if (IsSeated) Stand();
            SeatedOn = seat; seat.occupied = true;
            cc.enabled = false;
            transform.position = seat.seat.position - seat.seat.forward * 0.05f;
            transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(seat.seat.forward, Vector3.up), Vector3.up);
            if (body && body.animator) body.animator.speed = 1;
            velocity = Vector3.zero; speedNow = 0; vy = 0; airborne = false;
            body?.Move(0);
            if (body) body.SitAt(seat.seat, seat.seatTop);
        }
        public void Stand()
        {
            if (!IsSeated) return;
            body?.Sit(false);
            body?.Eat(false);
            if (SeatedOn)
            {
                var s = SeatedOn; SeatedOn = null; s.occupied = false;
                transform.position = s.seat.position + s.seat.forward * 0.55f;
            }
            GroundSitting = false; velocity = Vector3.zero; speedNow = 0; vy = 0;
            cc.enabled = true;
        }

        void OnDestroy() { if (groundSeatPoint) Destroy(groundSeatPoint.gameObject); if (I == this) I = null; }
    }
}
