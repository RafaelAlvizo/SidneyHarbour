using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Getting around town: taxi stands offer every favourite spot (the phone map gives directions only).
    /// Choosing one calls a real taxi (SidTaxi) that drives to you and then to the destination.</summary>
    public static class SidTravel
    {
        public static bool Busy => SidTaxi.Busy;

        /// <summary>Sentence-case window captions; the authored location names and world signs stay intact.</summary>
        public static string DestinationLabel(SidCozyData.Place place)
        {
            switch (place.id)
            {
                case "home": return place.label == "Your Cottage" ? "Your cottage" : place.label;
                case "beacon": return "Beacon Avenue shops";
                case "plaza": return "Beacon Plaza";
                case "wharf": return "Fish Market & wharf";
                case "pier": return "Fishing pier";
                default: return place.label;
            }
        }

        static readonly (string id, Color c, string blurb)[] Info =
        {
            ("home", SidUI.Hex("#E8907A"), "The corner lot and the community garden"),
            ("beacon", SidUI.Hex("#6FAE8C"), "Market, bank, flowers and furniture shops"),
            ("plaza", SidUI.Hex("#E2B04A"), "The roundabout and the wharf"),
            ("park", SidUI.Hex("#7FB8E0"), "Lawns, flowers and the bandshell"),
            ("wharf", SidUI.Hex("#5FA7B5"), "Fish market and boats on Beacon Wharf"),
            ("pier", SidUI.Hex("#4F86B0"), "Quiet fishing off the long pier, and the Coffee House beside it"),
            ("marina", SidUI.Hex("#9C7BD6"), "The harbour promenade and Grace's House"),
            ("library", SidUI.Hex("#C98F5E"), "Books for a quiet evening, close to the Library"),
        };

        public static void Open(string fromStand = null)
        {
            if (Busy || !SidCozyData.Load()) { if (Busy) SidHUD.I?.Toast("Your taxi is already on its way.", SidUI.Coral, 3); return; }
            if (SidJobCustomer.Waiting) { SidHUD.I?.Toast("You're already waiting for another player (the phone's Jobs page can cancel it).", SidUI.Coral, 4); return; }
            // Jobs: while another player drives a taxi, you can ride with them instead of a town taxi
            var drivers = SidJobCustomer.Available(SidJob.Taxi) ? SidNetPlayer.Working(SidJob.Taxi).Select(d => d.PlayerName).ToList() : new List<string>();
            bool players = drivers.Count > 0, withPlayer = players;
            var body = SidUI.Modal("Where to?", out var root, 1180, players ? 850 : 760,
                players ? "Pick a stop. A player is driving a taxi: ride with them, or call a town taxi." : "Pick a stop and a taxi will pull up beside you. Rides are free for residents.", SidWindows.CloseTop);
            SidGame.I.SetMode(SidGame.GameMode.Window);
            SidWindows.Track(root);
            SidAudio.Play("ui_open", 0.5f, true);
            if (players)
            {
                var bar = SidUI.HStack(body, 14, 0, TextAnchor.MiddleLeft);
                bar.Place(new Vector2(0, 1), Vector2.one, new Vector2(0, -60), Vector2.zero);
                Button town = null, mine = null;
                void Pick(bool p) { withPlayer = p; SidUI.SetChoice(town, !p); SidUI.SetChoice(mine, p); }
                mine = SidUI.Button(bar, "Player taxi · " + string.Join(", ", drivers.Take(2)) + (drivers.Count > 2 ? " +" + (drivers.Count - 2) : ""), () => Pick(true), SidUI.Style.Secondary, 22, 520, 56);
                town = SidUI.Button(bar, "Town taxi", () => Pick(false), SidUI.Style.Secondary, 22, 240, 56);
                Pick(true);
            }
            var grid = SidUI.Grid(body, new Vector2(530, 118), new Vector2(18, 16), 2);
            if (players) grid.Place(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -76)); else grid.Fill();
            for (int i = 0; i < SidCozyData.Places.Count; i++)
            {
                var p = SidCozyData.Places[i];
                var info = Info.FirstOrDefault(x => x.id == p.id);
                var place = p; int stop = i;
                var b = SidUI.Button(grid, "", () => { SidWindows.CloseAll(); if (withPlayer) SidJobCustomer.RequestRide(stop); else Go(place.id); }, SidUI.Style.Tile, 24, 530, 118);
                var dot = SidUI.Icon(b.transform, SidUI.Circle, info.c == default ? SidUI.Sage : info.c, 64);
                ((RectTransform)dot.transform).At(new Vector2(0, 0.5f), new Vector2(22, 0), new Vector2(64, 64));
                var ic = Resources.Load<Sprite>("UI/icon_taxi");
                if (ic) { var t0 = SidUI.Icon(dot.transform, ic, Color.white, 40); ((RectTransform)t0.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40, 40)); }
                var t = SidUI.Label(b.transform, "<b>" + DestinationLabel(p) + "</b>\n<size=19><color=#6D625A>" + (info.blurb ?? "") + (p.id == fromStand ? "  · you are here" : "") + "</color></size>", 25, SidUI.Body, SidUI.Ink, TextAnchor.MiddleLeft);
                ((RectTransform)t.transform).Place(Vector2.zero, Vector2.one, new Vector2(104, 8), new Vector2(-16, -8));
                if (p.id == fromStand) b.interactable = false;
            }
        }

        /// <summary>Call a taxi to take the player to a place.</summary>
        public static void Go(string placeId) => SidTaxi.Request(placeId);

        /// <summary>Fallback when no taxi can reach the player (no street nearby): a quick fade.</summary>
        public static void Teleport(string placeId) => Teleport(SidCozyData.Get(placeId));
        public static void Teleport(SidCozyData.Place p)
        {
            if (p == null || !SidHUD.I) return;
            SidHUD.I.StartCoroutine(Fade(p));
        }

        static IEnumerator Fade(SidCozyData.Place p)
        {
            var game = SidGame.I;
            game.SetMode(SidGame.GameMode.Cutscene);
            yield return SidHUD.I.Fade(1, 0.5f);
            PlaceAtStand(p);
            if (!SidOnline.InSession) SidSave.State.minutes += 5;      // (online the town's clock is everyone's)
            yield return new WaitForSecondsRealtime(0.3f);
            game.SetMode(SidGame.GameMode.Play);
            yield return SidHUD.I.Fade(0, 0.6f);
            SidHUD.I.Toast("Welcome to " + p.label + "!", SidUI.Sea, 3);
        }

        public static void PlaceAtStand(SidCozyData.Place p)
        {
            var pl = SidPlayer.I;
            var stand = p.stand; stand.y = SidCozyData.Ground(stand, 0.2f) + 0.05f;
            var toLook = p.look - stand; toLook.y = 0;
            float yaw = toLook.sqrMagnitude > 0.1f ? Quaternion.LookRotation(toLook).eulerAngles.y : p.yaw;
            pl.Teleport(stand, yaw);
            if (SidCamera.I) { SidCamera.I.target = pl.transform; SidCamera.I.yaw = yaw; SidCamera.I.pitch = 12; SidCamera.I.Snap(); }
            SidArrivalHighlight.ShowTaxiStop(p, stand);
        }
    }
}
