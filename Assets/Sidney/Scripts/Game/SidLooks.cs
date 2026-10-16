using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Player appearance: hairstyle (separate hair meshes in the player model),
    /// hair colour, skin tone (texture swap) and clothing colours (material tints).</summary>
    public static class SidLooks
    {
        public static readonly string[] Hair = { "shoulder", "bob", "pixie", "bun", "curly", "ponytail" };
        public static readonly string[] HairNames = { "Shoulder length", "Classic bob", "Pixie crop", "Low bun", "Soft curls", "Ponytail" };
        public static readonly Color[] HairColors = { SidUI.Hex("#5E3B26"), SidUI.Hex("#2B211C"), SidUI.Hex("#8C4A2F"), SidUI.Hex("#C8A66E"), SidUI.Hex("#9A948B"), SidUI.Hex("#C9C7C2"), SidUI.Hex("#E6E2DA"), SidUI.Hex("#A35A32") };
        public static readonly string[] Skins = { "fair", "light", "tan", "brown", "deep" };
        public static readonly Color[] SkinColors = { SidUI.Hex("#F6D3BE"), SidUI.Hex("#EDBE9D"), SidUI.Hex("#D9A07A"), SidUI.Hex("#B07650"), SidUI.Hex("#7E5136") };
        public static readonly Color[] Clothes = { SidUI.Hex("#E7DFCF"), SidUI.Hex("#8FA89A"), SidUI.Hex("#2F4558"), SidUI.Hex("#C9877F"), SidUI.Hex("#C99B3A"), SidUI.Hex("#4F7F80"), SidUI.Hex("#7D3A45"), SidUI.Hex("#F2F1ED"), SidUI.Hex("#3E4C63"), SidUI.Hex("#6B6455") };

        // ------------------------------------------------------------ the playable heroes
        public static readonly (string id, string name, string blurb)[] Heroes =
        {
            ("hero_boy", "Leo", "Curious and kind, never without his satchel. Leo can't pass a tide pool without peeking in."),
            ("hero_girl", "Mia", "Bright, bubbly and brave. Mia packed her whole life into a little green car and drove west to the sea."),
            ("hero_explorer", "Alex", "A friendly explorer in a cream-and-olive hoodie. Alex is always ready for a coastal walk and a new discovery."),
        };
        public static int HeroIndex(SidLook look) => Mathf.Clamp(look != null ? look.hero : 1, 0, Heroes.Length - 1);
        public static bool IsHero(SidCharacter body) => body && body.castId != null && body.castId.StartsWith("hero");

        /// <summary>Character select: one big card per hero with their portrait and a short blurb.</summary>
        public static void HeroPicker(RectTransform parent, SidLook look, Action changed)
        {
            look.hero = HeroIndex(look);
            var view = SidUI.Scroll(parent, out var row); view.Fill();
            var group = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            group.spacing = 18; group.padding = new RectOffset(4, 4, 4, 8);
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = group.childForceExpandHeight = true;
            group.childAlignment = TextAnchor.UpperLeft;
            SidUI.Fit(row);
            var cards = new Image[Heroes.Length];
            var states = new Text[Heroes.Length];
            for (int i = 0; i < Heroes.Length; i++)
            {
                int k = i;
                var card = SidUI.Panel(row, look.hero == i ? SidUI.Hex("#E3F0DC") : SidUI.Cream, SidUI.RoundLg, "Hero " + Heroes[i].name);
                ((RectTransform)card.transform).Flex(1, 0);
                var sizing = card.GetComponent<LayoutElement>(); sizing.minWidth = sizing.preferredWidth = 0;
                var column = card.gameObject.AddComponent<VerticalLayoutGroup>();
                column.padding = new RectOffset(16, 16, 18, 18); column.spacing = 10;
                column.childControlWidth = column.childControlHeight = true;
                column.childForceExpandWidth = true; column.childForceExpandHeight = false;
                cards[i] = card;
                var tex = Resources.Load<Texture2D>("Portraits/" + Heroes[i].id);
                var portrait = SidUI.New("Portrait", card.transform); portrait.Size(0, 148);
                var frame = SidUI.Panel(portrait, SidUI.Hex("#F6E9D2"), SidUI.Circle, "Frame");
                ((RectTransform)frame.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(148, 148));
                if (tex)
                {
                    var ic = SidUI.Icon(frame.transform, Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), Vector2.one * 0.5f), Color.white, 138);
                    ((RectTransform)ic.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(138, 138));
                }
                SidUI.Label(card.transform, Heroes[i].name, 32, SidUI.Title, SidUI.Ink, TextAnchor.UpperCenter);
                states[i] = SidUI.Label(card.transform, look.hero == i ? "Selected" : "Choose " + Heroes[i].name, 17, SidUI.Heavy, SidUI.SageDark, TextAnchor.MiddleCenter);
                SidUI.Label(card.transform, Heroes[i].blurb, 18, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperCenter);
                var b = card.gameObject.AddComponent<Button>(); b.targetGraphic = card;
                b.onClick.AddListener(() =>
                {
                    look.hero = k;
                    for (int j = 0; j < cards.Length; j++)
                    {
                        cards[j].color = j == k ? SidUI.Hex("#E3F0DC") : SidUI.Cream;
                        states[j].text = j == k ? "Selected" : "Choose " + Heroes[j].name;
                    }
                    SidAudio.Click(); changed?.Invoke();
                });
            }
        }

        public static void Apply(SidCharacter body, SidLook look)
        {
            if (!body || IsHero(body)) return;          // the heroes are fully painted; nothing to tint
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

        /// <summary>Editing panel used by the character creator and the wardrobe.</summary>
        public static void Editor(RectTransform parent, SidLook look, Action changed)
        {
            var col = SidUI.VStack(parent, 18); col.Fill();
            Row(col, "Hairstyle", HairNames.Length, i => HairNames[i], i => look.hair == i, i => { look.hair = i; changed(); }, null);
            Swatches(col, "Hair colour", HairColors, c => look.hairColor = c, changed);
            Row(col, "Skin tone", Skins.Length, i => char.ToUpper(Skins[i][0]) + Skins[i].Substring(1), i => look.skin == i, i => { look.skin = i; changed(); }, null);
            Swatches(col, "Top", Clothes, c => look.top = c, changed);
            Swatches(col, "Trousers", Clothes, c => look.bottom = c, changed);
        }

        static void Row(Transform parent, string label, int n, Func<int, string> name, Func<int, bool> on, Action<int> pick, Color[] colors)
        {
            var row = SidUI.HStack(parent, 10); row.Size(0, 62);
            var l = SidUI.Label(row, label, 24, SidUI.Heavy, SidUI.InkSoft); ((RectTransform)l.transform).Size(170, 60);
            var buttons = new Button[n];
            for (int i = 0; i < n; i++)
            {
                int k = i;
                buttons[i] = SidUI.Button(row, name(i), null, on(i) ? SidUI.Style.Primary : SidUI.Style.Secondary, 20, 0, 54);
                ((RectTransform)buttons[i].transform).Size(Mathf.Max(110, name(i).Length * 11 + 36), 54);
                buttons[i].onClick.AddListener(() =>
                {
                    pick(k);
                    for (int j = 0; j < n; j++)
                    {
                        ((Image)buttons[j].targetGraphic).color = j == k ? SidUI.Sage : SidUI.Cream; buttons[j].GetComponent<Image>().color = j == k ? SidUI.SageDark : SidUI.Hex("#E0CCB3");
                        buttons[j].GetComponentInChildren<Text>().color = j == k ? Color.white : SidUI.Ink;
                    }
                    SidAudio.Click();
                });
            }
        }

        static void Swatches(Transform parent, string label, Color[] colors, Action<Color> set, Action changed)
        {
            var row = SidUI.HStack(parent, 10); row.Size(0, 62);
            var l = SidUI.Label(row, label, 24, SidUI.Heavy, SidUI.InkSoft); ((RectTransform)l.transform).Size(170, 60);
            foreach (var c in colors)
            {
                var cc = c;
                var img = SidUI.Panel(row, c, SidUI.Circle, "Swatch"); ((RectTransform)img.transform).Size(52, 52);
                var b = img.gameObject.AddComponent<Button>(); b.onClick.AddListener(() => { set(cc); changed(); SidAudio.Click(); });
                img.gameObject.AddComponent<SidHover>();
                var o = img.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0, 0, 0, 0.2f); o.effectDistance = new Vector2(2, -2);
            }
        }
    }
}
