using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Sidney Stitchery routines of the online test (Tools/test_online_on_d.ps1 -Scenario stitchery): two players in
    /// the Stitchery together.  libhost goes in through the street door, sits in a free chair and waits for the visitor;
    /// it must see the visitor inside the room and then seated, and its own seat check must call the visitor's chair
    /// busy.  libguest comes in after the host, finds the host's chair busy (it is not seated there), sits in a free
    /// chair of its own, then both go back out to the street.  Screenshots of each other in the room are taken on
    /// both sides.</summary>
    public partial class SidOnlineTest
    {
        SidStore Stitchery => SidStore.Get(SidStitchery.StoreId);
        bool InStitchery(Vector3 p) { var v = Stitchery; return v && v.room && Vector3.ProjectOnPlane(p - v.room.transform.position, Vector3.up).magnitude < 12f && Mathf.Abs(p.y - v.room.transform.position.y) < 3f; }
        IOrderedEnumerable<SidInteractable> StitcherySeats(Vector3 near) =>
            SidInteractable.All.Where(i => i && i.kind == SidKind.Stitchery && i.id == "seat" && Stitchery && SidRoom.Of(i.transform) == Stitchery.room)
                .OrderBy(i => Vector3.ProjectOnPlane(i.seat.position - near, Vector3.up).sqrMagnitude);

        IEnumerator EnterStitchery()
        {
            var v = Stitchery;
            Check(v && v.outside && v.room && v.label == SidStitchery.VenueName, "The Stitchery is in this town");
            if (!v) yield break;
            SidPlayer.I.Teleport(v.outside.position, v.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            var door = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == v.room && !SidRoom.Of(i.transform));
            Check(door, "the street door into the shop");
            if (door) SidGame.I.Interact(door);
            yield return Until(() => SidRoom.Current == v.room && SidPlayer.I.InInterior, 6);
            Check(waited, "went inside the shop");
            Event("inside the shop");
        }

        IEnumerator LeaveStitchery()
        {
            var v = Stitchery; var p = SidPlayer.I;
            if (p.IsSeated) p.Stand();
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == v.outside && SidRoom.Of(i.transform) == v.room);
            Check(exit, "the shop's door back out");
            if (exit) SidGame.I.Interact(exit);
            yield return Until(() => !SidRoom.Current && !p.InInterior, 6);
            Check(waited && Vector3.Distance(p.transform.position, v.outside.position) < 2f, "back out in the street at the door");
        }

        /// <summary>Walk up to a seat as a player would (E reaches 0.9 m): sitting is a short step, not a jump across the room.</summary>
        IEnumerator SitInStitchery(SidInteractable seat)
        {
            SidGame.I.PlaceAt(new SidSpawn { pos = seat.seat.position - seat.seat.forward * 0.6f + Vector3.up * 0.05f, yaw = Quaternion.LookRotation(seat.seat.forward).eulerAngles.y, room = Stitchery.room, interior = true });
            yield return new WaitForSecondsRealtime(1f);
            SidStitchery.Use(seat);
        }

        IEnumerator StitcheryHostRoutine()
        {
            yield return EnterStitchery();
            if (!Stitchery) yield break;
            var mine = StitcherySeats(Stitchery.room.transform.position).FirstOrDefault(i => !i.occupied);
            Check(mine, "a free chair");
            if (mine) yield return SitInStitchery(mine);
            Check(mine && SidPlayer.I.IsSeated && SidPlayer.I.SeatedOn == mine, "sat in a workshop chair");
            Event("seated in the shop");
            yield return Until(() => Friend && InStitchery(Friend.transform.position) && Friend.Current.Has(SidNetPlayer.Interior), 120);
            Check(waited, "saw the visitor come into the shop");
            yield return Until(() => Friend && Friend.Current.Has(SidNetPlayer.Seated), 60);
            Check(waited, "saw the visitor sit down");
            yield return new WaitForSecondsRealtime(1.5f);
            var theirs = Friend ? StitcherySeats(Friend.transform.position).FirstOrDefault() : null;
            Event("host seated " + SidPlayer.I.IsSeated + " at " + SidPlayer.I.transform.position.ToString("F2") + "; visitor avatar at " + (Friend ? Friend.transform.position.ToString("F2") : "-")
                + "; nearest seat " + (theirs ? theirs.label + " " + theirs.seat.position.ToString("F2") : "-"));
            Check(theirs && theirs != mine && SidRestaurant.Busy(theirs), "the visitor's chair is busy here (" + (theirs ? theirs.label : "none") + ")");
            Check(SidNetPlayer.All.Count(n => n && InStitchery(n.transform.position)) >= 2, "both players are in the shop at once");
            yield return Shoot("stitchery_seated");
            yield return Until(() => !Friend || !InStitchery(Friend.transform.position), 90);
            Check(waited, "the visitor left the shop");
            yield return LeaveStitchery();
            float until = Time.unscaledTime + 20;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        IEnumerator StitcheryGuestRoutine()
        {
            yield return Until(() => Friend && InStitchery(Friend.transform.position), 90);
            Check(waited, "the host is in the shop");
            yield return EnterStitchery();
            if (!Stitchery) yield break;
            var p = SidPlayer.I;
            yield return Until(() => Friend && Friend.Current.Has(SidNetPlayer.Seated), 30);
            Check(waited, "the host is seated");
            var hostSeat = Friend ? StitcherySeats(Friend.transform.position).FirstOrDefault() : null;
            Check(hostSeat && SidRestaurant.Busy(hostSeat), "the host's chair is busy");
            if (hostSeat) SidStitchery.Use(hostSeat);
            Check(!p.IsSeated, "can't sit in the host's place");
            // a free chair that is not the host's
            var chair = StitcherySeats(Stitchery.room.transform.position).FirstOrDefault(i => !i.occupied && i != hostSeat && !SidRestaurant.Busy(i));
            Check(chair, "a free chair");
            if (chair) yield return SitInStitchery(chair);
            Check(chair && p.IsSeated && p.SeatedOn == chair, "sat down in the shop");
            Event("seated at " + p.transform.position.ToString("F2") + ", seat point " + (chair ? chair.seat.position.ToString("F2") : "-"));
            yield return new WaitForSecondsRealtime(1f);
            Event("a second later at " + p.transform.position.ToString("F2") + ", seat point " + (chair ? chair.seat.position.ToString("F2") : "-") + ", seated " + p.IsSeated);
            yield return new WaitForSecondsRealtime(8);
            yield return Shoot("stitchery_seated");
            yield return LeaveStitchery();
            yield return new WaitForSecondsRealtime(4);
            Event("leaving the town");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession, 15);
        }
    }
}
