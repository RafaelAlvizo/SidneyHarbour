using System;
using System.Collections.Generic;
using System.IO;
using SidneyHarbor.Game;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SidneyHarbor.EditorTools
{
    public static class SidneyHouseSecurityChecks
    {
        public static void Build()
        {
            var results = new List<string>();
            void Check(bool ok, string label) { results.Add((ok ? "PASS " : "FAIL ") + label); if (!ok) throw new Exception(label); }
            foreach (SidHouseAccess access in Enum.GetValues(typeof(SidHouseAccess)))
            for (int mask = 0; mask < 16; mask++)
            {
                var p = new SidHousePolicy { access = access, decorate = (mask & 1) != 0, chores = (mask & 2) != 0,
                    closet = (mask & 4) != 0, other = (mask & 8) != 0 };
                p.allowed.Add(new SidPlayerRef { id = "chosen", name = "Name" });
                foreach (SidHouseAction action in Enum.GetValues(typeof(SidHouseAction)))
                {
                    Check(p.Allows("owner", "owner", false, action), access + " " + mask + " owner " + action);
                    foreach (var visitor in new[] { "chosen", "stranger" })
                    foreach (bool friend in new[] { false, true })
                    {
                        bool entry = access == SidHouseAccess.Public || access == SidHouseAccess.Friends && friend || access == SidHouseAccess.Selected && visitor == "chosen";
                        bool permission = action == SidHouseAction.Enter || action == SidHouseAction.Sit || action == SidHouseAction.Decorate && p.decorate
                            || action == SidHouseAction.Chores && p.chores || action == SidHouseAction.Closet && p.closet || action == SidHouseAction.Other && p.other;
                        Check(p.Allows("owner", visitor, friend, action) == (entry && permission), access + " " + mask + " " + visitor + " friend=" + friend + " " + action);
                    }
                }
                var restored = JsonUtility.FromJson<SidHousePolicy>(JsonUtility.ToJson(p));
                Check(restored.access == access && restored.decorate == p.decorate && restored.chores == p.chores
                    && restored.closet == p.closet && restored.other == p.other && restored.allowed[0].id == "chosen", "Policy JSON roundtrip " + access + " " + mask);
            }
            var legacy = JsonUtility.FromJson<SidHouse>("{\"plotId\":\"P8\",\"items\":[]}");
            if (legacy.security == null) legacy.security = new SidHousePolicy();
            legacy.security.Normalize();
            Check(legacy.security.access == SidHouseAccess.Public && !legacy.security.decorate && !legacy.security.chores
                && !legacy.security.closet && !legacy.security.other, "Legacy house keeps restricted visitor actions disabled");
            Check(legacy.security.Allows("owner", "visitor", false, SidHouseAction.Sit), "Legacy public house includes seating without enabling Other");
            var invalid = new SidHousePolicy { access = (SidHouseAccess)99, allowed = null }; invalid.Normalize();
            Check(invalid.access == SidHouseAccess.Private && invalid.allowed.Count == 0, "Unknown policy fails closed");
            Check(!invalid.Allows("owner", "", true, SidHouseAction.Enter), "Missing identity denied");
            var output = Path.GetFullPath("LocalToolData/HouseSecurity"); Directory.CreateDirectory(output);
            File.WriteAllLines(Path.Combine(output, "policy-checks.txt"), results);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Sidney/Scenes/Sidney.unity" },
                locationPathName = Path.Combine(output, "Player/SidneyHarbor.exe"), target = BuildTarget.StandaloneWindows64, options = BuildOptions.None });
            File.WriteAllText(Path.Combine(output, "build.txt"), report.summary.result + "; errors=" + report.summary.totalErrors + "; time=" + report.summary.totalTime);
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("House security test player build failed.");
        }
    }
}
