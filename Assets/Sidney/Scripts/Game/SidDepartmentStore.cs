using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Sidney Harbour Department Store on Beacon Avenue (west end, where three storybook shop buildings stood, next to
    /// the tall apartment block).  Lives on the venue's store root (store id "dept"), which stays active while the room below the
    /// town is switched off, and owns the <see cref="SidKind.DepartmentStore"/> interactions: one shop point per section, its id
    /// the section's (<see cref="SidDeptCatalog"/>: furniture, appliances, cleaning, gardening, grocery).  E at a point opens that
    /// section's shop window (<see cref="SidDeptShop"/>), and only that one.  The zones (<see cref="SidDeptZone"/>) mark each
    /// section's floor area for the gameplay to come.
    /// Inside, the store is seen from its fixed view (SidLocationView, built by SidneyDeptStoreRoom): each section wears a
    /// marker with its icon and name, and a click on the marker or on anything that stands in the section (SidClickProxy)
    /// walks you to its shop point and opens its shop.</summary>
    public class SidDepartmentStore : MonoBehaviour
    {
        public static SidDepartmentStore I;
        public const string StoreId = "dept";
        /// <summary>The store's name (the sign, the door, the map).</summary>
        public const string VenueName = "Sidney Harbour Department Store";
        /// <summary>The verb of every section's prompt: the HUD shows "[E] Shop · Furniture".</summary>
        public const string ShopVerb = "Shop";
        public SidStore store;
        /// <summary>The painted views in the room's windows (the avenue at the front, the side street by the gardening section),
        /// by day or with the lamps lit from the evening on.</summary>
        public Renderer[] streetViews = new Renderer[0], gardenViews = new Renderer[0];
        public Material streetDay, streetDusk, gardenDay, gardenDusk;

        bool wasInside;

        void OnEnable()
        {
            I = this;
            SidGame.Handlers[SidKind.DepartmentStore] = Use;
            SidLocationView.RegisterMarker(SidKind.DepartmentStore, MarkerOf);
        }

        static readonly Dictionary<string, Sprite> markerIcons = new Dictionary<string, Sprite>();
        /// <summary>A section's marker in the store's fixed view: its name, its white icon and its colour.</summary>
        static SidLocationView.MarkerLook MarkerOf(SidInteractable it)
        {
            var s = it ? SidDeptCatalog.Get(it.id) : null;
            if (s == null) return null;
            if (!markerIcons.TryGetValue(s.id, out var icon) || !icon)
            {
                var tex = Resources.Load<Texture2D>(s.icon);
                icon = tex ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect) : null;
                markerIcons[s.id] = icon;
            }
            return new SidLocationView.MarkerLook { label = s.name, icon = icon, color = s.color };
        }

        void OnDisable()
        {
            if (I == this) I = null;
            if (SidGame.Handlers.TryGetValue(SidKind.DepartmentStore, out var h) && h == (System.Action<SidInteractable>)Use) SidGame.Handlers.Remove(SidKind.DepartmentStore);
        }

        public bool PlayerInside => store && store.room && SidRoom.Current == store.room;

        void Update()
        {
            bool inside = PlayerInside;
            if (inside && !wasInside) { SidAudio.Play(SidAudio.Done, 0.25f); UpdateWindows(); }
            wasInside = inside;
            if (inside && Time.frameCount % 120 == 0) UpdateWindows();
        }

        /// <summary>The windows by day, or at dusk and after dark (from 6 pm to 6 am).</summary>
        void UpdateWindows()
        {
            float h = SidSave.State != null ? SidSave.State.Hours % 24f : 12f;
            bool dusk = SidneyDayCycle.IsNight(h);
            Swap(streetViews, dusk ? streetDusk : streetDay);
            Swap(gardenViews, dusk ? gardenDusk : gardenDay);
        }
        static void Swap(Renderer[] rs, Material m) { if (!m) return; foreach (var r in rs) if (r && r.sharedMaterial != m) r.sharedMaterial = m; }

        /// <summary>E at one of the store's shop points: open that section's shop.</summary>
        public static void Use(SidInteractable it)
        {
            if (!it || !SidPlayer.I) return;
            var section = SidDeptCatalog.Get(it.id);
            if (section == null) return;
            SidDeptShop.Open(section.id);
        }

        /// <summary>The store's section shop points (one per section).</summary>
        public IEnumerable<SidInteractable> ShopPoints => GetComponentsInChildren<SidInteractable>(true).Where(i => i.kind == SidKind.DepartmentStore);
        public IEnumerable<SidDeptZone> Zones => GetComponentsInChildren<SidDeptZone>(true);
    }
}
