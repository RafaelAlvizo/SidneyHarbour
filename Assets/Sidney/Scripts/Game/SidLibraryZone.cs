using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A named area of the Sidney Library, prepared for the gameplay to come (library cards and borrowing at the
    /// reception desk, browsing the stacks, reading together, story hours): its box (centre = this transform,
    /// <see cref="size"/> along its axes) and the seats or interaction points that belong to it.  Nothing reads these yet
    /// except the audit.</summary>
    public class SidLibraryZone : MonoBehaviour
    {
        public enum Kind { Reception, Stacks, Reading, Lounge, Community, Entrance }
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
