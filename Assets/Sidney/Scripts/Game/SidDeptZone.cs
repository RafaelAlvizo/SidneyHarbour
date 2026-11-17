using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A section's floor area in the department store (or the entrance), prepared for the shopping gameplay to come:
    /// its box (centre = this transform, <see cref="size"/> along its axes), the section id (<see cref="SidDeptCatalog"/>, empty
    /// for the entrance) and its shop point.  Nothing reads these yet except the audit.</summary>
    public class SidDeptZone : MonoBehaviour
    {
        public string section;
        public Vector3 size = Vector3.one;
        public SidInteractable[] points = new SidInteractable[0];

        public bool Contains(Vector3 world)
        {
            var l = transform.InverseTransformPoint(world);
            return Mathf.Abs(l.x) <= size.x / 2 && Mathf.Abs(l.z) <= size.z / 2 && l.y > -0.5f && l.y < size.y;
        }
    }
}
