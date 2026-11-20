using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The shared-boat routine of the online test (Tools/test_online_on_d.ps1 -Scenario boats): three or four players (host,
    /// visitor, third, fourth) each unlock boat driving on their own, get their own boat at the wharf, climb in together and
    /// drive at the same moment, each their own way.  Every machine checks that it sees the other three boats at their own
    /// berths, with their captains at the helm, gliding where their owners drive, never on land, and that the captains
    /// are back on foot once they climb out.  Everyone waits for the others before leaving.</summary>
    public partial class SidOnlineTest
    {
        static readonly string[] AllBoatRoles = { "host", "visitor", "third", "fourth" };
        /// <summary>-sidneyOnlineTestPlayers N: how many copies play (3 by default, at most 4).</summary>
        int BoatPlayers => Mathf.Clamp(int.TryParse(Arg("-sidneyOnlineTestPlayers"), out var n) ? n : 3, 2, 4);
        string[] BoatRoles => AllBoatRoles.Take(BoatPlayers).ToArray();

        void BoatMarker(string tag) { try { File.WriteAllText(Path.Combine(dir, role + "-boat-" + tag + ".txt"), "x"); } catch { } }
        bool BoatAll(string tag) => BoatRoles.All(r => File.Exists(Path.Combine(dir, r + "-boat-" + tag + ".txt")));

        IEnumerator BoatRoutine()
        {
            int others = BoatPlayers - 1;
            // ---- unlock: Hal's chat when he is at his counter, otherwise the call its end makes
            var hal = SidNPC.All.FirstOrDefault(n => n.person != null && n.person.id == "hal");
            Event("Hal " + (hal ? (SidDialogue.HasServices(hal) ? "is at his counter" : "is not at his counter") : "is not here"));
            Check(!SidSave.State.boatDriving, "a fresh player starts without boat driving");
            if (hal && SidDialogue.HasServices(hal)) { SidDialogue.Open(hal); yield return new WaitForSecondsRealtime(0.5f); SidDialogue.Close(); }
            else SidPlayerBoat.Unlock();
            yield return Until(() => SidPlayerBoat.Mine, 30);
            Check(waited && SidSave.State.boatDriving, "our own boat is unlocked and floating");
            var mine = SidPlayerBoat.Mine;
            if (!mine) { yield break; }
            Check(mine.OnOpenWater, "our boat floats on open water");

            // ---- everyone's boat is shown here, each at its own berth
            yield return Until(() => SidNetBoats.CopyCount >= others, 420);
            Check(waited, "we see the other " + others + " boats (" + SidNetBoats.CopyCount + " shown)");
            yield return new WaitForSecondsRealtime(4);                    // room for the one that moors second to move over
            var peers = SidNetPlayer.All.Where(p => p && p.IsSpawned && !p.IsOwner && p.HasBoat).ToList();
            Check(peers.Count == others, "every other player has published a boat (" + peers.Count + ")");
            var spots = peers.Select(p => SidNetBoats.CopyOf(p.OwnerClientId)).Where(b => b).Select(b => b.transform.position).Concat(new[] { mine.transform.position }).ToList();
            float closest = float.MaxValue;
            for (int i = 0; i < spots.Count; i++) for (int j = i + 1; j < spots.Count; j++) { var d = spots[i] - spots[j]; d.y = 0; closest = Mathf.Min(closest, d.magnitude); }
            Check(spots.Count == BoatPlayers && closest > 2.5f, "all " + spots.Count + " boats float at their own berths (closest pair " + closest.ToString("F1") + " m)");
            // nobody else can take our helm: a friend's boat has no door
            foreach (var p in peers)
            {
                var copy = SidNetBoats.CopyOf(p.OwnerClientId);
                Check(copy && copy.Remote && !copy.GetComponentInChildren<SidInteractable>(true), p.PlayerName + "'s boat has no door for us: only its owner drives it");
            }
            BoatMarker("berthed");
            yield return Until(() => BoatAll("berthed"), 240);

            // ---- all aboard together
            SidPlayer.I.frozen = false;
            SidPlayer.I.Teleport(mine.HelmSeat.position + Vector3.up * 0.1f, 90); Physics.SyncTransforms();
            yield return new WaitForSecondsRealtime(0.5f);
            mine.Use();
            yield return Until(() => SidPlayer.I.Aboard == mine, 5);
            Check(waited, "we are at the helm of our own boat");
            yield return Until(() => SidNetPlayer.All.Count(p => p && p.IsSpawned && !p.IsOwner && p.BoatInfo.aboard != 0) >= others, 120);
            Check(waited, "we see every other captain at the helm (" + SidNetPlayer.All.Count(p => p && p.IsSpawned && !p.IsOwner && p.BoatInfo.aboard != 0) + ")");
            yield return new WaitForSecondsRealtime(2);
            foreach (var p in peers)
            {
                var copy = SidNetBoats.CopyOf(p.OwnerClientId);
                Check(copy && p.Avatar && p.Avatar.transform.IsChildOf(copy.HelmSeat), p.PlayerName + " is shown sitting at the helm of " + p.PlayerName + "'s boat");
            }
            BoatMarker("aboard");
            yield return Until(() => BoatAll("aboard"), 120);

            // ---- all drive at once, each their own way (host straight on, visitor circling, third out and back, fourth wide arcs)
            var before = peers.ToDictionary(p => p.OwnerClientId, p => SidNetBoats.CopyOf(p.OwnerClientId) ? SidNetBoats.CopyOf(p.OwnerClientId).transform.position : Vector3.zero);
            var start = mine.transform.position;
            bool wet = true; float maxLag = 0, farthest = 0; int frames = 0; float until = Time.unscaledTime + 16f;
            while (Time.unscaledTime < until)
            {
                float t = until - Time.unscaledTime;
                switch (role)
                {
                    case "host": mine.TestDrive(1, 0, 0.5f); break;
                    case "visitor": mine.TestDrive(1, 1, 0.5f); break;
                    case "third": mine.TestDrive(t > 8 ? 1 : -1, 0, 0.5f); break;
                    default: mine.TestDrive(0.8f, Mathf.Sin(Time.unscaledTime * 0.5f), 0.5f); break;
                }
                wet &= mine.OnOpenWater; frames++; farthest = Mathf.Max(farthest, Vector3.Distance(start, mine.transform.position));
                foreach (var p in peers)
                {
                    var copy = SidNetBoats.CopyOf(p.OwnerClientId);
                    if (copy) maxLag = Mathf.Max(maxLag, Vector3.Distance(copy.transform.position, p.BoatInfo.pos));
                }
                yield return null;
            }
            Check(wet, "our boat stayed on open water for " + frames + " frames of driving (never on land, a dock or another boat)");
            Check(farthest > 4f, "our boat drove " + farthest.ToString("F1") + " m away from its berth");
            Check(maxLag < 8f, "the other boats on our screen kept up with their owners (largest gap " + maxLag.ToString("F1") + " m)");
            foreach (var p in peers)
            {
                var copy = SidNetBoats.CopyOf(p.OwnerClientId);
                Check(copy && Vector3.Distance(copy.transform.position, before[p.OwnerClientId]) > 1.5f, p.PlayerName + "'s boat moved on our screen");
            }
            mine.TestDrive(-1, 0, 4f);
            yield return Until(() => Mathf.Abs(mine.Speed) < 0.6f, 8);
            mine.TestDrive(0, 0, 0.1f);
            yield return new WaitForSecondsRealtime(1.5f);
            foreach (var p in peers)
            {
                var copy = SidNetBoats.CopyOf(p.OwnerClientId);
                if (copy) Check(Vector3.Distance(copy.transform.position, p.BoatInfo.pos) < 1.5f, p.PlayerName + "'s boat on our screen is where its owner left it");
            }
            BoatMarker("driven");
            yield return Until(() => BoatAll("driven"), 120);

            // ---- everyone climbs out
            mine.TestLeave();
            yield return new WaitForSecondsRealtime(0.5f);
            Check(!SidPlayer.I.Aboard, "we climbed out of our boat");
            yield return Until(() => SidNetPlayer.All.All(p => !p || !p.IsSpawned || p.IsOwner || p.BoatInfo.aboard == 0), 30);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(waited, "we see every other captain step out");
            foreach (var p in peers)
            {
                var copy = SidNetBoats.CopyOf(p.OwnerClientId);
                Check(p.Avatar && copy && !p.Avatar.transform.IsChildOf(copy.transform), p.PlayerName + " is back on their feet, off the boat");
            }
            Check(SidNetBoats.CopyCount == others, "still exactly " + others + " other boats on our screen (no duplicates, no strays)");
            BoatMarker("out");
            yield return Until(() => BoatAll("out"), 120);
            yield return new WaitForSecondsRealtime(2);
        }
    }
}
