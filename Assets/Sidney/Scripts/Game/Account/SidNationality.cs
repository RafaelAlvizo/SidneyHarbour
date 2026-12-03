using System.Collections.Generic;
using System.Globalization;

namespace SidneyHarbor.Game
{
    /// <summary>The profile's Nationality: a country code (the computer's region until the account has one) and the way people say it
    /// ("Canadian").  The My Profile screen shows the word and, where Resources/UI/Profile/flag-xx.png exists, the flag.</summary>
    public static class SidNationality
    {
        static readonly Dictionary<string, string> Demonyms = new Dictionary<string, string>
        {
            { "US", "American" }, { "CA", "Canadian" }, { "MX", "Mexican" }, { "GB", "British" }, { "IE", "Irish" }, { "AU", "Australian" }, { "NZ", "New Zealander" },
            { "FR", "French" }, { "DE", "German" }, { "ES", "Spanish" }, { "IT", "Italian" }, { "PT", "Portuguese" }, { "NL", "Dutch" }, { "BE", "Belgian" },
            { "CH", "Swiss" }, { "AT", "Austrian" }, { "SE", "Swedish" }, { "NO", "Norwegian" }, { "DK", "Danish" }, { "FI", "Finnish" }, { "IS", "Icelandic" },
            { "PL", "Polish" }, { "CZ", "Czech" }, { "GR", "Greek" }, { "TR", "Turkish" }, { "RU", "Russian" }, { "UA", "Ukrainian" }, { "RO", "Romanian" },
            { "HU", "Hungarian" }, { "BR", "Brazilian" }, { "AR", "Argentine" }, { "CL", "Chilean" }, { "CO", "Colombian" }, { "PE", "Peruvian" },
            { "VE", "Venezuelan" }, { "UY", "Uruguayan" }, { "EC", "Ecuadorian" }, { "BO", "Bolivian" }, { "PY", "Paraguayan" }, { "CR", "Costa Rican" },
            { "PA", "Panamanian" }, { "GT", "Guatemalan" }, { "HN", "Honduran" }, { "SV", "Salvadoran" }, { "NI", "Nicaraguan" }, { "CU", "Cuban" },
            { "DO", "Dominican" }, { "PR", "Puerto Rican" }, { "JP", "Japanese" }, { "KR", "Korean" }, { "CN", "Chinese" }, { "TW", "Taiwanese" },
            { "IN", "Indian" }, { "PH", "Filipino" }, { "ID", "Indonesian" }, { "MY", "Malaysian" }, { "SG", "Singaporean" }, { "TH", "Thai" },
            { "VN", "Vietnamese" }, { "ZA", "South African" }, { "NG", "Nigerian" }, { "EG", "Egyptian" }, { "KE", "Kenyan" }, { "IL", "Israeli" },
            { "SA", "Saudi" }, { "AE", "Emirati" },
        };

        /// <summary>The computer's region as a country code ("" when it has none).</summary>
        public static string SystemCode()
        {
            try
            {
                string code = RegionInfo.CurrentRegion.TwoLetterISORegionName.ToUpperInvariant();
                return code.Length == 2 && code != "IV" ? code : "";      // IV = the invariant culture
            }
            catch { return ""; }
        }

        /// <summary>"Canadian" for CA; the country's name for one without a word here; "" for no code.</summary>
        public static string Word(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            code = code.ToUpperInvariant();
            if (Demonyms.TryGetValue(code, out var word)) return word;
            try { return new RegionInfo(code).EnglishName; } catch { return ""; }
        }
    }
}
