using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A created character: male / female, skin colour, eye colour, hairstyle and outfit, each a stable id
    /// (never a list position or a display name).  Its <see cref="Key"/> is one string,
    /// "av1/&lt;sex&gt;/&lt;skin&gt;/&lt;eyes&gt;/&lt;hair&gt;/&lt;outfit&gt;", and that string is the worn model id everywhere a
    /// model id already travels: SidLook.modelId in the save, SidPlayer.ModelId, the online player's model variable,
    /// the LAN look message and the account profile.  So the customisation screen, the body in the world, what other
    /// players see and what is saved cannot disagree: they are all this one key.
    /// Looks from before character creation (catalog ids such as "hero_explorer" or "maggie") are not keys; they keep
    /// working as they did (SidLook.legacyModel remembers the one an old save wore).</summary>
    [Serializable]
    public struct SidAppearance : IEquatable<SidAppearance>
    {
        public const string Version = "av1", Male = "m", Female = "f", NoHair = "none";
        public string sex, skin, eyes, hair, outfit;

        public class Tone { public string id, name; public Color color; public Tone(string i, string n, string hex) { id = i; name = n; ColorUtility.TryParseHtmlString(hex, out color); } }
        /// <summary>Skin colours, lightest first.  The ids are saved; add new ones at the end.</summary>
        public static readonly Tone[] Skins = {
            new Tone("porcelain", "Porcelain", "#FFDCC8"), new Tone("fair", "Fair", "#F8C4A4"), new Tone("warm", "Warm", "#EFAA80"),
            new Tone("tan", "Tan", "#D48C5E"), new Tone("brown", "Brown", "#A9683F"), new Tone("deep", "Deep", "#70452C") };
        /// <summary>Eye colours.  The ids are saved; add new ones at the end.</summary>
        public static readonly Tone[] Eyes = {
            new Tone("brown", "Brown", "#6B4226"), new Tone("hazel", "Hazel", "#8E6B2E"), new Tone("green", "Green", "#4F8F4A"),
            new Tone("blue", "Blue", "#3F7FC4"), new Tone("grey", "Grey", "#7C8A96"), new Tone("amber", "Amber", "#C98A2B") };
        public const string DefaultSkin = "fair", DefaultEyes = "brown";

        public static Tone Skin(string id) { foreach (var t in Skins) if (t.id == id) return t; return null; }
        public static Tone Eye(string id) { foreach (var t in Eyes) if (t.id == id) return t; return null; }

        // ------------------------------------------------------------ the key
        public string Key => Version + "/" + sex + "/" + skin + "/" + eyes + "/" + hair + "/" + outfit;
        /// <summary>Is this model id a created character (rather than a catalog look from before character creation)?</summary>
        public static bool IsKey(string id) => !string.IsNullOrEmpty(id) && id.StartsWith(Version + "/", StringComparison.Ordinal);

        /// <summary>Read a key as it is written; false when it is not one.  The parts are not checked against the
        /// catalog here (see <see cref="Valid"/>).</summary>
        public static bool TryParse(string key, out SidAppearance a)
        {
            a = default;
            if (!IsKey(key)) return false;
            var p = key.Split('/');
            if (p.Length != 6) return false;
            a = new SidAppearance { sex = p[1], skin = p[2], eyes = p[3], hair = p[4], outfit = p[5] };
            return true;
        }

        /// <summary>A key that can certainly be worn: every part this build does not know (an outfit or hairstyle that
        /// was removed, a damaged save) is replaced by a sensible default, and the rest is kept.  Null when the id is
        /// not a key at all, or when no body is installed for it to fall back on.</summary>
        public static string Normalize(string key)
        {
            if (!TryParse(key, out var a)) return null;
            if (!SidAvatarCatalog.Ready) return null;
            return a.Valid().Key;
        }

        /// <summary>This appearance with anything unknown or mismatched replaced by a default (the rest untouched).</summary>
        public SidAppearance Valid()
        {
            var a = this;
            var worn = SidAvatarCatalog.Outfit(a.outfit);
            // the outfit is the body: when it is known it decides the sex, otherwise the stated sex picks a default body
            if (worn != null) a.sex = worn.sex;
            else
            {
                if (a.sex != Male && a.sex != Female) a.sex = Female;
                var first = SidAvatarCatalog.DefaultOutfit(a.sex) ?? SidAvatarCatalog.DefaultOutfit(a.sex == Male ? Female : Male);
                if (first != null) { a.outfit = first.id; a.sex = first.sex; }
            }
            if (Skin(a.skin) == null) a.skin = DefaultSkin;
            if (Eye(a.eyes) == null) a.eyes = DefaultEyes;
            var h = SidAvatarCatalog.Hair(a.hair);
            if (a.hair != NoHair && (h == null || h.sex != a.sex)) a.hair = SidAvatarCatalog.DefaultHair(a.sex)?.id ?? NoHair;
            return a;
        }

        /// <summary>The starting character of a sex: the first outfit and hairstyle the catalog lists for it.</summary>
        public static SidAppearance Default(string sex) => new SidAppearance { sex = sex, skin = DefaultSkin, eyes = DefaultEyes, hair = "", outfit = "" }.Valid();

        public bool Equals(SidAppearance o) => sex == o.sex && skin == o.skin && eyes == o.eyes && hair == o.hair && outfit == o.outfit;
        public override bool Equals(object o) => o is SidAppearance a && Equals(a);
        public override int GetHashCode() => Key.GetHashCode();
        public override string ToString() => Key;

        // ------------------------------------------------------------ the profile
        public const string ProfilePrefix = "avatar:";
        /// <summary>What the account profile stores as the player's look.  Its text fields hold 40 characters at most
        /// (Docs/firebase/database.rules.json), and the profile only pictures the player: a created character is
        /// written as "avatar:&lt;outfit id&gt;", a catalog look as its id.</summary>
        public static string ProfileLook(string modelId)
        {
            if (TryParse(modelId, out var a)) return ProfilePrefix + a.outfit;
            modelId = modelId ?? "";
            return modelId.Length <= 40 ? modelId : modelId.Substring(0, 40);
        }
        /// <summary>The outfit a model id or a profile look pictures (null for catalog looks).</summary>
        public static SidAvatarCatalog.OutfitEntry PicturedOutfit(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (id.StartsWith(ProfilePrefix, StringComparison.Ordinal)) return SidAvatarCatalog.Outfit(id.Substring(ProfilePrefix.Length));
            return TryParse(id, out var a) ? SidAvatarCatalog.Outfit(a.outfit) : null;
        }

        // ------------------------------------------------------------ the saved character
        /// <summary>Has this save's player finished character creation (or does it come from before it existed)?</summary>
        public static bool Created(SidLook look) => look != null && look.created;
        /// <summary>The worn appearance of a look, when it wears a created character.</summary>
        public static bool Of(SidLook look, out SidAppearance a) => TryParse(look != null ? look.modelId : null, out a);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook() { SidSave.OnMigrate -= Migrate; SidSave.OnMigrate += Migrate; }

        /// <summary>Saves read from disk.  One written before character creation existed (appearanceVersion 0) belongs to
        /// an established player: they keep the look they had and are not sent through creation.  A created character
        /// whose outfit or hairstyle this build no longer has is repaired part by part, never discarded.</summary>
        static void Migrate(SidState s)
        {
            if (s.look == null) s.look = new SidLook();
            var look = s.look;
            if (look.appearanceVersion < 1)
            {
                look.appearanceVersion = 1;
                if (!IsKey(look.modelId)) { look.legacyModel = string.IsNullOrEmpty(look.modelId) ? SidLooks.DefaultModel : look.modelId; look.created = true; }
            }
            if (IsKey(look.modelId))
            {
                string valid = Normalize(look.modelId);
                if (valid == null) { Debug.LogWarning("appearance: '" + look.modelId + "' cannot be read; back to the classic look"); look.modelId = string.IsNullOrEmpty(look.legacyModel) ? SidLooks.DefaultModel : look.legacyModel; }
                else if (valid != look.modelId) { Debug.Log("appearance: repaired " + look.modelId + " -> " + valid); look.modelId = valid; }
            }
        }
    }
}
