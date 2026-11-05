using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Profiling;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in, isolated-save comparison of original and repaired furniture in the same house.
    /// Profiling and screenshot readbacks run separately. Normal gameplay never enters this code.</summary>
    public static class SidFurnitureMotionProfile
    {
        public static bool Enabled => Environment.GetCommandLineArgs().Contains("-sidneyMotionProfile");
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public static IEnumerator Run(SidFurniture[] pieces, string reportFolder, Action<string> info)
        {
            if (!Debug.isDebugBuild || string.IsNullOrEmpty(SidSave.Arg("-sidneySaveDir")))
                throw new InvalidOperationException("Motion profiling requires a development player and an explicit isolated save directory");
            string folder = Path.Combine(reportFolder, "motion-profile"); Directory.CreateDirectory(folder);
            var filters = new List<(MeshFilter filter, Mesh original, Mesh repaired)>();
            var renderers = new List<(MeshRenderer renderer, Material[] original, Material[] repaired)>();
            foreach (var piece in pieces)
            {
                var prefab = SidHome.I.Prefab(piece.item);
                if (!prefab) continue;
                var instance = piece.GetComponentsInChildren<MeshFilter>(true);
                var source = prefab.GetComponentsInChildren<MeshFilter>(true);
                if (instance.Length != source.Length) continue;
                for (int i = 0; i < instance.Length; i++)
                {
                    if (!instance[i].sharedMesh || !instance[i].sharedMesh.name.EndsWith("_stable", StringComparison.Ordinal)) continue;
                    filters.Add((instance[i], source[i].sharedMesh, instance[i].sharedMesh));
                    var renderer = instance[i].GetComponent<MeshRenderer>();
                    var original = source[i].GetComponent<MeshRenderer>();
                    if (renderer && original) renderers.Add((renderer, original.sharedMaterials, renderer.sharedMaterials));
                }
            }
            if (filters.Count == 0) throw new InvalidOperationException("Motion profiling found no repaired furniture");
            var control = SidCamera.I;
            float yaw = control.yaw, pitch = control.pitch, distance = control.distance;
            var mode = control.mode;
            var camera = control.cam;
            var world = SidWorld.I;
            bool clockWasRunning = world && world.clockRunning;
            if (world) world.clockRunning = false;
            info("motion profile: " + SystemInfo.graphicsDeviceName + ", " + SystemInfo.graphicsDeviceType + ", " + Screen.width + "x" + Screen.height +
                ", quality=" + QualitySettings.GetQualityLevel() + ", vSync=" + QualitySettings.vSyncCount + ", FPS cap=" + Application.targetFrameRate +
                ", FrameTiming enabled=" + FrameTimingManager.IsFeatureEnabled() + ", repaired meshes=" + filters.Count);
            void Select(bool repaired)
            {
                foreach (var entry in filters) entry.filter.sharedMesh = repaired ? entry.repaired : entry.original;
                foreach (var entry in renderers) entry.renderer.sharedMaterials = repaired ? entry.repaired : entry.original;
            }
            try
            {
                // Reverse the order for the fast pair to expose warm-up/order effects.
                foreach (string stage in new[] { "before-slow", "after-slow", "after-fast", "before-fast" })
                {
                    Select(stage.StartsWith("after", StringComparison.Ordinal));
                    control.mode = SidCamera.CamMode.Follow;
                    control.yaw = yaw; control.pitch = 48; control.distance = 7; control.Snap();
                    for (int warm = 0; warm < 60; warm++) { FrameTimingManager.CaptureFrameTimings(); yield return new WaitForEndOfFrame(); }
                    int count = stage.EndsWith("slow", StringComparison.Ordinal) ? 720 : 180;
                    float step = 360f / count;
                    var elapsed = new List<double>(); var cpu = new List<double>(); var gpu = new List<double>();
                    var lines = new List<string> { "timestamp,cpu_ms,main_thread_ms,render_thread_ms,gpu_ms" };
                    var seen = new HashSet<ulong>(); var timings = new FrameTiming[4];
                    RenderTexture.active = null;
                    Profiler.logFile = Path.Combine(folder, stage + ".raw");
                    Profiler.enableBinaryLog = true;
                    Profiler.SetAreaEnabled(ProfilerArea.CPU, true); Profiler.SetAreaEnabled(ProfilerArea.GPU, true);
                    Profiler.enabled = true;
                    try
                    {
                        for (int frame = 0; frame < count; frame++)
                        {
                            double started = Time.realtimeSinceStartupAsDouble;
                            control.yaw = yaw + frame * step;
                            FrameTimingManager.CaptureFrameTimings();
                            yield return new WaitForEndOfFrame();
                            elapsed.Add((Time.realtimeSinceStartupAsDouble - started) * 1000);
                            uint available = FrameTimingManager.GetLatestTimings(4, timings);
                            for (int i = 0; i < available; i++)
                            {
                                var t = timings[i];
                                if (t.frameStartTimestamp == 0 || !seen.Add(t.frameStartTimestamp)) continue;
                                if (t.cpuFrameTime > 0) cpu.Add(t.cpuFrameTime);
                                if (t.gpuFrameTime > 0) gpu.Add(t.gpuFrameTime);
                                lines.Add(t.frameStartTimestamp + "," + F(t.cpuFrameTime) + "," + F(t.cpuMainThreadFrameTime) + "," +
                                    F(t.cpuRenderThreadFrameTime) + "," + F(t.gpuFrameTime));
                            }
                        }
                    }
                    finally { RenderTexture.active = null; Profiler.enabled = false; Profiler.enableBinaryLog = false; }
                    File.WriteAllLines(Path.Combine(folder, stage + ".csv"), lines);
                    info(stage + ": frame " + Summary(elapsed) + "; CPU " + Summary(cpu) + "; GPU " + Summary(gpu));
                }
                var plant = pieces.FirstOrDefault(p => p.item == "furn_plant_tall");
                if (plant)
                {
                    foreach (bool repaired in new[] { false, true })
                    {
                        Select(repaired);
                        yield return CaptureInteriorArc(camera, plant.transform.position,
                            Path.Combine(folder, repaired ? "after" : "before"));
                    }
                    info("motion profile: 120 matched interior-facing camera frames before and after, captured separately from timings");
                }
            }
            finally
            {
                Select(true); Profiler.enabled = false; Profiler.enableBinaryLog = false;
                if (world) world.clockRunning = clockWasRunning;
                control.yaw = yaw; control.pitch = pitch; control.distance = distance; control.mode = mode; control.Snap();
            }
        }

        static string F(double value) => value.ToString("F4", Invariant);
        static string Summary(List<double> values)
        {
            if (values.Count == 0) return "unavailable (0 valid samples)";
            values.Sort();
            double P(double fraction) => values[Mathf.Clamp((int)Math.Ceiling(values.Count * fraction) - 1, 0, values.Count - 1)];
            return "p95=" + F(P(.95)) + "ms p99=" + F(P(.99)) + "ms n=" + values.Count;
        }

        static IEnumerator CaptureInteriorArc(Camera camera, Vector3 origin, string folder)
        {
            Directory.CreateDirectory(folder);
            var target = camera.targetTexture; var active = RenderTexture.active;
            var position = camera.transform.position; var rotation = camera.transform.rotation; float fov = camera.fieldOfView;
            var rt = RenderTexture.GetTemporary(640, 640, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(640, 640, TextureFormat.RGB24, false);
            var inward = Vector3.ProjectOnPlane(SidPlayer.I.transform.position - origin, Vector3.up).normalized;
            if (inward.sqrMagnitude < .5f) inward = Vector3.forward;
            var poses = new List<string> { "frame,x,y,z,lookX,lookY,lookZ" };
            try
            {
                for (int frame = 0; frame < 120; frame++)
                {
                    var offset = Quaternion.Euler(0, -40 + frame * 80f / 119, 0) * inward * 1.7f;
                    var eye = origin + offset + Vector3.up * 1.35f;
                    var look = origin + Vector3.up * .88f;
                    SidCamera.I.Shot(eye, look, 48);
                    yield return new WaitForEndOfFrame();
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                    camera.fieldOfView = 48; camera.targetTexture = rt;
                    camera.Render(); RenderTexture.active = rt;
                    image.ReadPixels(new Rect(0, 0, 640, 640), 0, 0); image.Apply();
                    File.WriteAllBytes(Path.Combine(folder, frame.ToString("000") + ".png"), image.EncodeToPNG());
                    poses.Add(frame + "," + F(eye.x) + "," + F(eye.y) + "," + F(eye.z) + "," + F(look.x) + "," + F(look.y) + "," + F(look.z));
                    camera.targetTexture = target; RenderTexture.active = active;
                }
                File.WriteAllLines(Path.Combine(folder, "cameras.csv"), poses);
            }
            finally
            {
                camera.targetTexture = target; RenderTexture.active = active; camera.fieldOfView = fov;
                camera.transform.SetPositionAndRotation(position, rotation);
                RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.Destroy(image);
            }
        }
    }
}
