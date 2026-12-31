using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Furniture in a colour of your own (SH-099).  Every piece has a main colour and, mostly, a second one, read once
    /// from its picture; each can be given another colour, which takes the place of the old one wherever it shows on the piece
    /// (Shaders/SidneyDye.cginc) and keeps its light and shade, so a sofa stays a sofa and its wooden legs stay wood.
    /// Saved with the piece (SidPlaced.variant: "#RRGGBB", "#RRGGBB,#RRGGBB" or ",#RRGGBB"), so a housemate or a visitor sees it too.
    /// A piece put away keeps its colour in the bag (SidState.dyedBag) until it is set out again.</summary>
    public static class SidDye
    {
        /// <summary>A piece's own colours (alpha 0: it has none there).</summary>
        public class Own { public Color main, second; }
        static readonly Dictionary<string, Own> owns = new Dictionary<string, Own>();
        static readonly int From1 = Shader.PropertyToID("_DyeFrom1"), To1 = Shader.PropertyToID("_DyeTo1"), From2 = Shader.PropertyToID("_DyeFrom2"), To2 = Shader.PropertyToID("_DyeTo2");
        static Shader dyed;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { owns.Clear(); dyed = null; }

        // ------------------------------------------------------------ the saved word
        public static bool Valid(string variant)
        {
            if (string.IsNullOrEmpty(variant)) return true;
            if (variant.Length > 15) return false;
            var parts = variant.Split(','); if (parts.Length > 2) return false;
            foreach (var p in parts) if (p.Length > 0 && (p.Length != 7 || p[0] != '#' || !ColorUtility.TryParseHtmlString(p, out _))) return false;
            return true;
        }
        /// <summary>The colour given to a piece (0 main, 1 second); white = its own.</summary>
        public static Color Get(string variant, int which)
        {
            if (string.IsNullOrEmpty(variant) || !Valid(variant)) return Color.white;
            var parts = variant.Split(',');
            return which < parts.Length && parts[which].Length > 0 && ColorUtility.TryParseHtmlString(parts[which], out var c) ? c : Color.white;
        }
        public static string With(string variant, int which, Color c)
        {
            var a = which == 0 ? c : Get(variant, 0); var b = which == 1 ? c : Get(variant, 1);
            string A = a == Color.white ? "" : "#" + ColorUtility.ToHtmlStringRGB(a), B = b == Color.white ? "" : "#" + ColorUtility.ToHtmlStringRGB(b);
            return B == "" ? A : A + "," + B;
        }

        // ------------------------------------------------------------ a piece's own colours, from its picture
        public static Own Of(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (owns.TryGetValue(id, out var o)) return o;
            if (id == SidDoormat.Item) return owns[id] = SidDoormat.Own;
            o = new Own { main = Color.clear, second = Color.clear };
            var icon = SidUI.ItemIcon(id);
            if (icon && icon.texture) Read(icon.texture, SidCatalog.Get(id)?.group == "plants", o);
            return owns[id] = o;
        }
        static void Read(Texture src, bool plant, Own o)
        {
            const int S = 64;
            var rt = RenderTexture.GetTemporary(S, S, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); var was = RenderTexture.active;
            Graphics.Blit(src, rt); RenderTexture.active = rt;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false); t.ReadPixels(new Rect(0, 0, S, S), 0, 0); t.Apply();
            RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
            var px = t.GetPixels(); Object.Destroy(t);
            // colours that are alike (their tint above all; light and shade hardly) gather in groups, the biggest first
            var sums = new List<Vector4>(); var keys = new List<Color>();
            float all = 0;
            foreach (var c in px)
            {
                if (c.a < 0.6f) continue; all++;
                int at = -1; float best = 0.075f;
                for (int i = 0; i < keys.Count; i++) { float d = Off(c, keys[i]); if (d < best) { best = d; at = i; } }
                if (at < 0) { if (keys.Count >= 40) continue; keys.Add(c); sums.Add(new Vector4(c.r, c.g, c.b, 1)); continue; }
                var s = sums[at] + new Vector4(c.r, c.g, c.b, 1); sums[at] = s; keys[at] = new Color(s.x / s.w, s.y / s.w, s.z / s.w, 1);
            }
            if (all < 20) return;
            // (a screen or a hob is not what a piece is about)
            for (int i = 0; i < keys.Count; i++) if (keys[i].grayscale < 0.2f && keys.Count > 1) { var s = sums[i]; s.w *= 0.25f; sums[i] = s; }
            int Best(int not)
            {
                int k = -1;
                for (int i = 0; i < keys.Count; i++)
                {
                    if (i == not || not >= 0 && Off(keys[i], keys[not]) < 0.07f || sums[i].w < all * 0.07f) continue;
                    if (k < 0 || sums[i].w > sums[k].w) k = i;
                }
                return k;
            }
            if (plant) for (int i = 0; i < keys.Count; i++) if (keys.Count > 1 && keys[i].g > keys[i].r * 1.08f && keys[i].g > keys[i].b * 1.15f) { var s = sums[i]; s.w *= 0.05f; sums[i] = s; }   // (the pot, not the leaves)
            int a = Best(-1); if (a < 0) { for (int i = 0; i < keys.Count; i++) if (a < 0 || sums[i].w > sums[a].w) a = i; }
            int b = Best(a);
            o.main = Solid(keys[a]); if (b >= 0) o.second = Solid(keys[b]);
        }
        static Color Solid(Color c) { c.a = 1; return c; }
        /// <summary>How unlike two colours are, as the shader sees it.</summary>
        static float Off(Color c, Color f)
        {
            float cs = Mathf.Max(c.r + c.g + c.b, 0.12f), fs = Mathf.Max(f.r + f.g + f.b, 0.12f);
            float l = 0.3f * (c.r - f.r) + 0.59f * (c.g - f.g) + 0.11f * (c.b - f.b);
            var b = new Vector3(f.r / fs, f.g / fs, f.b / fs) - Vector3.one / 3; var d = new Vector3(c.r / cs, c.g / cs, c.b / cs) - Vector3.one / 3 - b;
            float r = Vector3.Dot(d, b / Mathf.Max(b.magnitude, 0.05f));
            return Mathf.Sqrt(Mathf.Max(d.sqrMagnitude - 0.64f * r * r, 0)) + Mathf.Max(0, Mathf.Abs(l) - 0.22f) * 0.35f;
        }

        // ------------------------------------------------------------ on the piece
        /// <summary>Can this piece be coloured (planters and what is not drawn with the furniture's own materials can't)?</summary>
        public static bool Can(SidFurniture f)
        {
            if (!f || f.Item == null || SidGardenRules.GardenOnly(f.Item) || f.home != null && f.home.garden) return false;
            foreach (var r in f.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (m && m.shader && (m.shader.name == "Standard" || m.shader.name == "Sidney/Lit" || m.shader.name == "Sidney/Dyed")) return Of(f.item)?.main.a > 0;
            return false;
        }
        /// <summary>Show a piece in its colours (or in ones being tried).  Its own materials come back when it has none.</summary>
        public static void Apply(SidFurniture f, string trying = null)
        {
            if (!f || f.placed == null) return;
            string v = trying ?? f.placed.variant; var paint = f.GetComponent<SidDyed>();
            Color a = Get(v, 0), b = Get(v, 1); bool on = a != Color.white || b != Color.white;
            if (!on) { if (paint) paint.Off(); return; }
            var own = Of(f.item); if (own == null || own.main.a <= 0) return;
            if (!paint) paint = f.gameObject.AddComponent<SidDyed>();
            paint.On(own, a, b);
        }
        /// <summary>The dye of a material, for the see-through piece in hand.</summary>
        internal static void Carry(Material from, MaterialPropertyBlock to)
        {
            if (!from.HasProperty(To1) || from.GetVector(To1).w + from.GetVector(To2).w < 0.5f) return;
            to.SetVector(From1, from.GetVector(From1)); to.SetVector(To1, from.GetVector(To1)); to.SetVector(From2, from.GetVector(From2)); to.SetVector(To2, from.GetVector(To2));
        }
        internal static Material Copy(Material m)
        {
            if (!m || !m.shader) return null;
            string s = m.shader.name; if (s != "Standard" && s != "Sidney/Lit" && s != "Sidney/Dyed") return null;
            var c = new Material(m) { name = m.name + " (dyed)", hideFlags = HideFlags.DontSave };
            if (s == "Standard")
            {
                if (!dyed) dyed = Resources.Load<Shader>("Fx/SidneyDyed");
                if (!dyed || !dyed.isSupported) { Object.Destroy(c); return null; }
                c.shader = dyed;
            }
            return c;
        }
        internal static void Set(Material m, Own own, Color a, Color b)
        {
            // (the numbers go to the shader as they are: gamma, not turned into linear light)
            m.SetVector(From1, own.main); m.SetVector(To1, a == Color.white ? Vector4.zero : new Vector4(a.r, a.g, a.b, 1));
            m.SetVector(From2, own.second); m.SetVector(To2, b == Color.white || own.second.a <= 0 ? Vector4.zero : new Vector4(b.r, b.g, b.b, 1));
        }

        // ------------------------------------------------------------ colours kept in the bag
        internal static void Stash(string item, string variant)
        {
            var s = SidSave.State; if (s == null || string.IsNullOrEmpty(variant) || !Valid(variant)) return;
            s.dyedBag ??= new List<string>(); if (s.dyedBag.Count >= 200) s.dyedBag.RemoveAt(0);
            s.dyedBag.Add(item + "=" + variant);
        }
        internal static string Take(string item)
        {
            var l = SidSave.State?.dyedBag; if (l == null) return "";
            Trim(item);
            for (int i = l.Count - 1; i >= 0; i--) if (l[i].StartsWith(item + "=")) { var v = l[i].Substring(item.Length + 1); l.RemoveAt(i); return Valid(v) ? v : ""; }
            return "";
        }
        /// <summary>Never more colours kept than there are pieces in the bag (after an undo, a sale).</summary>
        internal static void Trim(string item)
        {
            var l = SidSave.State?.dyedBag; if (l == null) return;
            int over = -SidSave.State.Count(item); foreach (var x in l) if (x.StartsWith(item + "=")) over++;
            for (int i = 0; i < l.Count && over > 0;) { if (l[i].StartsWith(item + "=")) { l.RemoveAt(i); over--; } else i++; }
        }
    }

    /// <summary>A piece's materials while it wears a colour of the player's: its own copies, so no other piece changes.</summary>
    public sealed class SidDyed : MonoBehaviour
    {
        class Part { public Renderer r; public Material[] own, mine; }
        readonly List<Part> parts = new List<Part>(); bool on;
        internal void On(SidDye.Own own, Color a, Color b)
        {
            if (parts.Count == 0)
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                {
                    if (r is ParticleSystemRenderer) continue;
                    var mats = r.sharedMaterials; var mine = (Material[])mats.Clone(); bool any = false;
                    for (int i = 0; i < mats.Length; i++) { var c = SidDye.Copy(mats[i]); if (c) { mine[i] = c; any = true; } }
                    if (any) parts.Add(new Part { r = r, own = mats, mine = mine });
                }
            foreach (var p in parts)
            {
                for (int i = 0; i < p.mine.Length; i++) if (p.mine[i] && p.mine[i] != p.own[i]) SidDye.Set(p.mine[i], own, a, b);
                if (!on && p.r) p.r.sharedMaterials = p.mine;
            }
            on = true;
        }
        internal void Off() { if (!on) return; on = false; foreach (var p in parts) if (p.r) p.r.sharedMaterials = p.own; }
        void OnDestroy() { foreach (var p in parts) for (int i = 0; i < p.mine.Length; i++) if (p.mine[i] && p.mine[i] != p.own[i]) Destroy(p.mine[i]); }
    }
}
