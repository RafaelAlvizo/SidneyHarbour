using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Settings-only visual regression check. Uses a temporary scene and never saves player settings.</summary>
    public static class SidSettingsLayoutCheck
    {
        const string Folder = "Reports/SettingsLayout";
        static readonly BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Static;
        static int checks;

        public static void Run()
        {
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Directory.CreateDirectory(Folder);
                SidUI.Init();
                var camera = new GameObject("Settings capture camera").AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.25f,.4f,.35f);
                SidUI.Root.renderMode = RenderMode.ScreenSpaceCamera; SidUI.Root.worldCamera = camera; SidUI.Root.planeDistance = 1;
                foreach (var size in new[] { new Vector2Int(1920,1080), new Vector2Int(1280,720), new Vector2Int(1024,768), new Vector2Int(800,600) })
                foreach (float textScale in new[] { 1f, 1.4f })
                {
                    SidUI.Scale = textScale;
                    var texture = new RenderTexture(size.x, size.y, 24); camera.targetTexture = texture;
                    var scaler = SidUI.Root.GetComponent<CanvasScaler>(); scaler.enabled = false;
                    SidUI.Root.scaleFactor = 1;
                    var body = Window("Settings", "gear", new Vector2(1760,680), out var root);
                    SidMenu.SettingsPanel(body); Layout();
                    string[] categories = { "Audio", "Graphics", "Controls", "Comfort & accessibility" };
                    int[] sliders = { 4, 1, 1, 0 };
                    var nav = root.GetComponentsInChildren<Button>().Where(b => b.transform.parent.name == "VStack" && b.transform.parent.parent.name == "Categories").ToArray();
                    Require(nav.Length == 4, "four category buttons");
                    for (int i=0;i<4;i++)
                    {
                        if (i>0) nav[i].onClick.Invoke();
                        Layout();
                        var panel = root.GetComponentsInChildren<RectTransform>().Single(r => r.name == "Selected category");
                        Require(panel.GetComponentsInChildren<Slider>().Length == sliders[i], categories[i] + " exposes only its own sliders");
                        Bounds(panel);
                        Capture(camera, texture, size.x + "x" + size.y + "-" + textScale + "-" + i);
                    }
                    UnityEngine.Object.DestroyImmediate(root);
                    body = Window("Voice chat", "mic", new Vector2(1760,850), out root,
                        "Talk to players near you in online sessions. Voices fade with distance.");
                    var view = root.AddComponent<SidVoiceSettingsView>(); view.Body = body;
                    typeof(SidVoiceSettings).GetMethod("Build", Private).Invoke(null, new object[] { view }); Layout();
                    Require(body.GetComponentsInChildren<Slider>().Length == 4, "voice level controls retained");
                    Require(body.GetComponentsInChildren<RectTransform>().Any(r => r.name == "Threshold"), "live meter threshold retained");
                    Bounds(body); Capture(camera, texture, size.x + "x" + size.y + "-" + textScale + "-voice");
                    UnityEngine.Object.DestroyImmediate(root); camera.targetTexture = null; UnityEngine.Object.DestroyImmediate(texture);
                }
                File.WriteAllText(Folder + "/results.txt", "PASS: " + checks + " Settings layout checks; 40 captures across four resolutions and two text scales.\n");
                Debug.Log("Settings layout PASS: " + checks + " checks");
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); File.WriteAllText(Folder + "/results.txt", "FAIL: " + e); EditorApplication.Exit(1); }
        }

        static RectTransform Window(string title, string icon, Vector2 size, out GameObject root, string subtitle = null)
        {
            object[] args = { title, icon, null, size, (Action)(() => {}), subtitle };
            var type = typeof(SidMenu).Assembly.GetType("SidneyHarbor.Game.SidSettingsUI");
            var body = (RectTransform)type.GetMethod("Window", Private).Invoke(null, args);
            root = (GameObject)args[2]; return body;
        }

        static void Layout()
        {
            Canvas.ForceUpdateCanvases();
            foreach (var fit in SidUI.Root.GetComponentsInChildren<SidScreenFit>()) fit.Refresh();
            Canvas.ForceUpdateCanvases();
            foreach (var r in SidUI.Root.GetComponentsInChildren<RectTransform>())
                if (r.GetComponent<LayoutGroup>()) LayoutRebuilder.ForceRebuildLayoutImmediate(r);
            Canvas.ForceUpdateCanvases();
        }

        static void Bounds(RectTransform frame)
        {
            foreach (var control in frame.GetComponentsInChildren<Selectable>())
            {
                if (control.GetComponentInParent<ScrollRect>()) continue;
                var corners = new Vector3[4]; ((RectTransform)control.transform).GetWorldCorners(corners);
                foreach (var p in corners)
                {
                    var local = frame.InverseTransformPoint(p); var r = frame.rect; r.xMin -= 1; r.yMin -= 1; r.xMax += 1; r.yMax += 1;
                    Require(r.Contains(local), control.name + " stays inside " + frame.name);
                }
            }
        }

        static void Capture(Camera camera, RenderTexture texture, string name)
        {
            camera.Render(); var previous = RenderTexture.active; RenderTexture.active = texture;
            var image = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0); image.Apply();
            File.WriteAllBytes(Folder + "/" + name + ".png", image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image); RenderTexture.active = previous;
        }

        static void Require(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
    }
}
