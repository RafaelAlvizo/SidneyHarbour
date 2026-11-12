using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A named area of the Sidney Harbour Bank, prepared for the banking gameplay to come (teller counters, the ATMs,
    /// the customer service desk, the waiting area, the private consultation room): its box (centre = this transform,
    /// <see cref="size"/> along its axes) and the seats or interaction points that belong to it.  Nothing reads these yet
    /// except the audit.</summary>
    public class SidBankZone : MonoBehaviour
    {
        public enum Kind { Teller, Atm, Service, Waiting, Consultation, Entrance }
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
