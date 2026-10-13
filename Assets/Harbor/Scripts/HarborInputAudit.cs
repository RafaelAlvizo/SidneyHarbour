using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor
{
    // Observes real keyboard and mouse events sent to the player window by Tools/check_input.py.
    // Setup uses an isolated save; no normal player progress is read or written.
    public static class HarborInputAudit
    {
        static HarborGame game;static string stage;static bool failed;static List<string> passed=new List<string>();
        [Serializable] class Snapshot {public string stage,error,page;public float needle;public int stitches,selectedFabric,activityAnswer;public int[] quilt;public string[] passed;}
        static void Publish(string error="") {File.WriteAllText(Path.Combine(HarborSmoke.ReportDir,"input-status.json"),JsonUtility.ToJson(new Snapshot{stage=stage,error=error,page=game.ui.Page,needle=game.Needle,stitches=game.Stitches,activityAnswer=game.Life&&game.Life.Session!=null?game.Life.Session.sequence[6]:0,selectedFabric=game.SelectedFabric,quilt=game.Quilt,passed=passed.ToArray()},true));}
        static IEnumerator Observe(string next,Func<bool> condition,string description,float timeout=35)
        {
            stage=next;Publish();float end=Time.realtimeSinceStartup+timeout;
            while(!condition()&&Time.realtimeSinceStartup<end){Publish();yield return new WaitForSecondsRealtime(.035f);}
            if(!condition()){failed=true;stage="failed";Publish(description);Debug.LogError("INPUT_AUDIT_FAILED: "+description);Application.Quit(1);yield break;}
            passed.Add(description);
        }
        public static IEnumerator Run(HarborGame g)
        {
            game=g;Directory.CreateDirectory(HarborSmoke.ReportDir);yield return new WaitForSecondsRealtime(3);
            yield return Observe("begin",()=>g.Started,"Mouse click starts the game");if(failed)yield break;
            var start=g.transform.position;yield return Observe("walk",()=>Vector3.Distance(start,g.transform.position)>1,"W key moves the character");if(failed)yield break;
            yield return Observe("thirdperson",()=>g.Avatar.ThirdPerson,"V switches to the third-person camera");if(failed)yield break;
            yield return Observe("firstperson",()=>!g.Avatar.ThirdPerson,"V returns to first-person view");if(failed)yield break;
            yield return Observe("journal",()=>g.ui.Page=="journal","Tab opens the journal");if(failed)yield break;
            yield return Observe("map",()=>g.ui.Page=="map","Escape closes a modal and M opens the map");if(failed)yield break;
            yield return Observe("inventory",()=>g.ui.Page=="inventory","I opens the inventory");if(failed)yield break;
            yield return Observe("pause",()=>g.ui.Page=="pause","Escape opens the pause screen");if(failed)yield break;
            yield return Observe("settings",()=>g.ui.Page=="settings","Mouse click opens settings");if(failed)yield break;
            yield return Observe("quality",()=>g.State.quality==0,"Graphics button changes the active preset");if(failed)yield break;
            g.ui.Close();
            yield return Observe("wardrobe",()=>g.ui.Page=="wardrobe","C opens the character styling screen");if(failed)yield break;
            yield return Observe("stylepreset",()=>g.State.avatarPreset==3,"Mouse selects a different character rig and hairstyle");if(failed)yield break;
            yield return Observe("styleoutfit",()=>g.State.outfit==4,"Mouse changes the character's outfit colour");if(failed)yield break;
            yield return Observe("styleskin",()=>g.State.skinTone==2,"Mouse changes skin tone");if(failed)yield break;
            yield return Observe("stylename",()=>g.State.playerName=="rowan","Text input updates the saved player name");if(failed)yield break;
            yield return Observe("emotes",()=>g.ui.Page=="emotes","B opens the emote selection screen");if(failed)yield break;
            yield return Observe("wave",()=>g.Avatar.Emote=="Wave"&&!g.IsModal,"Mouse plays a wave and returns to the world");if(failed)yield break;
            g.Avatar.StopEmote();g.Avatar.FirstPerson();g.Teleport(new Vector3(-112,.2f,-49.5f),180);g.LookAt(new Vector3(-112,1.3f,-52));g.State.Add("bread",1);
            yield return Observe("talk",()=>g.ui.Page=="neighbor","E starts a conversation with the actual neighbour");if(failed)yield break;
            yield return Observe("chat",()=>g.State.conversations.Any(c=>c.player&&c.text=="coffee"),"Typed chat is sent and stored in conversation history");if(failed)yield break;
            yield return Observe("gift",()=>g.ui.Page=="gift","Mouse opens the gift choices");if(failed)yield break;
            yield return Observe("giftbread",()=>g.State.Count("bread")==0&&g.State.Friend("Nora").giftDay==g.State.day,"Mouse gives one owned gift to a neighbour");if(failed)yield break;
            yield return Observe("townalbum",()=>g.ui.Page=="townjournal","J opens the friendship and activity album");if(failed)yield break;
            g.ui.Close();g.Teleport(new Vector3(29,.3f,-7.1f),180);g.LookAt(new Vector3(29,1.25f,-9.69f));
            yield return Observe("club",()=>g.ui.Page=="activities","E reaches the activity counter inside the social club");if(failed)yield break;
            yield return Observe("patternselect",()=>g.ui.Page=="activityintro","Mouse selects Complete the Stitch");if(failed)yield break;
            yield return Observe("patternbegin",()=>g.ui.Page=="activity","Mouse begins the pattern game");if(failed)yield break;
            yield return Observe("patterns",()=>g.ui.Page=="activityresult","Real mouse choices complete five pattern rounds",45);if(failed)yield break;
            yield return Observe("activityresult",()=>!g.IsModal,"Mouse returns from an activity result to the shop interior");if(failed)yield break;
            g.ui.Close();g.Teleport(new Vector3(-19.2f,.25f,.8f),180);g.LookAt(new Vector3(-19.2f,1.35f,-1.5f));
            yield return Observe("mail",()=>g.ui.Page=="letter","E interacts with the actual mailbox collider");if(failed)yield break;
            yield return Observe("letter",()=>g.State.welcomeRead,"Welcome button collects the gift");if(failed)yield break;
            g.State.Accept();g.State.Buy("linen",36,2);g.State.Buy("thread",9);g.Teleport(new Vector3(-18.8f,.3f,-8.1f),180);g.LookAt(new Vector3(-19,1.1f,-10.7f));
            yield return Observe("table",()=>g.ui.Page=="quilt","E opens crafting at the sewing table");if(failed)yield break;
            yield return Observe("patchwork",()=>g.SewingPhase,"Mouse palette and tile clicks complete the patchwork",60);if(failed)yield break;
            yield return Observe("stitch",()=>g.State.quiltReady,"Space key completes twelve timed stitches",65);if(failed)yield break;
            yield return Observe("result",()=>!g.IsModal,"Finished quilt can be packed with the mouse");if(failed)yield break;
            g.State.Add("rug",1);g.Teleport(new Vector3(-17.5f,.3f,-6.4f),0);g.LookAt(new Vector3(-18.9f,.185f,-7.3f));
            yield return Observe("catalogue",()=>g.ui.Page=="catalogue","H opens the cottage catalogue");if(failed)yield break;
            yield return Observe("place",()=>g.Decorating,"Catalogue button enters placement mode");if(failed)yield break;
            yield return Observe("ghost",()=>g.State.furniture.Count==1,"Left click commits a valid furniture preview");if(failed)yield break;
            yield return Observe("placed",()=>g.ui.Page=="furniture","E selects a placed piece of furniture");if(failed)yield break;
            yield return Observe("store",()=>g.State.furniture.Count==0&&g.State.Count("rug")==1,"Store button returns exactly one piece to inventory");if(failed)yield break;
            g.ui.Journal();yield return null;yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(HarborSmoke.ReportDir,"input-verified.png"));yield return new WaitForSecondsRealtime(.4f);
            stage="done";Publish();g.Save();Debug.Log("HARBOR_INPUT_AUDIT_COMPLETE "+passed.Count);Application.Quit(0);
        }
    }
}
