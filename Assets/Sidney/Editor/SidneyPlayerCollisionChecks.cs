using System;
using System.Collections.Generic;
using System.IO;
using SidneyHarbor.Game;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SidneyHarbor.EditorTools
{
    public static class SidneyPlayerCollisionChecks
    {
        public static void Build()
        {
            var checks = new List<string>();
            void Check(bool ok, string label) { checks.Add((ok ? "PASS " : "FAIL ") + label); if (!ok) throw new Exception(label); }
            SidPlayerContacts.Body Body(ulong id, Vector3 pos) => new SidPlayerContacts.Body { id = id, feet = pos, radius = .3f, height = 1.7f, center = .85f, solid = true };
            var peer = Body(1, Vector3.zero); var peers = new List<SidPlayerContacts.Body> { peer };
            foreach (float speed in new[] { 2.3f, 5.2f, 30f, 200f })
            foreach (float dt in new[] { 1f / 15, 1f / 30, 1f / 60, .25f })
            foreach (int direction in new[] { -1, 1 })
            {
                var a = Body(2, Vector3.right * direction * 2);
                var end = SidPlayerContacts.Resolve(a, Vector3.left * direction * speed * dt, peers, false, out _);
                a.feet = end;
                Check(SidPlayerContacts.Separation(a, peer, out _) >= -.0001f, "No penetration speed=" + speed + " dt=" + dt + " direction=" + direction);
                Check(end.x * direction >= .599f, "No tunnelling " + speed + " " + dt + " " + direction);
            }
            var jump = Body(2, Vector3.up * 3);
            jump.feet = SidPlayerContacts.Resolve(jump, Vector3.down * 8, peers, true, out var flags);
            Check(jump.feet.y >= 1.699f && (flags & CollisionFlags.Below) != 0, "Landing cannot pass through a player");
            var under = Body(2, Vector3.down * 3);
            under.feet = SidPlayerContacts.Resolve(under, Vector3.up * 8, peers, true, out flags);
            Check(under.feet.y <= -1.699f && (flags & CollisionFlags.Above) != 0, "Jumping cannot pass upward through a player");
            var crossing = Body(2, new Vector3(-2, 3, 0));
            crossing.feet = SidPlayerContacts.Resolve(crossing, Vector3.right * 4, peers, true, out flags);
            Check(crossing.feet.x > 1.9f, "Real vertical clearance allows passing above a body");
            var grazing = Body(2, new Vector3(-2, 0, .59f));
            grazing.feet = SidPlayerContacts.Resolve(grazing, Vector3.right * 4, peers, true, out flags);
            Check(SidPlayerContacts.Separation(grazing, peer, out _) >= -.001f && grazing.feet.z >= .59f, "Glancing contact slides without penetration or upward push");
            var hidden = peer; hidden.solid = false;
            var walking = Body(2, Vector3.left * 2);
            walking.feet = SidPlayerContacts.Resolve(walking, Vector3.right * 4, new List<SidPlayerContacts.Body> { hidden }, true, out flags);
            Check(walking.feet.x > 1.9f, "Hidden vehicle occupants do not leave phantom blockers");
            var beside = Body(2, Vector3.left * .619f);
            beside.feet = SidPlayerContacts.Accept(beside, new Vector3(1, .5f, 0), .5f, peers);
            Check(beside.feet.x < -.599f && Mathf.Abs(beside.feet.y - .5f) < .001f, "Blocked steering preserves jump ascent");
            beside.feet = SidPlayerContacts.Accept(beside, new Vector3(1, -.5f, 0), 0, peers);
            Check(beside.feet.x < -.599f && Mathf.Abs(beside.feet.y) < .001f, "Jump descent retains world-tested ground height");
            var dir = Path.GetFullPath("LocalToolData/PlayerCollision"); Directory.CreateDirectory(dir);
            File.WriteAllLines(Path.Combine(dir, "geometry-checks.txt"), checks);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Sidney/Scenes/Sidney.unity" },
                locationPathName = Path.Combine(dir, "Player/SidneyHarbor.exe"), target = BuildTarget.StandaloneWindows64, options = BuildOptions.None });
            File.WriteAllText(Path.Combine(dir, "build.txt"), report.summary.result + "; errors=" + report.summary.totalErrors + "; time=" + report.summary.totalTime);
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("Player collision build failed");
        }
    }
}
