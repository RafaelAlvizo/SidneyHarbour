using UnityEngine;
namespace SidneyHarbor
{
    public class HarborVehicle:MonoBehaviour
    {
        public Vector3[] route;
        public float cruiseSpeed=6.0f,offset;
        public bool parked;
        public float Speed{get;private set;}
        public float DistanceTravelled{get;private set;}
        public bool Yielding{get;private set;}
        float[] lengths;float total,distance,scan;bool obstacle;Transform[] wheels;
        AudioSource engine;
        static HarborGame player;
        static readonly RaycastHit[] hits=new RaycastHit[12];
        void Start()
        {
            if(!player)player=FindAnyObjectByType<HarborGame>();
            engine=gameObject.AddComponent<AudioSource>();engine.clip=Resources.Load<AudioClip>("Audio/car_idle");engine.loop=true;engine.spatialBlend=1;engine.minDistance=2;engine.maxDistance=35;engine.rolloffMode=AudioRolloffMode.Linear;engine.volume=.4f;engine.dopplerLevel=.3f;if(engine.clip)engine.Play();
            var all=GetComponentsInChildren<Transform>();var list=new System.Collections.Generic.List<Transform>();foreach(var t in all)if(t.name.StartsWith("Wheel_"))list.Add(t);wheels=list.ToArray();
            if(parked||route==null||route.Length<3)return;
            lengths=new float[route.Length];for(int i=0;i<route.Length;i++){lengths[i]=Vector3.Distance(route[i],route[(i+1)%route.Length]);total+=lengths[i];}
            distance=Mathf.Repeat(offset,total);Place();
        }
        Vector3 PointAt(float position)
        {
            float d=Mathf.Repeat(position,total);int i=0;while(i<lengths.Length-1&&d>lengths[i]){d-=lengths[i];i++;}
            return Vector3.Lerp(route[i],route[(i+1)%route.Length],d/Mathf.Max(.01f,lengths[i]));
        }
        void Place()
        {
            transform.position=PointAt(distance);transform.rotation=Quaternion.LookRotation((PointAt(distance+2)-PointAt(distance-.5f)).normalized);
        }
        void Update()
        {
            if(parked||lengths==null||!player||!player.Started||player.ui.Page=="pause"||player.ui.Page=="settings")return;
            scan-=Time.deltaTime;
            if(scan<=0)
            {
                scan=.08f;obstacle=false;
                var origin=transform.position+Vector3.up*.8f+transform.forward*2.5f;
                int n=Physics.BoxCastNonAlloc(origin,new Vector3(.95f,.65f,.15f),transform.forward,hits,transform.rotation,6f+Speed*.6f,(1<<8)|(1<<9)|(1<<10),QueryTriggerInteraction.Ignore);
                for(int i=0;i<n;i++)if(!hits[i].transform.IsChildOf(transform)){obstacle=true;break;}
                // The raised promenade crossing has a predictable pedestrian phase.
                if(Mathf.Abs(transform.position.z+26)<5&&Mathf.Abs(transform.position.x)<13&&Mathf.Repeat(Time.time,24)>16)obstacle=true;
            }
            if(engine){engine.pitch=.85f+Speed*.045f;engine.volume=.26f+Speed*.035f;}
            Yielding=obstacle;Speed=Mathf.MoveTowards(Speed,obstacle?0:cruiseSpeed,Time.deltaTime*(obstacle?14:1.5f));
            float move=Speed*Time.deltaTime;DistanceTravelled+=move;distance=Mathf.Repeat(distance+move,total);Place();
            foreach(var w in wheels)w.Rotate(transform.right,move*169,Space.World);
        }
    }
}
