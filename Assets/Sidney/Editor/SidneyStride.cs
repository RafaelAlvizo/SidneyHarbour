using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Measures how fast a character's walk and jog cycles carry it over the ground at normal playback
    /// (quality pass, Oct 2026): the feet's backward speed relative to the hips while planted. SidStride uses it
    /// to keep townsfolk feet from skating. Results are cached per prefab.</summary>
    public static class SidneyStride
    {
        static readonly Dictionary<string, (float walk, float jog)> Cache = new Dictionary<string, (float, float)>();
        public static readonly List<string> Log = new List<string>();

        public static (float walk, float jog) For(GameObject instance)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromSource(instance) ?? instance;
            string key = AssetDatabase.GetAssetPath(source); if (string.IsNullOrEmpty(key)) key = source.name;
            if (Cache.TryGetValue(key, out var hit)) return hit;
            var clips = SidneyCharacters.Clips();
            var go = Object.Instantiate(source); go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            (float, float) result = (0, 0);
            try
            {
                var anim = go.GetComponent<Animator>();
                if (anim && anim.isHuman && clips.TryGetValue("Walk_Loop", out var walk) && clips.TryGetValue("Jog_Fwd_Loop", out var jog))
                    result = (Measure(go, anim, walk), Measure(go, anim, jog));
            }
            finally { if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode(); Object.DestroyImmediate(go); }
            Cache[key] = result;
            Log.Add("stride " + source.name + " walk " + result.Item1.ToString("0.00") + " m/s, jog " + result.Item2.ToString("0.00") + " m/s");
            return result;
        }

        /// <summary>Frame-by-frame dump of one body's walk and jog cycles (Reports/Sidney/QualityPass/stride-diagnose.txt).</summary>
        public static void Diagnose()
        {
            var rows = new List<string>();
            foreach (var id in new[] { "folk_0", "nora" })
            {
                var go = Object.Instantiate(SidneyCharacters.Prefab(id)); go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var anim = go.GetComponent<Animator>(); var clips = SidneyCharacters.Clips();
                rows.Add(id + " humanScale " + anim.humanScale + " applyRootMotion " + anim.applyRootMotion);
                foreach (var cn in new[] { "Walk_Loop", "Jog_Fwd_Loop" })
                {
                    var clip = clips[cn]; rows.Add(cn + " length " + clip.length + " loop " + clip.isLooping + " root motion curves " + clip.hasRootCurves + " motion curves " + clip.hasMotionCurves + " averageSpeed " + clip.averageSpeed + " apparentSpeed " + clip.apparentSpeed);
                    var hips = anim.GetBoneTransform(HumanBodyBones.Hips); var lf = anim.GetBoneTransform(HumanBodyBones.LeftFoot); var rf = anim.GetBoneTransform(HumanBodyBones.RightFoot);
                    AnimationMode.StartAnimationMode();
                    for (int i = 0; i <= 30; i++)
                    {
                        AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(go, clip, clip.length * i / 30); AnimationMode.EndSampling();
                        rows.Add(string.Format("  t {0:0.000} root {1} hips {2} L {3} R {4}", clip.length * i / 30, go.transform.position.ToString("F3"), hips.position.ToString("F3"), lf.position.ToString("F3"), rf.position.ToString("F3")));
                    }
                    AnimationMode.StopAnimationMode();
                }
                Object.DestroyImmediate(go);
            }
            System.IO.File.WriteAllLines("Reports/Sidney/QualityPass/stride-diagnose.txt", rows);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Runs the real animator state machine (not a sampled clip) on a few characters in an empty scene and
        /// renders them (Reports/Sidney/QualityPass/animator-*.png): what the game shows at a given Speed.</summary>
        public static void DiagnoseAnimator()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            var cam = SidneyLook.Setup(null); SidneyLook.SetTime(11);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.transform.localScale = Vector3.one * 4;
            var ids = new[] { "Assets/Sidney/Expansion/Prefabs/poppy.prefab", "Assets/Sidney/Expansion/Prefabs/hazel.prefab", "Assets/Sidney/Prefabs/Characters/folk_3.prefab", "Assets/Sidney/Prefabs/Characters/hero_girl.prefab" };
            var anims = new List<Animator>(); var rows = new List<string>();
            for (int i = 0; i < ids.Length; i++)
            {
                var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ids[i])); go.transform.position = new Vector3(-2.1f + i * 1.4f, 0, 0); go.transform.rotation = Quaternion.Euler(0, 180, 0);
                var a = go.GetComponent<Animator>(); a.cullingMode = AnimatorCullingMode.AlwaysAnimate; a.Rebind(); anims.Add(a);
            }
            foreach (var (label, speed) in new[] { ("idle", 0f), ("walk", 1.35f) })
            {
                foreach (var a in anims) { a.SetFloat("Speed", speed); a.Play("Locomotion", 0, 0); }
                for (int f = 0; f < 40; f++) foreach (var a in anims) a.Update(1 / 30f);
                foreach (var a in anims)
                {
                    var st = a.GetCurrentAnimatorStateInfo(0); var clips = a.GetCurrentAnimatorClipInfo(0);
                    rows.Add(label + " " + a.name + " state Locomotion=" + st.IsName("Locomotion") + " clips " + string.Join(", ", clips.Select(c => (c.clip ? c.clip.name : "NULL") + ":" + c.weight.ToString("0.00"))) + " humanScale " + a.humanScale);
                }
                SidneyPipelineTest.Shot(cam, new Vector3(0, 1.0f, -4.2f), new Vector3(0, 0.65f, 0), "QualityPass/animator-" + label + ".png", 40, 1280, 720);
            }
            System.IO.File.WriteAllLines("Reports/Sidney/QualityPass/animator-diagnose.txt", rows);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        static float Measure(GameObject go, Animator anim, AnimationClip clip)
        {
            const int N = 90;
            var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            var feet = new[] { anim.GetBoneTransform(HumanBodyBones.LeftFoot), anim.GetBoneTransform(HumanBodyBones.RightFoot) };
            if (!hips || feet.Any(f => !f)) return 0;
            var rel = new Vector3[2, N]; var y = new float[2, N];
            AnimationMode.StartAnimationMode();
            for (int i = 0; i < N; i++)
            {
                AnimationMode.BeginSampling(); AnimationMode.SampleAnimationClip(go, clip, clip.length * i / N); AnimationMode.EndSampling();
                for (int k = 0; k < 2; k++) { rel[k, i] = feet[k].position - hips.position; y[k, i] = feet[k].position.y; }
            }
            AnimationMode.StopAnimationMode();
            float dt = clip.length / N; var speeds = new List<float>();
            for (int k = 0; k < 2; k++)
            {
                float min = float.MaxValue; for (int i = 0; i < N; i++) min = Mathf.Min(min, y[k, i]);
                for (int i = 0; i < N; i++)
                {
                    int j = (i + 1) % N;
                    if (y[k, i] > min + 0.015f || y[k, j] > min + 0.015f) continue;      // both frames planted
                    var d = rel[k, j] - rel[k, i]; d.y = 0;
                    speeds.Add(d.magnitude / dt);
                }
            }
            if (speeds.Count < 4) return 0;
            speeds.Sort();
            return speeds[speeds.Count / 2];
        }
    }
}
