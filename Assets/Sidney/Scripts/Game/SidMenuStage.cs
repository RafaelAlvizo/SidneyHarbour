using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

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

        /// <summary>How the hero spends the title screen; picked afresh each time the title opens.</summary>
        public enum Pose { Sit, Stand }
        public Pose TitlePose { get; private set; }
        // a three-quarter view from the lantern end of the wall, down the promenade to the wharf; the hero sits in the
        // right third, clear of the menu, on any screen shape
        static readonly Vector3 TitleCamLocal = new Vector3(-3.9f, 1.35f, 4.8f), StandLocal = new Vector3(-0.35f, 0, 0.75f);
        const float TitleFov = 40, HeroX = 0.66f, HeroY = 0.47f;
        Transform gaze; Vector3 gazeGoal, focus, introFrom; bool gazeAtCamera = true, gazeSettled; float gazeAt, introAt = -1;
        // where the title hero is looking, as (round, up) degrees from his facing, and how fast it is changing
        Vector2 gazeAngles, gazeMid, gazeVel, gazeMidVel;
        // the things he glances at besides you, as (round, up) degrees: down the promenade to the wharf, back along the
        // wall, the sky, the flowers at his feet.  All in front of him, so the head never has to twist round to the sea.
        static readonly Vector2[] Glances = { new Vector2(58, 6), new Vector2(42, 14), new Vector2(-52, 3), new Vector2(18, 28), new Vector2(-12, -16) };
        int lastGlance = -1;
        PostProcessVolume dof;
        readonly List<Renderer> hidden = new List<Renderer>();
        // townsfolk and neighbours keep strolling in the distance, but nobody wanders through the shot or onto the set
        // (who, whether they'd be shown anyway, their renderers)
        readonly List<(Component who, System.Func<bool> shown, Renderer[] parts)> walkers = new List<(Component, System.Func<bool>, Renderer[])>();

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

        /// <summary>Title screen: the look you last wore, either sitting on the wall watching the harbour or standing
        /// in front of it waving at you (a different mood each time, unless <paramref name="pose"/> is given).</summary>
        public void ShowTitle(string modelId, Pose? pose = null)
        {
            title = true;
            TitlePose = pose ?? (Random.value < 0.6f ? Pose.Sit : Pose.Stand);
            var h = Display(modelId);
            Show(h);
            if (!gaze) { gaze = new GameObject("Title gaze").transform; gaze.SetParent(transform, false); }
            gazeAtCamera = true; gazeAt = Time.unscaledTime + Random.Range(4f, 7f);
            if (h)
            {
                if (h.animator) h.animator.speed = 1;
                if (TitlePose == Pose.Sit)
                {
                    if (seat) h.transform.SetPositionAndRotation(seat.position, seat.rotation);
                    if (h.animator)
                    {
                        // fitted onto the wall top, the lower legs hanging down its face
                        if (seat && wallTop >= 0) h.SitAt(seat, wallTop, wallFront, -1); else h.Sit(true);
                        h.animator.Play("Sit", 0, Random.value);
                    }
                    h.lookWeight = 0.75f;
                    focus = (seat ? seat.position : transform.position) + Vector3.up * 0.83f;
                }
                else
                {
                    // in front of the wall, turned toward the camera, with a wave hello
                    var at = transform.TransformPoint(StandLocal);
                    var toCam = Vector3.ProjectOnPlane(transform.TransformPoint(TitleCamLocal) - at, Vector3.up);
                    h.transform.SetPositionAndRotation(at, Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toCam), 0.7f));
                    if (h.animator) { h.CancelAction(); h.Sit(false); h.animator.Play("Locomotion", 0, 0); h.Move(0); }
                    h.lookWeight = 0.9f;
                    waveAt = Time.unscaledTime + 1.2f;
                    focus = at + Vector3.up * 1.05f;
                }
                h.lookTarget = gaze;
                Aim(transform.TransformPoint(TitleCamLocal), true);
                h.Settle();
            }
            if (SidVehicle.Player && carSpot) SidVehicle.Player.Stage(carSpot.position, carSpot.eulerAngles.y, false);
            Tidy(true);
            TitleDepth(true);
        }

        /// <summary>The promenade benches beside the set poke out behind the hero from the title camera: hidden while
        /// the title shows.</summary>
        void Tidy(bool on)
        {
            foreach (var r in hidden) if (r) r.enabled = true;
            hidden.Clear();
            foreach (var w in walkers) if (w.who) ShowWalker(w.parts, w.shown());
            walkers.Clear();
            if (!on || !seat) return;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && !r.transform.IsChildOf(transform) && r.name.ToLowerInvariant().Contains("bench") && r.bounds.SqrDistance(seat.position) < 5.5f * 5.5f)
                { r.enabled = false; hidden.Add(r); }
            // the sleeping ones too: SidPerf wakes far townsfolk up as they come near, and they'd walk straight into the shot
            foreach (var w in FindObjectsByType<SidWalker>(FindObjectsInactive.Include, FindObjectsSortMode.None)) walkers.Add((w, () => w.Visible, w.GetComponentsInChildren<Renderer>(true)));
            foreach (var n in FindObjectsByType<SidNPC>(FindObjectsInactive.Include, FindObjectsSortMode.None)) walkers.Add((n, () => !n.atHome, n.GetComponentsInChildren<Renderer>(true)));
        }
        static void ShowWalker(Renderer[] parts, bool on) { foreach (var r in parts) if (r && r.enabled != on) r.enabled = on; }

        /// <summary>Hide anyone near the title camera's line of sight to the hero, close in front of the lens, or on the
        /// set itself.  Every frame: a jogger covers a metre in a few frames, and one frame that close fills the screen.</summary>
        void KeepWalkersClear()
        {
            if (walkers.Count == 0) return;
            Vector3 cam = transform.TransformPoint(TitleCamLocal), set = transform.position;
            foreach (var (who, shown, parts) in walkers)
            {
                if (!who) continue;
                var p = who.transform.position;
                var along = Vector3.ClampMagnitude(Vector3.Project(p - cam, focus - cam), Vector3.Distance(cam, focus) + 2);
                bool inShot = (p - (cam + along)).sqrMagnitude < 3.5f * 3.5f || (p - cam).sqrMagnitude < 12 * 12 || (p - set).sqrMagnitude < 5 * 5;
                ShowWalker(parts, !inShot && shown());
            }
        }

        /// <summary>A gentle depth of field on the title (the hero sharp, the harbour softly out of focus) and a light
        /// vignette that settles the eye on him.  Low quality keeps just the vignette.</summary>
        void TitleDepth(bool on)
        {
            if (dof) { RuntimeUtilities.DestroyVolume(dof, true, true); dof = null; }
            if (!on || PostProcessManager.instance == null) return;
            var v = ScriptableObject.CreateInstance<Vignette>();
            v.enabled.Override(true); v.intensity.Override(0.2f); v.smoothness.Override(0.5f); v.center.Override(new Vector2(HeroX - 0.06f, 0.5f)); v.color.Override(new Color(0.2f, 0.11f, 0.12f));
            if (SidSave.Settings.quality == 0) { dof = PostProcessManager.instance.QuickVolume(0, 120, v); dof.gameObject.name = "Title look"; return; }
            var d = ScriptableObject.CreateInstance<DepthOfField>();
            d.enabled.Override(true); d.focusDistance.Override(4.5f); d.aperture.Override(3.5f); d.focalLength.Override(50f); d.kernelSize.Override(KernelSize.Medium);
            dof = PostProcessManager.instance.QuickVolume(0, 120, d, v);
            dof.gameObject.name = "Title look";
        }

        /// <summary>Character creator: every new life starts as Alex, who waves at you.</summary>
        public void ShowSelect()
        {
            title = false;
            Tidy(false); TitleDepth(false);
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
                }
                h.Settle();
            }
            waveAt = Time.unscaledTime + 0.4f;
        }

        public void Hide()
        {
            title = false; shown = null;
            Tidy(false); TitleDepth(false);
            if (heroes != null) foreach (var h in heroes) if (h) h.gameObject.SetActive(false);
            DropSpawned();
        }

        /// <summary>Put the camera a little back and above the title shot, so it glides in as the menu appears.</summary>
        public void TitleCameraIntro()
        {
            var cam = SidCamera.I; if (!cam) return;
            var pos = transform.TransformPoint(TitleCamLocal);
            var back = (pos - focus).normalized;
            cam.transform.position = introFrom = pos + back * 1.6f + Vector3.up * 0.5f;
            cam.transform.rotation = Quaternion.LookRotation(Frame(cam.transform.position, focus, TitleFov, HeroX, HeroY) - cam.transform.position);
            cam.cam.fieldOfView = TitleFov;
            introAt = Time.unscaledTime;
        }

        public void TitleCamera(float t)
        {
            var cam = SidCamera.I; if (!cam) return;
            // a slow, gentle drift so the scene breathes; the framing follows the hero's head, smoothed so a wave doesn't shake it
            var drift = new Vector3(Mathf.Sin(t * 0.13f) * 0.22f, Mathf.Sin(t * 0.21f) * 0.06f, Mathf.Sin(t * 0.09f) * 0.15f);
            var pos = transform.TransformPoint(TitleCamLocal) + transform.rotation * drift;
            // the glide in eases away from rest instead of jumping straight to full speed
            if (introAt >= 0) pos = Vector3.Lerp(introFrom, pos, Mathf.SmoothStep(0, 1, (Time.unscaledTime - introAt) / 2.2f));
            var head = shown && shown.animator && shown.animator.isHuman ? shown.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head) focus = Vector3.Lerp(focus, head.position, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 1.5f));
            cam.Shot(pos, Frame(pos, focus, TitleFov, HeroX, HeroY), TitleFov);
            if (dof && dof.profile.TryGetSettings<DepthOfField>(out var depth)) depth.focusDistance.value = Vector3.Distance(pos, focus);
        }
        /// <summary>A look point for a camera at <paramref name="cam"/> that puts <paramref name="subject"/> at viewport
        /// (<paramref name="x"/>, <paramref name="y"/>) for the current screen shape.</summary>
        public static Vector3 Frame(Vector3 cam, Vector3 subject, float fov, float x, float y)
        {
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9;
            float halfV = fov * 0.5f * Mathf.Deg2Rad, halfH = Mathf.Atan(Mathf.Tan(halfV) * aspect);
            float yaw = Mathf.Atan((2 * x - 1) * Mathf.Tan(halfH)) * Mathf.Rad2Deg, pitch = Mathf.Atan((2 * y - 1) * Mathf.Tan(halfV)) * Mathf.Rad2Deg;
            var dir = Quaternion.AngleAxis(-yaw, Vector3.up) * (subject - cam);
            dir = Quaternion.AngleAxis(pitch, Vector3.Cross(Vector3.up, dir).normalized) * dir;
            return cam + dir;
        }
        /// <summary>The creator: Alex on the right of the frame, clear of the card, the signpost tucked away behind it.</summary>
        public void SelectCamera()
        {
            var cam = SidCamera.I; if (!cam) return;
            var pos = transform.TransformPoint(new Vector3(-1.1f, 1.15f, 6.2f));
            var who = shown ? shown.transform.position + Vector3.up * 1.05f : selectLook ? selectLook.position : transform.position;
            cam.Shot(pos, Frame(pos, who, 34, 0.68f, 0.43f), 34);
        }

        /// <summary>The display copy on stage right now (tests).</summary>
        public SidCharacter Shown => shown;
        /// <summary>The title hero is looking at you rather than off at the harbour (tests).</summary>
        public bool GazeAtCamera => gazeAtCamera;
        /// <summary>The wall the title hero sits on, from the seat marker (tests).</summary>
        public float WallTop => wallTop;
        public float WallFront => wallFront;

        void Update()
        {
            if (!shown) return;
            if (!title) { if (Time.unscaledTime > waveAt && Gesture("Wave")) waveAt = Time.unscaledTime + 9f; EaseOutOfGesture(); return; }
            KeepWalkersClear();
            // the title hero comes alive: now and then a look down the promenade, up at the sky or the gull on the sign,
            // then back to you
            if (Time.unscaledTime > gazeAt)
            {
                gazeAtCamera = !gazeAtCamera || Random.value < 0.25f;
                if (!gazeAtCamera)
                {
                    int g; do g = Random.Range(0, Glances.Length); while (g == lastGlance);
                    lastGlance = g;
                    var look = Glances[g] + new Vector2(Random.Range(-6f, 6f), Random.Range(-3f, 3f));
                    gazeGoal = TitlePose == Pose.Sit && Random.value < 0.25f ? transform.TransformPoint(new Vector3(2.25f, 1.9f, -0.1f))
                        : Eye() + Facing() * (Quaternion.Euler(-look.y, look.x, 0) * Vector3.forward) * 10;
                }
                gazeAt = Time.unscaledTime + (gazeAtCamera ? Random.Range(5f, 9f) : Random.Range(2.5f, 4.5f));
            }
            Aim(gazeAtCamera && Camera.main ? Camera.main.transform.position : gazeGoal);
            if (TitlePose != Pose.Stand) return;
            // a wave or a cheer once he has turned back to you
            if (Time.unscaledTime > waveAt && gazeAtCamera && gazeSettled && Gesture(Random.value < 0.8f ? "Wave" : "Cheer")) waveAt = Time.unscaledTime + Random.Range(9f, 14f);
            EaseOutOfGesture();
        }

        /// <summary>Start a gesture from standing, blended in more gently than the in-game emote (whose quick blend
        /// reads as a jerk when the camera is this close).  False while he is busy.</summary>
        bool Gesture(string state)
        {
            var a = shown ? shown.animator : null;
            if (!a || a.IsInTransition(0) || !a.GetCurrentAnimatorStateInfo(0).IsName("Locomotion")) return false;
            a.CrossFadeInFixedTime(state, 0.45f);
            return true;
        }
        /// <summary>...and blend back to standing over the gesture's last moments, before the controller's short exit.</summary>
        void EaseOutOfGesture()
        {
            var a = shown ? shown.animator : null; if (!a || a.IsInTransition(0)) return;
            var st = a.GetCurrentAnimatorStateInfo(0);
            if (st.IsTag("Gesture") && (1 - st.normalizedTime) * st.length < 0.45f) a.CrossFadeInFixedTime("Locomotion", 0.45f);
        }

        Quaternion Facing() => Quaternion.LookRotation(Vector3.ProjectOnPlane(shown.transform.forward, Vector3.up), Vector3.up);
        Vector3 Eye()
        {
            var head = shown.animator && shown.animator.isHuman ? shown.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            return head ? head.position : shown.transform.position + Vector3.up * 1.2f;
        }

        /// <summary>Turn the title hero's head toward <paramref name="goal"/> the way a person does: easing out of one look
        /// and into the next (two springs, so it never starts or stops with a jolt), and only as far round as a neck goes.</summary>
        void Aim(Vector3 goal, bool snap = false)
        {
            if (!shown || !gaze) return;
            Vector3 eye = Eye(), d = Quaternion.Inverse(Facing()) * (goal - eye);
            var want = new Vector2(Mathf.Clamp(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -65, 65),
                Mathf.Clamp(Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, -20, 30));
            if (snap) { gazeAngles = gazeMid = want; gazeVel = gazeMidVel = Vector2.zero; }
            float dt = Time.unscaledDeltaTime;
            gazeMid = Vector2.SmoothDamp(gazeMid, want, ref gazeMidVel, 0.18f, Mathf.Infinity, dt);
            gazeAngles = Vector2.SmoothDamp(gazeAngles, gazeMid, ref gazeVel, 0.22f, Mathf.Infinity, dt);
            gazeSettled = (gazeAngles - want).sqrMagnitude < 16;
            gaze.position = eye + Facing() * (Quaternion.Euler(-gazeAngles.y, gazeAngles.x, 0) * Vector3.forward) * 4;
        }
    }
}
