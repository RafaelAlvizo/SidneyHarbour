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
            // Preserve the complete Meshy material. The earlier palette and eye inserts
            // were approximations made for an untextured mesh and must not be reused.
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            foreach (var entry in importer.GetExternalObjectMap()) importer.RemoveRemap(entry.Key);
            Directory.CreateDirectory(SidneyCharacters.MatDir);
            const string materialName = "Alex_MeshyOriginal";
            string materialPath = SidneyCharacters.MatDir + "/" + materialName + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            var shader = Shader.Find("Standard");
            if (!shader) throw new InvalidOperationException("Standard PBR shader is missing.");
            if (!material) { material = new Material(shader); AssetDatabase.CreateAsset(material, materialPath); }
            material.shader = shader;
            material.color = Color.white;
            material.SetTexture("_MainTex", ImportTexture("alex_basecolor.png", true));
            material.SetTexture("_BumpMap", ImportTexture("alex_normal.png", false, true));
            material.SetTexture("_MetallicGlossMap", ImportTexture("alex_metallic_smoothness.png", false));
            material.SetFloat("_BumpScale", 1);
            material.SetFloat("_GlossMapScale", 1);
            material.SetFloat("_SmoothnessTextureChannel", 0);
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_METALLICGLOSSMAP");
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), materialName), material);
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
        static Texture2D ImportTexture(string name, bool sRGB, bool normal = false)
        {
            string path = "Assets/Sidney/Characters/Imported/" + name;
            if (!File.Exists(path)) throw new FileNotFoundException("Missing original Meshy texture", path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var textureImporter = (TextureImporter)AssetImporter.GetAtPath(path);
            textureImporter.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            textureImporter.sRGBTexture = sRGB;
            textureImporter.maxTextureSize = 2048;
            textureImporter.textureCompression = TextureImporterCompression.Uncompressed;
            textureImporter.alphaSource = TextureImporterAlphaSource.FromInput;
            textureImporter.alphaIsTransparency = false;
            textureImporter.mipmapEnabled = true;
            textureImporter.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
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
