using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The measured plan of a house interior (Update 2.0): rooms, walls with their door and
    /// window openings, areas that must stay clear (doorways, the walk from the front door) and the
    /// renderers decorate mode hides to look in.  Lives on the interior's frame object; all values are
    /// in that frame (origin on the floor in the middle, +z to the back, +x to the right walking in).
    /// Written by the editor installer for plot houses and by SidHome for the cottage.</summary>
    public class SidInteriorLayout : MonoBehaviour
    {
        public string houseType = "";
        public Vector2 size = new Vector2(8, 8);          // whole interior footprint (x, z)
        public float ceiling = 2.7f;                       // floor-to-ceiling height
        public List<Rect> rooms = new List<Rect>();        // walkable room rectangles (x = local x, y = local z)
        public List<string> roomNames = new List<string>();
        public List<SidWallSeg> walls = new List<SidWallSeg>();
        public List<Rect> keepClear = new List<Rect>();    // nothing may stand here (doorways, paths)
        public List<Bounds> overhead = new List<Bounds>(); // things hanging below the ceiling (pendant shades, beams): tall pieces may not stand under them
        public Transform arrive;                           // just inside the front door, facing in
        public Transform exitDoor;                         // the Door interactable that leads outside
        public List<Renderer> ceilingRenderers = new List<Renderer>();
        public List<Renderer> wallRenderers = new List<Renderer>();
        public List<Vector3> wallRendererInward = new List<Vector3>();   // frame-local inward normal per wall renderer

        public bool InsideRooms(Vector2 p, float margin = 0)
        {
            foreach (var r in rooms)
                if (p.x >= r.xMin + margin && p.x <= r.xMax - margin && p.y >= r.yMin + margin && p.y <= r.yMax - margin) return true;
            return false;
        }
        public bool InKeepClear(Rect footprint)
        {
            foreach (var k in keepClear) if (k.Overlaps(footprint)) return true;
            return false;
        }
    }
}
