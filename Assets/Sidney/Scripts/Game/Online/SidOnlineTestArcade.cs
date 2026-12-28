using System.Collections;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Harbor Arcade routines of the online test (Tools/test_online_on_d.ps1 -Scenario arcade): two players at
    /// the arcade on Beacon Avenue together (it moved there from First Street in Nov 2026).  arcadehost checks the arcade's
    /// door is on Beacon Avenue in its town, goes in through it, sits at a machine (its minigame menu opens) and waits for
    /// the visitor; it must see the visitor come into the room and sit, and its own busy check must call the visitor's
    /// machine taken.  arcadeguest finds the arcade in the same place in its own town, follows the host in, finds the
    /// host's machine busy (it is not seated there), plays at another machine, then both leave by the room's door and are
    /// back at the arcade's door on Beacon Avenue.  Screenshots of each other in the room are taken on both sides.</summary>
    public partial class SidOnlineTest
    {
        SidStore Arcade => SidStore.Get("arcade");
        bool InArcade(Vector3 p) { var v = Arcade; return v && v.room && Vector3.ProjectOnPlane(p - v.room.transform.position, Vector3.up).magnitude < 12f && Mathf.Abs(p.y - v.room.transform.position.y) < 3f; }
        IOrderedEnumerable<SidInteractable> ArcadeMachines(Vector3 near) =>
            SidInteractable.All.Where(i => i && i.kind == SidKind.Arcade && Arcade && SidRoom.Of(i.transform) == Arcade.room)
                .OrderBy(i => Vector3.ProjectOnPlane(i.seat.position - near, Vector3.up).sqrMagnitude);

        IEnumerator EnterArcade()
        {
            var v = Arcade;
            Check(v && v.outside && v.room && v.label == "Harbour Arcade", "the Harbor Arcade is in this town");
            if (!v) yield break;
            Check(SidMapMarkers.NearestStreet(v.DoorPosition, 15f) == SidMapMarkers.ShopStreet("arcade"), "its door is on " + SidMapMarkers.ShopStreet("arcade") + " (" + (SidMapMarkers.NearestStreet(v.DoorPosition, 15f) ?? "no street") + ", " + v.DoorPosition.ToString("F1") + ")");
            Check(SidMapMarkers.Activities().Count(a => a.label.StartsWith("Harbour Arcade") && Vector3.Distance(a.pos, v.DoorPosition) < 0.01f) == 1, "the map's arcade marker is at that door");
            Event("arcade door at " + v.DoorPosition.ToString("F2"));
            SidPlayer.I.Teleport(v.outside.position, v.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            var door = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == v.room && !SidRoom.Of(i.transform));
            Check(door, "the street door into the arcade");
            if (door) SidGame.I.Interact(door);
            yield return Until(() => SidRoom.Current == v.room && SidPlayer.I.InInterior, 6);
            Check(waited, "went inside the arcade");
            Event("inside the arcade");
        }

        IEnumerator LeaveArcade()
        {
            var v = Arcade; var p = SidPlayer.I;
            if (SidArcadeMachine.Current) SidArcadeMachine.Current.TestExit();
            yield return null;
            if (p.IsSeated) p.Stand();
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == v.outside && SidRoom.Of(i.transform) == v.room);
            Check(exit && exit.label.Contains(SidMapMarkers.FullStreet(SidMapMarkers.ShopStreet("arcade"))), "the arcade's door back out to its street (" + (exit ? exit.label : "none") + ")");
            if (exit) SidGame.I.Interact(exit);
            yield return Until(() => !SidRoom.Current && !p.InInterior, 6);
            Check(waited && Vector3.Distance(p.transform.position, v.outside.position) < 2f && SidMapMarkers.NearestStreet(p.transform.position, 15f) == SidMapMarkers.ShopStreet("arcade"), "back out in the street at the arcade's door");
        }

        /// <summary>Step up to a machine's stool as a player would and press E: it seats you and opens the minigame menu.</summary>
        IEnumerator PlayAt(SidInteractable machine)
        {
            SidGame.I.PlaceAt(new SidSpawn { pos = machine.seat.position - machine.seat.forward * 0.7f + Vector3.up * 0.05f, yaw = Quaternion.LookRotation(machine.seat.forward).eulerAngles.y, room = Arcade.room, interior = true });
            yield return new WaitForSecondsRealtime(1f);
            SidArcade.Use(machine);
            yield return new WaitForSecondsRealtime(0.3f);
        }

        IEnumerator ArcadeHostRoutine()
        {
            yield return EnterArcade();
            if (!Arcade) yield break;
            var mine = ArcadeMachines(Arcade.room.transform.position).FirstOrDefault(i => !i.occupied);
            Check(mine, "a free machine");
            if (mine) yield return PlayAt(mine);
            Check(mine && SidPlayer.I.IsSeated && SidPlayer.I.SeatedOn == mine && SidArcadeMachine.IsOpen, "sat at a machine and its menu opened");
            Event("playing in the arcade");
            yield return Until(() => Friend && InArcade(Friend.transform.position) && Friend.Current.Has(SidNetPlayer.Interior), 120);
            Check(waited, "saw the visitor come into the arcade");
            yield return Until(() => Friend && Friend.Current.Has(SidNetPlayer.Seated), 60);
            Check(waited, "saw the visitor sit at a machine");
            yield return new WaitForSecondsRealtime(1.5f);
            var theirs = Friend ? ArcadeMachines(Friend.transform.position).FirstOrDefault() : null;
            Event("host seated " + SidPlayer.I.IsSeated + " at " + SidPlayer.I.transform.position.ToString("F2") + "; visitor avatar at " + (Friend ? Friend.transform.position.ToString("F2") : "-")
                + "; nearest machine " + (theirs ? theirs.name + " " + theirs.seat.position.ToString("F2") : "-"));
            Check(theirs && theirs != mine && SidArcade.Busy(theirs), "the visitor's machine is busy here (" + (theirs ? theirs.name : "none") + ")");
            Check(SidNetPlayer.All.Count(n => n && InArcade(n.transform.position)) >= 2, "both players are in the arcade at once");
            yield return Shoot("arcade_playing");
            yield return Until(() => !Friend || !InArcade(Friend.transform.position), 90);
            Check(waited, "the visitor left the arcade");
            yield return LeaveArcade();
            float until = Time.unscaledTime + 20;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        IEnumerator ArcadeGuestRoutine()
        {
            yield return Until(() => Friend && InArcade(Friend.transform.position), 90);
            Check(waited, "the host is in the arcade");
            yield return EnterArcade();
            if (!Arcade) yield break;
            var p = SidPlayer.I;
            yield return Until(() => Friend && Friend.Current.Has(SidNetPlayer.Seated), 30);
            Check(waited, "the host is seated at a machine");
            var hostMachine = Friend ? ArcadeMachines(Friend.transform.position).FirstOrDefault() : null;
            Check(hostMachine && SidArcade.Busy(hostMachine), "the host's machine is busy");
            if (hostMachine) SidArcade.Use(hostMachine);
            yield return null;
            Check(!p.IsSeated && !SidArcadeMachine.IsOpen, "can't play at the host's machine");
            var other = ArcadeMachines(Arcade.room.transform.position).FirstOrDefault(i => !i.occupied && i != hostMachine && !SidArcade.Busy(i));
            Check(other, "a free machine");
            if (other) yield return PlayAt(other);
            Check(other && p.IsSeated && p.SeatedOn == other && SidArcadeMachine.IsOpen, "sat at another machine and its menu opened");
            Event("playing at " + p.transform.position.ToString("F2") + ", stool " + (other ? other.seat.position.ToString("F2") : "-"));
            yield return new WaitForSecondsRealtime(8);
            yield return Shoot("arcade_playing");
            yield return LeaveArcade();
            yield return new WaitForSecondsRealtime(4);
            Event("leaving the town");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession, 15);
        }
    }
}
