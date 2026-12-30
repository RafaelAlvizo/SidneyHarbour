using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Summer, the Sidney BC News reporter: the guide of Play Tutorial (SidSlideTour) and the face of the TV news.  Her
    /// pictures (Resources/Harbour/summer_*.png, made by Tools/art_scripts/art/make_summer_portraits.py) and the one-line tips
    /// she gives at home.  Never mirror her pictures: the name on her jacket would read backwards.</summary>
    internal static class SidSummer
    {
        internal enum Pose { Wave, Present, Point, Thumbs, Notepad, Clap, Mic }
        internal const string Name = "Summer";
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

        static float lastTip = -999;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            lastTip = -999; faceSprite = null; face = null;
            for (int i = 0; i < poses.Length; i++) poses[i] = null;
        }

        static readonly Color Ink = SidUI.Hex("#2E4563");

        // ---------------------------------------------------------------- tips at home
        /// <summary>One line from Summer the first time the player meets a feature of their home (once a save, and
        /// never during the tutorial): a small card at the top of the screen that leaves by itself.</summary>
        internal static bool Tip(string id, string line)
        {
            var s = SidSave.State;
            if (s == null || SidAccount.Automated || SidSlideTour.Busy || !SidUI.RootRT || s.Flag("summer_tip_" + id)) return false;
            s.SetFlag("summer_tip_" + id);
            var card = Chip(SidUI.RootRT, out var text, out _);
            text.text = line;
            FitChip(card, text, 1000);
            card.anchoredPosition = new Vector2(0, -108);          // under the game's own messages
            card.gameObject.AddComponent<SidSummerBob>().life = Mathf.Clamp(3.5f + line.Length * .05f, 5, 9);
            SidAudio.Play("chime_soft", .35f, true);
            return true;
        }

        /// <summary>Coming into your own home: one tip a visit (the chore board, the bed, then
        /// the garden behind a bigger house).</summary>
        internal static void HomeTips(SidHomeContext home)
        {
            var mine = SidHousing.I ? SidHousing.I.Mine : null;
            if (home == null || mine?.ctx != home || SidSave.State == null) return;
            if (Time.unscaledTime - lastTip < 60) return;
            lastTip = Time.unscaledTime;
            if (Tip("chores", "The cork board on the wall is your chore board. A few small jobs show up on it each day.")) return;
            if (Tip("bed", "You can use your bed to rest when you’re ready to turn in.")) return;
            if (mine.backDoor) Tip("garden", "Head out the back door to find your garden. Place a planter there when you’re ready to grow something.");
        }

        /// <summary>The small card with her face, for her tips.</summary>
        static RectTransform Chip(Transform parent, out Text text, out Image paper)
        {
            var card = SidUI.Panel(parent, SidDesign.Strokes, SidUI.Pill, "Summer’s note", true);
            var rt = card.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, 1);
            paper = SidUI.Panel(rt, SidDesign.Background1, SidUI.Pill, "Paper");
            paper.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(2, 5), new Vector2(-2, -2));
            var ring = SidUI.Panel(rt, SidDesign.Tertiary, SidUI.Circle, "Summer");
            ring.raycastTarget = false;
            ring.rectTransform.At(new Vector2(0, .5f), new Vector2(10, 1), new Vector2(64, 64));
            ring.rectTransform.pivot = new Vector2(0, .5f);
            var mask = SidUI.Panel(ring.transform, Color.white, SidUI.Circle, "Face");
            mask.rectTransform.Fill(3); mask.raycastTarget = false;
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var head = SidUI.Icon(mask.transform, FaceSprite, Color.white, 58);
            head.rectTransform.Fill(); head.preserveAspect = false; head.raycastTarget = false;
            text = SidUI.Label(rt, "", 26, SidDesign.SecondaryBold, Ink, TextAnchor.MiddleLeft);
            text.raycastTarget = false; text.lineSpacing = 1.05f;
            text.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(ChipLeft, 5), new Vector2(-ChipRight, -2));
            return rt;
        }

        /// <summary>The card's words start after her face and stop before its round end.</summary>
        const float ChipLeft = 88, ChipRight = 32;

        /// <summary>One line when it fits in <paramref name="max"/>, two lines otherwise.</summary>
        static void FitChip(RectTransform chip, Text text, float max)
        {
            float one = text.preferredWidth + ChipLeft + ChipRight + 4;
            if (one <= max) { chip.sizeDelta = new Vector2(Mathf.Max(300, one), 80); return; }
            chip.sizeDelta = new Vector2(max, Mathf.Min(150, SidUI.TextHeight(text, max - ChipLeft - ChipRight) + 36));
        }
    }

    /// <summary>A timed card: it fades in, stays for its life and fades away.</summary>
    internal sealed class SidSummerBob : MonoBehaviour
    {
        internal float life = -1;
        CanvasGroup group; float age;

        void Update()
        {
            age += Time.unscaledDeltaTime;
            if (life < 0) return;
            if (!group) group = gameObject.GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = Mathf.Clamp01(Mathf.Min(age / .2f, (life - age) / .35f));
            if (age >= life) Destroy(gameObject);
        }
    }
}
