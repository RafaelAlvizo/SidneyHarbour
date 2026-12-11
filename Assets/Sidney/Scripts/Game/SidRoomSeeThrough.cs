using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The collision of a room's ceiling and front wall while the room is seen from outside by a fixed camera
    /// (SidFixedRoomView, SidCoffeeShopView).  The camera stands in front of the room and above it, so the pointer looks
    /// in through where the ceiling and the front wall are; their collision boxes would be the first thing every pointer
    /// ray meets (SidClickMove asks the physics what is in front, on every layer), and nothing in the room could be
    /// pointed at or clicked.  While the view is on:
    /// <list type="bullet">
    /// <item>the ceiling's box is off (nobody reaches it, and the camera that kept under it is not the one in use);</item>
    /// <item>the front wall's box is replaced by a wall with one side: a single face, looking into the room.  Whoever
    /// walks into it from inside is stopped as before; a ray from outside meets it from behind and goes through.</item>
    /// </list>
    /// When the view goes off the boxes are back exactly as they were.</summary>
    public sealed class SidRoomSeeThrough
    {
        readonly List<(Collider box, bool was)> lifted = new List<(Collider, bool)>();
        readonly List<Collider> oneSided = new List<Collider>();
        bool on;

        /// <summary>The room's ceiling and front wall (SidneyPolish.Shell and the venues' own rooms: a "Ceiling" box, and
        /// the "Wall" box beyond the room's front edge, +z in its frame).</summary>
        public void Find(Transform room, Transform frame, float halfDepth)
        {
            Set(false);
            foreach (var c in oneSided) if (c) Object.Destroy(c.gameObject);
            lifted.Clear(); oneSided.Clear();
            foreach (Transform t in room)
            {
                var box = t.GetComponent<BoxCollider>();
                if (!box || t.GetComponent<Renderer>()) continue;
                if (t.name == "Ceiling") lifted.Add((box, box.enabled));
                else if (t.name == "Wall" && box.size.x > box.size.z && frame.InverseTransformPoint(t.position).z > halfDepth)
                {
                    lifted.Add((box, box.enabled));
                    oneSided.Add(OneSided(box));
                }
            }
        }

        /// <summary>See through them (the view is on) or not.</summary>
        public void Set(bool seeThrough)
        {
            if (on == seeThrough) return;
            on = seeThrough;
            foreach (var (box, was) in lifted) if (box) box.enabled = !on && was;
            foreach (var c in oneSided) if (c) c.enabled = on;
        }

        /// <summary>The face of a wall's box that looks into the room (the room is on the wall's -z side), as a collider
        /// of its own: one quad, so only that side of it is solid.</summary>
        static MeshCollider OneSided(BoxCollider box)
        {
            var g = new GameObject(box.name + " (one-sided)") { layer = box.gameObject.layer };
            g.transform.SetParent(box.transform, false);
            Vector3 c = box.center, e = box.size / 2;
            float z = c.z - e.z;
            var mesh = new Mesh { name = "One-sided wall" };
            // (clockwise seen from inside the room: the face looks towards -z)
            mesh.vertices = new[] { new Vector3(c.x - e.x, c.y - e.y, z), new Vector3(c.x - e.x, c.y + e.y, z), new Vector3(c.x + e.x, c.y + e.y, z), new Vector3(c.x + e.x, c.y - e.y, z) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var collider = g.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh; collider.convex = false; collider.enabled = false;
            return collider;
        }
    }
}
