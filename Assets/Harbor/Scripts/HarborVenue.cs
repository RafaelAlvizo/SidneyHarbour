using UnityEngine;
namespace SidneyHarbor
{
    public class HarborVenue:MonoBehaviour
    {
        public string title,kind;public Vector3 size=new Vector3(12,3.5f,10);
        public bool Contains(Vector3 p){p=transform.InverseTransformPoint(p);return Mathf.Abs(p.x)<size.x*.5f&&Mathf.Abs(p.z)<size.z*.5f&&p.y>=-.3f&&p.y<size.y;}
    }
}
