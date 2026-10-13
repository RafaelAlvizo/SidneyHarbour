using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor
{
    public static class HarborSmoke
    {
        public static bool Enabled=>Array.IndexOf(Environment.GetCommandLineArgs(),"-harborCozyTest")>=0||Array.IndexOf(Environment.GetCommandLineArgs(),"-harborCityTest")>=0||Array.IndexOf(Environment.GetCommandLineArgs(),"-harborSmoke")>=0||Array.IndexOf(Environment.GetCommandLineArgs(),"-harborInputTest")>=0;
        public static string ReportDir
        {
            get{var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-harborReportDir");return i>=0&&i+1<args.Length?args[i+1]:Path.Combine(Application.persistentDataPath,"Verification");}
        }
        static List<string> checks=new List<string>();static List<string> errors=new List<string>();
        [Serializable] class Result{public int passed;public string[] checks,errors;public float averageFPS,p95Milliseconds;public string gpu,resolution;}
        static void Check(bool value,string name){if(!value){errors.Add(name);Debug.LogError("PLAYTEST_FAILED: "+name);}else checks.Add(name);}
        static IEnumerator Shot(string name)
        {
            yield return null;yield return null;yield return new WaitForEndOfFrame();
            var frame=ScreenCapture.CaptureScreenshotAsTexture();
            if(name=="01-main-menu"){var pixels=frame.GetPixels32();int lit=0;for(int i=0;i<pixels.Length;i+=97)if(pixels[i].r+pixels[i].g+pixels[i].b>45)lit++;Check(lit>pixels.Length/970,"Player window renders visible pixels");}
            File.WriteAllBytes(Path.Combine(ReportDir,name+".png"),frame.EncodeToPNG());UnityEngine.Object.Destroy(frame);
            yield return new WaitForSecondsRealtime(.25f);
        }
        public static IEnumerator Run(HarborGame g)
        {
            Directory.CreateDirectory(ReportDir);Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Exception)errors.Add(m);};
            yield return new WaitForSecondsRealtime(3);yield return Shot("01-main-menu");
            g.Begin();yield return null;
            g.Teleport(new Vector3(-19.2f,.25f,.8f),180);g.LookAt(new Vector3(-19.2f,1.35f,-1.5f));yield return null;g.UpdateFocus();
            Check(g.Focus&&g.Focus.kind==InteractionKind.Mail,"Mailbox is reachable by interaction ray");
            g.ui.Letter();yield return Shot("02-welcome-letter");g.Welcome();Check(g.State.coins==160&&g.State.welcomeRead,"Welcome gift paid once");g.Welcome();Check(g.State.coins==160,"Welcome gift duplicate rejected");
            g.Teleport(new Vector3(8,.3f,15.4f),180);g.LookAt(new Vector3(8,1.5f,13));yield return null;g.UpdateFocus();Check(g.Focus&&g.Focus.kind==InteractionKind.Board,"Noticeboard reachable by ray");
            g.Accept();yield return Shot("03-commission");g.ui.Close();
            g.Teleport(new Vector3(0,.3f,-7.1f),180);g.LookAt(new Vector3(0,1.25f,-9.69f));yield return null;g.UpdateFocus();Check(g.Focus&&g.Focus.kind==InteractionKind.Venue&&g.Focus.id=="supplies","Fabric shop reachable by ray");g.ui.Supplies();yield return Shot("04-supplies");
            g.Purchase("linen",36,2);g.Purchase("thread",9);Check(g.State.CanCraft&&g.State.coins==115,"Commission supplies purchased");g.ui.Close();
            g.Teleport(new Vector3(-16,.3f,.8f),180);var body=g.GetComponent<CharacterController>();
            for(int i=0;i<150;i++){body.Move(new Vector3(0,-.01f,-.045f));yield return null;}
            Check(g.AtHome&&g.transform.position.z<-4.5f,"Cottage door can be walked through with collision");
            g.Teleport(new Vector3(-18.8f,.3f,-8.1f),180);g.LookAt(new Vector3(-19,1.1f,-10.7f));yield return null;g.UpdateFocus();Check(g.Focus&&g.Focus.kind==InteractionKind.Sewing,"Sewing desk reachable by ray");yield return Shot("05-cottage");
            g.StartQuilt();Check(!g.BeginSewing(),"Incomplete pattern rejected");
            for(int y=0;y<5;y++)for(int x=0;x<5;x++){g.SelectedFabric=QuiltRules.ColorAt(x,y,g.State.commissions);g.PaintTile(y*5+x);}
            yield return Shot("06-patchwork");Check(g.BeginSewing(),"Complete patchwork advances to sewing");yield return Shot("07-sewing");
            while(g.Stitches<12){while(g.Needle<.46f||g.Needle>.54f)yield return null;g.Sew();yield return new WaitForSecondsRealtime(.4f);}
            Check(g.State.quiltReady&&g.State.Count("linen")==0&&g.State.Count("thread")==0,"Sewing completes quilt and consumes materials");yield return Shot("08-finished-quilt");
            g.Deliver();Check(g.State.coins==275&&g.State.commissions==1,"Finished quilt delivered for coins");g.ui.Close();
            g.Teleport(new Vector3(14,.3f,-7.1f),180);g.LookAt(new Vector3(14,1.25f,-9.69f));yield return null;g.UpdateFocus();Check(g.Focus&&g.Focus.kind==InteractionKind.Venue&&g.Focus.id=="furniture","Furniture shop reachable by ray");g.ui.Catalogue(true);yield return Shot("09-furniture-shop");
            g.Purchase("rug",65);g.Purchase("plant",40);g.ui.Close();g.Teleport(new Vector3(-17.8f,.3f,-6.4f),0);
            var rug=HarborCatalog.Find("rug");var p=new Vector3(-18.4f,.185f,-7.1f);Check(g.CanPlace(rug,p,0),"Furniture accepts clear floor");
            Check(!g.CanPlace(rug,new Vector3(-16,.185f,-4.5f),0),"Furniture keeps front doorway clear");Check(!g.CanPlace(rug,new Vector3(-10,.185f,-7),0),"Furniture cannot leave cottage bounds");
            Check(g.State.Place("rug",p,0,out var placed),"Owned rug placement changes inventory");g.SpawnFurniture(placed);
            Check(!g.State.Place("rug",p,0,out _),"Cannot place a second copy without owning it");
            g.State.Place("plant",new Vector3(-17.9f,.185f,-8.3f),0,out var plant);g.SpawnFurniture(plant);
            g.Teleport(new Vector3(-15.5f,.3f,-5.7f),225);g.LookAt(new Vector3(-18.4f,.6f,-8.0f));yield return Shot("10-decorated-cottage");
            g.Save();var restored=HarborSave.Read(out _,Path.Combine(ReportDir,"playtest-save.json"));Check(restored.furniture.Count==2&&restored.firstDelivered&&restored.coins==170,"Full gameplay progress survives save reload");
            g.ui.Journal();yield return Shot("11-journal");g.ui.Map();yield return Shot("12-map");g.ui.Pause();yield return Shot("13-pause");g.ui.Settings();yield return Shot("14-settings");g.ui.Close();
            g.Teleport(new Vector3(4,.2f,28),180);g.LookAt(new Vector3(-6,3,-5));yield return new WaitForSecondsRealtime(2);yield return Shot("15-harbor-view");
            QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;var samples=new List<float>();float end=Time.realtimeSinceStartup+15;
            while(Time.realtimeSinceStartup<end){samples.Add(Time.unscaledDeltaTime);yield return null;}
            samples.Sort();var result=new Result{passed=checks.Count,checks=checks.ToArray(),errors=errors.ToArray(),averageFPS=1/(samples.Sum()/samples.Count),p95Milliseconds=samples[(int)(samples.Count*.95f)]*1000,gpu=SystemInfo.graphicsDeviceName,resolution=Screen.width+"x"+Screen.height};
            File.WriteAllText(Path.Combine(ReportDir,"playtest-results.json"),JsonUtility.ToJson(result,true));Debug.Log("HARBOR_PLAYTEST_COMPLETE "+checks.Count+" checks, "+errors.Count+" failures");Application.Quit(errors.Count==0?0:1);
        }
    }
}
