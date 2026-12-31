using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in home garden check (-sidneyGardenAudit dir, with -sidneySaveDir) in the real game: only houses with a
    /// back door have a garden; a new life builds House 2; nothing of the garden shows in town; the house's own back door
    /// leads out into it (outdoor light, a room of its own) and back; it starts as an empty lawn; decorate mode lays it out
    /// (the Planters tab first, planters and garden pieces only, the landing kept clear; planters refused indoors); the
    /// planters take seeds (beds, borders) and saplings (tree plots); watering, nights, thirst, weeds, a rose to trim, a fruit
    /// tree, harvesting; a planted planter moved keeps its plant, one put away takes it along; growing the garden to the
    /// largest size (the lot and everything placed unchanged); the evening lamp; everything survives a save and reload.
    /// Screenshots and checks.txt go to the folder given.</summary>
    public sealed class SidGardenAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors; bool finished;
        static SidGame Game => SidGame.I;
        static bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyGardenAudit") != null && SidSave.Arg("-sidneySaveDir") != null && !FindAnyObjectByType<SidGardenAudit>())
                new GameObject("Garden checks").AddComponent<SidGardenAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyGardenAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message + " " + (stack ?? "").Split('\n').FirstOrDefault());
        }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Note(string label) => Write("NOTE " + label);
        IEnumerator Until(System.Func<bool> predicate, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(480);
            if (!finished) { Check(false, "the garden tour completes within eight minutes"); Finish(); }
        }
        void Finish()
        {
            if (finished) return;
            finished = true;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
        IEnumerator Shot(string name, Vector3? from = null, Vector3? at = null, float fov = 55)
        {
            if (from.HasValue) { SidCamera.I.Shot(from.Value, at.Value, fov); yield return new WaitForSecondsRealtime(1.4f); }
            else yield return new WaitForSecondsRealtime(0.8f);
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            Destroy(shot);
            if (from.HasValue) { SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.Snap(); }
        }
        static void Night(int n) { var s = SidSave.State; SidWorld.I.Sleep(s.day + n, 7 * 60 + 30, false); SidWorld.I.clockRunning = false; s.minutes = 11 * 60; }
        static string Snapshot(SidGardenData g)
            => g.level + ";" + string.Join(",", g.plants.Where(p => SidGardenRules.Get(p.crop) != null).OrderBy(p => p.uid).Select(p => p.crop + ":" + p.growth))
               + ";" + string.Join(",", g.decor.OrderBy(d => d.uid).Select(d => d.item + "@" + d.lx.ToString("0.00") + "/" + d.lz.ToString("0.00")));
        static SidGardenPlanter PlanterOf(SidHomeGarden.Garden g, string uid)
            => SidHome.Pieces.Where(f => f && f.home == g.ctx && f.placed != null && f.placed.uid == uid).Select(f => f.GetComponent<SidGardenPlanter>()).FirstOrDefault();
        void Stand(SidHomeGarden.Garden g, Vector3 local, float yaw)
        {
            var w = g.space.frame.TransformPoint(local + Vector3.up * 0.05f);
            SidPlayer.I.Teleport(w, g.space.frame.eulerAngles.y + yaw, g.Room); SidPlayer.I.InInterior = true;
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            if (Game.Started) { Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1); }
            Game.NewGame("Garden check", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing, 40);
            var world = SidWorld.I; var s = SidSave.State; var player = SidPlayer.I;
            world.clockRunning = false; s.minutes = 11 * 60; world.SetWeatherChoice(1, false, true); world.rain = 0;
            yield return new WaitForSecondsRealtime(2);
            var housing = SidHousing.I;
            Check(SidGame.Handlers.ContainsKey(SidKind.HomeGarden), "the gardening interaction handler is registered");
            Check(SidGardenArt.I && SidGardenArt.I.hedge && SidGardenArt.I.trees.Length > 0 && SidGardenArt.I.grass, "the garden art (the town's hedge, trees and lawn) is in the build");
            Check(SidHomeGarden.HasGarden(housing.Type("house2")) && SidHomeGarden.HasGarden(housing.Type("house3")) && !SidHomeGarden.HasGarden(housing.Type("house1"))
                && housing.types.Where(t => !t.hasBackDoor).All(t => !SidHomeGarden.HasGarden(t)),
                "only the houses with a back door have a garden (" + string.Join(", ", housing.types.Where(SidHomeGarden.HasGarden).Select(t => t.label)) + ")");
            Check(SidGardenRules.Planters.All(p => SidCatalog.Get(p.id) != null && SidCatalog.Get(p.id).furniture && SidHome.I.Prefab(p.id)), "the planters are furniture with a model");

            // ---- House 2, built on a free pair of lots
            yield return Until(() => !housing.Building, 20);
            var h2 = housing.Type("house2"); var me = player.transform.position;
            var lot = housing.PlotIds.Where(housing.IsFree).Select(housing.Plot).Where(p => p.types.Contains("house2") && p.Takes(h2) && (!p.Pairs(h2) || housing.PartnerFree(p)))
                .OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).FirstOrDefault();
            bool built = lot != null && housing.TestClaim(lot.id, "house2");
            if (!built && housing.Mine != null)
            {   // every pair of lots has a neighbour's house by now: your home is rebuilt as House 2 on one of them
                lot = housing.plots.FirstOrDefault(p => p != null && p.frame && p.arrive && p.types.Contains("house2") && p.Takes(h2) && p.InteriorFor(h2.interior) != null);
                built = lot != null && housing.TestModel(lot.id, "house2") != null;
            }
            Check(built, "built House 2 (" + lot?.id + ")");
            yield return Until(() => !housing.Building && housing.Mine != null, 30);
            yield return new WaitForSecondsRealtime(1.5f);
            var g = SidHomeGarden.Own;
            Check(g != null && g.data == housing.Owned.garden && SidHomeGarden.All.Count() == 1, "the house has one garden, and it is the house's saved record");
            if (g == null) { Finish(); yield break; }
            var lotCentre = lot.center; var lotSize = lot.size; float lotYaw = lot.yaw;
            Check(!Resources.FindObjectsOfTypeAll<GameObject>().Any(o => o.scene.IsValid() && (o.name == "Garden (yard view)" || o.name == "Yard garden")), "nothing of the garden is drawn in town");
            Check(g.data.decor.Count == 0 && g.Planters == 0, "a new garden is an empty lawn");
            var plan = lot.InteriorFor(h2.interior);
            Check(g.backExit == plan.backExit && g.backArrive == plan.backArrive, "the garden opens from the house's own back door");

            // ---- out through the back door
            Check(housing.TestEnter(), "walked in through the front door");
            yield return Until(() => housing.InsideHouse && Playing, 8);
            yield return new WaitForSecondsRealtime(0.8f);
            Check(g.backExit.Prompt == "Go to the garden" && g.backExit.target == g.space.arrive && g.backExit.interior, "the back door says \"" + g.backExit.Prompt + "\" and leads into the garden");
            player.Teleport(g.backArrive.position, g.backArrive.eulerAngles.y + 180, SidRoom.Current); player.InInterior = true;
            yield return new WaitForSecondsRealtime(0.8f);
            Check(player.Target == g.backExit, "standing at the French doors shows \"" + (player.Target ? player.Target.Prompt : "nothing") + "\"");
            yield return Shot("01-back-door-inside");
            Game.Interact(g.backExit);
            yield return Until(() => SidHomeGarden.InGarden && Playing, 8);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(SidHomeGarden.InGarden && SidRoom.Current == g.Room && SidHomeGarden.Current == g && SidHomes.Current == g.ctx, "through the back door into the garden (a room of its own)");
            Check(player.InInterior && !player.Indoors, "you walk and run in it as outdoors");
            Check(SidWeather.I && !SidWeather.I.InRoom && world.sun && world.sun.intensity > 0.3f, "the town's sun shines in the garden (sun " + (world.sun ? world.sun.intensity.ToString("0.00") : "-") + ")");
            Check(g.Room.transform.position.y > 1000, "the garden is a space of its own, far above the town (y " + g.Room.transform.position.y.ToString("0") + ")");
            var uses = g.Room.GetComponentsInChildren<SidInteractable>(true);
            Check(uses.Length == 1 && uses[0] == g.space.door, "nothing set out: the only thing to use is the way back in (" + uses.Length + ")");
            var ga = g.space.frame;
            yield return Shot("10-empty-garden", ga.TransformPoint(new Vector3(0, 6.5f, 9.3f)), ga.TransformPoint(new Vector3(0, 0.5f, 2.5f)), 62);
            yield return Shot("11-garden-from-the-door", ga.TransformPoint(new Vector3(2.0f, 1.7f, 0.9f)), ga.TransformPoint(new Vector3(-1.0f, 0.6f, 8f)), 62);
            yield return Shot("12-house-from-the-garden", ga.TransformPoint(new Vector3(0, 2.6f, 8.6f)), ga.TransformPoint(new Vector3(0, 2.2f, 0)), 60);

            // ---- laying it out in decorate mode
            Stand(g, new Vector3(0, 0, 3), 0);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(SidDecor.TestBegin(), "decorate mode opens in the garden");
            yield return new WaitForSecondsRealtime(1.2f);
            Check(SidDecor.Describe().Contains("tab=garden"), "it starts on the Planters tab (" + SidDecor.Describe() + ")");
            yield return Shot("20-decorating-the-empty-garden");
            var bed = SidDecor.TestPlace("garden_bed", new Vector3(-3.2f, 0, 4.0f), 0);
            var bed2 = SidDecor.TestPlace("garden_bed", new Vector3(-3.2f, 0, 6.0f), 0);
            var border = SidDecor.TestPlace("garden_border", new Vector3(-2.6f, 0, 8.2f), 0);
            var tree = SidDecor.TestPlace("garden_tree_plot", new Vector3(3.4f, 0, 6.6f), 0);
            Check(bed != null && bed2 != null && border != null && tree != null, "placed two raised beds, a flower border and a fruit tree plot where we liked (" + (SidDecor.LastTestError ?? "ok") + ")");
            var bench = SidDecor.TestPlace("furn_garden_bench", new Vector3(3.4f, 0, 3.4f), 180);
            Check(bench != null, "a garden bench on the lawn (" + (bench ?? SidDecor.LastTestError) + ")");
            var fountain = SidDecor.TestPlace("dept_gar_cascade_fountain", new Vector3(0.6f, 0, 6.2f), 0);
            Note("the department store's cascade fountain: " + (fountain ?? SidDecor.LastTestError));
            Check(SidDecor.TestPlace("furn_sofa", new Vector3(-3, 0, 2.2f), 0) == null, "a sofa is refused in the garden (\"" + SidDecor.LastTestError + "\")");
            Check(SidDecor.TestPlace("garden_bed", new Vector3(0, 0, 0.9f), 0) == null, "the landing at the back door is kept clear (\"" + SidDecor.LastTestError + "\")");
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("21-decorating-laid-out");
            // a piece still in your hand where it fits stays there when you press Done (it used to go back to the bag)
            Check(SidDecor.TestHoldAt("dept_gar_bird_bath", new Vector3(-0.9f, 0, 3.6f), 0), "holding a bird bath over a free spot, not clicked yet");
            yield return new WaitForSecondsRealtime(0.4f);
            int bathsInBag = s.Count("dept_gar_bird_bath");
            SidDecor.TestEnd();
            yield return new WaitForSecondsRealtime(1.0f);
            Check(g.data.decor.Any(d => d.item == "dept_gar_bird_bath") && SidHome.Pieces.Any(f => f && f.home == g.ctx && f.item == "dept_gar_bird_bath") && s.Count("dept_gar_bird_bath") == bathsInBag - 1,
                "Done places the piece in your hand where it fits, instead of putting it back in the bag");
            // rearranging: a piece moved and still in hand is set down when you choose another from the tray, and one that
            // can't stay where it is goes back to its place with a note (never silently)
            Check(SidDecor.TestBegin(), "decorating again, to rearrange");
            yield return new WaitForSecondsRealtime(1.0f);
            Check(SidDecor.TestPickAt(bench, new Vector3(2.6f, 0, 4.4f), 90), "picked the bench up and moved it, not set down yet");
            s.Add("dept_gar_round_topiary", 1);
            SidDecor.TestChoose("dept_gar_round_topiary");
            yield return new WaitForSecondsRealtime(0.4f);
            var benchNow = g.data.decor.Find(d => d.uid == bench);
            Check(benchNow != null && Mathf.Abs(benchNow.lx - 2.6f) < 0.05f && Mathf.Abs(benchNow.lz - 4.4f) < 0.05f && SidDecor.HeldItem == "dept_gar_round_topiary",
                "choosing another piece sets the moved bench down where it was taken (" + (benchNow != null ? benchNow.lx.ToString("0.0") + "/" + benchNow.lz.ToString("0.0") : "-") + ")");
            SidDecor.TestPickAt(bench, new Vector3(0.6f, 0, 6.2f), 0);        // (onto the fountain: no room)
            SidDecor.TestEnd();
            yield return new WaitForSecondsRealtime(1.0f);
            benchNow = g.data.decor.Find(d => d.uid == bench);
            Check(benchNow != null && Mathf.Abs(benchNow.lx - 2.6f) < 0.05f && Mathf.Abs(benchNow.lz - 4.4f) < 0.05f, "a move onto the fountain can't stay, so on Done the bench is back where it was set down");
            Check(s.Count("dept_gar_round_topiary") >= 1, "the topiary chosen but never set down is back in the bag");
            Check(g.data.decor.Count >= 6 && g.Planters == 4, "the layout is saved in the garden's record (" + g.data.decor.Count + " pieces, " + g.Planters + " planters)");
            Check(housing.Owned.items.All(i => !SidGardenRules.IsPlanter(i.item) && i.item != "furn_garden_bench"), "...not in the house's furniture");
            yield return Until(() => PlanterOf(g, bed) != null, 3);
            var pBed = PlanterOf(g, bed);
            Check(pBed && pBed.use && pBed.use.Prompt == "Plant · Raised garden bed", "an empty bed says \"" + (pBed && pBed.use ? pBed.use.Prompt : "-") + "\"");
            var pTree = PlanterOf(g, tree);
            Check(pTree && pTree.use.Prompt == "Plant a tree · Fruit tree plot", "an empty tree plot says \"" + (pTree && pTree.use ? pTree.use.Prompt : "-") + "\"");

            // ---- planting
            foreach (var c in SidGardenRules.Crops) s.Add(c.seed, 3);
            Stand(g, new Vector3(-1.9f, 0, 4.0f), -90);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(player.Target == pBed.use, "standing at the bed shows its prompt");
            Game.Interact(pBed.use);
            yield return new WaitForSecondsRealtime(0.8f);
            Check(SidGardenWindow.IsOpen, "E on an empty bed opens the seed picker");
            yield return Shot("22-seed-picker");
            SidWindows.CloseAll(); yield return new WaitForSecondsRealtime(0.4f);
            int lettuce0 = s.Count("seeds_lettuce");
            SidHomeGarden.Act(g, SidGardenRules.Act.Plant, bed, "seeds_lettuce");
            SidHomeGarden.Act(g, SidGardenRules.Act.Plant, bed2, "seeds_tomato");
            SidHomeGarden.Act(g, SidGardenRules.Act.Plant, border, "bulbs_tulip");
            SidHomeGarden.Act(g, SidGardenRules.Act.Plant, tree, "sapling_apple");
            Check(SidGardenRules.Plant(g.data, bed).crop == "seeds_lettuce" && SidGardenRules.Plant(g.data, border).crop == "bulbs_tulip" && SidGardenRules.Plant(g.data, tree).crop == "sapling_apple",
                "planted lettuce in a bed, tomatoes in another, tulips in the border and an apple tree in its plot");
            Check(s.Count("seeds_lettuce") == lettuce0 - 1, "planting uses a seed packet from the bag");
            Check(SidGardenRules.Apply(g.data, SidGardenRules.Act.Plant, tree, "seeds_carrot", out _, out _) != null && SidGardenRules.Apply(g.data, SidGardenRules.Act.Plant, bed, "sapling_pear", out _, out _) != null,
                "a tree plot takes only saplings, and a bed no tree");
            yield return new WaitForSecondsRealtime(0.8f);
            Check(pBed.use.verb == "Water" && pBed.use.label.Contains("thirsty"), "a new seedling asks for water (\"" + pBed.use.Prompt + "\")");
            Game.Interact(pBed.use);
            yield return new WaitForSecondsRealtime(0.3f);
            Check(SidGardenRules.Plant(g.data, bed).watered, "E on the bed watered it");
            foreach (var u in new[] { bed2, border, tree }) SidHomeGarden.Act(g, SidGardenRules.Act.Water, u, "");

            // ---- nights
            Night(1);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(SidGardenRules.Plant(g.data, bed).growth == 1 && SidGardenRules.Plant(g.data, tree).growth == 1, "a night grows every watered plant one step (via the town's own new day)");
            Check(g.data.plants.All(p => !p.watered), "the water dries up overnight");
            Night(1);
            Check(SidGardenRules.Plant(g.data, bed).growth == 1 && SidGardenRules.Plant(g.data, bed).dry == 1, "a thirsty night doesn't grow it");
            for (int n = 0; n < 2; n++) { foreach (var u in new[] { bed, bed2, border, tree }) { SidGardenRules.Plant(g.data, u).weeds = 0; SidHomeGarden.Act(g, SidGardenRules.Act.Water, u, ""); } Night(1); }
            var lettuce = SidGardenRules.Plant(g.data, bed);
            Check(SidGardenRules.Ready(lettuce), "the lettuce is ready after three watered nights (night " + lettuce.growth + ")");
            yield return new WaitForSecondsRealtime(0.8f);
            Check(pBed.use.verb == "Harvest", "the bed says \"" + pBed.use.Prompt + "\"");
            yield return Shot("30-garden-growing", ga.TransformPoint(new Vector3(-6f, 3.0f, 1.2f)), ga.TransformPoint(new Vector3(-2.2f, 0.3f, 5.8f)), 58);
            int leaves = s.Count("lettuce");
            SidHomeGarden.Act(g, SidGardenRules.Act.Harvest, bed, "");
            Check(s.Count("lettuce") == leaves + 3 && SidGardenRules.Plant(g.data, bed).crop == "", "harvesting the lettuce gives 3 and empties the bed");

            // ---- a perennial, weeds, a rose bush to trim, the fruit tree
            var tom = SidGardenRules.Plant(g.data, bed2); tom.growth = 5; tom.weeds = 0; SidHomeGarden.Redraw(g);
            int toms = s.Count("tomato");
            SidHomeGarden.Act(g, SidGardenRules.Act.Harvest, bed2, "");
            Check(s.Count("tomato") == toms + 2 && tom.crop == "seeds_tomato" && tom.growth == 3, "the tomato plant stays after picking and fruits again in 2 nights");
            var tul = SidGardenRules.Plant(g.data, border); tul.weeds = 2; int tg = tul.growth;
            SidHomeGarden.Act(g, SidGardenRules.Act.Water, border, ""); Night(1);
            Check(tul.growth == tg, "a planter taken over by weeds doesn't grow");
            yield return new WaitForSecondsRealtime(0.6f);
            var pBorder = PlanterOf(g, border);
            Check(pBorder && pBorder.use.verb == "Pull weeds", "weeds show in the border and its prompt (\"" + (pBorder ? pBorder.use.Prompt : "-") + "\")");
            SidHomeGarden.Act(g, SidGardenRules.Act.Weed, border, "");
            Check(tul.weeds == 0, "pulling the weeds clears it");
            SidGardenRules.Plant(g.data, bed).weeds = 0;
            SidHomeGarden.Act(g, SidGardenRules.Act.Plant, bed, "bush_rose");
            var rose = SidGardenRules.Plant(g.data, bed); rose.growth = 5; rose.untrimmed = 3; SidHomeGarden.Redraw(g);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(SidGardenRules.NeedsTrim(rose) && pBed.use.verb == "Trim", "an untrimmed rose bush stops flowering and asks for a trim (\"" + pBed.use.Prompt + "\")");
            SidHomeGarden.Act(g, SidGardenRules.Act.Trim, bed, "");
            Check(rose.untrimmed == 0 && SidGardenRules.Ready(rose), "trimmed, it flowers again");
            var apple = SidGardenRules.Plant(g.data, tree); apple.growth = 7; SidHomeGarden.Redraw(g);
            int apples = s.Count("garden_apples");
            SidHomeGarden.Act(g, SidGardenRules.Act.Harvest, tree, "");
            Check(s.Count("garden_apples") == apples + 3 && apple.crop == "sapling_apple", "the apple tree gives 3 apples and stays");
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("31-garden-in-bloom", ga.TransformPoint(new Vector3(5.2f, 3.4f, 1.0f)), ga.TransformPoint(new Vector3(-0.5f, 0.4f, 5.8f)), 60);

            // ---- moving a planted planter keeps its plant; putting one away takes its plant along
            Stand(g, new Vector3(0, 0, 3), 0);
            Check(SidDecor.TestBegin(), "decorating again");
            yield return new WaitForSecondsRealtime(1.0f);
            Check(SidDecor.TestMove(bed2, new Vector3(-3.2f, 0, 5.6f), 90), "moved the tomato bed (" + (SidDecor.LastTestError ?? "ok") + ")");
            SidDecor.TestEnd();
            yield return new WaitForSecondsRealtime(1.0f);
            Check(SidGardenRules.Plant(g.data, bed2)?.crop == "seeds_tomato", "the tomatoes moved with their bed");
            Check(SidDecor.TestBegin(), "decorating again");
            yield return new WaitForSecondsRealtime(1.0f);
            Check(SidDecor.TestStore(border), "put the flower border away");
            SidDecor.TestEnd();
            yield return new WaitForSecondsRealtime(1.0f);
            Check(SidGardenRules.Plant(g.data, border) == null && s.Count("garden_border") >= 1, "the border went back to the bag with its tulips gone");

            // ---- the garden's size: bigger for coins the first time, smaller and bigger again for free; the lot never changes
            var bedLocal = g.data.decor.Find(d => d.uid == bed).LocalPos;
            int coins = s.coins + 50000; s.coins = coins;
            Stand(g, new Vector3(0, 0, 3), 0);
            Check(SidDecor.TestBegin(), "decorate mode, where the garden's size is changed");
            yield return new WaitForSecondsRealtime(1.0f);
            yield return Shot("40-size-buttons");
            SidHomeGarden.ResizeFromDecorate(1);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(SidWindows.HasOpen, "\"Bigger\" for a size never had before asks first");
            yield return Shot("41-grow-garden-confirm");
            var yes = GameObject.Find("Button Grow it")?.GetComponent<UnityEngine.UI.Button>();
            if (yes) yes.onClick.Invoke();
            yield return Until(() => g.data.level == 1, 5);
            yield return new WaitForSecondsRealtime(0.5f);
            Check(g.data.level == 1 && g.data.unlocked == 1 && s.coins == coins - 2500 && SidDecor.Active, "grew to the Cottage garden for 2,500 coins, still decorating");
            SidHomeGarden.ResizeFromDecorate(-1);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(!SidWindows.HasOpen && g.data.level == 0 && s.coins == coins - 2500, "\"Smaller\" back to the Starter garden: free, no question");
            Check(g.space.BuiltLevel == 0 && g.space.Layout.rooms[0].width < 11, "the lawn is the small one again");
            SidHomeGarden.ResizeFromDecorate(1);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(!SidWindows.HasOpen && g.data.level == 1 && s.coins == coins - 2500, "\"Bigger\" back to a size already bought: free, no question");
            // something placed on the extra lawn keeps the garden from shrinking under it
            var edge = SidDecor.TestPlace("dept_gar_bird_bath", new Vector3(6.4f, 0, 11.6f), 0);
            Check(edge != null, "a bird bath out in the Cottage garden's extra lawn (" + (edge ?? SidDecor.LastTestError) + ")");
            SidHomeGarden.ResizeFromDecorate(-1);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(g.data.level == 1, "it can't shrink with a piece standing on the lawn it would give up");
            Check(SidDecor.TestStore(edge), "put that bird bath away");
            SidHomeGarden.ResizeFromDecorate(-1);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(g.data.level == 0, "then it shrinks");
            SidDecor.TestEnd(); yield return new WaitForSecondsRealtime(0.6f);
            for (int k = 1; k <= SidGardenRules.MaxLevel; k++) SidHomeGarden.Act(g, SidGardenRules.Act.Resize, "", k.ToString());
            yield return new WaitForSecondsRealtime(0.8f);
            Check(g.data.level == SidGardenRules.MaxLevel && g.space.BuiltLevel == SidGardenRules.MaxLevel, "grew one size at a time to the " + SidGardenRules.At(g.data.level).name);
            Check(s.coins == coins - (2500 + 5000 + 9000 + 14000), "each size was paid for once (" + (coins - s.coins) + " coins in all)");
            var room = g.space.Layout.rooms[0];
            Check(room.width > 26 && room.height > 20, "the lawn is the Grand garden's (" + room.width.ToString("0.0") + " × " + room.height.ToString("0.0") + " m)");
            for (int k = SidGardenRules.MaxLevel - 1; k >= 0; k--) SidHomeGarden.Act(g, SidGardenRules.Act.Resize, "", k.ToString());
            for (int k = 1; k <= SidGardenRules.MaxLevel; k++) SidHomeGarden.Act(g, SidGardenRules.Act.Resize, "", k.ToString());
            Check(g.data.level == SidGardenRules.MaxLevel && g.data.unlocked == SidGardenRules.MaxLevel && s.coins == coins - 30500, "all the way down and up again: free");
            Check(g.data.decor.Find(d => d.uid == bed).LocalPos == bedLocal && SidGardenRules.Plant(g.data, bed).crop == "bush_rose", "everything placed stays exactly where it was");
            Check(lot.center == lotCentre && lot.size == lotSize && lot.yaw == lotYaw, "the residential lot is exactly the same size and place");
            SidHomeGarden.Act(g, SidGardenRules.Act.Resize, "", (SidGardenRules.MaxLevel + 1).ToString());
            Check(g.data.level == SidGardenRules.MaxLevel, "no growing past the largest garden");
            yield return Shot("42-grand-garden", ga.TransformPoint(new Vector3(0, 14f, 26f)), ga.TransformPoint(new Vector3(0, 0, 8f)), 60);
            s.minutes = 21 * 60 + 30;
            yield return new WaitForSecondsRealtime(1.5f);
            Check(g.space.lamp && g.space.lamp.enabled, "the garden lamp comes on in the evening");
            yield return Shot("43-garden-evening", ga.TransformPoint(new Vector3(3f, 3f, 7f)), ga.TransformPoint(new Vector3(0, 1, 0)), 60);

            // ---- lanterns light the garden at night; a lantern standing on a table rides with it, and the host's check of
            //      a decorating (CheckChanged) agrees with decorate mode about it (it used to say the table "bumps into" it)
            s.Add("dept_gar_rattan_side_table", 1); s.Add("dept_gar_candle_lantern", 4); s.Add("furn_lantern", 2);
            string table = null;
            for (float z = 10; z < 19 && table == null; z += 0.75f) for (float x = -9; x < 9 && table == null; x += 0.75f) table = SidDecor.TestPlace("dept_gar_rattan_side_table", new Vector3(x, 0, z), 0);
            var tf = table != null ? SidDecor.Find(table) : null;
            string onTable = tf ? SidDecor.TestPlace("dept_gar_candle_lantern", new Vector3(tf.lpos.x, 0, tf.lpos.z), 0, "surface") : null;
            var lf = onTable != null ? SidDecor.Find(onTable) : null;
            Check(lf && lf.mount == "surface" && SidDecorPlacement.IsOn(lf, tf), "a candle lantern set on a rattan side table (" + (lf ? lf.mount : SidDecor.LastTestError) + ")");
            var noRider = tf ? SidDecorPlacement.Check(g.ctx, tf.Item, tf.bounds, new SidPose { pos = tf.lpos, yaw = tf.lyaw, mount = "floor", wall = -1 }, tf, null) : null;
            Note("the table checked without what stands on it (the old host check): " + (noRider ?? "fits"));
            Check(SidHouseSecurity.CheckChanged(g.ctx, new System.Collections.Generic.List<SidPlaced>(), g.data.decor, out var badPiece) == null,
                "the host's check of the whole garden keeps the table with its lantern (" + (badPiece != null ? badPiece.item : "-") + ")");
            int lanterns = 0;
            foreach (var spot in new[] { new Vector3(-8, 0, 4), new Vector3(8, 0, 4), new Vector3(-8, 0, 17), new Vector3(8, 0, 17), new Vector3(0, 0, 18.5f) })
                for (int t = 0; t < 6; t++)
                    if (SidDecor.TestPlace(t % 2 == 0 ? "dept_gar_candle_lantern" : "furn_lantern", spot + new Vector3((t % 3) * 0.7f, 0, (t / 3) * 0.7f), 0) != null) { lanterns++; break; }
            yield return new WaitForSecondsRealtime(3.5f);      // (attached by the garden's tick, then eased in)
            var lit = SidGardenLight.All.Where(l => l && l.source && l.GetComponent<SidFurniture>()?.home == g.ctx).ToList();
            Check(lit.Count >= lanterns + 1 && lit.All(l => l.source.enabled && l.source.intensity > 1.2f),
                "every lantern in the garden gives light at night (" + lit.Count + " lights, " + lit.Count(l => l.source.enabled) + " on)");
            Check(lit.Any(l => l.source.renderMode == LightRenderMode.ForcePixel), "the lanterns nearest the camera are drawn per pixel");
            Check(g.space.moon && g.space.moon.enabled && g.space.moon.intensity > 0.3f, "a soft moonlight over the whole lawn");
            yield return Shot("44-garden-night-lanterns", ga.TransformPoint(new Vector3(0, 13f, -3f)), ga.TransformPoint(new Vector3(0, 0, 10f)), 62);
            yield return Shot("45-garden-night-table", ga.TransformPoint(new Vector3(tf ? tf.lpos.x + 2.5f : 0, 1.8f, tf ? tf.lpos.z - 3f : 8)), ga.TransformPoint(tf ? tf.lpos + Vector3.up * 0.5f : new Vector3(0, 0.5f, 10)), 55);
            s.minutes = 11 * 60;
            yield return new WaitForSecondsRealtime(0.8f);

            // ---- back in through the garden's door; planters stay out of the house
            Stand(g, new Vector3(0, 0, 1.35f), 180);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(player.Target == g.space.door, "the garden's door says \"" + (player.Target ? player.Target.Prompt : "nothing") + "\"");
            Game.Interact(g.space.door);
            yield return Until(() => housing.InsideHouse && Playing, 8);
            Check(housing.InsideHouse && Vector3.Distance(player.transform.position, g.backArrive.position) < 1.5f, "back in the house, just inside the back door");
            Check(SidWeather.I && SidWeather.I.InRoom, "the house's own indoor light again");
            Check(SidDecor.TestBegin(), "decorating indoors");
            yield return new WaitForSecondsRealtime(1.0f);
            Check(SidDecor.TestPlace("garden_bed", housing.HouseContext.ToLocal(player.transform.position) + new Vector3(0, 0, 1.2f), 0) == null && SidDecor.LastTestError == "That goes in the garden",
                "planters are refused indoors (\"" + SidDecor.LastTestError + "\")");
            Check(!SidDecor.Describe().Contains("tab=garden"), "the Planters tab is not offered indoors");
            SidDecor.TestEnd(); yield return new WaitForSecondsRealtime(0.6f);

            // ---- saved, and back after a reload
            string before = Snapshot(g.data);
            Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1.5f);
            Game.Continue(); yield return Until(() => Playing, 40); yield return new WaitForSecondsRealtime(2);
            var g2 = SidHomeGarden.Own;
            Check(g2 != null && Snapshot(g2.data) == before, "after a reload the garden is the same: its size, every piece and planter, and what grows in them");
            Note("before: " + before);
            if (g2 != null) Note("after:  " + Snapshot(g2.data));
            Check(g2 != null && g2.space && g2.space.BuiltLevel == SidGardenRules.MaxLevel, "the garden is rebuilt from the saved record");
            Check(g2 != null && SidHome.Pieces.Count(f => f && f.home == g2.ctx) == g2.data.decor.Count, "every piece is back in the garden");
            yield return new WaitForSecondsRealtime(1.0f);
            Check(g2 != null && SidHome.Pieces.Where(f => f && f.home == g2.ctx && SidGardenRules.IsPlanter(f.item)).All(f => f.GetComponent<SidGardenPlanter>() && f.GetComponent<SidGardenPlanter>().use),
                "every planter has its plants and its prompt again");
            Note("gardens: " + SidHomeGarden.Describe().Trim());
            Finish();
        }
    }
}
