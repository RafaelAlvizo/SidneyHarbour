using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in home garden check (-sidneyGardenAudit dir, with -sidneySaveDir) in the real game: a new life builds a
    /// house; the house has one garden record, a garden door inside and a small garden in its yard that stays inside the lot
    /// (also measured on every NPC house lot in town); the door leads into the full garden (outdoor light, a room only you
    /// load); planting, watering, nights, thirst, weeds, a rose to trim, a fruit tree, harvesting, hedges, decorating with
    /// garden pieces only, expanding to the largest garden (the lot, the yard and the plants' places unchanged), the rain
    /// barrel, the windows; both views redraw from the one record; everything survives a save and reload; the way back in.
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
            var cam = SidCamera.I.cam;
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
            => g.level + ";" + string.Join(",", g.plants.Where(p => SidGardenRules.Get(p.crop) != null).Select(p => p.spot + ":" + p.crop + ":" + p.growth))
               + ";" + string.Join(",", g.decor.Select(d => d.item + "@" + d.lx.ToString("0.00") + "/" + d.lz.ToString("0.00")));

        /// <summary>Every yard piece stands inside its lot, off the house, and on no other lot or road.</summary>
        void YardInside(SidGardenYard y, string who)
        {
            var housing = SidHousing.I;
            var site = y.site; var t = y.type;
            float front = site.FrontZ(t);
            var body = Rect.MinMaxRect(t.bodyMin.x - t.BodyCentreX - 0.05f, t.bodyMin.z + front - 0.05f, t.bodyMax.x - t.BodyCentreX + 0.05f, t.bodyMax.z + front + 0.05f);
            int outside = 0, onHouse = 0, onOther = 0;
            foreach (var c in y.corners)
            {
                if (!site.Contains(c, 0.01f)) outside++;
                var l = site.Local(c);
                if (body.Contains(l)) onHouse++;
                foreach (var q in housing.plots) if (q != y.plot && q.id != y.plot.partner && q.Contains(c, -0.02f)) { onOther++; break; }
            }
            Check(y.corners.Count > 0 && outside == 0, who + ": every yard garden piece is inside the lot (" + y.corners.Count + " corners, " + outside + " outside)");
            Check(onHouse == 0, who + ": nothing of the yard garden stands on the house (" + onHouse + ")");
            Check(onOther == 0, who + ": nothing of the yard garden reaches a neighbouring lot (" + onOther + ")");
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
            Check(SidGame.Handlers.ContainsKey(SidKind.HomeGarden), "the gardening interaction handler is registered");
            Check(SidGardenArt.I && SidGardenArt.I.hedge && SidGardenArt.I.trees.Length > 0 && SidGardenArt.I.grass, "the garden art (the town's hedge, trees and lawn) is in the build");

            // ---- a house of your own, and its one garden
            var housing = SidHousing.I;
            yield return Until(() => !housing.Building, 20);
            var me = player.transform.position;
            var lot = housing.PlotIds.Where(housing.IsFree).Select(housing.Plot).Where(p => p.types.Count > 0)
                .OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).FirstOrDefault();
            Check(lot != null && housing.TestClaim(lot.id, ""), "claimed a house (" + lot?.id + ")");
            yield return Until(() => !housing.Building && housing.Mine != null, 30);
            yield return new WaitForSecondsRealtime(1.5f);
            var g = SidHomeGarden.Own;
            Check(g != null && g.data != null && g.data == housing.Owned.garden, "the house has one garden, and it is the house's saved record");
            if (g == null) { Finish(); yield break; }
            Check(SidHomeGarden.All.Count() == 1, "one garden in this solo town (" + SidHomeGarden.All.Count() + ")");
            Check(g.data.level == 0 && SidGardenRules.BedCount(0) == 6 && SidGardenRules.TreeCount(0) == 1 && g.data.plants.Count == 7, "a starter garden: 6 beds and a tree spot (" + g.data.plants.Count + " spots)");
            var lotCentre = lot.center; var lotSize = lot.size; float lotYaw = lot.yaw;
            Note("garden: " + SidHomeGarden.Describe().Trim());

            // ---- the yard garden in town: inside the lot
            var y = g.yard;
            Check(y && y.hasRoom, "the house's yard has a small garden (" + (y ? y.width.ToString("0.0") + " × " + y.depth.ToString("0.0") + " m" : "none") + ")");
            if (y && y.hasRoom)
            {
                YardInside(y, "your lot");
                Check(y.width * y.depth < SidGardenRules.At(0).w * SidGardenRules.At(0).d, "the yard garden is smaller than the full garden (" + (y.width * y.depth).ToString("0") + " m² vs " + (SidGardenRules.At(0).w * SidGardenRules.At(0).d) + " m²)");
                var yp = y.transform.position; var yf = y.transform.forward;
                yield return Shot("01-yard-empty", yp - yf * (y.depth / 2 + 4.5f) + Vector3.up * 4.2f, yp);
            }
            // every other lot in town, measured for each house a player can build there (seeing through the house standing
            // there now): a yard garden always stays inside the lot, and how often there is lawn for one
            int probed = 0, fits = 0, escaped = 0;
            var noRoom = new Dictionary<string, int>(); var byType = new Dictionary<string, int>();
            foreach (var p in housing.plots)
            {
                if (p == lot || p.types.Count == 0) continue;
                var root = housing.StandingRoot(p.id); var through = root ? root.transform : p.existingHouse ? p.existingHouse.transform : null;
                foreach (var tid in p.types)
                {
                    var t = housing.Type(tid); if (t == null || !p.Takes(t)) continue;
                    probed++; byType[tid] = byType.TryGetValue(tid, out var n0) ? n0 + 1 : 1;
                    if (!SidGardenYard.Find(null, p, p.Site(t), t, through, out var r, out _)) { noRoom[tid] = noRoom.TryGetValue(tid, out var n) ? n + 1 : 1; continue; }
                    fits++;
                    var site = p.Site(t);
                    if (r.xMin < -site.size.x / 2 - 0.01f || r.xMax > site.size.x / 2 + 0.01f || r.yMin < -site.size.y / 2 - 0.01f || r.yMax > site.size.y / 2 + 0.01f) escaped++;
                }
            }
            Check(probed > 100 && escaped == 0, "on " + probed + " lot and house combinations the yard garden stays inside the lot every time (" + escaped + " would not)");
            Note("lot and house combinations without lawn for a yard garden: " + string.Join(", ", noRoom.Select(kv => kv.Key + " " + kv.Value + "/" + byType[kv.Key])));
            Check(fits >= probed * 0.8f, "most lots have lawn for a yard garden, whatever house is built (" + fits + " of " + probed + ")");
            // the NPC placeholder designs (never a player's house) for comparison
            int npc = 0, npcFits = 0;
            foreach (var p in housing.plots)
            {
                var t = housing.NpcStanding(p.id); var root = housing.StandingRoot(p.id);
                if (t == null || !root) continue;
                npc++; if (SidGardenYard.Find(root.transform, p, p.Site(t), t, out _, out _)) npcFits++;
            }
            Note("NPC placeholder designs (not player houses) with room: " + npcFits + " of " + npc);

            // ---- the garden door in the house
            Check(housing.TestEnter(), "walked in through the front door");
            yield return Until(() => housing.InsideHouse && Playing, 8);
            yield return new WaitForSecondsRealtime(1);
            Check(g.door != null && g.door.use && g.door.use.target == g.space.arrive, "the house has a garden door that leads to its garden");
            if (g.door == null) { Finish(); yield break; }
            var hctx = housing.HouseContext;
            Check(hctx.layout.keepClear.Contains(g.door.keep) && hctx.extraFixed.Contains(g.door.fixedDecor), "the garden door's wall and the floor in front of it are kept clear for decorating");
            var board = SidChoreBoardSpot.BoardOf(hctx);
            if (board) Check(Vector3.Distance(board.transform.position, g.door.use.transform.position) > 1.0f, "the chore board hangs clear of the garden door");
            var dpos = g.door.go.transform.position; var dfw = -g.door.go.transform.forward;
            yield return Shot("02-garden-door", dpos + dfw * 3.2f + Vector3.up * 1.6f + g.door.go.transform.right * 0.8f, dpos + Vector3.up * 1.1f);
            player.Teleport(g.door.arrive.position, Quaternion.LookRotation(-dfw).eulerAngles.y, SidRoom.Current);
            player.InInterior = true;
            yield return new WaitForSecondsRealtime(0.8f);
            Check(player.Target == g.door.use, "standing at it shows \"" + (player.Target ? player.Target.Prompt : "nothing") + "\"");
            Game.Interact(g.door.use);
            yield return Until(() => SidHomeGarden.InGarden && Playing, 8);
            yield return new WaitForSecondsRealtime(1.2f);

            // ---- in the full garden
            Check(SidHomeGarden.InGarden && SidRoom.Current == g.Room && SidHomeGarden.Current == g, "through the door into the full garden (a room of its own)");
            Check(SidHomes.Current == g.ctx, "the garden is the home you're standing in (for decorating and permissions)");
            Check(player.InInterior && !player.Indoors, "you walk and run in it as outdoors");
            Check(SidWeather.I && !SidWeather.I.InRoom && world.sun && world.sun.intensity > 0.3f, "the town's sun shines in the garden (sun " + (world.sun ? world.sun.intensity.ToString("0.00") : "-") + ")");
            Check(g.Room.transform.position.y > 1000, "the garden is a space of its own, far above the town (y " + g.Room.transform.position.y.ToString("0") + ")");
            Check(g.space.Layout.rooms.Count == 1 && g.space.Layout.size.x > (y ? y.width : 0), "the full garden is bigger than the yard view (" + g.space.Layout.size + ")");
            var ga = g.space.frame; var gf = ga.forward; var gr = ga.right;
            yield return Shot("10-garden-starter", ga.TransformPoint(new Vector3(0, 7.0f, 9.2f)), ga.TransformPoint(new Vector3(0, 0, 3.0f)), 62);
            yield return Shot("11-garden-from-the-door", ga.TransformPoint(new Vector3(2.5f, 1.7f, 0.9f)), ga.TransformPoint(new Vector3(-1.5f, 0.4f, 7f)), 60);

            // ---- the garden plan and the seed picker
            player.Teleport(g.space.sign.transform.position - gf * 0.2f - Vector3.up * 0.95f, ga.eulerAngles.y + 180, g.Room);
            player.InInterior = true;
            yield return new WaitForSecondsRealtime(0.6f);
            Game.Interact(g.space.sign);
            yield return new WaitForSecondsRealtime(0.8f);
            Check(SidGardenWindow.IsOpen, "the garden plan sign opens the garden plan");
            yield return Shot("12-garden-plan");
            SidWindows.CloseAll(); yield return new WaitForSecondsRealtime(0.4f);
            foreach (var c in SidGardenRules.Crops) s.Add(c.seed, 3);
            var bed0 = g.space.SpotUse(0);
            Check(bed0 && bed0.verb == "Plant" && bed0.label == "Empty bed", "an empty bed says \"" + (bed0 ? bed0.Prompt : "-") + "\"");
            Game.Interact(bed0);
            yield return new WaitForSecondsRealtime(0.8f);
            Check(SidGardenWindow.IsOpen, "E on an empty bed opens the seed picker");
            yield return Shot("13-seed-picker");
            SidWindows.CloseAll(); yield return new WaitForSecondsRealtime(0.4f);

            // ---- planting
            var plan = new (int spot, string seed)[] { (0, "seeds_lettuce"), (1, "seeds_carrot"), (2, "seeds_tomato"), (10, "bulbs_tulip"), (11, "seeds_sunflower"), (12, "seeds_strawberry"), (100, "sapling_apple") };
            int lettuce0 = s.Count("seeds_lettuce");
            foreach (var pl in plan) SidHomeGarden.Act(g, SidGardenRules.Act.Plant, pl.spot, pl.seed);
            Check(plan.All(pl => SidGardenRules.Plant(g.data, pl.spot).crop == pl.seed), "planted lettuce, carrots, tomatoes, tulips, sunflowers, strawberries and an apple tree");
            Check(s.Count("seeds_lettuce") == lettuce0 - 1, "planting uses a seed packet from the bag");
            SidHomeGarden.Act(g, SidGardenRules.Act.Plant, 101, "sapling_pear");
            Check(SidGardenRules.Plant(g.data, 101) == null, "a spot the starter garden hasn't unlocked can't be planted");
            Check(SidGardenRules.Apply(g.data, SidGardenRules.Act.Plant, 0, "sapling_pear", out _, out _) != null, "a tree can't go in a bed");
            yield return new WaitForSecondsRealtime(0.8f);
            Check(bed0.verb == "Water" && bed0.label.Contains("thirsty"), "a new seedling asks for water (\"" + bed0.Prompt + "\")");
            // E on the bed waters it
            player.Teleport(bed0.transform.position - gr * 1.0f - Vector3.up * 0.45f, ga.eulerAngles.y + 90, g.Room); player.InInterior = true;
            yield return new WaitForSecondsRealtime(0.6f);
            Game.Interact(bed0);
            yield return new WaitForSecondsRealtime(0.3f);
            Check(SidGardenRules.Plant(g.data, 0).watered, "E on the bed watered it");
            foreach (var pl in plan) if (pl.spot != 1) SidHomeGarden.Act(g, SidGardenRules.Act.Water, pl.spot, "");
            Check(!SidGardenRules.Plant(g.data, 1).watered, "the carrots are left thirsty on purpose");

            // ---- nights
            Night(1);
            yield return new WaitForSecondsRealtime(0.6f);
            Check(SidGardenRules.Plant(g.data, 0).growth == 1 && SidGardenRules.Plant(g.data, 2).growth == 1, "a night in bed grows every watered plant one step (via the town's own new day)");
            Check(SidGardenRules.Plant(g.data, 1).growth == 0 && SidGardenRules.Plant(g.data, 1).dry == 1, "the thirsty carrots didn't grow");
            Check(g.data.plants.All(p => !p.watered), "the water dries up overnight");
            for (int n = 0; n < 2; n++) { foreach (var pl in plan) { var q = SidGardenRules.Plant(g.data, pl.spot); q.weeds = 0; SidHomeGarden.Act(g, SidGardenRules.Act.Water, pl.spot, ""); } Night(1); }
            var lettuce = SidGardenRules.Plant(g.data, 0);
            Check(SidGardenRules.Ready(lettuce), "the lettuce is ready after three watered nights (night " + lettuce.growth + ")");
            yield return new WaitForSecondsRealtime(0.8f);
            Check(bed0.verb == "Harvest", "the bed says \"" + bed0.Prompt + "\"");
            yield return Shot("20-garden-growing", ga.TransformPoint(new Vector3(-4.5f, 3.2f, 0.8f)), ga.TransformPoint(new Vector3(-2.7f, 0.3f, 4.6f)), 55);
            int leaves = s.Count("lettuce");
            SidHomeGarden.Act(g, SidGardenRules.Act.Harvest, 0, "");
            Check(s.Count("lettuce") == leaves + 3 && SidGardenRules.Plant(g.data, 0).crop == "", "harvesting the lettuce gives 3 and frees the bed");
            Check(g.data.harvested == 1, "the garden counts what it gave");

            // ---- a perennial: tomatoes keep coming
            var tom = SidGardenRules.Plant(g.data, 2); tom.growth = 5; tom.weeds = 0;
            SidHomeGarden.Redraw(g);
            int toms = s.Count("tomato");
            SidHomeGarden.Act(g, SidGardenRules.Act.Harvest, 2, "");
            Check(s.Count("tomato") == toms + 2 && tom.crop == "seeds_tomato" && tom.growth == 3, "the tomato plant stays after picking and fruits again in 2 nights");

            // ---- weeds
            var tul = SidGardenRules.Plant(g.data, 10); tul.weeds = 2; int tg = tul.growth;
            SidHomeGarden.Act(g, SidGardenRules.Act.Water, 10, "");
            Night(1);
            Check(tul.growth == tg, "a bed taken over by weeds doesn't grow");
            SidHomeGarden.Redraw(g); yield return new WaitForSecondsRealtime(0.3f);
            var bed10 = g.space.SpotUse(10);
            Check(bed10.verb == "Pull weeds", "weeds show on the bed and in its prompt (\"" + bed10.Prompt + "\")");
            SidHomeGarden.Act(g, SidGardenRules.Act.Weed, 10, "");
            Check(tul.weeds == 0, "pulling the weeds clears the bed");
            SidGardenRules.Plant(g.data, 0).weeds = 0;

            // ---- a rose bush to trim, the hedges
            SidHomeGarden.Act(g, SidGardenRules.Act.Plant, 0, "bush_rose");
            var rose = SidGardenRules.Plant(g.data, 0); rose.growth = 5; rose.untrimmed = 3;
            SidHomeGarden.Redraw(g); yield return new WaitForSecondsRealtime(0.3f);
            Check(SidGardenRules.NeedsTrim(rose) && bed0.verb == "Trim", "an untrimmed rose bush stops flowering and asks for a trim (\"" + bed0.Prompt + "\")");
            SidHomeGarden.Act(g, SidGardenRules.Act.Trim, 0, "");
            Check(rose.untrimmed == 0 && SidGardenRules.Ready(rose), "trimmed, it flowers again");
            g.data.hedge = 5; SidHomeGarden.Redraw(g);
            Check(SidGardenRules.HedgesOvergrown(g.data), "the hedges grow shaggy when nobody trims them");
            yield return Shot("21-shaggy-hedges", ga.TransformPoint(new Vector3(0, 3.0f, 2.0f)), ga.TransformPoint(new Vector3(0, 1.4f, 9.6f)), 60);
            if (y && y.hasRoom)
            {
                var yp = y.transform.position; var yf = y.transform.forward;
                yield return Shot("22-yard-reflects-the-garden", yp - yf * (y.depth / 2 + 2.6f) + Vector3.up * 2.6f, yp);
                Check(y.shownBeds > 0, "the yard view outside shows the garden's beds (" + y.shownBeds + ")");
            }
            SidHomeGarden.Act(g, SidGardenRules.Act.TrimHedges, 0, "");
            Check(g.data.hedge == 0, "trimming the hedges from the garden plan");

            // ---- the fruit tree
            var apple = SidGardenRules.Plant(g.data, 100); apple.growth = 7; SidHomeGarden.Redraw(g);
            int apples = s.Count("garden_apples");
            SidHomeGarden.Act(g, SidGardenRules.Act.Harvest, 100, "");
            Check(s.Count("garden_apples") == apples + 3 && apple.crop == "sapling_apple", "the apple tree gives 3 apples and stays");

            // ---- decorating: garden pieces only
            yield return new WaitForSecondsRealtime(0.5f);
            Check(SidDecor.TestBegin(), "decorate mode opens in the garden");
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("30-decorating-the-garden");
            var bench = SidDecor.TestPlace("furn_garden_bench", new Vector3(3.6f, 0, 3.1f), 180);
            Check(bench != null, "a garden bench goes on the lawn (" + (bench ?? SidDecor.LastTestError) + ")");
            var fountain = SidDecor.TestPlace("dept_gar_three_tier_fountain", new Vector3(3.9f, 0, 5.0f), 0);
            Note("the three-tier fountain: " + (fountain ?? SidDecor.LastTestError));
            var sofa = SidDecor.TestPlace("furn_sofa", new Vector3(-3, 0, 1.5f), 0);
            Check(sofa == null, "a sofa is refused in the garden (\"" + SidDecor.LastTestError + "\")");
            var onBed = SidDecor.TestPlace("furn_birdbath", new Vector3(-1.75f, 0, 3.4f), 0);
            Check(onBed == null, "nothing goes on a bed (\"" + SidDecor.LastTestError + "\")");
            SidDecor.TestEnd();
            yield return new WaitForSecondsRealtime(1.0f);
            Check(g.data.decor.Count >= 1 && g.data.decor.Exists(d => d.item == "furn_garden_bench"), "the bench is saved in the garden's record (" + g.data.decor.Count + " pieces)");
            Check(housing.Owned.items.All(i => i.item != "furn_garden_bench"), "...not in the house's furniture");
            SidHomeGarden.Redraw(g);
            if (y && y.hasRoom) Check(y.shownDecor >= 1 || y.depth < 3.0f, "the yard shows the garden's ornaments too (" + y.shownDecor + ")");
            yield return Shot("31-garden-decorated", ga.TransformPoint(new Vector3(6.5f, 4.5f, 0.5f)), ga.TransformPoint(new Vector3(1.5f, 0.3f, 5f)), 60);

            // ---- expanding: the garden grows, the lot doesn't
            var yardPos = y ? y.transform.position : Vector3.zero; var yardRect = y ? y.rect : default;
            var bedPos = g.space.SpotUse(0).transform.position;
            var benchPos = g.data.decor.Find(d => d.item == "furn_garden_bench")?.LocalPos ?? Vector3.zero;
            int coins = s.coins + 5000; s.coins = coins;
            for (int k = 0; k < SidGardenRules.MaxLevel; k++) SidHomeGarden.Act(g, SidGardenRules.Act.Expand, 0, "");
            yield return new WaitForSecondsRealtime(0.8f);
            Check(g.data.level == SidGardenRules.MaxLevel && g.space.BuiltLevel == SidGardenRules.MaxLevel, "expanded four times to the " + SidGardenRules.At(g.data.level).name);
            Check(s.coins == coins - (250 + 500 + 900 + 1400), "each expansion is paid in coins (" + (coins - s.coins) + ")");
            Check(g.data.plants.Count == SidGardenRules.Spots(SidGardenRules.MaxLevel).Count && SidGardenRules.BedCount(SidGardenRules.MaxLevel) == 42, "the Grand garden has " + SidGardenRules.BedCount(4) + " beds and " + SidGardenRules.TreeCount(4) + " tree spots");
            Check((g.space.SpotUse(0).transform.position - bedPos).sqrMagnitude < 1e-4f && SidGardenRules.Plant(g.data, 0).crop == "bush_rose", "plants stay exactly where they were planted");
            Check((g.data.decor.Find(d => d.item == "furn_garden_bench")?.LocalPos ?? Vector3.one * 99) == benchPos, "ornaments stay where they were placed");
            Check(lot.center == lotCentre && lot.size == lotSize && lot.yaw == lotYaw, "the residential lot is exactly the same size and place");
            if (y) Check(y.transform.position == yardPos && y.rect == yardRect, "the yard garden outside keeps its size and place");
            if (y && y.hasRoom) YardInside(y, "after expanding");
            foreach (var pl in plan) { var q = SidGardenRules.Plant(g.data, pl.spot); if (q != null) q.watered = false; }
            SidHomeGarden.Act(g, SidGardenRules.Act.WaterAll, 0, "");
            Check(g.data.plants.Where(p => SidGardenRules.Get(p.crop) != null).All(p => p.watered), "the rain barrel waters every plant at once");
            SidHomeGarden.Act(g, SidGardenRules.Act.Expand, 0, "");
            Check(g.data.level == SidGardenRules.MaxLevel, "no expanding past the largest garden");
            yield return Shot("40-grand-garden", ga.TransformPoint(new Vector3(0, 16f, 31f)), ga.TransformPoint(new Vector3(0, 0, 9f)), 60);
            yield return Shot("41-grand-garden-side", ga.TransformPoint(new Vector3(-13f, 6f, 1f)), ga.TransformPoint(new Vector3(0, 0, 10f)), 60);
            // in the evening
            s.minutes = 21 * 60 + 30; world.clockRunning = false;
            yield return new WaitForSecondsRealtime(1.5f);
            Check(g.space.lamp && g.space.lamp.enabled, "the garden lamp comes on in the evening");
            yield return Shot("42-garden-evening", ga.TransformPoint(new Vector3(3f, 3f, 6f)), ga.TransformPoint(new Vector3(0, 1, 0)), 60);
            s.minutes = 11 * 60;
            yield return new WaitForSecondsRealtime(0.8f);

            // ---- the way back in
            player.Teleport(g.space.arrive.position, ga.eulerAngles.y + 180, g.Room); player.InInterior = true;
            yield return new WaitForSecondsRealtime(0.6f);
            Check(player.Target == g.space.door, "the garden's door says \"" + (player.Target ? player.Target.Prompt : "nothing") + "\"");
            Game.Interact(g.space.door);
            yield return Until(() => housing.InsideHouse && Playing, 8);
            Check(housing.InsideHouse && Vector3.Distance(player.transform.position, g.door.arrive.position) < 1.5f, "back in the house, just inside the garden door");
            Check(SidWeather.I && SidWeather.I.InRoom, "the house's own indoor light again");

            // ---- saved, and back after a reload
            string before = Snapshot(g.data);
            Game.SaveNow(false); Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1.5f);
            Game.Continue(); yield return Until(() => Playing, 40); yield return new WaitForSecondsRealtime(2);
            var g2 = SidHomeGarden.Own;
            Check(g2 != null && Snapshot(g2.data) == before, "after a reload the garden is the same: level, plants and growth, ornaments");
            Note("before: " + before);
            if (g2 != null) Note("after:  " + Snapshot(g2.data));
            Check(g2 != null && g2.space && g2.space.BuiltLevel == SidGardenRules.MaxLevel && g2.yard && g2.yard.hasRoom, "both views are rebuilt from the saved record");
            Check(g2 != null && SidHome.Pieces.Count(f => f && f.home == g2.ctx) == g2.data.decor.Count, "the garden's ornaments are back in the garden");
            if (g2 != null && g2.yard && g2.yard.hasRoom)
            {
                var yp = g2.yard.transform.position; var yf = g2.yard.transform.forward;
                yield return Shot("50-yard-after-reload", yp - yf * (g2.yard.depth / 2 + 2.6f) + Vector3.up * 2.6f, yp);
            }
            Note("gardens: " + SidHomeGarden.Describe().Trim());
            Finish();
        }
    }
}
