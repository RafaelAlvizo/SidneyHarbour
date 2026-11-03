using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;
using SidneyHarbor;

/// <summary>Reproducible city assembly. The resulting scene is fully editable in Unity.</summary>
public static partial class HarborCityAuthoring
{
    const string Root="Assets/Harbor/";
    static HarborWorld w;
    static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
    static readonly Color[] paints={new Color(.53f,.78f,.68f),new Color(.94f,.80f,.53f),new Color(.91f,.58f,.45f),new Color(.92f,.91f,.81f),new Color(.41f,.66f,.82f)};
    [Serializable] class Scan{public string name,diff,normal,alpha;public bool cutout;}
    [Serializable] class Scans{public Scan[] materials;}
    static Texture2D Tex(string name)
    {
        if(string.IsNullOrEmpty(name))return null;name=Path.GetFileNameWithoutExtension(name);
        var guid=AssetDatabase.FindAssets(name+" t:Texture2D",new[]{Root}).FirstOrDefault();return guid==null?null:AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid));
    }
    static Material Mat(string name,Color color,string surface=null,float scale=1,float gloss=.2f,float metal=0)
    {
        string path=Root+"Materials/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!m){m=new Material(Shader.Find(surface==null?"Standard":"Harbor/Surface"));AssetDatabase.CreateAsset(m,path);}
        m.shader=Shader.Find(surface==null?"Standard":"Harbor/Surface");m.color=color;m.SetFloat("_Glossiness",gloss);m.SetFloat("_Metallic",metal);m.enableInstancing=true;
        if(surface!=null){m.mainTexture=Tex(surface+"_Diffuse");m.SetTexture("_BumpMap",Tex(surface+"_nor_gl"));m.SetFloat("_Scale",scale);m.SetFloat("_BumpStrength",.4f);m.SetFloat("_TextureStrength",.85f);m.SetFloat("_Saturation",.65f);}
        materials[name]=m;EditorUtility.SetDirty(m);return m;
    }
    public static void Prepare()
    {
        AssetDatabase.Refresh();materials.Clear();
        Mat("CityStucco",new Color(.84f,.80f,.69f),"white_plaster_02",.7f);
        Mat("CityBrick",new Color(.77f,.69f,.60f),"brick_wall_04",.7f);
        Mat("CitySandstone",new Color(.84f,.80f,.67f),"sandstone_brick_wall_01",.7f);
        Mat("CityRoof",new Color(.47f,.50f,.50f),"grey_roof_tiles",.65f);
        Mat("CityTrim",new Color(.87f,.85f,.75f));Mat("CityWood",new Color(.55f,.47f,.35f),"wood_floor_deck",.6f);
        Mat("CityIron",new Color(.07f,.085f,.085f),null,1,.5f,.65f);
        Mat("CityGlass",new Color(.14f,.21f,.24f),null,1,.94f,.8f);
        Mat("CityInterior",new Color(.34f,.28f,.20f));Mat("CityPaint",paints[0],null,1,.58f,.30f);
        Mat("CityRubber",new Color(.025f,.029f,.03f));Mat("CityChrome",new Color(.60f,.61f,.59f),null,1,.82f,.95f);
        Mat("CityLight",new Color(.92f,.89f,.73f));Mat("CityTail",new Color(.40f,.03f,.02f));
        Mat("CityFabric",new Color(.77f,.73f,.60f),"denim_fabric",1.5f);Mat("CityLeaf",new Color(.22f,.32f,.12f));
        Mat("CityWater",new Color(.11f,.33f,.37f),null,1,.9f,.2f);
        Mat("CityAsphalt",new Color(.58f,.60f,.59f),"asphalt_02",.25f);
        Mat("CityPavement",new Color(.86f,.84f,.77f),"concrete_pavement",.42f);
        Mat("CityGrass",new Color(.67f,.72f,.49f),"grass_ground",.32f);
        Mat("CityRoadPaint",new Color(.87f,.85f,.73f));
        var terrain=Mat("CityHeadland",Color.white);terrain.shader=Shader.Find("Harbor/Headland");terrain.mainTexture=Tex("grass_ground_Diffuse");terrain.SetTexture("_RockTex",Tex("sandstone_brick_wall_01_Diffuse"));
        for(int i=0;i<paints.Length;i++)Mat("CityFacade"+i,paints[i],"white_plaster_02",.7f);
        foreach(var e in JsonUtility.FromJson<Scans>(File.ReadAllText(Root+"City/ScanMaterials.json")).materials)
        {
            var m=Mat(e.name,Color.white);m.mainTexture=Tex(e.diff);m.SetTexture("_BumpMap",Tex(e.normal));m.EnableKeyword("_NORMALMAP");
            if(e.cutout){m.shader=Shader.Find("Harbor/Foliage");m.SetTexture("_AlphaMap",Tex(e.alpha));m.SetFloat("_Cutoff",.3f);m.renderQueue=2450;}
        }
        // Reuse the original tree's correctly authored alpha and normals.
        foreach(var guid in AssetDatabase.FindAssets("t:Material",new[]{Root+"Materials"})){var m=AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));if(!materials.ContainsKey(m.name))materials[m.name]=m;}
        Mat("ResidentShirt",new Color(.28f,.40f,.38f),"denim_fabric",2);
        Mat("ResidentTrousers",new Color(.20f,.25f,.31f),"denim_fabric",2);
        Mat("ResidentShoes",new Color(.11f,.09f,.075f),null,1,.34f);
        var eyes=Mat("ResidentEyes",Color.white,null,1,.5f);eyes.mainTexture=Tex("T_Eye_Brown");
        var hair=Mat("ResidentHair",new Color(.4f,.29f,.19f));hair.mainTexture=Tex("T_Hair_1_BaseColor");hair.SetTexture("_BumpMap",Tex("T_Hair_1_Normal"));hair.EnableKeyword("_NORMALMAP");
        foreach(string sex in new[]{"Male","Female"})
        {
            var skin=Mat("ResidentSkin"+sex,Color.white,null,1,.28f);skin.mainTexture=Tex(sex=="Male"?"T_Superhero_Male_Ligh":"T_Superhero_Female_Light_BaseColor");skin.SetTexture("_BumpMap",Tex("T_Superhero_"+sex+"_Normal"));skin.EnableKeyword("_NORMALMAP");
        }
        PrepareBrightMaterials();
        foreach(string path in Directory.GetFiles(Root+"Resources/City","*.fbx").Concat(Directory.GetFiles(Root+"Resources/Characters","*.fbx")))
        {
            string asset=path.Replace('\\','/');var importer=(ModelImporter)AssetImporter.GetAtPath(asset);
            foreach(var m in AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Material>())
            {
                string name=m.name;Material replacement=null;
                if(name.StartsWith("ResidentSkin"))replacement=materials["ResidentSkin"+(asset.Contains("Female")?"Female":"Male")];
                else if(materials.TryGetValue(name,out var found))replacement=found;
                else if(name.StartsWith("ResidentShirt"))replacement=materials["ResidentShirt"];
                else if(name.StartsWith("ResidentTrousers"))replacement=materials["ResidentTrousers"];
                else if(name.StartsWith("ResidentShoes"))replacement=materials["ResidentShoes"];
                else if(name.StartsWith("ResidentHair"))replacement=materials["ResidentHair"];
                else if(name.StartsWith("ResidentEyes"))replacement=materials["ResidentEyes"];
                if(replacement)importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material),name),replacement);
            }
            importer.SaveAndReimport();
        }
        BuildAnimator();BuildStyleLibrary();AssetDatabase.SaveAssets();ValidateCharacters();
    }
    static void BuildAnimator()
    {
        foreach(string sex in HarborAppearance.Keys)
        {
            string asset=Root+"Resources/Characters/Resident"+sex+".fbx";var imp=(ModelImporter)AssetImporter.GetAtPath(asset);
            imp.motionNodeName="Armature/root";var clips=imp.defaultClipAnimations;
            foreach(var c in clips){c.loopTime=!(c.name.EndsWith("Wave")||c.name.EndsWith("Cheer")||c.name.EndsWith("Enter")||c.name.EndsWith("Exit")||c.name.EndsWith("PickUp_Table"));c.loopPose=c.loopTime;}
            imp.clipAnimations=clips;imp.SaveAndReimport();
            string path=Root+"Resources/Residents"+sex+".controller";var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if(!controller)controller=AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm=controller.layers[0].stateMachine;foreach(var s in sm.states)sm.RemoveState(s.state);
            var mappings=new Dictionary<string,string>{{"Idle","Idle_Loop"},{"Walk","Walk_Loop"},{"Run","Jog_Fwd_Loop"},{"Talk","Idle_Talking_Loop"},{"Sit","Sitting_Idle_Loop"},{"SitTalk","Sitting_Talking_Loop"},{"Dance","Dance_Loop"},{"Wave","Wave"},{"Cheer","Cheer"},{"Work","PickUp_Table"},{"Fish","Idle_Torch_Loop"},{"SitEnter","Sitting_Enter"},{"SitExit","Sitting_Exit"}};
            var loaded=AssetDatabase.LoadAllAssetsAtPath(asset).OfType<AnimationClip>().Where(c=>!c.name.StartsWith("__preview__")).ToArray();
            foreach(var map in mappings){var clip=loaded.FirstOrDefault(c=>c.name.Split('|').Last()==map.Value);if(!clip)throw new Exception("Animation missing: "+map.Value+" available: "+string.Join(",",loaded.Select(c=>c.name)));var state=sm.AddState(map.Key);state.motion=clip;if(map.Key=="Idle")sm.defaultState=state;}
        }
    }
    static void ValidateCharacters()
    {
        var lines=new List<string>();
        foreach(string sex in new[]{"Male","Female"})
        {
            var obj=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Characters/Resident"+sex));
            var anim=obj.GetComponent<Animator>();anim.runtimeAnimatorController=Resources.Load<RuntimeAnimatorController>("Residents"+sex);anim.applyRootMotion=false;anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;anim.Rebind();
            foreach(string state in new[]{"Idle","Walk","Run","Talk","Sit","SitTalk"})
            {
                anim.Play(state,0,0);anim.Update(.1f);var head=obj.GetComponentsInChildren<Transform>().First(t=>t.name=="Head");var foot=obj.GetComponentsInChildren<Transform>().First(t=>t.name=="foot_l");var hand=obj.GetComponentsInChildren<Transform>().First(t=>t.name=="hand_r");var first=hand.position;anim.Update(.37f);
                if((state=="Idle"||state=="Talk")&&head.position.y<1.35f)throw new Exception("Invalid upright animation pose: "+sex+" "+state);
                lines.Add(sex+" "+state+" head="+head.position+" foot="+foot.position+" handMovement="+Vector3.Distance(first,hand.position)+" clip="+anim.GetCurrentAnimatorClipInfo(0)[0].clip.name);
            }
            UnityEngine.Object.DestroyImmediate(obj);
        }
        File.WriteAllLines("Reports/animation-rig-diagnostics.txt",lines);
    }
    static GameObject Model(string id,Vector3 p,float yaw=0,float scale=1,bool collider=false)
    {
        var prefab=Resources.Load<GameObject>("City/"+id);if(!prefab)throw new Exception("City model missing: "+id);
        var o=new GameObject(id);o.transform.SetParent(w.transform);o.transform.SetPositionAndRotation(p,Quaternion.Euler(0,yaw,0));o.transform.localScale=Vector3.one*scale;
        var visual=(GameObject)PrefabUtility.InstantiatePrefab(prefab);visual.transform.SetParent(o.transform,false);
        if(id=="street_lamp_01"){var pole=o.AddComponent<CapsuleCollider>();pole.radius=.13f;pole.height=5;pole.center=Vector3.up*2.5f;}
        if(id=="park_gazebo")
        {
            var deck=o.AddComponent<BoxCollider>();deck.center=new Vector3(0,.12f,0);deck.size=new Vector3(5.7f,.24f,4.5f);
            foreach(float x in new[]{-2.3f,2.3f})foreach(float z in new[]{-1.7f,1.7f}){var post=o.AddComponent<CapsuleCollider>();post.center=new Vector3(x,1.75f,z);post.height=3.5f;post.radius=.12f;}
            foreach(float z in new[]{-1.7f,1.7f}){var rail=o.AddComponent<BoxCollider>();rail.center=new Vector3(0,.65f,z);rail.size=new Vector3(4.6f,.8f,.12f);}
        }
        if(id=="harbor_headland")foreach(var r in o.GetComponentsInChildren<Renderer>())r.sharedMaterials=r.sharedMaterials.Select(m=>materials["CityHeadland"]).ToArray();
        if(collider){var rs=o.GetComponentsInChildren<Renderer>();Bounds b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);var c=o.AddComponent<BoxCollider>();c.center=o.transform.InverseTransformPoint(b.center);c.size=Quaternion.Inverse(o.transform.rotation)*b.size/scale;c.size=new Vector3(Mathf.Abs(c.size.x),Mathf.Abs(c.size.y),Mathf.Abs(c.size.z));}
        var lod=o.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.009f,o.GetComponentsInChildren<Renderer>())});lod.RecalculateBounds();
        if(lod.size<1.25f){var levels=lod.GetLODs();levels[0].screenRelativeTransitionHeight=.005f;lod.SetLODs(levels);}
        return o;
    }
    static void Box(string name,Vector3 p,Vector3 s,string mat,bool solid=true){w.Box(name,p,s,materials[mat],solid);}
    static void Tree(float x,float z,float scale=.45f)
    {
        var tree=Model("tree_lod",new Vector3(x,0,z),UnityEngine.Random.Range(0,360),scale);
        var c=tree.AddComponent<CapsuleCollider>();c.radius=.35f/scale;c.height=4/scale;c.center=Vector3.up*2/scale;
        Box("Tree soil",new Vector3(x,.03f,z),new Vector3(2.5f,.06f,2.5f),"CityGrass",false);
    }
    static void Building(string id,float x,float z,float angle,int tint)
    {
        var o=Model(id,new Vector3(x,.08f,z),angle,1,false);
        float width=id=="warehouse"?15:id=="shopfront"?12:id=="townhouse"?7.4f:8;
        float depth=id=="warehouse"?13:id=="shopfront"?10:8.4f;
        if(id=="shopfront")ShopCollision(o);
        else{var col=o.AddComponent<BoxCollider>();float height=id.StartsWith("terrace")?8.6f:10;col.center=new Vector3(0,height*.5f,0);col.size=new Vector3(width,height,depth);}
        foreach(var r in o.GetComponentsInChildren<Renderer>()){var mm=r.sharedMaterials;for(int j=0;j<mm.Length;j++)if(mm[j].name=="CityStucco")mm[j]=materials["CityFacade"+(tint%paints.Length)];r.sharedMaterials=mm;}
        if(id=="townhouse"||id.StartsWith("terrace"))
        {
            foreach(float side in new[]{-1f,1f})
            {
                var patch=o.transform.TransformPoint(new Vector3(side*2.35f,-.005f,depth*.5f+2.2f));
                Box("Small front garden",patch,new Vector3(2.5f,.07f,2.6f),"CityGrass",false);
                if((tint+(side<0?1:0))%2==0)Model("shrub_01",patch+Vector3.up*.06f,angle+tint*17,.36f);
            }
            var path=o.transform.TransformPoint(new Vector3(0,.01f,depth*.5f+2.1f));Box("Private garden path",path,new Vector3(1.65f,.09f,3.0f),"CityPavement",false);
        }
    }
    static void Road(float x,float z,float length,bool vertical)
    {
        Box("Asphalt street",new Vector3(x,.023f,z),vertical?new Vector3(10,.045f,length):new Vector3(length,.045f,10),"CityAsphalt");
        for(int side=-1;side<=1;side+=2)
        {
            var p=new Vector3(x,.075f,z)+(vertical?Vector3.right:Vector3.forward)*side*6.5f;
            Box("Pavement",p,vertical?new Vector3(3,.15f,length):new Vector3(length,.15f,3),"CityPavement");
            p=new Vector3(x,.07f,z)+(vertical?Vector3.right:Vector3.forward)*side*5.05f;
            Box("Granite kerb",p,vertical?new Vector3(.18f,.14f,length):new Vector3(length,.14f,.18f),"CitySandstone");
        }
        for(float t=-length/2+3;t<length/2;t+=6)
        {
            float xx=vertical?x:x+t,zz=vertical?z+t:z;
            if((vertical&&(Mathf.Abs(zz+90)<7||Mathf.Abs(zz+26)<7||Mathf.Abs(zz+168)<7))||(!vertical&&Mathf.Abs(Mathf.Abs(xx)-62)<7))continue;
            Box("Lane dash",new Vector3(xx,.050f,zz),vertical?new Vector3(.10f,.007f,2.7f):new Vector3(2.7f,.007f,.10f),"CityRoadPaint",false);
        }
    }
    static void Park(float x,float z,string name)
    {
        Box(name+" lawn",new Vector3(x,.045f,z),new Vector3(57,.09f,49),"CityGrass");
        Box("Park path",new Vector3(x,.10f,z),new Vector3(4,.11f,50),"CityPavement");
        Box("Park path",new Vector3(x,.10f,z),new Vector3(58,.11f,4),"CityPavement");
        Model("park_fountain",new Vector3(x,.15f,z),0,1,true);
        Model("park_gazebo",new Vector3(x-17,.1f,z+14),20,1,false);
        for(int i=0;i<12;i++)Tree(x-25+(i%4)*16,z-20+(i/4)*19,.50f+(i%3)*.04f);
        for(int i=0;i<4;i++)
        {
            var p=new Vector3(x+(i<2?-7:7),.15f,z-10+(i%2)*20);w.Model("painted_wooden_bench",p,i<2?90:-90);
            Model("shrub_01",new Vector3(x-24+i*16,.11f,z-21),i*89,.45f);
        }
        Model("wooden_picnic_table",new Vector3(x+18,.12f,z+14),0,1,true);
        w.Sign(name,new Vector3(x,1.2f,z+25),0,.27f,new Color(.15f,.23f,.18f));
    }
    public static void Build(HarborWorld world,Camera camera,HarborGame game)
    {
        w=world;UnityEngine.Random.InitState(773);
        foreach(string name in new[]{"Back garden wall","West boundary","East boundary"}){var t=w.transform.Find(name);if(t)UnityEngine.Object.DestroyImmediate(t.gameObject);}
        Box("City foundation",new Vector3(0,-.44f,-91),new Vector3(360,.85f,224),"CityPavement");
        Road(0,-26,324,false);Road(0,-90,324,false);Road(0,-168,324,false);Road(-62,-97,152,true);Road(62,-97,152,true);
        // Sidewalk continuity at intersections; narrow openings let pedestrians cross safely.
        foreach(float xx in new[]{-62f,0,62f})for(int k=0;k<8;k++)Box("Pedestrian crossing",new Vector3(xx,.060f,-30+k*1.12f),new Vector3(3.5f,.012f,.56f),"CityRoadPaint",false);
        // Main residential blocks, alternating frontage toward the avenue.
        int count=0;
        foreach(float zz in new[]{-43f,-74f,-108f,-151f,-190f})for(int i=0;i<10;i++)
        {
            float xx=-44+i*9.7f;if(i==4||i==5)continue;
            Building(i%3==0?"terrace_brick":zz==-190?"townhouse":"terrace_stucco",xx,zz,zz==-74||zz==-151?180:0,count++);
        }
        // Peripheral terraces, their fronts overlooking the park and waterside roads.
        foreach(float xx in new[]{-146f,-134f,-122f,-110f,-98f,-86f}){Building("townhouse",xx,-111,0,count++);Building("terrace_brick",xx,-151,180,count++);Building("townhouse",xx,-190,0,count++);}
        foreach(float xx in new[]{83f,96f,109f,122f,135f,148f}){Building("shopfront",xx,-40,0,count++);Building("townhouse",xx,-190,0,count++);}
        foreach(float xx in new[]{-148f,-134f,-120f,-106f,-92f,-78f})Building("shopfront",xx,-9,180,count++);
        Park(-112,-58,"BEACON GREEN");Park(112,-122,"MARINER GARDENS");
        foreach(float x in new[]{-153f,-127f,-100f,-76f,77f,100f,128f,153f})
        {
            Tree(x,10,.45f);w.Model("painted_wooden_bench",new Vector3(x+4,0,16),180);
            Model("street_lamp_01",new Vector3(x,0,17),0,1);
        }
        // The market adds a social destination and an actual supply counter.
        string[] shops={"THE GREEN GROCER","HARBOR BAKERY","FRESH MARKET","BOOKS & COFFEE","MARINER OUTFITTERS","FLOWERS ON THE QUAY"};
        for(int i=0;i<6;i++){float x=83+i*13;w.Sign(shops[i],new Vector3(x,3.5f,-34.4f),0,.22f,w.cream.color);Model("market_stall",new Vector3(x,.15f,-32),0,1,true);}
        var market=new GameObject("Fresh market counter");market.transform.SetParent(w.transform);market.transform.position=new Vector3(109,1.1f,-31.1f);HarborWorld.Interact(market,InteractionKind.Market,"market","Shop at Fresh Market",Vector3.zero,new Vector3(2,1.7f,.4f));
        // Original pantry is now an open, usable business.
        foreach(var it in w.GetComponentsInChildren<HarborInteractable>())if(it.id=="THE HARBOR PANTRY"){it.kind=InteractionKind.Market;it.label="Shop at the Harbor Pantry";}
        foreach(var t in w.GetComponentsInChildren<TextMesh>())if(t.text=="CLOSED FOR THE AFTERNOON")t.text="FRESH PRODUCE  /  LOCAL GOODS";
        var kitchen=new GameObject("Cottage kitchen");kitchen.transform.SetParent(w.transform);kitchen.transform.position=new Vector3(-12.15f,1,-6.5f);HarborWorld.Interact(kitchen,InteractionKind.Kitchen,"kitchen","Prepare a picnic at the kitchen",Vector3.zero,new Vector3(.12f,1,1.8f));
        for(int i=0;i<3;i++){Building("warehouse",93+i*24,4,180,i);w.Sign(new[]{"SIDNEY BOATWORKS","HARBOR FREIGHT","SAILMAKERS"}[i],new Vector3(93+i*24,3, -2.8f),180,.28f,w.cream.color);}
        // A long, protected waterfront and a larger working dock.
        foreach(int side in new[]{-1,1})
        {
            Box("Extended quay",new Vector3(side*110,.015f,13),new Vector3(130,.03f,16),"CityPavement");
            Box("Sea wall extension",new Vector3(side*110,-1.2f,21),new Vector3(130,3,1),"CitySandstone");
            Box("Waterfront coping",new Vector3(side*110,.07f,20.1f),new Vector3(130,.14f,.8f),"CitySandstone");
            if(side<0)w.Box("Water safety boundary",new Vector3(-111,1,20.6f),new Vector3(132,2,.18f),null);
            else {w.Box("Water safety boundary",new Vector3(81.5f,1,20.6f),new Vector3(73,2,.18f),null);w.Box("Water safety boundary",new Vector3(150.5f,1,20.6f),new Vector3(53,2,.18f),null);}
            for(int i=0;i<22;i++){float x=side*(47+i*6);w.Model("bollard",new Vector3(x,0,20));if(side>0&&x>114&&x<124)continue;Box("Quay handrail",new Vector3(x+side*3,.85f,20),new Vector3(6,.05f,.05f),"CityIron",false);}
        }
        Box("Working dock",new Vector3(121,-.02f,34),new Vector3(5,.22f,28),"CityWood");
        for(int i=0;i<65;i++)Box("Dock board",new Vector3(121,.12f,20.2f+i*.43f),new Vector3(5,.06f,.40f),"CityWood",false);
        foreach(int side in new[]{-1,1})
        {
            Box("Dock rail",new Vector3(121+side*2.5f,1.03f,34),new Vector3(.10f,.12f,28),"CityWood");
            for(int i=0;i<10;i++)Box("Dock pile",new Vector3(121+side*2.5f,-.15f,21+i*3),new Vector3(.23f,2.5f,.23f),"CityWood");
            w.Box("Dock safety",new Vector3(121+side*2.6f,1,34),new Vector3(.16f,2,28),null);
        }
        Box("Dock end rail",new Vector3(121,1,48),new Vector3(5,.1f,.1f),"CityWood");w.Box("Dock end safety",new Vector3(121,1,48.1f),new Vector3(5,2,.16f),null);
        w.Sign("HERITAGE WHARF",new Vector3(126,1.2f,18),0,.23f,w.cream.color);
        // Gate is opened only at the dock entry, preserving a safe player boundary.
        Model("dutch_ship_medium",new Vector3(133,-1.4f,36),-25,1);
        for(int i=0;i<6;i++)Model("coast_rocks_02",new Vector3(-167-i*1.2f,-1.4f,27+i*6),i*29,1.4f);
        Model("bus_shelter",new Vector3(25,.16f,-18.7f),180,1,true);
        for(int i=0;i<20;i++)
        {
            float x=-151+i*16;
            Model("street_lamp_01",new Vector3(x,.15f,-19),0,.9f);
            if(i%2==0)Model("street_lamp_01",new Vector3(x,.15f,-97),180,.9f);
            if(i%3==0)Tree(x,-176,.38f);
        }
        for(int i=0;i<10;i++)
        {
            float z=-43-i*13;Model("street_lamp_01",new Vector3(-69,.15f,z),90,.85f);Model("street_lamp_01",new Vector3(69,.15f,z),-90,.85f);
        }
        Model("fire_hydrant",new Vector3(47,.15f,-19),0,1);
        // Landscape edges contain play without invisible interior district barriers.
        Box("Town edge west",new Vector3(-178,1,-90),new Vector3(.6f,2,222),"CitySandstone");
        Box("Town edge east",new Vector3(178,1,-90),new Vector3(.6f,2,222),"CitySandstone");
        Box("Town edge south",new Vector3(0,1,-201),new Vector3(356,2,.6f),"CitySandstone");
        for(int i=0;i<22;i++)Tree(-169+i*16,-198,.55f);
        foreach(var t in w.GetComponentsInChildren<Transform>().Where(t=>t.name=="Distant headland").ToArray())UnityEngine.Object.DestroyImmediate(t.gameObject);
        Model("harbor_headland",new Vector3(-240,-4,310),14,1.3f);Model("harbor_headland",new Vector3(220,-8,370),-21,1.6f);
        foreach(float z in new[]{-58f,-130f})foreach(float x in new[]{-28f,28f})
        {
            Box("Private garden",new Vector3(x,.035f,z),new Vector3(34,.07f,16),"CityGrass");
            for(int k=-1;k<=1;k+=2){Box("Garden boundary",new Vector3(x+k*17,.5f,z),new Vector3(.15f,1,16),"CityWood");Box("Garden boundary",new Vector3(x,.5f,z+k*8),new Vector3(34,1,.15f),"CityWood");}
            Tree(x-10,z,.32f);Tree(x+10,z,.28f);Model("wooden_picnic_table",new Vector3(x,0,z),0,1,true);
        }
        for(int i=0;i<8;i++)
        {
            var parked=Model("cozy_car_"+new[]{"sedan","suv","van","hatchback-sports","delivery","sedan-sports"}[i%6],new Vector3(-45+i*13,.07f,i%2==0?-86.6f:-93.4f),i%2==0?90:-90,1,true);parked.name="Parked car";
        }
        Populate();BuildBright(game);Lighting(camera);Debug.Log("HARBOR_CITY_READY buildings="+count);
    }
    static Vector3[] Loop(float half,float north,float south,bool reverse)
    {
        float radius=8;var pts=new List<Vector3>();var centers=new[]{new Vector2(-half+radius,north-radius),new Vector2(half-radius,north-radius),new Vector2(half-radius,south+radius),new Vector2(-half+radius,south+radius)};
        for(int c=0;c<4;c++)for(int j=0;j<=8;j++){float a=(180-c*90-j*90f/8)*Mathf.Deg2Rad;pts.Add(new Vector3(centers[c].x+Mathf.Cos(a)*radius,.07f,centers[c].y+Mathf.Sin(a)*radius));}
        if(reverse)pts.Reverse();return pts.ToArray();
    }
    static HarborResident Resident(string name,int variant,Vector3 p,float yaw,int social,Vector3[] path=null)
    {
        var root=new GameObject(name);root.transform.SetParent(w.transform);root.transform.SetPositionAndRotation(p,Quaternion.Euler(0,yaw,0));root.layer=10;
        var visual=(GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Characters/Resident"+HarborAppearance.Keys[variant%6]));visual.transform.SetParent(root.transform,false);visual.transform.localRotation=Quaternion.identity;
        var animator=visual.GetComponent<Animator>();if(!animator)animator=visual.AddComponent<Animator>();animator.runtimeAnimatorController=Resources.Load<RuntimeAnimatorController>("Residents"+HarborAppearance.Keys[variant%6]);animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.CullUpdateTransforms;
        HarborAppearance.Dress(visual,variant%6,variant%8,(variant/2)%4);
        var resident=root.AddComponent<HarborResident>();resident.residentName=name;resident.animator=animator;resident.socialMode=social;resident.route=path;resident.walkingSpeed=1.05f+variant*.04f;
        var capsule=root.AddComponent<CapsuleCollider>();capsule.height=1.72f;capsule.radius=.28f;capsule.center=Vector3.up*.86f;
        var it=root.AddComponent<HarborInteractable>();it.kind=InteractionKind.Neighbor;it.id=name;it.label="Talk to "+name;
        return resident;
    }
    static void Populate()
    {
        for(int i=0;i<8;i++)
        {
            var root=new GameObject("Harbor traffic "+i);root.layer=9;root.transform.SetParent(w.transform);
            var model=Model("cozy_car_"+new[]{"sedan","suv","van","hatchback-sports","delivery","sedan-sports"}[i%6],Vector3.zero,0);model.transform.SetParent(root.transform,false);model.transform.localRotation=Quaternion.identity;
            var c=root.AddComponent<BoxCollider>();c.center=Vector3.up*.82f;c.size=new Vector3(1.82f,1.55f,4.6f);
            var car=root.AddComponent<HarborVehicle>();car.route=Loop(i<4?59.5f:64.5f,i<4?-28.5f:-23.5f,i<4?-165.5f:-170.5f,i>=4);car.offset=(i%4)*104;car.cruiseSpeed=5.8f+(i%3)*.6f;
            // Distinct car paints retain shared material assets for batching.
            var paint=Mat("VehiclePaint"+i,HarborAppearance.Colors[i%8],null,1,.75f,.35f);
            foreach(var r in model.GetComponentsInChildren<Renderer>()){var mm=r.sharedMaterials;for(int k=0;k<mm.Length;k++)if(mm[k].name=="CityPaint")mm[k]=paint;r.sharedMaterials=mm;}
        }
        string[] names={"Maya","Theo","June","Noah","Elena","Owen","Isla","Arthur","Lily","Sam","Rosa","Felix","Ada","Ben","Cleo","Jonah"};
        // Loops stay on footpaths and park paths, avoiding doors and street furniture.
        Vector3[][] routes={
            new[]{new Vector3(-36,.1f,6),new Vector3(34,.1f,6),new Vector3(34,.1f,14),new Vector3(-36,.1f,14)},
            new[]{new Vector3(-49,.17f,-18),new Vector3(48,.17f,-18),new Vector3(48,.17f,-17),new Vector3(-49,.17f,-17)},
            new[]{new Vector3(72,.17f,-30.8f),new Vector3(158,.17f,-30.8f),new Vector3(158,.17f,-33.5f),new Vector3(72,.17f,-33.5f)},
            new[]{new Vector3(-71,.17f,-35),new Vector3(-71,.17f,-154),new Vector3(-73,.17f,-154),new Vector3(-73,.17f,-35)}
        };
        for(int i=0;i<16;i++)
        {
            var path=routes[i/4];var p=Vector3.Lerp(path[0],path[1],(i%4+.2f)/4);
            var r=Resident(names[i],(i+1)%6,p,90,0,path);r.destination=1;
        }
        Resident("Nora",1,new Vector3(-112,.16f,-52),90,1);Resident("Elliot",2,new Vector3(-110.6f,.16f,-52),-90,1);
        Resident("Hazel",3,new Vector3(106,.16f,-117),120,1);Resident("Milo",4,new Vector3(107.3f,.16f,-118),-55,1);
        // Seat origins match the animation's chair height; seated poses include a real support.
        for(int i=0;i<4;i++)
        {
            var p=new Vector3(-100+i*28,.02f,16.5f);Model("public_bench",p,180,1,true);
            Resident(new[]{"Beatrice","Finn","Grace","Leo"}[i],i+1,p+new Vector3(0,0,-.20f),180,i%2==0?2:3);
        }
    }
    static void Lighting(Camera camera)
    {
        RenderSettings.sun.transform.rotation=Quaternion.Euler(52,155,0);RenderSettings.sun.intensity=1.45f;RenderSettings.sun.color=new Color(1,.97f,.90f);
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.72f,.78f,.84f);var sh=new SphericalHarmonicsL2();sh.AddAmbientLight(new Color(.60f,.67f,.75f));RenderSettings.ambientProbe=sh;
        var fill=new GameObject("Sky fill light").AddComponent<Light>();fill.type=LightType.Directional;fill.color=new Color(.70f,.82f,1);fill.intensity=.85f;fill.shadows=LightShadows.None;fill.transform.rotation=Quaternion.Euler(45,-35,0);
        RenderSettings.fogDensity=.0018f;RenderSettings.fogColor=new Color(.70f,.77f,.79f);
        var sky=AssetDatabase.LoadAssetAtPath<Material>(Root+"Materials/CitySky.mat");if(!sky){sky=new Material(Shader.Find("Skybox/Panoramic"));AssetDatabase.CreateAsset(sky,Root+"Materials/CitySky.mat");}
        sky.SetTexture("_MainTex",Tex("HarborSky"));sky.SetFloat("_Exposure",1.1f);sky.SetFloat("_Rotation",35);RenderSettings.skybox=sky;
        camera.renderingPath=RenderingPath.DeferredShading;camera.allowHDR=true;
        var layer=camera.gameObject.AddComponent<PostProcessLayer>();layer.Init(AssetDatabase.LoadAssetAtPath<PostProcessResources>("Packages/com.unity.postprocessing/PostProcessing/PostProcessResources.asset"));layer.volumeLayer=1<<0;layer.volumeTrigger=camera.transform;layer.antialiasingMode=PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing;
        var profile=AssetDatabase.LoadAssetAtPath<PostProcessProfile>(Root+"Materials/HarborPost.asset");if(!profile){profile=ScriptableObject.CreateInstance<PostProcessProfile>();AssetDatabase.CreateAsset(profile,Root+"Materials/HarborPost.asset");}
        foreach(var effect in profile.settings.ToArray()){profile.RemoveSettings(effect.GetType());UnityEngine.Object.DestroyImmediate(effect,true);}
        var color=profile.AddSettings<ColorGrading>();color.enabled.Override(true);color.tonemapper.Override(Tonemapper.Neutral);color.postExposure.Override(.20f);color.saturation.Override(8);color.contrast.Override(4);AssetDatabase.AddObjectToAsset(color,profile);
        var ao=profile.AddSettings<AmbientOcclusion>();ao.enabled.Override(true);ao.mode.Override(AmbientOcclusionMode.ScalableAmbientObscurance);ao.intensity.Override(.38f);ao.radius.Override(.5f);ao.quality.Override(AmbientOcclusionQuality.Medium);AssetDatabase.AddObjectToAsset(ao,profile);
        var bloom=profile.AddSettings<Bloom>();bloom.enabled.Override(true);bloom.intensity.Override(.12f);bloom.threshold.Override(1.3f);AssetDatabase.AddObjectToAsset(bloom,profile);
        var volume=new GameObject("Harbor color and atmosphere").AddComponent<PostProcessVolume>();volume.isGlobal=true;volume.sharedProfile=profile;
        var probe=new GameObject("Harbor sky reflection").AddComponent<ReflectionProbe>();probe.mode=ReflectionProbeMode.Realtime;probe.refreshMode=ReflectionProbeRefreshMode.OnAwake;probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.AllFacesAtOnce;probe.resolution=128;probe.size=new Vector3(800,200,800);probe.transform.position=new Vector3(0,16,-60);probe.cullingMask=0;probe.clearFlags=ReflectionProbeClearFlags.Skybox;probe.hdr=true;probe.intensity=1;
        AssetDatabase.SaveAssets();
    }
}
