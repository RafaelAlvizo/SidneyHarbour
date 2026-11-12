using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Animations;
using UnityEditor;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>How a skeleton's layout changes the posture Unity gives it.  A humanoid clip does not store bone
    /// rotations: Unity works the pose out again for each avatar, and where the joints sit in the bind pose decides how
    /// far the hips tip in every animation.  This builds bare skeletons (no mesh) from joint heights, plays the game's
    /// clips on them and prints how the hips and the limbs lean, beside the same numbers for Alex - so the rule the
    /// character pipeline follows (Tools/prepare_character.py, skeleton) can be measured instead of guessed.
    ///   -sidneyRigLab &lt;file&gt;    lines: name key=value ... (metres, Unity axes; missing keys take Alex's value)
    ///        hips legX legY kneeX kneeY kneeZ ankleX ankleY spine chest upperChest neck head shoulderIn shoulderX shoulderY shoulderZ elbowX wristX handX
    ///        clavY clavZ (the collarbone's inner end, when not level with the shoulder joint)
    ///   result: &lt;file&gt;.out.txt</summary>
    public static class SidneyRigLab
    {
        static readonly string[] Clips = { "A_TPose@0", "Idle_Loop@0.4", "Walk_Loop@0.25", "Sitting_Idle_Loop@0.3", "Jump_Land@0.3" };

        /// <summary>Alex's joints (hero_explorer.fbx), the reference every layout starts from.</summary>
        static Dictionary<string, float> Alex() => new Dictionary<string, float>
        {
            { "hips", .480f }, { "legX", .100f }, { "legY", .480f }, { "legZ", 0 }, { "kneeX", .100f }, { "kneeY", .290f }, { "kneeZ", .008f }, { "ankleX", .135f }, { "ankleY", .115f }, { "ankleZ", 0 },
            { "toeY", .055f }, { "toeZ", .105f }, { "spine", .540f }, { "chest", .630f }, { "upperChest", .710f }, { "neck", .780f }, { "head", .855f },
            { "shoulderIn", .035f }, { "shoulderX", .150f }, { "shoulderY", .755f }, { "shoulderZ", 0 }, { "elbowX", .284f }, { "wristX", .398f }, { "handX", .511f },
        };

        public static void Run()
        {
            string file = SidSave.Arg("-sidneyRigLab"); var log = new List<string>();
            try
            {
                var clips = SidneyCharacters.Clips();
                var poses = Clips.Select(c => c.Split('@')).Where(q => clips.ContainsKey(q[0])).Select(q => (clip: clips[q[0]], t: float.Parse(q[1], CultureInfo.InvariantCulture) * clips[q[0]].length, name: q[0])).ToList();
                log.Add("layout".PadRight(34) + string.Join("  ", poses.Select(p => p.name.Replace("_Loop", "").PadRight(22))));
                var alexPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Sidney/Prefabs/Characters/hero_explorer.prefab");
                if (alexPrefab)
                {
                    var go = (GameObject)Object.Instantiate(alexPrefab); go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    log.Add("hero_explorer (prefab)".PadRight(34) + Measure(go.GetComponentInChildren<Animator>(), poses));
                    Object.DestroyImmediate(go);
                }
                foreach (var raw in File.ReadAllLines(file))
                {
                    string line = raw.Trim(); if (line.Length == 0 || line.StartsWith("#")) continue;
                    var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); var j = Alex();
                    foreach (var kv in parts.Skip(1)) { var q = kv.Split('='); j[q[0]] = float.Parse(q[1], CultureInfo.InvariantCulture); }
                    GameObject root = null;
                    try { root = Build(parts[0], j, out var avatar); var an = root.AddComponent<Animator>(); an.avatar = avatar; log.Add(parts[0].PadRight(34) + Measure(an, poses)); }
                    catch (Exception e) { log.Add(parts[0].PadRight(34) + "FAILED " + e.Message); }
                    finally { if (root) Object.DestroyImmediate(root); }
                }
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); }
            File.WriteAllLines(file + ".out.txt", log);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>A bare skeleton with the 22 bones the characters have, in a T pose, and its humanoid avatar.</summary>
        static GameObject Build(string name, Dictionary<string, float> j, out Avatar avatar)
        {
            var root = new GameObject(name); var bones = new Dictionary<string, Transform>();
            Transform B(string n, string parent, float x, float y, float z)
            {
                var t = new GameObject(n).transform; t.SetParent(parent == null ? root.transform : bones[parent], true); t.position = new Vector3(x, y, z); t.rotation = Quaternion.identity; bones[n] = t; return t;
            }
            B("Hips", null, 0, j["hips"], 0); B("Spine", "Hips", 0, j["spine"], 0); B("Chest", "Spine", 0, j["chest"], 0); B("UpperChest", "Chest", 0, j["upperChest"], 0);
            B("Neck", "UpperChest", 0, j["neck"], 0); B("Head", "Neck", 0, j["head"], 0);
            foreach (var (side, s) in new[] { ("Left", -1f), ("Right", 1f) })
            {
                B(side + "Shoulder", "UpperChest", s * j["shoulderIn"], j.TryGetValue("clavY", out float cy) ? cy : j["shoulderY"], j.TryGetValue("clavZ", out float cz) ? cz : j["shoulderZ"]); B(side + "UpperArm", side + "Shoulder", s * j["shoulderX"], j["shoulderY"], j["shoulderZ"]);
                B(side + "LowerArm", side + "UpperArm", s * j["elbowX"], j["shoulderY"], j["shoulderZ"]); B(side + "Hand", side + "LowerArm", s * j["wristX"], j["shoulderY"], j["shoulderZ"]);
                B(side + "UpperLeg", "Hips", s * j["legX"], j["legY"], j["legZ"]); B(side + "LowerLeg", side + "UpperLeg", s * j["kneeX"], j["kneeY"], j["kneeZ"]);
                B(side + "Foot", side + "LowerLeg", s * j["ankleX"], j["ankleY"], j["ankleZ"]); B(side + "Toes", side + "Foot", s * j["ankleX"], j["toeY"], j["ankleZ"] + j["toeZ"]);
            }
            var human = new List<HumanBone>();
            foreach (string h in HumanTrait.BoneName) if (bones.ContainsKey(h.Replace(" ", ""))) { var hb = new HumanBone { boneName = h.Replace(" ", ""), humanName = h }; hb.limit.useDefaultValues = true; human.Add(hb); }
            var all = root.GetComponentsInChildren<Transform>(true);
            var hd = new HumanDescription
            {
                human = human.ToArray(), skeleton = all.Select(t => new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray(),
                upperArmTwist = .5f, lowerArmTwist = .5f, upperLegTwist = .5f, lowerLegTwist = .5f, armStretch = .05f, legStretch = .05f, hasTranslationDoF = false,
            };
            avatar = AvatarBuilder.BuildHumanAvatar(root, hd);
            if (!avatar || !avatar.isValid || !avatar.isHuman) throw new InvalidOperationException("no valid avatar");
            return root;
        }

        /// <summary>For each pose: the hips' pitch (degrees, + = tipped back), then torso / left thigh / left shin lean forward.</summary>
        static string Measure(Animator an, List<(AnimationClip clip, float t, string name)> poses)
        {
            var cells = new List<string>();
            foreach (var p in poses)
            {
                an.applyRootMotion = false; an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var graph = PlayableGraph.Create("lab"); graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                var output = AnimationPlayableOutput.Create(graph, "out", an); var cp = AnimationClipPlayable.Create(graph, p.clip);
                cp.SetApplyFootIK(false); output.SetSourcePlayable(cp); cp.SetTime(p.t); graph.Evaluate(0f); graph.Destroy();
                cells.Add(Posture(an).PadRight(22));
            }
            return string.Join("  ", cells);
        }

        /// <summary>"hips pitch | torso thigh shin" of the pose the animator holds now.</summary>
        public static string Posture(Animator an)
        {
            Func<HumanBodyBones, HumanBodyBones, bool, float> lean = (a, b, up) => { var d = an.GetBoneTransform(b).position - an.GetBoneTransform(a).position; d = Quaternion.Inverse(an.transform.rotation) * d; return Mathf.Atan2(d.z, up ? d.y : -d.y) * Mathf.Rad2Deg; };
            return HipsPitch(an).ToString("0.0") + " | " + lean(HumanBodyBones.Hips, HumanBodyBones.Head, true).ToString("0") + " " + lean(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, false).ToString("0") + " " + lean(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, false).ToString("0");
        }

        /// <summary>How far the pelvis is tipped: the pitch of the line from the middle of the hip joints to the spine
        /// joint, measured in the character's own frame (0 = upright, + = leaning forward).</summary>
        public static float HipsPitch(Animator an)
        {
            var l = an.GetBoneTransform(HumanBodyBones.LeftUpperLeg); var r = an.GetBoneTransform(HumanBodyBones.RightUpperLeg); var s = an.GetBoneTransform(HumanBodyBones.Chest);
            var d = Quaternion.Inverse(an.transform.rotation) * (s.position - (l.position + r.position) / 2);
            return Mathf.Atan2(d.z, d.y) * Mathf.Rad2Deg;
        }
    }
}
