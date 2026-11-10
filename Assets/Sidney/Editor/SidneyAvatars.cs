using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Character creation: installs the bodies and hairstyles prepared by Tools/prepare_character_closet.py
    /// (Assets/Sidney/Avatars + closet_manifest.json).  Idempotent and safe under -nographics:
    ///  1. imports every body as a Humanoid (the bones are named after Unity's human bones), gives it the Sidney/Avatar
    ///     material (painted colour, normals, skin / iris mask) and checks the avatar the way the wardrobe installer
    ///     checks a wearable model;
    ///  2. writes one prefab a body to Resources/Avatars/Bodies and one a hairstyle to Resources/Avatars/Hair;
    ///  3. writes Resources/SidAvatarCatalog.asset (ids, names, sex, reference colours, how the hair sits);
    ///  4. sets the import settings of the tile pictures and the customisation screen's background.
    /// Nothing else in the project is touched (the scene, the heroes and the wardrobe catalog stay as they are).
    /// Report: Reports/Sidney/CharacterCloset/install.txt.</summary>
    public static class SidneyAvatars
    {
        const string Root = "Assets/Sidney/Avatars", Res = "Assets/Sidney/Resources/Avatars", CatalogPath = "Assets/Sidney/Resources/SidAvatarCatalog.asset";
        const string ReportPath = "Reports/Sidney/CharacterCloset/install.txt";
        static readonly List<string> Report = new List<string>();

        [Serializable] class Manifest { public float height; public List<BodyRow> bodies = new List<BodyRow>(); public List<HairRow> hairs = new List<HairRow>(); }
        [Serializable] class BodyRow { public string id, sex, name; public float skullRadius; public float[] skinRef, eyeRef; public bool armsCut, armsFree = true, hasIris = true; public int triangles; }
        [Serializable] class HairRow { public string id, sex, name; public int triangles; }

        static readonly HumanBodyBones[] Required = {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Head,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot };

        [MenuItem("Sidney Harbor/Characters/Install created-character bodies and hair")]
        public static void Install()
        {
            Report.Clear(); Report.Add("SidneyAvatars.Install " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            string manifestPath = Root + "/closet_manifest.json";
            if (!File.Exists(manifestPath)) throw new FileNotFoundException("Run Tools/prepare_character_closet.py first.", manifestPath);
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
            foreach (var d in new[] { Res, Res + "/Bodies", Res + "/Hair", Res + "/Thumbs" }) Directory.CreateDirectory(d);
            AssetDatabase.Refresh();
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SidneyCharacters.ControllerPath);
            if (!controller) throw new InvalidOperationException("Missing the player controller " + SidneyCharacters.ControllerPath);
            SidneyCharacters.Clips().TryGetValue("Idle_Loop", out var idle);
            var shader = Shader.Find("Sidney/Avatar");
            if (!shader) throw new InvalidOperationException("The Sidney/Avatar shader is missing.");

            var outfits = new List<SidAvatarCatalog.OutfitEntry>(); var hairs = new List<SidAvatarCatalog.HairEntry>();
            int n = 0;
            string only = SidSave.Arg("-sidneyAvatarsOnly");           // diagnosing one body: the catalog is not written
            if (only != null) { manifest.bodies.RemoveAll(b => b.id != only); manifest.hairs.Clear(); }
            foreach (var row in manifest.bodies)
            {
                try
                {
                    var e = InstallBody(row, controller, idle, shader);
                    outfits.Add(e);
                    Report.Add("  body " + row.id.PadRight(24) + row.sex + "  " + row.name + (e.armsFree ? "" : "  [a hand is still joined to the clothes]") + (e.hasIris ? "" : "  [eye colour not mapped]") + "  " + e.notes);
                }
                catch (Exception ex) { Report.Add("  body " + row.id.PadRight(24) + "FAILED: " + ex.Message); Debug.LogError("SIDNEY_AVATARS " + row.id + ": " + ex); }
                if (++n % 5 == 0) { EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect(); }
            }
            foreach (var row in manifest.hairs)
            {
                try { hairs.Add(InstallHair(row)); Report.Add("  hair " + row.id.PadRight(24) + row.sex + "  " + row.name); }
                catch (Exception ex) { Report.Add("  hair " + row.id.PadRight(24) + "FAILED: " + ex.Message); Debug.LogError("SIDNEY_AVATARS " + row.id + ": " + ex); }
            }
            foreach (var f in Directory.GetFiles(Res + "/Thumbs", "*.png")) Picture(f.Replace('\\', '/'), 512, true);
            if (File.Exists(Res + "/background_costumization.png")) Picture(Res + "/background_costumization.png", 2048, false);
            else Report.Add("  background_costumization.png is missing from " + Res);

            if (only != null) { foreach (var l in Report) Debug.Log("SIDNEY_AVATARS " + l); return; }
            var cat = AssetDatabase.LoadAssetAtPath<SidAvatarCatalog>(CatalogPath);
            if (!cat) { cat = ScriptableObject.CreateInstance<SidAvatarCatalog>(); AssetDatabase.CreateAsset(cat, CatalogPath); }
            cat.outfits = outfits; cat.hairs = hairs;
            EditorUtility.SetDirty(cat); AssetDatabase.SaveAssets();
            Report.Add("catalog: " + outfits.Count + " outfits (" + outfits.Count(o => o.sex == "m") + " male, " + outfits.Count(o => o.sex == "f") + " female), " + hairs.Count + " hairstyles -> " + CatalogPath);
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)); File.WriteAllLines(ReportPath, Report);
            foreach (var l in Report) Debug.Log("SIDNEY_AVATARS " + l);
            if (outfits.Count != manifest.bodies.Count || hairs.Count != manifest.hairs.Count) throw new InvalidOperationException("Some character parts failed to install: see " + ReportPath);
        }

        static SidAvatarCatalog.OutfitEntry InstallBody(BodyRow row, RuntimeAnimatorController controller, AnimationClip idle, Shader shader)
        {
            string dir = Root + "/Bodies/" + row.id, model = dir + "/" + row.id + ".fbx";
            if (!File.Exists(model)) throw new FileNotFoundException("missing " + model);
            // textures and the material first: importing them refreshes the asset database, and a model importer
            // whose settings are not saved yet would lose them
            string matPath = dir + "/" + row.id + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, matPath); }
            mat.shader = shader;
            mat.SetTexture("_MainTex", Texture(dir + "/" + row.id + "_color.png", true, false, 2048));
            mat.SetTexture("_BumpMap", File.Exists(dir + "/" + row.id + "_normal.png") ? Texture(dir + "/" + row.id + "_normal.png", false, true, 1024) : null);
            mat.SetTexture("_MaskTex", Texture(dir + "/" + row.id + "_mask.png", false, false, 1024));
            var skinRef = Rgb(row.skinRef, new Color(1, .65f, .48f)); var eyeRef = Rgb(row.eyeRef, new Color(.3f, .2f, .1f));
            mat.SetColor("_SkinRef", skinRef); mat.SetColor("_EyeRef", eyeRef);
            mat.SetColor("_SkinColor", new Color(skinRef.r, skinRef.g, skinRef.b, 0)); mat.SetColor("_EyeColor", new Color(eyeRef.r, eyeRef.g, eyeRef.b, 0));   // strength 0: the texture as painted
            mat.SetFloat("_Glossiness", 0.22f);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceUpdate);
            var importer = (ModelImporter)AssetImporter.GetAtPath(model);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(model);
            var transforms = source.GetComponentsInChildren<Transform>(true);
            var bones = new List<HumanBone>();
            foreach (string human in HumanTrait.BoneName)
            {
                var t = transforms.FirstOrDefault(x => x.name == human.Replace(" ", ""));
                if (!t) continue;
                var b = new HumanBone { boneName = t.name, humanName = human }; b.limit.useDefaultValues = true; bones.Add(b);
            }
            var hd = importer.humanDescription;
            hd.human = bones.ToArray();
            hd.skeleton = transforms.Select(t => new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray();
            hd.upperArmTwist = hd.lowerArmTwist = hd.upperLegTwist = hd.lowerLegTwist = .5f;
            hd.armStretch = hd.legStretch = .05f; hd.hasTranslationDoF = false;
            importer.humanDescription = hd;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = false; importer.importBlendShapes = false; importer.importCameras = false; importer.importLights = false;
            importer.importNormals = ModelImporterNormals.Import; importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.meshCompression = ModelImporterMeshCompression.Off; importer.isReadable = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            foreach (var entry in importer.GetExternalObjectMap()) importer.RemoveRemap(entry.Key);

            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(model).OfType<Material>()) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), mat);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), row.id + "_Mat"), mat);
            importer.SaveAndReimport();

            source = AssetDatabase.LoadAssetAtPath<GameObject>(model);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(model).OfType<Avatar>().FirstOrDefault();
            if (!avatar || !avatar.isValid || !avatar.isHuman)
            {
                // say why: building the same description by hand reports the bone at fault in the log
                var probe = (GameObject)Object.Instantiate(source); probe.name = source.name;
                Debug.LogWarning("SIDNEY_AVATARS " + row.id + " importer: " + ((ModelImporter)AssetImporter.GetAtPath(model)).animationType + ", root '" + source.name + "', transforms: " + string.Join(" ", source.GetComponentsInChildren<Transform>(true).Select(t => t.name + (t.parent ? "<" + t.parent.name : ""))));
                try { var built = AvatarBuilder.BuildHumanAvatar(probe, importer.humanDescription); Debug.LogWarning("SIDNEY_AVATARS " + row.id + " probe avatar: " + (built ? "valid " + built.isValid + ", human " + built.isHuman : "none")); if (built) Object.DestroyImmediate(built); }
                finally { Object.DestroyImmediate(probe); }
                throw new InvalidOperationException("the humanoid avatar failed validation (" + (avatar ? "invalid" : "none made") + ", " + bones.Count + " bones mapped: " + string.Join(" ", bones.Select(b => b.boneName)) + ")");
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(source); go.name = row.id;
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var anim = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
                anim.avatar = avatar; anim.runtimeAnimatorController = controller; anim.applyRootMotion = false; anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                foreach (var b in Required) if (!anim.GetBoneTransform(b)) throw new InvalidOperationException("missing the " + b + " bone");
                var anchor = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "HairAnchor");
                if (!anchor) throw new InvalidOperationException("no HairAnchor bone (hairstyles cannot be fitted)");
                // the hairstyles share the body's model axes: under the anchor they keep the body's own bind rotation
                var hairRotation = Quaternion.Inverse(anchor.rotation) * go.transform.rotation;
                var ch = go.GetComponent<SidCharacter>() ?? go.AddComponent<SidCharacter>();
                ch.castId = row.id; ch.displayName = row.name; ch.animator = anim; ch.npc = false; ch.lookTarget = null; ch.lookWeight = 0;
                float bottom = 0, top = 0, radius = 0; string note = "";
                var renderers = go.GetComponentsInChildren<SkinnedMeshRenderer>();
                if (renderers.Length == 0) throw new InvalidOperationException("no skinned mesh");
                foreach (var skin in renderers)
                {
                    foreach (var m in skin.sharedMaterials) if (m != mat) note = "material was not remapped; ";
                    skin.sharedMaterial = mat;
                    skin.quality = SkinQuality.Bone4; skin.updateWhenOffscreen = false; skin.skinnedMotionVectors = false;
                    skin.localBounds = new Bounds(new Vector3(0, .72f, 0), new Vector3(2.2f, 2.2f, 2.2f));
                }
                if (idle)
                {
                    AnimationMode.StartAnimationMode(); AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(go, idle, .4f); AnimationMode.EndSampling();
                    bottom = float.PositiveInfinity; top = float.NegativeInfinity;
                    foreach (var skin in renderers)
                    {
                        var baked = new Mesh(); skin.BakeMesh(baked, true);
                        var toWorld = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                        foreach (var v in baked.vertices) { var p = toWorld.MultiplyPoint3x4(v); bottom = Mathf.Min(bottom, p.y); top = Mathf.Max(top, p.y); radius = Mathf.Max(radius, new Vector2(p.x, p.z).magnitude); }
                        Object.DestroyImmediate(baked);
                    }
                    AnimationMode.StopAnimationMode();
                    if (float.IsInfinity(bottom) || Mathf.Abs(bottom) > .25f) throw new InvalidOperationException("feet are " + bottom.ToString("0.00") + " m from the ground in the idle pose");
                    ch.standingHeightOffset = .005f - bottom;
                    note += "idle height " + (top - bottom).ToString("0.00") + " m, reach " + radius.ToString("0.00") + " m, ground offset " + ch.standingHeightOffset.ToString("0.000") + ", human scale " + anim.humanScale.ToString("0.00");
                    if (top - bottom < .7f || top - bottom > 1.8f) throw new InvalidOperationException("height " + (top - bottom).ToString("0.00") + " m does not suit the player's capsule");
                }
                string prefabPath = Res + "/Bodies/" + row.id + ".prefab";
                PrefabUtility.SaveAsPrefabAsset(go, prefabPath, out bool ok);
                if (!ok) throw new InvalidOperationException("could not save " + prefabPath);
                return new SidAvatarCatalog.OutfitEntry
                {
                    id = row.id, sex = row.sex, name = row.name, resource = "Avatars/Bodies/" + row.id, thumb = "Avatars/Thumbs/" + row.id,
                    skinRef = skinRef, eyeRef = eyeRef, skullRadius = row.skullRadius, hairRotation = hairRotation, hasIris = row.hasIris, armsFree = row.armsFree, notes = note
                };
            }
            finally
            {
                if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
                Object.DestroyImmediate(go);
            }
        }

        static SidAvatarCatalog.HairEntry InstallHair(HairRow row)
        {
            string dir = Root + "/Hair/" + row.id, model = dir + "/" + row.id + ".fbx";
            if (!File.Exists(model)) throw new FileNotFoundException("missing " + model);
            AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceUpdate);
            var importer = (ModelImporter)AssetImporter.GetAtPath(model);
            importer.animationType = ModelImporterAnimationType.None; importer.importAnimation = false; importer.importBlendShapes = false;
            importer.importNormals = ModelImporterNormals.Import; importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.meshCompression = ModelImporterMeshCompression.Off; importer.isReadable = false;
            foreach (var entry in importer.GetExternalObjectMap()) importer.RemoveRemap(entry.Key);
            string matPath = dir + "/" + row.id + ".mat";
            var shader = Shader.Find("Standard");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, matPath); }
            mat.shader = shader; mat.color = Color.white;
            mat.SetTexture("_MainTex", Texture(dir + "/" + row.id + "_color.png", true, false, 1024));
            if (File.Exists(dir + "/" + row.id + "_normal.png")) { mat.SetTexture("_BumpMap", Texture(dir + "/" + row.id + "_normal.png", false, true, 1024)); mat.EnableKeyword("_NORMALMAP"); mat.SetFloat("_BumpScale", 1); }
            mat.SetFloat("_Glossiness", 0.28f); mat.SetFloat("_Metallic", 0); mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(model).OfType<Material>()) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), mat);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), row.id + "_Mat"), mat);
            importer.SaveAndReimport();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(model);
            // a plain holder at identity: the body's HairAnchor sets its place, turn and size, the model keeps its own import transform inside
            var root = new GameObject(row.id);
            try
            {
                var inner = (GameObject)PrefabUtility.InstantiatePrefab(source, root.transform);
                foreach (var r in inner.GetComponentsInChildren<Renderer>(true)) { r.sharedMaterial = mat; r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.BlendProbes; }
                if (inner.GetComponentsInChildren<Renderer>(true).Length == 0) throw new InvalidOperationException("no mesh");
                string prefabPath = Res + "/Hair/" + row.id + ".prefab";
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool ok);
                if (!ok) throw new InvalidOperationException("could not save " + prefabPath);
            }
            finally { Object.DestroyImmediate(root); }
            return new SidAvatarCatalog.HairEntry { id = row.id, sex = row.sex, name = row.name, resource = "Avatars/Hair/" + row.id, thumb = "Avatars/Thumbs/" + row.id };
        }

        static Color Rgb(float[] v, Color fallback) => v != null && v.Length >= 3 ? new Color(v[0], v[1], v[2], 1) : fallback;

        /// <summary>The import settings of everything under an Avatars folder are the postprocessor's (SidneyAssets.cs).</summary>
        static Texture2D Texture(string path, bool sRGB, bool normal, int size)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("missing texture", path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            // imported before the rules existed (or under other rules): import again so they apply
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti && (ti.maxTextureSize != size || ti.sRGBTexture != sRGB || (ti.textureType == TextureImporterType.NormalMap) != normal))
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!t) throw new InvalidOperationException("could not import " + path);
            return t;
        }

        /// <summary>A picture for the screen (tile or background): no mip maps, never tiled.</summary>
        static void Picture(string path, int size, bool alpha)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti && (ti.mipmapEnabled || ti.maxTextureSize != size || ti.alphaIsTransparency != alpha))
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        }
    }
}
