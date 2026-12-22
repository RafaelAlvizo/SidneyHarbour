using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Watching the TV at home (SH-068: every home has one).  A full-screen set with four little channels, flicked with
    /// the remote's arrows (or ← →): Sidney BC News with Summer (today's date, the weather, what is on your chore board, a
    /// story from town), Harbour Weather, Cooking with Rosa (what you can make in your own kitchen) and Salish Sea Nature
    /// (where the fish are).  Each channel turns its pages by itself every few seconds; Esc or Turn off closes it.</summary>
    public sealed class SidTv : SidMini
    {
        sealed class Channel { public string name, tag, emoji; public Color tint; public SidSummer.Pose? host; public System.Func<List<string>> pages; }

        static readonly string[] Stories =
        {
            "The Beacon Avenue shops report a busy week: locals are furnishing their new homes.",
            "The Harbour Noticeboard has a few new pins. Stop by the wharf and take a look!",
            "Fishers say the rockfish are biting off the end of the wharf this week.",
            "The Department Store has a shelf of free pieces for new neighbours. Look for the Show free button.",
            "A reminder from the Harbour Office: chores on your board pay coins once a day.",
            "The Mystery Club is looking for sharp-eyed members. Ask at the club board.",
        };

        static int lastChannel;
        int channel, page;
        float pageClock;
        RectTransform screen;
        Text chName, chTag, body, pageDots, clock;
        Image band, glow;
        RawImage host;
        Image hostEmoji;
        List<Channel> channels;
        List<string> pages = new List<string>();

        public static bool IsOpen => Active is SidTv;
        public static SidTv Current => Active as SidTv;

        public static void Open(SidInteractable at = null)
        {
            if (Active || !SidGame.I) return;
            new GameObject("TV").AddComponent<SidTv>().Begin();
        }

        void Begin()
        {
            Frame("Watching TV", "Flick through the channels with ← and →", SidUI.Hex("#5B6B8C"));
            channels = Make();
            // the set: a dark case round the glowing screen, a little remote under it
            var caseImg = SidUI.Panel(stage, SidUI.Hex("#2B2422"), SidUI.RoundLg, "TV case", true);
            var cr = ((RectTransform)caseImg.transform).Place(new Vector2(0.08f, 0.16f), new Vector2(0.92f, 1), Vector2.zero, Vector2.zero);
            var glass = SidUI.Panel(cr, SidUI.Hex("#101216"), SidUI.Round, "Screen");
            screen = ((RectTransform)glass.transform).Fill(26);
            glow = SidUI.Panel(screen, Color.white, SidUI.Round, "Picture"); glow.sprite = null; ((RectTransform)glow.transform).Fill(10);
            band = SidUI.Panel(screen, Color.white, null, "Channel band"); band.sprite = null;
            ((RectTransform)band.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(10, -104), new Vector2(-10, -10));
            chName = SidUI.Label(band.transform, "", 40, SidUI.Title, Color.white, TextAnchor.MiddleLeft, "Channel name");
            chName.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(30, 0), new Vector2(-300, 0));
            chTag = SidUI.Label(band.transform, "", 22, SidUI.Heavy, new Color(1, 1, 1, 0.9f), TextAnchor.MiddleRight, "Channel number");
            chTag.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(300, 0), new Vector2(-30, 0));
            var hostSlot = SidUI.New("Host", screen); hostSlot.Place(new Vector2(0, 0), new Vector2(0.32f, 1), new Vector2(30, 60), new Vector2(0, -120));
            host = SidUI.New("Host picture", hostSlot).gameObject.AddComponent<RawImage>(); host.raycastTarget = false; host.rectTransform.Fill();
            var fit = host.gameObject.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fit.aspectRatio = 0.8f;
            hostEmoji = SidUI.Icon(hostSlot, null, Color.white, 220); ((RectTransform)hostEmoji.transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(220, 220));
            body = SidUI.Label(screen, "", 38, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleLeft, "Story");
            body.rectTransform.Place(new Vector2(0.34f, 0), new Vector2(1, 1), new Vector2(0, 80), new Vector2(-50, -130));
            body.horizontalOverflow = HorizontalWrapMode.Wrap; body.resizeTextForBestFit = true; body.resizeTextMinSize = 22; body.resizeTextMaxSize = 40;
            pageDots = SidUI.Label(screen, "", 26, SidUI.Heavy, SidUI.InkSoft, TextAnchor.LowerRight, "Pages");
            pageDots.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(40, 22), new Vector2(-44, 70));
            clock = SidUI.Label(screen, "", 24, SidUI.Heavy, SidUI.InkSoft, TextAnchor.LowerLeft, "Clock");
            clock.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(44, 22), new Vector2(-44, 70));

            // the remote
            var remote = SidUI.HStack(stage, 18, 0, TextAnchor.MiddleCenter);
            remote.Place(new Vector2(0, 0), new Vector2(1, 0.13f), Vector2.zero, Vector2.zero);
            SidUI.Button(remote, "◀  Channel", () => Flick(-1), SidUI.Style.Secondary, 26, 260, 74).name = "Button Previous";
            SidUI.Button(remote, "Channel  ▶", () => Flick(1), SidUI.Style.Secondary, 26, 260, 74).name = "Button Next";
            SidUI.Button(remote, "Turn off", Quit, SidUI.Style.Primary, 26, 240, 74).name = "Button Off";
            SidGame.EscapeHandlers.Add(OnEscape);
            SidAudio.Play("pop", 0.4f, true);
            Show(Mathf.Clamp(lastChannel, 0, channels.Count - 1));
        }

        bool OnEscape() { if (!running) return false; Quit(); return true; }
        void OnDestroy() => SidGame.EscapeHandlers.Remove(OnEscape);
        public override void Quit() { SidGame.EscapeHandlers.Remove(OnEscape); SidAudio.Play("pop", 0.3f, true); Close(); }

        public void Flick(int step)
        {
            if (!running) return;
            SidAudio.Play("tick", 0.5f, true);
            Show((channel + step + channels.Count) % channels.Count);
        }

        void Show(int c)
        {
            channel = lastChannel = c; page = 0; pageClock = 6.5f;
            var ch = channels[c];
            pages = ch.pages() ?? new List<string>();
            if (pages.Count == 0) pages.Add("Nothing on right now.");
            band.color = ch.tint;
            glow.color = Color.Lerp(ch.tint, Color.white, 0.82f);
            chName.text = ch.name; chTag.text = "CH " + (c + 1) + "  ·  " + ch.tag;
            var pic = ch.host.HasValue ? SidSummer.Picture(ch.host.Value) : null;
            host.texture = pic; host.enabled = pic;
            hostEmoji.sprite = pic ? null : ChoreArt.Emoji(ch.emoji); hostEmoji.enabled = !pic;
            Page();
        }

        void Page()
        {
            body.text = pages[page];
            pageDots.text = string.Join(" ", Enumerable.Range(0, pages.Count).Select(i => i == page ? "●" : "○"));
            var s = SidSave.State; clock.text = s != null ? s.Clock + "  ·  LIVE" : "LIVE";
        }

        void Update()
        {
            if (!running) return;
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) Flick(1);
            else if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) Flick(-1);
            if ((pageClock -= Time.unscaledDeltaTime) <= 0) { pageClock = 6.5f; page = (page + 1) % pages.Count; Page(); }
            // a soft flicker, like a real set
            if (glow) { var c = glow.color; c.a = 0.93f + Mathf.PerlinNoise(Time.unscaledTime * 3, 0.3f) * 0.07f; glow.color = c; }
        }

        static string WeatherLine()
        {
            var s = SidSave.State; int w = s != null ? s.weather : 0;
            return w == 2 ? "Rain over the harbour today. Good weather for a cup of tea and a chore or two indoors!"
                : w == 1 ? "Grey skies over Sidney today, with a light breeze off the water. Mild and calm."
                : "Clear skies over the harbour! A lovely day for the wharf, the garden or a stroll down Beacon Avenue.";
        }

        static List<Channel> Make() => new List<Channel>
        {
            new Channel { name = "Sidney BC News", tag = "with Summer", tint = SidUI.Hex("#C4566B"), host = SidSummer.Pose.Mic, pages = () =>
            {
                var s = SidSave.State; var list = new List<string>();
                list.Add("Good day, Sidney Harbour! It's " + (s != null ? s.TownDate : "a lovely day") + ". I'm Summer, and here's what's happening in town.");
                list.Add(WeatherLine());
                int left = 0; try { left = Mathf.Max(0, SidChores.TodayCount - SidChores.DoneCount); } catch { }
                list.Add(left > 0 ? "Your chore board has " + left + (left == 1 ? " job" : " jobs") + " left today. Each one pays coins once a day: click it on the list at the top left!"
                    : "Every chore on your board is done today. Well done, neighbour!");
                int day = s != null ? s.day : 0;
                list.Add(Stories[Mathf.Abs(day) % Stories.Length]);
                list.Add(Stories[Mathf.Abs(day + 3) % Stories.Length]);
                return list;
            } },
            new Channel { name = "Harbour Weather", tag = "the forecast", tint = SidUI.Hex("#4F86B5"), emoji = "sparkles", pages = () => new List<string>
            {
                WeatherLine(),
                "Out on the water: gentle swells by the wharf, calm in the marina. The ferries are on time.",
                "Tonight: the street lamps come on at dusk along Beacon Avenue. Remember your bed waits at home.",
            } },
            new Channel { name = "Cooking with Rosa", tag = "kitchen tips", tint = SidUI.Hex("#D9893B"), emoji = "herb", pages = () => new List<string>
            {
                "Rosa here! Today: the perfect cup of tea. Fill the kettle, boil it, and steep the bag until the colour is just right.",
                "Don't leave the bag in too long, or it turns bitter. A splash of milk or a spoon of honey makes it cosy.",
                "No kitchen yet? A stove and a sink are on the free shelf at the Department Store on Beacon Avenue.",
                "After tea, the washing up: a quick scrub, a rinse under the tap, and into the rack. Easy!",
            } },
            new Channel { name = "Salish Sea Nature", tag = "documentary", tint = SidUI.Hex("#3E9A84"), emoji = "droplet", pages = () => new List<string>
            {
                "The Salish Sea is home to rockfish, sole, lingcod and, if you're lucky, pink salmon.",
                "Fishers cast from the wharf on Beacon Avenue. Watch the lights, reel gently, and keep the line in the green.",
                "Dungeness crabs scuttle along the beach. Check their size before you keep one!",
                "Butterflies drift through the park on warm afternoons. Can you catch one?",
            } },
        };

        // ---- automated checks ----
        internal int ChannelIndex => channel;
        internal string ChannelName => chName ? chName.text : null;
        internal string Showing => body ? body.text : null;
    }
}
