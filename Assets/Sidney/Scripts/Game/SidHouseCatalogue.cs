using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The catalogue at Harbour Homes Realty, where houses are bought.  Switching between the houses you own is in the
    /// phone (My House, SidPhoneScreen.House.cs).</summary>
    public sealed class SidHouseCatalogue : MonoBehaviour
    {
        SidHousing housing;
        RectTransform list;
        RawImage photograph;
        Text heading, description, status, buttonText;
        Button action;
        SidHouseType selected;
        RenderTexture image;

        public static void Open()
        {
            var hs = SidHousing.I;
            if (!hs || !hs.Ready || SidSave.State == null) return;
            if (!SidRoom.Current || SidStore.Get(StoreId)?.room != SidRoom.Current) return;
            Create(hs, true);
        }

        internal const string StoreId = "realestate";

        static SidHouseCatalogue Create(SidHousing hs, bool window)
        {
            var body = SidUI.Modal("Harbour Homes Realty", out var root, 1030, 708,
                "House catalogue", SidWindows.CloseTop);
            var view = root.AddComponent<SidHouseCatalogue>();
            view.housing = hs;
            if (window) SidWindows.Push(root, null);
            view.Build(body);
            view.Refresh();
            SidHouseOffers.Changed += view.Refresh;
            return view;
        }

        /// <summary>The catalogue as Summer's tutorial shows it (SidSlideTour, SH-094): the same card at the top left of the
        /// screen, without its Close button or the shade over the room, so the room's marker stays in view beside it.  It is
        /// no window (a window hides the markers): the slide takes it down with <see cref="EndPreview"/>.</summary>
        internal static void Preview()
        {
            EndPreview();
            var hs = SidHousing.I;
            if (!hs || !hs.Ready || SidSave.State == null) return;
            preview = Create(hs, false);
            preview.GetComponent<Image>().color = Color.clear;
            var card = PreviewCard;
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0, 1);
            card.anchoredPosition = new Vector2(24, -24);
            var close = card.Find("Button Close");
            if (close) close.gameObject.SetActive(false);
        }

        internal static void EndPreview()
        {
            if (preview) { preview.gameObject.SetActive(false); Destroy(preview.gameObject); }
            preview = null;
        }

        static SidHouseCatalogue preview;
        /// <summary>The card of the tutorial's catalogue, while it is up (null otherwise).</summary>
        internal static RectTransform PreviewCard => preview ? preview.transform.Find("Card") as RectTransform : null;

        void Build(RectTransform body)
        {
            var scroll = SidUI.Scroll(body, out list);
            var rows = list.gameObject.AddComponent<VerticalLayoutGroup>();
            rows.spacing = 9; rows.childControlWidth = rows.childControlHeight = true;
            rows.childForceExpandWidth = true; rows.childForceExpandHeight = false;
            list.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.Place(Vector2.zero, new Vector2(.36f, 1), Vector2.zero, new Vector2(-16, 0));
            var panel = SidUI.Panel(body, SidUI.Hex("#D8EBE6"), SidUI.RoundLg, "House preview");
            panel.rectTransform.Place(new Vector2(.36f,.39f), Vector2.one, new Vector2(0,6), Vector2.zero);
            photograph = SidUI.New("Exterior", panel.transform).gameObject.AddComponent<RawImage>();
            photograph.rectTransform.Fill(6); photograph.raycastTarget = false;
            heading = SidUI.Label(body, "", 32, SidUI.Title, SidUI.Ink, TextAnchor.MiddleLeft);
            heading.rectTransform.Place(new Vector2(.36f,.28f), new Vector2(1,.39f), Vector2.zero, Vector2.zero);
            description = SidUI.Label(body, "", 19, SidUI.Body, SidUI.Ink, TextAnchor.UpperLeft);
            description.rectTransform.Place(new Vector2(.36f,.12f), new Vector2(1,.28f), Vector2.zero, Vector2.zero);
            status = SidUI.Label(body, "", 19, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleLeft);
            status.rectTransform.Place(new Vector2(.36f,0), new Vector2(.68f,.11f), Vector2.zero, Vector2.zero);
            action = SidUI.Button(body, "", Act, SidUI.Style.Primary, 22);
            action.GetComponent<RectTransform>().Place(new Vector2(.69f,0), new Vector2(1,.11f), Vector2.zero, Vector2.zero);
            buttonText = action.GetComponentInChildren<Text>();
        }

        void Refresh()
        {
            var entries = housing.types.Where(t => t != null && t.prefab &&
                (housing.OwnsDesign(t) || SidHouseOffers.Listed(t.id)))
                .OrderBy(t => t == housing.Starter ? -1 : t.Cost).ThenBy(t => t.label).ToList();
            SidUI.Clear(list);
            foreach (var design in entries)
            {
                string tag = design.id == housing.Owned?.type ? "Current home" : housing.OwnsDesign(design) ? "Owned" :
                    SidHouseOffers.ForSale(design.id) ? design.Cost.ToString("N0") + " coins" : "Off market";
                var tile = SidUI.Button(list, design.label + "\n<size=17>" + tag + "</size>", () => Select(design), SidUI.Style.Secondary, 22, 0, 76);
                var swatch = SidUI.Panel(tile.transform, design.swatch, SidUI.Circle, "House colour");
                swatch.rectTransform.At(new Vector2(0,.5f), new Vector2(10,0), new Vector2(16,16));
                swatch.raycastTarget = false;
            }
            if (entries.Count > 0) Select(entries.Contains(selected) ? selected : entries.FirstOrDefault(t => t.id == housing.Owned?.type) ?? entries[0]);
        }

        void Select(SidHouseType design)
        {
            selected = design;
            heading.text = design.label;
            description.text = design.desc;
            bool owned = housing.OwnsDesign(design);
            bool offered = SidHouseOffers.ForSale(design.id);
            status.text = SidSave.State.coins.ToString("N0") + " coins available";
            buttonText.text = owned ? "Owned" : offered ? "Buy · " + design.Cost.ToString("N0") : "Off market";
            action.interactable = !owned && offered && SidSave.State.coins >= design.Cost;
            ShowExterior(design);
        }

        void Act()
        {
            if (selected == null) return;
            if (!SidRoom.Current || SidStore.Get("realestate")?.room != SidRoom.Current || housing.OwnsDesign(selected) ||
                !SidHouseOffers.ForSale(selected.id)) { Refresh(); return; }
            var state = SidSave.State;
            if (state.Spend(selected.Cost, selected.label, "Harbour Homes Realty"))
            {
                state.ownedHouseDesigns.Add(selected.id);
                SidGame.I.SaveNow(false);
                SidAudio.Play("coin", .65f);
            }
            Refresh();
        }

        void ShowExterior(SidHouseType design)
        {
            if (!SidHousePhoto.CanTake) return;
            if (!image) photograph.texture = image = new RenderTexture(600, 320, 24);
            SidHousePhoto.Take(design, image);
        }

        void OnDestroy()
        {
            SidHouseOffers.Changed -= Refresh;
            if (image) { image.Release(); Destroy(image); }
        }
    }
}
