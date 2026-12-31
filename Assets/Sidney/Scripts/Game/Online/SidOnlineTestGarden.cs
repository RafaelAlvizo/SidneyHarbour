using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The home garden routines of the online test (Tools/test_online_on_d.ps1 -Scenario garden).  gardenhost builds
    /// House 2 (Private at first), goes out through its back door into its empty garden, lays out two raised beds by decorating
    /// (the host checks and keeps them) and plants lettuce in one through the host's own rules.  On the visitor's screen the
    /// host's garden is not loaded and nothing of it shows in town; a gardening request from the street is refused and the
    /// closed door keeps it out.  The host then opens the house (visitors may decorate and do chores, not pick).  The visitor
    /// walks in, out through the back door, sees the same beds and lettuce, plants tulips in the other bed, waters, is refused
    /// picking and growing the garden, and places a bench: on the host's screen the tulips and the bench arrive in the host's
    /// own garden record.  A night on the host grows the garden on both screens.</summary>
    public partial class SidOnlineTest
    {
        string gardenId;

        IEnumerator GardenHostRoutine()
        {
            var hs = SidHousing.I;
            yield return Until(() => hs.Online, 20); Check(waited, "housing follows the online town");
            var h2 = hs.Type("house2"); var me = SidPlayer.I.transform.position;
            var lot = hs.PlotIds.Where(hs.IsFree).Select(hs.Plot).Where(p => h2 != null && hs.TypesFor(p).Contains(h2) && p.Takes(h2))
                .OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).FirstOrDefault();
            SidSave.State.coins += 15000 + (h2 != null ? h2.Cost : 0);
            Check(lot != null && hs.TestClaim(lot.id, "house2"), "asked the host for " + lot?.id + " (House 2)");
            yield return Until(() => SidHouseSecurity.Own != null && !hs.Building && SidHomeGarden.Own != null, 30); Check(waited, "our House 2 and its garden stand on " + lot?.id);
            var g = SidHomeGarden.Own;
            if (g == null) yield break;
            yield return Until(() => g.SharedId == SidHouseSecurity.Own.Id, 10);
            Check(g.SharedId == SidHouseSecurity.Own?.Id, "our garden is shared with the town as part of our house (" + g.SharedId + ")");
            gardenId = SidHouseSecurity.Own.Id;
            // closed to visitors first
            yield return GardenPolicy(SidHouseAccess.Private, false, false, false);
            // out through our back door, and lay out two beds
            yield return GardenWalkIn(g, true);
            Check(SidHomeGarden.InGarden && SidHomeGarden.Current == g && g.data.decor.Count == 0, "out through our back door into our empty garden");
            SidGame.I.PlaceAt(new SidSpawn { pos = g.space.frame.TransformPoint(new Vector3(0, 0.05f, 3)), yaw = g.space.frame.eulerAngles.y, room = g.Room, interior = true });
            yield return new WaitForSecondsRealtime(0.5f);
            SidDecor.TestBegin();
            yield return Until(() => SidDecor.Active, 12);
            var bedA = SidDecor.TestPlace("garden_bed", new Vector3(-3.2f, 0, 4.0f), 0);
            var bedB = SidDecor.TestPlace("garden_bed", new Vector3(-3.2f, 0, 6.0f), 0);
            Check(bedA != null && bedB != null, "placed two raised beds (" + (SidDecor.LastTestError ?? "ok") + ")");
            SidDecor.TestEnd();
            yield return Until(() => !SidHouseSecurity.Busy && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            yield return Until(() => SidHouseSecurity.Own.house.garden.decor.Count(d => d.item == "garden_bed") == 2, 10);
            Check(waited, "the host keeps both beds in our house's garden record");
            File.WriteAllText(Path.Combine(dir, "garden-beds.txt"), bedA + "\n" + bedB);
            SidSave.State.Add("seeds_lettuce", 2);
            yield return Until(() => SidGardenRules.Plant(g.data, bedA) != null, 5);
            bool done = false; SidHomeGarden.Act(g, SidGardenRules.Act.Plant, bedA, "seeds_lettuce", () => done = true);
            yield return Until(() => done, 10);
            Check(SidGardenRules.Plant(SidHouseSecurity.Own.house.garden, bedA)?.crop == "seeds_lettuce" && SidGardenRules.Plant(g.data, bedA)?.crop == "seeds_lettuce",
                "the host's house record and our garden both have the lettuce");
            Check(hs.Owned.garden == g.data && SidGardenRules.Plant(hs.Owned.garden, bedA)?.crop == "seeds_lettuce", "...and so does our save");
            Signal("garden-planted");
            Event("beds laid out, lettuce planted, closed to visitors");
            yield return Until(() => Signalled("garden-refused"), 90); Check(waited, "the visitor was turned away while the house was private");
            yield return GardenPolicy(SidHouseAccess.Public, true, true, false);
            Signal("garden-open");
            Event("open: decorate and chores, no picking");
            yield return GardenWalkIn(g, true);
            // the visitor's tulips and bench arrive in our own garden
            yield return Until(() => SidGardenRules.Plant(g.data, bedB)?.crop == "bulbs_tulip", 120);
            Check(waited, "the visitor's tulips arrived in our own garden");
            Check(SidGardenRules.Plant(hs.Owned.garden, bedB)?.crop == "bulbs_tulip", "...in our saved garden record");
            yield return Until(() => g.data.decor.Any(d => d.item == "furn_garden_bench"), 90);
            Check(waited, "the bench the visitor placed is in our garden");
            Check(SidHome.Pieces.Any(f => f && f.home == g.ctx && f.item == "furn_garden_bench"), "...standing in our garden on our screen");
            // a night: every garden grows on the host and the snapshots carry it out
            var lettuce = SidGardenRules.Plant(SidHouseSecurity.Own.house.garden, bedA);
            int grown = lettuce != null ? lettuce.growth : -1;
            SidHomeGarden.Nights(1, false);
            yield return Until(() => SidGardenRules.Plant(g.data, bedA)?.growth > grown, 10);
            Check(waited, "a night grows the watered lettuce (night " + SidGardenRules.Plant(g.data, bedA)?.growth + ")");
            Signal("garden-night");
            yield return Until(() => Signalled("garden-done"), 90);
            float until = Time.unscaledTime + 40;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        IEnumerator GardenGuestRoutine()
        {
            var hs = SidHousing.I;
            yield return Until(() => hs.Online, 20); Check(waited, "housing follows the online town");
            yield return Until(() => Signalled("garden-planted") && SidHouseSecurity.Houses.Any(h => h.client == 0), 120); Check(waited, "the host's house is in town");
            var beds = File.ReadAllLines(Path.Combine(dir, "garden-beds.txt"));
            string bedA = beds[0], bedB = beds[1];
            var host = SidHouseSecurity.Houses.First(h => h.client == 0);
            gardenId = host.Id;
            yield return Until(() => SidHomeGarden.ByKey(gardenId) != null && SidGardenRules.Plant(SidHomeGarden.ByKey(gardenId).data, bedA)?.crop == "seeds_lettuce", 20);
            var g = SidHomeGarden.ByKey(gardenId);
            Check(g != null && waited, "the host's garden record (two beds, lettuce in one) is on our screen");
            if (g == null) yield break;
            Check(!g.Room.gameObject.activeSelf, "the host's garden is not loaded on our screen (only for whoever is in it)");
            Check(!Resources.FindObjectsOfTypeAll<GameObject>().Any(o => o.scene.IsValid() && o.name == "Garden (yard view)"), "nothing of the host's garden shows in town");
            // gardening from the street: refused
            bool? ok = null;
            SidNetPlayer.Local.GardenAct(SidHouseSecurity.AskResult((y, r) => ok = y), gardenId, SidGardenRules.Act.Water, bedA, "");
            yield return Until(() => ok.HasValue, 12);
            Check(ok == false, "a gardening request from outside the garden is refused (" + SidHouseSecurity.LastRefusal + ")");
            // the closed door
            SidGame.I.PlaceAt(new SidSpawn { pos = SidHouseSession.DoorPosition(gardenId) - Vector3.up, yaw = 0 });
            yield return new WaitForSecondsRealtime(0.8f);
            ok = null;
            SidNetPlayer.Local.RequestHouse(SidHouseSecurity.Ask(y => ok = y), gardenId, SidHouseAction.Enter);
            yield return Until(() => ok.HasValue, 12);
            Check(ok == false, "a private house (and its garden) turns us away (" + SidHouseSecurity.LastRefusal + ")");
            Signal("garden-refused");
            yield return Until(() => Signalled("garden-open") && SidHouseSecurity.Allows(gardenId, SidHouseAction.Decorate), 90); Check(waited, "the host opened the house to us");
            // in through the front door, then out through the back door
            SidGame.I.PlaceAt(new SidSpawn { pos = SidHouseSession.DoorPosition(gardenId) - Vector3.up, yaw = 0 });
            yield return new WaitForSecondsRealtime(0.8f);
            SidHouseSecurity.Enter(SidHouseSecurity.Get(gardenId));
            yield return Until(() => SidHomes.Current != null && SidHomes.Current.sharedId == gardenId && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            Check(waited, "in the host's house");
            Check(g.backExit && g.backExit.Prompt == "Go to the garden", "their back door says \"" + (g.backExit ? g.backExit.Prompt : "-") + "\"");
            yield return GardenWalkIn(g, false);
            Check(SidHomeGarden.InGarden && SidHomeGarden.Current == g && SidHomes.Current == g.ctx, "out through the host's back door into the host's garden");
            Check(g.Room.gameObject.activeSelf, "the host's garden is loaded now that we're in it");
            yield return new WaitForSecondsRealtime(2.5f);
            Check(SidNetPlayer.Local.HouseInside == gardenId, "the host counts us as inside the house while we're in its garden");
            Check(SidHome.Pieces.Count(f => f && f.home == g.ctx && f.item == "garden_bed") == 2, "we see the host's two beds");
            var ga = g.space.frame;
            SidCamera.I.Shot(ga.TransformPoint(new Vector3(0, 6.5f, 9.3f)), ga.TransformPoint(new Vector3(-1.5f, 0, 3.5f)), 60);
            yield return new WaitForSecondsRealtime(1.5f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "-in-host-garden.png"));
            yield return new WaitForSecondsRealtime(0.5f);
            SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.Snap();
            // plant tulips (Decorate), water the lettuce (Chores)
            SidSave.State.Add("bulbs_tulip", 1);
            bool done = false; SidHomeGarden.Act(g, SidGardenRules.Act.Plant, bedB, "bulbs_tulip", () => done = true);
            yield return Until(() => done && SidGardenRules.Plant(g.data, bedB)?.crop == "bulbs_tulip", 12);
            Check(waited && SidSave.State.Count("bulbs_tulip") == 0, "we planted tulips in the host's garden with our own bulbs");
            done = false; SidHomeGarden.Act(g, SidGardenRules.Act.Water, bedA, "", () => done = true);
            yield return Until(() => done && SidGardenRules.Plant(g.data, bedA)?.watered == true, 12);
            Check(waited, "we watered the host's lettuce");
            // picking and growing the garden are not ours to do
            ok = null;
            SidNetPlayer.Local.GardenAct(SidHouseSecurity.AskResult((y, r) => ok = y), gardenId, SidGardenRules.Act.Harvest, bedA, "");
            yield return Until(() => ok.HasValue, 12);
            Check(ok == false, "the host refuses our picking (not allowed: " + SidHouseSecurity.LastRefusal + ")");
            ok = null;
            SidNetPlayer.Local.GardenAct(SidHouseSecurity.AskResult((y, r) => ok = y), gardenId, SidGardenRules.Act.Resize, "", "1");
            yield return Until(() => ok.HasValue, 12);
            Check(ok == false && g.data.level == 0, "the host refuses our growing someone else's garden (" + SidHouseSecurity.LastRefusal + ")");
            // decorate their garden with a bench
            SidDecor.TestBegin();                   // (a visitor's decorating asks the host first)
            yield return Until(() => SidDecor.Active, 12);
            Check(SidDecor.Active && SidDecor.Ctx == g.ctx, "decorating the host's garden (allowed)");
            var bench = SidDecor.TestPlace("furn_garden_bench", new Vector3(3.6f, 0, 3.4f), 180);
            Check(bench != null, "a bench placed in the host's garden (" + (bench ?? SidDecor.LastTestError) + ")");
            SidDecor.TestEnd();
            yield return Until(() => !SidHouseSecurity.Busy && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            yield return Until(() => SidHouseSecurity.Get(gardenId)?.house.garden.decor.Any(d => d.item == "furn_garden_bench") == true, 15);
            Check(waited, "the host accepted the bench into its garden record");
            // a night on the host
            yield return Until(() => Signalled("garden-night"), 60);
            yield return Until(() => SidGardenRules.Plant(g.data, bedA)?.growth >= 1, 10);
            Check(waited, "the host's night grew the lettuce on our screen too");
            // back in through the garden's door
            SidGame.I.PlaceAt(new SidSpawn { pos = g.space.arrive.position, yaw = ga.eulerAngles.y + 180, room = g.Room, interior = true });
            yield return new WaitForSecondsRealtime(0.5f);
            SidGame.I.Interact(g.space.door);
            yield return Until(() => SidHomes.Current == g.house && SidGame.I.Mode == SidGame.GameMode.Play, 10);
            Check(waited, "back inside the host's house, by its back door");
            Signal("garden-done");
            Event("leaving");
            yield return new WaitForSecondsRealtime(2);
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession, 20);
            Check(SidHomeGarden.ByKey(gardenId) == null, "leaving the town takes the host's garden off our screen");
        }

        /// <summary>-sidneyOnlineTestScript gardenrepro: a host alone, as a player would: House 3, out through its back door,
        /// department-store garden pieces and planters placed by decorating, the garden grown from decorate mode, more pieces;
        /// after each "Done" the pieces must still stand (in the garden and in the host's record), and back in the solo town.</summary>
        IEnumerator GardenReproRoutine()
        {
            var hs = SidHousing.I; var s = SidSave.State;
            yield return Until(() => hs.Online, 20); Check(waited, "housing follows the online town");
            var t = hs.Type("house3"); var me = SidPlayer.I.transform.position;
            var lot = hs.PlotIds.Where(hs.IsFree).Select(hs.Plot).Where(p => t != null && hs.TypesFor(p).Contains(t) && p.Takes(t))
                .OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).FirstOrDefault();
            s.coins += 60000 + (t != null ? t.Cost : 0);
            Check(lot != null && hs.TestClaim(lot.id, "house3"), "House 3 on " + lot?.id);
            yield return Until(() => SidHouseSecurity.Own != null && !hs.Building && SidHomeGarden.Own != null && SidHomeGarden.Own.SharedId != null, 30);
            var g = SidHomeGarden.Own;
            Check(g != null, "our garden"); if (g == null) yield break;
            yield return GardenWalkIn(g, true);
            foreach (var id in new[] { "dept_gar_bird_bath", "dept_gar_porch_swing", "dept_gar_rattan_nest_chair", "dept_gar_round_topiary", "dept_gar_candle_lantern" }) s.Add(id, 2);
            IEnumerator Round(string name, params (string item, Vector3 at)[] pieces)
            {
                SidGame.I.PlaceAt(new SidSpawn { pos = g.space.frame.TransformPoint(new Vector3(0, 0.05f, 2.5f)), yaw = g.space.frame.eulerAngles.y, room = g.Room, interior = true });
                yield return new WaitForSecondsRealtime(0.5f);
                SidDecor.TestBegin();
                yield return Until(() => SidDecor.Active, 12);
                int placed = 0; var errs = new System.Collections.Generic.List<string>();
                foreach (var pc in pieces) { if (SidDecor.TestPlace(pc.item, pc.at, 0) != null) placed++; else errs.Add(pc.item + ": " + SidDecor.LastTestError); }
                int before = g.data.decor.Count;
                SidDecor.TestEnd();
                yield return Until(() => !SidHouseSecurity.Busy && SidGame.I.Mode == SidGame.GameMode.Play, 15);
                yield return new WaitForSecondsRealtime(1.5f);
                int live = SidHome.Pieces.Count(f => f && f.home == g.ctx);
                Check(placed == pieces.Length, name + ": placed " + placed + " of " + pieces.Length + " (" + string.Join("; ", errs) + ")");
                Check(g.data.decor.Count == before && live == before && SidHouseSecurity.Own.house.garden.decor.Count == before,
                    name + ": after Done every piece stays (record " + before + " -> " + g.data.decor.Count + ", standing " + live + ", host " + SidHouseSecurity.Own.house.garden.decor.Count + ", refusal: " + SidHouseSecurity.LastRefusal + ")");
            }
            yield return Round("first layout", ("dept_gar_bird_bath", new Vector3(-3, 0, 4)), ("garden_bed", new Vector3(-3, 0, 6.5f)), ("dept_gar_porch_swing", new Vector3(3, 0, 6)));
            // grow from decorate mode, the way a player does (the confirm's button)
            SidDecor.TestBegin(); yield return Until(() => SidDecor.Active, 12);
            int lv = g.data.level;
            SidHomeGarden.ResizeFromDecorate(1);
            yield return new WaitForSecondsRealtime(0.6f);
            var yes = GameObject.Find("Button Grow it")?.GetComponent<UnityEngine.UI.Button>();
            Check(yes, "the grow confirmation has its button");
            if (yes) yes.onClick.Invoke();
            yield return Until(() => g.data.level > lv && SidDecor.Active, 25);
            Check(g.data.level == lv + 1 && SidDecor.Active, "grew the garden and decorating picked up again (level " + g.data.level + ")");
            int kept = g.data.decor.Count;
            Check(kept == 3 && SidHome.Pieces.Count(f => f && f.home == g.ctx) == 3, "the first layout survived growing (" + kept + ")");
            SidDecor.TestEnd();
            yield return Until(() => !SidHouseSecurity.Busy && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            yield return Round("after growing", ("dept_gar_bird_bath", new Vector3(-5, 0, 9)), ("dept_gar_rattan_nest_chair", new Vector3(5, 0, 9)), ("dept_gar_round_topiary", new Vector3(0, 0, 10)));
            yield return Round("a second visit to decorating", ("dept_gar_candle_lantern", new Vector3(2, 0, 3)));
            // rearranging: move pieces about (swap two, move a planter), Done, then a night (the host's snapshot), then leave
            string Where() => string.Join(" ", g.data.decor.OrderBy(d => d.uid).Select(d => d.item.Replace("dept_gar_", "") + "@" + d.lx.ToString("0.0") + "/" + d.lz.ToString("0.0") + "/" + Mathf.RoundToInt(d.lyaw)));
            SidGame.I.PlaceAt(new SidSpawn { pos = g.space.frame.TransformPoint(new Vector3(0, 0.05f, 2.5f)), yaw = g.space.frame.eulerAngles.y, room = g.Room, interior = true });
            yield return new WaitForSecondsRealtime(0.5f);
            SidDecor.TestBegin(); yield return Until(() => SidDecor.Active, 12);
            var bath = g.data.decor.First(d => d.item == "dept_gar_bird_bath").uid;
            var swing = g.data.decor.First(d => d.item == "dept_gar_porch_swing").uid;
            var bedUid = g.data.decor.First(d => d.item == "garden_bed").uid;
            var moves = new System.Collections.Generic.List<string>();
            moves.Add("bath " + SidDecor.TestMove(bath, new Vector3(1.5f, 0, 8.5f), 90) + " " + SidDecor.LastTestError);
            moves.Add("swing " + SidDecor.TestMove(swing, new Vector3(-3, 0, 4), 180) + " " + SidDecor.LastTestError);
            moves.Add("bed " + SidDecor.TestMove(bedUid, new Vector3(4, 0, 3.5f), 45) + " " + SidDecor.LastTestError);
            string arranged = Where();
            SidDecor.TestEnd();
            yield return Until(() => !SidHouseSecurity.Busy && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            yield return new WaitForSecondsRealtime(1.5f);
            string hostSide = string.Join(" ", SidHouseSecurity.Own.house.garden.decor.OrderBy(d => d.uid).Select(d => d.item.Replace("dept_gar_", "") + "@" + d.lx.ToString("0.0") + "/" + d.lz.ToString("0.0") + "/" + Mathf.RoundToInt(d.lyaw)));
            Check(Where() == arranged && hostSide == arranged, "rearranged, Done: the arrangement stays (" + string.Join(", ", moves) + "; refusal: " + SidHouseSecurity.LastRefusal + ")\n   arranged " + arranged + "\n   now      " + Where() + "\n   host     " + hostSide);
            bool standing = SidHome.Pieces.Where(f => f && f.home == g.ctx).All(f => (f.transform.position - g.ctx.ToWorld(f.placed.LocalPos)).sqrMagnitude < 0.01f);
            Check(standing, "every piece stands where its record says");
            SidHomeGarden.Nights(1, false);
            yield return new WaitForSecondsRealtime(2);
            Check(Where() == arranged, "a night later the arrangement is still there (" + Where() + ")");
            var layout = string.Join(",", g.data.decor.Select(d => d.item).OrderBy(x => x));
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession && !hs.Online, 20);
            yield return new WaitForSecondsRealtime(2);
            var solo = SidHomeGarden.Own;
            Check(solo != null && string.Join(",", solo.data.decor.Select(d => d.item).OrderBy(x => x)) == layout, "back in our own town the garden has the same pieces (" + layout + ")");
            Check(solo != null && string.Join(" ", solo.data.decor.OrderBy(d => d.uid).Select(d => d.item.Replace("dept_gar_", "") + "@" + d.lx.ToString("0.0") + "/" + d.lz.ToString("0.0") + "/" + Mathf.RoundToInt(d.lyaw))) == arranged, "...in the same arrangement");
        }

        /// <summary>-sidneyOnlineTestScript gardenmine: a host with an existing save (copied in): its own house on a lot in town, out
        /// into its existing garden, every piece moved a little and one more placed, Done; then the arrangement is checked on
        /// screen, in the save and in the host's record, after a night, and back in the solo town.  Everything is logged.</summary>
        IEnumerator GardenMineRoutine()
        {
            var hs = SidHousing.I; var s = SidSave.State;
            yield return Until(() => hs.Online, 20); Check(waited, "housing follows the online town");
            Check(hs.Owned != null, "the save has a house (" + hs.Owned?.type + ", garden level " + hs.Owned?.garden?.level + ", " + hs.Owned?.garden?.decor.Count + " pieces)");
            if (hs.Owned == null) yield break;
            var t = hs.Type(hs.Owned.type); var me = SidPlayer.I.transform.position;
            var lot = hs.PlotIds.Where(hs.IsFree).Select(hs.Plot).Where(p => t != null && hs.TypesFor(p).Contains(t) && p.Takes(t) && (!p.Pairs(t) || hs.PartnerFree(p)))
                .OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).FirstOrDefault();
            Check(lot != null && hs.TestClaim(lot.id, ""), "our " + t?.label + " on " + lot?.id);
            yield return Until(() => SidHouseSecurity.Own != null && !hs.Building && SidHomeGarden.Own != null, 30);
            var g = SidHomeGarden.Own;
            Check(g != null, "our garden"); if (g == null) yield break;
            Event("garden shared id at start: " + (g.SharedId ?? "none"));
            string Where(System.Collections.Generic.IEnumerable<SidPlaced> list) => string.Join(" ", list.OrderBy(d => d.uid).Select(d => d.item.Replace("dept_gar_", "") + "@" + d.lx.ToString("0.00") + "/" + d.lz.ToString("0.00") + "/" + Mathf.RoundToInt(d.lyaw)));
            Event("pieces at start: " + Where(g.data.decor));
            yield return GardenWalkIn(g, true);
            Check(SidHomeGarden.InGarden, "out through our back door into our garden (" + g.data.decor.Count + " pieces, shared " + (g.SharedId ?? "none") + ")");
            SidGame.I.PlaceAt(new SidSpawn { pos = g.space.frame.TransformPoint(new Vector3(0, 0.05f, 1.4f)), yaw = g.space.frame.eulerAngles.y, room = g.Room, interior = true });
            yield return new WaitForSecondsRealtime(0.8f);
            SidDecor.TestBegin(); yield return Until(() => SidDecor.Active, 12);
            Check(SidDecor.Active && SidDecor.Ctx == g.ctx, "decorating our garden (" + SidDecor.Describe() + ")");
            int moved = 0; var notes = new System.Collections.Generic.List<string>();
            foreach (var d in g.data.decor.ToList())
            {
                bool ok = false;
                foreach (var off in new[] { new Vector3(0.6f, 0, 0), new Vector3(-0.6f, 0, 0), new Vector3(0, 0, 0.6f), new Vector3(0, 0, -0.6f), new Vector3(1.2f, 0, 0.6f) })
                    if (SidDecor.TestMove(d.uid, d.LocalPos + off, d.lyaw + 90)) { ok = true; break; }
                if (ok) moved++; else notes.Add(d.item + ": " + SidDecor.LastTestError);
            }
            string placedNew = null;
            s.Add("dept_gar_bird_bath", 1);
            for (float z = 3; z < 14 && placedNew == null; z += 0.8f) for (float x = -6; x < 6 && placedNew == null; x += 0.8f) placedNew = SidDecor.TestPlace("dept_gar_bird_bath", new Vector3(x, 0, z), 0);
            // a candle lantern set on the side table, then the table moved with it (what the host used to refuse)
            var sideTable = SidHome.Pieces.FirstOrDefault(f => f && f.home == g.ctx && f.item == "dept_gar_rattan_side_table");
            string lantern = null;
            if (sideTable)
            {
                s.Add("dept_gar_candle_lantern", 1);
                lantern = SidDecor.TestPlace("dept_gar_candle_lantern", new Vector3(sideTable.lpos.x, 0, sideTable.lpos.z), 0, "surface");
                bool tableMoved = false;
                foreach (var off in new[] { new Vector3(0, 0, 1.5f), new Vector3(1.5f, 0, 1.5f), new Vector3(-1.5f, 0, 1.5f), new Vector3(0, 0, 2.5f) })
                    if (SidDecor.TestMove(sideTable.uid, sideTable.lpos + off, sideTable.lyaw)) { tableMoved = true; break; }
                notes.Add("lantern on the table " + (lantern != null ? "placed" : SidDecor.LastTestError) + ", table moved with it " + tableMoved);
            }
            Check(lantern != null, "a candle lantern on the side table");
            string arranged = Where(g.data.decor);
            Event("moved " + moved + ", new piece " + (placedNew ?? "none") + "; not moved: " + string.Join("; ", notes));
            Event("arranged: " + arranged);
            SidDecor.TestEnd();
            yield return Until(() => !SidHouseSecurity.Busy && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            yield return new WaitForSecondsRealtime(2f);
            string now = Where(g.data.decor), host = Where(SidHouseSecurity.Own.house.garden.decor);
            Event("after Done: " + now);
            Event("host record: " + host);
            Check(now == arranged && host == arranged, "after Done the arrangement stays (moved " + moved + ", refusal: " + SidHouseSecurity.LastRefusal + ")");
            Check(SidHome.Pieces.Where(f => f && f.home == g.ctx).All(f => (f.transform.position - g.ctx.ToWorld(f.placed.LocalPos)).sqrMagnitude < 0.01f) && SidHome.Pieces.Count(f => f && f.home == g.ctx) == g.data.decor.Count,
                "every piece stands where its record says (" + SidHome.Pieces.Count(f => f && f.home == g.ctx) + " standing)");
            SidGame.I.SaveNow(false);
            var saved = JsonUtility.FromJson<SidState>(SidHouseSecurity.SaveJson(SidSave.State));
            Check(saved.houses.Count == 1 && Where(saved.houses[0].garden.decor) == arranged, "the save has the arrangement");
            SidHomeGarden.Nights(1, false);
            yield return new WaitForSecondsRealtime(2);
            Check(Where(g.data.decor) == arranged, "a night later it's still there");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession && !hs.Online, 20);
            yield return new WaitForSecondsRealtime(2);
            Check(SidHomeGarden.Own != null && Where(SidHomeGarden.Own.data.decor) == arranged, "back in our own town, the same arrangement");
        }

        /// <summary>-sidneyOnlineTestScript gardenmouse: as gardenmine, but the arranging is done with the (virtual) mouse through the
        /// real decorate code: point at a piece, press, drag it across the lawn, let go; click-pick and click-place; a new piece
        /// from the bag set down with a click; pauses as a player takes; then the Done button.</summary>
        IEnumerator GardenMouseRoutine()
        {
            var hs = SidHousing.I; var s = SidSave.State;
            yield return Until(() => hs.Online, 20); Check(waited, "housing follows the online town");
            Check(hs.Owned != null, "the save has a house (" + hs.Owned?.type + ", garden level " + hs.Owned?.garden?.level + ", " + hs.Owned?.garden?.decor.Count + " pieces)");
            if (hs.Owned == null) yield break;
            var t = hs.Type(hs.Owned.type); var me = SidPlayer.I.transform.position;
            var lot = hs.PlotIds.Where(hs.IsFree).Select(hs.Plot).Where(p => t != null && hs.TypesFor(p).Contains(t) && p.Takes(t) && (!p.Pairs(t) || hs.PartnerFree(p)))
                .OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).FirstOrDefault();
            Check(lot != null && hs.TestClaim(lot.id, ""), "our " + t?.label + " on " + lot?.id);
            yield return Until(() => SidHouseSecurity.Own != null && !hs.Building && SidHomeGarden.Own != null, 30);
            var g = SidHomeGarden.Own;
            Check(g != null, "our garden"); if (g == null) yield break;
            string Where(System.Collections.Generic.IEnumerable<SidPlaced> list) => string.Join(" ", list.OrderBy(d => d.uid).Select(d => d.item.Replace("dept_gar_", "") + "@" + d.lx.ToString("0.00") + "/" + d.lz.ToString("0.00") + "/" + Mathf.RoundToInt(d.lyaw)));
            Event("pieces at start: " + Where(g.data.decor));
            yield return GardenWalkIn(g, true);
            Check(SidHomeGarden.InGarden, "out through our back door into our garden (" + g.data.decor.Count + " pieces)");
            yield return new WaitForSecondsRealtime(1.5f);
            SidDecor.TestBegin(); yield return Until(() => SidDecor.Active, 12);
            Check(SidDecor.Active && SidDecor.Ctx == g.ctx, "decorating our garden");
            yield return new WaitForSecondsRealtime(1.5f);
            var cam = SidCamera.I.cam;
            SidDecor.TestMouse = true; SidDecor.TestMouseHeld = false; SidDecor.TestMouseDown = false;
            Vector3 Screen(Vector3 local) => cam.WorldToScreenPoint(g.ctx.ToWorld(local));
            IEnumerator MoveTo(Vector3 to, int frames) { var from = SidDecor.TestMousePos; for (int i = 1; i <= frames; i++) { SidDecor.TestMousePos = Vector3.Lerp(from, to, i / (float)frames); yield return null; } }
            IEnumerator Click() { SidDecor.TestMouseDown = true; SidDecor.TestMouseHeld = true; yield return null; yield return null; SidDecor.TestMouseHeld = false; yield return null; }
            var log = new System.Collections.Generic.List<string>();
            var spots = new[] { new Vector3(-4.5f, 0, 5.5f), new Vector3(4.5f, 0, 6.5f), new Vector3(-4f, 0, 12f), new Vector3(4f, 0, 11.5f), new Vector3(0, 0, 6.5f), new Vector3(-1.5f, 0, 14.5f) };
            int k = 0;
            foreach (var d in g.data.decor.ToList().Take(6))
            {
                var f = SidHome.Pieces.FirstOrDefault(x => x && x.home == g.ctx && x.placed.uid == d.uid);
                if (!f) { log.Add(d.item + ": no piece"); continue; }
                var target = spots[k++ % spots.Length];
                yield return MoveTo(Screen(f.lpos + Vector3.up * Mathf.Min(0.5f, f.bounds.max.y * 0.5f)), 10);
                yield return null; yield return null;
                string over = SidDecor.TestHover;
                bool drag = k % 2 == 1;
                if (drag)
                {
                    // press on it, drag it across the lawn, let go
                    SidDecor.TestMouseDown = true; SidDecor.TestMouseHeld = true; yield return null; yield return null;
                    string held = SidDecor.Held ? SidDecor.Held.uid : null;
                    yield return MoveTo(Screen(target), 25);
                    yield return new WaitForSecondsRealtime(0.3f);
                    SidDecor.TestMouseHeld = false; yield return null; yield return null;
                    log.Add(d.item + " drag over=" + (over == d.uid) + " held=" + (held == d.uid) + " -> " + (SidDecor.Held ? "still in hand" : "down") + " at " + g.data.decor.Find(x => x.uid == d.uid)?.lx.ToString("0.00") + "/" + g.data.decor.Find(x => x.uid == d.uid)?.lz.ToString("0.00"));
                }
                else
                {
                    // click it, Move, click to set it down
                    yield return Click(); SidDecor.I.MoveSelected(); yield return null;      // (its buttons: Move)
                    string held = SidDecor.Held ? SidDecor.Held.uid : null;
                    yield return MoveTo(Screen(target), 25);
                    yield return new WaitForSecondsRealtime(0.3f);
                    yield return Click();
                    log.Add(d.item + " click over=" + (over == d.uid) + " held=" + (held == d.uid) + " -> " + (SidDecor.Held ? "still in hand" : "down") + " at " + g.data.decor.Find(x => x.uid == d.uid)?.lx.ToString("0.00") + "/" + g.data.decor.Find(x => x.uid == d.uid)?.lz.ToString("0.00"));
                }
                if (SidDecor.Held) { SidDecor.I.CancelHeld(); log.Add("  (didn't fit: back)"); }
                yield return new WaitForSecondsRealtime(1.2f);
            }
            // a new piece from the bag, set down with a click
            if (s.Count("dept_gar_bird_bath") < 1) s.Add("dept_gar_bird_bath", 1);
            int before = g.data.decor.Count;
            SidDecor.TestChoose("dept_gar_bird_bath"); yield return null;
            yield return MoveTo(Screen(new Vector3(2.5f, 0, 14f)), 20);
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Click();
            log.Add("new bird bath " + (g.data.decor.Count > before ? "placed" : "not placed") + (SidDecor.Held ? " (still in hand)" : ""));
            foreach (var l in log) Event(l);
            // a player looks at it a while before Done
            yield return new WaitForSecondsRealtime(12f);
            string arranged = Where(g.data.decor);
            Event("arranged: " + arranged);
            SidDecor.TestMouse = false;
            SidDecor.I.Finish();                                   // the Done button
            yield return Until(() => !SidHouseSecurity.Busy && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            yield return new WaitForSecondsRealtime(2f);
            string now = Where(g.data.decor), host = Where(SidHouseSecurity.Own.house.garden.decor);
            Event("after Done: " + now);
            Event("host record: " + host);
            Check(now == arranged && host == arranged, "after Done the arrangement made with the mouse stays (refusal: " + SidHouseSecurity.LastRefusal + ")");
            Check(SidHome.Pieces.Where(f => f && f.home == g.ctx).All(f => (f.transform.position - g.ctx.ToWorld(f.placed.LocalPos)).sqrMagnitude < 0.01f) && SidHome.Pieces.Count(f => f && f.home == g.ctx) == g.data.decor.Count,
                "every piece stands where its record says (" + SidHome.Pieces.Count(f => f && f.home == g.ctx) + " standing)");
            SidGame.I.SaveNow(false);
            var saved = JsonUtility.FromJson<SidState>(SidHouseSecurity.SaveJson(SidSave.State));
            Check(saved.houses.Count == 1 && Where(saved.houses[0].garden.decor) == arranged, "the save has the arrangement");
            yield return new WaitForSecondsRealtime(5);
            Check(Where(g.data.decor) == arranged, "a while later it's still there");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession && !hs.Online, 20);
            yield return new WaitForSecondsRealtime(2);
            Check(SidHomeGarden.Own != null && Where(SidHomeGarden.Own.data.decor) == arranged, "back in our own town, the same arrangement");
        }

        /// <summary>-sidneyOnlineTestScript gardenlate: a signed-in player's house reaches the host late (the account check is slow),
        /// so decorating starts before the house is shared and the house is shared halfway through.  The arrangement has to
        /// survive Done, the host's next snapshots (a night) and leaving town.</summary>
        IEnumerator GardenLateRoutine()
        {
            var hs = SidHousing.I; var s = SidSave.State;
            yield return Until(() => hs.Online, 20); Check(waited, "housing follows the online town");
            if (hs.Owned == null) { Check(false, "the save has a house"); yield break; }
            SidNetPlayer.TestHoldHouse = true;
            var t = hs.Type(hs.Owned.type); var me = SidPlayer.I.transform.position;
            var lot = hs.PlotIds.Where(hs.IsFree).Select(hs.Plot).Where(p => t != null && hs.TypesFor(p).Contains(t) && p.Takes(t) && (!p.Pairs(t) || hs.PartnerFree(p)))
                .OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).FirstOrDefault();
            Check(lot != null && hs.TestClaim(lot.id, ""), "our " + t?.label + " on " + lot?.id);
            yield return Until(() => !hs.Building && SidHomeGarden.Own != null && hs.Mine != null, 30);
            var g = SidHomeGarden.Own;
            Check(g != null && SidHouseSecurity.Own == null, "our garden, the house not shared yet"); if (g == null) yield break;
            string Where(System.Collections.Generic.IEnumerable<SidPlaced> list) => string.Join(" ", list.OrderBy(d => d.uid).Select(d => d.item.Replace("dept_gar_", "") + "@" + d.lx.ToString("0.00") + "/" + d.lz.ToString("0.00") + "/" + Mathf.RoundToInt(d.lyaw)));
            yield return GardenWalkIn(g, true);
            Check(SidHomeGarden.InGarden, "out into our garden");
            SidGame.I.PlaceAt(new SidSpawn { pos = g.space.frame.TransformPoint(new Vector3(0, 0.05f, 1.4f)), yaw = g.space.frame.eulerAngles.y, room = g.Room, interior = true });
            yield return new WaitForSecondsRealtime(0.8f);
            SidDecor.TestBegin(); yield return Until(() => SidDecor.Active, 12);
            Check(SidDecor.Active && SidDecor.Ctx == g.ctx && string.IsNullOrEmpty(g.SharedId), "decorating before the house is shared");
            var pieces = g.data.decor.ToList();
            int moved = 0;
            bool Move(SidPlaced d)
            {
                foreach (var off in new[] { new Vector3(0.75f, 0, 0), new Vector3(-0.75f, 0, 0), new Vector3(0, 0, 0.75f), new Vector3(0, 0, -0.75f) })
                    if (SidDecor.TestMove(d.uid, d.LocalPos + off, d.lyaw + 90)) return true;
                return false;
            }
            foreach (var d in pieces.Take(pieces.Count / 2)) if (Move(d)) moved++;
            // the account check finishes: the house reaches the host as it is right now, halfway through decorating
            SidNetPlayer.TestHoldHouse = false;
            yield return Until(() => SidHouseSecurity.Own != null && !string.IsNullOrEmpty(g.SharedId), 15);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(SidDecor.Active, "still decorating after the house was shared (" + g.SharedId + ")");
            foreach (var d in pieces.Skip(pieces.Count / 2)) if (Move(d)) moved++;
            s.Add("dept_gar_bird_bath", 1);
            string placedNew = null;
            for (float z = 3; z < 14 && placedNew == null; z += 0.8f) for (float x = -6; x < 6 && placedNew == null; x += 0.8f) placedNew = SidDecor.TestPlace("dept_gar_bird_bath", new Vector3(x, 0, z), 0);
            string arranged = Where(g.data.decor);
            Event("moved " + moved + " of " + pieces.Count + ", new " + (placedNew ?? "none") + "; arranged: " + arranged);
            SidDecor.TestEnd();
            yield return Until(() => !SidHouseSecurity.Busy && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            yield return new WaitForSecondsRealtime(2f);
            Check(Where(g.data.decor) == arranged && Where(SidHouseSecurity.Own.house.garden.decor) == arranged,
                "after Done the arrangement stays, on our screen and in the host's record (refusal: " + SidHouseSecurity.LastRefusal + ")\n   now  " + Where(g.data.decor) + "\n   host " + Where(SidHouseSecurity.Own.house.garden.decor));
            SidHomeGarden.Nights(1, false);                     // the host sends every house out again
            yield return new WaitForSecondsRealtime(2);
            Check(Where(g.data.decor) == arranged, "after the host's next snapshot it's still there (" + Where(g.data.decor) + ")");
            SidGame.I.SaveNow(false);
            var saved = JsonUtility.FromJson<SidState>(SidHouseSecurity.SaveJson(SidSave.State));
            Check(saved.houses.Count == 1 && Where(saved.houses[0].garden.decor) == arranged, "the save has the arrangement");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession && !hs.Online, 20);
            yield return new WaitForSecondsRealtime(2);
            Check(SidHomeGarden.Own != null && Where(SidHomeGarden.Own.data.decor) == arranged, "back in our own town, the same arrangement");
        }

        /// <summary>From wherever we are, out into this garden through its house's back door (our own house: its front door first).</summary>
        IEnumerator GardenWalkIn(SidHomeGarden.Garden g, bool own)
        {
            if (own && !SidHousing.I.InsideHouse && !SidHomeGarden.InGarden)
            {
                SidHousing.I.TestEnter();
                yield return Until(() => SidHousing.I.InsideHouse && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            }
            if (SidHomeGarden.InGarden) yield break;
            if (!g.backExit || !g.backArrive) { Check(false, "the house has a back door to the garden"); yield break; }
            SidGame.I.PlaceAt(new SidSpawn { pos = g.backArrive.position, yaw = g.backArrive.eulerAngles.y + 180, room = SidRoom.Of(g.backArrive), interior = true });
            yield return new WaitForSecondsRealtime(0.5f);
            SidGame.I.Interact(g.backExit);
            yield return Until(() => SidHomeGarden.InGarden && SidGame.I.Mode == SidGame.GameMode.Play, 15);
        }

        IEnumerator GardenPolicy(SidHouseAccess mode, bool decorate, bool chores, bool other)
        {
            var hs = SidHousing.I;
            if (!hs.InsideHouse)
            {
                if (SidHomeGarden.InGarden) { SidGame.I.Interact(SidHomeGarden.Own.space.door); yield return Until(() => hs.InsideHouse && SidGame.I.Mode == SidGame.GameMode.Play, 10); }
                else { hs.TestEnter(); yield return Until(() => hs.InsideHouse && SidGame.I.Mode == SidGame.GameMode.Play, 15); }
            }
            var exit = hs.Mine.plot.exitDoor;
            SidGame.I.PlaceAt(new SidSpawn { pos = exit.transform.position - Vector3.up * .8f, yaw = 0, room = hs.HouseContext.room, interior = true });
            yield return new WaitForSecondsRealtime(.5f);
            int rev = SidHouseSecurity.Own.revision;
            SidHouseSecurity.ChangePolicy(new SidHousePolicy { access = mode, decorate = decorate, chores = chores, other = other });
            yield return Until(() => SidHouseSecurity.Own.revision > rev && SidHouseSecurity.Policy.access == mode, 15);
            Check(waited, "house set to " + mode + (decorate ? " + decorate" : "") + (chores ? " + chores" : "") + (other ? " + other" : ""));
        }
    }
}
