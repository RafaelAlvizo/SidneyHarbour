using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Point and click walking (SidPov.Click).  SidPlayer owns one and asks it two things every frame:
    /// <see cref="Pointer"/> reads the mouse (what is under it, a click, the button held down) and <see cref="Tick"/>
    /// says which way to walk right now and whether to jog.  The steps themselves stay SidPlayer's: the same
    /// character controller, speeds, swimming, collisions and online checks as walking with the keys.
    ///
    ///  - A click on the ground walks there; a ring on the ground shows where.  SidClickPath finds the way round
    ///    whatever stands between.
    ///  - A click on a person or a thing (what the pointer would use is named beside it) walks up and uses it.
    ///  - Holding the button down keeps walking after the pointer, like leading someone by the hand.
    ///  - A double click hurries.  Longer trips are jogged by themselves, short ones walked.
    /// The walk eases in and out and rounds its corners, so it is calm to watch.</summary>
    public sealed class SidClickMove
    {
        const float MaxRay = 400f, PickRange = 45f, HoldDelay = 0.28f, Arrive = 0.14f, Braking = 4.5f, TurnRate = 7f;
        readonly SidPlayer pl; readonly CharacterController cc;
        readonly List<Vector3> path = new List<Vector3>();
        /// <summary>Checks: the corners still ahead of this walk.</summary>
        internal IEnumerable<Vector3> PathAhead => System.Linq.Enumerable.Skip(path, index);
        int index, replans;
        Vector3 goal, plannedFor, moveDir;
        SidInteractable use;
        bool active, hurry, far, held, steering, goalWater, wasSwimming;
        float pressedAt, lastClickAt = -9, steerAt, replanAt, lookAt, stall, climbAt;

        public SidClickMove(SidPlayer player, CharacterController controller) { pl = player; cc = controller; }

        /// <summary>On the way somewhere.</summary>
        public bool Active => active;
        public Vector3 Goal => goal;
        /// <summary>What a click would use right now (the HUD names it beside the pointer); null over open ground.</summary>
        public SidInteractable Hover { get; private set; }
        /// <summary>What we are walking up to, to use it.</summary>
        public SidInteractable Using => use;
        /// <summary>The button is held down and the walk follows the pointer.</summary>
        public bool Steering => steering;
        /// <summary>Where the walk goes through from here (tests).</summary>
        public IReadOnlyList<Vector3> Path => path;
        /// <summary>How many times the player has asked to go somewhere: it changes on the frame of every click (and as
        /// the walk follows a held pointer), so the camera can turn with the walk from that very frame.</summary>
        public int Orders { get; private set; }

        /// <summary>Where the walk is heading: the spot <paramref name="reach"/> metres on along its way from here (round
        /// the corners it will take), or its end when that is nearer.  False when no walk is on, or it is all but over
        /// (a step or two is not somewhere to look towards).</summary>
        public bool Ahead(float reach, out Vector3 point)
        {
            point = goal;
            if (!active) return false;
            var from = pl.transform.position; var end = path.Count > 0 ? path[path.Count - 1] : goal;
            if (Flat(end - from).sqrMagnitude < 1.4f * 1.4f) return false;
            float left = reach;
            for (int i = Mathf.Clamp(index, 0, path.Count); i < path.Count; i++)
            {
                var leg = Flat(path[i] - from); float length = leg.magnitude;
                if (length >= left) { point = from + leg / length * left; return true; }
                left -= length; from = path[i];
            }
            point = end;
            return true;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        static bool Usable(SidInteractable it) => it && it.isActiveAndEnabled && !it.occupied && it.Available;

        // ------------------------------------------------------------ the pointer
        /// <summary>Read the mouse.  True on the frame the player asks to go somewhere (a seated player stands up for it).</summary>
        public bool Pointer(bool control)
        {
            Hover = null;
            if (!control) { held = steering = false; return false; }
            var cam = SidCamera.I && SidCamera.I.cam ? SidCamera.I.cam : Camera.main;
            if (!cam) return false;
            // (the automated checks point and click through TestPointer / TestPress instead of the mouse)
            bool testing = TestPointer.HasValue;
            Vector2 mouse = testing ? TestPointer.Value : (Vector2)Input.mousePosition;
            bool pressed = testing ? TestPress : Input.GetMouseButtonDown(0), down = testing ? TestHold : Input.GetMouseButton(0);
            TestPress = false;
            // over a button, or dragging the view round with the other button: not a click on the world
            bool busy = !testing && (SidPov.PointerOverUI || Input.GetMouseButton(1) || Input.GetMouseButton(2));
            var ray = cam.ScreenPointToRay(mouse);
            if (pressed && !busy && SidTutorial.WorldPress(ray)) { held = steering = false; return true; }
            // a location's fixed view looks in from outside the room: the ray starts where it enters the room (past the
            // hidden front wall and ceiling); off the room it is on nothing, or on the entrance planks (the way out)
            SidInteractable direct = null;
            bool inRoom = SidLocationView.ClipRay(ref ray, out direct);
            bool ground = false, water = false; Vector3 point = default, normal = Vector3.up; float distance = MaxRay;
            if (!busy && inRoom)
            {
                ground = Ground(ray, out point, out normal, out water, out distance);
                if (!steering) Hover = Proxy(ray, distance, out bool taken) ?? (taken ? null : PickUse(ray, distance));
            }
            else if (!busy && !steering && Usable(direct)) Hover = direct;
            if (pressed && !busy)
            {
                bool twice = Time.unscaledTime - lastClickAt < 0.35f;
                lastClickAt = Time.unscaledTime;
                if (Hover) { held = false; GoUse(Hover); return true; }
                if (!ground) return false;
                held = true; steering = false; pressedAt = Time.unscaledTime;
                GoTo(point, water, twice, normal);
                return true;
            }
            if (held)
            {
                if (!down) held = steering = false;
                else if (!busy && ground && Time.unscaledTime - pressedAt > HoldDelay)
                {
                    // the button stays down: keep walking after the pointer
                    steering = true;
                    if (Time.unscaledTime > steerAt && (point - goal).sqrMagnitude > 0.09f)
                    {
                        bool keep = hurry;
                        GoTo(point, water, keep, normal, false);
                        // (a way round something is worked out less often than a straight line is checked)
                        steerAt = Time.unscaledTime + (path.Count > 1 ? 0.4f : 0.12f);
                    }
                    SidClickMarker.Show(point, normal, false, false);
                }
            }
            return false;
        }

        /// <summary>Automated checks (SidClickMoveAudit): the pointer's place on the screen instead of the mouse's, a
        /// click there on the next frame, and the button kept down.</summary>
        public Vector2? TestPointer; public bool TestPress, TestHold;

        /// <summary>What the pointer is on: the ground (or the floor at the foot of a wall), or the sea.</summary>
        bool Ground(Ray ray, out Vector3 point, out Vector3 normal, out bool water, out float distance)
        {
            point = default; normal = Vector3.up; water = false; distance = MaxRay;
            Vector3 origin = ray.origin; float left = MaxRay, gone = 0; bool found = false; RaycastHit hit = default;
            for (int k = 0; k < 8 && left > 0.1f; k++)
            {
                if (!Physics.Raycast(origin, ray.direction, out var h, left, SidClickPath.Mask, QueryTriggerInteraction.Ignore)) break;
                if (h.collider.transform.IsChildOf(pl.transform) || SidClickPath.Person(h.collider) || (h.normal.y < 0.55f && Slim(h.collider)))
                {
                    // ourselves, somebody standing there, or the side of something slim (a lamp post, a sign's pole, a tree
                    // trunk, the post of a flower arch): the pointer is on the ground behind it
                    float step = h.distance + 0.05f; origin += ray.direction * step; left -= step; gone += step;
                    continue;
                }
                hit = h; found = true; distance = gone + h.distance;
                break;
            }
            bool outdoors = !pl.InInterior && !pl.Indoors;
            var area = outdoors && SidWorld.I ? SidWorld.I.NavigationArea : null;
            float sea = SidWorld.I ? SidWorld.I.seaY : -1.7f;
            // the sea: the pointer is on the water, not on the sea bed under it
            if (area != null && ray.direction.y < -0.01f && (!found || hit.point.y < sea - 0.05f))
            {
                float t = (sea - ray.origin.y) / ray.direction.y;
                if (t > 0 && t < MaxRay)
                {
                    var p = ray.origin + ray.direction * t;
                    if (area.WaterAt(p) && area.Contains(p, 1f)) { point = p; water = true; distance = t; return true; }
                }
            }
            if (!found) return false;
            point = hit.point; normal = hit.normal;
            if (hit.normal.y < 0.55f)
            {
                // a wall, a shop front, a fence: the ground at its foot, on the side the pointer is on
                var outward = Flat(hit.normal);
                outward = outward.sqrMagnitude > 0.001f ? outward.normalized : -Flat(ray.direction).normalized;
                var probe = hit.point + outward * 0.5f;
                if (Physics.Raycast(probe + Vector3.up * 0.2f, Vector3.down, out var foot, 40f, SidClickPath.Mask, QueryTriggerInteraction.Ignore) && foot.normal.y >= 0.55f)
                { point = foot.point; normal = foot.normal; }
                else { point = new Vector3(probe.x, pl.transform.position.y, probe.z); normal = Vector3.up; }
            }
            return true;
        }

        /// <summary>Too slim to be what a click on the ground was aimed at (less than a pace across both ways).</summary>
        static bool Slim(Collider c) { var s = c.bounds.size; return s.x < 0.9f && s.z < 0.9f; }

        static readonly RaycastHit[] proxyHits = new RaycastHit[16];
        /// <summary>A thing that is clickable itself (SidClickProxy: an arcade cabinet, its stool) under the pointer,
        /// in front of anything else.  <paramref name="taken"/>: the pointer is on one that can't be used just now
        /// (somebody is on it), so nothing near it is picked instead.</summary>
        SidInteractable Proxy(Ray ray, float groundDistance, out bool taken)
        {
            taken = false;
            int n = Physics.RaycastNonAlloc(ray, proxyHits, Mathf.Min(MaxRay, groundDistance + 0.6f), SidClickPath.Mask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; SidClickProxy found = null;
            for (int i = 0; i < n; i++)
            {
                var h = proxyHits[i];
                if (h.distance >= best || h.collider.transform.IsChildOf(pl.transform) || SidClickPath.Person(h.collider)) continue;
                best = h.distance; found = h.collider.GetComponentInParent<SidClickProxy>();
            }
            if (!found || !found.use) return null;
            if (Usable(found.use)) return found.use;
            taken = true;
            return null;
        }

        /// <summary>Click areas a place draws round its own things (Morning Tide's fixed view: the register, the pastry
        /// case, the menu board): a click inside one walks up to that thing and uses it, wherever its prompt stands.</summary>
        public interface IClickAreas
        {
            /// <summary>What the pointer's ray is on, or null when it is on none of the place's things.</summary>
            SidInteractable Pick(Ray ray);
            /// <summary>This thing is clicked only through its area (never by pointing near its prompt).</summary>
            bool Owns(SidInteractable it);
        }
        /// <summary>The click areas in force (null nearly everywhere: the place sets them while its view is on).</summary>
        public static IClickAreas Areas;

        // Visible geometry wins. Reach is for walking up and using an object, never its pointer hitbox.
        internal SidInteractable PickUse(Ray ray, float groundDistance)
        {
            // a place whose things are clicked on themselves (Morning Tide's fixed view) answers first
            var areas = Areas;
            if (areas != null) { var exact = areas.Pick(ray); if (Usable(exact)) return exact; }
            var view = SidLocationView.Active;
            // The fixed rooms use exit planks and station markers or proxies. Leave the surrounding floor walkable.
            bool UsesExplicitTarget(SidInteractable it) => SidLocationOptions.PinOnly(it) ||
                (view && (it.kind == SidKind.Door || view.HasMarker(it))) || (areas != null && areas.Owns(it));

            float limit = Mathf.Min(MaxRay, groundDistance + .08f);
            // The library puts its hidden ceiling and front wall on Ignore Raycast while its view is active.
            int layers = areas is SidLibraryView ? Physics.DefaultRaycastLayers : Physics.AllLayers;
            int count = Physics.RaycastNonAlloc(ray, pointerHits, limit, layers, QueryTriggerInteraction.Ignore);
            Transform front = null;
            for (int i = 0; i < count; i++)
            {
                var hit = pointerHits[i];
                if (hit.distance > limit || hit.transform.IsChildOf(pl.transform)) continue;
                limit = hit.distance;
                front = hit.transform;
            }
            if (front && (ray.GetPoint(limit) - pl.transform.position).sqrMagnitude <= PickRange * PickRange)
            {
                var direct = front.GetComponentInParent<SidInteractable>();
                if (Usable(direct) && !UsesExplicitTarget(direct)) return direct;
                var talk = front.GetComponentInParent<SidNPC>()?.talkPoint;
                if (Usable(talk) && !UsesExplicitTarget(talk)) return talk;
                var town = front.GetComponentInParent<SidTownCar>();
                var car = front.GetComponentInParent<SidVehicle>();
                if (car || town)
                {
                    var door = town ? town.Door : car.door;
                    if (car && Usable(car.PassengerDoor) && (!Usable(door) ||
                        (ray.GetPoint(limit) - car.PassengerDoor.transform.position).sqrMagnitude <
                        (ray.GetPoint(limit) - door.transform.position).sqrMagnitude)) door = car.PassengerDoor;
                    if (door == null || !UsesExplicitTarget(door)) return Usable(door) ? door : null;
                }
            }

            SidInteractable best = null;
            float bestDistance = float.MaxValue;
            foreach (var it in SidInteractable.All)
            {
                if (!Usable(it) || UsesExplicitTarget(it)) continue;
                var p = it.transform.position;
                if ((p - pl.transform.position).sqrMagnitude > PickRange * PickRange || SidRoomView.Hidden(p)) continue;
                if (front && it.pointerModel && front.IsChildOf(it.pointerModel)) return it;
                if (it.kind == SidKind.Vehicle && !it.GetComponentInParent<SidPlayerBoat>()) continue;
                // Some authored prompts have no collider. Limit their target to the object or badge itself.
                float radius = it.kind == SidKind.Mailbox ? .18f : it.kind == SidKind.Door ? .34f : .26f;
                float low = it.kind == SidKind.Npc ? .58f : .18f;
                float high = it.kind == SidKind.Door ? .65f : .16f;
                float d = RayToSegment(ray, p - Vector3.up * low, p + Vector3.up * high, out float along);
                if (along < .1f || along > limit + radius || d > radius || along >= bestDistance) continue;
                best = it; bestDistance = along;
            }
            return best;
        }
        readonly RaycastHit[] pointerHits = new RaycastHit[32];

        /// <summary>How close a ray passes to the segment a-b, and how far along the ray that is.</summary>
        static float RayToSegment(Ray ray, Vector3 a, Vector3 b, out float along)
        {
            Vector3 u = ray.direction, v = b - a, w = ray.origin - a;
            float uv = Vector3.Dot(u, v), vv = Vector3.Dot(v, v), uw = Vector3.Dot(u, w), vw = Vector3.Dot(v, w);
            float den = vv - uv * uv;
            float s = den > 1e-5f ? Mathf.Clamp01((vw - uv * uw) / den) : 0;
            var q = a + v * s;
            along = Mathf.Max(0, Vector3.Dot(q - ray.origin, u));
            return Vector3.Distance(ray.origin + u * along, q);
        }

        // ------------------------------------------------------------ setting off
        /// <summary>Walk to a spot on the ground (or swim to one in the sea).</summary>
        /// <param name="pavement">Keep to the pavements and crossings all the way (Summer's tour, along its arrows).</param>
        public void GoTo(Vector3 point, bool water = false, bool hurried = false, Vector3? normal = null, bool mark = true, bool pavement = false)
        {
            use = null; goal = point; goalWater = water; hurry = hurried; onPavement = pavement;
            Begin();
            if (mark) SidClickMarker.Show(point, normal ?? Vector3.up, false, true);
        }

        /// <summary>Walk up to a person or thing and use it on arriving (at once when it is already within reach).</summary>
        public void GoUse(SidInteractable it)
        {
            if (!Usable(it)) return;
            if (it.kind == SidKind.Vehicle) it.GetComponentInParent<SidTownCar>()?.AwaitPickup(pl.transform.position);
            use = it; goal = it.transform.position; goalWater = false; hurry = false; onPavement = false;
            Begin();
            SidClickMarker.Show(Foot(goal), Vector3.up, true, true);
        }

        /// <summary>The ground under a thing's prompt (prompts are often placed at waist height): where its ring lies.</summary>
        static Vector3 Foot(Vector3 at) =>
            Physics.Raycast(at + Vector3.up * 0.3f, Vector3.down, out var hit, 4f, SidClickPath.Mask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.5f ? hit.point : at;

        Vector3 lastAt; bool tracked, onPavement;
        void Begin()
        {
            if (!active) { tracked = false; moveDir = Vector3.zero; }
            active = true; stall = 0; replans = 0; far = false;
            Orders++;
            Plan(false);
        }

        /// <summary>Plan again from where the player stands now (after standing up from a seat, say).</summary>
        public void Replan() { if (active) Plan(false); }

        void Plan(bool strict)
        {
            SidClickPath.Plan(pl.transform.position, goal, Body(strict), path);
            index = 0; plannedFor = goal; wasSwimming = pl.Swimming; lookAt = Time.time + 0.2f;
        }

        SidClickPath.Body Body(bool strict = false)
        {
            var t = cc.transform; var s = t.lossyScale;
            bool interior = pl.Indoors || pl.InInterior;
            float step = pl.Navigation.OutdoorStep;
            return new SidClickPath.Body
            {
                root = t, self = cc, layer = cc.gameObject.layer,
                radius = cc.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)), height = cc.height * Mathf.Abs(s.y),
                // furniture edges are not stairs (SidPlayerNavigation.Move): indoors only rugs are stepped over
                step = strict ? 0.1f : interior ? Mathf.Min(step, 0.12f) : step,
                outdoors = !interior && SidWorld.I, sea = SidWorld.I ? SidWorld.I.seaY : -1.7f,
                wet = pl.Swimming || goalWater, strict = strict, hop = HopOver, pavement = onPavement && !interior,
            };
        }

        /// <summary>Something low that a walk goes straight over with a little hop instead of round (the log in the
        /// tutorial's hedge, which has no way round).  Nothing in town is hopped: null there.</summary>
        public Collider HopOver;
        bool hopNow; float hopAt;
        /// <summary>The walk has reached the thing to hop over: jump now (once).</summary>
        public bool JumpNow() { bool j = hopNow; hopNow = false; return j; }

        /// <summary>Stop walking (the keys took over, a window opened, the player sat down or was moved).</summary>
        public void Stop()
        {
            if (!active && !held) return;
            active = held = steering = false; use = arrived = null; path.Clear(); stall = 0;
            SidClickMarker.Hide();
        }

        /// <summary>There: the walk is over, the button may still be down for the next one.</summary>
        void Finish()
        {
            active = false; use = null; path.Clear(); stall = 0;
            SidClickMarker.Hide();
        }

        static bool InReach(SidInteractable it, Vector3 at, float generous)
        {
            if (it.kind == SidKind.Vehicle)
            {
                var town=it.GetComponentInParent<SidTownCar>();
                var vehicle=it.GetComponentInParent<SidVehicle>();
                var root=town ? town.transform : vehicle ? vehicle.transform : null;
                if (root && root.TryGetComponent<BoxCollider>(out var hull) &&
                    (hull.ClosestPoint(at+Vector3.up*.7f)-(at+Vector3.up*.7f)).sqrMagnitude < 1.65f*1.65f) return true;
            }
            var d = it.transform.position - at; d.y *= 0.5f;        // (as SidPlayer.FindTarget measures it)
            return d.magnitude <= Mathf.Min(it.radius, Mathf.Max(0.9f, it.radius - 0.5f) * generous);
        }

        SidInteractable arrived;
        /// <summary>The person or thing the walk has just brought us within reach of (once): SidPlayer uses it at the
        /// end of its frame, where the E key is handled too.</summary>
        public SidInteractable TakeArrived() { var t = arrived; arrived = null; return t; }

        /// <summary>Swimming towards a spot on dry land: time to try the ledge ahead (a few times a second).</summary>
        public bool ClimbNow()
        {
            if (!active || goalWater || Time.time < climbAt) return false;
            climbAt = Time.time + 0.3f;
            return true;
        }

        // ------------------------------------------------------------ walking
        /// <summary>Which way to walk this frame.  <paramref name="wish"/> is the direction, its length the pace (it
        /// shortens to ease into a stop); <paramref name="run"/> says whether this stretch is jogged.  False when
        /// there is nowhere to go.</summary>
        public bool Tick(float dt, float walk, float jog, bool canJog, bool alwaysJog, out Vector3 wish, out bool run)
        {
            wish = Vector3.zero; run = false;
            if (!active) return false;
            var at = pl.transform.position;
            if (pl.Swimming != wasSwimming) Plan(false);             // into the sea or out of it: a new start
            if (use)
            {
                if (!Usable(use)) { Finish(); return false; }
                if (InReach(use, at, 1f)) { arrived = use; Finish(); return false; }
                // somebody who wandered on: follow
                if (Time.time > replanAt && Flat(use.transform.position - plannedFor).sqrMagnitude > 1f)
                {
                    replanAt = Time.time + 0.5f; goal = use.transform.position;
                    Plan(false);
                    SidClickMarker.Show(Foot(goal), Vector3.up, true, false);
                }
            }
            if (path.Count == 0) { Finish(); return false; }
            index = Mathf.Min(index, path.Count - 1);
            // the stops on the way are rounded, not touched...
            while (index < path.Count - 1 && Flat(path[index] - at).magnitude < 0.45f) index++;
            // ...and skipped as soon as the one after is in plain view (not on the tour's pavement walks: no short cut
            // across the road, the corners are the arrows' path)
            if (index < path.Count - 1 && Time.time > lookAt && !onPavement)
            {
                lookAt = Time.time + 0.2f;
                if (SidClickPath.Clear(at, path[index + 1], Body())) index++;
            }
            var to = Flat(path[index] - at);
            float leg = to.magnitude, remaining = leg;
            for (int i = index + 1; i < path.Count; i++) remaining += Flat(path[i] - path[i - 1]).magnitude;
            if (remaining < Arrive)
            {
                if (steering) return true;                           // the button is still down: wait for the pointer to move on
                Finish();
                return false;
            }
            // short hops are walked, longer trips jogged (and a double click hurries)
            if (remaining > 6.5f) far = true; else if (remaining < 1.5f) far = false;
            run = canJog && (alwaysJog || hurry || far);
            float cruise = Mathf.Max(0.5f, run ? jog : walk);
            // ease off in time to stop on the spot
            float pace = Mathf.Clamp(Mathf.Sqrt(2f * Braking * Mathf.Max(0, remaining - 0.05f)) / cruise, 0.14f, 1f);
            var want = leg > 0.001f ? to / leg : moveDir;
            // how fast we are really getting on (measured here: swimming does not go through the walking motor)
            float moving = tracked && dt > 0 ? Flat(at - lastAt).magnitude / dt : cruise;
            lastAt = at; tracked = true;
            // round the corners rather than snap to each new heading (near a stop the turn is exact, so it is never circled)
            if (moveDir.sqrMagnitude < 0.5f || moving < 0.6f || leg < 1.2f) moveDir = want;
            else moveDir = Vector3.RotateTowards(moveDir, want, TurnRate * dt, 0f);
            pace *= Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(25f, 110f, Vector3.Angle(moveDir, want)));
            wish = moveDir * pace;
            // the thing to hop over is right ahead: up and over
            if (HopOver && !pl.Airborne && Time.time > hopAt
                && Physics.SphereCast(at + Vector3.up * 0.3f, 0.15f, moveDir, out var ahead, 0.75f, SidClickPath.Mask, QueryTriggerInteraction.Ignore) && ahead.collider == HopOver)
            { hopNow = true; hopAt = Time.time + 0.8f; }
            // held up by something the plan did not see (somebody standing there, a kerb too high)
            float asked = cruise * pace;
            stall = asked > 0.4f && moving < asked * 0.2f ? stall + dt : Mathf.Max(0, stall - dt * 2);
            if (stall > (pl.Swimming ? 2.5f : 0.55f))
            {
                stall = 0;
                if (use && InReach(use, at, 1.4f)) { arrived = use; Finish(); return false; }
                if (replans++ < (onPavement ? 6 : 2)) Plan(true);       // (a busy pavement: a few more tries)
                else { Finish(); return false; }
            }
            return true;
        }
    }

    /// <summary>The ring on the ground where a click sends you (gold round a person or thing you are walking up to).
    /// It pops in, breathes while you are on your way and fades when you arrive.</summary>
    public sealed class SidClickMarker : MonoBehaviour
    {
        static SidClickMarker inst;
        MeshRenderer rend; Material mat;
        UnityEngine.UI.RawImage pulse;
        float pulseAt;
        public static void PulseAtPointer(Vector2 screen)
        {
            Ensure();
            var root=SidUI.RootRT;
            if(!root) return;
            if(!inst.pulse)
            {
                var go=new GameObject("Drive click",typeof(RectTransform),typeof(UnityEngine.UI.RawImage));
                go.transform.SetParent(root,false);
                inst.pulse=go.GetComponent<UnityEngine.UI.RawImage>();inst.pulse.raycastTarget=false;
                inst.pulse.texture=inst.mat.mainTexture;
            }
            var canvas=root.GetComponentInParent<Canvas>();
            Camera view=canvas && canvas.renderMode!=RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(root,screen,view,out var point)) return;
            var rect=inst.pulse.rectTransform;
            rect.anchorMin=rect.anchorMax=root.pivot;rect.anchoredPosition=point;rect.SetAsLastSibling();
            inst.pulseAt=Time.unscaledTime;inst.pulse.enabled=true;
        }
        float shownAt = -9, hiddenAt = -9, size = 1; bool showing; Color tint = Color.white;

        static void Ensure()
        {
            if (inst) return;
            var go = new GameObject("Click marker");
            inst = go.AddComponent<SidClickMarker>();
            var mesh = new Mesh { name = "Click marker" };
            mesh.SetVertices(new List<Vector3> { new Vector3(-0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f) });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            inst.rend = go.AddComponent<MeshRenderer>();
            inst.mat = new Material(Shader.Find("Sidney/Marker") ?? Shader.Find("Sprites/Default")) { name = "Click marker", mainTexture = Ring() };
            inst.rend.sharedMaterial = inst.mat;
            inst.rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; inst.rend.receiveShadows = false;
            inst.rend.enabled = false;
        }

        /// <summary>A soft ring with a dot in the middle, drawn once.</summary>
        static Texture2D Ring()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Click marker", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - n / 2f) * (x + 0.5f - n / 2f) + (y + 0.5f - n / 2f) * (y + 0.5f - n / 2f)) / (n / 2f);
                    float ring = Mathf.Clamp01(1 - Mathf.Abs(d - 0.8f) / 0.11f), dot = Mathf.Clamp01((0.16f - d) / 0.05f), glow = Mathf.Clamp01(1 - d / 0.8f) * 0.16f;
                    float a = Mathf.Max(Mathf.SmoothStep(0, 1, ring), Mathf.Max(dot, d < 0.8f ? glow : 0));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255));
                }
            t.SetPixels32(px); t.Apply(true);
            return t;
        }

        /// <summary>Show the ring at a spot (lying on the surface there).  <paramref name="pop"/>: a fresh click.</summary>
        public static void Show(Vector3 at, Vector3 normal, bool thing, bool pop, bool driving = false)
        {
            Ensure();
            if (normal.sqrMagnitude < 0.01f || normal.y < 0.3f) normal = Vector3.up;
            inst.transform.SetPositionAndRotation(at + normal * 0.07f, Quaternion.FromToRotation(Vector3.up, normal));
            inst.size = driving ? 3.1f : thing ? 1.7f : 1.1f;
            inst.tint = driving ? SidUI.Hex("#88F1C4") : thing ? SidUI.Gold : Color.Lerp(Color.white, SidUI.Sage, 0.3f);
            if (pop || !inst.showing) inst.shownAt = Time.unscaledTime;
            inst.showing = true; inst.rend.enabled = true;
        }

        public static void Hide()
        {
            if (!inst || !inst.showing) return;
            inst.showing = false; inst.hiddenAt = Time.unscaledTime;
        }

        void LateUpdate()
        {
            if(pulse && pulse.enabled)
            {
                float fade=(Time.unscaledTime-pulseAt)/.52f;
                pulse.enabled=fade<1;
                pulse.rectTransform.sizeDelta=Vector2.one*(35+26*Mathf.Clamp01(fade));
                pulse.color=new Color(.54f,1,.79f,Mathf.Clamp01(1-fade));
            }
            if (!rend || !rend.enabled) return;
            float t = Time.unscaledTime - shownAt;
            bool calm = SidSave.Settings != null && SidSave.Settings.reduceMotion;
            float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / 0.22f));
            float scale = calm ? 1 : Mathf.Lerp(1.55f, 1f, k) * (1 + 0.04f * Mathf.Sin(t * 5f));
            float alpha = Mathf.Lerp(0.2f, 0.9f, k);
            if (!showing)
            {
                float gone = (Time.unscaledTime - hiddenAt) / 0.3f;
                if (gone >= 1) { rend.enabled = false; return; }
                alpha *= 1 - gone; scale *= 1 + 0.25f * gone;
            }
            transform.localScale = Vector3.one * size * scale;
            mat.color = new Color(tint.r, tint.g, tint.b, alpha);
        }

        void OnDestroy() { if (pulse) Destroy(pulse.gameObject); if (mat) Destroy(mat); if (inst == this) inst = null; }
    }
}
