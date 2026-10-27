using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Car security (F beside your own car): who may drive it while friends visit online - everyone, friends
    /// only, selected players, or only you - and which players.  Anyone may still ride along as a passenger.  The setting
    /// and the selected drivers are saved with your game (SidState); your friends are kept with your settings, so they
    /// are the same in every save.  SidNetPlayer publishes the choice and the host enforces it.</summary>
    public static class SidCarSettings
    {
        /// <summary>How close to your car the prompt appears (from its centre; the car is 3.5 m long).</summary>
        public const float Reach = 3.6f;
        static GameObject root;
        public static bool IsOpen => root;

        internal static readonly (SidCarAccess access, string name, string about)[] Options =
        {
            (SidCarAccess.Everyone, "Everyone", "Any player in your town can take the wheel."),
            (SidCarAccess.Friends, "Friends only", "Only your friends can drive: your account friends, and anyone you mark below."),
            (SidCarAccess.Selected, "Selected players", "Only the players you pick can drive. They stay allowed next time they visit."),
            (SidCarAccess.OwnerOnly, "Owner only", "Nobody but you can drive your car."),
        };

        /// <summary>"F · Car settings" shows: you are on foot beside your own car, playing.</summary>
        public static bool PromptVisible
        {
            get
            {
                var g = SidGame.I; var pl = SidPlayer.I;
                if (!g || !g.Started || g.Mode != SidGame.GameMode.Play || !pl || !SidVehicle.Available) return false;
                if (pl.InVehicle || pl.RidingIn || pl.IsSeated || pl.Swimming || pl.InInterior) return false;
                var d = SidVehicle.Player.transform.position - pl.transform.position;
                return Mathf.Abs(d.y) < 2.5f && new Vector2(d.x, d.z).sqrMagnitude < Reach * Reach;
            }
        }

        public static void Open()
        {
            if (root || SidGame.I == null || !SidGame.I.Started || SidSave.State == null) return;
            var body = SidUI.Modal("Car security", out root, 1180, 860, "Choose who can drive your car. Anyone can still hop in as a passenger.", SidWindows.CloseTop);
            SidWindows.Track(root);
            SidAudio.Play("ui_open", 0.5f, true);
            root.AddComponent<SidCarSettingsView>().Build(body);
        }

        // ------------------------------------------------------------ players
        public struct Entry { public string id, name; public bool here; }

        /// <summary>Players in town now (other than us), then the remembered ones from <paramref name="saved"/>.
        /// Remembered names follow a player who renamed themselves.</summary>
        public static List<Entry> Roster(IEnumerable<SidPlayerRef> saved)
        {
            var me = SidSave.Settings.PlayerId;
            var list = new List<Entry>();
            var keep = saved.Where(r => r != null && !string.IsNullOrEmpty(r.id)).ToList();
            foreach (var p in SidNetPlayer.All)
            {
                if (!p || !p.IsSpawned || p.IsOwner) continue;
                var id = p.Key;
                if (string.IsNullOrEmpty(id) || id == me || list.Exists(e => e.id == id)) continue;
                list.Add(new Entry { id = id, name = p.PlayerName, here = true });
                foreach (var r in keep) if (r.id == id) r.name = p.PlayerName;
            }
            foreach (var r in keep)
                if (r.id != me && !list.Exists(e => e.id == r.id)) list.Add(new Entry { id = r.id, name = string.IsNullOrEmpty(r.name) ? "Friend" : r.name });
            return list;
        }

        public static void SetFriend(string id, string name, bool on)
        {
            var friends = SidSave.Settings.playerFriends;
            friends.RemoveAll(f => f.id == id);
            if (on) friends.Add(new SidPlayerRef { id = id, name = name });
            SidSave.SaveSettings();
            Changed(false);
        }

        internal static void SetDriver(string id, string name, bool on)
        {
            var drivers = SidSave.State.carDrivers;
            drivers.RemoveAll(d => d.id == id);
            if (on) drivers.Add(new SidPlayerRef { id = id, name = name });
            Changed(true);
        }

        internal static void SetAccess(SidCarAccess access)
        {
            if (SidSave.State.carAccess == access) return;
            SidSave.State.carAccess = access;
            Changed(true);
        }

        /// <summary>Saved straight away, and published so the host applies it.</summary>
        static void Changed(bool game)
        {
            if (game && SidGame.I && SidGame.I.Started) SidGame.I.SaveNow(false);
            if (SidNetPlayer.Local) SidNetPlayer.Local.RefreshCarSecurity();
        }
    }
}
