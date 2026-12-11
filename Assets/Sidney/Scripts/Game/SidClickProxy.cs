using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Makes a thing itself clickable: a click on this object's colliders uses <see cref="use"/>, the
    /// interactable it belongs to (an arcade cabinet and its stool both start that machine).  Point and click
    /// otherwise picks an interactable by how close the pointer passes to its prompt point, which from a location's
    /// fixed view (SidLocationView) is often a metre or more away from the object the player can see.
    /// The <see cref="anchor"/> proxy is the object a hover bubble floats over.</summary>
    public class SidClickProxy : MonoBehaviour
    {
        public SidInteractable use;
        /// <summary>The bubble floats over this object (the cabinet, not its stool).</summary>
        public bool anchor = true;

        static readonly Dictionary<SidInteractable, SidClickProxy> anchors = new Dictionary<SidInteractable, SidClickProxy>();
        Collider[] colliders;

        void OnEnable() { if (anchor && use) anchors[use] = this; }
        void OnDisable() { if (use && anchors.TryGetValue(use, out var p) && p == this) anchors.Remove(use); }

        /// <summary>The middle of the top of this object's colliders (world), or null when it has none.</summary>
        public Vector3? Top()
        {
            if (colliders == null || colliders.Length == 0) colliders = GetComponentsInChildren<Collider>(true);
            bool any = false; var b = new Bounds();
            foreach (var c in colliders)
            {
                if (!c || !c.enabled) continue;
                if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
            }
            return any ? new Vector3(b.center.x, b.max.y, b.center.z) : (Vector3?)null;
        }

        /// <summary>Where a bubble over this interactable goes: over its anchor object, or above its prompt point.</summary>
        public static Vector3 BubblePoint(SidInteractable it)
        {
            if (it && anchors.TryGetValue(it, out var p) && p && p.isActiveAndEnabled)
            {
                var top = p.Top();
                if (top.HasValue) return top.Value + Vector3.up * 0.12f;
            }
            if (!it) return Vector3.zero;
            // A location view's way out is the entrance planks in front of the cut-away wall: the bubble sits there,
            // not at the hidden door (which from the fixed view projects onto the middle of the floor).
            var view = SidLocationView.Active;
            if (view && it == view.exit) return view.transform.TransformPoint(view.entranceCentre) + Vector3.up * 0.35f;
            float up = it.kind == SidKind.Npc || it.kind == SidKind.Pet ? 1.0f : it.kind == SidKind.Door ? 0.2f : 0.9f;
            return it.transform.position + Vector3.up * up;
        }
    }
}
