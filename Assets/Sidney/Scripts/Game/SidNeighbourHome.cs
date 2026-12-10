using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A neighbour's home on a lot that once held a storefront off Beacon Avenue (Beacon Avenue consolidation,
    /// Nov 2026; sidney_cozy.json "homes", built by SidneyNeighbourHomes in the editor).  It stands on the kit building:
    /// the Design Team's NPC design, a house nobody can buy or enter.  The lot is a rectangle in the house's own frame
    /// (+z towards the street), from the back of the pavement; the gate is the opening in its front hedge, on the path to
    /// the porch.  The same survey positions the residential frontage and driveway.</summary>
    public sealed class SidNeighbourHome : MonoBehaviour
    {
        public static readonly List<SidNeighbourHome> All = new List<SidNeighbourHome>();
        public string street, design, was;
        /// <summary>The lot's middle (world x, z), its size (width along the street, depth) and its facing.</summary>
        public Vector2 lotCenter, lotSize;
        public float lotYaw;
        /// <summary>The middle of the gate in the front hedge (on the lot's front edge), and the foot of the porch steps.</summary>
        public Vector3 gate, steps;
        public float gateWidth = 1.4f;

        void Start() => SidStreetFrontage.Dress(this);
        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        /// <summary>Keep trunks clear of the house, garage and the approach from the street.</summary>
        public bool UsesFrontageAt(Vector3 world)
        {
            float width = SidStreetFrontage.FrontageWidth(this, SidStreetFrontage.Seed(this));
            if (width == 0) return false;
            var local = transform.InverseTransformPoint(world);
            float x = local.x * 11.38f / width;
            return Mathf.Abs(x) < 6.55f && local.z > -8.6f && local.z < 1.2f
                || x > 1f && x < 6.25f && local.z > -5.6f && local.z < transform.InverseTransformPoint(gate).z + 1;
        }

        public Quaternion LotRotation => Quaternion.Euler(0, lotYaw, 0);
        /// <summary>A point in the lot's frame: x along the street (right), z towards it (0 the middle of the lot).</summary>
        public Vector3 Local(Vector3 world) => Quaternion.Euler(0, -lotYaw, 0) * (world - new Vector3(lotCenter.x, world.y, lotCenter.y));
        public bool Contains(Vector3 world, float pad = 0f)
        {
            var l = Local(world);
            return Mathf.Abs(l.x) <= lotSize.x / 2 + pad && Mathf.Abs(l.z) <= lotSize.y / 2 + pad;
        }
    }
}
