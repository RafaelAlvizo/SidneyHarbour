using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Mystery Club's pictures.  The approved concept deck's own art (Maria, the three investigators), the
    /// scene backdrops (taken in the town itself) and the renders of the modelled props (the compass, the crates) are PNGs
    /// in Resources/MysteryClub/Art (Tools/art_scripts/art/make_mystery_art.py, make_mystery_club.py); the small marks
    /// (bird stamps, the wave mark, engravings, torn label pieces, paper scraps, cork, wood) are drawn in code with
    /// SidVector.  Everything goes through <see cref="Art"/>: a PNG of the right name replaces a drawn picture, and a
    /// missing PNG falls back to a drawn one, so the game never shows a hole.</summary>
    public static class SidMysteryArt
    {
        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { cache.Clear(); supplied.Clear(); maria = null; mariaTried = false; looks.Clear(); faces.Clear(); }

        public static readonly Color Brass = SidUI.Hex("#C9973A"), BrassDark = SidUI.Hex("#8E6420"), BrassLight = SidUI.Hex("#F0CF7A"),
            Navy = SidUI.Hex("#2F4A6B"), Paper = SidUI.Hex("#FBF3E2"), PaperDark = SidUI.Hex("#E9D9BC"), Kraft = SidUI.Hex("#C99D68"), KraftDark = SidUI.Hex("#9B7444"),
            CorkTone = SidUI.Hex("#C89B6A"), Wood = SidUI.Hex("#8A5E3B"), WoodLight = SidUI.Hex("#B68457"), Stamp = SidUI.Hex("#3E6FA8"), Red = SidUI.Hex("#C8544B");

        /// <summary>Supplied art when there is some (Resources/MysteryClub/Art/name.png), else the drawn placeholder.</summary>
        public static Sprite Art(string name, System.Func<Sprite> drawn = null)
        {
            if (!supplied.TryGetValue(name, out var s))
            {
                s = Resources.Load<Sprite>("MysteryClub/Art/" + name);
                if (!s)
                {
                    var t = Resources.Load<Texture2D>("MysteryClub/Art/" + name);
                    if (t) s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100);
                }
                supplied[name] = s;
            }
            return s ? s : drawn?.Invoke();           // the drawn pictures cache themselves (per colour)
        }
        static readonly Dictionary<string, Sprite> supplied = new Dictionary<string, Sprite>();

        static Sprite Make(string key, int px, float view, System.Action<SidVector> draw) => Make(key, px, px, view, view, draw);
        static Sprite Make(string key, int w, int h, float vw, float vh, System.Action<SidVector> draw)
        {
            if (cache.TryGetValue(key, out var s) && s) return s;
            var v = new SidVector(w, h, vw, vh);
            draw(v);
            return cache[key] = v.ToSprite("Mystery " + key);
        }

        // ------------------------------------------------------------------------------------------------ birds
        /// <summary>A bird stamp: heron, gull or cormorant (anything else: a plain dot).</summary>
        public static Sprite Bird(string bird, Color? ink = null)
        {
            var c = ink ?? Navy;
            return Art("bird_" + bird, () => Make("bird:" + bird + ColorUtility.ToHtmlStringRGB(c), 192, 64, v =>
            {
                switch (bird)
                {
                    case "heron":
                        v.Fill("M22 31C27 23 41 23 47 29C51 33 50 37 44 39C36 42 27 41 22 37Z", c);
                        v.Fill("M45 30L58 33L45 37Z", c);
                        v.Stroke("M25 31C18 27 16 19 22 15C26 12 26 9 22 8", c, 4.2f);
                        v.Circle(22, 8, 3.4f, c);
                        v.Fill("M20 6.4L5 9.6L20 10Z", c);
                        v.Stroke("M33 40L31 58M38 40L40 58", c, 2.2f);
                        v.Stroke("M26 58H36M36 58H45", c, 1.8f);
                        break;
                    case "gull":
                        v.Stroke("M5 30C13 19 23 19 32 30C41 19 51 19 59 30", c, 5.5f);
                        v.Fill("M26 29C29 26 35 26 38 29C38 34 34 36 32 36C30 36 26 34 26 29Z", c);
                        v.Fill("M30 35L32 41L34 35Z", c);
                        break;
                    case "cormorant":
                        v.Fill("M28 21C36 20 39 34 37 46C35 54 26 54 25 46C24 36 22 24 28 21Z", c);
                        v.Circle(30.5f, 14.5f, 4.6f, c);
                        v.Fill("M33 12.5L46 15L44 18L33 17Z", c);
                        v.Stroke("M27 29L10 20M36 29L53 20", c, 4.5f);
                        v.Stroke("M16 58H46", c, 3f);
                        break;
                    default:
                        v.Circle(32, 32, 14, c);
                        break;
                }
            }));
        }
        public static string BirdName(string bird) => string.IsNullOrEmpty(bird) ? "" : bird.ToUpperInvariant();

        // ------------------------------------------------------------------------------------------------ marks
        public static Sprite WaveMark(Color? ink = null)
        {
            var c = ink ?? Stamp;
            return Make("wave" + ColorUtility.ToHtmlStringRGB(c), 160, 64, v =>
            {
                v.Circle(32, 32, 27, null, c, 3f);
                v.Stroke("M12 30C16 24 20 24 24 30C28 36 32 36 36 30C40 24 44 24 48 30C50 33 52 34 53 34", c, 3.6f);
                v.Stroke("M14 40C18 35 21 35 25 40C29 45 33 45 37 40C41 35 45 35 50 40", c, 2.2f);
            });
        }

        public static Sprite Engraving(string kind, Color c)
        {
            return Make("engr:" + kind + ColorUtility.ToHtmlStringRGB(c), 160, 64, v =>
            {
                switch (kind)
                {
                    case "wave":
                        v.Stroke("M10 30C15 22 20 22 25 30C30 38 35 38 40 30C45 22 50 22 55 30", c, 4f);
                        v.Stroke("M14 41C18 36 22 36 26 41C30 46 34 46 38 41C42 36 46 36 50 41", c, 2.4f);
                        break;
                    case "anchor":
                        v.Circle(32, 13, 4.5f, null, c, 3f);
                        v.Stroke("M32 18V52M22 26H42M14 40C16 50 24 53 32 53C40 53 48 50 50 40", c, 3.6f);
                        v.Fill("M10 42L14 36L18 42Z", c); v.Fill("M46 42L50 36L54 42Z", c);
                        break;
                    case "star":
                        v.Fill("M32 6L38.5 23.5L57 24L42.5 35.5L47.5 54L32 43.5L16.5 54L21.5 35.5L7 24L25.5 23.5Z", c);
                        break;
                    case "rose":
                        v.Circle(32, 32, 22, null, c, 2.6f);
                        v.Stroke("M32 10V54M10 32H54M16.5 16.5L47.5 47.5M47.5 16.5L16.5 47.5", c, 2.2f);
                        v.Fill("M32 4L36 28L32 32L28 28Z", c);
                        break;
                    default:
                        v.Circle(32, 32, 10, c);
                        break;
                }
            });
        }

        // ------------------------------------------------------------------------------------------------ the compass
        /// <summary>The brass pocket compass: <paramref name="open"/> shows its face (needle), closed shows the lid with
        /// the engraved wave.</summary>
        public static Sprite Compass(bool open)
        {
            return Art(open ? "compass_open" : "compass", () => Make(open ? "compass:open" : "compass:lid", 320, 100, v =>
            {
                v.Circle(50, 11, 7, null, BrassDark, 4f);                     // the bow
                v.Rect(46, 15, 8, 8, Brass, BrassDark, 1.5f);                  // the crown
                v.Circle(50, 56, 38, BrassDark);
                v.Circle(50, 55, 36, Brass);
                v.Circle(50, 55, 30, null, BrassLight, 2.2f);
                if (open)
                {
                    v.Circle(50, 55, 27, SidUI.Hex("#FFF8EA"));
                    for (int i = 0; i < 16; i++)
                    {
                        float a = i * Mathf.PI / 8, r0 = i % 4 == 0 ? 20 : 23, r1 = 26;
                        v.Stroke("M" + F(50 + Mathf.Sin(a) * r0) + " " + F(55 - Mathf.Cos(a) * r0) + "L" + F(50 + Mathf.Sin(a) * r1) + " " + F(55 - Mathf.Cos(a) * r1), Navy, i % 4 == 0 ? 1.8f : 1f);
                    }
                    v.Fill("M50 33L54 55L50 58L46 55Z", Red);
                    v.Fill("M50 77L54 55L50 52L46 55Z", Navy);
                    v.Circle(50, 55, 2.6f, BrassDark);
                }
                else
                {
                    v.Circle(50, 55, 27, null, BrassDark, 1.2f);
                    v.Stroke("M30 52C34 45 38 45 42 52C46 59 50 59 54 52C58 45 62 45 67 52", BrassDark, 3.6f);
                    v.Stroke("M33 62C36 58 39 58 42 62C45 66 48 66 51 62C54 58 57 58 60 62C62 64 64 65 66 65", BrassDark, 2.2f);
                    v.Circle(39, 40, 5, new Color(1, 1, 1, 0.35f));
                }
            }));
        }

        /// <summary>The lid with three engravings in a row (the close-up puzzle) is laid out in UI; this is a plain lid.</summary>
        public static Sprite Lid() => Make("compass:plainlid", 320, 100, v =>
        {
            v.Circle(50, 50, 46, BrassDark);
            v.Circle(50, 49, 44, Brass);
            v.Circle(50, 49, 38, null, BrassLight, 2.4f);
            v.Circle(36, 30, 7, new Color(1, 1, 1, 0.3f));
        });

        static string F(float x) => x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------------------------------------ paper
        /// <summary>One half of a torn packing label (<paramref name="left"/> or right), the tear down the middle.</summary>
        public static Sprite LabelHalf(bool left)
        {
            return Make(left ? "label:L" : "label:R", 240, 220, 120, 110, v =>
            {
                string tear = "L64 8L57 18L64 28L56 38L63 48L57 58L65 68L56 78L63 88L57 98L62 110";
                if (left) v.Fill("M0 0H62" + tear + "H0Z", Paper);
                else v.Fill("M120 0H62" + tear + "H120Z", Paper);
                if (left) v.Stroke("M0 0H62" + tear + "H0Z", PaperDark, 1.4f); else v.Stroke("M120 0H62" + tear + "H120Z", PaperDark, 1.4f);
                v.Rect(left ? 0 : 66, 0, left ? 60 : 54, 10, Stamp);
            });
        }

        /// <summary>A paper scrap from the recycling basket (kind 0-5): receipts, a coffee-ringed note, a flyer corner...</summary>
        public static Sprite Scrap(int kind)
        {
            return Make("scrap:" + kind, 200, 160, 100, 80, v =>
            {
                switch (kind % 6)
                {
                    case 0: v.Fill("M4 6L92 2L96 70L8 76Z", SidUI.Hex("#FFFDF6")); for (int i = 0; i < 5; i++) v.Stroke("M14 " + (16 + i * 11) + "H" + (70 + (i * 13) % 18), SidUI.Hex("#B9AFA2"), 2f); break;
                    case 1: v.Fill("M2 10L90 4L98 66L10 78Z", SidUI.Hex("#F3E7D3")); v.Circle(60, 40, 18, null, SidUI.Hex("#B58A5C"), 4f); break;
                    case 2: v.Fill("M6 2L94 8L88 74L4 70Z", SidUI.Hex("#E8F1F7")); v.Fill("M20 20L80 20L50 60Z", SidUI.Hex("#F2B33D")); break;
                    case 3: v.Fill("M4 4L96 4L92 76L8 72Z", SidUI.Hex("#FFF4F1")); v.Stroke("M10 20H90M10 40H90M10 60H90", SidUI.Hex("#E9A6A0"), 3f); break;
                    case 4: v.Fill("M2 4L98 10L94 74L6 76Z", Kraft); v.Fill("M30 20H70V56H30Z", SidUI.Hex("#E9D9BC")); break;
                    default: v.Fill("M8 2L92 6L96 76L2 70Z", SidUI.Hex("#FDF9EE")); v.Fill("M18 14L42 14L42 38L18 38Z", SidUI.Hex("#9BC7A9")); v.Stroke("M50 20H86M50 32H80M18 52H86M18 62H70", SidUI.Hex("#B9AFA2"), 2f); break;
                }
            });
        }

        /// <summary>A tileable corkboard.</summary>
        public static Sprite Cork() => Make("cork", 128, 128, 64, 64, v =>
        {
            v.Rect(0, 0, 64, 64, CorkTone);
            var rnd = new System.Random(7);
            for (int i = 0; i < 70; i++) v.Circle((float)rnd.NextDouble() * 64, (float)rnd.NextDouble() * 64, 0.6f + (float)rnd.NextDouble() * 1.3f, i % 3 == 0 ? SidUI.Hex("#A87B4E") : SidUI.Hex("#DDB487"));
        });

        /// <summary>The library behind Maria in the briefing: shelves of books, a window to the harbour, a lamp.</summary>
        public static Sprite LibraryScene() => Art("library_scene", () => Make("libscene", 1024, 512, 512, 256, v =>
        {
            v.Rect(0, 0, 512, 256, SidUI.Hex("#F6E7CF"));
            v.Rect(0, 200, 512, 56, SidUI.Hex("#C99D68"));
            for (int i = 0; i < 26; i++) v.Rect(i * 20, 200, 10, 56, SidUI.Hex("#BE9160"));
            // the window to the sea and the lighthouse
            v.Rect(200, 28, 112, 120, SidUI.Hex("#FFFFFF"));
            v.Rect(206, 34, 100, 108, SidUI.Hex("#BFE6F5"));
            v.Rect(206, 108, 100, 34, SidUI.Hex("#6FB6D2"));
            v.Fill("M268 108L272 72L278 72L282 108Z", SidUI.Hex("#FFFFFF"));
            v.Rect(270, 66, 10, 8, SidUI.Hex("#E2655A"));
            v.Stroke("M256 34V142M206 88H306", SidUI.Hex("#FFFFFF"), 4f);
            // bookshelves either side
            var spines = new[] { "#4F8FA0", "#C8544B", "#F2B33D", "#6E9E62", "#B59BE8", "#E9788F", "#2F4A6B", "#D98E4C" };
            foreach (var x0 in new[] { 16f, 340f })
            {
                v.Rect(x0, 20, 156, 180, SidUI.Hex("#8A5E3B"));
                for (int row = 0; row < 4; row++)
                {
                    float y = 30 + row * 43; v.Rect(x0 + 8, y, 140, 36, SidUI.Hex("#5E3E26"));
                    float x = x0 + 10; int k = row * 5 + (int)x0;
                    while (x < x0 + 142)
                    {
                        float w = 6 + (k * 7) % 7, hgt = 26 + (k * 5) % 9;
                        v.Rect(x, y + 36 - hgt, w, hgt, SidUI.Hex(spines[k % spines.Length]));
                        x += w + 1.5f; k++;
                    }
                }
            }
            // a hanging lamp and a plant
            v.Stroke("M256 0V14", SidUI.Hex("#8E6420"), 2f);
            v.Fill("M240 14H272L266 24H246Z", SidUI.Hex("#F2B33D"));
            v.Fill("M182 200C180 180 190 170 196 176C200 160 212 164 210 180C220 176 226 190 214 200Z", SidUI.Hex("#6E9E62"));
            v.Rect(186, 192, 24, 14, SidUI.Hex("#C8544B"));
        }));

        /// <summary>A soft sketch of the town for the briefing's map: Beacon Avenue, the plaza, the wharf.</summary>
        public static Sprite TownMap() => Art("town_map", () => Make("townmap", 1024, 512, 512, 256, v =>
        {
            v.Rect(0, 0, 512, 256, SidUI.Hex("#DDEFD5"));
            v.Fill("M380 0H512V256H330C350 200 360 150 352 110C346 70 360 30 380 0Z", SidUI.Hex("#9FD3E6"));       // the harbour
            v.Stroke("M352 110C346 70 360 30 380 0", SidUI.Hex("#E9D9BC"), 6f);
            v.Stroke("M0 120H372", SidUI.Hex("#FFFFFF"), 16f);                                                   // Beacon Avenue
            v.Stroke("M0 120H372", SidUI.Hex("#E7DCCB"), 12f);
            v.Circle(300, 120, 20, SidUI.Hex("#E7DCCB"));                                                       // the plaza
            v.Stroke("M372 120H430", SidUI.Hex("#B68457"), 12f);                                                // the wharf
            v.Rect(424, 106, 40, 28, SidUI.Hex("#B68457"));
            for (int i = 0; i < 9; i++) { v.Rect(20 + i * 34, 84, 26, 22, SidUI.Hex(i % 2 == 0 ? "#F6E3E1" : "#FBF0D9")); v.Rect(20 + i * 34, 134, 26, 22, SidUI.Hex(i % 2 == 0 ? "#FBF0D9" : "#EAF2DA")); }
            for (int i = 0; i < 12; i++) v.Circle(40 + i * 26, 40 + (i % 3) * 12, 9, SidUI.Hex("#9CC98A"));
            for (int i = 0; i < 10; i++) v.Circle(30 + i * 30, 210 - (i % 2) * 10, 10, SidUI.Hex("#9CC98A"));
        }));

        /// <summary>Planks of a table top (tiled): the packing table, the dispatch stand.</summary>
        public static Sprite Planks() => Make("wood", 256, 256, 128, 128, v =>
        {
            v.Rect(0, 0, 128, 128, SidUI.Hex("#C39262"));
            var rnd = new System.Random(11);
            for (int i = 0; i < 4; i++)
            {
                float y = i * 32;
                v.Rect(0, y, 128, 30.5f, SidUI.Hex(i % 2 == 0 ? "#C99A69" : "#BF8D5D"));
                v.Rect(0, y + 30.5f, 128, 1.5f, SidUI.Hex("#9E7045"));
                for (int k = 0; k < 3; k++) { float x = (float)rnd.NextDouble() * 90, w = 20 + (float)rnd.NextDouble() * 30; v.Rect(x, y + 6 + k * 8, w, 1.2f, SidUI.Hex("#B4835A")); }
                v.Rect((i * 47) % 128, y, 1.5f, 30.5f, SidUI.Hex("#A67850"));
            }
        });

        /// <summary>The scene behind a club screen: library, market, plaza or wharf (pictures taken in the town; a soft
        /// drawn stand-in when one is missing).</summary>
        public static Sprite Backdrop(string kind)
        {
            switch (kind)
            {
                case "library": return LibraryScene();
                case "market": return Art("market_scene", () => Sky("market", "#F9E4C4", "#F3C98F"));
                case "plaza": return Art("plaza_scene", () => Sky("plaza", "#CFE9F5", "#F5E2BF"));
                case "wharf": return Art("wharf_scene", () => Sky("wharf", "#BFE3F2", "#7FBBD6"));
                default: return LibraryScene();
            }
        }
        static Sprite Sky(string key, string top, string bottom) => SidArcadeArt.Gradient(SidUI.Hex(top), SidUI.Hex(bottom), "mystery:" + key);

        /// <summary>The crate as the wharf's storeroom has it (a render of the modelled crate; else a drawn box).</summary>
        public static Sprite Crate(bool open) => Art(open ? "crate_open" : "crate", () => Make(open ? "crate:open" : "crate", 256, 100, v =>
        {
            v.Rect(8, 22, 84, 70, SidUI.Hex("#9C6B44"));
            foreach (var y in new[] { 24f, 52f, 80f }) v.Rect(8, y, 84, 9, SidUI.Hex("#6B4630"));
            foreach (var x in new[] { 8f, 84f }) v.Rect(x, 22, 8, 70, SidUI.Hex("#6B4630"));
            if (open) v.Fill("M10 22C22 8 40 16 50 12C62 6 78 14 90 22Z", SidUI.Hex("#E8C66A"));
            else v.Rect(4, 14, 92, 10, SidUI.Hex("#C08F5E"));
        }));

        /// <summary>The small wave-marked parcel (a render; else the arcade's drawn parcel).</summary>
        public static Sprite Parcel() => Art("parcel", () => SidArcadeArt.Parcel());

        // ------------------------------------------------------------------------------------------------ the players
        static readonly Dictionary<string, string> looks = new Dictionary<string, string>();     // member key → the look last seen on them
        static readonly Dictionary<string, Sprite> faces = new Dictionary<string, Sprite>();

        /// <summary>The look a member of a team wears: our own from the save, a teammate's from their player in town
        /// (remembered, so their picture stays while they are away).  Null when they were never seen.</summary>
        public static string LookOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string look = null;
            if (key == SidMystery.MyKey) look = SidSave.State != null ? SidLooks.ModelId(SidSave.State.look) : SidLooks.DefaultModel;
            else { var p = SidMystery.PlayerOf(key); if (p) look = p.ModelId; }
            if (!string.IsNullOrEmpty(look)) looks[key] = look; else looks.TryGetValue(key, out look);
            return look;
        }

        /// <summary>A player's avatar illustration, framed on the face for a round picture: the passport portrait of the
        /// character they play (the profile screen's own illustration), else that character's tile picture cut to the
        /// head, else the portrait of a catalog look.  Null when there is no picture (a monogram shows).</summary>
        public static Sprite Face(string look)
        {
            if (string.IsNullOrEmpty(look)) return null;
            if (faces.TryGetValue(look, out var s)) return s;
            var c = SidAppearance.Pictured(look);
            if (c != null)
            {
                var tex = string.IsNullOrEmpty(c.passportPortrait) ? null : Resources.Load<Texture2D>(c.passportPortrait);
                // the illustrations are square busts: the top four fifths, a little in from the sides, centres the face
                if (tex) s = Sprite.Create(tex, new Rect(tex.width * 0.1f, tex.height * 0.2f, tex.width * 0.8f, tex.height * 0.8f), new Vector2(0.5f, 0.5f), 100);
                else
                {
                    // the tile pictures are the whole character standing: the head is in the top half
                    tex = string.IsNullOrEmpty(c.thumb) ? null : Resources.Load<Texture2D>(c.thumb);
                    if (tex) { float side = Mathf.Min(tex.width * 0.64f, tex.height * 0.5f); s = Sprite.Create(tex, new Rect((tex.width - side) / 2f, tex.height - side - tex.height * 0.01f, side, side), new Vector2(0.5f, 0.5f), 100); }
                }
                if (s) s.name = "Face " + c.id;
            }
            if (!s) s = SidUI.Portrait(look);
            faces[look] = s;
            return s;
        }

        /// <summary>The picture of a member of a team (null: a monogram of their name shows).</summary>
        public static Sprite FaceOf(MysMember m) => m == null ? null : Face(LookOf(m.key));

        /// <summary>The library's display case (a render of the modelled one), empty or with the compass home again.
        /// Null when the art is not there: the screens draw a simple case.</summary>
        public static Sprite DisplayCase(bool full) => Art(full ? "display_case_full" : "display_case");

        /// <summary>Maria from the deck's cover, cut out (null when the art is not there: her round portrait shows).</summary>
        public static Sprite MariaFull => Art("maria_full");

        // ------------------------------------------------------------------------------------------------ Maria
        public const string MariaModel = "bea";
        static Sprite maria; static bool mariaTried;

        /// <summary>Dress a body as Maria: Bea's model with brown curls (a placeholder until Maria's own model).</summary>
        public static void DressMaria(GameObject body)
        {
            if (!body) return;
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials; bool any = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i]; if (!m) continue;
                    string n = m.name.ToLowerInvariant();
                    Color? tint = n.Contains("hair") ? SidUI.Hex("#7A4A2B") : n.Contains("brow") ? SidUI.Hex("#5C3820") : (Color?)null;
                    if (!tint.HasValue) continue;
                    var copy = new Material(m) { name = m.name + " (Maria)" };
                    if (copy.HasProperty("_Color")) copy.SetColor("_Color", tint.Value);
                    if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", tint.Value);
                    mats[i] = copy; any = true;
                }
                if (any) r.sharedMaterials = mats;
            }
        }

        /// <summary>Maria's portrait: supplied art (Resources/MysteryClub/Art/maria.png), else rendered once from her
        /// model, else Bea's portrait.</summary>
        public static Sprite Maria
        {
            get
            {
                if (maria) return maria;
                var t = Resources.Load<Texture2D>("MysteryClub/Art/maria");
                if (t) return maria = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100);
                if (!mariaTried) { mariaTried = true; try { maria = RenderMaria(); } catch (System.Exception e) { Debug.LogWarning("mystery: Maria's portrait: " + e.Message); } }
                return maria ? maria : SidUI.Portrait(MariaModel);
            }
        }

        static Sprite RenderMaria()
        {
            const int Layer = 31, S = 384;
            var stage = new GameObject("Maria portrait stage"); stage.transform.position = new Vector3(0, -900, 0);
            var pl = SidPlayer.I;
            var ch = SidCharacterCatalog.Spawn(MariaModel, stage.transform, pl ? pl.PlayerController : null, out var why);
            if (!ch) { Object.Destroy(stage); Debug.LogWarning("mystery: no body for Maria's portrait: " + why); return null; }
            DressMaria(ch.gameObject);
            ch.gameObject.SetActive(true);
            foreach (var tr in ch.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = Layer;
            var an = ch.animator;
            if (an) { an.cullingMode = AnimatorCullingMode.AlwaysAnimate; for (int i = 0; i < 4; i++) an.Update(0.1f); }
            var head = an && an.isHuman ? an.GetBoneTransform(HumanBodyBones.Head) : null;
            var aim = head ? head.position + Vector3.down * 0.05f : stage.transform.position + Vector3.up * 1.0f;
            var camGo = new GameObject("Maria portrait camera"); camGo.transform.SetParent(stage.transform, false);
            var cam = camGo.AddComponent<Camera>(); cam.enabled = false; cam.cullingMask = 1 << Layer;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.fieldOfView = 24; cam.nearClipPlane = 0.05f; cam.farClipPlane = 20;
            camGo.transform.position = aim + stage.transform.forward * 1.55f + Vector3.up * 0.06f;
            camGo.transform.LookAt(aim);
            var lightGo = new GameObject("Maria portrait light"); lightGo.transform.SetParent(stage.transform, false); lightGo.transform.rotation = Quaternion.Euler(30, 160, 0);
            var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.cullingMask = 1 << Layer; light.intensity = 1.15f;
            var fillGo = new GameObject("Maria portrait fill"); fillGo.transform.SetParent(stage.transform, false); fillGo.transform.rotation = Quaternion.Euler(10, 220, 0);
            var fill = fillGo.AddComponent<Light>(); fill.type = LightType.Directional; fill.cullingMask = 1 << Layer; fill.intensity = 0.45f;
            var rt = RenderTexture.GetTemporary(S, S, 24, RenderTextureFormat.ARGB32);
            var active = RenderTexture.active;
            Texture2D tex;
            try
            {
                cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt;
                tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "Maria portrait" };
                tex.ReadPixels(new Rect(0, 0, S, S), 0, 0); tex.Apply();
            }
            finally
            {
                RenderTexture.active = active; cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
                stage.SetActive(false); Object.Destroy(stage);
            }
            return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100);
        }

        /// <summary>A townsperson's portrait for the people of the case (their catalog portrait, else a monogram).</summary>
        public static Sprite PortraitOf(string model) => string.IsNullOrEmpty(model) ? null : SidUI.Portrait(model);
    }
}
