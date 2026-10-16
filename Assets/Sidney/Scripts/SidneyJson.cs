using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace SidneyHarbor
{
    /// <summary>Small dependency-free JSON reader (objects -> Dictionary, arrays -> List, numbers -> double).</summary>
    public static class SidneyJson
    {
        public static object Parse(string json) { int i = 0; return Value(json, ref i); }

        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{') return Obj(s, ref i);
            if (c == '[') return Arr(s, ref i);
            if (c == '"') return Str(s, ref i);
            if (c == 't') { i += 4; return true; }
            if (c == 'f') { i += 5; return false; }
            if (c == 'n') { i += 4; return null; }
            return Num(s, ref i);
        }

        static Dictionary<string, object> Obj(string s, ref int i)
        {
            var d = new Dictionary<string, object>(); i++;
            while (true)
            {
                Ws(s, ref i);
                if (s[i] == '}') { i++; return d; }
                string k = Str(s, ref i); Ws(s, ref i); i++; // colon
                d[k] = Value(s, ref i); Ws(s, ref i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return d; }
            }
        }

        static List<object> Arr(string s, ref int i)
        {
            var l = new List<object>(); i++;
            while (true)
            {
                Ws(s, ref i);
                if (s[i] == ']') { i++; return l; }
                l.Add(Value(s, ref i)); Ws(s, ref i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return l; }
            }
        }

        static string Str(string s, ref int i)
        {
            var sb = new StringBuilder(); i++;
            while (s[i] != '"')
            {
                if (s[i] == '\\')
                {
                    i++;
                    char e = s[i];
                    if (e == 'n') sb.Append('\n'); else if (e == 't') sb.Append('\t'); else if (e == 'u') { sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; }
                    else sb.Append(e);
                }
                else sb.Append(s[i]);
                i++;
            }
            i++;
            return sb.ToString();
        }

        static object Num(string s, ref int i)
        {
            int st = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            return double.Parse(s.Substring(st, i - st), CultureInfo.InvariantCulture);
        }

        // ---------- helpers
        public static float F(this Dictionary<string, object> d, string k, float def = 0) => d != null && d.TryGetValue(k, out var v) && v is double x ? (float)x : def;
        public static int I(this Dictionary<string, object> d, string k, int def = 0) => d != null && d.TryGetValue(k, out var v) && v is double x ? (int)x : def;
        public static string S(this Dictionary<string, object> d, string k, string def = "") => d != null && d.TryGetValue(k, out var v) && v is string x ? x : def;
        public static bool B(this Dictionary<string, object> d, string k, bool def = false) => d != null && d.TryGetValue(k, out var v) && v is bool x ? x : def;
        public static List<object> L(this Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) ? v as List<object> : null;
        public static Dictionary<string, object> D(this Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) ? v as Dictionary<string, object> : null;
        public static bool Has(this Dictionary<string, object> d, string k) => d != null && d.ContainsKey(k);
        public static Vector3 V3(this Dictionary<string, object> d, string k) => ToV3(d.L(k));
        public static Vector3 ToV3(List<object> l) => l == null || l.Count < 3 ? Vector3.zero : new Vector3((float)(double)l[0], (float)(double)l[1], (float)(double)l[2]);
        public static Vector2 ToV2(List<object> l) => l == null || l.Count < 2 ? Vector2.zero : new Vector2((float)(double)l[0], (float)(double)l[1]);
    }
}
