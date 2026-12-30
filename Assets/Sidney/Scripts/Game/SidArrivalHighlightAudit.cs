using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in check (-sidneyArrivalAudit &lt;dir&gt; -sidneySaveDir &lt;dir&gt; -sidneyClickMove [-sidneyArrivalPart a|b|routes])
    /// of the arrival highlight.  Parts a and b travel by map to every other place the map offers; "routes" checks the other
    /// ways of teleporting (Town Overview, the taxi's fade, the map from indoors), the controls, reduce motion, night and how
    /// it ends.  What shows is measured from the camera's own pictures, with the highlight and without it.</summary>
    public sealed class SidArrivalHighlightAudit : MonoBehaviour
    {
        const string Flag = "-sidneyArrivalAudit";
        const int W = 960, H = 540;
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors; bool done; Texture2D texA, texB;
        static SidArrivalHighlight Now => SidArrivalHighlight.Current;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg(Flag) != null && SidSave.Arg("-sidneySaveDir") != null && !FindAnyObjectByType<SidArrivalHighlightAudit>())
                new GameObject("Arrival highlight checks").AddComponent<SidArrivalHighlightAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg(Flag)); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log; StartCoroutine(Guarded());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string m, string s, LogType t)
        {
            if (t != LogType.Error && t != LogType.Exception) return;
            errors++; Write("ERROR " + m + " " + (s ?? "").Split('\n').FirstOrDefault());
        }
        void Write(string l) { lines.Add(l); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string l) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + l); }

        IEnumerator Guarded()
        {
            var stack = new Stack<IEnumerator>(); stack.Push(Run());
            float limit = Time.realtimeSinceStartup + 400;
            while (stack.Count > 0)
            {
                object step = null; bool more;
                if (Time.realtimeSinceStartup > limit) { Check(false, "finished in time"); break; }
                try { more = stack.Peek().MoveNext(); if (more) step = stack.Peek().Current; }
                catch (Exception e) { errors++; Write("ERROR the checks stopped: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()); break; }
                if (!more) { stack.Pop(); continue; }
                if (step is IEnumerator nested) { stack.Push(nested); continue; }
                yield return step;
            }
            if (!done)
            {
                done = true;
                Write("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors + " seconds=" + Time.realtimeSinceStartup.ToString("F0"));
                Application.Quit(failures + errors == 0 ? 0 : 1);
            }
        }
        static IEnumerator Until(Func<bool> ok, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!ok() && Time.realtimeSinceStartup < end) yield return null; }
        static IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }
        static bool Playing => SidGame.I && SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play;

        // ------------------------------------------------------------ pictures
        Color32[] Render(ref Texture2D into)
        {
            var cam = SidCamera.I.cam; var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            var keep = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = keep;
            var active = RenderTexture.active; RenderTexture.active = rt;
            if (!into) into = new Texture2D(W, H, TextureFormat.RGB24, false);
            into.ReadPixels(new Rect(0, 0, W, H), 0, 0); into.Apply();
            RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
            return into.GetPixels32();
        }
        /// <summary>This very frame with the highlight and without it.</summary>
        void Measure(string shot, out float share, out float strong, out float onPlayer)
        {
            var parts = Now ? Now.GetComponentsInChildren<Renderer>() : new Renderer[0];
            var a = Render(ref texA);
            if (shot != null) File.WriteAllBytes(Path.Combine(folder, shot + ".jpg"), texA.EncodeToJPG(85));
            foreach (var r in parts) r.forceRenderingOff = true;
            var b = Render(ref texB);
            foreach (var r in parts) r.forceRenderingOff = false;
            var cam = SidCamera.I.cam; var chest = cam.WorldToViewportPoint(SidPlayer.I.transform.position + Vector3.up * 0.75f);
            int n = 0, big = 0, body = 0, bodyHit = 0; int cx = (int)(chest.x * W), cy = (int)(chest.y * H);
            for (int i = 0; i < a.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Max(Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)));
                if (d > 6) n++; if (d > 40) big++;
                if (Mathf.Abs(i % W - cx) <= 5 && Mathf.Abs(i / W - cy) <= 8) { body++; if (d > 14) bodyHit++; }
            }
            share = n / (float)a.Length; strong = big / (float)a.Length; onPlayer = body == 0 ? 0 : bodyHit / (float)body;
        }
        static string P(float v) => (v * 100).ToString("F1") + "%";

        /// <summary>Where we are has lit up: seen by the camera, in front of the view, and not over the player.</summary>
        IEnumerator Lit(string label, string shot, Vector3 near, float within)
        {
            yield return Until(() => Playing && Now && Now.Strength > 0.95f, 8);
            Check(Now && Now.Strength > 0.95f, label + ": the place lights up");
            if (!Now) yield break;
            yield return Wait(0.45f);
            if (!Now) { Check(false, label + ": it stays lit"); yield break; }
            var p = Now.Place;
            Vector3 d = near - p.origin; d.y = 0;
            Measure(shot, out var share, out var strong, out var body);
            Write("INFO " + label + ": " + p.source + ", " + (p.building ? (p.halfWidth * 2).ToString("F1") + " wide " + p.depth.ToString("F1") + " deep " + p.height.ToString("F1") + " high" : "ring " + p.radius.ToString("F1")) + ", lit " + P(share) + " of the picture, strongly " + P(strong) + ", door " + d.magnitude.ToString("F1") + " m from its front");
            Check(p.source != "doorway", label + ": it is the place's own building or spot");
            Check(d.magnitude < within + (p.building ? p.halfWidth : p.radius), label + ": it is where the player arrived");
            if (p.building)
            {
                // points along the foot of its front and at head height (the game's own camera may stand to one side of a lamp post)
                int seen = 0;
                for (int i = 0; i < 18; i++)
                {
                    var v = SidCamera.I.cam.WorldToViewportPoint(p.origin + p.facing * new Vector3((i / 2 - 4) * 0.24f * p.halfWidth, i % 2 * 1.8f + 0.1f, p.wall));
                    if (v.z > 0 && v.x > 0 && v.x < 1 && v.y > 0 && v.y < 1) seen++;
                }
                Check(seen >= 5, label + ": the view looks at its front (" + seen + " of 18 points in the picture)");
            }
            Check(share > 0.03f && strong > 0.008f, label + ": it shows clearly (" + P(share) + ", strongly " + P(strong) + ")");
            Check(body < 0.15f, label + ": the player is not covered (" + P(body) + ")");
        }

        // ------------------------------------------------------------ the run
        IEnumerator Run()
        {
            yield return Wait(4);
            SidGame.I.NewGame("Arrival check", new SidLook());
            yield return Until(() => Playing, 150);
            Check(Playing, "a new adventure is in play");
            if (!Playing) yield break;
            yield return Wait(2);
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 13 * 60;
            Check(!Now, "nothing is lit before a teleport");
            string part = SidSave.Arg("-sidneyArrivalPart") ?? "routes";
            if (part == "routes") yield return Routes(); else yield return Places(part == "a" ? 0 : 1);
        }

        IEnumerator Places(int which)
        {
            SidMapScreen.Open();
            yield return Until(() => SidMapScreen.Current && SidMapScreen.Current.Ready, 20);
            var all = SidMapScreen.Current.Places.ToList();
            SidWindows.CloseTop(); yield return Until(() => Playing, 5);
            Write("INFO the map offers " + all.Count + " places: " + string.Join(", ", all.Select(p => p.id + (p.available ? "" : " (not in town)"))));
            for (int i = which; i < all.Count; i += 2)
            {
                var p = all[i];
                if (!p.available) { Check(p.id == "home", p.label + " is in town"); continue; }
                SidMapScreen.Travel(p.id); yield return null; yield return null;
                yield return Lit(p.label, p.id, p.landmark ?? p.world, p.landmark.HasValue ? 6f : 7f);
            }
        }

        IEnumerator Routes()
        {
            var g = SidGame.I; var bank = SidStore.Get("bank"); var library = SidStore.Get("library");
            // ---- the controls while it shows
            SidMapScreen.Travel("bank"); yield return null; yield return null;
            yield return Lit("map to the Bank", "route-map-bank", bank.DoorPosition, 7);
            Check(g.CanUseGameplayInput, "the player has the controls while it shows");
            Check(Now && Now.GetComponentsInChildren<Collider>().Length == 0 && Now.GetComponentsInChildren<Canvas>(true).Length == 0, "nothing to bump into or click on");
            Check(SidTownOverview.DoorInto(bank), "the Bank has its door");
            var was = SidPlayer.I.transform.position;
            for (int i = 0; i < 20; i++) { SidPlayer.I.Navigation.Move(bank.outside.right, 3f, 0, Time.deltaTime, false); yield return null; }
            Check((SidPlayer.I.transform.position - was).magnitude > 0.2f, "the player can walk");
            // ---- it leaves by itself
            yield return Until(() => !Now, SidArrivalHighlight.Life + 2);
            Check(!Now, "it goes out by itself");
            Measure(null, out var after, out _, out _);
            Check(after < 0.002f, "and leaves nothing behind");
            // ---- walking in puts it out; then the map from indoors
            SidMapScreen.Travel("library"); yield return null; yield return null;
            yield return Until(() => Playing && Now, 8);
            var door = SidTownOverview.DoorInto(library);
            g.Interact(door); yield return Until(() => Playing && SidPlayer.I.InInterior, 10);
            yield return Wait(0.3f);
            Check(SidPlayer.I.InInterior && !Now, "going inside puts it out");
            SidMapScreen.Travel("dept"); yield return null; yield return null;
            yield return Lit("map from indoors to the Department Store", "route-from-indoors", SidStore.Get("dept").DoorPosition, 7);
            Check(!SidPlayer.I.InInterior && !SidRoom.Current, "the room was left");
            // ---- Town Overview: "Go there" and the home's "Teleport to front door"
            foreach (var id in new[] { "theater", "home" })
            {
                SidTownOverview.Enter(); yield return Wait(0.6f);
                Check(SidTownOverview.Active && !Now, "Town Overview: no highlight in the way");
                var pick = id == "home" ? SidTownOverview.HomeDoorstep() : SidTownOverview.Doorstep(SidStore.Get(id));
                if (pick == null) { Write("INFO no home yet"); SidTownOverview.Exit(); yield return Until(() => Playing, 5); continue; }
                SidTownOverview.TestOpen(pick); yield return Wait(0.2f);
                Check(SidTownOverview.TestButton(id == "home" ? SidTownOverview.TeleportHome : SidTownOverview.GoThere), "Town Overview: the button for " + pick.title);
                yield return Until(() => Playing, 6);
                yield return Lit("Town Overview to " + pick.title, "route-overview-" + id, pick.outside.position, 9);
            }
            // ---- the taxi's fade, to every stop
            SidCozyData.Load();
            foreach (var stop in SidCozyData.Places)
            {
                SidTravel.Teleport(stop); yield return null; yield return Wait(0.6f);
                yield return Lit("taxi stop " + stop.label, "route-taxi-" + stop.id, stop.stand, 32);
            }
            // ---- night, and reduce motion
            SidSave.State.minutes = 22.5f * 60; yield return Wait(0.5f);
            bool calm = SidSave.Settings.reduceMotion; SidSave.Settings.reduceMotion = true;
            SidMapScreen.Travel("coffee"); yield return null; yield return null;
            yield return Lit("at night, reduce motion", "route-night-still", SidStore.Get("cafe").DoorPosition, 7);
            SidSave.Settings.reduceMotion = calm;
            SidMapScreen.Travel("roundabout"); yield return null; yield return null;
            yield return Lit("at night, the roundabout", "route-night-roundabout", SidCozyData.Roundabout, 1);
        }
    }
}
