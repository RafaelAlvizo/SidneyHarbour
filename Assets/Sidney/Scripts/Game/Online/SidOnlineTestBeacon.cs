using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Beacon Avenue consolidation routines of the online test (Tools/test_online_on_d.ps1 -Scenario beacon): two
    /// players in a town whose shops stand on Beacon Avenue only and whose old storefront lots hold neighbour homes (Nov 2026).
    /// Each side checks its own town: every store opens onto Beacon Avenue (the Fish Market on Beacon Wharf), the 64 homes
    /// stand where the data puts them (the same layout signature on both screens), and none has a prompt.  beaconhost walks
    /// in through the gate of the home on the arcade's former lot on First Street, up its path to the porch, and waits;
    /// it must see the visitor arrive at the same gate.  beaconguest walks up the same path, is stopped by the house's front
    /// wall, then both meet at the Harbor Arcade's door on Beacon Avenue and each sees the other there.</summary>
    public partial class SidOnlineTest
    {
        static readonly Vector3 FormerArcadeLot = new Vector3(-108.1f, 0f, -49.75f);
        SidNeighbourHome FormerLotHome => Object.FindObjectsByType<SidNeighbourHome>(FindObjectsInactive.Exclude).FirstOrDefault(h => h.Contains(FormerArcadeLot));

        /// <summary>The town's layout as this build has it: the homes' kits and positions, hashed.</summary>
        static string HomesSignature()
        {
            var homes = Object.FindObjectsByType<SidNeighbourHome>(FindObjectsInactive.Exclude).OrderBy(h => h.transform.position.x).ThenBy(h => h.transform.position.z).ToList();
            unchecked
            {
                uint hsh = 2166136261;
                foreach (var h in homes)
                    foreach (char c in h.name + Mathf.RoundToInt(h.transform.position.x * 10) + "," + Mathf.RoundToInt(h.transform.position.z * 10) + ";") { hsh ^= c; hsh *= 16777619; }
                return homes.Count + "-" + hsh.ToString("x8");
            }
        }

        static bool OnBeaconOrWharf(Vector3 p) => SidBeaconAudit.OnBeacon(p);

        void CheckBeaconTown()
        {
            var stores = SidStore.All.Where(s => s && s.kind != SidStore.Kind.Home && s.kind != SidStore.Kind.Residence).ToList();
            var off = stores.Where(s => !OnBeaconOrWharf(s.DoorPosition)).Select(s => s.label).ToList();
            Check(stores.Count >= 18 && off.Count == 0, "every store in this town opens onto Beacon Avenue or Beacon Wharf (" + stores.Count + ")" + (off.Count > 0 ? "; off it: " + string.Join(", ", off) : ""));
            var homes = Object.FindObjectsByType<SidNeighbourHome>(FindObjectsInactive.Exclude).ToList();
            Check(homes.Count == 64, "64 neighbour homes stand on the old storefront lots (" + homes.Count + ")");
            // (a player standing on a home's lot carries their own prompt: people are not the home's)
            var prompts = homes.SelectMany(h => SidInteractable.All.Where(i => i && i.kind != SidKind.Npc && !i.GetComponentInParent<SidNetPlayer>() && !i.GetComponentInParent<SidPlayer>()
                && i.transform.position.y > -5f && h.Contains(i.transform.position, -0.3f)).Select(i => i.kind + " " + i.label + " on " + h.name + " " + h.transform.position.ToString("F0"))).ToList();
            Check(prompts.Count == 0, "no home has a prompt" + (prompts.Count > 0 ? ": " + string.Join("; ", prompts) : ""));
            Check(FormerLotHome, "the arcade's former lot on First Street holds a home");
            Event("homes signature " + HomesSignature());
        }

        IEnumerator WalkTo(Vector3 to, float seconds)
        {
            var p = SidPlayer.I; float t = 0; waited = false;
            while (t < seconds)
            {
                var d = Vector3.ProjectOnPlane(to - p.transform.position, Vector3.up);
                if (d.magnitude < 0.4f) { waited = true; yield break; }
                p.transform.rotation = Quaternion.LookRotation(d.normalized);
                p.Navigation.Move(d.normalized, 2.3f, -2f, Time.deltaTime, true);
                t += Time.deltaTime; yield return null;
            }
        }

        IEnumerator UpTheFrontPath(SidNeighbourHome h)
        {
            var f = h.LotRotation * Vector3.forward;
            var start = h.gate + f * 1.4f; start.y = SidCozyData.Ground(start, h.gate.y) + 0.1f;
            // (a session places you when it starts: stand at the gate once that is done, and check you are there)
            for (int tries = 0; tries < 5; tries++)
            {
                SidPlayer.I.Teleport(start, Quaternion.LookRotation(-f).eulerAngles.y);
                yield return new WaitForSecondsRealtime(1.5f);
                if (Vector3.ProjectOnPlane(SidPlayer.I.transform.position - start, Vector3.up).magnitude < 0.6f) break;
            }
            Event("at the gate of " + h.name + ": " + SidPlayer.I.transform.position.ToString("F1"));
            yield return WalkTo(h.gate - f * 0.8f, 6f);
            Check(waited, "in through the gate of the home on the arcade's former lot");
            yield return WalkTo(h.steps + f * 0.3f, 10f);
            Check(waited, "up its front path to the porch steps");
            Event("at the porch of " + h.name + " " + h.transform.position.ToString("F1"));
        }

        IEnumerator BeaconHostRoutine()
        {
            CheckBeaconTown();
            var h = FormerLotHome; if (!h) yield break;
            yield return new WaitForSecondsRealtime(8);
            yield return UpTheFrontPath(h);
            yield return Until(() => Friend && h.Contains(Friend.transform.position, 1.5f), 240);
            Check(waited, "saw the visitor come to the same home's gate");
            yield return Shoot("beacon_home");
            // then the arcade's door on Beacon Avenue
            var arcade = SidStore.Get("arcade");
            Check(arcade && SidMapMarkers.NearestStreet(arcade.DoorPosition, 15f) == "Beacon Ave", "the Harbor Arcade's door is on Beacon Avenue");
            if (arcade) { SidPlayer.I.Teleport(arcade.outside.position + Vector3.up * 0.1f, arcade.outside.eulerAngles.y); }
            yield return Until(() => Friend && arcade && Vector3.Distance(Friend.transform.position, arcade.DoorPosition) < 6f, 90);
            Check(waited, "saw the visitor at the arcade's door on Beacon Avenue");
            yield return Shoot("beacon_arcade");
            float until = Time.unscaledTime + 30;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        IEnumerator BeaconGuestRoutine()
        {
            CheckBeaconTown();
            var h = FormerLotHome; if (!h) yield break;
            yield return Until(() => Friend && h.Contains(Friend.transform.position, 0.5f), 180);
            Check(waited, "the host is at the home on the arcade's former lot");
            yield return UpTheFrontPath(h);
            // the house is solid here too
            yield return WalkTo(h.transform.position - h.transform.forward * 2.5f, 4f);
            float behind = Vector3.Dot(SidPlayer.I.transform.position - h.transform.position, h.transform.forward);
            Check(!waited && behind > -0.4f, "the house's front wall stops you (" + behind.ToString("F2") + " m)");
            yield return new WaitForSecondsRealtime(6);
            yield return Shoot("beacon_home");
            var arcade = SidStore.Get("arcade");
            if (arcade) SidPlayer.I.Teleport(arcade.outside.position + Vector3.right * 1.5f + Vector3.up * 0.1f, arcade.outside.eulerAngles.y);
            yield return Until(() => Friend && arcade && Vector3.Distance(Friend.transform.position, arcade.DoorPosition) < 6f, 60);
            Check(waited, "the host is at the arcade's door on Beacon Avenue too");
            yield return new WaitForSecondsRealtime(6);
            yield return Shoot("beacon_arcade");
            Event("leaving the town");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession, 15);
        }
    }
}
