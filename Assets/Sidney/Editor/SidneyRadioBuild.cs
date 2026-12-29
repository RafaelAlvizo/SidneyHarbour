using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace SidneyHarbor.EditorTools
{
    internal sealed class SidneyRadioBuild : IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.StandaloneWindows64) return;
            var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report.summary.outputPath)), "HarbourRadio");
            var script = Path.GetFullPath("Tools/HarbourRadio/build.ps1");
            var start = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -File \"" + script + "\" -Destination \"" + folder + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true
            };
            using (var process = Process.Start(start))
            {
                var errors = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0) throw new BuildFailedException("Harbour radio build failed. " + errors);
            }
        }
    }
}
