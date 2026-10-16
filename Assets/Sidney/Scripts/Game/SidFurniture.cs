using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace SidneyHarbor.Game
{
    /// <summary>A placed piece of furniture in the cottage.</summary>
    public class SidFurniture : MonoBehaviour
    {
        public string uid, item;
        public BoxCollider box;
    }
}
