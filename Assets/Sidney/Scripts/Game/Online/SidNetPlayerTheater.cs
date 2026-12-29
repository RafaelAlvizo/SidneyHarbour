using System;
using Unity.Netcode;

namespace SidneyHarbor.Game
{
    /// <summary>SidNetPlayer's show clock: the Star Theater's films are counted from the time, so everyone in a town
    /// must agree on it closely.  Each computer's own idea of the server's clock is good to about a second; here the
    /// host's idea is shared, as how far it stands from Netcode's server time (which all players already agree on to a
    /// few hundredths), so a town watches the same frame, give or take.</summary>
    public partial class SidNetPlayer
    {
        readonly NetworkVariable<long> showClock = new NetworkVariable<long>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        /// <summary>The town's show clock now (ms since 1970).  False outside a town, or until the host has set it.</summary>
        public static bool ShowClock(out double ms)
        {
            ms = 0;
            var me = Local; var host = me && me.IsServer ? me : Host;
            if (!me || !host || !me.IsSpawned || !host.IsSpawned || !me.NetworkManager || !me.NetworkManager.IsListening) return false;
            double town = me.NetworkManager.ServerTime.Time * 1000.0;
            if (me.IsServer)
            {
                // the host keeps the mark, and moves it only when its own clock has been put right (a better measurement)
                long want = SidFirebase.ServerNow - (long)town;
                if (host.showClock.Value == 0 || Math.Abs(want - host.showClock.Value) > 400) host.showClock.Value = want;
            }
            if (host.showClock.Value == 0) return false;
            ms = town + host.showClock.Value;
            return true;
        }
    }
}
