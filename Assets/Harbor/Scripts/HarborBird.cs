using UnityEngine;
namespace SidneyHarbor
{
    public class HarborBird:MonoBehaviour
    {
        public float phase,radius=18;Vector3 center;
        void Start(){center=transform.position;}
        void Update(){float t=Time.time*.11f+phase;var p=center+new Vector3(Mathf.Cos(t)*radius,Mathf.Sin(t*2)*.6f,Mathf.Sin(t)*radius*.45f);transform.position=p;transform.rotation=Quaternion.LookRotation(new Vector3(-Mathf.Sin(t),Mathf.Cos(t*2)*.05f,Mathf.Cos(t)*.45f))*Quaternion.Euler(0,0,Mathf.Sin(t)*8);}
    }
}
