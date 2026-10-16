using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in gameplay acceptance tour; never touches the player's saves.</summary>
    public sealed class SidExpansionAudit : MonoBehaviour
    {
        string folder; int failures, errors; readonly List<string> checks=new List<string>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot(){if(Environment.GetCommandLineArgs().Contains("-sidneyExpansionAudit"))new GameObject("Expansion audit").AddComponent<SidExpansionAudit>();}
        void Awake()
        {
            folder=Path.GetFullPath(Path.Combine(Application.dataPath,"..","..","..","Reports","Sidney","ExpansionAudit"));Directory.CreateDirectory(folder);
            Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Error||t==LogType.Exception){errors++;checks.Add("ERROR "+m);}};
            StartCoroutine(Run());
        }
        void Check(bool ok,string label){checks.Add((ok?"PASS ":"FAIL ")+label);if(!ok)failures++;File.WriteAllLines(Path.Combine(folder,"checks.txt"),checks);}
        Button Button(string label)=>SidUI.RootRT.GetComponentsInChildren<Button>().LastOrDefault(b=>b.GetComponentsInChildren<Text>().Any(t=>t.text==label));
        void CameraAt(Vector3 pos,Vector3 target,float fov=48){SidCamera.I.Shot(pos,target,fov);SidCamera.I.transform.position=pos;SidCamera.I.transform.LookAt(target);SidCamera.I.cam.fieldOfView=fov;}
        Vector3 Ground(Vector3 position)=>UnityEngine.AI.NavMesh.SamplePosition(position,out var hit,1,UnityEngine.AI.NavMesh.AllAreas)?hit.position:position;
        IEnumerator Capture(string name,float delay=.5f)
        {
            yield return new WaitForSecondsRealtime(delay);
            // Windows skips the swap-chain render for a hidden window. Explicitly
            // render the real game camera and canvas to a texture for this audit.
            var cam=SidCamera.I.cam;var canvas=SidUI.Root;var mode=canvas.renderMode;var canvasCamera=canvas.worldCamera;var distance=canvas.planeDistance;
            var previous=cam.targetTexture;var active=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=cam;canvas.planeDistance=1;
            cam.targetTexture=rt;Canvas.ForceUpdateCanvases();cam.Render();RenderTexture.active=rt;
            var t=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);t.ReadPixels(new Rect(0,0,t.width,t.height),0,0);t.Apply();
            var pixels=t.GetPixels32();int bright=0;for(int i=0;i<pixels.Length;i+=97)if(pixels[i].r+pixels[i].g+pixels[i].b>30)bright++;
            Check(bright>pixels.Length/970,name+" capture contains rendered pixels");File.WriteAllBytes(Path.Combine(folder,name+".png"),t.EncodeToPNG());Destroy(t);
            cam.targetTexture=previous;RenderTexture.active=active;canvas.renderMode=mode;canvas.worldCamera=canvasCamera;canvas.planeDistance=distance;RenderTexture.ReleaseTemporary(rt);
        }
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            var game=SidGame.I;game.NewGame("Expansion verification",new SidLook());yield return new WaitForSecondsRealtime(6);
            var player=SidPlayer.I;var world=SidWorld.I;world.clockRunning=false;SidSave.State.minutes=10*60;world.SetWeatherChoice(1);
            Check(player.body.castId=="hero_explorer","original textured Alex remains playable");
            player.Teleport(new Vector3(-8,.4f,52),0);yield return new WaitForSecondsRealtime(1);
            var neighbours=SidNPC.All.Where(n=>SidExpansionNeighbors.Ids.Contains(n.castId)).ToArray();
            Check(neighbours.Length==4,"four new neighbours are present");
            int ni=0;
            foreach(var npc in neighbours)
            {
                var a=npc.body.animator;Check(npc.person!=null&&npc.agent.enabled&&npc.agent.isOnNavMesh,npc.castId+" has dialogue, schedule and navigation");
                a.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                Check(a&&a.isHuman&&a.avatar.isValid&&a.runtimeAnimatorController,npc.castId+" has valid animated humanoid");
                var skin=npc.GetComponentInChildren<SkinnedMeshRenderer>();Check(skin&&skin.sharedMaterial.mainTexture&&skin.sharedMaterial.GetTexture("_BumpMap"),npc.castId+" original textures assigned");
                npc.agent.enabled=false;npc.enabled=false;npc.transform.SetPositionAndRotation(Ground(new Vector3(-11+ni++*1.65f,.3f,49)),Quaternion.identity);
                npc.body.Sit(false);npc.body.Kneel(false);a.SetFloat("Speed",0);a.Play("Locomotion",0,0);
                game.Interact(npc.talkPoint);yield return new WaitForSecondsRealtime(.3f);Check(SidDialogue.IsOpen,npc.castId+" interaction opens conversation");SidDialogue.Close();
                var leg=a.GetBoneTransform(HumanBodyBones.LeftUpperLeg);var rotation=leg.localRotation;float turn=0,until=Time.realtimeSinceStartup+1.3f;
                while(Time.realtimeSinceStartup<until){npc.body.Move(1.5f);turn=Mathf.Max(turn,Quaternion.Angle(rotation,leg.localRotation));yield return null;}
                Check(turn>8,npc.castId+" walk animation moves legs ("+turn.ToString("F1")+" degrees)");
                until=Time.realtimeSinceStartup+1;while(Time.realtimeSinceStartup<until){npc.body.Move(0);yield return null;}
            }
            player.Teleport(new Vector3(-16,.4f,52),0);
            foreach(var npc in neighbours)
            {
                npc.transform.rotation=Quaternion.identity;
                CameraAt(npc.transform.position+new Vector3(0,.85f,2.9f),npc.transform.position+Vector3.up*.8f,38);
                yield return Capture("neighbour-"+npc.castId,.5f);
            }
            CameraAt(new Vector3(-8.6f,2.3f,57),new Vector3(-8.6f,1.05f,49),45);yield return Capture("new-neighbours",1.2f);
            var buddy=FindAnyObjectByType<SidBuddy>();Check(buddy&&buddy.GetComponentsInChildren<Transform>().Any(t=>t.name=="Dog_Tail"),"Buddy has supplied mesh and fitted tail rig");
            if(buddy)
            {
                player.Teleport(buddy.transform.position+Vector3.forward*2,180);yield return new WaitForSecondsRealtime(.6f);
                game.Interact(buddy.interactable);Check(buddy.Following,"pet interaction asks Buddy to follow");
                var start=buddy.transform.position;player.Teleport(start+Vector3.forward*7,0);yield return new WaitForSecondsRealtime(4);
                Check(Vector3.Distance(start,buddy.transform.position)>.6f,"Buddy follows along navigation mesh");
                game.Interact(buddy.interactable);Check(!buddy.Following,"second interaction asks Buddy to stay");
                buddy.agent.enabled=false;buddy.transform.SetPositionAndRotation(Ground(new Vector3(-3,.3f,49)),Quaternion.identity);
                CameraAt(buddy.transform.position+new Vector3(1.1f,1,2.5f),buddy.transform.position+Vector3.up*.5f,40);yield return Capture("buddy");
            }
            var car=SidVehicle.Player;Check(car&&car.wheels.Length==4&&car.GetComponentsInChildren<Renderer>().Any(r=>r.sharedMaterial.shader.name=="Sidney/Meshy Paint"),"player car replaced, textured and four wheels connected");
            car.Stage(new Vector3(-250,.2f,2.6f),90);player.Teleport(car.transform.position-car.transform.right*2,0);
            CameraAt(car.transform.position+car.transform.forward*5-car.transform.right*4+Vector3.up*2.8f,car.transform.position+Vector3.up*.85f,44);yield return Capture("your-new-car");
            game.Interact(car.door);Check(SidVehicle.Driving==car&&player.InVehicle,"car door enters the new car");
            var carStart=car.transform.position;var wheelStart=car.wheels[0].localRotation;car.TestDrive(1,0,2.2f);yield return new WaitForSecondsRealtime(2.4f);
            Check(Vector3.Distance(carStart,car.transform.position)>1,"new car drives on road");Check(Quaternion.Angle(wheelStart,car.wheels[0].localRotation)>2,"supplied wheels rotate while driving");
            yield return Capture("car-driving",.1f);yield return new WaitForSecondsRealtime(6);car.Exit();Check(!SidVehicle.Driving&&!player.InVehicle,"car stops and player can exit");
            var traffic=FindAnyObjectByType<SidTraffic>();Check(traffic&&traffic.carPrefabs.Length==5&&traffic.carPrefabs.All(p=>p.name.StartsWith("roadtrip_")),"traffic uses all five imported paint variants");
            Check(FindAnyObjectByType<SidTaxi>().taxiPrefab.name=="roadtrip_3","taxi service uses yellow imported car");
            var parked=FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t=>t.name=="parked_car").ToArray();
            Check(parked.Length>20 && parked.All(t=>t.GetComponentsInChildren<Renderer>().All(r=>r.sharedMaterial.shader.name=="Sidney/Meshy Paint")),"all separate parked cars use supplied model");
            // Show the actual installed variants together for a visual paint-mask review.
            var display=new List<GameObject>();
            for(int i=0;i<traffic.carPrefabs.Length;i++){var v=Instantiate(traffic.carPrefabs[i],new Vector3(-260+i*4.1f,.15f,2.6f),Quaternion.Euler(0,150,0));display.Add(v);}
            CameraAt(new Vector3(-250,11,23),new Vector3(-251,1,2.6f),52);yield return Capture("car-colours");foreach(var d in display)Destroy(d);
            var boats=FindObjectsByType<SidSailing>(FindObjectsSortMode.None);var imported=boats.Where(b=>b.GetComponentsInChildren<Renderer>().Any(r=>r.sharedMaterial&&r.sharedMaterial.shader.name=="Sidney/Meshy Paint")).ToArray();
            Check(imported.Length>=8,"new fishing boats replace motorboat fleet");Check(boats.Count(b=>b.name.StartsWith("boat_sail"))>=4,"original sailboats retained");
            if(imported.Length>0)
            {
                var b=imported[0];var start=b.transform.position;yield return new WaitForSecondsRealtime(1);Check(Vector3.Distance(start,b.transform.position)>.1f,"imported boat follows its sailing route");
                b.enabled=false;b.transform.SetPositionAndRotation(new Vector3(70,world.seaY+.1f,-42),Quaternion.Euler(0,30,0));
                var hull=b.GetComponentInChildren<Renderer>().bounds;Check(hull.min.y<world.seaY&&hull.max.y>world.seaY+1,"boat hull crosses the waterline");
                CameraAt(b.transform.position+new Vector3(9,6,10),b.transform.position+Vector3.up*1.2f,45);yield return Capture("fishing-boat");
            }
            var house=GameObject.Find("Hazel's seaside cottage");Check(house&&house.GetComponent<Collider>()&&house.GetComponent<UnityEngine.AI.NavMeshObstacle>(),"new cottage has collision and navigation obstacle");
            if(house){CameraAt(house.transform.position+new Vector3(15,8,-13),house.transform.position+Vector3.up*2.5f,46);yield return Capture("hazels-cottage");}
            player.Teleport(new Vector3(-8,.4f,52),0);CameraAt(player.transform.position+new Vector3(3,2,5),player.transform.position+Vector3.up*.8f,50);
            SidMenu.ShowPause();yield return null;var weather=Button("Weather");Check(weather,"pause menu exposes Weather");if(weather)weather.onClick.Invoke();yield return Capture("weather-menu");
            var heavy=Button("Heavy rain");Check(heavy,"Weather has Heavy rain button");if(heavy)heavy.onClick.Invoke();yield return null;
            Check(game.Mode==SidGame.GameMode.Paused&&Time.timeScale==0,"choosing weather returns to pause");SidMenu.HidePause();
            // Update 2.0: the menu choice transitions (the grey deck closes first, then the rain sets in)
            var wx=SidWeather.I;Check(wx,"weather state machine is running");wx.TestResetDiagnostics();float waited=0;
            while(!world.HeavyRain&&waited<30){waited+=Time.unscaledDeltaTime;yield return null;}
            Check(world.HeavyRain&&waited>3&&!wx.RainedUnderClearSky,"menu brings heavy rain in gradually, clouds first ("+waited.ToString("0.0")+" s, "+wx.Describe()+")");
            yield return new WaitForSecondsRealtime(2);
            Check(world.rainFx.emission.rateOverTime.constant>2000&&wx.DropsAlive>300,"menu activates heavy rain particles ("+wx.DropsAlive+" drops)");
            var rainShape=world.rainFx.shape;var cam=Camera.main.transform.position;var fxAt=world.rainFx.transform.position;
            Check(world.rainFx.transform.rotation==Quaternion.identity&&rainShape.scale.y<1&&rainShape.position.y>8&&world.rainFx.collision.enabled&&world.rainFx.velocityOverLifetime.y.constantMax<0&&new Vector2(fxAt.x-cam.x,fxAt.z-cam.z).magnitude<13,"rain falls from a flat volume above the camera and stops on roofs and streets");
            yield return Capture("rain-in-game",1);
            Check(SidSave.Load()&&SidSave.State.weatherChoice==3,"weather choice survives save and reload");
            world.StartDay();Check(world.HeavyRain&&wx.Wet>.99f&&wx.Overcast>.95f,"chosen rain persists through a new day");
            player.InInterior=true;yield return null;Check(world.rainFx.emission.rateOverTime.constant==0&&wx.DropsAlive==0&&wx.InRoom,"rain stops emitting indoors");
            Check(world.sun.intensity<.01f&&RenderSettings.fogDensity<.0006f,"a room keeps its own light whatever the weather");player.InInterior=false;
            world.SetWeatherChoice(2);Check(world.rain>.3f&&!world.HeavyRain,"light rain uses gentle intensity");world.SetWeatherChoice(1);yield return null;Check(world.rain==0&&world.rainFx.emission.rateOverTime.constant==0,"sunny clears rain");
            Check(wx.Wet==0&&wx.Puddle==0&&wx.Overcast<.05f,"a sunny day starts dry under an open sky");
            world.SetWeatherChoice(3);wx.TestSetWeather(1,false);wx.TestFastForward(25);
            Check(world.rain==0&&wx.Wet>.5f&&wx.Puddle>.3f,"streets stay wet and puddled for a while after the rain ("+wx.Describe()+")");
            wx.TestFastForward(420);Check(wx.Wet==0&&wx.Puddle==0&&wx.State==SidWeather.Phase.Clear,"and dry out in the end ("+wx.Describe()+")");
            world.SetWeatherChoice(0);Check(Mathf.Abs(world.rain-world.ShowerAt(SidSave.State.Hours%24,out _))<.001f,"Automatic restores planned forecast");
            foreach(var resolution in new[]{new Vector2Int(1280,720),new Vector2Int(1024,768)})
            {
                Screen.SetResolution(resolution.x,resolution.y,false);SidSave.Settings.textScale=1.4f;SidGame.ApplySettings();yield return new WaitForSecondsRealtime(.6f);
                SidMenu.ShowPause();yield return null;Button("Weather")?.onClick.Invoke();yield return new WaitForSecondsRealtime(.4f);Canvas.ForceUpdateCanvases();
                foreach(var fit in FindObjectsByType<SidScreenFit>())
                {var corners=new Vector3[4];((RectTransform)fit.transform).GetWorldCorners(corners);Check(corners.All(p=>p.x>=-1&&p.y>=-1&&p.x<=Screen.width+1&&p.y<=Screen.height+1),"weather menu fits "+resolution);}
                foreach(var label in SidUI.RootRT.GetComponentsInChildren<Text>().Where(t=>t.isActiveAndEnabled&&!t.resizeTextForBestFit&&t.GetComponentInParent<SidScreenFit>()))
                    Check(label.preferredHeight<=label.rectTransform.rect.height+3,"menu text fits: "+label.text.Replace('\n',' '));
                yield return Capture("weather-"+resolution.x+"x"+resolution.y);SidWindows.CloseTop();SidMenu.HidePause();yield return null;
            }
            Check(errors==0,"no runtime errors");checks.Add("RESULT "+(failures==0?"PASS":"FAIL")+" failures="+failures+" errors="+errors);File.WriteAllLines(Path.Combine(folder,"checks.txt"),checks);Application.Quit(failures==0?0:1);
        }
    }
}
