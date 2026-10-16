using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace SidneyHarbor.Game
{
    /// <summary>The supplied bandana dog, with a small fitted walking / tail rig.</summary>
    public sealed class SidBuddy : MonoBehaviour
    {
        public NavMeshAgent agent;
        public SidInteractable interactable;
        public bool Following { get; private set; }
        Transform[] legs; Quaternion[] rest; Transform tail; Quaternion tailRest;
        float nextPath, phase, happy;
        void Start()
        {
            SidNavMesh.Ensure(); SidNavMesh.PlaceAgent(agent, transform.position, 8);
            var all=GetComponentsInChildren<Transform>();
            legs=new[] { "Dog_FL", "Dog_FR", "Dog_RL", "Dog_RR" }.Select(n=>all.FirstOrDefault(t=>t.name==n)).ToArray();
            rest=legs.Select(t=>t ? t.localRotation : Quaternion.identity).ToArray();
            tail=all.FirstOrDefault(t=>t.name=="Dog_Tail"); if(tail) tailRest=tail.localRotation;
        }
        public void Interact()
        {
            Following=!Following; happy=3;
            interactable.verb=Following ? "Pet / ask to stay" : "Pet / ask to follow";
            if (!Following && agent && agent.enabled && agent.isOnNavMesh) agent.ResetPath();
            SidHUD.I?.Toast(Following ? "Buddy wags his tail. He'll follow you outside!" : "Good dog! Buddy will wait here.", SidUI.Gold, 4);
            SidPlayer.I?.body.Do(SidCharacter.Action.Interact);
        }
        void Update()
        {
            if (!SidGame.I || SidGame.I.Mode!=SidGame.GameMode.Play) return;
            happy=Mathf.Max(0,happy-Time.deltaTime);
            var p=SidPlayer.I;
            if (agent && agent.enabled && agent.isOnNavMesh)
            {
                bool follow=Following && p && !p.InInterior && !SidVehicle.Driving;
                if(!follow) { if(agent.hasPath)agent.ResetPath(); }
                else if(Time.time>nextPath)
                {
                    nextPath=Time.time+.4f;
                    if(NavMesh.SamplePosition(p.transform.position-p.transform.forward*1.3f,out var hit,3,NavMesh.AllAreas))
                        agent.SetDestination(hit.position);
                }
                float speed=agent.velocity.magnitude;
                phase+=Time.deltaTime*(speed> .1f ? 9 : 2);
                for(int i=0;i<legs.Length;i++) if(legs[i]) legs[i].localRotation=rest[i]*Quaternion.Euler(Mathf.Sin(phase+(i==0 || i==3 ? 0 : Mathf.PI))*Mathf.Clamp01(speed)*22,0,0);
            }
            if(tail)tail.localRotation=tailRest*Quaternion.Euler(0,0,Mathf.Sin(Time.time*(happy>0?14:6))*(happy>0?25:12));
        }
    }
}
