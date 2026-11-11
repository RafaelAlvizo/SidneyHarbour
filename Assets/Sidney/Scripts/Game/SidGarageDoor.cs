using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The garage door of your house (House 2): E at it, from the driveway or from inside the garage, swings it up
    /// into the garage so the car can be driven in and parked; E again lets it down.  Driving up the driveway opens it by
    /// itself (the remote in the car), so you needn't get out.  The door is the kit model's own "Garage door" object,
    /// hinged at its top edge (make_buildings.py house_two); a box across the opening keeps people and cars out while it
    /// is shut.  Added by SidHousing.Spawn to the house you own; the town's and visitors' copies of the model stay shut.</summary>
    public class SidGarageDoor : MonoBehaviour
    {
        public const string DoorName = "Garage door";
        public Transform leaf;                  // the door object, its origin on the hinge
        public BoxCollider shut;                // across the opening while the door is down
        public SidInteractable use;             // "Open garage" / "Close garage", on the driveway
        public SidInteractable useInside;       // the same, inside the garage
        public bool Open { get; private set; }
        public float Amount => amount;          // 0 shut … 1 open
        Quaternion closed, raised;
        float amount;
        Vector4 door;
        bool operable, remoteUsed;
        const float Seconds = 1.1f;

        /// <summary>Set up on a house root: find the door in the model, work out which way is up into the garage, add the
        /// collider and (on your own house) the E prompts.  Null when the model has no garage door.</summary>
        public static SidGarageDoor Add(Transform root, Transform model, Vector4 door, bool operable = true)
        {
            Transform leaf = null;                   // (anywhere in the model: the FBX may nest it)
            if (model) foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith(DoorName, System.StringComparison.Ordinal)) { leaf = t; break; }
            if (!leaf) return null;
            var g = root.gameObject.AddComponent<SidGarageDoor>();
            g.leaf = leaf; g.closed = leaf.localRotation; g.door = door; g.operable = operable;
            // swing about the hinge's own x axis, the way that takes the bottom edge into the garage (towards the back)
            // (in the model's space: the hinge runs along x, the door hangs down from it)
            Vector3 Swung(float a) => root.InverseTransformPoint(leaf.parent.TransformPoint(leaf.localPosition + Quaternion.AngleAxis(a, Vector3.right) * Vector3.down));
            float sign = Swung(80f).z < Swung(-80f).z ? 1f : -1f;
            g.raised = Quaternion.AngleAxis(sign * 88f, Vector3.right) * g.closed;
            var cols = new GameObject("Garage door collider"); cols.transform.SetParent(root, false);
            g.shut = cols.AddComponent<BoxCollider>();
            g.shut.center = new Vector3((door.x + door.y) / 2, door.w / 2, door.z); g.shut.size = new Vector3(door.y - door.x, door.w, 0.12f);
            if (!operable) return g;                 // (a neighbour's or a visitor's house: shut, no prompt)
            g.use = Prompt(root, "Garage door prompt", new Vector3((door.x + door.y) / 2, 1.1f, door.z + 0.7f), 2.4f);
            g.useInside = Prompt(root, "Garage door prompt (inside)", new Vector3((door.x + door.y) / 2, 1.1f, door.z - 0.8f), 2.0f);
            g.Refresh();
            return g;
        }
        static SidInteractable Prompt(Transform root, string name, Vector3 at, float radius)
        {
            var go = new GameObject(name); go.transform.SetParent(root, false); go.transform.localPosition = at;
            var it = go.AddComponent<SidInteractable>();
            it.kind = SidKind.Garage; it.id = "house_garage"; it.label = ""; it.key = "E"; it.radius = radius;
            return it;
        }

        public void Toggle() { Open = !Open; Refresh(); SidAudio.Play("car_door", 0.45f); }
        public void Set(bool open) { if (open != Open) Toggle(); }
        void Refresh()
        {
            foreach (var it in new[] { use, useInside }) if (it) it.verb = Open ? "Close garage" : "Open garage";
            if (shut && Open) shut.enabled = false;
        }

        /// <summary>The car you are driving is on the driveway, heading for the door (or in the garage).</summary>
        public bool CarAtDoor
        {
            get
            {
                var car = SidVehicle.Driving;
                if (!car || !car.playerCar) return false;
                var l = transform.InverseTransformPoint(car.transform.position);
                return l.x > door.x - 1.5f && l.x < door.y + 1.5f && l.z > door.z - 7f && l.z < door.z + 9f;
            }
        }

        void Update()
        {
            // the remote in the car: driving up to the garage opens it (once per visit: close it on foot and it stays shut)
            if (operable)
            {
                bool at = CarAtDoor;
                if (at && !Open && !remoteUsed) { remoteUsed = true; Set(true); SidHUD.I?.Toast("Garage open", SidUI.Sage, 2f); }
                if (!at) remoteUsed = false;
            }
            float target = Open ? 1 : 0;
            if (Mathf.Approximately(amount, target)) return;
            amount = Mathf.MoveTowards(amount, target, Time.deltaTime / Seconds);
            if (leaf) leaf.localRotation = Quaternion.Slerp(closed, raised, Mathf.SmoothStep(0, 1, amount));
            // solid again once it is all the way down
            if (shut) shut.enabled = amount <= 0.001f;
        }
    }
}
