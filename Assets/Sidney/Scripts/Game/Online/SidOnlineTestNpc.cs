using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The NPC placeholder houses in an online town (Tools/test_online_on_d.ps1 -Scenario npchomes, and the NPC
    /// lines of the homes scenarios): every lot that has an NPC design and no player shows that design, on every screen; a
    /// player's house replaces it the moment the player has built (the host's lot, the visitor's, the third player's), and
    /// it comes back when they leave.  npchost builds first, then watches the visitor (homeguest, a copy of its save) and a
    /// third player (npcthird, a new life) come, build and go; npcthird checks the open lots while it chooses, then builds.
    /// Every client writes the NPC plan digest it plays with (the host refuses a different one at the door).</summary>
    public partial class SidOnlineTest
    {
        /// <summary>One line: every NPC lot shows its planned design unless a player's house stands there (then no NPC house
        /// at all), the lot's own town house never shows on an NPC lot, and no NPC house stands twice.</summary>
        void NpcTownChecks(SidHousing hs, string when)
        {
            var plan = hs.NpcPlan;
            if (plan.Count == 0) { Check(false, when + ": the town has NPC lots"); return; }
            int shown = 0, players = 0, open = 0, wrong = 0, town = 0;
            var bad = new List<string>();
            foreach (var kv in plan)
            {
                var p = hs.Plot(kv.Key); var standing = hs.NpcStanding(kv.Key);
                if (p.existingHouse && p.existingHouse.activeSelf) { town++; bad.Add(p.id + " town house"); }
                bool player = hs.Mine != null && hs.Mine.plot == p || SidHouseSecurity.HasOtherHouse(p.id) || hs.CoveredBy(p) != null;
                bool choosing = hs.Choosing && hs.OnlinePlot(p);
                if (player || choosing)
                {
                    if (player) players++; else open++;
                    if (standing != null) { wrong++; bad.Add(p.id + " NPC beside a player / on an open lot"); }
                    continue;
                }
                if (standing == kv.Value) shown++; else { wrong++; bad.Add(p.id + " shows " + (standing != null ? standing.id : "nothing") + " not " + kv.Value.id); }
            }
            var runtime = SidHousing.I.transform.Find("Housing (runtime)");
            int roots = runtime ? runtime.Cast<Transform>().Count(t => t.gameObject.activeSelf && t.name.StartsWith(SidHousing.NpcHousePrefix, System.StringComparison.Ordinal)) : -1;
            Check(wrong == 0 && town == 0 && roots == shown,
                when + ": every free NPC lot shows its planned design (" + shown + " NPC houses, " + roots + " standing, " + players + " player lots, " + open + " open lots, plan "
                + hs.NpcSignature + ")" + (bad.Count > 0 ? " — " + string.Join(", ", bad.Take(6)) : ""));
        }

        /// <summary>After a player's house went from this lot: its NPC design is back (or, a lot without one, a house).</summary>
        void NpcBack(SidHousing hs, string lot, string who)
        {
            var plan = hs.NpcPlan;
            if (plan.TryGetValue(lot ?? "", out var design))
                Check(hs.NpcStanding(lot) == design && !SidHouseSecurity.HasOtherHouse(lot) && !hs.IsFree(lot), who + "'s lot " + lot + " shows its NPC house again (" + design.label + ")");
            else Check(hs.HouseStands(lot) && !hs.IsFree(lot), who + "'s lot " + lot + " (no NPC design) shows its own house again");
        }

        IEnumerator NpcHostRoutine()
        {
            var hs = SidHousing.I;
            yield return Until(() => hs.Online, 20); Check(waited, "housing follows the online town");
            Event("npc plan " + hs.NpcSignature + " (" + hs.NpcPlan.Count + " lots)");
            File.WriteAllText(Path.Combine(dir, role + "-npcplan.txt"), hs.NpcSignature);
            NpcTownChecks(hs, "while we choose");
            var lot = NearestNpcLot(hs);
            Check(lot != null && hs.TestClaim(lot.id, ""), "asked the host for " + lot?.id + " (an NPC lot: its NPC house goes, ours stands)");
            yield return Until(() => SidHouseSecurity.Own != null && !hs.Building, 30); Check(waited, "our house stands on " + lot?.id);
            yield return new WaitForSecondsRealtime(0.5f);
            Check(hs.NpcStanding(lot?.id) == null && hs.Mine != null && hs.Mine.plot == lot, "our house replaced the NPC house on " + lot?.id);
            NpcTownChecks(hs, "after we built");
            File.WriteAllText(Path.Combine(dir, "host-built.txt"), lot?.id ?? "");
            // the visitor and the third player come, build and go, in any order: watch their lots
            var seenLots = new Dictionary<string, string>();       // lot → who
            var gone = new HashSet<string>();
            int beside = 0, frames = 0; float until = Time.unscaledTime + 300;
            bool checkedFull = false;
            while (Time.unscaledTime < until)
            {
                foreach (var h in SidHouseSecurity.Houses)
                {
                    if (h.client == SidNetPlayer.Local.OwnerClientId) continue;
                    if (!seenLots.ContainsKey(h.house.plotId)) { seenLots[h.house.plotId] = h.name; Event(h.name + " built on " + h.house.plotId); }
                    frames++;
                    if (hs.NpcStanding(h.house.plotId) != null) beside++;
                }
                if (!checkedFull && SidHouseSecurity.Houses.Count() == 3)
                {
                    checkedFull = true;
                    yield return new WaitForSecondsRealtime(1);
                    NpcTownChecks(hs, "three players' houses in town");
                }
                foreach (var kv in seenLots.ToList())
                    if (!gone.Contains(kv.Key) && !SidHouseSecurity.Houses.Any(h => h.house.plotId == kv.Key))
                    {
                        gone.Add(kv.Key);
                        yield return new WaitForSecondsRealtime(1);
                        NpcBack(hs, kv.Key, kv.Value);
                        NpcTownChecks(hs, kv.Value + " left");
                    }
                if (seenLots.Count >= 2 && gone.Count == seenLots.Count) break;
                yield return null;
            }
            Check(seenLots.Count >= 2, "two other players built in town (" + string.Join(", ", seenLots.Select(kv => kv.Value + " on " + kv.Key)) + ")");
            Check(checkedFull, "three players' houses stood in town at once");
            Check(beside == 0, "no NPC house ever stood on another player's lot (" + frames + " frames watched)");
            Check(gone.Count == seenLots.Count, "every other player left and their lots took their NPC houses back");
            float wait = Time.unscaledTime + 15;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < wait) yield return null;
        }

        /// <summary>A new life joining a town with two players in it: while we choose, the lots players can live on stand
        /// open on our screen only (no NPC house there), the other players' lots show their houses, the rest their NPC
        /// designs; we build on a lot that showed an NPC house to everyone else, check, and leave.</summary>
        IEnumerator NpcThirdRoutine()
        {
            var hs = SidHousing.I;
            yield return Until(() => hs.Online, 20); Check(waited, "housing follows the online town");
            Event("npc plan " + hs.NpcSignature + " (" + hs.NpcPlan.Count + " lots)");
            File.WriteAllText(Path.Combine(dir, role + "-npcplan.txt"), hs.NpcSignature);
            Check(hs.Choosing && hs.Owned == null, "a new life chooses its first lot in town");
            yield return Until(() => SidHouseSecurity.Houses.Count() >= 1, 30);
            yield return new WaitForSecondsRealtime(1);
            NpcTownChecks(hs, "while we choose");
            foreach (var h in SidHouseSecurity.Houses)
                Check(hs.NpcStanding(h.house.plotId) == null && !hs.IsFree(h.house.plotId) && hs.HouseStands(h.house.plotId), h.name + "'s lot " + h.house.plotId + " shows their house, not an NPC house");
            var lot = NearestNpcLot(hs);
            Check(lot != null && hs.TestClaim(lot.id, ""), "asked the host for " + lot?.id);
            yield return Until(() => SidHouseSecurity.Own != null && !hs.Building, 30); Check(waited, "our house stands on " + lot?.id);
            yield return new WaitForSecondsRealtime(1);
            NpcTownChecks(hs, "after we built");
            yield return Until(() => SidHouseSecurity.Houses.Count() >= 3, 120);
            yield return new WaitForSecondsRealtime(4);
            NpcTownChecks(hs, "three players' houses in town");
            Event("leaving the town");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession && !hs.Online, 20); Check(waited, "back in our own town");
        }

        /// <summary>The nearest free lot that shows an NPC house to everyone else.</summary>
        static SidHousePlot NearestNpcLot(SidHousing hs)
        {
            var me = SidPlayer.I.transform.position;
            return hs.PlotIds.Where(hs.IsFree).Select(hs.Plot).Where(p => hs.NpcType(p) != null)
                .OrderBy(p => Vector2.Distance(p.center, new Vector2(me.x, me.z))).FirstOrDefault() ?? NearestFreeLot(hs);
        }
    }
}
