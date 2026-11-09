using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Something hung on a home's wall at run time (the chore board).  In a house shown room by room
    /// (SidRoomView) it is drawn only with the room it hangs in, like the furniture.  probe = a point in that room, in
    /// the fixture's own space (a little way out from the wall, so a board on a partition belongs to its own side).</summary>
    public class SidRoomFixture : MonoBehaviour
    {
        public Vector3 probe;
        public Vector3 ProbeWorld => transform.TransformPoint(probe);
    }
}
