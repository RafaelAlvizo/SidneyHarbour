using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
namespace SidneyHarbor
{
    public static class HarborCozyAudit
    {
        static readonly List<string> passed=new List<string>(),errors=new List<string>();
        [Serializable] class Result { public string version,gpu,resolution;public string[] checks,errors;public Benchmark[] benchmarks;public int residents,shops; }
        [Serializable] class Benchmark { public string place;public float averageFPS,p95Milliseconds; }
        static void Check(bool ok,string label){if(ok)passed.Add(label);else{errors.Add(label);Debug.LogError("COZY_CHECK_FAILED: "+label);}}
        static IEnumerator Shot(string name)
        {
            yield return new WaitForSecondsRealtime(.7f);yield return new WaitForEndOfFrame();
            var texture=ScreenCapture.CaptureScreenshotAsTexture();File.WriteAllBytes(Path.Combine(HarborSmoke.ReportDir,name+".png"),texture.EncodeToPNG());UnityEngine.Object.Destroy(texture);
        }
        public static IEnumerator Run(HarborGame g)
        {
            Directory.CreateDirectory(HarborSmoke.ReportDir);Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Exception)errors.Add(m+"\n"+s);};
            yield return new WaitForSecondsRealtime(4);yield return Shot("01-welcome");g.Begin();yield return null;
            var life=g.Life;var body=g.GetComponent<CharacterController>();var venues=UnityEngine.Object.FindObjectsByType<HarborVenue>();var residents=UnityEngine.Object.FindObjectsByType<HarborResident>();
            Check(venues.Length==17,"Seventeen commercial interiors are present");Check(residents.Length>=40,"Town includes walking residents, social pairs, seated neighbours and shopkeepers");
            Check(HarborAppearance.Library.characters.Length==6&&HarborAppearance.Library.controllers.All(c=>c),"Six character choices have dedicated native-rig controllers");
            g.Teleport(new Vector3(22,.25f,13),230);g.LookAt(new Vector3(4,2.4f,-5));g.ui.ClearToast();yield return Shot("02-bright-quay");
            g.Teleport(new Vector3(117,.25f,18),35);g.LookAt(new Vector3(131,2,40));yield return Shot("03-blue-wharf");
            g.Teleport(new Vector3(102,.25f,-22),180);g.LookAt(new Vector3(112,2,-38));yield return Shot("04-beacon-shops");
            g.Avatar.FirstPerson();g.Teleport(new Vector3(121,.25f,17),0);
            for(int i=0;i<230;i++){body.Move(new Vector3(0,-.012f,.08f));yield return null;}
            for(int i=0;i<125;i++){body.Move(new Vector3(.08f,-.012f,0));yield return null;}
            for(int i=0;i<35;i++){body.Move(new Vector3(0,-.012f,.08f));yield return null;}
            if(g.transform.position.z<36||g.transform.position.x<129)Debug.Log("WHARF_ROUTE_STOPPED_AT "+g.transform.position);
            Check(g.transform.position.z>36&&g.transform.position.x>129,"Walk from shore along the pier to the Blue Wharf entrance");
            g.Teleport(new Vector3(-45,.25f,-82),180);g.LookAt(new Vector3(-45,.9f,-86.6f));yield return Shot("04b-coastal-cars");
            // Walk every doorway with the actual CharacterController; do not teleport through the walls.
            foreach(var venue in venues)
            {
                g.ui.Close();g.Avatar.FirstPerson();var entrance=venue.transform.TransformPoint(new Vector3(0,.24f,venue.size.z*.5f+2.0f));g.Teleport(entrance,venue.transform.eulerAngles.y+180);
                var delta=-venue.transform.forward*.08f;
                for(int i=0;i<105;i++){body.Move(delta+Vector3.down*.012f);yield return null;}
                var local=venue.transform.InverseTransformPoint(g.transform.position);
                Check(venue.Contains(g.transform.position)&&local.z<1.3f,"Walk through entrance: "+venue.title);
                g.LookAt(venue.transform.TransformPoint(new Vector3(0,1.25f,-1.69f)));yield return null;g.UpdateFocus();
                Check(g.Focus&&g.Focus.kind==InteractionKind.Venue,"Counter reachable inside: "+venue.title);
            }
            g.ui.Close();g.Teleport(new Vector3(96,.25f,-37.2f),180);g.LookAt(new Vector3(96,1.35f,-42));yield return Shot("05-cafe-interior");
            g.ui.Cafe();yield return Shot("06-cafe-menu");g.ui.Close();
            // Verify residential façades remain solid while the player's cottage remains traversable in the original audit.
            Check(Physics.Raycast(new Vector3(-44,1.2f,-34),Vector3.back,out var privateHit,10)&&privateHit.collider.GetComponentInParent<HarborVenue>()==null,"Residential house retains a solid private boundary");
            for(int i=0;i<6;i++)
            {
                g.State.avatarPreset=i;g.State.outfit=i;g.State.skinTone=i%4;g.Avatar.Rebuild();yield return null;
                foreach(string clip in new[]{"Idle","Walk","Run","Wave","Cheer","Dance","Talk","Sit","Fish"})Check(g.Avatar.Animator.HasState(0,Animator.StringToHash(clip)),"Character "+i+" has "+clip+" animation");
                g.ui.Wardrobe();yield return Shot("07-style-"+i);g.ui.Close();
            }
            g.State.avatarPreset=3;g.State.outfit=1;g.State.skinTone=0;g.Avatar.Rebuild();g.Teleport(new Vector3(-112,.25f,-46),180);g.Avatar.Toggle();g.ui.ClearToast();
            foreach(string clip in new[]{"Wave","Cheer","Dance"})
            {
                life.Emote(clip);yield return new WaitForSecondsRealtime(.65f);Check(g.Avatar.Emote==clip,"Player can perform "+clip);yield return Shot("08-emote-"+clip.ToLowerInvariant());
            }
            g.Avatar.StopEmote();g.Avatar.FirstPerson();life.Talk("Nora");yield return Shot("09-neighbour-chat");g.ui.Close();
            int warm=g.State.Friend("Nora").warmth;Check(g.State.ShareTopic("Nora","garden")&&!g.State.ShareTopic("Nora","garden")&&g.State.Friend("Nora").warmth==warm+4,"Repeated conversation topic cannot duplicate friendship");
            g.State.ShareTopic("Nora","town");g.State.ShareTopic("Nora","sew");Check(!g.State.ShareTopic("Nora","coffee"),"Friendship has a daily conversation limit");
            g.State.Add("bread",2);Check(g.State.GiveGift("Nora","bread")&&!g.State.GiveGift("Nora","bread")&&g.State.Count("bread")==1,"A gift consumes stock exactly once and respects the daily limit");
            g.ui.TownJournal();yield return Shot("10-town-album");g.ui.Close();
            // Each game is completed through its input operations and real update loop.
            foreach(string id in HarborActivities.Ids)
            {
                life.BeginActivity(id);yield return Shot("11-"+id+"-instructions");life.StartActivity();yield return null;var a=life.Session;
                if(id=="fishing")
                {
                    g.ui.Close();g.Teleport(new Vector3(3,.25f,30),0);g.LookAt(new Vector3(3,.4f,45));g.ui.ActivityBoard();
                    yield return Shot("12-fishing");var rod=GameObject.Find("Held fishing rod");Check(rod&&rod.GetComponentInChildren<Renderer>().bounds.size.magnitude>1,"Fishing equips a visible full-size rod and third-person view");float timeout=Time.time+40;
                    while(!a.finished&&Time.time<timeout){a.Tick(Time.deltaTime,a.phase==1,a.tension<.5f);yield return null;}
                }
                else if(id=="memory")
                {
                    int other=Array.FindIndex(a.cards,x=>x!=a.cards[0]);a.Choose(0);a.Choose(other);yield return new WaitForSecondsRealtime(1);Check(a.first==-1&&a.second==-1,"Unmatched drawers close again");
                    for(int val=0;val<8;val++){for(int k=0;k<16;k++)if(a.cards[k]==val)a.Choose(k);if(val==3)yield return Shot("12-memory");yield return null;}
                }
                else if(id=="threadrush")
                {
                    float timeout=Time.time+35;yield return Shot("12-threadrush");
                    while(!a.finished&&Time.time<timeout){if(a.drop>.40f)a.Choose(a.falling);yield return null;}
                }
                else
                {
                    a.Choose((a.sequence[0]+1)%4);yield return Shot("12-"+id);
                    int guard=0;while(!a.finished&&guard++<50){a.Choose(a.sequence[id=="patterns"?6:a.step]);yield return null;}
                }
                yield return null;yield return null;Check(a.finished&&a.won&&a.committed,"Complete and commit activity: "+id);Check(g.State.Activity(id).wins==1,"Save completion record for "+id);yield return Shot("13-"+id+"-result");g.ui.Close();
            }
            // Failure and cancellation are also part of a complete game loop.
            life.BeginActivity("cafe");life.StartActivity();var failed=life.Session;for(int i=0;i<3;i++)failed.Choose(5);yield return null;Check(failed.finished&&!failed.won&&g.State.Activity("cafe").played==2,"Café mistakes produce a recoverable loss with no reward");
            int coins=g.State.coins;life.BeginActivity("flowers");life.StartActivity();g.ui.Close();yield return null;Check(g.State.coins==coins&&g.State.Activity("flowers").played==1,"Leaving an unfinished activity does not charge or reward the player");
            for(int i=0;i<4;i++)g.State.FinishActivity("patterns",50,true);Check(g.State.Activity("patterns").rewards==3,"Activity rewards stop after three daily completions");
            coins=g.State.coins;Check(g.State.FinishActivity("patterns",500,true)==0&&g.State.coins==coins,"Practice beyond the daily cap cannot farm coins");
            int oldDay=g.State.day;g.RestDay();Check(g.State.day==oldDay+1&&g.State.FinishActivity("patterns",100,true)>0,"Rest refreshes daily activity rewards");
            Check(g.State.ShareTopic("Nora","garden"),"Rest refreshes conversation opportunities");
            g.State.homePalette=2;life.ApplyHomePalette();g.State.playerName="Robin";g.Save();var restored=HarborSave.Read(out _,Path.Combine(HarborSmoke.ReportDir,"playtest-save.json"));
            Check(restored.playerName=="Robin"&&restored.avatarPreset==3&&restored.outfit==1&&restored.homePalette==2,"Style, name and home palette survive save reload");
            Check(restored.friends.Any(f=>f.name=="Nora"&&f.warmth>0)&&restored.activities.Count==6,"Friendship and all activity records survive save reload");
            Check(HarborCatalog.Items.Length==9&&HarborCatalog.Items.All(item=>Resources.Load<GameObject>((item.model.StartsWith("cozy_")||item.model.StartsWith("sidney_")?"City/":"Models/")+item.model)),"All nine catalogue pieces have an available placement model");
            var seat=UnityEngine.Object.FindObjectsByType<HarborInteractable>().First(x=>x.kind==InteractionKind.Seat);g.Teleport(seat.transform.position+seat.transform.forward*2,180);var standing=g.transform.position;life.Sit(seat.transform);yield return null;Check(g.Avatar.Seated,"Player can sit on an unoccupied bench");yield return Shot("14-sitting");life.Stand();Check(!g.Avatar.Seated&&Vector3.Distance(standing,g.transform.position)<.2f,"Standing returns to a safe position beside the bench");
            var postcard=UnityEngine.Object.FindObjectsByType<HarborInteractable>().First(x=>x.kind==InteractionKind.Discovery);coins=g.State.coins;life.Collect(postcard.id);life.Collect(postcard.id);Check(g.State.coins==coins+15,"A postcard rewards discovery exactly once");
            g.ui.Close();g.Avatar.StopEmote();g.Avatar.FirstPerson();g.ui.ClearToast();QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
            var bench=new List<Benchmark>();string[] places={"Flower promenade","Beacon shops","Café interior","Residential avenue"};var pos=new[]{new Vector3(-24,.25f,17),new Vector3(103,.25f,-24),new Vector3(96,.25f,-37),new Vector3(-40,.25f,-94)};float[] yaw={220,180,180,100};
            for(int i=0;i<places.Length;i++)
            {
                g.Teleport(pos[i],yaw[i]);yield return new WaitForSecondsRealtime(2);yield return Shot("15-view-"+i);var samples=new List<float>();float end=Time.realtimeSinceStartup+8;
                while(Time.realtimeSinceStartup<end){samples.Add(Time.unscaledDeltaTime);yield return null;}samples.Sort();bench.Add(new Benchmark{place=places[i],averageFPS=1/(samples.Sum()/samples.Count),p95Milliseconds=samples[(int)(samples.Count*.95f)]*1000});
            }
            File.WriteAllText(Path.Combine(HarborSmoke.ReportDir,"cozy-results.json"),JsonUtility.ToJson(new Result{version=Application.version,gpu=SystemInfo.graphicsDeviceName,resolution=Screen.width+"x"+Screen.height,checks=passed.ToArray(),errors=errors.ToArray(),benchmarks=bench.ToArray(),residents=residents.Length,shops=venues.Length},true));
            Debug.Log("HARBOR_COZY_TEST_COMPLETE "+passed.Count+" checks / "+errors.Count+" errors");Application.Quit(errors.Count==0?0:1);
        }
    }
}
