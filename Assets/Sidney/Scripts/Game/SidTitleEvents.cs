using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The title screen's Events card, under Play: what's on in Sidney.  There are no events yet, so it shows
    /// placeholder ones marked "Coming soon"; replace <see cref="Upcoming"/> once events come from the server.</summary>
    public static class SidTitleEvents
    {
        public struct Event { public string title, blurb, when, icon; }

        /// <summary>Placeholders until there are real events.</summary>
        public static readonly Event[] Upcoming =
        {
            new Event { title = "Harbour Fishing Derby", blurb = "Catch fish with your town to fill the harbour jar.", when = "Soon", icon = "wave" },
            new Event { title = "Blossom Walk", blurb = "Find the petals hidden around Sidney with friends.", when = "Soon", icon = "butterfly" },
        };

        const float Width = 520, Pad = 20, Header = 40, Row = 72, Gap = 10;

        /// <summary>Build the card in the title block with its top-left corner at <paramref name="topLeft"/>.</summary>
        public static RectTransform Card(RectTransform block, Vector2 topLeft)
        {
            float height = Pad * 2 + Header + Upcoming.Length * (Row + Gap);
            var r = SidUI.New("Events", block).At(new Vector2(0, 1), topLeft, new Vector2(Width, height));
            var card = Card(r);
            var col = SidUI.VStack(card, Gap, (int)Pad); col.Fill();
            var head = SidUI.HStack(col, 10); head.Size(0, Header);
            var heading = SidUI.Label(head, "Events", 24, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleLeft, "Events heading");
            heading.rectTransform.Flex();
            SidUI.OneLine(heading, Width - Pad * 2 - 132 - 10, Header);
            var soon = SidUI.Panel(head, SidUI.Hex("#FFE3A3"), SidUI.Pill, "Coming soon"); ((RectTransform)soon.transform).Size(132, 32);
            var st = SidUI.Label(soon.transform, "Coming soon", 15, SidUI.Heavy, SidUI.Hex("#8A5A1C"), TextAnchor.MiddleCenter); st.rectTransform.Fill(4);
            SidUI.OneLine(st, 132 - 12, 30);
            foreach (var e in Upcoming) EventRow(col, e);
            return r;
        }

        /// <summary>A bright title card on a soft shadow that sits behind it (SidUI.Panel's own shadow is drawn over the
        /// card, which greys it beside the title's buttons).  Returns the card, filling <paramref name="holder"/>.</summary>
        internal static RectTransform Card(RectTransform holder)
        {
            var sh = SidUI.New("Shadow", holder); sh.Place(Vector2.zero, Vector2.one, new Vector2(-16, -24), new Vector2(16, 6));
            var si = sh.gameObject.AddComponent<UnityEngine.UI.Image>(); si.sprite = SidUI.Soft; si.type = UnityEngine.UI.Image.Type.Sliced; si.color = new Color(0.22f, 0.12f, 0.08f, 0.32f); si.raycastTarget = false;
            var card = SidUI.Panel(holder, SidUI.Cream, SidUI.RoundLg, "Card");
            return ((RectTransform)card.transform).Fill();
        }

        static void EventRow(Transform parent, Event e)
        {
            var row = SidUI.Panel(parent, SidUI.PaperDark, SidUI.Round, "Event " + e.title);
            var r = (RectTransform)row.transform; r.Size(0, Row);
            var disc = SidUI.Icon(r, SidUI.Circle, SidUI.Sea, 48);
            ((RectTransform)disc.transform).At(new Vector2(0, 0.5f), new Vector2(12, 0), new Vector2(48, 48));
            var sprite = Resources.Load<Sprite>("UI/icon_" + e.icon);
            if (sprite) { var ic = SidUI.Icon(disc.transform, sprite, Color.white, 28); ((RectTransform)ic.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(28, 28)); }
            const float textX = 74, whenW = 76;
            var title = SidUI.Label(r, e.title, 19, SidUI.Heavy, SidUI.Ink, TextAnchor.LowerLeft, "Event title");
            title.rectTransform.Place(new Vector2(0, 0.5f), Vector2.one, new Vector2(textX, 0), new Vector2(-whenW - 14, -6));
            SidUI.OneLine(title, Width - Pad * 2 - textX - whenW - 14, Row / 2 - 4);
            var blurb = SidUI.Label(r, e.blurb, 15, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Event blurb");
            blurb.rectTransform.Place(Vector2.zero, new Vector2(1, 0.5f), new Vector2(textX, 4), new Vector2(-whenW - 14, 0));
            SidUI.OneLine(blurb, Width - Pad * 2 - textX - whenW - 14, Row / 2 - 2);
            var when = SidUI.Panel(r, SidUI.Cream, SidUI.Pill, "When"); ((RectTransform)when.transform).At(new Vector2(1, 0.5f), new Vector2(-12, 0), new Vector2(whenW, 30));
            var wt = SidUI.Label(when.transform, e.when, 14, SidUI.Heavy, SidUI.InkSoft, TextAnchor.MiddleCenter); wt.rectTransform.Fill(2);
            SidUI.OneLine(wt, whenW - 8, 28);
        }
    }
}
