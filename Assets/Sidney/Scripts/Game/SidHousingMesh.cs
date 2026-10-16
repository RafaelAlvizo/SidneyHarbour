using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A tiny runtime builder for vertex-coloured boxes in the town's Sidney/Toy look (the house's
    /// stepping stones and stone skirt), the same shading as the editor's SidneyPolish.MB.</summary>
    public class SidHousingMesh
    {
        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        readonly List<Color> c = new List<Color>();
        readonly List<int> t = new List<int>();
        static readonly Vector3[] Dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

        public void Box(Vector3 center, Vector3 size, Color col, Quaternion? rot = null)
        {
            var q = rot ?? Quaternion.identity; var h = size * 0.5f;
            foreach (var d in Dirs)
            {
                var u = Mathf.Abs(d.y) > 0.5f ? Vector3.right : Vector3.up; var w = Vector3.Cross(d, u);
                var fc = Vector3.Scale(d, h); var uu = Vector3.Scale(u, h); var ww = Vector3.Scale(w, h);
                int i = v.Count; var nn = q * d;
                // a little shading per face so boxes read as solid
                var cc = col * (d.y > 0.5f ? 1.06f : d.y < -0.5f ? 0.8f : Mathf.Abs(d.x) > 0.5f ? 0.93f : 0.98f); cc.a = 1;
                v.Add(center + q * (fc - uu - ww)); v.Add(center + q * (fc + uu - ww)); v.Add(center + q * (fc + uu + ww)); v.Add(center + q * (fc - uu + ww));
                for (int k = 0; k < 4; k++) { n.Add(nn); c.Add(cc); }
                // wind the quad so it faces outwards
                bool flip = Vector3.Dot(Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]), nn) < 0;
                if (flip) { t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2); }
                else { t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3); }
            }
        }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
