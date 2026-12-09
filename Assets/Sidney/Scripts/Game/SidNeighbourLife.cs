using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    // A spot costs only a transform reference and a pose. Bodies are shared across the whole town.
    public sealed class SidNeighbourLife : MonoBehaviour
    {
        enum Activity { Repair, Chat, Cook, Audience, Sidewalk }
        sealed class Spot
        {
            public Transform yard;
            public Vector3 point, look;
            public Activity action;
            public uint seed;
            public float distance, gestureAt;
            public SidJobActor actor;
            public bool publicPark, away;
            public float leaveAt;
            public Vector3 destination;
            public Vector3[] route;
            public int corner, visits;
        }
        static SidNeighbourLife instance;
        static GameObject workbench;
        readonly List<Spot> spots = new List<Spot>();
        readonly List<Spot> nearby = new List<Spot>();
        readonly Stack<SidJobActor> free = new Stack<SidJobActor>();
        int bodies, wanted;
        float refresh, nextBody;
        const float Range = 78;
        public int VisibleCount { get; private set; }
        public int BodyCount => bodies;
        internal int WalkingOnSidewalk
        {
            get
            {
                int count=0;
                for(int i=0;i<wanted;i++)
                    if(nearby[i].action==Activity.Sidewalk && nearby[i].actor && nearby[i].actor.Walking) count++;
                return count;
            }
        }


        static SidNeighbourLife Manager()
        {
            if (!instance) instance = new GameObject("Neighbourhood activity").AddComponent<SidNeighbourLife>();
            return instance;
        }

        bool Add(Transform yard, Vector3 point, Vector3 look, Activity action, uint seed)
        {
            if (SidVehiclePlacement.RoadAt(point)) return false;
            point.y = SidCozyData.Ground(point, point.y);
            if (Physics.CheckCapsule(point + Vector3.up * .46f, point + Vector3.up * 1.49f, .25f,
                SidTraffic.WorldMask, QueryTriggerInteraction.Ignore)) return false;
            spots.Add(new Spot { yard = yard, point = point, look = look, action = action, seed = seed });
            return true;
        }

        internal static void Home(Transform yard, Vector3 point, Vector3 work, uint seed, SidHousePlot lot)
        {
            var life = Manager();
            if ((seed >> 2) % 4 == 0 && lot.Contains(point, -.65f))
            {
                var cook=point;
                var table=cook+lot.Forward*.90f;
                if (!lot.Contains(table,-.55f)) table=cook-lot.Right*.90f;
                if (lot.Contains(table,-.55f) && !SidVehiclePlacement.RoadAt(table)
                    && !Physics.CheckSphere(table+Vector3.up*.65f,.52f,SidTraffic.WorldMask,QueryTriggerInteraction.Ignore)
                    && life.Add(yard,cook,table,Activity.Cook,seed))
                {
                    var grill=SidStreetFrontage.Prop("GardenGrill",yard,Vector3.zero).transform;
                    grill.SetPositionAndRotation(table,Quaternion.LookRotation(cook-table));
                    var corner=cook+lot.Right*1.6f;
                    for(int i=0;i<2;i++)
                    {
                        var friend=corner+lot.Forward*(i==0 ? -.62f : .62f);
                        if (lot.Contains(friend,-.4f)) life.Add(yard,friend,corner,Activity.Chat,seed+(uint)i+1);
                    }
                    return;
                }
            }
            if (seed % 3 == 0)
            {
                if (!lot.Contains(point) || !life.Add(yard, point, work, Activity.Repair, seed)) return;
                var forward = work - point; forward.y = 0;
                if (forward.sqrMagnitude < .09f) return;
                var table = point + forward.normalized * .82f;
                if (!lot.Contains(table, -.95f) || SidVehiclePlacement.RoadAt(table)) return;
                table.y = SidCozyData.Ground(table, point.y);
                var rotation = Quaternion.LookRotation(-forward);
                if (Physics.CheckBox(table + Vector3.up * .53f, new Vector3(.62f,.33f,.31f), rotation,
                    SidTraffic.WorldMask, QueryTriggerInteraction.Ignore)) return;
                if (!workbench) workbench = Resources.Load<GameObject>("DepartmentStore/Items/dept_sew_light_workbench");
                if (workbench)
                {
                    var bench = Instantiate(workbench, table, rotation, yard);
                    bench.name = "Garage workbench"; bench.transform.localScale *= .76f;
                }
                return;
            }
            var centre = point; int people = seed % 5 == 0 ? 3 : 2;
            for (int i = 0; i < people; i++)
            {
                var at = centre + Quaternion.AngleAxis(i * 360f / people + seed % 45, Vector3.up) * lot.Right * .83f;
                if (lot.Contains(at, -.32f)) life.Add(yard, at, centre, Activity.Chat, seed + (uint)i);
            }
        }

        void ParkSpot(Transform parent, Vector3 point, Vector3 look, Activity activity, uint seed)
        {
            for (int i = 0; i < 7; i++)
            {
                var offset = i == 0 ? Vector3.zero : Quaternion.AngleAxis(seed % 360 + i * 60f, Vector3.up) * Vector3.forward * 1.35f;
                var at = point + offset;
                if (UnityEngine.AI.NavMesh.SamplePosition(at, out var ground, 1.5f, UnityEngine.AI.NavMesh.AllAreas)) at = ground.position;
                bool occupied = nearbyPublic.Exists(p => (at - p).sqrMagnitude < 1.1f);
                if (!occupied && Add(parent, at, look, activity, seed)) { nearbyPublic.Add(at); spots[spots.Count-1].publicPark = true; return; }
            }
        }
        readonly List<Vector3> nearbyPublic = new List<Vector3>();

        internal static void PublicSpaces(SidWorld world)
        {
            var life = Manager();
            life.Sidewalks(world.transform);
            var lawn = world.Poi("npc_spot", "park_lawn"); var stage = world.Poi("stage", "bandshell_stage");
            var front = world.Poi("postcard", "bandshell");
            if (lawn == null || stage == null || front == null) return;
            var centre = lawn.V3("pos"); var focus = stage.V3("pos"); var audience = front.V3("pos");
            var outward = audience - focus; outward.y = 0; outward.Normalize();
            var side = Vector3.Cross(Vector3.up, outward);
            for (int i = 0; i < 9; i++)
            {
                var spot = audience + side * ((i % 3 - 1) * 1.85f + (i / 3 % 2) * .65f) + outward * (i / 3 * 1.65f);
                life.ParkSpot(world.transform, spot, focus, Activity.Audience, (uint)(90 + i * 13));
            }
            for (int group = 0; group < 3; group++)
            {
                var gathering = centre + Quaternion.AngleAxis(group * 120, Vector3.up) * side * 4.7f;
                for (int i = 0; i < 3; i++)
                {
                    var spot = gathering + Quaternion.AngleAxis(i * 120, Vector3.up) * side * 1.12f;
                    life.ParkSpot(world.transform, spot, gathering, Activity.Chat, (uint)(721 + 41 * group + i));
                }
            }
            // Use the actual park paths as gathering anchors for the promenade and the inner green as well.
            var paths = world.layout.D("paths");
            if (paths == null) return;
            foreach (var id in new[] { "promenade_park", "park_inner" })
            {
                var path = paths.L(id); if (path == null || path.Count < 5) continue;
                for (int j = 0; j < path.Count; j += Mathf.Max(1, path.Count / 9))
                {
                    var point = SidneyJson.ToV3((List<object>)path[j]);
                    if ((point - centre).sqrMagnitude < Range * Range && NavMesh.SamplePosition(point, out var stop, 2f, NavMesh.AllAreas))
                        life.nearbyPublic.Add(stop.position);
                }
                int index = path.Count / 2;
                var a = SidneyJson.ToV3((List<object>)path[index]); var b = SidneyJson.ToV3((List<object>)path[index + 1]);
                var right = Vector3.Cross(Vector3.up,(b-a).normalized);
                life.ParkSpot(world.transform, a + right * 1.8f, b + right * 1.8f, Activity.Chat, (uint)(41 + index));
                life.ParkSpot(world.transform, b + right * 1.8f, a + right * 1.8f, Activity.Chat, (uint)(22 + index));
            }
        }

        void Sidewalks(Transform parent)
        {
            foreach (var (a,b) in SidCozyData.Edges)
            {
                var start=SidCozyData.Nodes[a]; var finish=SidCozyData.Nodes[b];
                float length=Vector3.Distance(start,finish);
                if (length<25) continue;
                var along=(finish-start).normalized;
                var lateral=Vector3.Cross(Vector3.up,along);
                uint seed=SidStreetFrontage.Hash(a+"/"+b);
                for(int side=-1;side<=1;side+=2)
                {
                    var curb=lateral*(side*(SidTraffic.HalfWidth(a,b)+1.53f));
                    var left=start+curb+along*8f; var right=finish+curb-along*8f;
                    for(int j=0;j<2;j++)
                    {
                        var t=(.18f+j*.46f+(seed%13)*.009f);
                        var at=Vector3.Lerp(left,right,t);
                        if (!NavMesh.SamplePosition(at,out var nav,.95f,NavMesh.AllAreas)) continue;
                        if(!Add(parent,nav.position,j==0 ? right : left,Activity.Sidewalk,seed+(uint)(j+(side+1)*2))) continue;
                        var spot=spots[spots.Count-1];
                        spot.destination=j==0 ? left : right;
                    }
                }
            }
        }

        static void WalkPavement(Spot s)
        {
            if (s.actor.Walking || Time.time<s.leaveAt) return;
            if (s.route!=null && s.corner<s.route.Length)
            {
                s.actor.WalkTo(s.route[s.corner++],null,1.17f+(s.seed%7)*.095f); return;
            }
            s.route=null;
            var goal=s.away ? s.destination : s.look;
            var at=s.actor.transform.position;
            s.away=!s.away; s.leaveAt=Time.time+1.1f;
            if(!NavMesh.SamplePosition(at,out var start,1,NavMesh.AllAreas) ||
               !NavMesh.SamplePosition(goal,out var end,1.25f,NavMesh.AllAreas)) return;
            var path=new NavMeshPath();
            if(!NavMesh.CalculatePath(start.position,end.position,NavMesh.AllAreas,path) || path.status!=NavMeshPathStatus.PathComplete) return;
            var corners=path.corners;
            if(corners.Length<2) return;
            // A blocked pavement is a reason to turn around, never to walk through a garden or traffic lane.
            var direction=(goal-at).normalized;
            foreach(var corner in corners)
                if(Vector3.Cross(direction,corner-at).magnitude>2.7f || SidVehiclePlacement.RoadAt(corner)) return;
            s.route=corners; s.corner=1;
            s.actor.WalkTo(corners[s.corner++],null,1.17f+(s.seed%7)*.095f);
        }

        void Update()
        {
            var player = SidPlayer.I; if (!player || !SidGame.I || !SidGame.I.Started) return;
            float now = Time.unscaledTime;
            if (now >= refresh)
            {
                refresh = now + .65f;
                var vehicle = SidVehicle.Inside;
                var eye = vehicle ? vehicle.transform.position : player.RidingIn ? player.RidingIn.position : player.transform.position;
                var cam = SidCamera.I ? SidCamera.I.cam : null;
                if (SidTownOverview.Active && cam)
                {
                    var ray = cam.ViewportPointToRay(new Vector3(.5f, .5f, 0));
                    if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float reach)) eye = ray.GetPoint(reach);
                }
                nearby.Clear();
                int budget = QualitySettings.GetQualityLevel() <= 0 ? 14 : 26;
                for (int i = spots.Count - 1; i >= 0; i--)
                {
                    var s = spots[i];
                    if (!s.yard) { Sleep(s); spots.RemoveAt(i); continue; }
                    s.distance = (eye - (s.actor ? s.actor.transform.position : s.point)).sqrMagnitude;
                    if (!player.InInterior && s.yard.gameObject.activeInHierarchy && s.distance < Range * Range) nearby.Add(s);
                    else Sleep(s);
                }
                nearby.Sort((a,b) => a.distance.CompareTo(b.distance));
                // Reserve part of the existing character pool for the pavement, including
                // on blocks where several families live nearer the camera than the kerb.
                int walkers=0, reserve=Mathf.Min(budget/3,nearby.Count);
                for(int i=0;i<nearby.Count && walkers<reserve;i++)
                {
                    if(nearby[i].action!=Activity.Sidewalk) continue;
                    var walker=nearby[i];nearby.RemoveAt(i);nearby.Insert(walkers++,walker);
                }
                wanted = Mathf.Min(budget, nearby.Count);
                for (int i = wanted; i < nearby.Count; i++) Sleep(nearby[i]);
            }
            for (int i = 0; i < wanted; i++)
            {
                var s = nearby[i];
                if (!s.yard || !s.yard.gameObject.activeInHierarchy) { Sleep(s); continue; }
                if (!s.actor)
                {
                    if (free.Count > 0)
                    {
                        s.actor = free.Pop(); s.actor.gameObject.SetActive(true);
                    }
                    else
                    {
                        if (now < nextBody) continue;
                        nextBody = now + .11f;
                        s.actor = SidJobActor.Spawn(unchecked((int)s.seed), "Neighbour", s.point, 0, transform);
                        if (!s.actor) continue;
                        bodies++;
                    }
                    var d = s.look - s.point; d.y = 0;
                    s.actor.Place(s.point, d.sqrMagnitude > .001f ? Quaternion.LookRotation(d).eulerAngles.y : 0);
                    s.actor.Face(s.look); s.gestureAt = now + s.seed % 9 * .23f;
                    s.leaveAt = Time.time + (s.seed % 5) * .65f;
                    VisibleCount++;
                }
                if (s.action==Activity.Sidewalk) { WalkPavement(s); continue; }
                if (s.publicPark && MoveVisitor(s)) continue;
                if (now < s.gestureAt) continue;
                s.gestureAt = now + (s.action==Activity.Cook ? Random.Range(2.4f,4.1f) : Random.Range(3.4f,9.3f));
                var gesture = s.action == Activity.Cook ? SidCharacter.Action.Interact : s.action == Activity.Repair ? (Random.value < .57f ? SidCharacter.Action.Interact : SidCharacter.Action.PickUp)
                    : s.action == Activity.Audience ? (Random.value < .62f ? SidCharacter.Action.Clap : SidCharacter.Action.Cheer)
                    : Random.value < .44f ? SidCharacter.Action.Point : Random.value < .5f ? SidCharacter.Action.Shrug : SidCharacter.Action.Wave;
                s.actor.Gesture(gesture);
            }
        }

        // Reuse the light actor's walking animation along real NavMesh corners. Audience members
        // stop at the shell for a while, then mix with visitors on the lawn and promenade.
        bool MoveVisitor(Spot s)
        {
            if (s.actor.Walking) return true;
            if (s.route != null)
            {
                if (s.corner < s.route.Length)
                {
                    s.actor.WalkTo(s.route[s.corner++], null, 1.05f+(s.seed%7)*.075f);
                    return true;
                }
                s.route=null;
                s.actor.Face(s.away ? s.destination + (s.look-s.point).normalized : s.look);
                s.leaveAt=Time.time+(s.away ? 2.5f : s.action==Activity.Audience ? 6 : 3)+(s.seed+s.visits)%5;
            }
            if (Time.time < s.leaveAt || nearbyPublic.Count < 2) return false;
            var start = s.actor.transform.position;
            s.leaveAt=Time.time+1.4f;
            if (!NavMesh.SamplePosition(start,out var onPath,2,NavMesh.AllAreas)) return false;
            var path = new NavMeshPath();
            for (int i=0;i<nearbyPublic.Count;i++)
            {
                int index=(int)((s.seed + (uint)(s.visits*13+i))%(uint)nearbyPublic.Count);
                var goal=s.away ? s.point : nearbyPublic[index];
                if ((goal-start).sqrMagnitude < 3*3) continue;
                if (!s.away && spots.Exists(other=>other!=s && other.actor && (other.actor.transform.position-goal).sqrMagnitude<.75f*.75f)) continue;
                if (!NavMesh.SamplePosition(goal,out var end,1.6f,NavMesh.AllAreas) ||
                    !NavMesh.CalculatePath(onPath.position,end.position,NavMesh.AllAreas,path) || path.status!=NavMeshPathStatus.PathComplete) continue;
                var corners=path.corners;
                if (corners.Length<2) continue;
                s.route=corners; s.corner=1; s.destination=end.position; s.visits++; s.away=!s.away;
                s.actor.WalkTo(s.route[s.corner++],null,1.05f+(s.seed%7)*.075f);
                return true;
            }
            return false;
        }

        void Sleep(Spot s)
        {
            if (!s.actor) return;
            s.route=null; s.away=false; s.actor.gameObject.SetActive(false); free.Push(s.actor); s.actor = null; VisibleCount--;
        }
    }
}
