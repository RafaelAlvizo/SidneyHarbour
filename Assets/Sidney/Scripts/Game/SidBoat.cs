using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A solid boat whose own moving geometry can support the player.</summary>
    [DisallowMultipleComponent]
    public sealed class SidBoat : MonoBehaviour
    {
        public static readonly HashSet<SidBoat> All = new HashSet<SidBoat>();
        Collider[] surfaces;
        bool[] restoreCollision;
        void Awake() { surfaces = GetComponentsInChildren<Collider>(); restoreCollision = new bool[surfaces.Length]; }
        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public void Carry(CharacterController passenger, Vector3 delta)
        {
            // The deck has already moved. Sweeping against that same deck can
            // block its passenger; other boats and the town must still be solid.
            try
            {
                for (int i = 0; i < surfaces.Length; i++)
                {
                    var c = surfaces[i];
                    restoreCollision[i] = c && c.enabled && c.gameObject.activeInHierarchy && !Physics.GetIgnoreCollision(passenger, c);
                    if (restoreCollision[i]) Physics.IgnoreCollision(passenger, c, true);
                }
                passenger.Move(delta);
            }
            finally
            {
                for (int i = 0; i < surfaces.Length; i++)
                    if (restoreCollision[i] && surfaces[i]) { Physics.IgnoreCollision(passenger, surfaces[i], false); restoreCollision[i] = false; }
            }
        }
    }
}
