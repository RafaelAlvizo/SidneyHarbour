using System;
using System.IO;
using System.Linq;
using SidneyHarbor.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Install the playable hero into the saved scene while preserving the existing polished town.
    /// Update 2.0: Alex is the only built-in hero; this is the scene part of SidneyWardrobe.Install (Player root,
    /// title stage, co-op prefabs).  The approved hero portrait is protected: it is only drawn when missing.</summary>
    public static class SidneyHeroScene
    {
        const string PortraitDir = "Assets/Sidney/Resources/Portraits";

        [MenuItem("Sidney Harbor/Characters/Refresh playable heroes in saved scene")]
        public static void Refresh()
        {
            var prefabs = SidLooks.Heroes.Select(h => SidneyCharacters.Prefab(h.id)).ToArray();
            if (prefabs.Any(p => !p)) throw new InvalidOperationException("Build every catalog hero prefab before refreshing the scene.");
            if (!Environment.GetCommandLineArgs().Contains("-skipHeroPortrait")) PortraitOnly();
            SidneyWardrobe.SceneOnly();
            Directory.CreateDirectory("Reports/Sidney");
            File.WriteAllText("Reports/Sidney/hero-scene.txt", "Playable hero: " + string.Join(", ", SidLooks.Heroes.Select(h => h.id)) + "\nExisting town preserved; see Reports/Sidney/Update2/wardrobe-install.txt.\n");
            Debug.Log("SIDNEY_HERO_SCENE installed " + SidLooks.Heroes.Length + " hero(es).");
        }

        /// <summary>Draw the heroes' portraits that do not exist yet (never redraws an approved one).</summary>
        public static void PortraitOnly()
        {
            foreach (var (id, _, _) in SidLooks.Heroes)
                if (!File.Exists(PortraitDir + "/" + id + ".png")) RenderPortrait(id);
        }

        static void RenderPortrait(string id)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = SidneyLook.Setup(null);
            SidneyLook.SetTime(14); RenderSettings.fog = false;
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.type == LightType.Directional)) light.intensity *= 0.72f;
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
            Directory.CreateDirectory(PortraitDir);
            string path = PortraitDir + "/" + id + ".png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            RenderTexture.active = null; camera.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(rt);
            if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
            UnityEngine.Object.DestroyImmediate(hero);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
    }
}
