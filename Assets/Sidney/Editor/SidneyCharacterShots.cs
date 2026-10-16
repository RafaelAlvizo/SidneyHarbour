using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Batch renders of the cast: lineup (idle / walk), face close-ups and the cast on Beacon Avenue.</summary>
    public static class SidneyCharacterShots
    {
        [MenuItem("Sidney Harbor/Characters/Render cast shots")]
        public static void Run()
        {
            var log = new List<string>();
            Directory.CreateDirectory("Reports/Sidney/chars");
            try
            {
                SidneyDeploy.UnpackIfPresent();
                SidneyCharacters.Build();
                log.AddRange(SidneyCharacters.Log);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var cam = SidneyLook.Setup(null);
                SidneyLook.SetTime(15.5f);
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.transform.localScale = Vector3.one * 6;
                var gm = new Material(Shader.Find("Standard")); gm.color = new Color(0.55f, 0.53f, 0.5f); ground.GetComponent<Renderer>().sharedMaterial = gm;
                var ids = new[] { "maggie", "rosa", "evelyn", "nora", "hal", "daniel", "june", "bea", "priya", "tom", "grace", "walter", "player" };
                var chars = new List<GameObject>();
                for (int i = 0; i < ids.Length; i++)
                {
                    var p = SidneyCharacters.Prefab(ids[i]);
                    if (!p) { log.Add("no prefab " + ids[i]); continue; }
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(p);
                    go.transform.position = new Vector3((i - (ids.Length - 1) / 2f) * 0.85f, 0, 0);
                    go.transform.rotation = Quaternion.Euler(0, 180, 0);
                    chars.Add(go);
                }
                var clips = SidneyCharacters.Clips();
                void Pose(float speed, float time)
                {
                    string cn = speed < 0.5f ? "Idle_Loop" : "Walk_Loop";
                    if (!clips.TryGetValue(cn, out var clip)) { log.Add("no clip " + cn); return; }
                    AnimationMode.StartAnimationMode();
                    AnimationMode.BeginSampling();
                    foreach (var go in chars) AnimationMode.SampleAnimationClip(go, clip, time);
                    AnimationMode.EndSampling();
                }
                Pose(0, 0.6f);
                SidneyPipelineTest.Shot(cam, new Vector3(0, 1.3f, -9.5f), new Vector3(0, 0.95f, 0), "chars/01-lineup-idle.png", 50, 2000, 900);
                // faces (first six)
                for (int i = 0; i < chars.Count; i++)
                {
                    var head = chars[i].GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                    var hp = head ? head.position + Vector3.up * 0.08f : chars[i].transform.position + Vector3.up * 1.6f;
                    SidneyPipelineTest.Shot(cam, hp + new Vector3(0.3f, 0.02f, -1.2f), hp, "chars/face-" + ids[Math.Min(i, ids.Length - 1)] + ".png", 32, 600, 700);
                }
                Pose(1.35f, 0.45f);
                SidneyPipelineTest.Shot(cam, new Vector3(-3, 1.4f, -7.5f), new Vector3(0, 0.95f, 0), "chars/02-lineup-walk.png", 50, 2000, 900);
                // golden hour, three-quarter view
                SidneyLook.SetTime(18.8f);
                Pose(0, 1.2f);
                SidneyPipelineTest.Shot(cam, new Vector3(4.5f, 1.5f, -5.5f), new Vector3(-0.5f, 1.0f, 0), "chars/03-lineup-golden.png", 45, 2000, 900);
                log.Add("OK");
            }
            catch (Exception e) { log.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllLines("Reports/Sidney/chars/log.txt", log);
        }
    }
}
