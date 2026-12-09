using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    internal static class SidDriveMenu
    {
        const int Width = 792, PageSize = 6;
        static readonly Color Navy = SidUI.Hex("#1A3355"), Cream = SidUI.Hex("#F8F6E7");
        static readonly Vector2 TopLeft = new Vector2(0, 1);
        static int lastClose = -10;
        internal static bool ConsumesClick => SidWindows.HasOpen || Time.frameCount <= lastClose + 1;

        internal sealed class Place
        {
            internal readonly string label, icon;
            internal readonly SidInteractable door;
            readonly Transform outside;
            internal Vector3 position => outside.position;
            internal bool Available => outside && IsEntrance(door);

            internal Place(string label, string icon, SidInteractable door, Transform outside)
            {
                this.label = label; this.icon = icon; this.door = door; this.outside = outside;
            }
        }

        // The interior can be asleep until the player goes through the door.
        static bool IsEntrance(SidInteractable door) => door && door.isActiveAndEnabled &&
            door.kind == SidKind.Door && door.interior && door.target && door.Available &&
            !door.occupied && !SidRoom.Of(door.transform) && SidRoom.Of(door.target);

        internal static IEnumerable<Place> Places()
        {
            var housing = SidHousing.I;
            if (housing && housing.HouseDoor && housing.HouseOutside)
            {
                var door = housing.HouseDoor.GetComponent<SidInteractable>();
                if (IsEntrance(door)) yield return new Place("My home", "house", door, housing.HouseOutside);
            }

            var entrances = SidInteractable.All.Where(IsEntrance).ToLookup(d => SidRoom.Of(d.target));
            var stores = SidStore.All.Where(s => s && s.outside && s.room && !string.IsNullOrWhiteSpace(s.label) &&
                (s.kind == SidStore.Kind.Shop || s.kind == SidStore.Kind.Residence || s.kind == SidStore.Kind.Apartment))
                .OrderBy(s => s.kind == SidStore.Kind.Apartment).ThenBy(s => s.label, StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<SidInteractable>();
            foreach (var store in stores)
            {
                var door = entrances[store.room].OrderBy(d => (d.transform.position - store.DoorPosition).sqrMagnitude).FirstOrDefault();
                if (door && seen.Add(door)) yield return new Place(store.label, IconFor(store), door, store.outside);
            }
        }

        static string IconFor(SidStore store)
        {
            if (store.kind == SidStore.Kind.Residence) return "house";
            if (store.kind == SidStore.Kind.Apartment) return "window";
            switch (store.id)
            {
                case "supplies": return "yarn";
                case "books": return "book";
                case "cafe": return "teacup";
                case "flowers": return "tulip";
                case "wardrobe": return "ribbon";
                case "furniture": return "couch";
                case "realestate": return "house";
                case "dealership": return "wheel";
                case "arcade": return "joystick";
                default: return "basket";
            }
        }

        static RectTransform Box(Graphic image, float x, float y, float w, float h) =>
            image.rectTransform.At(TopLeft, new Vector2(x, -y), new Vector2(w, h));

        static RectTransform Sheet(string title, int height)
        {
            var dim = SidUI.Panel(SidUI.RootRT, new Color(.09f,.15f,.22f,.46f), name: "Driving menu");
            dim.sprite = null; dim.rectTransform.Fill();
            var frame = SidUI.Panel(dim.transform, Navy, SidUI.RoundLg, "Postcard", true);
            var panel = frame.rectTransform.At(Vector2.one * .5f, Vector2.zero, new Vector2(Width, height));
            var fit = frame.gameObject.AddComponent<SidScreenFit>();
            fit.designSize = panel.sizeDelta; fit.Refresh();
            var paper = SidUI.Panel(panel, Cream, SidUI.RoundLg, "Paper");
            paper.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(4,8), new Vector2(-4,-4));

            var art = Resources.Load<Texture2D>("UI/Title/background");
            var banner = SidUI.Panel(panel, SidUI.Hex("#A6D6DC"), SidUI.Round, "Harbour illustration");
            Box(banner, 14, 14, Width - 28, 146);
            if (art)
            {
                banner.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                var picture = SidUI.New("Title screen harbour", banner.transform).gameObject.AddComponent<RawImage>();
                picture.texture = art;
                float crop = Mathf.Min(1f, (float)art.width / art.height * 146 / (Width - 28));
                picture.uvRect = new Rect(0, .40f - crop * .5f, 1, crop);
                picture.rectTransform.Fill(); picture.raycastTarget = false;
            }
            var headline = SidUI.Label(panel, title, 42, Resources.Load<Font>("Fonts/Fredoka-Bold"), Navy);
            Box(headline, 33, 168, Width - 66, 58);
            var close = SidUI.CloseButton(panel, SidWindows.CloseTop, 44);
            close.GetComponent<RectTransform>().At(new Vector2(1,1), new Vector2(-25,-25), new Vector2(44,44));
            SidWindows.Push(dim.gameObject, () => lastClose = Time.frameCount);
            return panel;
        }

        // Cream enamel buttons, navy lip and rounded lettering from the title menu.
        static Button Tile(Transform parent, string label, string icon, float x, float y, float w, float h, Action action)
        {
            var rim = SidUI.Panel(parent, Navy, SidUI.Round, label);
            Box(rim, x, y, w, h);
            var face = SidUI.Panel(rim.transform, Color.white, SidUI.Round, "Face");
            face.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(3,6), new Vector2(-3,-3));
            var button = rim.gameObject.AddComponent<Button>(); button.targetGraphic = face;
            var colours = button.colors;
            colours.normalColor = SidUI.Hex("#FFFDF2"); colours.highlightedColor = SidUI.Hex("#FFE6B6");
            colours.selectedColor = SidUI.Hex("#DBEFF5"); colours.pressedColor = SidUI.Hex("#F3D199");
            button.colors = colours;
            button.onClick.AddListener(() => { SidAudio.Play("ui_open", .32f, true); action(); });
            float inset = 12;
            if (icon != null)
            {
                var dye = icon == "house" || icon == "tulip" ? "#F7D9CC" : icon == "window" || icon == "teacup" ? "#D4EAE8" : "#E8E0F2";
                var badge = SidUI.Panel(face.transform, SidUI.Hex(dye), SidUI.Circle, "Illustration");
                badge.rectTransform.At(new Vector2(0,.5f), new Vector2(12,0), new Vector2(54,54));
                var sprite = Resources.Load<Sprite>("ArcadeGames/Emoji/" + icon);
                var image = SidUI.Icon(badge.transform, sprite, Color.white, 37);
                image.rectTransform.At(Vector2.one * .5f, Vector2.zero, new Vector2(37,37));
                inset = 77;
            }
            var caption = SidUI.Label(face.transform, label, icon == null ? 21 : 24, SidUI.Bold, Navy,
                icon == null ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
            caption.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(inset,2), new Vector2(-12,-2));
            caption.resizeTextForBestFit = true; caption.resizeTextMinSize = 16; caption.resizeTextMaxSize = caption.fontSize;
            return button;
        }

        internal static void Open(SidVehicle car)
        {
            if (!car || SidVehicle.Driving != car) return;
            var panel = Sheet("Where to?", 340);
            Tile(panel,"Drive around","wheel",32,233,352,76,SidWindows.CloseTop);
            Tile(panel,"Choose a destination","round_pushpin",398,233,362,76,() =>
            {
                SidWindows.CloseTop();
                Destinations(car);
            });
        }

        internal static void Destinations(SidVehicle car)
        {
            if (!car || SidVehicle.Driving != car) return;
            var panel = Sheet("Pick a destination", 592);
            var content = SidUI.New("Destinations", panel).Fill();
            var places = Places().ToList();
            void ShowPage(int requested)
            {
                SidUI.Clear(content);
                int pages = Mathf.Max(1, Mathf.CeilToInt(places.Count / (float)PageSize));
                int page = Mathf.Clamp(requested, 0, pages - 1);
                for (int i = 0; i < PageSize && page * PageSize + i < places.Count; i++)
                {
                    var stop = places[page * PageSize + i];
                    Tile(content, stop.label, stop.icon, 32 + (i % 2) * 370, 232 + (i / 2) * 91, 358, 80, () =>
                    {
                        if (!stop.Available)
                        {
                            places = Places().ToList(); ShowPage(page);
                            SidHUD.I?.Toast("That entrance is closed.", SidUI.Coral); return;
                        }
                        SidWindows.CloseTop();
                        if (SidVehicle.Driving == car && SidCarCall.DriveTo(car, stop.position))
                            SidHUD.I?.Toast("Driving to " + stop.label, SidUI.Sea, 2.5f);
                    });
                }
                if (places.Count == 0)
                {
                    var empty = SidUI.Label(content, "No entrances are open right now.", 24, SidUI.Bold, Navy, TextAnchor.MiddleCenter);
                    Box(empty,32,270,Width-64,110);
                }
                if (page > 0) Tile(content,"Previous",null,32,512,137,51,() => ShowPage(page-1));
                if (page+1 < pages) Tile(content,"Next",null,Width-169,512,137,51,() => ShowPage(page+1));
                var count = SidUI.Label(content, (page+1) + "  /  " + pages, 21, SidUI.Bold, Navy, TextAnchor.MiddleCenter);
                Box(count,Width/2-70,512,140,51);
            }
            ShowPage(0);
        }
    }
}
