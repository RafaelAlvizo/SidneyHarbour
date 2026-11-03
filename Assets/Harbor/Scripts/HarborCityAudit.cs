using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
namespace SidneyHarbor
{
    public static class HarborCityAudit
    {
        static List<string> passed=new List<string>(),errors=new List<string>();
        [Serializable] class Result{public string[] checks,errors;public int residents,vehicles;public string gpu,resolution;public float averageFPS,p95Milliseconds;public Benchmark[] benchmarks;}
        [Serializable] class Benchmark{public string district;public float averageFPS,p95Milliseconds;}
        static void Check(bool ok,string label){if(ok)passed.Add(label);else{errors.Add(label);Debug.LogError("CITY_CHECK_FAILED: "+label);}}
        static IEnumerator Shot(string id){yield return new WaitForSecondsRealtime(1);yield return new WaitForEndOfFrame();var t=ScreenCapture.CaptureScreenshotAsTexture();File.WriteAllBytes(Path.Combine(HarborSmoke.ReportDir,id+".png"),t.EncodeToPNG());UnityEngine.Object.Destroy(t);}
        public static IEnumerator Run(HarborGame g)
        {
            Directory.CreateDirectory(HarborSmoke.ReportDir);Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Exception)errors.Add(m);};
            yield return new WaitForSecondsRealtime(4);g.Begin();yield return null;
            var residents=UnityEngine.Object.FindObjectsByType<HarborResident>();var cars=UnityEngine.Object.FindObjectsByType<HarborVehicle>();
            Check(residents.Length>=24,"Town contains walkers, seated residents and conversation pairs");Check(cars.Length==8,"Two traffic lanes have eight vehicles");
            Check(g.Avatar.Animator.avatar&&g.Avatar.Animator.avatar.isValid,"Player has a valid animation rig");
            Check(residents.All(r=>r.animator&&r.animator.avatar&&r.animator.avatar.isValid),"All residents have valid animation rigs");
            g.Teleport(new Vector3(-38,.2f,-18),110);yield return new WaitForSecondsRealtime(3);yield return Shot("city-01-avenue");
            Check(residents.Where(r=>r.socialMode==0).Any(r=>r.DistanceTravelled>2),"Pedestrians travel along their sidewalk routes");Check(cars.All(c=>c.DistanceTravelled>1),"Traffic moves along both routes");
            g.Teleport(new Vector3(0,.2f,-90),0);g.Avatar.Toggle();yield return new WaitForSecondsRealtime(.2f);Check(g.Avatar.ThirdPerson&&g.Avatar.CameraDistance>1,"Third-person view pulls camera behind the player in open space");yield return Shot("city-02-third-person");
            g.ui.ClearToast();g.Teleport(new Vector3(-112,.2f,-45),180);g.LookAt(new Vector3(-112,1.4f,-52));yield return Shot("city-03-park");
            g.Avatar.FirstPerson();g.Teleport(new Vector3(-112,.2f,-49.5f),180);g.LookAt(new Vector3(-112,1.3f,-52));yield return null;g.UpdateFocus();Check(g.Focus&&g.Focus.kind==InteractionKind.Neighbor,"Neighbor can be reached through normal interaction ray");
            var nora=residents.First(r=>r.residentName=="Nora");var hand=nora.GetComponentsInChildren<Transform>().First(t=>t.name=="hand_r");var first=hand.position;yield return new WaitForSecondsRealtime(.37f);Check(Vector3.Distance(first,hand.position)>.005f,"Conversation clip animates the resident skeleton");
            g.ui.Neighbor("Nora");yield return Shot("city-04-neighbor");g.State.picnicAccepted=true;g.ui.Close();
            g.Teleport(new Vector3(109,.3f,-39.2f),180);g.LookAt(new Vector3(109,1.25f,-41.69f));yield return Shot("city-05-market-street");g.UpdateFocus();Check(g.Focus&&g.Focus.kind==InteractionKind.Venue&&g.Focus.id=="market","Fresh market has an accessible counter");
            g.ui.Market();yield return Shot("city-06-market");g.Purchase("vegetables",24,2);g.Purchase("bread",8);Check(g.State.Count("vegetables")==2&&g.State.Count("bread")==1,"Market purchases supply picnic ingredients");g.ui.Close();
            Check(g.State.Cook()&&g.State.Count("picnic")==1&&g.State.Count("bread")==0,"Cooking consumes ingredients and creates a picnic");Check(!g.State.Cook(),"Cooking cannot duplicate a picnic without ingredients");Check(g.State.DeliverPicnic()&&!g.State.DeliverPicnic(),"Neighborhood errand pays exactly once");
            g.Teleport(new Vector3(111,.2f,-110),165);g.Avatar.Toggle();yield return Shot("city-07-mariner-gardens");
            g.Avatar.FirstPerson();g.Teleport(new Vector3(-45,.2f,-96),200);yield return Shot("city-08-residential-street");
            g.Teleport(new Vector3(139,.2f,18),350);yield return Shot("city-09-working-harbor");
            g.Teleport(new Vector3(-97.6f,.2f,14.8f),0);g.LookAt(new Vector3(-100,1,16.5f));yield return Shot("city-10-seated-neighbor");
            // A vehicle must brake for a person in its lane, then resume after they leave.
            var car=cars.First(c=>c.Speed>1&&Mathf.Abs(c.transform.forward.z)>.95f&&c.transform.position.z<-45&&c.transform.position.z>-145);
            var block=car.transform.position+car.transform.forward*8;block.y=.2f;g.Teleport(block,0);yield return new WaitForSecondsRealtime(2.3f);Check(car.Yielding&&car.Speed<.2f,"Traffic yields to the player instead of driving through them");
            g.Teleport(new Vector3(0,.2f,-100),0);yield return new WaitForSecondsRealtime(2);Check(car.Speed>.5f,"Traffic resumes when its path is clear");
            g.Avatar.Toggle();g.Teleport(new Vector3(-12,.3f,-8),270);yield return null;Check(g.Avatar.CameraDistance<3.6f,"Third-person camera retracts against cottage walls");yield return Shot("city-11-interior-camera");
            g.Teleport(new Vector3(-40,.2f,-186),45);g.Save();var restored=HarborSave.Read(out _,Path.Combine(HarborSmoke.ReportDir,"playtest-save.json"));Check(restored.picnicDelivered&&restored.thirdPerson&&restored.position.z<-180,"New district position, camera preference and errand survive saving");
            g.ui.Map();yield return Shot("city-12-city-map");g.ui.Close();g.Teleport(new Vector3(94,.2f,-19),180);g.ui.ClearToast();yield return Shot("city-13-market-walk");g.Avatar.FirstPerson();g.Teleport(new Vector3(-42,.2f,-20),105);yield return new WaitForSecondsRealtime(2);
            QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;var samples=new List<float>();var benchmarks=new List<Benchmark>();
            string[] districts={"Beacon Avenue","Beacon Green","Original quay"};Vector3[] positions={new Vector3(-42,.2f,-20),new Vector3(-112,.2f,-45),new Vector3(4,.2f,28)};float[] angles={105,180,180};
            for(int i=0;i<districts.Length;i++)
            {
                g.Teleport(positions[i],angles[i]);yield return new WaitForSecondsRealtime(1);var local=new List<float>();float end=Time.realtimeSinceStartup+6;
                while(Time.realtimeSinceStartup<end){local.Add(Time.unscaledDeltaTime);yield return null;}local.Sort();samples.AddRange(local);benchmarks.Add(new Benchmark{district=districts[i],averageFPS=1/(local.Sum()/local.Count),p95Milliseconds=local[(int)(local.Count*.95f)]*1000});
            }
            if(!g.Avatar.ThirdPerson)g.Avatar.Toggle();
            g.Teleport(new Vector3(-12,.3f,-8),270);yield return new WaitForSecondsRealtime(1);
            var orbit=new List<float>();float orbitStart=Time.realtimeSinceStartup;
            while(Time.realtimeSinceStartup-orbitStart<6)
            {
                float a=(Time.realtimeSinceStartup-orbitStart)*60*Mathf.Deg2Rad;
                g.LookAt(g.transform.position+Vector3.up*1.5f+new Vector3(Mathf.Sin(a),0,Mathf.Cos(a))*5);
                orbit.Add(Time.unscaledDeltaTime);yield return null;
            }
            orbit.Sort();benchmarks.Add(new Benchmark{district="Cottage camera orbit",averageFPS=1/(orbit.Sum()/orbit.Count),p95Milliseconds=orbit[(int)(orbit.Count*.95f)]*1000});
            samples.Sort();
            var result=new Result{benchmarks=benchmarks.ToArray(),checks=passed.ToArray(),errors=errors.ToArray(),residents=residents.Length,vehicles=cars.Length,gpu=SystemInfo.graphicsDeviceName,resolution=Screen.width+"x"+Screen.height,averageFPS=1/(samples.Sum()/samples.Count),p95Milliseconds=samples[(int)(samples.Count*.95f)]*1000};
            File.WriteAllText(Path.Combine(HarborSmoke.ReportDir,"city-results.json"),JsonUtility.ToJson(result,true));Debug.Log("HARBOR_CITY_TEST_COMPLETE "+passed.Count+" checks / "+errors.Count+" errors");Application.Quit(errors.Count==0?0:1);
        }
    }
}
