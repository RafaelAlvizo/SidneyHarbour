using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Shared boats online (the state is SidNetPlayer's, SidNetPlayerBoat.cs).  On every machine a copy of each
    /// friend's boat floats where its owner's machine says, and the friend sits at its helm while they drive.  Our own boat
    /// is simulated here only.  Nothing runs outside an online session.</summary>
    public class SidNetBoats : MonoBehaviour
    {
        static SidNetBoats I;
        static readonly Dictionary<ulong, SidPlayerBoat> copies = new Dictionary<ulong, SidPlayerBoat>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I) return;
            var go = new GameObject("Sidney net boats"); DontDestroyOnLoad(go);
            I = go.AddComponent<SidNetBoats>();
        }
        void OnDestroy() { if (I == this) I = null; }

        /// <summary>Friend <paramref name="owner"/>'s boat as this town shows it (null when they have none here).</summary>
        public static SidPlayerBoat CopyOf(ulong owner) => copies.TryGetValue(owner, out var v) && v ? v : null;
        public static int CopyCount => copies.Values.Count(v => v);

        static bool Online => SidOnline.InSession && SidNetPlayer.Local && SidGame.I && SidGame.I.Started;

        void Update()
        {
            if (!Online) { if (copies.Count > 0) foreach (var id in copies.Keys.ToList()) Drop(id); return; }
            foreach (var p in SidNetPlayer.All)
            {
                if (!p || !p.IsSpawned || p.IsOwner) continue;
                var s = p.BoatInfo;
                if (s.has == 0) { if (copies.ContainsKey(p.OwnerClientId)) Drop(p.OwnerClientId); continue; }
                if (!copies.TryGetValue(p.OwnerClientId, out var v) || !v)
                {
                    v = SidPlayerBoat.CreateCopy(p.PlayerName, s.pos, s.rot);
                    if (!v) continue;
                    copies[p.OwnerClientId] = v;
                    SidOnline.Log("boat copy for client " + p.OwnerClientId + " (" + p.PlayerName + ")");
                }
                v.Follow(s.pos, s.rot, s.speed, s.aboard != 0);
            }
            foreach (var id in copies.Keys.ToList())
            {
                var p = SidNetPlayer.ById(id);
                if (!(p && p.HasBoat && copies[id])) Drop(id);
            }
        }

        static void Drop(ulong id)
        {
            copies.TryGetValue(id, out var v); copies.Remove(id);
            if (!v) return;
            foreach (var p in SidNetPlayer.All) if (p && p.Avatar && p.Avatar.transform.IsChildOf(v.transform)) p.LeaveCarSeat();
            SidOnline.Log("boat copy for client " + id + " removed");
            Destroy(v.gameObject);
        }

        /// <summary>Where a player's avatar sits while they drive their boat, as this town shows it (null when they don't).</summary>
        public static Transform SeatFor(SidNetPlayer p)
        {
            if (!p || p.BoatInfo.aboard == 0 || !copies.TryGetValue(p.OwnerClientId, out var v) || !v) return null;
            return v.HelmSeat;
        }
    }
}
