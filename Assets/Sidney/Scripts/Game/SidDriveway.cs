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
                if (c is BoxCollider rail && c.name.StartsWith("White garden fence "))
                    OpenRail(rail);
                else if (c.GetComponentInParent<SidNeighbourYard>() &&
                    (c.name.StartsWith("hedge") || c.name.Contains("fence",System.StringComparison.OrdinalIgnoreCase)))
                    c.gameObject.SetActive(false);
            }
        }
        void OpenRail(BoxCollider rail)
        {
            // These are individually generated garden pickets, not the town's ground mesh.
            if (rail.size.z > rail.size.x || !rail.TryGetComponent<MeshFilter>(out var filter)) return;
            var at = rail.transform.InverseTransformPoint(Entrance);
            float lo = rail.center.x - rail.size.x*.5f, hi = rail.center.x + rail.size.x*.5f;
            float left = at.x - width*.5f - .15f, right = at.x + width*.5f + .15f;
            if (lo>=right || hi<=left) return;
            rail.enabled=false;
            void Keep(float a,float b)
            {
                if (b-a<.18f) return;
                var piece = rail.gameObject.AddComponent<BoxCollider>();
                piece.center = new Vector3((a+b)*.5f,rail.center.y,rail.center.z);
                piece.size = new Vector3(b-a,rail.size.y,rail.size.z);
            }
            Keep(lo,left); Keep(right,hi);
            var mesh = new SidHousingMesh(); var white = SidUI.Hex("#F8F4E9");
            foreach (var c in rail.GetComponents<BoxCollider>())
            {
                if (!c.enabled) continue;
                var axis = c.size.x > c.size.z ? Vector3.right : Vector3.forward;
                float span = Mathf.Max(c.size.x,c.size.z) - .09f;
                var rot = Quaternion.LookRotation(axis);
                int count = Mathf.Max(1,Mathf.CeilToInt(span/.38f));
                for (int i=0;i<=count;i++)
                    mesh.Box(c.center+axis*span*(i/(float)count-.5f),new Vector3(.09f,.76f,.075f),white,rot);
                foreach (float h in new[] {.22f,.57f})
                    mesh.Box(c.center+Vector3.up*(h-.38f),new Vector3(.065f,.065f,span),white,rot);
            }
            // This fence may have been statically batched into the scene. Leave
            // its baked mesh alone and render the remaining rails in local space.
            var gate = filter.transform.Find("Driveway gate");
            if (!gate)
            {
                var original = filter.GetComponent<MeshRenderer>();
                gate = new GameObject("Driveway gate").transform;
                gate.SetParent(filter.transform,false);
                gate.gameObject.AddComponent<MeshFilter>();
                gate.gameObject.AddComponent<MeshRenderer>().sharedMaterial = original.sharedMaterial;
                original.enabled = false;
            }
            var pieces = gate.GetComponent<MeshFilter>();
            if (pieces.sharedMesh) Destroy(pieces.sharedMesh);
            pieces.sharedMesh = mesh.Build("Driveway gate");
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
