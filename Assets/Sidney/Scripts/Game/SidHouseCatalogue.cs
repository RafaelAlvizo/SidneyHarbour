using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    public sealed class SidHouseCatalogue : MonoBehaviour
    {
        SidHousing housing;
        bool shop;
        RectTransform list;
        RawImage photograph;
        Text heading, description, status, buttonText;
        Button action;
        SidHouseType selected;
        Camera studio;
        Transform display;
        GameObject model;
        RenderTexture image;

        public static void Open(bool atRealty)
        {
            var hs = SidHousing.I;
            if (!hs || !hs.Ready || SidSave.State == null) return;
            if (atRealty && (!SidRoom.Current || SidStore.Get("realestate")?.room != SidRoom.Current)) return;
            var body = SidUI.Modal(atRealty ? "Harbour Homes Realty" : "My houses", out var root, 1030, 708,
                atRealty ? "House catalogue" : hs.Mine?.plot.label, SidWindows.CloseTop);
            var view = root.AddComponent<SidHouseCatalogue>();
            view.housing = hs;
            view.shop = atRealty;
            SidWindows.Push(root, null);
            view.Build(body);
            view.Refresh();
            SidHouseOffers.Changed += view.Refresh;
        }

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
                (housing.OwnsDesign(t) || shop && SidHouseOffers.Listed(t.id)))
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
            bool owned = housing.OwnsDesign(design), current = design.id == housing.Owned?.type;
            bool offered = SidHouseOffers.ForSale(design.id);
            status.text = shop ? SidSave.State.coins.ToString("N0") + " coins available" : current ? "On your lot" : "Owned";
            buttonText.text = shop ? owned ? "Owned" : offered ? "Buy · " + design.Cost.ToString("N0") : "Off market" :
                current ? "Current home" : housing.Mine == null ? "Claim a lot first" :
                SidPlayer.I && (SidPlayer.I.InVehicle || SidPlayer.I.RidingIn) ? "Exit vehicle first" :
                housing.CanUseDesign(design) ? "Use this house" : "Doesn’t fit this lot";
            action.interactable = shop ? !owned && offered && SidSave.State.coins >= design.Cost : housing.CanUseDesign(design);
            ShowExterior(design);
        }

        void Act()
        {
            if (selected == null) return;
            if (!shop)
            {
                if (!housing.CanUseDesign(selected)) { Refresh(); return; }
                SidWindows.CloseTop();
                housing.Renovate(selected, null);
                return;
            }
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
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if (!studio)
            {
                display = new GameObject("Catalogue studio").transform;
                display.position = new Vector3(0, -16000, 0);
                studio = new GameObject("Catalogue camera").AddComponent<Camera>();
                studio.transform.SetParent(display, false);
                studio.enabled = false;
                studio.clearFlags = CameraClearFlags.SolidColor;
                studio.backgroundColor = SidUI.Hex("#D8EBE6");
                studio.orthographic = true;
                studio.cullingMask = 1 << 31;
                image = new RenderTexture(600, 320, 24);
                studio.targetTexture = image; photograph.texture = image;
                var light = new GameObject("Catalogue light").AddComponent<Light>();
                light.transform.SetParent(display, false);
                light.type = LightType.Point; light.range = 80; light.intensity = 3;
                light.transform.localPosition = new Vector3(-9,15,13);
                light.cullingMask = studio.cullingMask;
            }
            if (model) { model.SetActive(false); Destroy(model); }
            model = Instantiate(design.prefab, display, false);
            model.transform.localPosition = Vector3.zero;
            foreach (var child in model.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 31;
            var bounds = new Bounds();
            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            var offset = new Vector3(.64f,.43f,1f).normalized;
            studio.transform.SetPositionAndRotation(bounds.center + offset * 45, Quaternion.LookRotation(-offset));
            var e = bounds.extents;
            Vector3 right = studio.transform.right, up = studio.transform.up;
            float Radius(Vector3 axis) => Mathf.Abs(axis.x)*e.x + Mathf.Abs(axis.y)*e.y + Mathf.Abs(axis.z)*e.z;
            studio.orthographicSize = Mathf.Max(Radius(up), Radius(right) / studio.aspect) * 1.07f;
            studio.Render();
        }

        void OnDestroy()
        {
            SidHouseOffers.Changed -= Refresh;
            if (display) Destroy(display.gameObject);
            if (image) { if (studio) studio.targetTexture = null; image.Release(); Destroy(image); }
        }
    }
}
