using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A named area of the Restaurant &amp; Bar, prepared for the gameplay to come (table service, dancing,
    /// live music): its box in the room (centre = this transform, <see cref="size"/> along its axes) and the seats or
    /// interaction points that belong to it.  Nothing reads these yet except the audit.</summary>
    public class SidRestaurantZone : MonoBehaviour
    {
        public enum Kind { Dining, Bar, DanceFloor, Stage, Entrance }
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
