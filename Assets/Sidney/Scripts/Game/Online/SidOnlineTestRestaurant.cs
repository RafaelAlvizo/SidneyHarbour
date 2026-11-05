using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Restaurant &amp; Bar routines of the online test (Tools/test_online_on_d.ps1 -Scenario restaurant): two
    /// players in the venue together.  restohost goes in through the street door, sits on the first bar stool and waits
    /// for the visitor; it must see the visitor inside the room, dancing (the synced dance flag) and then seated at a
    /// dining table, and its own seat check must call that chair busy.  restoguest comes in after the host, dances on the
    /// floor, sits at the table, finds the host's stool busy (it is not seated there), then both go back out to Beacon
    /// Avenue.  Screenshots of each other in the room are taken on both sides.</summary>
    public partial class SidOnlineTest
    {
        SidStore Venue => SidStore.Get(SidRestaurant.StoreId);
        bool InVenue(Vector3 p) { var v = Venue; return v && v.room && Vector3.Distance(p, v.room.transform.position) < 11f && Mathf.Abs(p.y - v.room.transform.position.y) < 3f; }
        SidNetPlayer Friend => SidNetPlayer.All.FirstOrDefault(p => p && !p.IsOwner && p.Visible);
        SidInteractable VenueSeat(string label, Vector3 nearLocal)
        {
            var v = Venue; if (!v || !v.room) return null;
            var at = v.room.transform.TransformPoint(nearLocal);
            return SidInteractable.All.Where(i => i && i.kind == SidKind.Restaurant && i.id == "seat" && i.label == label && !i.occupied && SidRoom.Of(i.transform) == v.room)
                .OrderBy(i => (i.seat.position - at).sqrMagnitude).FirstOrDefault();
        }

        IEnumerator EnterVenue()
        {
            var v = Venue;
            Check(v && v.outside && v.room, "the Restaurant & Bar is in this town");
            if (!v) yield break;
            SidPlayer.I.Teleport(v.outside.position, v.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            var door = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == v.room && !SidRoom.Of(i.transform));
            Check(door, "the street door into the venue");
            if (door) SidGame.I.Interact(door);
            yield return Until(() => SidRoom.Current == v.room && SidPlayer.I.InInterior, 6);
            Check(waited, "went inside the Restaurant & Bar");
            Event("inside the restaurant");
        }

        IEnumerator LeaveVenue()
        {
            var v = Venue; var p = SidPlayer.I;
            if (p.IsSeated) p.Stand();
            if (p.body && p.body.Dancing) p.PlayEmote(3);
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == v.outside && SidRoom.Of(i.transform) == v.room);
            Check(exit, "the venue's door back out");
            if (exit) SidGame.I.Interact(exit);
            yield return Until(() => !SidRoom.Current && !p.InInterior, 6);
            Check(waited && Vector3.Distance(p.transform.position, v.outside.position) < 2f, "back out on Beacon Avenue");
        }

        IEnumerator RestaurantHostRoutine()
        {
            yield return EnterVenue();
            if (!Venue) yield break;
            var stool = VenueSeat("Bar stool", new Vector3(2.85f, 0, -2.9f));
            Check(stool, "a free bar stool");
            if (stool) SidRestaurant.Use(stool);
            Check(stool && SidPlayer.I.IsSeated && SidPlayer.I.SeatedOn == stool, "sat on a bar stool");
            Event("seated at the bar");
            // the visitor comes in, dances, then sits at a table
            yield return Until(() => Friend && InVenue(Friend.transform.position) && Friend.Current.Has(SidNetPlayer.Interior), 120);
            Check(waited, "saw the visitor come into the room");
            yield return Until(() => Friend && Friend.Current.Has(SidNetPlayer.Dancing), 60);
            Check(waited, "saw the visitor dancing (synced dance)");
            yield return Shoot("restaurant_dancing");
            yield return Until(() => Friend && Friend.Current.Has(SidNetPlayer.Seated) && !Friend.Current.Has(SidNetPlayer.Dancing), 60);
            Check(waited, "saw the visitor sit down");
            yield return new WaitForSecondsRealtime(1.5f);
            var theirs = SidInteractable.All.Where(i => i && i.kind == SidKind.Restaurant && i.id == "seat" && SidRoom.Of(i.transform) == Venue.room && Friend)
                .OrderBy(i => Vector3.ProjectOnPlane(i.seat.position - Friend.transform.position, Vector3.up).sqrMagnitude).FirstOrDefault();
            Check(theirs && theirs.label == "Dining chair" && SidRestaurant.Busy(theirs), "the visitor's chair is busy here (" + (theirs ? theirs.label : "none") + ")");
            yield return Shoot("restaurant_seated");
            // wait for the visitor to leave the room, then go out too
            yield return Until(() => !Friend || !InVenue(Friend.transform.position), 90);
            Check(waited, "the visitor left the room");
            yield return LeaveVenue();
            float until = Time.unscaledTime + 20;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        IEnumerator RestaurantGuestRoutine()
        {
            // the host goes in first
            yield return Until(() => Friend && InVenue(Friend.transform.position), 90);
            Check(waited, "the host is in the restaurant");
            yield return EnterVenue();
            if (!Venue) yield break;
            var room = Venue.room.transform; var p = SidPlayer.I;
            yield return Until(() => Friend && Friend.Current.Has(SidNetPlayer.Seated), 30);
            Check(waited, "the host is seated at the bar");
            // dance on the floor (the E point, as a player would)
            var dance = SidInteractable.All.Where(i => i && i.kind == SidKind.Restaurant && i.id == "dance" && SidRoom.Of(i.transform) == Venue.room).FirstOrDefault();
            Check(dance, "a dance floor interaction");
            if (dance)
            {
                SidGame.I.PlaceAt(new SidSpawn { pos = new Vector3(dance.transform.position.x, room.position.y + 0.05f, dance.transform.position.z), yaw = room.eulerAngles.y, room = Venue.room, interior = true });
                yield return null;
                SidRestaurant.Use(dance);
            }
            Check(p.body && p.body.Dancing, "dancing on the dance floor");
            yield return new WaitForSecondsRealtime(6);
            yield return Shoot("restaurant_dancing");
            if (dance) SidRestaurant.Use(dance);
            Check(p.body && !p.body.Dancing, "E again stops dancing");
            // the host's stool is busy for us; a table chair is not
            var hostStool = SidInteractable.All.Where(i => i && i.kind == SidKind.Restaurant && i.id == "seat" && i.label == "Bar stool" && SidRoom.Of(i.transform) == Venue.room && Friend)
                .OrderBy(i => Vector3.ProjectOnPlane(i.seat.position - Friend.transform.position, Vector3.up).sqrMagnitude).FirstOrDefault();
            Check(hostStool && SidRestaurant.Busy(hostStool), "the host's bar stool is busy");
            if (hostStool) SidRestaurant.Use(hostStool);
            Check(!p.IsSeated, "can't sit on the host's stool");
            var chair = VenueSeat("Dining chair", new Vector3(3.9f, 0, 0.3f));
            Check(chair, "a free dining chair");
            if (chair) SidRestaurant.Use(chair);
            Check(chair && p.IsSeated && p.SeatedOn == chair, "sat down at a table");
            yield return new WaitForSecondsRealtime(8);
            yield return Shoot("restaurant_seated");
            yield return LeaveVenue();
            yield return new WaitForSecondsRealtime(4);
            Event("leaving the town");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession, 15);
        }
    }
}
