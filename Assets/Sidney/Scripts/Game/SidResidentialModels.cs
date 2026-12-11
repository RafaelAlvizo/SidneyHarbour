using UnityEngine;

namespace SidneyHarbor.Game
{
    public sealed class SidResidentialModels : ScriptableObject
    {
        [System.Serializable] public class Design
        {
            public GameObject model;
            public float width, depth, porch;
        }
        public Design[] designs;
        static SidResidentialModels library;
        public static Design Pick(uint seed)
        {
            if (!library) library = Resources.Load<SidResidentialModels>("SidneyResidentialModels");
            return library.designs[(seed >> 7) % (uint)library.designs.Length];
        }
    }
}
