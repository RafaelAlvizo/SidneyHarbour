using System;
using System.IO;
using System.Linq;
using SidneyHarbor.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Install a newly authored hero while preserving the existing polished town.</summary>
    public static class SidneyHeroScene
    {
        [MenuItem("Sidney Harbor/Characters/Refresh playable heroes in saved scene")]
        public static void Refresh()
        {
            var prefabs = SidLooks.Heroes.Select(h => SidneyCharacters.Prefab(h.id)).ToArray();
            if (prefabs.Any(p => !p)) throw new InvalidOperationException("Build every catalog hero prefab before refreshing the scene.");
            if (!Environment.GetCommandLineArgs().Contains("-skipHeroPortrait")) RenderPortrait("hero_explorer");
            var scene = EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
            var player = UnityEngine.Object.FindAnyObjectByType<SidPlayer>();
            if (!player) throw new InvalidOperationException("Saved scene has no player.");
            var heroes = new SidCharacter[prefabs.Length];
            for (int i = 0; i < prefabs.Length; i++)
            {
                string id = SidLooks.Heroes[i].id;
                heroes[i] = player.GetComponentsInChildren<SidCharacter>(true).FirstOrDefault(h => h.castId == id);
                if (!heroes[i])
                {
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[i]);
                    instance.transform.SetParent(player.transform, false);
                    heroes[i] = instance.GetComponent<SidCharacter>();
                }
                var animator = heroes[i].animator;
                if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.avatar.isHuman || !animator.runtimeAnimatorController)
                    throw new InvalidOperationException(id + " needs a valid humanoid avatar and controller.");
                heroes[i].gameObject.SetActive(i == 1);
            }
            player.heroes = heroes; player.body = heroes[Mathf.Min(1, heroes.Length - 1)];
            var net = UnityEngine.Object.FindAnyObjectByType<SidNet>();
            if (net) net.heroPrefabs = prefabs;
            var stage = UnityEngine.Object.FindAnyObjectByType<SidMenuStage>();
            if (stage) SidneyCozyTown.ConfigureTitleHeroes(stage);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Reports/Sidney");
            File.WriteAllText("Reports/Sidney/hero-scene.txt", "Playable heroes: " + string.Join(", ", heroes.Select(h => h.castId)) + "\nTitle displays: " + (stage ? stage.heroes.Length : 0) + "\nAlex portrait rendered; existing town preserved.\n");
            Debug.Log("SIDNEY_HERO_SCENE installed " + heroes.Length + " heroes.");
        }

        public static void PortraitOnly() => RenderPortrait("hero_explorer");

        static void RenderPortrait(string id)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = SidneyLook.Setup(null);
            SidneyLook.SetTime(14); RenderSettings.fog = false;
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>().Where(l => l.type == LightType.Directional)) light.intensity *= 0.72f;
            RenderSettings.ambientSkyColor *= 0.72f; RenderSettings.ambientEquatorColor *= 0.72f; RenderSettings.ambientGroundColor *= 0.72f;
            var hero = (GameObject)PrefabUtility.InstantiatePrefab(SidneyCharacters.Prefab(id));
            hero.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, 180, 0));
            var animator = hero.GetComponent<Animator>();
            if (!animator || !animator.isHuman) throw new InvalidOperationException("Cannot render portrait for invalid hero " + id);
            var clips = SidneyCharacters.Clips();
            if (clips.TryGetValue("Idle_Loop", out var idle))
            {
                AnimationMode.StartAnimationMode(); AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(hero, idle, 0.4f); AnimationMode.EndSampling();
            }
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            var center = head.position + Vector3.up * 0.12f;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = SidUI.Hex("#E9DFCB");
            camera.transform.position = center + new Vector3(0.18f, 0.05f, -1.85f);
            camera.transform.LookAt(center); camera.fieldOfView = 30;
            var rt = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            camera.targetTexture = rt; camera.Render(); camera.Render();
            RenderTexture.active = rt;
            var texture = new Texture2D(512, 512, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); texture.Apply();
            const string folder = "Assets/Sidney/Resources/Portraits";
            Directory.CreateDirectory(folder);
            string path = folder + "/" + id + ".png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            RenderTexture.active = null; camera.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(rt);
            if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
            UnityEngine.Object.DestroyImmediate(hero);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
    }
}
