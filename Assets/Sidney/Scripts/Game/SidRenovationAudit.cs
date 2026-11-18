using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in checks for buying a house once you have one (-sidneyRenovationAudit folder, with an isolated
    /// -sidneySaveDir).  The bug: after your first home every other lot of your town has a neighbour, so a player with
    /// thousands of coins could never buy any of the houses on offer.  Now Harbour Homes Realty and the flyer in your
    /// mailbox open the house chooser on your own lot: a dearer house goes up for the difference, a two-lot house buys
    /// out the neighbour next door, a smaller one is free, and the furniture stays.  Also checks the Harbour Office's
    /// house offers (SidHouseOffers): hidden houses leave the chooser, withdrawn ones can't be bought.</summary>
    public sealed class SidRenovationAudit : MonoBehaviour
    {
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
            if (SidSave.Arg("-sidneyRenovationAudit") != null && SidSave.Arg("-sidneySaveDir") != null && !FindAnyObjectByType<SidRenovationAudit>())
                new GameObject("Renovation checks").AddComponent<SidRenovationAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyRenovationAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message + (type == LogType.Exception ? " | " + stack.Split('\n').FirstOrDefault() : ""));
        }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Info(string line) => Write("INFO " + line);
        IEnumerator Until(System.Func<bool> predicate, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(360);
            if (!finished) { Check(false, "renovation checks complete within six minutes"); Finish(); }
        }
        void Finish()
        {
            if (finished) return;
            finished = true;
            SidHouseOffers.TestSet(null);
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
        int HomesInTown() => FindObjectsByType<SidStore>(FindObjectsSortMode.None).Count(st => st.kind == SidStore.Kind.Home);
        static D Offers(params (string id, string status)[] o) { var d = new D(); foreach (var x in o) d[x.id] = x.status; return d; }

        IEnumerator CloseWindow()
        {
            if (Game.Mode == SidGame.GameMode.Window) SidWindows.CloseTop();
            yield return Until(() => Playing, 3);
        }

        /// <summary>The real chooser: open it on your lot, pick the house, press Buy, wait for the build to finish.</summary>
        IEnumerator Renovate(SidHouseType t)
        {
            if (!SidHousingClaim.OpenRenovation(Housing)) { Info("the chooser didn't open for " + t.label); yield break; }
            var c = SidHousingClaim.Current;
            if (!c.TestSelect(t.id) || !c.TestConfirm())
            {
                Info(t.label + " couldn't be bought in the chooser");
                c.Abort(); yield return Until(() => !SidHousingClaim.IsOpen && Playing, 3);
                yield break;
            }
            yield return Until(() => Housing.Building, 2);
            yield return Until(() => Playing && !Housing.Building && Housing.Mine != null && !Housing.Mine.rising, 20);
            yield return new WaitForSecondsRealtime(0.5f);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            if (!Housing || !Housing.Ready) { Check(false, "housing is installed"); Finish(); yield break; }

            if (Game.Started) { Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1); }
            Game.NewGame("Renovation test", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing);
            Check(Playing && Housing.Neighborhood, "a new life starts in its own neighbourhood");
            if (!Playing) { Finish(); yield break; }
            SidWorld.I.clockRunning = false;
            var s = SidSave.State;
            yield return new WaitForSecondsRealtime(1);

            // a lot whose house can grow into a two-lot house later (Hydrangea House takes the lot next door too)
            var big = Housing.Type("house2");
            var lot = Housing.plots.FirstOrDefault(p => big != null && Housing.IsFree(p.id) && p.types.Contains(big.id) && p.Pairs(big) && Housing.Plot(p.partner) != null
                && Housing.TypesFor(p).Count(t => t.lots < 2) >= 2)
                ?? Housing.plots.FirstOrDefault(p => Housing.IsFree(p.id) && Housing.TypesFor(p).Count(t => t.lots < 2) >= 2);
            Check(lot != null, "a free lot with a choice of houses (" + lot?.id + ", " + (lot != null ? string.Join("/", lot.types) : "-") + ")");
            if (lot == null) { Finish(); yield break; }
            var small = Housing.TypesFor(lot).Where(t => t.lots < 2).OrderBy(t => t.Cost).ThenBy(t => t.id).ToList();
            var first = small[0];

            // ---- the Harbour Office's offers: a hidden house leaves the chooser; the welcome deed moves to the cheapest house for sale
            SidHouseOffers.TestSet(Offers((first.id, "hidden"), (small[1].id, "withdrawn")));
            Check(!Housing.ChooserTypes(lot).Contains(first) && Housing.ChooserTypes(lot).Contains(small[1]), "hidden: " + first.label + " leaves the chooser; withdrawn: " + small[1].label + " stays listed");
            var deed = Housing.TypesFor(lot).Where(t => SidHouseOffers.ForSale(t.id)).OrderBy(t => t.Cost).FirstOrDefault();
            Check(deed != null && deed != first && deed != small[1] && Housing.CostFor(deed, lot) == 0, "the welcome deed covers the cheapest house still for sale (" + deed?.label + ")");
            Game.Interact(Housing.View(lot).prompt); yield return Until(() => SidHousingClaim.IsOpen, 3);
            var claim = SidHousingClaim.Current;
            Check(claim && !claim.TestListed.Contains(first.id) && claim.TestSelect(small[1].id) && !claim.TestConfirm(), "the first-home chooser hides " + first.label + " and won't sell the withdrawn " + small[1].label);
            if (claim) { claim.Abort(); yield return Until(() => !SidHousingClaim.IsOpen && Playing, 3); }
            SidHouseOffers.TestSet(null);
            Check(Housing.Owned == null && Housing.IsFree(lot.id), "nothing was bought");

            // ---- first home: the neighbourhood moves into every other lot (this is where buying used to stop)
            Check(Housing.TestClaim(lot.id, first.id), "first home: a " + first.label + " on " + lot.label);
            yield return Until(() => Playing && Housing.Mine != null && !Housing.Mine.rising, 10);
            Check(Housing.Mine != null && Housing.Owned.type == first.id, "the house stands");
            int freeLots = Housing.plots.Count(p => Housing.IsFree(p.id));
            Check(freeLots == 0 && s.neighborhoodPopulated, "every other lot has a neighbour now (free lots: " + freeLots + ")");
            s.coins = 5050;
            int neighbours = s.neighbors.Count, pieces = Housing.Owned.items.Count;
            Info("coins 5050, neighbours " + neighbours + ", furniture " + pieces);
            Check(Housing.CanRenovate && Housing.RenovationTypes(lot).Count(t => t != Housing.Mine.type) > 0, "other houses can go up on your lot (" + string.Join("/", Housing.RenovationTypes(lot).Select(t => t.id)) + ")");

            // ---- the ways in: your mailbox's flyer and Harbour Homes Realty
            SidWindows.Mailbox();
            Check(Game.Mode == SidGame.GameMode.Window, "your mailbox has a Harbour Homes Realty flyer with Browse houses");
            yield return CloseWindow();
            SidShops.Realty();
            Check(Game.Mode == SidGame.GameMode.Window, "Harbour Homes Realty offers to show you the houses");
            yield return CloseWindow();

            // ---- look and cancel: your house steps aside for the preview and comes back
            Check(SidHousingClaim.OpenRenovation(Housing), "the chooser opens on your own lot");
            claim = SidHousingClaim.Current;
            Check(claim && claim.Renovating && claim.TestListed.Contains(first.id) && claim.TestListed.Count > 1, "it lists your house and the others (" + (claim ? string.Join("/", claim.TestListed) : "-") + ")");
            Check(Housing.Mine.root && !Housing.Mine.root.activeSelf, "your house steps aside while the preview stands in its place");
            Check(claim && claim.TestSelect(first.id) && !claim.TestConfirm(), "your own house isn't for sale to you");
            if (claim) { claim.Abort(); yield return Until(() => !SidHousingClaim.IsOpen && Playing, 3); }
            Check(Housing.Mine.root && Housing.Mine.root.activeSelf && Housing.Owned.type == first.id && s.coins == 5050, "cancel: your house is back, nothing paid");

            // ---- buy a dearer house: pay the difference, keep the furniture, the neighbours stay
            var dearer = Housing.RenovationTypes(lot).Where(t => t.lots < 2 && t.Cost > first.Cost && t.interior == first.interior).OrderBy(t => t.Cost).FirstOrDefault()
                ?? Housing.RenovationTypes(lot).Where(t => t.lots < 2 && t.Cost > first.Cost).OrderBy(t => t.Cost).FirstOrDefault();
            Check(dearer != null, "a dearer house fits (" + dearer?.label + ")");
            if (dearer == null) { Finish(); yield break; }
            int expect = 5050 - (dearer.Cost - first.Cost);
            yield return Renovate(dearer);
            Check(Housing.Owned.type == dearer.id && Housing.Mine != null && Housing.Mine.type == dearer && Housing.Mine.plot == lot, "bought: a " + dearer.label + " stands on " + lot.label);
            Check(s.coins == expect, "paid only the difference (" + s.coins + " coins left, expected " + expect + ")");
            Check(dearer.interior != first.interior || Housing.Owned.items.Count == pieces, "the furniture came along (" + Housing.Owned.items.Count + " of " + pieces + ")");
            Check(s.houses.Count == 1 && SidHomes.All.Count == 1 && HomesInTown() == 1, "still exactly one home (" + s.houses.Count + " saved, " + HomesInTown() + " in town)");
            Check(s.neighbors.Count == neighbours && s.activeHome == lot.id, "the neighbours and your home spot are unchanged");
            Check(Housing.TestEnter(), "the new front door opens");
            yield return Until(() => Playing && Housing.InsideHouse, 6);
            Check(Housing.InsideHouse, "inside the new house");
            Check(Housing.TestExit(), "and back out"); yield return Until(() => Playing && !Housing.InsideHouse, 6);

            // ---- the Harbour Office withdraws one house and hides another while the chooser is open
            Check(SidHousingClaim.OpenRenovation(Housing), "the chooser opens again");
            claim = SidHousingClaim.Current;
            var other = Housing.RenovationTypes(lot).FirstOrDefault(t => t != dearer && t.lots < 2 && t != first);
            if (claim && other != null)
            {
                SidHouseOffers.TestSet(Offers((first.id, "withdrawn"), (other.id, "hidden")));
                yield return null;
                Check(!claim.TestListed.Contains(other.id) && claim.TestListed.Contains(first.id), "the list follows the office: " + other.label + " hidden, " + first.label + " still listed");
                Check(claim.TestSelect(first.id) && !claim.TestConfirm(), "a withdrawn house can't be bought");
                Check(Housing.Owned.type == dearer.id && s.coins == expect, "nothing changed");
            }
            else Info("only one other house fits here: offer changes while open not checked");
            if (claim) { claim.Abort(); yield return Until(() => !SidHousingClaim.IsOpen && Playing, 3); }
            SidHouseOffers.TestSet(null);

            // ---- a two-lot house: the neighbour next door sells up; a smaller house later gives their lot back
            var partner = big != null && lot.Pairs(big) ? Housing.Plot(lot.partner) : null;
            if (partner != null && Housing.RenovationTypes(lot).Contains(big))
            {
                Check(Housing.Availability(partner.id) == SidHousing.PlotAvailability.ResidentHome, "a neighbour lives next door on " + partner.label);
                int coins = s.coins, cost = Housing.CostFor(big, lot);
                yield return Renovate(big);
                Check(Housing.Owned.type == big.id && Housing.Mine != null && Housing.Mine.type == big, "bought: a " + big.label + " across both lots");
                Check(s.coins == coins - cost && cost == big.Cost - dearer.Cost, "paid the difference (" + cost + ")");
                Check(Housing.CoveredBy(partner) == lot && Housing.Availability(partner.id) == SidHousing.PlotAvailability.PlayerHome && !s.neighbors.Exists(n => n.plotId == partner.id),
                    "the lot next door is part of your house; its neighbour moved away");
                Check(Housing.NpcStanding(partner.id) == null && !(partner.existingHouse && partner.existingHouse.activeSelf), "no other house stands inside yours");
                Check(s.neighbors.Count == neighbours - 1 && HomesInTown() == 1, "one neighbour fewer, still one home");
                coins = s.coins;
                yield return Renovate(first);
                Check(Housing.Owned.type == first.id && s.coins == coins, "back to a " + first.label + ": a smaller house is free");
                Check(Housing.CoveredBy(partner) == null && Housing.Availability(partner.id) == SidHousing.PlotAvailability.ResidentHome && s.neighbors.Count == neighbours,
                    "the lot next door gets a neighbour again");
            }
            else Info("no two-lot house fits " + lot.label + ": the two-lot purchase isn't checked");

            // ---- it's in the save
            Game.SaveNow(false);
            var saved = SidSave.PeekSave();
            Check(saved != null && saved.houses.Count == 1 && saved.houses[0].type == Housing.Owned.type && saved.coins == s.coins, "the save has the new house and the coins left");
            Finish();
        }
    }
}
