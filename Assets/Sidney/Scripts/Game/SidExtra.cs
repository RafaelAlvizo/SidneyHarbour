using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A townsperson who stays put in a room: shop staff at work, diners, a resident reading on the
    /// lobby sofa.  They sit (fitted to the seat), snack, busy themselves now and then and look up at you.</summary>
    public class SidExtra : MonoBehaviour
    {
        public SidCharacter body;
        public SidInteractable seat;
        public bool eat, work;
        float next;

        void Start()
        {
            if (!body) body = GetComponent<SidCharacter>();
            if (!body) { enabled = false; return; }
            if (seat && seat.seat) body.SitAt(seat.seat, seat.seatTop);
            if (eat) body.Eat(true);
            next = Time.time + Random.Range(2f, 10f);
        }

        void Update()
        {
            body.Move(0);
            var p = SidPlayer.I;
            bool near = p && (p.transform.position - transform.position).sqrMagnitude < 25;
            body.lookTarget = near && p.body && p.body.animator ? p.body.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            body.lookWeight = 0.75f;
            if (Time.time > next)
            {
                next = Time.time + Random.Range(7f, 16f);
                if (work && !body.Sitting) body.Do(Random.value < 0.7f ? SidCharacter.Action.Interact : SidCharacter.Action.Point);
                else if (near && Random.value < 0.35f) body.Do(SidCharacter.Action.Wave);
            }
        }
    }
}
