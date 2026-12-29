using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in check of the ride in Play Tutorial (-sidneyTourDriveAudit &lt;folder&gt; -sidneySaveDir &lt;folder&gt;): the
    /// tutorial opens from the title screen, goes straight to its drive, and the car is followed all the way to Beacon
    /// Avenue.  Every frame the whole footprint of the car must stand on the road (never on a kerb or a pavement), close to
    /// the route it was given.  Writes checks.txt, route.csv (the planned way), trace.csv (where the car went) and a picture
    /// from above of every turn, the planned way in blue and the driven one in red.
    /// -sidneyTourDriveFps &lt;n&gt; plays it at n frames a second (30 by default: a batch run's own frame times vary tenfold).</summary>
    public sealed class SidTourDriveAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder; int failures, errors; bool done;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyTourDriveAudit") != null && SidSave.Arg("-sidneySaveDir") != null && !FindAnyObjectByType<SidTourDriveAudit>())
                new GameObject("Tutorial drive checks").AddComponent<SidTourDriveAudit>();
        }
        void Awake()
        {
            try { folder = Path.GetFullPath(SidSave.Arg("-sidneyTourDriveAudit")); Directory.CreateDirectory(folder); }
            catch (Exception e) { Debug.LogError("Tutorial drive checks: " + e.Message); folder = null; }
            Application.logMessageReceived += Log;
            StartCoroutine(Guarded());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string m, string s, LogType t) { if (t == LogType.Error || t == LogType.Exception) { errors++; results.Add("ERROR " + m + " " + (s ?? "").Split('\n')[0]); } }
        void Save() { if (folder != null) try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); } catch (IOException) { } }
        void Check(bool ok, string name) { results.Add((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; Save(); }
        void Info(string s) { results.Add("INFO " + s); Save(); }
        void Finish()
        {
            if (done) return; done = true;
            Time.captureFramerate = 0;
            results.Add("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors); Save();
            Application.Quit(failures + errors == 0 ? 0 : 1);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures + errors == 0 ? 0 : 1);
#endif
        }
        /// <summary>A step that throws must not leave the run hanging in Play Mode, nor may a run that never ends.</summary>
        IEnumerator Guarded()
        {
            var stack = new Stack<IEnumerator>(); stack.Push(Run());
            float limit = Time.realtimeSinceStartup + 1500;
            while (stack.Count > 0)
            {
                object step = null; bool more;
                if (Time.realtimeSinceStartup > limit) { Check(false, "finished within twenty-five minutes"); break; }
                try { more = stack.Peek().MoveNext(); if (more) step = stack.Peek().Current; }
                catch (Exception e) { errors++; results.Add("ERROR the checks stopped: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()); break; }
                if (!more) { stack.Pop(); continue; }
                if (step is IEnumerator nested) { stack.Push(nested); continue; }
                yield return step;
            }
            Finish();
        }
        IEnumerator Until(Func<bool> p, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!p() && Time.realtimeSinceStartup < end) yield return null; }
        static string F(float v) => v.ToString("0.000", CultureInfo.InvariantCulture);
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        struct Sample { public float t, yaw, speed, off; public Vector3 pos; public bool road; public int cornersOff; public string note; }

        IEnumerator Run()
        {
            yield return Until(() => SidGame.I && SidPlayer.I && SidUI.RootRT && SidTitleScreen.Current != null && SidTitleScreen.Current.Ready, 180);
            yield return new WaitForSecondsRealtime(2);
            var title = SidTitleScreen.Current;
            bool pressed = title != null && title.Press("tutorial");
            if (!pressed) SidSlideTour.StartFromTitle();
            Info("Play Tutorial " + (pressed ? "pressed on the title screen" : "started without the title screen"));
            yield return Until(() => SidSlideTour.Locked && SidSlideTour.Index == 0 && SidSlideTour.Staged, 300);
            Check(SidSlideTour.Locked && SidSlideTour.Index == 0, "Play Tutorial opens its first slide");
            if (!SidSlideTour.Locked) yield break;

            int fps = int.TryParse(SidSave.Arg("-sidneyTourDriveFps"), out int asked) && asked > 0 ? asked : 30;
            Time.captureFramerate = fps;
            SidSlideTour.TestShow(SidSlideTour.Stop.Drive);
            yield return Until(() => SidVehicle.Driving && SidCarCall.DrivingRoute(SidVehicle.Driving), 90);
            var car = SidVehicle.Driving;
            Check(car && SidCarCall.DrivingRoute(car), "the drive slide: the car drives itself to Beacon Avenue");
            if (!car || !SidCarCall.DrivingRoute(car)) yield break;

            var route = SidCarCall.Route.ToList();
            var shape = SidVehiclePlacement.Scaled(car.Footprint, car.transform);
            Info("car " + shape.size.x.ToString("F2") + " m wide, " + shape.size.z.ToString("F2") + " m long, wheelbase " + car.WheelBaseLength.ToString("F2") + " m; lane " + SidCozyData.Lane.ToString("F2") + " m from the middle of a street " + (2 * SidTraffic.ScanHalfWidth - 2 * SidCozyData.KerbInset).ToString("F1") + " m wide; " + fps + " frames a second");
            Info("route: " + route.Count + " points, " + SidCarCall.PathLength.ToString("F0") + " m, from " + route[0].ToString("F1") + " to " + route[route.Count - 1].ToString("F1"));
            if (folder != null) File.WriteAllLines(Path.Combine(folder, "route.csv"), new[] { "i,x,z" }.Concat(route.Select((p, i) => i + "," + F(p.x) + "," + F(p.z))));

            // ---- the ride, frame by frame
            var trace = new List<Sample>();
            var corners = new Vector3[4];
            float t0 = Time.time; int seg = 0;
            while (SidCarCall.DrivingRoute(car) && Time.time - t0 < 420)
            {
                var tr = car.transform; var pos = tr.position;
                var b = car.Footprint;
                for (int k = 0; k < 4; k++)
                    corners[k] = tr.TransformPoint(new Vector3((k & 1) == 0 ? b.min.x : b.max.x, b.center.y, (k & 2) == 0 ? b.min.z : b.max.z));
                int offCorners = 0; string which = "";
                for (int k = 0; k < 4; k++)
                    if (!SidVehiclePlacement.RoadAt(corners[k])) { offCorners++; which += ((k & 2) == 0 ? "rear" : "front") + ((k & 1) == 0 ? "L " : "R "); }
                // how far from the planned way (the nearest stretch of it, never looking back more than a little)
                float best = float.MaxValue; int bestI = seg;
                for (int i = Mathf.Max(0, seg - 2); i < Mathf.Min(route.Count - 1, seg + 30); i++)
                {
                    var a = route[i]; var ab = route[i + 1] - a; float l2 = ab.sqrMagnitude;
                    float u = l2 > .0001f ? Mathf.Clamp01(Vector3.Dot(Flat(pos) - a, ab) / l2) : 0;
                    float d = Vector3.Distance(Flat(pos), a + ab * u);
                    if (d < best) { best = d; bestI = i; }
                }
                seg = bestI;
                trace.Add(new Sample { t = Time.time - t0, pos = pos, yaw = tr.eulerAngles.y, speed = car.Speed, off = best,
                    road = SidVehiclePlacement.OnRoad(tr, car.Footprint, pos, tr.rotation), cornersOff = offCorners, note = which.Trim() });
                yield return null;
            }
            Time.captureFramerate = 0;
            float took = trace.Count > 0 ? trace[trace.Count - 1].t : 0;
            Info("the ride took " + took.ToString("F0") + " s, " + trace.Count + " frames; it ended \"" + SidCarCall.Outcome + "\" at " + car.transform.position.ToString("F1"));
            if (folder != null) File.WriteAllLines(Path.Combine(folder, "trace.csv"), new[] { "t,x,z,yaw,speed,off,road,cornersOff,which" }
                .Concat(trace.Select(s => F(s.t) + "," + F(s.pos.x) + "," + F(s.pos.z) + "," + F(s.yaw) + "," + F(s.speed) + "," + F(s.off) + "," + (s.road ? 1 : 0) + "," + s.cornersOff + "," + s.note)));

            // ---- what went wrong, where
            Check(SidCarCall.Outcome == "arrived", "the car arrives and parks (" + SidCarCall.Outcome + ")");
            // (the first and last metres are the kerbside space the car leaves and the one it parks in)
            var start = Flat(route[0]); var end = Flat(route[route.Count - 1]);
            bool Driving(Sample s) => Vector3.Distance(Flat(s.pos), start) > 6f && Vector3.Distance(Flat(s.pos), end) > 6f;
            var spells = new List<(int from, int to)>();
            for (int i = 0; i < trace.Count; i++)
            {
                if (trace[i].road || !Driving(trace[i])) continue;
                if (spells.Count > 0 && i - spells[spells.Count - 1].to <= 3) spells[spells.Count - 1] = (spells[spells.Count - 1].from, i);
                else spells.Add((i, i));
            }
            foreach (var (from, to) in spells)
            {
                var worst = trace.Skip(from).Take(to - from + 1).OrderByDescending(s => s.cornersOff).First();
                Info("off the road from " + trace[from].t.ToString("F1") + " s to " + trace[to].t.ToString("F1") + " s, " + trace[from].pos.ToString("F1") + " to " + trace[to].pos.ToString("F1") +
                    ": up to " + worst.cornersOff + " corners of the car off it (" + worst.note + "), " + worst.off.ToString("F2") + " m from the route, at " + worst.speed.ToString("F1") + " m/s");
            }
            int offFrames = spells.Sum(s => s.to - s.from + 1);
            Check(spells.Count == 0, "the car stays on the road all the way (" + (spells.Count == 0 ? "every frame" : offFrames + " frames off it, in " + spells.Count + " places") + ")");
            var moving = trace.Where(Driving).ToList();
            float far = moving.Count > 0 ? moving.Max(s => s.off) : 0;
            Check(far < 1.2f, "it keeps to the route it was given (never more than " + far.ToString("F2") + " m from it)");

            // ---- a picture from above of every turn, and of the first place the car left the road
            var spots = new List<(string name, Vector3 at)>();
            for (int i = 0; i < Turns(route).Count; i++) spots.Add(("turn-" + (i + 1), Turns(route)[i]));
            if (spells.Count > 0) spots.Insert(0, ("off-road", trace[(spells[0].from + spells[0].to) / 2].pos));
            Info("turns on the route: " + string.Join("; ", Turns(route).Select(p => p.ToString("F0"))));
            yield return Pictures(spots, route, trace);
        }

        /// <summary>The middle of every bend of the route of more than 50 degrees (a junction turn), in order.</summary>
        static List<Vector3> Turns(List<Vector3> route)
        {
            var found = new List<Vector3>();
            var s = new float[route.Count];
            for (int i = 1; i < route.Count; i++) s[i] = s[i - 1] + Vector3.Distance(route[i - 1], route[i]);
            for (int i = 1; i < route.Count - 1; i++)
            {
                int a = i, b = i;
                while (a > 0 && s[i] - s[a] < 10f) a--;
                while (b < route.Count - 1 && s[b] - s[i] < 10f) b++;
                if (a == i || b == i || a == 0 && s[i] < 4f) continue;
                float bend = Vector3.Angle(route[Mathf.Min(a + 1, i)] - route[a], route[b] - route[Mathf.Max(b - 1, i)]);
                if (bend > 50f && !found.Any(f => (f - route[i]).sqrMagnitude < 30 * 30)) found.Add(route[i]);
            }
            return found;
        }

        IEnumerator Pictures(List<(string name, Vector3 at)> spots, List<Vector3> route, List<Sample> trace)
        {
            if (folder == null || spots.Count == 0 || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            var holder = new GameObject("Tutorial drive picture");
            var shader = Shader.Find("Sprites/Default");
            LineRenderer Line(string name, IEnumerable<Vector3> points, Color colour, float width)
            {
                var line = new GameObject(name).AddComponent<LineRenderer>(); line.transform.SetParent(holder.transform, false);
                var pts = points.Select(p => new Vector3(p.x, 1.1f, p.z)).ToArray();
                line.positionCount = pts.Length; line.SetPositions(pts);
                line.startWidth = line.endWidth = width; line.alignment = LineAlignment.TransformZ;
                line.transform.rotation = Quaternion.Euler(90, 0, 0); line.useWorldSpace = true;
                if (shader) line.material = new Material(shader);
                line.startColor = line.endColor = colour;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return line;
            }
            Line("planned", route, new Color(.1f, .35f, 1f), .22f);
            Line("driven", trace.Select(s => s.pos), new Color(1f, .1f, .1f), .22f);
            var cam = new GameObject("Tutorial drive camera").AddComponent<Camera>(); cam.transform.SetParent(holder.transform, false);
            cam.enabled = false; cam.orthographic = true; cam.orthographicSize = 15f; cam.nearClipPlane = 1f; cam.farClipPlane = 80f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            var target = new RenderTexture(900, 900, 24, RenderTextureFormat.ARGB32) { name = "Tutorial drive picture" };
            var shade = QualitySettings.shadows; QualitySettings.shadows = ShadowQuality.Disable;
            foreach (var (name, at) in spots.Take(8))
            {
                cam.transform.SetPositionAndRotation(new Vector3(at.x, 45f, at.z), Quaternion.Euler(90, 0, 0));
                cam.targetTexture = target; cam.Render();
                var keep = RenderTexture.active; RenderTexture.active = target;
                var tex = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); tex.Apply();
                RenderTexture.active = keep; cam.targetTexture = null;
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG());
                Destroy(tex);
                yield return null;
            }
            QualitySettings.shadows = shade;
            target.Release(); Destroy(target); Destroy(holder);
        }
    }
}
