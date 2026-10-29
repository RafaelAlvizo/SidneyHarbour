using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The title-screen set on the harbour promenade: your character sits on the stone wall beside
    /// the little green car with the sea behind; the character creator has Alex standing in front of the wall.
    /// Uses display copies, so the real player is untouched.  Update 2.0: the scene carries Alex's copy; any
    /// other look you wear (SidSettings.modelId) is spawned from the wardrobe catalog and dropped on Hide.</summary>
    public class SidMenuStage : MonoBehaviour
    {
        public static SidMenuStage I;
        public SidCharacter[] heroes;           // built-in display copies (Update 2.0: Alex)
        public Transform seat, carSpot;
        public Transform[] standSpots;
        public Transform titleCam, titleLook, selectCam, selectLook;
        bool title; SidCharacter shown, spawned; float waveAt, wallTop = -1, wallFront = -1;

        void Awake()
        {
            I = this;
            if (heroes != null) foreach (var h in heroes) if (h) h.gameObject.SetActive(false);
            // how high the wall top is above the seat marker and how far ahead its front edge is (the log rail on top
            // overhangs the stones by a few centimetres), so every body sits on the wall instead of in it
            foreach (var c in GetComponentsInChildren<BoxCollider>(true))
                if (c.name == "Wall collider" && seat)
                {
                    wallTop = Mathf.Max(0, c.bounds.max.y - seat.position.y);
                    var fwd = Vector3.ProjectOnPlane(seat.forward, Vector3.up).normalized;
                    if (c.Raycast(new Ray(seat.position + fwd * 1.5f + Vector3.up * (wallTop - 0.05f), -fwd), out var hit, 1.5f)) wallFront = 1.5f - hit.distance + 0.03f;
                    break;
                }
        }

        SidCharacter BuiltIn(string id)
        {
            if (heroes == null) return null;
            SidCharacter first = null;
            foreach (var h in heroes) { if (!h) continue; if (!first) first = h; if (h.castId == id) return h; }
            return id == SidLooks.DefaultModel ? first : null;
        }

        /// <summary>The display copy for a look: a built-in one, or one made from the catalog (Alex if it can't be).</summary>
        SidCharacter Display(string id)
        {
            if (string.IsNullOrEmpty(id)) id = SidLooks.DefaultModel;
            var b = BuiltIn(id);
            if (b) return b;
            if (spawned && spawned.castId == id) return spawned;
            DropSpawned();
            var alex = BuiltIn(SidLooks.DefaultModel);
            var controller = alex && alex.animator ? alex.animator.runtimeAnimatorController : SidPlayer.I ? SidPlayer.I.PlayerController : null;
            spawned = SidCharacterCatalog.Spawn(id, transform, controller, out var why);
            if (!spawned) { if (SidCharacterCatalog.IsWearable(id)) Debug.LogWarning("title: cannot show " + id + ": " + why); return alex; }
            spawned.name = "Display " + id;
            if (alex) { spawned.gameObject.layer = alex.gameObject.layer; spawned.animator.cullingMode = alex.animator ? alex.animator.cullingMode : AnimatorCullingMode.CullUpdateTransforms; }
            return spawned;
        }
        void DropSpawned() { if (spawned) Destroy(spawned.gameObject); spawned = null; }

        void Show(SidCharacter h)
        {
            if (heroes != null) foreach (var x in heroes) if (x && x != h) x.gameObject.SetActive(false);
            if (spawned && spawned != h) DropSpawned();
            shown = h;
            if (h) h.gameObject.SetActive(true);
        }

        /// <summary>Title screen: the look you last wore sits on the wall.</summary>
        public void ShowTitle(string modelId)
        {
            title = true;
            var h = Display(modelId);
            Show(h);
            if (h)
            {
                if (seat) h.transform.SetPositionAndRotation(seat.position, seat.rotation);
                if (h.animator)
                {
                    h.animator.speed = 1;
                    // fitted onto the wall top, the lower legs hanging down its face
                    if (seat && wallTop >= 0) h.SitAt(seat, wallTop, wallFront, -1); else h.Sit(true);
                    h.animator.Play("Sit", 0, Random.value);
                    h.lookTarget = Camera.main ? Camera.main.transform : null; h.lookWeight = 0.75f;
                }
            }
            if (SidVehicle.Player && carSpot) SidVehicle.Player.Stage(carSpot.position, carSpot.eulerAngles.y, false);
        }

        /// <summary>Character creator: every new life starts as Alex, who waves at you.</summary>
        public void ShowSelect()
        {
            title = false;
            Pick();
            if (SidVehicle.Player && carSpot) SidVehicle.Player.Stage(carSpot.position, carSpot.eulerAngles.y, false);
        }

        /// <summary>Alex stands in front of the wall, looks at you and waves.</summary>
        public void Pick()
        {
            var h = Display(SidLooks.DefaultModel);
            Show(h);
            var spot = standSpots != null && standSpots.Length > 0 ? standSpots[Mathf.Min(1, standSpots.Length - 1)] : seat;
            if (h)
            {
                if (spot) h.transform.SetPositionAndRotation(spot.position, spot.rotation);
                if (h.animator)
                {
                    h.animator.speed = 1;
                    h.CancelAction(); h.Sit(false); h.animator.Play("Locomotion", 0, 0); h.Move(0);
                    h.lookTarget = Camera.main ? Camera.main.transform : null; h.lookWeight = 0.9f;
                    h.Do(SidCharacter.Action.Wave);
                }
            }
            waveAt = Time.unscaledTime + 7f;
        }

        public void Hide()
        {
            title = false; shown = null;
            if (heroes != null) foreach (var h in heroes) if (h) h.gameObject.SetActive(false);
            DropSpawned();
        }

        public void TitleCamera(float t)
        {
            var cam = SidCamera.I; if (!cam || !titleCam || !titleLook) return;
            // a slow, gentle drift so the scene breathes
            var drift = new Vector3(Mathf.Sin(t * 0.13f) * 0.25f, Mathf.Sin(t * 0.21f) * 0.08f, 0);
            cam.Shot(titleCam.position + titleCam.rotation * drift, titleLook.position, 40);
        }
        public void SelectCamera() { var cam = SidCamera.I; if (cam && selectCam && selectLook) cam.Shot(selectCam.position, selectLook.position, 34); }

        /// <summary>The display copy on stage right now (tests).</summary>
        public SidCharacter Shown => shown;
        /// <summary>The wall the title hero sits on, from the seat marker (tests).</summary>
        public float WallTop => wallTop;
        public float WallFront => wallFront;

        void Update()
        {
            if (!shown || title) return;
            if (Time.unscaledTime > waveAt) { shown.Do(SidCharacter.Action.Wave); waveAt = Time.unscaledTime + 9f; }
        }
    }
}
