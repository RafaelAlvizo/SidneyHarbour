using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The layout boundary is shared by walking and swimming. Water follows the
    /// rendered triangles, rather than treating every missing floor as ocean.</summary>
    public sealed class SidNavigationArea
    {
        public Rect Bounds { get; }
        struct Triangle { public Vector2 a, b, c; }
        const float Cell = 16;
        readonly Dictionary<Vector2Int, List<Triangle>> water = new Dictionary<Vector2Int, List<Triangle>>();

        public SidNavigationArea(List<object> bounds, IEnumerable<MeshFilter> surfaces)
        {
            Bounds = Rect.MinMaxRect((float)(double)bounds[0], (float)(double)bounds[1],
                (float)(double)bounds[2], (float)(double)bounds[3]);
            foreach (var surface in surfaces)
            {
                var mesh = surface.sharedMesh;
                if (!mesh || !mesh.isReadable || surface.gameObject.layer != 4 || !surface.name.StartsWith("Water")) continue;
                var vertices = mesh.vertices; var indices = mesh.triangles;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    Vector2 Project(int index) { var p = surface.transform.TransformPoint(vertices[index]); return new Vector2(p.x, p.z); }
                    var t = new Triangle { a = Project(indices[i]), b = Project(indices[i + 1]), c = Project(indices[i + 2]) };
                    if (Mathf.Abs(Cross(t.b - t.a, t.c - t.a)) < .00001f) continue;
                    var min = Vector2.Min(t.a, Vector2.Min(t.b, t.c)); var max = Vector2.Max(t.a, Vector2.Max(t.b, t.c));
                    if (max.x < Bounds.xMin || min.x > Bounds.xMax || max.y < Bounds.yMin || min.y > Bounds.yMax) continue;
                    min = Vector2.Max(min, Bounds.min); max = Vector2.Min(max, Bounds.max);
                    for (int x = Mathf.FloorToInt(min.x / Cell); x <= Mathf.FloorToInt(max.x / Cell); x++)
                        for (int z = Mathf.FloorToInt(min.y / Cell); z <= Mathf.FloorToInt(max.y / Cell); z++)
                        {
                            var key = new Vector2Int(x, z);
                            if (!water.TryGetValue(key, out var list)) water[key] = list = new List<Triangle>();
                            list.Add(t);
                        }
                }
            }
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        public bool Contains(Vector3 p, float margin = 0) => p.x >= Bounds.xMin + margin && p.x <= Bounds.xMax - margin
            && p.z >= Bounds.yMin + margin && p.z <= Bounds.yMax - margin;
        public Vector3 Clamp(Vector3 p, float margin) => new Vector3(Mathf.Clamp(p.x, Bounds.xMin + margin, Bounds.xMax - margin),
            p.y, Mathf.Clamp(p.z, Bounds.yMin + margin, Bounds.yMax - margin));

        public bool WaterAt(Vector3 p)
        {
            if (!Contains(p) || !water.TryGetValue(new Vector2Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell)), out var list)) return false;
            var q = new Vector2(p.x, p.z);
            foreach (var t in list)
            {
                float a = Cross(t.b - t.a, q - t.a), b = Cross(t.c - t.b, q - t.b), c = Cross(t.a - t.c, q - t.c);
                if ((a >= -.0001f && b >= -.0001f && c >= -.0001f) || (a <= .0001f && b <= .0001f && c <= .0001f)) return true;
            }
            return false;
        }
    }
}
