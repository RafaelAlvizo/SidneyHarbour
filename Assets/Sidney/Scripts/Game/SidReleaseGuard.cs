#if SIDNEY_RELEASE
using System;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Public release builds only (Tools/release.ps1 defines SIDNEY_RELEASE).  The development switches
    /// (-sidneySaveDir, -sidneyFirebaseConfig, the -sidney...Test and ...Audit drivers) are for the team's own
    /// builds: a released game started with any of them closes at once, before any game code has read them.
    /// The server's own rules remain the real protection; this only keeps the test tools out of players' hands.</summary>
    static class SidReleaseGuard
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Check()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 1; i < args.Length; i++)
            {
                if (!args[i].StartsWith("-sidney", StringComparison.OrdinalIgnoreCase)) continue;
                Debug.LogError("Sidney Harbour: development options are not available in this build. Closing.");
                try { System.Diagnostics.Process.GetCurrentProcess().Kill(); } catch { }
                Environment.Exit(1);
            }
        }
    }
}
#endif
