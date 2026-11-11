using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The garage door of your house (House 2), a room of its own reached only from the driveway: it opens by
    /// itself as you walk up to it (or drive up: the remote in the car) and lets itself down once you have walked or driven
    /// away, never onto your car.  While you are in the garage the camera looks in from the driveway (Frame), the way you
    /// see it from outside, rather than from behind you against its back wall.  The door is the kit model's own "Garage
    /// door" object, hinged at its top edge (make_buildings.py house_two); a box across the opening keeps people and cars
    /// out while it is shut.  Added by SidHousing.Spawn to the house you own; the town's and visitors' copies stay shut.</summary>
    public class SidGarageDoor : MonoBehaviour
    {
        public const string DoorName = "Garage door";
        public Transform leaf;                  // the door object, its origin on the hinge
        public BoxCollider shut;                // across the opening while the door is down
        public bool Open { get; private set; }
        public float Amount => amount;          // 0 shut … 1 open
        public bool Operable => operable;
        Quaternion closed, raised;
        float amount, away;
        Vector4 door;                           // x from, x to, z of its face, height (house space)
        Vector4 room;                           // the garage inside: x from, x to, z back, z front
        bool operable;
        const float Seconds = 1.1f, CloseAfter = 0.6f;
        static readonly List<SidGarageDoor> Mine = new List<SidGarageDoor>();
        static readonly Collider[] Overlaps = new Collider[16];

        /// <summary>Set up on a house root: find the door in the model, work out which way is up into the garage and add
        /// the collider.  Your own house's door works by itself.  Null when the model has no garage door.</summary>
        public static SidGarageDoor Add(Transform root, Transform model, SidHouseType type, bool operable = true)
        {
            Transform leaf = null;                   // (anywhere in the model: the FBX may nest it)
            if (model) foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith(DoorName, System.StringComparison.Ordinal)) { leaf = t; break; }
            if (!leaf) return null;
            var door = type.garageDoor;
            var g = root.gameObject.AddComponent<SidGarageDoor>();
            g.leaf = leaf; g.closed = leaf.localRotation; g.door = door; g.operable = operable;
            // the garage itself: the hollow part of the walls (types[].bodyParts), else a car's length behind the door
            g.room = new Vector4(door.x - 0.6f, door.y + 0.6f, door.z - 7f, door.z);
            for (int i = 0; i < type.parts.Count && i < type.partSolid.Count; i++)
                if (!type.partSolid[i] && type.parts[i].x < door.y && type.parts[i].y > door.x) { var p = type.parts[i]; g.room = new Vector4(p.x, p.y, p.z, door.z); break; }
            // swing about the hinge's own x axis, the way that takes the bottom edge into the garage (towards the back)
            // (in the model's space: the hinge runs along x, the door hangs down from it)
            Vector3 Swung(float a) => root.InverseTransformPoint(leaf.parent.TransformPoint(leaf.localPosition + Quaternion.AngleAxis(a, Vector3.right) * Vector3.down));
            float sign = Swung(80f).z < Swung(-80f).z ? 1f : -1f;
            g.raised = Quaternion.AngleAxis(sign * 88f, Vector3.right) * g.closed;
            var cols = new GameObject("Garage door collider"); cols.transform.SetParent(root, false);
            g.shut = cols.AddComponent<BoxCollider>();
            g.shut.center = new Vector3((door.x + door.y) / 2, door.w / 2, door.z); g.shut.size = new Vector3(door.y - door.x, door.w, 0.12f);
            if (operable) Mine.Add(g);
            return g;
        }
        void OnDestroy() { Mine.Remove(this); }

        public void Toggle() { Open = !Open; if (shut && Open) shut.enabled = false; SidAudio.Play("car_door", 0.45f); }
        public void Set(bool open) { if (open != Open) Toggle(); }

        Vector3 Local(Vector3 world) => transform.InverseTransformPoint(world);
        bool Level(Vector3 l) => l.y > -1.5f && l.y < 4f;       // (not the house's rooms, far below the lot)

        /// <summary>Inside the garage, from its back wall to just past the door.</summary>
        public bool InGarage(Vector3 world)
        {
            var l = Local(world);
            return Level(l) && l.x > room.x + 0.05f && l.x < room.y - 0.05f && l.z > room.z && l.z < room.w + 0.3f;
        }

        /// <summary>The car you are driving is on the driveway, heading for the door (or in the garage).</summary>
        public bool CarAtDoor => CarNear(9f);
        bool CarNear(float reach)
        {
            var car = SidVehicle.Driving;
            if (!car || !car.playerCar) return false;
            var l = Local(car.transform.position);
            return Level(l) && l.x > door.x - 1.5f && l.x < door.y + 1.5f && l.z > room.z - 0.5f && l.z < door.z + reach;
        }
        /// <summary>You, on foot, at the door or in the garage (a step further out once it is open, so it doesn't flap).</summary>
        bool YouNear(float reach)
        {
            var pl = SidPlayer.I;
            if (!pl || !pl.isActiveAndEnabled || SidVehicle.Inside) return false;
            var l = Local(pl.transform.position);
            return Level(l) && l.x > door.x - 1.0f && l.x < door.y + 1.0f && l.z > room.z - 0.5f && l.z < door.z + reach;
        }
        /// <summary>Why the door is up right now, for the checks: "you", "car" (driving at it), "doorway" (something in the
        /// opening) or "" (nothing: it will come down).</summary>
        public string HeldBy => YouNear(Open ? 3.5f : 2.6f) ? "you" : CarNear(Open ? 10f : 9f) ? "car" : !DoorwayClear() ? "doorway " + blocker : "";
        string blocker = "";

        /// <summary>Nothing stands in the opening (your car parked half in): the door may come down.</summary>
        bool DoorwayClear()
        {
            blocker = "";
            if (!shut) return true;
            var c = shut.transform.TransformPoint(shut.center);
            var half = Vector3.Scale(shut.size, shut.transform.lossyScale) / 2 + new Vector3(0, 0, 0.1f);
            int n = Physics.OverlapBoxNonAlloc(c, half, Overlaps, shut.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (Overlaps[i] && Overlaps[i] != shut && (Overlaps[i].GetComponentInParent<SidVehicle>() || Overlaps[i] is CharacterController)) { blocker = Overlaps[i].name; return false; }
            return true;
        }

        void Update()
        {
            if (operable)
            {
                bool want = YouNear(Open ? 3.5f : 2.6f) || CarNear(Open ? 10f : 9f);
                if (want) { away = 0; Set(true); }
                else if (Open && (away += Time.deltaTime) > CloseAfter && DoorwayClear()) Set(false);
            }
            float target = Open ? 1 : 0;
            if (Mathf.Approximately(amount, target)) return;
            amount = Mathf.MoveTowards(amount, target, Time.deltaTime / Seconds);
            if (leaf) leaf.localRotation = Quaternion.Slerp(closed, raised, Mathf.SmoothStep(0, 1, amount));
            // solid again once it is all the way down
            if (shut) shut.enabled = amount <= 0.001f;
        }

        /// <summary>Your garage seen from its door: when this point (you, or the car you drive) is in one, where the camera
        /// stands out on the driveway and what it looks at.  It keeps a few metres outside the door, a little higher than
        /// the opening's top, and drifts sideways with you, so the whole garage and you in it stay in view.</summary>
        public static bool Frame(Vector3 at, out Vector3 eye, out Vector3 look)
        {
            foreach (var g in Mine)
            {
                if (!g || !g.isActiveAndEnabled || !g.InGarage(at)) continue;
                var l = g.Local(at); float cx = (g.door.x + g.door.y) / 2;
                var e = new Vector3(Mathf.Lerp(cx, l.x, 0.4f), 2.75f, Mathf.Max(g.door.z + 3.2f, l.z + 6.2f));
                eye = g.transform.TransformPoint(e);
                look = g.transform.TransformPoint(new Vector3(Mathf.Lerp(cx, l.x, 0.7f), 0.95f, l.z));
                return true;
            }
            eye = look = Vector3.zero;
            return false;
        }
    }
}
