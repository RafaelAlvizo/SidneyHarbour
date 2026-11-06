using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Batch-mode smoke test for the Blender -> Unity pipeline: imports the test
    /// street, renders screenshots and writes a JSON report (marker positions, bounds).</summary>
    public static class SidneyPipelineTest
    {
        [Serializable] class Report { public List<string> lines = new List<string>(); }

        [MenuItem("Sidney Harbor/Pipeline test render")]
        public static void Run()
        {
            var report = new Report();
            try
            {
                Directory.CreateDirectory("Reports/Sidney");
                SidneyMaterials.Build();
                SidneyMaterials.Remap("Assets/Sidney/Town");
                AssetDatabase.Refresh();
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Sidney/Town/test_street.fbx");
                if (!prefab) throw new Exception("test_street.fbx not imported");
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                foreach (var t in go.GetComponentsInChildren<Transform>())
                {
                    var r = t.GetComponent<Renderer>();
                    report.lines.Add(t.name + " pos=" + t.position + " rot=" + t.eulerAngles + " scale=" + t.lossyScale + (r ? " bounds=" + r.bounds.center + " size=" + r.bounds.size + " mats=" + string.Join(",", r.sharedMaterials.Select(m => m ? m.name + ":" + m.shader.name : "null")) : ""));
                    var mf = t.GetComponent<MeshFilter>();
                    if (mf && mf.sharedMesh) report.lines.Add("   mesh verts=" + mf.sharedMesh.vertexCount + " colors=" + mf.sharedMesh.colors32.Length + " uv=" + mf.sharedMesh.uv.Length + " sub=" + mf.sharedMesh.subMeshCount);
                }
                var cam = SidneyLook.Setup(null);
                Shot(cam, new Vector3(-28, 1.7f, 9), new Vector3(5, 4, -4), "pipeline-street.png", 60);
                Shot(cam, new Vector3(10, 1.7f, 22), new Vector3(4, 3, 32), "pipeline-house.png", 55);
                Shot(cam, new Vector3(0, 30, 45), new Vector3(0, 0, 0), "pipeline-markers.png", 60);
                SidneyLook.SetTime(19.6f);
                Shot(cam, new Vector3(-28, 1.7f, 9), new Vector3(5, 4, -4), "pipeline-street-dusk.png", 60);
                SidneyLook.SetTime(22.5f);
                Shot(cam, new Vector3(-28, 1.7f, 9), new Vector3(5, 4, -4), "pipeline-street-night.png", 60);
                report.lines.Add("OK");
            }
            catch (Exception e) { report.lines.Add("EXCEPTION " + e); Debug.LogException(e); }
            File.WriteAllText("Reports/Sidney/pipeline-report.json", JsonUtility.ToJson(report, true));
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        public static void Shot(Camera cam, Vector3 pos, Vector3 look, string file, float fov = 60, int w = 1600, int h = 900)
        {
            cam.transform.position = pos; cam.transform.LookAt(look); cam.fieldOfView = fov;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            cam.targetTexture = rt;
            // two renders so temporal / probe updates settle
            cam.Render(); cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine("Reports/Sidney", file), tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex);
        }
    }

    /// <summary>Shared look setup for editor renders and the built scene: sun, sky, fog, post.</summary>
    public static class SidneyLook
    {
        static Light sun;
        public static Camera Setup(Camera cam)
        {
            if (!cam)
            {
                cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            // quality pass: 0.08 / 9000 left 24-bit depth too coarse for the 1-3 cm layers of window glass, lane
            // paint and kerbs beyond ~150 m. The farthest peaks end ~3.8 km out, so 4.5 km is enough.
            cam.nearClipPlane = .2f; cam.farClipPlane = 4500; cam.allowHDR = true; cam.allowMSAA = false;
            cam.renderingPath = RenderingPath.DeferredShading; cam.clearFlags = CameraClearFlags.Skybox;
            var sky = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/SidneySky.mat");
            if (!sky) { sky = new Material(Shader.Find("Sidney/Sky")); Directory.CreateDirectory("Assets/Sidney/Materials"); AssetDatabase.CreateAsset(sky, "Assets/Sidney/Materials/SidneySky.mat"); }
            sky.SetTexture("_CloudTex", SidneyMaterials.FindTexture("T_CloudNoise"));
            sky.SetColor("_ZenithDay", new Color(.18f, .5f, .92f)); sky.SetColor("_HorizonDay", new Color(.74f, .88f, .96f));
            sky.SetColor("_ZenithNight", new Color(.015f, .03f, .10f)); sky.SetColor("_HorizonNight", new Color(.06f, .10f, .22f));   // night lighting pass: deep moonlit blue, not violet
            sky.SetColor("_Dusk", new Color(1f, .62f, .4f)); sky.SetColor("_DuskHigh", new Color(.55f, .42f, .75f));
            sky.SetFloat("_Cover", .42f); sky.SetFloat("_Exposure", 1f);
            RenderSettings.skybox = sky;
            sun = UnityEngine.Object.FindObjectsByType<Light>().FirstOrDefault(l => l.type == LightType.Directional);
            if (!sun) { sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; }
            sun.shadows = LightShadows.Soft; sun.shadowStrength = .6f; sun.shadowBias = .04f; sun.shadowNormalBias = .35f;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential;
            QualitySettings.shadowDistance = 140; QualitySettings.shadowCascades = 4; QualitySettings.shadowResolution = ShadowResolution.VeryHigh; QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowCascade4Split = new Vector3(.05f, .15f, .4f);
            SetTime(14.5f);
            var probe = UnityEngine.Object.FindAnyObjectByType<ReflectionProbe>();
            if (!probe) { probe = new GameObject("Sky reflection").AddComponent<ReflectionProbe>(); }
            probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.EveryFrame; probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.size = new Vector3(4000, 1000, 4000); probe.resolution = 128; probe.cullingMask = 0; probe.clearFlags = ReflectionProbeClearFlags.Skybox; probe.hdr = true;
            var layer = cam.GetComponent<PostProcessLayer>() ?? cam.gameObject.AddComponent<PostProcessLayer>();
            layer.Init(AssetDatabase.LoadAssetAtPath<PostProcessResources>("Packages/com.unity.postprocessing/PostProcessing/PostProcessResources.asset"));
            layer.volumeLayer = 1; layer.volumeTrigger = cam.transform; layer.antialiasingMode = PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing;
            var vol = UnityEngine.Object.FindAnyObjectByType<PostProcessVolume>();
            if (!vol) { vol = new GameObject("Post").AddComponent<PostProcessVolume>(); vol.isGlobal = true; }
            vol.sharedProfile = Profile();
            return cam;
        }

        public static PostProcessProfile Profile()
        {
            string path = "Assets/Sidney/Materials/SidneyPost.asset";
            var p = AssetDatabase.LoadAssetAtPath<PostProcessProfile>(path);
            if (!p) { p = ScriptableObject.CreateInstance<PostProcessProfile>(); AssetDatabase.CreateAsset(p, path); }
            foreach (var s in p.settings.ToArray()) { p.RemoveSettings(s.GetType()); UnityEngine.Object.DestroyImmediate(s, true); }
            // warm, gently saturated grade (no filmic crush). Quality pass (Oct 2026): the earlier
            // +0.1 EV / +24 saturation / wide bloom (threshold 1, diffusion 8) veiled every sunlit wall
            // and the sky in a white haze and pushed lawns to neon; keep the warmth, restore contrast.
            var cg = p.AddSettings<ColorGrading>(); cg.enabled.Override(true); cg.tonemapper.Override(Tonemapper.Neutral); cg.postExposure.Override(0f); cg.saturation.Override(8); cg.contrast.Override(18); cg.temperature.Override(8); cg.tint.Override(3);
            cg.lift.Override(new Vector4(1f, .97f, 1.04f, 0f)); cg.gamma.Override(new Vector4(1.02f, 1f, .97f, 0f)); cg.gain.Override(new Vector4(1.03f, 1f, .95f, 0f)); AssetDatabase.AddObjectToAsset(cg, p);
            var ao = p.AddSettings<AmbientOcclusion>(); ao.enabled.Override(true); ao.mode.Override(AmbientOcclusionMode.MultiScaleVolumetricObscurance); ao.intensity.Override(.6f); ao.thicknessModifier.Override(1f); ao.color.Override(new Color(.26f, .14f, .3f)); AssetDatabase.AddObjectToAsset(ao, p);
            var bl = p.AddSettings<Bloom>(); bl.enabled.Override(true); bl.intensity.Override(.35f); bl.threshold.Override(1.25f); bl.softKnee.Override(.5f); bl.diffusion.Override(6); bl.color.Override(new Color(1f, .88f, .72f)); AssetDatabase.AddObjectToAsset(bl, p);
            var vg = p.AddSettings<Vignette>(); vg.enabled.Override(true); vg.intensity.Override(.18f); vg.smoothness.Override(.5f); vg.color.Override(new Color(.25f, .15f, .3f)); AssetDatabase.AddObjectToAsset(vg, p);
            AssetDatabase.SaveAssets();
            return p;
        }

        /// <summary>Editor-time mirror of the runtime day cycle (hours 0-24).</summary>
        public static void SetTime(float hours, Vector3? viewer = null)
        {
            float night = SidneyHarbor.SidneyDayCycle.Apply(hours, sun, 0.35f);
            SidneyHarbor.SidneyDayCycle.UpdateLamps(UnityEngine.Object.FindObjectsByType<SidneyHarbor.SidneyLamp>(), night, viewer ?? Vector3.zero);
        }
    }
}
