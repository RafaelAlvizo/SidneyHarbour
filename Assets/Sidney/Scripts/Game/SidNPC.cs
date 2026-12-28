using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>Named places the neighbours use: shop counters, bench groups, walking areas.</summary>
    public static class SidSpots
    {
        static readonly Dictionary<string, Vector3> anchors = new Dictionary<string, Vector3>
        {
            { "park", new Vector3(6, 0.3f, 48) }, { "wharf", new Vector3(40, 0.15f, 0) }, { "plaza", new Vector3(-8, 0.15f, -3) },
            { "beacon", new Vector3(-110, 0.15f, 7) }, { "cove", new Vector3(-9, 0f, -30) }, { "marina", new Vector3(-22, 0.15f, 150) },     // (the marina is open water since ticket 14J: the harbour promenade beside Grace's House)
            { "pier", new Vector3(150, 0.6f, -80) }, { "bandshell", new Vector3(4, 0.3f, 38) }, { "board", new Vector3(-6, 0.15f, -3.5f) },
            { "promenade", new Vector3(-16, 0.15f, -60) }, { "market", new Vector3(-82, 0.15f, -12) }, { "cafe", new Vector3(-118, 0.15f, -10.5f) },     // (the coffee house's door, from the town data: below)
        };
        static SidWorld placedIn;
        public static Dictionary<string, Vector3> Anchors
        {
            get
            {
                var w = SidWorld.I;
                if (w && w != placedIn && w.layout != null)
                {
                    placedIn = w;
                    var cafe = w.Poi("shop", "cafe");
                    if (cafe != null && cafe.Has("door")) { var at = cafe.V3("door"); at.y = 0.15f; anchors["cafe"] = at; }
                }
                return anchors;
            }
        }
        public static List<Vector3> Area(string name)
        {
            var w = SidWorld.I; var pts = new List<Vector3>();
            if (w == null) return pts;
            List<object> path = null;
            switch (name)
            {
                case "park": path = w.layout.D("paths").L("park_inner"); break;
                case "promenade": path = w.layout.D("paths").L("promenade_south"); break;
            }
            if (path != null) foreach (var p in path) pts.Add(SidneyJson.ToV3(p as List<object>));
            if (name == "beacon") for (float x = -290; x < -45; x += 18) { pts.Add(new Vector3(x, 0.15f, 10.2f)); pts.Add(new Vector3(x + 9, 0.15f, -10.2f)); }
            if (name == "wharf") for (float x = 12; x < 80; x += 8) pts.Add(new Vector3(x, 0.15f, Random.Range(-1.5f, 1.5f)));
            if (name == "marina") for (int i = 0; i < 6; i++) pts.Add(Anchors["marina"] + new Vector3(Random.Range(-4f, 4f), 0, Random.Range(-20f, 20f)));     // along the promenade
            if (pts.Count == 0 && Anchors.TryGetValue(name, out var a)) for (int i = 0; i < 6; i++) pts.Add(a + new Vector3(Random.Range(-8f, 8f), 0, Random.Range(-8f, 8f)));
            return pts;
        }
        public static SidInteractable FreeSeat(Vector3 near, float maxDist = 60)
        {
            return SidInteractable.All.Where(s => s && s.kind == SidKind.Seat && !s.occupied && s.seat && Vector3.Distance(s.transform.position, near) < maxDist && !s.id.StartsWith("home"))
                                      .OrderBy(s => Vector3.Distance(s.transform.position, near)).FirstOrDefault();
        }
    }

    /// <summary>A neighbour: follows a daily schedule, walks with a NavMeshAgent, sits, works,
    /// greets the player and stops to talk. How the body walks, turns, stops and faces people is
    /// <see cref="SidNpcMotor"/>'s job (Update 2.0).</summary>
    public class SidNPC : MonoBehaviour
    {
        public static readonly List<SidNPC> All = new List<SidNPC>();
        public string castId;
        public SidPerson person;
        public SidCharacter body;
        public NavMeshAgent agent;
        public SidInteractable talkPoint;
        [System.NonSerialized] public SidNpcMotor motor;
        /// <summary>This body's walk / jog ground speed at normal playback, measured at build time (see SidStride).</summary>
        public float walkSpeed, jogSpeed;
        public Vector3 homeDoor;
        /// <summary>A home you can visit (Grace's House, ticket 14J): once home, the neighbour stands here inside it (its rooms below
        /// the town) instead of vanishing at the door.  Null for everyone else.</summary>
        public Transform homeInside;
        public bool talking, atHome;
        public bool Knocked { get; private set; }
        public void Knock(Vector3 push)
        {
            if (Knocked || talking || body.Sitting) return;
            Knocked = true;
            StartCoroutine(SidKnock.Flop(transform, body, agent, push, () => { Knocked = false; Go(dest); }));
        }
        SidSlot slot; Vector3 dest; float destYaw; bool hasYaw; SidInteractable seat;
        float nextWander, nextIdleAct, greetCooldown; List<Vector3> area;
        Renderer[] renderers;
        GameObject prop;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }
        void Awake()
        {
            person = SidCast.Get(castId); if (!body) body = GetComponent<SidCharacter>(); if (!agent) agent = GetComponent<NavMeshAgent>();
            motor = GetComponent<SidNpcMotor>(); if (!motor) motor = gameObject.AddComponent<SidNpcMotor>();
        }

        void Start()
        {
            if (person == null) { enabled = false; return; }
            // no names on screen, and only people running a shop or counter can be spoken to
            if (talkPoint) { talkPoint.label = ""; talkPoint.available = () => SidDialogue.HasServices(this); }
            renderers = GetComponentsInChildren<Renderer>();
            if (agent)
            {
                // the old pace (1.15-1.35 m/s, three times the stride) is now only the errand pace out of sight
                float errand = Random.Range(1.15f, 1.35f);
                agent.speed = errand; agent.angularSpeed = 300; agent.acceleration = 4; agent.stoppingDistance = 0.25f; agent.autoBraking = true;
                motor.Configure(this, body, agent, walkSpeed, jogSpeed, false, errand);
                SidNavMesh.Ensure();
                SidNavMesh.PlaceAgent(agent, transform.position, 6f);
            }
            PickSlot(true);
        }

        public SidSlot CurrentSlot()
        {
            var s = SidSave.State;
            bool weekend = (s.day - 1) % 7 >= 5;
            var list = weekend && person.weekend != null ? person.weekend : person.day;
            float h = s.Hours % 24f;
            SidSlot cur = list[list.Length - 1];
            foreach (var x in list) if (h >= x.from) cur = x;
            if (h < list[0].from) cur = new SidSlot(0, Act.Home, "home");
            // rain sends wanderers indoors / under cover
            if (SidWorld.I && SidWorld.I.rain > 0.5f && (cur.act == Act.Wander || cur.act == Act.Paint || cur.act == Act.Fish) && person.shop == null) cur = new SidSlot(cur.from, Act.Sit, "cafe");
            return cur;
        }

        /// <summary>Go where the schedule says at once (audits that move the clock: SidGraceHouseAudit).</summary>
        public void Replan() => PickSlot(true);

        void PickSlot(bool instant)
        {
            var s = CurrentSlot();
            if (slot != null && s.act == slot.act && s.spot == slot.spot && !instant) return;
            LeaveSeat();
            slot = s; hasYaw = false; area = null;
            if (prop) { Destroy(prop); prop = null; }
            body.Kneel(false); body.Talk(false);
            switch (s.act)
            {
                case Act.Home: dest = homeDoor; break;
                case Act.Work:
                {
                    var fn = s.spot.Substring(5);
                    // v0.10: shops are rooms behind their doors — walk to the door, then go in behind the counter
                    var store = SidStore.Get(fn);
                    if (store && store.keeperSpot && store.outside) { workStore = store; dest = store.outside.position; break; }
                    var p = SidWorld.I.Poi("shop", fn);
                    if (p != null) { dest = p.V3("pos"); destYaw = p.F("yaw") + 180; hasYaw = true; if (fn == "fishmarket" && p.Has("outside_counter")) dest = p.V3("outside_counter"); }
                    break;
                }
                case Act.Sit:
                {
                    var anchorName = s.spot.StartsWith("bench:") ? s.spot.Substring(6) : s.spot;
                    var anchor = SidSpots.Anchors.TryGetValue(anchorName, out var a) ? a : transform.position;
                    seat = SidSpots.FreeSeat(anchor, anchorName == "cafe" ? 25 : 70);
                    if (seat) { seat.occupied = true; dest = seat.seat.position + seat.seat.forward * 0.5f; }
                    else { area = SidSpots.Area(anchorName); dest = area.Count > 0 ? area[Random.Range(0, area.Count)] : anchor; }
                    break;
                }
                case Act.Fish:
                {
                    var p = SidWorld.I.Pois("fishing").OrderBy(x => s.spot == "pier" ? -x.V3("pos").x : x.V3("pos").x).FirstOrDefault();
                    if (p != null) { dest = p.V3("pos") + new Vector3(-1.5f, 0, Random.Range(-2f, 2f)); destYaw = p.F("yaw"); hasYaw = true; }
                    break;
                }
                case Act.Stand:
                    dest = SidSpots.Anchors.TryGetValue(s.spot, out var st) ? st + new Vector3(Random.Range(-1.5f, 1.5f), 0, Random.Range(-1f, 1f)) : transform.position;
                    break;
                case Act.Garden:
                    dest = homeDoor + (Quaternion.Euler(0, Random.Range(0, 360), 0) * Vector3.forward) * 2.5f;
                    break;
                default:
                    area = SidSpots.Area(s.spot);
                    dest = area.Count > 0 ? area[Random.Range(0, area.Count)] : transform.position;
                    break;
            }
            if (atHome && s.act != Act.Home) SetVisible(true);
            if (instant)
            {
                Vector3 p = s.act == Act.Home ? homeDoor : dest;
                if (!SidNavMesh.PlaceAgent(agent, p)) { if (agent) agent.enabled = false; transform.position = p; }
                if (s.act == Act.Home) { if (homeInside) EnterHome(); else SetVisible(false); }
                if (s.act == Act.Sit && seat) Arrive();
                if (s.act == Act.Work && workStore) EnterStore();
            }
            else Go(dest);
        }

        void Go(Vector3 p)
        {
            if (agent && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(p, out var hit, 4f, NavMesh.AllAreas)) p = hit.position;
                agent.SetDestination(p);           // the motor releases the agent once nothing holds it
            }
        }

        bool Arrived()
        {
            if (agent && agent.isOnNavMesh) return !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.15f;
            return Vector3.Distance(transform.position, dest) < 0.5f;
        }

        void Arrive()
        {
            switch (slot.act)
            {
                case Act.Home: if (homeInside) EnterHome(); else SetVisible(false); break;
                case Act.Sit:
                    if (seat)
                    {
                        if (agent && agent.isOnNavMesh) agent.isStopped = true;
                        if (agent) agent.enabled = false;
                        // turn round and back onto the seat instead of jumping there
                        SidSettle.Begin(this, seat.seat.position - seat.seat.forward * 0.05f, Quaternion.LookRotation(Vector3.ProjectOnPlane(seat.seat.forward, Vector3.up)));
                        body.SitAt(seat.seat, seat.seatTop);
                    }
                    break;
                case Act.Garden: body.Kneel(true); break;
                case Act.Paint:
                    if (!prop && SidGame.I && SidGame.I.easelPrefab) { prop = Instantiate(SidGame.I.easelPrefab, transform.position + transform.forward * 0.9f, transform.rotation); }
                    break;
            }
        }

        // ------------------------------------------------------------ shopkeepers inside their shop
        SidStore workStore; bool insideStore;
        public bool InsideStore => insideStore;
        void EnterStore()
        {
            if (!workStore || !workStore.keeperSpot) return;
            if (agent && agent.isOnNavMesh) agent.isStopped = true;
            if (agent) agent.enabled = false;
            transform.SetPositionAndRotation(workStore.keeperSpot.position, workStore.keeperSpot.rotation);
            dest = transform.position; insideStore = true;
        }
        void LeaveStore()
        {
            if (!insideStore) { workStore = null; return; }
            insideStore = false;
            var at = workStore.outside ? workStore.outside.position : homeDoor;
            workStore = null;
            if (!SidNavMesh.PlaceAgent(agent, at)) transform.position = at;
        }

        // ------------------------------------------------------------ at home, inside a home you can visit
        bool insideHome;
        public bool InsideHome => insideHome;
        void EnterHome()
        {
            if (agent && agent.isOnNavMesh) agent.isStopped = true;
            if (agent) agent.enabled = false;
            transform.SetPositionAndRotation(homeInside.position, homeInside.rotation);
            dest = transform.position; insideHome = true; atHome = true;
            if (renderers == null) renderers = GetComponentsInChildren<Renderer>();
            foreach (var r in renderers) if (r) r.enabled = true;
            if (talkPoint) talkPoint.enabled = true;
        }
        void LeaveHome()
        {
            if (!insideHome) return;
            insideHome = false;
            if (!SidNavMesh.PlaceAgent(agent, homeDoor)) transform.position = homeDoor;
        }

        void LeaveSeat()
        {
            LeaveHome();
            LeaveStore();
            SidSettle.Cancel(this);
            if (seat) { seat.occupied = false; body.Sit(false); seat = null; }
            if (agent && !agent.enabled) SidNavMesh.PlaceAgent(agent, transform.position + transform.forward * 0.5f);
        }

        void SetVisible(bool v)
        {
            atHome = !v;
            if (renderers == null) renderers = GetComponentsInChildren<Renderer>();
            foreach (var r in renderers) if (r) r.enabled = v;
            if (talkPoint) talkPoint.enabled = v;
        }

        void Update()
        {
            // knocked over, seated, shopkeeping: the motor puts the cycle rate back to normal (no agent to drive)
            motor.walkSpeed = walkSpeed; motor.jogSpeed = jogSpeed;
            if (Knocked) return;
            if (talking)
            {
                // the head turns to you first (look-at), then the body steps round to face you
                motor.hold = true;
                var you = SidPlayer.I;
                if (you)
                {
                    body.lookTarget = you.body && you.body.animator ? you.body.animator.GetBoneTransform(HumanBodyBones.Head) : you.transform; body.lookWeight = 0.8f;
                    if (!body.Sitting) motor.Face(you.transform.position);
                }
                return;
            }
            PickSlot(false);
            // turning to wave at someone: stop, face them, and the wave comes a beat later
            bool facing = Time.time < faceUntil && !body.Sitting;
            if (facing) motor.Face(faceAt);
            else faceUntil = 0;
            motor.hold = facing;
            if (waveAt > 0 && Time.time > waveAt) { waveAt = 0; body.Do(SidCharacter.Action.Wave); }
            float speed = agent && agent.enabled ? agent.velocity.magnitude : 0;
            body.Umbrella(!atHome && !insideStore && SidWorld.I && SidWorld.I.rain > 0.12f);
            if (atHome) return;
            if (slot.act == Act.Work && workStore && !insideStore && Arrived() && speed < 0.2f) EnterStore();
            bool arrived = Arrived();
            if (arrived && speed < 0.05f)
            {
                if (hasYaw && !facing) motor.FaceYaw(destYaw);
                if (!body.Sitting && (slot.act == Act.Sit || slot.act == Act.Home || slot.act == Act.Garden || slot.act == Act.Paint)) Arrive();
                if (area != null && area.Count > 0 && Time.time > nextWander && slot.act == Act.Wander)
                {
                    nextWander = Time.time + Random.Range(6f, 18f);
                    dest = area[Random.Range(0, area.Count)];
                    Go(dest);
                }
                if (Time.time > nextIdleAct)
                {
                    nextIdleAct = Time.time + Random.Range(12f, 30f);
                    if (slot.act == Act.Work) body.Do(SidCharacter.Action.Interact);
                    else if (slot.act == Act.Fish) body.Do(SidCharacter.Action.Cast);
                    else if (slot.act == Act.Paint) body.Do(SidCharacter.Action.Interact);
                }
            }
            // friendly look and wave as the player passes
            var pl = SidPlayer.I;
            if (pl)
            {
                float d = Vector3.Distance(pl.transform.position, transform.position);
                body.lookTarget = d < 6f ? pl.body ? pl.body.animator.GetBoneTransform(HumanBodyBones.Head) : pl.transform : null;
                body.lookWeight = 0.8f;
                greetCooldown -= Time.deltaTime;
                if (d < 4.5f && greetCooldown <= 0 && !body.Sitting && slot.act != Act.Work)
                {
                    greetCooldown = 90f;
                    WaveBack(pl.transform); if (SidGame.I) SidGame.I.Bark(this, Greeting(true));
                }
            }
        }

        public string Greeting(bool shortForm)
        {
            var s = SidSave.State; float h = s.Hours % 24;
            string name = SidSave.Settings.playerName;
            if (shortForm)
            {
                var opts = h < 11 ? new[] { "Morning, " + name + "!", "Good morning!", "Lovely morning, isn't it?" } : h < 17 ? new[] { "Afternoon, " + name + "!", "Hello there!", "Nice to see you!" } : new[] { "Evening, " + name + ".", "Lovely evening!", "Good evening!" };
                if (SidWorld.I && SidWorld.I.rain > 0.3f) opts = new[] { "Mind the puddles!", "Wet one today!", "Stay dry, " + name + "!" };
                return opts[Random.Range(0, opts.Length)];
            }
            string[] pool = h < 11 ? person.morning : h > 18 ? person.evening : null;
            if (SidWorld.I && SidWorld.I.rain > 0.3f && person.rain != null) pool = person.rain;
            return pool != null && pool.Length > 0 ? pool[(s.day + person.id.Length) % pool.Length] : "Hello, " + name + "!";
        }

        float faceUntil, waveAt; Vector3 faceAt;
        /// <summary>Turn towards someone and wave (a beat later, once we're facing them).</summary>
        public void WaveBack(Transform who)
        {
            if (!who || talking || Knocked || SidSignal.OnCrosswalk(transform.position)) return;
            faceAt = who.position; faceUntil = Time.time + 1.4f;
            waveAt = Time.time + (body.Sitting ? 0.1f : 0.45f);
            body.lookTarget = who; body.lookWeight = 0.8f;
        }

        public void BeginTalk() { talking = true; body.Talk(true); motor.hold = true; }
        public void EndTalk() { talking = false; body.Talk(false); motor.hold = false; if (agent && agent.isOnNavMesh && agent.enabled) Go(dest); }
    }
}
