using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>House state and decisions belong to the host. All requests are bound to the sender's player
    /// object; knowing another house/player ID never grants ownership. No client writes another player's house.</summary>
    public partial class SidNetPlayer
    {
        static readonly Dictionary<ulong, SidSharedHouse> serverHouses = new Dictionary<ulong, SidSharedHouse>();
        // Host reservations include both parcels of a two-lot home.
        static readonly Dictionary<ulong, string> serverPlots = new Dictionary<ulong, string>();
        readonly NetworkVariable<FixedString128Bytes> houseInside = new NetworkVariable<FixedString128Bytes>();
        readonly NetworkVariable<FixedString128Bytes> houseIdentity = new NetworkVariable<FixedString128Bytes>();
        public string HouseInside => houseInside.Value.ToString();
        public string HouseIdentity => houseIdentity.Value.ToString();
        float houseTimer, houseTokens = 12, houseStamp;
        float policeTimer, enterUntil;
        float leaveUntil;
        string leavingHouse;
        float identifyAfter;
        bool sendingIdentity, verifyingIdentity;
        readonly List<string> verifiedFriends = new List<string>();
        string publishedPlot;

        void HouseSpawned()
        {
            if (IsServer && IsOwner) { serverHouses.Clear(); serverPlots.Clear(); }
            if (IsOwner) { publishedPlot = null; houseTimer = 0; }
        }

        /// <summary>Test: hold our house back from the host for now (as a slow account check does).</summary>
        internal static bool TestHoldHouse;
        void PublishHouse()
        {
            if (TestHoldHouse) return;
            if (!IsOwner || !SidGame.I || !SidGame.I.Started || (houseTimer -= Time.unscaledDeltaTime) > 0) return;
            houseTimer = 1;
            if (string.IsNullOrEmpty(HouseIdentity))
            {
                if (!sendingIdentity && Time.unscaledTime >= identifyAfter) StartCoroutine(SendHouseIdentity());
                return;
            }
            var housing = SidHousing.I;
            if (!housing || !housing.Online || housing.Choosing || housing.Building) return;             // housing hasn't taken up the town's lots yet
            // no house in this town until you've chosen your lot here
            var own = housing.Choosing ? null : housing.Owned;
            string plot = own == null ? "" : own.plotId + "|" + own.type;
            if (publishedPlot == plot && (own == null || SidHouseSecurity.Own != null)) return;
            if (string.IsNullOrEmpty(Key)) return;
            publishedPlot = plot;
            HouseRegisterRpc(own == null ? "" : JsonUtility.ToJson(own));
            HouseRosterRpc();
        }

        IEnumerator SendHouseIdentity()
        {
            sendingIdentity = true; identifyAfter = Time.unscaledTime + 30;
            string token = "", uid = "";
            if (SidAccount.SignedIn && !SidAccount.Automated)
            {
                string error = null;
                yield return SidAccount.Token((value, why) => { token = value; error = why; });
                if (error != null) { sendingIdentity = false; yield break; }
                uid = SidAccount.Uid;
            }
            if (IsSpawned) HouseIdentifyRpc(token ?? "", uid, SidSave.Settings.PlayerId);
            sendingIdentity = false;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void HouseIdentifyRpc(string token, string uid, string key, RpcParams rpc = default)
        {
            if (!HouseSender(rpc) || verifyingIdentity || token == null || token.Length > 16000 || uid == null || uid.Length > 80
                || !Guid.TryParseExact(key, "N", out _)) return;
            StartCoroutine(VerifyHouseIdentity(token, uid, key));
        }

        IEnumerator VerifyHouseIdentity(string token, string uid, string key)
        {
            verifyingIdentity = true;
            try
            {
                string identity;
                var friends = new List<string>();
                if (string.IsNullOrEmpty(uid))
                {
                    if (!string.IsNullOrEmpty(AccountId)) yield break;
                    identity = "local:" + key;
                }
                else
                {
                    // Never accept an owner-written account ID as proof. The host checks the sign-in token
                    // with the existing account service. Tokens are neither saved, broadcast nor logged.
                    SidFirebase.Reply reply = null;
                    yield return SidFirebase.Auth("lookup", new Dictionary<string, object> { { "idToken", token } }, r => reply = r);
                    var user = reply != null && reply.Ok ? reply.Json.L("users")?.FirstOrDefault() as Dictionary<string, object> : null;
                    if (user == null || user.S("localId") != uid) yield break;
                    identity = "account:" + uid;
                    yield return SidFirebase.Db("GET", "social/" + SidFirebase.Seg(uid) + "/friends", token, null, r => reply = r);
                    if (reply.Ok && reply.Value is Dictionary<string, object> data)
                        friends.AddRange(data.Keys.Select(id => "account:" + id));
                    // Failed friend reads fail closed: Friends only never falls back to a client assertion.
                }
                if (!IsSpawned || !string.IsNullOrEmpty(HouseIdentity) && HouseIdentity != identity
                    || All.Any(p => p && p != this && p.IsSpawned && p.HouseIdentity == identity)) yield break;
                houseIdentity.Value = new FixedString128Bytes(identity);
                verifiedFriends.Clear(); verifiedFriends.AddRange(friends);
                if (serverHouses.TryGetValue(OwnerClientId, out var h) && !h.friends.OrderBy(s => s).SequenceEqual(verifiedFriends.OrderBy(s => s)))
                { h.friends = verifiedFriends.ToList(); h.revision++; BroadcastPolicy(h); }
            }
            finally { verifyingIdentity = false; }
        }

        void HouseDespawned()
        {
            if (IsServer && serverHouses.TryGetValue(OwnerClientId, out var h))
            {
                bool running = NetworkManager && NetworkManager.IsListening && !NetworkManager.ShutdownInProgress;
                if (running) foreach (var p in All.ToArray()) if (p && p.IsSpawned && p.HouseInside == h.Id) p.RevokeHouse("The house owner has left town.");
                serverHouses.Remove(OwnerClientId);
                var relay = Host;
                if (running && relay) relay.HouseGoneRpc(h.Id);
            }
            if (IsServer) serverPlots.Remove(OwnerClientId);       // their lot shows a neighbour's house again
            if (IsOwner) { SidHouseSecurity.ClearSession(); if (IsServer) { serverHouses.Clear(); serverPlots.Clear(); } }
        }

        void HouseTick()
        {
            if (!IsServer || (policeTimer -= Time.unscaledDeltaTime) > 0) return;
            policeTimer = .25f;
            foreach (var h in serverHouses.Values)
            {
                var ctx = SidHouseSession.Context(h.Id);
                if (ctx == null || !InHouse(h, ctx)) continue;
                // A reliable exit request can arrive before the owner's movement sample. Do not mistake
                // that old position for a new trespass; other houses and every action are still checked.
                if (leavingHouse == h.Id && Time.unscaledTime < leaveUntil) return;
                if (h.client == OwnerClientId) { houseInside.Value = new FixedString128Bytes(h.Id); return; }
                if (HouseInside != h.Id || !Allowed(h, this, SidHouseAction.Enter))
                    RevokeHouse("Ask the owner before entering this house.", ctx);
                return;
            }
            if (Time.unscaledTime > enterUntil && !string.IsNullOrEmpty(HouseInside)) houseInside.Value = default;
        }

        bool HouseSender(RpcParams rpc)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return false;
            houseTokens = Mathf.Min(12, houseTokens + (Time.unscaledTime - houseStamp) * 6);
            houseStamp = Time.unscaledTime;
            if (houseTokens < 1) return false;
            houseTokens--; return true;
        }

        static bool ReadHouse(string json, out SidHouse h)
        {
            h = null;
            if (string.IsNullOrEmpty(json) || json.Length > 120000) return false;
            try { h = JsonUtility.FromJson<SidHouse>(json); } catch { return false; }
            if (h == null || h.items == null || h.items.Count > 512 || h.security == null) return false;
            h.security.Normalize();
            if (h.security.allowed.Count > 256) return false;
            var housing = SidHousing.I; var plot = housing ? housing.Plot(h.plotId) : null;
            var type = housing ? housing.Type(h.type) : null;
            if (plot == null || !plot.frame || !plot.room || !plot.arrive || type == null || !plot.types.Contains(type.id) || !plot.Takes(type)) return false;
            var ids = new HashSet<string>();
            foreach (var p in h.items)
                if (p == null || string.IsNullOrEmpty(p.uid) || p.uid.Length > 128 || !ids.Add(p.uid) || SidCatalog.Get(p.item) == null
                    || !p.local || (p.mount != "floor" && p.mount != "rug" && p.mount != "wall" && p.mount != "surface")
                    || !Finite(p.lx) || !Finite(p.ly) || !Finite(p.lz) || !Finite(p.lyaw)
                    || Mathf.Abs(p.lx) > 50 || Mathf.Abs(p.lz) > 50 || p.ly < -1 || p.ly > 15) return false;
            // the house's garden (both its views draw from it): sane sizes, known crops, garden pieces
            if (h.garden == null) h.garden = new SidGardenData();
            SidGardenRules.Sanitize(h.garden);           // (what it can't accept is dropped: a garden never keeps a house out of town)
            return true;
        }

        /// <summary>This player stands in that house: in its rooms or out in its garden.</summary>
        bool InHouse(SidSharedHouse h, SidHomeContext ctx) => ctx != null && ctx.ContainsInterior(transform.position) || SidHomeGarden.InsideGarden(h.Id, transform.position);

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        bool HoldsPlot(string plotId) => serverPlots.TryGetValue(OwnerClientId, out var p) && Lots(p)[0] == plotId;
        /// <summary>The lots a claim holds: "lot", or "lot+partner" for a two-lot house (House 2).</summary>
        static string[] Lots(string claim) => (claim ?? "").Split('+');

        HashSet<string> OtherPlayersLots(SidHousing housing)
        {
            var taken = new HashSet<string>(serverPlots.Where(p => p.Key != OwnerClientId).SelectMany(p => Lots(p.Value)));
            // A remodel keeps its old footprint until the replacement is registered.
            foreach (var entry in serverHouses)
            {
                if (entry.Key == OwnerClientId) continue;
                var house = entry.Value.house;
                taken.UnionWith(Lots(SidHousing.ClaimId(housing.Plot(house.plotId), housing.Type(house.type))));
            }
            return taken;
        }

        internal void PublishDesign() { publishedPlot = null; houseTimer = 0; }

        internal void AssignHome(int request, string design, string preferred) => AssignHomeRpc(request, design ?? "", preferred ?? "");

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void AssignHomeRpc(int request, string design, string preferred, RpcParams rpc = default)
        {
            var hs = SidHousing.I;
            if (!HouseSender(rpc) || !hs || !hs.Ready || !hs.Online) { Reply(request, false, ""); return; }
            var taken = OtherPlayersLots(hs);
            bool personal = SidOnline.PersonalTown && OwnerClientId == NetworkManager.ServerClientId;
            if (SidOnline.PersonalTown && !personal && !serverPlots.ContainsKey(NetworkManager.ServerClientId))
            { Reply(request, false, ""); return; }
            serverPlots.TryGetValue(OwnerClientId, out var existing);
            var homeLot = personal ? hs.Plot(preferred) : null;
            foreach (var t in new[] { hs.Type(design), hs.Starter })
            {
                if (t == null) continue;
                var plot = hs.plots.Where(p => p != null && (p == homeLot || hs.OnlinePlot(p)) && p.types.Contains(t.id) && p.Takes(t)
                        && !taken.Contains(p.id) && (!p.Pairs(t) || !taken.Contains(p.partner))
                        && (existing == null || Lots(existing)[0] == p.id))
                    .OrderByDescending(p => p == homeLot).ThenByDescending(p => p.types.Count)
                    .ThenBy(p => p.id, StringComparer.Ordinal).FirstOrDefault();
                if (plot == null) continue;
                serverPlots[OwnerClientId] = SidHousing.ClaimId(plot, t);
                Reply(request, true, plot.id + "|" + t.id);
                return;
            }
            Reply(request, false, "");
        }

        internal void ClaimPlot(int request, string plotId) => HousePlotRpc(request, plotId ?? "");
        /// <summary>A player asks for a lot in this town (before building or moving their house onto it); "" gives an
        /// unbuilt lot back. First come, first served: a lot another player holds is refused.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void HousePlotRpc(int request, string plotId, RpcParams rpc = default)
        {
            if (!HouseSender(rpc)) { Reply(request, false, "Please try again."); return; }
            if (string.IsNullOrEmpty(plotId))
            {
                if (serverHouses.TryGetValue(OwnerClientId, out var standing))
                {
                    var hs = SidHousing.I;
                    serverPlots[OwnerClientId] = SidHousing.ClaimId(hs.Plot(standing.house.plotId), hs.Type(standing.house.type));
                }
                else serverPlots.Remove(OwnerClientId);
                Reply(request, true, ""); return;
            }
            var housing = SidHousing.I;
            // a two-lot house (House 2) asks for its lot and the partner lot together: "lot+partner"
            var want = Lots(plotId); var lot = housing ? housing.Plot(want[0]) : null;
            if (!housing || lot == null || (!housing.OnlinePlot(lot) && !HoldsPlot(lot.id)) || want.Length > 2 || want.Length == 2 && (lot.partner != want[1] || housing.Plot(want[1]) == null))
            { Reply(request, false, "That lot can't take a house."); return; }
            if (serverPlots.TryGetValue(OwnerClientId, out var mine) && Lots(mine)[0] != want[0])
            { Reply(request, false, "You already have a lot in this town."); return; }
            if (OtherPlayersLots(housing).Overlaps(want))
            { Reply(request, false, want.Length > 1 ? "The neighbouring lot is already occupied." : "That lot is already occupied."); return; }
            serverPlots[OwnerClientId] = plotId;
            Reply(request, true, "");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void HouseRegisterRpc(string json, RpcParams rpc = default)
        {
            if (!HouseSender(rpc)) return;
            if (serverHouses.TryGetValue(OwnerClientId, out var old))
            {
                if (string.IsNullOrEmpty(json)) { serverHouses.Remove(OwnerClientId); serverPlots.Remove(OwnerClientId); HouseGoneRpc(old.Id); return; }
                if (!ReadHouse(json, out var moved)) return;
                if (old.house.plotId == moved.plotId && old.house.type == moved.type) { HouseSnapshotRpc(Wire(old)); return; }
                var newLot = SidHousing.I.Plot(moved.plotId);
                if (!serverPlots.TryGetValue(OwnerClientId, out var reserved) || reserved != SidHousing.ClaimId(newLot, SidHousing.I.Type(moved.type))) return;
                if (!HoldsPlot(moved.plotId)) return;
                foreach (var p in All.ToArray()) if (p && p.IsSpawned && p.HouseInside == old.Id) p.RevokeHouse("This house has moved.");
                serverHouses.Remove(OwnerClientId); HouseGoneRpc(old.Id);
            }
            // a house stands only on the lot the host gave this player
            if (!ReadHouse(json, out var h) || !HoldsPlot(h.plotId) || string.IsNullOrEmpty(HouseIdentity)
                || serverHouses.Values.Any(x => x.owner == HouseIdentity)) return;
            // a two-lot house stands only where the host gave this player both lots
            var housing = SidHousing.I; var lot = housing.Plot(h.plotId);
            if (lot.Pairs(housing.Type(h.type)) && serverPlots[OwnerClientId] != SidHousing.ClaimId(lot, housing.Type(h.type))) return;
            int slot = 0; while (serverHouses.Values.Any(x => x.slot == slot)) slot++;
            var record = new SidSharedHouse { owner = HouseIdentity, client = OwnerClientId, name = PlayerName,
                slot = slot, revision = 1, house = h, friends = verifiedFriends.ToList() };
            serverHouses[OwnerClientId] = record;
            HouseSnapshotRpc(Wire(record));
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void HouseRosterRpc(RpcParams rpc = default)
        {
            if (!HouseSender(rpc)) return;
            foreach (var h in serverHouses.Values) HouseSnapshotToRpc(Wire(h), RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));
        }

        static string Wire(SidSharedHouse h)
        {
            var copy = h.Copy();
            // Clients only need the entry decision for players in this session, not an owner's full social graph.
            copy.friends = h.friends.Where(id => All.Any(p => p && p.IsSpawned && p.HouseIdentity == id)).ToList();
            return JsonUtility.ToJson(copy);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void HouseSnapshotRpc(string json) => SidHouseSecurity.Receive(json);
        [Rpc(SendTo.SpecifiedInParams)]
        void HouseSnapshotToRpc(string json, RpcParams rpc = default) => SidHouseSecurity.Receive(json);
        [Rpc(SendTo.ClientsAndHost)]
        void HouseGoneRpc(string id) => SidHouseSecurity.Remove(id);

        internal void ChangeHousePolicy(int request, SidHousePolicy policy) => HousePolicyRpc(request, JsonUtility.ToJson(policy));
        internal void RefreshHouseFriends()
        {
            if (SidAccount.SignedIn && !SidAccount.Automated) { if (!sendingIdentity) StartCoroutine(SendHouseIdentity()); }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void HousePolicyRpc(int request, string json, RpcParams rpc = default)
        {
            if (!HouseSender(rpc) || !serverHouses.TryGetValue(OwnerClientId, out var h) || json == null || json.Length > 40000)
            { Reply(request, false, "Your house is still connecting. Please try again."); return; }
            var ctx = SidHouseSession.Context(h.Id);
            // The owner must actually be at their door; client UI visibility is not the authorization check.
            if (ctx == null || !Near(transform.position, SidHouseSession.ExitPosition(h.Id), 4))
            { Reply(request, false, "Stand near your front door to change house settings."); return; }
            SidHousePolicy policy;
            try { policy = JsonUtility.FromJson<SidHousePolicy>(json); } catch { Reply(request, false, "Those settings couldn't be read."); return; }
            if (policy == null || policy.allowed != null && policy.allowed.Count > 256)
            { Reply(request, false, "Your welcome list is full. Remove someone before adding another player."); return; }
            policy.Normalize(); h.house.security = policy; h.friends = verifiedFriends.ToList(); h.revision++;
            BroadcastPolicy(h); Reply(request, true, "");
        }

        void BroadcastPolicy(SidSharedHouse h)
        {
            HouseSnapshotRpc(Wire(h));
            foreach (var p in All.ToArray())
                if (p && p.IsSpawned && p.HouseInside == h.Id && !Allowed(h, p, SidHouseAction.Enter)) p.RevokeHouse("This home's access has changed.");
        }

        internal void RequestHouse(int request, string id, SidHouseAction action) => HouseUseRpc(request, id, (byte)action);
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void HouseUseRpc(int request, string id, byte action, RpcParams rpc = default)
        {
            if (!HouseSender(rpc)) { Reply(request, false, "Please try again."); return; }
            var h = serverHouses.Values.FirstOrDefault(x => x.Id == id);
            if (h == null || action > (byte)SidHouseAction.Sit || !Allowed(h, this, (SidHouseAction)action))
            { Reply(request, false, "The owner hasn't allowed this visit or action."); return; }
            var ctx = SidHouseSession.Context(id);
            bool enter = action == (byte)SidHouseAction.Enter;
            bool inside = InHouse(h, ctx) && HouseInside == id;
            // Entry uses the exterior door. Sitting uses the already-admitted interior membership,
            // and never acquires membership or changes the entry grace period.
            bool near = enter ? Near(transform.position, SidHouseSession.DoorPosition(id), 6) : inside;
            if (!near) { Reply(request, false, enter ? "Move closer to the front door." : "You must be inside this house."); return; }
            if (enter) { houseInside.Value = new FixedString128Bytes(id); enterUntil = Time.unscaledTime + 3; }
            Reply(request, true, "");
        }

        static bool Near(Vector3 a, Vector3 b, float radius) => (a - b).sqrMagnitude <= radius * radius;
        internal static bool Allowed(SidSharedHouse h, SidNetPlayer p, SidHouseAction action)
        {
            if (h == null || !p) return false;
            // Ownership is the server's client binding, never a name/ID supplied in an action request.
            if (h.client == p.OwnerClientId) return true;
            if (h.owner == p.HouseIdentity) return false;
            return h.house.security.Allows(h.owner, p.HouseIdentity, h.friends.Contains(p.HouseIdentity), action);
        }

        internal void LeaveHouse() { if (IsOwner && IsSpawned) HouseExitRpc(); }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void HouseExitRpc(RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            leavingHouse = HouseInside; leaveUntil = Time.unscaledTime + 1;
            houseInside.Value = default;
        }

        void RevokeHouse(string why, SidHomeContext context = null)
        {
            var ctx = context ?? SidHouseSession.Context(HouseInside);
            houseInside.Value = default;
            if (ctx != null) HouseEvictedRpc(why, ctx.outside.pos, ctx.outside.yaw, RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams)]
        void HouseEvictedRpc(string why, Vector3 position, float yaw, RpcParams rpc = default) => SidHouseSecurity.EvictTo(why, position, yaw);

        void Reply(int request, bool ok, string why) => HouseReplyRpc(request, ok, why, RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));
        [Rpc(SendTo.SpecifiedInParams)]
        void HouseReplyRpc(int request, bool ok, string why, RpcParams rpc = default) => SidHouseSecurity.Answer(request, ok, why);

        internal void CommitHouse(int request, string id, int revision, SidHouse house, bool garden = false) => HouseEditRpc(request, id, revision, JsonUtility.ToJson(house), garden);
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void HouseEditRpc(int request, string id, int revision, string json, bool garden, RpcParams rpc = default)
        {
            if (!HouseSender(rpc)) { Reply(request, false, "Please try again."); return; }
            var h = serverHouses.Values.FirstOrDefault(x => x.Id == id);
            // a garden's ornaments are checked in the garden, the furniture in the house
            var ctx = garden ? SidHomeGarden.Context(id) : SidHouseSession.Context(id);
            if (h == null || ctx == null || !Allowed(h, this, SidHouseAction.Decorate) || HouseInside != id || !ctx.ContainsInterior(transform.position)
                || h.edits != revision || !ReadHouse(json, out var edited) || edited.plotId != h.house.plotId || edited.type != h.house.type)
            { if (h != null) HouseSnapshotRpc(Wire(h)); Reply(request, false, "The house changed or decorating is no longer allowed. Your changes were returned."); return; }
            if (garden)
            {
                string bad = SidHouseSecurity.ValidateGardenDecor(ctx, h.house.garden.decor, edited.garden.decor);
                if (bad != null) { HouseSnapshotRpc(Wire(h)); Reply(request, false, bad); return; }
                foreach (var p in edited.garden.decor)
                {
                    var world = ctx.ToWorld(p.LocalPos);
                    p.x = world.x; p.y = world.y; p.z = world.z; p.yaw = ctx.YawToWorld(p.lyaw);
                }
                // only the ornaments come from the edit: the plants, the level and everything else stay the host's
                h.house.garden.decor = edited.garden.decor; SidGardenRules.Normalize(h.house.garden); h.revision++; h.edits++;
                HouseSnapshotRpc(Wire(h)); Reply(request, true, "");
                return;
            }
            string invalid = SidHouseSecurity.ValidateDecor(ctx, h.house, edited);
            if (invalid != null) { HouseSnapshotRpc(Wire(h)); Reply(request, false, invalid); return; }
            // Only furniture and paint come from the edit. Policy, ownership and friendships never do.
            foreach (var p in edited.items)
            {
                var world = ctx.ToWorld(p.LocalPos);
                p.x = world.x; p.y = world.y; p.z = world.z; p.yaw = ctx.YawToWorld(p.lyaw);
            }
            h.house.items = edited.items; h.house.wallTint = edited.wallTint; h.house.floorTint = edited.floorTint; h.house.paints = SidHomePaint.Copy(edited.paints); h.revision++; h.edits++;
            HouseSnapshotRpc(Wire(h)); Reply(request, true, "");
        }
    }
}
