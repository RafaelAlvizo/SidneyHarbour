using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Build-time facial shapes and humanoid gestures for the existing painted toy cast.</summary>
    public static class SidneyCharacterPolish
    {
        const string MeshDir = "Assets/Sidney/Characters/FacialMeshes";

        public static void BuildGestures()
        {
            var clips = SidneyCharacters.Clips();
            if (!clips.TryGetValue("Idle_Loop", out var idle)) throw new InvalidOperationException("Idle_Loop is required for the character gesture set.");
            Make("Cheer", 2.4f, ("Left Arm Down-Up", 0.8f), ("Right Arm Down-Up", 0.8f), ("Left Forearm Stretch", 0.25f), ("Right Forearm Stretch", 0.25f), ("Head Nod Down-Up", 0.15f));
            Make("Bow", 2.8f, ("Spine Front-Back", -0.65f), ("Chest Front-Back", -0.45f), ("Head Nod Down-Up", -0.3f), ("Left Arm Front-Back", -0.12f), ("Right Arm Front-Back", -0.12f));
            Make("Shrug", 2.6f, ("Left Shoulder Down-Up", 0.55f), ("Right Shoulder Down-Up", 0.55f), ("Left Arm Down-Up", -0.35f), ("Right Arm Down-Up", -0.35f), ("Left Forearm Stretch", -0.7f), ("Right Forearm Stretch", -0.7f), ("Left Forearm Twist In-Out", 0.5f), ("Right Forearm Twist In-Out", -0.5f), ("Head Tilt Left-Right", 0.18f));
            Make("Stretch", 3.5f, ("Left Arm Down-Up", 0.95f), ("Right Arm Down-Up", 0.95f), ("Left Arm Front-Back", 0.15f), ("Right Arm Front-Back", 0.15f), ("Left Forearm Stretch", 0.7f), ("Right Forearm Stretch", 0.7f), ("Spine Front-Back", -0.15f), ("Chest Left-Right", 0.16f));
            AssetDatabase.SaveAssets();

            void Make(string name, float length, params (string muscle, float pose)[] poses)
            {
                // Keep the neutral clip's complete humanoid root/leg tracks, then pose only the upper body.
                var clip = UnityEngine.Object.Instantiate(idle); clip.name = "SH_" + name;
                foreach (var pose in poses)
                {
                    if (!HumanTrait.MuscleName.Contains(pose.muscle)) throw new InvalidOperationException("Unknown humanoid muscle: " + pose.muscle);
                    var binding = EditorCurveBinding.FloatCurve("", typeof(Animator), pose.muscle);
                    var original = AnimationUtility.GetEditorCurve(idle, binding);
                    float rest = original != null ? original.Evaluate(0) : 0;
                    var curve = new AnimationCurve(new Keyframe(0, rest), new Keyframe(length * 0.26f, pose.pose),
                        new Keyframe(length * 0.62f, pose.pose), new Keyframe(length, rest));
                    for (int k = 0; k < curve.length; k++)
                    {
                        AnimationUtility.SetKeyLeftTangentMode(curve, k, AnimationUtility.TangentMode.ClampedAuto);
                        AnimationUtility.SetKeyRightTangentMode(curve, k, AnimationUtility.TangentMode.ClampedAuto);
                    }
                    AnimationUtility.SetEditorCurve(clip, binding, curve);
                }
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = false; settings.loopBlend = false; settings.startTime = 0; settings.stopTime = length;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                string path = SidneyCharacters.AnimDir + "/" + clip.name + ".anim";
                var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                if (existing) { EditorUtility.CopySerialized(clip, existing); UnityEngine.Object.DestroyImmediate(clip); EditorUtility.SetDirty(existing); }
                else AssetDatabase.CreateAsset(clip, path);
            }
        }

        public static void AddBlinkShapes(GameObject model, string id)
        {
            Directory.CreateDirectory(MeshDir);
            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var source = renderer.sharedMesh;
                if (!source) continue;
                int face = Array.FindIndex(renderer.sharedMaterials, m => m && m.name == "CH_Face");
                if (face < 0 || face >= source.subMeshCount) continue;
                // These are the same rest-space dimensions used by make_characters.py. Restrict the
                // deformation to the painted eye islands; the skin, brows, mouth and accessories stay intact.
                var vertices = source.vertices;
                var colors = source.colors;
                var delta = new Vector3[vertices.Length];
                var meshToBody = model.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                var bodyToMesh = meshToBody.inverse;
                var faceVertices = source.GetIndices(face).Distinct().ToArray();
                int count = 0;
                float forward = 0;
                foreach (int i in faceVertices)
                {
                    var p = meshToBody.MultiplyPoint3x4(vertices[i]);
                    if (p.y > 0.97f && p.y < 1.09f) forward += p.z;
                }
                float sign = forward < 0 ? -1 : 1;
                foreach (int i in faceVertices)
                {
                    var p = meshToBody.MultiplyPoint3x4(vertices[i]);
                    if (Mathf.Abs(p.x) < 0.04f || Mathf.Abs(p.x) > 0.185f || p.y < 0.965f || p.y > 1.105f || p.z * sign < 0.17f) continue;
                    float x = (Mathf.Abs(p.x) - 0.106f) / 0.052f;
                    var closed = p;
                    closed.y = 1.025f + (p.y - 1.03f) * 0.045f - 0.005f * x * x;
                    // Follow the curved cheek surface at the closed lid height. White catchlights
                    // disappear under the lid, leaving a dark curved lash instead of a white slit.
                    bool highlight = colors.Length == vertices.Length && colors[i].r > 0.72f && colors[i].g > 0.72f && colors[i].b > 0.72f;
                    closed.z = sign * (FaceDepth(closed.x, closed.y) + (highlight ? -0.008f : 0.003f));
                    delta[i] = bodyToMesh.MultiplyPoint3x4(closed) - vertices[i]; count++;
                }
                if (count < 30) { SidneyCharacters.Log.Add("blink skipped " + id + "/" + renderer.name + ": eye vertices " + count); continue; }
                var mesh = UnityEngine.Object.Instantiate(source);
                mesh.name = source.name + "_Face";
                mesh.AddBlendShapeFrame("SidneyBlink", 100, delta, new Vector3[vertices.Length], new Vector3[vertices.Length]);
                string path = MeshDir + "/" + id + "_" + renderer.name + ".asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing) { EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); EditorUtility.SetDirty(existing); mesh = existing; }
                else AssetDatabase.CreateAsset(mesh, path);
                renderer.sharedMesh = mesh;
                SidneyCharacters.Log.Add("blink " + id + "/" + renderer.name + ": " + count + " eye vertices");
            }
        }

        static float FaceDepth(float x, float y)
        {
            float lo = 0, hi = Mathf.PI;
            for (int i = 0; i < 20; i++)
            {
                float ph = (lo + hi) * 0.5f, c = Mathf.Cos(ph);
                float t = Mathf.Clamp01((c - 0.3f) / -0.8f); t = t * t * (3 - 2 * t);
                float z = 1.075f + Mathf.Lerp(0.286f, 0.246f, t) * c;
                if (z > y) lo = ph; else hi = ph;
            }
            float angle = (lo + hi) * 0.5f, s = Mathf.Sin(angle);
            float low = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.35f, 2.45f, angle));
            float rx = 0.292f + 0.012f * low;
            float a = Mathf.Asin(Mathf.Clamp(x / (rx * s), -1, 1)), front = Mathf.Cos(a);
            return 0.01f + (0.266f + 0.024f * low * front * front) * s * front;
        }
    }
}
