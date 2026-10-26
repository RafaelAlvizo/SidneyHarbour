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
            public Image dot; public Outline rim; public Color rimColor;
            public SidPlayerIdentity.VoiceBadge voice;
        }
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
                bool show = player.Active && player.Target && !(player.Local && camera && SidCamera.I && SidCamera.I.firstPerson);
                if (!show) { plate.root.gameObject.SetActive(false); plate.leader.gameObject.SetActive(false); continue; }
                if (plate.body != player.Body)
                {
                    plate.body = player.Body;
                    plate.renderers = player.Body ? player.Body.GetComponentsInChildren<Renderer>(true) : null;
                    var animator = player.Body ? player.Body.animator : null;
                    plate.head = animator && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
                }
                var top = player.Position + Vector3.up * 1.9f;
                if (plate.head) top.y = plate.head.position.y + .45f;
                if (!plate.head && plate.renderers != null) foreach (var renderer in plate.renderers)
                    if (renderer && renderer.enabled) top.y = Mathf.Max(top.y, Mathf.Min(renderer.bounds.max.y + .15f, player.Position.y + 2.4f));
                var screen = camera.WorldToScreenPoint(top);
                show = screen.z > .1f && (top - camera.transform.position).sqrMagnitude < 70 * 70 &&
                    screen.x > 0 && screen.x < Screen.width && screen.y > 0 && screen.y < Screen.height;
                if (!show) { plate.root.gameObject.SetActive(false); plate.leader.gameObject.SetActive(false); continue; }
                if (plate.name != player.Name || plate.scale != SidUI.Scale || plate.voice != player.Voice)
                {
                    bool badge = player.Voice != SidPlayerIdentity.VoiceBadge.None;
                    plate.name = player.Name; plate.scale = SidUI.Scale; plate.voice = player.Voice; plate.label.text = player.Name;
                    plate.label.fontSize = Mathf.RoundToInt(21 * SidUI.Scale);
                    plate.label.resizeTextMaxSize = plate.label.fontSize;
                    plate.label.rectTransform.offsetMin = new Vector2(badge ? 30 : 10, 2);
                    float width = Mathf.Clamp(plate.label.preferredWidth + (badge ? 50 : 30), 84, 320);
                    plate.root.sizeDelta = new Vector2(width, Mathf.Max(38 * SidUI.Scale, SidUI.TextHeight(plate.label, width - (badge ? 40 : 20)) + 8));
                    // voice chat: a green dot (and rim) while they talk, grey if you muted them, coral when their mic is off
                    plate.dot.gameObject.SetActive(badge);
                    plate.dot.color = player.Voice == SidPlayerIdentity.VoiceBadge.Talking ? SidUI.Sage : player.Voice == SidPlayerIdentity.VoiceBadge.TalkingMuted ? SidUI.InkSoft : SidUI.Coral;
                    plate.rim.effectColor = player.Voice == SidPlayerIdentity.VoiceBadge.Talking ? SidUI.Sage : plate.rimColor;
                }
                if (player.Voice == SidPlayerIdentity.VoiceBadge.Talking) plate.dot.transform.localScale = Vector3.one * (1f + 0.22f * Mathf.Sin(Time.unscaledTime * 12f));
                RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, null, out var anchor);
                var size = plate.root.sizeDelta; bool placed = false; Rect rect = default;
                for (int row = 0; row < 5 && !placed; row++)
                {
                    var center = anchor + Vector2.up * (size.y * .5f + row * (size.y + 6));
                    rect = new Rect(center - size * .5f, size);
                    rect.x = Mathf.Clamp(rect.x, layer.rect.xMin + 8, layer.rect.xMax - size.x - 8);
                    if (rect.yMax > layer.rect.yMax - 12) continue;
                    placed = true; foreach (var other in occupied) if (other.Overlaps(rect)) { placed = false; break; }
                }
                plate.root.gameObject.SetActive(placed);
                if (!placed) { plate.leader.gameObject.SetActive(false); continue; }
                occupied.Add(rect); plate.root.anchoredPosition = rect.center;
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
        Plate Create(SidPlayerIdentity.Player player)
        {
            var panel = SidUI.Panel(layer, SidUI.Paper, SidUI.Pill, "Player name " + player.Name, true); panel.raycastTarget = false;
            var root = (RectTransform)panel.transform; root.anchorMin = root.anchorMax = root.pivot = Vector2.one * .5f;
            var color = SidMapMarkers.ColorOf(player.Local ? SidMapMarkers.Cat.You : SidMapMarkers.Cat.Player);
            var rim = root.gameObject.AddComponent<Outline>(); rim.effectColor = color; rim.effectDistance = new Vector2(1.5f, -1.5f);
            var leader = SidUI.Panel(leaders, color, SidUI.Pill, "Name leader"); leader.raycastTarget = false;
            var line = (RectTransform)leader.transform; line.anchorMin = line.anchorMax = line.pivot = Vector2.one * .5f; line.SetAsFirstSibling();
            var dot = SidUI.Icon(root, SidUI.Circle, SidUI.Sage, 14); dot.name = "Voice dot";
            ((RectTransform)dot.transform).At(new Vector2(0, 0.5f), new Vector2(12, 0), new Vector2(14, 14));
            dot.gameObject.SetActive(false);
            var label = SidUI.Label(root, player.Name, 21, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter, "Username");
            label.supportRichText = false; label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 15; label.resizeTextMaxSize = label.fontSize;
            label.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(10, 2), new Vector2(-10, -2));
            return new Plate { root = root, leader = line, label = label, dot = dot, rim = rim, rimColor = color };
        }
    }
}
