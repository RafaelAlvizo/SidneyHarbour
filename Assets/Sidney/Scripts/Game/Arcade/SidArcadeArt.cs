using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Pictures for the Harbor Arcade games: the imported scenes, notion cut-outs and Fluent emoji
    /// (Resources/ArcadeGames, made by Tools/art_scripts/art/make_arcade_minigames.py), plus everything drawn in code —
    /// UI icons, sewing buttons, spools, thimbles, fabric prints and the screen's gradients.  Every sprite is made once.</summary>
    public static class SidArcadeArt
    {
        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        static Sprite Load(string path)
        {
            if (cache.TryGetValue(path, out var s) && s) return s;
            s = Resources.Load<Sprite>(path);
            if (!s)
            {
                var t = Resources.Load<Texture2D>(path);
                if (t) s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100);
            }
            if (!s) { Debug.LogWarning("Arcade art missing: " + path); s = Blank; }
            cache[path] = s;
            return s;
        }

        public static Sprite Scene(string name) => Load("ArcadeGames/Scenes/" + name);
        public static Sprite Notion(string name) => Load("ArcadeGames/Notions/" + name);
        public static Sprite Emoji(string name) => Load("ArcadeGames/Emoji/" + name);

        static Sprite blank;
        public static Sprite Blank
        {
            get
            {
                if (blank) return blank;
                var t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var px = new Color32[16]; for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
                t.SetPixels32(px); t.Apply();
                return blank = Sprite.Create(t, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100);
            }
        }

        // ------------------------------------------------------------------ icons (white, tinted by Image.color)
        static readonly Dictionary<string, (string d, bool fill, float w)[]> IconPaths = new Dictionary<string, (string, bool, float)[]>
        {
            { "star", new[] { ("M12 1.8l3.1 6.4 7 .9-5.1 4.9 1.3 6.9L12 17.6l-6.3 3.3 1.3-6.9L1.9 9.1l7-.9Z", true, 0f) } },
            { "check", new[] { ("M4.5 12.5l5 5L19.5 6.5", false, 3.4f) } },
            { "cross", new[] { ("M6 6L18 18M18 6L6 18", false, 3.2f) } },
            { "left", new[] { ("M19.5 12H5M11 5.5L4.5 12l6.5 6.5", false, 3f) } },
            { "right", new[] { ("M4.5 12H19M13 5.5l6.5 6.5-6.5 6.5", false, 3f) } },
            { "up", new[] { ("M12 19.5V5M5.5 11L12 4.5l6.5 6.5", false, 3f) } },
            { "down", new[] { ("M12 4.5V19M5.5 13l6.5 6.5 6.5-6.5", false, 3f) } },
            { "rotate", new[] { ("M19 10.5C18 6.9 15.3 4.5 12 4.5c-4.1 0-7.5 3.4-7.5 7.5s3.4 7.5 7.5 7.5c3.3 0 6-2.1 7-5", false, 2.8f), ("M19.5 3.5v7h-7", false, 2.8f) } },
            { "restart", new[] { ("M5 10.5C6 6.9 8.7 4.5 12 4.5c4.1 0 7.5 3.4 7.5 7.5s-3.4 7.5-7.5 7.5c-3.3 0-6-2.1-7-5", false, 2.8f), ("M4.5 3.5v7h7", false, 2.8f) } },
            { "flip", new[] { ("M4 8.5h15M15 4.5l4 4-4 4M20 15.5H5M9 11.5l-4 4 4 4", false, 2.6f) } },
            { "undo", new[] { ("M9 4.5L4 9.5l5 5M4.5 9.5H14c3.3 0 6 2.7 6 6v3", false, 2.8f) } },
            { "redo", new[] { ("M15 4.5l5 5-5 5M19.5 9.5H10c-3.3 0-6 2.7-6 6v3", false, 2.8f) } },
            { "pause", new[] { ("M6.5 4.5h4v15h-4zM13.5 4.5h4v15h-4z", true, 0f) } },
            { "play", new[] { ("M7.5 4.5v15L19.5 12Z", true, 0f) } },
            { "heart", new[] { ("M12 21S2.8 15.2 2.8 8.9C2.8 6 5 3.8 7.8 3.8c1.8 0 3.3 1 4.2 2.4.9-1.4 2.4-2.4 4.2-2.4 2.8 0 5 2.2 5 5.1C21.2 15.2 12 21 12 21Z", true, 0f) } },
            { "lock", new[] { ("M5 10.5h14v10H5Z", true, 0f), ("M8 10.5V7.5c0-2.2 1.8-4 4-4s4 1.8 4 4v3", false, 2.6f) } },
            { "eye", new[] { ("M2 12S5.8 5.5 12 5.5 22 12 22 12 18.2 18.5 12 18.5 2 12 2 12Z", false, 2.2f), ("M12 8.6c1.9 0 3.4 1.5 3.4 3.4s-1.5 3.4-3.4 3.4-3.4-1.5-3.4-3.4 1.5-3.4 3.4-3.4Z", true, 0f) } },
            { "shuffle", new[] { ("M3.5 7h3c4.5 0 6.5 10 11 10h3M17.5 14l3 3-3 3M3.5 17h3c1.6 0 2.8-1.3 3.8-3M13.7 10c1-1.7 2.2-3 3.8-3h3M17.5 4l3 3-3 3", false, 2.4f) } },
            { "home", new[] { ("M3.5 11.5L12 4l8.5 7.5M6 9.5V20h12V9.5", false, 2.6f) } },
            { "menu", new[] { ("M4.5 6.5h15M4.5 12h15M4.5 17.5h15", false, 2.8f) } },
            { "sparkle", new[] { ("M12 1.5l2.4 8.1 8.1 2.4-8.1 2.4L12 22.5l-2.4-8.1L1.5 12l8.1-2.4Z", true, 0f) } },
            { "plus", new[] { ("M12 4.5v15M4.5 12h15", false, 3.2f) } },
            { "minus", new[] { ("M4.5 12h15", false, 3.2f) } },
            { "backspace", new[] { ("M8.5 5h11.5v14H8.5L3 12Z", false, 2.2f), ("M11 9l5 6M16 9l-5 6", false, 2.2f) } },
            { "circle", new[] { ("M12 3c5 0 9 4 9 9s-4 9-9 9-9-4-9-9 4-9 9-9Z", true, 0f) } },
            { "ring", new[] { ("M12 3.5c4.7 0 8.5 3.8 8.5 8.5s-3.8 8.5-8.5 8.5-8.5-3.8-8.5-8.5 3.8-8.5 8.5-8.5Z", false, 2.4f) } },
            { "question", new[] { ("M8.5 9c0-2 1.6-3.5 3.6-3.5s3.5 1.4 3.5 3.2c0 2.6-3.6 2.8-3.6 5.3", false, 2.8f), ("M12 17.2c.9 0 1.5.6 1.5 1.5s-.6 1.5-1.5 1.5-1.5-.6-1.5-1.5.6-1.5 1.5-1.5Z", true, 0f) } },
            { "coin", new[] { ("M12 2.5c5.2 0 9.5 4.3 9.5 9.5s-4.3 9.5-9.5 9.5S2.5 17.2 2.5 12 6.8 2.5 12 2.5Z", false, 2.2f), ("M12 7v10M9.5 9.5h4c1.1 0 2 .9 2 2s-.9 2-2 2h-4", false, 2f) } },
        };

        public static Sprite Icon(string name)
        {
            string key = "icon:" + name;
            if (cache.TryGetValue(key, out var s) && s) return s;
            var v = new SidVector(96, 96, 24, 24);
            if (IconPaths.TryGetValue(name, out var parts))
                foreach (var (d, fill, w) in parts) { if (fill) v.Fill(d, Color.white); else v.Stroke(d, Color.white, w); }
            return cache[key] = v.ToSprite("Icon " + name);
        }

        // ------------------------------------------------------------------ drawn sewing things
        static string Key(string kind, Color c) => kind + ":" + ColorUtility.ToHtmlStringRGBA(c);

        /// <summary>A sewing button: rim, dished face and four holes.</summary>
        public static Sprite SewingButton(Color c)
        {
            string key = Key("button", c);
            if (cache.TryGetValue(key, out var s) && s) return s;
            var v = new SidVector(128, 128, 48, 48);
            var dark = Color.Lerp(c, Color.black, 0.32f); var light = Color.Lerp(c, Color.white, 0.35f);
            v.Circle(24, 25.5f, 20, new Color(0, 0, 0, 0.18f));
            v.Circle(24, 24, 20, c, dark, 2.2f);
            v.Circle(24, 24, 14, Color.Lerp(c, Color.black, 0.08f), light, 1.4f);
            foreach (var (x, y) in new[] { (19.5f, 19.5f), (28.5f, 19.5f), (19.5f, 28.5f), (28.5f, 28.5f) }) v.Circle(x, y, 2.5f, dark);
            v.Stroke("M14 13Q19 9 26 9.5", new Color(1, 1, 1, 0.45f), 2.2f);
            return cache[key] = v.ToSprite("Button");
        }

        /// <summary>A wooden spool wound with thread of colour <paramref name="c"/>.</summary>
        public static Sprite Spool(Color c)
        {
            string key = Key("spool", c);
            if (cache.TryGetValue(key, out var s) && s) return s;
            var v = new SidVector(128, 128, 48, 48);
            var wood = SidUI.Hex("#C99A62"); var woodDark = SidUI.Hex("#9A6E40");
            var dark = Color.Lerp(c, Color.black, 0.3f);
            v.Rect(13, 9, 22, 30, c);
            for (int k = 0; k < 7; k++) v.Stroke(System.FormattableString.Invariant($"M13 {12 + k * 4}L35 {13.5f + k * 4}"), dark, 0.9f);
            v.Stroke("M17 11V37", new Color(1, 1, 1, 0.35f), 2.2f);
            v.Fill("M9 5H39Q41 5 41 7V9H7V7Q7 5 9 5Z", wood); v.Stroke("M7 9H41", woodDark, 1.2f);
            v.Fill("M7 39H41V41Q41 43 39 43H9Q7 43 7 41Z", wood); v.Stroke("M7 39H41", woodDark, 1.2f);
            v.Stroke("M35 30Q42 34 39 40", c, 1.6f);
            return cache[key] = v.ToSprite("Spool");
        }

        /// <summary>A dimpled metal thimble.</summary>
        public static Sprite Thimble(Color c)
        {
            string key = Key("thimble", c);
            if (cache.TryGetValue(key, out var s) && s) return s;
            var v = new SidVector(128, 128, 48, 48);
            var dark = Color.Lerp(c, Color.black, 0.35f);
            v.Fill("M13 38L15 15Q16 7 24 7Q32 7 33 15L35 38Z", c);
            v.Stroke("M13 38L15 15Q16 7 24 7Q32 7 33 15L35 38", dark, 1.4f);
            v.Fill("M11 37H37V42H11Z", Color.Lerp(c, Color.white, 0.15f)); v.Stroke("M11 37H37V42H11Z", dark, 1.2f);
            for (int row = 0; row < 5; row++)
                for (int k = 0; k < 4 + (row > 1 ? 1 : 0); k++)
                {
                    float y = 13 + row * 5, half = 5.5f + row * 1.4f, n = 3 + (row > 1 ? 1 : 0);
                    v.Circle(24 - half + k * (2 * half / n), y, 0.9f, dark);
                }
            v.Stroke("M18 14Q19 10 23 9.5", new Color(1, 1, 1, 0.6f), 1.6f);
            return cache[key] = v.ToSprite("Thimble");
        }

        /// <summary>A folded fabric bundle tied with string (the parcel a wrapped notion hides in).</summary>
        public static Sprite Parcel()
        {
            if (cache.TryGetValue("parcel", out var s) && s) return s;
            var v = new SidVector(128, 128, 48, 48);
            var paper = SidUI.Hex("#D9B98A"); var dark = SidUI.Hex("#A27D4F");
            v.Fill("M8 14H40V38H8Z", paper); v.Stroke("M8 14H40V38H8Z", dark, 1.4f);
            v.Stroke("M24 14V38M8 26H40", SidUI.Hex("#B5534F"), 2.4f);
            v.Stroke("M24 26Q18 18 15 22Q15 26 24 26Q30 18 33 22Q33 26 24 26", SidUI.Hex("#B5534F"), 2f);
            return cache["parcel"] = v.ToSprite("Parcel");
        }

        // ------------------------------------------------------------------ fabric prints (tileable)
        /// <summary>A tileable 64 px fabric print.  pattern: solid, dots, stripe, check, plaid, floral, sprig, waves, weave.</summary>
        public static Texture2D Fabric(string id, Color baseC, string pattern, Color ink, Color ink2)
        {
            string key = "fabric:" + id;
            if (texCache.TryGetValue(key, out var hit) && hit) return hit;
            const int S = 64;
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    Color c = baseC;
                    float u = x + 0.5f, v = y + 0.5f;
                    void Over(Color o, float a) { if (a > 0) c = Color.Lerp(c, new Color(o.r, o.g, o.b, 1), Mathf.Clamp01(a) * o.a); }
                    float Dot(float cx, float cy, float rad) { float dx = Wrap(u - cx), dy = Wrap(v - cy); return Mathf.Clamp01(rad - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f); }
                    switch (pattern)
                    {
                        case "dots":
                            Over(ink, Dot(16, 16, 4.6f)); Over(ink, Dot(48, 48, 4.6f));
                            Over(ink2, Dot(48, 16, 2.6f)); Over(ink2, Dot(16, 48, 2.6f));
                            break;
                        case "stripe":
                            Over(ink, (x % 16) < 6 ? 1 : 0);
                            Over(ink2, (x % 16) == 9 ? 1 : 0);
                            break;
                        case "check":
                            { bool a = (x % 16) < 8, b = (y % 16) < 8; Over(ink, (a ? 0.5f : 0) + (b ? 0.5f : 0)); }
                            break;
                        case "plaid":
                            Over(ink, (x % 21) < 4 || (y % 21) < 4 ? 1 : 0);
                            Over(ink2, (x % 7) == 0 || (y % 7) == 0 ? 1 : 0);
                            Over(new Color(0, 0, 0, 0.1f), (x % 42) < 21 ? 1 : 0);
                            break;
                        case "floral":
                            foreach (var (cx, cy) in new[] { (18f, 18f), (48f, 46f) })
                            {
                                for (int k = 0; k < 5; k++) { float ang = k * Mathf.PI * 2 / 5; Over(ink, Dot(cx + Mathf.Cos(ang) * 4.2f, cy + Mathf.Sin(ang) * 4.2f, 3.1f)); }
                                Over(ink2, Dot(cx, cy, 2.2f));
                            }
                            Over(new Color(0.42f, 0.55f, 0.38f, 0.7f), Dot(31, 30, 2.2f)); Over(new Color(0.42f, 0.55f, 0.38f, 0.7f), Dot(4, 40, 2f));
                            break;
                        case "sprig":
                            for (int k = 0; k < 2; k++) { float cx = k == 0 ? 18 : 46, cy = k == 0 ? 20 : 48; Over(ink, Ell(Wrap(u - cx), Wrap(v - cy), 2.2f, 5f)); Over(ink2, Ell(Wrap(u - cx - 9), Wrap(v - cy + 4), 4.5f, 2f)); }
                            break;
                        case "waves":
                            { float d = Mathf.Repeat(Mathf.Sqrt(Wrap(u) * Wrap(u) + Wrap(v - 64) * Wrap(v - 64)), 16); Over(ink, d > 11 && d < 14 ? 1 : 0); }
                            { float d = Mathf.Repeat(Mathf.Sqrt(Wrap(u - 32) * Wrap(u - 32) + Wrap(v - 32) * Wrap(v - 32)), 16); Over(ink, d > 11 && d < 14 ? 0.6f : 0); }
                            break;
                        case "weave":
                            { bool a = ((x / 8) + (y / 8)) % 2 == 0; Over(ink, a && ((x + y) % 4 < 2) ? 1 : 0); }
                            break;
                        default: // solid: a fine woven grain
                            Over(ink, (x % 4 == 0 ? 0.6f : 0) + (y % 5 == 0 ? 0.4f : 0));
                            break;
                    }
                    px[y * S + x] = c;
                }
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "Fabric " + id };
            t.SetPixels(px); t.Apply(true);
            texCache[key] = t;
            return t;
        }
        static float Wrap(float d) { d %= 64; if (d > 32) d -= 64; if (d < -32) d += 64; return d; }
        static float Ell(float dx, float dy, float rx, float ry) => Mathf.Clamp01((1 - Mathf.Sqrt(dx * dx / (rx * rx) + dy * dy / (ry * ry))) * Mathf.Min(rx, ry) + 0.5f);

        static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();
        public static Sprite FabricSprite(string id, Color baseC, string pattern, Color ink, Color ink2)
        {
            string key = "fabricSprite:" + id;
            if (cache.TryGetValue(key, out var s) && s) return s;
            var t = Fabric(id, baseC, pattern, ink, ink2);
            return cache[key] = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
        }

        // ------------------------------------------------------------------ screen chrome
        public static Sprite Gradient(Color top, Color bottom, string key)
        {
            key = "grad:" + key;
            if (cache.TryGetValue(key, out var s) && s) return s;
            var t = new Texture2D(2, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[256];
            for (int y = 0; y < 128; y++) { var c = Color.Lerp(bottom, top, y / 127f); px[y * 2] = c; px[y * 2 + 1] = c; }
            t.SetPixels(px); t.Apply();
            return cache[key] = Sprite.Create(t, new Rect(0, 0, 2, 128), new Vector2(0.5f, 0.5f), 100);
        }

        /// <summary>CRT scanlines: one soft dark row in four, tiled across the screen.</summary>
        public static Sprite Scanlines()
        {
            if (cache.TryGetValue("scan", out var s) && s) return s;
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            var px = new Color32[16];
            for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color32(0, 0, 0, (byte)(y == 0 ? 70 : y == 1 ? 18 : 0));
            t.SetPixels32(px); t.Apply();
            return cache["scan"] = Sprite.Create(t, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
        }

        /// <summary>Dark edges, clear middle (the curve of the glass).</summary>
        public static Sprite Vignette()
        {
            if (cache.TryGetValue("vig", out var s) && s) return s;
            const int S = 128;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2 - 1, v = (y + 0.5f) / S * 2 - 1;
                    float d = Mathf.Pow(Mathf.Pow(Mathf.Abs(u), 4) + Mathf.Pow(Mathf.Abs(v), 4), 0.25f);
                    float a = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.62f, 1.02f, d));
                    px[y * S + x] = new Color32(0, 0, 0, (byte)(a * 200));
                }
            t.SetPixels32(px); t.Apply();
            return cache["vig"] = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100);
        }

        /// <summary>A soft white blob, for neon glows and highlights.</summary>
        public static Sprite Glow()
        {
            if (cache.TryGetValue("glow", out var s) && s) return s;
            const int S = 128;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2 - 1, v = (y + 0.5f) / S * 2 - 1;
                    float a = Mathf.Clamp01(1 - Mathf.Sqrt(u * u + v * v)); a = a * a;
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return cache["glow"] = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100);
        }

        /// <summary>A rounded rectangle outline (sliced), for neon borders and selection rings.</summary>
        public static Sprite Outline(int radius = 28, int thickness = 6)
        {
            string key = "outline:" + radius + ":" + thickness;
            if (cache.TryGetValue(key, out var s) && s) return s;
            int S = radius * 2 + 8;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, S - radius), cy = Mathf.Clamp(y + 0.5f, radius, S - radius);
                    float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                    float outer = Mathf.Clamp01(radius - d + 0.5f), inner = Mathf.Clamp01(d - (radius - thickness) + 0.5f);
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(outer * inner * 255));
                }
            t.SetPixels32(px); t.Apply();
            int b = radius + 2;
            return cache[key] = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        /// <summary>A dashed rounded square outline (empty slots, missing pattern pieces).</summary>
        public static Sprite DashedBox()
        {
            if (cache.TryGetValue("dashbox", out var s) && s) return s;
            var v = new SidVector(128, 128, 100, 100);
            v.Stroke("M14 4H86Q96 4 96 14V86Q96 96 86 96H14Q4 96 4 86V14Q4 4 14 4Z", Color.white, 3.2f, new[] { 7f, 6f });
            return cache["dashbox"] = v.ToSprite("Dashed box");
        }
    }
}
