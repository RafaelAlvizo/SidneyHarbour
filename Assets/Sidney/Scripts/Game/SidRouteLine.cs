using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>A route drawn on a map picture (the minimap or the phone atlas), maps-app style: a blue line with a
    /// white casing along the streets, blue dots on foot.  Lives on a child that fills the map picture, so it pans,
    /// zooms and turns with it and the map's mask clips it.</summary>
    public class SidRouteLine : MaskableGraphic
    {
        public float width = 6, casing = 2;
        public Color lineColor = new Color(0.184f, 0.482f, 0.918f), casingColor = Color.white;     // #2F7BEA
        readonly List<Vector2> uv = new List<Vector2>();
        bool dotted;
        int drawn = int.MinValue;

        protected override void Awake() { base.Awake(); raycastTarget = false; }

        /// <summary>Show a plan (null hides it).  <paramref name="version"/> skips redrawing an unchanged plan.</summary>
        public void Show(SidRoute.Plan plan, int version)
        {
            if (version == drawn) return;
            drawn = version; uv.Clear();
            if (plan != null) foreach (var p in plan.points) uv.Add(SidMapMarkers.UV(p));
            dotted = plan != null && plan.mode == SidRoute.Mode.Walk;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (uv.Count < 2) return;
            var r = rectTransform.rect;
            var pts = new List<Vector2>(uv.Count);
            foreach (var u in uv) pts.Add(new Vector2(r.xMin + u.x * r.width, r.yMin + u.y * r.height));
            Stroke(vh, pts, width + casing * 2, casingColor);
            Stroke(vh, pts, width, lineColor);
        }

        void Stroke(VertexHelper vh, List<Vector2> pts, float w, Color c)
        {
            if (dotted)
            {
                // round dots every so often, carried on across the corners
                float gap = width * 2.1f, next = 0;
                for (int i = 1; i < pts.Count; i++)
                {
                    var a = pts[i - 1]; var d = pts[i] - a; float len = d.magnitude;
                    if (len < 1e-3f) continue;
                    for (; next <= len; next += gap) Disc(vh, a + d * (next / len), w * 0.62f, c);
                    next -= len;
                }
                Disc(vh, pts[pts.Count - 1], w * 0.62f, c);
                return;
            }
            for (int i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1]; var b = pts[i]; var d = b - a;
                if (d.sqrMagnitude < 1e-4f) continue;
                var n = new Vector2(-d.y, d.x).normalized * (w * 0.5f);
                int k = vh.currentVertCount;
                vh.AddVert(a - n, c, Vector4.zero); vh.AddVert(a + n, c, Vector4.zero); vh.AddVert(b + n, c, Vector4.zero); vh.AddVert(b - n, c, Vector4.zero);
                vh.AddTriangle(k, k + 1, k + 2); vh.AddTriangle(k, k + 2, k + 3);
            }
            foreach (var p in pts) Disc(vh, p, w * 0.5f, c);           // round joins and ends
        }

        static void Disc(VertexHelper vh, Vector2 at, float radius, Color c)
        {
            const int sides = 12;
            int k = vh.currentVertCount;
            vh.AddVert(at, c, Vector4.zero);
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2 / sides;
                vh.AddVert(at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, c, Vector4.zero);
                vh.AddTriangle(k, k + 1 + s, k + 1 + (s + 1) % sides);
            }
        }
    }
}
