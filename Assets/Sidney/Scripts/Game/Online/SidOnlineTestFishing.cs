using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The fishing routines of the online test (Tools/test_online_on_d.ps1 -Scenario fishing, SH-070): host and
    /// visitor fish side by side at the pier, each in their own session.  Each side checks that it sees the other holding
    /// a rod while they fish (and not after), that its own catches and coins are its own (paid into its own save once, at
    /// the end of its own session), and that the host finishing early leaves the visitor's session running.</summary>
    public partial class SidOnlineTest
    {
        static SidInteractable PierSpot() =>
            SidInteractable.All.Where(i => i && i.kind == SidKind.Fishing).OrderByDescending(i => i.transform.position.x).FirstOrDefault();

        /// <summary>Catch fish one after another (as the hands would) until <paramref name="count"/> are landed or the
        /// time is <paramref name="until"/>.</summary>
        IEnumerator FishFor(int count, float until)
        {
            while (SidFishing.Current && SidFishing.Current.Catches < count && Now() < until)
            {
                SidFishing.Current.TestStep();
                yield return new WaitForSecondsRealtime(.35f);
            }
        }

        bool OtherHoldsRod(SidNetPlayer other) => other && other.Avatar && other.Avatar.HoldingRod;

        IEnumerator FishHostRoutine()
        {
            float give = Time.unscaledTime + 120;
            while (SidNetPlayer.All.Count(p => p && !p.IsOwner && p.Visible) < 1 && Time.unscaledTime < give) yield return null;
            t0 = Time.unscaledTime;
            Event("visitor in town: fishing routine starts");
            var visitor = SidNetPlayer.All.FirstOrDefault(p => p && !p.IsOwner);
            var spot = PierSpot();
            Check(spot, "the pier has a fishing spot");
            if (!spot) yield break;
            SidPlayer.I.Teleport(spot.transform.position - spot.transform.forward * .4f, spot.transform.eulerAngles.y);
            Event("at the pier");
            int coins0 = SidSave.State.coins, fish0 = SidSave.State.fishCaught;
            yield return At(10);
            SidFishing.Open(spot);
            yield return new WaitForSecondsRealtime(1);
            Check(SidFishing.Current && SidPlayer.I.body.HoldingRod, "our session starts, the rod in our hands");
            yield return FishFor(3, 30);
            var session = SidFishing.Current;
            int mine = session ? session.SessionCoins : -1, caught = session ? session.Catches : 0;
            Check(caught == 3, "three fish caught in our session (" + caught + ")");
            // the visitor fishes too, beside us
            bool saw = false; float look = Time.unscaledTime + 10;
            while (!saw && Time.unscaledTime < look) { saw = OtherHoldsRod(visitor); yield return null; }
            Check(saw, "we see the visitor holding their rod while they fish");
            Check(SidSave.State.coins == coins0, "nothing paid while our session runs (the visitor's catches never come here)");
            yield return At(32);
            session.Quit();
            yield return new WaitForSecondsRealtime(.5f);
            Check(!SidFishing.Current && SidSave.State.coins == coins0 + mine && SidSave.State.fishCaught == fish0 + caught,
                "finishing pays our own catch once: +" + (SidSave.State.coins - coins0) + " coins of " + mine);
            Event("host finished fishing");
            yield return At(38);
            Check(OtherHoldsRod(visitor), "the visitor is still fishing after we finished (their session goes on)");
            Check(SidNetPlayer.Local && !SidNetPlayer.Local.Current.Has(SidNetPlayer.Fishing), "our own pose no longer says fishing");
            float until = Time.unscaledTime + 40;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
            Check(SidSave.State.coins == coins0 + mine, "the visitor's coins never reached our save");
        }

        IEnumerator FishGuestRoutine()
        {
            yield return Until(() => SidNetPlayer.Host && SidNetPlayer.Host.Visible, 60);
            var host = SidNetPlayer.Host;
            if (!host) { Check(false, "the host is here"); yield break; }
            var spot = PierSpot();
            if (!spot) { Check(false, "the pier has a fishing spot"); yield break; }
            yield return At(5);
            SidPlayer.I.Teleport(spot.transform.position - spot.transform.forward * .4f + spot.transform.right * 1.8f, spot.transform.eulerAngles.y);
            int coins0 = SidSave.State.coins, fish0 = SidSave.State.fishCaught;
            yield return At(13);
            bool saw = false; float look = Time.unscaledTime + 10;
            while (!saw && Time.unscaledTime < look) { saw = OtherHoldsRod(host); yield return null; }
            Check(saw, "we see the host holding their rod while they fish");
            SidFishing.CastTowards(spot.transform.forward);
            yield return new WaitForSecondsRealtime(1);
            Check(SidFishing.Current && SidPlayer.I.body.HoldingRod, "our session starts beside the host's, the rod in our hands");
            yield return FishFor(2, 30);
            yield return At(36);
            Check(SidFishing.Current, "our session goes on after the host finished");
            Check(!OtherHoldsRod(host), "the host put their rod away when they finished");
            yield return FishFor(4, 42);
            var session = SidFishing.Current;
            int mine = session ? session.SessionCoins : -1, caught = session ? session.Catches : 0;
            Check(caught == 4, "four fish caught in our own session (" + caught + ")");
            Check(SidSave.State.coins == coins0, "the host's catch never came into our save");
            session?.Quit();
            yield return new WaitForSecondsRealtime(.5f);
            Check(!SidFishing.Current && SidSave.State.coins == coins0 + mine && SidSave.State.fishCaught == fish0 + caught,
                "finishing pays our own catch once: +" + (SidSave.State.coins - coins0) + " coins of " + mine);
            yield return At(48);
            Event("leaving");
        }
    }
}
