using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using SidneyHarbor;

public class HarborImporter:AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if(!assetPath.StartsWith("Assets/Harbor/"))return;
        var t=(TextureImporter)assetImporter;t.maxTextureSize=assetPath.Contains("City/Textures")?2048:1024;t.mipmapEnabled=!assetPath.Contains("Thumbnails");t.anisoLevel=4;t.filterMode=FilterMode.Trilinear;
        if(assetPath.Contains("_nor_")||assetPath.Contains("_Normal")){t.textureType=TextureImporterType.NormalMap;t.sRGBTexture=false;}
        if(assetPath.Contains("Rough")||assetPath.Contains("_arm_"))t.sRGBTexture=false;
        if(assetPath.Contains("_alpha_")||assetPath.Contains("_opacity_")){t.sRGBTexture=false;t.alphaSource=TextureImporterAlphaSource.FromGrayScale;t.mipMapsPreserveCoverage=true;t.alphaTestReferenceValue=.25f;t.textureCompression=TextureImporterCompression.Uncompressed;}
    }
    void OnPreprocessModel()
    {
        if(!assetPath.StartsWith("Assets/Harbor/"))return;
        var m=(ModelImporter)assetImporter;m.isReadable=true;m.importAnimation=assetPath.Contains("/Animations/")||assetPath.Contains("/Characters/");if(assetPath.Contains("/Characters/")||assetPath.Contains("/Animations/")){m.bakeAxisConversion=true;m.animationType=assetPath.Contains("/Characters/")?ModelImporterAnimationType.Generic:ModelImporterAnimationType.Human;m.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;}m.importCameras=false;m.importLights=false;m.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;m.meshCompression=ModelImporterMeshCompression.Low;
    }
}
[Serializable] public class ScanEntry{public string name,diff,normal;public bool cutout;}
[Serializable] public class ScanList{public ScanEntry[] materials;}
public static class HarborBuild
{
    const string Root="Assets/Harbor/";
    static Dictionary<string,Material> mats=new Dictionary<string,Material>();
    [MenuItem("Sidney Harbor/Build scene and Windows player")]
    public static void BuildAll()
    {
        try{PrepareMaterials();HarborCityAuthoring.Prepare();BuildScene();RenderThumbnails();RunLogicTests();BuildPlayer();Debug.Log("HARBOR_BUILD_SUCCESS");}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);throw;}
    }
    [MenuItem("Sidney Harbor/Rebuild harbor scene")]
    public static void SceneOnly(){PrepareMaterials();HarborCityAuthoring.Prepare();BuildScene();RenderThumbnails();RunLogicTests();}
    static void PrepareMaterials()
    {
        Directory.CreateDirectory(Root+"Materials");AssetDatabase.Refresh();mats.Clear();
        Mat("Cream",new Color(.9f,.865f,.76f),"white_plaster_02_Diffuse",.6f);
        Mat("Sage",new Color(.49f,.78f,.65f),"white_plaster_02_Diffuse",.6f);
        Mat("Teal",new Color(.14f,.43f,.55f),"white_plaster_02_Diffuse",.2f);
        Mat("Wood",new Color(.46f,.37f,.26f),"wood_floor_deck_Diffuse",.42f);
        Mat("Oak",new Color(.72f,.60f,.42f),"wood_floor_deck_Diffuse",.36f);
        Mat("Roof",new Color(.17f,.22f,.23f),"cobblestone_floor_08_Diffuse",1.4f);
        Mat("Iron",new Color(.065f,.09f,.09f),null,1,.45f,.65f);
        Mat("Brass",new Color(.57f,.42f,.18f),null,1,.6f,.75f);
        Mat("Glass",new Color(.21f,.37f,.4f),null,1,.86f,.45f);
        var glazing=mats["Glass"];glazing.shader=Shader.Find("Standard");glazing.color=new Color(.36f,.53f,.55f,.24f);glazing.SetFloat("_Mode",2);glazing.DisableKeyword("_ALPHAPREMULTIPLY_ON");glazing.DisableKeyword("_ALPHATEST_ON");glazing.SetFloat("_Glossiness",.9f);glazing.SetFloat("_Metallic",.15f);glazing.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);glazing.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);glazing.SetInt("_ZWrite",0);glazing.EnableKeyword("_ALPHABLEND_ON");glazing.renderQueue=3000;
        Mat("Linen",new Color(.85f,.79f,.65f),"denim_fabric_Diffuse",1.2f);
        Mat("Terracotta",new Color(.61f,.29f,.18f),"white_plaster_02_Diffuse",1);
        Mat("Leaf",new Color(.19f,.31f,.12f));Mat("Petal",new Color(.66f,.47f,.70f));
        Mat("Paper",new Color(.95f,.86f,.67f));Mat("White",new Color(.9f,.88f,.79f));
        Mat("Coral",new Color(.67f,.37f,.27f),"white_plaster_02_Diffuse",.35f);
        Mat("Stone",new Color(.69f,.68f,.59f),"cobblestone_floor_08_Diffuse",.6f);
        Mat("Paving",new Color(.84f,.84f,.79f),"cobblestone_floor_08_Diffuse",.45f);
        Mat("Brick",new Color(.8f,.7f,.62f),"red_brick_03_Diffuse",.9f);
        foreach(string name in new[]{"Cream","Sage","Teal","Coral","Terracotta"})mats[name].SetFloat("_TextureStrength",.22f);
        foreach(string name in new[]{"Wood","Oak"}){mats[name].SetFloat("_TextureStrength",.84f);mats[name].SetFloat("_Saturation",.16f);mats[name].SetFloat("_Glossiness",.28f);}
        mats["Linen"].SetFloat("_TextureStrength",.2f);mats["Linen"].SetFloat("_Saturation",0);
        mats["Stone"].SetFloat("_TextureStrength",.55f);mats["Paving"].SetFloat("_TextureStrength",.7f);
        mats["Lettering"]=NewMaterial("Lettering","Harbor/Lettering");
        var water=NewMaterial("Water","Harbor/Water");water.SetColor("_Color",new Color(.10f,.42f,.53f));mats["Water"]=water;
        var entries=JsonUtility.FromJson<ScanList>(File.ReadAllText(Root+"ScanMaterials.json"));
        foreach(var e in entries.materials)
        {
            var m=NewMaterial(e.name,e.cutout?"Harbor/Foliage":"Standard");m.color=Color.white;m.mainTexture=FindTexture(e.diff);if(!e.cutout)m.SetFloat("_Glossiness",.2f);
            if(!string.IsNullOrEmpty(e.normal)){m.SetTexture("_BumpMap",FindTexture(e.normal));m.EnableKeyword("_NORMALMAP");}
            if(e.cutout){var alpha=FindTexture(e.name+"_alpha_1k")??FindTexture(e.name+"_opacity_1k")??FindTexture(e.name.Replace("_fringe","")+"_opacity_1k");if(alpha){var ai=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(alpha));ai.sRGBTexture=false;ai.alphaSource=TextureImporterAlphaSource.FromGrayScale;ai.mipMapsPreserveCoverage=true;ai.alphaTestReferenceValue=.25f;ai.textureCompression=TextureImporterCompression.Uncompressed;ai.SaveAndReimport();}m.SetTexture("_AlphaMap",alpha);m.SetFloat("_Cutoff",.25f);m.renderQueue=2450;}
            m.enableInstancing=true;mats[e.name]=m;EditorUtility.SetDirty(m);
        }
        AssetDatabase.SaveAssets();
        foreach(string path in Directory.GetFiles(Root+"Resources/Models","*.fbx"))
        {
            var imp=(ModelImporter)AssetImporter.GetAtPath(path.Replace('\\','/'));
            foreach(var material in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>())
            {
                string name=material.name;
                if(mats.TryGetValue(name,out var replacement))imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material),name),replacement);
            }
            imp.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnMaterialName,ModelImporterMaterialSearch.Everywhere);imp.SaveAndReimport();
        }
    }
    static Texture2D FindTexture(string file)
    {
        if(string.IsNullOrEmpty(file))return null;
        string name=Path.GetFileNameWithoutExtension(file);
        var id=AssetDatabase.FindAssets(name+" t:Texture2D",new[]{Root}).FirstOrDefault();
        return id==null?null:AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(id));
    }
    static Material NewMaterial(string name,string shader)
    {
        string path=Root+"Materials/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!m){m=new Material(Shader.Find(shader));AssetDatabase.CreateAsset(m,path);}else m.shader=Shader.Find(shader);
        m.name=name;return m;
    }
    static void Mat(string name,Color c,string tex=null,float scale=1,float smooth=.15f,float metallic=0)
    {
        var m=NewMaterial(name,"Harbor/Surface");m.color=c;m.mainTexture=FindTexture(tex);m.SetTexture("_BumpMap",FindTexture(tex?.Replace("_Diffuse","_nor_gl")));m.SetFloat("_BumpStrength",name=="Cream"||name=="Sage"||name=="Teal"?.14f:.38f);m.SetFloat("_Scale",scale);m.SetFloat("_Glossiness",smooth);m.SetFloat("_Metallic",metallic);m.SetFloat("_TextureStrength",name=="Cream"||name=="Sage"||name=="Teal"||name=="Coral"?.28f:.55f);m.SetFloat("_Saturation",1);m.enableInstancing=true;EditorUtility.SetDirty(m);mats[name]=m;
    }
    public static void BuildScene()
    {
        Directory.CreateDirectory(Root+"Scenes");var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var world=new GameObject("Sidney Harbor / Authored district").AddComponent<HarborWorld>();
        world.cream=mats["Cream"];world.sage=mats["Sage"];world.teal=mats["Teal"];world.wood=mats["Wood"];world.oak=mats["Oak"];world.roof=mats["Roof"];world.iron=mats["Iron"];world.brass=mats["Brass"];world.glass=mats["Glass"];world.linen=mats["Linen"];world.terracotta=mats["Terracotta"];world.leaf=mats["Leaf"];world.paper=mats["Paper"];world.coral=mats["Coral"];world.stone=mats["Stone"];world.paving=mats["Paving"];world.water=mats["Water"];world.brick=mats["Brick"];
        world.worldFont=Resources.Load<Font>("Fonts/dmsans");world.lettering=mats["Lettering"];UnityEngine.Random.InitState(218);world.Build();
        // Save the sky material as an asset so it survives scene reloads.
        string skyPath=Root+"Materials/HarborSky.mat";var oldSky=AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if(oldSky){EditorUtility.CopySerialized(RenderSettings.skybox,oldSky);RenderSettings.skybox=oldSky;}else AssetDatabase.CreateAsset(RenderSettings.skybox,skyPath);
        var cam=new GameObject("Main Camera").AddComponent<Camera>();cam.tag="MainCamera";cam.nearClipPlane=.06f;cam.farClipPlane=600;cam.fieldOfView=67;cam.allowHDR=true;cam.allowMSAA=true;cam.clearFlags=CameraClearFlags.Skybox;cam.gameObject.AddComponent<AudioListener>();
        var player=new GameObject("Player").AddComponent<HarborGame>();player.transform.position=HarborWorld.Spawn;player.world=world;player.view=cam;
        cam.transform.position=HarborWorld.Spawn+Vector3.up*1.63f;cam.transform.rotation=Quaternion.Euler(0,180,0);
        HarborCityAuthoring.Build(world,cam,player);
        // Static renderers benefit from Unity's build-time batching. Moving boats are excluded.
        foreach(var r in world.GetComponentsInChildren<MeshRenderer>())if(!r.GetComponentInParent<HarborFloat>()&&!r.GetComponentInParent<HarborVehicle>()&&!r.GetComponentInParent<HarborResident>()&&!r.GetComponentInParent<HarborBird>()&&r.GetComponent<TextMesh>()==null)GameObjectUtility.SetStaticEditorFlags(r.gameObject,StaticEditorFlags.BatchingStatic|StaticEditorFlags.OccluderStatic|StaticEditorFlags.OccludeeStatic);
        PlayerSettings.companyName="SidneyHarbor";PlayerSettings.productName="Sidney Harbor";PlayerSettings.bundleVersion="0.3.0";
        PlayerSettings.defaultScreenWidth=1600;PlayerSettings.defaultScreenHeight=900;PlayerSettings.fullScreenMode=FullScreenMode.Windowed;PlayerSettings.resizableWindow=true;PlayerSettings.runInBackground=false;PlayerSettings.colorSpace=ColorSpace.Linear;
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,new[]{UnityEngine.Rendering.GraphicsDeviceType.Direct3D11});
        EditorSceneManager.SaveScene(scene,Root+"Scenes/SidneyHarbor.unity");EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(Root+"Scenes/SidneyHarbor.unity",true)};
        AssetDatabase.SaveAssets();Debug.Log("HARBOR_SCENE_READY");
    }
    static void RenderThumbnails()
    {
        string dir=Root+"Resources/Thumbnails";Directory.CreateDirectory(dir);
        var preview=EditorSceneManager.NewPreviewScene();var camera=new GameObject("Thumbnail camera").AddComponent<Camera>();UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(camera.gameObject,preview);
        camera.scene=preview;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.89f,.875f,.81f,1);camera.orthographic=true;camera.cullingMask=1<<30;camera.allowHDR=false;
        var light=new GameObject("Studio light").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.4f;light.transform.rotation=Quaternion.Euler(40,-30,0);light.cullingMask=1<<30;UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(light.gameObject,preview);
        foreach(var item in HarborCatalog.Items)
        {
            var prefab=Resources.Load<GameObject>((item.model.StartsWith("cozy_")||item.model.StartsWith("sidney_"))?"City/"+item.model:"Models/"+item.model);if(!prefab)continue;var obj=UnityEngine.Object.Instantiate(prefab);UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj,preview);
            foreach(var t in obj.GetComponentsInChildren<Transform>())t.gameObject.layer=30;
            var rs=obj.GetComponentsInChildren<Renderer>();Bounds b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);
            camera.transform.position=b.center+new Vector3(1.6f,1.15f,2.2f)*Mathf.Max(b.size.magnitude,1);camera.transform.LookAt(b.center);camera.orthographicSize=Mathf.Max(b.size.y*.78f,Mathf.Max(b.size.x,b.size.z)*.44f);
            var rt=new RenderTexture(612,216,24);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;var texture=new Texture2D(612,216,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,612,216),0,0);texture.Apply();File.WriteAllBytes(dir+"/"+item.id+".png",texture.EncodeToPNG());
            RenderTexture.active=null;camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(texture);UnityEngine.Object.DestroyImmediate(obj);
        }
        EditorSceneManager.ClosePreviewScene(preview);AssetDatabase.Refresh();
    }
    public static void BuildPlayer()
    {
        foreach(var component in UnityEngine.Object.FindObjectsByType<MonoBehaviour>())
            if(!MonoScript.FromMonoBehaviour(component))throw new Exception("Scene component has no serializable script: "+component.GetType().Name);
        var style=Resources.Load<HarborStyleLibrary>("HarborStyles");if(!style||!MonoScript.FromScriptableObject(style))throw new Exception("Style library is not serializable");
        Directory.CreateDirectory("Builds/Windows");
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{Root+"Scenes/SidneyHarbor.unity"},locationPathName="Builds/Windows/SidneyHarbor.exe",target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
        File.WriteAllText("Reports/build-result.json",JsonUtility.ToJson(new BuildResult{result=report.summary.result.ToString(),bytes=report.summary.totalSize,seconds=report.summary.totalTime.TotalSeconds,errors=report.summary.totalErrors,warnings=report.summary.totalWarnings},true));
        if(report.summary.result!=BuildResultEnum)throw new Exception("Windows build failed: "+report.summary.result);
    }
    static UnityEditor.Build.Reporting.BuildResult BuildResultEnum=>UnityEditor.Build.Reporting.BuildResult.Succeeded;
    [Serializable] class BuildResult{public string result;public ulong bytes;public double seconds;public int errors,warnings;}
    public static void RunLogicTests()
    {
        var results=new List<string>();Action<bool,string> check=(ok,name)=>{if(!ok)throw new Exception("TEST FAILED: "+name);results.Add(name);};
        var s=new HarborState();check(!s.Buy("linen",121)&&s.coins==120,"Unaffordable purchase leaves balance unchanged");check(!s.Buy("linen",-1),"Reject negative prices");
        check(s.Accept()&&!s.Accept(),"Commission cannot be accepted twice");check(!s.Craft(),"Missing materials cannot craft");
        check(s.Buy("linen",36,2)&&s.Buy("thread",9),"Supply purchases deduct exactly once");check(s.Craft()&&!s.Craft(),"Crafting consumes supplies exactly once");
        check(s.Deliver()==160&&s.Deliver()==0,"Delivery reward cannot be duplicated");check(s.Chore("flowers")&&!s.Chore("flowers"),"Daily chore is claimed once");s.NextDay();check(s.Chore("flowers"),"Rest refreshes chores");
        check(!s.Place("rug",Vector3.zero,0,out _),"Unowned furniture cannot be placed");s.Add("rug",1);check(s.Place("rug",Vector3.zero,0,out var f)&&s.Count("rug")==0,"Placement consumes owned stock");check(s.Store(f.guid)&&!s.Store(f.guid)&&s.Count("rug")==1,"Returning furniture does not duplicate it");
        int[] tiles=new int[25];for(int y=0;y<5;y++)for(int x=0;x<5;x++)tiles[y*5+x]=QuiltRules.ColorAt(x,y,0);check(QuiltRules.Complete(tiles,0),"Exact patchwork pattern accepted");tiles[3]=(tiles[3]+1)%4;check(!QuiltRules.Complete(tiles,0),"Incorrect patchwork rejected");
        string file=Path.GetFullPath("Reports/test-save.json");HarborSave.Write(s,file);s.coins+=10;HarborSave.Write(s,file);var read=HarborSave.Read(out _,file);check(read.coins==s.coins,"Save roundtrip preserves state");File.WriteAllText(file,"corrupted");read=HarborSave.Read(out var message,file);check(read.coins==s.coins-10&&message.Contains("Recovered"),"Damaged save recovers from backup");
        File.WriteAllText("Reports/logic-tests.json",JsonUtility.ToJson(new TestResults{passed=results.Count,checks=results.ToArray()},true));Debug.Log("HARBOR_TESTS_PASSED "+results.Count);
    }
    [Serializable] class TestResults{public int passed;public string[] checks;}
}
