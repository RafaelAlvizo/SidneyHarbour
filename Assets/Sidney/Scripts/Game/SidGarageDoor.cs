using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The garage door of your house (House 2): E at it swings it up into the garage, so the car can be driven in
    /// and parked; E again lets it down.  The door is the kit model's own "Garage door" object, hinged at its top edge
    /// (make_buildings.py house_two); a box across the opening keeps people and cars out while it is shut.  Added by
    /// SidHousing.Spawn to the house you own; the town's and visitors' copies of the model stay shut.</summary>
    public class SidGarageDoor : MonoBehaviour
    {
        public const string DoorName = "Garage door";
        public Transform leaf;                  // the door object, its origin on the hinge
        public BoxCollider shut;                // across the opening while the door is down
        public SidInteractable use;             // "Open garage" / "Close garage"
        public bool Open { get; private set; }
        public float Amount => amount;          // 0 shut … 1 open
        Quaternion closed, raised;
        float amount;
        const float Seconds = 1.1f;

        /// <summary>Set up on a house root: find the door in the model, work out which way is up into the garage, add the
        /// collider and (on your own house) the E prompt.  Null when the model has no garage door.</summary>
        public static SidGarageDoor Add(Transform root, Transform model, Vector4 door, bool operable = true)
        {
            Transform leaf = null;                   // (anywhere in the model: the FBX may nest it)
            if (model) foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith(DoorName, System.StringComparison.Ordinal)) { leaf = t; break; }
            if (!leaf) return null;
            var g = root.gameObject.AddComponent<SidGarageDoor>();
            g.leaf = leaf; g.closed = leaf.localRotation;
            // swing about the hinge's own x axis, the way that takes the bottom edge into the garage (towards the back)
            // (in the model's space: the hinge runs along x, the door hangs down from it)
            Vector3 Swung(float a) => root.InverseTransformPoint(leaf.parent.TransformPoint(leaf.localPosition + Quaternion.AngleAxis(a, Vector3.right) * Vector3.down));
            float sign = Swung(80f).z < Swung(-80f).z ? 1f : -1f;
            g.raised = Quaternion.AngleAxis(sign * 88f, Vector3.right) * g.closed;
            var cols = new GameObject("Garage door collider"); cols.transform.SetParent(root, false);
            g.shut = cols.AddComponent<BoxCollider>();
            g.shut.center = new Vector3((door.x + door.y) / 2, door.w / 2, door.z); g.shut.size = new Vector3(door.y - door.x, door.w, 0.12f);
            if (!operable) return g;                 // (a neighbour's or a visitor's house: shut, no prompt)
            var it = new GameObject("Garage door prompt"); it.transform.SetParent(root, false);
            it.transform.localPosition = new Vector3((door.x + door.y) / 2, 1.1f, door.z + 0.7f);
            g.use = it.AddComponent<SidInteractable>();
            g.use.kind = SidKind.Garage; g.use.id = "house_garage"; g.use.label = ""; g.use.key = "E"; g.use.radius = 2.4f;
            g.Refresh();
            return g;
        }

        public void Toggle() { Open = !Open; Refresh(); SidAudio.Play("car_door", 0.45f); }
        public void Set(bool open) { if (open != Open) Toggle(); }
        void Refresh() { if (use) use.verb = Open ? "Close garage" : "Open garage"; if (shut && Open) shut.enabled = false; }

        void Update()
        {
            float target = Open ? 1 : 0;
            if (Mathf.Approximately(amount, target)) return;
            amount = Mathf.MoveTowards(amount, target, Time.deltaTime / Seconds);
            if (leaf) leaf.localRotation = Quaternion.Slerp(closed, raised, Mathf.SmoothStep(0, 1, amount));
            // solid again once it is all the way down
            if (shut) shut.enabled = amount <= 0.001f;
        }
    }
}
