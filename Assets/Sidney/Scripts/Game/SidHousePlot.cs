using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A lot you can build a house on (Update 2.0).  Read from Resources/sidney_plots.json and
    /// validated, measured and given an interior below the town by SidneyHousing.Install; SidHousing keeps
    /// the list.  Plot space: origin on the ground at the lot's centre, +z the way the front faces (towards
    /// the street), +x to the right looking out of the front.  (The class name SidPlot is the garden beds'.)</summary>
    [Serializable]
    public class SidHousePlot
    {
        public string id, label, street, blurb;
        public Vector2 center, size;                 // world xz of the lot's centre; size = (width along the street, depth)
        public float yaw;                            // the way the front faces
        public float groundY = 0.15f;                // measured lawn height (installer)
        public List<string> types = new List<string>();   // house types that fit here and passed the checks
        // the interior below the town (built by the installer from the cottage template)
        public SidRoom room;
        public Transform frame, arrive;
        public SidInteractable exitDoor;             // its target (the path outside) is set when the house exists
        // Retained architecture is hidden only while a new adventure chooses its home.
        public GameObject existingHouse;
        public List<GameObject> existingYard = new List<GameObject>();
        public bool neighborhoodOnly;

        /// <summary>Lawn between the bottom porch step and the street edge of the lot.</summary>
        public const float Setback = 1.1f;

        public Quaternion Rotation => Quaternion.Euler(0, yaw, 0);
        public Vector3 Forward => Rotation * Vector3.forward;
        public Vector3 Right => Rotation * Vector3.right;
        /// <summary>World point at plot-space (x, z), at height y (the lawn when omitted).</summary>
        public Vector3 World(float x, float z, float y = float.NaN)
            => new Vector3(center.x, float.IsNaN(y) ? groundY : y, center.y) + Right * x + Forward * z;
        public Vector2 Local(Vector3 w)
        {
            var d = new Vector3(w.x - center.x, 0, w.z - center.y);
            return new Vector2(Vector3.Dot(d, Right), Vector3.Dot(d, Forward));
        }
        public bool Contains(Vector3 w, float margin = 0)
        {
            var l = Local(w);
            return Mathf.Abs(l.x) <= size.x / 2 + margin && Mathf.Abs(l.y) <= size.y / 2 + margin;
        }

        /// <summary>Plot-space z of a house's front wall: a lawn of <see cref="Setback"/> in front of the steps,
        /// nudged towards the street when a deep house would hang off the back of the lot.</summary>
        public float FrontZ(SidHouseType t)
        {
            float front = size.y / 2 - Setback - t.PorchDepth;
            float limit = -size.y / 2 - 0.4f;             // the back eave may overhang the lot edge a little
            float back = front - t.BackDepth;
            if (back < limit) front += limit - back;
            return front;
        }
        /// <summary>The house fits across the lot and keeps at least a short lawn in front of its steps.</summary>
        public bool Fits(SidHouseType t)
            => t != null && t.Width <= size.x + 0.2f && size.y / 2 - (FrontZ(t) + t.PorchDepth) >= 0.35f;
        /// <summary>World position of a house model's origin (centre of its front wall at ground level); the
        /// walls are centred across the lot.  Rotation is <see cref="Rotation"/>.</summary>
        public Vector3 HousePosition(SidHouseType t, float y) => World(-t.BodyCentreX, FrontZ(t), y);
    }

    /// <summary>A house you can build: one of the kit cottages, measured from its mesh by the installer.
    /// Model space: origin at the centre of the front wall at ground level, +z out of the front door.</summary>
    [Serializable]
    public class SidHouseType
    {
        public string id, label, desc, dims;
        public GameObject prefab;
        public int price;
        public Color swatch = Color.white;           // its wall colour, for the chooser's tiles
        public Vector2 doorLocal;                    // door centre x, door face z
        public Vector3 boundsMin, boundsMax;         // the whole model: back eave to the bottom porch step
        public Vector3 bodyMin, bodyMax;             // the walls
        public float deckTop = 0.5f;                 // porch floor height
        public Vector2 deckX;                        // (min, max) x of the porch deck
        public Vector2 stepsX;                       // (min, max) x of the porch steps
        public float stepsFront = 2.9f;              // z of the bottom step's front edge
        public List<Bounds> colliders = new List<Bounds>();   // walls, porch deck, steps and posts (simple boxes)
        public Bounds obstacle;                      // carved out of the town navmesh
        public bool measured;                        // read from the mesh (false: the json's offline numbers)

        public float PorchDepth => boundsMax.z;
        public float BackDepth => -boundsMin.z;
        public float Width => boundsMax.x - boundsMin.x;
        public float BodyCentreX => (bodyMin.x + bodyMax.x) / 2;
        public float StepsCentreX => (stepsX.x + stepsX.y) / 2;
    }

    /// <summary>One piece of a new house's starter furniture, in the interior frame (see SidHomeContext).</summary>
    [Serializable]
    public class SidStarterPiece
    {
        public string item, mount = "floor";
        public float x, y, z, yaw;
    }
}
