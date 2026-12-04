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

        // ISO 3166 code and the country's everyday English name, as the Registration screen's Country list shows them
        const string CountryList =
            "AF Afghanistan|AL Albania|DZ Algeria|AD Andorra|AO Angola|AG Antigua and Barbuda|AR Argentina|AM Armenia|AU Australia|AT Austria|AZ Azerbaijan|" +
            "BS Bahamas|BH Bahrain|BD Bangladesh|BB Barbados|BY Belarus|BE Belgium|BZ Belize|BJ Benin|BT Bhutan|BO Bolivia|BA Bosnia and Herzegovina|BW Botswana|" +
            "BR Brazil|BN Brunei|BG Bulgaria|BF Burkina Faso|BI Burundi|CV Cabo Verde|KH Cambodia|CM Cameroon|CA Canada|CF Central African Republic|TD Chad|" +
            "CL Chile|CN China|CO Colombia|KM Comoros|CG Congo|CD DR Congo|CR Costa Rica|CI Ivory Coast|HR Croatia|CU Cuba|CY Cyprus|CZ Czechia|DK Denmark|" +
            "DJ Djibouti|DM Dominica|DO Dominican Republic|EC Ecuador|EG Egypt|SV El Salvador|GQ Equatorial Guinea|ER Eritrea|EE Estonia|SZ Eswatini|ET Ethiopia|" +
            "FJ Fiji|FI Finland|FR France|GA Gabon|GM Gambia|GE Georgia|DE Germany|GH Ghana|GR Greece|GD Grenada|GT Guatemala|GN Guinea|GW Guinea-Bissau|GY Guyana|" +
            "HT Haiti|HN Honduras|HK Hong Kong|HU Hungary|IS Iceland|IN India|ID Indonesia|IR Iran|IQ Iraq|IE Ireland|IL Israel|IT Italy|JM Jamaica|JP Japan|" +
            "JO Jordan|KZ Kazakhstan|KE Kenya|KI Kiribati|XK Kosovo|KW Kuwait|KG Kyrgyzstan|LA Laos|LV Latvia|LB Lebanon|LS Lesotho|LR Liberia|LY Libya|" +
            "LI Liechtenstein|LT Lithuania|LU Luxembourg|MG Madagascar|MW Malawi|MY Malaysia|MV Maldives|ML Mali|MT Malta|MH Marshall Islands|MR Mauritania|" +
            "MU Mauritius|MX Mexico|FM Micronesia|MD Moldova|MC Monaco|MN Mongolia|ME Montenegro|MA Morocco|MZ Mozambique|MM Myanmar|NA Namibia|NR Nauru|NP Nepal|" +
            "NL Netherlands|NZ New Zealand|NI Nicaragua|NE Niger|NG Nigeria|KP North Korea|MK North Macedonia|NO Norway|OM Oman|PK Pakistan|PW Palau|PS Palestine|" +
            "PA Panama|PG Papua New Guinea|PY Paraguay|PE Peru|PH Philippines|PL Poland|PT Portugal|PR Puerto Rico|QA Qatar|RO Romania|RU Russia|RW Rwanda|" +
            "KN Saint Kitts and Nevis|LC Saint Lucia|VC Saint Vincent and the Grenadines|WS Samoa|SM San Marino|ST Sao Tome and Principe|SA Saudi Arabia|SN Senegal|" +
            "RS Serbia|SC Seychelles|SL Sierra Leone|SG Singapore|SK Slovakia|SI Slovenia|SB Solomon Islands|SO Somalia|ZA South Africa|KR South Korea|" +
            "SS South Sudan|ES Spain|LK Sri Lanka|SD Sudan|SR Suriname|SE Sweden|CH Switzerland|SY Syria|TW Taiwan|TJ Tajikistan|TZ Tanzania|TH Thailand|" +
            "TL Timor-Leste|TG Togo|TO Tonga|TT Trinidad and Tobago|TN Tunisia|TR Turkey|TM Turkmenistan|TV Tuvalu|UG Uganda|UA Ukraine|AE United Arab Emirates|" +
            "GB United Kingdom|US United States|UY Uruguay|UZ Uzbekistan|VU Vanuatu|VA Vatican City|VE Venezuela|VN Vietnam|YE Yemen|ZM Zambia|ZW Zimbabwe";

        static List<KeyValuePair<string, string>> countries;
        /// <summary>Every country as (code, name), by name: the Registration screen's Country list.</summary>
        public static IReadOnlyList<KeyValuePair<string, string>> Countries
        {
            get
            {
                if (countries == null)
                {
                    countries = new List<KeyValuePair<string, string>>();
                    foreach (var item in CountryList.Split('|')) countries.Add(new KeyValuePair<string, string>(item.Substring(0, 2), item.Substring(3)));
                    countries.Sort((a, b) => string.CompareOrdinal(a.Value, b.Value));
                }
                return countries;
            }
        }

        /// <summary>The country's name for a code ("" when it isn't in the list).</summary>
        public static string Name(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            code = code.ToUpperInvariant();
            foreach (var c in Countries) if (c.Key == code) return c.Value;
            return "";
        }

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
            string name = Name(code);
            if (name.Length > 0) return name;
            try { return new RegionInfo(code).EnglishName; } catch { return ""; }
        }
    }
}
