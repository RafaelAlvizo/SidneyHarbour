using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    // Only the lawn anchors exist town-wide. A handful of birds appear within sight of the player.
    internal sealed class SidResidentialWildlife : MonoBehaviour
    {
        struct Lawn { public Transform yard; public Vector3 point; public uint seed; }
        sealed class Bird
        {
            public Transform body, left, right;
            public Vector3 start, heading;
            public float time, wait, flight;
        }
        static readonly string[] Pets={"PorchTabby","SleepingTuxedo","GardenSpaniel","RestingRetriever"};
        static SidResidentialWildlife instance;
        readonly List<(Transform yard,SidHousePlot lot,uint seed)> pending = new List<(Transform,SidHousePlot,uint)>();
        readonly List<Lawn> lawns=new List<Lawn>();
        readonly List<Bird> birds=new List<Bird>();
        float nextVisit;
        int nextLawn;

        internal static void Yard(Transform owner,SidHousePlot lot,uint seed)
        {
            if (!instance) instance=new GameObject("Residential wildlife").AddComponent<SidResidentialWildlife>();
            instance.pending.Add((owner,lot,seed));
        }

        void Settle(Transform owner,SidHousePlot lot,uint seed)
        {
            float side=lot.size.x*.5f;
            for(int i=0;i<6;i++)
            {
                float x=i%2==0 ? -side+1.1f : side-1.1f;
                float z=lot.size.y*.5f-(i<2 ? 1.48f : i<4 ? 2.75f : 4.15f);
                var at=lot.World(x,z);
                if (SidVehiclePlacement.RoadAt(at) || !SidVehiclePlacement.Ground(at,out var y)) continue;
                at.y=y+.018f;
                if (Physics.CheckSphere(at+Vector3.up*.38f,.36f,SidTraffic.WorldMask,QueryTriggerInteraction.Ignore)) continue;
                if (!Physics.Raycast(at+Vector3.up*.7f,Vector3.down,out var hit,.95f,SidTraffic.WorldMask,QueryTriggerInteraction.Ignore)
                    || !SidVehiclePlacement.IsGround(hit.collider)
                    || hit.collider.name.StartsWith("Surface_") && !hit.collider.name.StartsWith("Surface_5_")) continue;
                at.y=hit.point.y+.018f;
                if ((seed>>5)%5==0)
                {
                    int type=(int)((seed>>12)%4);
                    var pet=SidStreetFrontage.Prop(Pets[type],owner,Vector3.zero);
                    pet.transform.SetPositionAndRotation(at,Quaternion.Euler(0,lot.yaw+(int)(seed%75)-37,0));
                    var trigger=pet.AddComponent<SphereCollider>();trigger.isTrigger=true;trigger.radius=.39f;trigger.center=Vector3.up*.28f;
                    var it=pet.AddComponent<SidInteractable>();it.kind=SidKind.Pet;it.radius=1.75f;
                    it.id="garden-pet/"+seed;it.verb="Pet";it.label=type<2 ? "Cat" : "Dog";
                    pet.AddComponent<SidYardPet>();
                }
                else if ((seed>>2)%3==0)
                {
                    lawns.Add(new Lawn {yard=owner,point=at,seed=seed});
                }
                break;
            }
        }

        void Update()
        {
            if(pending.Count>0)
            {
                // Wait until the completed garages, paths and hedges are in physics.
                // Resolve the whole batch together when residents appear or a plot changes hands.
                Physics.SyncTransforms();
                foreach(var site in pending)
                    if(site.yard && site.yard.gameObject.activeInHierarchy) Settle(site.yard,site.lot,site.seed);
                pending.Clear();
            }
            var player=SidPlayer.I;
            if (!player || !SidGame.I || !SidGame.I.Started) return;
            bool outside=!player.InInterior;
            var vehicle=SidVehicle.Inside;
            var eye=vehicle ? vehicle.transform.position : player.transform.position;
            float dt=Time.deltaTime;
            if(outside && Time.time>=nextVisit && lawns.Count>0 && birds.Count<3)
            {
                nextVisit=Time.time+Random.Range(5.5f,11.5f);
                for(int i=0;i<lawns.Count;i++)
                {
                    int index=nextLawn++%lawns.Count; var lawn=lawns[index];
                    if(!lawn.yard || !lawn.yard.gameObject.activeInHierarchy) continue;
                    float dist=(lawn.point-eye).sqrMagnitude;
                    if(dist<12 || dist>38*38 || birds.Exists(b=>(lawn.point-b.start).sqrMagnitude<30)) continue;
                    var bird=SidStreetFrontage.Prop((lawn.seed&1)==0?"GardenRobin":"GardenSparrow",transform,Vector3.zero).transform;
                    bird.SetPositionAndRotation(lawn.point,Quaternion.Euler(0,lawn.seed%360,0));
                    var left=SidStreetFrontage.Prop("GardenBirdWing",bird,new Vector3(-.064f,.16f,0)).transform;
                    var right=SidStreetFrontage.Prop("GardenBirdWing",bird,new Vector3(.064f,.16f,0)).transform;
                    left.localScale=new Vector3(-1,1,1);
                    birds.Add(new Bird{body=bird,left=left,right=right,start=lawn.point,wait=Random.Range(8f,17f)});
                    break;
                }
            }
            for(int i=birds.Count-1;i>=0;i--)
            {
                var b=birds[i]; b.time+=dt;
                if(!outside || b.flight>=2.9f || (eye-b.body.position).sqrMagnitude>65*65)
                { Destroy(b.body.gameObject);birds.RemoveAt(i);continue; }
                if(b.flight==0 && ((eye-b.start).sqrMagnitude<4.4f*4.4f || b.time>b.wait))
                {
                    b.heading=b.start-eye;b.heading.y=0;
                    if(b.heading.sqrMagnitude<.01f)b.heading=b.body.forward;
                    b.heading.Normalize();b.flight=.001f;
                    b.body.rotation=Quaternion.LookRotation(b.heading);
                }
                float wings=68;
                if(b.flight>0)
                {
                    b.flight+=dt;
                    b.body.position=b.start+b.heading*(b.flight*(3.2f+b.flight))+Vector3.up*(b.flight*2.9f);
                    wings=7+Mathf.Sin(b.flight*32)*43;
                }
                else
                {
                    float hop=Mathf.Max(0,Mathf.Sin(b.time*2.7f)-.71f);
                    b.body.position=b.start+b.body.forward*(Mathf.Sin(b.time*.7f)*.2f)+Vector3.up*(hop*.30f);
                }
                b.left.localRotation=Quaternion.Euler(0,0,wings);b.right.localRotation=Quaternion.Euler(0,0,-wings);
            }
        }
    }
}
