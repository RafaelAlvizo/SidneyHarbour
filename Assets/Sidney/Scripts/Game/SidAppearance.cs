using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A player's character: which of the playable characters it is and in which outfit, and its hair, beard, skin and
    /// eye colour.  Nothing else can be changed (each outfit of a character is one complete model: body, clothes and hair, with
    /// an id of its own, and that id is the key's character part).  Every part is a stable
    /// id, never a list position or a display name.  Its <see cref="Key"/> is one string,
    /// "av2/&lt;character&gt;/&lt;skin&gt;/&lt;eyes&gt;/&lt;hair&gt;/&lt;beard&gt;" (a key without the beard part, as first
    /// written, has the beard in the hair's colour), and that string is the worn model id everywhere a model id
    /// already travels: SidLook.modelId in the save, SidPlayer.ModelId, the online player's model variable, the LAN look
    /// message and the account profile.  So the character screen, the body in the world, what other players see and
    /// what is saved cannot disagree: they are all this one key.
    /// A colour of "natural" is the character as it was painted.
    /// Keys of the first version ("av1/&lt;sex&gt;/&lt;skin&gt;/&lt;eyes&gt;/&lt;hair&gt;/&lt;outfit&gt;", outfits and wigs) are still
    /// read: they become the default character and keep their skin and eye colour.  Looks from before character
    /// creation (catalog ids such as "hero_explorer") are not keys; they keep working as they did.</summary>
    [Serializable]
    public struct SidAppearance : IEquatable<SidAppearance>
    {
        public const string Version = "av2", OldVersion = "av1", Natural = "natural";
        public string character, skin, eyes, hair, beard;

        public class Tone { public string id, name; public Color color; public Tone(string i, string n, string hex) { id = i; name = n; ColorUtility.TryParseHtmlString(hex, out color); } }
        /// <summary>Skin colours, lightest first.  The ids are saved; add new ones at the end.</summary>
        public static readonly Tone[] Skins = {
            new Tone("porcelain", "Porcelain", "#FFDCC8"), new Tone("fair", "Fair", "#F8C4A4"), new Tone("warm", "Warm", "#EFAA80"),
            new Tone("tan", "Tan", "#D48C5E"), new Tone("brown", "Brown", "#A9683F"), new Tone("deep", "Deep", "#70452C") };
        /// <summary>Eye colours.  The ids are saved; add new ones at the end.</summary>
        public static readonly Tone[] Eyes = {
            new Tone("brown", "Brown", "#6B4226"), new Tone("hazel", "Hazel", "#8E6B2E"), new Tone("green", "Green", "#4F8F4A"),
            new Tone("blue", "Blue", "#3F7FC4"), new Tone("grey", "Grey", "#7C8A96"), new Tone("amber", "Amber", "#C98A2B"),
            new Tone("violet", "Violet", "#8062B8"), new Tone("teal", "Teal", "#2F9C97") };
        /// <summary>Hair colours (the beard and the brows take them too).  The ids are saved; add new ones at the end.</summary>
        public static readonly Tone[] Hairs = {
            new Tone("black", "Black", "#211C1C"), new Tone("espresso", "Dark brown", "#3F281A"), new Tone("chestnut", "Chestnut", "#6B4127"),
            new Tone("auburn", "Auburn", "#8A3F22"), new Tone("ginger", "Ginger", "#C2622B"), new Tone("honey", "Honey", "#B98A4A"),
            new Tone("blonde", "Blonde", "#E0B866"), new Tone("platinum", "Platinum", "#EADFC4"), new Tone("silver", "Silver", "#A9ABB0"),
            new Tone("white", "White", "#F0EEE9"), new Tone("red", "Red", "#B5302E"), new Tone("pink", "Pink", "#E27FAE"),
            new Tone("purple", "Purple", "#7C58B9"), new Tone("blue", "Blue", "#3F72C6"), new Tone("teal", "Teal", "#2E9C95"), new Tone("green", "Green", "#4F9A5E") };

        public static Tone Skin(string id) => Find(Skins, id);
        public static Tone Eye(string id) => Find(Eyes, id);
        public static Tone Hair(string id) => Find(Hairs, id);
        /// <summary>A beard takes the hair colours.</summary>
        public static Tone Beard(string id) => Find(Hairs, id);
        static Tone Find(Tone[] list, string id) { foreach (var t in list) if (t.id == id) return t; return null; }

        // ------------------------------------------------------------ the key
        public string Key => Version + "/" + character + "/" + skin + "/" + eyes + "/" + hair + "/" + beard;
        /// <summary>Is this model id a player's own character (rather than a catalog look from before character creation)?</summary>
        public static bool IsKey(string id) => !string.IsNullOrEmpty(id) && (id.StartsWith(Version + "/", StringComparison.Ordinal) || id.StartsWith(OldVersion + "/", StringComparison.Ordinal));

        /// <summary>Read a key as it is written; false when it is not one.  The parts are not checked against the
        /// catalog here (see <see cref="Valid"/>).  A first-version key gives its skin and eye colour and no character.</summary>
        public static bool TryParse(string key, out SidAppearance a)
        {
            a = default;
            if (!IsKey(key)) return false;
            var p = key.Split('/');
            if (p[0] == Version && p.Length == 6) { a = new SidAppearance { character = p[1], skin = p[2], eyes = p[3], hair = p[4], beard = p[5] }; return true; }
            if (p[0] == Version && p.Length == 5) { a = new SidAppearance { character = p[1], skin = p[2], eyes = p[3], hair = p[4], beard = p[4] }; return true; }
            if (p[0] == OldVersion && p.Length == 6) { a = new SidAppearance { character = "", skin = p[2], eyes = p[3], hair = Natural, beard = Natural }; return true; }
            return false;
        }

        /// <summary>A key that can certainly be worn: every part this build does not know (a character that was removed,
        /// a damaged save, a first-version key) is replaced by a sensible default, and the rest is kept.  Null when the
        /// id is not a key at all, or when no character is installed to fall back on.</summary>
        public static string Normalize(string key)
        {
            if (!TryParse(key, out var a)) return null;
            if (!SidAvatarCatalog.Ready) return null;
            return a.Valid().Key;
        }

        /// <summary>This appearance with anything unknown replaced by a default (the rest untouched): an unknown character
        /// becomes the first of the catalog, an unknown colour the character's own.</summary>
        public SidAppearance Valid()
        {
            var a = this;
            if (SidAvatarCatalog.Character(a.character) == null) a.character = SidAvatarCatalog.Default?.id ?? "";
            if (a.skin != Natural && Skin(a.skin) == null) a.skin = Natural;
            if (a.eyes != Natural && Eye(a.eyes) == null) a.eyes = Natural;
            if (a.hair != Natural && Hair(a.hair) == null) a.hair = Natural;
            if (a.beard != Natural && Beard(a.beard) == null) a.beard = Natural;
            return a;
        }

        /// <summary>A character as it was painted.</summary>
        public static SidAppearance Of(string characterId) => new SidAppearance { character = characterId, skin = Natural, eyes = Natural, hair = Natural, beard = Natural }.Valid();

        public bool Equals(SidAppearance o) => character == o.character && skin == o.skin && eyes == o.eyes && hair == o.hair && beard == o.beard;
        public override bool Equals(object o) => o is SidAppearance a && Equals(a);
        public override int GetHashCode() => Key.GetHashCode();
        public override string ToString() => Key;

        // ------------------------------------------------------------ the profile
        public const string ProfilePrefix = "avatar:";
        /// <summary>What the account profile stores as the player's look.  Its text fields hold 40 characters at most
        /// (Docs/firebase/database.rules.json), and the profile only pictures the player: a player's own character is
        /// written as "avatar:&lt;character id&gt;", a catalog look as its id.</summary>
        public static string ProfileLook(string modelId)
        {
            string valid = Normalize(modelId);
            if (valid != null && TryParse(valid, out var a)) { string look = ProfilePrefix + a.character; return look.Length <= 40 ? look : look.Substring(0, 40); }
            modelId = modelId ?? "";
            return modelId.Length <= 40 ? modelId : modelId.Substring(0, 40);
        }
        /// <summary>The character a model id or a profile look pictures (null for catalog looks).</summary>
        public static SidAvatarCatalog.CharacterEntry Pictured(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (id.StartsWith(ProfilePrefix, StringComparison.Ordinal)) return SidAvatarCatalog.Character(id.Substring(ProfilePrefix.Length)) ?? SidAvatarCatalog.Default;
            string valid = Normalize(id);
            return valid != null && TryParse(valid, out var a) ? SidAvatarCatalog.Character(a.character) : null;
        }

        // ------------------------------------------------------------ the saved character
        /// <summary>Has this save's player finished character creation (or does it come from before it existed)?</summary>
        public static bool Created(SidLook look) => look != null && look.created;
        /// <summary>The worn appearance of a look, when it wears a player's own character.</summary>
        public static bool Of(SidLook look, out SidAppearance a) => TryParse(look != null ? look.modelId : null, out a);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook() { SidSave.OnMigrate -= Migrate; SidSave.OnMigrate += Migrate; }

        /// <summary>Saves read from disk.  One written before character creation existed (appearanceVersion 0) belongs to
        /// an established player: they keep the look they had and are not sent through creation.  A character this
        /// build no longer has (or one made of the first version's outfits and wigs) is repaired part by part, never
        /// discarded: its player wears the default character in the skin and eye colour they chose.</summary>
        static void Migrate(SidState s)
        {
            if (s.look == null) s.look = new SidLook();
            var look = s.look;
            if (look.appearanceVersion < 1)
            {
                if (!IsKey(look.modelId)) { look.legacyModel = string.IsNullOrEmpty(look.modelId) ? SidLooks.DefaultModel : look.modelId; look.created = true; }
            }
            look.appearanceVersion = 2;
            if (IsKey(look.modelId))
            {
                string valid = Normalize(look.modelId);
                if (valid == null) { Debug.LogWarning("appearance: '" + look.modelId + "' cannot be read; back to the classic look"); look.modelId = string.IsNullOrEmpty(look.legacyModel) ? SidLooks.DefaultModel : look.legacyModel; }
                else if (valid != look.modelId) { Debug.Log("appearance: repaired " + look.modelId + " -> " + valid); look.modelId = valid; }
            }
        }
    }
}
