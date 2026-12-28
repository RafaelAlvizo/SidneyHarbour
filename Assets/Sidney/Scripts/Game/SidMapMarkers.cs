using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>What both maps (the HUD minimap and the phone atlas) agree on: the world area the map picture
    /// covers, one look per kind of marker, where your home and the activities are, street names, compass
    /// words, and the destination you picked on the phone map.</summary>
    public static class SidMapMarkers
    {
        /// <summary>The world rectangle (x, z) that SidneyGameBuilder.RenderMap draws into Resources/sidney_map.png.
        /// (The layout file has no "map_bounds", so both maps used to fall back to these numbers by luck.)</summary>
        public static readonly Rect World = new Rect(-420, -300, 640, 560);
        public static Vector2 UV(Vector3 p) => new Vector2((p.x - World.xMin) / World.width, (p.z - World.yMin) / World.height);

        // ------------------------------------------------------------ categories
        public enum Cat { You, Home, Car, Taxi, Goal, Destination, Activity, Shop, Apartment, Lot, Landmark, Friend, Player }

        public static Color ColorOf(Cat c)
        {
            switch (c)
            {
                case Cat.You: return SidUI.Hex("#2F6FDB");
                case Cat.Home: return SidUI.Hex("#E8705F");
                case Cat.Car: return SidUI.Hex("#5E8A58");
                case Cat.Taxi: return SidUI.Hex("#F5C62E");
                case Cat.Goal: return SidUI.Heart;
                case Cat.Destination: return SidUI.Hex("#2E3A59");
                case Cat.Activity: return SidUI.Hex("#7B61D1");
                case Cat.Shop: return SidStore.ColorOf(SidStore.Kind.Shop);
                case Cat.Apartment: return SidStore.ColorOf(SidStore.Kind.Apartment);
                case Cat.Lot: return SidUI.Sage;
                case Cat.Landmark: return SidUI.Hex("#9A7B66");
                case Cat.Player: return SidUI.Sea;
                default: return SidUI.Hex("#D9B485");
            }
        }

        /// <summary>The phone map's layer switches (the legend rows).  Kept for the session.</summary>
        public static readonly Dictionary<Cat, bool> Shown = new Dictionary<Cat, bool>();
        public static bool IsShown(Cat c) => !Shown.TryGetValue(c, out var v) || v;
        public static bool StreetNames = true;

        // ------------------------------------------------------------ badges
        /// <summary>A round marker: white rim, category colour, white glyph.  Shops, apartments and your home use the
        /// same pin art as the floating markers over their doors in town.</summary>
        public static RectTransform Badge(Transform parent, Cat cat, string glyph, float size)
        {
            var marker = cat == Cat.Shop ? "Shop" : cat == Cat.Apartment ? "Apartment" : cat == Cat.Home ? "Home" : null;
            var art = marker != null ? Resources.Load<Sprite>("Fx/T_Marker_" + marker) : null;
            if (art) return (RectTransform)SidUI.Icon(parent, art, Color.white, size).transform;
            var rim = SidUI.Icon(parent, SidUI.Circle, Color.white, size); rim.name = "Marker " + cat;
            var sh = rim.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.28f); sh.effectDistance = new Vector2(0, -2);
            var fill = SidUI.Icon(rim.transform, SidUI.Circle, ColorOf(cat), size * 0.8f);
            ((RectTransform)fill.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * size * 0.8f);
            var g = Glyph(glyph);
            if (g)
            {
                var gi = SidUI.Icon(rim.transform, g, Color.white, size * 0.56f);
                ((RectTransform)gi.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * size * 0.56f);
            }
            return (RectTransform)rim.transform;
        }

        /// <summary>You: a blue arrow with a white rim on a soft view cone.  Returns the root; the arrow is
        /// child "Arrow" (turn it to your facing), the cone child "Cone" (turn it to the camera).</summary>
        public static RectTransform PlayerMarker(Transform parent, float size, bool cone)
        {
            var root = SidUI.New("You", parent); root.sizeDelta = Vector2.one * size;
            if (cone)
            {
                var c = SidUI.Icon(root, Glyph("cone"), new Color(ColorOf(Cat.You).r, ColorOf(Cat.You).g, ColorOf(Cat.You).b, 0.62f), size * 3.2f);
                c.name = "Cone"; ((RectTransform)c.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * size * 3.2f);
            }
            var arrow = SidUI.New("Arrow", root); arrow.At(new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * size);
            arrow.pivot = new Vector2(0.5f, 0.5f);
            var rim = SidUI.Icon(arrow, Glyph("arrow_rim"), Color.white, size); ((RectTransform)rim.transform).Fill();
            var sh = rim.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.35f); sh.effectDistance = new Vector2(0, -2);
            var fill = SidUI.Icon(arrow, Glyph("arrow"), ColorOf(Cat.You), size); ((RectTransform)fill.transform).Fill();
            return root;
        }

        /// <summary>Where something at <paramref name="pos"/> belongs on a map.  Rooms behind doors are staged far from the town they
        /// belong to (below it), so a player inside one is drawn at that room's street door; everything else is where it is.
        /// Both maps, solo and online, use this for every player, so nobody is ever drawn off the atlas.</summary>
        public static Vector3 PlaceOnMap(Vector3 pos, bool interior)
        {
            if (!interior) return pos;
            SidStore best = null; float bd = 30f * 30f;
            foreach (var st in SidStore.All)
            {
                if (!st || !st.room) continue;
                float d = (st.room.transform.position - pos).sqrMagnitude;
                if (d < bd) { bd = d; best = st; }
            }
            return best ? best.DoorPosition : pos;
        }

        /// <summary>You, for a map: the same rule as everyone else's marker (inside a shop, the shop's door).  Null before the player exists.</summary>
        public static Vector3? LocalMapPoint()
        {
            var p = SidPlayer.I; if (!p) return null;
            if (SidRoom.Current)
            {
                var st = SidStore.All.FirstOrDefault(x => x && x.room == SidRoom.Current);
                if (st) return st.DoorPosition;
            }
            return PlaceOnMap(p.transform.position, p.InInterior);
        }

        /// <summary>A small wedge that sits on the minimap rim and points at something out of view.</summary>
        public static Sprite Pointer => Glyph("pointer");

        // ------------------------------------------------------------ glyphs (drawn once, like SidUI's sprites)
        static readonly Dictionary<string, Sprite> glyphs = new Dictionary<string, Sprite>();
        public static Sprite Glyph(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (glyphs.TryGetValue(name, out var s)) return s;
            switch (name)
            {
                case "car": case "taxi": case "pin": s = Resources.Load<Sprite>("UI/icon_" + name); break;
                case "cone": s = DrawAlpha(128, Cone); break;
                default: var f = Shape(name); s = f != null ? Draw(96, f) : null; break;
            }
            glyphs[name] = s;
            return s;
        }

        static readonly Vector2[] ArrowPts = { new Vector2(0, 0.4f), new Vector2(0.3f, -0.34f), new Vector2(0, -0.17f), new Vector2(-0.3f, -0.34f) };
        static Func<Vector2, float> Shape(string name)
        {
            switch (name)
            {
                case "arrow": return p => Poly(p, ArrowPts);
                case "arrow_rim": return p => Poly(p, ArrowPts) - 0.075f;
                case "pointer": return p => Poly(p, new[] { new Vector2(0, 0.42f), new Vector2(0.3f, -0.1f), new Vector2(-0.3f, -0.1f) });
                case "house": return p => Mathf.Max(Mathf.Min(Poly(p, new[] { new Vector2(-0.38f, 0.02f), new Vector2(0, 0.38f), new Vector2(0.38f, 0.02f) }), Box(p, new Vector2(0, -0.16f), new Vector2(0.26f, 0.2f))),
                    -Box(p, new Vector2(0, -0.25f), new Vector2(0.07f, 0.11f)));
                case "flag": return p => Mathf.Min(Box(p, new Vector2(-0.2f, -0.02f), new Vector2(0.035f, 0.36f)), Poly(p, new[] { new Vector2(-0.19f, 0.34f), new Vector2(0.3f, 0.19f), new Vector2(-0.19f, 0.04f) }));
                case "star": return p => Poly(p, StarPts);
                case "fish": return p => Mathf.Max(Mathf.Min(Ellipse(p - new Vector2(0.06f, 0), new Vector2(0.27f, 0.16f)), Poly(p, new[] { new Vector2(-0.14f, 0), new Vector2(-0.38f, 0.17f), new Vector2(-0.38f, -0.17f) })),
                    -Circle(p, new Vector2(0.18f, 0.04f), 0.035f));
                case "cup": return p => Mathf.Min(Mathf.Min(Box(p, new Vector2(-0.06f, 0.02f), new Vector2(0.2f, 0.2f)) - 0.02f, Mathf.Abs(Circle(p, new Vector2(0.16f, 0.04f), 0.1f)) - 0.035f),
                    Box(p, new Vector2(-0.04f, -0.29f), new Vector2(0.31f, 0.03f)));
                case "flower": return p =>
                {
                    float d = 1;
                    for (int k = 0; k < 5; k++) { float a = k * Mathf.PI * 0.4f + Mathf.PI / 2; d = Mathf.Min(d, Circle(p, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.19f, 0.13f)); }
                    return Mathf.Min(Mathf.Max(d, -Circle(p, Vector2.zero, 0.09f)), Circle(p, Vector2.zero, 0.055f));
                };
                case "board": return p => Mathf.Min(Mathf.Min(Mathf.Abs(Box(p, new Vector2(0, 0.08f), new Vector2(0.3f, 0.22f))) - 0.035f,
                    Mathf.Min(Box(p, new Vector2(0, 0.14f), new Vector2(0.17f, 0.03f)), Box(p, new Vector2(-0.04f, 0.03f), new Vector2(0.13f, 0.03f)))),
                    Mathf.Min(Box(p, new Vector2(-0.2f, -0.25f), new Vector2(0.035f, 0.13f)), Box(p, new Vector2(0.2f, -0.25f), new Vector2(0.035f, 0.13f))));
                case "sprout": return p => Mathf.Min(Mathf.Min(Box(p, new Vector2(0, -0.14f), new Vector2(0.035f, 0.22f)),
                    Ellipse(Rot(p - new Vector2(-0.14f, 0.12f), 35), new Vector2(0.17f, 0.09f))), Ellipse(Rot(p - new Vector2(0.14f, 0.16f), -35), new Vector2(0.17f, 0.09f)));
                case "landmark": return p => Mathf.Min(Mathf.Max(Mathf.Min(Box(p, new Vector2(0, -0.05f), new Vector2(0.3f, 0.2f)) - 0.03f, Box(p, new Vector2(-0.12f, 0.19f), new Vector2(0.09f, 0.05f))),
                    -Circle(p, new Vector2(0, -0.05f), 0.13f)), Circle(p, new Vector2(0, -0.05f), 0.07f));     // a camera: postcard views
                case "person": return p => Mathf.Min(Circle(p, new Vector2(0, 0.17f), 0.13f), Mathf.Max(Circle(p, new Vector2(0, -0.32f), 0.3f), -0.36f - p.y));
                case "plot": return p => Mathf.Abs(Box(p, Vector2.zero, new Vector2(0.27f, 0.27f))) - 0.045f;
                case "joystick": return p => Mathf.Min(Mathf.Min(Box(p, new Vector2(0, -0.26f), new Vector2(0.3f, 0.07f)) - 0.03f,
                    Box(p, new Vector2(0, -0.05f), new Vector2(0.04f, 0.19f))), Circle(p, new Vector2(0, 0.19f), 0.14f));     // the arcade
                case "note": return p => Mathf.Min(Mathf.Min(Ellipse(Rot(p - new Vector2(-0.1f, -0.24f), 20), new Vector2(0.15f, 0.11f)),
                    Box(p, new Vector2(0.02f, 0.06f), new Vector2(0.035f, 0.3f))),
                    Poly(p, new[] { new Vector2(-0.015f, 0.36f), new Vector2(0.26f, 0.16f), new Vector2(0.24f, 0.06f), new Vector2(-0.015f, 0.22f) }));     // the Restaurant & Bar
            }
            return null;
        }
        static readonly Vector2[] StarPts = Enumerable.Range(0, 10).Select(i => { float a = Mathf.PI / 2 + i * Mathf.PI / 5, r = i % 2 == 0 ? 0.4f : 0.17f; return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r + new Vector2(0, -0.02f); }).ToArray();

        /// <summary>A soft 70° view wedge pointing up, fading with distance.</summary>
        static float Cone(Vector2 p)
        {
            float r = p.magnitude; if (r < 0.001f) return 0;
            float ang = Mathf.Abs(Mathf.Atan2(p.x, p.y)) * Mathf.Rad2Deg;
            return Mathf.Clamp01((35 - ang) / 4f) * Mathf.Clamp01((0.5f - r) / 0.5f) * Mathf.Clamp01(r / 0.06f);
        }

        static Sprite Draw(int size, Func<Vector2, float> sdf) => DrawAlpha(size, p => Mathf.Clamp01(0.5f - sdf(p) * size));
        static Sprite DrawAlpha(int size, Func<Vector2, float> alpha)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(alpha(new Vector2((x + 0.5f) / size - 0.5f, (y + 0.5f) / size - 0.5f)) * 255));
            t.SetPixels32(px); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        // signed distances in glyph units (the sprite spans -0.5..0.5); negative inside
        static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;
        static float Ellipse(Vector2 p, Vector2 r) => (new Vector2(p.x / r.x, p.y / r.y).magnitude - 1) * Mathf.Min(r.x, r.y);
        static Vector2 Rot(Vector2 p, float deg) { float a = deg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a); return new Vector2(c * p.x + s * p.y, -s * p.x + c * p.y); }
        static float Box(Vector2 p, Vector2 c, Vector2 half)
        {
            var d = new Vector2(Mathf.Abs(p.x - c.x) - half.x, Mathf.Abs(p.y - c.y) - half.y);
            return Vector2.Max(d, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0);
        }
        static float Poly(Vector2 p, Vector2[] v)
        {
            float d = Vector2.Dot(p - v[0], p - v[0]); float s = 1;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                var e = v[j] - v[i]; var w = p - v[i];
                var b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * Mathf.Sqrt(d);
        }

        // ------------------------------------------------------------ places
        /// <summary>Your home's front door: the house you chose, or the cottage on an adventure that started there.
        /// Null while you haven't chosen a home yet (the old cottage is not yours on a new adventure).</summary>
        public static Vector3? HomeDoor()
        {
            var housing = SidHousing.I;
            var house = housing ? housing.HouseStore : null;
            if (house) return house.DoorPosition;
            if (housing && housing.Neighborhood) return null;
            if (!SidWorld.I || !SidWorld.I.HasCottage) return null;
            var cottage = SidStore.Get("home");
            if (cottage) return cottage.DoorPosition;
            return SidWorld.I.homeDoor;
        }

        /// <summary>Sights and civic spots with their own map marker: the postcard spots, the roundabout, the wharf cafe, the noticeboard.</summary>
        public static IEnumerable<Dictionary<string, object>> Landmarks(SidWorld w) =>
            w.Pois("postcard").Concat(w.Pois("landmark")).Concat(w.Pois("cafe_window")).Concat(w.Pois("board")).Where(p => !string.IsNullOrEmpty(p.S("label")));

        /// <summary>Something to do in town, for both maps and the legend.</summary>
        public struct Spot { public string label, glyph; public Vector3 pos; public Func<bool> open; }

        /// <summary>Every activity you can start out in town (quilting, the kitchen and bed are inside your home).</summary>
        public static List<Spot> Activities()
        {
            var list = new List<Spot>(); var w = SidWorld.I;
            if (!w) return list;
            foreach (var p in w.Pois("fishing")) list.Add(new Spot { label = p.S("id").StartsWith("pier") ? "Fishing pier" : "Fishing", glyph = "fish", pos = p.V3("pos") });
            AddCounter(list, "cafe", "rosa", "Café shift", "cup");
            AddCounter(list, "flowers", "evelyn", "Bouquet workshop", "flower");
            var arcade = SidStore.Get("arcade");
            if (arcade) list.Add(new Spot { label = "Harbour Arcade · arcade games on " + FullStreet(ShopStreet("arcade")), glyph = "joystick", pos = arcade.DoorPosition });
            var restaurant = SidStore.Get(SidRestaurant.StoreId);
            if (restaurant) list.Add(new Spot { label = SidRestaurant.VenueName + " · dinner and dancing", glyph = "note", pos = restaurant.DoorPosition });
            var garden = w.Poi("home_spot", "garden");
            if (garden != null && w.Pois("garden_bed").Any(p => !SidYardClear.IsResidential(p.V3("pos")))) list.Add(new Spot { label = "Garden beds", glyph = "sprout", pos = garden.V3("pos") });
            return list;
        }
        /// <summary>A shop activity, open while its shopkeeper is at work (the same test the dialogue makes).</summary>
        static void AddCounter(List<Spot> list, string shop, string keeper, string label, string glyph)
        {
            var st = SidStore.Get(shop); var poi = SidWorld.I.Poi("shop", shop);
            if (!st && poi == null) return;
            var pos = st ? st.DoorPosition : poi.V3("door") != Vector3.zero ? poi.V3("door") : poi.V3("pos");
            string where = st ? st.label : poi.S("label", shop);
            list.Add(new Spot { label = label + " · " + where, glyph = glyph, pos = pos, open = () =>
            {
                var n = SidNPC.All.FirstOrDefault(x => x && x.person.id == keeper);
                return n && !n.atHome && n.CurrentSlot().act == Act.Work;
            } });
        }

        // ------------------------------------------------------------ streets
        public struct Street
        {
            public string name; public bool northSouth; public float at, from, to; public float[] junctions;
            /// <summary>Mid-block candidates. The atlas chooses a readable subset at its current zoom.</summary>
            public IEnumerable<Vector3> NameSpots()
            {
                var at = this.at; var ns = northSouth;
                Vector3 P(float along) => ns ? new Vector3(at, 0, along) : new Vector3(along, 0, at);
                if (junctions == null || junctions.Length < 2) { yield return P((from + to) / 2); yield break; }
                for (int i = 1; i < junctions.Length; i++)
                {
                    float mid = (junctions[i - 1] + junctions[i]) / 2;
                    yield return P(mid);
                }
            }
        }
        public struct Area { public string name, kind; public Vector3 pos; public bool vertical; }
        static List<Street> streets; static List<Area> areas;
        public static List<Street> Streets { get { LoadStreets(); return streets; } }
        public static List<Area> Areas { get { LoadStreets(); return areas; } }

        /// <summary>Street centre lines from the layout's labels; each runs as far as the traffic network
        /// has junctions on it.</summary>
        static void LoadStreets()
        {
            if (streets != null) return;
            streets = new List<Street>(); areas = new List<Area>();
            var labels = SidWorld.I && SidWorld.I.layout != null ? SidWorld.I.layout.L("labels") : null;
            if (labels == null) return;
            SidCozyData.Load();
            foreach (var o in labels)
            {
                if (!(o is Dictionary<string, object> d)) continue;
                var pos = d.V3("pos"); bool ns = Mathf.Abs(d.F("angle") - 90) < 1; string name = Pretty(d.S("text"));
                if (d.S("kind") != "street") { areas.Add(new Area { name = name, kind = d.S("kind"), pos = pos, vertical = ns }); continue; }
                float at = ns ? pos.x : pos.z;
                var stops = SidCozyData.Nodes.Values.Where(n => Mathf.Abs((ns ? n.x : n.z) - at) < 3).Select(n => ns ? n.z : n.x).Distinct().OrderBy(x => x).ToArray();
                float c = ns ? pos.z : pos.x;
                float from = stops.Length > 0 ? stops[0] : c - 60, to = stops.Length > 0 ? stops[stops.Length - 1] : c + 60;
                streets.Add(new Street { name = name, northSouth = ns, at = at, from = from, to = to, junctions = stops });
            }
        }
        /// <summary>"MOUNT BAKER AVE" → "Mount Baker Ave".</summary>
        static string Pretty(string s) => string.Join(" ", (s ?? "").Split(' ').Select(x => x.Length > 1 ? x.Substring(0, 1) + x.Substring(1).ToLowerInvariant() : x));

        static float DistanceTo(Street s, Vector3 p)
        {
            float along = s.northSouth ? p.z : p.x, across = (s.northSouth ? p.x : p.z) - s.at;
            float off = along < s.from ? s.from - along : along > s.to ? along - s.to : 0;
            return Mathf.Sqrt(across * across + off * off);
        }

        /// <summary>The street at a point (within 10 m of its middle), or null.</summary>
        public static string StreetAt(Vector3 p)
        {
            var best = Streets.Select(s => (s, d: DistanceTo(s, p))).OrderBy(x => x.d).FirstOrDefault();
            return best.s.name != null && best.d < 10 ? best.s.name : null;
        }

        /// <summary>The street whose middle is nearest a point, within <paramref name="within"/> metres (a shop door on a wide
        /// avenue is further from its middle than StreetAt's 10 m), or null.</summary>
        public static string NearestStreet(Vector3 p, float within)
        {
            var best = Streets.Select(s => (s, d: DistanceTo(s, p))).OrderBy(x => x.d).FirstOrDefault();
            return best.s.name != null && best.d < within ? best.s.name : null;
        }

        /// <summary>The street a shop stands on, as its place in the town data names it ("Third St").  Shops stand on Beacon Avenue
        /// unless the data says otherwise (TOWN_RULES ST-6).</summary>
        public static string ShopStreet(string id) => ShopStreet(SidWorld.I ? SidWorld.I.Poi("shop", id) : null);
        static string ShopStreet(Dictionary<string, object> poi) => poi != null && poi.Has("street") ? poi.S("street") : "Beacon Ave";

        /// <summary>ST-6 for a shop door, prompt or building front: true within a few metres of a shop whose place in the town data
        /// names a street of its own, when that is the street here (<paramref name="shop"/>: any of them when null).</summary>
        public static bool AtOwnStreet(Vector3 p, string shop = null) => SidWorld.I && SidWorld.I.Pois("shop").Any(poi => poi.Has("street") && (shop == null || poi.S("id") == shop)
            && Vector3.ProjectOnPlane(poi.V3("front") - p, Vector3.up).magnitude < 9f && NearestStreet(p, 16f) == poi.S("street"));

        /// <summary>"Third St" → "Third Street", "Sidney Ave" → "Sidney Avenue": for a sentence or a sign.</summary>
        public static string FullStreet(string street)
        {
            if (string.IsNullOrEmpty(street)) return "Beacon Avenue";
            return street.EndsWith(" Ave") ? street + "nue" : street.EndsWith(" St") ? street + "reet" : street;
        }

        /// <summary>A short "where am I": the shop you're in, the street you're on, a named area, or the nearest street.</summary>
        public static string WhereIs(Vector3 p)
        {
            if (SidRoom.Current)
            {
                var st = SidStore.All.FirstOrDefault(x => x && x.room == SidRoom.Current);
                if (st) return "Inside " + st.label;
            }
            if (SidPlayer.I && SidPlayer.I.Indoors) return HomeDoor().HasValue ? "At home" : "Indoors";
            var best = Streets.Select(s => (s, d: DistanceTo(s, p))).OrderBy(x => x.d).FirstOrDefault();
            if (best.s.name != null && best.d < 10) return best.s.name;
            var area = Areas.Select(a => (a, d: Vector2.Distance(new Vector2(a.pos.x, a.pos.z), new Vector2(p.x, p.z)))).OrderBy(x => x.d).FirstOrDefault();
            if (area.a.name != null && area.d < 45) return area.a.name;
            if (best.s.name != null && best.d < 45) return "Near " + best.s.name;
            return "Sidney";
        }

        // ------------------------------------------------------------ compass
        static readonly string[] Points = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
        static readonly string[] Short = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        static int Octant(float yaw) => Mathf.RoundToInt(Mathf.Repeat(yaw, 360) / 45f) % 8;
        /// <summary>"north-east" for a compass heading in degrees (0 = north = +z, 90 = east = +x).</summary>
        public static string Heading(float yaw) => Points[Octant(yaw)];
        public static string HeadingShort(float yaw) => Short[Octant(yaw)];
        public static float Bearing(Vector3 from, Vector3 to) { var d = to - from; return Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360); }
        /// <summary>"120 m" / "1.2 km".</summary>
        public static string Distance(float m) => m < 1000 ? Mathf.RoundToInt(m / 5f) * 5 + " m" : (m / 1000f).ToString("0.0") + " km";
    }
}
