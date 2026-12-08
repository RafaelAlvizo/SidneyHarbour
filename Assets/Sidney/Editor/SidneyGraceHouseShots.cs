using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Grace's House (ticket 14J, Dec 2026, Reports/Sidney/GraceHouse): review pictures of the site from fixed
    /// cameras, the same before and after.  Changes nothing.  -graceShotTag before|after (default after); needs -Graphics.</summary>
    public static class SidneyGraceHouseShots
    {
        const string ReportDir = "Reports/Sidney/GraceHouse";

        [MenuItem("Sidney Harbor/Grace's House/Review shots (saved scene)")]
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int ti = Array.IndexOf(args, "-graceShotTag");
            string tag = ti >= 0 && ti + 1 < args.Length ? args[ti + 1] : "after";
            bool ok = false;
            try
            {
                EditorSceneManager.OpenScene("Assets/Sidney/Scenes/Sidney.unity", OpenSceneMode.Single);
                Shots(tag);
                ok = true;
            }
            catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        public static void Shots(string tag)
        {
            string dir = ReportDir + "/shots-" + tag;
            Directory.CreateDirectory(dir);
            SidneyLook.SetTime(13f);
            var camGo = new GameObject("ShotCam"); var cam = camGo.AddComponent<Camera>(); cam.nearClipPlane = 0.1f; cam.farClipPlane = 900; cam.clearFlags = CameraClearFlags.Skybox;
            Shot(cam, dir, "01-overview-from-west", new Vector3(-118, 42, 128), new Vector3(-10, 0, 132), 55);
            Shot(cam, dir, "02-site-from-mount-baker-ave", new Vector3(-50, 18, 182), new Vector3(-50, 2, 138), 58);
            Shot(cam, dir, "03-top-site", new Vector3(-50, 70, 138), new Vector3(-50, 0, 138), 55, true);
            Shot(cam, dir, "04-top-marina", new Vector3(40, 190, 185), new Vector3(40, 0, 185), 55, true);
            Shot(cam, dir, "05-top-hotel-platform", new Vector3(0, 110, 110), new Vector3(0, 0, 110), 55, true);
            Shot(cam, dir, "06-marina-from-promenade", new Vector3(-40, 40, 110), new Vector3(30, 0, 185), 58);
            Shot(cam, dir, "07-site-from-south-garden", new Vector3(-48, 14, 102), new Vector3(-50, 2, 140), 60);
            Shot(cam, dir, "08-site-from-promenade", new Vector3(-18, 6, 150), new Vector3(-55, 3, 140), 60);
            Shot(cam, dir, "09-top-wide", new Vector3(-20, 260, 150), new Vector3(-20, 0, 150), 55, true);
            Shot(cam, dir, "10-park-corner", new Vector3(-4, 14, 72), new Vector3(-4, 0, 94), 60);
            var estate = SidneyPolish.GhLoad();
            Vector3 E(float x, float y, float z) => estate.W(x, y, z, 0.15f);
            Shot(cam, dir, "11-front-close", E(2, 4.5f, 19), E(2, 2.5f, 0), 60);
            Shot(cam, dir, "12-back-garden", E(0, 9, -32), E(0, 2, -13), 60);
            if (tag != "before")
            {
                var F = Matrix4x4.TRS(estate.W(0, -152f, 0, 0), estate.Rot, Vector3.one);
                Vector3 G(float x, float y, float z) => F.MultiplyPoint3x4(new Vector3(x, y, z));
                Vector3 U(float x, float y, float z) => F.MultiplyPoint3x4(new Vector3(x + 40, y, z));
                RenderSettings.ambientLight = new Color(0.75f, 0.7f, 0.65f); RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (l.type == LightType.Directional) l.shadows = LightShadows.None;
                Shot(cam, dir, "20-vestibule", G(4.0f, 1.65f, -0.5f), G(4.0f, 1.5f, -8f), 68);
                Shot(cam, dir, "21-great-room", G(5.4f, 2.0f, -5.0f), G(-3.0f, 1.3f, -8.0f), 70);
                Shot(cam, dir, "22-kitchen", G(-3.4f, 2.2f, -5.0f), G(3.0f, 1.2f, -12.4f), 70);
                Shot(cam, dir, "23-studio", G(-5.0f, 2.3f, -0.6f), G(-8.0f, 1.0f, -9.5f), 72);
                Shot(cam, dir, "24-graces-bedroom", U(-4.5f, 2.1f, -6.9f), U(-8.8f, 0.9f, -11.5f), 70);
                Shot(cam, dir, "25-top-ground-floor", G(0f, 30f, -6.6f), G(0f, 0f, -6.6f), 45, true);
                Shot(cam, dir, "26-top-upper-floor", U(-2.4f, 30f, -6.6f), U(-2.4f, 0f, -6.6f), 45, true);
            }
            Object.DestroyImmediate(camGo);
        }

        static void Shot(Camera cam, string dir, string name, Vector3 at, Vector3 look, float fov, bool top = false)
        {
            cam.transform.position = at; cam.fieldOfView = fov;
            if (top) cam.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward); else cam.transform.LookAt(look);
            var rt = new RenderTexture(1400, 900, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(1400, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1400, 900), 0, 0); tex.Apply();
            File.WriteAllBytes(dir + "/" + name + ".png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }
    }
}
