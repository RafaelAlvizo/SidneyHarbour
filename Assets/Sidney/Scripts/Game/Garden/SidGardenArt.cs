using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The town's own garden props and ground materials, gathered for the home gardens (Resources/HomeGarden/GardenArt):
    /// the hedge, shrubs, flower clumps, grass tufts and trees the streets already use, and the lawn and paver materials.
    /// Referencing them here is what brings them into the player build for code that is not part of the saved scene.</summary>
    public class SidGardenArt : ScriptableObject
    {
        public GameObject hedge;
        public GameObject[] shrubs = new GameObject[0];
        public GameObject[] flowers = new GameObject[0];
        public GameObject[] tufts = new GameObject[0];
        public GameObject[] trees = new GameObject[0];
        public GameObject[] rocks = new GameObject[0];
        public Material grass, pavers, gravel, forestFloor;

        static SidGardenArt loaded; static bool tried;
        /// <summary>The art asset (null if it is missing: the gardens fall back to simple shapes).</summary>
        public static SidGardenArt I
        {
            get
            {
                if (!tried) { tried = true; loaded = Resources.Load<SidGardenArt>("HomeGarden/GardenArt"); if (!loaded) Debug.LogWarning("garden: Resources/HomeGarden/GardenArt is missing; using simple shapes"); }
                return loaded;
            }
        }
    }
}
