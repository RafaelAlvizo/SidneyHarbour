using System.Collections.Generic;
using System.Linq;

namespace SidneyHarbor.Game
{
    /// <summary>The one table of keyboard controls (Update 2.0).  The HUD hint, the pause menu's Controls
    /// window, the phone's Actions tab and the README all read it, so they can no longer disagree (they did
    /// in four places).  Only the wording lives here: the keys are still handled where they always were
    /// (SidPlayer, SidGame, SidCamera, SidVehicle, decorate mode...), so change both together.</summary>
    public static class SidControls
    {
        public struct Binding
        {
            public string group, keys, action;
            public int hudOrder;            // > 0: on the compact HUD hint of the first days, in this order
            public string hudKeys, hudText; // its short wording there ("M", "map")
        }

        public const string Walking = "Walking around", Menus = "Phone & menus", Emotes = "Emotes & resting",
            Home = "At home", Driving = "Driving & taxis", Sea = "In the sea", Together = "Playing together", Photo = "Photo mode";
        public static readonly string[] Groups = { Walking, Menus, Emotes, Home, Driving, Sea, Together, Photo };

        /// <summary>The emote slots, in key order (1-5); SidPlayer.PlayEmote(slot) plays them.</summary>
        public static readonly string[] EmoteNames = { "Wave", "Handshake", "Dance", "Groove", "Disco" };

        static Binding B(string group, string keys, string action, int hudOrder = 0, string hudKeys = null, string hudText = null)
            => new Binding { group = group, keys = keys, action = action, hudOrder = hudOrder, hudKeys = hudKeys ?? keys, hudText = hudText };

        public static readonly Binding[] All =
        {
            B(Walking, "W A S D", "Walk", 1, "WASD", "walk"),
            B(Walking, "Shift", "Jog while held (or always jog, in settings)", 2, "Shift", "jog"),
            B(Walking, "Space", "Jump"),
            B(Walking, "E / F", "Talk, use, sit, open doors, get in your car", 3, "E", "interact"),
            B(Walking, "Mouse", "Look around"),
            B(Walking, "Wheel", "Zoom (all the way in for first person)"),
            B(Walking, "C", "First / third person", 4, "C", "view"),
            B(Walking, "Q / R", "Turn the camera"),
            B(Walking, "K", "Photo mode: frame a picture and save it"),
            B(Menus, "M", "Phone: town map", 5, "M", "map"),
            B(Menus, "Tab", "Who's in your town (and its code)"),
            B(Menus, "J", "Journal"),
            B(Menus, "I", "Bag"),
            B(Menus, "B", "Actions: emotes, outfits, decorating", 6, "B", "actions"),
            B(Menus, "Esc", "Back, or the pause menu", 9, "Esc", "menu"),
            B(Emotes, "1 – 5", "Wave, handshake, and three dances (the same key again stops a dance)", 7, "1–5", "emotes"),
            B(Emotes, "2", "Hold out your hand: a friend beside you shakes it with E (move to stop)"),
            B(Emotes, "G", "Sit on the ground / stand up", 8, "G", "sit"),
            B(Emotes, "X", "Stop an emote"),
            B(Emotes, "E · Space · move", "Stand up from a seat"),
            B(Home, "H", "Decorate (inside your home)"),
            B(Home, "Click", "Pick up or place a piece (Shift + click: place another)"),
            B(Home, "R · Wheel", "Rotate the piece (Shift + R the other way)"),
            B(Home, "Ctrl", "Fine placement while held: 5 cm, 15°, wall height"),
            B(Home, "Delete", "Put the piece away (back in your bag)"),
            B(Home, "Right-drag · Q / E", "Turn the view while decorating"),
            B(Home, "W A S D · Wheel · Tab", "Look around, zoom, view from above"),
            B(Home, "H / Esc", "Done decorating (Esc first puts a held piece back)"),
            B(Driving, "W / S", "Drive / reverse"),
            B(Driving, "A / D", "Steer"),
            B(Driving, "Space", "Brake"),
            B(Driving, "H", "Horn"),
            B(Driving, "E", "Get out"),
            B(Driving, "F (by your car)", "Car security: choose who can drive it"),
            B(Driving, "Space (hold)", "Hurry a taxi ride along"),
            B(Driving, "E (in a taxi)", "Hop out early: the driver pulls over"),
            B(Sea, "W A S D", "Swim"),
            B(Sea, "Space", "Climb onto a ledge or boat"),
            B(Together, "T", "Chat with everyone in town (Enter sends, Esc closes)"),
            B(Together, "V (hold)", "Talk to players near you (push-to-talk)"),
            B(Together, "N", "Mute or unmute your microphone"),
            B(Together, "P", "People & friends: mute, block, friend requests, join friends"),
            B(Together, "Y", "Answer a friend's town invitation"),
            B(Together, "E (friend's car)", "Drive it if they let you, or ride along as a passenger"),
            B(Together, "E (friend's held-out hand)", "Shake hands"),
            // SidPhotoMode: its help card lists this group too
            B(Photo, "K", "Photo mode on / off (also in the pause menu and B Actions)"),
            B(Photo, "Drag", "Look around (hold a mouse button)"),
            B(Photo, "W A S D", "Move the camera"),
            B(Photo, "Q / E", "Camera down / up"),
            B(Photo, "Shift · Ctrl", "Move faster · slower"),
            B(Photo, "Wheel", "Zoom in and out"),
            B(Photo, "Z / X", "Tilt the camera"),
            B(Photo, "1 – 5", "Strike a pose (emotes)"),
            B(Photo, "G · H", "Thirds grid · hide the photo panels"),
            B(Photo, "R", "Back to where the camera started"),
            B(Photo, "Space · Enter", "Take the photo (saved as a PNG)"),
            B(Photo, "Esc", "Leave photo mode"),
        };

        public static IEnumerable<Binding> In(string group) => All.Where(b => b.group == group);

        static string hud;
        /// <summary>The compact one-line hint the HUD shows on the first two days.</summary>
        public static string HudHint => hud ?? (hud = string.Join(" · ", All.Where(b => b.hudOrder > 0).OrderBy(b => b.hudOrder).Select(b => b.hudKeys + " " + b.hudText)));
    }
}
