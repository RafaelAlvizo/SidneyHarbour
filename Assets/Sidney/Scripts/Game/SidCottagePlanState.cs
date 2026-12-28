using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>What was changed at run time on a kit cottage's interior frame, so it can be put back exactly: the plan as
    /// the installer built it (kept while SidCottageShape has it in a house type's own shape) and the pieces SidCottageRooms
    /// made for the room-by-room view.  The frame under a lot is shared by every kit cottage that may stand there, so a
    /// lot rebuilt with another cottage gets the plan that cottage has.  Plain serialized lists: an online visitor's copy
    /// of the room (SidHouseSession) carries them along, pointing at its own objects.</summary>
    public class SidCottagePlanState : MonoBehaviour
    {
        // ---- SidCottageShape: the shape in use ("" = as installed) and the installed plan
        public string shape = "";
        public bool captured;
        public List<MeshFilter> pieceFilters = new List<MeshFilter>();
        public List<Mesh> pieceMeshes = new List<Mesh>();
        public List<Rect> rooms = new List<Rect>();
        public List<SidWallSeg> walls = new List<SidWallSeg>();
        public List<Rect> keepClear = new List<Rect>();
        public List<Bounds> overhead = new List<Bounds>();
        public List<Transform> moved = new List<Transform>();
        public List<Vector3> movedAt = new List<Vector3>();
        public List<BoxCollider> boxes = new List<BoxCollider>();
        public List<Vector3> boxCentres = new List<Vector3>(), boxSizes = new List<Vector3>();
        public List<bool> boxOn = new List<bool>();

        // ---- SidCottageRooms: what the room-by-room view made
        public List<GameObject> viewObjects = new List<GameObject>();
        public List<MeshFilter> viewFilters = new List<MeshFilter>();
        public List<Mesh> viewMeshes = new List<Mesh>();
        public List<Renderer> viewCeilings = new List<Renderer>(), viewWalls = new List<Renderer>();
    }
}
