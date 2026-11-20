using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Character pipeline: materials from characters.json, humanoid import of the
    /// cast + Quaternius animation library, the shared animator controller and prefabs.</summary>
    public static class SidneyCharacters
    {
        public const string Dir = "Assets/Sidney/Characters", MatDir = Dir + "/Materials", AnimDir = "Assets/Sidney/Animations", PrefabDir = "Assets/Sidney/Prefabs/Characters";
        public const string ControllerPath = AnimDir + "/SidneyCharacter.controller";
        const string UALSource = "ArtSource/City/Quaternius/universal-animation-library/Universal Animation Library[Standard]/Unity/UAL1_Standard.fbx";
        public static List<string> Log = new List<string>();

        [MenuItem("Sidney Harbor/Characters/Rebuild characters")]
        public static void Build()
        {
            Log.Clear();
            Directory.CreateDirectory(MatDir); Directory.CreateDirectory(AnimDir); Directory.CreateDirectory(PrefabDir);
            EnsureAnimations();
            SidneyCharacterPolish.BuildGestures();
            FixAvatars();
            var mats = BuildMaterials();
            Remap(mats);
            var ac = BuildController();
            BuildPrefabs(ac);
            SidneyImportedHero.Build();
            AssetDatabase.SaveAssets();
            foreach (var l in Log) Debug.Log("SIDNEY_CHAR " + l);
        }

        // ------------------------------------------------------------ animations
        static void EnsureAnimations()
        {
            string dst = AnimDir + "/UAL1_Standard.fbx";
            if (!File.Exists(dst))
            {
                if (File.Exists(UALSource)) { File.Copy(UALSource, dst); AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceUpdate); Log.Add("copied animation library"); }
                else Log.Add("animation library missing at " + UALSource);
            }
            foreach (var f in Directory.GetFiles(AnimDir, "*.fbx")) AssetDatabase.ImportAsset(f.Replace('\\', '/'));
        }

        public static Dictionary<string, AnimationClip> Clips()
        {
            var d = new Dictionary<string, AnimationClip>();
            foreach (var f in Directory.GetFiles(AnimDir, "*.fbx"))
                foreach (var c in AssetDatabase.LoadAllAssetsAtPath(f.Replace('\\', '/')).OfType<AnimationClip>())
                {
                    if (c.name.StartsWith("__preview__")) continue;
                    string n = c.name.Contains("|") ? c.name.Substring(c.name.LastIndexOf('|') + 1) : c.name;
                    d[n] = c;
                }
            foreach (var f in Directory.GetFiles(AnimDir, "*.anim"))
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(f.Replace('\\', '/'));
                if (clip) d[clip.name] = clip;
            }
            return d;
        }

        // ------------------------------------------------------------ avatars
        /// <summary>The characters' bones already carry Unity's humanoid names, so map them
        /// one-to-one (this also replaces any stale mapping left in the .meta by older models).</summary>
        static void FixAvatars()
        {
            foreach (var path in Directory.GetFiles(Dir, "*.fbx"))
            {
                string asset = path.Replace('\\', '/');
                var imp = AssetImporter.GetAtPath(asset) as ModelImporter; if (!imp) continue;
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(asset); if (!model) continue;
                var av = AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Avatar>().FirstOrDefault();
                var all = model.GetComponentsInChildren<Transform>(true);
                bool stale = !av || !av.isHuman || imp.humanDescription.human == null || imp.humanDescription.human.Any(h => !all.Any(t => t.name == h.boneName));
                if (!stale) continue;
                var human = new List<HumanBone>();
                foreach (var hn in HumanTrait.BoneName)
                {
                    var t = all.FirstOrDefault(x => x.name == hn); if (!t) continue;
                    var hb = new HumanBone { boneName = t.name, humanName = hn }; hb.limit.useDefaultValues = true;
                    human.Add(hb);
                }
                var skel = all.Select(t => new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray();
                var hd = imp.humanDescription;
                hd.human = human.ToArray(); hd.skeleton = skel;
                hd.upperArmTwist = 0.5f; hd.lowerArmTwist = 0.5f; hd.upperLegTwist = 0.5f; hd.lowerLegTwist = 0.5f; hd.armStretch = 0.05f; hd.legStretch = 0.05f; hd.feetSpacing = 0; hd.hasTranslationDoF = false;
                imp.animationType = ModelImporterAnimationType.Human;
                imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                imp.humanDescription = hd;
                imp.SaveAndReimport();
                var av2 = AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Avatar>().FirstOrDefault();
                Log.Add("avatar remapped " + Path.GetFileNameWithoutExtension(asset) + " bones " + human.Count + " human=" + (av2 && av2.isHuman));
            }
        }

        // ------------------------------------------------------------ materials
        static Dictionary<string, Material> BuildMaterials()
        {
            var res = new Dictionary<string, Material>();
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(Dir + "/characters.json");
            if (!ta) { Log.Add("characters.json missing"); return res; }
            var root = (Dictionary<string, object>)SidneyJson.Parse(ta.text);
            var rows = (Dictionary<string, object>)root["materials"];
            foreach (var kv in rows)
            {
                var r = (Dictionary<string, object>)kv.Value;
                string kind = r.S("kind", "lit");
                string shader = kind == "toy" ? "Sidney/Toy" : kind == "skin" ? "Sidney/Skin" : kind == "hair" ? "Sidney/Hair" : kind == "cloth" ? "Sidney/Cloth" : kind == "eye" ? "Sidney/Eye" : "Standard";
                string path = MatDir + "/" + kv.Key + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                var sh = Shader.Find(shader) ?? Shader.Find("Standard");
                if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } else m.shader = sh;
                var col = Col(r.L("color"), Color.white);
                string tex = r.S("texture", "");
                if (!string.IsNullOrEmpty(tex)) m.SetTexture("_MainTex", SidneyMaterials.FindTexture(tex));
                switch (kind)
                {
                    case "cloth": m.SetColor("_Color", col); m.SetColor("_Color2", Col(r.L("color2"), col)); m.SetTextureScale("_MainTex", Vector2.one * (float)r.F("scale", 1)); break;
                    case "hair": m.SetColor("_Color", col * 0.85f); m.SetFloat("_Spec1", 0.16f); m.SetFloat("_Spec2", 0.26f); break;
                    case "skin": case "eye": break;
                    case "toy":
                        m.SetColor("_Color", col); m.SetFloat("_Rim", r.S("role") == "face" ? 0f : 0.28f); m.SetFloat("_Gloss", r.S("role") == "face" ? 0.6f : r.S("role") == "hair" ? 0.25f : 0.1f);
                        // the heroes get a softer, clay-like light falloff
                        bool soft = r.ContainsKey("soft") && r["soft"] is bool sb && sb;
                        m.SetFloat("_RampLo", soft ? -0.35f : -0.05f); m.SetFloat("_RampHi", soft ? 0.6f : 0.28f);
                        if (soft) { m.SetFloat("_Rim", 0.2f); m.SetColor("_Shadow", new Color(0.86f, 0.74f, 0.78f)); }
                        break;
                    default: m.SetColor("_Color", col); m.SetFloat("_Glossiness", r.F("smoothness", 0.3f)); m.SetFloat("_Metallic", r.F("metallic", 0f)); break;
                }
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                res[kv.Key] = m;
            }
            Log.Add("materials " + res.Count);
            return res;
        }

        static Color Col(List<object> l, Color def)
        {
            if (l == null || l.Count < 3) return def;
            return new Color((float)(double)l[0], (float)(double)l[1], (float)(double)l[2], 1);
        }

        static void Remap(Dictionary<string, Material> mats)
        {
            foreach (var path in Directory.GetFiles(Dir, "*.fbx"))
            {
                string asset = path.Replace('\\', '/');
                var imp = AssetImporter.GetAtPath(asset) as ModelImporter;
                if (!imp) continue;
                bool changed = false;
                foreach (var mat in AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Material>())
                    if (mats.TryGetValue(mat.name, out var rep)) { imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), mat.name), rep); changed = true; }
                if (changed) imp.SaveAndReimport();
            }
        }

        // ------------------------------------------------------------ animator
        static AnimatorController BuildController()
        {
            var clips = Clips();
            Log.Add("clips " + clips.Count + ": " + string.Join(",", clips.Keys.Take(60)));
            AnimationClip C(params string[] names)
            {
                foreach (var n in names) if (clips.TryGetValue(n, out var c)) return c;
                foreach (var n in names) { var k = clips.Keys.FirstOrDefault(x => x.Contains(n)); if (k != null) return clips[k]; }
                Log.Add("missing clip " + names[0]);
                return null;
            }
            AssetDatabase.DeleteAsset(ControllerPath);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter("Sitting", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Talking", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Kneel", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Dance", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Swim", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Act", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("ActId", AnimatorControllerParameterType.Int);
            ac.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Down", AnimatorControllerParameterType.Bool);
            ac.AddParameter(new AnimatorControllerParameter { name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            var layers = ac.layers; layers[0].iKPass = true; ac.layers = layers;
            var sm = ac.layers[0].stateMachine;

            var loco = ac.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendParameter = "Speed"; tree.useAutomaticThresholds = false;
            tree.AddChild(C("Idle_Loop"), 0f);
            tree.AddChild(C("Walk_Loop"), 1.35f);
            tree.AddChild(C("Jog_Fwd_Loop"), 3.3f);
            tree.AddChild(C("Sprint_Loop"), 5.8f);
            sm.defaultState = loco;

            AnimatorState S(string name, AnimationClip clip, float speed = 1)
            {
                var s = sm.AddState(name); s.motion = clip; s.speed = speed; return s;
            }
            AnimatorStateTransition T(AnimatorState a, AnimatorState b, float dur = 0.2f, bool exit = false, float exitTime = 0.9f)
            {
                var t = a.AddTransition(b); t.duration = dur; t.hasExitTime = exit; if (exit) t.exitTime = exitTime; return t;
            }
            var talk = S("Talk", C("Idle_Talking_Loop"));
            var sitIn = S("SitEnter", C("Sitting_Enter"));
            var sit = S("Sit", C("Sitting_Idle_Loop"));
            var sitTalk = S("SitTalk", C("Sitting_Talking_Loop"));
            var sitOut = S("SitExit", C("Sitting_Exit"));
            var kneel = S("Kneel", C("Fixing_Kneeling"));
            var dance = S("Dance", C("Dance_Loop"));
            var swim = S("Swim", C("Swim_Fwd_Loop", "Swim_Idle_Loop"));
            var interact = S("Interact", C("Interact"));
            var pick = S("PickUp", C("PickUp_Table"));
            var wave = S("Wave", C("SH_Wave", "Spell_Simple_Enter"));
            var clap = S("Clap", C("SH_Clap", "Interact"));
            var cast = S("Cast", C("SH_Cast", "Sword_Attack"), 0.8f);
            var point = S("Point", C("SH_Point", "Interact"));
            var cheer = S("Cheer", C("SH_Cheer"));
            var bow = S("Bow", C("SH_Bow"));
            var shrug = S("Shrug", C("SH_Shrug"));
            var stretch = S("Stretch", C("SH_Stretch"));

            T(loco, talk).AddCondition(AnimatorConditionMode.If, 0, "Talking");
            T(talk, loco).AddCondition(AnimatorConditionMode.IfNot, 0, "Talking");
            var tt = T(talk, loco); tt.AddCondition(AnimatorConditionMode.Greater, 0.3f, "Speed");
            T(loco, sitIn, 0.15f).AddCondition(AnimatorConditionMode.If, 0, "Sitting");
            T(sitIn, sit, 0.2f, true, 0.92f);
            T(sitIn, sitOut, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0, "Sitting");
            T(sit, sitTalk).AddCondition(AnimatorConditionMode.If, 0, "Talking");
            T(sitTalk, sit).AddCondition(AnimatorConditionMode.IfNot, 0, "Talking");
            T(sit, sitOut).AddCondition(AnimatorConditionMode.IfNot, 0, "Sitting");
            T(sitTalk, sitOut).AddCondition(AnimatorConditionMode.IfNot, 0, "Sitting");
            T(sitOut, loco, 0.2f, true, 0.85f);
            T(loco, kneel, 0.35f).AddCondition(AnimatorConditionMode.If, 0, "Kneel");
            T(kneel, loco, 0.35f).AddCondition(AnimatorConditionMode.IfNot, 0, "Kneel");
            T(loco, dance, 0.3f).AddCondition(AnimatorConditionMode.If, 0, "Dance");
            T(dance, loco, 0.3f).AddCondition(AnimatorConditionMode.IfNot, 0, "Dance");
            T(loco, swim, 0.4f).AddCondition(AnimatorConditionMode.If, 0, "Swim");
            T(swim, loco, 0.4f).AddCondition(AnimatorConditionMode.IfNot, 0, "Swim");
            // jumping: take-off, airborne loop, landing
            var jStart = S("JumpStart", C("Jump_Start"), 1.3f);
            var jLoop = S("JumpLoop", C("Jump_Loop"));
            var jLand = S("JumpLand", C("Jump_Land"), 1.4f);
            T(loco, jStart, 0.08f).AddCondition(AnimatorConditionMode.If, 0, "Jump");
            T(talk, jStart, 0.08f).AddCondition(AnimatorConditionMode.If, 0, "Jump");
            T(jStart, jLoop, 0.12f, true, 0.85f);
            var jsl = T(jStart, jLand, 0.08f, true, 0.35f); jsl.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            T(jLoop, jLand, 0.08f).AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            T(jLand, loco, 0.15f, true, 0.6f);
            var jlr = T(jLand, loco, 0.12f); jlr.AddCondition(AnimatorConditionMode.Greater, 1.0f, "Speed");
            // knocked over by a car (a cartoon flop) and back up again
            var down = S("Down", C("Death01", "Hit_Chest"), 1.25f);
            T(loco, down, 0.08f).AddCondition(AnimatorConditionMode.If, 0, "Down");
            T(talk, down, 0.08f).AddCondition(AnimatorConditionMode.If, 0, "Down");
            T(down, loco, 0.45f).AddCondition(AnimatorConditionMode.IfNot, 0, "Down");
            int id = 1;
            foreach (var st in new[] { interact, pick, wave, clap, cast, point, cheer, bow, shrug, stretch })
            {
                st.tag = "Gesture";
                var tr = T(loco, st, 0.15f); tr.AddCondition(AnimatorConditionMode.If, 0, "Act"); tr.AddCondition(AnimatorConditionMode.Equals, id, "ActId");
                var tr2 = T(talk, st, 0.15f); tr2.AddCondition(AnimatorConditionMode.If, 0, "Act"); tr2.AddCondition(AnimatorConditionMode.Equals, id, "ActId");
                T(st, loco, 0.25f, true, 0.88f);
                T(st, loco, 0.12f).AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");
                id++;
            }
            // the emotes update: the new wave, the handshake and the second and third dances (clips made by SidneyEmoteAnimation)
            SidneyEmoteAnimation.Wire(ac);
            EditorUtility.SetDirty(ac);
            return ac;
        }

        // ------------------------------------------------------------ prefabs
        static void BuildPrefabs(AnimatorController ac)
        {
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(Dir + "/characters.json");
            var names = new Dictionary<string, string>();
            if (ta)
            {
                var root = (Dictionary<string, object>)SidneyJson.Parse(ta.text);
                foreach (var o in root.L("cast")) { var d = (Dictionary<string, object>)o; names[d.S("id")] = d.S("name"); }
            }
            foreach (var path in Directory.GetFiles(Dir, "*.fbx"))
            {
                string asset = path.Replace('\\', '/');
                string id = Path.GetFileNameWithoutExtension(asset);
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
                if (!model) continue;
                var avatar = AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Avatar>().FirstOrDefault();
                if (!avatar || !avatar.isValid || !avatar.isHuman) Log.Add("avatar problem for " + id + " valid=" + (avatar && avatar.isValid) + " human=" + (avatar && avatar.isHuman));
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
                var anim = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
                anim.runtimeAnimatorController = ac; anim.avatar = avatar; anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                var ch = go.GetComponent<SidCharacter>() ?? go.AddComponent<SidCharacter>();
                ch.castId = id; ch.displayName = names.TryGetValue(id, out var n) ? n : id; ch.animator = anim;
                // Update 2.0: a neighbour / townsperson keeps the NPC controller and grounding SidneyNpcAnimation gave it
                // (never the heroes or the player, which stay on the shared controller above)
                SidneyNpcAnimation.CarryOver(PrefabDir + "/" + id + ".prefab", id, anim, ch);
                SidneyCharacterPolish.AddBlinkShapes(go, id);
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>()) { smr.updateWhenOffscreen = false; smr.quality = SkinQuality.Bone4; smr.skinnedMotionVectors = false; }
                // v0.10: the smooth (subdivided) body up close, the plain one (<name>_LOD1) further off, culled when tiny
                var skins = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var far = skins.Where(r => r.name.EndsWith("_LOD1")).Cast<Renderer>().ToArray();
                if (far.Length > 0)
                {
                    foreach (var r in far) ((SkinnedMeshRenderer)r).quality = SkinQuality.Bone2;
                    var near = skins.Where(r => !r.name.EndsWith("_LOD1")).Cast<Renderer>().ToArray();
                    var lg = go.GetComponent<LODGroup>(); if (!lg) lg = go.AddComponent<LODGroup>();
                    lg.SetLODs(new[] { new LOD(0.1f, near), new LOD(0.008f, far) });
                    lg.fadeMode = LODFadeMode.None;
                    lg.RecalculateBounds();
                }
                PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/" + id + ".prefab");
                UnityEngine.Object.DestroyImmediate(go);
                Log.Add("prefab " + id + (avatar ? " human=" + avatar.isHuman : " no avatar"));
            }
        }

        public static GameObject Prefab(string id) => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + id + ".prefab");
    }
}
