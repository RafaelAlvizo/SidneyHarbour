using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A small anti-aliased vector painter for the arcade games: SVG path data (M L H V C S Q T Z, absolute and
    /// relative), circles, strokes with round caps and joins, dashes, nonzero fills and affine transforms, drawn into a
    /// texture.  The web minigames drew their embroidery motifs, stitched hoops and icons as SVG; this draws the same
    /// path data so the designs come across unchanged (no font in the game has the ★ ✓ ↻ glyphs either).</summary>
    public sealed class SidVector
    {
        /// <summary>2D affine transform: x' = a x + c y + e, y' = b x + d y + f (SVG matrix order).</summary>
        public struct Aff
        {
            public float a, b, c, d, e, f;
            public static readonly Aff I = new Aff { a = 1, d = 1 };
            public static Aff T(float x, float y) => new Aff { a = 1, d = 1, e = x, f = y };
            public static Aff S(float x, float y) => new Aff { a = x, d = y };
            public static Aff R(float deg) { float r = deg * Mathf.Deg2Rad, cs = Mathf.Cos(r), sn = Mathf.Sin(r); return new Aff { a = cs, b = sn, c = -sn, d = cs }; }
            /// <summary>this * m: apply m first, then this (like nesting SVG groups: outer.Then(inner)).</summary>
            public Aff Then(Aff m) => new Aff
            {
                a = a * m.a + c * m.b, b = b * m.a + d * m.b, c = a * m.c + c * m.d, d = b * m.c + d * m.d,
                e = a * m.e + c * m.f + e, f = b * m.e + d * m.f + f
            };
            public Vector2 Map(Vector2 p) => new Vector2(a * p.x + c * p.y + e, b * p.x + d * p.y + f);
            public float Scale => Mathf.Sqrt(Mathf.Abs(a * d - b * c));
        }

        readonly int W, H;
        readonly float[] r, g, bl, al;        // premultiplied colour
        readonly float[] layer;
        readonly Aff view;                     // viewBox -> pixels (y down, like SVG)
        public Aff transform = Aff.I;          // current user transform (applied before the view)

        public SidVector(int width, int height, float viewW, float viewH, float viewX = 0, float viewY = 0)
        {
            W = width; H = height;
            r = new float[W * H]; g = new float[W * H]; bl = new float[W * H]; al = new float[W * H]; layer = new float[W * H];
            float s = Mathf.Min(W / viewW, H / viewH);
            view = Aff.S(s, s).Then(Aff.T(-viewX, -viewY));
            view.e += (W - viewW * s) / 2; view.f += (H - viewH * s) / 2;
        }

        Aff Full => view.Then(transform);

        // ------------------------------------------------------------------ path parsing
        static readonly Dictionary<string, List<List<Vector2>>> parseCache = new Dictionary<string, List<List<Vector2>>>();
        static readonly Dictionary<string, List<bool>> closedCache = new Dictionary<string, List<bool>>();

        /// <summary>Flattened subpaths of an SVG path string, in path units (cached).</summary>
        public static List<List<Vector2>> Parse(string d, out List<bool> closed)
        {
            if (parseCache.TryGetValue(d, out var hit)) { closed = closedCache[d]; return hit; }
            var paths = new List<List<Vector2>>(); var shut = new List<bool>(); closed = shut;
            List<Vector2> cur = null;
            int i = 0; char cmd = 'M';
            Vector2 p = Vector2.zero, start = Vector2.zero, lastCtrl = Vector2.zero; char lastCmd = ' ';
            float Num()
            {
                while (i < d.Length && (d[i] == ' ' || d[i] == ',' || d[i] == '\n' || d[i] == '\t' || d[i] == '\r')) i++;
                int s0 = i;
                if (i < d.Length && (d[i] == '-' || d[i] == '+')) i++;
                bool dot = false;
                while (i < d.Length && (char.IsDigit(d[i]) || (d[i] == '.' && !dot))) { if (d[i] == '.') dot = true; i++; }
                if (i < d.Length && (d[i] == 'e' || d[i] == 'E') && i + 1 < d.Length && (char.IsDigit(d[i + 1]) || d[i + 1] == '-' || d[i + 1] == '+'))
                { i++; if (d[i] == '-' || d[i] == '+') i++; while (i < d.Length && char.IsDigit(d[i])) i++; }
                return float.Parse(d.Substring(s0, i - s0), CultureInfo.InvariantCulture);
            }
            bool HasNum()
            {
                int j = i;
                while (j < d.Length && (d[j] == ' ' || d[j] == ',' || d[j] == '\n' || d[j] == '\t' || d[j] == '\r')) j++;
                return j < d.Length && (char.IsDigit(d[j]) || d[j] == '-' || d[j] == '+' || d[j] == '.');
            }
            void Line(Vector2 q) { if (cur == null) { cur = new List<Vector2> { p }; paths.Add(cur); shut.Add(false); } cur.Add(q); p = q; }
            void Cubic(Vector2 c1, Vector2 c2, Vector2 e)
            {
                float len = (c1 - p).magnitude + (c2 - c1).magnitude + (e - c2).magnitude;
                int n = Mathf.Clamp(Mathf.CeilToInt(len / 1.5f), 4, 48); var p0 = p;
                for (int k = 1; k <= n; k++)
                {
                    float t = k / (float)n, u = 1 - t;
                    Line(u * u * u * p0 + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * e);
                }
            }
            void Quad(Vector2 c1, Vector2 e)
            {
                float len = (c1 - p).magnitude + (e - c1).magnitude;
                int n = Mathf.Clamp(Mathf.CeilToInt(len / 1.5f), 4, 40); var p0 = p;
                for (int k = 1; k <= n; k++) { float t = k / (float)n, u = 1 - t; Line(u * u * p0 + 2 * u * t * c1 + t * t * e); }
            }
            while (i < d.Length)
            {
                char ch = d[i];
                if (char.IsLetter(ch) && ch != 'e' && ch != 'E') { cmd = ch; i++; }
                else if (ch == ' ' || ch == ',' || ch == '\n' || ch == '\t' || ch == '\r') { i++; continue; }
                bool rel = char.IsLower(cmd); char C = char.ToUpperInvariant(cmd);
                Vector2 o = rel ? p : Vector2.zero;
                switch (C)
                {
                    case 'M':
                    {
                        var q = new Vector2(Num(), Num()) + o; p = q; start = q;
                        cur = new List<Vector2> { q }; paths.Add(cur); shut.Add(false);
                        cmd = rel ? 'l' : 'L';            // further pairs are line-tos
                        lastCmd = 'M';
                        continue;
                    }
                    case 'L': Line(new Vector2(Num(), Num()) + o); break;
                    case 'H': { float x = Num(); Line(new Vector2(rel ? p.x + x : x, p.y)); break; }
                    case 'V': { float y = Num(); Line(new Vector2(p.x, rel ? p.y + y : y)); break; }
                    case 'C':
                    {
                        var c1 = new Vector2(Num(), Num()) + o; var c2 = new Vector2(Num(), Num()) + o; var e = new Vector2(Num(), Num()) + o;
                        Cubic(c1, c2, e); lastCtrl = c2; lastCmd = 'C'; continue;
                    }
                    case 'S':
                    {
                        var c1 = lastCmd == 'C' ? 2 * p - lastCtrl : p;
                        var c2 = new Vector2(Num(), Num()) + o; var e = new Vector2(Num(), Num()) + o;
                        Cubic(c1, c2, e); lastCtrl = c2; lastCmd = 'C'; continue;
                    }
                    case 'Q':
                    {
                        var c1 = new Vector2(Num(), Num()) + o; var e = new Vector2(Num(), Num()) + o;
                        Quad(c1, e); lastCtrl = c1; lastCmd = 'Q'; continue;
                    }
                    case 'T':
                    {
                        var c1 = lastCmd == 'Q' ? 2 * p - lastCtrl : p; var e = new Vector2(Num(), Num()) + o;
                        Quad(c1, e); lastCtrl = c1; lastCmd = 'Q'; continue;
                    }
                    case 'Z':
                        if (cur != null) { if ((cur[cur.Count - 1] - start).sqrMagnitude > 1e-6f) cur.Add(start); shut[shut.Count - 1] = true; }
                        p = start; cur = null; lastCmd = 'Z';
                        // a number straight after Z would be malformed; skip anything odd
                        if (HasNum()) Num();
                        continue;
                    default: i++; continue;   // arcs and anything else are not used by the games
                }
                lastCmd = C;
            }
            parseCache[d] = paths; closedCache[d] = shut;
            return paths;
        }

        // ------------------------------------------------------------------ drawing
        public SidVector Stroke(string d, Color c, float width, float[] dash = null)
        {
            var paths = Parse(d, out _);
            var m = Full;
            Clear();
            float hw = Mathf.Max(0.35f, width * m.Scale / 2);
            foreach (var path in paths)
            {
                var pts = new List<Vector2>(path.Count);
                foreach (var q in path) pts.Add(m.Map(q));
                if (dash != null) foreach (var seg in Dash(pts, dash, m.Scale)) StrokePolyline(seg, hw);
                else StrokePolyline(pts, hw);
            }
            Blend(c);
            return this;
        }

        public SidVector Fill(string d, Color c)
        {
            var paths = Parse(d, out _);
            var m = Full;
            Clear();
            var polys = new List<List<Vector2>>();
            foreach (var path in paths) { var pts = new List<Vector2>(path.Count); foreach (var q in path) pts.Add(m.Map(q)); polys.Add(pts); }
            FillPolys(polys);
            Blend(c);
            return this;
        }

        public SidVector Circle(float cx, float cy, float rad, Color? fill, Color? stroke = null, float width = 1, float[] dash = null)
        {
            var sb = new System.Text.StringBuilder();
            int n = 48;
            for (int k = 0; k <= n; k++)
            {
                float t = k * Mathf.PI * 2 / n;
                sb.Append(k == 0 ? 'M' : 'L').Append((cx + Mathf.Cos(t) * rad).ToString(CultureInfo.InvariantCulture)).Append(' ')
                  .Append((cy + Mathf.Sin(t) * rad).ToString(CultureInfo.InvariantCulture)).Append(' ');
            }
            sb.Append('Z');
            string d = sb.ToString();
            if (fill.HasValue) Fill(d, fill.Value);
            if (stroke.HasValue) Stroke(d, stroke.Value, width, dash);
            return this;
        }

        public SidVector Rect(float x, float y, float w, float h, Color? fill, Color? stroke = null, float width = 1)
        {
            string d = string.Format(CultureInfo.InvariantCulture, "M{0} {1}H{2}V{3}H{0}Z", x, y, x + w, y + h);
            if (fill.HasValue) Fill(d, fill.Value);
            if (stroke.HasValue) Stroke(d, stroke.Value, width);
            return this;
        }

        void Clear() { Array.Clear(layer, 0, layer.Length); }

        void Blend(Color c)
        {
            for (int k = 0; k < layer.Length; k++)
            {
                float cov = layer[k];
                if (cov <= 0) continue;
                float a = Mathf.Clamp01(cov) * c.a, ia = 1 - a;
                r[k] = c.r * a + r[k] * ia; g[k] = c.g * a + g[k] * ia; bl[k] = c.b * a + bl[k] * ia; al[k] = a + al[k] * ia;
            }
        }

        static IEnumerable<List<Vector2>> Dash(List<Vector2> pts, float[] dash, float scale)
        {
            float on = dash[0] * scale, off = (dash.Length > 1 ? dash[1] : dash[0]) * scale;
            float pos = 0; bool draw = true; float left = on;
            var seg = new List<Vector2> { pts[0] };
            for (int k = 1; k < pts.Count; k++)
            {
                Vector2 a = pts[k - 1], b = pts[k]; float len = (b - a).magnitude, used = 0;
                while (len - used > left)
                {
                    used += left; var q = Vector2.Lerp(a, b, used / Mathf.Max(1e-5f, len));
                    if (draw) { seg.Add(q); if (seg.Count > 1) yield return seg; }
                    draw = !draw; left = draw ? on : off; seg = new List<Vector2> { q };
                }
                left -= len - used;
                if (draw) seg.Add(b);
                pos += len;
            }
            if (draw && seg.Count > 1) yield return seg;
        }

        void StrokePolyline(List<Vector2> pts, float hw)
        {
            if (pts.Count == 1) pts = new List<Vector2> { pts[0], pts[0] + new Vector2(0.01f, 0) };
            for (int k = 1; k < pts.Count; k++)
            {
                Vector2 a = pts[k - 1], b = pts[k];
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - hw - 1)), x1 = Mathf.Min(W - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + hw + 1));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - hw - 1)), y1 = Mathf.Min(H - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + hw + 1));
                Vector2 ab = b - a; float l2 = Mathf.Max(1e-6f, ab.sqrMagnitude);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var pp = new Vector2(x + 0.5f, y + 0.5f);
                        float t = Mathf.Clamp01(Vector2.Dot(pp - a, ab) / l2);
                        float dist = (a + ab * t - pp).magnitude;
                        float cov = hw + 0.5f - dist;
                        if (cov <= 0) continue;
                        if (cov > 1) cov = 1;
                        int idx = y * W + x;
                        if (cov > layer[idx]) layer[idx] = cov;
                    }
            }
        }

        // nonzero winding, 5 sub-scanlines per pixel row, exact horizontal coverage at the span ends
        void FillPolys(List<List<Vector2>> polys)
        {
            const int SUB = 5;
            var xs = new List<float>(); var ws = new List<int>();
            var row = new float[W + 2];
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (var poly in polys) foreach (var q in poly) { minY = Mathf.Min(minY, q.y); maxY = Mathf.Max(maxY, q.y); }
            int py0 = Mathf.Max(0, Mathf.FloorToInt(minY)), py1 = Mathf.Min(H - 1, Mathf.CeilToInt(maxY));
            var idxs = new List<int>();
            for (int py = py0; py <= py1; py++)
            {
                Array.Clear(row, 0, row.Length);
                bool any = false;
                for (int s = 0; s < SUB; s++)
                {
                    float sy = py + (s + 0.5f) / SUB;
                    xs.Clear(); ws.Clear();
                    foreach (var poly in polys)
                    {
                        int n = poly.Count;
                        for (int k = 0; k < n; k++)
                        {
                            Vector2 a = poly[k], b = poly[(k + 1) % n];
                            if ((a.y <= sy && b.y > sy) || (b.y <= sy && a.y > sy))
                            {
                                float t = (sy - a.y) / (b.y - a.y);
                                xs.Add(a.x + (b.x - a.x) * t); ws.Add(b.y > a.y ? 1 : -1);
                            }
                        }
                    }
                    if (xs.Count < 2) continue;
                    idxs.Clear(); for (int k = 0; k < xs.Count; k++) idxs.Add(k);
                    idxs.Sort((u, v) => xs[u].CompareTo(xs[v]));
                    int wind = 0;
                    for (int k = 0; k < idxs.Count - 1; k++)
                    {
                        wind += ws[idxs[k]];
                        if (wind == 0) continue;
                        float xa = Mathf.Clamp(xs[idxs[k]], 0, W), xb = Mathf.Clamp(xs[idxs[k + 1]], 0, W);
                        if (xb <= xa) continue;
                        any = true;
                        int ia = (int)xa, ib = (int)xb;
                        if (ia == ib) { row[ia] += (xb - xa) / SUB; continue; }
                        row[ia] += (ia + 1 - xa) / SUB;
                        for (int x = ia + 1; x < ib; x++) row[x] += 1f / SUB;
                        if (ib < W) row[ib] += (xb - ib) / SUB;
                    }
                }
                if (!any) continue;
                for (int x = 0; x < W; x++) if (row[x] > 0) { int idx = py * W + x; layer[idx] = Mathf.Max(layer[idx], Mathf.Min(1, row[x])); }
            }
        }

        // ------------------------------------------------------------------ output
        public Texture2D ToTexture(string name = "Vector")
        {
            var t = new Texture2D(W, H, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = name };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int s = y * W + x, dst = (H - 1 - y) * W + x;      // SVG is y-down, textures are y-up
                    float a = al[s];
                    if (a <= 0.0001f) { px[dst] = new Color32(0, 0, 0, 0); continue; }
                    px[dst] = new Color32((byte)Mathf.Clamp(r[s] / a * 255f, 0, 255), (byte)Mathf.Clamp(g[s] / a * 255f, 0, 255), (byte)Mathf.Clamp(bl[s] / a * 255f, 0, 255), (byte)Mathf.Clamp(a * 255f, 0, 255));
                }
            t.SetPixels32(px); t.Apply(true, true);
            return t;
        }

        public Sprite ToSprite(string name = "Vector")
        {
            var t = ToTexture(name);
            var s = Sprite.Create(t, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100);
            s.name = name;
            return s;
        }

        /// <summary>Writes into an existing texture of the same size (no new allocation).</summary>
        public void WriteTo(Texture2D t)
        {
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int s = y * W + x, dst = (H - 1 - y) * W + x; float a = al[s];
                    px[dst] = a <= 0.0001f ? new Color32(0, 0, 0, 0) : new Color32((byte)Mathf.Clamp(r[s] / a * 255f, 0, 255), (byte)Mathf.Clamp(g[s] / a * 255f, 0, 255), (byte)Mathf.Clamp(bl[s] / a * 255f, 0, 255), (byte)Mathf.Clamp(a * 255f, 0, 255));
                }
            t.SetPixels32(px); t.Apply(true, false);
        }
    }
}
