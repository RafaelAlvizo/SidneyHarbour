using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The title-screen set on the harbour promenade: the chosen hero sits on the stone
    /// wall beside their little green car with the sea behind; character select previews the
    /// chosen hero in front of the wall. Uses display copies, so the real player is untouched.</summary>
    public class SidMenuStage : MonoBehaviour
    {
        public static SidMenuStage I;
        public SidCharacter[] heroes;
        public Transform seat, carSpot;
        public Transform[] standSpots;
        public Transform titleCam, titleLook, selectCam, selectLook;
        bool title; int shown = -1; float waveAt;

        void Awake() { I = this; if (heroes != null) foreach (var h in heroes) if (h) h.gameObject.SetActive(false); }

        int AvailableHero(int hero)
        {
            if (heroes == null || heroes.Length == 0) return -1;
            hero = Mathf.Clamp(hero, 0, heroes.Length - 1);
            if (heroes[hero]) return hero;
            for (int i = 0; i < heroes.Length; i++) if (heroes[i]) return i;
            return -1;
        }

        public void ShowTitle(int hero)
        {
            title = true; shown = AvailableHero(hero);
            if (heroes == null) return;
            for (int i = 0; i < heroes.Length; i++)
            {
                var h = heroes[i]; if (!h) continue;
                h.gameObject.SetActive(i == shown);
                if (i != shown) continue;
                if (seat) h.transform.SetPositionAndRotation(seat.position, seat.rotation);
                if (!h.animator) continue;
                h.animator.speed = 1;
                h.Sit(true); h.animator.Play("Sit", 0, Random.value);
                h.lookTarget = Camera.main ? Camera.main.transform : null; h.lookWeight = 0.75f;
            }
            if (SidVehicle.Player && carSpot) SidVehicle.Player.Stage(carSpot.position, carSpot.eulerAngles.y);
        }

        public void ShowSelect(int hero)
        {
            title = false;
            Pick(hero);
            if (SidVehicle.Player && carSpot) SidVehicle.Player.Stage(carSpot.position, carSpot.eulerAngles.y);
        }

        /// <summary>Character select: the picked hero waves and looks at you.</summary>
        public void Pick(int hero)
        {
            shown = AvailableHero(hero);
            if (heroes == null) return;
            // All portraits remain visible in the picker. One life-size preview keeps the selected
            // character clear of the wider three-card panel, including a 4:3 game window.
            var spot = standSpots != null && standSpots.Length > 0 ? standSpots[Mathf.Min(1, standSpots.Length - 1)] : seat;
            for (int i = 0; i < heroes.Length; i++)
            {
                var h = heroes[i]; if (!h) continue;
                h.gameObject.SetActive(i == shown);
                if (i != shown) continue;
                if (spot) h.transform.SetPositionAndRotation(spot.position, spot.rotation);
                if (!h.animator) continue;
                h.animator.speed = 1;
                h.CancelAction(); h.Sit(false); h.animator.Play("Locomotion", 0, 0); h.Move(0);
                h.lookTarget = Camera.main ? Camera.main.transform : null; h.lookWeight = 0.9f;
                h.Do(SidCharacter.Action.Wave);
            }
            waveAt = Time.unscaledTime + 7f;
        }

        public void Hide()
        {
            title = false; shown = -1;
            if (heroes != null) foreach (var h in heroes) if (h) h.gameObject.SetActive(false);
        }

        public void TitleCamera(float t)
        {
            var cam = SidCamera.I; if (!cam || !titleCam || !titleLook) return;
            // a slow, gentle drift so the scene breathes
            var drift = new Vector3(Mathf.Sin(t * 0.13f) * 0.25f, Mathf.Sin(t * 0.21f) * 0.08f, 0);
            cam.Shot(titleCam.position + titleCam.rotation * drift, titleLook.position, 40);
        }
        public void SelectCamera() { var cam = SidCamera.I; if (cam && selectCam && selectLook) cam.Shot(selectCam.position, selectLook.position, 34); }

        void Update()
        {
            if (shown < 0 || title || heroes == null || shown >= heroes.Length || !heroes[shown]) return;
            if (Time.unscaledTime > waveAt) { heroes[shown].Do(SidCharacter.Action.Wave); waveAt = Time.unscaledTime + 9f; }
        }
    }
}
