using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UIElements;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;

namespace SidneyHarbor.Game
{
    /// <summary>Summer, the Sidney BC News reporter who shows new players round (SidTutorial).  Her pictures
    /// (Resources/Harbour/summer_*.png, made by Tools/art_scripts/art/make_summer_portraits.py), her two greetings
    /// before the town appears (the free-home window and the character screen), the one-line tips she gives at home later,
    /// and the confetti for a finished step.  Never mirror her pictures: the name on her jacket would read backwards.</summary>
    internal static class SidSummer
    {
        internal enum Pose { Wave, Present, Point, Thumbs, Notepad, Clap, Mic }
        internal const string Name = "Summer", Outlet = "Sidney BC News";
        static readonly string[] files = { "wave", "present", "point", "thumbs", "notepad", "clap", "mic" };
        static readonly Texture2D[] poses = new Texture2D[7];
        static Texture2D face; static Sprite faceSprite;

        internal static Texture2D Picture(Pose p) => poses[(int)p] ? poses[(int)p] : poses[(int)p] = Resources.Load<Texture2D>("Harbour/summer_" + files[(int)p]);
        internal static Texture2D Face => face ? face : face = Resources.Load<Texture2D>("Harbour/summer_face");
        internal static Sprite FaceSprite
        {
            get
            {
                if (faceSprite || !Face) return faceSprite;
                return faceSprite = Sprite.Create(Face, new Rect(0, 0, Face.width, Face.height), new Vector2(.5f, .5f), 100);
            }
        }

        /// <summary>Summer met the player before the town appeared (this run of the game): the tour starts at the front door.</summary>
        internal static bool Introduced;
        /// <summary>The tour follows this arrival, so Summer says hello on the screens that come before it.</summary>
        internal static bool Expected => ForceGreeting || SidTutorial.FromTitle || (SidSave.State != null && !SidAccount.Automated && !SidSave.State.Flag(SidTutorial.DoneFlag));
        /// <summary>Checks: greet whatever the save says.</summary>
        internal static bool ForceGreeting;
        static float lastTip = -999;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Introduced = false; ForceGreeting = false; lastTip = -999; faceSprite = null; face = null; for (int i = 0; i < poses.Length; i++) poses[i] = null; }

        internal const string HomeChoiceLine = "Welcome to Sidney Harbour! We’re so glad you’re here! I’m Summer, and I’ll be your tour guide. First, pick the cottage and the address you’d like to call home.";
        internal const string CreationFirstLine = "Welcome to Sidney Harbour! We’re so glad you’re here! I’m Summer, and I’ll be your tour guide. Let’s start with your look. Pick the character and features you like, then press Done when you’re ready.";
        internal const string CreationAgainLine = "Welcome to Sidney Harbour! I’m Summer, and I’ll be your tour guide. Let’s start with your look. Keep it just as it is or try something new, then press Done when you’re ready.";
        internal const string CreationNextLine = "Lovely choice! Now let’s get your look just right. Pick the character and features you like, then press Done when you’re ready.";

        static readonly Color Ink = SidUI.Hex("#2E4563");

        // ---------------------------------------------------------------- the free-home window (uGUI)
        /// <summary>Summer beside the "Choose your free home" window.  She belongs to the window and goes with it.</summary>
        internal static void GreetHomeChoice(GameObject window)
        {
            if (!window || !Expected || !Picture(Pose.Wave)) return;
            Introduced = true;
            var root = SidUI.New("Summer says hello", window.transform);
            root.Fill();
            var holder = SidUI.New("Summer", root).At(Vector2.zero, new Vector2(18, 0), new Vector2(470, 760));
            holder.pivot = Vector2.zero;
            // The window is 920 wide in the middle: she stands in what is left of the screen beside it.
            float room = (((RectTransform)window.transform).rect.width - 920) * .5f - 28;
            holder.localScale = Vector3.one * Mathf.Clamp(room / 470f, .55f, 1f);
            var picture = SidUI.New("Portrait", holder).gameObject.AddComponent<RawImage>();
            picture.texture = Picture(Pose.Wave); picture.raycastTarget = false;
            picture.rectTransform.At(Vector2.zero, new Vector2(20, -150), new Vector2(360, 540));
            var bubble = Bubble(holder, HomeChoiceLine, 440);
            bubble.anchorMin = bubble.anchorMax = Vector2.zero; bubble.pivot = Vector2.zero;
            bubble.anchoredPosition = new Vector2(14, 404);
            holder.gameObject.AddComponent<SidSummerBob>().picture = picture.rectTransform;
        }

