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
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(300); Check(false, "completed within five minutes"); Finish(); }
        static int Boats() => FindObjectsByType<SidPlayerBoat>(FindObjectsSortMode.None).Count(b => !b.Remote);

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
            bool wet = true; int samples = 0; var frames = new List<float>(); var spikes = new List<string>(); int movingSlow = 0, movingFrames = 0;
            SidPlayerBoat.ResetCost();
            for (int leg = 0; leg < 8 && wet; leg++)
            {
                boat.TestDrive(1, leg % 2 == 0 ? 1 : -1, 1.2f); yield return new WaitForSecondsRealtime(1.2f);
                float until = Time.realtimeSinceStartup + 10f;
                boat.TestDrive(1, 0, 10f);
                while (Time.realtimeSinceStartup < until) { samples++; wet &= boat.OnOpenWater; frames.Add(Time.unscaledDeltaTime * 1000f); if (Mathf.Abs(boat.Speed) > 1f) { movingFrames++; if (Time.unscaledDeltaTime > 0.035f) movingSlow++; }
                    if (Time.unscaledDeltaTime > 0.035f) spikes.Add("frame " + Time.frameCount + ": " + (Time.unscaledDeltaTime * 1000f).ToString("F0") + " ms, boat " + SidPlayerBoat.LastMs.ToString("F2") + " ms, " + SidPlayerBoat.Probes + " cells probed so far, speed " + boat.Speed.ToString("F1")); yield return null; }
            }
            Check(wet, "driving in all directions for " + samples + " frames never put the hull on land, a dock or a solid");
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
