using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>House prices.  The authority is Resources/sidney_plots.json: each entry of types[] has a price (coins)
    /// and an optional "free": true (the house costs nothing whatever its price).  SidneyHousing.Install copies the
    /// price into the scene with the measured cottages; at start SidHousing re-reads both values from the data file, so
    /// changing a price needs only the data file and a player build, not a new housing install.
    /// Dev mode (Town Planner, F6 Houses) edits them and exports / imports a houses-only file (see Docs/TOWN_PLANNER.md).</summary>
    public static class SidHousePrices
    {
        public const string Resource = "sidney_plots";
        public const int MaxPrice = 1000000;

        public struct Entry { public int price; public bool free; public bool hasPrice, hasFree; public string note; }

        /// <summary>"25,000 coins", or "free (worth 25,000)".</summary>
        public static string Describe(int price, bool free) => free ? "free (worth " + price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + ")" : price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " coins";

        /// <summary>Overwrite the installed prices with the data file's (types missing from the file keep theirs).</summary>
        public static void ApplyGameData(List<SidHouseType> types)
        {
            if (types == null || types.Count == 0) return;
            try
            {
                var ta = Resources.Load<TextAsset>(Resource);
                if (!ta) return;
                var data = ReadTypes(ta.text, out _);
                foreach (var t in types)
                {
                    if (t == null || string.IsNullOrEmpty(t.id) || !data.TryGetValue(t.id, out var e)) continue;
                    if (e.hasPrice) t.price = e.price;
                    t.free = e.hasFree && e.free;
                }
            }
            catch (Exception e) { Debug.LogWarning("SidHousePrices: the prices in " + Resource + ".json could not be read, the installed ones stay: " + e.Message); }
        }

        /// <summary>Prices by house id from sidney_plots.json (its "types" array).</summary>
        public static Dictionary<string, Entry> ReadTypes(string json, out string problem)
            => Read(json, "types", out problem);

        /// <summary>Prices by house id from a JSON text whose `array` holds objects with id, price and free.  Anything
        /// around the outermost braces is ignored (a chat answer in a ```json fence still reads).</summary>
        public static Dictionary<string, Entry> Read(string json, string array, out string problem)
        {
            problem = null;
            var map = new Dictionary<string, Entry>();
            if (string.IsNullOrWhiteSpace(json)) { problem = "the text is empty"; return map; }
            int a = json.IndexOf('{'), b = json.LastIndexOf('}');
            if (a < 0 || b <= a) { problem = "there is no JSON object in the text"; return map; }
            Dictionary<string, object> root;
            try { root = SidneyJson.Parse(json.Substring(a, b - a + 1)) as Dictionary<string, object>; }
            catch (Exception e) { problem = "the JSON could not be read (" + e.GetType().Name + ")"; return map; }
            var list = root?.L(array);
            if (list == null) { problem = "the JSON has no \"" + array + "\" list"; return map; }
            foreach (var o in list)
            {
                var d = o as Dictionary<string, object>;
                string id = d.S("id").Trim();
                if (id.Length == 0) continue;
                var e = new Entry { note = d.Has("note") ? d.S("note") : null };     // null: the file says nothing about it
                if (d.TryGetValue("price", out var pv) && pv is double p) { e.hasPrice = true; e.price = Mathf.Clamp((int)Math.Round(p), 0, MaxPrice); }
                if (d.TryGetValue("free", out var fv) && fv is bool f) { e.hasFree = true; e.free = f; }
                map[id] = e;
            }
            return map;
        }
    }
}
