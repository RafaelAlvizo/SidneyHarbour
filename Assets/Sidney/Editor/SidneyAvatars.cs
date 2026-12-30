using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Animations;
using UnityEditor;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>The playable characters: installs what Tools/prepare_character.py prepared
    /// (Assets/Sidney/Avatars/Characters + characters_manifest.json).  Idempotent and safe under -nographics:
    ///  1. imports every character as a Humanoid (the bones are named after Unity's human bones), gives it the
    ///     Sidney/Avatar material (painted colour, normals, skin / iris / hair mask) and checks the avatar bone by bone;
    ///  2. poses it in the game's own idle, walk, jog and sitting clips and refuses a rig that does not stand on the
    ///     ground, tears, or holds itself differently from Alex in the same clip (the same checks for every
    ///     character: the template);
    ///  3. writes one prefab a character to Resources/Avatars/Characters and Resources/SidAvatarCatalog.asset;
    ///  4. sets the import settings of the tile pictures and the character screen's background.
    /// Nothing else in the project is touched (the scene, the heroes and the wardrobe catalog stay as they are).
    /// Report: Reports/Sidney/Characters/install.txt.</summary>
    public static class SidneyAvatars
    {
        const string Root = "Assets/Sidney/Avatars", Res = "Assets/Sidney/Resources/Avatars", CatalogPath = "Assets/Sidney/Resources/SidAvatarCatalog.asset";
        const string ReportPath = "Reports/Sidney/Characters/install.txt";
        static readonly List<string> Report = new List<string>();

        [Serializable] class Manifest { public List<Row> characters = new List<Row>(); }
        [Serializable] class Row { public string id, name, outfit, outfitOf; public float height; public float[] skinRef, eyeRef, hairRef, beardRef; public bool armsFree = true, hasSkin = true, hasIris = true, hasHair = true, hasBeard; public int triangles; }

        /// <summary>The bones the game's animations and systems use: a character without one of them is not installed.</summary>
        static readonly HumanBodyBones[] Required = {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head,
            HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot };

        [MenuItem("Sidney Harbor/Characters/Install playable characters")]
        public static void Install()
        {
            Report.Clear(); Report.Add("SidneyAvatars.Install " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            string manifestPath = Root + "/characters_manifest.json";
            if (!File.Exists(manifestPath)) throw new FileNotFoundException("Run Tools/prepare_character.py first.", manifestPath);
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
            foreach (var d in new[] { Res, Res + "/Characters", Res + "/Thumbs" }) Directory.CreateDirectory(d);
            AssetDatabase.Refresh();
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SidneyCharacters.ControllerPath);
            if (!controller) throw new InvalidOperationException("Missing the player controller " + SidneyCharacters.ControllerPath);
            var clips = SidneyCharacters.Clips();
            var shader = Shader.Find("Sidney/Avatar");
            if (!shader) throw new InvalidOperationException("The Sidney/Avatar shader is missing.");

            var characters = new List<SidAvatarCatalog.CharacterEntry>();
            string only = SidSave.Arg("-sidneyAvatarsOnly");           // diagnosing some characters (ids, comma separated): the catalog is not written
            if (only != null) { var keep = only.Split(','); manifest.characters.RemoveAll(b => !keep.Contains(b.id)); }
            int wanted = manifest.characters.Count;
            foreach (var row in manifest.characters)
            {
                try
                {
                    var e = InstallCharacter(row, controller, clips, shader);
                    characters.Add(e);
                    Report.Add("  " + row.id.PadRight(26) + row.name + (string.IsNullOrEmpty(row.outfit) ? "" : ", " + row.outfit) + (row.armsFree ? "" : "  [an arm is joined to the body]") + (e.hasHair ? "" : "  [no hair colour]") + (e.hasBeard ? "  [beard colour]" : "") + (e.hasIris ? "" : "  [no eye colour]") + "  " + e.notes);
                }
                catch (Exception ex) { Report.Add("  " + row.id.PadRight(26) + "FAILED: " + ex.Message); Debug.LogError("SIDNEY_AVATARS " + row.id + ": " + ex); }
                EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect();
            }
            foreach (var c in characters) { string thumb = Res + "/Thumbs/" + c.id + ".png"; if (File.Exists(thumb)) Picture(thumb, 512, true); else Report.Add("  " + c.id + ": no tile picture " + thumb); }
            if (File.Exists(Res + "/background_costumization.png")) Picture(Res + "/background_costumization.png", 2048, false);
            else Report.Add("  background_costumization.png is missing from " + Res);

            if (only == null)
            {
                var cat = AssetDatabase.LoadAssetAtPath<SidAvatarCatalog>(CatalogPath);
                if (!cat) { cat = ScriptableObject.CreateInstance<SidAvatarCatalog>(); AssetDatabase.CreateAsset(cat, CatalogPath); }
                // Preserve portraits assigned by the profile art pass after the last import.
                foreach (var entry in characters)
                {
                    var existing = cat.characters?.FirstOrDefault(c => c.id == entry.id);
                    if (existing != null) entry.passportPortrait = existing.passportPortrait;
                }
                // an outfit without a portrait of its own shows its character's
                foreach (var entry in characters)
                    if (string.IsNullOrEmpty(entry.passportPortrait) && !string.IsNullOrEmpty(entry.outfitOf)) entry.passportPortrait = characters.FirstOrDefault(c => c.id == entry.outfitOf)?.passportPortrait;
                cat.characters = characters;
                EditorUtility.SetDirty(cat); AssetDatabase.SaveAssets();
                int outfits = characters.Count(c => !string.IsNullOrEmpty(c.outfitOf));
                Report.Add("catalog: " + (characters.Count - outfits) + " characters and " + outfits + " more outfits -> " + CatalogPath);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)); File.WriteAllLines(ReportPath, Report);
            foreach (var l in Report) Debug.Log("SIDNEY_AVATARS " + l);
            if (characters.Count != wanted) throw new InvalidOperationException("Some characters failed to install: see " + ReportPath);
        }

        static SidAvatarCatalog.CharacterEntry InstallCharacter(Row row, RuntimeAnimatorController controller, Dictionary<string, AnimationClip> clips, Shader shader)
        {
            string dir = Root + "/Characters/" + row.id, model = dir + "/" + row.id + ".fbx";
            if (!File.Exists(model)) throw new FileNotFoundException("missing " + model);
            // textures and the material first: importing them refreshes the asset database, and a model importer
            // whose settings are not saved yet would lose them
            string matPath = dir + "/" + row.id + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, matPath); }
            mat.shader = shader;
            mat.SetTexture("_MainTex", Texture(dir + "/" + row.id + "_color.png", true, false, 2048));
            mat.SetTexture("_BumpMap", File.Exists(dir + "/" + row.id + "_normal.png") ? Texture(dir + "/" + row.id + "_normal.png", false, true, 1024) : null);
            mat.SetTexture("_MaskTex", Texture(dir + "/" + row.id + "_mask.png", false, false, 2048));
            var skinRef = Rgb(row.skinRef, new Color(1, .65f, .48f)); var eyeRef = Rgb(row.eyeRef, new Color(.3f, .2f, .1f)); var hairRef = Rgb(row.hairRef, new Color(.34f, .2f, .1f));
            var beardRef = Rgb(row.beardRef, hairRef);
            mat.SetColor("_SkinRef", skinRef); mat.SetColor("_EyeRef", eyeRef); mat.SetColor("_HairRef", hairRef); mat.SetColor("_BeardRef", beardRef);
            mat.SetColor("_BeardColor", new Color(beardRef.r, beardRef.g, beardRef.b, 0));
            // strength 0: the texture as painted
            mat.SetColor("_SkinColor", new Color(skinRef.r, skinRef.g, skinRef.b, 0)); mat.SetColor("_EyeColor", new Color(eyeRef.r, eyeRef.g, eyeRef.b, 0)); mat.SetColor("_HairColor", new Color(hairRef.r, hairRef.g, hairRef.b, 0));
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
                var ch = go.GetComponent<SidCharacter>() ?? go.AddComponent<SidCharacter>();
                ch.castId = row.id; ch.displayName = row.name; ch.animator = anim; ch.npc = false; ch.lookTarget = null; ch.lookWeight = 0;
                string note = "";
                var renderers = go.GetComponentsInChildren<SkinnedMeshRenderer>();
                if (renderers.Length == 0) throw new InvalidOperationException("no skinned mesh");
                foreach (var skin in renderers)
                {
                    foreach (var m in skin.sharedMaterials) if (m != mat) note = "material was not remapped; ";
                    skin.sharedMaterial = mat;
                    skin.quality = SkinQuality.Bone4; skin.updateWhenOffscreen = false; skin.skinnedMotionVectors = false;
                    skin.localBounds = new Bounds(new Vector3(0, .78f, 0), new Vector3(2.4f, 2.4f, 2.4f));
                    if (skin.sharedMesh.boneWeights.Length == 0 && skin.sharedMesh.GetBonesPerVertex().Length == 0) throw new InvalidOperationException("the mesh has no skin weights");
                }
                note += Validate(row, go, anim, ch, renderers, clips);
                string prefabPath = Res + "/Characters/" + row.id + ".prefab";
                PrefabUtility.SaveAsPrefabAsset(go, prefabPath, out bool ok);
                if (!ok) throw new InvalidOperationException("could not save " + prefabPath);
                return new SidAvatarCatalog.CharacterEntry
                {
                    id = row.id, name = row.name, outfit = row.outfit ?? "", outfitOf = row.outfitOf ?? "", resource = "Avatars/Characters/" + row.id, thumb = "Avatars/Thumbs/" + row.id,
                    skinRef = skinRef, eyeRef = eyeRef, hairRef = hairRef, beardRef = beardRef, hasSkin = row.hasSkin, hasIris = row.hasIris, hasHair = row.hasHair, hasBeard = row.hasBeard,
                    height = row.height > 0 ? row.height : 1.5f, notes = note
                };
            }
            finally
            {
                if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>The rig acceptance every character must pass, measured on the posed mesh in the game's own clips:
        ///  - idle: the soles are on the ground (this sets the standing offset) and the height suits the player's capsule;
        ///  - every clip: no vertex flies off (a vertex without weights, or weighted to the wrong side, stretches
        ///    triangles across the body), and the left and right feet stay on their own sides at rest;
        /// Returns the note for the report; throws when the character must not be installed.</summary>
        static string Validate(Row row, GameObject go, Animator anim, SidCharacter ch, SkinnedMeshRenderer[] renderers, Dictionary<string, AnimationClip> clips)
        {
            clips.TryGetValue("Idle_Loop", out var idle);
            if (!idle) return "no idle clip: not posed";
            string posture = Posture(row, anim, clips);
            float bottom = 0, top = 0, reach = 0; var notes = new List<string>();
            float restEdge = LongestEdge(renderers, null);             // the bind pose's longest triangle edge
            AnimationMode.StartAnimationMode();
            try
            {
                foreach (var spec in new[] { ("Idle_Loop", .4f), ("Walk_Loop", .0f), ("Walk_Loop", .5f), ("Jog_Fwd_Loop", .25f), ("Sitting_Idle_Loop", .3f) })
                {
                    if (!clips.TryGetValue(spec.Item1, out var clip)) continue;
                    AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(go, clip, spec.Item2 * clip.length); AnimationMode.EndSampling();
                    float lo = float.PositiveInfinity, hi = float.NegativeInfinity, r = 0;
                    var posed = new List<Vector3[]>();
                    foreach (var skin in renderers)
                    {
                        var baked = new Mesh(); skin.BakeMesh(baked, true);
                        var toWorld = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                        var vs = baked.vertices;
                        for (int i = 0; i < vs.Length; i++) { vs[i] = toWorld.MultiplyPoint3x4(vs[i]); lo = Mathf.Min(lo, vs[i].y); hi = Mathf.Max(hi, vs[i].y); r = Mathf.Max(r, new Vector2(vs[i].x, vs[i].z).magnitude); }
                        posed.Add(vs); Object.DestroyImmediate(baked);
                    }
                    float edge = LongestEdge(renderers, posed);
                    if (edge > Mathf.Max(3.2f * restEdge, .2f)) throw new InvalidOperationException("the skin tears in " + spec.Item1 + " (a triangle edge of " + edge.ToString("0.00") + " m; " + restEdge.ToString("0.00") + " m at rest): a part is weighted to the wrong bone");
                    if (spec.Item1 == "Idle_Loop")
                    {
                        bottom = lo; top = hi; reach = r;
                        var lf = anim.GetBoneTransform(HumanBodyBones.LeftFoot).position; var rf = anim.GetBoneTransform(HumanBodyBones.RightFoot).position;
                        if (lf.x >= rf.x) throw new InvalidOperationException("the legs cross in the idle pose (left foot at x " + lf.x.ToString("0.00") + ", right at " + rf.x.ToString("0.00") + "): the leg bones are not one straight line each");
                        var head = anim.GetBoneTransform(HumanBodyBones.Head); var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                        if (head.position.y < hips.position.y + .2f) throw new InvalidOperationException("the head is not above the hips in the idle pose");
                    }
                    notes.Add(spec.Item1.Replace("_Loop", "").Replace("_Fwd", "") + "@" + spec.Item2.ToString("0.0#") + " edge " + edge.ToString("0.00"));
                }
            }
            finally { AnimationMode.StopAnimationMode(); }
            if (float.IsInfinity(bottom) || Mathf.Abs(bottom) > .25f) throw new InvalidOperationException("feet are " + bottom.ToString("0.00") + " m from the ground in the idle pose");
            ch.standingHeightOffset = .005f - bottom;
            if (top - bottom < .7f || top - bottom > 1.8f) throw new InvalidOperationException("height " + (top - bottom).ToString("0.00") + " m does not suit the player's capsule");
            return "idle height " + (top - bottom).ToString("0.00") + " m, reach " + reach.ToString("0.00") + " m, ground offset " + ch.standingHeightOffset.ToString("0.000") + ", human scale " + anim.humanScale.ToString("0.00")
                + ", " + row.triangles + " triangles; " + string.Join(", ", notes) + "; " + posture;
        }

        const string ReferencePrefab = "Assets/Sidney/Prefabs/Characters/hero_explorer.prefab";
        /// <summary>The posture test: in the game's clips the character's hips must tip as Alex's do.  A humanoid clip is
        /// worked out again for each skeleton, and a skeleton laid out differently stoops, leans back or sits wrong
        /// with the very same animation (Tools/prepare_character.py, skeleton, has the layout rules).  Throws when
        /// the hips are more than 2.5 degrees from Alex's in any of the poses.</summary>
        static string Posture(Row row, Animator anim, Dictionary<string, AnimationClip> clips)
        {
            var alexPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ReferencePrefab);
            if (!alexPrefab) return "posture not checked (no " + ReferencePrefab + ")";
            var alex = (GameObject)Object.Instantiate(alexPrefab); alex.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            try
            {
                var reference = alex.GetComponentInChildren<Animator>(); float worst = 0; string where = "";
                foreach (var spec in new[] { ("A_TPose", 0f), ("Idle_Loop", .4f), ("Walk_Loop", .25f), ("Sitting_Idle_Loop", .3f), ("Jump_Land", .3f) })
                {
                    if (!clips.TryGetValue(spec.Item1, out var clip)) continue;
                    float mine = HipsIn(anim, clip, spec.Item2), his = HipsIn(reference, clip, spec.Item2);
                    if (Mathf.Abs(mine - his) > worst) { worst = Mathf.Abs(mine - his); where = spec.Item1 + " (" + mine.ToString("0.0") + " against " + his.ToString("0.0") + ")"; }
                }
                if (worst > 2.5f) throw new InvalidOperationException("the posture differs from Alex's: the hips tip " + worst.ToString("0.0") + " degrees differently in " + where + ". The skeleton's spine joints or collarbones are not laid out as the pipeline lays them out.");
                return "posture within " + worst.ToString("0.0") + " deg of Alex";
            }
            finally { Object.DestroyImmediate(alex); }
        }
        static float HipsIn(Animator an, AnimationClip clip, float at)
        {
            an.applyRootMotion = false; an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var graph = UnityEngine.Playables.PlayableGraph.Create("posture"); graph.SetTimeUpdateMode(UnityEngine.Playables.DirectorUpdateMode.Manual);
            var output = UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "out", an); var cp = UnityEngine.Animations.AnimationClipPlayable.Create(graph, clip);
            cp.SetApplyFootIK(false); output.SetSourcePlayable(cp); cp.SetTime(at * clip.length); graph.Evaluate(0f); graph.Destroy();
            return SidneyRigLab.HipsPitch(an);
        }

        /// <summary>The longest triangle edge of the character's meshes: as they stand now (posed = null) or as posed.</summary>
        static float LongestEdge(SkinnedMeshRenderer[] renderers, List<Vector3[]> posed)
        {
            float longest = 0;
            for (int k = 0; k < renderers.Length; k++)
            {
                // (the asset mesh is not readable: a bake gives the triangles, and the vertices when none were handed in)
                var baked = new Mesh(); renderers[k].BakeMesh(baked, true);
                longest = Mathf.Max(longest, Longest(posed != null ? posed[k] : baked.vertices, baked.triangles));
                Object.DestroyImmediate(baked);
            }
            return longest;
        }
        static float Longest(Vector3[] vs, int[] tris)
        {
            float best = 0;
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 a = vs[tris[i]], b = vs[tris[i + 1]], c = vs[tris[i + 2]];
                best = Mathf.Max(best, Mathf.Max((a - b).sqrMagnitude, Mathf.Max((b - c).sqrMagnitude, (c - a).sqrMagnitude)));
            }
            return Mathf.Sqrt(best);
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
