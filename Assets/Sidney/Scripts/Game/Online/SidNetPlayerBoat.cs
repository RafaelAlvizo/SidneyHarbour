using Unity.Netcode;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>SidNetPlayer's boat: each player publishes their own boat (whether they have one, where it floats, its
    /// speed and whether they are at the helm).  Everyone else shows a copy of it (SidNetBoats) that glides after this pose
    /// and seats the captain at the helm.  Each boat is its owner's alone: nobody else steers it, and it needs no host.</summary>
    public partial class SidNetPlayer
    {
        public struct BoatState : INetworkSerializeByMemcpy { public Vector3 pos; public Quaternion rot; public float speed; public byte has, aboard; }

        readonly NetworkVariable<BoatState> boatState = new NetworkVariable<BoatState>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public BoatState BoatInfo => boatState.Value;
        public bool HasBoat => boatState.Value.has != 0;

        void PublishBoat(bool active)
        {
            var b = SidPlayerBoat.Mine;
            bool has = active && SidPlayerBoat.Unlocked && b && !b.Remote;
            var next = new BoatState();
            // the heading only (not the swell's pitch and roll) and a rounded position: a moored boat that merely bobs sends nothing
            if (has) next = new BoatState { has = 1, aboard = (byte)(b.IsDriven ? 1 : 0), pos = b.transform.position, rot = Quaternion.Euler(0, b.Heading, 0), speed = Mathf.Round(b.Speed * 10f) / 10f };
            var c = boatState.Value;
            var d = next.pos - c.pos; d.y = 0;
            if (next.has != c.has || next.aboard != c.aboard || next.speed != c.speed
                || d.sqrMagnitude > 0.0025f || Quaternion.Angle(next.rot, c.rot) > 0.5f) boatState.Value = next;
        }
    }
}
