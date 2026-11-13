using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A named area of The Stitchery, prepared for the shopping and embroidery gameplay to come (the checkout, the thread
    /// wall, the fabric shelves, the hoop and pattern display, the central display tables, the workshop): its box (centre = this
    /// transform, <see cref="size"/> along its axes) and the seats or interaction points that belong to it.  Nothing reads these
    /// yet except the audit.</summary>
    public class SidStitcheryZone : MonoBehaviour
    {
        public enum Kind { Checkout, Threads, Fabrics, Hoops, Display, Workshop, Entrance }
        public Kind kind;
        public Vector3 size = Vector3.one;
        public SidInteractable[] points = new SidInteractable[0];

        public bool Contains(Vector3 world)
        {
            var l = transform.InverseTransformPoint(world);
            return Mathf.Abs(l.x) <= size.x / 2 && Mathf.Abs(l.z) <= size.z / 2 && l.y > -0.5f && l.y < size.y;
        }
    }
}
