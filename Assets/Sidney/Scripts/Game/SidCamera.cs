using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Orbit camera: mouse look, wheel zoom, shoulder offset, collision, a two-shot
    /// framing for conversations, a dollhouse cut-away inside the cottage (roof and the walls
    /// between camera and player are hidden) and scripted shots for menus / cutscenes.</summary>
    public class SidCamera : MonoBehaviour
    {
        public static SidCamera I;
        public Transform target;
        public float yaw, pitch = 12, distance = 4.2f;
        float curDist = 4.2f; Vector3 pivot; bool snapped;
        public enum CamMode { Follow, Dialogue, Cutaway, Shot, Decorate }
        public CamMode mode = CamMode.Follow;
        public Transform talkPartner;
        Vector3 shotPos, shotLook; float shotFov = 50;
        public Camera cam;
        readonly List<Renderer> hidden = new List<Renderer>();
        Renderer[] homeRoof; (Renderer r, Vector3 n)[] homeWalls;
        float cutawayBlend;
        int dialogueSide;
        // first person: C toggles, or zoom all the way in with the wheel (zoom back out to leave)
        public bool firstPerson;
        public bool FirstPersonActive => firstPerson && mode == CamMode.Follow && target && SidPlayer.I && (target == SidPlayer.I.transform || SidVehicle.Driving);
        Vector3 eyeSmooth; SidCharacter fpBody; float defaultNear = -1;

        public void SetFirstPerson(bool on)
        {
            if (firstPerson == on) return;
            firstPerson = on;
            SidSave.Settings.firstPerson = on;
            if (on) pitch = Mathf.Clamp(pitch, -10, 20);
            else distance = Mathf.Max(distance, 3.2f);
            snapped = false;
            SidHUD.I?.Toast(on ? "First-person view  ·  C or scroll out for third person" : "Third-person view", SidUI.Sea, 2);
        }

        /// <summary>Our own body stays hidden in first person (only its shadow shows).</summary>
        void HideBody(SidCharacter b)
        {
            if (fpBody == b) return;
            if (fpBody) foreach (var r in fpBody.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            fpBody = b;
            if (fpBody) foreach (var r in fpBody.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }

        Vector3 EyePosition()
        {
            var drv = SidVehicle.Driving;
            if (drv) return drv.transform.TransformPoint(new Vector3(-0.32f, 1.22f, -0.1f));     // the driver's seat
            var pl = SidPlayer.I; var b = pl.body;
            var flat = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            var head = b && b.animator && b.animator.isHuman ? b.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            var eye = head ? head.position + Vector3.up * 0.07f + flat * 0.14f : pl.transform.position + Vector3.up * 1.3f + flat * 0.14f;
            // Reduce motion: no head bob from the walk cycle
            return SidSave.Settings.reduceMotion && !pl.IsSeated && !pl.Swimming ? new Vector3(eye.x, pl.transform.position.y + 1.3f, eye.z) : eye;
        }

        // camera spot for the conversation shot: back toward the player and out to one side
        Vector3 Cam2Shot(Vector3 toP, int sideSign)
        {
            var side = Vector3.Cross(Vector3.up, toP) * sideSign;
            return talkPartner.position + Vector3.up * 1.7f - toP * 2.5f + side * 2.0f;      // wide enough to clear a big chibi head and hat
        }

        // free distance from the partner's face toward a camera spot (the two talkers don't count)
        float Clear(Vector3 face, Vector3 spot)
        {
            var d = spot - face; float clear = d.magnitude;
            foreach (var h in Physics.SphereCastAll(face, 0.2f, d.normalized, d.magnitude, ~(1 << 4) & ~(1 << 2), QueryTriggerInteraction.Ignore))
                if (!h.transform.IsChildOf(target) && !h.transform.IsChildOf(talkPartner)) clear = Mathf.Min(clear, h.distance - 0.1f);
            return clear;
        }

        void Awake() { I = this; cam = GetComponent<Camera>(); if (!GetComponent<SidFoliageFade>()) gameObject.AddComponent<SidFoliageFade>(); }

        public void Snap() { snapped = false; }
        public void Shot(Vector3 pos, Vector3 look, float fov = 50) { mode = CamMode.Shot; shotPos = pos; shotLook = look; shotFov = fov; }

        void FindHome()
        {
            var roof = new List<Renderer>(); var walls = new List<(Renderer, Vector3)>();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.name.StartsWith("Home_")) continue;
                if (r.name.StartsWith("Home_Roof")) roof.Add(r);
                else if (r.name.StartsWith("Home_Wall"))
                {
                    var w = SidWorld.I;
                    var c = r.bounds.center; var d = c - (w ? w.homeCenter : Vector3.zero); d.y = 0;
                    walls.Add((r, d.normalized));
                }
            }
            homeRoof = roof.ToArray(); homeWalls = walls.ToArray();
        }

        void LateUpdate()
        {
            if (!cam) cam = GetComponent<Camera>();
            var game = SidGame.I;
            var st = SidSave.Settings;
            bool look = game && (game.Mode == SidGame.GameMode.Play || game.Mode == SidGame.GameMode.Decorate) && Cursor.lockState == CursorLockMode.Locked;
            if (mode == CamMode.Shot)
            {
                if (homeRoof == null) FindHome();
                ApplyCutaway(game && game.Mode == SidGame.GameMode.Decorate);      // decorating: roof and near walls stay hidden from every angle
                transform.position = Vector3.Lerp(transform.position, shotPos, 1 - Mathf.Exp(-2.5f * Time.unscaledDeltaTime));
                var q = Quaternion.LookRotation(shotLook - transform.position);
                transform.rotation = Quaternion.Slerp(transform.rotation, q, 1 - Mathf.Exp(-3f * Time.unscaledDeltaTime));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, shotFov, Time.unscaledDeltaTime * 2);
                return;
            }
            if (!target) return;
            if (homeRoof == null) FindHome();
            bool inside = SidPlayer.I && SidPlayer.I.Indoors && mode != CamMode.Dialogue;
            if (look)
            {
                float sens = 2.2f * st.mouse;
                yaw += Input.GetAxis("Mouse X") * sens;
                pitch += Input.GetAxis("Mouse Y") * sens * (st.invertY ? 1 : -1);
                float wheel = Input.GetAxis("Mouse ScrollWheel");
                float minD = SidVehicle.Driving ? 5f : 1.6f;
                if (firstPerson) { if (wheel < -0.01f) SetFirstPerson(false); }
                else if (wheel > 0.01f && distance <= minD + 0.01f && mode == CamMode.Follow) SetFirstPerson(true);
                else distance = Mathf.Clamp(distance - wheel * 6f, minD, SidVehicle.Driving ? 12f : 9f);
            }
            if (game && game.Mode == SidGame.GameMode.Play && Input.GetKeyDown(KeyCode.C)) SetFirstPerson(!firstPerson);
            if (defaultNear < 0) defaultNear = cam.nearClipPlane;
            if (FirstPersonActive)
            {
                pitch = Mathf.Clamp(pitch, -80, 80);
                HideBody(SidVehicle.Driving ? null : SidPlayer.I.body);
                var eye = EyePosition();
                eyeSmooth = snapped ? Vector3.Lerp(eyeSmooth, eye, 1 - Mathf.Exp(-25 * Time.deltaTime)) : eye;
                if (SidPlayer.I.Swimming && SidWorld.I) eyeSmooth.y = Mathf.Max(eyeSmooth.y, SidWorld.I.seaY + 0.3f);
                transform.position = eyeSmooth;
                transform.rotation = Quaternion.Euler(pitch, yaw, 0);
                cam.nearClipPlane = 0.1f;       // the eye never comes closer to a wall than the body radius
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 70, Time.deltaTime * 4);
                snapped = true; cutawayBlend = 0;
                ApplyCutaway(false);
                return;
            }
            HideBody(null);
            cam.nearClipPlane = defaultNear;
            if (Input.GetKey(KeyCode.Q)) yaw -= 90 * Time.deltaTime;
            if (Input.GetKey(KeyCode.R) && game && game.Mode == SidGame.GameMode.Play) yaw += 90 * Time.deltaTime;
            cutawayBlend = Mathf.MoveTowards(cutawayBlend, inside ? 1 : 0, Time.deltaTime * 2.5f);
            float minP = Mathf.Lerp(-30, 35, cutawayBlend), maxP = Mathf.Lerp(70, 75, cutawayBlend);
            pitch = Mathf.Clamp(pitch, minP, maxP);
            float dist = Mathf.Lerp(distance, Mathf.Max(distance, 6.5f), cutawayBlend);
            Vector3 targetPivot = target.position + Vector3.up * (SidVehicle.Driving ? 1.9f : Mathf.Lerp(1.4f, 1.0f, cutawayBlend));
            if (mode == CamMode.Dialogue && talkPartner)
            {
                // three-quarter two-shot: camera off to one side of the pair, nearer the player, so the
                // partner's face is centred and seen from the front while the player sits at the frame edge
                var toP = Vector3.ProjectOnPlane(talkPartner.position - target.position, Vector3.up); if (toP.sqrMagnitude < 0.01f) toP = target.forward; toP.Normalize();
                var face = talkPartner.position + Vector3.up * 1.15f;
                if (dialogueSide == 0) dialogueSide = Clear(face, Cam2Shot(toP, 1)) >= Clear(face, Cam2Shot(toP, -1)) ? 1 : -1;
                var want2 = Cam2Shot(toP, dialogueSide);
                var back = want2 - face; float clear = Clear(face, want2);
                var pos = face + back.normalized * Mathf.Max(1.2f, clear);
                var lookAt = talkPartner.position + Vector3.up * 1.0f - toP * 0.35f;
                transform.position = Vector3.Lerp(transform.position, pos, 1 - Mathf.Exp(-4 * Time.deltaTime));
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookAt - transform.position), 1 - Mathf.Exp(-5 * Time.deltaTime));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 44, Time.deltaTime * 3);
                ApplyCutaway(false);
                return;
            }
            dialogueSide = 0;
            pivot = snapped ? Vector3.Lerp(pivot, targetPivot, 1 - Mathf.Exp(-12 * Time.deltaTime)) : targetPivot;
            var rot = Quaternion.Euler(pitch, yaw, 0);
            Vector3 shoulder = rot * new Vector3(0.38f * (1 - cutawayBlend), 0, 0);
            int camMask = ~(1 << 4) & ~(1 << 2) & ~(1 << 8);
            // a wall right beside the player: keep the cast origin out of it, or the cast starts inside and misses
            if (shoulder.sqrMagnitude > 0.0001f && Physics.SphereCast(pivot, 0.2f, shoulder.normalized, out var sh, shoulder.magnitude + 0.05f, camMask, QueryTriggerInteraction.Ignore))
                shoulder = shoulder.normalized * Mathf.Max(0, sh.distance - 0.05f);
            Vector3 dir = rot * Vector3.back;
            float want = dist;
            if (cutawayBlend < 0.5f && Physics.SphereCast(pivot + shoulder, 0.22f, dir, out var hit, dist, camMask, QueryTriggerInteraction.Ignore))
                want = Mathf.Max(0.8f, hit.distance - 0.1f);
            curDist = snapped ? (want < curDist ? want : Mathf.Lerp(curDist, want, 1 - Mathf.Exp(-4 * Time.deltaTime))) : want;
            transform.position = pivot + shoulder + dir * curDist;
            // swimming: never let the camera dip under the waves
            if (SidPlayer.I && SidPlayer.I.Swimming && SidWorld.I && transform.position.y < SidWorld.I.seaY + 0.35f)
                transform.position = new Vector3(transform.position.x, SidWorld.I.seaY + 0.35f, transform.position.z);
            transform.rotation = rot;
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, SidVehicle.Driving ? 58 + Mathf.Abs(SidVehicle.Driving.Speed) * 0.5f : 52, Time.deltaTime * 3);
            snapped = true;
            ApplyCutaway(cutawayBlend > 0.5f);
        }

        void ApplyCutaway(bool on)
        {
            if (homeRoof == null) return;
            foreach (var r in homeRoof) if (r) r.enabled = !on;
            var fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            foreach (var (r, n) in homeWalls)
                if (r) r.enabled = !on || Vector3.Dot(n, fwd) > -0.2f;   // hide walls between camera and room
        }
    }
}
