using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Pleasant places for ambient townsfolk to stroll to (filled in by the scene builder).</summary>
    public class SidWalkerSpots : MonoBehaviour
    {
        public Vector3[] spots;
        void Awake() { SidWalker.Spots.Clear(); if (spots != null) SidWalker.Spots.AddRange(spots); }
    }
}
