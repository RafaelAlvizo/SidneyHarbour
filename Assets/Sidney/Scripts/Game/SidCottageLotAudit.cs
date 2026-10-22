using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance checks for the retired starter cottage (-sidneyCottageLotAudit folder, with an
    /// isolated -sidneySaveDir): a new life starts without a home, the old cottage lot is an ordinary vacant plot,
    /// building there or anywhere else leaves exactly one home, and older saves keep what they added to the cottage.</summary>
    public sealed class SidCottageLotAudit : MonoBehaviour
    {
        const string LotId = "P8";
        readonly List<string> lines = new List<string>();
        string folder;
        int failures, errors;
        bool finished;
        SidGame Game => SidGame.I;
        SidHousing Housing => SidHousing.I;
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyCottageLotAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Cottage lot checks").AddComponent<SidCottageLotAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyCottageLotAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message);
        }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        IEnumerator Until(System.Func<bool> predicate, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(420);
            if (!finished) { Check(false, "cottage lot tour completes within seven minutes"); Finish(); }
        }
        void Finish()
        {
            finished = true;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }

        IEnumerator Fresh(string name)
        {
            if (Game.Started) { Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1); }
            Game.NewGame(name, new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing);
            if (!Playing) yield break;
            SidWorld.I.clockRunning = false;
            SidSave.State.minutes = 660;
            yield return new WaitForSecondsRealtime(1);
        }
        IEnumerator Build(SidHousePlot plot)
        {
            var view = Housing.View(plot);
            if (!view || !view.prompt) yield break;
            Game.Interact(view.prompt);
            yield return Until(() => SidHousingClaim.IsOpen, 3);
            if (SidHousingClaim.Current && SidHousingClaim.Current.TestConfirm())
                yield return Until(() => Playing && !Housing.Building && Housing.Mine != null);
        }
        /// <summary>Solid colliders inside the lot (inset from its fence), other than the ground and people.</summary>
        static List<string> Clutter(SidHousePlot plot)
        {
            var c = plot.World(0, 0, plot.groundY + 1.6f);
            var half = new Vector3(plot.size.x / 2 - 0.6f, 1.4f, plot.size.y / 2 - 0.6f);
            return Physics.OverlapBox(c, half, plot.Rotation, ~(1 << 4), QueryTriggerInteraction.Ignore)
                .Where(col => !(col is MeshCollider && (col.name.StartsWith("Ground") || col.name.StartsWith("Surface") || col.name.StartsWith("Land") || col.name.Contains("Boundaries")))
                    && !(col is CharacterController) && !col.GetComponentInParent<SidNPC>() && !col.GetComponentInParent<SidWalker>() && !col.GetComponentInParent<SidBuddy>())
                .Select(col => col.name + (col.transform.parent ? " (" + col.transform.parent.name + ")" : "")).ToList();
        }
        /// <summary>A screenshot of the lot from the street (the claim window's framing), without the HUD.</summary>
        IEnumerator Capture(SidHousePlot plot, string name)
        {
            Housing.FramePlot(plot);
            yield return new WaitForSecondsRealtime(1.2f);
            var cam = SidCamera.I.cam; var previous = cam.targetTexture; var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var t = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply();
            cam.targetTexture = previous; RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG()); Destroy(t);
            SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.Snap();
        }
        int HomesInTown() => FindObjectsByType<SidStore>(FindObjectsSortMode.None).Count(st => st.kind == SidStore.Kind.Home);

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            var lot = Housing ? Housing.Plot(LotId) : null;
            Check(lot != null && lot.room && lot.frame && lot.arrive && lot.exitDoor, "the old cottage lot is installed as plot " + LotId + " with its own interior");
            if (lot == null) { Finish(); yield break; }

            // ---- a new life: no home until you choose one; the cottage lot is a vacant plot like the others
            yield return Fresh("Cottage lot test A");
            Check(Playing, "fresh adventure starts");
            if (!Playing) { Finish(); yield break; }
            var w = SidWorld.I; var s = SidSave.State; var pl = SidPlayer.I;
            Check(!w.HasCottage && !GameObject.Find("Sidney_Home"), "the starter cottage is gone from the town");
            Check(SidHomes.All.Count == 0 && SidHome.PieceCount == 0 && s.home.Count == 0, "a new life starts with no home and no furniture (homes " + SidHomes.All.Count + ", pieces " + SidHome.PieceCount + ")");
            Check(Housing.Owned == null && s.houses.Count == 0 && HomesInTown() == 0, "nothing in town is your home yet");
            Check(Housing.Availability(LotId) == SidHousing.PlotAvailability.Available && !lot.neighborhoodOnly && lot.types.Count > 0,
                "the cottage lot is available to build on (" + Housing.Availability(LotId) + ", houses " + string.Join("/", lot.types) + ")");
            var clutter = Clutter(lot);
            Check(clutter.Count == 0, "the lot is clear lawn" + (clutter.Count > 0 ? ": " + string.Join(", ", clutter.Take(6)) : ""));
            Check(SidQuests.Current().title == "A place to call home", "the first goal is choosing a home (" + SidQuests.Current().title + ")");
            Check(!SidMapMarkers.HomeDoor().HasValue, "the map has no home marker before a house is chosen");
            Check(pl && Vector3.Distance(pl.transform.position, lot.World(0, lot.size.y / 2)) < 10, "you start on Bevan Avenue in front of the lot (" + (pl ? pl.transform.position.ToString("F1") : "-") + ")");
            yield return Capture(lot, "01-vacant-lot");
            pl.Teleport(lot.World(0, -1.5f, lot.groundY + 0.6f), lot.yaw);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(!pl.Indoors && !w.InHome(pl.transform.position) && SidHome.HomeHere() == null, "standing on the lot is outdoors (no cottage interior, no decorating)");
            Game.ResetToHome(); yield return new WaitForSecondsRealtime(0.5f);
            Check(Vector3.Distance(pl.transform.position, lot.World(0, lot.size.y / 2)) < 10, "unstuck without a house goes back to Bevan Avenue");

            // ---- build on the old cottage lot: it becomes your one and only home
            yield return Build(lot);
            var home = Housing.Mine;
            Check(home != null && home.plot == lot, "a house is built on the cottage lot through the claim window");
            if (home == null) { Finish(); yield break; }
            yield return new WaitForSecondsRealtime(1);
            yield return Capture(lot, "02-house-on-lot");
            Check(s.houses.Count == 1 && SidHomes.All.Count == 1 && SidHomes.All[0].id == LotId && HomesInTown() == 1,
                "exactly one home (" + s.houses.Count + " saved, " + SidHomes.All.Count + " registered: " + string.Join(", ", SidHomes.All.Select(h => h.id)) + ")");
            Check(SidHome.PieceCount > 0 && SidHome.Pieces.All(f => f && f.home == home.ctx), "every piece of furniture is in the new house (" + SidHome.PieceCount + ")");
            var post = Housing.AuthoredMailbox(lot);
            Check(post && home.mailbox && Vector3.Distance(home.mailbox.transform.position, post.position + Vector3.up) < .02f, "the lot's mailbox post is the house's mailbox");
            Check(SidQuests.Where("mailbox") == (Vector3?)home.mailbox.transform.position && SidQuests.Current().title == "Settling in", "the welcome letter waits in your own mailbox");
            Check(Housing.HouseStore && SidMapMarkers.HomeDoor() == (Vector3?)Housing.HouseStore.DoorPosition, "the map points to the chosen house's front door");
            var spawn = SidGame.HomeSpawn != null ? SidGame.HomeSpawn() : null;
            Check(spawn.HasValue && Vector3.Distance(spawn.Value.pos, home.outside.position) < .05f, "home is the new house's front path");
            Check(Housing.TestEnter(), "the front door opens");
            yield return Until(() => Playing && Housing.InsideHouse, 6);
            Check(Housing.InsideHouse && SidHome.HomeHere() == home.ctx, "inside the house, decorating applies to it");
            var bed = SidGame.BedSpawn != null ? SidGame.BedSpawn() : null;
            Check(bed.HasValue && home.ctx.Contains(bed.Value.pos, 0.5f), "you wake up beside the new house's bed");
            Check(Housing.TestExit(), "and back out"); yield return Until(() => Playing && !Housing.InsideHouse, 6);
            Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1);
            Game.Continue(); yield return Until(() => Playing); yield return new WaitForSecondsRealtime(1);
            Check(Playing && Housing.Mine != null && Housing.Mine.plot.id == LotId && SidHomes.All.Count == 1 && HomesInTown() == 1, "after reloading, still exactly one home on the lot");

            // ---- choosing another lot instead: the cottage lot fills with a neighbour like any other
            yield return Fresh("Cottage lot test B");
            Check(Playing && Housing.Availability(LotId) == SidHousing.PlotAvailability.Available && Housing.Owned == null, "the next new life finds the lot vacant again");
            var other = Housing.Plot("P7");
            yield return Build(other);
            Check(Housing.Mine != null && Housing.Mine.plot == other && SidHomes.All.Count == 1 && HomesInTown() == 1, "building elsewhere also leaves exactly one home");
            Check(Housing.Availability(LotId) == SidHousing.PlotAvailability.ResidentHome, "a neighbour moves onto the cottage lot (" + Housing.Availability(LotId) + ")");
            Check(Clutter(lot).Count > 0, "and their house stands there");
            yield return Capture(lot, "03-neighbour-on-lot");

            // ---- an older save that still had the cottage
            SidDecorCottage.Load();
            var old = new SidState { schema = 3, activeHome = "cottage" };
            foreach (var st in SidDecorCottage.Starters) old.home.Add(new SidPlaced { uid = System.Guid.NewGuid().ToString("N"), item = st.item, local = true });
            old.home.Add(new SidPlaced { uid = "extra1", item = "furn_armchair_mustard", local = true });
            old.home.Add(new SidPlaced { uid = "extra2", item = "furn_sofa_navy", local = true });
            SidSave.Migrate(old);
            Check(old.home.Count == 0 && old.Count("furn_armchair_mustard") == 1 && old.Count("furn_sofa_navy") == 1 && old.Count("furn_bed_double") == 0,
                "an old save's added cottage furniture moves to the bag (the starter set does not)");

            Check(errors == 0, "no Unity errors or exceptions");
            Finish();
        }
    }
}
