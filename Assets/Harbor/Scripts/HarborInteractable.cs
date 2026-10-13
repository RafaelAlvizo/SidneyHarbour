using UnityEngine;
namespace SidneyHarbor
{
    public class HarborInteractable:MonoBehaviour
    {
        public InteractionKind kind;public string id,label;public float seconds;
        public Vector3 Focus=>transform.position;
    }
}
