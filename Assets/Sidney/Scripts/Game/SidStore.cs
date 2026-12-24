using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A place you can go into (v0.10): every shop, the apartment lobbies, your cottage and a neighbour's home you may visit.
    /// Used by the map and minimap pins, the floating door markers and the shopkeepers' commute.</summary>
    public class SidStore : MonoBehaviour
    {
        public enum Kind { Shop, Apartment, Home, Counter, Residence }     // Residence: a townsperson's home you may visit (Grace's House)
        public static readonly List<SidStore> All = new List<SidStore>();
        public static int Revision { get; private set; }
        internal const string Bookstore = "Sidney Bookstore";
        internal const string MarketPreview = "Fresh Market · Coming soon";
        public string id, label;
        public Kind kind;
        /// <summary>The spot on the pavement in front of the door, facing the street.</summary>
        public Transform outside;
        /// <summary>Behind the counter inside the room (shops with a named shopkeeper).</summary>
        public Transform keeperSpot;
        /// <summary>The room below the town (null for the cottage and open-air counters).</summary>
        public SidRoom room;
        public Vector3 DoorPosition => outside ? outside.position : transform.position;

        void OnEnable()
        {
            if (!All.Contains(this)) { All.Add(this); Revision++; }
            if (room && !GetComponent<SidFixedRoomView>() && SidStoreRoomView.Supports(this))
            {
                if (id == SidBookstore.StoreId) gameObject.AddComponent<SidBookstore>();
                else gameObject.AddComponent<SidStoreRoomView>();
            }
        }
        void OnDisable() { if (All.Remove(this)) Revision++; }

        public static SidStore Get(string id) => All.FirstOrDefault(s => s.id == id);
        public static Color ColorOf(Kind k) => k == Kind.Shop || k == Kind.Counter ? SidUI.Hex("#E9A931") : k == Kind.Apartment ? SidUI.Hex("#4F8FA0") : SidUI.Coral;
    }
}
