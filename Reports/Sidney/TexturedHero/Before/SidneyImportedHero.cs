using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    public static class SidneyImportedHero
    {
        const string Model = "Assets/Sidney/Characters/Imported/hero_explorer.fbx";
        [MenuItem("Sidney Harbor/Characters/Build Alex from imported mesh")]
        public static void Build()
        {
            if (!File.Exists(Model)) throw new FileNotFoundException("Run Tools/prepare_imported_hero.py first.", Model);
            AssetDatabase.ImportAsset(Model, ImportAssetOptions.ForceUpdate);
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            var transforms = model.GetComponentsInChildren<Transform>(true);
            var bones = new List<HumanBone>();
            foreach (string human in HumanTrait.BoneName)
            {
                var t = transforms.FirstOrDefault(x => x.name == human.Replace(" ", ""));
                if (!t) continue;
                var b = new HumanBone { boneName = t.name, humanName = human }; b.limit.useDefaultValues = true; bones.Add(b);
            }
            var hd = importer.humanDescription;
            hd.human = bones.ToArray();
            hd.skeleton = transforms.Select(t => new SkeletonBone { name=t.name, position=t.localPosition, rotation=t.localRotation, scale=t.localScale }).ToArray();
            hd.upperArmTwist = hd.lowerArmTwist = hd.upperLegTwist = hd.lowerLegTwist = .5f;
            hd.armStretch = hd.legStretch = .05f; hd.hasTranslationDoF = false;
            importer.humanDescription = hd;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            var palette = (Dictionary<string,object>)SidneyJson.Parse(File.ReadAllText("Assets/Sidney/Characters/Imported/alex-palette.json"));
            Directory.CreateDirectory(SidneyCharacters.MatDir);
            foreach (var kv in palette)
            {
                string name="Alex_"+kv.Key, path=SidneyCharacters.MatDir+"/"+name+".mat";
                var material=AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!material) { material=new Material(Shader.Find("Sidney/Toy")); AssetDatabase.CreateAsset(material,path); }
                ColorUtility.TryParseHtmlString((string)kv.Value,out var color);
                material.SetColor("_Color",color); material.SetFloat("_RampLo",-.35f); material.SetFloat("_RampHi",.6f);
                material.SetFloat("_Gloss",kv.Key=="Eye" ? .25f : .05f); material.SetFloat("_Rim",.12f);
                material.SetColor("_Shadow",new Color(.86f,.74f,.78f)); material.enableInstancing=true;
                EditorUtility.SetDirty(material);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material),name),material);
            }
            importer.SaveAndReimport();
            model=AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            var avatar=AssetDatabase.LoadAllAssetsAtPath(Model).OfType<Avatar>().FirstOrDefault();
            if (!avatar || !avatar.isValid || !avatar.isHuman) throw new InvalidOperationException("Alex humanoid avatar failed validation.");
            var go=(GameObject)PrefabUtility.InstantiatePrefab(model); go.name="hero_explorer";
            var anim=go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
            anim.avatar=avatar; anim.runtimeAnimatorController=AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SidneyCharacters.ControllerPath);
            anim.applyRootMotion=false; anim.cullingMode=AnimatorCullingMode.CullUpdateTransforms;
            var character=go.GetComponent<SidCharacter>() ?? go.AddComponent<SidCharacter>();
            character.castId="hero_explorer"; character.displayName="Alex"; character.animator=anim;
            var clips=SidneyCharacters.Clips();
            if(clips.TryGetValue("Idle_Loop",out var idle))
            {
                AnimationMode.StartAnimationMode(); AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(go,idle,.4f); AnimationMode.EndSampling();
                float bottom=float.PositiveInfinity;
                foreach(var skin in go.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var baked=new Mesh(); skin.BakeMesh(baked);
                    foreach(var v in baked.vertices) bottom=Mathf.Min(bottom,skin.transform.TransformPoint(v).y);
                    UnityEngine.Object.DestroyImmediate(baked);
                }
                AnimationMode.StopAnimationMode();
                if(float.IsInfinity(bottom) || Mathf.Abs(bottom)>.25f) throw new InvalidOperationException("Alex idle ground calibration is outside expected bounds: "+bottom);
                character.standingHeightOffset=.005f-bottom;
                Debug.Log("SIDNEY_ALEX standing ground offset="+character.standingHeightOffset);
            }
            foreach(var skin in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                skin.quality=SkinQuality.Bone4; skin.updateWhenOffscreen=false; skin.skinnedMotionVectors=false;
                skin.localBounds=new Bounds(new Vector3(0,.72f,0),new Vector3(2.2f,2.2f,2.2f));
            }
            PrefabUtility.SaveAsPrefabAsset(go,SidneyCharacters.PrefabDir+"/hero_explorer.prefab");
            UnityEngine.Object.DestroyImmediate(go); AssetDatabase.SaveAssets();
            Debug.Log("SIDNEY_ALEX valid humanoid, "+bones.Count+" mapped bones; shared animation controller assigned.");
        }
        public static void Install()
        {
            Build(); SidneyHeroScene.Refresh();
        }
        public static void Prepare()
        {
            Build(); SidneyHeroScene.PortraitOnly();
        }
    }
}
