using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Tiny runtime mesh builder for decorating: the footprint outline and keep-clear marks on the
    /// floor (flat, vertex-alpha soft edges) and the cottage's pendant lamps.  Triangles are wound so they
    /// face the normal they are given, whatever order the corners come in.</summary>
    public class SidDecorMesh
    {
        readonly List<Vector3> v = new List<Vector3>(); readonly List<Vector3> n = new List<Vector3>();
        readonly List<Color> c = new List<Color>(); readonly List<int> t = new List<int>();

        public void Clear() { v.Clear(); n.Clear(); c.Clear(); t.Clear(); }
        int V(Vector3 p, Vector3 nn, Color col) { v.Add(p); n.Add(nn); c.Add(col); return v.Count - 1; }
        void Tri(int a, int b, int d, Vector3 facing)
        {
            var cr = Vector3.Cross(v[b] - v[a], v[d] - v[a]);
            if (Vector3.Dot(cr, facing) >= 0) { t.Add(a); t.Add(b); t.Add(d); } else { t.Add(a); t.Add(d); t.Add(b); }
        }

        /// <summary>A (possibly tapered) tube round the y axis from ring A to ring B.  Its outside faces out when
        /// A is the upper ring and in when A is the lower one (so a lampshade can have an inside).</summary>
        public void Tube(float yA, float yB, float rA, float rB, int seg, Color col, bool capA, bool capB)
        {
            float outward = yA >= yB ? 1 : -1;
            int start = v.Count;
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg; var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var slope = new Vector3(0, (rB - rA) / Mathf.Max(1e-4f, Mathf.Abs(yA - yB)) * outward, 0);
                var nn = (dir + slope).normalized * outward;
                V(new Vector3(dir.x * rA, yA, dir.z * rA), nn, col); V(new Vector3(dir.x * rB, yB, dir.z * rB), nn, col);
            }
            for (int i = 0; i < seg; i++)
            {
                int a0 = start + i * 2, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
                float mid = (i + 0.5f) * Mathf.PI * 2 / seg; var face = new Vector3(Mathf.Cos(mid), 0, Mathf.Sin(mid)) * outward;
                Tri(a0, a1, b0, face); Tri(a1, b1, b0, face);
            }
            if (capA) Cap(yA, rA, seg, col, yA >= yB ? Vector3.up : Vector3.down);
            if (capB) Cap(yB, rB, seg, col, yA >= yB ? Vector3.down : Vector3.up);
        }
        void Cap(float y, float r, int seg, Color col, Vector3 up)
        {
            int centre = V(new Vector3(0, y, 0), up, col), start = v.Count;
            for (int i = 0; i <= seg; i++) { float a = i * Mathf.PI * 2 / seg; V(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r), up, col); }
            for (int i = 0; i < seg; i++) Tri(centre, start + i, start + i + 1, up);
        }
        public void Ball(Vector3 at, float r, Color col, int seg = 10, int rings = 6)
        {
            int start = v.Count;
            for (int j = 0; j <= rings; j++)
            {
                float p = Mathf.PI * j / rings;
                for (int i = 0; i <= seg; i++)
                {
                    float a = i * Mathf.PI * 2 / seg; var d = new Vector3(Mathf.Sin(p) * Mathf.Cos(a), Mathf.Cos(p), Mathf.Sin(p) * Mathf.Sin(a));
                    V(at + d * r, d, col);
                }
            }
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < seg; i++)
                {
                    int a = start + j * (seg + 1) + i, b = a + seg + 1;
                    var face = (v[a] + v[b + 1] - 2 * at).normalized;
                    Tri(a, a + 1, b, face); Tri(a + 1, b + 1, b, face);
                }
        }

        /// <summary>Flat rounded rectangle on y = 0 facing up: a soft fill and a glowing rim that fades outwards.</summary>
        public void Outline(float x0, float z0, float x1, float z1, float rim, float fillAlpha)
        {
            float rad = Mathf.Min(0.08f, Mathf.Min(x1 - x0, z1 - z0) * 0.25f);
            int start = v.Count;
            // ring of the inner rounded rectangle, then the same ring pushed out by the rim width
            const int per = 5;
            var inner = new List<Vector3>();
            void Corner(float cx, float cz, float a0)
            {
                for (int k = 0; k <= per; k++) { float a = (a0 + 90f * k / per) * Mathf.Deg2Rad; inner.Add(new Vector3(cx + Mathf.Cos(a) * rad, 0, cz + Mathf.Sin(a) * rad)); }
            }
            Corner(x1 - rad, z1 - rad, 0); Corner(x0 + rad, z1 - rad, 90); Corner(x0 + rad, z0 + rad, 180); Corner(x1 - rad, z0 + rad, 270);
            var centre = new Vector3((x0 + x1) / 2, 0, (z0 + z1) / 2);
            int ci = V(centre, Vector3.up, new Color(1, 1, 1, fillAlpha));
            int m = inner.Count;
            for (int i = 0; i < m; i++) V(inner[i], Vector3.up, new Color(1, 1, 1, fillAlpha));
            for (int i = 0; i < m; i++) Tri(ci, ci + 1 + i, ci + 1 + (i + 1) % m, Vector3.up);
            // rim: bright at the edge, fading out
            int ringIn = v.Count;
            for (int i = 0; i < m; i++) V(inner[i], Vector3.up, Color.white);
            int ringOut = v.Count;
            for (int i = 0; i < m; i++)
            {
                var d = inner[i] - centre; d.y = 0;
                // push straight out from the nearest corner centre so the rim keeps an even width
                var cx = Mathf.Clamp(inner[i].x, x0 + rad, x1 - rad); var cz = Mathf.Clamp(inner[i].z, z0 + rad, z1 - rad);
                var o = new Vector3(inner[i].x - cx, 0, inner[i].z - cz); if (o.sqrMagnitude < 1e-8f) o = d; o.Normalize();
                V(inner[i] + o * rim, Vector3.up, new Color(1, 1, 1, 0));
            }
            for (int i = 0; i < m; i++)
            {
                int j = (i + 1) % m;
                Tri(ringIn + i, ringOut + i, ringIn + j, Vector3.up); Tri(ringIn + j, ringOut + i, ringOut + j, Vector3.up);
            }
        }
        /// <summary>A flat soft-edged rectangle (keep-clear marks).</summary>
        public void Patch(Vector3 a, Vector3 b, Vector3 d, Vector3 e, float alpha)
        {
            int i0 = V(a, Vector3.up, new Color(1, 1, 1, alpha)), i1 = V(b, Vector3.up, new Color(1, 1, 1, alpha)), i2 = V(d, Vector3.up, new Color(1, 1, 1, alpha)), i3 = V(e, Vector3.up, new Color(1, 1, 1, alpha));
            Tri(i0, i1, i2, Vector3.up); Tri(i0, i2, i3, Vector3.up);
        }

        public Mesh Build(string name, Mesh into = null)
        {
            var m = into ? into : new Mesh();
            m.Clear(); m.name = name;
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
