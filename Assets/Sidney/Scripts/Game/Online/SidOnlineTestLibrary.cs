using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Sidney Library routines of the online test (Tools/test_online_on_d.ps1 -Scenario library): two players in
    /// the Library together.  libhost goes in through the street door, sits in a free armchair and waits for the visitor;
    /// it must see the visitor inside the room and then seated, and its own seat check must call the visitor's armchair
    /// busy.  libguest comes in after the host, finds the host's armchair busy (it is not seated there), sits in a free
    /// armchair of its own, then both go back out to the street.  Screenshots of each other in the room are taken on
    /// both sides.</summary>
    public partial class SidOnlineTest
    {
        SidStore Library => SidStore.Get(SidLibrary.StoreId);
        bool InLibrary(Vector3 p) { var v = Library; return v && v.room && Vector3.ProjectOnPlane(p - v.room.transform.position, Vector3.up).magnitude < 12f && Mathf.Abs(p.y - v.room.transform.position.y) < 3f; }
        IOrderedEnumerable<SidInteractable> LibrarySeats(Vector3 near) =>
            SidInteractable.All.Where(i => i && i.kind == SidKind.Library && i.id == "seat" && Library && SidRoom.Of(i.transform) == Library.room)
                .OrderBy(i => Vector3.ProjectOnPlane(i.seat.position - near, Vector3.up).sqrMagnitude);

        IEnumerator EnterLibrary()
        {
            var v = Library;
            Check(v && v.outside && v.room && v.label == SidLibrary.VenueName, "the Sidney Library is in this town");
            if (!v) yield break;
            SidPlayer.I.Teleport(v.outside.position, v.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            var door = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == v.room && !SidRoom.Of(i.transform));
            Check(door, "the street door into the library");
            if (door) SidGame.I.Interact(door);
            yield return Until(() => SidRoom.Current == v.room && SidPlayer.I.InInterior, 6);
            Check(waited, "went inside the library");
            Event("inside the library");
        }

        IEnumerator LeaveLibrary()
        {
            var v = Library; var p = SidPlayer.I;
            if (p.IsSeated) p.Stand();
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == v.outside && SidRoom.Of(i.transform) == v.room);
            Check(exit, "the library's door back out");
            if (exit) SidGame.I.Interact(exit);
            yield return Until(() => !SidRoom.Current && !p.InInterior, 6);
            Check(waited && Vector3.Distance(p.transform.position, v.outside.position) < 2f, "back out in the street at the door");
        }

        /// <summary>Walk up to a seat as a player would (E reaches 0.9 m): sitting is a short step, not a jump across the room.</summary>
        IEnumerator SitInLibrary(SidInteractable seat)
        {
            SidGame.I.PlaceAt(new SidSpawn { pos = seat.seat.position - seat.seat.forward * 0.6f + Vector3.up * 0.05f, yaw = Quaternion.LookRotation(seat.seat.forward).eulerAngles.y, room = Library.room, interior = true });
            yield return new WaitForSecondsRealtime(1f);
            SidLibrary.Use(seat);
        }

        IEnumerator LibraryHostRoutine()
        {
            yield return EnterLibrary();
            if (!Library) yield break;
            var mine = LibrarySeats(Library.room.transform.position).FirstOrDefault(i => !i.occupied);
            Check(mine, "a free armchair");
            if (mine) yield return SitInLibrary(mine);
            Check(mine && SidPlayer.I.IsSeated && SidPlayer.I.SeatedOn == mine, "sat in an armchair");
            Event("seated in the library");
            yield return Until(() => Friend && InLibrary(Friend.transform.position) && Friend.Current.Has(SidNetPlayer.Interior), 120);
            Check(waited, "saw the visitor come into the library");
            yield return Until(() => Friend && Friend.Current.Has(SidNetPlayer.Seated), 60);
            Check(waited, "saw the visitor sit down");
            yield return new WaitForSecondsRealtime(1.5f);
            var theirs = Friend ? LibrarySeats(Friend.transform.position).FirstOrDefault() : null;
            Event("host seated " + SidPlayer.I.IsSeated + " at " + SidPlayer.I.transform.position.ToString("F2") + "; visitor avatar at " + (Friend ? Friend.transform.position.ToString("F2") : "-")
                + "; nearest seat " + (theirs ? theirs.label + " " + theirs.seat.position.ToString("F2") : "-"));
            Check(theirs && theirs != mine && SidRestaurant.Busy(theirs), "the visitor's armchair is busy here (" + (theirs ? theirs.label : "none") + ")");
            Check(SidNetPlayer.All.Count(n => n && InLibrary(n.transform.position)) >= 2, "both players are in the library at once");
            yield return Shoot("library_seated");
            yield return Until(() => !Friend || !InLibrary(Friend.transform.position), 90);
            Check(waited, "the visitor left the library");
            yield return LeaveLibrary();
            float until = Time.unscaledTime + 20;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        IEnumerator LibraryGuestRoutine()
        {
            yield return Until(() => Friend && InLibrary(Friend.transform.position), 90);
            Check(waited, "the host is in the library");
            yield return EnterLibrary();
            if (!Library) yield break;
            var p = SidPlayer.I;
            yield return Until(() => Friend && Friend.Current.Has(SidNetPlayer.Seated), 30);
            Check(waited, "the host is seated");
            var hostSeat = Friend ? LibrarySeats(Friend.transform.position).FirstOrDefault() : null;
            Check(hostSeat && SidRestaurant.Busy(hostSeat), "the host's armchair is busy");
            if (hostSeat) SidLibrary.Use(hostSeat);
            Check(!p.IsSeated, "can't sit in the host's place");
            // a free armchair that is not the host's
            var chair = LibrarySeats(Library.room.transform.position).FirstOrDefault(i => !i.occupied && i != hostSeat && !SidRestaurant.Busy(i));
            Check(chair, "a free armchair");
            if (chair) yield return SitInLibrary(chair);
            Check(chair && p.IsSeated && p.SeatedOn == chair, "sat down in the library");
            Event("seated at " + p.transform.position.ToString("F2") + ", seat point " + (chair ? chair.seat.position.ToString("F2") : "-"));
            yield return new WaitForSecondsRealtime(1f);
            Event("a second later at " + p.transform.position.ToString("F2") + ", seat point " + (chair ? chair.seat.position.ToString("F2") : "-") + ", seated " + p.IsSeated);
            yield return new WaitForSecondsRealtime(8);
            yield return Shoot("library_seated");
            yield return LeaveLibrary();
            yield return new WaitForSecondsRealtime(4);
            Event("leaving the town");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession, 15);
        }
    }
}
