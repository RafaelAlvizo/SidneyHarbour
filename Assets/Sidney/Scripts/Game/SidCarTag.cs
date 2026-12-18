using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>"This is your car": a tag that floats over the player's own car when Call My Car has set it down, so it
    /// is told at a glance from the cars parked round it.  It stays until the player gets in (or a while has passed, or
    /// they walk away).
    /// It is drawn on this machine's HUD and follows <see cref="SidVehicle.Player"/> only — the one car that is this
    /// player's own.  It is not part of the car (the copies of it that stand for friends' cars online do not carry
    /// one) and nothing about it is sent to anybody: a friend's game shows the tag over their own car, never over yours.</summary>
    [DefaultExecutionOrder(210)]          // after the camera and the name plates have moved
    public sealed class SidCarTag : MonoBehaviour
    {
        public const string Words = "This is your car";
        /// <summary>How long it stays if the player does not get in, and how far they may walk off before it goes.</summary>
        const float Lasts = 45f, Reach = 70f;
        static readonly Color Navy = SidUI.Hex("#1A3355"), Cream = SidUI.Hex("#FFFDF2");

        static SidCarTag I;
        RectTransform layer, plate;
        Canvas canvas;
        Text label;
        float scale = -1;
        SidVehicle car;
        float until;

        /// <summary>The car the tag is over right now (tests), or null.</summary>
        public static SidVehicle Over => I && I.car && Time.time < I.until ? I.car : null;
        /// <summary>The tag is on screen this frame (tests).</summary>
        public static bool Visible => I && I.plate && I.plate.gameObject.activeInHierarchy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; }

        void Awake() { I = this; layer = (RectTransform)transform; }
        void OnDestroy() { if (I == this) I = null; }

        /// <summary>Put the tag over this car.  Only the player's own car ever gets one.</summary>
        public static void Show(SidVehicle vehicle)
        {
            if (!I || !vehicle || vehicle != SidVehicle.Player || vehicle.Remote) return;
            I.car = vehicle; I.until = Time.time + Lasts;
        }

        public static void Hide() { if (I) I.car = null; }

        void Build()
        {
            // the HUD's own enamel: a navy lip round a cream face, rounded lettering (as the driving buttons are)
            var rim = SidUI.Panel(layer, Navy, SidUI.Pill, "Your car tag");
            rim.raycastTarget = false;
            plate = rim.rectTransform.At(new Vector2(.5f, .5f), Vector2.zero, new Vector2(250, 54));
            plate.pivot = new Vector2(.5f, 0);
            var pointer = SidUI.Panel(plate, Navy, null, "Pointer");
            pointer.raycastTarget = false;
            pointer.rectTransform.At(new Vector2(.5f, 0), new Vector2(0, 2), new Vector2(20, 20));
            pointer.rectTransform.pivot = new Vector2(.5f, .5f);
            pointer.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            var face = SidUI.Panel(plate, Cream, SidUI.Pill, "Face");
            face.raycastTarget = false;
            face.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(3, 5), new Vector2(-3, -3));
            label = SidUI.Label(face.transform, Words, 24, SidUI.Bold, Navy, TextAnchor.MiddleCenter);
            label.raycastTarget = false;
            label.rectTransform.Fill();
            plate.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (!plate) { if (!car) return; Build(); }
            var pl = SidPlayer.I; var game = SidGame.I;
            // done with: the player is in it, time is up, it is somebody else's now, or it has gone
            if (car && (car != SidVehicle.Player || car.Remote || SidVehicle.Inside == car || Time.time >= until
                || (pl && (pl.transform.position - car.transform.position).sqrMagnitude > Reach * Reach))) car = null;
            var camera = SidCamera.I ? SidCamera.I.cam : Camera.main;
            bool show = car && car.gameObject.activeInHierarchy && camera && game && game.Started && game.Mode == SidGame.GameMode.Play
                && !(pl && pl.InInterior) && !SidTownOverview.Active;
            Vector3 screen = default;
            if (show)
            {
                var shape = car.Footprint;
                var top = car.transform.TransformPoint(shape.center + Vector3.up * shape.extents.y) + Vector3.up * 0.55f;
                screen = camera.WorldToScreenPoint(top);
                show = screen.z > .1f && screen.x > 0 && screen.x < camera.pixelWidth && screen.y > 0 && screen.y < camera.pixelHeight;
            }
            if (plate.gameObject.activeSelf != show) plate.gameObject.SetActive(show);
            if (!show) return;
            if (scale != SidUI.Scale)
            {
                scale = SidUI.Scale;
                label.fontSize = Mathf.RoundToInt(24 * scale);
                plate.sizeDelta = new Vector2(Mathf.Max(230 * scale, label.preferredWidth + 48 * scale), 54 * scale);
            }
            // (the HUD is an overlay; a canvas drawn by a camera, as the checks' pictures use, is measured through that camera)
            if (!canvas) canvas = layer.GetComponentInParent<Canvas>().rootCanvas;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, out var at);
            // (a slow bob draws the eye; none with Reduce motion)
            float bob = SidSave.Settings.reduceMotion ? 0 : Mathf.Sin(Time.unscaledTime * 3.2f) * 4f * scale;
            at.y += 10 * scale + bob;
            at.x = Mathf.Clamp(at.x, layer.rect.xMin + plate.sizeDelta.x * .5f + 8, layer.rect.xMax - plate.sizeDelta.x * .5f - 8);
            plate.anchoredPosition = at;
        }
    }
}
