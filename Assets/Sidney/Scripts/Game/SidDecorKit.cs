using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>What the decorating screen is built from (SH-099): the interface guide's colours, its pixel icons, cream panels
    /// with a navy edge, the yellow patterned drawer of the phone's inventory, and small bits of behaviour (a tile that swells
    /// under the cursor, a colour slider, sparkles).  Buttons are the guide's own (SidDesign.Button).</summary>
    static class SidDecorKit
    {
        // the guide's mapped colours
        public static readonly Color Page = H("#FEF7EE"), PageAlt = H("#F9DEB9"), White = Color.white, Hover = H("#D1E2F7"), Action = H("#186DD9"), ActionHover = H("#468AE1"),
            Cream2 = H("#FCEEDC"), Disabled = H("#E8F1FC"), Error = H("#FEEDEC"), ErrorText = H("#C23834"), Border = H("#2D4361"), BorderLight = H("#D5D9DF"), Heading = H("#1B283A"), Body = H("#2D4361"),
            Caption = H("#576981"), Yellow = H("#F5CD96"), YellowDeep = H("#EFAC4F"), Green = H("#4DBC9D"), Faint = H("#818EA0");
        static Color H(string h) => SidUI.Hex(h);

        // ------------------------------------------------------------ pictures
        static readonly Dictionary<string, Sprite> art = new Dictionary<string, Sprite>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => art.Clear();
        /// <summary>One of the phone's pictures (Resources/UI/Phone).</summary>
        public static Sprite Art(string name)
        {
            if (art.TryGetValue(name, out var s) && s) return s;
            var t = Resources.Load<Texture2D>("UI/Phone/" + name);
            return art[name] = t ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect) : SidUI.Circle;
        }
        // the icons the phone doesn't have, on the same 12 x 12 grid
        static readonly Dictionary<string, string> drawn = new Dictionary<string, string>
        {
            ["undo"] = "............|...#........|..##........|.########...|..##....##..|...#.....##.|.........##.|.........##.|........##..|...#####....|............|............",
            ["turn"] = "....####..#.|..##....###.|.#......###.|.#.....####.|#...........|#...........|#..........#|#..........#|.#........#.|.##......##.|..##....##..|....####....",
            ["move"] = ".....##.....|....####....|.....##.....|.....##.....|.#...##...#.|############|############|.#...##...#.|.....##.....|.....##.....|....####....|.....##.....",
            ["paint"] = ".#########..|.##########.|.##########.|.#########.#|...........#|......######|......#.....|.....###....|.....###....|.....###....|.....###....|.....###....",
            ["zoomin"] = "...#####....|..#.....#...|.#...#...#..|.#...#...#..|.#.#####.#..|.#...#...#..|.#...#...#..|..#.....##..|...#####.##.|..........##|...........#|............",
            ["zoomout"] = "...#####....|..#.....#...|.#.......#..|.#.......#..|.#.#####.#..|.#.......#..|.#.......#..|..#.....##..|...#####.##.|..........##|...........#|............",
            ["above"] = "############|############|##...##...##|##...##...##|##...##...##|##........##|##........##|######..####|##........##|##...##...##|############|############",
            ["roofshape"] = "............|............|.....##.....|....####....|...######...|..########..|.##########.|############|############|############|############|############",
            ["bag"] = "....####....|...#....#...|...#....#...|.##########.|.##########.|.###.##.###.|.###.##.###.|.####..####.|.##########.|.##########.|.##########.|............",
            ["star"] = ".....##.....|.....##.....|....####....|....####....|############|.##########.|..########..|...######...|..########..|..###..###..|.###....###.|.#........#.",
            ["more"] = "............|...######...|..#......#..|.#...##...#.|.#...##...#.|.#.######.#.|.#.######.#.|.#...##...#.|.#...##...#.|..#......#..|...######...|............",
        };
        /// <summary>A white pixel icon, drawn once.</summary>
        public static Sprite Px(string name)
        {
            if (!drawn.TryGetValue(name, out var rows)) return Art("icon-" + name);
            if (art.TryGetValue("px-" + name, out var s) && s) return s;
            var r = rows.Split('|'); const int k = 8; var t = new Texture2D(12 * k, 12 * k, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[144 * k * k];
            for (int y = 0; y < 12 * k; y++) for (int x = 0; x < 12 * k; x++) px[y * 12 * k + x] = new Color32(255, 255, 255, r[11 - y / k][x / k] == '#' ? (byte)255 : (byte)0);
            t.SetPixels32(px); t.Apply();
            return art["px-" + name] = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
        }

        /// <summary>A pill whose ends stay round however thin it is (a sliced picture smaller than its corners is squeezed).</summary>
        public static Image Round(Image i, float height) { if (i && i.sprite) i.pixelsPerUnitMultiplier = Mathf.Max(1, i.sprite.rect.height / height); return i; }

        // ------------------------------------------------------------ parts
        /// <summary>A button of the guide in its mapped colours.</summary>
        public static Button Button(Transform parent, string label, Sprite icon, Action onClick, bool primary, float width, float height = 53, string name = null, bool mirror = false)
        {
            var b = SidDesign.Button(parent, label, onClick, primary ? SidDesign.ButtonKind.Primary : SidDesign.ButtonKind.Secondary, width, icon, mirror, name, height);
            var look = b.GetComponent<SidDesignButton>(); look.fillTint = primary ? Action : Page; look.Refresh(true);
            return b;
        }
        /// <summary>A rounded panel with a 2 px navy edge (its inside is returned; lip = a depth under it).</summary>
        public static RectTransform Panel(Transform parent, string name, Color fill, out RectTransform outer, float lip = 0, bool shadow = false, Color? edge = null)
        {
            var e = SidUI.Panel(parent, edge ?? Border, SidDesign.Rounded, name, shadow);
            var f = SidUI.Panel(e.transform, fill, SidDesign.Rounded, "Inside"); f.raycastTarget = false;
            ((RectTransform)f.transform).Place(Vector2.zero, Vector2.one, new Vector2(2, 2 + lip), new Vector2(-2, -2));
            outer = (RectTransform)e.transform; return (RectTransform)f.transform;
        }
        /// <summary>A label that keeps inside its box.</summary>
        public static Text Text(Transform parent, string text, int size, bool heading, Color c, TextAnchor align = TextAnchor.MiddleLeft, bool wrap = false, string name = "Label")
        {
            var t = SidUI.Label(parent, text, size, heading ? SidDesign.PrimarySemiBold : SidDesign.SecondaryBold, c, align, name);
            t.resizeTextForBestFit = true; t.resizeTextMaxSize = t.fontSize; t.resizeTextMinSize = Mathf.Max(9, Mathf.RoundToInt(size * 0.62f));
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate; t.lineSpacing = 0.95f;
            return t;
        }
        /// <summary>A flat rounded button (a tab, a tile, a swatch): the caller draws its content and its chosen state.</summary>
        public static SidDecorHit Hit(Transform parent, string name, Action onClick, Color fill, out Image face, float swell = 1.05f, Sprite shape = null)
        {
            face = SidUI.Panel(parent, fill, shape ?? SidDesign.Rounded, name);
            var b = face.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.targetGraphic = face; b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => { SidAudio.Click(); onClick?.Invoke(); });
            var h = face.gameObject.AddComponent<SidDecorHit>(); h.button = b; h.swell = swell;
            return h;
        }
        /// <summary>A yes/no question over the decorating screen, in its own look.  It is a window like any other: Esc, the cross
        /// and the No button close it.</summary>
        public static void Ask(string title, string text, Sprite picture, string yes, Action onYes, string no, Color? tint = null)
        {
            var dim = SidUI.Panel(SidUI.RootRT, new Color(0.106f, 0.157f, 0.227f, 0.55f), null, "Question " + title); dim.rectTransform.Fill(); dim.sprite = null;
            var size = new Vector2(760, 330); var f = Panel(dim.transform, "Card", Page, out var card, 5, true); card.At(new Vector2(0.5f, 0.5f), Vector2.zero, size);
            var fit = card.gameObject.AddComponent<SidScreenFit>(); fit.designSize = size; fit.Refresh();
            var frame = Panel(f, "Picture", Yellow, out var box); box.At(new Vector2(0, 1), new Vector2(28, -28), new Vector2(150, 150));
            var pic = SidUI.Icon(frame, picture, tint ?? Color.white, 118); ((RectTransform)pic.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(118, 118));
            var head = Text(f, title, 32, true, Heading, TextAnchor.MiddleLeft, true, "Title"); head.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(204, -76), new Vector2(-92, -26));
            var body = Text(f, text, 20, false, Body, TextAnchor.UpperLeft, true, "Text"); body.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(204, 108), new Vector2(-32, -86));
            var x = Button(f, "", Px("close"), SidWindows.CloseTop, false, 49, 49, "Close"); ((RectTransform)x.transform).At(Vector2.one, new Vector2(-22, -22), new Vector2(49, 49));
            var ok = Button(f, yes, null, () => { SidWindows.CloseTop(); onYes(); }, true, 230, 57); ((RectTransform)ok.transform).At(new Vector2(1, 0), new Vector2(-28, 26), new Vector2(230, 57));
            var not = Button(f, no, null, SidWindows.CloseTop, false, 200, 57); ((RectTransform)not.transform).At(new Vector2(1, 0), new Vector2(-274, 26), new Vector2(200, 57));
            SidWindows.Push(dim.gameObject, null); SidAudio.Play("ui_open", 0.5f, true);
        }
        /// <summary>The yellow patterned ground of the phone's screens, inside a rounded edge.</summary>
        public static RectTransform Drawer(Transform parent, string name)
        {
            var inside = Panel(parent, name, Yellow, out var outer, 0, true);
            inside.GetComponent<Image>().raycastTarget = true; inside.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var p = SidUI.Panel(inside, new Color(1, 1, 1, 0.5f), Art("img-pattern"), "Pattern"); p.type = Image.Type.Tiled; p.pixelsPerUnitMultiplier = 2; p.raycastTarget = false; ((RectTransform)p.transform).Fill();
            return outer;
        }
    }

    /// <summary>A flat button's feel: it swells a little under the cursor and sinks when pressed; tells who asked when the cursor
    /// comes and goes; and a tile can be dragged out of the drawer.</summary>
    public sealed class SidDecorHit : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal Button button; internal float swell = 1.05f;
        internal Action enter, exit;
        /// <summary>Asked while the tile is dragged (the cursor, and how far it came): true = it was taken, the drag is over.</summary>
        internal Func<PointerEventData, bool> pull;
        bool over, down, taken; ScrollRect list;
        public void OnPointerEnter(PointerEventData e) { over = true; if (!button || button.interactable) { SidAudio.Hover(); enter?.Invoke(); } }
        public void OnPointerExit(PointerEventData e) { if (over) exit?.Invoke(); over = down = false; }
        public void OnPointerDown(PointerEventData e) { down = e.button == PointerEventData.InputButton.Left; }
        public void OnPointerUp(PointerEventData e) { down = false; }
        void OnDisable() { if (over) exit?.Invoke(); over = down = taken = false; transform.localScale = Vector3.one; }
        void Update()
        {
            float to = button && !button.interactable ? 1 : down ? 0.96f : over ? swell : 1;
            float s = transform.localScale.x; if (Mathf.Abs(s - to) < 0.001f) { if (s != to) transform.localScale = new Vector3(to, to, 1); return; }
            s = SidSave.Settings.reduceMotion ? to : Mathf.Lerp(s, to, 1 - Mathf.Exp(-18 * Time.unscaledDeltaTime)); transform.localScale = new Vector3(s, s, 1);
        }
        // a drag along the list scrolls it, as if the tile weren't there; a drag out of it takes the piece
        public void OnInitializePotentialDrag(PointerEventData e) { list = GetComponentInParent<ScrollRect>(); taken = false; if (list) list.OnInitializePotentialDrag(e); }
        public void OnBeginDrag(PointerEventData e) { e.eligibleForClick = false; if (list) list.OnBeginDrag(e); }
        public void OnDrag(PointerEventData e)
        {
            if (taken) return;
            if (pull != null && pull(e)) { taken = true; if (list) list.OnEndDrag(e); return; }
            if (list) list.OnDrag(e);
        }
        public void OnEndDrag(PointerEventData e) { if (list && !taken) list.OnEndDrag(e); taken = false; }
    }

    /// <summary>A slider for mixing a colour: press or drag anywhere on it.</summary>
    public sealed class SidDecorSlider : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        internal RectTransform knob; internal Image knobFace; internal Action<float> changed; internal Action done; internal float value;
        internal void Set(float v) { value = Mathf.Clamp01(v); if (knob) { knob.anchorMin = knob.anchorMax = new Vector2(value, 0.5f); knob.anchoredPosition = Vector2.zero; } }
        void At(PointerEventData e)
        {
            var r = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(r, e.position, null, out var p)) return;
            Set((p.x - r.rect.xMin) / Mathf.Max(1, r.rect.width)); changed?.Invoke(value);
        }
        public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) At(e); }
        public void OnDrag(PointerEventData e) => At(e);
        public void OnPointerUp(PointerEventData e) => done?.Invoke();
    }

    /// <summary>The little rewards of decorating: sparkles where a piece lands or paint goes on, "+12 cozy" floating up, and a
    /// shower when the home earns a star.  Drawn on the screen, above the room and under nothing; still when the player asked
    /// for less motion.</summary>
    public sealed class SidDecorFx : MonoBehaviour
    {
        class Bit { public RectTransform r; public Image i; public Vector2 v; public float t, life, spin, size; }
        class Word { public RectTransform r; public Text text; public CanvasGroup g; public float t, life = 1.4f; }
        readonly List<Bit> bits = new List<Bit>(); readonly List<Word> words = new List<Word>();
        static readonly Color[] party = { SidDecorKit.YellowDeep, SidDecorKit.Green, SidDecorKit.ActionHover, SidUI.Hex("#F7908D"), Color.white };
        internal static SidDecorFx On(RectTransform root) { var r = SidUI.New("Effects", root); r.Fill(); return r.gameObject.AddComponent<SidDecorFx>(); }
        Vector2 Local(Vector2 screen) { RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, screen, null, out var p); return p; }

        internal void Burst(Vector2 screen, int n, float speed, bool many = false)
        {
            if (SidSave.Settings.reduceMotion) return;
            var at = Local(screen);
            for (int k = 0; k < n; k++)
            {
                Bit b = null; foreach (var x in bits) if (x.t >= x.life) { b = x; break; }
                if (b == null)
                {
                    if (bits.Count >= 90) return;
                    var i = SidUI.Icon(transform, SidDecorKit.Art("icon-sparkle"), Color.white, 20); b = new Bit { r = (RectTransform)i.transform, i = i }; bits.Add(b);
                    b.r.anchorMin = b.r.anchorMax = b.r.pivot = new Vector2(0.5f, 0.5f);
                }
                float a = (k + UnityEngine.Random.value) / n * Mathf.PI * 2; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                b.v = d * speed * UnityEngine.Random.Range(0.6f, 1.2f) + Vector2.up * speed * 0.5f; b.t = 0; b.life = UnityEngine.Random.Range(0.5f, 0.85f) * (many ? 1.6f : 1);
                b.size = UnityEngine.Random.Range(14, 30); b.spin = UnityEngine.Random.Range(-240, 240); b.i.sprite = many && k % 3 == 0 ? SidDecorKit.Px("star") : SidDecorKit.Art("icon-sparkle"); b.i.color = party[k % party.Length];
                b.r.anchoredPosition = at + d * 12; b.r.sizeDelta = Vector2.one * b.size; b.i.enabled = true;
            }
        }
        internal void Say(Vector2 screen, string text, float life = 1.4f)
        {
            Word w = null; foreach (var x in words) if (x.t > x.life || x.t < 0.3f && x.life == life) { w = x; break; }
            if (w == null)
            {
                var face = SidDecorKit.Panel(transform, "Cozy points", SidDecorKit.Page, out var outer, 0, false); outer.anchorMin = outer.anchorMax = new Vector2(0.5f, 0.5f); outer.sizeDelta = new Vector2(148, 44);
                foreach (var g in outer.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
                var star = SidUI.Icon(face, SidDecorKit.Px("star"), SidDecorKit.YellowDeep, 22); ((RectTransform)star.transform).At(new Vector2(0, 0.5f), new Vector2(12, 0), new Vector2(22, 22));
                var t = SidDecorKit.Text(face, "", 20, true, SidDecorKit.Heading, TextAnchor.MiddleCenter); t.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(36, 0), new Vector2(-8, 0));
                w = new Word { r = outer, text = t, g = outer.gameObject.AddComponent<CanvasGroup>() }; w.g.blocksRaycasts = false; words.Add(w);
            }
            w.t = 0; w.life = life; w.text.text = text; w.r.sizeDelta = new Vector2(Mathf.Max(148, text.Length * 11 + 60), 44); w.r.anchoredPosition = Local(screen); w.r.gameObject.SetActive(true); w.r.SetAsLastSibling();
        }
        void Update()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            foreach (var b in bits)
            {
                if (b.t >= b.life) continue;
                b.t += dt; b.v += Vector2.down * 420 * dt; b.r.anchoredPosition += b.v * dt; b.r.Rotate(0, 0, b.spin * dt);
                float k = 1 - b.t / b.life; b.r.localScale = Vector3.one * Mathf.Min(1, k * 2); var c = b.i.color; c.a = Mathf.Min(1, k * 2.5f); b.i.color = c;
                if (b.t >= b.life) b.i.enabled = false;
            }
            foreach (var w in words)
            {
                if (w.t > w.life) continue;
                w.t += dt; w.r.anchoredPosition += Vector2.up * (SidSave.Settings.reduceMotion ? 0 : 46 * dt * Mathf.Clamp01(1.4f - w.t));
                w.g.alpha = Mathf.Clamp01((w.life - w.t) * 3); if (w.t > w.life) w.r.gameObject.SetActive(false);
            }
        }
        internal void Clear() { foreach (var b in bits) { b.t = b.life = 0; b.i.enabled = false; } foreach (var w in words) { w.t = 9; w.r.gameObject.SetActive(false); } }
    }

    /// <summary>A piece that was just set down lands softly (a small drop and a squash), one that was turned swings round; it is in
    /// its final place all along as far as the game is concerned, only the picture catches up.</summary>
    public sealed class SidDecorBounce : MonoBehaviour
    {
        Vector3 pos, scale, posed; Quaternion rot, from, turned; float t; bool turn;
        internal static void Land(SidFurniture f, bool turning, Quaternion was)
        {
            if (!f || SidSave.Settings.reduceMotion || SidDecor.TestMouse || SidDecor.TestNoAim) return;
            var b = f.GetComponent<SidDecorBounce>(); if (b) b.Settle(); else b = f.gameObject.AddComponent<SidDecorBounce>();
            var tr = f.transform; b.pos = b.posed = tr.position; b.rot = b.turned = tr.rotation; b.scale = tr.localScale; b.from = was; b.turn = turning; b.t = 0; b.enabled = true;
            b.Show();
        }
        void Show()
        {
            float k = Mathf.Clamp01(t / 0.32f), e = 1 - Mathf.Pow(1 - k, 3);
            if (turn) { transform.rotation = turned = Quaternion.Slerp(from, rot, e); float up = Mathf.Sin(k * Mathf.PI) * 0.04f; transform.position = posed = pos + Vector3.up * up; return; }
            float s = Mathf.Sin(k * Mathf.PI * 1.5f) * (1 - k); transform.position = posed = pos + Vector3.up * 0.1f * (1 - e);
            transform.localScale = Vector3.Scale(scale, new Vector3(1 + s * 0.06f, 1 - s * 0.1f, 1 + s * 0.06f));
        }
        void LateUpdate()
        {
            // moved by something else meanwhile (picked up, undone): that is where it is now
            if ((transform.position - posed).sqrMagnitude > 1e-6f || Quaternion.Angle(transform.rotation, turned) > 0.1f) { transform.localScale = scale; Destroy(this); return; }
            t += Time.unscaledDeltaTime; Show(); if (t >= 0.32f) { Settle(); Destroy(this); }
        }
        void OnDestroy() { if (t < 0.32f && (transform.position - posed).sqrMagnitude < 1e-6f) Settle(); }
        internal void Settle() { transform.SetPositionAndRotation(pos, rot); transform.localScale = scale; t = 1; posed = pos; turned = rot; }
    }
}
