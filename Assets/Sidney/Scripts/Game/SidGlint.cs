using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    public class SidGlint : MonoBehaviour
    {
        void Update() { transform.GetChild(0).localRotation = Quaternion.Euler(0, Time.time * 90, 0); transform.GetChild(0).localPosition = Vector3.up * (0.05f + Mathf.Sin(Time.time * 2) * 0.02f); }
    }
}
