using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Anything the player can use: shop counters, benches, the bed, garden beds...</summary>
    public class SidInteractable : MonoBehaviour
    {
        public static readonly List<SidInteractable> All = new List<SidInteractable>();
        public SidKind kind;
        public string id, label, verb = "Use";
        public string key = "E";        // key shown on the HUD prompt badge
        public float radius = 2.0f;
        public Transform seat;          // for seats: the seat centre at floor level (forward = facing)
        public float seatTop = 0.47f;   // for seats: height of the seat surface above the seat point
        public float seatFront = -1;    // for seats: front edge / backrest face, ahead of / behind the seat point (-1 = unknown; SidSeats.Fit)
        public float seatBack = -1;
        [NonSerialized] public bool seatFitted;
        public Transform target;        // for doors: where they lead
        public bool interior;           // for doors: the target is inside a closed room (no weather, no swimming)
        public Func<bool> available;
        [NonSerialized] public Transform pointerModel; // visual prop when the interaction anchor lives elsewhere
        public bool occupied;
        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }
        // the noticeboard (quilt commissions) and the lost thimbles belonged to the removed story, so they can't be used
        public bool Available => kind != SidKind.Board && kind != SidKind.Thimble && (available == null || available());
        public string Prompt => string.IsNullOrEmpty(label) ? verb : verb + " · " + label;
    }
}
