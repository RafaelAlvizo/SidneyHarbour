using UnityEngine;
namespace SidneyHarbor
{
    [DefaultExecutionOrder(-200)]
    public class HarborFloat:MonoBehaviour
    {
        Vector3 origin;Quaternion rotation;float phase;
        void Start(){origin=transform.position;rotation=transform.rotation;phase=origin.x;}
        void Update(){transform.position=origin+Vector3.up*Mathf.Sin(Time.time*.7f+phase)*.04f;transform.rotation=rotation*Quaternion.Euler(Mathf.Sin(Time.time*.6f+phase)*1.5f,0,Mathf.Cos(Time.time*.55f+phase)*1.6f);}
    }
}
