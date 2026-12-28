using System;
using System.Collections.Generic;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>What Play Together (SidPlayTogetherScreen, the SH-044 design) needs from online play: the open towns, plain
    /// notes for its toasts, and Visit / Open Your Town / Cancel.  The screen only draws; every visit and every town that
    /// opens still goes through the same session code as before (JoinListed, HostPublic, JoinRelay for invitations).
    /// Private towns (Single Player, friends' invitations) and same-network towns (SidLanBeacon, kept for the tests) work
    /// as they did; Play Together simply doesn't offer codes or the local network any more.</summary>
    public partial class SidOnline
    {
        /// <summary>One town in the Play Together list.</summary>
        public sealed class OpenTown
        {
            public string id, name;
            public int here, max;
            public bool canVisit;
        }

        static readonly List<OpenTown> noTowns = new List<OpenTown>();
        List<OpenTown> openTowns = new List<OpenTown>();
        bool townsKnown, townsLoading;
        string townsProblem, heading;
        int townsVersion;

        /// <summary>Public towns with room or full, the busiest with room first (refreshed every few seconds while Play Together is open).</summary>
        public static IReadOnlyList<OpenTown> OpenTowns => I ? I.openTowns : noTowns;
        /// <summary>The list has come back at least once since Play Together opened.</summary>
        public static bool TownsKnown => I && I.townsKnown;
        /// <summary>A query is under way.</summary>
        public static bool TownsLoading => I && I.townsLoading;
        /// <summary>Why the last query failed (null when it worked).</summary>
        public static string TownsProblem => I ? I.townsProblem : null;
        /// <summary>Goes up every time a query comes back (or fails), so the screen knows a refresh has finished.</summary>
        public static int TownsVersion => I ? I.townsVersion : 0;
        /// <summary>The town a visit under way is heading to ("Kim's Town", "Kim's town" for an invitation); null otherwise.</summary>
        public static string Heading => I && I.busy ? I.heading : null;

        /// <summary>Plain notes for Play Together: a visit that didn't work, why the game came back to the title, an
        /// invitation being checked.  <c>why</c> is None for a friendly note.</summary>
        public static event Action<string, Problem> Notice;
        static void Notify(string message, Problem why)
        {
            if (string.IsNullOrEmpty(message)) return;
            try { Notice?.Invoke(message, why); } catch (Exception e) { Debug.LogException(e); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetLobbyStatics() { Notice = null; }

        // ------------------------------------------------------------ window
        /// <summary>Play Together, straight to its list of towns.</summary>
        public static void ShowLobby() => ShowLobby(false);

        /// <summary>Open Play Together (one at a time).  <paramref name="intro"/>: the title's button, which first shows "How
        /// Play Together Works" unless the player chose Never Show Again.  It is a window on SidWindows' stack (the title steps
        /// aside, Esc reaches it), and the town list is asked for while it is open.</summary>
        static void ShowLobby(bool intro)
        {
            Ensure();
            if (PlayTogetherClosed("Play Together")) return;      // SH-088: the window itself stays shut
            if (I.lobby) return;
            if (!InSession) I.personalTown = false;
            I.freshPublic = null; I.publicListStale = false;
            var screen = SidPlayTogetherScreen.Create(SidUI.RootRT, intro && !SidSave.Settings.hidePlayTogetherIntro);
            var root = screen.gameObject;
            I.lobby = root;
            SidWindows.Push(root, () => { if (I && I.lobby == root) { I.lobby = null; I.freshPublic = null; } });
            I.StartCoroutine(I.ListPublic(root));
        }

        /// <summary>Is Play Together open?</summary>
        public static bool LobbyOpen => I && I.lobby;

        /// <summary>The refresh button: ask for the list again now (at most every 1.5 s, Lobby's limit).</summary>
        public static void RefreshTowns() { if (I) I.publicListStale = true; }

        /// <summary>Visit: join this listed town (checked against a fresh list first; a full or closed town is refused, never swapped).</summary>
        public static void Visit(string id, string name) { Ensure(); if (PlayTogetherClosed("visit a town")) return; I.JoinListed(id, name); }

        /// <summary>Open Your Town ▸ Start Playing: open a new public town, listed for everyone, and step into it.</summary>
        public static void OpenYourTown() { Ensure(); if (PlayTogetherClosed("open your town")) return; I.HostPublic(); }

        /// <summary>Cancel / Back while a visit or an opening is under way: it stops at its next step; a town reached meanwhile is left again.</summary>
        public static void CancelAttempt() { if (I && I.busy) { I.cancelAttempt = true; Log("cancel requested"); } }

        // ------------------------------------------------------------ the list's rows
        static OpenTown ToOpenTown(ISessionInfo s)
        {
            Occupancy(s, out var here, out _, out var max);
            return new OpenTown { id = s.Id, name = DisplayName(s.Name), here = here, max = max, canVisit = Joinable(s) };
        }

        static bool IsFull(ISessionInfo s) => s.MaxPlayers > 0 && OpenSeats(s) == 0 && !s.IsLocked && !s.HasPassword;

        /// <summary>A town's name as players read it: "Kim's Town" (sessions are named "Kim's public Sidney").</summary>
        public static string DisplayName(string sessionName)
        {
            var n = (sessionName ?? "").Trim().Replace("\r", " ").Replace("\n", " ");
            foreach (var suffix in new[] { "'s public Sidney", "'s Sidney" })
                if (n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) { n = n.Substring(0, n.Length - suffix.Length) + "'s Town"; break; }
            return n.Length == 0 ? "A Sidney town" : n;
        }

        /// <summary>Last four letters or digits of a town's id: told apart two towns that share a name.</summary>
        public static string ShortTag(string id) => TownTag(id);
    }
}
