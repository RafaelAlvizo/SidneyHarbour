using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Harbour Lights (the Restaurant &amp; Bar on Beacon Avenue, store id "restaurant") seen from one fixed camera
    /// (<see cref="SidFixedRoomView"/>): the whole room in one picture, the dining tables, the bar, the dance floor and
    /// the stage, a camera nobody can turn, zoom or move, and an Exit button back out to Beacon Avenue.  Lives on the
    /// venue's store root next to <see cref="SidRestaurant"/>, which adds it.  The room and everything in it are as they
    /// were: the seats, the dance floor and the instruments are used as before, and nothing new can be used.
    ///
    /// Ordering answers only to the pointer here (<see cref="SidFixedRoomView.Pointed"/>): "Order · The Harbour Lights"
    /// shows while the pointer is on the back bar (the shelves of bottles behind the counter, under their cornice), and a
    /// click on the back bar walks up to the bar and opens the menu, the bar's own order point as before.  It no longer
    /// shows for pointing at the end of the counter or for standing there.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class SidRestaurantView : SidFixedRoomView
    {
        public static SidRestaurantView I;
        /// <summary>The room's shell without its ceiling and front wall (cut by SidneyRestaurantOpenRoom).</summary>
        public const string OpenRoom = "HarbourLights/room_open";

        SidRestaurant venue;
        public override SidStore Store => venue ? venue.store : null;
        protected override string OpenRoomMesh => OpenRoom;
        protected override string ShellName => "Restaurant shell";
        public override string Hint => "Click to walk · Click people and things to use them · Exit to leave · M map · B actions · Esc menu";

        protected override void OnEnable() { I = this; venue = GetComponent<SidRestaurant>(); base.OnEnable(); }
        protected override void OnDisable() { base.OnDisable(); if (I == this) I = null; }

        /// <summary>The bar's order point ("Order · The Harbour Lights") and the back bar it is clicked on (for the checks).</summary>
        public Pointed BackBar { get; private set; }

        protected override void OnPrepared(Transform room)
        {
            var order = room.GetComponentsInChildren<SidInteractable>(true).FirstOrDefault(i => i.kind == SidKind.Shop && i.id == SidRestaurant.StoreId);
            if (!order) return;
            // the back bar stands against the back wall behind the counter (SidneyRestaurant: 4.6 m wide round x = 4.5,
            // its cabinet 0.96 m high with a collision box of its own, the shelves and their cornice up to 3 m)
            float x = 4.5f, width = 4.6f;
            var cabinet = room.Cast<Transform>().FirstOrDefault(t => t.name == "Back bar" && t.GetComponent<BoxCollider>());
            if (cabinet) { x = Frame.InverseTransformPoint(cabinet.position).x; width = cabinet.GetComponent<BoxCollider>().size.x; }
            // from the top of the cabinet (the till and the coffee machine stand on it) to the top of the cornice
            BackBar = AddPointed(order, new Bounds(new Vector3(x, 2.0f, -HalfDepth + 0.31f), new Vector3(width + 0.2f, 2.12f, 0.62f)));
        }
    }
}
