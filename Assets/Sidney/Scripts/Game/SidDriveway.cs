using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>One measured run from the garage face to the pavement. Both the
    /// pavement opening and the parking checks use the same width and orientation.</summary>
    internal sealed class SidDriveway : MonoBehaviour
    {
        internal static readonly List<SidDriveway> All = new List<SidDriveway>();
        internal float width, length;
        internal static SidDriveway Add(Transform root, float x, float start, float end, float span)
        {
            var obj = new GameObject("Driveway access");
            obj.transform.SetParent(root,false);
            obj.transform.localPosition = new Vector3(x,0,start);
            var drive = obj.AddComponent<SidDriveway>();
            drive.width = span * Mathf.Abs(root.lossyScale.x);
            drive.length = (end-start)*Mathf.Abs(root.lossyScale.z);
            drive.OpenFrontage();
            SidVehiclePlacement.FrontageChanged();
            return drive;
        }
        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);
        internal Vector3 Entrance => transform.position + transform.forward*length;

        void OpenFrontage()
        {
            Physics.SyncTransforms();
            var centre = transform.position + transform.forward*(length*.5f+.35f) + Vector3.up*.68f;
            var extents = new Vector3(width*.5f+.08f,.82f,Mathf.Max(1,length*.5f+1));
            foreach (var c in Physics.OverlapBox(centre,extents,transform.rotation,~0,QueryTriggerInteraction.Ignore))
            {
                if (c.GetComponentInParent<SidNeighbourYard>() && c.name.StartsWith("hedge"))
                    c.gameObject.SetActive(false);
            }
        }
        internal bool Contains(Bounds car, Vector3 position, Quaternion rotation)
        {
            var delta = position + rotation * car.center - transform.position;
            if (Mathf.Abs(delta.y) > 3 || delta.sqrMagnitude > (length+width)*(length+width)) return false;
            var across = transform.right;
            var outwards = transform.forward;
            var right = rotation * Vector3.right;
            var forward = rotation * Vector3.forward;
            float Radius(Vector3 axis) => Mathf.Abs(Vector3.Dot(right,axis))*car.extents.x +
                Mathf.Abs(Vector3.Dot(forward,axis))*car.extents.z;
            return Mathf.Abs(Vector3.Dot(delta,across)) + Radius(across) <= width*.5f+.08f &&
                Mathf.Abs(Vector3.Dot(delta,outwards)-length*.5f) + Radius(outwards) <= length*.5f+.08f;
        }
        internal bool TryBay(Transform car, Bounds body, out Vector3 pos, out Quaternion rot)
        {
            pos = default; rot = default;
            var b = SidVehiclePlacement.Scaled(body, car);
            if (width < b.size.x + .35f || length < b.size.z + .4f) return false;
            float yaw = transform.eulerAngles.y;
            var centre = transform.position + transform.forward * (length*.5f) - Quaternion.Euler(0,yaw,0)*b.center;
            centre.y = transform.position.y;
            return SidVehiclePlacement.TryPose(car,body,centre,yaw,out pos,out rot,false)
                && SidVehiclePlacement.ParkingClear(car,body,pos,rot);
        }
        internal static bool BlocksEntrance(Vector3 centre, Vector3 along, float halfLength)
        {
            foreach (var d in All)
            {
                if (!d || (centre-d.Entrance).sqrMagnitude > 100) continue;
                var delta = centre - d.Entrance;
                if (Mathf.Abs(Vector3.Dot(d.transform.forward,along)) < .15f && Vector3.Dot(delta,d.transform.forward) > -1 &&
                    Mathf.Abs(Vector3.Dot(delta,along)) < d.width*.5f + halfLength + .35f) return true;
            }
            return false;
        }
    }
}
