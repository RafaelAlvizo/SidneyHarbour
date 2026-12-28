using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using static SidneyHarbor.Game.SidPhoneKit;

namespace SidneyHarbor.Game
{
    /// <summary>My House, the phone's app for the houses you own (SH-087): your houses with a picture each, the one on your lot
    /// marked; choose another and Use This House builds it there (it is already paid for).  New houses are not sold on the phone:
    /// the card under the list says to buy one at Harbour Homes Realty and gives directions.</summary>
    public sealed partial class SidPhoneScreen
    {
        const string RealtyId = "realestate", RealtyName = "Harbour Homes Realty";
        const int PhotoWidth = 264, PhotoHeight = 192;            // twice the row's picture, for tall screens

        ScrollView houseList;
        Btn houseUse;
        string housePick, houseShown;
        float houseCheckAt;
        readonly Dictionary<string, VisualElement> houseRows = new Dictionary<string, VisualElement>();
        readonly Dictionary<string, RenderTexture> housePhotos = new Dictionary<string, RenderTexture>();
        readonly Queue<(SidHouseType design, VisualElement picture)> housePhotoQueue = new Queue<(SidHouseType, VisualElement)>();

        /// <summary>The houses the player owns: the one on their lot first, then by name.</summary>
        static List<SidHouseType> OwnedHouses()
        {
            var hs = SidHousing.I;
            if (!hs || SidSave.State == null) return new List<SidHouseType>();
            return hs.types.Where(t => t != null && t.prefab && hs.OwnsDesign(t))
                .OrderBy(t => t.id == hs.Owned?.type ? 0 : 1).ThenBy(t => t.label).ToList();
        }

        List<VisualElement> BuildHouseApp(VisualElement screen)
        {
            var parts = new List<VisualElement>();
            parts.Add(T("My House", "t-h5 house__title", screen));
            houseList = Scroll(screen, "house__list"); houseList.name = "House list"; parts.Add(houseList);
            var use = E("house__use", screen); parts.Add(use);
            houseUse = Button(use, "primary", "large", "Use This House", null, null, UseHouse);
            houseUse.root.name = "Button Use House"; houseUse.label.name = "House use text";
            var more = E("house__new", screen, "New house card"); parts.Add(more);
            var line = E("house__new-line", more);
            Pic("house", line, "ph-pic ph-pic--contain house__new-pic");
            var copy = E("house__new-copy", line);
            T("Want a new house?", "t-p-lg-bold t-wrap house__new-title", copy, "New house title");
            T("Buy one at " + RealtyName + ". Then pick it here.", "t-p-md t-wrap", copy, "New house text");
            var go = Button(more, "secondary", "medium", "Get Directions", "map-marker", null, () => Guide(RealtyId, RealtyName));
            go.root.name = "Button Realty Directions";
            Reg("house:use", houseUse.Press);
            Reg("house:realty", go.Press);
            housePick = SidHousing.I ? SidHousing.I.Owned?.type : null;
            houseShown = null; houseCheckAt = 0;
            UpdateHouse();
            return parts;
        }

        void UpdateHouse()
        {
            if (houseList == null) return;
            // one picture a frame: the list is there at once and its houses follow
            if (housePhotoQueue.Count > 0) { var (design, picture) = housePhotoQueue.Dequeue(); ShowPhoto(design, picture); }
            if (Time.unscaledTime < houseCheckAt) return;
            houseCheckAt = Time.unscaledTime + 0.4f;
            var hs = SidHousing.I;
            var owned = OwnedHouses();
            string now = hs?.Owned?.type + "|" + string.Join(",", owned.Select(t => t.id));
            if (now != houseShown) { houseShown = now; FillHouses(owned); }
            RefreshHouse();
        }

        void FillHouses(List<SidHouseType> owned)
        {
            houseList.Clear(); houseRows.Clear(); housePhotoQueue.Clear();
            foreach (var k in controls.Keys.Where(k => k.StartsWith("house:pick:")).ToList()) controls.Remove(k);
            string current = SidHousing.I ? SidHousing.I.Owned?.type : null;
            if (owned.All(t => t.id != housePick)) housePick = owned.FirstOrDefault()?.id;
            foreach (var t in owned)
            {
                string id = t.id;
                var row = E("house-row", houseList, "House " + id);
                var picture = E("house-row__pic", row);
                housePhotoQueue.Enqueue((t, picture));
                var copy = E("house-row__copy", row);
                T(t.label, "t-p-lg-bold t-wrap house-row__name", copy);
                T(id == current ? "Current home" : "Owned", "t-p-md house-row__tag" + (id == current ? " house-row__tag--current" : ""), copy, "House tag " + id);
                Icon("check", E("house-row__mark", row), "ph-icon--20");
                Pressable(row, () => PickHouse(id));
                Reg("house:pick:" + id, () => PickHouse(id));
                houseRows[id] = row;
            }
        }

        void PickHouse(string id) { housePick = id; RefreshHouse(); }

        /// <summary>Mark the chosen house, and say on the button what choosing it does, or what it still waits for.</summary>
        void RefreshHouse()
        {
            foreach (var r in houseRows) r.Value.EnableInClassList("house-row--on", r.Key == housePick);
            var hs = SidHousing.I;
            var design = hs ? hs.types.FirstOrDefault(t => t != null && t.id == housePick) : null;
            bool can = design != null && hs.CanUseDesign(design);
            houseUse.Enabled = can;
            houseUse.Text = can ? "Use This House"
                : design == null || hs.Owned == null || hs.Mine == null ? "Claim a Lot First"
                : design.id == hs.Owned.type ? "Your Current Home"
                : SidPlayer.I && (SidPlayer.I.InVehicle || SidPlayer.I.RidingIn) ? "Get Out of the Car First"
                : !hs.CanRenovate ? "Your Home Is Being Built"
                : "Doesn’t Fit This Lot";
        }

        void UseHouse()
        {
            var hs = SidHousing.I;
            var design = hs ? hs.types.FirstOrDefault(t => t != null && t.id == housePick) : null;
            if (design == null || !hs.CanUseDesign(design)) { RefreshHouse(); return; }
            CloseAll(true);
            hs.Renovate(design, null);
        }

        void ShowPhoto(SidHouseType design, VisualElement picture)
        {
            if (!SidHousePhoto.CanTake) return;
            if (!housePhotos.TryGetValue(design.id, out var photo) || !photo || !photo.IsCreated())
            {
                if (!photo) photo = new RenderTexture(PhotoWidth, PhotoHeight, 24) { antiAliasing = 4, name = "House photo " + design.id };
                housePhotos[design.id] = photo;
                if (!SidHousePhoto.Take(design, photo, 1.3f)) return;
            }
            picture.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(photo));
        }

        void ForgetHousePhotos()
        {
            foreach (var p in housePhotos.Values) if (p) { p.Release(); Destroy(p); }
            housePhotos.Clear();
        }
    }
}
