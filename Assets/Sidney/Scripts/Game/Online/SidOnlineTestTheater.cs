using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The theater routines of the online test (Tools/test_online_on_d.ps1 -Scenario theater): two players watch the
    /// film that comes with the build.  The visitor's own idea of the time is put 7 s wrong first, so only the host's shared
    /// show clock can bring the two pictures together.  theaterhost sits down, theaterguest comes in after it, finds the
    /// host's seat busy and takes another; both note where their film is against this computer's clock for 40 s, and the
    /// visitor compares the two.</summary>
    public partial class SidOnlineTest
    {
        const double TheaterSkewMs = 7000;
        SidStore TheaterStore => SidStore.Get(SidTheater.StoreId);
        bool InTheater(Vector3 p) { var v = TheaterStore; return v && v.room && Vector3.Distance(p, v.room.transform.position) < 16f && Mathf.Abs(p.y - v.room.transform.position.y) < 4f; }
        IEnumerable<SidInteractable> TheaterSeats(Vector3 near) =>
            SidInteractable.All.Where(i => i && i.kind == SidKind.Theater && i.id == "seat" && TheaterStore && SidRoom.Of(i.transform) == TheaterStore.room)
                .OrderBy(i => Vector3.ProjectOnPlane(i.seat.position - near, Vector3.up).sqrMagnitude);

        IEnumerator EnterTheater()
        {
            var v = TheaterStore;
            Check(v && v.outside && v.room, "the Star Theater is in this town");
            if (!v) yield break;
            SidPlayer.I.Teleport(v.outside.position, v.outside.eulerAngles.y + 180);
            yield return new WaitForSecondsRealtime(0.5f);
            var door = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == v.room && !SidRoom.Of(i.transform));
            Check(door, "the street door into the theater");
            if (door) SidGame.I.Interact(door);
            yield return Until(() => SidRoom.Current == v.room && SidPlayer.I.InInterior, 6);
            Check(waited, "went inside the theater");
            Event("inside the theater");
        }

        IEnumerator LeaveTheater()
        {
            var v = TheaterStore; var p = SidPlayer.I;
            if (p.IsSeated) p.Stand();
            var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target == v.outside && SidRoom.Of(i.transform) == v.room);
            Check(exit, "the theater's door back out");
            if (exit) SidGame.I.Interact(exit);
            yield return Until(() => !SidRoom.Current && !p.InInterior, 6);
            Check(waited && Vector3.Distance(p.transform.position, v.outside.position) < 2f, "back out in the street at the door");
        }

        string FilmLog(string who) => Path.Combine(dir, who + "-film.csv");

        /// <summary>Where the film is here, ten times a second: this computer's clock (ms), the film's time (s), on the screen or not.</summary>
        IEnumerator NoteFilm(float seconds)
        {
            var lines = new List<string>(); float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end)
            {
                var t = SidTheater.I;
                if (t) lines.Add(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + "," + t.FilmTime.ToString("0.000", Inv) + "," + (t.State == SidTheater.Show.Film ? 1 : 0));
                yield return new WaitForSecondsRealtime(0.1f);
            }
            var tmp = FilmLog(role) + ".tmp"; File.WriteAllLines(tmp, lines); File.Move(tmp, FilmLog(role));
            Event("noted the film " + lines.Count(l => l.EndsWith(",1")) + " times of " + lines.Count);
        }

        static List<(long at, double film)> ReadFilm(string path) => File.ReadAllLines(path).Select(l => l.Split(',')).Where(f => f.Length == 3 && f[2] == "1")
            .Select(f => (long.Parse(f[0], Inv), double.Parse(f[1], Inv))).ToList();

        IEnumerator TheaterHostRoutine()
        {
            yield return EnterTheater();
            if (!TheaterStore) yield break;
            var seat = TheaterSeats(TheaterStore.room.transform.position).FirstOrDefault(i => !i.occupied);
            if (seat) SidTheater.Use(seat);
            Check(seat && SidPlayer.I.SeatedOn == seat, "sat down in the theater");
            yield return Until(() => Friend && InTheater(Friend.transform.position) && Friend.Current.Has(SidNetPlayer.Seated), 120);
            Check(waited, "saw the visitor come in and sit down");
            yield return new WaitForSecondsRealtime(1.5f);
            var theirs = Friend ? TheaterSeats(Friend.transform.position).FirstOrDefault() : null;
            Check(theirs && theirs != seat && SidRestaurant.Busy(theirs), "the visitor's seat is busy here");
            yield return NoteFilm(40);
            yield return Shoot("theater_seated");
            yield return Until(() => !Friend || !InTheater(Friend.transform.position), 60);
            Check(waited, "the visitor left the theater");
            yield return LeaveTheater();
            float until = Time.unscaledTime + 20;
            while (SidNetPlayer.All.Count > 1 && Time.unscaledTime < until) yield return null;
        }

        IEnumerator KeepClockWrong(FieldInfo offset)
        {
            long wrote = long.MinValue;
            while (true)
            {
                long now = (long)offset.GetValue(null);
                if (now != wrote) { wrote = now + (long)TheaterSkewMs; offset.SetValue(null, wrote); }
                yield return null;
            }
        }

        IEnumerator TheaterGuestRoutine()
        {
            // this copy's own clock is 7 s wrong for the whole visit, however often the game puts it right
            var offset = typeof(SidFirebase).GetField("serverOffset", BindingFlags.Static | BindingFlags.NonPublic);
            Check(offset != null, "this copy's clock can be set wrong");
            if (offset == null) yield break;
            StartCoroutine(KeepClockWrong(offset));

            yield return Until(() => Friend && InTheater(Friend.transform.position) && Friend.Current.Has(SidNetPlayer.Seated), 90);
            Check(waited, "the host is seated in the theater");
            yield return EnterTheater();
            if (!TheaterStore) yield break;
            var p = SidPlayer.I;
            yield return new WaitForSecondsRealtime(1f);
            var hostSeat = Friend ? TheaterSeats(Friend.transform.position).FirstOrDefault() : null;
            Check(hostSeat && SidRestaurant.Busy(hostSeat), "the host's seat is busy");
            if (hostSeat) SidTheater.Use(hostSeat);
            Check(!p.IsSeated, "can't sit in the host's seat");
            var seat = TheaterSeats(hostSeat ? hostSeat.seat.position : p.transform.position).FirstOrDefault(i => i != hostSeat && !i.occupied);
            if (seat) SidTheater.Use(seat);
            Check(seat && p.SeatedOn == seat, "sat down in the seat beside");
            double apart = SidFirebase.ServerNow - SidTheater.Clock;
            Check(Math.Abs(apart - TheaterSkewMs) < 1500, "the show runs on the host's clock, not on this copy's (" + apart.ToString("0", Inv) + " ms apart)");
            yield return NoteFilm(40);
            yield return Shoot("theater_seated");
            yield return Until(() => File.Exists(FilmLog("host")), 30);
            Check(waited, "the host noted its film too");
            if (waited)
            {
                var host = ReadFilm(FilmLog("host")); var mine = ReadFilm(FilmLog(role)); var diffs = new List<double>(); int j = 0;
                foreach (var (at, film) in mine)
                {
                    while (j + 1 < host.Count && Math.Abs(host[j + 1].at - at) <= Math.Abs(host[j].at - at)) j++;
                    if (host.Count == 0 || Math.Abs(host[j].at - at) > 150) continue;
                    diffs.Add(Math.Abs(film - (host[j].film + (at - host[j].at) / 1000.0)));
                }
                diffs.Sort();
                double mid = diffs.Count > 0 ? diffs[diffs.Count / 2] : 99, most = diffs.Count > 0 ? diffs[(int)(diffs.Count * 0.9)] : 99;
                Check(diffs.Count > 80 && mid < 0.7 && most < 1.2, "both see the same moment (" + diffs.Count + " times compared: " + mid.ToString("0.00", Inv) + " s apart in the middle, 9 of 10 within " + most.ToString("0.00", Inv) + " s)");
            }
            yield return LeaveTheater();
            yield return new WaitForSecondsRealtime(3);
            Event("leaving the town");
            SidOnline.Leave();
            yield return Until(() => !SidOnline.InSession, 15);
        }
    }
}
