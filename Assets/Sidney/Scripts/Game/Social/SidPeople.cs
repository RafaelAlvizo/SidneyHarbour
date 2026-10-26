using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The People &amp; friends window (P, the chat box, the phone, the pause menu, the profile): players in town
    /// with their voice controls, your friends with who's online and a Join button when they host, friend requests both
    /// ways, finding players by nametag, and the players you blocked.  Drawn by SidPeopleView.</summary>
    public static class SidPeople
    {
        static GameObject root;
        public static bool IsOpen => root;

        /// <summary>Open on <paramref name="tab"/> ("town", "friends", "requests", "find", "blocked"), or the most useful one.</summary>
        public static void Open() => Open(null);
        public static void Open(string tab)
        {
            if (!SidGame.I) return;
            if (root) { root.GetComponent<SidPeopleView>()?.Show(tab ?? "town"); return; }
            if (tab == null) tab = SidFriends.RequestCount > 0 ? "requests" : SidOnline.InSession ? "town" : "friends";
            var body = SidUI.Modal("People & friends", out root, 1300, 900, Subtitle(), SidWindows.CloseTop);
            root.name = "People window";
            SidWindows.Push(root, () => { root = null; SidFriends.Watching = false; });
            SidAudio.Play("ui_open", 0.5f, true);
            root.AddComponent<SidPeopleView>().Build(body, tab);
            SidFriends.Watching = true; SidFriends.Refresh();
        }

        static string Subtitle() => SidFriends.Available || SidAccount.SignedIn
            ? "Friends stay with your account · " + SidAccount.Nametag
            : "Players in this town · sign in with an account to keep friends";
    }
}
