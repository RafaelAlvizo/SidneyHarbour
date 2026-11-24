using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Boat driving at the wharf: Hal's chat unlocks it once, one boat floats beside the dock, it boards, drives,
    /// bumps to a stop at the shore (never on land), lets the player out, remembers where it was left, and a friend's copy follows.</summary>
    public sealed class SidPlayerBoatAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyPlayerBoatAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Player boat audit").AddComponent<SidPlayerBoatAudit>();
        }
        void Start()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyPlayerBoatAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type) { if (type == LogType.Error || type == LogType.Exception) { errors++; Write("ERROR " + message); } }
        void Write(string message) { lines.Add(message); File.WriteAllLines(Path.Combine(folder, "runtime-checks.txt"), lines); }
        void Check(bool ok, string message) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + message); }
        void Finish()
        {
            Write("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures + errors == 0 ? 0 : 1);
#else
            Application.Quit(failures + errors == 0 ? 0 : 1);
#endif
        }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(SidSave.Arg("-sidneyBoatSurvey") != null ? 1200 : 300); Check(false, "completed within five minutes"); Finish(); }
        static int Boats() => FindObjectsByType<SidPlayerBoat>(FindObjectsSortMode.None).Count(b => !b.Remote);

        /// <summary>What stops the boat in open sea, and how the town's boats are built (colliders), written to survey.txt.</summary>
        IEnumerator Survey(SidPlayerBoat boat, SidPlayer player)
        {
            var o = new List<string>();
            var area = SidWorld.I.NavigationArea; float sea = SidWorld.I.seaY; var b = area.Bounds;
            var reasons = new Dictionary<string, (int n, Vector3 first)>();
            int w = Mathf.CeilToInt(b.width / 2f), h = Mathf.CeilToInt(b.height / 2f), blocked = 0;
            for (int ix = 0; ix < w; ix++)
                for (int iz = 0; iz < h; iz++)
                {
                    var q = new Vector3(b.xMin + ix * 2f + 1f, sea + 0.1f, b.yMin + iz * 2f + 1f);
                    if (!(area.Contains(q, SidPlayerNavigation.ClearanceRadius + .5f) && area.WaterAt(q) && !player.Navigation.DryLandAbove(q, sea))) continue;
                    if (boat.FitsAt(q, 0) || boat.FitsAt(q, 90)) continue;
                    blocked++;
                    var why = boat.BlockerAt(q, 0);
                    var key = System.Text.RegularExpressions.Regex.Replace(why, @"\d+(\.\d+)?", "#");
                    reasons.TryGetValue(key, out var e); reasons[key] = (e.n + 1, e.n == 0 ? q : e.first);
                }
            o.Add("swimmable cells where the hull does not fit (either heading): " + blocked);
            foreach (var kv in reasons.OrderByDescending(k => k.Value.n).Take(40)) o.Add("  " + kv.Value.n + " x " + kv.Key + "   first at " + kv.Value.first.ToString("F0"));
            o.Add("");
            o.Add("the town's boats (SidBoat): " + SidBoat.All.Count);
            foreach (var sb in SidBoat.All.Where(x => x && !x.GetComponent<SidPlayerBoat>()))
            {
                var rs = sb.GetComponentsInChildren<Renderer>(); Bounds rb = rs.Length > 0 ? rs[0].bounds : new Bounds(sb.transform.position, Vector3.one);
                foreach (var r in rs) rb.Encapsulate(r.bounds);
                var cs = sb.GetComponentsInChildren<Collider>(true);
                o.Add(sb.name + " at " + sb.transform.position.ToString("F1") + " renderers " + rb.center.ToString("F1") + " size " + rb.size.ToString("F1") + " (y " + rb.min.y.ToString("F1") + ".." + rb.max.y.ToString("F1") + ") scripts: " + string.Join(",", sb.GetComponents<MonoBehaviour>().Select(m => m.GetType().Name)) + " colliders: " + cs.Length + " rigidbody " + (sb.GetComponentInParent<Rigidbody>() != null));
                foreach (var c in cs.Take(8)) o.Add("    " + c.GetType().Name + " " + c.name + " trigger " + c.isTrigger + " enabled " + c.enabled + " layer " + c.gameObject.layer + " bounds " + c.bounds.center.ToString("F1") + " size " + c.bounds.size.ToString("F1") + " (y " + c.bounds.min.y.ToString("F1") + ".." + c.bounds.max.y.ToString("F1") + ")");
            }
            File.WriteAllLines(Path.Combine(folder, "survey.txt"), o);

            // freeze the town's moving boats where they float so the runs below are repeatable
            player.Teleport(boat.HelmSeat.position + Vector3.up * 0.1f, 90); Physics.SyncTransforms();
            yield return new WaitForSecondsRealtime(0.6f);
            boat.Use();
            Check(player.Aboard == boat, "survey: at the helm");

            // ---- the sailing ships never stop on their loops: one comes at our boat, and we charge one
            {
                var ships = SidBoat.All.Where(x => x && x.GetComponent<SidSailing>() != null && x.name.StartsWith("boat_sail")).ToList();
                int runs = 0, through = 0;
                // where a sailing ship will be at a given time (the same loop SidSailing sails) and which way it points there
                Vector3 ShipAt(SidSailing sl, float time, out Vector3 tangent)
                {
                    float t = (time / sl.period + sl.phase) * Mathf.PI * 2;
                    tangent = new Vector3(-Mathf.Sin(t) * sl.rx, 0, Mathf.Cos(t) * sl.rz) * Mathf.Sign(sl.period); tangent.Normalize();
                    var q = sl.center + new Vector3(Mathf.Cos(t) * sl.rx, 0, Mathf.Sin(t) * sl.rz); q.y = sea + 0.1f; return q;
                }
                foreach (var ship in ships)
                    foreach (bool charge in new[] { false, true })
                    {
                        if (runs >= 8) break;
                        var sl = ship.GetComponent<SidSailing>(); float now = Time.time;
                        bool placed = false; Vector3 S = default; float hd = 0;
                        // wait: the ship will be at S in `lead` seconds; we sit there (or, charging, start 30 m before it on its path and race to meet it)
                        foreach (float lead in new[] { 7f, 9f, 11f })
                        {
                            var tgt = ShipAt(sl, now + lead, out var tan);
                            S = charge ? tgt + tan * 30f : tgt; hd = charge ? Mathf.Atan2(-tan.x, -tan.z) * Mathf.Rad2Deg : Mathf.Atan2(-tan.x, -tan.z) * Mathf.Rad2Deg;
                            if (boat.FitsAt(S, hd)) { placed = true; break; }
                        }
                        if (!placed) continue;
                        boat.TestPlace(S, hd); yield return null;
                        int maxCov = 0; float closest = 999, moved = 0; var startAt = S; float endAt = Time.realtimeSinceStartup + 16f;
                        while (Time.realtimeSinceStartup < endAt)
                        {
                            if (charge) boat.TestDrive(1, 0, 0.2f);
                            maxCov = Mathf.Max(maxCov, boat.CoveredByOtherBoats());
                            var dd = ship.transform.position - boat.transform.position; dd.y = 0; closest = Mathf.Min(closest, dd.magnitude);
                            moved = Mathf.Max(moved, Vector3.Distance(startAt, boat.transform.position));
                            yield return null;
                        }
                        runs++; if (maxCov > 4) through++;
                        Write("ship: " + ship.name + ", we " + (charge ? "charge it head on" : "sit on its path") + ": closest centres " + closest.ToString("F1") + " m, we ended up to " + moved.ToString("F1") + " m from where we began, most points of our hull over its geometry " + maxCov);
                    }
                Check(runs >= 4 && through == 0, "sailing ships and our boat never pass through each other (" + runs + " meetings, " + through + " went through)");
            }
            foreach (var sb in SidBoat.All.ToList()) foreach (var mb in sb.GetComponents<MonoBehaviour>()) if (mb is SidSailing || mb.GetType().Name == "HarborFloat") mb.enabled = false;
            yield return null;
            Physics.SyncTransforms();

            // ---- ramming every kind of boat head on: the hull must never end up over another boat
            var all = SidBoat.All.Where(x => x && !x.GetComponent<SidPlayerBoat>()).ToList();
            bool IsSail(SidBoat x) => x.GetComponent<SidSailing>() != null;
            bool IsHarbor(SidBoat x) => x.GetComponent<SidSailing>() == null;
            var targets = all.Where(x => IsSail(x) && x.name.StartsWith("boat_sail")).Take(5).Concat(all.Where(x => IsSail(x) && !x.name.StartsWith("boat_sail")).Take(4)).Concat(all.Where(IsHarbor).Where(x => x.transform.position.z < 100).Take(3)).Concat(all.Where(IsHarbor).Where(x => x.transform.position.z > 100).Take(3)).ToList();
            int rammed = 0, bad = 0;
            foreach (var t in targets)
            {
                bool placed = false; float heading = 0; Vector3 start = default;
                for (int k = 0; k < 8 && !placed; k++)
                {
                    float a = k * 45f; var dirV = Quaternion.Euler(0, a, 0) * Vector3.forward;
                    var s0 = t.transform.position - dirV * 18f; s0.y = SidWorld.I.seaY + 0.1f;
                    if (boat.FitsAt(s0, a)) { placed = true; start = s0; heading = a; }
                }
                if (!placed) { Write("ram: " + t.name + " at " + t.transform.position.ToString("F0") + ": no open water to run at it from"); continue; }
                boat.TestPlace(start, heading); yield return null;
                int maxCov = 0; float endAt = Time.realtimeSinceStartup + 9f; float stopped = 0; var finalPos = start;
                while (Time.realtimeSinceStartup < endAt)
                {
                    boat.TestDrive(1, 0, 0.2f);
                    maxCov = Mathf.Max(maxCov, boat.CoveredByOtherBoats());
                    stopped = Mathf.Abs(boat.Speed) < 0.2f && Time.realtimeSinceStartup > endAt - 6f ? stopped + Time.unscaledDeltaTime : 0;
                    if (stopped > 1.2f) break;
                    yield return null;
                }
                rammed++; if (maxCov > 2) bad++;
                var dd = t.transform.position - boat.transform.position; dd.y = 0;
                Write("ram: " + t.name + " at " + t.transform.position.ToString("F0") + " from heading " + heading.ToString("F0") + ": reached " + dd.magnitude.ToString("F1") + " m from its middle, speed " + boat.Speed.ToString("F1") + ", most points of our hull over its geometry " + maxCov);
            }
            Check(rammed >= 8 && bad == 0, "driving straight at " + rammed + " boats and sailing ships never puts the hull over them (" + bad + " went through)");

            // ---- sail the open sea along clear lines: the boat must arrive, never stop on its own
            {
                var fits = new bool[w * h];
                Vector3 At(int ix, int iz) => new Vector3(b.xMin + ix * 2f + 1f, sea + 0.1f, b.yMin + iz * 2f + 1f);
                for (int ix = 0; ix < w; ix++) for (int iz = 0; iz < h; iz++)
                { var q = At(ix, iz); fits[ix * h + iz] = area.Contains(q, SidPlayerNavigation.ClearanceRadius + .5f) && area.WaterAt(q) && !player.Navigation.DryLandAbove(q, sea) && (boat.FitsAt(q, 0) || boat.FitsAt(q, 90)); }
                bool Fit(Vector3 p) { int ix = Mathf.FloorToInt((p.x - b.xMin) / 2f), iz = Mathf.FloorToInt((p.z - b.yMin) / 2f); return ix >= 0 && iz >= 0 && ix < w && iz < h && fits[ix * h + iz]; }
                bool Lane(Vector3 a, Vector3 c)
                {
                    var d = c - a; d.y = 0; float len = d.magnitude; var u = d / len; var side = new Vector3(-u.z, 0, u.x) * 2.5f;
                    for (float s = 0; s <= len; s += 1f) { var p = a + u * s; if (!Fit(p) || !Fit(p + side) || !Fit(p - side)) return false; }
                    return true;
                }
                var rnd = new System.Random(11); int routes = 0, arrived = 0, tries = 0; var stalls = new List<string>();
                Time.timeScale = 2f;
                while (routes < 16 && tries++ < 4000)
                {
                    var A = At(rnd.Next(w), rnd.Next(h)); var B = At(rnd.Next(w), rnd.Next(h));
                    float dist = Vector3.Distance(A, B); if (dist < 45 || dist > 110 || !Fit(A) || !Fit(B) || !Lane(A, B)) continue;
                    float head = Mathf.Atan2(B.x - A.x, B.z - A.z) * Mathf.Rad2Deg;
                    if (!boat.FitsAt(A, head)) continue;
                    routes++; boat.TestPlace(A, head); yield return null;
                    float t0 = Time.realtimeSinceStartup, limit = (dist / 4f + 12f) / 2f; float still = 0; bool done = false; string why = "";
                    while (Time.realtimeSinceStartup - t0 < limit)
                    {
                        var to = B - boat.transform.position; to.y = 0;
                        if (to.magnitude < 5f) { done = true; break; }
                        float delta = Mathf.DeltaAngle(boat.Heading, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                        boat.TestDrive(Mathf.Abs(delta) > 80 ? 0.4f : 1f, Mathf.Clamp(delta / 25f, -1, 1), 0.2f);
                        still = Mathf.Abs(boat.Speed) < 0.4f && Time.realtimeSinceStartup - t0 > 2f ? still + Time.unscaledDeltaTime : 0;
                        if (still > 1.5f) { why = "stopped at " + boat.transform.position.ToString("F1") + " heading " + boat.Heading.ToString("F0") + ", " + to.magnitude.ToString("F0") + " m short: " + boat.BlockerAt(boat.transform.position + Quaternion.Euler(0, boat.Heading, 0) * Vector3.forward * 1.2f, boat.Heading); break; }
                        yield return null;
                    }
                    if (done) arrived++; else stalls.Add("route " + A.ToString("F0") + " to " + B.ToString("F0") + ": " + (why != "" ? why : "ran out of time at " + boat.transform.position.ToString("F1") + " (" + (B - boat.transform.position).magnitude.ToString("F0") + " m short)"));
                }
                Time.timeScale = 1f;
                foreach (var st in stalls) Write("STALL " + st);
                Write("clear routes sailed: " + routes + ", arrived " + arrived);
                Check(routes >= 10 && stalls.Count == 0, "on " + routes + " clear lines across the open sea the boat always arrives (" + stalls.Count + " stalls)");
            }
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            SidGame.I.NewGame("Boat driver", new SidLook { modelId = SidLooks.DefaultModel });
            float end = Time.realtimeSinceStartup + 30;
            while (!SidGame.I.Started && Time.realtimeSinceStartup < end) yield return null;
            var player = SidPlayer.I;
            Check(player && SidGame.I.Started, "game starts");
            if (!player) { Finish(); yield break; }
            yield return new WaitForSecondsRealtime(2);
            Check(!SidSave.State.boatDriving && !SidPlayerBoat.Mine && Boats() == 0, "a new player has no boat driving and no boat");

            // Hal's chat: open it if he is at work, close it, and the boat is unlocked; otherwise the same unlock call
            var hal = SidNPC.All.FirstOrDefault(n => n.person != null && n.person.id == "hal");
            Check(hal != null, "Hal the fisherman is in town");
            if (hal && SidDialogue.HasServices(hal)) { SidDialogue.Open(hal); yield return null; Check(SidDialogue.IsOpen, "Hal's dialogue opens"); SidDialogue.Close(); }
            else { Write("NOTE Hal is not at his counter now: calling the unlock that the end of his chat makes"); SidPlayerBoat.Unlock(); }
            yield return new WaitForSecondsRealtime(3);
            Check(SidSave.State.boatDriving && SidPlayerBoat.Unlocked, "finishing the chat unlocks boat driving");
            var boat = SidPlayerBoat.Mine;
            Check(boat && Boats() == 1, "exactly one boat floats after the unlock");
            if (!boat) { Finish(); yield break; }
            Write("boat moored at " + boat.transform.position.ToString("F1") + " heading " + boat.Heading.ToString("F0"));
            if (SidSave.Arg("-sidneyBoatSurvey") != null) { yield return Survey(boat, player); Finish(); yield break; }
            Check(boat.OnOpenWater, "the moored boat floats on open water, clear of docks and other solids");
            Check(boat.DockInReach, "the boat is moored where someone on the dock can step aboard");
            SidPlayerBoat.Unlock();
            yield return new WaitForSecondsRealtime(3);
            Check(Boats() == 1, "talking to Hal again does not make a second boat");
            SidGame.I.SaveNow(false);
            Check(SidSave.State.boatDriving, "the unlock is in the save");
            var berth = boat.transform.position;

            // the water a boat may sail is all the water the swimmers use
            {
                var area = SidWorld.I.NavigationArea; float sea = SidWorld.I.seaY; var b = area.Bounds;
                int swim = 0, swimOnly = 0, boatOnly = 0, both = 0; var firstMiss = "";
                int w = Mathf.CeilToInt(b.width / 2f), h = Mathf.CeilToInt(b.height / 2f);
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                for (int ix = 0; ix < w; ix++)
                    for (int iz = 0; iz < h; iz++)
                    {
                        var q = new Vector3(b.xMin + ix * 2f + 1f, sea, b.yMin + iz * 2f + 1f);
                        bool swimmer = area.Contains(q, SidPlayerNavigation.ClearanceRadius + .5f) && area.WaterAt(q) && !player.Navigation.DryLandAbove(q, sea);
                        bool open = boat.OpenAt(q);
                        if (swimmer) swim++;
                        if (swimmer && open) both++;
                        if (swimmer && !open) { swimOnly++; if (firstMiss == "") firstMiss = q.ToString("F1"); }
                        if (!swimmer && open) boatOnly++;
                        tex.SetPixel(ix, iz, open ? new Color(0.9f, 0.1f, 0.1f) : swimmer ? new Color(0.2f, 0.4f, 0.9f) : new Color(0.25f, 0.25f, 0.25f));
                    }
                tex.Apply();
                File.WriteAllBytes(Path.Combine(folder, "boat-area.png"), tex.EncodeToPNG());
                Write("water the boat may sail: " + both + " of " + swim + " swimmable cells (2 m grid), swimmer-only " + swimOnly + (firstMiss != "" ? " (first at " + firstMiss + ")" : "") + ", boat-only " + boatOnly + "; map in boat-area.png (red = boat, blue = swim only)");
                Check(swim > 100 && swimOnly <= swim * 0.02f, "the boat may sail over (almost) every cell of water the swimmers use (" + swimOnly + " of " + swim + " refused)");
                Check(boatOnly <= swim * 0.02f + 5, "and nowhere else: " + boatOnly + " cells are open to the boat but not to swimmers");
            }

            // can the boat really get everywhere?  Flood the sea from its berth with the whole hull (2 m steps, either heading)
            {
                var area = SidWorld.I.NavigationArea; float sea = SidWorld.I.seaY; var b = area.Bounds;
                int w = Mathf.CeilToInt(b.width / 2f), h = Mathf.CeilToInt(b.height / 2f);
                var reach = new bool[w * h]; var fits = new bool[w * h]; var swimmable = new bool[w * h];
                Vector3 At(int ix, int iz) => new Vector3(b.xMin + ix * 2f + 1f, sea + 0.1f, b.yMin + iz * 2f + 1f);
                int fitCount = 0, swimCount = 0;
                for (int ix = 0; ix < w; ix++)
                    for (int iz = 0; iz < h; iz++)
                    {
                        var q = At(ix, iz);
                        swimmable[ix * h + iz] = area.Contains(q, SidPlayerNavigation.ClearanceRadius + .5f) && area.WaterAt(q) && !player.Navigation.DryLandAbove(q, sea);
                        if (swimmable[ix * h + iz]) swimCount++;
                        if (swimmable[ix * h + iz] && (boat.FitsAt(q, 0) || boat.FitsAt(q, 90))) { fits[ix * h + iz] = true; fitCount++; }
                    }
                var queue = new Queue<int>(); int sx = Mathf.Clamp(Mathf.FloorToInt((berth.x - b.xMin) / 2f), 0, w - 1), sz = Mathf.Clamp(Mathf.FloorToInt((berth.z - b.yMin) / 2f), 0, h - 1);
                int seed = -1;
                for (int r = 0; r < 6 && seed < 0; r++)
                    for (int dx = -r; dx <= r && seed < 0; dx++) for (int dz = -r; dz <= r && seed < 0; dz++)
                    { int ix = sx + dx, iz = sz + dz; if (ix >= 0 && iz >= 0 && ix < w && iz < h && fits[ix * h + iz]) seed = ix * h + iz; }
                int reached = 0;
                if (seed >= 0) { queue.Enqueue(seed); reach[seed] = true; }
                int[] ox = { 1, -1, 0, 0, 1, 1, -1, -1 }, oz = { 0, 0, 1, -1, 1, -1, 1, -1 };
                while (queue.Count > 0)
                {
                    int c = queue.Dequeue(); reached++; int cx = c / h, cz = c % h;
                    for (int k = 0; k < 8; k++)
                    {
                        int nx = cx + ox[k], nz = cz + oz[k]; if (nx < 0 || nz < 0 || nx >= w || nz >= h) continue;
                        int n = nx * h + nz; if (reach[n] || !fits[n]) continue;
                        reach[n] = true; queue.Enqueue(n);
                    }
                }
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                int cut = 0, leak = 0;
                for (int ix = 0; ix < w; ix++) for (int iz = 0; iz < h; iz++)
                {
                    int n = ix * h + iz; if (swimmable[n] && !reach[n]) cut++;
                    if (reach[n] && !swimmable[n]) leak++;
                    tex.SetPixel(ix, iz, reach[n] ? new Color(0.9f, 0.1f, 0.1f) : fits[n] ? new Color(1f, 0.85f, 0.1f) : swimmable[n] ? new Color(0.2f, 0.4f, 0.9f) : new Color(0.25f, 0.25f, 0.25f));
                }
                tex.Apply(); File.WriteAllBytes(Path.Combine(folder, "boat-reach.png"), tex.EncodeToPNG());
                Write("flood from the berth with the whole hull: reaches " + reached + " cells; the hull fits in " + fitCount + " of " + swimCount + " swimmable cells; " + cut + " swimmable cells are out of reach; map in boat-reach.png (red = reachable, yellow = fits but cut off, blue = too tight for the hull, grey = land)");
                Write("cells the boat reaches that swimmers cannot use: " + leak);
                Check(leak <= reached * 0.01f, "the boat never leaks onto land: " + leak + " of " + reached + " reached cells are not swimmers' water");
                Check(seed >= 0 && reached >= fitCount * 0.97f, "from its berth the boat can reach (nearly) every place it fits: " + reached + " of " + fitCount + " cells");
            }

            // climb in from the water: swim up beside the boat, E gets in (no need to stand on land)
            {
                Vector3 spot = default; bool found = false;
                for (float r = 1.6f; r < 6f && !found; r += 0.4f)
                    for (int k = 0; k < 16 && !found; k++)
                    {
                        float a = k * 22.5f * Mathf.Deg2Rad; var q = boat.transform.position + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * (r + 2f);
                        if (boat.OpenAt(q) && boat.EdgeDistance(q) > 1f && boat.EdgeDistance(q) < 2.6f) { spot = q; found = true; }
                    }
                Check(found, "there is open water beside the boat to swim in");
                if (found)
                {
                    player.Teleport(new Vector3(spot.x, SidWorld.I.seaY + 0.3f, spot.z), 0); Physics.SyncTransforms();
                    yield return new WaitForSecondsRealtime(2f);
                    Write("player in the water at " + player.transform.position.ToString("F1") + ", swimming " + player.Swimming + ", " + boat.EdgeDistance(player.transform.position).ToString("F1") + " m from the hull");
                    Check(SidPlayerBoat.Boardable(player) == boat, "beside the boat in the water, E is offered (swimming " + player.Swimming + ")");
                    boat.Use();
                    Check(player.Aboard == boat && !player.Swimming, "E from the water puts the player at the wheel");
                    boat.TestLeave(); yield return new WaitForSecondsRealtime(0.6f);
                    Check(!player.Aboard, "and out again");
                }
            }

            // aboard (from the deck)
            player.Teleport(boat.HelmSeat.position + Vector3.up * 0.1f, 90); Physics.SyncTransforms();
            yield return new WaitForSecondsRealtime(0.6f);
            yield return new WaitForSecondsRealtime(0.3f);
            boat.Use();
            Check(player.Aboard == boat && boat.IsDriven, "E at the helm puts the player at the wheel");
            var start = boat.transform.position;
            boat.TestDrive(1, 0, 5f); yield return new WaitForSecondsRealtime(5.3f);
            Check(Vector3.Distance(start, boat.transform.position) > 6f, "throttle drives the boat (moved " + Vector3.Distance(start, boat.transform.position).ToString("F1") + " m, speed " + boat.Speed.ToString("F1") + ", now at " + boat.transform.position.ToString("F1") + ")");
            boat.TestDrive(-1, 0, 4f); yield return new WaitForSecondsRealtime(4.3f);        // back off whatever she nosed into
            float h0 = boat.Heading; boat.TestDrive(0.6f, 1, 3f); yield return new WaitForSecondsRealtime(3.3f);
            Check(Mathf.Abs(Mathf.DeltaAngle(h0, boat.Heading)) > 15f, "steering turns the boat (" + Mathf.DeltaAngle(h0, boat.Heading).ToString("F0") + " degrees)");
            boat.TestDrive(-1, 0, 4f); yield return new WaitForSecondsRealtime(4.3f);
            boat.TestDrive(0, 0, 0.1f);
            Check(Vector3.Distance(player.transform.position, boat.HelmSeat.position) < 0.1f, "the captain rides at the helm");

            // every direction, hard against whatever is there: the hull must always float on open water, and the frames stay even
            bool wet = true; int samples = 0; var frames = new List<float>(); var spikes = new List<string>(); int movingSlow = 0, movingFrames = 0; float lastCam = -1; int camJumps = 0, nearJumps = 0, camClose = 0, bodyBlinks = 0; bool lastHid = false;
            SidPlayerBoat.ResetCost();
            for (int leg = 0; leg < 8 && wet; leg++)
            {
                boat.TestDrive(1, leg % 2 == 0 ? 1 : -1, 1.2f); yield return new WaitForSecondsRealtime(1.2f);
                float until = Time.realtimeSinceStartup + 10f;
                boat.TestDrive(1, 0, 10f);
                while (Time.realtimeSinceStartup < until) { samples++; wet &= boat.OnOpenWater; frames.Add(Time.unscaledDeltaTime * 1000f);
                    // look all round the boat, high and low, as a player does with the mouse
                    SidCamera.I.yaw = boat.Heading + Mathf.Sin(Time.realtimeSinceStartup * 0.6f) * 175f; SidCamera.I.pitch = 10f + Mathf.Sin(Time.realtimeSinceStartup * 0.37f) * 12f;
                    { var camT = SidCamera.I.transform; float cd = Vector3.Distance(camT.position, boat.transform.position + Vector3.up * 1.4f);
                      if (lastCam >= 0 && Mathf.Abs(cd - lastCam) > 0.5f)
                      {
                          // in open water (nothing but our own boat within 12 m) the camera has no reason at all to move in
                          bool open = Physics.OverlapSphere(boat.transform.position + Vector3.up * 1.4f, 12f, ~(1 << 4) & ~(1 << 2) & ~(1 << 8), QueryTriggerInteraction.Ignore).All(c => c.transform.IsChildOf(boat.transform));
                          if (open) { camJumps++; Write("camera jump in open water " + lastCam.ToString("F1") + " -> " + cd.ToString("F1") + " m at " + boat.transform.position.ToString("F0")); } else nearJumps++;
                      }
                      if (cd < 2f) camClose++; lastCam = cd;
                      var br = player.body ? player.body.GetComponentInChildren<Renderer>() : null; bool hid = br && br.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                      if (hid != lastHid) bodyBlinks++; lastHid = hid; } if (Mathf.Abs(boat.Speed) > 1f) { movingFrames++; if (Time.unscaledDeltaTime > 0.035f) movingSlow++; }
                    if (Time.unscaledDeltaTime > 0.035f) spikes.Add("frame " + Time.frameCount + ": " + (Time.unscaledDeltaTime * 1000f).ToString("F0") + " ms, boat " + SidPlayerBoat.LastMs.ToString("F2") + " ms, " + SidPlayerBoat.Probes + " cells probed so far, speed " + boat.Speed.ToString("F1")); yield return null; }
            }
            Check(wet, "driving in all directions for " + samples + " frames never put the hull on land, a dock or a solid");
            Write("camera while driving: " + camJumps + " jumps of over half a metre in one frame in open water (" + nearJumps + " beside land or docks, where walls, poles and rails rightly pull it in), " + camClose + " frames closer than 2 m to the helm, the captain blinked out " + bodyBlinks + " times (of " + samples + " frames)");
            Check(camJumps == 0 && bodyBlinks == 0, "the camera follows the boat smoothly: " + camJumps + " jumps, " + bodyBlinks + " body blinks");
            Write("frames over 35 ms with the boat under way (speed above 1): " + movingSlow + " of " + movingFrames);
            Write("slow frames (over 35 ms): " + spikes.Count + (spikes.Count > 0 ? "\n  " + string.Join("\n  ", spikes.Take(12)) : ""));
            frames.Sort();
            float avg = frames.Count > 0 ? frames.Average() : 0, p99 = frames.Count > 0 ? frames[Mathf.Min(frames.Count - 1, (int)(frames.Count * 0.99f))] : 0, worst = frames.Count > 0 ? frames[frames.Count - 1] : 0;
            Write("frames while driving: average " + avg.ToString("F1") + " ms, 99th " + p99.ToString("F1") + " ms, worst " + worst.ToString("F1") + " ms; the boat's own work per frame: average " + SidPlayerBoat.CostAvg.ToString("F3") + " ms, worst " + SidPlayerBoat.CostMax.ToString("F2") + " ms");
            Check(SidPlayerBoat.CostAvg < 0.6f && SidPlayerBoat.CostMax < 12f, "steering and collision cost the frame next to nothing (average " + SidPlayerBoat.CostAvg.ToString("F3") + " ms, worst " + SidPlayerBoat.CostMax.ToString("F2") + " ms)");
            Check(p99 < avg * 3f + 8f, "driving is even: the 99th frame takes " + p99.ToString("F1") + " ms against an average of " + avg.ToString("F1") + " ms");

            // head for the shore: straight west until she stops
            for (int i = 0; i < 60 && Mathf.Abs(Mathf.DeltaAngle(boat.Heading, 270)) > 12f; i++) { boat.TestDrive(0.5f, Mathf.Sign(Mathf.DeltaAngle(boat.Heading, 270)), 0.5f); yield return new WaitForSecondsRealtime(0.5f); }
            wet = true; float shoreEnd = Time.realtimeSinceStartup + 45f; Vector3 last = boat.transform.position; float still = 0;
            boat.TestDrive(1, 0, 45f);
            while (Time.realtimeSinceStartup < shoreEnd)
            {
                if (wet && !boat.OnOpenWater) Write("shore run: not on open water at " + boat.transform.position.ToString("F1") + " heading " + boat.Heading.ToString("F0") + ": " + boat.Blocker());
                wet &= boat.OnOpenWater;
                still = (boat.transform.position - last).sqrMagnitude < 0.0004f ? still + Time.deltaTime : 0; last = boat.transform.position;
                if (still > 3f) break;
                yield return null;
            }
            Write("boat stopped at " + boat.transform.position.ToString("F1") + " heading " + boat.Heading.ToString("F0"));
            Check(wet, "held full throttle at the shore, the boat stops on the water and never reaches land");
            boat.TestDrive(0, 0, 0.1f);
            yield return new WaitForSecondsRealtime(3f);

            // out
            boat.TestLeave();
            Check(!player.Aboard && !boat.IsDriven, "E climbs out of the boat");
            Write("player stepped out at " + player.transform.position.ToString("F1") + ", swimming " + player.Swimming + ", boat at " + boat.transform.position.ToString("F1"));
            yield return new WaitForSecondsRealtime(1f);
            Check(Vector3.Distance(boat.transform.position, berth) > 5f, "the boat was left out on the water (" + Vector3.Distance(boat.transform.position, berth).ToString("F0") + " m from its berth)");
            // ending the game: wherever the boat was left, the next game finds it moored at the wharf again
            SidGame.I.SaveNow(false);
            SidGame.I.QuitToMenu(); yield return new WaitForSecondsRealtime(3f);
            Check(!SidPlayerBoat.Mine && Boats() == 0, "ending the game puts the boat away");
            SidGame.I.Continue();
            float back = Time.realtimeSinceStartup + 40; while ((!SidPlayerBoat.Mine || !SidGame.I.Started) && Time.realtimeSinceStartup < back) yield return null;
            yield return new WaitForSecondsRealtime(1f);
            boat = SidPlayerBoat.Mine;
            Check(boat && Boats() == 1, "the next game has exactly one boat");
            if (!boat) { Finish(); yield break; }
            Check(Vector3.Distance(boat.transform.position, berth) < 1.5f, "and it is back at its berth by the wharf, wherever it was left (" + Vector3.Distance(boat.transform.position, berth).ToString("F1") + " m off)");
            var pos = boat.transform.position;

            // a friend's copy follows the pose their machine sends and never doubles ours
            var copy = SidPlayerBoat.CreateCopy("Friend", pos + new Vector3(0, 0, 30), Quaternion.Euler(0, 40, 0));
            Check(copy && copy.Remote && copy.HelmSeat, "a friend's boat copy is built with a helm seat");
            if (copy)
            {
                copy.Follow(pos + new Vector3(0, 0, 36), Quaternion.Euler(0, 90, 0), 4f, true);
                yield return new WaitForSecondsRealtime(1f);
                Check(Vector3.Distance(copy.transform.position, pos + new Vector3(0, 0, 36)) < 0.3f, "the copy glides to the pose the owner publishes (off by " + Vector3.Distance(copy.transform.position, pos + new Vector3(0, 0, 36)).ToString("F2") + ")");
                Check(Boats() == 1, "a friend's copy does not count as a second boat of ours");
                Destroy(copy.gameObject);
            }
            Finish();
        }
    }
}
