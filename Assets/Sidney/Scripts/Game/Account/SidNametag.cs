using System.Linq;
using System.Text;

namespace SidneyHarbor.Game
{
    /// <summary>Nametag rules: the name everyone in Sidney sees (title chip, letters, online name tags).  Unique without
    /// regard to case ("John Smith" blocks "john smith"; "John Smith Jr." is a different nametag).  The database key is
    /// the lower-case name with '.' turned into ',' (a key can't hold a full stop); the database rules check the same
    /// mapping and pattern (Docs/firebase/database.rules.json), so keep the two in step.</summary>
    public static class SidNametag
    {
        public const int Min = 3, Max = 20;
        public const string Allowed = "letters, numbers, spaces and . - _";
        static readonly string[] Reserved = { "admin", "administrator", "moderator", "mod", "staff", "support", "system", "server",
            "sidney", "sidney harbour", "sidney harbor", "guest", "player", "friend", "nobody", "null", "undefined" };

        /// <summary>Trimmed, with every run of spaces (or tabs) squeezed to one space.</summary>
        public static string Clean(string raw)
        {
            var sb = new StringBuilder(); bool space = false;
            foreach (char c in (raw ?? "").Trim())
            {
                if (char.IsWhiteSpace(c)) { space = true; continue; }
                if (space && sb.Length > 0) sb.Append(' ');
                space = false; sb.Append(c);
            }
            return sb.ToString();
        }

        static bool Alnum(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
        static bool Ok(char c) => Alnum(c) || c == ' ' || c == '.' || c == '-' || c == '_';

        /// <summary>Why a (cleaned) nametag can't be used; null when it can.</summary>
        public static string Problem(string name)
        {
            name = Clean(name);
            if (name.Length == 0) return "Choose a nametag.";
            if (name.Length < Min) return "A nametag needs at least " + Min + " characters.";
            if (name.Length > Max) return "Keep your nametag to " + Max + " characters or fewer.";
            if (!name.All(Ok)) return "Nametags can use " + Allowed + " only.";
            if (!Alnum(name[0])) return "Start your nametag with a letter or a number.";
            char last = name[name.Length - 1];
            if (!Alnum(last) && last != '.') return "End your nametag with a letter, a number or a full stop.";
            if (!name.Any(char.IsLetter)) return "Put at least one letter in your nametag.";
            if (Reserved.Contains(name.ToLowerInvariant())) return "That nametag is reserved. Please choose another.";
            return null;
        }

        /// <summary>The database key of a nametag (case-insensitive identity).</summary>
        public static string Key(string name) => Clean(name).ToLowerInvariant().Replace('.', ',');

        /// <summary>A free-looking variation to offer when a nametag is taken ("John Smith" → "John Smith Jr.").</summary>
        public static string Suggest(string name, int attempt)
        {
            name = Clean(name);
            string[] tails = { " Jr.", " II", " of Sidney", " " + (10 + (name.Length * 7 + attempt * 13) % 90) };
            string tail = tails[attempt % tails.Length];
            if (name.EndsWith(tail.Trim())) tail = " " + (10 + attempt * 17 % 90);
            string s = name.Length + tail.Length > Max ? name.Substring(0, Max - tail.Length).TrimEnd(' ', '-', '_') + tail : name + tail;
            return Clean(s);
        }
    }
}
