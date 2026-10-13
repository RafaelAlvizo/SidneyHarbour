using UnityEngine;
namespace SidneyHarbor
{
    public class HarborStyleLibrary:ScriptableObject
    {
        public GameObject[] characters;
        public RuntimeAnimatorController[] controllers;
        public Material[] shirts,trousers,maleSkin,femaleSkin,hair;
    }
}
