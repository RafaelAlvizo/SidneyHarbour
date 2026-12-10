using System.Collections.Generic;
using System.Linq;

namespace SidneyHarbor.Game
{
    /// <summary>The local friends list used by the phone.</summary>
    public static class SidPhoneFriends
    {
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
        }
    }
}
