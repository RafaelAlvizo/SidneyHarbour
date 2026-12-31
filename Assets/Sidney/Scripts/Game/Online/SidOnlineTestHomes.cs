using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The homes routines of the online test (Tools/test_online_on_d.ps1 -Scenario homes): every player chooses a
    /// lot each time they join a town, the host hands each lot to one player, and the free lots stand open only on the
    /// screen of the player who is choosing.  homehost starts with a new life: every lot is open, it builds its first home,
    /// then every other lot has a neighbour's house (host-built.txt tells the script to copy this save for the visitor).
    /// homeguest starts with that copy, so its saved lot is the host's: the host refuses that lot (and one where not every
    /// cottage fits), the guest's own house moves onto a free lot for the visit, the save keeps the old lot, and after
    /// leaving the house is back at home.  The host sees a neighbour's house return to the guest's lot.</summary>
    public partial class SidOnlineTest
    {
        /// <summary>-sidneyOnlineTwoLot (Scenarios homes2, homes3): the host builds a two-lot house (House 2, or the type
        /// -sidneyOnlineTwoLotType names: House 3), and the visitor (a copy of the host's save) brings it along: each takes a
        /// lot and the lot next door, which no one else can then have.</summary>
        static bool TwoLot => System.Environment.GetCommandLineArgs().Contains("-sidneyOnlineTwoLot");      // (a flag with no value)
        static string TwoLotType => SidSave.Arg("-sidneyOnlineTwoLotType") ?? "house2";
        /// <summary>The nearest free lot where a two-lot house fits with its neighbour lot free as well.</summary>
        static SidHousePlot NearestFreePair(SidHousing hs)
        {
            var t = hs.Type(TwoLotType); var me = SidPlayer.I.transform.position;
            return hs.PlotIds.Where(hs.IsFree).Select(hs.Plot).Where(p => t != null && hs.TypesFor(p).Contains(t) && p.Pairs(t))
                .OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).FirstOrDefault();
        }
        /// <summary>A two-lot house stands on this lot: the lot next door shows it too (no house or free lot of its own).</summary>
        void PartnerTaken(SidHousing hs, string lotId, string who)
        {
            var lot = hs.Plot(lotId); var partner = lot != null ? hs.Plot(lot.partner) : null;
            Check(partner != null && hs.CoveredBy(partner) == lot && !hs.IsFree(partner.id) && hs.HouseStands(partner.id) && hs.StandingRoot(partner.id) == null
                && !(partner.existingHouse && partner.existingHouse.activeSelf), who + " two-lot house takes the lot next door too (" + (partner != null ? partner.id : "no partner") + ")");
        }
        static SidHousePlot NearestFreeLot(SidHousing hs)
        {
            var requested = SidSave.Arg("-sidneyHouseElevationPlots");
            if (!string.IsNullOrEmpty(requested))
                foreach (var id in requested.Split(','))
                    if (hs.IsFree(id)) return hs.Plot(id);
            var me = SidPlayer.I.transform.position;
            return hs.PlotIds.Where(hs.IsFree).Select(hs.Plot).OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).FirstOrDefault();
        }

        IEnumerator ElevationChecks()
        {
            if (string.IsNullOrEmpty(SidSave.Arg("-sidneyHouseElevationPlots"))) yield break;
            var hs = SidHousing.I;
            foreach (var shared in SidHouseSecurity.Houses.ToArray())
            {
                var plot = hs.Plot(shared.house.plotId); var type = hs.Type(shared.house.type);
                yield return Until(() => SidHouseSession.ExteriorRoot(plot.id), 15);
                var root = SidHouseSession.ExteriorRoot(plot.id); var support = SidHouseGrounding.Measure(plot, type);
                Check(root && Mathf.Abs(root.position.y - support.baseY) < .005f, "local and visiting exteriors use the same terrain elevation on " + plot.id);
                Check(Mathf.Abs(SidHouseSession.DoorPosition(shared.Id).y - (support.baseY + type.deckTop + 1)) < .005f,
                    "online door interaction follows the visible house elevation");
                var ctx = SidHouseSession.Context(shared.Id);
                Check(ctx != null && ctx.frame.position.y < -20, "the online interior floor remains isolated from the terrain");
            }
            Check(hs.TestEnter(), "enter the owned online house through its real door");
            yield return Until(() => hs.InsideHouse && SidGame.I.Mode == SidGame.GameMode.Play, 15); Check(hs.InsideHouse, "online player reaches the correct interior");
            Check(hs.TestExit(), "leave the owned online house through its real exit");
            yield return Until(() => !hs.InsideHouse && SidGame.I.Mode == SidGame.GameMode.Play, 15);
            Check(!hs.InsideHouse && SidPlayer.I.transform.position.y > -2, "online player exits onto outdoor ground");
            yield return SidHouseElevationAudit.Capture(Path.Combine(dir, role + "-elevation"), "owned-house", hs.Mine.root.transform);
        }

        IEnumerator MailboxFrontageChecks()
        {
            var requested = SidSave.Arg("-sidneyMailboxPlots");
            if (string.IsNullOrEmpty(requested)) yield break;
            foreach (var id in requested.Split(','))
                yield return SidMailboxCreationAudit.CaptureAuthoredFrontage(SidHousing.I, id, Path.Combine(dir, role + "-mailboxes"), Check);
        }

        IEnumerator HomeHostRoutine()
        {
            var hs = SidHousing.I;
            yield return Until(() => hs.Online, 20); Check(waited, "housing follows the online town");
            yield return Until(() => hs.Mine != null && SidHouseSecurity.Own != null, 45);
            Check(waited && !hs.Choosing, "a home is assigned and published without a lot chooser");
            var lot = hs.Mine?.plot;
            if (TwoLot && lot != null)
            {
                var design = hs.Type(TwoLotType);
                SidSave.State.ownedHouseDesigns.Add(design.id);
                hs.Renovate(design, null);
                yield return Until(() => !hs.Building && SidHouseSecurity.Own?.house.type == design.id, 45);
                Check(waited, "the equipped two-lot design was published");
                SidGame.I.SaveNow(false);
            }
            Check(!hs.PlotIds.Any(hs.IsFree), "once chosen, every other lot has a neighbour's house");
            Check(hs.PlotIds.All(hs.HouseStands), "no lot looks empty");
            if (TwoLot) PartnerTaken(hs, lot?.id, "our");
            NpcTownChecks(hs, "after we built");
            yield return ElevationChecks();
            yield return MailboxFrontageChecks();
            Event("built on " + lot?.id);
            File.WriteAllText(Path.Combine(dir, "host-built.txt"), lot?.id ?? "");
            // the visitor arrives and chooses: their choosing never opens lots on our screen
            float give = Time.unscaledTime + 180; bool opened = false;
            while (SidHouseSecurity.Houses.Count() < 2 && Time.unscaledTime < give) { opened |= hs.PlotIds.Any(hs.IsFree); yield return null; }
            Check(SidHouseSecurity.Houses.Count() == 2, "the visitor's house arrived");
            Check(!opened, "a visitor choosing never opened lots on our screen");
            var theirs = SidHouseSecurity.Houses.FirstOrDefault(h => h.client != SidNetPlayer.Local.OwnerClientId);
            string theirLot = theirs?.house.plotId;
            Check(theirLot != null && theirLot != lot?.id, "the visitor got a lot of their own (" + theirLot + ")");
            if (TwoLot) { yield return new WaitForSecondsRealtime(1); PartnerTaken(hs, theirLot, "the visitor's"); }
            yield return ElevationChecks();
            yield return Until(() => SidHouseSecurity.Houses.Count() == 1, 120); Check(waited, "the visitor's house left with them");
            yield return new WaitForSecondsRealtime(1);
            Check(theirLot != null && hs.HouseStands(theirLot) && !SidHouseSecurity.HasOtherHouse(theirLot) && !hs.IsFree(theirLot), "a neighbour's house is back on the visitor's lot");
            if (theirLot != null) NpcBack(hs, theirLot, "the visitor");
            NpcTownChecks(hs, "the visitor left");
            Check(!hs.PlotIds.Any(hs.IsFree), "still no empty lot");
            float until = Time.unscaledTime + 15;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        IEnumerator HomeGuestRoutine()
        {
            var hs = SidHousing.I;
            yield return Until(() => hs.Online, 20); Check(waited, "housing follows the online town");
            var saved = JsonUtility.FromJson<SidState>(SidHouseSecurity.SaveJson(SidSave.State));
            string home = saved.houses.Count > 0 ? saved.houses[0].plotId : null;
            // SH-046: a home only ever placed in someone else's town has no lot in ours: it waits in the save for one
            bool waiting = saved.houses.Count == 0;
            Check(waiting ? saved.unplacedHome != null : hs.Owned != null && !string.IsNullOrEmpty(home), waiting ? "our home came along (no lot of its own yet)" : "our saved house came along (home on " + home + ")");
            yield return Until(() => hs.Mine != null && SidHouseSecurity.Own != null, 45);
            Check(waited && !hs.Choosing, "the visitor receives a lot automatically");
            Check(hs.Mine != null && Vector3.Distance(SidPlayer.I.transform.position, hs.Mine.outside.position) < 2,
                "the visitor arrives at the assigned front door");
            if (hs.Owned == null) yield break;
            yield return Until(() => SidHouseSecurity.Houses.Any(h => h.client == 0), 30); Check(waited, "the host's house is in town");
            string hostLot = SidHouseSecurity.Houses.FirstOrDefault(h => h.client == 0)?.house.plotId;
            Check(!string.IsNullOrEmpty(hostLot) && hostLot != hs.Owned.plotId, "host and guest have separate lots");
            Check(!hs.IsFree(hostLot) && hs.HouseStands(hostLot), "the host's lot shows their house, not a free lot");
            // ask the host for it anyway, and for a lot where not every cottage fits: both refused
            bool? answer = null;
            SidNetPlayer.Local.ClaimPlot(SidHouseSecurity.Ask(ok => answer = ok), hostLot);
            yield return Until(() => answer.HasValue, 15);
            Check(answer == false, "the host refuses a lot another player holds");
            if (TwoLot)
            {
                // the host's two-lot house takes the lot next door as well: on our screen too, and the host won't give it to us
                PartnerTaken(hs, hostLot, "the host's");
                var partner = hs.Plot(hs.Plot(hostLot)?.partner);
                answer = null;
                if (partner != null) SidNetPlayer.Local.ClaimPlot(SidHouseSecurity.Ask(ok => answer = ok), partner.id);
                yield return Until(() => answer.HasValue, 15);
                Check(answer == false, "the host refuses the lot next to its two-lot house (" + partner?.id + ")");
            }
            var narrow = hs.plots.FirstOrDefault(p => p.frame && p.arrive && !hs.OnlinePlot(p));
            if (narrow != null)
            {
                answer = null;
                SidNetPlayer.Local.ClaimPlot(SidHouseSecurity.Ask(ok => answer = ok), narrow.id);
                yield return Until(() => answer.HasValue, 15);
                Check(answer == false, "the host refuses a lot where not every house fits (" + narrow.id + ")");
            }
            int items = hs.Owned.items.Count; string type = hs.Owned.type;
            var lot = hs.Mine?.plot;
            Check(SidHouseSecurity.Own?.house.plotId == lot?.id && hs.Mine != null && hs.Mine.plot == lot, "our own house moved onto " + lot?.id + " for this visit");
            Check(hs.Owned.type == type && hs.HouseContext != null && hs.HouseContext.items.Count == items, "the same house with the same furniture (" + items + " pieces)");
            if (TwoLot) PartnerTaken(hs, lot?.id, "our");
            yield return ElevationChecks();
            saved = JsonUtility.FromJson<SidState>(SidHouseSecurity.SaveJson(SidSave.State));
            if (waiting) Check(saved.houses.Count == 0 && saved.unplacedHome != null && saved.unplacedHome.items.Count == items, "the save keeps our home for our own town, without this town's lot");
            else Check(saved.houses.Count == 1 && saved.houses[0].plotId == home && saved.activeHome == home, "the save keeps our own town's lot");
            Check(!hs.PlotIds.Any(hs.IsFree), "once chosen, every other lot has a neighbour's house");
            Check(hs.NpcStanding(hostLot) == null && hs.NpcStanding(lot?.id) == null, "no NPC house on the host's lot or ours");
            NpcTownChecks(hs, "after we built");
            yield return new WaitForSecondsRealtime(5);
            yield return MailboxFrontageChecks();
            // (npchomes: stay until the third player's house stands too, so the host sees three at once)
            if (System.Environment.GetCommandLineArgs().Contains("-sidneyOnlineNpcStay"))
            {
                yield return Until(() => SidHouseSecurity.Houses.Count() >= 3, 120);
                yield return new WaitForSecondsRealtime(3);
                NpcTownChecks(hs, "three players' houses in town");
            }
            Event("leaving the town");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession && !hs.Online, 20); Check(waited, "back in our own town");
            yield return new WaitForSecondsRealtime(1);
            if (waiting)
            {
                saved = JsonUtility.FromJson<SidState>(SidHouseSecurity.SaveJson(SidSave.State));
                Check(hs.Owned == null && saved.unplacedHome != null && saved.unplacedHome.type == type && saved.unplacedHome.items.Count == items, "our home waits for a lot in our own town, with all its furniture");
                yield break;
            }
            Check(hs.Owned.plotId == home && hs.Mine != null && hs.Mine.plot.id == home && SidSave.State.activeHome == home, "our house is back on our own lot (" + home + ")");
            Check(hs.HouseContext != null && hs.HouseContext.items.Count == items, "with all its furniture");
            Check(hs.ResidentCount > 0, "our own neighbourhood is back");
        }
    }
}
