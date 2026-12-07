using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>SidNetPlayer's town clock: one day and time for everyone in town.  The host's copy holds where the clock
    /// stood at a moment of Netcode server time (<see cref="TownClock"/>), and every game, the host's too, reads the time
    /// from that mark and the shared server time.  So the clocks can't drift apart, and they keep running whatever each
    /// player is doing (a conversation, a shop window, fishing, decorating, the pause menu, a hurried taxi: the town
    /// doesn't wait). In normal play the host marks Sidney time on entry, at midnight and after a wall-clock
    /// correction. A visitor's own day and time wait in the save (SidState.homeDay) and come back when they
    /// leave the town, or when a save written during a visit is loaded.</summary>
    public partial class SidNetPlayer
    {
        public struct TownClock : INetworkSerializeByMemcpy
        {
            public int day; public float minutes; public double at;     // the day and time at server time `at` (day 0: not set yet)
        }
        readonly NetworkVariable<TownClock> townClock = new NetworkVariable<TownClock>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        static int wroteDay = -1; static float wroteMinutes = -1;      // what the town clock last put in the save
        static bool synced;                                             // the town's clock has reached us (this visit)
        static float aheadSince = -1;                                   // our morning came before the host's new mark

        static float MinutesAt(TownClock c, double now) =>
            c.minutes + Mathf.Max(0, (float)(now - c.at)) *
            (SidWorld.UsesSidneyTime ? SidWorld.RealMinutesPerSecond : SidWorld.I ? SidWorld.I.minutesPerSecond : 1);

        /// <summary>Host: the town's clock stands at this day and time now.</summary>
        void MarkClock(int day, float minutes)
        {
            townClock.Value = new TownClock { day = day, minutes = minutes, at = NetworkManager.ServerTime.Time };
            wroteDay = day; wroteMinutes = minutes;
        }

        /// <summary>Online: put the town's day and time in the save (SidWorld, every frame).  False outside a town, and
        /// until its clock has reached us: then the clock runs as it does alone.</summary>
        public static bool FollowTownClock()
        {
            var s = SidSave.State; var game = SidGame.I;
            if (s == null) return false;
            if (SidOnline.Kind == SidOnline.Link.None) { if (synced) LeftTown(s); return false; }     // (not while the town changes host)
            var me = Local; var host = me && me.IsServer ? me : Host;
            if (!me || !host || !game || !game.Started) return false;
            double now = me.NetworkManager.ServerTime.Time;
            var c = host.townClock.Value;
            bool realTime = SidWorld.UsesSidneyTime;
            if (me.IsServer)
            {
                if (realTime)
                {
                    // SidWorld has already sampled Sidney time. Visitors extrapolate between marks.
                    if (s.day != c.day || Mathf.Abs(s.minutes - MinutesAt(c, now)) > 2 * SidWorld.RealMinutesPerSecond)
                        me.MarkClock(s.day, s.minutes);
                    synced = true;
                    return true;
                }
                // something else moved the clock (a new town, a test, the town passing to us): it stands there now
                bool moved = s.day != wroteDay || s.minutes != wroteMinutes;
                if (c.day <= 0 || (moved && (s.day != c.day || Mathf.Abs(s.minutes - MinutesAt(c, now)) > 0.5f)))
                {
                    me.MarkClock(s.day, s.minutes);
                    c = me.townClock.Value;
                }
            }
            else if (c.day <= 0) return false;                       // the host's mark is still on its way
            float minutes = MinutesAt(c, now);
            int day = c.day;
            // Wait for the host's new date at midnight so daily changes happen once.
            if (realTime) minutes = Mathf.Min(minutes, SidWorld.LastMinuteOfDay);
            else SidWorld.NormalizeClock(ref day, ref minutes);
            if (!synced)
            {
                synced = true;
                // visiting someone else's town: this save's own day and time wait for us
                if (!me.IsServer && s.homeDay <= 0) { s.homeDay = s.day; s.homeMinutes = s.minutes; s.homeWeather = s.weather; }
                s.day = day;
            }
            if (day > s.day) { aheadSince = -1; game.MorningTogether(day, minutes, !realTime && c.day > s.day); }
            if (day < s.day)
            {
                // MorningRpc arrived before the host's new mark: keep the new day for a moment
                if (!realTime)
                {
                    if (aheadSince < 0) aheadSince = Time.unscaledTime;
                    if (Time.unscaledTime - aheadSince < 5) return true;
                }
                s.day = day;
            }
            aheadSince = -1;
            s.minutes = minutes;
            wroteDay = s.day; wroteMinutes = s.minutes;
            return true;
        }

        /// <summary>The town is behind us: our own clock again, and after a visit our own day and time.</summary>
        static void LeftTown(SidState s)
        {
            synced = false; wroteDay = -1; aheadSince = -1;
            if (s.homeDay <= 0) return;
            ComeHome(s);
            if (SidWorld.I) SidWorld.I.ReplanShowers();
            if (SidGame.I && SidGame.I.Started) SidHUD.I?.Toast("Back in your own Sidney: " + s.DayName + ", " + s.Clock + ".", SidUI.Sea, 5);
        }

        static void ComeHome(SidState s)
        {
            if (s == null || s.homeDay <= 0) return;
            s.day = s.homeDay; s.minutes = s.homeMinutes; s.weather = s.homeWeather; s.homeDay = 0;
        }

        // a save written during a visit (quit to the title, a crash) loads with its own day and time
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void HookSave() { SidSave.OnMigrate -= ComeHome; SidSave.OnMigrate += ComeHome; }
    }
}
