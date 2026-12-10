using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The Harbour Lights, the Restaurant &amp; Bar on Beacon Avenue (the dancing place).  Lives on the venue's store root, which stays
    /// active while the room below the town is switched off, and owns the <see cref="SidKind.Restaurant"/> interactions:
    /// <list type="bullet">
    /// <item>"seat": a dining chair or a bar stool. A seat with someone on it (a townsperson, or a friend online) is busy;</item>
    /// <item>"dance": anywhere on the dance floor, E starts (and stops) the dance emote, the same synced dance as key 3;</item>
    /// <item>"music": the drum kit and the guitar on the stage. Live music is not approved gameplay yet, so they say so.</item>
    /// </list>
    /// Ordering at the bar is the shop counter (<see cref="SidShops"/> id "restaurant").  While you are inside, the evening
    /// playlist plays (unless something else, a minigame or the taxi, already chose the music).
    /// Zones (<see cref="SidRestaurantZone"/>) mark the dining room, the bar, the dance floor and the stage for the dining,
    /// dancing and music gameplay to come.</summary>
    public class SidRestaurant : MonoBehaviour
    {
        public static SidRestaurant I;
        public const string StoreId = "restaurant", VenueTrack = "music_evening";
        /// <summary>The venue's name (the sign, the door, the map, the menu window).</summary>
        public const string VenueName = "The Harbour Lights";
        public SidStore store;
        bool ourMusic;

        void OnEnable()
        {
            I = this;
            SidGame.Handlers[SidKind.Restaurant] = Use;
            // the room is seen from one fixed camera, with an Exit button (SidRestaurantView)
            if (!GetComponent<SidRestaurantView>()) gameObject.AddComponent<SidRestaurantView>();
        }

        void OnDisable()
        {
            if (I == this) I = null;
            if (SidGame.Handlers.TryGetValue(SidKind.Restaurant, out var h) && h == (System.Action<SidInteractable>)Use) SidGame.Handlers.Remove(SidKind.Restaurant);
            if (ourMusic && SidAudio.I && SidAudio.I.forcedTrack == VenueTrack) SidAudio.I.forcedTrack = null;
            ourMusic = false;
        }

        public bool PlayerInside => store && store.room && SidRoom.Current == store.room;

        void Update()
        {
            // the venue's music while you're in the room; whatever chose the music before keeps it
            var audio = SidAudio.I;
            if (audio)
            {
                bool inside = PlayerInside && SidGame.I && SidGame.I.Mode != SidGame.GameMode.Minigame;
                if (inside && audio.forcedTrack == null) { audio.forcedTrack = VenueTrack; ourMusic = true; }
                else if (!inside && ourMusic) { if (audio.forcedTrack == VenueTrack) audio.forcedTrack = null; ourMusic = false; }
            }
            // the dance floor prompt reads "Stop dancing" while you dance
            var p = SidPlayer.I;
            if (PlayerInside && p && p.body)
            {
                string verb = p.body.Dancing ? "Stop" : "Dance";
                foreach (var it in SidInteractable.All)
                    if (it && it.kind == SidKind.Restaurant && it.id == "dance" && it.verb != verb) { it.verb = verb; it.label = verb == "Stop" ? "dancing" : "Dance floor"; }
            }
        }

        /// <summary>E at one of the venue's interaction points.</summary>
        public static void Use(SidInteractable it)
        {
            var player = SidPlayer.I;
            if (!it || !player) return;
            switch (it.id)
            {
                case "seat":
                    if (!it.seat) return;
                    if (Busy(it)) { SidHUD.I?.Toast("Someone's already sitting there. There's another seat close by!", SidUI.Coral, 3); return; }
                    player.SitOn(it);
                    break;
                case "dance":
                    player.PlayEmote(3);        // the dance emote: toggles, stands you up, synced online like key 3
                    if (player.body && player.body.Dancing && !SidSave.State.Flag("restaurant_danced"))
                    {
                        SidSave.State.SetFlag("restaurant_danced");
                        SidHUD.I?.Toast("You hit the dance floor! Press E again (or 3) to stop.", SidUI.Gold, 4);
                    }
                    break;
                case "music":
                    SidAudio.Play("chime_soft", 0.5f);
                    SidHUD.I?.Toast("Live music nights are coming soon to " + VenueName + ". The dance floor is open, though!", SidUI.Gold, 4);
                    break;
            }
        }

        /// <summary>The seat is taken: by us, by a townsperson, or by another player (online avatars are drawn where they
        /// sit, so anyone within a hand's width of the seat point is on it).</summary>
        public static bool Busy(SidInteractable seat)
        {
            if (seat.occupied && SidPlayer.I && SidPlayer.I.SeatedOn != seat) return true;
            var at = seat.seat.position;
            bool Near(Vector3 p) => Vector3.ProjectOnPlane(p - at, Vector3.up).sqrMagnitude < 0.4f * 0.4f && Mathf.Abs(p.y - at.y) < 1.2f;
            foreach (var p in SidNetPlayer.All)
                if (p && p != SidNetPlayer.Local && p.isActiveAndEnabled && Near(p.transform.position)) return true;
            return SidNet.RemotePositions.Any(Near);
        }

        /// <summary>The venue's zones (dining, bar, dance floor, stage) in its room.</summary>
        public IEnumerable<SidRestaurantZone> Zones => store && store.room ? store.room.GetComponentsInChildren<SidRestaurantZone>(true) : Enumerable.Empty<SidRestaurantZone>();
    }
}
