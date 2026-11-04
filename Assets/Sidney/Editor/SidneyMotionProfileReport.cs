using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditorInternal;
using UnityEngine;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Read the actual Unity Profiler binary captures from the furniture motion audit.</summary>
    public static class SidneyMotionProfileReport
    {
        public static void Run()
        {
            string root = Path.GetFullPath("LocalToolData/RenderFollowup/Profile/Reports/Sidney/Update2Audit");
            var report = new List<string>();
            foreach (string directory in new[] { "motion-profile-jobs", "motion-profile" })
                foreach (string file in Directory.GetFiles(Path.Combine(root, directory), "*.raw").OrderBy(p => p))
                {
                    ProfilerDriver.ClearAllFrames();
                    ProfilerDriver.LoadProfile(file, false);
                    int first = ProfilerDriver.firstFrameIndex, last = ProfilerDriver.lastFrameIndex;
                    var cpu = new List<double>(); var gpu = new List<double>();
                    var frames = new List<string> { "frame,cpu_ms,gpu_ms,samples" };
                    var spikes = new List<(int frame, double ms)>();
                    for (int frame = first; frame <= last; frame++)
                        using (var data = ProfilerDriver.GetRawFrameDataView(frame, 0))
                        {
                            if (!data.valid) continue;
                            cpu.Add(data.frameTimeMs);
                            if (data.frameGpuTimeMs > 0) gpu.Add(data.frameGpuTimeMs);
                            spikes.Add((frame, data.frameTimeMs));
                            frames.Add(frame + "," + F(data.frameTimeMs) + "," + F(data.frameGpuTimeMs) + "," + data.sampleCount);
                        }
                    report.Add(directory + "/" + Path.GetFileName(file) + " loaded frames=" + first + ".." + last +
                        " CPU " + Stats(cpu) + " GPU " + Stats(gpu));
                    foreach (var spike in spikes.OrderByDescending(p => p.ms).Take(3))
                        using (var data = ProfilerDriver.GetRawFrameDataView(spike.frame, 0))
                        {
                            var markers = new Dictionary<string, double>();
                            for (int sample = 0; sample < data.sampleCount; sample++)
                            {
                                string name = data.GetSampleName(sample);
                                double ms = data.GetSampleTimeMs(sample);
                                if (ms < .05) continue;
                                markers.TryGetValue(name, out double previous); markers[name] = previous + ms;
                            }
                            report.Add("  spike " + spike.frame + " " + F(spike.ms) + "ms: " + string.Join("; ",
                                markers.OrderByDescending(p => p.Value).Take(8).Select(p => p.Key + "=" + F(p.Value) + "ms")));
                        }
                    File.WriteAllLines(file + ".frames.csv", frames);
                }
            ProfilerDriver.ClearAllFrames();
            File.WriteAllLines(Path.Combine(root, "profiler-report.txt"), report);
            foreach (string line in report) Debug.Log("Motion profiler: " + line);
        }

        static string F(double value) => value.ToString("F4", CultureInfo.InvariantCulture);
        static string Stats(List<double> values)
        {
            if (values.Count == 0) return "unavailable (0 positive samples)";
            values.Sort();
            return "p95=" + F(values[Math.Max(0, (int)Math.Ceiling(values.Count * .95) - 1)]) +
                "ms p99=" + F(values[Math.Max(0, (int)Math.Ceiling(values.Count * .99) - 1)]) + "ms n=" + values.Count;
        }
    }
}
