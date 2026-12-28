using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The coffee shop routines of the online test (Tools/test_online_on_d.ps1 -Scenario cafe): two players in
    /// Morning Tide Coffee House together.  cafehost goes in through the street door, sits on the sofa and waits for the
    /// visitor; it must see the visitor inside the room and then seated at a table, and its own seat check must call
    /// that armchair busy.  cafeguest comes in after the host, finds the host's place on the sofa busy (it is not seated
    /// there), sits in a tub armchair at a round table, then both go back out to the street.  Screenshots of each
    /// other in the room are taken on both sides.</summary>
    public partial class SidOnlineTest
    {
        SidStore Cafe => SidStore.Get(SidCoffeeShop.StoreId);
        bool InCafe(Vector3 p) { var v = Cafe; return v && v.room && Vector3.Distance(p, v.room.transform.position) < 9f && Mathf.Abs(p.y - v.room.transform.position.y) < 3f; }
        IOrderedEnumerable<SidInteractable> CafeSeats(string label, Vector3 near) =>
            SidInteractable.All.Where(i => i && i.kind == SidKind.CoffeeShop && i.id == "seat" && (label == null || i.label == label) && Cafe && SidRoom.Of(i.transform) == Cafe.room)
                .OrderBy(i => Vector3.ProjectOnPlane(i.seat.position - near, Vector3.up).sqrMagnitude);

        IEnumerator EnterCafe()
        {
            var v = Cafe;
            Check(v && v.outside && v.room && v.label == SidCoffeeShop.VenueName, "Morning Tide Coffee House is in this town");
            if (!v) yield break;
            SidPlayer.I.Teleport(v.outside.position, v.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            var door = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == v.room && !SidRoom.Of(i.transform));
            Check(door, "the street door into the coffee shop");
            if (door) SidGame.I.Interact(door);
            yield return Until(() => SidRoom.Current == v.room && SidPlayer.I.InInterior, 6);
            Check(waited, "went inside the coffee shop");
            Event("inside the coffee shop");
        }

        IEnumerator LeaveCafe()
        {
            var v = Cafe; var p = SidPlayer.I;
            if (p.IsSeated) p.Stand();
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == v.outside && SidRoom.Of(i.transform) == v.room);
            Check(exit, "the coffee shop's door back out");
            if (exit) SidGame.I.Interact(exit);
            yield return Until(() => !SidRoom.Current && !p.InInterior, 6);
            Check(waited && Vector3.Distance(p.transform.position, v.outside.position) < 2f, "back out in the street at the door");
        }

        IEnumerator CafeHostRoutine()
        {
            yield return EnterCafe();
            if (!Cafe) yield break;
            var sofa = CafeSeats("Sofa", Cafe.room.transform.position).FirstOrDefault(i => !i.occupied);
            Check(sofa, "a free place on the sofa");
            if (sofa) SidCoffeeShop.Use(sofa);
            Check(sofa && SidPlayer.I.IsSeated && SidPlayer.I.SeatedOn == sofa, "sat on the sofa");
            Event("seated on the sofa");
            yield return Until(() => Friend && InCafe(Friend.transform.position) && Friend.Current.Has(SidNetPlayer.Interior), 120);
            Check(waited, "saw the visitor come into the coffee shop");
            yield return Until(() => Friend && Friend.Current.Has(SidNetPlayer.Seated), 60);
            Check(waited, "saw the visitor sit down");
            yield return new WaitForSecondsRealtime(1.5f);
            var theirs = Friend ? CafeSeats(null, Friend.transform.position).FirstOrDefault() : null;
            Event("host seated " + SidPlayer.I.IsSeated + " at " + SidPlayer.I.transform.position.ToString("F2") + "; visitor avatar at " + (Friend ? Friend.transform.position.ToString("F2") : "-")
                + "; nearest seat " + (theirs ? theirs.label + " " + theirs.seat.position.ToString("F2") : "-") + "; net players " + string.Join(" ", SidNetPlayer.All.Where(n => n).Select(n => (n.IsOwner ? "own " : "remote ") + n.transform.position.ToString("F1") + (n.isActiveAndEnabled ? "" : " (off)"))));
            Check(theirs && theirs.label == "Armchair" && SidRestaurant.Busy(theirs), "the visitor's armchair is busy here (" + (theirs ? theirs.label : "none") + ")");
            yield return Shoot("cafe_seated");
            yield return Until(() => !Friend || !InCafe(Friend.transform.position), 90);
            Check(waited, "the visitor left the coffee shop");
            yield return LeaveCafe();
            float until = Time.unscaledTime + 20;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        IEnumerator CafeGuestRoutine()
        {
            yield return Until(() => Friend && InCafe(Friend.transform.position), 90);
            Check(waited, "the host is in the coffee shop");
            yield return EnterCafe();
            if (!Cafe) yield break;
            var p = SidPlayer.I;
            yield return Until(() => Friend && Friend.Current.Has(SidNetPlayer.Seated), 30);
            Check(waited, "the host is seated on the sofa");
            var hostSeat = Friend ? CafeSeats(null, Friend.transform.position).FirstOrDefault() : null;
            Check(hostSeat && hostSeat.label == "Sofa" && SidRestaurant.Busy(hostSeat), "the host's place on the sofa is busy");
            if (hostSeat) SidCoffeeShop.Use(hostSeat);
            Check(!p.IsSeated, "can't sit in the host's place");
            // a tub armchair at one of the round tables in the middle of the room
            var chair = CafeSeats("Armchair", Cafe.room.transform.position).FirstOrDefault(i => !i.occupied);
            Check(chair, "a free armchair at a table");
            if (chair)
            {
                // walk up to it as a player would (E reaches 0.9 m): sitting is a short step, not a jump across the room
                SidGame.I.PlaceAt(new SidSpawn { pos = chair.seat.position + chair.seat.forward * 0.8f + Vector3.up * 0.05f, yaw = Quaternion.LookRotation(-chair.seat.forward).eulerAngles.y, room = Cafe.room, interior = true });
                yield return new WaitForSecondsRealtime(1f);
                SidCoffeeShop.Use(chair);
            }
            Check(chair && p.IsSeated && p.SeatedOn == chair, "sat down at a table");
            Event("seated at " + p.transform.position.ToString("F2") + ", seat point " + (chair ? chair.seat.position.ToString("F2") : "-"));
            yield return new WaitForSecondsRealtime(1f);
            Event("a second later at " + p.transform.position.ToString("F2") + ", seat point " + (chair ? chair.seat.position.ToString("F2") : "-") + ", seated " + p.IsSeated);
            yield return new WaitForSecondsRealtime(8);
            yield return Shoot("cafe_seated");
            yield return LeaveCafe();
            yield return new WaitForSecondsRealtime(4);
            Event("leaving the town");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession, 15);
        }
    }
}
