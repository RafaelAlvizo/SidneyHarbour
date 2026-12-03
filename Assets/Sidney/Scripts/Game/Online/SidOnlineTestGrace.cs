using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Grace's House routines of the online test (Tools/test_online_on_d.ps1 -Scenario grace, ticket 14J): two players visit
    /// Grace's House together.  gracehost goes in by the front door, sits on the great room's sofa and waits: it must see the visitor
    /// come into the house and sit down, and the visitor's armchair must be busy on its side.  graceguest comes in by the terrace
    /// doors, goes upstairs and back down (E at the stairs), sits in an armchair, then both leave by the front door to Mount Baker
    /// Avenue.  Screenshots of each other in the house on both sides.</summary>
    public partial class SidOnlineTest
    {
        SidStore Grace => SidStore.Get(SidGraceHouse.StoreId);
        bool InGrace(Vector3 p) { var v = Grace; return v && v.room && Vector3.ProjectOnPlane(p - v.room.transform.position, Vector3.up).magnitude < 60f && Mathf.Abs(p.y - v.room.transform.position.y) < 4f; }
        SidInteractable GraceSeat(string label, Vector3 near) =>
            SidInteractable.All.Where(i => i && i.kind == SidKind.Seat && i.label == label && Grace && SidRoom.Of(i.transform) == Grace.room)
                .OrderBy(i => Vector3.ProjectOnPlane(i.seat.position - near, Vector3.up).sqrMagnitude).FirstOrDefault(i => !i.occupied && !SidRestaurant.Busy(i));

        IEnumerator EnterGrace(bool terrace)
        {
            var v = Grace;
            Check(v && v.outside && v.room && v.kind == SidStore.Kind.Residence, "Grace's House is in this town (a home you may visit)");
            if (!v) yield break;
            var house = SidGraceHouse.I;
            var at = terrace && house && house.terrace ? house.terrace : v.outside;
            SidPlayer.I.Teleport(at.position, at.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.6f);
            var door = SidInteractable.All.Where(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == v.room && !SidRoom.Of(i.transform))
                .OrderBy(i => Vector3.Distance(i.transform.position, at.position)).FirstOrDefault();
            Check(door && door.verb == "Visit", (terrace ? "the terrace doors" : "the front door") + " into the house (" + (door ? door.Prompt : "none") + ")");
            if (door) SidGame.I.Interact(door);
            yield return Until(() => SidRoom.Current == v.room && SidPlayer.I.InInterior, 6);
            Check(waited, "went inside Grace's House by " + (terrace ? "the terrace" : "the front door"));
            Event("inside Grace's House");
        }

        IEnumerator LeaveGrace()
        {
            var v = Grace; var p = SidPlayer.I;
            if (p.IsSeated) p.Stand();
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == v.outside && SidRoom.Of(i.transform) == v.room);
            Check(exit, "the front door back out");
            if (exit) SidGame.I.Interact(exit);
            yield return Until(() => !SidRoom.Current && !p.InInterior, 6);
            Check(waited && Vector3.Distance(p.transform.position, v.outside.position) < 2f, "back out on Mount Baker Avenue");
        }

        IEnumerator SitInGrace(SidInteractable seat)
        {
            // (in front of a sofa, beside a chair: wherever a player's capsule has room)
            var back = -seat.seat.forward; var side = Vector3.Cross(Vector3.up, back);
            var stand = new[] { seat.seat.forward * 0.9f, back * 0.6f, side * 0.75f, -side * 0.75f }.Select(o => seat.seat.position + o + Vector3.up * 0.05f)
                .FirstOrDefault(c => !Physics.CheckCapsule(c + Vector3.up * 0.35f, c + Vector3.up * 1.4f, 0.3f, ~0, QueryTriggerInteraction.Ignore));
            if (stand == Vector3.zero) stand = seat.seat.position + seat.seat.forward * 0.9f;
            SidGame.I.PlaceAt(new SidSpawn { pos = stand, yaw = Quaternion.LookRotation(Vector3.ProjectOnPlane(seat.transform.position - stand, Vector3.up).normalized).eulerAngles.y, room = Grace.room, interior = true });
            yield return new WaitForSecondsRealtime(1f);
            SidGame.I.Interact(seat);
            yield return new WaitForSecondsRealtime(0.5f);
        }

        IEnumerator GraceHostRoutine()
        {
            yield return EnterGrace(false);
            if (!Grace) yield break;
            var sofa = GraceSeat("Sofa", Grace.room.transform.position);
            Check(sofa, "a free place on the great room's sofa");
            if (sofa) yield return SitInGrace(sofa);
            Check(sofa && SidPlayer.I.IsSeated && SidPlayer.I.SeatedOn == sofa, "sat on the sofa");
            Event("seated in Grace's House");
            yield return Until(() => Friend && InGrace(Friend.transform.position) && Friend.Current.Has(SidNetPlayer.Interior), 150);
            Check(waited, "saw the visitor come into the house");
            yield return Until(() => Friend && Friend.Current.Has(SidNetPlayer.Seated), 90);
            Check(waited, "saw the visitor sit down");
            yield return new WaitForSecondsRealtime(1.5f);
            var theirs = Friend ? SidInteractable.All.Where(i => i && i.kind == SidKind.Seat && SidRoom.Of(i.transform) == Grace.room)
                .OrderBy(i => Vector3.ProjectOnPlane(i.seat.position - Friend.transform.position, Vector3.up).sqrMagnitude).FirstOrDefault() : null;
            Check(theirs && theirs != sofa && SidRestaurant.Busy(theirs), "the visitor's seat is busy here (" + (theirs ? theirs.label : "none") + ")");
            Check(SidNetPlayer.All.Count(n => n && InGrace(n.transform.position)) >= 2, "both players are in Grace's House at once");
            yield return Shoot("grace_together");
            yield return Until(() => !Friend || !InGrace(Friend.transform.position), 90);
            Check(waited, "the visitor left the house");
            yield return LeaveGrace();
            float until = Time.unscaledTime + 20;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        IEnumerator GraceGuestRoutine()
        {
            yield return Until(() => Friend && InGrace(Friend.transform.position), 120);
            Check(waited, "the host is in Grace's House");
            yield return EnterGrace(true);
            if (!Grace) yield break;
            var p = SidPlayer.I;
            // upstairs and back down
            var up = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.verb == "Go upstairs" && SidRoom.Of(i.transform) == Grace.room);
            var down = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.verb == "Go downstairs" && SidRoom.Of(i.transform) == Grace.room);
            Check(up && down, "the stairs up and down");
            if (up)
            {
                // walk up to the foot of the stairs first (after the fade of coming in), then E
                yield return new WaitForSecondsRealtime(1.0f);
                var room = Grace.room.transform;
                SidGame.I.PlaceAt(new SidSpawn { pos = up.transform.position - Vector3.up * 0.95f + room.TransformDirection(new Vector3(0.5f, 0, -0.35f)), yaw = room.eulerAngles.y + 300, room = Grace.room, interior = true });
                yield return new WaitForSecondsRealtime(0.6f);
                SidGame.I.Interact(up);
                yield return Until(() => Vector3.Distance(p.transform.position, up.target.position) < 1.5f, 5);
            }
            Check(up && Vector3.Distance(p.transform.position, up.target.position) < 1.5f && SidRoom.Current == Grace.room, "went upstairs");
            yield return Shoot("grace_upstairs");
            if (down) { SidGame.I.Interact(down); yield return new WaitForSecondsRealtime(1.6f); }
            Check(down && Vector3.Distance(p.transform.position, down.target.position) < 1.5f && SidRoom.Current == Grace.room, "came back down");
            yield return Until(() => Friend && Friend.Current.Has(SidNetPlayer.Seated), 30);
            Check(waited, "the host is seated");
            var chair = GraceSeat("Armchair", Friend ? Friend.transform.position : Grace.room.transform.position);
            Check(chair, "a free armchair");
            if (chair) yield return SitInGrace(chair);
            Check(chair && p.IsSeated && p.SeatedOn == chair, "sat in an armchair by the fire");
            Event("seated at " + p.transform.position.ToString("F2"));
            yield return new WaitForSecondsRealtime(8);
            yield return Shoot("grace_together");
            yield return LeaveGrace();
            yield return new WaitForSecondsRealtime(4);
            Event("leaving the town");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession, 15);
        }
    }
}
