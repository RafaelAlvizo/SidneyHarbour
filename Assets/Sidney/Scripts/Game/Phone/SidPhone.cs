namespace SidneyHarbor.Game
{
    /// <summary>The phone, whichever screen a request needs (SH-051).  The new phone (<see cref="SidPhoneScreen"/>: its apps, the
    /// Inventory and Friends pages, Add Friends, Wallet, Call My Car) takes everything except the tabs that still live in the older
    /// tabbed window (<see cref="SidPhoneTabs"/>: Map, Journal, Jobs, Mystery, Actions, and the legacy profile / settings panels).</summary>
    public static class SidPhone
    {
        static bool Legacy(string which)
        {
            switch ((which ?? "").Trim().ToLowerInvariant())
            {
                case "map": case "journal": case "jobs": case "mystery": case "actions": case "profile": case "settings": return true;
                default: return false;
            }
        }

        /// <summary>Open the phone on <paramref name="which"/>: null / "home" for the apps; "inventory" (or "bag"), "friends", "requests",
        /// "add-friends", "wallet", "car", "house" on the new phone; "map", "journal", "jobs", "mystery", "actions" in the tabbed window.</summary>
        public static void Open(string which = null)
        {
            if (Legacy(which))
            {
                if (SidPhoneScreen.IsOpen) SidPhoneScreen.Close();
                SidPhoneTabs.Open(which);
                return;
            }
            if (SidPhoneTabs.IsOpen) SidPhoneTabs.Close();
            SidPhoneScreen.Open(which);
        }

        /// <summary>Either phone is up.</summary>
        public static bool IsOpen => SidPhoneTabs.IsOpen || SidPhoneScreen.IsOpen;

        public static void Close()
        {
            SidPhoneTabs.Close();
            SidPhoneScreen.Close();
        }

        internal static void SyncMode(SidGame.GameMode mode)
        {
            SidPhoneTabs.SyncMode(mode);
            SidPhoneScreen.SyncMode(mode);
        }

        /// <summary>The pointer is on the new phone or the HUD's controls (a click there is not a click in the world).</summary>
        public static bool PointerOver => SidPhoneScreen.PointerOver;
        /// <summary>A text field on the phone has the keyboard: game keys leave it alone.</summary>
        public static bool Typing => SidPhoneScreen.Typing;
    }
}
