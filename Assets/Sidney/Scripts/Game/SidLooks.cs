using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Who the player is: the starting hero (Alex), the worn model of a look (SidLook.modelId, worn
    /// through the wardrobe and SidCharacterCatalog), and the tint options of the old customisable base body.</summary>
    public static class SidLooks
    {
        public static readonly string[] Hair = { "shoulder", "bob", "pixie", "bun", "curly", "ponytail" };
        public static readonly string[] HairNames = { "Shoulder length", "Classic bob", "Pixie crop", "Low bun", "Soft curls", "Ponytail" };
        public static readonly Color[] HairColors = { SidUI.Hex("#5E3B26"), SidUI.Hex("#2B211C"), SidUI.Hex("#8C4A2F"), SidUI.Hex("#C8A66E"), SidUI.Hex("#9A948B"), SidUI.Hex("#C9C7C2"), SidUI.Hex("#E6E2DA"), SidUI.Hex("#A35A32") };
        public static readonly string[] Skins = { "fair", "light", "tan", "brown", "deep" };
        public static readonly Color[] SkinColors = { SidUI.Hex("#F6D3BE"), SidUI.Hex("#EDBE9D"), SidUI.Hex("#D9A07A"), SidUI.Hex("#B07650"), SidUI.Hex("#7E5136") };
        public static readonly Color[] Clothes = { SidUI.Hex("#E7DFCF"), SidUI.Hex("#8FA89A"), SidUI.Hex("#2F4558"), SidUI.Hex("#C9877F"), SidUI.Hex("#C99B3A"), SidUI.Hex("#4F7F80"), SidUI.Hex("#7D3A45"), SidUI.Hex("#F2F1ED"), SidUI.Hex("#3E4C63"), SidUI.Hex("#6B6455") };

        // ------------------------------------------------------------ the starting hero
        /// <summary>Update 2.0: everyone starts as Alex (hero_explorer, the newest hero).  Leo and Mia are no longer
        /// offered; their assets stay in the project untouched.  Other bodies are worn through the wardrobe
        /// (SidCharacterCatalog), identified by SidLook.modelId.</summary>
        public static readonly (string id, string name, string blurb)[] Heroes =
        {
            ("hero_explorer", "Alex", "A friendly explorer in a cream-and-olive hoodie. Alex is always ready for a coastal walk and a new discovery."),
        };
        public const string DefaultModel = "hero_explorer";
        /// <summary>The legacy save index of Alex (0 Leo, 1 Mia, 2 Alex): written into SidLook.hero so older builds load Alex too.</summary>
        public const int LegacyAlexIndex = 2;
        /// <summary>The model a look wears: its modelId, or Alex for older saves (every legacy hero index maps to Alex).</summary>
        public static string ModelId(SidLook look) => look != null && !string.IsNullOrEmpty(look.modelId) ? look.modelId : DefaultModel;
        /// <summary>Index into the one-hero table, kept for callers that still think in hero slots.</summary>
        public static int HeroIndex(SidLook look) => 0;
        public static bool IsHero(SidCharacter body) => body && body.castId != null && body.castId.StartsWith("hero");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void HookMigration() { SidSave.OnMigrate -= Migrate; SidSave.OnMigrate += Migrate; }
        /// <summary>Saves from before the wardrobe have no modelId: they wear Alex, whatever hero index they stored.</summary>
        static void Migrate(SidState s)
        {
            if (s.look == null) s.look = new SidLook();
            if (string.IsNullOrEmpty(s.look.modelId)) s.look.modelId = DefaultModel;
            s.look.hero = LegacyAlexIndex;
        }

        /// <summary>Hairstyle and colours for the tintable base body ("player", used for co-op avatars of very old
        /// builds).  Every other body is fully painted: tinting it would copy and recolour its shared materials.</summary>
        public static void Apply(SidCharacter body, SidLook look)
        {
            if (!body || body.castId != "player" || look == null) return;
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name;
                if (n.Contains("Hair_"))
                {
                    string style = n.Substring(n.IndexOf("Hair_") + 5);
                    r.enabled = style == Hair[Mathf.Clamp(look.hair, 0, Hair.Length - 1)];
                }
                var mats = r.materials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i]; if (!m) continue;
                    if (m.name.StartsWith("CH_Hair")) m.SetColor("_Color", look.hairColor * 0.85f);
                    else if (m.name.StartsWith("CH_Cloth_player_top")) m.SetColor("_Color", look.top);
                    else if (m.name.StartsWith("CH_Cloth_player_bottom")) m.SetColor("_Color", look.bottom);
                    else if (m.name.StartsWith("CH_Shoe_player")) m.SetColor("_Color", look.shoes);
                    else if (m.name.StartsWith("CH_Skin_player")) m.SetColor("_Color", SkinColors[Mathf.Clamp(look.skin, 0, SkinColors.Length - 1)]);
                }
                r.materials = mats;
            }
        }
    }
}
