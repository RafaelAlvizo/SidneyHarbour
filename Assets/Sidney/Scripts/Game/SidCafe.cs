using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Beacon Bakery counter shift: build each customer's order before they get impatient.</summary>
    public class SidCafe : SidMini
    {
        class Order { public string who, name; public string[] recipe; public float patience, max; public RectTransform card; public Image bar; }
        static readonly (string name, string[] recipe)[] Menu = {
            ("Latte", new[] { "Espresso", "Steamed milk" }), ("Cappuccino", new[] { "Espresso", "Milk foam" }), ("Americano", new[] { "Espresso", "Hot water" }),
            ("London fog", new[] { "Earl grey", "Steamed milk", "Vanilla" }), ("Hot chocolate", new[] { "Cocoa", "Steamed milk" }), ("Mocha", new[] { "Espresso", "Cocoa", "Steamed milk" }),
            ("Scone & tea", new[] { "Earl grey", "Scone" }), ("Cinnamon bun", new[] { "Cinnamon bun" }) };
        static readonly string[] Ingredients = { "Espresso", "Steamed milk", "Milk foam", "Hot water", "Earl grey", "Cocoa", "Vanilla", "Scone", "Cinnamon bun" };
        readonly List<Order> queue = new List<Order>();
        readonly List<string> cup = new List<string>();
        RectTransform queueRow, cupStack; Text timerT, earnT; float shift = 120, nextCustomer; int served, earned, mistakes;

        public static void Open() { new GameObject("Cafe").AddComponent<SidCafe>().Begin(); }

        void Begin()
        {
            Frame("Behind the Counter", "Beacon Bakery · Rosa is counting on you", SidUI.Hex("#B98A5E"));
            queueRow = SidUI.HStack(stage, 20, 0, TextAnchor.UpperLeft, true); queueRow.Place(new Vector2(0, 0.55f), Vector2.one, Vector2.zero, Vector2.zero);
            var bottom = SidUI.New("Bottom", stage); bottom.Place(Vector2.zero, new Vector2(1, 0.53f), Vector2.zero, Vector2.zero);
            var grid = SidUI.Grid(bottom, new Vector2(230, 84), new Vector2(14, 14), 3); grid.Place(Vector2.zero, new Vector2(0.62f, 1), Vector2.zero, Vector2.zero);
            foreach (var ing in Ingredients) { var i = ing; SidUI.Button(grid, ing, () => { if (cup.Count < 4) { cup.Add(i); RedrawCup(); SidAudio.Play("pour", 0.4f, true); } }, SidUI.Style.Tile, 22); }
            var right = SidUI.Panel(bottom, SidUI.Cream, SidUI.RoundLg, "Cup"); var rr = ((RectTransform)right.transform).Place(new Vector2(0.64f, 0), Vector2.one, Vector2.zero, Vector2.zero);
            var ct = SidUI.Label(rr, "IN THE CUP", 20, SidUI.Heavy, SidUI.Sage, TextAnchor.UpperLeft); ((RectTransform)ct.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(26, -50), new Vector2(-20, -14));
            cupStack = SidUI.VStack(rr, 8, 0); cupStack.Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(26, 100), new Vector2(-26, -60));
            var row = SidUI.HStack(rr, 12, 0, TextAnchor.MiddleCenter); row.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(20, 18), new Vector2(-20, 86));
            SidUI.Button(row, "Start over", () => { cup.Clear(); RedrawCup(); }, SidUI.Style.Secondary, 22, 180, 62);
            SidUI.Button(row, "Serve", Serve, SidUI.Style.Primary, 24, 200, 62);
            timerT = SidUI.Label(titleT.transform.parent, "", 26, SidUI.Heavy, Color.white, TextAnchor.MiddleRight);
            ((RectTransform)timerT.transform).Place(Vector2.zero, Vector2.one, new Vector2(0, 0), new Vector2(-560, 0));
            earnT = subT;
            nextCustomer = 0.5f;
        }

        void RedrawCup()
        {
            SidUI.Clear(cupStack);
            foreach (var c in cup) { var p = SidUI.Panel(cupStack, SidUI.PaperDark, SidUI.Pill, c); ((RectTransform)p.transform).Size(0, 46); var t = SidUI.Label(p.transform, c, 22, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter); ((RectTransform)t.transform).Fill(); }
        }

        void Update()
        {
            if (!running) return;
            shift -= Time.deltaTime;
            timerT.text = Mathf.CeilToInt(Mathf.Max(0, shift)) + "s";
            earnT.text = "Served " + served + " · Earned " + earned + " coins";
            nextCustomer -= Time.deltaTime;
            if (nextCustomer <= 0 && queue.Count < 4 && shift > 8) { nextCustomer = UnityEngine.Random.Range(5f, 9f); AddCustomer(); }
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                var o = queue[i]; o.patience -= Time.deltaTime;
                SidUI.SetBar(o.bar, o.patience / o.max); o.bar.color = Color.Lerp(SidUI.Coral, SidUI.Sage, o.patience / o.max);
                if (o.patience <= 0) { Destroy(o.card.gameObject); queue.RemoveAt(i); mistakes++; }
            }
            if (shift <= 0) Finish();
        }

        void AddCustomer()
        {
            var people = SidCast.People;
            var p = people[UnityEngine.Random.Range(0, people.Count)];
            var m = Menu[UnityEngine.Random.Range(0, Menu.Length)];
            var o = new Order { who = p.first, name = m.name, recipe = m.recipe, max = 32, patience = 32 };
            var card = SidUI.Panel(queueRow, SidUI.Cream, SidUI.RoundLg, "Order", true); o.card = (RectTransform)card.transform; o.card.Size(330, 0);
            var tex = Resources.Load<Texture2D>("Portraits/" + p.id);
            var ic = SidUI.Icon(o.card, tex ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), Vector2.one * 0.5f) : SidUI.Circle, Color.white, 110);
            ((RectTransform)ic.transform).At(new Vector2(0, 1), new Vector2(20, -20), new Vector2(110, 110));
            var n = SidUI.Label(o.card, p.first, 28, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft); ((RectTransform)n.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(146, -64), new Vector2(-14, -20));
            var w = SidUI.Label(o.card, "\"" + m.name + ", please!\"\n<size=19>" + string.Join(" + ", m.recipe) + "</size>", 23, SidUI.Bold, SidUI.InkSoft, TextAnchor.UpperLeft);
            ((RectTransform)w.transform).Place(new Vector2(0, 0), new Vector2(1, 1), new Vector2(24, 50), new Vector2(-14, -140));
            o.bar = SidUI.Bar(o.card, 1, SidUI.Sage, 0, 14); var br = (RectTransform)o.bar.transform.parent; br.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(24, 18), new Vector2(-24, 32));
            queue.Add(o);
            SidAudio.Play("bell", 0.5f, true);
        }

        void Serve()
        {
            if (queue.Count == 0 || cup.Count == 0) return;
            var match = queue.FirstOrDefault(o => o.recipe.OrderBy(x => x).SequenceEqual(cup.OrderBy(x => x)));
            if (match != null)
            {
                int tip = Mathf.RoundToInt(3 * match.patience / match.max);
                int pay = 5 + tip; earned += pay; served++;
                SidAudio.Play("coin", 0.6f, true);
                Destroy(match.card.gameObject); queue.Remove(match);
            }
            else { mistakes++; SidAudio.Play("ui_error", 0.5f, true); }
            cup.Clear(); RedrawCup();
        }

        void Finish()
        {
            var s = SidSave.State;
            s.coins += earned; s.coffeesServed += served; s.Friend("rosa").points += 10 + served * 4; s.Add("scone", 1);
            int stars = served >= 10 ? 3 : served >= 6 ? 2 : 1;
            Results(stars == 3 ? "Rosa is impressed!" : "Shift done!", stars, "You served " + served + " customers and earned " + earned + " coins.\nRosa slips you a warm scone for the road.");
        }
    }
}
