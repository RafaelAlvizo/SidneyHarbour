using UnityEngine;
namespace SidneyHarbor
{
    /// <summary>Residents follow authored, unobstructed sidewalks with social stops.</summary>
    public class HarborResident:MonoBehaviour
    {
        public string residentName="Neighbor";
        public Vector3[] route;
        public int socialMode; // 0 walk, 1 conversation, 2 seated, 3 seated conversation
        public float walkingSpeed=1.05f;
        public Animator animator;
        public int destination;
        public float DistanceTravelled{get;private set;}
        public bool Walking{get;private set;}
        int state=-1;float pause,avoidTimer;Vector3 avoidance;float reactionUntil,chatterAt;
        public string Bubble{get;private set;}="";public float BubbleUntil{get;private set;}
        public void React(string clip,float duration){if(socialMode>=2)return;reactionUntil=Time.time+duration;Bubble=clip=="Cheer"?"That’s the spirit!":"Hello there!";BubbleUntil=Time.time+3;animator.speed=1;animator.CrossFadeInFixedTime(clip,.2f);state=-1;}
        static HarborGame player;
        static readonly Collider[] neighbors=new Collider[12];
        void Start(){if(!player)player=FindAnyObjectByType<HarborGame>();if(!animator)animator=GetComponentInChildren<Animator>();pause=Random.Range(0,2f);chatterAt=Time.time+Random.Range(8,22);SetAnimation(socialMode==0?0:socialMode+1);}
        void SetAnimation(int value)
        {
            if(value==state||!animator)return;state=value;
            string clip=value==1?"Walk":value==2?"Talk":value==3?"Sit":"SitTalk";
            if(value==0)clip="Idle";
            animator.speed=value==1?walkingSpeed/1.45f:1;animator.CrossFadeInFixedTime(clip,.3f,0,Random.Range(0f,.8f));
        }
        void Update()
        {
            if(!player||!player.Started||player.ui.Page=="pause"||player.ui.Page=="settings")return;
            if(Time.time>chatterAt&&!player.IsModal&&(player.transform.position-transform.position).sqrMagnitude<49)
            {
                chatterAt=Time.time+Random.Range(18,35);BubbleUntil=Time.time+3.8f;
                string[] words=socialMode>=2?new[]{"What a lovely spot.","I could watch the boats all day.","There’s room to slow down here."}:socialMode==1?new[]{"Shall we get a coffee?","I’ll see you by the water.","Those flowers are beautiful."}:new[]{"Good morning!","Lovely day for a walk.","See you at the café!","Hello, neighbour."};Bubble=words[Random.Range(0,words.Length)];
            }
            if(Time.time<reactionUntil){Walking=false;return;}
            if(player.Life&&player.Life.TalkingTo==residentName){Walking=false;if(socialMode<2){SetAnimation(2);var look=player.transform.position-transform.position;look.y=0;if(look.sqrMagnitude>.01f)transform.rotation=Quaternion.Slerp(transform.rotation,Quaternion.LookRotation(look),Time.deltaTime*4);}return;}
            float distance=(player.transform.position-transform.position).sqrMagnitude;
            if(distance>190*190)return;
            if(socialMode!=0){Walking=false;SetAnimation(socialMode+1);return;}
            if(route==null||route.Length<2)return;
            if(pause>0){pause-=Time.deltaTime;Walking=false;SetAnimation(0);return;}
            var delta=route[destination]-transform.position;delta.y=0;
            if(delta.sqrMagnitude<.25f){destination=(destination+1)%route.Length;pause=Random.Range(.3f,3f);return;}
            var direction=delta.normalized;bool blocked=false;
            if((player.transform.position-transform.position).sqrMagnitude<1.1f)blocked=true;
            avoidTimer-=Time.deltaTime;
            if(avoidTimer<=0)
            {
                avoidTimer=.2f;avoidance=Vector3.zero;
                int n=Physics.OverlapSphereNonAlloc(transform.position+Vector3.up,.7f,neighbors,1<<10,QueryTriggerInteraction.Ignore);
                for(int i=0;i<n;i++)if(neighbors[i].transform!=transform){var away=transform.position-neighbors[i].transform.position;away.y=0;avoidance+=away.normalized*.45f;}
            }
            Walking=!blocked;SetAnimation(Walking?1:0);
            if(Walking)
            {
                var move=(direction+avoidance).normalized*walkingSpeed*Time.deltaTime;
                transform.position+=move;DistanceTravelled+=move.magnitude;
                transform.rotation=Quaternion.Slerp(transform.rotation,Quaternion.LookRotation(direction),Time.deltaTime*5);
            }
        }
    }
}
