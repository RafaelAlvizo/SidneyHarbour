using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Persistent, non-interactive nameplates, rendered after avatar/camera movement.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class SidPlayerNames : MonoBehaviour
    {
        sealed class Plate
        {
            public RectTransform root, leader;
            public Text label;
            public SidCharacter body;
            public Renderer[] renderers;
            public Transform head;
            public string name;
            public float scale;
            public Image dot;
            public SidPlayerIdentity.VoiceBadge voice;
            public CanvasGroup fade, leaderFade;
            public float checkAt, blockedSince = -1;     // line of sight: next check, and since when it has been blocked
            public Vector3 lean; public bool leanReady;  // where the head sits off the root, smoothed
        }
        // Line of sight is checked a few times a second, and a name only goes once it has stayed blocked a moment,
        // so brushing past a corner or a lamp post doesn't make it blink.
        const float CheckEvery = .1f, HideAfter = .25f;
        const int SolidMask = ~((1 << 2) | (1 << 4) | (1 << 8));      // not Ignore Raycast, water or the invisible shore walls
        static readonly RaycastHit[] hits = new RaycastHit[16];
        readonly Dictionary<SidPlayerIdentity.Player, Plate> plates = new Dictionary<SidPlayerIdentity.Player, Plate>();
        readonly List<SidPlayerIdentity.Player> removed = new List<SidPlayerIdentity.Player>();
        readonly List<Rect> occupied = new List<Rect>();
        RectTransform layer, leaders;
        void Awake() => layer = (RectTransform)transform;
        internal void Init(RectTransform lineLayer) => leaders = lineLayer;
        void LateUpdate()
        {
            var players = SidPlayerIdentity.Players;
            removed.Clear();
            foreach (var pair in plates)
            {
                bool present = false; for (int i = 0; i < players.Count; i++) if (players[i] == pair.Key) { present = true; break; }
                if (!present)
                {
                    pair.Value.root.gameObject.SetActive(false); pair.Value.leader.gameObject.SetActive(false);
                    Destroy(pair.Value.root.gameObject); Destroy(pair.Value.leader.gameObject); removed.Add(pair.Key);
                }
            }
            foreach (var player in removed) plates.Remove(player);
            occupied.Clear();
            SidHUD.I?.ReserveSpeechRects(layer, occupied);
            var camera = SidCamera.I ? SidCamera.I.cam : Camera.main;
            if (!camera) return;
            // Remote names take precedence over your own when two heads meet in screen space.
            for (int pass = 0; pass < 2; pass++) for (int i = 0; i < players.Count; i++)
            {
                var player = players[i]; if (player.Local != (pass == 1)) continue;
                if (!plates.TryGetValue(player, out var plate)) { plate = Create(player); plates.Add(player, plate); }
                bool show = player.Active && player.Target && !(player.Local && camera && SidCamera.I && SidCamera.I.firstPerson && !SidPov.Click)     // (no first person in point and click)
                    && !(player.Local && SidDecor.Active);     // (your body is out of the way while you decorate, and so is your name)
                if (!show) { plate.root.gameObject.SetActive(false); plate.leader.gameObject.SetActive(false); continue; }
                if (plate.body != player.Body)
                {
                    plate.body = player.Body;
                    plate.renderers = player.Body ? player.Body.GetComponentsInChildren<Renderer>(true) : null;
                    var animator = player.Body ? player.Body.animator : null;
                    plate.head = animator && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
                    plate.leanReady = false;
                }
                var top = player.Position + Vector3.up * 1.9f;
                if (plate.head)
                {
                    // centred over the head, not the feet: a running chibi leans its big head well off its root.  Only
                    // the lean is smoothed (the run cycle's bob doesn't shake the name); the root keeps it locked on at speed.
                    var lean = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(plate.head.position - player.Position, Vector3.up), .8f);
                    plate.lean = plate.leanReady ? Vector3.Lerp(plate.lean, lean, 1 - Mathf.Exp(-10 * Time.unscaledDeltaTime)) : lean;
                    plate.leanReady = true;
                    // just clear of the hair: chibi heads are big, so the head bone needs a generous lift (skinned mesh
                    // bounds are too loose to measure the hair by - a name placed on them floats well above the head)
                    top += plate.lean; top.y = plate.head.position.y + .6f;
                }
                if (!plate.head && plate.renderers != null) foreach (var renderer in plate.renderers)
                    if (renderer && renderer.enabled) top.y = Mathf.Max(top.y, Mathf.Min(renderer.bounds.max.y + .15f, player.Position.y + 2.4f));
                var screen = camera.WorldToScreenPoint(top);
                float far = (top - camera.transform.position).sqrMagnitude;
                show = screen.z > .1f && far < 70 * 70 &&
                    screen.x > 0 && screen.x < Screen.width && screen.y > 0 && screen.y < Screen.height;
                if (!show) { plate.root.gameObject.SetActive(false); plate.leader.gameObject.SetActive(false); continue; }
                // Someone behind a wall or a building has no name showing; each machine judges from its own camera.
                // Your own name is never hidden (the camera already keeps you in view).
                if (!player.Local && Time.unscaledTime >= plate.checkAt)
                {
                    plate.checkAt = Time.unscaledTime + CheckEvery;
                    var head = plate.head ? plate.head.position : player.Position + Vector3.up * 1.5f;
                    var car = plate.body ? plate.body.GetComponentInParent<SidVehicle>() : null;
                    var eye = camera.transform.position;
                    if (Clear(eye, head, player.Target, car) || Clear(eye, Vector3.Lerp(player.Position, head, .5f), player.Target, car)) plate.blockedSince = -1;
                    else if (plate.blockedSince < 0) plate.blockedSince = Time.unscaledTime;
                }
                if (plate.blockedSince >= 0 && Time.unscaledTime - plate.blockedSince >= HideAfter)
                { plate.root.gameObject.SetActive(false); plate.leader.gameObject.SetActive(false); continue; }
                if (plate.name != player.Name || plate.scale != SidUI.Scale || plate.voice != player.Voice)
                {
                    bool badge = player.Voice != SidPlayerIdentity.VoiceBadge.None;
                    plate.name = player.Name; plate.scale = SidUI.Scale; plate.voice = player.Voice; plate.label.text = player.Name;
                    plate.label.fontSize = Mathf.RoundToInt(16 * SidUI.Scale);
                    plate.label.resizeTextMaxSize = plate.label.fontSize;
                    plate.label.rectTransform.offsetMin = new Vector2(badge ? 24 : 11, 1);
                    float width = Mathf.Clamp(plate.label.preferredWidth + (badge ? 40 : 26), 56, 280);
                    plate.root.sizeDelta = new Vector2(width, Mathf.Max(26 * SidUI.Scale, SidUI.TextHeight(plate.label, width - (badge ? 35 : 22)) + 6));
                    // voice chat: a green dot while they talk, grey if you muted them, coral when their mic is off
                    plate.dot.gameObject.SetActive(badge);
                    plate.dot.color = player.Voice == SidPlayerIdentity.VoiceBadge.Talking ? SidUI.Sage : player.Voice == SidPlayerIdentity.VoiceBadge.TalkingMuted ? SidUI.InkSoft : SidUI.Coral;
                }
                if (player.Voice == SidPlayerIdentity.VoiceBadge.Talking) plate.dot.transform.localScale = Vector3.one * (1f + 0.22f * Mathf.Sin(Time.unscaledTime * 12f));
                RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, null, out var anchor);
                anchor.y += 3 * SidUI.Scale;                    // a little air between the hair and the name
                var size = plate.root.sizeDelta; bool placed = false; Rect rect = default;
                for (int row = 0; row < 5 && !placed; row++)
                {
                    var center = anchor + Vector2.up * (size.y * .5f + row * (size.y + 6));
                    rect = new Rect(center - size * .5f, size);
                    rect.x = Mathf.Clamp(rect.x, layer.rect.xMin + 8, layer.rect.xMax - size.x - 8);
                    if (rect.yMax > layer.rect.yMax - 12) continue;
                    placed = true; foreach (var other in occupied) if (other.Overlaps(rect)) { placed = false; break; }
                }
                bool was = plate.root.gameObject.activeSelf;
                plate.root.gameObject.SetActive(placed);
                if (!placed) { plate.leader.gameObject.SetActive(false); continue; }
                occupied.Add(rect); plate.root.anchoredPosition = rect.center;
                // names ease in when they (re)appear, and far-off ones sit back so a crowd across the square stays quiet
                float alpha = Mathf.Lerp(1, .6f, Mathf.InverseLerp(25 * 25, 70 * 70, far));
                plate.fade.alpha = plate.leaderFade.alpha = was ? Mathf.MoveTowards(plate.fade.alpha, alpha, Time.unscaledDeltaTime * 5) : 0;
                // A short leader preserves who the label belongs to when clustered heads need separate rows.
                var delta = anchor - rect.center; float length = Mathf.Max(0, delta.magnitude - size.y * .5f);
                plate.leader.gameObject.SetActive(length > 8);
                if (length > 8)
                {
                    plate.leader.sizeDelta = new Vector2(2, length);
                    plate.leader.anchoredPosition = rect.center + delta.normalized * (size.y * .5f + length * .5f);
                    plate.leader.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg - 90);
                }
            }
        }
        /// <summary>Nothing solid between the camera and <paramref name="point"/>.  People (passers-by, avatars, ourselves)
        /// and the car either of us sits in don't count, nor do walls the dollhouse cut-away has made see-through.</summary>
        static bool Clear(Vector3 eye, Vector3 point, Transform target, SidVehicle car)
        {
            if (SidRoomView.Hidden(point)) return false;            // in another room of a house shown room by room
            var d = point - eye; float length = d.magnitude;
            if (length < .05f) return true;
            int n = Physics.RaycastNonAlloc(eye, d / length, hits, length, SolidMask, QueryTriggerInteraction.Ignore);
            var inside = SidVehicle.Inside; var me = SidPlayer.I ? SidPlayer.I.transform : null;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider; var t = c.transform;
                if ((target && t.IsChildOf(target)) || (me && t.IsChildOf(me)) || (car && t.IsChildOf(car.transform)) || (inside && t.IsChildOf(inside.transform))) continue;
                if (c.GetComponentInParent<SidCharacter>() || SidDecorCutaway.SeesThrough(hits[i].point)) continue;
                return false;
            }
            return true;
        }
        Plate Create(SidPlayerIdentity.Player player)
        {
            // the name on a soft shadow: white letters over a blurred, see-through cloud of the game's shade - no box,
            // readable on bright pavement and at night alike
            var root = SidUI.New("Player name " + player.Name, layer); root.anchorMin = root.anchorMax = root.pivot = Vector2.one * .5f;
            var fade = root.gameObject.AddComponent<CanvasGroup>(); fade.interactable = fade.blocksRaycasts = false;
            var cloud = SidUI.New("Shadow", root); cloud.Place(Vector2.zero, Vector2.one, new Vector2(-12, -9), new Vector2(12, 9));
            var soft = cloud.gameObject.AddComponent<Image>(); soft.sprite = SidUI.Soft; soft.type = Image.Type.Sliced;
            soft.pixelsPerUnitMultiplier = 2.5f; soft.color = SidUI.Shade; soft.raycastTarget = false;
            var leader = SidUI.Panel(leaders, new Color(1, 1, 1, .8f), SidUI.Pill, "Name leader"); leader.raycastTarget = false;
            var line = (RectTransform)leader.transform; line.anchorMin = line.anchorMax = line.pivot = Vector2.one * .5f; line.SetAsFirstSibling();
            var leaderFade = line.gameObject.AddComponent<CanvasGroup>(); leaderFade.interactable = leaderFade.blocksRaycasts = false;
            var dot = SidUI.Icon(root, SidUI.Circle, SidUI.Sage, 10); dot.name = "Voice dot";
            ((RectTransform)dot.transform).At(new Vector2(0, 0.5f), new Vector2(10, 0), new Vector2(10, 10));
            dot.gameObject.SetActive(false);
            var label = SidUI.Label(root, player.Name, 16, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter, "Username");
            var lift = label.gameObject.AddComponent<Shadow>(); lift.effectColor = new Color(.16f, .11f, .13f, .5f); lift.effectDistance = new Vector2(0, -1);
            label.supportRichText = false; label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 12; label.resizeTextMaxSize = label.fontSize;
            label.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(11, 1), new Vector2(-11, -1));
            return new Plate { root = root, leader = line, label = label, dot = dot, fade = fade, leaderFade = leaderFade };
        }
    }
}
