using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    public static class SidneyMeshyExpansion
    {
        const string Dir="Assets/Sidney/Expansion/", Prefabs=Dir+"Prefabs/";
        static readonly string[] Ids={"poppy","hazel","finn","cedar","buddy","roadtrip","harborboat","cottage"};
        static readonly Color[] CarPaint={Color.white,new Color(1.65f,.65f,.55f),new Color(.55f,.95f,1.7f),new Color(1.75f,1.45f,.65f),new Color(1.35f,.65f,1.55f)};
        static readonly Color[] BoatPaint={Color.white,new Color(2.1f,.75f,.55f),new Color(.85f,1.35f,.7f),new Color(2,1.5f,.6f)};
        static readonly List<string> Report=new List<string>();

        public static void InstallAndBuild() { Install(); SidneyGameBuilder.PlayerOnly(); }

        [MenuItem("Sidney Harbor/Import Meshy town expansion")]
        public static void Install()
        {
            Report.Clear(); Directory.CreateDirectory(Prefabs); Directory.CreateDirectory(Dir+"Materials");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach(var id in Ids) BuildAsset(id);
            var scene=EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity",OpenSceneMode.Single);
            var old=GameObject.Find("Meshy town expansion"); if(old)Object.DestroyImmediate(old);
            var root=new GameObject("Meshy town expansion").transform;
            InstallCar(); InstallBoats(); InstallCottage(root); InstallPeople(root); InstallDog(root);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Reports/Sidney/MeshyExpansion");
            File.WriteAllLines("Reports/Sidney/MeshyExpansion/installation.txt",Report);
            Debug.Log("MESHY_EXPANSION installed: "+string.Join("; ",Report));
        }

        static void BuildAsset(string id)
        {
            string path=Dir+id+"/"+id+".fbx";
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=(ModelImporter)AssetImporter.GetAtPath(path);
            bool human=SidExpansionNeighbors.Ids.Contains(id);
            importer.importNormals=ModelImporterNormals.Import; importer.importTangents=ModelImporterTangents.CalculateMikk;
            importer.meshCompression=ModelImporterMeshCompression.Off; importer.isReadable=false;
            foreach(var pair in importer.GetExternalObjectMap())importer.RemoveRemap(pair.Key);
            if(id=="cottage")
            {
                string[] names={"plaster","roof","wood","stone","garden","flowers"};
                Color[] colors={new Color(.84f,.72f,.53f),new Color(.14f,.30f,.31f),new Color(.32f,.16f,.07f),new Color(.44f,.47f,.42f),new Color(.24f,.43f,.16f),new Color(.70f,.30f,.33f)};
                for(int i=0;i<names.Length;i++)
                {
                    var m=Material("cottage_"+names[i],"Standard");m.color=colors[i];m.SetFloat("_Glossiness",.18f);
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material),m.name),m);
                }
            }
            else
            {
                int variants=id=="roadtrip"?CarPaint.Length:id=="harborboat"?BoatPaint.Length:1;
                for(int i=0;i<variants;i++)
                {
                    var m=Material(id+"_"+i,variants>1?"Sidney/Meshy Paint":"Standard");
                    m.SetTexture("_MainTex",Texture(id,"basecolor",true));
                    m.SetTexture("_BumpMap",Texture(id,"normal",false,true));
                    m.SetTexture("_MetallicGlossMap",Texture(id,"metallic_smoothness",false));
                    if(variants>1)m.SetColor("_Paint",id=="roadtrip"?CarPaint[i]:BoatPaint[i]);
                    else {m.color=Color.white;m.SetFloat("_GlossMapScale",1);m.EnableKeyword("_NORMALMAP");m.EnableKeyword("_METALLICGLOSSMAP");}
                    EditorUtility.SetDirty(m);
                    if(i==0)importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material),id+"_Original"),m);
                }
            }
            if(human)
            {
                var transforms=AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<Transform>(true);
                var bones=new List<HumanBone>();
                foreach(string humanName in HumanTrait.BoneName)
                {
                    var t=transforms.FirstOrDefault(x=>x.name==humanName.Replace(" ",""));if(!t)continue;
                    var b=new HumanBone {boneName=t.name,humanName=humanName};b.limit.useDefaultValues=true;bones.Add(b);
                }
                var hd=importer.humanDescription;hd.human=bones.ToArray();
                hd.skeleton=transforms.Select(t=>new SkeletonBone{name=t.name,position=t.localPosition,rotation=t.localRotation,scale=t.localScale}).ToArray();
                hd.upperArmTwist=hd.lowerArmTwist=hd.upperLegTwist=hd.lowerLegTwist=.5f;hd.armStretch=hd.legStretch=.05f;
                importer.humanDescription=hd;importer.animationType=ModelImporterAnimationType.Human;importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;
            }
            else importer.animationType=ModelImporterAnimationType.None;
            importer.SaveAndReimport();
            int count=id=="roadtrip"?CarPaint.Length:id=="harborboat"?BoatPaint.Length:1;
            for(int i=0;i<count;i++)
            {
                var instance=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                instance.name=id+(count>1?"_"+i:"");
                PrefabUtility.UnpackPrefabInstance(instance,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
                if(human)ConfigurePerson(instance,id,path);
                if(id=="roadtrip")ConfigureWheelPivots(instance);
                foreach(var r in instance.GetComponentsInChildren<Renderer>())
                {
                    if(id!="cottage")r.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>(Dir+"Materials/"+id+"_"+i+".mat");
                    r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                    if(id=="harborboat")r.shadowCastingMode=ShadowCastingMode.Off;
                }
                PrefabUtility.SaveAsPrefabAsset(instance,Prefabs+instance.name+".prefab");Object.DestroyImmediate(instance);
            }
            Report.Add(id+": imported "+count+" prefab(s)"+(human?", valid humanoid":""));
        }
        static Material Material(string name,string shader)
        {
            string path=Dir+"Materials/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh=Shader.Find(shader);if(!sh)throw new Exception("Missing shader "+shader);
            if(!m){m=new Material(sh){name=name};AssetDatabase.CreateAsset(m,path);}m.shader=sh;m.enableInstancing=true;EditorUtility.SetDirty(m);return m;
        }
        static Texture2D Texture(string id,string suffix,bool srgb,bool normal=false)
        {
            string path=Dir+id+"/"+id+"_"+suffix+".png";
            var ti=(TextureImporter)AssetImporter.GetAtPath(path);
            bool dirty=ti.textureType!=(normal?TextureImporterType.NormalMap:TextureImporterType.Default) || ti.sRGBTexture!=srgb || ti.maxTextureSize!=2048 || ti.textureCompression!=TextureImporterCompression.CompressedHQ || !ti.mipmapEnabled;
            if(dirty){ti.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;ti.sRGBTexture=srgb;ti.maxTextureSize=2048;ti.textureCompression=TextureImporterCompression.CompressedHQ;ti.mipmapEnabled=true;ti.alphaSource=TextureImporterAlphaSource.FromInput;ti.alphaIsTransparency=false;ti.SaveAndReimport();}
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        static void ConfigurePerson(GameObject go,string id,string path)
        {
            var avatar=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
            if(!avatar || !avatar.isHuman || !avatar.isValid)throw new Exception("Invalid humanoid: "+id);
            var a=go.GetComponent<Animator>()??go.AddComponent<Animator>();a.avatar=avatar;
            a.runtimeAnimatorController=AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SidneyCharacters.ControllerPath);a.applyRootMotion=false;a.cullingMode=AnimatorCullingMode.CullUpdateTransforms;
            var c=go.AddComponent<SidCharacter>();c.castId=id;c.displayName=SidCast.Get(id).first;c.animator=a;
            if(SidneyCharacters.Clips().TryGetValue("Idle_Loop",out var idle))
            {
                AnimationMode.StartAnimationMode();AnimationMode.BeginSampling();AnimationMode.SampleAnimationClip(go,idle,.4f);AnimationMode.EndSampling();
                float bottom=float.PositiveInfinity;
                foreach(var skin in go.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var baked=new Mesh();skin.BakeMesh(baked);foreach(var v in baked.vertices)bottom=Mathf.Min(bottom,skin.transform.TransformPoint(v).y);Object.DestroyImmediate(baked);
                }
                AnimationMode.StopAnimationMode();
                if(float.IsInfinity(bottom)||Mathf.Abs(bottom)>.4f)throw new Exception(id+" invalid ground offset "+bottom);
                c.standingHeightOffset=.005f-bottom;
            }
            foreach(var skin in go.GetComponentsInChildren<SkinnedMeshRenderer>()){skin.quality=SkinQuality.Bone4;skin.localBounds=new Bounds(Vector3.up*.75f,Vector3.one*2.4f);}
        }
        static void ConfigureWheelPivots(GameObject go)
        {
            foreach(var name in new[]{"Wheel_FL","Wheel_FR","Wheel_RL","Wheel_RR"})
            {
                var mesh=go.GetComponentsInChildren<Transform>().First(t=>t.name==name);mesh.name=name+"_geometry";
                var pivot=new GameObject(name).transform;pivot.SetParent(go.transform,false);pivot.position=mesh.position;
                mesh.SetParent(pivot,true);
            }
        }
        static GameObject Spawn(string id,Transform parent)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs+id+".prefab");if(!prefab)throw new Exception("Missing prefab "+id);
            var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab);go.transform.SetParent(parent,false);return go;
        }
        static void ClearVisuals(GameObject go)
        {
            if(PrefabUtility.IsPartOfPrefabInstance(go))PrefabUtility.UnpackPrefabInstance(go,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
            foreach(var r in go.GetComponentsInChildren<Renderer>(true))Object.DestroyImmediate(r);
            foreach(var f in go.GetComponentsInChildren<MeshFilter>(true))Object.DestroyImmediate(f);
            foreach(Transform child in go.transform.Cast<Transform>().ToArray())
                if(!child.GetComponentInChildren<SidInteractable>(true))Object.DestroyImmediate(child.gameObject);
        }
        static void InstallCar()
        {
            var car=Object.FindObjectsByType<SidVehicle>(FindObjectsSortMode.None).First(v=>v.playerCar);
            ClearVisuals(car.gameObject);var visual=Spawn("roadtrip_0",car.transform);visual.name="Meshy road-trip car";
            foreach(var t in car.GetComponentsInChildren<Transform>(true))t.gameObject.layer=2;
            car.wheels=new[]{"Wheel_FL","Wheel_FR","Wheel_RL","Wheel_RR"}.Select(n=>visual.GetComponentsInChildren<Transform>().First(t=>t.name==n)).ToArray();
            car.halfExtents=new Vector3(.89f,.65f,1.75f);car.wheelBase=2.06f;car.wheelRadius=.335f;
            var bc=car.GetComponent<BoxCollider>();bc.center=new Vector3(0,1.01f,0);bc.size=new Vector3(1.83f,2.03f,3.5f);
            car.door.label="Your road-trip car";
            var traffic=Object.FindAnyObjectByType<SidTraffic>();traffic.carPrefabs=Enumerable.Range(0,CarPaint.Length).Select(i=>AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs+"roadtrip_"+i+".prefab")).ToArray();
            var taxi=Object.FindAnyObjectByType<SidTaxi>();if(taxi)taxi.taxiPrefab=traffic.carPrefabs[3];
            // Replace parked car visuals too, retaining their existing collision objects.
            int parked=0;
            foreach(var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t=>t.name=="parked_car" || System.Text.RegularExpressions.Regex.IsMatch(t.name,"^car_[0-9]+$")).ToArray())
            {
                ClearVisuals(t.gameObject);Spawn("roadtrip_"+(parked++%CarPaint.Length),t);
                var collider=t.GetComponent<BoxCollider>();if(collider){collider.center=new Vector3(0,1.01f,0);collider.size=new Vector3(1.83f,2.03f,3.5f);}
            }
            Report.Add("player car, 5 traffic colours, yellow taxis, "+parked+" parked cars replaced");
        }
        static void InstallBoats()
        {
            int n=0;
            var boats=Object.FindObjectsByType<SidSailing>(FindObjectsSortMode.None);
            foreach(var b in boats)
            {
                if(b.name.StartsWith("boat_sail"))continue;
                ClearVisuals(b.gameObject);Spawn("harborboat_"+(n++%BoatPaint.Length),b.transform);
            }
            // Moored copies use the existing marina positions and mooring layout.
            var layout=(Dictionary<string,object>)SidneyJson.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_layout.json").text);
            var moorings=layout.L("props").Cast<Dictionary<string,object>>().Where(p=>p.S("id")=="boat").ToArray();
            int retained=0;
            foreach(var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t=>!t.GetComponentInParent<SidSailing>() && (t.name=="boat" || t.name=="boat_small" || System.Text.RegularExpressions.Regex.IsMatch(t.name,"^boat_(fishing|cruiser|small_[012]|ferry|kayak)$"))).ToArray())
            {
                if(t.name=="boat")
                {
                    var original=moorings.OrderBy(p=>(p.V3("pos")-t.position).sqrMagnitude).FirstOrDefault();
                    if(original!=null && original.F("variant")==1){retained++;continue;}
                }
                ClearVisuals(t.gameObject);var boat=Spawn("harborboat_"+(n++%BoatPaint.Length),t);
                if(t.name.StartsWith("boat_small"))boat.transform.localScale=Vector3.one*.62f;
            }
            Report.Add(retained+" original moored sailboats retained");
            Report.Add(n+" fishing boats installed; "+boats.Count(b=>b.name.StartsWith("boat_sail"))+" original sailing boats retained");
        }
        static readonly Vector3 CottageFront=new Vector3(-175.9f,.2f,-114.83f);
        static void InstallCottage(Transform root)
        {
            var old=Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.None).FirstOrDefault(t=>t.name=="cozy_cottage_9"&&Vector3.Distance(t.position,new Vector3(-176.4f,.1f,-114.83f))<2);
            if(!old)throw new Exception("Expected cottage lot was not found; stop rather than overlap an unknown building.");
            old.gameObject.SetActive(false);
            var house=Spawn("cottage",root);house.name="Hazel's seaside cottage";
            house.transform.SetPositionAndRotation(new Vector3(-180.15f,.16f,-114.83f),Quaternion.Euler(0,90,0));house.transform.localScale=Vector3.one*.85f;
            // The original occupied lot is reused. A carving box keeps the existing navmesh clear.
            var bounds=new Bounds(Vector3.up*3.1f,new Vector3(9.55f,6.2f,10));
            var box=house.AddComponent<BoxCollider>();box.center=bounds.center;box.size=bounds.size;
            var obstacle=house.AddComponent<NavMeshObstacle>();obstacle.shape=NavMeshObstacleShape.Box;obstacle.center=box.center;obstacle.size=box.size;obstacle.carving=true;
            var sign=new GameObject("Cottage welcome").AddComponent<SidInteractable>();sign.transform.SetParent(root);sign.transform.position=CottageFront+new Vector3(.8f,.8f,0);
            sign.kind=SidKind.Landmark;sign.id="hazel_cottage";sign.label="Hazel's seaside cottage";sign.verb="Look at";sign.radius=2.5f;
            Report.Add("Hazel's cottage placed on existing residential lot; temporary colours; exterior only");
        }
        static void InstallPeople(Transform root)
        {
            Vector3[] homes={new Vector3(-125,.2f,-16),CottageFront+Vector3.right,new Vector3(-24,.2f,-8),new Vector3(-150,.2f,12)};
            for(int i=0;i<SidExpansionNeighbors.Ids.Length;i++)
            {
                string id=SidExpansionNeighbors.Ids[i];var go=Spawn(id,root);go.transform.position=homes[i];
                var agent=go.AddComponent<NavMeshAgent>();agent.radius=.27f;agent.height=1.55f;agent.speed=1.25f;agent.obstacleAvoidanceType=ObstacleAvoidanceType.LowQualityObstacleAvoidance;agent.enabled=false;
                var npc=go.AddComponent<SidNPC>();npc.castId=id;npc.body=go.GetComponent<SidCharacter>();npc.agent=agent;npc.homeDoor=homes[i];
                var talk=new GameObject("Talk").AddComponent<SidInteractable>();talk.transform.SetParent(go.transform,false);talk.transform.localPosition=Vector3.up;
                talk.kind=SidKind.Npc;talk.id=id;talk.label=SidCast.Get(id).first;talk.verb="Talk";talk.radius=2.3f;npc.talkPoint=talk;
                var col=go.AddComponent<CapsuleCollider>();col.height=1.5f;col.radius=.24f;col.center=Vector3.up*.75f;
            }
            Report.Add("Poppy, Hazel, Finn and Cedar added as scheduled, talkable neighbours");
        }
        static void InstallDog(Transform root)
        {
            var dog=Spawn("buddy",root);dog.name="Buddy";dog.transform.position=new Vector3(-108,.4f,-89.5f);
            var agent=dog.AddComponent<NavMeshAgent>();agent.radius=.23f;agent.height=.9f;agent.speed=2.8f;agent.acceleration=5;agent.angularSpeed=250;agent.stoppingDistance=1;agent.enabled=false;
            var buddy=dog.AddComponent<SidBuddy>();buddy.agent=agent;
            var it=new GameObject("Pet Buddy").AddComponent<SidInteractable>();it.transform.SetParent(dog.transform,false);it.transform.localPosition=Vector3.up*.55f;
            it.kind=SidKind.Pet;it.id="buddy";it.label="Buddy";it.verb="Pet / ask to follow";it.radius=2.3f;buddy.interactable=it;
            Report.Add("Buddy placed outside player's home with pet / follow / stay interaction");
        }
    }
}
