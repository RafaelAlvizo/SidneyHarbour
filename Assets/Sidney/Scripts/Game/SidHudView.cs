using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The HUD's Town View button (SH-073, Day's design): an 82 px cream tile with the town on it, left of the Phone tile, that
    /// names itself in a bubble while the pointer is on it; while Town view is open it is the white "Back to Me ESC" pill in the corner.
    /// It stays on the uGUI HUD with the side arrows and the minimap (SidHUD.viewButton, "View controls/Button View"), so it is drawn
    /// here with the same sizes, colours and motion the UI Toolkit tiles have (SidPhone.uss, .hudbtn and .altbtn).</summary>
    public sealed class SidHudView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        public const string TownWords = "Town View", BackWords = "Back to Me";
        const float Size = 82, Right = 80, Bottom = 40, Gap = 24, TipGap = 13;

        static readonly Color Lip = SidUI.Hex("#ABB4C0"), Cream = SidUI.Hex("#F9DEB9"), Navy = SidUI.Hex("#2D4361"), Bubble = SidUI.Hex("#E8F1FC");

        static Sprite round;
        /// <summary>Resources/UI/Phone/ui-round.png as a nine-slice (a 20 px corner at multiplier 3).</summary>
        static Sprite Rounded
        {
            get
            {
                if (round) return round;
                var t = Resources.Load<Texture2D>("UI/Phone/ui-round");
                if (!t) return SidUI.Round;
                round = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, Vector4.one * (t.width * 0.44f));
                round.hideFlags = HideFlags.HideAndDontSave;
                return round;
            }
        }
        /// <summary>A flat rounded box in the design's style.</summary>
        public static Image Box(Transform parent, string name, Color color, float radius)
        {
            var img = SidUI.New(name, parent).gameObject.AddComponent<Image>();
            img.sprite = Rounded; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 60f / Mathf.Max(1, radius);
            img.color = color; img.raycastTarget = false;
            return img;
        }
        /// <summary>A navy keycap ("M", "ESC") as on the design's buttons: 40 tall, radius 12, white bold 20.</summary>
        public static RectTransform Keycap(Transform parent, string key)
        {
            var cap = Box(parent, "Key " + key, Navy, 12);
            var t = SidUI.Label(cap.transform, key, 20, SidDesign.SecondaryBold, Color.white, TextAnchor.MiddleCenter);
            t.rectTransform.Fill(); t.horizontalOverflow = HorizontalWrapMode.Overflow;
            cap.rectTransform.sizeDelta = new Vector2(Mathf.Max(40, Mathf.Ceil(t.preferredWidth) + 16), 40);
            return cap.rectTransform;
        }

        RectTransform rt, tile, face, picture, tip, pill, pillFace, pillKey; Text tipText, pillText; Image pillLip;
        CanvasGroup group, tipGroup; Button button;
        bool back, over, down, wanted; float shownK, faceY, faceV, tipK, tipV, pillY, pillV;

        public static Button Create(RectTransform parent, Action onClick)
        {
            var root = SidUI.New("Button View", parent);
            var v = root.gameObject.AddComponent<SidHudView>();
            v.rt = root;
            root.At(new Vector2(1, 0), Vector2.zero, Vector2.one * Size);
            v.group = root.gameObject.AddComponent<CanvasGroup>();

            v.tile = SidUI.New("Tile", root).Fill();
            var lip = Box(v.tile, "Lip", Lip, 20); lip.rectTransform.Place(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -4));
            var rim = Box(v.tile, "Rim", Color.white, 20); v.face = rim.rectTransform.At(new Vector2(0, 1), Vector2.zero, new Vector2(Size, 78));
            var fill = Box(rim.transform, "Face", Cream, 16); fill.raycastTarget = true;
            fill.rectTransform.Fill(4);
            var pic = SidUI.New("Town", fill.transform).gameObject.AddComponent<RawImage>();
            pic.texture = Resources.Load<Texture2D>("UI/Phone/img-town"); pic.raycastTarget = false;
            v.picture = pic.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, 1.5f), new Vector2(54, 40));

            // the name bubble over the tile (13 px clear of it, its point 16 x 9)
            v.tip = SidUI.New("Name", root); v.tipGroup = v.tip.gameObject.AddComponent<CanvasGroup>(); v.tipGroup.blocksRaycasts = false; v.tipGroup.alpha = 0;
            var point = SidUI.New("Point", v.tip).gameObject.AddComponent<Image>(); point.color = Bubble; point.raycastTarget = false;
            point.rectTransform.At(new Vector2(0.5f, 0), new Vector2(0, 0), new Vector2(12, 12)); point.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            point.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            Box(v.tip, "Bubble", Bubble, 8).rectTransform.Fill();
            v.tipText = SidUI.Label(v.tip, TownWords, 24, SidDesign.PrimaryMedium, Navy, TextAnchor.MiddleCenter);
            v.tipText.rectTransform.Fill(); v.tipText.horizontalOverflow = HorizontalWrapMode.Overflow;
            v.tip.At(new Vector2(0.5f, 0), new Vector2(0, Size + TipGap), new Vector2(Mathf.Ceil(v.tipText.preferredWidth) + 34, 40));
            v.tip.pivot = new Vector2(0.5f, 0);

            // Town view's way back: the design's white button with its key
            v.pill = SidUI.New("Back", root).Fill();
            v.pillLip = Box(v.pill, "Pill lip", Navy, 20); v.pillLip.rectTransform.Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 56));
            var pf = Box(v.pill, "Pill face", Color.white, 20); pf.raycastTarget = true;
            // (placed by its bottom edge, as Apply moves it: from its middle it would hang half its height below its edge)
            v.pillFace = pf.rectTransform; v.pillFace.pivot = new Vector2(0.5f, 0); v.pillFace.Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 56));
            v.pillText = SidUI.Label(pf.transform, BackWords, 24, SidDesign.PrimaryMedium, Navy, TextAnchor.MiddleLeft);
            v.pillText.horizontalOverflow = HorizontalWrapMode.Overflow;
            v.pillText.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(12, 0), Vector2.zero);
            v.pillKey = Keycap(pf.transform, "ESC");
            v.pillKey.anchorMin = v.pillKey.anchorMax = v.pillKey.pivot = new Vector2(1, 0.5f); v.pillKey.anchoredPosition = new Vector2(-8, 0);

            v.button = root.gameObject.AddComponent<Button>();
            v.button.targetGraphic = fill; v.button.transition = Selectable.Transition.None;
            v.button.navigation = new Navigation { mode = Navigation.Mode.None };
            v.button.onClick.AddListener(() => { SidAudio.Play("ui_open", .32f, true); onClick(); });
            v.SetBack(false);
            root.gameObject.SetActive(false);
            return v.button;
        }

        /// <summary>The tile, or (in Town view) the way back.</summary>
        public void SetBack(bool on)
        {
            back = on;
            tipText.text = on ? BackWords : TownWords; pillText.text = tipText.text;
            tile.gameObject.SetActive(!on); tip.gameObject.SetActive(!on); pill.gameObject.SetActive(on);
            rt.sizeDelta = on ? new Vector2(12 + Mathf.Ceil(pillText.preferredWidth) + 12 + pillKey.sizeDelta.x + 8, 60) : Vector2.one * Size;
            over = down = false; tipK = 0; faceY = 0; pillY = 0;
            shownK = 0;                       // (each comes in from the corner)
            Apply();
        }

        /// <summary>Show it, or send it to its corner; <paramref name="snap"/> takes it at once.  False once it is away.</summary>
        public bool Show(bool on, bool snap)
        {
            wanted = on;
            if (!on) { over = down = false; }
            bool reduce = SidSave.Settings != null && SidSave.Settings.reduceMotion;
            if (on && !gameObject.activeSelf) { shownK = 0; gameObject.SetActive(true); }
            if (reduce || (snap && !on)) shownK = on ? 1 : 0;
            button.interactable = on;
            bool alive = on || shownK > 0.001f;
            if (gameObject.activeSelf != alive) gameObject.SetActive(alive);
            return alive;
        }

        public void OnPointerEnter(PointerEventData e) { over = true; SidAudio.Hover(); }
        public void OnPointerExit(PointerEventData e) { over = false; down = false; }
        public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) down = true; }
        public void OnPointerUp(PointerEventData e) { down = false; }
        void OnDisable() { over = down = false; }

        static void Spring(ref float value, ref float velocity, float target, float dt)
        {
            // the design's "pop" spring: 520 / 24 / 0.9
            const int steps = 6; float h = dt / steps;
            for (int i = 0; i < steps; i++) { velocity += (-520 * (value - target) - 24 * velocity) / 0.9f * h; value += velocity * h; }
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 20);
            if (SidSave.Settings != null && SidSave.Settings.reduceMotion)
            {
                faceY = down ? -3 : over ? 2 : 0; pillY = down ? 2 : over ? 4 : 0; tipK = over ? 1 : 0;
            }
            else
            {
                Spring(ref faceY, ref faceV, down ? -3 : over ? 2 : 0, dt);
                Spring(ref pillY, ref pillV, down ? 2 : over ? 4 : 0, dt);
                if (over) Spring(ref tipK, ref tipV, 1, dt); else { tipV = 0; tipK = Mathf.Max(0, tipK - dt / 0.12f); }
                if (wanted) shownK = Mathf.Min(1, shownK + (1 - shownK) * (1 - Mathf.Exp(-14 * dt)) + 0.002f);
                else shownK = Mathf.Max(0, shownK - dt / 0.18f);
            }
            Apply();
        }

        void Apply()
        {
            float away = wanted ? 1 - shownK : 1 - shownK * shownK;
            var at = back ? new Vector2(-Right, Bottom) : new Vector2(-(Right + Size + Gap), Bottom);
            rt.anchoredPosition = at + new Vector2(48, -16) * away;
            rt.localScale = Vector3.one * (1 - 0.06f * away);
            group.alpha = 1 - away;
            face.anchoredPosition = new Vector2(0, faceY);
            picture.localScale = Vector3.one * (1 + 0.16f * tipK);      // (the town grows under the pointer)
            pillFace.anchoredPosition = new Vector2(0, pillY);
            pillLip.color = new Color(Navy.r, Navy.g, Navy.b, over || down ? 1 : 0);
            float k = Mathf.Clamp01(tipK);
            tipGroup.alpha = Mathf.Clamp01(k * 1.6f);
            tip.anchoredPosition = new Vector2(0, Size + TipGap - 10 * (1 - tipK));
            tip.localScale = Vector3.one * (0.8f + 0.2f * tipK);
        }
    }
}
