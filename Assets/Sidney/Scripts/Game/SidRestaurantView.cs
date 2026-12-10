using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Harbour Lights (the Restaurant &amp; Bar on Beacon Avenue, store id "restaurant") seen from one fixed camera
    /// (<see cref="SidFixedRoomView"/>): the whole room in one picture, the dining tables, the bar, the dance floor and
    /// the stage, a camera nobody can turn, zoom or move, and an Exit button back out to Beacon Avenue.  Lives on the
    /// venue's store root next to <see cref="SidRestaurant"/>, which adds it.  The room and everything in it are as they
    /// were: the seats, the bar, the dance floor and the instruments are used as before, and nothing new can be used.</summary>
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
    }
}
