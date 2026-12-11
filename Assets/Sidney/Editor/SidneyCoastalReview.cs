using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    // Run in the town with SidTitleScreenRunner.RunInGame, -sidneyCoastalReview <folder>
    // and -sidneySaveDir <throwaway folder>. Capture from the actual gameplay camera and HUD.
    [InitializeOnLoad]
    static class SidneyCoastalReview
    {
        static readonly string folder = SidSave.Arg("-sidneyCoastalReview");
        static readonly Vector3[] positions = { Vector3.zero, new Vector3(8, 3.5f, -70) };
        static readonly Vector3[] targets = { Vector3.zero, new Vector3(51, 0.5f, -84) };
        static readonly string[] views = { "stitchery", "pier" };
        static readonly string[] looks = { "daylight", "sunset", "after-rain" };
        static int step, frame;
        static double next;
        static double hudDeadline;
        static SidCoastalPilot pilot;

        static SidneyCoastalReview()
        {
            if (!string.IsNullOrEmpty(folder) && !string.IsNullOrEmpty(SidSave.Arg("-sidneySaveDir")))
                EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || !SidWorld.I || !SidGame.I || EditorApplication.timeSinceStartup < next) return;
            try
            {
                next = EditorApplication.timeSinceStartup + 1;
                if (step == 0)
                {
                    Directory.CreateDirectory(Path.Combine(folder, "before"));
                    Directory.CreateDirectory(Path.Combine(folder, "after"));
                    SidGame.I.NewGame("Coastal review", new SidLook());
                    step++;
                    next += 5;
                    return;
                }
                if (step == 1)
                {
                    if (!SidGame.I.Started) return;
                    if (!Application.isBatchMode)
                        EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView")).Focus();
                    pilot = SidWorld.I.GetComponent<SidCoastalPilot>();
                    var face = pilot.storefront;
                    positions[0] = face.position + face.forward * 15 + face.right * 4.5f + Vector3.up * 2.7f;
                    targets[0] = face.position - face.forward * 1.4f + Vector3.up * 2.9f;
                    var plot = SidHousing.I.NearestFreePlot(new Vector3(-114, 0, -94));
                    if (plot != null) SidHousing.I.TestClaim(plot.id, "");
                    SidWorld.I.clockRunning = false;
                    step++;
                    next += 2;
                    return;
                }
                bool after = frame % 2 != 0;
                int view = frame / 2 / looks.Length, condition = frame / 2 % looks.Length;
                if (step == 2)
                {
                    var world = SidWorld.I;
                    pilot.enabled = after;
                    foreach (var finish in pilot.finishes)
                    {
                        var expected = after ? finish.replacement : finish.original;
                        if (!finish.root.GetComponentsInChildren<MeshRenderer>(true).Any(r => r.sharedMaterials.Contains(expected)))
                            throw new InvalidOperationException("Missing finish " + expected.name + " on " + finish.root.name);
                    }
                    world.SetClock(condition == 0 ? 720 : 17.55f * 60);
                    world.SetWeatherChoice(condition == 2 ? 3 : 1, false);
                    if (condition == 2)
                    {
                        world.weather.TestSetWeather(1, false);
                        world.weather.TestFastForward(29);
                    }
                    var p = positions[view];
                    var direction = Vector3.ProjectOnPlane(targets[view] - p, Vector3.up).normalized;
                    Vector3 stand = p + direction * 5.8f;
                    stand.y = SidCozyData.Ground(stand, 0.2f) + 0.05f;
                    SidPlayer.I.Teleport(stand, Quaternion.LookRotation(direction).eulerAngles.y);
                    SidCamera.I.Shot(p, targets[view], SidCamera.FollowFov);
                    step++;
                    next += 2;
                    return;
                }
                string file = Path.GetFullPath(Path.Combine(folder, after ? "after" : "before", views[view] + "-" + looks[condition] + ".png"));
                if (step == 3)
                {
                    Render(file, view);
                    if (!Application.isBatchMode && condition == 1)
                    {
                        ScreenCapture.CaptureScreenshot(Path.ChangeExtension(file, ".hud.png"));
                        hudDeadline = EditorApplication.timeSinceStartup + 15;
                    }
                    Debug.Log("Coastal review " + file + " " + SidWorld.I.weather.Describe()
                        + " sunset blend " + Shader.GetGlobalFloat("_SidCoastalDusk").ToString("F2")
                        + " water blend " + Shader.GetGlobalFloat("_SidCoastalWater").ToString("F2"));
                    step++;
                    return;
                }
                if (!File.Exists(file)) throw new IOException("Screenshot was not written: " + file);
                if (!Application.isBatchMode && condition == 1 && !File.Exists(Path.ChangeExtension(file, ".hud.png")))
                {
                    if (EditorApplication.timeSinceStartup < hudDeadline) return;
                    Debug.LogWarning("The Game view did not present a HUD frame for " + file);
                }
                frame++;
                if (frame == 2 * views.Length * looks.Length) { EditorApplication.update -= Tick; EditorApplication.Exit(0); }
                step = 2;
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.update -= Tick; EditorApplication.Exit(1); }
        }

        static void Render(string file, int view)
        {
            var camera = SidCamera.I.cam;
            camera.transform.SetPositionAndRotation(positions[view], Quaternion.LookRotation(targets[view] - positions[view]));
            camera.fieldOfView = SidCamera.FollowFov;
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            var target = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(file, pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