        /// <summary>A cream speech bubble with her name over a few lines of text, as tall as the text needs.</summary>
        internal static RectTransform Bubble(Transform parent, string line, float width)
        {
            var bubble = SidDesign.Panel(parent, "Summer’s words");
            var name = SidDesign.Label(bubble, Name, SidDesign.Type.H3, SidDesign.Primary);
            name.fontSize = 28;
            name.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(26, -52), new Vector2(-20, -12));
            var outlet = SidDesign.Label(bubble, Outlet, SidDesign.Type.BodyBold, SidDesign.FontSoft, TextAnchor.MiddleRight);
            outlet.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(26, -50), new Vector2(-24, -14));
            var words = SidUI.Label(bubble, line, 22, SidDesign.SecondarySemiBold, Ink, TextAnchor.UpperLeft);
            words.lineSpacing = 1.12f;
            float height = SidUI.TextHeight(words, width - 52) + 8;
            words.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(26, 18), new Vector2(-26, -58));
            bubble.sizeDelta = new Vector2(width, height + 58 + 22);
            var tail = SidUI.Icon(bubble, SidDesign.BubbleTail, SidDesign.Strokes, 30);
            tail.raycastTarget = false; tail.preserveAspect = false;
            tail.rectTransform.At(Vector2.zero, new Vector2(96, -17), new Vector2(32, 19));      // (the sprite points down, at her)
            return bubble;
        }

        // ---------------------------------------------------------------- the character screen (UI Toolkit)
        /// <summary>Summer on the Create Your Avatar screen: she stands in the corner of the dressing room, left of the
        /// character, with her welcome over her head.  Got it puts the words away; she stays.</summary>
        internal static void GreetCreation(VisualElement root)
        {
            if (root == null || !Expected || !Picture(Pose.Wave) || root.Q("summer-guide") != null) return;
            bool met = Introduced;
            // (a player who already has a character is taking the tour again: their look is theirs to keep)
            bool again = SidSave.State != null && SidAppearance.Created(SidSave.State.look);
            string line = met ? CreationNextLine : again ? CreationAgainLine : CreationFirstLine;
            Introduced = true;
            var guide = new VisualElement { name = "summer-guide", pickingMode = PickingMode.Ignore };
            guide.style.position = Position.Absolute; guide.style.left = 0; guide.style.bottom = 0; guide.style.width = 430; guide.style.top = 0;

            var picture = new VisualElement { name = "summer-picture", pickingMode = PickingMode.Ignore };
            picture.style.position = Position.Absolute; picture.style.left = 6; picture.style.bottom = -6;
            picture.style.width = 292; picture.style.height = 438;
            picture.style.backgroundImage = new StyleBackground(Picture(met ? Pose.Present : Pose.Wave));
            guide.Add(picture);

            var lip = new VisualElement { name = "summer-bubble" };
            lip.style.position = Position.Absolute; lip.style.left = 24; lip.style.bottom = 452; lip.style.width = 372;
            Round(lip, 24); lip.style.backgroundColor = SidDesign.Strokes;
            lip.style.paddingBottom = 7; lip.style.paddingLeft = 2; lip.style.paddingRight = 2; lip.style.paddingTop = 2;
            var paper = new VisualElement();
            Round(paper, 22); paper.style.backgroundColor = SidDesign.Background1;
            paper.style.paddingLeft = 22; paper.style.paddingRight = 22; paper.style.paddingTop = 14; paper.style.paddingBottom = 16;
            lip.Add(paper);

            var name = new Label(Name) { pickingMode = PickingMode.Ignore };
            name.style.unityFontDefinition = FontDefinition.FromFont(SidDesign.PrimarySemiBold);
            name.style.fontSize = 28; name.style.color = SidDesign.Primary; name.style.marginBottom = 4; Bare(name);
            paper.Add(name);
            var words = new Label(line) { name = "summer-words", pickingMode = PickingMode.Ignore };
            words.style.unityFontDefinition = FontDefinition.FromFont(SidDesign.SecondarySemiBold);
            words.style.fontSize = 20; words.style.color = Ink; words.style.whiteSpace = WhiteSpace.Normal; Bare(words);
            paper.Add(words);

            var ok = new UnityEngine.UIElements.Button { text = "Got it!", name = "summer-ok", focusable = false };
            ok.style.unityFontDefinition = FontDefinition.FromFont(SidDesign.SecondaryBold);
            ok.style.fontSize = 18; ok.style.color = Color.white; ok.style.backgroundColor = SidDesign.Primary;
            ok.style.alignSelf = Align.FlexEnd; ok.style.marginTop = 12; ok.style.marginBottom = 0; ok.style.marginLeft = 0; ok.style.marginRight = 0;
            ok.style.paddingLeft = 22; ok.style.paddingRight = 22; ok.style.paddingTop = 8; ok.style.paddingBottom = 8;
            ok.style.borderBottomWidth = 4; ok.style.borderTopWidth = 2; ok.style.borderLeftWidth = 2; ok.style.borderRightWidth = 2;
            ok.style.borderBottomColor = ok.style.borderTopColor = ok.style.borderLeftColor = ok.style.borderRightColor = SidDesign.Strokes;
            Round(ok, 14);
            ok.clicked += () => { SidAudio.Click(); lip.style.display = DisplayStyle.None; };
            paper.Add(ok);
            guide.Add(lip);
            root.Add(guide);
        }

        static void Round(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;
        }
        static void Bare(VisualElement e)
        {
            e.style.marginLeft = e.style.marginRight = e.style.marginTop = 0;
            e.style.paddingLeft = e.style.paddingRight = e.style.paddingTop = e.style.paddingBottom = 0;
        }

        // ---------------------------------------------------------------- tips after the tour
        /// <summary>One line from Summer the first time the player meets a feature of their home (once a save, and
        /// never during the tour): a small card at the top of the screen that leaves by itself.</summary>
        internal static bool Tip(string id, string line)
        {
            var s = SidSave.State;
            if (s == null || SidAccount.Automated || SidTutorial.Busy || !SidUI.RootRT || s.Flag("summer_tip_" + id)) return false;
            s.SetFlag("summer_tip_" + id);
            var card = Chip(SidUI.RootRT, out var text, out _);
            text.text = line;
            FitChip(card, text, 860);
            card.anchoredPosition = new Vector2(0, -108);          // under the game's own messages
            card.gameObject.AddComponent<SidSummerBob>().life = Mathf.Clamp(3.5f + line.Length * .05f, 5, 9);
            SidAudio.Play("chime_soft", .35f, true);
            return true;
        }

        /// <summary>Coming into your own home once the tour is behind you: one tip a visit (the bed, then the garden
        /// behind a bigger house).</summary>
        internal static void HomeTips(SidHomeContext home)
        {
            var mine = SidHousing.I ? SidHousing.I.Mine : null;
            if (home == null || mine?.ctx != home || SidSave.State == null || !SidSave.State.Flag(SidTutorial.DoneFlag)) return;
            if (Time.unscaledTime - lastTip < 60) return;
            lastTip = Time.unscaledTime;
            if (Tip("bed", "You can use your bed to rest when you’re ready to turn in.")) return;
            if (mine.backDoor) Tip("garden", "Head out the back door to find your garden. Place a planter there when you’re ready to grow something.");
        }

        /// <summary>The small card with her face: used for the tour's current task and for her tips.</summary>
        internal static RectTransform Chip(Transform parent, out Text text, out Image paper)
        {
            var card = SidUI.Panel(parent, SidDesign.Strokes, SidUI.Pill, "Summer’s note", true);
            var rt = card.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, 1);
            paper = SidUI.Panel(rt, SidDesign.Background1, SidUI.Pill, "Paper");
            paper.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(2, 5), new Vector2(-2, -2));
            var ring = SidUI.Panel(rt, SidDesign.Tertiary, SidUI.Circle, "Summer");
            ring.raycastTarget = false;
            ring.rectTransform.At(new Vector2(0, .5f), new Vector2(8, 1), new Vector2(52, 52));
            ring.rectTransform.pivot = new Vector2(0, .5f);
            var mask = SidUI.Panel(ring.transform, Color.white, SidUI.Circle, "Face");
            mask.rectTransform.Fill(3); mask.raycastTarget = false;
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var head = SidUI.Icon(mask.transform, FaceSprite, Color.white, 46);
            head.rectTransform.Fill(); head.preserveAspect = false; head.raycastTarget = false;
            text = SidUI.Label(rt, "", 20, SidDesign.SecondaryBold, Ink, TextAnchor.MiddleLeft);
            text.raycastTarget = false; text.lineSpacing = 1.05f;
            text.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(72, 5), new Vector2(-26, -2));
            return rt;
        }

        /// <summary>One line when it fits in <paramref name="max"/>, two lines otherwise.</summary>
        internal static void FitChip(RectTransform chip, Text text, float max)
        {
            float one = text.preferredWidth + 72 + 30;
            if (one <= max) { chip.sizeDelta = new Vector2(Mathf.Max(260, one), 66); return; }
            chip.sizeDelta = new Vector2(max, Mathf.Min(120, SidUI.TextHeight(text, max - 98) + 30));
        }

        // ---------------------------------------------------------------- confetti
        static readonly Color[] paperColours = { SidUI.Hex("#2A75D4"), SidUI.Hex("#4DBC9D"), SidUI.Hex("#EFAC4F"), SidUI.Hex("#F26D6D"), SidUI.Hex("#FFD868"), SidUI.Hex("#9B7BE0") };

        /// <summary>A burst of paper from a spot on the screen (canvas space of the uGUI root).  Skipped with Reduce motion.</summary>
        internal static void Confetti(Vector2 from, int pieces = 22)
        {
            if (!SidUI.RootRT || (SidSave.Settings != null && SidSave.Settings.reduceMotion)) return;
            var layer = SidUI.New("Confetti", SidUI.RootRT); layer.Fill();
            var burst = layer.gameObject.AddComponent<SidSummerBob>();
            burst.life = 1.7f; burst.confetti = true;
            for (int i = 0; i < pieces; i++)
            {
                var bit = SidUI.Panel(layer, paperColours[i % paperColours.Length], i % 3 == 0 ? SidUI.Circle : null, "Paper");
                bit.raycastTarget = false;
                bit.rectTransform.At(Vector2.one * .5f, from, i % 3 == 0 ? new Vector2(11, 11) : new Vector2(9, 16));
                float angle = Random.Range(25f, 155f) * Mathf.Deg2Rad;
                burst.Add(bit.rectTransform, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(420f, 900f), Random.Range(-540f, 540f));
            }
        }
    }

    /// <summary>The small motion of Summer's pictures and cards: a slow breath for a portrait, a timed card that fades
    /// away, the fall of confetti.</summary>
    internal sealed class SidSummerBob : MonoBehaviour
    {
        internal RectTransform picture;
        internal float life = -1;
        internal bool confetti;
        readonly System.Collections.Generic.List<(RectTransform rt, Vector2 v, float spin)> bits = new System.Collections.Generic.List<(RectTransform, Vector2, float)>();
        CanvasGroup group; float age; Vector2 rest; bool hasRest;

        internal void Add(RectTransform rt, Vector2 velocity, float spin) => bits.Add((rt, velocity, spin));

        void Update()
        {
            float dt = Time.unscaledDeltaTime; age += dt;
            bool calm = SidSave.Settings != null && SidSave.Settings.reduceMotion;
            if (picture)
            {
                if (!hasRest) { rest = picture.anchoredPosition; hasRest = true; }
                picture.anchoredPosition = rest + Vector2.up * (calm ? 0 : 4 * Mathf.Sin(age * 2.2f));
            }
            if (confetti)
                for (int i = 0; i < bits.Count; i++)
                {
                    var (rt, v, spin) = bits[i];
                    if (!rt) continue;
                    v += Vector2.down * 1500 * dt; v.x *= 1 - .9f * dt;
                    rt.anchoredPosition += v * dt;
                    rt.Rotate(0, 0, spin * dt);
                    bits[i] = (rt, v, spin);
                }
            if (life < 0) return;
            if (!group) group = gameObject.GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            float fade = confetti ? .5f : .35f;
            group.alpha = Mathf.Clamp01(Mathf.Min(confetti ? 1 : age / .2f, (life - age) / fade));
            if (age >= life) Destroy(gameObject);
        }
    }
}
