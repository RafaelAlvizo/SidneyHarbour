using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A placed piece of furniture in one of the player's homes.  The committed pose lives in the
    /// home's interior frame (lpos / lyaw, what the save keeps); the transform may still be gliding towards it.</summary>
    public class SidFurniture : MonoBehaviour
    {
        public string uid, item;
        public BoxCollider box;
        public SidHomeContext home;          // the home it belongs to
        public SidPlaced placed;             // its save entry (in home.items)
        public string mount = "floor";       // floor | rug | wall | surface (as placed)
        public Vector3 lpos; public float lyaw;   // committed pose in the interior frame
        public Bounds bounds;                // model bounds in its own space (pivot on the floor, front +z)
        public Vector3[] useSpots;           // where you stand to use it (bed, sewing table, sink...), in its own space
        public string[] useNames;            // "the bed", "the sewing table"... for "that would block the way to..."
        public Vector3 baseScale = Vector3.one;   // the model's own scale (the set-down squash returns to it)
        public SidItem Item => SidCatalog.Get(item);
    }
}
