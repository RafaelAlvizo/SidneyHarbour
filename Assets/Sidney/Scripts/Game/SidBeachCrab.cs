using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    public sealed class SidBeachCrab : MonoBehaviour
    {
        static readonly List<SidBeachCrab> colony = new List<SidBeachCrab>();
        Transform shell;
        Vector3 rest;
        float phase;
        int index;
        bool caughtSolo;

        internal static void Populate(SidWorld world, Transform parent)
        {
            colony.Clear();
            var rng = new System.Random(513);
            foreach (var cove in world.Pois("beachcomb"))
            {
                var centre = cove.V3("pos");
                for (int i = 0; i < 250 && colony.Count < 9; i++)
                {
                    var p = centre + new Vector3((float)rng.NextDouble() * 19 - 13, 0, (float)rng.NextDouble() * 27 - 13.5f);
                    if (world.ShoreDistance(p) > 9 || !Physics.Raycast(p + Vector3.up * 5, Vector3.down, out var hit, 9, SidTraffic.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    if (!SidVehiclePlacement.IsGround(hit.collider) || hit.normal.y < .75f || hit.point.y <= world.seaY + .12f) continue;
                    if (hit.collider.name.StartsWith("Surface") || colony.Exists(c => (c.rest - hit.point).sqrMagnitude < 3)) continue;
                    var go = new GameObject("Beach crab");
                    go.transform.SetParent(parent, false);
                    go.transform.SetPositionAndRotation(hit.point, Quaternion.Euler(0, rng.Next(360), 0));
                    var crab = go.AddComponent<SidBeachCrab>();
                    crab.index = colony.Count; crab.rest = hit.point; crab.phase = rng.Next(100);
                    crab.shell = SidStreetFrontage.Prop("RedCrab", go.transform, Vector3.zero).transform;
                    var target = go.AddComponent<SidInteractable>();
                    target.kind = SidKind.Crab; target.verb = "Catch"; target.available = () => SidFieldKit.Net; target.label = "Red crab"; target.radius = 1.8f;
                    var trigger = go.AddComponent<SphereCollider>(); trigger.center = Vector3.up * .14f; trigger.radius = .34f; trigger.isTrigger = true;
                    colony.Add(crab);
                }
            }
        }
        internal static bool WithinReach(int id, Vector3 player, float reach) =>
            id >= 0 && id < colony.Count && colony[id] && (colony[id].rest - player).sqrMagnitude <= reach * reach;

        public void Grab()
        {
            var p = SidPlayer.I;
            if (!p || p.InVehicle || p.Swimming || !WithinReach(index, p.transform.position, 2.1f)) return;
            if (!SidFieldKit.UseNet()) return;
            if (SidOnline.InSession) { SidNetPlayer.Local?.GrabCrab(index); return; }
            if (caughtSolo) return;
            caughtSolo = true; PickedUp(); gameObject.SetActive(false);
        }
        internal static void PickedUp()
        {
            SidSave.State?.Add("crab", 1);
            SidAudio.Play("chime_soft", .2f);
            SidHUD.I?.Toast("Picked up a red crab", SidUI.Coral, 2);
        }
        internal static void Refresh(bool online, int mask, bool resetSolo = false)
        {
            foreach (var crab in colony)
                if (crab)
                {
                    if (resetSolo) crab.caughtSolo = false;
                    crab.gameObject.SetActive(online ? (mask & (1 << crab.index)) == 0 : !crab.caughtSolo);
                }
        }
        void Update()
        {
            float t = Time.time + phase;
            float step = Mathf.Sin(t * .68f);
            float scuttle = Mathf.SmoothStep(-.18f, .18f, Mathf.InverseLerp(-.6f, .6f, step));
            shell.localPosition = new Vector3(scuttle, .004f + Mathf.Abs(Mathf.Sin(t * 18)) * .007f * (1 - Mathf.Abs(step)), 0);
        }
    }

    public partial class SidNetPlayer
    {
        readonly NetworkVariable<int> caughtCrabs = new NetworkVariable<int>();
        internal void GrabCrab(int id) { if (IsOwner) GrabCrabRpc(id); }

        [Rpc(SendTo.Server)]
        void GrabCrabRpc(int id, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId || !OnFoot || !Host || !SidBeachCrab.WithinReach(id, AcceptedPosition, 3)) return;
            int bit = 1 << id;
            if ((Host.caughtCrabs.Value & bit) != 0) return;
            Host.caughtCrabs.Value |= bit;
            CrabPickedUpRpc();
        }
        [Rpc(SendTo.Owner)]
        void CrabPickedUpRpc() => SidBeachCrab.PickedUp();
        void CrabMaskChanged(int before, int after) => SidBeachCrab.Refresh(true, after);
    }
}
