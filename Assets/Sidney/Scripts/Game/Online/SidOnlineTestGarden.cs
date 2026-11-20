using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The home garden routines of the online test (Tools/test_online_on_d.ps1 -Scenario garden).  gardenhost builds a
    /// house (Private at first), plants lettuce in its garden through the host's own rules and sees its yard garden; the
    /// visitor sees that yard on its screen too, but the host's full garden stays unloaded there, a gardening request from the
    /// street is refused, and the closed door keeps it out.  The host then opens the house (visitors may decorate and do
    /// chores, not pick).  The visitor walks in, through the garden door, sees the same lettuce, plants tulips, waters, is
    /// refused picking and expanding, and decorates the garden with a bench: on the host's screen the tulips and the bench
    /// arrive in the host's own garden record and its yard view.  A night on the host grows both plants on both screens.</summary>
    public partial class SidOnlineTest
    {
        string gardenId;

        IEnumerator GardenHostRoutine()
        {
            var hs = SidHousing.I;
            yield return Until(() => hs.Online, 20); Check(waited, "housing follows the online town");
            var lot = NearestFreeLot(hs);
            Check(lot != null && hs.TestClaim(lot.id, ""), "asked the host for " + lot?.id);
            yield return Until(() => SidHouseSecurity.Own != null && !hs.Building && SidHomeGarden.Own != null, 30); Check(waited, "our house and its garden stand on " + lot?.id);
            var g = SidHomeGarden.Own;
            if (g == null) yield break;
            yield return Until(() => g.SharedId == SidHouseSecurity.Own.Id, 10);
            Check(g.SharedId == SidHouseSecurity.Own?.Id, "our garden is shared with the town as part of our house (" + g.SharedId + ")");
            Check(g.yard && g.yard.hasRoom, "our yard shows the small garden in town");
            gardenId = SidHouseSecurity.Own.Id;
            // closed to visitors first
            yield return GardenPolicy(SidHouseAccess.Private, false, false, false);
            // into our garden, and plant lettuce through the host's rules
            yield return GardenWalkIn(g, true);
            Check(SidHomeGarden.InGarden && SidHomeGarden.Current == g, "through our garden door into our garden");
            SidSave.State.Add("seeds_lettuce", 2);
            bool done = false; SidHomeGarden.Act(g, SidGardenRules.Act.Plant, 0, "seeds_lettuce", () => done = true);
            yield return Until(() => done, 10);
            Check(SidGardenRules.Plant(SidHouseSecurity.Own.house.garden, 0)?.crop == "seeds_lettuce" && SidGardenRules.Plant(g.data, 0)?.crop == "seeds_lettuce",
                "the host's house record and our garden both have the lettuce");
            Check(hs.Owned.garden == g.data && SidGardenRules.Plant(hs.Owned.garden, 0)?.crop == "seeds_lettuce", "...and so does our save");
            Signal("garden-planted");
            Event("lettuce planted, closed to visitors");
            // the visitor tries the closed door, then we open the house
            yield return Until(() => Signalled("garden-refused"), 90); Check(waited, "the visitor was turned away while the house was private");
            yield return GardenPolicy(SidHouseAccess.Public, true, true, false);
            Signal("garden-open");
            Event("open: decorate and chores, no picking");
            yield return GardenWalkIn(g, true);
            // the visitor's tulips and bench arrive in our own garden
            yield return Until(() => SidGardenRules.Plant(g.data, 1)?.crop == "bulbs_tulip", 120);
            Check(waited, "the visitor's tulips arrived in our own garden");
            Check(SidGardenRules.Plant(hs.Owned.garden, 1)?.crop == "bulbs_tulip", "...in our saved garden record");
            yield return Until(() => g.data.decor.Any(d => d.item == "furn_garden_bench"), 90);
            Check(waited, "the bench the visitor placed is in our garden");
            Check(SidHome.Pieces.Any(f => f && f.home == g.ctx && f.item == "furn_garden_bench"), "...standing in our garden on our screen");
            yield return new WaitForSecondsRealtime(1.2f);
            Check(g.yard && g.yard.shownBeds >= 2, "our yard view shows both planted beds (" + (g.yard ? g.yard.shownBeds : 0) + ")");
            // a night: every garden grows on the host and the snapshots carry it out
            var lettuce = SidGardenRules.Plant(SidHouseSecurity.Own.house.garden, 0);
            int grown = lettuce != null ? lettuce.growth : -1;
            SidHomeGarden.Nights(1, false);
            yield return Until(() => SidGardenRules.Plant(g.data, 0)?.growth > grown, 10);
            Check(waited, "a night grows the watered lettuce (night " + SidGardenRules.Plant(g.data, 0)?.growth + ")");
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
            var host = SidHouseSecurity.Houses.First(h => h.client == 0);
            gardenId = host.Id;
            yield return Until(() => SidHomeGarden.ByKey(gardenId) != null && SidGardenRules.Plant(SidHomeGarden.ByKey(gardenId).data, 0)?.crop == "seeds_lettuce", 20);
            var g = SidHomeGarden.ByKey(gardenId);
            Check(g != null && waited, "the host's garden record (with its lettuce) is on our screen");
            if (g == null) yield break;
            Check(g.yard && g.yard.hasRoom && g.yard.shownBeds >= 1, "we see the host's small garden in its yard (" + (g.yard ? g.yard.shownBeds : 0) + " bed)");
            Check(!g.Room.gameObject.activeSelf, "the host's full garden is not loaded on our screen (only for whoever is in it)");
            if (g.yard && g.yard.hasRoom)
            {
                var yp = g.yard.transform.position; var yf = g.yard.transform.forward;
                SidCamera.I.Shot(yp - yf * (g.yard.depth / 2 + 3.5f) + Vector3.up * 3f, yp, 55);
                yield return new WaitForSecondsRealtime(1.5f);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "-host-yard-garden.png"));
                yield return new WaitForSecondsRealtime(0.5f);
                SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.Snap();
            }
            // gardening from the street: refused
            string answer = null; bool? ok = null;
            SidNetPlayer.Local.GardenAct(SidHouseSecurity.AskResult((y, r) => { ok = y; answer = r; }), gardenId, SidGardenRules.Act.Water, 0, "");
            yield return Until(() => ok.HasValue, 12);
            Check(ok == false, "a gardening request from outside the garden is refused (" + SidHouseSecurity.LastRefusal + ")");
            // the closed door
            var door = SidHouseSession.DoorPosition(gardenId);
            SidGame.I.PlaceAt(new SidSpawn { pos = door - Vector3.up, yaw = 0 });
            yield return new WaitForSecondsRealtime(0.8f);
            ok = null;
            SidNetPlayer.Local.RequestHouse(SidHouseSecurity.Ask(y => ok = y), gardenId, SidHouseAction.Enter);
            yield return Until(() => ok.HasValue, 12);
            Check(ok == false, "a private house (and its garden) turns us away (" + SidHouseSecurity.LastRefusal + ")");
            Signal("garden-refused");
            yield return Until(() => Signalled("garden-open") && SidHouseSecurity.Allows(gardenId, SidHouseAction.Decorate), 90); Check(waited, "the host opened the house to us");
            // in through the front door, then the garden door
            SidGame.I.PlaceAt(new SidSpawn { pos = SidHouseSession.DoorPosition(gardenId) - Vector3.up, yaw = 0 });
            yield return new WaitForSecondsRealtime(0.8f);
            var shared = SidHouseSecurity.Get(gardenId);
            SidHouseSecurity.Enter(shared);
            yield return Until(() => SidHomes.Current != null && SidHomes.Current.sharedId == gardenId && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            Check(waited, "in the host's house");
            yield return GardenWalkIn(g, false);
            Check(SidHomeGarden.InGarden && SidHomeGarden.Current == g && SidHomes.Current == g.ctx, "through the host's garden door into the host's garden");
            Check(g.Room.gameObject.activeSelf, "the host's full garden is loaded now that we're in it");
            yield return new WaitForSecondsRealtime(2.5f);
            Check(SidNetPlayer.Local.HouseInside == gardenId, "the host counts us as inside the house while we're in its garden");
            var ga = g.space.frame;
            SidCamera.I.Shot(ga.TransformPoint(new Vector3(0, 6.5f, 12.5f)), ga.TransformPoint(new Vector3(0, 0, 3.5f)), 60);
            yield return new WaitForSecondsRealtime(1.5f);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, role + "-in-host-garden.png"));
            yield return new WaitForSecondsRealtime(0.5f);
            SidCamera.I.mode = SidCamera.CamMode.Follow; SidCamera.I.Snap();
            // plant tulips (Decorate), water the lettuce (Chores)
            SidSave.State.Add("bulbs_tulip", 1);
            bool done = false; SidHomeGarden.Act(g, SidGardenRules.Act.Plant, 1, "bulbs_tulip", () => done = true);
            yield return Until(() => done && SidGardenRules.Plant(g.data, 1)?.crop == "bulbs_tulip", 12);
            Check(waited && SidSave.State.Count("bulbs_tulip") == 0, "we planted tulips in the host's garden with our own bulbs");
            done = false; SidHomeGarden.Act(g, SidGardenRules.Act.Water, 0, "", () => done = true);
            yield return Until(() => done && SidGardenRules.Plant(g.data, 0)?.watered == true, 12);
            Check(waited, "we watered the host's lettuce");
            // picking and expanding are not ours to do
            ok = null;
            SidNetPlayer.Local.GardenAct(SidHouseSecurity.AskResult((y, r) => ok = y), gardenId, SidGardenRules.Act.Harvest, 0, "");
            yield return Until(() => ok.HasValue, 12);
            Check(ok == false, "the host refuses our picking (not allowed: " + SidHouseSecurity.LastRefusal + ")");
            ok = null;
            SidNetPlayer.Local.GardenAct(SidHouseSecurity.AskResult((y, r) => ok = y), gardenId, SidGardenRules.Act.Expand, 0, "");
            yield return Until(() => ok.HasValue, 12);
            Check(ok == false && g.data.level == 0, "the host refuses our expanding someone else's garden (" + SidHouseSecurity.LastRefusal + ")");
            // decorate their garden with a bench
            SidDecor.TestBegin();                   // (a visitor's decorating asks the host first)
            yield return Until(() => SidDecor.Active, 12);
            Check(SidDecor.Active && SidDecor.Ctx == g.ctx, "decorating the host's garden (allowed)");
            var bench = SidDecor.TestPlace("furn_garden_bench", new Vector3(3.6f, 0, 3.1f), 180);
            Check(bench != null, "a bench placed in the host's garden (" + (bench ?? SidDecor.LastTestError) + ")");
            SidDecor.TestEnd();
            yield return Until(() => !SidHouseSecurity.Busy && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            yield return Until(() => SidHouseSecurity.Get(gardenId)?.house.garden.decor.Any(d => d.item == "furn_garden_bench") == true, 15);
            Check(waited, "the host accepted the bench into its garden record");
            // a night on the host
            yield return Until(() => Signalled("garden-night"), 60);
            yield return Until(() => SidGardenRules.Plant(g.data, 0)?.growth >= 1, 10);
            Check(waited, "the host's night grew the lettuce on our screen too");
            // back in and out
            Check(g.space.door && g.space.door.target, "the garden's door leads back into the house");
            SidGame.I.PlaceAt(new SidSpawn { pos = g.space.arrive.position, yaw = ga.eulerAngles.y + 180, room = g.Room, interior = true });
            yield return new WaitForSecondsRealtime(0.5f);
            SidGame.I.Interact(g.space.door);
            yield return Until(() => SidHomes.Current == g.house && SidGame.I.Mode == SidGame.GameMode.Play, 10);
            Check(waited, "back inside the host's house from its garden");
            Signal("garden-done");
            Event("leaving");
            yield return new WaitForSecondsRealtime(2);
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession, 20);
            Check(SidHomeGarden.ByKey(gardenId) == null, "leaving the town takes the host's garden off our screen");
        }

        /// <summary>From wherever we are, into this garden through its house's garden door (our own house: its front door first).</summary>
        IEnumerator GardenWalkIn(SidHomeGarden.Garden g, bool own)
        {
            if (own && !SidHousing.I.InsideHouse && !SidHomeGarden.InGarden)
            {
                SidHousing.I.TestEnter();
                yield return Until(() => SidHousing.I.InsideHouse && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            }
            if (SidHomeGarden.InGarden) yield break;
            if (g.door == null) { Check(false, "the house has a garden door"); yield break; }
            SidGame.I.PlaceAt(new SidSpawn { pos = g.door.arrive.position, yaw = g.door.arrive.eulerAngles.y + 180, room = SidRoom.Of(g.door.arrive), interior = true });
            yield return new WaitForSecondsRealtime(0.5f);
            SidGame.I.Interact(g.door.use);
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
