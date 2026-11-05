using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A townsperson who stays put in a room: shop staff at work, diners, a resident reading on the
    /// lobby sofa.  They sit (fitted to the seat), snack, busy themselves now and then and look up at you.</summary>
    public class SidExtra : MonoBehaviour
    {
        public SidCharacter body;
        public SidInteractable seat;
        public bool eat, work, dance;      // dance: on a dance floor (the Restaurant & Bar), dancing the whole time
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
            // the animator forgets sitting and dancing when the room is switched off and on again (its parameters reset)
            if (seat && seat.seat && body.animator && !body.Sitting) { body.SitAt(seat.seat, seat.seatTop); if (eat) body.Eat(true); }
            if (dance && !body.Sitting && !body.Dancing) body.Dance(true);
            var p = SidPlayer.I;
            bool near = p && (p.transform.position - transform.position).sqrMagnitude < 25;
            body.lookTarget = near && p.body && p.body.animator ? p.body.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            body.lookWeight = 0.75f;
            if (Time.time > next && !dance)
            {
                next = Time.time + Random.Range(7f, 16f);
                if (work && !body.Sitting) body.Do(Random.value < 0.7f ? SidCharacter.Action.Interact : SidCharacter.Action.Point);
                else if (near && Random.value < 0.35f) body.Do(SidCharacter.Action.Wave);
            }
        }
    }
}
