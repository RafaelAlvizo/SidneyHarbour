using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Pictures for the house chores: the painted art the web chores shipped with and the pieces their SVG/CSS
    /// drew (Resources/HouseChores, made by Tools/art_scripts/art/house_chores/make_house_chores.py), plus the small
    /// shapes drawn here in code (soft blobs, leaves, rings, cork).  Every sprite is made once.</summary>
    public static class ChoreArt
    {
        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        /// <summary>A picture from Resources/HouseChores (path without extension, e.g. "Trash/bag-blue").</summary>
        public static Sprite Get(string path)
        {
            path = "HouseChores/" + path;
            if (cache.TryGetValue(path, out var s) && s) return s;
            s = Resources.Load<Sprite>(path);
            if (!s)
            {
                var t = Resources.Load<Texture2D>(path);
                if (t) s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100);
            }
            if (!s) { Debug.LogWarning("Chore art missing: " + path); s = SidArcadeArt.Blank; }
            cache[path] = s;
            return s;
        }

        /// <summary>A Fluent emoji: the chores' own (Resources/HouseChores/Emoji) or one the arcade already ships.</summary>
        public static Sprite Emoji(string name)
        {
            string key = "HouseChores/Emoji/" + name;
            if (cache.TryGetValue(key, out var s) && s) return s;
            s = Resources.Load<Sprite>(key);
            if (!s) { var t = Resources.Load<Texture2D>(key); if (t) s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100); }
            if (!s) s = SidArcadeArt.Emoji(name);
            return cache[key] = s;
        }

        static Sprite Make(string key, int w, int h, System.Func<float, float, Color> px, Vector4 border = default)
        {
            if (cache.TryGetValue(key, out var s) && s) return s;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = key };
            var c = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    c[y * w + x] = px((x + 0.5f) / w, 1 - (y + 0.5f) / h);   // u, v from the top-left
            t.SetPixels(c); t.Apply();
            return cache[key] = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
        }

        /// <summary>A soft round blob: opaque out to <paramref name="hardness"/> of the radius, then fading smoothly to
        /// transparent at the edge (a radial gradient).</summary>
        public static Sprite Blob(float hardness = 0.35f)
        {
            return Make("blob:" + hardness.ToString("0.00"), 96, 96, (u, v) =>
            {
                float d = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2;
                float t = Mathf.Clamp01((d - hardness) / Mathf.Max(0.001f, 1 - hardness));
                float a = 1 - t * t * (3 - 2 * t);
                return new Color(1, 1, 1, Mathf.Clamp01(a));
            });
        }

        /// <summary>A filled ellipse with a crisp edge (tint it).</summary>
        public static Sprite Disc() => Make("disc", 128, 128, (u, v) =>
        {
            float d = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2;
            return new Color(1, 1, 1, Mathf.Clamp01((1 - d) * 64));
        });

        /// <summary>A ring (circle outline) of the given thickness (fraction of the radius).</summary>
        public static Sprite Ring(float thickness = 0.12f, bool dashed = false)
        {
            return Make("ring:" + thickness.ToString("0.000") + (dashed ? "d" : ""), 192, 192, (u, v) =>
            {
                float dx = u - 0.5f, dy = v - 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) * 2;
                float a = Mathf.Clamp01((1 - d) * 96) * Mathf.Clamp01((d - (1 - thickness)) * 96);
                if (dashed) { float ang = Mathf.Atan2(dy, dx) / (Mathf.PI * 2) + 0.5f; if (Mathf.Repeat(ang * 28, 1) > 0.55f) a = 0; }
                return new Color(1, 1, 1, a);
            });
        }

        /// <summary>A fat pointed leaf, base on the left middle and tip on the right, with a radial shading
        /// (sunlit / mid / shadowed, the trim-bushes leaf colours) and a darker outline.</summary>
        public static Sprite Leaf(int shade)
        {
            Color[][] shades =
            {
                new[] { SidUI.Hex("#e6ef96"), SidUI.Hex("#bcd452"), SidUI.Hex("#98b83a"), SidUI.Hex("#6f8a2a") },
                new[] { SidUI.Hex("#b3cf55"), SidUI.Hex("#84ab39"), SidUI.Hex("#5f8a2c"), SidUI.Hex("#4f7426") },
                new[] { SidUI.Hex("#6a9a40"), SidUI.Hex("#44722d"), SidUI.Hex("#2f5725"), SidUI.Hex("#2c4d1f") },
            };
            var p = shades[Mathf.Clamp(shade, 0, 2)];
            return Make("leaf:" + shade, 128, 64, (u, v) =>
            {
                // the leaf outline: half-width w(u) of a pointed oval
                float half = 0.5f * Mathf.Sin(Mathf.PI * Mathf.Pow(Mathf.Clamp01(u), 0.8f)) * 0.82f;
                float dy = Mathf.Abs(v - 0.5f);
                float edge = half - dy;
                if (edge <= 0 || u < 0.01f) return new Color(0, 0, 0, 0);
                float a = Mathf.Clamp01(edge * 128);
                float r = Mathf.Sqrt((u - 0.55f) * (u - 0.55f) + (v - 0.42f) * (v - 0.42f) * 4) / 0.7f;
                var c = r < 0.55f ? Color.Lerp(p[0], p[1], r / 0.55f) : Color.Lerp(p[1], p[2], Mathf.Clamp01((r - 0.55f) / 0.45f));
                if (edge < 0.035f) c = Color.Lerp(p[3], c, edge / 0.035f);
                if (dy < 0.012f && u > 0.14f && u < 0.78f) c = Color.Lerp(c, p[3], 0.45f);      // rib
                c.a = a;
                return c;
            });
        }

        /// <summary>A warm cork board texture (tiled).</summary>
        public static Sprite Cork()
        {
            if (cache.TryGetValue("cork", out var s) && s) return s;
            const int S = 256;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "Cork" };
            var c = new Color32[S * S];
            var rng = new System.Random(7);
            Color a = SidUI.Hex("#C99A62"), b = SidUI.Hex("#B5834C"), d = SidUI.Hex("#9A6A3A"), l = SidUI.Hex("#DDB27A");
            for (int i = 0; i < c.Length; i++)
            {
                float n = (float)rng.NextDouble();
                var col = Color.Lerp(a, b, Mathf.PerlinNoise(i % S * 0.09f, i / S * 0.09f));
                if (n > 0.93f) col = Color.Lerp(col, d, 0.6f); else if (n < 0.05f) col = Color.Lerp(col, l, 0.55f);
                c[i] = col;
            }
            t.SetPixels32(c); t.Apply();
            return cache["cork"] = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
        }

        /// <summary>A four-pointed sparkle star.</summary>
        public static Sprite Sparkle()
        {
            if (cache.TryGetValue("sparkle", out var s) && s) return s;
            var v = new SidVector(96, 96, 20, 20, -10, -10);
            v.Fill("M0 -10 L2.5 -2.5 L10 0 L2.5 2.5 L0 10 L-2.5 2.5 L-10 0 L-2.5 -2.5 Z", Color.white);
            return cache["sparkle"] = v.ToSprite("Sparkle");
        }

        /// <summary>A path drawn once (fill or stroke) in a w x h view box: the small icons the web chores drew as SVG.</summary>
        public static Sprite Path(string key, int px, float viewW, float viewH, params (string d, Color c, float stroke)[] parts)
        {
            key = "path:" + key;
            if (cache.TryGetValue(key, out var s) && s) return s;
            int pw = px, ph = Mathf.Max(8, Mathf.RoundToInt(px * viewH / viewW));
            var v = new SidVector(pw, ph, viewW, viewH);
            foreach (var (d, c, w) in parts) { if (w <= 0) v.Fill(d, c); else v.Stroke(d, c, w); }
            return cache[key] = v.ToSprite(key);
        }

        /// <summary>A vertical two-stop gradient (sky, water, glass).</summary>
        public static Sprite Gradient(Color top, Color bottom) => SidArcadeArt.Gradient(top, bottom, "chore" + ColorUtility.ToHtmlStringRGBA(top) + ColorUtility.ToHtmlStringRGBA(bottom));
    }
}
