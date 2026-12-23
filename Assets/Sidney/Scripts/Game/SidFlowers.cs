using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Seaside Florist: arrange a bouquet to suit the customer's mood.</summary>
    public class SidFlowers : SidMini
    {
        static readonly (string name, Color c, string[] moods)[] Stems = {
            ("Rose", new Color(0.86f, 0.35f, 0.42f), new[] { "Romantic" }), ("Sweet pea", new Color(0.85f, 0.6f, 0.85f), new[] { "Romantic", "Calm" }),
            ("Dahlia", new Color(0.95f, 0.5f, 0.3f), new[] { "Sunny" }), ("Hydrangea", new Color(0.55f, 0.65f, 0.9f), new[] { "Seaside", "Calm" }),
            ("Daisy", new Color(0.97f, 0.97f, 0.92f), new[] { "Seaside", "Sunny" }), ("Lavender", new Color(0.6f, 0.52f, 0.8f), new[] { "Calm" }),
            ("Sunflower", new Color(0.97f, 0.78f, 0.2f), new[] { "Sunny" }), ("Delphinium", new Color(0.3f, 0.45f, 0.85f), new[] { "Seaside" }),
            ("Eucalyptus", new Color(0.55f, 0.7f, 0.62f), new[] { "Calm", "Seaside", "Romantic", "Sunny" }) };
        static readonly (string mood, string who, string line)[] Requests = {
            ("Romantic", "a nervous young man", "It's our first anniversary. Something that says 'I adore you'."),
            ("Seaside", "a visitor from Calgary", "Something that reminds me of the ocean, to take home."),
            ("Sunny", "a shopper from the market", "For my granddaughter's recital. Bright and happy!"),
            ("Calm", "a nurse from Saanich Peninsula Hospital", "For a patient who needs a peaceful room.") };
        readonly List<int> picked = new List<int>();
        RectTransform vase; (string mood, string who, string line) req; int round; int totalStars;

        public static void Open() { new GameObject("Florist").AddComponent<SidFlowers>().Begin(); }

        void Begin()
        {
            Frame("Seaside Florist", "Arrange a bouquet", SidUI.Hex("#9C7FA8"));
            NewRound();
        }

        void NewRound()
        {
            SidUI.Clear(stage); picked.Clear();
            req = Requests[(SidSave.State.day + round) % Requests.Length];
            var top = SidUI.Label(stage, "<b>Order for " + req.who + "</b> — \"" + req.line + "\"   <color=#6F8F7A>Mood: " + req.mood + "</color>", 27, SidUI.Body, SidUI.Ink, TextAnchor.UpperLeft);
            ((RectTransform)top.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -80), Vector2.zero);
            var grid = SidUI.Grid(stage, new Vector2(200, 150), new Vector2(14, 14), 3); grid.Place(new Vector2(0, 0), new Vector2(0.48f, 1), new Vector2(0, 90), new Vector2(0, -100));
            for (int i = 0; i < Stems.Length; i++)
            {
                int k = i;
                var b = SidUI.Button(grid, "", () => Add(k), SidUI.Style.Tile);
                var bloom = SidUI.Icon(b.transform, SidUI.Circle, Stems[i].c, 70); ((RectTransform)bloom.transform).At(new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(70, 70));
                var n = SidUI.Label(b.transform, Stems[i].name, 22, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter); ((RectTransform)n.transform).Place(Vector2.zero, new Vector2(1, 0), new Vector2(0, 10), new Vector2(0, 54));
            }
            var right = SidUI.Panel(stage, SidUI.Cream, SidUI.RoundLg, "Vase"); var rr = ((RectTransform)right.transform).Place(new Vector2(0.5f, 0), Vector2.one, new Vector2(0, 0), new Vector2(0, -100));
            vase = SidUI.New("Bouquet", rr); vase.Place(new Vector2(0.15f, 0.25f), new Vector2(0.85f, 0.95f), Vector2.zero, Vector2.zero);
            var pot = SidUI.Panel(rr, SidUI.Sea, SidUI.RoundLg, "Pot"); ((RectTransform)pot.transform).At(new Vector2(0.5f, 0), new Vector2(0, 110), new Vector2(220, 170));
            var row = SidUI.HStack(rr, 12, 0, TextAnchor.MiddleCenter); row.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(20, 16), new Vector2(-20, 86));
            SidUI.Button(row, "Start over", () => { picked.Clear(); Redraw(); }, SidUI.Style.Secondary, 22, 180, 62);
            SidUI.Button(row, "Wrap it up", Wrap, SidUI.Style.Primary, 24, 220, 62);
        }

        void Add(int k) { if (picked.Count >= 7) return; picked.Add(k); Redraw(); SidAudio.Play("fabric", 0.4f, true); }

        void Redraw()
        {
            SidUI.Clear(vase);
            for (int i = 0; i < picked.Count; i++)
            {
                float a = (i - (picked.Count - 1) / 2f) * 14f;
                var stem = SidUI.Panel(vase, new Color(0.35f, 0.55f, 0.35f), null, "Stem"); stem.sprite = null;
                var sr = (RectTransform)stem.transform; sr.anchorMin = sr.anchorMax = new Vector2(0.5f, 0); sr.pivot = new Vector2(0.5f, 0); sr.sizeDelta = new Vector2(6, 280); sr.localRotation = Quaternion.Euler(0, 0, -a);
                var bloom = SidUI.Icon(sr, SidUI.Circle, Stems[picked[i]].c, Stems[picked[i]].name == "Eucalyptus" ? 70 : 90);
                ((RectTransform)bloom.transform).At(new Vector2(0.5f, 1), new Vector2(0, 30), new Vector2(90, 90));
            }
        }

        void Wrap()
        {
            if (picked.Count < 3) { SidHUD.I.Toast("A bouquet needs at least 3 stems", SidUI.Coral); return; }
            float fit = picked.Count(p => Stems[p].moods.Contains(req.mood)) / (float)picked.Count;
            int variety = picked.Distinct().Count();
            bool greenery = picked.Any(p => Stems[p].name == "Eucalyptus");
            float score = fit * 0.65f + Mathf.Min(variety, 4) / 4f * 0.25f + (greenery ? 0.1f : 0);
            int stars = score > 0.8f ? 3 : score > 0.55f ? 2 : 1;
            totalStars += stars; round++;
            var s = SidSave.State;
            int pay = SidEconomy.FlowersBase + stars * SidEconomy.FlowersPerStar; s.coins += pay; s.flowersArranged++; s.Friend("evelyn").points += 8 + stars * 4;
            if (round == 1) s.Add("bouquet", 1);
            Results(stars == 3 ? "Perfect!" : stars == 2 ? "Lovely bouquet" : "A good start", stars,
                (fit > 0.7f ? "It suits the mood beautifully. " : "Flowers that match the mood a little more would suit it better. ") + (greenery ? "The eucalyptus is a nice touch. " : "A sprig of greenery would frame it. ") + "\n+" + pay + " coins" + (round == 1 ? " · you keep a spare bouquet" : ""));
        }

    }
}
