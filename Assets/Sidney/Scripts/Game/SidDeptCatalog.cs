using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>One thing for sale in a section of the department store (not used yet: every catalog is empty for now).
    /// <see cref="icon"/> is a Resources path to its picture (a Texture2D); <see cref="prefab"/> the id of the furniture or prop it
    /// becomes once bought, for the systems that will place it.</summary>
    public sealed class SidDeptItem
    {
        public string id, name, description, icon, prefab;
        public int price;
    }

    /// <summary>A section of the department store: its id (the interaction point's id in the store), its name, colour and
    /// icon, and its own catalog.</summary>
    public sealed class SidDeptSection
    {
        public string id, name, tagline;
        public Color color;
        /// <summary>Resources paths: the cloud sign's face (the shop window's banner) and the white icon alone.</summary>
        public string sign, icon;
        public readonly List<SidDeptItem> items = new List<SidDeptItem>();
    }

    /// <summary>The five sections of the Sidney Harbour Department Store and their catalogs.  Each section has a catalog of its
    /// own, ready to receive items (furniture assets are being made separately); for now every one is empty and the shop window
    /// says so.  Add items with <see cref="Add"/> (or fill <see cref="SidDeptSection.items"/>) at start-up.</summary>
    public static class SidDeptCatalog
    {
        public const string Furniture = "furniture", Appliances = "appliances", Cleaning = "cleaning", Gardening = "gardening", Grocery = "grocery";

        static readonly List<SidDeptSection> sections = new List<SidDeptSection>
        {
            Make(Furniture, "Furniture", "Sofas, tables, beds and everything to make a home cosy", "#E2722E"),
            Make(Appliances, "Appliances", "Kitchen and laundry appliances, big and small", "#2F7FC1"),
            Make(Cleaning, "Cleaning", "Mops, sprays, cloths and fresh-smelling supplies", "#A8448F"),
            Make(Gardening, "Gardening", "Tools, pots, seeds and plants for your garden", "#7E9A2E"),
            Make(Grocery, "Grocery / Food", "Fresh produce, bread and pantry treats", "#E4472F"),
        };

        static SidDeptSection Make(string id, string name, string tagline, string hex)
        {
            string P = char.ToUpperInvariant(id[0]) + id.Substring(1);
            return new SidDeptSection { id = id, name = name, tagline = tagline, color = SidUI.Hex(hex), sign = "DepartmentStore/T_DeptBadge_" + P, icon = "DepartmentStore/T_DeptIcon_" + P };
        }

        /// <summary>The sections, in the store's order (furniture, appliances, cleaning, gardening, grocery).</summary>
        public static IReadOnlyList<SidDeptSection> Sections => sections;
        public static SidDeptSection Get(string id) => sections.FirstOrDefault(s => s.id == id);
        /// <summary>Put an item in a section's catalog (ignored for an unknown section or a duplicate id).</summary>
        public static bool Add(string sectionId, SidDeptItem item)
        {
            var s = Get(sectionId);
            if (s == null || item == null || string.IsNullOrEmpty(item.id) || s.items.Any(i => i.id == item.id)) return false;
            s.items.Add(item);
            return true;
        }
    }
}
