using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Home gardens online.  Every house's garden record is part of the house the host keeps (SidSharedHouse.house.garden),
    /// so it reaches every screen in the house snapshots and both of its views (the full garden and the yard outside) redraw
    /// from them.  A gardening action is a request to the host, bound to the sender's player: the host checks that they are
    /// in that house's garden and that the house's visitor permissions allow it (planting = Decorate, watering, weeding and
    /// trimming = Do chores, picking = Other house interactions; growing the garden is the owner's alone; planters are placed by decorating), applies it to the
    /// record with the same rules as the solo game, sends the new snapshot to everyone and tells the gardener what they got.
    /// The host also grows every garden overnight.</summary>
    public partial class SidNetPlayer
    {
        internal void GardenAct(int request, string id, SidGardenRules.Act act, string uid, string item) => GardenActRpc(request, id ?? "", (byte)act, uid ?? "", item ?? "");

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void GardenActRpc(int request, string id, byte act, string uid, string item, RpcParams rpc = default)
        {
            if (!HouseSender(rpc)) { Reply(request, false, "Please try again."); return; }
            var h = serverHouses.Values.FirstOrDefault(x => x.Id == id);
            if (h == null || act > (byte)SidGardenRules.Act.Resize || item == null || item.Length > 64 || uid == null || uid.Length > 128) { Reply(request, false, "This garden isn't available."); return; }
            var a = (SidGardenRules.Act)act;
            bool owner = h.client == OwnerClientId;
            if (a == SidGardenRules.Act.Resize && !owner) { Reply(request, false, "Only the owner can change the size of this garden."); return; }
            if (!owner && !Allowed(h, this, SidGardenRules.Permission(a))) { Reply(request, false, "The owner hasn't allowed that in their garden."); return; }
            // in that garden (a visitor also admitted to the house), never from across town
            if (!SidHomeGarden.InsideGarden(h.Id, transform.position) || !owner && HouseInside != h.Id)
            { Reply(request, false, "You need to be in the garden."); return; }
            if (h.house.garden == null) h.house.garden = new SidGardenData();
            string why = SidGardenRules.Apply(h.house.garden, a, uid, item, out int amount, out string product);
            if (why != null) { Reply(request, false, why); return; }
            h.revision++;
            HouseSnapshotRpc(Wire(h));
            Reply(request, true, amount + "|" + product);
        }

        /// <summary>The host's town moved on by some nights: every player's garden grows (SidHomeGarden.Nights).</summary>
        internal static void GardenNights(int nights, bool rain)
        {
            var nm = NetworkManager.Singleton;
            if (nights <= 0 || !nm || !nm.IsServer) return;
            var relay = Host;
            foreach (var h in serverHouses.Values)
            {
                if (h.house == null) continue;
                if (h.house.garden == null) h.house.garden = new SidGardenData();
                SidGardenRules.Night(h.house.garden, nights, rain);
                h.revision++;
                if (relay) relay.HouseSnapshotRpc(Wire(h));
            }
        }
    }
}
