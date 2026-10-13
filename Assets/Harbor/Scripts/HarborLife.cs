using System;
using System.Linq;
using UnityEngine;
namespace SidneyHarbor
{
    public class HarborLife:MonoBehaviour
    {
        public HarborActivitySession Session{get;private set;}
        public string TalkingTo{get;private set;}="";
        public HarborVenue CurrentVenue{get;private set;}
        public int LastReward{get;private set;}
        public HarborGame Game{get;private set;}
        HarborVenue[] venues;HarborResident[] residents;float scan,skyTimer;Vector3 standingPosition;float standingYaw;GameObject fishingRod;Transform fishingHand;
        public string Clock{get{int m=Mathf.FloorToInt(Game.State.townMinutes);return (m/60)+":"+(m%60).ToString("00");}}
        void Start(){Game=GetComponent<HarborGame>();venues=FindObjectsByType<HarborVenue>();residents=FindObjectsByType<HarborResident>();ApplyHomePalette();}
        void Update()
        {
            if(!Game||!Game.Started)return;
            bool paused=Game.ui.Page=="pause"||Game.ui.Page=="settings";
            if(!paused)Game.State.townMinutes=Mathf.Min(1170,Game.State.townMinutes+Time.deltaTime*.42f);
            scan-=Time.deltaTime;if(scan<=0){scan=.35f;CurrentVenue=venues.FirstOrDefault(v=>v.Contains(transform.position));}
            if(Game.ui.Page!="neighbor")TalkingTo="";
            if(Game.ui.Page=="activity"&&Session!=null)
            {
                Session.Tick(Time.deltaTime,Input.GetKeyDown(KeyCode.Space),Input.GetKey(KeyCode.Space)||Game.ui.ActivityHeld);
                if(Session.id=="threadrush")for(int i=0;i<4;i++)if(Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1+i)))Session.Choose(i);
                if(Session.finished&&!Session.committed)
                {
                    Session.committed=true;LastReward=Game.State.FinishActivity(Session.id,Session.score,Session.won);Game.Save();if(Session.won)Game.Sound("reward");else Game.Sound("click");Game.ui.ActivityResult();
                }
                else Game.ui.RefreshActivity();
            }
            else if(fishingRod){Destroy(fishingRod);Game.Avatar.StopEmote();}
            skyTimer-=Time.deltaTime;if(skyTimer<=0&&!paused)
            {
                skyTimer=5;float afternoon=Mathf.InverseLerp(900,1170,Game.State.townMinutes);
                RenderSettings.sun.color=Color.Lerp(new Color(1,.97f,.90f),new Color(1,.87f,.69f),afternoon*.65f);
                RenderSettings.sun.intensity=Mathf.Lerp(1.45f,1.22f,afternoon);
            }
        }
        public void OpenVenue(string type)
        {
            if(type=="supplies")Game.ui.Supplies();else if(type=="furniture")Game.ui.Catalogue(true);else if(type=="market")Game.ui.Market();else if(type=="wardrobe")Game.ui.Wardrobe();else if(type=="games")Game.ui.ActivityHub();else if(type=="flowers")BeginActivity("flowers");else Game.ui.Cafe();
        }
        void LateUpdate()
        {
            if(!Game||!fishingRod||Game.ui.Page!="activity"||!fishingHand)return;
            Game.RefreshActivityView();fishingRod.transform.position=fishingHand.position;
            var forward=Game.view.transform.forward;forward.y=0;forward.Normalize();
            fishingRod.transform.rotation=Quaternion.LookRotation(forward)*Quaternion.Euler(42,0,0);
        }
        public void BeginActivity(string id)
        {
            if(!HarborActivities.Ids.Contains(id))return;
            Session=new HarborActivitySession(id,Game.State.day*7919+Game.State.Activity(id).played*313+id.Length*17);LastReward=0;Game.ui.ActivityIntro();
        }
        public void StartActivity()
        {
            if(Session==null)return;Session.Start();Game.ui.ActivityBoard();
            if(Session.id=="fishing")
            {
                Game.Avatar.PlayEmote("Fish",86400);
                Game.RefreshActivityView();
                var hand=Game.Avatar.Animator.GetComponentsInChildren<Transform>().FirstOrDefault(t=>t.name=="hand_r");var prefab=Resources.Load<GameObject>("City/sidney_fishing_rod");
                if(hand&&prefab){fishingHand=hand;fishingRod=Instantiate(prefab);fishingRod.name="Held fishing rod";fishingRod.transform.position=hand.position;}
            }
        }
        public void Talk(string name){TalkingTo=name;Game.ui.Neighbor(name);}
        public void Emote(string id)
        {
            Game.ui.Close();Game.Avatar.PlayEmote(id,id=="Dance"?8:3);
            foreach(var r in residents)if(Vector3.Distance(r.transform.position,transform.position)<5&&r.socialMode<2)r.React(id=="Dance"?"Cheer":"Wave",3);
        }
        public void Sit(Transform bench)
        {
            if(Game.Avatar.Seated){Stand();return;}standingPosition=transform.position;standingYaw=Game.view.transform.eulerAngles.y;
            var p=bench.position+bench.forward*.20f;Game.Teleport(p,bench.eulerAngles.y);Game.Avatar.Face(bench.eulerAngles.y);Game.Avatar.SetSeat(true);Game.ui.Toast("A little time by the sea. Press E or move to stand up.");
        }
        public void Stand(){if(!Game.Avatar.Seated)return;Game.Avatar.SetSeat(false);Game.Teleport(standingPosition,standingYaw);}
        public void Collect(string id)
        {
            if(Game.State.Discover(id)){Game.Save();Game.Sound("reward");Game.ui.Toast("Sidney postcard collected. +15 coins  ·  "+Game.State.discoveries.Count+" / 5 places discovered");}
            else Game.ui.Toast("You already have this postcard. Find the others around town.");
        }
        public void ApplyHomePalette()
        {
            if(!Game)Game=GetComponent<HarborGame>();Color[] c={new Color(.93f,.90f,.78f),new Color(.64f,.83f,.74f),new Color(.71f,.82f,.92f),new Color(.91f,.76f,.75f)};
            foreach(var r in Game.world.GetComponentsInChildren<Renderer>())if(r.name=="Rear wall"||r.name=="Left wall"||r.name=="Right wall")
            {var block=new MaterialPropertyBlock();block.SetColor("_Color",c[Game.State.homePalette]);r.SetPropertyBlock(block);}
        }
    }
}
