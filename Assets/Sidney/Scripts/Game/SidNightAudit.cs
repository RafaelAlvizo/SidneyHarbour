using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in night lighting check (-sidneyNightAudit [dir]): the town after dark in the real player.
    /// Captures the same street-level views (residential avenues and cross streets, Beacon Avenue, the park paths,
    /// the waterfront walkway, the marina, the pier, the player's street) at dusk, at 10 pm and at 1 am, a couple
    /// by day for reference, and an overview from above; measures how much of every street and walkway sits within
    /// reach of a street light (the lamp network, all lamps counted) and the longest dark stretch, the brightness of
    /// each view (mean, and the share of near-black pixels), the real lights switched on, and (-sidneyUncapped) the
    /// frame time at night against the same view by day.  checks.txt, metrics.txt and the PNGs (rendered without
    /// the HUD) go to the folder given (default LocalToolData/NightAudit next to the build).</summary>
    public sealed class SidNightAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>(), metrics = new List<string>();
        string folder;
        int failures, errors;
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyNightAudit") && !FindAnyObjectByType<SidNightAudit>())
                new GameObject("Night lighting audit").AddComponent<SidNightAudit>();
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-sidneyNightAudit");
            folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1]
                : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "LocalToolData", "NightAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception) { errors++; results.Add("ERROR " + message); } };
            StartCoroutine(Run());
        }

        void Check(bool ok, string name) { results.Add((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; Flush(); }
        void Metric(string line) { metrics.Add(line); Flush(); }
        void Flush() { File.WriteAllLines(Path.Combine(folder, "checks.txt"), results); File.WriteAllLines(Path.Combine(folder, "metrics.txt"), metrics); }

        /// <summary>A street-level view (about where the follow camera sits behind the player).</summary>
        struct View { public string name; public Vector3 pos, look; public float fov; public View(string n, Vector3 p, Vector3 l, float f = 58) { name = n; pos = p; look = l; fov = f; } }

        static readonly View[] Views =
        {
            new View("bevan-ave", new Vector3(-150, 3.0f, -76.5f), new Vector3(-105, 1.4f, -80)),
            new View("sidney-ave", new Vector3(-215, 3.0f, 83.5f), new Vector3(-170, 1.4f, 80)),
            new View("oakville-ave", new Vector3(-300, 3.0f, -156.5f), new Vector3(-255, 1.4f, -160)),
            new View("mount-baker-ave", new Vector3(-250, 3.0f, 163.5f), new Vector3(-205, 1.4f, 160)),
            new View("second-st", new Vector3(-161.5f, 3.0f, -135), new Vector3(-165, 1.4f, -92)),
            new View("fourth-st", new Vector3(-301.5f, 3.0f, 125), new Vector3(-305, 1.4f, 82)),
            new View("first-st-crossing", new Vector3(-76, 3.0f, -83.5f), new Vector3(-110, 1.2f, -76)),
            new View("home-street", new Vector3(-104, 2.8f, -74), new Vector3(-114, 1.6f, -92)),
            new View("beacon-ave", new Vector3(-170, 2.8f, 3.5f), new Vector3(-125, 2.0f, 0)),
            new View("park-paths", new Vector3(-14, 3.0f, 6), new Vector3(6, 1.0f, 40)),
            new View("park-promenade", new Vector3(34, 3.0f, 70), new Vector3(22, 1.0f, 30)),
            new View("waterfront-walkway", new Vector3(-17, 2.8f, -100), new Vector3(-17, 1.0f, -150)),
            new View("marina", new Vector3(-20, 3.5f, 132), new Vector3(10, 0.8f, 200)),
            new View("fishing-pier", new Vector3(-6, 3.0f, -76), new Vector3(60, 1.0f, -80)),
        };

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(5);
            SidGame.I.NewGame("Night lighting check", new SidLook());
            yield return new WaitForSecondsRealtime(7);
            var world = SidWorld.I; world.clockRunning = false; world.SetWeatherChoice(1);
            var player = SidPlayer.I;
            if (SidHUD.I) SidHUD.I.gameObject.SetActive(false);
            // settle into a home (the neighbourhood fills in, the green "pick a lot" overlay goes)
            var housing = SidHousing.I;
            var plot = housing ? housing.NearestFreePlot(new Vector3(-114, 0, -94)) : null;
            Check(plot != null && housing.TestClaim(plot.id, ""), "claimed a home for the tour (" + (plot != null ? plot.id : "none") + ")");
            yield return new WaitForSecondsRealtime(3);
            player.Teleport(new Vector3(-104, 0.3f, -77), 0); yield return new WaitForSecondsRealtime(1);

            // ---- the lamp network: how much of every street and walkway a street light reaches
            var lamps = SidneyDayCycle.Lamps.Where(l => l && l.lightSource).ToList();
            var street = lamps.Where(l => l.lightSource.range >= 9).ToList();
            Metric("lamps " + lamps.Count + " (street lights " + street.Count + ", porch / door / sign lights " + (lamps.Count - street.Count) + ")");
            Coverage(street);

            // ---- the views
            SetHour(14f); yield return new WaitForSecondsRealtime(1.5f);
            Check(LightsOn() == 0, "by day no lamp's real light is on (" + LightsOn() + ")");
            yield return Hour(22f, "", Views);
            Check(LightsOn() > 0 && LightsOn() <= SidneyDayCycle.LightBudget, "at night the real lights stay within the budget (" + LightsOn() + " of " + SidneyDayCycle.LightBudget + ")");
            int halos = street.Count(l => l && l.lightSource && l.lightSource.transform.Find("Lamp halo"));
            Check(halos == street.Count, "every street lamp has its far glow (" + halos + " of " + street.Count + ")");
            yield return Hour(20.6f, "dusk-", Views.Where(v => v.name == "bevan-ave" || v.name == "beacon-ave" || v.name == "park-paths" || v.name == "marina").ToArray());
            yield return Hour(1f, "late-", Views.Where(v => v.name == "sidney-ave" || v.name == "second-st" || v.name == "waterfront-walkway").ToArray());
            yield return Hour(14f, "day-", Views.Where(v => v.name == "bevan-ave" || v.name == "park-paths").ToArray());
            SetHour(22f);
            CameraAt(new Vector3(-60, 95, -150), new Vector3(-150, 0, 10), 55); yield return Capture("overview-night", 2.5f);
            CameraAt(new Vector3(60, 40, -60), new Vector3(-120, 0, 40), 55); yield return Capture("overview-harbour-night", 2.0f);

            // ---- indoors at night: the rooms keep their own warm light (no night grade, no moonlit ambient)
            var store = SidStore.Get(SidCoffeeShop.StoreId);
            if (store && store.outside)
            {
                // the coffee shop's street front, from the coffee shop audit's own night camera (07-front-night)
                var f = store.outside.forward; var face = store.outside.position - f * 1.8f;
                SidPlayer.I.Teleport(store.outside.position + f * 3f, store.outside.eulerAngles.y + 180);
                CameraAt(face + f * 14f + Vector3.up * 2.2f, face + Vector3.up * 4.0f, 52);
                yield return Capture("cafe-front", 2.2f);
            }
            if (store && store.room)
            {
                var room = store.room.transform;
                SidGame.I.PlaceAt(new SidSpawn { pos = room.TransformPoint(new Vector3(0, 0.05f, 3.3f)), yaw = room.eulerAngles.y + 180, room = store.room, interior = true });
                yield return new WaitForSecondsRealtime(1.5f);
                CameraAt(room.TransformPoint(new Vector3(0, 2.6f, 4.5f)), room.TransformPoint(new Vector3(0, 0.9f, -3f)), 70);
                yield return Capture("indoors-cafe-night", 1.5f);
                var grade = GameObject.Find("Night grade");
                var vol = grade ? grade.GetComponent<UnityEngine.Rendering.PostProcessing.PostProcessVolume>() : null;
                Check(vol != null && SidWeather.I && SidWeather.I.InRoom && vol.weight < 0.01f, "indoors the night grade is off (" + (vol ? vol.weight.ToString("0.00", Ci) : "no volume") + ")");
                SidGame.I.PlaceAt(new SidSpawn { pos = new Vector3(-104, 0.3f, -77), yaw = 0 });
                yield return new WaitForSecondsRealtime(1.5f);
                var outside = vol ? vol.weight : 0;
                Check(vol != null && outside > 0.9f, "outdoors at 10 pm the night grade is on (" + outside.ToString("0.00", Ci) + ")");
            }

            // ---- the cost: the busiest night views against the same views by day (-sidneyUncapped)
            if (Environment.GetCommandLineArgs().Contains("-sidneyUncapped"))
                foreach (var v in new[] { Views[0], Views[8], Views[9] })
                {
                    SetHour(14f); var day = new List<float>(); yield return Frames(v, day);
                    SetHour(22f); var night = new List<float>(); yield return Frames(v, night);
                    Metric("frame time " + v.name + ": day " + F(day.Average()) + " ms (p95 " + F(P95(day)) + "), night " + F(night.Average()) + " ms (p95 " + F(P95(night)) + "), real lights on " + LightsOn());
                }

            Check(errors == 0, "no errors or exceptions in the player log during the tour (" + errors + ")");
            results.Add("DONE failures " + failures);
            Flush();
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        static string F(float v) => v.ToString("0.0", Ci);
        static float P95(List<float> l) { var s = l.OrderBy(x => x).ToList(); return s[(int)(s.Count * 0.95f)]; }
        static int LightsOn() => SidneyDayCycle.Lamps.Count(l => l && l.lightSource && l.lightSource.enabled && l.lightSource.intensity > 0.01f);

        void SetHour(float h) { SidSave.State.minutes = h * 60; }

        IEnumerator Hour(float hours, string prefix, View[] views)
        {
            SetHour(hours);
            yield return new WaitForSecondsRealtime(1.5f);
            foreach (var v in views)
            {
                CameraAt(v.pos, v.look, v.fov);
                SidPlayer.I.Teleport(v.pos - Vector3.up * (v.pos.y - 0.3f) + (v.look - v.pos).normalized * 1.5f, Quaternion.LookRotation(Vector3.ProjectOnPlane(v.look - v.pos, Vector3.up)).eulerAngles.y);
                CameraAt(v.pos, v.look, v.fov);
                yield return Capture(prefix + v.name, 2.2f);       // the lamps re-rank around the camera once a second
            }
        }

        IEnumerator Frames(View v, List<float> ms)
        {
            CameraAt(v.pos, v.look, 58); yield return new WaitForSecondsRealtime(2f);
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 3f) { CameraAt(v.pos, v.look, 58); yield return null; ms.Add(Time.unscaledDeltaTime * 1000f); }
        }

        /// <summary>Every street centreline of the grid and the waterfront walks, sampled each 2 m: the share within
        /// 11 m of a street light (inside its bright core) and the longest run outside it.</summary>
        void Coverage(List<SidneyLamp> street)
        {
            var pts = street.Select(l => new Vector2(l.lightSource.transform.position.x, l.lightSource.transform.position.z)).ToArray();
            var lines = new List<(string name, Vector2 a, Vector2 b)>();
            foreach (var (n, z) in new[] { ("Mount Baker Ave", 160f), ("Sidney Ave", 80f), ("Beacon Ave", 0f), ("Bevan Ave", -80f), ("Oakville Ave", -160f) })
                lines.Add((n, new Vector2(-355, z), new Vector2(z == 0 ? -40 : -62, z)));
            foreach (var (n, x) in new[] { ("First St", -95f), ("Second St", -165f), ("Third St", -235f), ("Fourth St", -305f) })
                lines.Add((n, new Vector2(x, -192), new Vector2(x, 212)));
            // the walks themselves, segment by segment, from the layout's paths
            var layout = SidneyJson.Parse(Resources.Load<TextAsset>("sidney_layout").text) as Dictionary<string, object>;
            var paths = layout.D("paths");
            foreach (var (key, label) in new[] { ("promenade_south", "waterfront walkway"), ("park_inner", "park inner path"), ("promenade_park", "park promenade"), ("fishing_pier", "fishing pier") })
            {
                var raw = paths.L(key); if (raw == null) continue;
                var p = raw.Cast<List<object>>().Select(SidneyJson.ToV3).Select(v => new Vector2(v.x, v.z)).ToList();
                for (int k = 1; k < p.Count; k++) lines.Add((label, p[k - 1], p[k]));
            }
            int all = 0, litAll = 0, reachAll = 0;
            foreach (var group in lines.GroupBy(l => l.name))
            {
                string name = group.Key;
                var samples = new List<Vector2>();
                foreach (var (_, a, b) in group) { int m = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 2f)); for (int k = samples.Count == 0 ? 0 : 1; k <= m; k++) samples.Add(Vector2.Lerp(a, b, k / (float)m)); }
                int n = samples.Count - 1, lit = 0, run = 0, worst = 0, reach = 0;
                for (int k = 0; k <= n; k++)
                {
                    var p = samples[k];
                    bool ok = pts.Any(q => (q - p).sqrMagnitude < 11f * 11f);
                    if (pts.Any(q => (q - p).sqrMagnitude < 16f * 16f)) reach++;
                    if (ok) { lit++; run = 0; } else { run++; worst = Mathf.Max(worst, run); }
                }
                all += n + 1; litAll += lit; reachAll += reach;
                Metric("coverage " + name + ": " + (lit * 100 / (n + 1)) + "% in a lamp's bright core (11 m), " + (reach * 100 / (n + 1)) + "% within its reach (16 m), longest stretch outside the core " + worst * 2 + " m");
            }
            Metric("coverage all streets and walks: " + (litAll * 100 / all) + "% in a bright core, " + (reachAll * 100 / all) + "% within reach");
        }

        static void CameraAt(Vector3 pos, Vector3 look, float fov)
        {
            SidCamera.I.Shot(pos, look, fov);
            SidCamera.I.transform.position = pos; SidCamera.I.transform.LookAt(look); SidCamera.I.cam.fieldOfView = fov;
        }

        /// <summary>The new-game "pick a green lot" overlay would glow in every residential view: hidden for the captures.</summary>
        static void HidePlotHighlights()
        {
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name == "Sidney/PlotHighlight") r.enabled = false;
        }

        IEnumerator Capture(string name, float delay = 0.5f)
        {
            yield return new WaitForSecondsRealtime(delay);
            HidePlotHighlights();
            yield return null;
            // render the game camera explicitly into a texture: no HUD, same post-processing
            var cam = SidCamera.I.cam; var previous = cam.targetTexture; var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var t = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG());
            var px = t.GetPixels32(); double sum = 0; int dark = 0;
            for (int i = 0; i < px.Length; i += 7) { float l = (0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b) / 255f; sum += l; if (l < 0.08f) dark++; }
            int samples = (px.Length + 6) / 7;
            Destroy(t);
            cam.targetTexture = previous; RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
            Metric("view " + name + ": mean brightness " + (sum / samples).ToString("0.000", Ci) + ", near-black " + (dark * 100 / samples) + "%, real lights on " + LightsOn());
        }
    }
}
